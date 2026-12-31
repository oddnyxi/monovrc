'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Registration, free VRC+, economy stubs and the static website.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const http = require('node:http');
const { Server } = require('./support/server');
const web = fs.mkdtempSync(path.join(os.tmpdir(), 'nebula-web-'));
fs.mkdirSync(path.join(web, 'assets')); // a stand-in for the built website
fs.writeFileSync(
  path.join(web, 'index.html'),
  '<!doctype html><title>Nebulaware</title><link rel="stylesheet" href="/assets/index-1.css"><script type="module" src="/assets/index-1.js"></script>',
);
fs.writeFileSync(path.join(web, 'assets/index-1.js'), 'export {}');
fs.writeFileSync(path.join(web, 'assets/index-1.css'), 'body{}');
let server;
let base;
const call = (p, o = {}) =>
  fetch(base + p, {
    ...o,
    headers: { ...(o.body ? { 'content-type': 'application/json' } : {}), ...o.headers },
    body: o.body && JSON.stringify(o.body),
  });
test.before(async () => {
  server = await Server.start({ registrationsPerHourPerIp: 3, webRoot: web });
  base = server.base;
});
test.after(async () => {
  await server.end();
  fs.rmSync(web, { recursive: true, force: true });
});

test('registration creates an account, signs in, and grants free VRC+', async () => {
  const r = await call('/api/1/auth/register', {
    method: 'POST',
    body: { username: 'Nova Star', password: 'hunter2hunter' },
  });
  assert.equal(r.status, 200);
  const cookie = /auth=(authcookie_[^;]+)/.exec(r.headers.get('set-cookie'))[1];
  const me = await r.json();
  assert.ok(me.id.startsWith('usr_'));
  assert.ok(me.tags.includes('system_supporter'), 'has VRC+ supporter tag');
  const who = await (await call('/api/1/auth/user', { headers: { cookie: `auth=${cookie}` } })).json();
  assert.equal(who.id, me.id);
  const sub = await (
    await call('/api/1/auth/user/subscription', { headers: { cookie: `auth=${cookie}` } })
  ).json();
  assert.deepEqual(sub, []);
});
test('registration is rate-limited and rejects weak/duplicate input', async () => {
  assert.equal(
    (
      await call('/api/1/auth/register', {
        method: 'POST',
        body: { username: 'Nova Star', password: 'longenough1' },
      })
    ).status,
    400,
  ); // duplicate
  assert.equal(
    (await call('/api/1/auth/register', { method: 'POST', body: { username: 'Shorty', password: 'x' } }))
      .status,
    400,
  ); // weak
  // The limit is 3 per hour and earlier tests used part of it, so a short burst trips it.
  let hit429 = false;
  for (let i = 0; i < 8; i++) {
    const r = await call('/api/1/auth/register', {
      method: 'POST',
      headers: { 'x-forwarded-for': `${i}.9.9.9, 10.0.0.1` },
      body: { username: 'User' + i + Math.random().toString(36).slice(2), password: 'longenough1' },
    });
    if (r.status === 429) {
      hit429 = true;
      break;
    }
  }
  assert.ok(hit429, 'rate limiter trips');
});
test('you cannot friend, invite, or notify yourself', async () => {
  const r = await call('/api/1/auth/register', {
    method: 'POST',
    headers: { 'x-forwarded-for': '10.0.0.9' },
    body: { username: 'Echo Solo', password: 'longenough1' },
  });
  const cookie = /auth=(authcookie_[^;]+)/.exec(r.headers.get('set-cookie'))[1];
  const me = await r.json();
  const as = (p, o = {}) => call(p, { ...o, headers: { cookie: `auth=${cookie}`, ...(o.headers || {}) } });
  assert.equal((await as(`/api/1/user/${me.id}/friendRequest`, { method: 'POST' })).status, 400);
  assert.equal(
    (await as(`/api/1/invite/${me.id}`, { method: 'POST', body: { instanceId: 'wrld_x:1' } })).status,
    400,
  );
  assert.equal(
    (await as(`/api/1/user/${me.id}/notification`, { method: 'POST', body: { type: 'invite' } })).status,
    400,
  );
  const fs = await (await as(`/api/1/user/${me.id}/friendStatus`)).json();
  assert.equal(fs.isFriend, false);
});
test('steam transactions are acknowledged as no-ops (no billing)', async () => {
  assert.equal(
    (await call('/api/1/steam/transactions', { method: 'POST', body: { steamId: 'x' } })).status,
    200,
  );
});
test('oculus transaction sync is acknowledged with an empty list', async () => {
  const r = await call('/api/1/oculus/transactions/synchronize', { method: 'PUT', body: {} });
  assert.equal(r.status, 200);
  assert.deepEqual(await r.json(), []);
});
test('the static frontend is served at /', async () => {
  const r = await call('/');
  assert.equal(r.status, 200);
  assert.match(r.headers.get('content-type'), /text\/html/);
  const html = await r.text();
  assert.match(html, /Nebula/i);
});
test('groups can be created, found, joined, left and deleted', async () => {
  const reg = async (name, ip) => {
    const r = await call('/api/1/auth/register', {
      method: 'POST',
      headers: { 'x-forwarded-for': ip },
      body: { username: name, password: 'longenough1' },
    });
    const c = /auth=(authcookie_[^;]+)/.exec(r.headers.get('set-cookie'))[1];
    return async (p, o = {}) => {
      const x = await call('/api/1' + p, { ...o, headers: { cookie: `auth=${c}` } });
      return { status: x.status, body: await x.json() };
    };
  };
  const a = await reg('Group Owner', '10.0.1.1');
  const b = await reg('Group Guest', '10.0.1.2');
  assert.equal(
    (await a('/groups', { method: 'POST', body: { name: 'Star Pups', shortCode: '!!' } })).status,
    400,
  );
  const g = (await a('/groups', { method: 'POST', body: { name: 'Star Pups', shortCode: 'pups' } })).body;
  assert.equal(g.membershipStatus, 'member');
  assert.equal((await b('/groups?query=star')).body[0].id, g.id);
  assert.equal((await b(`/groups/${g.id}/join`, { method: 'POST' })).body.memberCount, 2);
  assert.equal((await b(`/groups/${g.id}/join`, { method: 'POST' })).status, 400);
  assert.equal((await b(`/groups/${g.id}/members`)).body.length, 2);
  assert.equal((await b(`/groups/${g.id}`, { method: 'DELETE' })).status, 403);
  assert.equal((await a(`/groups/${g.id}/leave`, { method: 'POST' })).status, 400);
  assert.equal((await b(`/groups/${g.id}/leave`, { method: 'POST' })).body.memberCount, 1);
  assert.equal((await a(`/groups/${g.id}`, { method: 'DELETE' })).status, 200);
  assert.equal((await a(`/groups/${g.id}`)).status, 404);
});
test('on a public domain, browsers get strict cookies and the game gets plain ones', async t => {
  const s = await Server.start({ publicDomain: 'vrc.example.com' });
  t.after(() => s.end());
  await s.account('Cookie Pup');
  const authorization = 'Basic ' + Buffer.from('Cookie%20Pup:longenough1').toString('base64');
  // Node's fetch sends sec-fetch-mode itself, so the game is imitated with a raw request.
  const login = h =>
    new Promise(ok =>
      http.get(
        { port: s.port, host: '127.0.0.1', path: '/api/1/auth/user', headers: { authorization, ...h } },
        r => {
          r.resume();
          ok(r.headers['set-cookie']);
        },
      ),
    );
  const raw = await login({});
  assert.match(raw[0], /^auth=authcookie_[^;]+; Path=\/; HttpOnly$/);
  assert.equal(raw[1], 'apiKey=nebula; Path=/');
  assert.match((await login({ 'sec-fetch-mode': 'cors' }))[0], /Secure; SameSite=Lax$/);
});
test('password change checks the old one and signs other devices out; the bot key skips the limit', async () => {
  const reg = (n, h) =>
    call('/api/1/auth/register', {
      method: 'POST',
      headers: h,
      body: { username: n, password: 'longenough1' },
    });
  const ck = r => ({ cookie: 'auth=' + /auth=([^;]+)/.exec(r.headers.get('set-cookie'))[1] });
  const r = await reg('Key Pup', { 'x-forwarded-for': '10.0.2.1' });
  const a = ck(r);
  const me = await r.json();
  const basic = p => ({ authorization: 'Basic ' + Buffer.from('Key%20Pup:' + p).toString('base64') });
  const b = ck(await call('/api/1/auth/user', { headers: basic('longenough1') }));
  const put = body => call('/api/1/users/' + me.id, { method: 'PUT', headers: a, body });
  assert.equal((await put({ password: 'newpassword1', currentPassword: 'wrong' })).status, 400);
  assert.equal((await put({ password: 'short', currentPassword: 'longenough1' })).status, 400);
  assert.equal((await put({ password: 'newpassword1', currentPassword: 'longenough1' })).status, 200);
  assert.equal((await call('/api/1/auth/user', { headers: a })).status, 200);
  assert.equal((await call('/api/1/auth/user', { headers: b })).status, 401);
  assert.equal((await call('/api/1/auth/user', { headers: basic('longenough1') })).status, 401);
  assert.equal((await call('/api/1/auth/user', { headers: basic('newpassword1') })).status, 200);
  const key = fs.readFileSync(path.join(server.data, 'bot.key'), 'utf8');
  const h = k => ({ 'x-forwarded-for': '10.0.2.9', 'x-nebula-key': k });
  for (let i = 0; i < 6; i++) assert.equal((await reg('Swarm ' + i, h(key))).status, 200);
  let limited = 0;
  for (let i = 0; i < 5; i++) limited += (await reg('Fake ' + i, h('0'.repeat(64)))).status === 429;
  assert.ok(limited > 0);
});
test('friends and invites: in game vs website, live events, invite details and answers', async () => {
  // A raw client without browser headers, like the game.
  const raw = (m, p, cookie, body, h = {}) =>
    new Promise(ok => {
      const r = http.request(
        {
          port: server.port,
          host: '127.0.0.1',
          method: m,
          path: '/api/1' + p,
          headers: { cookie, 'content-type': 'application/json', ...h },
        },
        x => {
          let b = '';
          x.on('data', c => {
            b += c;
          }).on('end', () =>
            ok({
              status: x.statusCode,
              body: JSON.parse(b),
              cookie: x.headers['set-cookie']?.[0].split(';')[0],
            }),
          );
        },
      );
      r.end(body && JSON.stringify(body));
    });
  const reg = async (n, i) => {
    const r = await raw(
      'POST',
      '/auth/register',
      '',
      { username: n, password: 'longenough1' },
      { 'x-forwarded-for': '10.0.3.' + i },
    );
    return { id: r.body.id, ck: r.cookie };
  };
  const a = await reg('Invite Ann', 1);
  const b = await reg('Invite Bob', 2);
  await server.befriend({ id: a.id, headers: { cookie: a.ck } }, { id: b.id, headers: { cookie: b.ck } });
  await raw('PUT', '/logout', b.ck);
  const got = [];
  const ws = await new Promise((ok, no) => {
    // The game sends VRChat's host name here.
    const s = require('node:net').connect(server.port, '127.0.0.1', () =>
      s.write(
        `GET /_pipeline/?authToken=${a.ck.slice(5)} HTTP/1.1\r\nHost: pipeline.vrchat.cloud\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\r\n`,
      ),
    );
    let buf = Buffer.alloc(0),
      up = false;
    s.on('error', no).on('data', x => {
      buf = Buffer.concat([buf, x]);
      if (!up) {
        const e = buf.indexOf('\r\n\r\n');
        if (e < 0) return;
        if (!buf.toString('latin1', 0, 20).includes('101')) return no(new Error('refused'));
        up = true;
        buf = buf.subarray(e + 4);
        ok(s);
      }
      for (;;) {
        if (buf.length < 2) return;
        let n = buf[1] & 127,
          o = 2;
        if (n === 126) {
          if (buf.length < 4) return;
          n = buf.readUInt16BE(2);
          o = 4;
        }
        if (buf.length < o + n) return;
        const m = JSON.parse(buf.toString('utf8', o, o + n));
        got.push([m.type, JSON.parse(m.content)]);
        buf = buf.subarray(o + n);
      }
    });
  });
  const seen = async t => {
    for (let i = 0; i < 60; i++) {
      const e = got.find(x => x[0] === t);
      if (e) return e[1];
      await new Promise(r => setTimeout(r, 25));
    }
    throw new Error('no ' + t + ' in ' + got.map(x => x[0]));
  };
  const login = { authorization: 'Basic ' + Buffer.from('Invite%20Bob:longenough1').toString('base64') };
  const web = await raw('GET', '/auth/user', '', null, { ...login, 'sec-fetch-mode': 'cors' });
  await raw('GET', '/auth/user/friends', web.cookie, null, { 'sec-fetch-mode': 'cors' });
  assert.equal((await seen('friend-active')).user.state, 'active');
  assert.equal(
    (await raw('GET', '/auth/user/friends?offline=false', a.ck)).body.length,
    0,
    'website only is not in game',
  );
  const g = await raw('GET', '/auth/user', '', null, login);
  await raw('GET', '/auth/user', g.cookie);
  assert.equal((await seen('friend-online')).user.state, 'online');
  assert.equal(
    (await raw('POST', '/invite/' + a.id, g.cookie, { messageSlot: 0 })).status,
    400,
    'nowhere to invite to',
  );
  const w = server.world('Test Den', '--capacity', '8');
  const loc = `${w}:123~private(${b.id})~canRequestInvite~region(us)`;
  await raw('PUT', '/joins', g.cookie, { worldId: loc });
  const moved = await seen('friend-location');
  assert.equal(moved.location, loc);
  assert.equal(moved.canRequestInvite, true);
  assert.equal(moved.world.name, 'Test Den');
  assert.equal((await raw('GET', '/auth/user/friends?offline=false', a.ck)).body[0].location, loc);
  await raw('POST', '/invite/' + a.id, g.cookie, { instanceId: loc, messageSlot: 2 });
  const inv = await seen('notification');
  assert.equal(inv.type, 'invite');
  assert.deepEqual(inv.details, { worldId: loc, worldName: 'Test Den', inviteMessage: 'Message 3' });
  const ans = await raw('POST', `/invite/${inv.id}/response`, a.ck, { responseSlot: 1 });
  assert.equal(ans.body.type, 'inviteResponse');
  assert.equal(JSON.parse(ans.body.details).inResponseTo, inv.id);
  const ask = await raw('POST', '/requestInvite/' + b.id, a.ck, { messageSlot: 0 });
  assert.equal(ask.body.type, 'requestInvite');
  assert.equal(JSON.parse(ask.body.details).requestMessage, 'Message 1');
  const old = await raw('POST', `/user/${a.id}/notification`, g.cookie, {
    type: 'invite',
    message: '',
    details: JSON.stringify({ worldId: loc }),
  });
  assert.equal(JSON.parse(old.body.details).worldName, 'Test Den');
  await raw('PUT', '/users/' + b.id, g.cookie, { status: 'busy' });
  assert.equal((await seen('friend-update')).user.status, 'busy');
  await raw('PUT', '/logout', g.cookie);
  assert.equal((await seen('friend-offline')).userId, b.id);
  ws.destroy();
});

test('roles: trust rank + developerType grant staff powers; worlds keep their real author; diagnostics and guards', async () => {
  const reg = async name => {
    const r = await call('/api/1/auth/register', {
      method: 'POST',
      body: { username: name, password: 'hunter2hunter' },
    });
    return [/auth=(authcookie_[^;]+)/.exec(r.headers.get('set-cookie'))[1], await r.json()];
  };
  const [ack, admin] = await reg('Boss Admin');
  const [mck, mod] = await reg('Mod Squad');
  const [uck] = await reg('Plain Jane');
  const [ock, orig] = await reg('Orig');
  assert.ok(ock);
  const wid = server.world('Test Den Two', '--owner', 'Orig');

  server.command('role', 'Boss Admin', 'admin');
  server.command('role', 'Mod Squad', 'moderator');

  // An admin's own user object carries internal developer, staff and veteran trust.
  const me = await (await call('/api/1/auth/user', { headers: { cookie: `auth=${ack}` } })).json();
  assert.equal(me.developerType, 'internal', 'admin is a VRChat internal developer');
  assert.ok(me.tags.includes('admin_moderator'), 'admin carries the staff tag');
  assert.ok(me.tags.includes('system_trust_veteran'), 'admin shows top trust rank');
  assert.ok(me.tags.includes('admin_world_access'), 'admin gets upload capability tags');

  // A moderator has the staff tag and VRChat's moderator type, but no internal developer or admin rights.
  const modMe = await (await call('/api/1/auth/user', { headers: { cookie: `auth=${mck}` } })).json();
  assert.equal(modMe.developerType, 'moderator');
  assert.ok(modMe.tags.includes('admin_moderator'));
  assert.ok(!modMe.tags.includes('admin_world_access'), 'moderator does not get admin upload caps');

  // A regular user has no staff tags.
  const plainMe = await (await call('/api/1/auth/user', { headers: { cookie: `auth=${uck}` } })).json();
  assert.equal(plainMe.developerType, 'none');
  assert.ok(!plainMe.tags.includes('admin_moderator'));

  // Staff see themselves as the world's author, so that the client sends quick-menu moderation over
  // Photon. Regular users see the real author.
  const asAdmin = await (await call('/api/1/worlds/' + wid, { headers: { cookie: `auth=${ack}` } })).json();
  assert.equal(asAdmin.authorId, admin.id, 'an admin is shown as the world author');
  const asMod = await (await call('/api/1/worlds/' + wid, { headers: { cookie: `auth=${mck}` } })).json();
  assert.equal(asMod.authorId, mod.id, 'a moderator is shown as the world author');
  const asPlain = await (await call('/api/1/worlds/' + wid, { headers: { cookie: `auth=${uck}` } })).json();
  assert.equal(asPlain.authorId, orig.id, 'a regular user sees the real author');
  const inst = await (
    await call('/api/1/worlds/' + wid + '/12345', { headers: { cookie: `auth=${ack}` } })
  ).json();
  assert.equal(inst.world.authorId, admin.id);

  assert.match(server.command('online'), /Boss Admin +admin/);
  assert.throws(() => server.command('role', 'Plain Jane', 'king'));
  for (const h of [{}, { 'x-admin-secret': 'wrong' }, { 'x-admin-secret': 'f'.repeat(64) }])
    assert.equal(
      (
        await call('/_local/admin', {
          method: 'POST',
          headers: h,
          body: { command: 'role', arguments: { name: 'Plain Jane', role: 'admin' } },
        })
      ).status,
      403,
    );
});

test('private instances stay private; you can invite yourself only where you may go', async () => {
  const mk = async n => {
    const u = await server.account(n);
    return { ...u, h: u.headers };
  };
  const [host, pal, other] = [await mk('Room Host'), await mk('Room Pal'), await mk('Room Other')];
  await server.befriend(host, pal);
  const w = server.world('Den');
  const rooms = async u =>
    (await (await call(`/api/1/worlds/${w}`, { headers: u.h })).json()).instances.length;
  const seen = async u => (await (await call(`/api/1/users/${host.id}`, { headers: u.h })).json()).location;
  const self = (u, i) =>
    call(`/api/1/invite/myself/to/${encodeURIComponent(`${w}:${i}`)}`, { method: 'POST', headers: u.h });
  for (const [kind, palSees] of [
    ['private', false],
    ['friends', true],
    ['hidden', true],
  ]) {
    const i = `5~${kind}(${host.id})~region(us)`;
    await call('/api/1/joins', { method: 'PUT', headers: host.h, body: { worldId: `${w}:${i}` } });
    assert.equal(await rooms(host), 1, kind);
    assert.equal(await rooms(pal), palSees ? 1 : 0, kind);
    assert.equal(await rooms(other), 0, kind);
    assert.equal(await seen(other), 'private');
    assert.equal((await self(other, i)).status, 403);
    assert.equal((await self(pal, i)).status, palSees ? 400 : 403, 'allowed, but not in the game yet');
  }
  const pub = '6~region(us)';
  await call('/api/1/joins', { method: 'PUT', headers: host.h, body: { worldId: `${w}:${pub}` } });
  assert.equal(await rooms(other), 1);
  assert.equal(await seen(other), `${w}:${pub}`);
  const ws = await new Promise((ok, no) => {
    const q = http.request({
      port: server.port,
      host: '127.0.0.1',
      path: `/_pipeline?authToken=${other.h.cookie.slice(5)}`,
      headers: {
        connection: 'Upgrade',
        upgrade: 'websocket',
        'sec-websocket-key': 'dGhlIHNhbXBsZSBub25jZQ==',
        'sec-websocket-version': '13',
      },
    });
    q.on('upgrade', (r, s) => ok(s));
    q.on('error', no);
    q.end();
  });
  const got = await (await self(other, pub)).json();
  assert.equal(got.type, 'invite');
  assert.equal(JSON.parse(got.details).worldId, `${w}:${pub}`);
  ws.destroy();
});
test('the website is served with a strict policy, and its pages load on any address', async () => {
  const r = await call('/worlds/wrld_x');
  assert.equal(r.status, 200);
  assert.match(r.headers.get('content-security-policy'), /script-src 'self'/);
  const page = await r.text();
  assert.ok(!/<script(?![^>]*src=)|style=|onclick=/.test(page));
  for (const [, u] of page.matchAll(/(?:src|href)="(\/[^"#]+)"/g))
    assert.equal((await call(u)).status, 200, u);
  assert.equal((await call('/assets/none.js')).status, 404);
  assert.equal((await call('/..%2fconfig.json')).status, 403);
  const tag = (await call('/assets/index-1.js')).headers.get('etag');
  assert.equal((await call('/assets/index-1.js', { headers: { 'if-none-match': tag } })).status, 304);
});
