// SPDX-License-Identifier: GPL-3.0-only
#include "photon/protocol16.h"

#include <algorithm>
#include <format>
#include <memory>
#include <optional>

#include "photon/reader.h"
#include "photon/value.h"
#include "photon/writer.h"

namespace nebula::photon {
namespace {

constexpr std::size_t kHeader = 3;
constexpr int kMaxDepth = 32;
constexpr int kMaxDictDepth = 8;

void check_depth(int depth, int max = kMaxDepth) {
  if (depth > max) throw ProtocolError("nested too deeply");
}

/// Copies elements of `size` bytes each, reversing their byte order.
void swapped(Writer& w, Bytes data, std::size_t size) {
  Buffer b(data.begin(), data.end());
  for (std::size_t i = 0; i < b.size(); i += size)
    std::reverse(b.begin() + i, b.begin() + i + size);
  w.raw(b);
}

bool has_body(std::uint8_t type) {
  return type == 2 || type == 3 || type == 4 || type == 6 || type == 7;
}
bool is_answer(std::uint8_t type) {
  return type == 3 || type == 7;
}

// V16 to V18

struct Part {
  char letter = 0;  // 0: every value carries its own type
  std::unique_ptr<std::pair<Part, Part>> nested;
};
using Types = std::pair<Part, Part>;

class Upgrade {
 public:
  Upgrade(Reader& r, Writer& w) : r_(r), w_(w) {}

  void read(int depth = 0) { value(letter(), depth, true); }

  Buffer message(Bytes b) {
    const std::uint8_t type = b[1] & 0x7f;
    w_.raw(b.first(kHeader));
    if (is_answer(type)) {
      swapped(w_, r_.take(2), 2);
      read();
    }
    const std::uint16_t n = r_.done() ? 0 : r_.be<std::uint16_t>();
    if (n > 255) throw ProtocolError("too many values");
    w_.u8(static_cast<std::uint8_t>(n));
    for (int i = 0; i < n; ++i) {
      w_.u8(r_.u8());
      read();
    }
    if (!r_.done()) throw ProtocolError("trailing bytes");
    return w_.take();
  }

 private:
  char letter() { return static_cast<char>(r_.u8()); }

  std::uint32_t fits(std::uint32_t n, std::size_t least) const {
    if (n * least > r_.left()) throw ProtocolError("count exceeds data");
    return n;
  }
  std::uint32_t short_count(std::size_t least = 1) { return fits(r_.be<std::uint16_t>(), least); }
  std::uint32_t long_count(std::size_t least = 1) {
    const auto n = r_.be<std::int32_t>();
    if (n < 0) throw ProtocolError("count exceeds data");
    return fits(static_cast<std::uint32_t>(n), least);
  }
  void text() {
    const Bytes s = r_.take(short_count());
    w_.varint(s.size()).raw(s);
  }

  static std::uint8_t code_of(char c) {
    switch (c) {
      case 'b':
        return type::kByte;
      case 'k':
        return type::kShort;
      case 'i':
        return type::kInt;
      case 'l':
        return type::kLong;
      case 'f':
        return type::kFloat;
      case 'd':
        return type::kDouble;
      case 'o':
        return type::kBoolean;
      case 's':
        return type::kString;
      case 'x':
        return type::kBytes;
      case 'h':
        return type::kHash;
      case 'z':
        return type::kObjects;
      case 'c':
        return type::kCustom;
      case 'D':
        return type::kDict;
      case 'a':
        return type::kStrings;
      case 'n':
        return type::kInts;
      default:
        throw ProtocolError("unsupported type");
    }
  }

  /// typed: write the type byte too. Typed lists state it once for all elements.
  void value(char c, int depth, bool typed) {
    check_depth(depth);
    if (c == '*' || c == '\0') {
      if (typed) w_.null();
      return;
    }
    if (c == 'y') return array(depth, typed);
    if (c == 'o') {
      const bool v = r_.u8() != 0;
      if (typed) {
        w_.boolean(v);
      } else {
        w_.u8(v);
      }
      return;
    }
    if (typed) {
      w_.u8(code_of(c));
    } else {
      code_of(c);
    }
    switch (c) {
      case 'b':
        w_.u8(r_.u8());
        return;
      case 'k':
        return swapped(w_, r_.take(2), 2);
      case 'i':
        w_.int_body(r_.be<std::int32_t>());
        return;
      case 'l':
        return long_body(r_.be<std::int64_t>());
      case 'f':
        return swapped(w_, r_.take(4), 4);
      case 'd':
        return swapped(w_, r_.take(8), 8);
      case 's':
        return text();
      case 'x': {
        const Bytes b = r_.take(long_count());
        w_.varint(b.size()).raw(b);
        return;
      }
      case 'n': {
        const auto n = long_count(4);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) w_.int_body(r_.be<std::int32_t>());
        return;
      }
      case 'a': {
        const auto n = short_count(2);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) text();
        return;
      }
      case 'z': {
        const auto n = short_count();
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) read(depth + 1);
        return;
      }
      case 'h': {
        const auto n = short_count(2);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n * 2; ++i) read(depth + 1);
        return;
      }
      case 'c': {
        w_.u8(r_.u8());
        return text();
      }
      case 'D': {
        const Types types = dict_types(0);
        dict_head(types);
        return dict_rest(types, depth);
      }
      default:
        return;
    }
  }

  void long_body(std::int64_t v) {
    w_.varint(static_cast<std::uint64_t>(v) << 1 ^ static_cast<std::uint64_t>(v >> 63));
  }

  void array(int depth, bool typed) {
    check_depth(depth);
    const std::uint32_t n = r_.be<std::uint16_t>();
    const char c = letter();
    const auto head = [&](std::uint8_t code) {
      if (typed) w_.u8(code);
    };
    switch (c) {
      case 'o': {
        fits(n, 1);
        std::vector<bool> v(n);
        for (std::uint32_t i = 0; i < n; ++i) v[i] = r_.u8() != 0;
        w_.booleans(v);
        return;
      }
      case 'b':
        head(type::kBytes);
        w_.varint(n).raw(r_.take(n));
        return;
      case 'k':
      case 'f':
      case 'd': {
        const std::size_t size = c == 'k' ? 2 : c == 'f' ? 4 : 8;
        fits(n, size);
        head(c == 'k' ? type::kShorts : c == 'f' ? type::kFloats : type::kDoubles);
        w_.varint(n);
        return swapped(w_, r_.take(n * size), size);
      }
      case 'i':
        fits(n, 4);
        head(type::kInts);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) w_.int_body(r_.be<std::int32_t>());
        return;
      case 'l':
        fits(n, 8);
        head(type::kLongs);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) long_body(r_.be<std::int64_t>());
        return;
      case 's':
        fits(n, 2);
        head(type::kStrings);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) text();
        return;
      case 'c': {
        const std::uint8_t code = r_.u8();
        fits(n, 2);
        head(type::kCustoms);
        w_.varint(n).u8(code);
        for (std::uint32_t i = 0; i < n; ++i) text();
        return;
      }
      case 'h':
        fits(n, 2);
        head(type::kHashes);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) value('h', depth + 1, false);
        return;
      case 'D': {
        const Types types = dict_types(0);
        fits(n, 2);
        head(type::kDicts);
        dict_head(types);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) dict_rest(types, depth + 1);
        return;
      }
      case 'x':
      case 'n':
      case 'a':
      case 'z':
      case 'y':
        fits(n, 2);
        head(type::kArrays);
        w_.varint(n);
        for (std::uint32_t i = 0; i < n; ++i) value(c, depth + 1, true);
        return;
      default:
        throw ProtocolError("unsupported array");
    }
  }

  Types dict_types(int depth) {
    check_depth(depth, kMaxDictDepth);
    const auto one = [&] {
      Part p{letter(), nullptr};
      if (p.letter == '*') p.letter = 0;
      if (p.letter == 'D') {
        p.nested = std::make_unique<Types>(dict_types(depth + 1));
      } else if (p.letter) {
        code_of(p.letter);
      }
      return p;
    };
    Part key = one();
    return {std::move(key), one()};
  }
  void dict_head(const Types& types) {
    for (const Part* p : {&types.first, &types.second}) {
      w_.u8(p->letter ? code_of(p->letter) : 0);
      if (p->nested) dict_head(*p->nested);
    }
  }
  void dict_rest(const Types& types, int depth) {
    check_depth(depth);
    const auto n = short_count();
    w_.varint(n);
    for (std::uint32_t i = 0; i < n; ++i) {
      for (const Part* p : {&types.first, &types.second}) {
        if (!p->letter) {
          read(depth + 1);
        } else if (p->nested) {
          dict_rest(*p->nested, depth + 1);
        } else {
          value(p->letter, depth + 1, false);
        }
      }
    }
  }

  Reader& r_;
  Writer& w_;
};

// V18 to V16

struct Part18 {
  std::uint8_t type = 0;
  std::unique_ptr<std::pair<Part18, Part18>> nested;
};
using Types18 = std::pair<Part18, Part18>;

class Downgrade {
 public:
  explicit Downgrade(Reader& r) : r_(r) {}

  Buffer message(Bytes b) {
    const std::uint8_t type = b[1] & 0x7f;
    Writer w;
    w.raw(b.first(kHeader));
    if (is_answer(type)) {
      swapped(w, r_.take(2), 2);
      read(w, 0);
    }
    const std::uint8_t n = r_.done() ? 0 : r_.u8();
    be16(w, n);
    for (int i = 0; i < n; ++i) {
      w.u8(r_.u8());
      read(w, 0);
    }
    return w.take();
  }

 private:
  static void be16(Writer& w, std::size_t n) {
    if (n > 0xffff) throw ProtocolError("too long for this protocol");
    w.u8(static_cast<std::uint8_t>(n >> 8)).u8(static_cast<std::uint8_t>(n));
  }
  static void be32(Writer& w, std::uint32_t v) {
    std::uint8_t b[4];
    store_be32(b, v);
    w.raw(b);
  }
  static void be64(Writer& w, std::int64_t v) {
    be32(w, static_cast<std::uint32_t>(static_cast<std::uint64_t>(v) >> 32));
    be32(w, static_cast<std::uint32_t>(v));
  }
  void text(Writer& w) {
    const Bytes s = r_.take(r_.count());
    be16(w, s.size());
    w.raw(s);
  }

  void read(Writer& w, int depth) {
    Writer inner;
    const char c = body(inner, r_.u8(), depth);
    w.u8(static_cast<std::uint8_t>(c)).raw(inner.data());
  }

  std::optional<std::int32_t> int_value(std::uint8_t t) {
    switch (t) {
      case type::kInt:
        return r_.int32();
      case 0x1e:
        return 0;
      case 0x0b:
        return r_.u8();
      case 0x0c:
        return -r_.u8();
      case 0x0d:
        return r_.le<std::uint16_t>();
      case 0x0e:
        return -r_.le<std::uint16_t>();
      default:
        return std::nullopt;
    }
  }
  std::optional<std::int64_t> long_value(std::uint8_t t) {
    switch (t) {
      case type::kLong:
        return r_.int64();
      case 0x1f:
        return 0;
      case 0x0f:
        return r_.u8();
      case 0x10:
        return -r_.u8();
      case 0x11:
        return r_.le<std::uint16_t>();
      case 0x12:
        return -r_.le<std::uint16_t>();
      default:
        return std::nullopt;
    }
  }

  void array_head(Writer& w, std::size_t n, char c) {
    be16(w, n);
    w.u8(static_cast<std::uint8_t>(c));
  }
  char zeros(Writer& w, int n, char c) {
    for (int i = 0; i < n; ++i) w.u8(0);
    return c;
  }
  char number_array(Writer& w, char c, std::size_t size) {
    const auto n = r_.count(size);
    array_head(w, n, c);
    swapped(w, r_.take(n * size), size);
    return 'y';
  }

  /// Writes one value without its letter, and returns the letter.
  char body(Writer& w, std::uint8_t t, int depth) {
    check_depth(depth);
    if ((t & 0x80) && t < 0xe5) {
      w.u8(t & 0x7f);
      text(w);
      return 'c';
    }
    if (const auto v = int_value(t)) {
      be32(w, static_cast<std::uint32_t>(*v));
      return 'i';
    }
    if (const auto v = long_value(t)) {
      be64(w, *v);
      return 'l';
    }
    switch (t) {
      case type::kNull:
        return '*';
      case type::kBoolean:
        w.u8(r_.u8() ? 1 : 0);
        return 'o';
      case type::kFalse:
        w.u8(0);
        return 'o';
      case type::kTrue:
        w.u8(1);
        return 'o';
      case type::kByte:
        w.u8(r_.u8());
        return 'b';
      case type::kByteZero:
        return zeros(w, 1, 'b');
      case type::kShort:
        swapped(w, r_.take(2), 2);
        return 'k';
      case 0x1d:
        return zeros(w, 2, 'k');
      case type::kFloat:
        swapped(w, r_.take(4), 4);
        return 'f';
      case 0x20:
        return zeros(w, 4, 'f');
      case type::kDouble:
        swapped(w, r_.take(8), 8);
        return 'd';
      case 0x21:
        return zeros(w, 8, 'd');
      case type::kString:
        text(w);
        return 's';
      case type::kCustom:
        w.u8(r_.u8());
        text(w);
        return 'c';
      case type::kDict: {
        const Types18 types = dict_types(0);
        dict_head(w, types);
        dict_rest(w, types, depth);
        return 'D';
      }
      case type::kHash:
        hash(w, depth);
        return 'h';
      case type::kObjects: {
        const auto n = r_.count();
        be16(w, n);
        for (std::uint32_t i = 0; i < n; ++i) read(w, depth + 1);
        return 'z';
      }
      case type::kBytes: {
        const Bytes b = r_.take(r_.count());
        be32(w, static_cast<std::uint32_t>(b.size()));
        w.raw(b);
        return 'x';
      }
      case type::kStrings: {
        const auto n = r_.count();
        be16(w, n);
        for (std::uint32_t i = 0; i < n; ++i) text(w);
        return 'a';
      }
      case type::kInts: {
        const auto n = r_.count();
        be32(w, n);
        for (std::uint32_t i = 0; i < n; ++i) be32(w, static_cast<std::uint32_t>(r_.int32()));
        return 'n';
      }
      case type::kBooleans: {
        const auto n = r_.varint32();
        const Bytes bits = r_.take((std::size_t{n} + 7) / 8);
        array_head(w, n, 'o');
        for (std::uint32_t i = 0; i < n; ++i) w.u8(bits[i / 8] >> (i % 8) & 1);
        return 'y';
      }
      case type::kShorts:
        return number_array(w, 'k', 2);
      case type::kFloats:
        return number_array(w, 'f', 4);
      case type::kDoubles:
        return number_array(w, 'd', 8);
      case type::kLongs: {
        const auto n = r_.count();
        array_head(w, n, 'l');
        for (std::uint32_t i = 0; i < n; ++i) be64(w, r_.int64());
        return 'y';
      }
      case type::kCustoms: {
        const auto n = r_.count();
        array_head(w, n, 'c');
        w.u8(r_.u8());
        for (std::uint32_t i = 0; i < n; ++i) text(w);
        return 'y';
      }
      case type::kDicts: {
        const Types18 types = dict_types(0);
        const auto n = r_.count();
        array_head(w, n, 'D');
        dict_head(w, types);
        for (std::uint32_t i = 0; i < n; ++i) dict_rest(w, types, depth + 1);
        return 'y';
      }
      case type::kHashes: {
        const auto n = r_.count();
        array_head(w, n, 'h');
        for (std::uint32_t i = 0; i < n; ++i) hash(w, depth + 1);
        return 'y';
      }
      case type::kArrays:
        return arrays(w, depth);
      default:
        throw ProtocolError(std::format("unsupported type 0x{:x}", t));
    }
  }

  void hash(Writer& w, int depth) {
    check_depth(depth);
    const auto n = r_.count(2);
    be16(w, n);
    for (std::uint32_t i = 0; i < n * 2; ++i) read(w, depth + 1);
  }

  // Arrays of arrays: V16 needs one letter for all of them; otherwise it is a list of objects.
  char arrays(Writer& w, int depth) {
    const auto n = r_.count();
    std::vector<std::pair<char, Buffer>> items;
    items.reserve(n);
    for (std::uint32_t i = 0; i < n; ++i) {
      Writer item;
      const char c = body(item, r_.u8(), depth + 1);
      items.emplace_back(c, item.take());
    }
    const char first = items.empty() ? 'z' : items.front().first;
    const bool alike =
        std::ranges::all_of(items, [&](const auto& item) { return item.first == first; });
    if (alike) {
      array_head(w, n, first);
    } else {
      be16(w, n);
    }
    for (const auto& [c, data] : items) {
      if (!alike) w.u8(static_cast<std::uint8_t>(c));
      w.raw(data);
    }
    return alike ? 'y' : 'z';
  }

  Types18 dict_types(int depth) {
    check_depth(depth, kMaxDictDepth);
    const auto one = [&] {
      Part18 p{r_.u8(), nullptr};
      if (p.type == type::kDict) p.nested = std::make_unique<Types18>(dict_types(depth + 1));
      return p;
    };
    Part18 key = one();
    return {std::move(key), one()};
  }
  static char letter_of(std::uint8_t t) {
    switch (Value(t, {}, {}).kind()) {
      case Kind::boolean:
        return 'o';
      case Kind::byte:
        return 'b';
      case Kind::short_:
        return 'k';
      case Kind::int_:
        return 'i';
      case Kind::long_:
        return 'l';
      case Kind::float_:
        return 'f';
      case Kind::double_:
        return 'd';
      case Kind::string:
        return 's';
      case Kind::bytes:
        return 'x';
      case Kind::hash:
        return 'h';
      case Kind::objects:
        return 'z';
      case Kind::custom:
        return 'c';
      case Kind::strings:
        return 'a';
      case Kind::ints:
        return 'n';
      default:
        return '\0';
    }
  }
  void dict_head(Writer& w, const Types18& types) {
    for (const Part18* p : {&types.first, &types.second}) {
      if (p->nested) {
        w.u8('D');
        dict_head(w, *p->nested);
      } else {
        w.u8(p->type ? static_cast<std::uint8_t>(letter_of(p->type)) : 0);
      }
    }
  }
  void dict_rest(Writer& w, const Types18& types, int depth) {
    check_depth(depth);
    const auto n = r_.count();
    be16(w, n);
    for (std::uint32_t i = 0; i < n; ++i) {
      for (const Part18* p : {&types.first, &types.second}) {
        if (!p->type) {
          read(w, depth + 1);
        } else if (p->nested) {
          dict_rest(w, *p->nested, depth + 1);
        } else if (letter_of(p->type)) {
          body(w, p->type, depth + 1);
        } else {
          read_untyped(w, p->type, depth + 1);
        }
      }
    }
  }
  // Types without a V16 letter (short[] and others): each value carries its own type.
  void read_untyped(Writer& w, std::uint8_t t, int depth) {
    Writer inner;
    const char c = body(inner, t, depth);
    w.u8(static_cast<std::uint8_t>(c)).raw(inner.data());
  }

  Reader& r_;
};

}  // namespace

Buffer to_v18(Bytes message) {
  if (message.size() < 2) throw ProtocolError("truncated value");
  if (!has_body(message[1] & 0x7f)) return Buffer(message.begin(), message.end());
  if (message.size() < kHeader) throw ProtocolError("truncated value");
  Reader r(message, kHeader);
  Writer w;
  return Upgrade(r, w).message(message);
}

Buffer to_v16(Bytes message) {
  if (message.size() < 2) throw ProtocolError("truncated value");
  if (!has_body(message[1] & 0x7f)) return Buffer(message.begin(), message.end());
  if (message.size() < kHeader) throw ProtocolError("truncated value");
  Reader r(message, kHeader);
  return Downgrade(r).message(message);
}

}  // namespace nebula::photon
