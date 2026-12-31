'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Nebula's own event, staff commands, pictures, device keys, bans and live events.
const test = require('node:test');
const assert = require('node:assert/strict');
const zlib = require('node:zlib');
const { w } = require('./support/codec');
const { joinRoom, S } = require('./support/client');
const { Server } = require('./support/server');
const fs = require('node:fs');
const path = require('node:path');
let server;
let base;
const people = {};
const call = async (p, { method = 'GET', body, who, headers = {}, raw } = {}) => {
  const r = await fetch(`${base}/api/1${p}`, {
    method,
    headers: {
      ...(body && { 'content-type': 'application/json' }),
      ...(who && { 'x-nebula-auth': people[who].token }),
      ...headers,
    },
    body: raw || (body && JSON.stringify(body)),
  });
  return { status: r.status, body: await r.json().catch(() => null), r };
};
const crc = b => {
  const h = Buffer.alloc(4);
  h.writeUInt32BE(zlib.crc32 ? zlib.crc32(b) : 0);
  return h;
};
const chunk = (t, d) => {
  const n = Buffer.alloc(4);
  n.writeUInt32BE(d.length);
  const x = Buffer.concat([Buffer.from(t), d]);
  return Buffer.concat([n, x, crc(x)]);
};
const png = (W, H) => {
  const h = Buffer.alloc(13);
  h.writeUInt32BE(W, 0);
  h.writeUInt32BE(H, 4);
  h[8] = 8;
  h[9] = 2;
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 13, 10, 26, 10]),
    chunk('IHDR', h),
    chunk('IDAT', zlib.deflateSync(Buffer.alloc((W * 3 + 1) * H))),
    chunk('IEND', Buffer.alloc(0)),
  ]);
};
test.before(async () => {
  server = await Server.start();
  base = server.base;
  for (const [n, role] of [['Boss', 'admin'], ['Mod', 'moderator'], ['Asuka'], ['Pugls'], ['Plain']])
    people[n] = await server.account(n, role);
});
test.after(() => server.end());

const enter = async (n, room, hello = true) => {
  const j = await joinRoom(server.udp, room, {
    auth: {
      217: w.byte(0),
      216: w.str(`token=${people[n].token}&user=${people[n].id}`),
      225: w.str(people[n].id),
    },
  });
  assert.ok(j.c, `${n} got in`);
  const c = j.c;
  c.nr = j.actor;
  if (hello) {
    rpc(c, 'hello', { v: '3.0.0' });
    c.room = await heard(c, 'nb.room');
  }
  return c;
};
const rpc = (c, name, d, to) =>
  c.op(253, { 244: w.byte(177), 245: w.str(JSON.stringify({ n: name, d, ...(to && { to }) })) });
const calls = c => c.log.filter(m => m.type === 4 && m.code === 177).map(m => JSON.parse(S(m, 245)));
const heard = (c, name, from = 0) =>
  c.until(
    () =>
      calls(c)
        .slice(from)
        .find(x => x.n === name),
    name,
  );

test('nameplates carry the group someone picked', async () => {
  const mk = async (who, name, shortCode) =>
    (await call('/groups', { method: 'POST', who, body: { name, shortCode } })).body;
  const one = await mk('Asuka', 'Moon Club', 'MOON');
  const two = await mk('Asuka', 'Night Shift', 'NIGHT');
  assert.equal(one.isRepresenting, true);
  assert.equal(
    (await call(`/groups/${two.id}/representation`, { method: 'PUT', who: 'Pugls', body: {} })).status,
    400,
  );
  await call(`/groups/${two.id}/representation`, {
    method: 'PUT',
    who: 'Asuka',
    body: { isRepresenting: true },
  });
  const b = await enter('Pugls', 'st');
  const a = await enter('Asuka', 'st');
  assert.deepEqual((await heard(b, 'nb.here')).d.group, { name: 'Night Shift', code: 'NIGHT' });
  await call(`/groups/${two.id}/representation`, {
    method: 'PUT',
    who: 'Asuka',
    body: { isRepresenting: false },
  });
  const c = await enter('Asuka', 'st2');
  const d = await enter('Pugls', 'st2');
  assert.equal(d.room.d.people[0].group, undefined);
  for (const x of [a, b, c, d]) x.close();
});

test('calls reach others with the loader, stamped by the server; plain games never see them', async () => {
  const [a, b, plain] = [
    await enter('Asuka', 'r1'),
    await enter('Pugls', 'r1'),
    await enter('Plain', 'r1', false),
  ];
  assert.equal(b.room.d.people.length, 1);
  assert.equal((await heard(a, 'nb.here')).d.nr, b.nr);
  rpc(a, 'wave', { big: true });
  const got = await heard(b, 'wave');
  assert.deepEqual([got.d, got.from, got.role], [{ big: true }, a.nr, 'user']);
  rpc(a, 'nb.freeze', {});
  rpc(a, 'Bad Name', {});
  a.op(253, { 244: w.byte(177), 245: w.str('not json') });
  a.op(253, { 244: w.byte(177), 245: w.str(JSON.stringify({ n: 'big', d: 'x'.repeat(5000) })) });
  rpc(a, 'end', null, [b.nr]);
  await heard(b, 'end');
  assert.ok(!calls(b).some(x => ['nb.freeze', 'Bad Name', 'big'].includes(x.n)));
  assert.equal(calls(plain).length, 0);
  rpc(a, 'plate', { line: 'hi <b>there', color: 'FF6BB5' });
  const p = await b.until(() => calls(b).find(x => x.n === 'nb.here' && x.d.plate), 'plate');
  assert.deepEqual(p.d.plate, { line: 'hi  b there', color: 'ff6bb5' });
  const late = await enter('Mod', 'r1');
  assert.equal(late.room.d.people.find(x => x.nr === a.nr).plate.color, 'ff6bb5');
  assert.equal(late.room.d.you, 'moderator');
  const n = calls(b).length;
  for (let i = 0; i < 200; i++) rpc(a, 'spam', i);
  await a.until(() => !a.unacked.size, 'all sent');
  await new Promise(r => setTimeout(r, 200));
  assert.ok(calls(b).length - n < 80, `${calls(b).length - n} got through`);
  for (const c of [a, b, plain, late]) c.close();
});
test('staff commands work by rank, checked by the server', async () => {
  const [boss, mod, a, plain] = [
    await enter('Boss', 'r2'),
    await enter('Mod', 'r2'),
    await enter('Asuka', 'r2'),
    await enter('Plain', 'r2', false),
  ];
  rpc(a, 'staff', { do: 'freeze', target: mod.nr });
  assert.match((await heard(a, 'nb.reply')).d.text, /Only staff/);
  rpc(mod, 'staff', { do: 'freeze', target: boss.nr });
  assert.match((await heard(mod, 'nb.reply')).d.text, /same rank/);
  assert.ok(
    !calls(mod)
      .concat(calls(boss))
      .some(x => x.n === 'nb.freeze'),
  );
  let n = calls(mod).length;
  rpc(mod, 'staff', { do: 'everyone', text: 'x' });
  assert.match((await heard(mod, 'nb.reply', n)).d.text, /Only admins/);
  rpc(mod, 'staff', { do: 'freeze', target: a.nr });
  const f = await heard(a, 'nb.freeze');
  assert.deepEqual([f.d.by, f.role, f.from], ['Mod', 'moderator', mod.nr]);
  rpc(boss, 'staff', { do: 'notice', text: 'hello <all>' });
  assert.equal((await heard(a, 'nb.notice')).d.text, 'hello  all');
  n = calls(boss).length;
  rpc(boss, 'staff', { do: 'freeze', target: plain.nr });
  assert.match((await heard(boss, 'nb.reply', n)).d.text, /only Kick/);
  rpc(boss, 'staff', { do: 'kick', target: plain.nr, text: 'bye' });
  assert.match(S(await plain.event(2), 245), /Boss removed you.*bye/);
  assert.equal(S(await a.event(254), 254), plain.nr);
  for (const c of [boss, mod, a]) c.close();
  plain.close(false);
});
test('pictures: small real images only, shown to everyone, replaced and removed', async () => {
  const set = raw =>
    call('/nebula/picture', { method: 'PUT', who: 'Asuka', raw, headers: { 'content-type': 'image/png' } });
  assert.equal((await set(Buffer.from('<svg>'))).status, 400);
  assert.equal((await set(png(4000, 20))).status, 400);
  assert.equal((await set(Buffer.concat([png(64, 64), Buffer.alloc(1 << 20)]))).status, 413);
  const one = await set(png(128, 128));
  assert.equal(one.status, 200);
  assert.match(one.body.userIcon, /\/api\/1\/file\/file_/);
  const seen = (await call(`/users/${people.Asuka.id}`, { who: 'Pugls' })).body;
  assert.equal(seen.userIcon, one.body.userIcon);
  const get = u => fetch(base + new URL(u).pathname);
  const r = await get(seen.userIcon);
  assert.equal(r.headers.get('content-type'), 'image/png');
  const files = async () => (await call('/files', { who: 'Asuka' })).body.length;
  await set(png(64, 64));
  assert.equal(await files(), 1);
  assert.equal((await get(one.body.userIcon)).status, 404);
  assert.equal((await call('/nebula/picture', { method: 'DELETE', who: 'Asuka' })).body.userIcon, '');
  assert.equal(await files(), 0);
});
test('a device key signs in once it is made, and can be taken back', async () => {
  const k = (await call('/nebula/keys', { method: 'POST', who: 'Pugls', body: { name: 'My PC' } })).body;
  const signIn = key =>
    call('/auth/user', {
      headers: { authorization: `Basic ${Buffer.from(`Pugls:${key}`).toString('base64')}` },
    });
  assert.equal((await signIn(k.key)).body.id, people.Pugls.id);
  assert.equal((await signIn(k.key + 'x')).status, 401);
  for (const f of fs.readdirSync(server.data).filter(f => /db/.test(f)))
    assert.ok(!fs.readFileSync(path.join(server.data, f)).includes(k.key), 'only a hash is kept');
  assert.ok(!('hash' in (await call('/nebula/keys', { who: 'Pugls' })).body[0]));
  assert.equal((await call(`/nebula/keys/${k.id}`, { method: 'DELETE', who: 'Asuka' })).status, 404);
  await call(`/nebula/keys/${k.id}`, { method: 'DELETE', who: 'Pugls' });
  assert.equal((await signIn(k.key)).status, 401);
  assert.equal((await call('/auth/user', { who: 'Pugls', headers: { 'x-nebula-out': '1' } })).status, 401);
  assert.equal((await call('/nebula/info')).body.photon, `127.0.0.1:${server.udp}`);
});
test('live events arrive at once, and none are lost in between', async () => {
  const first = (await call('/nebula/events', { who: 'Pugls' })).body;
  const next = s => call(`/nebula/events?boot=${first.boot}&since=${s}`, { who: 'Pugls' });
  const waiting = next(first.seq);
  await new Promise(r => setTimeout(r, 100));
  const t = Date.now();
  await call(`/user/${people.Pugls.id}/friendRequest`, { method: 'POST', who: 'Asuka' });
  const e = (await waiting).body;
  assert.ok(Date.now() - t < 1000);
  assert.equal(e.events[0].type, 'notification');
  assert.equal(e.events[0].data.senderUsername, 'Asuka');
  await call(`/user/${people.Pugls.id}/friendRequest`, { method: 'POST', who: 'Mod' });
  const l = (await next(e.seq)).body.events;
  assert.equal(l.length, 1);
  assert.equal(l[0].data.senderUsername, 'Mod');
  assert.deepEqual((await call(`/nebula/events?boot=old&since=0`, { who: 'Pugls' })).body.events, []);
});
test('a voice that a bot repeats stays away from those who muted the person', async () => {
  const speaker = await enter('Pugls', 'copy');
  const listener = await enter('Asuka', 'copy');
  const bot = await enter('Mod', 'copy', false);
  const ear = await enter('Boss', 'copy', false);
  for (const b of [bot, ear]) rpc(b, 'hello', { v: 'bot', bot: 1 });
  const voice = c => {
    const b = Buffer.alloc(40);
    b.writeInt32LE(c.nr, 0);
    c.op(253, { 244: w.byte(1), 245: w.bytes(b), 246: w.byte(0) });
  };
  const from = (c, nr) => c.log.filter(m => m.type === 4 && m.code === 1 && S(m, 254) === nr).length;
  const pause = ms => new Promise(r => setTimeout(r, ms));

  await pause(100);
  voice(speaker);
  await pause(200);
  assert.equal(from(listener, speaker.nr), 1);
  assert.equal(from(ear, speaker.nr), 0, 'bots are not sent voice');
  rpc(ear, 'repeat', { who: speaker.nr, hear: 1 });
  rpc(bot, 'repeat', { who: speaker.nr, hear: 0 });
  await pause(100);
  voice(speaker);
  await pause(200);
  assert.equal(from(ear, speaker.nr), 1, 'unless one asked');
  assert.equal(from(bot, speaker.nr), 0);
  voice(bot);
  await pause(200);
  assert.equal(from(listener, bot.nr), 1);

  await call('/auth/user/playermoderations', {
    method: 'POST',
    who: 'Asuka',
    body: { moderated: people.Pugls.id, type: 'mute' },
  });
  await pause(11000); // Photon looks again every ten seconds
  voice(bot);
  await pause(200);
  assert.equal(from(listener, bot.nr), 1, 'muted is muted');
  assert.equal(from(speaker, bot.nr), 2, 'the others still hear it');
  for (const c of [speaker, listener, bot, ear]) c.close(false);
});
test('a ban ends everything at once, and only the right people can give one', async () => {
  const a = await enter('Asuka', 'r3');
  const ban = (who, n) =>
    call('/nebula/staff', { method: 'POST', who, body: { do: 'ban', user: people[n].id, text: 'be nice' } });
  assert.equal((await ban('Pugls', 'Asuka')).status, 403);
  assert.equal((await ban('Mod', 'Boss')).status, 403);
  assert.equal((await ban('Mod', 'Asuka')).status, 200);
  assert.match((await call('/auth/user', { who: 'Asuka' })).body.error.message, /banned.*be nice/);
  assert.equal(
    (
      await call('/auth/user', {
        headers: { authorization: `Basic ${Buffer.from('Asuka:longenough1').toString('base64')}` },
      })
    ).status,
    403,
  );
  assert.match(
    S(await a.until(() => a.log.find(m => m.type === 4 && m.code === 2), 'the ban', 13000), 245),
    /banned/,
  );
  assert.equal((await call('/nebula/bans', { who: 'Mod' })).body.length, 1);
  await call('/nebula/staff', { method: 'POST', who: 'Boss', body: { do: 'unban', user: people.Asuka.id } });
  assert.equal((await call('/auth/user', { who: 'Asuka' })).status, 200);
  a.close(false);
});

test('the moderation route enforces logout and ban, for staff only', async () => {
  const post = (who, type) =>
    call(`/user/${people.Pugls.id}/moderations`, { method: 'POST', who, body: { type } });
  assert.equal((await post('Asuka', 'ban')).status, 403);
  assert.equal((await post('Mod', 'forcelogout')).status, 200);
  assert.equal((await call('/auth/user', { who: 'Pugls' })).status, 401);
  assert.equal((await post('Mod', 'ban')).status, 200);
});

const wait = (ms) => new Promise((r) => setTimeout(r, ms));
test('staff can sign someone out with event 2, and others cannot', async () => {
  const boss = await enter('Boss', 'r9');
  const asuka = await enter('Asuka', 'r9');
  await wait(200);
  const gone = (c) => c.log.some((e) => e.type === 4 && e.code === 2);
  rpc(asuka, 'staff', { do: 'logout', target: boss.nr });
  await wait(300);
  assert.ok(!gone(boss));
  rpc(boss, 'staff', { do: 'logout', target: asuka.nr });
  await wait(300);
  assert.ok(gone(asuka));
  boss.close(false);
  asuka.close(false);
});

test('bring, warp and gain reach a player without the mod as event 33', async () => {
  const boss = await enter('Boss', 'r10');
  const plain = await enter('Asuka', 'r10', false);
  const got = () => plain.log.filter((e) => e.type === 4 && e.code === 33).length;
  for (const [what, text] of [['bring', ''], ['warp', 'wrld_a:12345'], ['gain', '18']]) {
    const before = got();
    rpc(boss, 'staff', { do: what, target: plain.nr, text });
    await wait(300);
    assert.equal(got(), before + 1, what);
  }
  boss.close(false);
  plain.close(false);
});

test('a ban from the game drops the player at once with event 2', async () => {
  const boss = await enter('Boss', 'r11');
  const plain = await enter('Asuka', 'r11', false);
  rpc(boss, 'staff', { do: 'ban', target: plain.nr, text: 'be nice' });
  assert.match(S(await plain.event(2), 245), /Boss banned you: be nice/);
  boss.close(false);
  plain.close(false);
});
