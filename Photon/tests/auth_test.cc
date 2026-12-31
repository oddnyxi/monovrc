// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include <map>
#include <string>
#include <utility>
#include <vector>

#include "base/access_pass.h"
#include "base/text.h"
#include "photon/plugin_list.h"
#include "plugins.h"

using namespace nebula;
using namespace nebula::photon;
using json = nlohmann::json;

namespace {

const std::string kSecret(64, '5');
const std::string kNonce(64, 'c');

class FakeServer final : public PluginServer {
 public:
  std::vector<std::pair<std::string, json>> calls;
  std::vector<std::uint32_t> kicked;

  const std::string& name() const override { return name_; }
  std::vector<RoomInfo> rooms() const override { return {}; }
  std::vector<Player> players(std::uint32_t) const override { return {}; }
  bool notice(std::uint32_t, std::string_view) override { return false; }
  bool call(std::uint32_t, std::string_view what, const json& data) override {
    calls.emplace_back(what, data);
    return true;
  }
  bool send(std::uint32_t, std::uint8_t, Bytes) override { return false; }
  bool kick(std::uint32_t player, std::string_view) override {
    kicked.push_back(player);
    return true;
  }
  bool silence(std::uint32_t, bool) override { return false; }
  std::string secret(std::string_view) override { return kSecret; }
  void after(std::chrono::milliseconds, std::function<void()>) override {}

 private:
  std::string name_ = "Test";
};

struct Table {
  FakeServer server;
  PluginList list;
  Player ann;

  explicit Table(json settings = json::object())
      : list(plugins::available(), {{"auth", std::move(settings)}}) {
    ann.id = 7;
    ann.actor = 1;
    ann.user_id = "usr_ann";
    ann.version = "2022.2.1 (1201)";
    list.start(server);
  }
  void enter() {
    list.joined(ann, {});
    ann.mod = true;
    list.mod(ann, {});
  }
  void seconds(int n) {
    for (int i = 0; i < n; ++i) list.tick();
  }
  std::string nonce() const {
    return server.calls.empty() || server.calls.back().first != "nb.auth"
               ? ""
               : server.calls.back().second.at("nonce").get<std::string>();
  }
  json answer(const AccessPass& pass, std::string_view secret = kSecret) const {
    const std::string key = pass_key(secret, pass.text());
    return {
        {"pass", pass.text()}, {"nonce", kNonce}, {"proof", client_proof(key, {nonce(), kNonce})}};
  }
  AccessPass pass(bool bot = false) const { return AccessPass::issue(ann.user_id, bot, now_ms()); }
  bool verified() { return !list.staff(ann, "kick").has_value(); }
};

}  // namespace

TEST_CASE("a pass survives the trip, and nothing else is taken for one") {
  const AccessPass pass = AccessPass::issue("usr_a", true, 1000);
  const auto back = AccessPass::parse(pass.text());
  REQUIRE(back.has_value());
  CHECK(back->id == pass.id);
  CHECK(back->user_id == "usr_a");
  CHECK(back->bot);
  CHECK(back->expires == 1000 + kPassLifetimeMs);
  for (const char* bad :
       {"", "1", "2|a|b|bot|5", "1|a|b|admin|5", "1|a|b|bot|x", "1||b|bot|5", "1|a|b|bot|5|6"}) {
    CHECK_FALSE(AccessPass::parse(bad).has_value());
  }
  CHECK_THROWS(AccessPass::issue("a|b", false, 0));
}

TEST_CASE("proofs are the same as the client's") {
  // The same values are in Client/Mono/bots/Protocol/PhotonPass.cs.
  const std::string key = pass_key(kSecret, "1|id|usr_a|player|5");
  const PassChallenge challenge{std::string(64, 'a'), std::string(64, 'b')};
  CHECK(key == "9e1832eac977c17817f5803153a41b2231883751b21e870120ab4307a52c44b5");
  CHECK(client_proof(key, challenge) ==
        "cf795a7436157dcc1a58f468ebb84c41b86f1f25a0410dc93005be88c740b75e");
  CHECK(server_proof(key, challenge) ==
        "c79664b0fba65c52a1b13887425124c9230d6d3ab865b7ce8667e03c86e86da9");
}

TEST_CASE("the right answer verifies, and the server proves itself") {
  Table t;
  t.enter();
  CHECK_FALSE(t.verified());
  const std::string nonce = t.nonce();
  const AccessPass pass = t.pass();
  CHECK(t.list.call(t.ann, "auth", t.answer(pass)));
  CHECK(t.verified());
  REQUIRE(t.server.calls.back().first == "nb.auth.ok");
  CHECK(t.server.calls.back().second.at("proof").get<std::string>() ==
        server_proof(pass_key(kSecret, pass.text()), {nonce, kNonce}));
  t.seconds(60);
  CHECK(t.server.kicked.empty());
}

TEST_CASE("an unverified client can't use commands or calls, and has to go") {
  Table t;
  t.enter();
  CHECK(t.list.staff(t.ann, "kick").has_value());
  CHECK(t.list.call(t.ann, "chat", json()));  // held back
  t.seconds(119);
  CHECK(t.server.kicked.empty());
  t.seconds(1);
  CHECK(t.server.kicked == std::vector<std::uint32_t>{7});
}

TEST_CASE("wrong answers") {
  Table t;
  t.enter();
  json data;
  SUBCASE("made with another secret") {
    data = t.answer(t.pass(), "guess");
  }
  SUBCASE("somebody else's pass") {
    data = t.answer(AccessPass::issue("usr_ben", false, now_ms()));
  }
  SUBCASE("a bot's pass") {
    data = t.answer(t.pass(true));
  }
  SUBCASE("an expired pass") {
    data = t.answer(AccessPass::issue("usr_ann", false, now_ms() - kPassLifetimeMs));
  }
  SUBCASE("a pass that was changed") {
    AccessPass pass = t.pass();
    data = t.answer(pass);
    pass.expires += 1000;
    data["pass"] = pass.text();
  }
  SUBCASE("a short nonce") {
    const AccessPass pass = t.pass();
    const std::string key = pass_key(kSecret, pass.text());
    data = {{"pass", pass.text()}, {"nonce", "1"}, {"proof", client_proof(key, {t.nonce(), "1"})}};
  }
  SUBCASE("not even an object") {
    data = "auth";
  }
  CHECK(t.list.call(t.ann, "auth", data));
  CHECK_FALSE(t.verified());
  CHECK_FALSE(t.nonce().empty());  // another attempt
}

TEST_CASE("an answer counts once, and so does a pass") {
  Table t;
  t.enter();
  const AccessPass pass = t.pass();
  const json data = t.answer(pass);
  t.list.call(t.ann, "auth", data);
  REQUIRE(t.verified());

  // The same person on another connection: the old answer and the old pass are both refused.
  t.ann.id = 8;
  t.enter();
  t.list.call(t.ann, "auth", data);
  CHECK_FALSE(t.verified());
  t.list.call(t.ann, "auth", t.answer(pass));
  CHECK_FALSE(t.verified());
  t.list.call(t.ann, "auth", t.answer(t.pass()));
  CHECK(t.verified());
}

TEST_CASE("three wrong answers end it") {
  Table t;
  t.enter();
  for (int i = 0; i < 3; ++i) t.list.call(t.ann, "auth", json::object());
  CHECK(t.server.kicked.size() == 1);
  t.list.call(t.ann, "auth", t.answer(t.pass()));  // no open challenge left
  CHECK_FALSE(t.verified());
}

TEST_CASE("verification has to be renewed") {
  Table t({{"renewMinutes", 1}});
  t.enter();
  t.list.call(t.ann, "auth", t.answer(t.pass()));
  const std::string first = t.server.calls.front().second.at("nonce").get<std::string>();
  t.seconds(60);
  REQUIRE_FALSE(t.nonce().empty());
  CHECK(t.nonce() != first);
  CHECK(t.verified());  // while the answer is on its way
  SUBCASE("in time") {
    t.list.call(t.ann, "auth", t.answer(t.pass()));
    t.seconds(59);
    CHECK(t.server.kicked.empty());
  }
  SUBCASE("not at all") {
    t.seconds(59);
    CHECK(t.server.kicked.empty());
    t.seconds(1);
    CHECK(t.server.kicked.size() == 1);
    CHECK_FALSE(t.verified());
  }
}

TEST_CASE("bots need a bot's pass") {
  Table t;
  t.ann.bot = true;
  t.enter();
  t.list.call(t.ann, "auth", t.answer(t.pass(false)));
  CHECK_FALSE(t.verified());
  t.list.call(t.ann, "auth", t.answer(t.pass(true)));
  CHECK(t.verified());
}

TEST_CASE("settings") {
  SUBCASE("not required: everyone stays") {
    Table t({{"required", false}});
    t.enter();
    t.seconds(300);
    CHECK(t.server.kicked.empty());
    CHECK(t.verified());
  }
  SUBCASE("a version that can't answer") {
    Table t(json::parse(R"({"exemptVersions": ["2018.4.4p4"]})"));
    t.ann.version = "2018.4.4p4 (712)";
    t.list.joined(t.ann, {});
    t.seconds(300);
    CHECK(t.server.kicked.empty());
  }
  SUBCASE("mistakes stop the server") {
    CHECK_THROWS(Table({{"require", true}}));
    CHECK_THROWS(Table({{"required", "yes"}}));
    CHECK_THROWS(Table({{"graceSeconds", 1}}));
    CHECK_THROWS(Table({{"renewMinutes", 1.5}}));
    CHECK_THROWS(Table({{"exemptVersions", "2018"}}));
  }
}
