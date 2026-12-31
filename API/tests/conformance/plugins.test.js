'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Plugins, switched on in config.json and seen by real clients.
const test = require('node:test');
const assert = require('node:assert/strict');
const { w } = require('./support/codec');
const { joinRoom, S } = require('./support/client');
const { Server } = require('./support/server');

const join = (server, who, room) =>
  joinRoom(server.udp, room, {
    auth: { 217: w.byte(0), 216: w.str(`token=${who.token}&user=${who.id}`), 225: w.str(who.id) },
  });
const enter = async (server, who, room) => {
  const j = await join(server, who, room);
  assert.ok(j.c, `${who.name} got in`);
  return j.c;
};
const rpc = (c, n, d) => c.op(253, { 244: w.byte(177), 245: w.str(JSON.stringify({ n, d })) });
const calls = c => c.log.filter(m => m.type === 4 && m.code === 177).map(m => JSON.parse(S(m, 245)));

test('welcome greets people with the mod, event_filter holds events back', async t => {
  const server = await Server.start({
    serverName: 'Moon',
    plugins: { welcome: { text: 'Hi {name}, this is {server}' }, event_filter: { drop: [210] } },
  });
  t.after(() => server.end());
  const ann = await server.account('Ann');
  const mod = await server.account('Mod', 'moderator');
  const [a, b] = [await enter(server, ann, 'p1'), await enter(server, mod, 'p1')];
  rpc(a, 'hello', { v: '3.0.0' });
  const greeting = await a.until(() => calls(a).find(x => x.n === 'nb.notice'), 'the greeting');
  assert.deepEqual(greeting.d, { by: 'Moon', text: 'Hi Ann, this is Moon' });

  const say = (c, code, text) => c.op(253, { 244: w.byte(code), 245: w.str(text) });
  say(a, 210, 'held back');
  say(a, 9, 'passed on');
  assert.equal(S(await b.event(9), 245), 'passed on');
  assert.ok(!b.log.some(m => m.type === 4 && m.code === 210));
  say(b, 210, 'from staff');
  assert.equal(S(await a.event(210), 245), 'from staff');
  for (const c of [a, b]) c.close();
});

test('maintenance lets only staff in', async t => {
  const server = await Server.start({ plugins: { maintenance: { text: 'Back at eight' } } });
  t.after(() => server.end());
  const ann = await server.account('Ann');
  const boss = await server.account('Boss', 'admin');
  const { refused } = await join(server, ann, 'p2');
  assert.equal(refused.ret, 32755);
  assert.equal(refused.debug, 'Back at eight');
  (await enter(server, boss, 'p2')).close();
});

test('a plugin that is not there stops the server, and the command lists those that are', async t => {
  await assert.rejects(Server.start({ plugins: { nothing: true } }), /the plugin nothing/);
  const server = await Server.start({ plugins: { welcome: true, maintenance: false } });
  t.after(() => server.end());
  const list = server.command('plugins');
  assert.match(list, /^on +welcome /m);
  assert.match(list, /^off +maintenance /m);
});
