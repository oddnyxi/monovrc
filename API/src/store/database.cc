// SPDX-License-Identifier: GPL-3.0-only
#include "store/database.h"

#include <sqlite3.h>

#include <stdexcept>

namespace nebula {

Statement::Statement(sqlite3* db, std::string_view sql) : db_(db) {
  check(sqlite3_prepare_v3(db, sql.data(), static_cast<int>(sql.size()), SQLITE_PREPARE_PERSISTENT,
                           &statement_, nullptr));
}
Statement::~Statement() {
  sqlite3_finalize(statement_);
}

void Statement::check(int code) const {
  if (code != SQLITE_OK) throw std::runtime_error(std::string("database: ") + sqlite3_errmsg(db_));
}
void Statement::reset() {
  sqlite3_reset(statement_);
  sqlite3_clear_bindings(statement_);
}
void Statement::bind_one(int i, std::string_view v) {
  check(sqlite3_bind_text(statement_, i, v.data(), static_cast<int>(v.size()), SQLITE_TRANSIENT));
}
void Statement::bind_integer(int i, std::int64_t v) {
  check(sqlite3_bind_int64(statement_, i, v));
}
bool Statement::next() {
  const int code = sqlite3_step(statement_);
  if (code == SQLITE_ROW) return true;
  sqlite3_reset(statement_);
  if (code != SQLITE_DONE) check(code);
  return false;
}
void Statement::run() {
  while (next()) {
  }
}
std::string Statement::text(int column) const {
  const auto* p = reinterpret_cast<const char*>(sqlite3_column_text(statement_, column));
  return p ? std::string(p, static_cast<std::size_t>(sqlite3_column_bytes(statement_, column)))
           : "";
}
std::int64_t Statement::integer(int column) const {
  return sqlite3_column_int64(statement_, column);
}

Database::Database(const std::filesystem::path& file) {
  if (sqlite3_open(file.string().c_str(), &db_) != SQLITE_OK) {
    const std::string why = db_ ? sqlite3_errmsg(db_) : "out of memory";
    sqlite3_close(db_);
    throw std::runtime_error("cannot open the database: " + why);
  }
  sqlite3_busy_timeout(db_, 5000);
  execute("PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;");
}
Database::~Database() {
  statements_.clear();
  sqlite3_close(db_);
}
void Database::execute(const char* sql) {
  char* error = nullptr;
  if (sqlite3_exec(db_, sql, nullptr, nullptr, &error) == SQLITE_OK) return;
  const std::string why = error ? error : "unknown";
  sqlite3_free(error);
  throw std::runtime_error("database: " + why);
}
Statement& Database::prepare(std::string_view sql) {
  auto& s = statements_[sql];
  if (!s) s = std::make_unique<Statement>(db_, sql);
  return *s;
}
void Database::backup(const std::filesystem::path& to) {
  Statement(db_, "VACUUM INTO ?").bind(std::string_view(to.string())).run();
}

Transaction::Transaction(Database& db) : db_(db) {
  db_.execute("SAVEPOINT change");
}
Transaction::~Transaction() {
  if (!done_) db_.execute("ROLLBACK TO change; RELEASE change");
}
void Transaction::commit() {
  db_.execute("RELEASE change");
  done_ = true;
}

}  // namespace nebula
