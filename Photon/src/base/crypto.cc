// SPDX-License-Identifier: GPL-3.0-only
#include "base/crypto.h"

#include <openssl/crypto.h>
#include <openssl/evp.h>
#include <openssl/hmac.h>
#include <openssl/rand.h>

#include <stdexcept>
#include <utility>

namespace nebula {
namespace {

void check(int ok) {
  if (ok != 1) throw std::runtime_error("OpenSSL call failed");
}

const EVP_MD* algorithm(Hasher::Kind kind) {
  switch (kind) {
    case Hasher::Kind::md5:
      return EVP_md5();
    case Hasher::Kind::sha1:
      return EVP_sha1();
    case Hasher::Kind::sha256:
      return EVP_sha256();
  }
  std::unreachable();
}

Buffer hash(Hasher::Kind kind, Bytes data) {
  Hasher h(kind);
  h.update(data);
  return h.finish();
}

std::string as_uuid(std::string_view h) {
  std::string out;
  for (std::size_t i = 0; i < 32; ++i) {
    if (i == 8 || i == 12 || i == 16 || i == 20) out += '-';
    out += h[i];
  }
  return out;
}

}  // namespace

Hasher::Hasher(Kind kind) : context_(EVP_MD_CTX_new()) {
  check(EVP_DigestInit_ex(context_, algorithm(kind), nullptr));
}
Hasher::~Hasher() {
  EVP_MD_CTX_free(context_);
}
Hasher::Hasher(Hasher&& other) noexcept : context_(std::exchange(other.context_, nullptr)) {}
Hasher& Hasher::operator=(Hasher&& other) noexcept {
  std::swap(context_, other.context_);
  return *this;
}
void Hasher::update(Bytes data) {
  check(EVP_DigestUpdate(context_, data.data(), data.size()));
}
Buffer Hasher::finish() {
  Buffer out(EVP_MAX_MD_SIZE);
  unsigned n = 0;
  check(EVP_DigestFinal_ex(context_, out.data(), &n));
  out.resize(n);
  return out;
}

Buffer sha256(Bytes data) {
  return hash(Hasher::Kind::sha256, data);
}
Buffer sha1(Bytes data) {
  return hash(Hasher::Kind::sha1, data);
}
Buffer hmac_sha256(Bytes key, Bytes data) {
  Buffer out(EVP_MAX_MD_SIZE);
  unsigned n = 0;
  check(HMAC(EVP_sha256(), key.data(), static_cast<int>(key.size()), data.data(), data.size(),
             out.data(), &n) != nullptr);
  out.resize(n);
  return out;
}
std::string md5_hex(std::string_view text) {
  return hex(hash(Hasher::Kind::md5, as_bytes(text)));
}
std::string sha256_hex(std::string_view text) {
  return hex(sha256(as_bytes(text)));
}

void random_bytes(std::uint8_t* out, std::size_t n) {
  check(RAND_bytes(out, static_cast<int>(n)));
}
Buffer random_bytes(std::size_t n) {
  Buffer b(n);
  random_bytes(b.data(), n);
  return b;
}
std::string random_hex(std::size_t bytes) {
  return hex(random_bytes(bytes));
}
std::string random_token(std::size_t bytes) {
  return base64_url(random_bytes(bytes));
}

std::string uuid() {
  Buffer b = random_bytes(16);
  b[6] = static_cast<std::uint8_t>((b[6] & 0x0f) | 0x40);
  b[8] = static_cast<std::uint8_t>((b[8] & 0x3f) | 0x80);
  return as_uuid(hex(b));
}
std::string new_id(std::string_view prefix) {
  return std::string(prefix) + "_" + uuid();
}
std::string md5_uuid(std::string_view text) {
  return as_uuid(md5_hex(text));
}

std::string hex(Bytes data) {
  constexpr std::string_view kDigits = "0123456789abcdef";
  std::string out;
  out.reserve(data.size() * 2);
  for (const auto b : data) {
    out += kDigits[b >> 4];
    out += kDigits[b & 15];
  }
  return out;
}

std::string base64(Bytes data) {
  std::string out((data.size() + 2) / 3 * 4 + 1, '\0');
  const int n = EVP_EncodeBlock(reinterpret_cast<unsigned char*>(out.data()), data.data(),
                                static_cast<int>(data.size()));
  out.resize(static_cast<std::size_t>(n));
  return out;
}

std::string base64_url(Bytes data) {
  std::string out = base64(data);
  while (out.ends_with('=')) out.pop_back();
  for (char& c : out) c = c == '+' ? '-' : c == '/' ? '_' : c;
  return out;
}

Buffer base64_decode(std::string_view text) {
  std::string padded(text);
  for (char& c : padded) c = c == '-' ? '+' : c == '_' ? '/' : c;
  while (padded.ends_with('=')) padded.pop_back();
  const std::size_t size = padded.size() * 3 / 4;
  while (padded.size() % 4) padded += '=';
  Buffer out(padded.size() / 4 * 3 + 1);
  const int n = EVP_DecodeBlock(out.data(), reinterpret_cast<const unsigned char*>(padded.data()),
                                static_cast<int>(padded.size()));
  if (n < 0) return {};
  out.resize(size);
  return out;
}

std::string hash_password(std::string_view password, std::string_view salt) {
  Buffer out(32);
  check(EVP_PBE_scrypt(password.data(), password.size(),
                       reinterpret_cast<const unsigned char*>(salt.data()), salt.size(), 16384, 8,
                       1, 64 << 20, out.data(), out.size()));
  return hex(out);
}

bool same(std::string_view a, std::string_view b) {
  return a.size() == b.size() && CRYPTO_memcmp(a.data(), b.data(), a.size()) == 0;
}

}  // namespace nebula
