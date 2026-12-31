// SPDX-License-Identifier: GPL-3.0-only
#include "photon/key_exchange.h"

#include <openssl/bn.h>
#include <openssl/evp.h>

#include <algorithm>
#include <memory>
#include <stdexcept>

#include "base/crypto.h"
#include "photon/error.h"

namespace nebula::photon {
namespace {

constexpr int kKeyBytes = 96;  // RFC 2409 group 1, 768 bit
constexpr unsigned kGenerator = 22;
constexpr std::size_t kIv = 12, kTag = 16;

template <auto F>
struct Free {
  void operator()(auto* p) const { F(p); }
};
using Number = std::unique_ptr<BIGNUM, Free<BN_clear_free>>;
using NumberContext = std::unique_ptr<BN_CTX, Free<BN_CTX_free>>;
using CipherContext = std::unique_ptr<EVP_CIPHER_CTX, Free<EVP_CIPHER_CTX_free>>;

void check(int ok) {
  if (ok != 1) throw std::runtime_error("OpenSSL call failed");
}

struct Group {
  Number prime{BN_get_rfc2409_prime_768(nullptr)};
  Number last;  // prime - 1
  std::unique_ptr<BN_MONT_CTX, Free<BN_MONT_CTX_free>> mont{BN_MONT_CTX_new()};
  NumberContext context{BN_CTX_new()};

  Group() : last(BN_dup(prime.get())) {
    check(BN_sub_word(last.get(), 1));
    check(BN_MONT_CTX_set(mont.get(), prime.get(), context.get()));
  }
  Number power(const BIGNUM* base, const BIGNUM* exponent) {
    Number out(BN_new());
    check(BN_mod_exp_mont_consttime(out.get(), base, exponent, prime.get(), context.get(),
                                    mont.get()));
    return out;
  }
};

Buffer padded(const BIGNUM* n) {
  Buffer b(kKeyBytes);
  if (BN_bn2binpad(n, b.data(), kKeyBytes) < 0) throw std::runtime_error("OpenSSL call failed");
  return b;
}

}  // namespace

KeyExchange KeyExchange::answer(Bytes client_public) {
  thread_local Group group;
  if (client_public.size() != kKeyBytes) throw ProtocolError("bad key exchange");
  const Number theirs(BN_bin2bn(client_public.data(), kKeyBytes, nullptr));
  if (BN_cmp(theirs.get(), BN_value_one()) <= 0 || BN_cmp(theirs.get(), group.last.get()) >= 0) {
    throw ProtocolError("bad key exchange");
  }
  Buffer own = random_bytes(kKeyBytes);
  own[0] &= 0x7f;
  const Number exponent(BN_bin2bn(own.data(), kKeyBytes, nullptr));
  BN_set_flags(exponent.get(), BN_FLG_CONSTTIME);
  const Number generator(BN_new());
  check(BN_set_word(generator.get(), kGenerator));

  KeyExchange out;
  out.public_key = padded(group.power(generator.get(), exponent.get()).get());
  out.secret = padded(group.power(theirs.get(), exponent.get()).get());
  const auto first = std::ranges::find_if(out.secret, [](auto b) { return b != 0; });
  out.secret.erase(out.secret.begin(), first);
  return out;
}

std::vector<Buffer> key_candidates(Bytes secret) {
  Buffer fixed(kKeyBytes - secret.size());
  append(fixed, secret);
  Buffer with_sign{0};
  append(with_sign, secret);
  std::vector<Buffer> out;
  for (const Buffer& form : {Buffer(secret.begin(), secret.end()), fixed, with_sign,
                             Buffer(secret.rbegin(), secret.rend())}) {
    Buffer key = sha256(form);
    if (std::ranges::find(out, key) == out.end()) out.push_back(std::move(key));
  }
  return out;
}

std::optional<Buffer> decrypt(Cipher cipher, Bytes key, Bytes data) {
  const std::uint8_t zero_iv[16]{};
  const CipherContext c(EVP_CIPHER_CTX_new());
  Bytes text = data;
  if (cipher == Cipher::cbc) {
    if (data.empty() || data.size() % 16) return std::nullopt;
    check(EVP_DecryptInit_ex(c.get(), EVP_aes_256_cbc(), nullptr, key.data(), zero_iv));
  } else {
    if (data.size() < kIv + kTag) return std::nullopt;
    text = data.subspan(kIv, data.size() - kIv - kTag);
    check(EVP_DecryptInit_ex(c.get(), EVP_aes_256_gcm(), nullptr, key.data(), data.data()));
    Buffer tag(data.end() - kTag, data.end());
    check(EVP_CIPHER_CTX_ctrl(c.get(), EVP_CTRL_GCM_SET_TAG, kTag, tag.data()));
  }
  Buffer out(text.size() + 16);
  int n = 0, rest = 0;
  if (EVP_DecryptUpdate(c.get(), out.data(), &n, text.data(), static_cast<int>(text.size())) != 1 ||
      EVP_DecryptFinal_ex(c.get(), out.data() + n, &rest) != 1) {
    return std::nullopt;
  }
  out.resize(static_cast<std::size_t>(n + rest));
  return out;
}

Buffer encrypt_cbc(Bytes key, Bytes plain) {
  const std::uint8_t zero_iv[16]{};
  const CipherContext c(EVP_CIPHER_CTX_new());
  Buffer out(plain.size() + 16);
  int n = 0, rest = 0;
  check(EVP_EncryptInit_ex(c.get(), EVP_aes_256_cbc(), nullptr, key.data(), zero_iv));
  check(EVP_EncryptUpdate(c.get(), out.data(), &n, plain.data(), static_cast<int>(plain.size())));
  check(EVP_EncryptFinal_ex(c.get(), out.data() + n, &rest));
  out.resize(static_cast<std::size_t>(n + rest));
  return out;
}

}  // namespace nebula::photon
