'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Photon reliable-UDP framing. Adapted from Segually/photon-server (Wire.cs and
// PhotonServer.cs), GPL-3.0: https://github.com/Segually/photon-server
// Modified: ported to Node.js; strict bounds checks; unsequenced commands added.
const CMD = {
  ack: 1,
  connect: 2,
  verify: 3,
  disconnect: 4,
  ping: 5,
  reliable: 6,
  unreliable: 7,
  fragment: 8,
  unsequenced: 11,
  serverTime: 12,
  reliableUnsequenced: 14,
  fragmentUnsequenced: 15,
  ackUnsequenced: 16,
};
const extra = t => (t === 7 || t === 11 ? 4 : t === 8 || t === 15 ? 20 : 0);

// Photon's checksum: CRC-32 without the final inversion, over the datagram with the checksum field as zeros.
// Nebula Loader switches it off. Other games and builds may have it on, and are answered the same way.
const CRC = Uint32Array.from({ length: 256 }, (_, n) => {
  for (let k = 0; k < 8; k++) n = n & 1 ? 0xedb88320 ^ (n >>> 1) : n >>> 1;
  return n >>> 0;
});
function crc(b) {
  let c = 0xffffffff;
  for (let i = 0; i < b.length; i++) c = CRC[(c ^ (i > 11 && i < 16 ? 0 : b[i])) & 0xff] ^ (c >>> 8);
  return c >>> 0;
}

function parse(b) {
  if (b.length < 12 || (b[2] !== 0 && b[2] !== 0xcc)) return null;
  const p = {
    peerId: b.readUInt16BE(0),
    timestamp: b.readUInt32BE(4),
    challenge: b.readUInt32BE(8),
    commands: [],
    crc: b[2] === 0xcc,
  };
  // The checksum itself is not verified. Some builds compute it slightly differently, and dropping their
  // datagrams would silently break them.
  if (p.crc && b.length < 16) return null;
  let o = p.crc ? 16 : 12;
  for (let i = 0; i < b[3]; i++) {
    if (o + 12 > b.length) return null;
    const size = b.readUInt32BE(o + 4);
    const type = b[o];
    const x = extra(type);
    if (size < 12 + x || size > b.length - o) return null;
    const c = {
      type,
      channel: b[o + 1],
      flags: b[o + 2],
      seq: b.readUInt32BE(o + 8),
      payload: b.subarray(o + 12 + x, o + size),
    };
    if (x === 4) c.useq = b.readUInt32BE(o + 12);
    if (x === 20)
      c.frag = {
        start: b.readUInt32BE(o + 12),
        count: b.readUInt32BE(o + 16),
        index: b.readUInt32BE(o + 20),
        total: b.readUInt32BE(o + 24),
        offset: b.readUInt32BE(o + 28),
      };
    p.commands.push(c);
    o += size;
  }
  return p;
}
function command(type, channel, flags, seq, payload = Buffer.alloc(0), ints = []) {
  const h = Buffer.alloc(12 + ints.length * 4);
  h[0] = type;
  h[1] = channel;
  h[2] = flags;
  h[3] = type === CMD.ack || type === CMD.ackUnsequenced || type === CMD.verify ? 0 : 4;
  h.writeUInt32BE(h.length + payload.length, 4);
  h.writeUInt32BE(seq >>> 0, 8);
  ints.forEach((v, i) => h.writeUInt32BE(v >>> 0, 12 + i * 4));
  return Buffer.concat([h, payload]);
}
function ack(c, sentTime) {
  const p = Buffer.alloc(8);
  p.writeUInt32BE(c.seq, 0);
  p.writeUInt32BE(sentTime, 4);
  // Unsequenced reliable commands have their own acknowledgement type. It exists in Photon's library, but
  // its number (16) is not yet confirmed on the wire.
  const own = c.type === CMD.reliableUnsequenced || c.type === CMD.fragmentUnsequenced;
  return command(own ? CMD.ackUnsequenced : CMD.ack, c.channel, 0, 0, p);
}
function verify(peerId) {
  // Template as observed by upstream.
  const p = Buffer.from('000004b000028000000000020032000000000000000000000000000000000000', 'hex');
  p.writeUInt16BE(peerId, 0);
  return command(CMD.verify, 255, 1, 1, p);
}
function frame(challenge, commands, now, peerId = 0) {
  const h = Buffer.alloc(12);
  h.writeUInt16BE(peerId, 0);
  h[3] = commands.length;
  h.writeUInt32BE(now >>> 0, 4);
  h.writeUInt32BE(challenge >>> 0, 8);
  return Buffer.concat([h, ...commands]);
}
// Commands to send, { type, channel, flags, seq, payload, ints }, are written in place so that many can
// share one datagram.
const NONE = Buffer.alloc(0);
const sizeOf = c => 12 + (c.ints ? c.ints.length * 4 : 0) + c.payload.length;
function put(b, o, c) {
  const { type, ints, payload } = c;
  const size = sizeOf(c);
  b[o] = type;
  b[o + 1] = c.channel;
  b[o + 2] = c.flags;
  b[o + 3] = type === CMD.ack || type === CMD.ackUnsequenced || type === CMD.verify ? 0 : 4;
  b.writeUInt32BE(size, o + 4);
  b.writeUInt32BE(c.seq >>> 0, o + 8);
  let at = o + 12;
  if (ints) for (let i = 0; i < ints.length; i++) at = b.writeUInt32BE(ints[i] >>> 0, at);
  payload.copy(b, at);
  return o + size;
}
/** Packs commands[from..to), which take `bytes` bytes together, into one datagram. */
function pack(challenge, commands, from, to, bytes, now, checked) {
  const head = checked ? 16 : 12;
  const b = Buffer.allocUnsafe(head + bytes);
  b.fill(0, 0, head);
  b[3] = to - from;
  b.writeUInt32BE(now >>> 0, 4);
  b.writeUInt32BE(challenge >>> 0, 8);
  let o = head;
  for (let i = from; i < to; i++) o = put(b, o, commands[i]);
  if (checked) {
    b[2] = 0xcc;
    b.writeUInt32BE(crc(b), 12);
  }
  return b;
}
// The equivalents of ack() and verify() as commands to send.
function ackFor(c, sentTime) {
  const own = c.type === CMD.reliableUnsequenced || c.type === CMD.fragmentUnsequenced;
  return {
    type: own ? CMD.ackUnsequenced : CMD.ack,
    channel: c.channel,
    flags: 0,
    seq: 0,
    payload: NONE,
    ints: [c.seq, sentTime],
  };
}
const verifyFor = peerId => ({
  type: CMD.verify,
  channel: 255,
  flags: 1,
  seq: 1,
  payload: verify(peerId).subarray(12),
});
module.exports = { crc, sizeOf, pack, ackFor, verifyFor, CMD, parse, command, ack, verify, frame };
