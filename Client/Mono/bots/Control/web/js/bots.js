// SPDX-License-Identifier: GPL-3.0-only
import { html, draw, $, now, picked, ids, send, tell, mem, many, ask, toast, known, copy } from './core.js';
import { NAMES } from './pages/movement.js';
const box = $('#bots'); let anchor = null; let made = 0;
draw(box, html`<div class="pickbar"><label class="check"><input type="checkbox" id="all"><span id="count">All bots</span></label><span id="on"></span></div><div id="list" role="listbox" aria-multiselectable="true" aria-label="Bots"></div>
<div class="under"><div class="row"><button class="btn small" data-do="startMany">Start</button><button class="btn small" data-do="stopMany">Stop</button><button class="btn small stop" data-do="remove">Remove</button></div><form class="with" id="rename"><input class="input" name="n" minlength="3" maxlength="32" placeholder="New name" autocomplete="off" spellcheck="false" aria-label="New name for the ticked bots"><button class="btn small">Rename</button></form><form class="row" id="make"><button class="btn small">Make bots</button><input class="input" name="n" type="number" min="1" max="20" value="5" aria-label="How many bots to make"><label class="check"><input type="checkbox" name="go" checked>Start them</label></form><p class="quiet" id="making" hidden></p></div>`);
const doing = b => (b.inRoom ? `${NAMES[b.style] || 'In a world'}${known('avatars', b.avatarId) ? `, ${known('avatars', b.avatarId).name}` : ''}` : b.active ? 'Signed in' : 'Off');
export function bots() {
  const l = now.accounts; const n = ids().length; const a = $('#all'); a.checked = n > 0 && n === l.length; a.indeterminate = n > 0 && n < l.length; $('#count').textContent = n ? `${n} ticked` : 'All bots'; $('#on').textContent = `${l.filter(b => b.inRoom).length} of ${l.length} in world`; $('#show-bots').textContent = n ? `Bots (${n})` : 'Bots';
  draw($('#list'), l.length ? l.map(b => html`<div class="bot" role="option" tabindex="0" data-id="${b.userId}" aria-selected="${picked.has(b.userId)}"><span class="tick"></span><span><b>${b.displayName}</b><small>${doing(b)}</small></span><i class="${b.inRoom ? 'in' : b.active ? 'idle' : ''}"></i></div>`).join('') : html`<p class="nobots">No bots yet. Make some below; they're saved for next time.</p>`);
}
const changed = () => { mem.set('picked', [...picked]); bots(); dispatchEvent(new Event('picked')); };
const list = $('#list'); list.addEventListener('click', e => {
  const r = e.target.closest('.bot'); if (!r) return; const id = r.dataset.id; const want = !picked.has(id); const order = now.accounts.map(b => b.userId); const [i, j] = [order.indexOf(id), order.indexOf(anchor)];
  for (const x of e.shiftKey && j >= 0 ? order.slice(Math.min(i, j), Math.max(i, j) + 1) : [id]) want ? picked.add(x) : picked.delete(x); anchor = id; changed(); $(`[data-id="${CSS.escape(id)}"]`, list)?.focus();
});
list.addEventListener('keydown', e => { const r = e.target.closest('.bot'); if (!r) return; if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); r.click(); } const to = e.key === 'ArrowDown' ? r.nextElementSibling : e.key === 'ArrowUp' ? r.previousElementSibling : null; if (to) { e.preventDefault(); to.focus(); } });
$('#all').onclick = () => { const every = ids().length === now.accounts.length; picked.clear(); if (!every) now.accounts.forEach(b => picked.add(b.userId)); changed(); };
box.addEventListener('click', async e => {
  const d = e.target.closest('[data-do]')?.dataset.do; if (!d) return; if (d !== 'remove') { tell(d); return; } const n = ids().length; if (!n) { toast('Tick the bots you want to remove first', true); return; }
  if (await ask(`Remove ${many(n, 'bot')}?`, "Their accounts stay on the server, but you'd need their passwords to add them back.", 'Remove')) { tell('removeMany'); picked.clear(); changed(); }
});
$('#rename').onsubmit = e => { e.preventDefault(); const name = e.target.n.value.trim(); if (!ids().length) { toast('Tick the bot you want to rename first', true); return; } if (!name) { toast('Type a name first', true); return; } tell('rename', { name }); e.target.reset(); };
$('#make').onsubmit = e => { e.preventDefault(); const n = Math.min(20, Math.max(1, Number(e.target.n.value) || 1)); made = 0; $('button', e.target).disabled = true; $('#making').hidden = false; $('#making').textContent = `Making ${many(n, 'bot')}`; send('generateAccount', { count: n, autoLogin: e.target.go.checked }); };
$('#show-bots').onclick = () => box.classList.toggle('open'); $('#main').addEventListener('click', () => box.classList.remove('open'));
export function making(m) { if (m.status === 'done') $('#making').textContent = `${many(++made, 'bot')} made`; if (m.status === 'error') $('#making').textContent = m.detail; if (m.allDone) { $('#make button').disabled = false; if (made) setTimeout(() => { $('#making').hidden = true; }, 4000); } }
export const credentials = m => copy(`${m.username}\n${m.password}`, `${m.name}'s name and password`);
