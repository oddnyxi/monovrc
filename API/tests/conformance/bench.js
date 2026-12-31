'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Photon server benchmark: node bench.js [players] [seconds] [rooms]
// Every player moves 20 times a second and every other one talks, over real UDP. Reports the server's CPU
// time and memory, event latency and delivery rate. To measure another server that speaks the same
// protocol, give its start command in BENCH_COMMAND.
const { spawn } = require('node:child_process');
const fs = require('node:fs');
const { Server } = require('./support/server');
const { joinRoom } = require('./support/client');
const wire = require('./support/wire');
const { w } = require('./support/codec');
const [players, seconds, rooms] = [
  Number(process.argv[2]) || 40,
  Number(process.argv[3]) || 8,
  Number(process.argv[4]) || 1,
];

const usage = pid => {
  const f = fs.readFileSync(`/proc/${pid}/stat`, 'utf8').split(') ')[1].split(' ');
  return { ms: (Number(f[11]) + Number(f[12])) * 10, mb: (Number(f[21]) * 4096) / 1e6 };
};
const pause = ms => new Promise(r => setTimeout(r, ms));
(async () => {
  const other = process.env.BENCH_COMMAND;
  let pid;
  let stop;
  let port;
  if (other) {
    port = 45055;
    const dir = fs.mkdtempSync('/tmp/bench-');
    fs.writeFileSync(
      `${dir}/config.json`,
      JSON.stringify({ photonPort: port, requireApiAuth: false, photonMaxPeers: 4000, dataDir: 'data' }),
    );
    const [cmd, ...args] = other.split(' ');
    const p = spawn(cmd, args, {
      env: { ...process.env, NEBULA_CONFIG: `${dir}/config.json` },
      stdio: 'ignore',
    });
    await pause(1500);
    pid = p.pid;
    stop = () => p.kill();
  } else {
    const s = await Server.start({ requireApiAuth: false, photonMaxPeers: 4000 });
    pid = s.process.pid;
    port = s.udp;
    stop = () => s.end();
  }

  const all = [];
  for (let i = 0; i < players; i++) all.push((await joinRoom(port, `room${i % rooms}`)).c);
  const delays = [];
  let got = 0;
  let on = false;
  const now = () => performance.now();
  for (const c of all) {
    clearInterval(c.timer);
    c.sock.removeAllListeners('message');
    c.sock.on('message', b => {
      const p = wire.parse(b);
      if (!p) return;
      const t = now();
      const acks = [];
      for (const x of p.commands) {
        if (x.flags & 1) acks.push(wire.ack(x, p.timestamp));
        const at = x.payload.length > 60 ? x.payload.indexOf('TIME') : -1;
        if (at >= 0 && on) {
          got++;
          delays.push(t - x.payload.readDoubleLE(at + 4));
        }
      }
      if (acks.length) c.raw(acks);
    });
    setInterval(() => c.raw([wire.command(5, 255, 1, ++c.out[255])]), 1000);
  }
  const say = (c, code, size) => {
    const b = Buffer.alloc(size, 1);
    b.writeInt32LE(5, 0);
    b.write('TIME', 60);
    b.writeDoubleLE(now(), 64);
    c.sendUnreliable(253, { 244: w.byte(code), 245: w.bytes(b) });
  };
  all.forEach((c, i) => {
    setTimeout(() => setInterval(() => say(c, 9, 110), 50), (i * 50) / players);
    if (i % 2) setTimeout(() => setInterval(() => say(c, 12, 260), 60), (i * 60) / players);
  });
  await pause(1500);
  const before = usage(pid);
  const t0 = now();
  on = true;
  await pause(seconds * 1000);
  on = false;
  const took = now() - t0;
  const after = usage(pid);
  delays.sort((a, b) => a - b);
  const q = x => (delays[Math.floor(delays.length * x)] ?? NaN).toFixed(2);
  const want = (20 * players + (1000 / 60) * Math.floor(players / 2)) * (players / rooms - 1) * seconds;
  console.log(
    `${players} players in ${rooms} room(s): CPU ${(((after.ms - before.ms) / took) * 100).toFixed(1)}% of a core, ${after.mb.toFixed(0)} MB; ${Math.round(got / seconds)} events/s, ${((got / want) * 100).toFixed(0)}% arrived; delay ms p50 ${q(0.5)}, p95 ${q(0.95)}, p99 ${q(0.99)}`,
  );
  await stop();
  process.exit(0);
})().catch(e => {
  console.error(e);
  process.exit(1);
});
