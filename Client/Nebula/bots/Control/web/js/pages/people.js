// SPDX-License-Identifier: GPL-3.0-only
import { html, draw, $, now, tell, send, known, empty, copy, later } from '../core.js';
let answer = '';
export function people(main) {
  draw(main, html`<div class="head"><div><h1>People</h1><p>Everyone in the same instance as the bots.</p></div><input class="input" type="search" id="find" placeholder="Search by name" aria-label="Search people"></div><div id="out"></div>
  <section><h2>On this server</h2><form class="with" id="look"><input class="input" name="q" placeholder="A name, a user ID or a group ID" aria-label="Name or ID" spellcheck="false"></form><div class="row"><button class="btn small" data-find="apiLookupUser">Look up a person</button><button class="btn small" data-find="apiSendFriend">Send a friend request</button><button class="btn small" data-find="apiLookupGroup">Look up a group</button><button class="btn small" data-find="apiJoinGroup">Join a group</button><button class="btn small" data-find="apiGetFriends">List friends</button></div><pre class="code" id="answer" role="status"></pre></section>`);
  const show = () => {
    const s = $('#find').value.trim().toLowerCase(); const l = now.players.filter(p => p.name.toLowerCase().includes(s)).sort((a, b) => a.isLocal - b.isLocal || a.name.localeCompare(b.name));
    draw($('#out'), l.length ? html`<ul class="rows">${l.map(p => html`<li data-actor="${p.actor}" data-id="${p.userId}" data-avatar="${p.avatarId}" data-name="${p.name}"><div class="who"><b>${p.name}</b><small>${p.isLocal ? 'Your bot' : 'Player'}${p.avatarId && `, wearing ${known('avatars', p.avatarId)?.name || 'a private avatar'}`}</small></div>${!p.isLocal && html`<button class="btn small" data-act="ring">Circle</button><button class="btn small" data-act="follow">Follow</button>`}<button class="btn small" data-act="goto">Go to</button><button class="btn small" data-act="avatar">Wear their avatar</button><button class="btn small" data-act="copy">Copy ID</button></li>`)}</ul>` : now.players.length ? empty('Nobody by that name', 'Try a shorter piece of it.') : empty("The bots aren't in a world", 'Start some and the people around them show up here.')); $('#answer').textContent = answer;
  };
  main.onclick = e => {
    const b = e.target.closest('[data-act]'); const p = b?.closest('li').dataset; if (p) { const a = b.dataset.act; if (a === 'ring') tell('pattern', { style: 'ring', target: p.id || p.actor, radius: 3, rpm: 4, face: 'in' }); if (a === 'follow') tell('pattern', { style: 'follow', target: p.id || p.actor }); if (a === 'goto') tell('teleportTo', { actor: Number(p.actor) }); if (a === 'avatar') tell('cloneAvatar', { actor: Number(p.actor) }); if (a === 'copy') copy(p.id, `${p.name}'s ID`); }
    const f = e.target.closest('[data-find]'); if (f) { const q = $('#look').q.value.trim(); if (!q && f.dataset.find !== 'apiGetFriends') { answer = 'Type a name or ID first.'; show(); return; } answer = 'Looking'; show(); send(f.dataset.find, { query: q, userId: q, groupId: q }); }
  };
  $('#find').oninput = later(show, 60); $('#look').onsubmit = e => { e.preventDefault(); $('[data-find]', main).click(); }; show(); return { update: show, answer: t => { answer = t; show(); } };
}
