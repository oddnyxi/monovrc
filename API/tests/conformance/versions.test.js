'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Game versions: room separation, the older format, checksums, and datagram batching.
const test = require('node:test');
const assert = require('node:assert/strict');
const { joinRoom, S } = require('./support/client');
const { w, readValue } = require('./support/codec');
const { Server } = require('./support/server');
const B1201 = '2022.2.1-1201-02f8466bdf-Release';
const B1207 = '2022.2.1p6-1207-aff04cef72-Release';
const NEW = '2025.1.2-1650-abcdef0123-Release';
// Registers a player whose game reported its version to the API.
const auth = async (s, name, client) => {
  const r = await fetch(`${s.base}/api/1/auth/register`, {
    method: 'POST',
    headers: { 'content-type': 'application/json', ...(client && { 'x-client-version': client }) },
    body: JSON.stringify({ username: `Player ${name}`, password: 'longenough1' }),
  });
  const token = /auth=([^;]+)/.exec(r.headers.get('set-cookie'))[1];
  const { id } = await r.json();
  return { id, auth: { 216: w.str(`token=${token}&user=${id}`) } };
};
const start = async (t, config = {}) => {
  const s = await Server.start({ peerTimeoutMs: 8000, ...config });
  t.after(() => s.end());
  return s;
};
const rooms = s => {
  const m = [...s.out.matchAll(/room (?:created|closed) \((\d+) open\)/g)];
  return m.length ? Number(m.at(-1)[1]) : 0;
};
const say = (c, code, text) => c.op(253, { 244: w.byte(code), 245: w.str(text) });
const heard = (c, text) => c.log.some(m => m.type === 4 && S(m, 245) === text);
const rest = ms => new Promise(r => setTimeout(r, ms));

test('the same world, once per version', async t => {
  const s = await start(t);
  const at = s.udp;
  const a = (await joinRoom(at, 'w', await auth(s, 'a', B1201))).c;
  const pb = await auth(s, 'b', B1207);
  const pn = await auth(s, 'n', NEW);
  const b = (await joinRoom(at, 'w', pb)).c;
  const n = (await joinRoom(at, 'w', pn)).c;
  say(a, 6, 'hello');
  await b.event(6);
  await rest(100);
  assert.ok(!heard(n, 'hello'));
  assert.equal(rooms(s), 2);
  assert.ok(/with 2025\.1\.2 \(1650\)/.test(s.out));
  // Both friends are online, whatever version they run.
  const f = await a.call(222, { 1: w.strs([pb.id, pn.id, 'nobody']) });
  assert.deepEqual(S(f, 1), [true, true, false]);
  assert.deepEqual(S(f, 2), ['w', 'w', '']);
  // Clients that do not report a version (bots) join the most populated room.
  const bot = (await joinRoom(at, 'w', await auth(s, 'bot'))).c;
  say(a, 6, 'for the bot');
  await bot.until(() => heard(bot, 'for the bot'), 'the bot');
  assert.equal(rooms(s), 2);
  for (const c of [a, b, n, bot]) c.close();
});

test('a room with only bots in it is for whoever comes first', async t => {
  const s = await start(t);
  const at = s.udp;
  const bot = (await joinRoom(at, 'x', await auth(s, 'bot'))).c;
  const a = (await joinRoom(at, 'x', await auth(s, 'a', NEW))).c;
  say(a, 6, 'hi');
  await bot.until(() => heard(bot, 'hi'), 'the newcomer');
  assert.equal(rooms(s), 1);
  const b = (await joinRoom(at, 'x', await auth(s, 'b', B1201))).c;
  assert.equal(rooms(s), 2);
  for (const c of [a, b, bot]) c.close();
  await bot.until(() => rooms(s) === 0, 'every room to close');
});

test('everyone together, or only some builds', async t => {
  const s = await start(t, { gameVersions: { rooms: 'shared' } });
  const a = (await joinRoom(s.udp, 'w', await auth(s, 'a', B1201))).c;
  const n = (await joinRoom(s.udp, 'w', await auth(s, 'n', NEW))).c;
  say(a, 6, 'hello');
  await n.until(() => heard(n, 'hello'), 'the other version');
  a.close();
  n.close();
  const o = await start(t, { gameVersions: { allow: ['1201-1207'] } });
  const r = await joinRoom(o.udp, 'w', await auth(o, 'n', NEW));
  assert.match(r.refused.debug, /doesn't take 2025\.1\.2/);
  (await joinRoom(o.udp, 'w', await auth(o, 'a', B1201))).c.close();
});

test("the guard leaves movement it doesn't know alone", async t => {
  const s = await start(t);
  const post = Buffer.alloc(60);
  post.writeInt32LE(900001, 0);
  const run = async (room, v) => {
    const a = (await joinRoom(s.udp, room, await auth(s, `${room}a`, v))).c;
    const b = (await joinRoom(s.udp, room, await auth(s, `${room}b`, v))).c;
    a.op(253, { 244: w.byte(12), 245: w.bytes(post) });
    say(a, 6, 'after');
    await b.until(() => heard(b, 'after'), 'the end');
    const got = b.log.some(m => m.type === 4 && m.code === 12);
    a.close();
    b.close();
    return got;
  };
  assert.equal(await run('p', B1201), false, "somebody else's body: dropped");
  assert.equal(await run('q', NEW), true, 'could mean anything there: passed on');
});

test('a game with the older format, in the same room as a newer one', async t => {
  const s = await start(t);
  const a = (await joinRoom(s.udp, 'w', await auth(s, 'a', B1201))).c;
  const { c: o, join } = await joinRoom(s.udp, 'w', {
    ...(await auth(s, 'o', B1201)),
    opts: { old: true },
    props: [
      [w.str('name'), w.str('Oldé')],
      [w.byte(255), w.int(-7)],
    ],
  });
  assert.equal(S(join, 254), 2);
  assert.ok(/older format/.test(s.out));
  const data = w.hash([
    [w.byte(1), w.ints([1, -2, 70000])],
    [
      w.str('d'),
      w.byteDict([
        [0, w.byte(21)],
        [1, w.custom(86, Buffer.alloc(12, 3))],
      ]),
    ],
    [w.int(5), w.objs([w.nil(), w.bool(true), w.long(-5000000000n), w.bools([true, false, true])])],
  ]);
  const plain = v =>
    JSON.stringify(v, (k, x) => (k === 'raw' ? undefined : typeof x === 'bigint' ? `${x}n` : x));
  for (const [from, to] of [
    [a, o],
    [o, a],
  ]) {
    const n = to.log.length;
    from.op(253, { 244: w.byte(9), 245: data });
    const e = await to.event(9, n);
    assert.equal(plain(e.params.get(245)), plain(readValue(data)));
  }
  const big = Buffer.alloc(30000, 5);
  a.op(253, { 244: w.byte(10), 245: w.bytes(big) });
  assert.ok(S(await o.event(10), 245).equals(big));
  a.close();
  o.close();
});

test('checksums, for games that have them on', async t => {
  const s = await start(t);
  const { c } = await joinRoom(s.udp, 'w', { ...(await auth(s, 'a', B1201)), opts: { crc: true } });
  say(c, 6, 'x');
  const plain = (await joinRoom(s.udp, 'w', await auth(s, 'b', B1201))).c;
  say(plain, 6, 'to the one with checksums');
  await c.until(() => heard(c, 'to the one with checksums'), 'it');
  assert.equal(c.bad, 0);
  assert.equal(plain.bad, 0);
  c.close();
  plain.close();
});

// A newer client hashes the DH shared secret differently to make the AES key. The server cannot know
// which way in advance, so it tries each and keeps the one that decrypts. Variant 1 is the unstripped secret.
test('a client that derives the encryption key the newer way still signs in', async t => {
  const s = await start(t);
  const { c } = await joinRoom(s.udp, 'w', { ...(await auth(s, 'a', B1201)), opts: { keyVariant: 1 } });
  const plain = (await joinRoom(s.udp, 'w', await auth(s, 'b', B1201))).c;
  say(plain, 6, 'hello newer client');
  await c.until(() => heard(c, 'hello newer client'), 'the relay');
  assert.equal(c.bad, 0);
  c.close();
  plain.close();
});

// VRChat connects with checksums off and turns them on a moment later. The server must follow on every
// datagram instead of latching the mode of the first one, or the client drops its replies.
test('a client that turns checksums on mid-session gets matching replies', async t => {
  const s = await start(t);
  const { c } = await joinRoom(s.udp, 'w', await auth(s, 'a', B1201));
  await rest(100);
  c.crc = true;
  const before = c.bad;
  say(c, 6, 'crc on now');
  await rest(50);
  const plain = (await joinRoom(s.udp, 'w', await auth(s, 'b', B1201))).c;
  say(plain, 6, 'hello checksum client');
  await c.until(() => heard(c, 'hello checksum client'), 'the relayed message');
  assert.equal(c.bad - before, 0, 'the server switched its replies to checksum-on to match the client');
  c.close();
  plain.close();
});

test('many events share a datagram, in order', async t => {
  const s = await start(t);
  const a = (await joinRoom(s.udp, 'w', await auth(s, 'a', B1201))).c;
  const b = (await joinRoom(s.udp, 'w', await auth(s, 'b', B1201))).c;
  await rest(200);
  const d = b.datagrams;
  const n = b.log.length;
  for (let i = 0; i < 150; i++) say(a, 6, `n${i}`);
  await b.until(() => heard(b, 'n149'), 'all of them');
  assert.deepEqual(
    b.log
      .slice(n)
      .filter(m => m.code === 6)
      .map(m => S(m, 245)),
    Array.from({ length: 150 }, (_, i) => `n${i}`),
  );
  assert.ok(b.datagrams - d < 100, `${b.datagrams - d} datagrams`);
  a.close();
  b.close();
});

test('a lost packet is sent again as soon as later ones have passed it', async t => {
  const s = await start(t);
  const a = (await joinRoom(s.udp, 'w', await auth(s, 'a', B1201))).c;
  const b = (await joinRoom(s.udp, 'w', await auth(s, 'b', B1201))).c;
  await rest(300);
  let gone = 0;
  b.lose = p => p.commands.some(c => c.payload.includes('lost one')) && !gone++;
  const t0 = Date.now();
  say(a, 6, 'lost one');
  for (let i = 0; i < 6; i++) {
    await rest(15);
    say(a, 6, `later ${i}`);
  }
  await b.until(() => heard(b, 'lost one'), 'it again');
  assert.equal(gone >= 1, true);
  assert.ok(Date.now() - t0 < 400, `${Date.now() - t0} ms`);
  a.close();
  b.close();
});
