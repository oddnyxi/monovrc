// SPDX-License-Identifier: GPL-3.0-only
class Html { constructor(s) { this.s = s; } toString() { return this.s; } }
const escape = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const put = v => (v instanceof Html ? v.s : Array.isArray(v) ? v.map(put).join('') : v === null || v === undefined || v === false ? '' : escape(v));
export const html = (parts, ...values) => new Html(parts.reduce((out, p, i) => out + p + (i < values.length ? put(values[i]) : ''), ''));
export const $ = (s, el = document) => el.querySelector(s);
export const $$ = (s, el = document) => [...el.querySelectorAll(s)];
export const node = h => { const t = document.createElement('template'); t.innerHTML = String(h).trim(); return t.content.firstElementChild; };
const drawn = new WeakMap();
export const draw = (el, h) => { const s = String(h); if (drawn.get(el) !== s) { drawn.set(el, s); el.innerHTML = s; } return el; };
export const mem = { get: (k, d) => { try { return JSON.parse(localStorage.getItem('nebula.' + k)) ?? d; } catch { return d; } }, set: (k, v) => { try { localStorage.setItem('nebula.' + k, JSON.stringify(v)); } catch {  } } };
export const later = (fn, ms = 150) => { let t; return (...a) => { clearTimeout(t); t = setTimeout(() => fn(...a), ms); }; };
export const many = (n, one, more = one + 's') => `${n} ${n === 1 ? one : more}`;
export const mark = new Html('<svg viewBox="0 0 64 64" aria-hidden="true"><path fill="currentColor" d="M33.86 2.06A30 30 0 1 0 57.07 48.48A26 26 0 0 1 33.86 2.06Z"/></svg>');
export const star = on => new Html(`<svg class="icon" viewBox="0 0 24 24" fill="${on ? 'currentColor' : 'none'}" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round" aria-hidden="true"><path d="m12 3.5 2.6 5.4 5.9.8-4.3 4.1 1 5.9L12 16.9l-5.2 2.8 1-5.9L3.5 9.7l5.9-.8Z"/></svg>`);
export const pic = (c, label) => html`<div class="pic">${c?.image ? html`<img src="/picture/${c.image}" alt="" loading="lazy">` : mark}${label && html`<span>${label}</span>`}</div>`;

export const now = { accounts: [], players: [], status: {}, swarm: {}, library: { favorites: [], recent: [], setups: [], lines: [] }, config: {}, log: [], requests: [], events: [] };
export const picked = new Set(mem.get('picked', []));
export const ids = () => now.accounts.filter(b => picked.has(b.userId)).map(b => b.userId);
export const target = () => { const n = ids().length; return n ? many(n, 'bot') : 'all bots'; };

export function toast(text, bad) { const t = node(html`<div class="toast ${bad ? 'bad' : ''}">${text}</div>`); $('#toasts').append(t); while ($('#toasts').children.length > 4) $('#toasts').firstChild.remove(); setTimeout(() => t.remove(), bad ? 7000 : 3200); }
let line = Promise.resolve();
export const send = (cmd, more = {}) => (line = line.then(() => fetch('/bridge', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ cmd, ...more }) })).then(r => { if (!r.ok) throw new Error(`error ${r.status}`); }).catch(e => toast(`That didn't reach the bots: ${e.message}`, true)));
export const tell = (cmd, more = {}) => send(cmd, { ids: ids(), ...more });
export async function get(what, id) { let r; try { r = await fetch(`/data/${what}${id ? `?id=${encodeURIComponent(id)}` : ''}`); } catch { throw new Error("The bot program isn't running."); } const d = await r.json(); if (!r.ok) throw new Error(d.error); return d; }
export const copy = async (text, what) => { try { await navigator.clipboard.writeText(text); toast(`${what} copied`); } catch { toast('Copying was refused', true); } };
export function ask(title, text, yes) {
  return new Promise(done => { const d = node(html`<dialog aria-labelledby="ask"><form method="dialog"><h2 id="ask">${title}</h2><p>${text}</p><div class="row"><button class="btn stop" value="yes">${yes}</button><button class="btn" value="no" autofocus>Cancel</button></div></form></dialog>`); d.onclose = () => { done(d.returnValue === 'yes'); d.remove(); }; document.body.append(d); d.showModal(); });
}
export const empty = (title, text) => html`<div class="empty"><h3>${title}</h3><p>${text}</p></div>`;
export const tabs = (list, on) => html`<div class="tabs" role="tablist">${list.map(([id, l]) => html`<button role="tab" data-tab="${id}" aria-selected="${id === on}">${l}</button>`)}</div>`;
export function wireTabs(el, pick) { el.addEventListener('click', e => { const b = e.target.closest('[data-tab]'); if (!b) return; $$('[data-tab]', el).forEach(x => x.setAttribute('aria-selected', x === b)); pick(b.dataset.tab); }); }
export const wireTell = el => el.addEventListener('click', e => { const b = e.target.closest('[data-tell]'); if (b) tell(b.dataset.tell); });

const lists = {};
export const list = (kind, fresh) => { if (fresh || !lists[kind]) lists[kind] = get(kind).then(l => { lists[kind].now = l; return l; }).catch(e => { delete lists[kind]; throw e; }); return lists[kind]; };
export const known = (kind, id) => lists[kind]?.now?.find(x => x.id === id);
export const forget = () => { for (const k in lists) delete lists[k]; };
