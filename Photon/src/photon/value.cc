// SPDX-License-Identifier: GPL-3.0-only
#include "photon/value.h"

#include <cmath>
#include <format>
#include <memory>

#include "base/crypto.h"

namespace nebula::photon {
namespace {

constexpr int kMaxDepth = 32;
constexpr int kMaxDictDepth = 8;

bool is_custom(std::uint8_t t) {
  return (t & 0x80) != 0 && t < 0xe5;
}

struct DictPart {
  std::uint8_t type = 0;  // 0: every value carries its own type
  std::unique_ptr<std::pair<DictPart, DictPart>> nested;
};
using DictTypes = std::pair<DictPart, DictPart>;

DictTypes read_dict_types(Reader& r, int depth = 0) {
  if (depth > kMaxDictDepth) throw ProtocolError("nested too deeply");
  const auto part = [&] {
    DictPart p{r.u8(), nullptr};
    if (p.type == type::kDict)
      p.nested = std::make_unique<DictTypes>(read_dict_types(r, depth + 1));
    return p;
  };
  DictPart key = part();
  return {std::move(key), part()};
}

// Walks over values without copying. With kCheck it also validates every number.
template <bool kCheck>
class Walker {
 public:
  explicit Walker(Reader& r) : r_(r) {}
  bool ok() const { return ok_; }

  void value(int depth) { body(r_.u8(), depth); }

  void body(std::uint8_t t, int depth) {
    if (depth > kMaxDepth) throw ProtocolError("nested too deeply");
    if (is_custom(t)) return custom(t & 0x7f);
    switch (t) {
      case type::kNull:
      case type::kFalse:
      case type::kTrue:
      case 0x1d:
      case 0x1e:
      case 0x1f:
      case 0x20:
      case 0x21:
      case type::kByteZero:
        return;
      case type::kBoolean:
      case type::kByte:
      case 0x0b:
      case 0x0c:
      case 0x0f:
      case 0x10:
        r_.u8();
        return;
      case type::kShort:
      case 0x0d:
      case 0x0e:
      case 0x11:
      case 0x12:
        r_.take(2);
        return;
      case type::kFloat:
        return numbers<float>(1);
      case type::kDouble:
        return numbers<double>(1);
      case type::kString:
      case type::kBytes:
        r_.take(r_.count());
        return;
      case type::kInt:
        r_.varint32();
        return;
      case type::kLong:
        r_.varint(10);
        return;
      case type::kCustom:
        return custom(r_.u8());
      case type::kDict:
        return dict(read_dict_types(r_), depth);
      case type::kHash:
        return hash(depth);
      case type::kObjects:
      case type::kArrays:
        for (auto n = r_.count(); n; --n) value(depth + 1);
        return;
      case type::kBooleans:
        r_.take((std::size_t{r_.varint32()} + 7) / 8);
        return;
      case type::kShorts:
        r_.take(std::size_t{r_.count(2)} * 2);
        return;
      case type::kFloats:
        return numbers<float>(r_.count(4));
      case type::kDoubles:
        return numbers<double>(r_.count(8));
      case type::kStrings:
        for (auto n = r_.count(); n; --n) r_.take(r_.count());
        return;
      case type::kInts:
        for (auto n = r_.count(); n; --n) r_.varint32();
        return;
      case type::kLongs:
        for (auto n = r_.count(); n; --n) r_.varint(10);
        return;
      case type::kCustoms: {
        const auto n = r_.count();
        const auto code = r_.u8();
        for (std::uint32_t i = 0; i < n; ++i) custom(code);
        return;
      }
      case type::kDicts: {
        const DictTypes types = read_dict_types(r_);
        for (auto n = r_.count(); n; --n) dict(types, depth + 1);
        return;
      }
      case type::kHashes:
        for (auto n = r_.count(); n; --n) hash(depth);
        return;
      default:
        throw ProtocolError(std::format("unsupported type 0x{:x}", t));
    }
  }

  void dict(const DictTypes& types, int depth) {
    if (depth > kMaxDepth) throw ProtocolError("nested too deeply");
    // count() keeps pairs of zero-sized values from requesting billions of steps.
    for (auto n = r_.count(); n; --n) {
      part(types.first, depth);
      part(types.second, depth);
    }
  }
  void part(const DictPart& p, int depth) {
    if (p.type == 0) return value(depth + 1);
    if (p.nested) return dict(*p.nested, depth + 1);
    body(p.type, depth + 1);
  }

 private:
  void hash(int depth) {
    for (auto n = r_.count(2); n; --n) {
      value(depth + 1);
      value(depth + 1);
    }
  }
  void custom(std::uint8_t code) {
    const Bytes data = r_.take(r_.count());
    if constexpr (kCheck) {
      const std::size_t floats = code == kVector3      ? 3
                                 : code == kQuaternion ? 4
                                 : code == kVector2    ? 2
                                                       : 0;
      if (floats && !vector_ok(data, floats)) ok_ = false;
    }
  }
  template <class T>
  void numbers(std::size_t n) {
    const Bytes data = r_.take(n * sizeof(T));
    if constexpr (kCheck) {
      for (std::size_t i = 0; i < n; ++i) {
        if (!std::isfinite(load_le<T>(data.data() + i * sizeof(T)))) ok_ = false;
      }
    }
  }

  Reader& r_;
  bool ok_ = true;
};

}  // namespace

Value Value::read_body(Reader& r, std::uint8_t t, int depth) {
  const std::size_t start = r.position();
  Walker<false>(r).body(t, depth);
  return {t, r.since(start), {}};
}

Value Value::read(Reader& r, int depth) {
  const std::size_t start = r.position();
  const std::uint8_t t = r.u8();
  Value v = read_body(r, t, depth);
  v.raw_ = r.since(start);
  return v;
}

Value Value::read(Bytes b) {
  Reader r(b);
  return read(r);
}

Kind Value::kind() const {
  if (is_custom(type_)) return Kind::custom;
  switch (type_) {
    case type::kBoolean:
    case type::kFalse:
    case type::kTrue:
      return Kind::boolean;
    case type::kByte:
    case type::kByteZero:
      return Kind::byte;
    case type::kShort:
    case 0x1d:
      return Kind::short_;
    case type::kFloat:
    case 0x20:
      return Kind::float_;
    case type::kDouble:
    case 0x21:
      return Kind::double_;
    case type::kString:
      return Kind::string;
    case type::kInt:
    case 0x1e:
    case 0x0b:
    case 0x0c:
    case 0x0d:
    case 0x0e:
      return Kind::int_;
    case type::kLong:
    case 0x1f:
    case 0x0f:
    case 0x10:
    case 0x11:
    case 0x12:
      return Kind::long_;
    case type::kCustom:
      return Kind::custom;
    case type::kDict:
      return Kind::dict;
    case type::kHash:
      return Kind::hash;
    case type::kObjects:
      return Kind::objects;
    case type::kArrays:
      return Kind::arrays;
    case type::kBooleans:
      return Kind::booleans;
    case type::kBytes:
      return Kind::bytes;
    case type::kShorts:
      return Kind::shorts;
    case type::kFloats:
      return Kind::floats;
    case type::kDoubles:
      return Kind::doubles;
    case type::kStrings:
      return Kind::strings;
    case type::kInts:
      return Kind::ints;
    case type::kLongs:
      return Kind::longs;
    case type::kCustoms:
      return Kind::customs;
    case type::kDicts:
      return Kind::dicts;
    case type::kHashes:
      return Kind::hashes;
    default:
      return Kind::null;
  }
}

std::optional<std::int32_t> Value::integer() const {
  Reader r(body_);
  switch (type_) {
    case type::kByte:
    case 0x0b:
      return r.u8();
    case type::kByteZero:
    case 0x1d:
    case 0x1e:
      return 0;
    case type::kShort:
      return r.le<std::int16_t>();
    case type::kInt:
      return r.int32();
    case 0x0c:
      return -r.u8();
    case 0x0d:
      return r.le<std::uint16_t>();
    case 0x0e:
      return -r.le<std::uint16_t>();
    default:
      return std::nullopt;
  }
}

std::optional<bool> Value::boolean() const {
  switch (type_) {
    case type::kBoolean:
      return body_[0] != 0;
    case type::kFalse:
      return false;
    case type::kTrue:
      return true;
    default:
      return std::nullopt;
  }
}

std::optional<std::string_view> Value::string() const {
  if (type_ != type::kString) return std::nullopt;
  Reader r(body_);
  return as_text(r.take(r.count()));
}

std::optional<Bytes> Value::bytes() const {
  if (type_ != type::kBytes) return std::nullopt;
  Reader r(body_);
  return r.take(r.count());
}

std::optional<Custom> Value::custom() const {
  Reader r(body_);
  if (is_custom(type_)) return Custom{static_cast<std::uint8_t>(type_ & 0x7f), r.take(r.count())};
  if (type_ != type::kCustom) return std::nullopt;
  const std::uint8_t code = r.u8();
  return Custom{code, r.take(r.count())};
}

std::vector<std::int32_t> Value::ints() const {
  std::vector<std::int32_t> out;
  if (type_ != type::kInts) return out;
  Reader r(body_);
  out.resize(r.count());
  for (auto& v : out) v = r.int32();
  return out;
}

std::vector<std::string_view> Value::strings() const {
  std::vector<std::string_view> out;
  if (type_ != type::kStrings) return out;
  Reader r(body_);
  out.resize(r.count());
  for (auto& v : out) v = as_text(r.take(r.count()));
  return out;
}

std::vector<Value::Entry> Value::entries() const {
  std::vector<Entry> out;
  Reader r(body_);
  if (type_ == type::kHash) {
    const auto n = r.count(2);
    out.reserve(n);
    for (std::uint32_t i = 0; i < n; ++i) {
      Value k = read(r, 1);
      out.emplace_back(k, read(r, 1));
    }
  } else if (type_ == type::kDict) {
    const DictTypes types = read_dict_types(r);
    const auto part = [&](const DictPart& p) {
      if (p.type == 0) return read(r, 1);
      const std::size_t start = r.position();
      if (p.nested) {
        // A nested typed dictionary: its types were given outside, so only its extent is known.
        Walker<false>(r).part(p, 1);
        return Value(type::kNull, {}, r.since(start));
      }
      return read_body(r, p.type, 1);
    };
    for (auto n = r.count(); n; --n) {
      Value k = part(types.first);
      out.emplace_back(k, part(types.second));
    }
  }
  return out;
}

bool Value::numbers_ok() const {
  Reader r(body_);
  Walker<true> walker(r);
  walker.body(type_, 0);
  return walker.ok();
}

std::string Value::key() const {
  if (const auto s = string()) return "s:" + std::string(*s);
  if (const auto n = integer()) {
    const char* prefix = kind() == Kind::byte ? "b" : kind() == Kind::short_ ? "h" : "i";
    return std::format("{}:{}", prefix, *n);
  }
  if (const auto b = boolean()) return *b ? "true" : "false";
  return "raw:" + hex(raw_.empty() ? body_ : raw_);
}

bool vector_ok(Bytes data, std::size_t floats) {
  if (data.size() != floats * 4) return false;
  const auto special = [](std::uint32_t v) {
    return v == 0x7fc00000 || v == 0xffc00000 || v == 0x7f800000 || v == 0xff800000;
  };
  bool little = true, big = true;
  for (std::size_t i = 0; i < floats; ++i) {
    const std::uint8_t* p = data.data() + i * 4;
    if (special(load_le<std::uint32_t>(p)) || special(load_be32(p))) return false;
    little = little && std::isfinite(load_le<float>(p));
    big = big && std::isfinite(load_be<float>(p));
  }
  return little || big;
}

}  // namespace nebula::photon
