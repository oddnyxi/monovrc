// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <algorithm>
#include <filesystem>
#include <functional>
#include <list>
#include <string>
#include <string_view>
#include <unordered_map>
#include <utility>
#include <vector>

#include "store/database.h"
#include "store/models.h"

namespace nebula {

struct StringHash {
  using is_transparent = void;
  std::size_t operator()(std::string_view s) const { return std::hash<std::string_view>{}(s); }
};
template <class T>
using StringMap = std::unordered_map<std::string, T, StringHash, std::equal_to<>>;

/// Records by id, in insertion order. Pointers stay valid until a record is erased.
template <class T>
class Table {
 public:
  T* find(std::string_view id) {
    const auto it = index_.find(id);
    return it == index_.end() ? nullptr : &*it->second;
  }
  const T* find(std::string_view id) const { return const_cast<Table*>(this)->find(id); }
  bool contains(std::string_view id) const { return index_.find(id) != index_.end(); }
  std::size_t size() const { return items_.size(); }
  bool empty() const { return items_.empty(); }
  auto begin() { return items_.begin(); }
  auto end() { return items_.end(); }
  auto begin() const { return items_.begin(); }
  auto end() const { return items_.end(); }

 private:
  friend class Store;
  T& put(T value) {
    if (T* old = find(value.id)) return *old = std::move(value);
    items_.push_back(std::move(value));
    index_[items_.back().id] = std::prev(items_.end());
    return items_.back();
  }
  void remove(std::string_view id) {
    const auto it = index_.find(id);
    if (it == index_.end()) return;
    items_.erase(it->second);
    index_.erase(it);
  }
  std::list<T> items_;
  StringMap<typename std::list<T>::iterator> index_;
};

/// Ids VRChat used in mid-2022 for content that also ships inside the game folder.
namespace builtin {
inline constexpr std::string_view kHome = "wrld_4432ea9b-729c-46e3-8eaf-846aa0a37fdd",
                                  kHub = "wrld_ba913a96-fac4-4048-a062-9aa5db092812",
                                  kTutorial = "wld_7d3d25ec-663e-406e-96a3-e2c4fc0d8104",
                                  kAvatar = "avtr_c38a1615-5bf5-42b4-84eb-a8b6c37cbd11";
}

/// All data of the API. Everything is held in memory, so that reads never wait for the disk, and
/// every change is written to SQLite as it is made. Single-threaded.
class Store {
 public:
  explicit Store(const std::filesystem::path& data_dir);

  const std::filesystem::path& directory() const { return directory_; }
  std::filesystem::path files() const { return directory_ / "files"; }
  Database& database() { return db_; }

  Table<User> users;
  Table<Content> avatars, worlds;
  Table<File> file_records;
  Table<Notification> notifications;
  Table<Moderation> moderations;
  Table<Favorite> favorites;
  Table<FavoriteGroup> favorite_groups;
  Table<Group> groups;
  Table<Session> sessions;

  Table<Content>& contents(ContentKind kind) {
    return kind == ContentKind::avatar ? avatars : worlds;
  }
  const Table<Content>& contents(ContentKind kind) const {
    return kind == ContentKind::avatar ? avatars : worlds;
  }

  // Adds or replaces a record and writes it to the database. Returns the record in the table.
  User& save(User v);
  Content& save(Content v);
  File& save(File v);
  Notification& save(Notification v);
  Moderation& save(Moderation v);
  Favorite& save(Favorite v);
  FavoriteGroup& save(FavoriteGroup v);
  Group& save(Group v);
  Session& save(Session v);

  void erase(const User& v);
  void erase(const Content& v);
  void erase(const File& v);
  void erase(const Notification& v);
  void erase(const Moderation& v);
  void erase(const Favorite& v);
  void erase(const FavoriteGroup& v);
  void erase(const Group& v);
  void erase(const Session& v);

  /// Erases every record of a table for which `gone` returns true.
  template <class T, class F>
  std::size_t erase_if(Table<T>& table, F&& gone) {
    Transaction t(db_);
    std::vector<const T*> list;
    for (const T& v : table) {
      if (gone(v)) list.push_back(&v);
    }
    for (const T* v : list) erase(*v);
    t.commit();
    return list.size();
  }

  const std::vector<std::string>& friends(std::string_view user) const;
  bool are_friends(std::string_view a, std::string_view b) const;
  void befriend(const std::string& a, const std::string& b);
  void unfriend(const std::string& a, const std::string& b);

  User* find_user(std::string_view name);
  /// Throws std::invalid_argument with a displayable reason if the name cannot be used.
  static void check_name(std::string_view name);
  static void check_password(std::string_view password);
  User& add_user(std::string_view name, std::string_view salt, std::string_view hash);

  std::string default_avatar() const;
  /// The preferred world if it exists, otherwise the first one.
  std::string world_or_any(std::string_view preferred) const;
  /// Gives the default avatar to every user whose avatar no longer exists.
  void dress_everyone();

 private:
  void migrate();
  void load();
  std::filesystem::path directory_;
  Database db_;
  StringMap<std::vector<std::string>> friends_;
  StringMap<std::string> names_;  // username -> id
};

}  // namespace nebula
