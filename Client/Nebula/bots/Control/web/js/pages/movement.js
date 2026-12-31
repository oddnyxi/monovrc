// SPDX-License-Identifier: GPL-3.0-only
import { html, draw, $, $$, now, mem, tell, send, later, ids, toast } from '../core.js';
export const STYLES = [['Around you', [['ring', 'Ring'], ['counter', 'Double ring'], ['halo', 'Halo'], ['wheel', 'Ferris wheel'], ['helix', 'Helix'], ['atom', 'Atom'], ['sphere', 'Sphere'], ['tornado', 'Tornado'], ['galaxy', 'Galaxy'], ['figure8', 'Figure 8'], ['heart', 'Heart'], ['star', 'Star'], ['clover', 'Clover'], ['square', 'Square'], ['wave', 'Wave'], ['pulse', 'Pulse'], ['bounce', 'Bounce'], ['swarm', 'Swarm']]],
  ['With you', [['sides', 'Both sides'], ['wings', 'Wings'], ['wall', 'Wall behind'], ['grid', 'Crowd behind'], ['arc', 'Half circle'], ['train', 'Conga line'], ['stairs', 'Stairs'], ['tower', 'Tower'], ['follow', 'Follow'], ['hold', 'Freeze']]]];
export const NAMES = { ...Object.fromEntries(STYLES.flatMap(x => x[1])), spawnring: 'Circling spawn' };
const START = { style: 'ring', radius: 3, rpm: 4, height: 0, spacing: 0, step: 0, face: 'in', copy: false, at: null };
const SLIDES = [['radius', 'Distance', .5, 15, .1, v => `${v} m`], ['rpm', 'Speed', -30, 30, .5, v => (Number(v) === 0 ? 'still' : `${Math.abs(v)} turns a minute${v < 0 ? ', back' : ''}`)], ['height', 'Height', -2, 10, .1, v => `${v} m`], ['spacing', 'Gap between bots', 0, 180, 1, v => (Number(v) === 0 ? 'even' : `${v}°`)], ['step', 'Height per bot', -1, 1, .05, v => `${v} m`]];
const S = { ...START, ...mem.get('motion', {}), at: null };
export function movement(main) {
  draw(main, html`<div class="head"><div><h1>Movement</h1><p id="spot"></p></div><form class="with" id="join"><input class="input" name="who" placeholder="Your in-game name" aria-label="Your in-game name" spellcheck="false" value="${now.swarm.me}"><button class="btn solid">Bring bots to me</button></form></div>
  <section><div class="stage"><canvas id="map" role="img" aria-label="Map of the bots and players"></canvas><p>Click the map to send them there</p><button class="btn small" id="back" hidden>Back to me</button></div><div class="row" id="opts"><label class="check"><input type="checkbox" id="follow">Follow me between worlds</label><label class="check"><input type="checkbox" id="copy">Copy my body movement</label></div></section>
  <section>${STYLES.map(([g, l]) => html`<p class="group">${g}</p><div class="styles">${l.map(([id, n]) => html`<button data-style="${id}">${n}</button>`)}</div>`)}
  <div class="sliders">${SLIDES.map(([k, n, a, b, s]) => html`<div class="slide"><label for="s-${k}">${n}<output id="o-${k}"></output></label><input type="range" id="s-${k}" min="${a}" max="${b}" step="${s}"></div>`)}<label class="field"><span>Facing</span><select class="input" id="face"><option value="in">You</option><option value="out">Away from you</option><option value="same">The same way as you</option><option value="ahead">Where they're going</option></select></label></div></section>
  <div class="two"><section><h2>Change by itself</h2><div class="with"><button class="btn" id="shuffle"></button><label class="check">every<input class="input num" id="every" type="number" min="5" max="600" value="${mem.get('every', 20)}" aria-label="Seconds between patterns">seconds</label></div><p class="note">Goes through the patterns around you in random order.</p></section>
  <section><h2>Saved setups</h2><form class="with" id="save"><input class="input" name="n" maxlength="40" placeholder="Name this setup" aria-label="Setup name"><button class="btn">Save</button></form><p class="note">Keeps the movement and what every bot is wearing.</p><ul class="rows" id="setups"></ul></section></div>`);
  const paint = () => {
    for (const [k,,,,, show] of SLIDES) { $(`#s-${k}`).value = S[k]; $(`#o-${k}`).textContent = show(S[k]); } $('#face').value = S.face; $('#copy').checked = S.copy; $$('[data-style]', main).forEach(b => b.setAttribute('aria-pressed', b.dataset.style === S.style)); $('#back').hidden = !S.at;
  };
  const push = later(() => tell('pattern', S), 120); const go = () => { paint(); mem.set('motion', S); push(); };
  main.onclick = e => {
    const s = e.target.closest('[data-style]'); if (s) { S.style = s.dataset.style; if (S.style === 'sides' || S.style === 'grid') S.face = 'same'; go(); }
    const u = e.target.closest('[data-use]'); if (u) send('useSetup', { name: u.dataset.use }); const x = e.target.closest('[data-drop]'); if (x) send('deleteSetup', { name: x.dataset.drop });
  };
  for (const [k] of SLIDES) $(`#s-${k}`).oninput = e => { S[k] = Number(e.target.value); go(); };
  $('#face').onchange = e => { S.face = e.target.value; go(); }; $('#copy').onchange = e => { S.copy = e.target.checked; if (S.copy) { S.face = 'same'; if (['follow', 'hold'].includes(S.style)) S.style = 'sides'; } go(); }; $('#back').onclick = () => { S.at = null; go(); };
  $('#join').onsubmit = e => { e.preventDefault(); S.at = null; paint(); tell('joinMe', { who: e.target.who.value.trim() }); }; $('#follow').onchange = e => send('follow', { on: e.target.checked });
  $('#shuffle').onclick = () => { const n = Math.min(600, Math.max(5, Number($('#every').value) || 20)); mem.set('every', n); tell('shuffle', { on: !now.library.shuffling, every: n }); };
  $('#save').onsubmit = e => { e.preventDefault(); const n = e.target.n.value.trim(); if (!n) { toast('Give the setup a name first', true); return; } send('saveSetup', { name: n }); e.target.reset(); };
  const end = map($('#map'), at => { S.at = at; if (S.style === 'hold') S.style = 'ring'; go(); }, () => S.at); paint();
  const update = () => {
    const s = now.swarm; const l = now.library; const who = $('#join').who; if (!who.value && s.me && document.activeElement !== who) who.value = s.me; $('#follow').checked = !!s.follow; $('#shuffle').textContent = l.shuffling ? 'Stop changing' : 'Start changing'; $('#shuffle').classList.toggle('on', l.shuffling);
    $('#spot').textContent = s.meHere ? `The bots are with ${s.me}.` : s.me ? `${s.me} isn't with the bots.` : 'Type your in-game name to bring the bots to you.';
    draw($('#setups'), l.setups.map(x => html`<li><div class="who"><b>${x.name}</b><small>${NAMES[x.style] || x.style}${x.avatars ? `, ${x.avatars} avatars` : ''}</small></div><button class="btn small" data-use="${x.name}">Use</button><button class="btn small stop" data-drop="${x.name}" aria-label="Delete ${x.name}">Delete</button></li>`).join(''));
  };
  update(); return { update, end };
}
export function map(c, place, anchor) {
  const g = c.getContext('2d'); const people = new Map(); let scale = 20; const mid = { x: 0, z: 0 }; let raf; const TILT = .5; let was = 0;
  const frame = t => {
    raf = requestAnimationFrame(frame); if (document.hidden || t - was < 30) return; was = t; const w = c.clientWidth; const h = c.clientHeight; const d = Math.min(2, devicePixelRatio || 1); if (c.width !== Math.round(w * d) || c.height !== Math.round(h * d)) { c.width = Math.round(w * d); c.height = Math.round(h * d); }
    const mine = new Set(ids()); for (const p of now.players) { const o = people.get(p.actor); people.set(p.actor, o ? Object.assign(o, { name: p.name, isLocal: p.isLocal, id: p.userId, to: p }) : { ...p, id: p.userId, to: p }); } for (const k of people.keys()) if (!now.players.some(p => p.actor === k)) people.delete(k);
    g.setTransform(d, 0, 0, d, 0, 0); g.clearRect(0, 0, w, h); const l = [...people.values()]; g.textAlign = 'center'; const floor = h * .58;
    if (!l.length) { g.fillStyle = '#9b9ba3'; g.font = '14px "Plex Sans", sans-serif'; g.fillText('Start some bots to see them here', w / 2, h / 2); return; }
    for (const p of l) for (const k of ['x', 'y', 'z']) p[k] += (p.to[k] - p[k]) * .15; const a = anchor(); const c0 = a || l.find(p => !p.isLocal) || { x: l.reduce((s, p) => s + p.x, 0) / l.length, z: l.reduce((s, p) => s + p.z, 0) / l.length }; mid.x += (c0.x - mid.x) * .1; mid.z += (c0.z - mid.z) * .1;
    const far = Math.min(200, Math.max(4, ...l.map(p => Math.max(Math.abs(p.x - mid.x), Math.abs(p.z - mid.z) * .7, Math.abs(p.y - 1) * 1.15)))); scale += (Math.min(w * .4, h * .72) / far - scale) * .08; const X = p => w / 2 + (p.x - mid.x) * scale; const Y = p => floor - (p.z - mid.z) * scale * TILT;
    g.strokeStyle = '#1b1b1f'; g.lineWidth = 1; const step = far > 60 ? 50 : far > 12 ? 5 : far > 6 ? 2 : 1; for (let r = step; r * scale < w; r += step) { g.beginPath(); g.ellipse(w / 2, floor, r * scale, r * scale * TILT, 0, 0, 7); g.stroke(); }
    if (a) { g.strokeStyle = '#fff'; g.beginPath(); g.moveTo(X(a) - 9, Y(a)); g.lineTo(X(a) + 9, Y(a)); g.moveTo(X(a), Y(a) - 5); g.lineTo(X(a), Y(a) + 5); g.stroke(); }
    for (const p of l.sort((m, n) => n.z - m.z)) { const x = X(p); const y = Y(p); const up = (p.y - 1) * scale * .6; g.strokeStyle = '#3a3a40'; g.beginPath(); g.moveTo(x, y); g.lineTo(x, y - up); g.stroke(); g.beginPath(); g.arc(x, y - up, p.isLocal ? 4.5 : 7, 0, 7); g.fillStyle = p.isLocal ? (mine.size && !mine.has(p.id) ? '#55555c' : '#fff') : '#5fd38a'; g.fill(); if (!p.isLocal || l.length <= 6) { g.fillStyle = '#9b9ba3'; g.font = '12px "Plex Sans", sans-serif'; g.fillText(p.name, x, y - up - 12); } }
  };
  raf = requestAnimationFrame(frame);
  if (place) c.onclick = e => { if (!now.players.length) return; const b = c.getBoundingClientRect(); const near = now.players.find(p => !p.isLocal) || now.players[0]; place({ x: +(mid.x + (e.clientX - b.left - c.clientWidth / 2) / scale).toFixed(2), y: near.isLocal ? 1 : near.y, z: +(mid.z - (e.clientY - b.top - c.clientHeight * .58) / (scale * TILT)).toFixed(2) }); };
  return () => cancelAnimationFrame(raf);
}
