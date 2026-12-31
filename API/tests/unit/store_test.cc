// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include <filesystem>

#include "base/crypto.h"
#include "store/store.h"

using namespace nebula;

namespace {
struct Folder {
  std::filesystem::path path = std::filesystem::temp_directory_path() / ("nebula-" + uuid());
  ~Folder() { std::filesystem::remove_all(path); }
};
}  // namespace

TEST_CASE("everything comes back after closing the store") {
  const Folder folder;
  std::string id, other;
  {
    Store s(folder.path);
    User& u = s.add_user("Star Pup", "salt", "hash");
    id = u.id;
    other = s.add_user("Second", "salt", "hash").id;
    u.role = Role::admin;
    u.represents = "";
    u.ban = Ban{"why", "who", "when"};
    u.picture = FileRef{"file_x", 2};
    u.keys.push_back({"key_1", "PC", "h", "c", "u"});
    u.messages["message"][3] = "it's \"quoted\"";
    s.save(u);
    s.befriend(id, other);
    FileSlot slot{"md5", 5, false, {{"etag", 3}}, std::nullopt, 0};
    s.save(File{
        "file_1", "n", ".vrca", id, "c", {{0, "c", false, {}, {}}, {1, "c", false, slot, slot}}});
    Content c;
    c.id = "avtr_1";
    c.tags = {"author_x"};
    c.packages = {{"android", {"file_1", 1}, "2019.4.31f1", 2, "c"}};
    s.save(c);
  }
  Store s(folder.path);
  const User& u = *s.find_user("STAR PUP");
  CHECK(u.id == id);
  CHECK(u.role == Role::admin);
  CHECK(u.represents == "");
  CHECK(u.ban->reason == "why");
  CHECK(u.picture == FileRef{"file_x", 2});
  CHECK(u.keys.at(0).name == "PC");
  CHECK(u.messages.at("message").at(3) == "it's \"quoted\"");
  CHECK_FALSE(s.find_user("second")->represents.has_value());
  CHECK(s.are_friends(other, id));
  CHECK(s.file_records.find("file_1")->versions.at(1).signature->parts.at(0).etag == "etag");
  CHECK(s.avatars.find("avtr_1")->packages.at(0).file.version == 1);
  s.erase(u);
  CHECK(s.friends(other).empty());
  CHECK(s.find_user("star pup") == nullptr);
}

TEST_CASE("names and passwords have rules") {
  const Folder folder;
  Store s(folder.path);
  s.add_user("Taken", "s", "h");
  CHECK_THROWS_AS(s.add_user("taken", "s", "h"), std::invalid_argument);
  CHECK_THROWS_AS(s.add_user("a", "s", "h"), std::invalid_argument);
  CHECK_THROWS_AS(s.add_user("no<html>", "s", "h"), std::invalid_argument);
  CHECK_THROWS_AS(Store::check_password("short"), std::invalid_argument);
}
