// SPDX-License-Identifier: GPL-3.0-only
import { html, draw, $, $$, now, toast, mem, list, forget, node } from './core.js';
import { bots, making, credentials } from './bots.js';
import { movement } from './pages/movement.js';
import { avatars } from './pages/avatars.js';
import { worlds } from './pages/worlds.js';
import { people } from './pages/people.js';
import { chat } from './pages/chat.js';
import { show } from './pages/show.js';
import { activity } from './pages/activity.js';
import { settings } from './pages/settings.js';
const PAGES = { movement: ['Movement', movement], avatars: ['Avatars', avatars], worlds: ['Worlds', worlds], people: ['People', people], chat: ['Sound and chat', chat], show: ['Keyframe to music', show], activity: ['Activity', activity], settings: ['Settings', settings] };
let page = null; let since = 0; let down = false; let n = 0; let started = false; let names = false;
draw($('#nav'), Object.entries(PAGES).map(([id, [l]]) => html`<button data-page="${id}">${l}</button>`).join(''));
function open(id) { page?.end?.(); const old = $('#main'); const main = node('<main id="main" tabindex="-1"></main>'); old.replaceWith(main); $$('#nav button').forEach(b => { if (b.dataset.page === id) b.setAttribute('aria-current', 'page'); else b.removeAttribute('aria-current'); }); mem.set('page', id); page = PAGES[id][1](main); main.addEventListener('click', () => $('#bots').classList.remove('open')); }
$('#nav').onclick = e => { const b = e.target.closest('[data-page]'); if (b) open(b.dataset.page); };
const keep = (l, m, cap) => { l.push({ ...m, n: ++n }); if (l.length > cap) l.splice(0, l.length - cap); };
const TAKE = {
  accounts: m => { now.accounts = m.list; }, players: m => { now.players = m.list; }, status: m => { now.status = m; }, library: m => { now.library = m; }, config: m => { now.config = m; },
  swarm: m => { const moved = started && now.swarm.server !== undefined && (now.swarm.server !== m.server || now.swarm.found !== m.found); now.swarm = m; if (moved) forget(); },
  log: m => keep(now.log, { ...m, time: m.time || new Date().toTimeString().slice(0, 8) }, 1500), request: m => keep(now.requests, m, 400), event: m => keep(now.events, m, 600),
  notify: m => toast(m.text ? `${m.title}: ${m.text}` : m.title, m.level === 'warn' || m.level === 'error'), genUpdate: making, credentials, loginStatus: m => page?.said?.(m.text), apiResult: m => page?.answer?.(m.text),
};
async function pull() {
  try {
    const r = await (await fetch(`/bridge/pull?since=${since}${page?.events?.() ? '&events=1' : ''}`)).json(); since = r.seq; if (down) { down = false; $('.offline')?.remove(); }
    if (r.msgs.length) { for (const m of r.msgs) TAKE[m.type || m.cmd]?.(m); if (!started) { started = true; const want = mem.get('page', 'movement'); open(now.accounts.length || !PAGES[want] ? (PAGES[want] ? want : 'movement') : 'movement'); window.nebulaReady = true; list('worlds').catch(() => {}); } bots(); page?.update?.(); if (!names && now.accounts.some(b => b.inRoom)) { names = true; list('avatars').then(bots).catch(() => { names = false; }); } }
  } catch (e) { if (!(e instanceof TypeError) && !(e instanceof SyntaxError)) console.error(e); else if (!down) { down = true; since = 0; now.log.length = now.requests.length = 0; document.body.append(node(html`<div class="toast bad offline" role="alert">The bot program isn't running. Start it again and this page reconnects.</div>`)); } }
  setTimeout(pull, document.hidden ? 2500 : down ? 1500 : page?.fast?.() ? 150 : 400);
}
addEventListener('picked', () => page?.update?.()); pull();
