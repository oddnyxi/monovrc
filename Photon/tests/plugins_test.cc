// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include <filesystem>
#include <fstream>
#include <stdexcept>
#include <string>
#include <utility>
#include <vector>

#include "base/config.h"
#include "photon/plugin_list.h"
#include "plugins.h"

using namespace nebula;
using namespace nebula::photon;
using json = nlohmann::json;

namespace {

/// Records the notices sent by plugins.
class FakeServer final : public PluginServer {
 public:
  std::string server_name = "Test";
  std::vector<std::pair<std::uint32_t, std::string>> notices;

  const std::string& name() const override { return server_name; }
  std::vector<RoomInfo> rooms() const override { return {}; }
  std::vector<Player> players(std::uint32_t) const override { return {}; }
  bool notice(std::uint32_t player, std::string_view text) override {
    notices.emplace_back(player, text);
    return true;
  }
  bool call(std::uint32_t, std::string_view, const json&) override { return false; }
  bool send(std::uint32_t, std::uint8_t, Bytes) override { return false; }
  bool kick(std::uint32_t, std::string_view) override { return false; }
  bool silence(std::uint32_t, bool) override { return false; }
  std::string secret(std::string_view) override { return std::string(64, '0'); }
  void after(std::chrono::milliseconds, std::function<void()>) override {}
};

std::vector<std::string> told;

/// Refuses "bad", throws on "broken", and subscribes to event 9.
class Strict final : public Plugin {
 public:
  void on_start(PluginServer&, const json& settings) override { only_settings(settings, {"a"}); }
  void on_stop() override { told.emplace_back("stop"); }
  Refusal on_sign_in(const Player& p) override {
    if (p.name == "broken") throw std::runtime_error("oh");
    if (p.name == "bad") return "No";
    return {};
  }
  std::vector<std::uint8_t> events() const override { return {9, 9}; }
  bool on_event(const Player& p, const Event&) override { return p.name != "bad"; }
  bool on_call(const Player&, std::string_view what, const json&) override {
    return what == "mine";
  }
};
class Watcher final : public Plugin {
 public:
  Refusal on_sign_in(const Player& p) override {
    told.push_back(p.name);
    return {};
  }
};

const PluginEntry kEntries[] = {
    {"a_strict", "", []() -> std::unique_ptr<Plugin> { return std::make_unique<Strict>(); }},
    {"watcher", "", []() -> std::unique_ptr<Plugin> { return std::make_unique<Watcher>(); }}};

Player named(std::string name, std::string role = "user") {
  Player p;
  p.id = 7;
  p.name = std::move(name);
  p.role = std::move(role);
  return p;
}

Config config_of(const std::string& text) {
  const auto file = std::filesystem::temp_directory_path() / "nebula-plugins-test.json";
  std::ofstream(file) << text;
  Config c;
  try {
    c = Config::load(file);
  } catch (...) {
    std::filesystem::remove(file);
    throw;
  }
  std::filesystem::remove(file);
  return c;
}

}  // namespace

TEST_CASE("config.json switches plugins on") {
  const Config c = config_of(R"({"plugins": {"a": true, "b": false, "c": {"text": "x"}}})");
  CHECK(c.plugins.size() == 2);
  CHECK(c.plugins.at("a").is_object());
  CHECK(c.plugins.at("c").value("text", "") == "x");
  CHECK(c.retired.empty());
  CHECK_THROWS(config_of(R"({"plugins": {"a": 3}})"));
  CHECK_THROWS(config_of(R"({"plugins": "a"})"));
  // The plugin list of version 2 is reported and otherwise ignored.
  const Config old = config_of(R"({"plugins": ["guard"]})");
  CHECK(old.plugins.empty());
  CHECK(old.retired.size() == 1);
}

TEST_CASE("a plugin or setting that isn't there stops the server") {
  CHECK_THROWS(PluginList(kEntries, {{"missing", json::object()}}));
  FakeServer server;
  PluginList list(kEntries, {{"a_strict", json{{"typo", 1}}}});
  CHECK_THROWS(list.start(server));
}

TEST_CASE("the first plugin to refuse decides") {
  FakeServer server;
  PluginList list(kEntries, {{"a_strict", json::object()}, {"watcher", json::object()}});
  list.start(server);
  told.clear();
  CHECK_FALSE(list.sign_in(named("good")).has_value());
  CHECK(list.sign_in(named("bad")).value_or("") == "No");
  CHECK(told == std::vector<std::string>{"good"});

  CHECK(list.wants(9));
  CHECK_FALSE(list.wants(7));
  CHECK(list.event(named("good"), {9}));
  CHECK_FALSE(list.event(named("bad"), {9}));
  CHECK(list.call(named("good"), "mine", json()));
  CHECK_FALSE(list.call(named("good"), "other", json()));

  told.clear();
  list.stop();
  list.stop();
  CHECK(told.size() == 1);
}

TEST_CASE("a plugin that keeps failing is switched off, and only that one") {
  FakeServer server;
  PluginList list(kEntries, {{"a_strict", json::object()}, {"watcher", json::object()}});
  list.start(server);
  told.clear();
  CHECK(list.sign_in(named("bad")).has_value());
  for (int i = 0; i < PluginList::kMaxFailures; ++i)
    CHECK_FALSE(list.sign_in(named("broken")).has_value());
  CHECK(told.size() == PluginList::kMaxFailures);
  CHECK_FALSE(list.sign_in(named("bad")).has_value());
  CHECK(list.event(named("bad"), {9}));
}

TEST_CASE("the plugins that come with the server") {
  FakeServer server;
  const auto all = plugins::available();
  CHECK(all.size() >= 3);

  PluginList welcome(all, {{"welcome", json{{"text", "Hi {name}, {players} in {server}"}}}});
  welcome.start(server);
  RoomInfo room;
  room.players = 4;
  welcome.mod(named("{players}"), room);
  Player bot = named("Bot");
  bot.bot = true;
  welcome.mod(bot, room);
  REQUIRE(server.notices.size() == 1);
  CHECK(server.notices[0].first == 7);
  CHECK(server.notices[0].second == "Hi {players}, 4 in Test");

  PluginList maintenance(all, {{"maintenance", json{{"text", "Later"}}}});
  maintenance.start(server);
  CHECK(maintenance.sign_in(named("Ann")).value_or("") == "Later");
  CHECK_FALSE(maintenance.sign_in(named("Boss", "admin")).has_value());

  PluginList filter(all, {{"event_filter", json{{"drop", {210}}}}});
  filter.start(server);
  CHECK(filter.wants(210));
  CHECK_FALSE(filter.wants(7));
  CHECK_FALSE(filter.event(named("Ann"), {210}));
  CHECK(filter.event(named("Mod", "moderator"), {210}));
  PluginList wrong(all, {{"event_filter", json{{"drop", {300}}}}});
  CHECK_THROWS(wrong.start(server));
}

namespace {
/// Throws in every hook that makes a decision.
class BrokenGuard final : public Plugin {
 public:
  bool guards() const override { return true; }
  Refusal on_sign_in(const Player&) override { throw std::runtime_error("oh"); }
  Refusal on_join(const Player&, const RoomInfo&) override { throw std::runtime_error("oh"); }
  Refusal on_staff(const Player&, std::string_view) override { throw std::runtime_error("oh"); }
  std::vector<std::uint8_t> events() const override { return {9}; }
  bool on_event(const Player&, const Event&) override { throw std::runtime_error("oh"); }
  bool on_call(const Player&, std::string_view, const json&) override {
    throw std::runtime_error("oh");
  }
};
}  // namespace

TEST_CASE("a guard that breaks keeps everybody out, however often it does") {
  const PluginEntry entries[] = {
      {"guard", "", []() -> std::unique_ptr<Plugin> { return std::make_unique<BrokenGuard>(); }}};
  PluginList list(entries, {{"guard", json::object()}});
  FakeServer server;
  list.start(server);
  for (int i = 0; i < PluginList::kMaxFailures * 2; ++i) {
    CHECK(list.sign_in(named("a")).has_value());
    CHECK(list.join(named("a"), {}).has_value());
    CHECK(list.staff(named("a"), "kick").has_value());
    CHECK_FALSE(list.event(named("a"), Event{.code = 9}));
    CHECK(list.call(named("a"), "x", json()));
  }
}
