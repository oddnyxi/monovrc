'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Runs the real server (NEBULAD, or build/API/nebulad) on free ports with a data folder of its own.
const { spawn, execFileSync } = require('node:child_process');
const crypto = require('node:crypto');
const dgram = require('node:dgram');
const fs = require('node:fs');
const net = require('node:net');
const os = require('node:os');
const path = require('node:path');

const root = path.resolve(__dirname, '../../../..');
const binary = process.env.NEBULAD || path.join(root, 'build/API/nebulad');
const freeTcp = () =>
  new Promise(done => {
    const s = net.createServer().listen(0, '127.0.0.1', () => {
      const { port } = s.address();
      s.close(() => done(port));
    });
  });
const freeUdp = () =>
  new Promise(done => {
    const s = dgram.createSocket('udp4');
    s.bind(0, '127.0.0.1', () => {
      const { port } = s.address();
      s.close(() => done(port));
    });
  });

/** A Unity asset bundle, as far as the server checks it. */
const bundle = (size = 4000, unity = '2019.4.31f1') =>
  Buffer.concat([Buffer.from(`UnityFS\0\0\0\0\x065.x.x\0${unity}\0`, 'latin1'), crypto.randomBytes(size)]);

class Server {
  static async start(config = {}, { prepare } = {}) {
    const s = new Server();
    s.dir = fs.mkdtempSync(path.join(os.tmpdir(), 'nebula-'));
    s.data = path.join(s.dir, 'data');
    s.port = await freeTcp();
    s.udp = await freeUdp();
    s.ws = await freeTcp();
    s.file = path.join(s.dir, 'config.json');
    fs.writeFileSync(
      s.file,
      JSON.stringify({
        apiPort: s.port,
        photonPort: s.udp,
        photonWsPorts: [s.ws],
        registrationsPerHourPerIp: 99,
        ...config,
      }),
    );
    s.base = `http://127.0.0.1:${s.port}`;
    s.out = '';
    if (prepare) await prepare(s);
    await s.run();
    return s;
  }
  run() {
    this.process = spawn(binary, [], { env: { ...process.env, NEBULA_CONFIG: this.file } });
    return new Promise((resolve, reject) => {
      const take = d => {
        this.out += d;
        if (/listening on .*UDP/.test(this.out)) resolve(this);
      };
      this.out = '';
      this.process.stdout.on('data', take);
      this.process.stderr.on('data', take);
      this.process.once('exit', code => reject(new Error(`the server exited with ${code}: ${this.out}`)));
    });
  }
  async stop() {
    this.process.removeAllListeners('exit');
    const gone = new Promise(done => this.process.once('exit', done));
    this.process.kill();
    await gone;
  }
  async end() {
    await this.stop();
    fs.rmSync(this.dir, { recursive: true, force: true });
  }
  /** Runs an owner command and returns its output. */
  command(...args) {
    return execFileSync(binary, args, {
      env: {
        ...process.env,
        NEBULA_CONFIG: this.file,
        ...(this.password && { NEBULA_PASSWORD: this.password }),
      },
    }).toString();
  }
  secret(name) {
    return fs.readFileSync(path.join(this.data, name), 'utf8').trim();
  }

  /** Registers and signs in an account: { id, token, name }. */
  async account(name, role) {
    const r = await fetch(`${this.base}/api/1/auth/register`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ username: name, password: 'longenough1' }),
    });
    if (r.status !== 200) throw new Error(`register: ${r.status} ${await r.text()}`);
    const token = /auth=([^;]+)/.exec(r.headers.get('set-cookie'))[1];
    const u = { id: (await r.json()).id, name, token, headers: { cookie: `auth=${token}` } };
    if (role) this.command('role', name, role);
    return u;
  }
  async befriend(a, b) {
    const n = await (
      await fetch(`${this.base}/api/1/user/${b.id}/friendRequest`, { method: 'POST', headers: a.headers })
    ).json();
    await fetch(`${this.base}/api/1/auth/user/notifications/${n.id}/accept`, {
      method: 'PUT',
      headers: b.headers,
    });
  }
  /** Registers a world with the owner's command. Returns its id. */
  world(name, ...more) {
    const f = path.join(this.dir, `${crypto.randomUUID()}.vrcw`);
    fs.writeFileSync(f, bundle());
    return /wrld_[\w-]+/.exec(this.command('add-world', f, '--name', name, ...more))[0];
  }
}
module.exports = { Server, bundle, binary, root };
