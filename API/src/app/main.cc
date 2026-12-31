// SPDX-License-Identifier: GPL-3.0-only
// nebulad: the Nebulaware server and its administration commands.
#include <boost/asio/io_context.hpp>
#include <boost/asio/ip/tcp.hpp>
#include <boost/asio/signal_set.hpp>
#include <boost/beast/core.hpp>
#include <boost/beast/http.hpp>
#include <cstdio>
#include <cstdlib>
#include <exception>
#include <format>
#include <map>
#include <optional>
#include <string>
#include <thread>
#include <vector>

#include "api/admin.h"
#include "api/server.h"
#include "app/bridge.h"
#include "app/legacy_import.h"
#include "base/crypto.h"
#include "base/log.h"
#include "photon/game_server.h"
#include "plugins.h"

#ifndef NEBULA_VERSION
#define NEBULA_VERSION "dev"
#endif

namespace nebula {
namespace {

namespace asio = boost::asio;
using nlohmann::json;

constexpr Log kLog{"server"};

constexpr std::string_view kUsage = R"(nebulad, the Nebulaware server

  nebulad [serve]                          run the server
  nebulad add-user <name>                  make an account; prints its password
  nebulad reset-password <name>            give an account a new password
  nebulad role <name> <role>               user, moderator or admin
  nebulad online                           who is connected
  nebulad plugins                          the plugins it has, and which are on
  nebulad list                             accounts, worlds and avatars
  nebulad import-builtin <game folder>     add the worlds and avatars that ship with the game
  nebulad add-world <file.vrcw> --name <text> [--owner <user>] [--capacity 16] [--id <id>]
  nebulad add-avatar <file.vrca> --name <text> [--owner <user>] [--id <id>]
  nebulad backup <file>                    copy the database, also while the server runs
  nebulad import-legacy <data folder>      bring over accounts and files from Nebulaware 2
  nebulad version

Settings come from config.json in this folder, or the file in NEBULA_CONFIG.
Set NEBULA_PASSWORD to choose the password for add-user and reset-password yourself.
)";

struct Arguments {
  std::vector<std::string> words;
  std::map<std::string, std::string> options;
  const std::string& word(std::size_t i, const char* what) const {
    if (i >= words.size()) throw std::runtime_error(std::format("Missing: {}", what));
    return words[i];
  }
};
Arguments parse_arguments(int argc, char** argv) {
  Arguments a;
  for (int i = 1; i < argc; ++i) {
    const std::string s = argv[i];
    if (!s.starts_with("--")) {
      a.words.push_back(s);
    } else if (i + 1 < argc) {
      a.options[s.substr(2)] = argv[++i];
    } else {
      throw std::runtime_error(s + " needs a value");
    }
  }
  return a;
}

template <class... Args>
void say(std::format_string<Args...> f, Args&&... args) {
  const std::string s = std::format(f, std::forward<Args>(args)...) + "\n";
  std::fwrite(s.data(), 1, s.size(), stdout);
}

int serve(const Config& config) {
  if (!config.retired.empty()) {
    std::string names;
    for (const auto& n : config.retired) names += (names.empty() ? "" : ", ") + n;
    kLog.info("config.json has settings this version no longer uses: {}", names);
  }
  Store store(config.data_dir);
  asio::io_context api_io(1), photon_io(1);
  api::ApiServer api(api_io, config, store);
  ApiDirectory directory(api_io, photon_io, api.context());
  photon::GameServer photon(photon_io, config, directory, plugins::available());
  api.context().visit = [&](IdentityPtr who, std::string target, std::string warp,
                            std::function<void()> act, std::string dismissal,
                            std::vector<Buffer> voice) {
    std::function<void()> back;
    if (act) back = [&api_io, act = std::move(act)] { asio::post(api_io, act); };
    asio::post(photon_io, [&photon, who = std::move(who), target = std::move(target),
                           warp = std::move(warp), back = std::move(back),
                           dismissal = std::move(dismissal),
                           voice = std::move(voice)] {
      photon.visit(who, target, warp, back, dismissal, voice);
    });
  };
  api.start();
  photon.start();

  std::exception_ptr photon_error;
  std::thread photon_thread([&] {
    try {
      photon_io.run();
    } catch (...) {
      photon_error = std::current_exception();
      asio::post(api_io, [&] { api_io.stop(); });
    }
  });
  asio::signal_set signals(api_io, SIGINT, SIGTERM);
  signals.async_wait([&](const boost::system::error_code& error, int) {
    if (error) return;
    kLog.info("stopping");
    asio::post(photon_io, [&] { photon.stop(); });
    api.stop();
    // Active downloads get a moment to finish.
    auto grace = std::make_shared<asio::steady_timer>(api_io, std::chrono::seconds(2));
    grace->async_wait([&, grace](const boost::system::error_code&) {
      api_io.stop();
      photon_io.stop();
    });
  });
  api_io.run();
  photon_io.stop();
  photon_thread.join();
  if (photon_error) std::rethrow_exception(photon_error);
  return 0;
}

/// Sends a request to the running server. Nothing if there is none.
std::optional<json> ask_server(const Config& config, const std::string& path, const json& body) {
  namespace beast = boost::beast;
  namespace http = beast::http;
  asio::io_context io;
  beast::tcp_stream stream(io);
  beast::error_code error;
  const bool anywhere =
      config.api_host.empty() ? config.host == "0.0.0.0" : config.api_host == "0.0.0.0";
  const std::string host = anywhere                  ? "127.0.0.1"
                           : config.api_host.empty() ? config.host
                                                     : config.api_host;
  stream.connect({asio::ip::make_address(host), config.api_port}, error);
  if (error) return std::nullopt;
  http::request<http::string_body> q{http::verb::post, path, 11};
  q.set(http::field::host, "127.0.0.1");
  q.set("x-admin-secret", stored_secret(config.data_dir, "admin.secret"));
  q.body() = body.dump();
  q.prepare_payload();
  http::write(stream, q);
  beast::flat_buffer buffer;
  http::response<http::string_body> answer;
  http::read(stream, buffer, answer);
  const json v = json::parse(answer.body());
  if (answer.result() != http::status::ok) {
    throw std::runtime_error(v["error"]["message"].get<std::string>());
  }
  return v;
}

/// Runs a command inside the server if it is up, and directly on the data folder otherwise.
json admin(const Config& config, const std::string& command, const json& arguments) {
  if (auto v =
          ask_server(config, "/_local/admin", {{"command", command}, {"arguments", arguments}})) {
    return *v;
  }
  Store store(config.data_dir);
  return api::run_admin_command(store, config, command, arguments);
}

int run(int argc, char** argv) {
  const Arguments a = parse_arguments(argc, argv);
  const std::string command = a.words.empty() ? "serve" : a.words[0];
  if (command == "version") {
    say("{}", NEBULA_VERSION);
    return 0;
  }
  if (command == "help") {
    std::fputs(kUsage.data(), stdout);
    return 0;
  }
  const Config config = Config::load(Config::default_path());
  if (command == "serve") return serve(config);

  if (command == "add-user" || command == "reset-password") {
    std::string name = a.word(1, "a name");
    for (std::size_t i = 2; i < a.words.size(); ++i) name += " " + a.words[i];
    const char* chosen = std::getenv("NEBULA_PASSWORD");
    const std::string password = chosen && *chosen ? chosen : random_token(9);
    const json v = admin(config, command, {{"name", name}, {"password", password}});
    say("{} {}", command == "add-user" ? "Created" : "New password for",
        v["displayName"].get<std::string>());
    if (!chosen || !*chosen) say("Password, shown once: {}", password);
  } else if (command == "role") {
    // A name may contain spaces; the role is the last word.
    a.word(2, "a name and a role");
    std::string name = a.words[1];
    for (std::size_t i = 2; i + 1 < a.words.size(); ++i) name += " " + a.words[i];
    const json v = admin(config, command, {{"name", name}, {"role", a.words.back()}});
    say("{} is now {}", v["displayName"].get<std::string>(), v["role"].get<std::string>());
  } else if (command == "online") {
    const auto v = ask_server(config, "/_local/online", json::object());
    if (!v) throw std::runtime_error("The server isn't running");
    if ((*v)["users"].empty()) say("Nobody is connected right now");
    for (const json& u : (*v)["users"]) {
      say("{:<8} {:<24} {:<10} {}",
          u["game"]   ? "game"
          : u["live"] ? "website"
                      : "-",
          u["name"].get<std::string>(), u["role"].get<std::string>(),
          u["location"].get<std::string>());
    }
  } else if (command == "plugins") {
    for (const auto& p : plugins::available()) {
      say("{:<4} {:<20} {}", config.plugins.contains(std::string(p.name)) ? "on" : "off", p.name,
          p.summary);
    }
  } else if (command == "list") {
    const json all = admin(config, command, json::object());
    for (const auto& [table, records] : all.items()) {
      say("{}", table);
      for (const json& r : records)
        say("  {}  {}", r[0].get<std::string>(), r[1].get<std::string>());
    }
  } else if (command == "import-builtin") {
    const auto path = std::filesystem::absolute(a.word(1, "the game folder"));
    const json v = admin(config, command, {{"path", path.string()}});
    say("Registered {} worlds and {} avatars; {} were already there", v["worlds"].get<int>(),
        v["avatars"].get<int>(), v["already"].get<int>());
    for (const auto& [unity, n] : v["unity"].items())
      say("  built with Unity {}: {}", unity, n.get<int>());
    for (const json& s : v["skipped"]) say("  skipped {}", s.get<std::string>());
    const std::string home = v["home"];
    say("{}", home.empty() ? "There is still no world registered" : "Home world: " + home);
  } else if (command == "add-world" || command == "add-avatar") {
    json arguments{{"path", std::filesystem::absolute(a.word(1, "a file")).string()}};
    for (const auto& [key, value] : a.options) arguments[key] = value;
    const json v = admin(config, command, arguments);
    say("Registered {} (built with Unity {})", v["id"].get<std::string>(),
        v["unity"].get<std::string>());
    if (!v["matches"]) say("The game runs Unity {}, so it may not load this", config.unity_version);
  } else if (command == "backup") {
    const auto to = std::filesystem::absolute(a.word(1, "where to"));
    admin(config, command, {{"path", to.string()}});
    say("Saved {}", to.string());
  } else if (command == "import-legacy") {
    if (ask_server(config, "/_local/online", json::object()))
      throw std::runtime_error("Stop the server first");
    Store store(config.data_dir);
    say("Imported {}",
        import_legacy(store, std::filesystem::absolute(a.word(1, "the old data folder"))));
  } else {
    std::fputs(kUsage.data(), stderr);
    return 2;
  }
  return 0;
}

}  // namespace
}  // namespace nebula

int main(int argc, char** argv) {
  try {
    return nebula::run(argc, argv);
  } catch (const std::exception& e) {
    std::fprintf(stderr, "%s\n", e.what());
    return 1;
  }
}
