'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// The Quest client's transport: the same rooms as PC, over WebSocket.
const test = require('node:test');
const assert = require('node:assert/strict');
const { Server } = require('./support/server');
const { joinRoom, S } = require('./support/client');
const { keyPair, encrypt, keyCandidates } = require('./support/crypto');
const { parseMessage, w, build } = require('./support/codec');

class QuestClient {
  constructor(port, framed) {
    Object.assign(this, { port, framed, log: [] });
  }
  async open() {
    this.ws = new WebSocket(`ws://127.0.0.1:${this.port}/`, 'GpBinaryV18');
    this.ws.binaryType = 'arraybuffer';
    this.ws.onmessage = e => {
      let b = Buffer.from(e.data);
      if (this.framed) {
        assert.equal(b[0], 0xfb);
        assert.equal(b.readUInt32BE(1), b.length);
        b = b.subarray(7);
      }
      if (b[0] === 0xf3) this.log.push(parseMessage(b));
    };
    await new Promise((ok, no) => {
      this.ws.onopen = ok;
      this.ws.onerror = no;
    });
    assert.equal(this.ws.protocol, 'GpBinaryV18');
    this.raw(Buffer.concat([Buffer.from([0xf3, 0, 1, 8]), Buffer.alloc(32, 65)]));
    await this.wait(m => m.type === 1);
    const dh = keyPair();
    this.raw(build.op(0, { 1: w.bytes(dh.publicKey) }, 6));
    const r = await this.wait(m => m.type === 7);
    this.key = keyCandidates(dh.derive(r.params.get(1).value))[0];
    return this;
  }
  raw(b) {
    if (this.framed) {
      const h = Buffer.alloc(7);
      h[0] = 0xfb;
      h.writeUInt32BE(b.length + 7, 1);
      b = Buffer.concat([h, b]);
    }
    this.ws.send(b);
  }
  op(code, p, secure) {
    const b = build.op(code, p);
    this.raw(secure ? Buffer.concat([Buffer.from([0xf3, 0x82]), encrypt(b.subarray(2), this.key)]) : b);
  }
  async wait(f) {
    for (let i = 0; i < 200; i++) {
      const m = this.log.find(f);
      if (m) return m;
      await new Promise(r => setTimeout(r, 10));
    }
    throw new Error('timed out');
  }
  async call(code, p, secure) {
    const n = this.log.length;
    this.op(code, p, secure);
    return this.wait(m => this.log.indexOf(m) >= n && m.type === 3 && m.code === code);
  }
}
for (const framed of [false, true])
  test(`a Quest player and a PC player share a room (${framed ? "with Photon's TCP header" : 'bare messages'})`, async t => {
    const s = await Server.start();
    t.after(() => s.end());
    const auth = u => ({ 216: w.str(`token=${u.token}&user=${u.id}`), 225: w.str(u.id) });
    const [quest, pc] = [await s.account('Quest Pup'), await s.account('PC Pup')];
    const a = await new QuestClient(s.ws, framed).open();
    const r = await a.call(230, auth(quest), true);
    assert.equal(r.ret, 0);
    const token = S(r, 221);
    const p = { 255: w.str('den'), 215: w.byte(1) };
    assert.equal((await a.call(226, p)).ret, 0);
    a.ws.close();
    const q = await new QuestClient(s.ws, framed).open();
    await q.call(230, { 221: w.str(token) }, true);
    const joined = await q.call(226, p);
    assert.equal(S(joined, 254), 1);
    const { c } = await joinRoom(s.udp, 'den', { auth: auth(pc) });
    await q.wait(m => m.type === 4 && m.code === 255 && S(m, 254) === 2);
    c.op(253, { 244: w.byte(6), 245: w.str('from PC') });
    assert.equal(S(await q.wait(m => m.type === 4 && m.code === 6), 245), 'from PC');
    q.op(253, { 244: w.byte(9), 245: w.bytes(Buffer.alloc(30000, 7)) });
    assert.equal(S(await c.event(9), 245).length, 30000);
    q.ws.close();
    assert.equal(S(await c.event(254), 254), 1);
    c.close();
  });
