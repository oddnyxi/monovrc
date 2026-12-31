'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Persistence: restarts, backups, and accounts from the Node.js server.
const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const { Server, bundle } = require('./support/server');
const get = async (s, p, headers) => {
  const r = await fetch(`${s.base}/api/1${p}`, { headers });
  return { status: r.status, body: await r.json().catch(() => null) };
};

test('a restart keeps accounts, friends, worlds and sign-ins', async t => {
  const s = await Server.start();
  t.after(() => s.end());
  const a = await s.account('Stay Ann');
  const b = await s.account('Stay Ben');
  await s.befriend(a, b);
  const world = s.world('Kept');
  await s.stop();
  await s.run();
  const me = await get(s, '/auth/user', a.headers);
  assert.equal(me.status, 200);
  assert.deepEqual(me.body.friends, [b.id]);
  assert.equal((await get(s, `/worlds/${world}`, a.headers)).body.name, 'Kept');
});

test('commands work with the server off, and a backup opens on its own', async t => {
  const s = await Server.start();
  t.after(() => s.end());
  await s.account('Backed Up');
  const copy = path.join(s.dir, 'copy.db');
  s.command('backup', copy);
  await s.stop();
  assert.match(s.command('add-user', 'While Off'), /Password, shown once/);
  assert.match(s.command('list'), /While Off/);
  for (const f of fs.readdirSync(s.data)) if (f.startsWith('nebulaware.db')) fs.rmSync(path.join(s.data, f));
  fs.copyFileSync(copy, path.join(s.data, 'nebulaware.db'));
  await s.run();
  const list = s.command('list');
  assert.match(list, /Backed Up/);
  assert.doesNotMatch(list, /While Off/);
});

test('import-legacy brings over everything from the Node.js server', async t => {
  const id = p => `${p}_${crypto.randomUUID()}`;
  const now = '2026-11-02T10:00:00.000Z';
  const build = bundle();
  const md5 = b => crypto.createHash('md5').update(b).digest('base64');
  const person = (name, more = {}) => {
    const salt = crypto.randomBytes(16).toString('hex');
    return {
      id: id('usr'),
      username: name.toLowerCase(),
      displayName: name,
      salt,
      hash: crypto.scryptSync('longenough1', salt, 32).toString('hex'),
      joined: now,
      role: 'user',
      status: 'busy',
      statusDescription: 'hi',
      bio: '',
      bioLinks: [],
      tags: ['system_trust_basic'],
      avatar: '',
      homeLocation: '',
      allowAvatarCopying: true,
      ...more,
    };
  };
  const ann = person('Old Ann', { role: 'admin', messages: { message: { 2: 'saved' } } });
  const ben = person('Old Ben', { banned: { reason: 'spam', by: 'Old Ann', at: now } });
  const key = 'nbk_' + 'k'.repeat(43);
  ann.keys = [
    {
      id: id('key'),
      name: 'PC',
      hash: crypto.createHash('sha256').update(key).digest('hex'),
      created: now,
      used: now,
    },
  ];
  const shipped = id('file');
  const sent = id('file');
  const world = id('wrld');
  const avatar = id('avtr');
  ann.avatar = avatar;
  const group = id('grp');
  const note = id('not');
  const old = {
    users: { [ann.id]: ann, [ben.id]: ben },
    friends: [[ann.id, ben.id]],
    groups: { [`${ann.id}/world/worlds1`]: { displayName: 'Best', visibility: 'private' } },
    media: {},
    files: {
      [shipped]: {
        id: shipped,
        name: 'w.vrcw',
        extension: '.vrcw',
        mimeType: 'x',
        ownerId: '',
        size: build.length,
        md5: md5(build),
        created: now,
      },
      [sent]: {
        id: sent,
        name: 'a',
        extension: '.vrca',
        ownerId: ann.id,
        created: now,
        versions: [
          { version: 0, status: 'complete', created: now },
          { version: 1, created: now, file: { md5: md5(build), size: build.length, done: true, parts: [] } },
          { version: 2, created: now, file: { md5: md5(build), size: 5, done: false, parts: [] } },
        ],
      },
    },
    worlds: {
      [world]: {
        id: world,
        name: 'Old Den',
        fileId: shipped,
        authorId: '',
        authorName: 'local',
        capacity: 12,
        created: now,
        unityVersion: '2019.4.31f1',
      },
    },
    avatars: {
      [avatar]: {
        id: avatar,
        name: 'Old Pup',
        description: '',
        tags: [],
        releaseStatus: 'private',
        authorId: ann.id,
        authorName: 'Old Ann',
        packages: [
          {
            platform: 'standalonewindows',
            fileId: sent,
            ver: 1,
            unityVersion: '2019.4.31f1',
            assetVersion: 1,
            created: now,
          },
        ],
        version: 3,
        created: now,
      },
    },
    favorites: { f: { id: id('fvrt'), type: 'world', favoriteId: world, tags: ['worlds1'], owner: ann.id } },
    notifications: {
      [note]: {
        id: note,
        type: 'invite',
        senderUserId: ben.id,
        senderUsername: 'Old Ben',
        message: '',
        details: '{"worldId":"x"}',
        seen: false,
        created_at: now,
        receiverUserId: ann.id,
      },
    },
    moderations: { m: { id: id('pmod'), type: 'mute', source: ann.id, target: ben.id, created: now } },
    socialGroups: {
      [group]: {
        id: group,
        name: 'Old Friends',
        shortCode: 'OLD',
        description: '',
        ownerId: ann.id,
        members: [ann.id, ben.id],
        created: now,
      },
    },
  };
  const s = await Server.start(
    { joinSignal: 'event', plugins: ['guard'], maxSongMB: 40 },
    {
      prepare: x => {
        const from = path.join(x.dir, 'old');
        fs.mkdirSync(path.join(from, 'files'), { recursive: true });
        fs.writeFileSync(path.join(from, 'store.json'), JSON.stringify(old));
        fs.writeFileSync(path.join(from, 'bot.key'), 'b'.repeat(64));
        fs.writeFileSync(path.join(from, 'files', `${shipped}.vrcw`), build);
        fs.writeFileSync(path.join(from, 'files', `${sent}.1.file`), build);
        assert.match(
          x.command('import-legacy', from),
          /2 accounts, 1 worlds, 1 avatars, 1 groups and 2 files$/m,
        );
        assert.throws(() => x.command('import-legacy', from), /already has accounts/);
        assert.ok(fs.existsSync(path.join(from, 'files', `${shipped}.vrcw`)), 'the old files stay');
      },
    },
  );
  t.after(() => s.end());
  assert.match(s.out, /no longer uses/);
  assert.equal(s.secret('bot.key'), 'b'.repeat(64));
  const basic = (n, p) => ({
    authorization: 'Basic ' + Buffer.from(`${encodeURIComponent(n)}:${p}`).toString('base64'),
  });
  const r = await fetch(`${s.base}/api/1/auth/user`, { headers: basic('Old Ann', 'longenough1') });
  assert.equal(r.status, 200, 'the old password works');
  const me = await r.json();
  const h = { cookie: 'auth=' + /auth=([^;]+)/.exec(r.headers.get('set-cookie'))[1] };
  assert.equal(me.id, ann.id);
  assert.equal(me.developerType, 'internal');
  assert.deepEqual(me.friends, [ben.id]);
  assert.equal(me.currentAvatar, avatar);
  assert.equal((await get(s, '/auth/user', basic('Old Ann', key))).status, 200, 'and so does a device key');
  assert.match(
    (await get(s, '/auth/user', basic('Old Ben', 'longenough1'))).body.error.message,
    /banned.*spam/,
  );
  const w = (await get(s, `/worlds/${world}`, h)).body;
  assert.equal(w.capacity, 12);
  assert.equal(w.favorites, 1);
  assert.equal(w.releaseStatus, 'public');
  for (const url of [w.assetUrl, me.currentAvatarAssetUrl])
    assert.deepEqual(Buffer.from(await (await fetch(url)).arrayBuffer()), build);
  assert.equal((await get(s, `/message/${ann.id}/message/2`, h)).body.message, 'saved');
  assert.equal((await get(s, '/auth/user/notifications', h)).body[0].id, note);
  assert.equal((await get(s, '/groups', h)).body[0].memberCount, 2);
  assert.equal((await get(s, '/auth/user/playermoderations', h)).body[0].type, 'mute');
  assert.ok((await get(s, '/favorite/groups', h)).body.some(g => g.displayName === 'Best'));
});
