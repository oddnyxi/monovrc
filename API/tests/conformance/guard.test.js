'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// The Photon guard: broken and impersonating events are dropped, real ones always arrive.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { w } = require('./support/codec');
const { joinRoom, S } = require('./support/client');
const { Server, root } = require('./support/server');
let server;
const people = {};
const auth = u => ({
  217: w.byte(0),
  216: w.str(`token=${people[u].token}&user=${people[u].id}`),
  225: w.str(people[u].id),
});
const f32 = (...v) => {
  const b = Buffer.alloc(v.length * 4);
  v.forEach((x, i) => b.writeFloatLE(x, i * 4));
  return b;
};
const frames = fs
  .readFileSync(path.join(root, 'Client/Nebula/bots/Core/body.txt'), 'utf8')
  .split('\n')
  .filter(l => /^(idle|walk) /.test(l))
  .map(l => Buffer.from(l.slice(5).trim(), 'base64'));
// The recordings have their positions wiped. These helpers write one in the game's own packing.
const quat = (b, o, q) => {
  let v = 0n;
  q.forEach((f, k) => {
    v |= BigInt(Math.min(1023, Math.max(0, Math.round((f + 1) * 511.5)))) << BigInt(10 * k);
  });
  for (let i = 0; i < 5; i++) b[o + i] = Number((v >> BigInt(8 * i)) & 255n);
};
const stand = (from, p, yaw) => {
  const b = Buffer.from(from);
  for (const at of [21, 39]) {
    p.forEach((v, k) => b.writeFloatLE(v, at + 4 * k));
    quat(b, at + 12, [0, Math.sin(yaw / 2), 0, Math.cos(yaw / 2)]);
  }
  return b;
};
const move = (actor, edit = () => {}) => {
  const b = stand(frames[0], [1.5, 0, -2], 1);
  b.writeInt32LE(actor * 100000 + 1, 0);
  edit(b);
  return b;
};
const send = (c, code, data, extra = {}) => c.op(253, { 244: w.byte(code), 245: data, ...extra });
let n = 0;
const pair = async () => {
  const room = `r${n++}`;
  const A = await joinRoom(server.udp, room, { auth: auth('usr_a') });
  const B = await joinRoom(server.udp, room, { auth: auth('usr_b') });
  return [A.c, B.c];
};
const marker = async (a, b) => {
  const k = ++n;
  send(a, 50, w.int(k));
  await b.wait(m => m.type === 4 && m.code === 50 && S(m, 245) === k, 'marker');
};
test.before(async () => {
  server = await Server.start({ guard: { strikes: 8 } });
  for (const [k, n] of [
    ['usr_a', 'Player A'],
    ['usr_b', 'Player B'],
    ['usr_c', 'Real Name'],
  ])
    people[k] = await server.account(n);
});
test.after(() => server.end());

test('good movement arrives; broken, posing and server-only events do not', async () => {
  const [a, b] = await pair();
  const real = move(1);
  send(a, 7, w.bytes(real));
  assert.deepEqual(S(await b.event(7), 245), real);
  const from = b.log.length;
  send(a, 7, w.bytes(move(1, x => x.writeFloatLE(NaN, 25))));
  send(a, 7, w.bytes(move(2)));
  send(a, 1, w.bytes(Buffer.concat([Buffer.from([2, 0, 0, 0]), Buffer.alloc(40)])));
  send(
    a,
    202,
    w.hash([
      [w.byte(0), w.str('VRCPlayer')],
      [w.byte(7), w.int(200001)],
    ]),
    { 247: w.byte(4) },
  );
  send(
    a,
    202,
    w.hash([
      [w.byte(0), w.str('VRCPlayer')],
      [w.byte(1), w.custom(0x56, f32(0, NaN, 0))],
    ]),
    { 247: w.byte(4) },
  );
  for (const code of [253, 254, 255]) send(a, code, w.nil());
  await marker(a, b);
  assert.deepEqual(
    b.log.slice(from).filter(m => m.type === 4 && [1, 7, 202, 253, 254, 255].includes(m.code)),
    [],
  );
  await a.until(() => /guard: actor 1: dropped/.test(server.out), 'a line in the log');
  const late = await joinRoom(server.udp, `r${n - 2}`, { auth: auth('usr_c') });
  await marker(a, late.c);
  assert.ok(!late.c.log.some(m => m.type === 4 && m.code === 202), 'nothing broken is kept for newcomers');
  late.c.close();
  a.close();
  b.close();
});
test('nobody can rename or re-dress someone else', async () => {
  const [a, b] = await pair();
  assert.equal((await a.call(252, { 251: w.hash([[w.str('modTag'), w.str('x')]]), 254: w.int(2) })).ret, -3);
  const forged = w.strDict([['displayName', w.str('Someone Else')]]);
  const room = `r${n++}`;
  const C = await joinRoom(server.udp, room, {
    auth: auth('usr_c'),
    props: [
      [w.str('user'), forged],
      [w.str('inVRMode'), w.bool(true)],
    ],
  });
  const props = new Map(
    new Map(S(C.join, 249).map(([k, v]) => [k.value, v.value])).get(1).map(([k, v]) => [k.value, v]),
  );
  assert.equal(props.get('inVRMode').value, true);
  assert.equal(
    new Map(props.get('user').value.map(([k, v]) => [k.value, v.value])).get('displayName'),
    'Real Name',
  );
  assert.equal(
    (
      await C.c.call(252, {
        251: w.hash([
          [w.str('user'), forged],
          [w.str('inVRMode'), w.bool(false)],
        ]),
        254: w.int(1),
      })
    ).ret,
    0,
  );
  const e = await C.c.event(253);
  assert.deepEqual(
    S(e, 251).map(([k]) => k.value),
    ['inVRMode'],
  );
  // The attempted property change is answered with the API's data, so a real avatar change still arrives.
  const t = await C.c.wait(
    m => m.type === 4 && m.code === 253 && S(m, 251).some(([k]) => k.value === 'user'),
    'the real profile',
  );
  assert.equal(
    new Map(
      S(t, 251)
        .find(([k]) => k.value === 'user')[1]
        .value.map(([k, v]) => [k.value, v.value]),
    ).get('displayName'),
    'Real Name',
  );
  for (const c of [a, b, C.c]) c.close();
});
test('a flood is thinned out without cutting the player off; endless broken data ends the connection', async () => {
  const [a, b] = await pair();
  for (let i = 0; i < 400; i++) send(a, 5, w.int(i));
  await a.until(() => !a.unacked.size, 'all sent');
  await marker(a, b);
  const got = b.log.filter(m => m.type === 4 && m.code === 5).length;
  assert.ok(got >= 300 && got < 400, `${got} arrived`);
  for (let i = 0; i < 12; i++) send(a, 7, w.bytes(move(1, x => x.writeFloatLE(Infinity, 21))));
  assert.match(S(await a.event(2), 245), /broken data/);
  assert.equal(S(await b.event(254), 254), 1);
  a.close(false);
  b.close();
});

test('every recorded frame of real movement passes', async () => {
  assert.ok(frames.length > 20, `${frames.length} frames`);
  const [a, b] = await pair();
  const from = b.log.length;
  for (const f of frames.slice(0, 200)) {
    const x = stand(
      f,
      [Math.random() * 4000, Math.random() * 40, Math.random() * -4000],
      Math.random() * 6.28,
    );
    x.writeInt32LE(100001, 0);
    send(a, 7, w.bytes(x));
  }
  await a.until(() => !a.unacked.size, 'all sent');
  await marker(a, b);
  assert.equal(
    b.log.slice(from).filter(m => m.type === 4 && m.code === 7).length,
    Math.min(200, frames.length),
  );
  a.close();
  b.close();
});
test('the moderation buttons work for staff and hosts, and for nobody else', async () => {
  const mod = await server.account('Mod Pup', 'moderator');
  people.mod = mod;
  const room = `wrld_x:1~private(${people.usr_a.id})`;
  const kick = id =>
    w.byteDict([
      [0, w.byte(4)],
      [1, w.str(id)],
    ]);
  const A = (await joinRoom(server.udp, room, { auth: auth('usr_a') })).c;
  const B = (await joinRoom(server.udp, room, { auth: auth('usr_b') })).c;
  const M = (await joinRoom(server.udp, room, { auth: auth('mod') })).c;
  const kicked = c =>
    c.log.some(
      m => m.type === 4 && m.code === 33 && S(m, 245).some(([k, v]) => k.value === 0 && v.value === 4),
    );
  send(B, 33, kick(people.usr_a.id));
  send(A, 33, kick(mod.id));
  await marker(B, A);
  await marker(A, M);
  assert.ok(!kicked(A));
  assert.ok(!kicked(M), "a host can't remove staff");
  await new Promise(r => setTimeout(r, 600));
  send(A, 33, kick(people.usr_b.id));
  await B.until(() => kicked(B), 'the kick');
  send(M, 33, kick(people.usr_a.id));
  await A.until(() => kicked(A), 'the kick by staff');
  for (const c of [A, B, M]) c.close();
});
