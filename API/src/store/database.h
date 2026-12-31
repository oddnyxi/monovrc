// SPDX-License-Identifier: GPL-3.0-only
// A thin layer over SQLite.
#pragma once

#include <cstdint>
#include <filesystem>
#include <memory>
#include <string>
#include <string_view>
#include <type_traits>
#include <unordered_map>

struct sqlite3;
struct sqlite3_stmt;

namespace nebula {

class Statement {
 public:
  Statement(sqlite3* db, std::string_view sql);
  ~Statement();
  Statement(const Statement&) = delete;
  Statement& operator=(const Statement&) = delete;

  /// Binds all arguments in order.
  template <class... Args>
  Statement& bind(const Args&... args) {
    reset();
    int i = 0;
    (bind_one(++i, args), ...);
    return *this;
  }
  /// Moves to the next row. False when there are no more.
  bool next();
  void run();

  std::string text(int column) const;
  std::int64_t integer(int column) const;

 private:
  void reset();
  void bind_one(int i, std::string_view v);
  template <class T>
    requires std::is_integral_v<T>
  void bind_one(int i, T v) {
    bind_integer(i, static_cast<std::int64_t>(v));
  }
  void bind_integer(int i, std::int64_t v);
  void check(int code) const;

  sqlite3* db_;
  sqlite3_stmt* statement_ = nullptr;
};

class Database {
 public:
  explicit Database(const std::filesystem::path& file);
  ~Database();
  Database(const Database&) = delete;
  Database& operator=(const Database&) = delete;

  void execute(const char* sql);
  /// Statements are cached by their text, so callers pass string literals.
  Statement& prepare(std::string_view sql);
  /// Writes a consistent copy while the server runs.
  void backup(const std::filesystem::path& to);

 private:
  sqlite3* db_ = nullptr;
  std::unordered_map<std::string_view, std::unique_ptr<Statement>> statements_;
};

/// Everything inside is committed as a whole or not at all. Transactions nest.
class Transaction {
 public:
  explicit Transaction(Database& db);
  ~Transaction();
  void commit();

 private:
  Database& db_;
  bool done_ = false;
};

}  // namespace nebula
