'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// GpBinaryV18 ("Protocol18") codec. Adapted from Segually/photon-server
// (GpBinaryV18.cs), GPL-3.0: https://github.com/Segually/photon-server
// Modified: ported to Node.js, bounds checked, and every decoded value keeps its
// original bytes, so relayed game data goes out exactly as it came in.
//
// The 2022 games speak this. Older ones speak V16, see v16.js.

class Reader {
  constructor(b, o = 0) {
    this.b = b;
    this.o = o;
  }
  need(n) {
    if (n < 0 || this.o + n > this.b.length) throw new RangeError('truncated value');
  }
  u8() {
    this.need(1);
    return this.b[this.o++];
  }
  take(n) {
    this.need(n);
    const s = this.b.subarray(this.o, this.o + n);
    this.o += n;
    return s;
  }
  var(maxBytes = 5) {
    let v = 0n;
    for (let i = 0; i < maxBytes; i++) {
      const x = this.u8();
      v |= BigInt(x & 0x7f) << BigInt(7 * i);
      if (!(x & 0x80)) return v;
    }
    throw new RangeError('compressed integer too long');
  }
  // The same for 32 bits, without BigInt: most of what a game sends is counts and small numbers.
  var32() {
    const { b } = this;
    let o = this.o;
    let x = b[o];
    if (x < 0x80) {
      this.o = o + 1;
      return x;
    }
    let v = 0;
    let m = 1;
    for (let i = 0; i < 5; i++) {
      if (o >= b.length) throw new RangeError('truncated value');
      x = b[o++];
      v += (x & 0x7f) * m;
      if (x < 0x80) {
        this.o = o;
        return v;
      }
      m *= 128;
    }
    throw new RangeError('compressed integer too long');
  }
  int32() {
    const v = this.var32();
    return ((v / 2) | 0) ^ -(v % 2);
  }
  // Every element takes at least minBytes, so a huge count is rejected up front.
  count(minBytes = 1) {
    const n = this.var32();
    if (n * minBytes > this.b.length - this.o) throw new RangeError('count exceeds data');
    return n;
  }
}
const zig = v => (v >> 1n) ^ -(v & 1n);

const KIND = {
  8: 'null',
  2: 'bool',
  0x1b: 'bool',
  0x1c: 'bool',
  3: 'byte',
  0x22: 'byte',
  4: 'short',
  0x1d: 'short',
  5: 'float',
  0x20: 'float',
  6: 'double',
  0x21: 'double',
  7: 'string',
  9: 'int',
  0x1e: 'int',
  0x0b: 'int',
  0x0c: 'int',
  0x0d: 'int',
  0x0e: 'int',
  0x0a: 'long',
  0x1f: 'long',
  0x0f: 'long',
  0x10: 'long',
  0x11: 'long',
  0x12: 'long',
  0x13: 'custom',
  0x14: 'dict',
  0x15: 'hash',
  0x17: 'object[]',
  0x40: 'array[]',
  0x42: 'bool[]',
  0x43: 'byte[]',
  0x44: 'short[]',
  0x45: 'float[]',
  0x46: 'double[]',
  0x47: 'string[]',
  0x49: 'int[]',
  0x4a: 'long[]',
  0x53: 'custom[]',
  0x54: 'dict[]',
  0x55: 'hash[]',
};
const isCustom = t => (t & 0x80) !== 0 && t < 0xe5;
const list = (n, f) => {
  const a = new Array(n);
  for (let i = 0; i < n; i++) a[i] = f();
  return a;
};

function dictHeader(r, depth = 0) {
  if (depth > 8) throw new RangeError('nested too deeply');
  const part = () => {
    const t = r.u8();
    return t === 0x14 ? { t, sub: dictHeader(r, depth + 1) } : { t };
  };
  return { k: part(), v: part() };
}
function dictBody(r, h, depth) {
  const one = p =>
    p.t === 0
      ? read(r, depth + 1)
      : p.sub
        ? { kind: 'dict', value: dictBody(r, p.sub, depth + 1) }
        : body(r, p.t, depth + 1);
  return list(r.count(), () => [one(h.k), one(h.v)]);
}

function body(r, t, depth) {
  if (depth > 32) throw new RangeError('nested too deeply');
  const kind = isCustom(t) ? 'custom' : KIND[t];
  if (!kind) throw new RangeError(`unsupported type 0x${t.toString(16)}`);
  const V = value => ({ kind, value });
  const string = () => r.take(r.count()).toString('utf8');
  if (isCustom(t)) return V({ code: t & 0x7f, data: r.take(r.count()) });
  switch (t) {
    case 8:
      return V(null);
    case 2:
      return V(r.u8() !== 0);
    case 0x1b:
      return V(false);
    case 0x1c:
      return V(true);
    case 3:
      return V(r.u8());
    case 0x22:
    case 0x1d:
    case 0x1e:
    case 0x20:
    case 0x21:
      return V(0);
    case 0x1f:
      return V(0n);
    case 4:
      return V(r.take(2).readInt16LE(0));
    case 5:
      return V(r.take(4).readFloatLE(0));
    case 6:
      return V(r.take(8).readDoubleLE(0));
    case 7:
      return V(string());
    case 9:
      return V(r.int32());
    case 0x0b:
      return V(r.u8());
    case 0x0c:
      return V(-r.u8());
    case 0x0d:
      return V(r.take(2).readUInt16LE(0));
    case 0x0e:
      return V(-r.take(2).readUInt16LE(0));
    case 0x0a:
      return V(BigInt.asIntN(64, zig(r.var(10))));
    case 0x0f:
      return V(BigInt(r.u8()));
    case 0x10:
      return V(-BigInt(r.u8()));
    case 0x11:
      return V(BigInt(r.take(2).readUInt16LE(0)));
    case 0x12:
      return V(-BigInt(r.take(2).readUInt16LE(0)));
    case 0x13: {
      const code = r.u8();
      return V({ code, data: r.take(r.count()) });
    }
    case 0x14:
      return V(dictBody(r, dictHeader(r), depth));
    case 0x15:
      return V(list(r.count(2), () => [read(r, depth + 1), read(r, depth + 1)]));
    case 0x17:
    case 0x40:
      return V(list(r.count(), () => read(r, depth + 1)));
    case 0x42: {
      // Bit-packed, least significant bit first.
      const n = r.var32();
      const bits = r.take(Math.ceil(n / 8));
      return V(
        list(
          n,
          (i => () => {
            const x = (bits[i >> 3] >> (i & 7)) & 1;
            i++;
            return x === 1;
          })(0),
        ),
      );
    }
    case 0x43:
      return V(r.take(r.count()));
    case 0x44:
      return V(list(r.count(2), () => r.take(2).readInt16LE(0)));
    case 0x45:
      return V(list(r.count(4), () => r.take(4).readFloatLE(0)));
    case 0x46:
      return V(list(r.count(8), () => r.take(8).readDoubleLE(0)));
    case 0x47:
      return V(list(r.count(), string));
    case 0x49:
      return V(list(r.count(), () => r.int32()));
    case 0x4a:
      return V(list(r.count(), () => BigInt.asIntN(64, zig(r.var(10)))));
    // The next three are not in upstream and have only been tested against this codec.
    case 0x53: {
      const n = r.count();
      const code = r.u8();
      return V(list(n, () => ({ code, data: r.take(r.count()) })));
    }
    case 0x54: {
      const h = dictHeader(r);
      return V(list(r.count(), () => dictBody(r, h, depth + 1)));
    }
    case 0x55:
      return V(list(r.count(), () => list(r.count(2), () => [read(r, depth + 1), read(r, depth + 1)])));
  }
}
function read(r, depth = 0) {
  const start = r.o;
  const v = body(r, r.u8(), depth);
  v.raw = r.b.subarray(start, r.o);
  return v;
}

const TYPE = { init: 0, initResponse: 1, op: 2, opResponse: 3, event: 4, internal: 6, internalResponse: 7 };

// Parses a decrypted F3 message. The result's params is a Map(code -> value node).
function parseMessage(b) {
  const r = new Reader(b);
  if (r.u8() !== 0xf3) throw new RangeError('bad magic');
  const type = r.u8() & 0x7f;
  const m = { type, code: 0, params: new Map() };
  if (![2, 3, 4, 6, 7].includes(type)) return m;
  m.code = r.u8();
  if (type === 3 || type === 7) {
    m.ret = r.take(2).readInt16LE(0);
    m.debug = read(r).value;
  }
  if (r.o < b.length)
    for (let n = r.u8(); n > 0; n--) {
      const c = r.u8();
      m.params.set(c, read(r));
    }
  if (r.o !== b.length) throw new RangeError('trailing bytes');
  return m;
}

// Writers: every function returns a Buffer holding one complete value.
const SMALL = Array.from({ length: 128 }, (_, i) => Buffer.from([i]));
function varint(v) {
  if (typeof v === 'number' && v >= 0 && v <= 0xffffffff) {
    if (v < 128) return SMALL[v];
    const out = [];
    while (v >= 128) {
      out.push((v % 128) | 0x80);
      v = Math.floor(v / 128);
    }
    out.push(v);
    return Buffer.from(out);
  }
  let x = BigInt(v);
  const out = [];
  while (x >= 0x80n) {
    out.push(Number(x & 0x7fn) | 0x80);
    x >>= 7n;
  }
  out.push(Number(x));
  return Buffer.from(out);
}
const zz = v => varint(BigInt.asUintN(64, (BigInt(v) << 1n) ^ (BigInt(v) >> 63n)));
const T = (t, ...rest) => Buffer.concat([Buffer.from([t]), ...rest]);
const rawStr = s => {
  const b = Buffer.from(s, 'utf8');
  return Buffer.concat([varint(b.length), b]);
};
const w = {
  nil: () => T(8),
  bool: v => T(v ? 0x1c : 0x1b),
  byte: v => T(3, Buffer.from([v])),
  // Throws rather than writing a value the client cannot read back.
  int: v => {
    if (v !== (v | 0)) throw new RangeError('not a 32-bit integer');
    const z = ((v << 1) ^ (v >> 31)) >>> 0;
    return z < 128 ? Buffer.from([9, z]) : T(9, varint(z));
  },
  long: v => T(0x0a, zz(v)),
  str: s => (s == null ? w.nil() : T(7, rawStr(s))),
  bytes: b => T(0x43, varint(b.length), b),
  ints: a => T(0x49, varint(a.length), ...a.map(v => varint(((v << 1) ^ (v >> 31)) >>> 0))),
  short: v => T(4, Buffer.from([v & 255, (v >> 8) & 255])),
  strs: a => T(0x47, varint(a.length), ...a.map(rawStr)),
  bools: a => {
    const p = Buffer.alloc(Math.ceil(a.length / 8));
    a.forEach((x, i) => {
      if (x) p[i >> 3] |= 1 << (i & 7);
    });
    return T(0x42, varint(a.length), p);
  },
  custom: (code, data) => T(0x13, Buffer.from([code]), varint(data.length), data),
  objs: a => T(0x17, varint(a.length), ...a),
  hash: entries => {
    const e = [...entries];
    return T(0x15, varint(e.length), ...e.flat());
  },
  // Dictionary<byte, object> / Dictionary<string, object>
  // Dictionary<byte, int>
  byteDict: entries =>
    T(
      0x14,
      Buffer.from([3, 0]),
      varint(entries.length),
      ...entries.flatMap(([k, v]) => [Buffer.from([k]), v]),
    ),
  byteInts: entries =>
    T(
      0x14,
      Buffer.from([3, 9]),
      varint(entries.length),
      ...entries.flatMap(([k, v]) => [Buffer.from([k]), w.int(v).subarray(1)]),
    ),
  byteDict: entries =>
    T(
      0x14,
      Buffer.from([3, 0]),
      varint(entries.length),
      ...entries.flatMap(([k, v]) => [Buffer.from([k]), v]),
    ),
  strDict: entries =>
    T(0x14, Buffer.from([7, 0]), varint(entries.length), ...entries.flatMap(([k, v]) => [rawStr(k), v])),
};
function params(p) {
  const e = p instanceof Map ? [...p] : Object.entries(p || {}).map(([k, v]) => [Number(k), v]);
  return Buffer.concat([Buffer.from([e.length]), ...e.flatMap(([k, v]) => [Buffer.from([k]), v])]);
}
const head = (type, code) => Buffer.from([0xf3, type, code]);
const ret16 = r => {
  const b = Buffer.alloc(2);
  b.writeInt16LE(r);
  return b;
};
const response = (type, code, ret, debug, p) =>
  Buffer.concat([head(type, code), ret16(ret), w.str(debug), params(p)]);
const build = {
  op: (code, p, type = TYPE.op) => Buffer.concat([head(type, code), params(p)]),
  event: (code, p) => Buffer.concat([head(TYPE.event, code), params(p)]),
  opResponse: (code, ret, debug, p) => response(TYPE.opResponse, code, ret, debug, p),
  internalResponse: (code, ret, p) => response(TYPE.internalResponse, code, ret, null, p),
};

// Stable identity for a hashtable key, whichever encoding was used for it.
const keyId = v => `${v.kind}:${Buffer.isBuffer(v.value) ? v.value.toString('hex') : String(v.value)}`;

// Describes types and sizes only. Byte/int hashtable keys are protocol numbers
// and are shown; string keys and all values are not.
function shape(v, depth = 0) {
  switch (v.kind) {
    case 'string':
      return `str(${v.value.length})`;
    case 'custom':
      return `custom${v.value.code}(${v.value.data.length})`;
    case 'hash':
    case 'dict':
      if (depth > 2) return `${v.kind}(${v.value.length})`;
      return `${v.kind}{${v.value
        .slice(0, 24)
        .map(([k, x]) => `${k.kind === 'byte' ? k.value : k.kind}:${shape(x, depth + 1)}`)
        .join(',')}}`;
    default:
      return Array.isArray(v.value) || Buffer.isBuffer(v.value) ? `${v.kind}(${v.value.length})` : v.kind;
  }
}
const shapeParams = m => [...m.params].map(([c, v]) => `${c}=${shape(v)}`).join(' ');

module.exports = {
  Reader,
  varint,
  KIND,
  isCustom,
  parseMessage,
  readValue: b => read(new Reader(b)),
  w,
  build,
  TYPE,
  keyId,
  shape,
  shapeParams,
};
