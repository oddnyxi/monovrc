'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Uploads of avatars, worlds and pictures in the SDK's way, and everything that must be refused.
const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');
const { Server, bundle } = require('./support/server');
let server;
let base;
let dir;
const U = {};
const png = () =>
  Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 13, 10, 26, 10]), crypto.randomBytes(300)]);
const md5 = b => crypto.createHash('md5').update(b).digest('base64');
const call = async (who, p, method = 'GET', body, headers = {}) => {
  const r = await fetch(`${base}/api/1${p}`, {
    method,
    headers: {
      ...(who && { cookie: `auth=${U[who].token}` }),
      ...(body && { 'content-type': 'application/json' }),
      ...headers,
    },
    body: body && JSON.stringify(body),
  });
  return { status: r.status, body: await r.json().catch(() => null) };
};
const ok = async (...a) => {
  const r = await call(...a);
  assert.equal(r.status, 200, `${a[2] || 'GET'} ${a[1]} -> ${r.status} ${JSON.stringify(r.body)}`);
  return r.body;
};
const put = (url, buf, headers = {}) => fetch(url, { method: 'PUT', body: buf, headers }); // no cookie: storage never gets one
async function upload(who, buf, ext, { fid, signature = true, part } = {}) {
  const f = fid
    ? { id: fid }
    : await ok(who, '/file', 'POST', { name: 'Test file', mimeType: 'text/html', extension: ext });
  const sig = crypto.randomBytes(60);
  const v = await ok(who, `/file/${f.id}`, 'POST', {
    fileMd5: md5(buf),
    fileSizeInBytes: buf.length,
    ...(signature && { signatureMd5: md5(sig), signatureSizeInBytes: sig.length }),
  });
  const n = v.versions.length - 1;
  assert.equal(v.versions[n].version, n);
  assert.equal(v.versions[n].status, 'waiting');
  assert.equal(v.versions[n].file.status, 'waiting');
  const etags = [];
  if (part)
    for (let i = 0; i * part < buf.length; i++) {
      const { url } = await ok(who, `/file/${f.id}/${n}/file/start?partNumber=${i + 1}`, 'PUT');
      const r = await put(url, buf.subarray(i * part, (i + 1) * part));
      assert.equal(r.status, 200);
      etags.push(r.headers.get('etag'));
    }
  else {
    const { url } = await ok(who, `/file/${f.id}/${n}/file/start`, 'PUT');
    const r = await put(url, buf, { 'content-md5': md5(buf) });
    assert.equal(r.status, 200);
    assert.equal((await put(url, buf)).status, 403, 'a link works once');
  }
  let done = await ok(who, `/file/${f.id}/${n}/file/finish`, 'PUT', part ? { etags } : undefined);
  if (signature) {
    assert.equal(done.versions[n].status, 'waiting');
    const { url } = await ok(who, `/file/${f.id}/${n}/signature/start`, 'PUT');
    await put(url, sig);
    done = await ok(who, `/file/${f.id}/${n}/signature/finish`, 'PUT');
  }
  assert.equal(done.versions[n].status, 'complete');
  return { id: f.id, n, url: done.versions[n].file.url, view: done };
}
test.before(async () => {
  server = await Server.start({ maxAvatarMB: 60, maxImageMB: 1, storagePerUserMB: 200 });
  base = server.base;
  dir = server.data;
  for (const [n, role] of [['ann'], ['ben'], ['mod', 'moderator']]) U[n] = await server.account(n, role);
});
test.after(() => server.end());

test('an avatar goes from reserved to uploaded, worn, updated and deleted', async () => {
  const a = await ok('ann', '/avatars', 'POST', {
    name: 'Star Pup',
    platform: 'standalonewindows',
    assetVersion: 1,
  });
  assert.equal(a.releaseStatus, 'private');
  assert.equal(a.pendingUpload, true);
  assert.equal((await call('ann', `/avatars/${a.id}/select`, 'PUT')).status, 400);
  const b = bundle();
  const f = await upload('ann', b, '.vrca');
  const pic = await upload('ann', png(), '.png');
  const done = await ok('ann', `/avatars/${a.id}`, 'PUT', {
    assetUrl: f.url,
    imageUrl: pic.url,
    description: 'hi',
    tags: ['author_tag_pup', 'admin_moderator', 'system_trust_legend'],
    platform: 'standalonewindows',
    unityVersion: '2019.4.31f1',
    releaseStatus: 'private',
  });
  assert.equal(done.pendingUpload, undefined);
  assert.equal(done.assetUrl, f.url);
  assert.equal(done.imageUrl, pic.url);
  assert.deepEqual(done.tags, ['author_tag_pup']);
  assert.equal(done.unityPackages[0].platform, 'standalonewindows');
  const got = await fetch(f.url);
  assert.equal(got.headers.get('content-type'), 'application/x-avatar');
  assert.equal(got.headers.get('x-content-type-options'), 'nosniff');
  assert.deepEqual(Buffer.from(await got.arrayBuffer()), b);
  assert.equal((await fetch(done.thumbnailImageUrl)).headers.get('content-type'), 'image/png');
  // Private: only Ann sees it. Public: Ben can wear it.
  assert.equal((await call('ben', `/avatars/${a.id}`)).status, 404);
  assert.equal((await call('ben', `/avatars/${a.id}/select`, 'PUT')).status, 404);
  assert.ok(!(await ok('ben', '/avatars')).some(x => x.id === a.id));
  assert.ok(
    (await ok('ann', '/avatars?user=me&releaseStatus=all&sort=updated&order=descending')).some(
      x => x.id === a.id,
    ),
  );
  await ok('ann', `/avatars/${a.id}`, 'PUT', { releaseStatus: 'public' });
  const me = await ok('ben', `/avatars/${a.id}/select`, 'PUT');
  assert.equal(me.currentAvatar, a.id);
  assert.equal(me.currentAvatarAssetUrl, f.url);
  assert.equal((await call('ben', `/avatars/${a.id}`, 'PUT', { name: 'Mine now' })).status, 403);
  assert.equal((await call('ben', `/avatars/${a.id}`, 'DELETE')).status, 403);
  // Builds for PC and Quest exist side by side.
  const f2 = await upload('ann', bundle(), '.vrca', { fid: f.id });
  assert.equal(f2.n, 2);
  const q = await upload('ann', bundle(), '.vrca');
  await ok('ann', `/avatars/${a.id}`, 'PUT', { assetUrl: f2.url, platform: 'standalonewindows' });
  const both = await ok('ann', `/avatars/${a.id}`, 'PUT', { assetUrl: q.url }, { 'x-platform': 'android' });
  assert.equal(both.assetUrl, f2.url);
  assert.deepEqual(both.unityPackages.map(x => x.platform).sort(), ['android', 'standalonewindows']);
  assert.equal(new Set(both.unityPackages.map(x => x.id)).size, 2);
  assert.equal((await call('ann', `/file/${f.id}`, 'DELETE')).status, 400, 'files in use stay');
  await ok('ann', `/avatars/${a.id}`, 'DELETE');
  assert.notEqual((await ok('ben', '/auth/user')).currentAvatar, a.id);
  assert.equal((await fetch(f2.url)).status, 404);
  assert.equal((await fetch(q.url)).status, 404);
  assert.ok(!fs.readdirSync(path.join(dir, 'files')).some(n => n.startsWith(f.id)));
});
test('big files go up in parts, can be resumed, and are put back together exactly', async () => {
  const b = bundle(5_000_000);
  const f = await upload('ann', b, '.vrca', { part: 1 << 20 });
  assert.deepEqual(Buffer.from(await (await fetch(f.url)).arrayBuffer()), b);
  const left = fs.readdirSync(path.join(dir, 'files')).filter(n => n.startsWith(f.id));
  assert.equal(left.length, 2, 'only the file and its signature remain');
  const v = await ok('ann', `/file/${f.id}`, 'POST', { fileMd5: md5(b), fileSizeInBytes: b.length });
  const at = `/file/${f.id}/${v.versions.length - 1}/file`;
  assert.equal((await ok('ann', `${at}/status`)).nextPartNumber, 0);
  await put((await ok('ann', `${at}/start?partNumber=1`, 'PUT')).url, b.subarray(0, 1000));
  const s = await ok('ann', `${at}/status`);
  assert.equal(s.nextPartNumber, 1);
  assert.equal(s.etags.length, 1);
  assert.equal((await call('ann', `${at}/start?partNumber=3`, 'PUT')).status, 400, 'no gaps');
  assert.equal((await call('ann', `${at}/finish`, 'PUT', { etags: s.etags })).status, 400, 'incomplete');
  assert.equal((await ok('ann', `/file/${f.id}/2`, 'DELETE')).versions.length, 2);
});
test('damaged, oversized, disguised and foreign uploads are refused', async () => {
  const b = bundle();
  const make = async (ext, body, who = 'ann') => {
    const f = await ok(who, '/file', 'POST', { name: 'x', extension: ext });
    return { f, r: await call(who, `/file/${f.id}`, 'POST', body) };
  };
  for (const ext of ['.html', '.js', '.svg', '', '.exe', '../x', 'constructor'])
    assert.equal((await call('ann', '/file', 'POST', { name: 'x', extension: ext })).status, 400, ext);
  assert.equal((await make('.vrca', { fileMd5: md5(b), fileSizeInBytes: 61 << 20 })).r.status, 413);
  assert.equal((await make('.vrca', { fileMd5: 'nope', fileSizeInBytes: 5 })).r.status, 400);
  assert.equal((await make('.vrca', { fileMd5: md5(b), fileSizeInBytes: 1.5 })).r.status, 400);
  const { f } = await make('.vrca', { fileMd5: md5(b), fileSizeInBytes: b.length });
  const at = `/file/${f.id}/1/file`;
  const link = async () => (await ok('ann', `${at}/start`, 'PUT')).url;
  assert.equal((await call('ben', `${at}/start`, 'PUT')).status, 403);
  assert.equal((await call('ben', `/file/${f.id}`, 'DELETE')).status, 403);
  assert.equal((await call(null, `${at}/start`, 'PUT')).status, 401);
  assert.equal((await call('ann', `/file/${f.id}/1/constructor/start`, 'PUT')).status, 404);
  assert.equal((await put(`${base}/api/1/upload/${'a'.repeat(64)}`, b)).status, 403);
  assert.equal((await put(await link(), Buffer.concat([b, b]))).status, 413);
  assert.equal((await put(await link(), b, { 'content-md5': md5(png()) })).status, 400);
  // More bytes than announced, without a content-length.
  const url = new URL(await link());
  const code = await new Promise(r => {
    const q = http.request(url, { method: 'PUT' }, m => {
      m.resume();
      r(m.statusCode);
    });
    q.on('error', () => r('cut'));
    q.write(b);
    q.end(b);
  });
  assert.ok([413, 'cut'].includes(code), String(code));
  const wrong = Buffer.from(b);
  wrong[50] ^= 1;
  await put(await link(), wrong);
  assert.equal((await call('ann', `${at}/finish`, 'PUT')).status, 400);
  assert.equal((await fetch(`${base}/api/1${at}`)).status, 404, 'unfinished files are not served');
  await put(await link(), b);
  await ok('ann', `${at}/finish`, 'PUT');
  const fake = Buffer.from('<script>alert(1)</script>');
  const g = await make('.png', { fileMd5: md5(fake), fileSizeInBytes: fake.length });
  await put((await ok('ann', `/file/${g.f.id}/1/file/start`, 'PUT')).url, fake);
  assert.equal((await call('ann', `/file/${g.f.id}/1/file/finish`, 'PUT')).status, 400);
  assert.ok(
    !fs.readdirSync(path.join(dir, 'files')).some(n => /\.tmp$|\.part/.test(n)),
    'nothing left behind',
  );
  // Refused: another user's file, the wrong kind of file, a build from a newer Unity, a taken id.
  const mine = `${base}/api/1${at}`;
  const av = { name: 'x', assetUrl: mine };
  assert.equal((await call('ben', '/avatars', 'POST', av)).status, 403);
  const pic = await upload('ann', png(), '.png');
  assert.equal((await call('ann', '/avatars', 'POST', { name: 'x', assetUrl: pic.url })).status, 400);
  assert.equal(
    (await call('ann', '/avatars', 'POST', { name: 'x', assetUrl: 'https://example.com/a.vrca' })).status,
    400,
  );
  const newer = await upload('ann', bundle(4000, '2022.3.22f1'), '.vrca');
  const r = await call('ann', '/avatars', 'POST', { name: 'x', assetUrl: newer.url });
  assert.equal(r.status, 400);
  assert.match(r.body.error.message, /2022\.3\.22f1/);
  const a = await ok('ann', '/avatars', 'POST', av);
  assert.equal((await call('ben', '/avatars', 'POST', { name: 'x', id: a.id })).status, 403);
  assert.equal((await call('ben', '/avatars', 'POST', { name: 'x', id: '__proto__' })).status, 400);
  for (const p of ['/avatars/__proto__', '/file/constructor', '/users/__proto__', '/worlds/toString'])
    assert.equal((await call('ann', p)).status, 404, p);
  assert.equal(
    (await call('mod', `/avatars/${a.id}`, 'PUT', { name: 'z' })).status,
    403,
    'moderators remove, they do not edit',
  );
  assert.equal((await call('mod', `/avatars/${a.id}`, 'DELETE')).status, 200);
});
test('storage is limited per person', async () => {
  const big = { fileMd5: md5(Buffer.from('x')), fileSizeInBytes: 55 << 20 };
  const ids = [];
  let last;
  for (let i = 0; i < 6; i++) {
    const f = await ok('ben', '/file', 'POST', { name: 'x', extension: '.vrca' });
    ids.push(f.id);
    last = (await call('ben', `/file/${f.id}`, 'POST', big)).status;
    if (last !== 200) break;
  }
  assert.equal(last, 413);
  assert.equal(ids.length, 4);
  assert.equal((await ok('ben', '/files/usage')).usedBytes, 3 * (55 << 20));
  for (const i of ids) assert.equal((await call('ben', `/file/${i}`, 'DELETE')).status, 200);
  assert.equal((await ok('ben', '/files/usage')).usedBytes, 0);
});
test('worlds: upload under a chosen id, publish, take back, delete', async () => {
  const id = `wrld_${crypto.randomUUID()}`;
  assert.equal((await call('ann', `/worlds/${id}`)).status, 404);
  assert.equal((await ok('ann', `/worlds/${id}/publish`)).canPublish, true);
  const f = await upload('ann', bundle(), '.vrcw');
  assert.equal(
    (await call('ann', '/worlds', 'POST', { id, name: 'Den', assetUrl: f.url, capacity: 900 })).status,
    400,
  );
  assert.equal((await call('ann', `/worlds/${id}`)).status, 404, 'a refused world is not half made');
  const w = await ok('ann', '/worlds', 'POST', {
    id,
    name: 'Den',
    assetUrl: f.url,
    capacity: 20,
    recommendedCapacity: 10,
    releaseStatus: 'private',
    assetVersion: 4,
  });
  assert.equal(w.id, id);
  assert.equal(w.capacity, 20);
  assert.ok(!(await ok('ben', '/worlds')).some(x => x.id === id));
  assert.equal((await ok('ben', `/worlds/${id}`)).name, 'Den', 'an invited friend can still load it');
  assert.equal((await call('ben', `/worlds/${id}/publish`, 'PUT')).status, 403);
  await ok('ann', `/worlds/${id}/publish`, 'PUT');
  assert.ok((await ok('ben', '/worlds')).some(x => x.id === id));
  await ok('ann', `/worlds/${id}/publish`, 'DELETE');
  assert.equal((await ok('ann', `/worlds/${id}`)).releaseStatus, 'private');
  await ok('ann', `/worlds/${id}`, 'DELETE');
  assert.equal((await call('ann', `/worlds/${id}`)).status, 404);
  assert.equal((await fetch(f.url)).status, 404);
});
test('agreements, favorites, moderations and account deletion', async () => {
  const q = '/agreement?agreementCode=content.copyright.owned&contentId=avtr_1&version=1';
  assert.equal((await ok('ann', q)).agreed, false);
  await ok('ann', '/agreement', 'POST', {
    agreementCode: 'content.copyright.owned',
    contentId: 'avtr_1',
    version: 1,
  });
  assert.equal((await ok('ann', q)).agreed, true);
  assert.equal((await ok('ann', q.replace('avtr_1', 'avtr_2'))).agreed, false);
  const m = await ok('ann', '/auth/user/playermoderations', 'POST', { moderated: U.ben.id, type: 'mute' });
  assert.equal((await call('ben', `/auth/user/playermoderations/${m.id}`)).status, 404);
  await ok('ann', `/auth/user/playermoderations/${m.id}`, 'DELETE');
  const f = await ok('ann', '/favorites', 'POST', {
    type: 'friend',
    favoriteId: U.ben.id,
    tags: ['group_0'],
  });
  assert.equal((await ok('ann', `/favorites/${f.id}`)).id, f.id);
  await ok('ann', `/favorite/group/friend/group_0/${U.ann.id}`, 'DELETE');
  assert.equal((await call('ann', `/favorites/${f.id}`)).status, 404);
  const file = await upload('ben', bundle(), '.vrca');
  await ok('ben', '/avatars', 'POST', { name: 'Gone soon', assetUrl: file.url });
  assert.equal((await call('ben', `/user/${U.ben.id}/delete`, 'PUT', { password: 'wrong' })).status, 400);
  assert.equal(
    (await call('ann', `/user/${U.ben.id}/delete`, 'PUT', { password: 'longenough1' })).status,
    403,
  );
  await ok('ben', `/user/${U.ben.id}/delete`, 'PUT', { password: 'longenough1' });
  assert.equal((await call('ben', '/auth/user')).status, 401);
  assert.equal((await call('ann', `/users/${U.ben.id}`)).status, 404);
  assert.equal((await fetch(file.url)).status, 404);
});
