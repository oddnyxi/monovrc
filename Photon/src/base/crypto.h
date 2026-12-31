// SPDX-License-Identifier: GPL-3.0-only
// Hashes, random ids and encodings on top of OpenSSL.
#pragma once

#include <array>
#include <memory>
#include <string>
#include <string_view>

#include "base/bytes.h"

struct evp_md_ctx_st;

namespace nebula {

/// Incremental hash.
class Hasher {
 public:
  enum class Kind { md5, sha1, sha256 };
  explicit Hasher(Kind kind);
  ~Hasher();
  Hasher(Hasher&&) noexcept;
  Hasher& operator=(Hasher&&) noexcept;
  void update(Bytes data);
  Buffer finish();

 private:
  evp_md_ctx_st* context_;
};

Buffer sha256(Bytes data);
Buffer sha1(Bytes data);
Buffer hmac_sha256(Bytes key, Bytes data);
std::string md5_hex(std::string_view text);
std::string sha256_hex(std::string_view text);

void random_bytes(std::uint8_t* out, std::size_t n);
Buffer random_bytes(std::size_t n);
std::string random_hex(std::size_t bytes);
std::string random_token(std::size_t bytes);  // base64url
std::string uuid();
std::string new_id(std::string_view prefix);  // "usr" -> "usr_<uuid>"

std::string hex(Bytes data);
std::string base64(Bytes data);
std::string base64_url(Bytes data);
Buffer base64_decode(std::string_view text);

/// scrypt with the parameters of the first server version, so that old accounts keep working.
std::string hash_password(std::string_view password, std::string_view salt);
bool same(std::string_view a, std::string_view b);  // constant time for equal lengths

/// The 32 hex digits of an MD5 formatted as a UUID, for ids derived from other data.
std::string md5_uuid(std::string_view text);

}  // namespace nebula
