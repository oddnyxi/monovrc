'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// GpBinaryV16, the format Photon used before V18: big-endian, letters for types. A game states in its first
// message which one it speaks (1.6 or 1.8). The server only handles V18 internally: messages from older games
// are converted to V18 on arrival, and messages to them are converted back.
//
// Written from the public description of the format. Tested against itself and V18, not against an old game.
const { Reader, w, varint, KIND, isCustom } = require('./codec');

const HEADER = 3;
const DEEP = 32;
const u16 = n => {
  if (n > 0xffff) throw new RangeError('too long for this protocol');
  const b = Buffer.alloc(2);
  b.writeUInt16BE(n);
  return b;
};
const i32 = n => {
  const b = Buffer.alloc(4);
  b.writeInt32BE(n);
  return b;
};
const T = (t, ...rest) => Buffer.concat([Buffer.from([t]), ...rest]);
const c = s => s.charCodeAt(0);
const swap = (b, size) => {
  const o = Buffer.from(b);
  return size === 2 ? o.swap16() : size === 4 ? o.swap32() : o.swap64();
};

const BODY = {
  b: 3,
  k: 4,
  i: 9,
  l: 0x0a,
  f: 5,
  d: 6,
  o: 2,
  s: 7,
  x: 0x43,
  h: 0x15,
  z: 0x17,
  c: 0x13,
  D: 0x14,
  a: 0x47,
  n: 0x49,
};
// A value without its type, as inside typed lists.
const cut = (t, v) => (t === 'o' ? Buffer.from([v[0] === 0x1c ? 1 : 0]) : v.subarray(1));
const count = (r, wide, least = 1) => {
  const n = wide ? r.take(4).readInt32BE(0) : r.take(2).readUInt16BE(0);
  if (n < 0 || n * least > r.b.length - r.o) throw new RangeError('count exceeds data');
  return n;
};
const many = (n, f) => {
  const a = [];
  for (let i = 0; i < n; i++) a.push(f(i));
  return a;
};
const letter = r => String.fromCharCode(r.u8());

// Dictionary<key, value>: both types are stated once. Nothing or * means that each value carries its own.
function dictTypes(r, deep) {
  const one = () => {
    const t = letter(r);
    if (t === '\0' || t === '*') return { t: '' };
    if (t === 'D') return { t, sub: dictTypes(r, deep + 1) };
    if (!BODY[t]) throw new RangeError(`unsupported type ${t}`);
    return { t };
  };
  if (deep > 8) throw new RangeError('nested too deeply');
  return { k: one(), v: one() };
}
const dictHead = h =>
  Buffer.concat(
    [h.k, h.v].map(x =>
      x.t === ''
        ? Buffer.from([0])
        : x.sub
          ? Buffer.concat([Buffer.from([0x14]), dictHead(x.sub)])
          : Buffer.from([BODY[x.t]]),
    ),
  );
function dictRest(r, h, deep) {
  const one = x =>
    x.t === '' ? read(r, deep + 1) : x.sub ? dictRest(r, x.sub, deep + 1) : cut(x.t, value(r, x.t, deep + 1));
  const n = count(r);
  return Buffer.concat([varint(n), ...many(n, () => Buffer.concat([one(h.k), one(h.v)]))]);
}

function value(r, t, deep) {
  if (deep > DEEP) throw new RangeError('nested too deeply');
  switch (t) {
    case '*':
    case '\0':
      return w.nil();
    case 'b':
      return w.byte(r.u8());
    case 'o':
      return w.bool(r.u8() !== 0);
    case 'k':
      return T(4, swap(r.take(2), 2));
    case 'i':
      return w.int(r.take(4).readInt32BE(0));
    case 'l':
      return w.long(r.take(8).readBigInt64BE(0));
    case 'f':
      return T(5, swap(r.take(4), 4));
    case 'd':
      return T(6, swap(r.take(8), 8));
    case 's':
      return T(7, text(r));
    case 'x':
      return w.bytes(r.take(count(r, true)));
    case 'n': {
      const n = count(r, true, 4);
      return w.ints(many(n, () => r.take(4).readInt32BE(0)));
    }
    case 'a': {
      const n = count(r, false, 2);
      return T(0x47, varint(n), ...many(n, () => text(r)));
    }
    case 'z': {
      const n = count(r);
      return w.objs(many(n, () => read(r, deep + 1)));
    }
    case 'h': {
      const n = count(r, false, 2);
      return w.hash(many(n, () => [read(r, deep + 1), read(r, deep + 1)]));
    }
    case 'c': {
      const code = r.u8();
      return w.custom(code, r.take(count(r)));
    }
    case 'D': {
      const h = dictTypes(r, 0);
      return T(0x14, dictHead(h), dictRest(r, h, deep));
    }
    case 'y':
      return array(r, deep);
    default:
      throw new RangeError(`unsupported type 0x${t.charCodeAt(0).toString(16)}`);
  }
}
const text = r => {
  const s = r.take(count(r));
  return Buffer.concat([varint(s.length), s]);
};
function array(r, deep) {
  const n = r.take(2).readUInt16BE(0);
  const t = letter(r);
  const fits = size => {
    if (n * size > r.b.length - r.o) throw new RangeError('count exceeds data');
  };
  switch (t) {
    case 'o':
      fits(1);
      return w.bools(many(n, () => r.u8() !== 0));
    case 'b':
      return w.bytes(r.take(n));
    case 'k':
      fits(2);
      return T(0x44, varint(n), swap(r.take(n * 2), 2));
    case 'f':
      fits(4);
      return T(0x45, varint(n), swap(r.take(n * 4), 4));
    case 'd':
      fits(8);
      return T(0x46, varint(n), swap(r.take(n * 8), 8));
    case 'i':
      fits(4);
      return w.ints(many(n, () => r.take(4).readInt32BE(0)));
    case 'l':
      fits(8);
      return T(0x4a, varint(n), ...many(n, () => w.long(r.take(8).readBigInt64BE(0)).subarray(1)));
    case 's':
      fits(2);
      return T(0x47, varint(n), ...many(n, () => text(r)));
    case 'c': {
      const code = r.u8();
      fits(2);
      return T(
        0x53,
        varint(n),
        Buffer.from([code]),
        ...many(n, () => {
          const d = r.take(count(r));
          return Buffer.concat([varint(d.length), d]);
        }),
      );
    }
    case 'h':
      fits(2);
      return T(0x55, varint(n), ...many(n, () => value(r, 'h', deep + 1).subarray(1)));
    case 'D': {
      const h = dictTypes(r, 0);
      fits(2);
      return T(0x54, dictHead(h), varint(n), ...many(n, () => dictRest(r, h, deep + 1)));
    }
    case 'x':
    case 'n':
    case 'a':
    case 'z':
      fits(2);
      return T(0x40, varint(n), ...many(n, () => value(r, t, deep + 1)));
    case 'y':
      fits(3);
      return T(0x40, varint(n), ...many(n, () => array(r, deep + 1)));
    default:
      throw new RangeError(`unsupported array of 0x${t.charCodeAt(0).toString(16)}`);
  }
}
const read = (r, deep = 0) => value(r, letter(r), deep);

const LETTER = {
  bool: 'o',
  byte: 'b',
  short: 'k',
  int: 'i',
  long: 'l',
  float: 'f',
  double: 'd',
  string: 's',
  'byte[]': 'x',
  hash: 'h',
  'object[]': 'z',
  custom: 'c',
  dict: 'D',
  'string[]': 'a',
  'int[]': 'n',
};
const NUMBER = {
  9: r => r.int32(),
  0x1e: () => 0,
  0x0b: r => r.u8(),
  0x0c: r => -r.u8(),
  0x0d: r => r.take(2).readUInt16LE(0),
  0x0e: r => -r.take(2).readUInt16LE(0),
};
const zig = v => BigInt.asIntN(64, (v >> 1n) ^ -(v & 1n));
const LONG = {
  0x0a: r => zig(r.var(10)),
  0x1f: () => 0n,
  0x0f: r => BigInt(r.u8()),
  0x10: r => -BigInt(r.u8()),
  0x11: r => BigInt(r.take(2).readUInt16LE(0)),
  0x12: r => -BigInt(r.take(2).readUInt16LE(0)),
};
const i64 = v => {
  const b = Buffer.alloc(8);
  b.writeBigInt64BE(v);
  return b;
};
const words = r => {
  const s = r.take(r.count());
  return Buffer.concat([u16(s.length), s]);
};
function headBack(r, deep = 0) {
  if (deep > 8) throw new RangeError('nested too deeply');
  const one = () => {
    const t = r.u8();
    return t === 0x14 ? { t, sub: headBack(r, deep + 1) } : { t };
  };
  return { k: one(), v: one() };
}
const headOut = h =>
  Buffer.concat(
    [h.k, h.v].map(x =>
      x.t === 0
        ? Buffer.from([0])
        : x.sub
          ? Buffer.concat([Buffer.from('D'), headOut(x.sub)])
          : Buffer.from(LETTER[isCustom(x.t) ? 'custom' : KIND[x.t]] || '\0'),
    ),
  );
function restBack(r, h, deep) {
  const one = x =>
    x.t === 0 ? back(r, deep + 1) : x.sub ? restBack(r, x.sub, deep + 1) : bodyBack(r, x.t, deep + 1)[1];
  const n = r.count();
  return Buffer.concat([u16(n), ...many(n, () => Buffer.concat([one(h.k), one(h.v)]))]);
}

/** [letter, body] of one V18 value whose type has already been read. */
function bodyBack(r, t, deep) {
  if (deep > DEEP) throw new RangeError('nested too deeply');
  if (isCustom(t)) {
    const d = r.take(r.count());
    return ['c', Buffer.concat([Buffer.from([t & 0x7f]), u16(d.length), d])];
  }
  if (NUMBER[t]) return ['i', i32(NUMBER[t](r))];
  if (LONG[t]) return ['l', i64(LONG[t](r))];
  switch (t) {
    case 8:
      return ['*', Buffer.alloc(0)];
    case 2:
      return ['o', Buffer.from([r.u8() ? 1 : 0])];
    case 0x1b:
      return ['o', Buffer.from([0])];
    case 0x1c:
      return ['o', Buffer.from([1])];
    case 3:
      return ['b', r.take(1)];
    case 0x22:
      return ['b', Buffer.from([0])];
    case 4:
      return ['k', swap(r.take(2), 2)];
    case 0x1d:
      return ['k', Buffer.alloc(2)];
    case 5:
      return ['f', swap(r.take(4), 4)];
    case 0x20:
      return ['f', Buffer.alloc(4)];
    case 6:
      return ['d', swap(r.take(8), 8)];
    case 0x21:
      return ['d', Buffer.alloc(8)];
    case 7:
      return ['s', words(r)];
    case 0x13: {
      const code = r.u8();
      const d = r.take(r.count());
      return ['c', Buffer.concat([Buffer.from([code]), u16(d.length), d])];
    }
    case 0x14: {
      const h = headBack(r);
      return ['D', Buffer.concat([headOut(h), restBack(r, h, deep)])];
    }
    case 0x15: {
      const n = r.count(2);
      return ['h', Buffer.concat([u16(n), ...many(n * 2, () => back(r, deep + 1))])];
    }
    case 0x17: {
      const n = r.count();
      return ['z', Buffer.concat([u16(n), ...many(n, () => back(r, deep + 1))])];
    }
    case 0x43: {
      const d = r.take(r.count());
      return ['x', Buffer.concat([i32(d.length), d])];
    }
    case 0x47: {
      const n = r.count();
      return ['a', Buffer.concat([u16(n), ...many(n, () => words(r))])];
    }
    case 0x49: {
      const n = r.count();
      return ['n', Buffer.concat([i32(n), ...many(n, () => i32(r.int32()))])];
    }
    case 0x42: {
      const n = r.var32();
      const bits = r.take(Math.ceil(n / 8));
      return [
        'y',
        Buffer.concat([u16(n), Buffer.from('o'), Buffer.from(many(n, i => (bits[i >> 3] >> (i & 7)) & 1))]),
      ];
    }
    case 0x44:
    case 0x45:
    case 0x46: {
      const [l, size] = { 0x44: ['k', 2], 0x45: ['f', 4], 0x46: ['d', 8] }[t];
      const n = r.count(size);
      return ['y', Buffer.concat([u16(n), Buffer.from(l), swap(r.take(n * size), size)])];
    }
    case 0x4a: {
      const n = r.count();
      return ['y', Buffer.concat([u16(n), Buffer.from('l'), ...many(n, () => i64(zig(r.var(10))))])];
    }
    case 0x53: {
      const n = r.count();
      const code = r.u8();
      return [
        'y',
        Buffer.concat([
          u16(n),
          Buffer.from('c'),
          Buffer.from([code]),
          ...many(n, () => {
            const d = r.take(r.count());
            return Buffer.concat([u16(d.length), d]);
          }),
        ]),
      ];
    }
    case 0x54: {
      const h = headBack(r);
      const n = r.count();
      return [
        'y',
        Buffer.concat([u16(n), Buffer.from('D'), headOut(h), ...many(n, () => restBack(r, h, deep + 1))]),
      ];
    }
    case 0x55: {
      const n = r.count();
      return [
        'y',
        Buffer.concat([u16(n), Buffer.from('h'), ...many(n, () => bodyBack(r, 0x15, deep + 1)[1])]),
      ];
    }
    case 0x40: {
      const n = r.count();
      const l = many(n, () => bodyBack(r, r.u8(), deep + 1));
      const kind = l[0]?.[0] || 'z';
      if (l.some(x => x[0] !== kind)) return ['z', Buffer.concat([u16(n), ...l.map(([k, b]) => T(c(k), b))])];
      return ['y', Buffer.concat([u16(n), Buffer.from(kind), ...l.map(x => x[1])])];
    }
    default:
      throw new RangeError(`unsupported type 0x${t.toString(16)}`);
  }
}
const back = (r, deep = 0) => {
  const [t, b] = bodyBack(r, r.u8(), deep);
  return T(c(t), b);
};

// Whole messages: F3, type, code, (result and debug text), then numbered values.
const ANSWER = t => t === 3 || t === 7;
function toV18(b) {
  const type = b[1] & 0x7f;
  if (![2, 3, 4, 6, 7].includes(type)) return b;
  const r = new Reader(b, HEADER);
  const out = [b.subarray(0, HEADER)];
  if (ANSWER(type)) out.push(swap(r.take(2), 2), read(r));
  const n = r.o < b.length ? r.take(2).readUInt16BE(0) : 0;
  if (n > 255) throw new RangeError('too many values');
  out.push(Buffer.from([n]));
  for (let i = 0; i < n; i++) out.push(r.take(1), read(r));
  if (r.o !== b.length) throw new RangeError('trailing bytes');
  return Buffer.concat(out);
}
function toV16(b) {
  const type = b[1] & 0x7f;
  if (![2, 3, 4, 6, 7].includes(type)) return b;
  const r = new Reader(b, HEADER);
  const out = [b.subarray(0, HEADER)];
  if (ANSWER(type)) out.push(swap(r.take(2), 2), back(r));
  const n = r.o < b.length ? r.u8() : 0;
  out.push(u16(n));
  for (let i = 0; i < n; i++) out.push(r.take(1), back(r));
  return Buffer.concat(out);
}
module.exports = { toV18, toV16, valueToV18: b => read(new Reader(b)), valueToV16: b => back(new Reader(b)) };
