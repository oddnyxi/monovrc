'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// A minimal Photon LoadBalancing client for driving a server in tests.
const dgram = require('node:dgram');
const crypto = require('node:crypto');
const wire = require('./wire');
const { keyPair, encrypt, keyCandidates } = require('./crypto');
const v16 = require('./v16');
const { parseMessage, w, build } = require('./codec');

class Client {
  constructor(port, { loss = 0, initExtra = '', crc = false, old = false, keyVariant = 0 } = {}) {
    Object.assign(this, {
      port,
      loss,
      initExtra,
      crc,
      old,
      keyVariant,
      datagrams: 0,
      commands: 0,
      bad: 0,
      lose: null,
      challenge: crypto.randomInt(1, 2 ** 31),
      out: {},
      unacked: new Map(),
      next: {},
      held: {},
      frags: new Map(),
      log: [],
      waiters: [],
      unrel: 0,
      dropped: 0,
    });
  }
  raw(cmds) {
    if (Math.random() < this.loss) {
      this.dropped++;
      return;
    }
    let b = wire.frame(this.challenge, cmds, Date.now() & 0x7fffffff, this.id || 0xffff);
    if (this.crc) {
      b = Buffer.concat([b.subarray(0, 12), Buffer.alloc(4), b.subarray(12)]);
      b[2] = 0xcc;
      b.writeUInt32BE(wire.crc(b), 12);
    }
    this.sock.send(b, this.port, '127.0.0.1');
  }
  async open() {
    this.sock = dgram.createSocket('udp4');
    this.sock.on('message', b => this.receive(b));
    await new Promise(r => this.sock.bind(0, '127.0.0.1', r));
    this.sock.unref();
    this.timer = setInterval(() => {
      for (const c of this.unacked.values()) this.raw([c]);
      if (!this.unacked.size && this.id) this.reliable(wire.CMD.ping, Buffer.alloc(0), 255);
    }, 60);
    this.timer.unref();
    this.out[255] = 0;
    this.reliable(wire.CMD.connect, Buffer.alloc(32), 255);
    await this.until(() => this.id, 'verify');
    this.reliable(
      6,
      Buffer.concat([
        Buffer.from([0xf3, 0, 1, this.old ? 6 : 8]),
        Buffer.from('LegacyTestApp'.padEnd(32, '\0') + this.initExtra),
      ]),
    );
    await this.wait(m => m.type === 1, 'init response');
    return this;
  }
  async secure() {
    const dh = keyPair();
    this.reliable(6, this.said(build.op(0, { 1: w.bytes(dh.publicKey) }, 6)));
    const r = await this.wait(m => m.type === 7 && m.code === 0, 'key exchange');
    this.secret = keyCandidates(dh.derive(r.params.get(1).value))[this.keyVariant || 0];
    return this;
  }
  reliable(type, payload, ch = 0, ints) {
    const seq = (this.out[ch] = (this.out[ch] || 0) + 1);
    const c = wire.command(type, ch, 1, seq, payload, ints);
    this.unacked.set(`${ch}:${seq}`, c);
    this.raw([c]);
  }
  message(b, ch = 0) {
    if (b.length <= 1000) {
      this.reliable(6, b, ch);
      return;
    }
    const n = Math.ceil(b.length / 1000);
    const start = (this.out[ch] || 0) + 1;
    for (let i = 0; i < n; i++)
      this.reliable(8, b.subarray(i * 1000, (i + 1) * 1000), ch, [start, n, i, b.length, i * 1000]);
  }
  // Encodes a message in the client's protocol version.
  said(b) {
    return this.old ? v16.toV16(b) : b;
  }
  op(code, p, { secure, ch = 0 } = {}) {
    let b = this.said(build.op(code, p));
    if (secure) b = Buffer.concat([Buffer.from([0xf3, 0x82]), encrypt(b.subarray(2), this.secret)]);
    this.message(b, ch);
  }
  async call(code, p, o) {
    const n = this.log.length;
    this.op(code, p, o);
    return this.wait(m => m.type === 3 && m.code === code, `op ${code}`, n);
  }
  sendUnreliable(code, p) {
    this.raw([wire.command(7, 0, 0, this.out[0], this.said(build.op(code, p)), [++this.unrel])]);
  }
  receive(b) {
    if (Math.random() < this.loss) {
      this.dropped++;
      return;
    }
    const p = wire.parse(b);
    if (!p || p.challenge !== this.challenge) {
      this.bad++;
      return;
    }
    if (p.crc !== this.crc) this.bad++;
    if (this.lose?.(p)) {
      this.dropped++;
      return;
    }
    this.datagrams++;
    this.commands += p.commands.length;
    for (const c of p.commands) {
      if (c.type === 1) {
        this.unacked.delete(`${c.channel}:${c.payload.readUInt32BE(0)}`);
        continue;
      }
      if (c.type === 3) {
        this.id = c.payload.readUInt16BE(0);
        this.verify = c.payload;
      }
      if (c.flags & 1) this.raw([wire.ack(c, p.timestamp)]);
      if (c.type === 7) {
        this.take(c.payload, true);
        continue;
      }
      if (c.type !== 6 && c.type !== 8) continue;
      const ch = c.channel;
      this.next[ch] ??= 1;
      this.held[ch] ??= new Map();
      if (c.seq >= this.next[ch]) this.held[ch].set(c.seq, c);
      for (let x; (x = this.held[ch].get(this.next[ch])); this.next[ch]++) {
        this.held[ch].delete(this.next[ch]);
        if (x.type === 6) {
          this.take(x.payload);
          continue;
        }
        const f = this.frags.get(x.frag.start) || { b: Buffer.alloc(x.frag.total), n: 0 };
        x.payload.copy(f.b, x.frag.offset);
        this.frags.set(x.frag.start, f);
        if (++f.n === x.frag.count) {
          this.frags.delete(x.frag.start);
          this.take(f.b);
        }
      }
    }
  }
  take(b, unreliable = false) {
    const m = parseMessage(this.old ? v16.toV18(b) : b);
    m.unreliable = unreliable;
    m.bytes = b.length;
    this.log.push(m);
    for (const f of [...this.waiters]) f();
  }
  until(test, what, ms = 8000) {
    return new Promise((resolve, reject) => {
      const check = () => {
        const v = test();
        if (v) {
          clearTimeout(t);
          clearInterval(i);
          this.waiters = this.waiters.filter(x => x !== check);
          resolve(v);
        }
      };
      const t = setTimeout(() => {
        clearInterval(i);
        reject(new Error(`timed out waiting for ${what}`));
      }, ms);
      const i = setInterval(check, 20);
      this.waiters.push(check);
      check();
    });
  }
  wait(f, what, from = 0) {
    return this.until(() => this.log.slice(from).find(f), what);
  }
  event(code, from = 0) {
    return this.wait(m => m.type === 4 && m.code === code, `event ${code}`, from);
  }
  close(clean = true) {
    clearInterval(this.timer);
    if (clean)
      this.sock.send(
        wire.frame(this.challenge, [wire.command(4, 255, 1, ++this.out[255])], 0, this.id),
        this.port,
        '127.0.0.1',
        () => this.sock.close(),
      );
    else this.sock.close();
  }
}
const S = (m, code) => m.params.get(code)?.value;

// The full name server -> master -> game server sequence.
async function joinRoom(port, room, { auth = {}, opts = {}, props = [], extra = {}, gamePort = port } = {}) {
  const a = await (await new Client(port, opts).open()).secure();
  const r1 = await a.call(
    230,
    { 224: w.str('app'), 220: w.str('1'), 210: w.str('us'), ...auth },
    { secure: true },
  );
  if (r1.ret) {
    a.close();
    return { refused: r1 };
  }
  const token = S(r1, 221);
  const p = { 255: w.str(room), 215: w.byte(1), ...extra };
  const r2 = await a.call(226, p);
  if (r2.ret) {
    a.close();
    return { refused: r2 };
  }
  a.close();
  const c = await (await new Client(gamePort, opts).open()).secure();
  const r3 = await c.call(230, { 221: w.str(token) }, { secure: true });
  if (r3.ret) return { refused: r3 };
  const join = await c.call(226, { ...p, 249: w.hash(props) });
  if (join.ret) {
    c.close();
    return { refused: join };
  }
  return { c, join, token, redirect: S(r2, 230), actor: S(join, 254) };
}
module.exports = { Client, joinRoom, S };
