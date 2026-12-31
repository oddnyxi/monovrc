'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Client verification from the API's pass to the Photon server's answer.
const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const { w } = require('./support/codec');
const { joinRoom, S } = require('./support/client');
const { Server } = require('./support/server');

const hmac = (key, purpose, text) =>
  crypto.createHmac('sha256', key).update(`${purpose}\n${text}`).digest('hex');
const post = async (server, path, headers, body = {}) => {
  const r = await fetch(`${server.base}/api/1${path}`, {
    method: 'POST',
    headers: { 'content-type': 'application/json', ...headers },
    body: JSON.stringify(body),
  });
  return { status: r.status, body: await r.json(), headers: r.headers };
};
const enter = async (server, who, room, bot = false) => {
  const { c, refused } = await joinRoom(server.udp, room, {
    auth: { 217: w.byte(0), 216: w.str(`token=${who.token}&user=${who.id}`), 225: w.str(who.id) },
  });
  assert.ok(c, `${who.name} got in: ${refused?.debug}`);
  rpc(c, 'hello', bot ? { v: 'bot', bot: 1 } : { v: '3.0.0' });
  return c;
};
const rpc = (c, n, d) => c.op(253, { 244: w.byte(177), 245: w.str(JSON.stringify({ n, d })) });
const calls = (c, n) =>
  c.log
    .filter(m => m.type === 4 && m.code === 177)
    .map(m => JSON.parse(S(m, 245)))
    .filter(x => x.n === n);
const answer = (c, { pass, key }) => {
  const server = calls(c, 'nb.auth').at(-1).d.nonce;
  const nonce = crypto.randomBytes(32).toString('hex');
  rpc(c, 'auth', { pass, nonce, proof: hmac(key, 'nebula-client', `${server}\n${nonce}`) });
  return hmac(key, 'nebula-server', `${server}\n${nonce}`);
};
const device = async (server, who) => (await post(server, '/nebula/keys', who.headers, { name: 'PC' })).body.key;

test('a client with a pass is verified, and the server proves itself', async t => {
  const server = await Server.start({ plugins: { auth: true } });
  t.after(() => server.end());
  const ann = await server.account('Ann');
  const ben = await server.account('Ben');
  const secret = await device(server, ann);
  const { status, body } = await post(server, '/nebula/pass', ann.headers, { secret });
  assert.equal(status, 200);
  const [a, b] = [await enter(server, ann, 'a1'), await enter(server, ben, 'a1')];
  await a.until(() => calls(a, 'nb.auth').length, 'a challenge');
  await b.until(() => calls(b, 'nb.auth').length, 'a challenge');

  const expected = answer(a, body);
  await a.until(() => calls(a, 'nb.auth.ok').length, 'the confirmation');
  assert.equal(calls(a, 'nb.auth.ok')[0].d.proof, expected);
  rpc(a, 'wave', 1);
  await b.until(() => calls(b, 'wave').length, 'a call from a verified client');
  assert.equal(calls(b, 'auth').length, 0, 'nobody else sees the answer');

  rpc(b, 'wave', 1);
  answer(b, body);
  await b.until(() => calls(b, 'nb.auth').length === 2, "another challenge after somebody else's pass");
  assert.equal(calls(a, 'wave').length, 0, 'calls from an unverified client are held back');
  for (const c of [a, b]) c.close();
});

test('a session token alone gives no pass', async t => {
  const server = await Server.start();
  t.after(() => server.end());
  const ann = await server.account('Ann');
  const pass = secret => post(server, '/nebula/pass', ann.headers, { secret });
  const secret = await device(server, ann);
  assert.equal((await pass(undefined)).status, 403);
  assert.equal((await pass('nbk_guess')).status, 403);
  assert.equal((await post(server, '/nebula/keys', ann.headers, { name: 'Thief' })).status, 403);
  assert.equal((await pass(secret)).status, 200);
  assert.equal((await post(server, '/nebula/pass', {}, { secret })).status, 401);

  const [key] = await (await fetch(`${server.base}/api/1/nebula/keys`, { headers: ann.headers })).json();
  await fetch(`${server.base}/api/1/nebula/keys/${key.id}`, { method: 'DELETE', headers: ann.headers });
  assert.equal((await pass(secret)).status, 403, 'not after the device was removed');
});

test('signing in with a password or a device key', async t => {
  const server = await Server.start();
  t.after(() => server.end());
  const ann = await server.account('Ann');
  const secret = await device(server, ann);
  const signIn = async password => {
    const r = await fetch(`${server.base}/api/1/auth/user`, {
      headers: { authorization: `Basic ${Buffer.from(`Ann:${password}`).toString('base64')}` },
    });
    assert.equal(r.status, 200);
    return { cookie: `auth=${/auth=([^;]+)/.exec(r.headers.get('set-cookie'))[1]}` };
  };
  for (const password of ['longenough1', secret]) {
    const headers = await signIn(password);
    assert.equal((await post(server, '/nebula/pass', headers, { secret })).status, 200);
  }
});

test('bots verify with the secret from signing in, and only as bots', async t => {
  const server = await Server.start({ plugins: { auth: true } });
  t.after(() => server.end());
  const headers = { 'x-client-version': 'nebula-bots' };
  const made = await post(server, '/auth/register', headers, { username: 'Bot', password: 'longenough1' });
  const secret = made.headers.get('x-nebula-secret');
  assert.match(secret, /^nbs_/);
  const token = made.headers.get('x-nebula-session');
  const bot = { id: made.body.id, name: 'Bot', token, headers: { cookie: `auth=${token}` } };
  const pass = async () => (await post(server, '/nebula/pass', bot.headers, { secret })).body;

  const c = await enter(server, bot, 'a2', true);
  await c.until(() => calls(c, 'nb.auth').length, 'a challenge');
  answer(c, await pass());
  await c.until(() => calls(c, 'nb.auth.ok').length, 'the confirmation');
  c.close();

  const posing = await enter(server, bot, 'a3');
  await posing.until(() => calls(posing, 'nb.auth').length, 'a challenge');
  answer(posing, await pass());
  await posing.until(() => calls(posing, 'nb.auth').length === 2, 'a bot that poses as a player is refused');
  posing.close();
});

test('whoever is not verified in time has to go, unless it is not required', async t => {
  const strict = await Server.start({ plugins: { auth: { graceSeconds: 10 } } });
  t.after(() => strict.end());
  const lenient = await Server.start({ plugins: { auth: { graceSeconds: 10, required: false } } });
  t.after(() => lenient.end());
  const [a, b] = await Promise.all(
    [strict, lenient].map(async s => enter(s, await s.account('Ann'), 'a4')),
  );
  await a.until(() => a.log.some(m => m.type === 4 && m.code === 2), 'the reason', 15000);
  await b.until(() => /let in/.test(lenient.out), 'a line in the log', 5000);
  assert.match(strict.out, /not verified \(no answer in time\)/);
  assert.match(lenient.out, /not verified \(no answer in time\), let in/);
  rpc(b, 'hello', { v: '3.0.0' });
  await b.until(() => calls(b, 'nb.room').length === 2, 'the lenient server still answers');
  b.close();
});
