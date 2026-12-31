'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// End to end against the real server: sign-in, travel and a room.
const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const dgram = require('node:dgram');
const { Client, joinRoom, S } = require('./support/client');
const { w } = require('./support/codec');
const { Server, bundle } = require('./support/server');
const sleep = ms => new Promise(r => setTimeout(r, ms));

const x = {
  users: {},
  get out() {
    return x.server.out;
  },
};
const api = (p, { user, ...o } = {}) =>
  fetch(`http://127.0.0.1:${x.api}/api/1${p}`, {
    ...o,
    headers: {
      ...(user && { cookie: `auth=${user.token}` }),
      ...(o.body && { 'content-type': 'application/json' }),
      ...o.headers,
    },
    body: o.body && JSON.stringify(o.body),
  });
const json = async (p, o) => {
  const r = await api(p, o);
  assert.equal(r.status, 200, `${p} -> ${r.status}`);
  return r.json();
};
const authFor = u => ({ 217: w.byte(0), 216: w.str(`token=${u.token}&user=${u.id}`), 225: w.str(u.id) });
const room = () => `${x.world}:${crypto.randomInt(99999)}~region(us)`;

test.before(async () => {
  x.bundle = bundle(5000);
  x.server = await Server.start(
    { peerTimeoutMs: 2500 },
    {
      prepare: s => {
        const f = path.join(s.dir, 'b.bin');
        fs.writeFileSync(f, x.bundle);
        for (const n of ['Alice Zed', 'Bobtest'])
          x.users[n] = { name: n, password: /once: (\S+)/.exec(s.command('add-user', n))[1] };
        x.world = /wrld_[\w-]+/.exec(s.command('add-world', f, '--name', 'Testworld'))[0];
        x.avatar = /avtr_[\w-]+/.exec(s.command('add-avatar', f, '--name', 'Testavatar'))[0];
      },
    },
  );
  Object.assign(x, { api: x.server.port, udp: x.server.udp, dir: x.server.dir });
  for (const u of Object.values(x.users)) {
    const r = await api('/auth/user', {
      headers: {
        authorization:
          'Basic ' +
          Buffer.from(`${encodeURIComponent(u.name)}:${encodeURIComponent(u.password)}`).toString('base64'),
      },
    });
    assert.equal(r.status, 200);
    u.token = /auth=(authcookie_[^;]+)/.exec(r.headers.get('set-cookie'))[1];
    u.id = (await r.json()).id;
  }
  x.a = x.users['Alice Zed'];
  x.b = x.users.Bobtest;
});
test.after(() => x.server.end());

test('the game says its version to the API, and Photon hears of it', async () => {
  await json('/worlds', { user: x.a, headers: { 'x-client-version': '2022.2.1-1201-02f8466bdf-Release' } });
  const { c } = await joinRoom(x.udp, room(), { auth: authFor(x.a) });
  assert.match(x.out, /signed in with 2022\.2\.1 \(1201\)/);
  c.close();
  const b = (await joinRoom(x.udp, room(), { auth: authFor(x.b) })).c;
  assert.match(x.out, /signed in with a version it didn't say/);
  b.close();
  await sleep(200);
});
test('API: refuses wrong passwords, missing cookies, foreign hosts and web pages', async () => {
  assert.equal(
    (
      await api('/auth/user', {
        headers: { authorization: 'Basic ' + Buffer.from('Bobtest:wrongpass').toString('base64') },
      })
    ).status,
    401,
  );
  assert.equal((await api('/worlds')).status, 401);
  assert.equal((await api('/auth/steam', { method: 'POST', body: { ticket: 'STEAMTICKET' } })).status, 401);
  assert.equal((await api('/config', { headers: { origin: 'https://example.com' } })).status, 403);
  for (const origin of ['null', 'https://vrchat.com.evil.example', 'https://evilvrchat.com'])
    assert.equal((await api('/config', { headers: { origin } })).status, 403, origin);
  for (const origin of ['vrchat.com', 'https://vrchat.com', 'https://api.vrchat.cloud'])
    assert.equal((await api('/config', { headers: { origin } })).status, 200, origin);
  assert.equal((await api('/ping')).status, 200);
  const http = require('node:http');
  const asHost = host =>
    new Promise(r =>
      http.get({ host: '127.0.0.1', port: x.api, path: '/api/1/config', headers: { host } }, m => {
        m.resume();
        r(m.statusCode);
      }),
    );
  assert.equal(await asHost('evil.example'), 403);
  assert.equal(await asHost('api.vrchat.cloud'), 200);
});
test('API: config, world, asset download with ranges, instance, avatar', async () => {
  assert.equal((await json('/config')).homeWorldId, x.world);
  const wd = await json(`/worlds/${x.world}`, { user: x.a });
  const r = await fetch(wd.assetUrl);
  assert.deepEqual(Buffer.from(await r.arrayBuffer()), x.bundle);
  const part = await fetch(wd.assetUrl, { headers: { range: 'bytes=10-19' } });
  assert.equal(part.status, 206);
  assert.deepEqual(Buffer.from(await part.arrayBuffer()), x.bundle.subarray(10, 20));
  const i = await json(`/instances/${x.world}:77~private(${x.a.id})~region(eu)`, { user: x.a });
  assert.equal(i.type, 'private');
  assert.equal(i.region, 'eu');
  assert.equal(
    (await json(`/avatars/${x.avatar}/select`, { method: 'PUT', user: x.a })).currentAvatar,
    x.avatar,
  );
});
test('API: friend request, live notification, accept, invite', async () => {
  const ws = new WebSocket(`ws://127.0.0.1:${x.api}/_pipeline/?authToken=${x.b.token}`);
  const got = [];
  ws.onmessage = e => got.push(JSON.parse(e.data));
  await new Promise((r, j) => {
    ws.onopen = r;
    ws.onerror = j;
  });
  await json(`/user/${x.b.id}/friendRequest`, { method: 'POST', user: x.a });
  const [n] = await json('/auth/user/notifications?type=friendRequest', { user: x.b });
  await json(`/auth/user/notifications/${n.id}/accept`, { method: 'PUT', user: x.b });
  assert.deepEqual((await json('/auth/user', { user: x.a })).friends, [x.b.id]);
  await json(`/invite/${x.b.id}`, { method: 'POST', user: x.a, body: { instanceId: room() } });
  await sleep(100);
  assert.ok(['notification', 'friend-add'].every(t => got.some(g => g.type === t)));
  assert.equal(JSON.parse(got[0].content).type, 'friendRequest');
  ws.close();
});
test('API: routes the real client asked for on first sign-in', async () => {
  for (const k of ['message', 'response', 'request', 'requestResponse'])
    assert.equal((await json(`/message/${x.a.id}/${k}`, { user: x.a })).length, 12);
  assert.equal(
    (await json(`/message/${x.a.id}/message/3`, { method: 'PUT', user: x.a, body: { message: 'hi' } }))[3]
      .message,
    'hi',
  );
  assert.equal((await api(`/message/${x.b.id}/message`, { user: x.a })).status, 403);
  for (const p of [`/users/${x.a.id}/feedback`, '/auth/user/moderations', '/files'])
    assert.ok(Array.isArray(await json(p, { user: x.a })), p);
});
test('import-builtin registers shipped content under its original ids, while the server runs', async () => {
  const HOME = 'wrld_4432ea9b-729c-46e3-8eaf-846aa0a37fdd';
  const TUTORIAL = 'wld_7d3d25ec-663e-406e-96a3-e2c4fc0d8104';
  const AVATAR = 'avtr_c38a1615-5bf5-42b4-84eb-a8b6c37cbd11';
  const s = await Server.start();
  const dir = path.join(s.dir, 'game');
  const sa = path.join(dir, 'VRChat_Data/StreamingAssets');
  for (const f of ['Worlds', 'Avatars']) fs.mkdirSync(path.join(sa, f), { recursive: true });
  for (const [id, ext, f] of [
    [HOME, 'vrcw', 'Worlds'],
    [TUTORIAL, 'vrcw', 'Worlds'],
    [AVATAR, 'vrca', 'Avatars'],
  ])
    fs.writeFileSync(path.join(sa, f, `${id}.${ext}`), x.bundle);
  fs.writeFileSync(path.join(sa, 'Avatars', `avtr_${crypto.randomUUID()}.vrca`), 'not a bundle');
  const early = await s.account('Early');
  const out = s.command('import-builtin', dir);
  assert.match(out, /Registered 2 worlds and 1 avatars/);
  assert.match(out, /skipped/);
  assert.match(out, /Home world: Home/);
  assert.match(s.command('import-builtin', dir), /Registered 0 worlds and 0 avatars; 3 were already there/);
  const me = await (await fetch(`${s.base}/api/1/auth/user`, { headers: early.headers })).json();
  assert.equal(me.currentAvatar, AVATAR);
  await s.end();
});
test('Photon: region list (op 220 with a null app id, as the real client sends) and region ping', async () => {
  const c = await (await new Client(x.udp).open()).secure();
  const r = await c.call(220, { 224: w.nil() }, { secure: true });
  assert.ok(S(r, 210).includes('us'));
  assert.equal(S(r, 210).length, S(r, 230).length);
  c.close();
  const s = dgram.createSocket('udp4');
  const ping = Buffer.alloc(13, 0x7d);
  ping[12] = 42;
  const back = new Promise(ok => s.once('message', ok));
  s.send(ping, x.udp, '127.0.0.1');
  assert.deepEqual(await back, ping);
  s.close();
});
test('Photon: a made-up or mismatched token is refused', async () => {
  const bad = await joinRoom(x.udp, room(), { auth: authFor({ token: 'authcookie_nope', id: x.a.id }) });
  assert.equal(bad.refused.ret, 32755);
  const swapped = await joinRoom(x.udp, room(), { auth: authFor({ token: x.a.token, id: x.b.id }) });
  assert.equal(swapped.refused.ret, 32755);
});
test('Photon: two signed-in clients share a room; relay, cache, properties, leave', async () => {
  const name = room();
  const A = await joinRoom(x.udp, name, { auth: authFor(x.a), props: [[w.byte(255), w.str('nickA')]] });
  assert.equal(A.actor, 1);
  assert.equal(A.redirect, `127.0.0.1:${x.udp}`);
  assert.ok(await A.c.event(255), 'own join event');
  const spawnData = w.hash([
    [w.byte(0), w.str('VRCPlayer')],
    [w.byte(6), w.int(5)],
    [w.byte(1), w.custom(0x56, Buffer.alloc(12, 1))],
  ]);
  A.c.op(253, { 244: w.byte(202), 245: spawnData, 247: w.byte(4) });
  await sleep(80);
  const B = await joinRoom(x.udp, name, { auth: authFor(x.b) });
  assert.equal(B.actor, 2);
  assert.deepEqual((await B.c.event(202)).params.get(245).raw, spawnData); // cached event, identical bytes
  const players = new Map(S(B.join, 249).map(([k, v]) => [k.value, v.value]));
  assert.ok(players.get(1).some(([k]) => k.value === 'user')); // profile added by the API
  const j = await A.c.wait(m => m.type === 4 && m.code === 255 && S(m, 254) === 2, 'B joining');
  assert.deepEqual(S(j, 252), [1, 2]);
  const big = crypto.randomBytes(60000);
  B.c.op(253, { 244: w.byte(9), 245: w.bytes(big) });
  assert.deepEqual(S(await A.c.event(9), 245), big);
  A.c.sendUnreliable(253, { 244: w.byte(1), 245: w.bytes(Buffer.from('voice')) });
  assert.equal((await B.c.event(1)).unreliable, true);
  A.c.op(253, { 244: w.byte(6), 252: w.ints([1]) });
  await A.c.event(6);
  assert.ok(!B.c.log.some(m => m.code === 6 && m.type === 4), 'targeted event stays targeted');
  await B.c.call(252, { 251: w.hash([[w.str('mode'), w.int(3)]]), 254: w.int(2) });
  assert.equal(S(await A.c.event(253), 253), 2);
  A.c.close();
  const left = await B.c.event(254);
  assert.equal(S(left, 254), 1);
  assert.equal(S(left, 203), 2, 'master handed over');
  B.c.close();
});
test('Photon: works with 20% packet loss in both directions', async () => {
  const name = room();
  const opts = { loss: 0.2 };
  const A = await joinRoom(x.udp, name, { auth: authFor(x.a), opts });
  const B = await joinRoom(x.udp, name, { auth: authFor(x.b), opts });
  for (let i = 0; i < 150; i++) A.c.op(253, { 244: w.byte(50), 245: w.int(i) });
  const seen = () => B.c.log.filter(m => m.type === 4 && m.code === 50).map(m => S(m, 245));
  await B.c.until(() => seen().length >= 150, '150 events', 25000);
  assert.deepEqual(seen(), [...Array(150).keys()]); // each exactly once, in order
  assert.ok(A.c.dropped + B.c.dropped > 50);
  A.c.close();
  B.c.close();
});
test('Photon: vanished client times out; user can go back to master and rejoin', async () => {
  const name = room();
  const A = await joinRoom(x.udp, name, { auth: authFor(x.a) });
  const B = await joinRoom(x.udp, name, { auth: authFor(x.b) });
  B.c.close(false);
  assert.equal(S(await A.c.event(254), 254), 2);
  A.c.close();
  const M = await (await new Client(x.udp).open()).secure();
  assert.equal((await M.call(230, { 221: w.str(A.token) }, { secure: true })).ret, 0);
  assert.equal(S(await M.call(226, { 255: w.str(room()), 215: w.byte(1) }), 230), `127.0.0.1:${x.udp}`);
  M.close();
});
test('Photon: AuthOnce path (assumed client behaviour) signs in from the init token', async () => {
  const a = await (await new Client(x.udp).open()).secure();
  const r = await a.call(
    231,
    { 193: w.byte(13), 195: w.byte(0), 210: w.str('us'), ...authFor(x.a) },
    { secure: true },
  );
  const token = S(r, 221);
  const enc = new Map(S(r, 192).map(([k, v]) => [k.value, v.value]));
  assert.equal(enc.get(0), 0);
  assert.equal(enc.get(1).length, 32);
  a.close();
  const b = await new Client(x.udp, { initExtra: token }).open();
  b.secret = enc.get(1);
  assert.equal((await b.wait(m => m.type === 3 && m.code === 231, 'unasked sign-in')).ret, 0);
  assert.equal((await b.call(229, {}, { secure: true })).ret, 0);
  b.close();
});
test('unknown routes are reported without ids or typed text', async () => {
  assert.equal((await api(`/someFeature/${x.a.id}/Bobtest?q=SECRETQUERY`, { user: x.a })).status, 404);
  await sleep(50);
  assert.match(x.out, /GET \(not implemented\) \/someFeature\/\*\/\* 404/);
});
test('LOG AUDIT: no credential, id, name, room or content in any server output', () => {
  assert.ok(x.out.length > 5000);
  const banned = [
    'Alice',
    'alice',
    'Bobtest',
    'bobtest',
    x.world,
    x.avatar,
    'authcookie',
    'SECRETQUERY',
    'STEAMTICKET',
    'wrongpass',
    'VRCPlayer',
    'nickA',
    'Testworld',
    'usr_',
    'region(',
    x.server.secret('admin.secret'),
    x.server.secret('bot.key'),
  ];
  for (const u of Object.values(x.users)) banned.push(u.password, u.token, u.id);
  for (const s of banned) assert.ok(!x.out.includes(s), `log contains ${s.slice(0, 6)}...`);
  for (const f of ['nebulaware.db', 'nebulaware.db-wal']) {
    const stored = fs.readFileSync(path.join(x.server.data, f), 'latin1');
    for (const u of Object.values(x.users))
      assert.ok(!stored.includes(u.password) && !stored.includes(u.token));
  }
});

test('Photon: the server sends rate limits and interest lists, keeps its own events to itself, refreshes profiles', async () => {
  const name = room();
  const A = await joinRoom(x.udp, name, { auth: authFor(x.a) });
  const lim = await A.c.event(34);
  assert.equal(S(lim, 254), 0, 'comes from the server');
  const m = new Map(S(lim, 245).map(([k, v]) => [k.value, v.value]));
  assert.equal(m.get(7), 500);
  assert.equal(m.get(202), 1);
  assert.deepEqual(S(await A.c.event(8), 245), []); // alone
  const B = await joinRoom(x.udp, name, { auth: authFor(x.b) });
  await A.c.wait(e => e.type === 4 && e.code === 8 && S(e, 245).join() === '2', 'A hears that it receives B');
  await B.c.wait(e => e.type === 4 && e.code === 8 && S(e, 245).join() === '1', 'B hears that it receives A');
  assert.equal((await A.c.event(35)).params.get(245).kind, 'null');
  // A forged kick, server message or interest list never reaches the other player.
  for (const code of [2, 33, 8, 34])
    A.c.op(253, { 244: w.byte(code), 245: w.hash([[w.byte(0), w.byte(4)]]), 246: w.byte(1) });
  A.c.op(253, { 244: w.byte(6), 245: w.str('marker') });
  await B.c.event(6);
  assert.ok(!B.c.log.some(e => e.type === 4 && [2, 33, 8, 34].includes(e.code) && S(e, 254) === 1));
  // After a status change on the website, event 40 makes the server send everyone the API's profile.
  await json('/users/' + x.a.id, { user: x.a, method: 'PUT', body: { statusDescription: 'fresh status' } });
  A.c.op(253, { 244: w.byte(40), 245: w.int(8) });
  const p = await B.c.wait(e => e.type === 4 && e.code === 253 && S(e, 253) === 1, 'profile update');
  const user = new Map(S(p, 251).map(([k, v]) => [k.value, v])).get('user');
  assert.equal(
    new Map(user.value.map(([k, v]) => [k.value, v.value])).get('statusDescription'),
    'fresh status',
  );
  // Event 42 cannot be used to impersonate another user.
  A.c.op(253, {
    244: w.byte(42),
    245: w.hash([
      [w.str('user'), w.str('fake')],
      [w.str('inVRMode'), w.bool(true)],
    ]),
  });
  const q = await B.c.wait(
    e => e.type === 4 && e.code === 253 && S(e, 251).some(([k]) => k.value === 'inVRMode'),
    'state update',
  );
  assert.notEqual(new Map(S(q, 251).map(([k, v]) => [k.value, v.value])).get('user'), 'fake');
  A.c.close();
  await B.c.wait(
    e =>
      e.type === 4 &&
      e.code === 8 &&
      S(e, 245).length === 0 &&
      B.c.log.indexOf(e) > B.c.log.findIndex(z => z.code === 254),
    'interest list shrinks',
  );
  B.c.close();
});
test('Photon: nobody counts as blocked until they really are, and blocks reach a room already in progress', async () => {
  const name = room();
  const mods = (e, who) => {
    if (e.type !== 4 || e.code !== 33) return null;
    const m = new Map(S(e, 245).map(([k, v]) => [k.value, v]));
    assert.equal(m.get(0).value, 21);
    assert.equal(m.get(0).kind, 'byte');
    return (who === undefined ? !m.has(1) : m.get(1)?.value === who) ? m : null;
  };
  const A = await joinRoom(x.udp, name, { auth: authFor(x.a) });
  const all = mods(await A.c.wait(e => mods(e), 'lists'));
  assert.deepEqual([all.get(10).kind, all.get(10).value, all.get(11).value], ['int[]', [], []]);
  const B = await joinRoom(x.udp, name, { auth: authFor(x.b) });
  for (const [c, who] of [
    [A.c, 2],
    [B.c, 1],
  ]) {
    const m = mods(await c.wait(e => mods(e, who), 'one by one'), who);
    assert.deepEqual([m.get(10).kind, m.get(10).value, m.get(11).value], ['bool', false, false]);
  }
  await json('/auth/user/playermoderations', {
    user: x.a,
    method: 'POST',
    body: { moderated: x.b.id, type: 'block' },
  });
  A.c.op(253, { 244: w.byte(33), 245: w.nil() });
  await B.c.wait(e => mods(e, 1) && mods(e, 1).get(10).value === true, 'B hears about the block');
  await json('/auth/user/unplayermoderate', {
    user: x.a,
    method: 'PUT',
    body: { moderated: x.b.id, type: 'block' },
  });
  A.c.op(253, { 244: w.byte(33), 245: w.nil() });
  const n = B.c.log.length;
  await B.c.wait(
    e => B.c.log.indexOf(e) >= n && mods(e, 1) && mods(e, 1).get(10).value === false,
    'and about the unblock',
  );
  assert.ok(!A.c.log.some(e => mods(e, 2)?.get(10).value));
  A.c.close();
  B.c.close();
});
