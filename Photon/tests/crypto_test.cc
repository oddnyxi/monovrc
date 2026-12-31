// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include "base/crypto.h"
#include "photon/error.h"
#include "photon/key_exchange.h"

using namespace nebula;
using namespace nebula::photon;

TEST_CASE("encodings") {
  CHECK(base64(as_bytes("ab")) == "YWI=");
  CHECK(as_text(base64_decode("YWI=")) == "ab");
  CHECK(as_text(base64_decode("YWI")) == "ab");
  CHECK(sha256_hex("abc") == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
  CHECK(md5_hex("abc") == "900150983cd24fb0d6963f7d28e17f72");
  // RFC 4231, test case 2
  CHECK(hex(hmac_sha256(as_bytes("Jefe"), as_bytes("what do ya want for nothing?"))) ==
        "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843");
}

TEST_CASE("passwords hash the way the Node.js server hashed them") {
  CHECK(hash_password("longenough1", "00112233445566778899aabbccddeeff") ==
        "140f957b6f8fbfe22352733aedef3f367c4c507079a9210d165bfab7b8f95db8");
}

TEST_CASE("key exchange: 96 byte keys, and dishonest ones are refused") {
  for (int i = 0; i < 300; ++i) {
    Buffer theirs = random_bytes(96);
    theirs[0] &= 0x7f;
    const auto k = KeyExchange::answer(theirs);
    CHECK(k.public_key.size() == 96);
    CHECK(k.secret.size() <= 96);
  }
  Buffer bad(96);
  CHECK_THROWS_AS(KeyExchange::answer(bad), ProtocolError);
  bad[95] = 1;
  CHECK_THROWS_AS(KeyExchange::answer(bad), ProtocolError);
  CHECK_THROWS_AS(KeyExchange::answer(Buffer(96, 0xff)), ProtocolError);
  CHECK_THROWS_AS(KeyExchange::answer(Buffer(10)), ProtocolError);
}

TEST_CASE("only the right key and cipher decrypt") {
  const Buffer key = random_bytes(32), other = random_bytes(32), text = random_bytes(100);
  const Buffer secret = encrypt_cbc(key, text);
  CHECK(decrypt(Cipher::cbc, key, secret) == text);
  CHECK(decrypt(Cipher::cbc, other, secret) != text);
  CHECK_FALSE(decrypt(Cipher::gcm, key, secret).has_value());
  CHECK_FALSE(decrypt(Cipher::cbc, key, Buffer(15)).has_value());
}
