/* Leonida Studio — interface (WebView2). Échanges JSON avec le moteur C# : {id, cmd, args} → {id, ok, data|error, code} ; événements {event, data}. */
'use strict';
(() => {
const LS = (window.LS = {});
const $ = (s, r = document) => r.querySelector(s);
const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const norm = s => String(s ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, ' ').trim();
const stamp = s => { s = Math.max(0, +s || 0); const m = Math.floor(s / 60), r = s - m * 60; return s >= 3600 ? `${Math.floor(s / 3600)}:${String(m % 60).padStart(2, '0')}:${String(Math.floor(r)).padStart(2, '0')}` : `${m}:${r.toFixed(1).padStart(4, '0')}`; };
const stampShort = s => { s = Math.max(0, +s || 0); const m = Math.floor(s / 60); return s >= 3600 ? `${Math.floor(s / 3600)}:${String(m % 60).padStart(2, '0')}:${String(Math.floor(s % 60)).padStart(2, '0')}` : `${m}:${String(Math.floor(s % 60)).padStart(2, '0')}`; };
const debounce = (f, ms) => { let t; return (...a) => { clearTimeout(t); t = setTimeout(() => f(...a), ms); }; };
const errors = [];
// erreurs de l'interface : gardées pour l'autotest et écrites dans le journal de l'appli (diagnostic à distance)
let logged = 0;
function uiLog(text) { if (logged++ < 40) try { window.chrome?.webview?.postMessage({ id: '', cmd: 'ui.log', args: { text: String(text).slice(0, 600) } }); } catch {} }
window.addEventListener('error', e => { const m = String(e.message || e) + (e.filename ? ` (${e.filename.split('/').pop()}:${e.lineno})` : ''); errors.push(m); uiLog('ERREUR ' + m); });
window.addEventListener('unhandledrejection', e => { if (!(e.reason && e.reason.handled)) { const m = String(e.reason && (e.reason.message || e.reason)); errors.push(m); uiLog('ERREUR (promesse) ' + m); } });

// ===================================================================== pont avec le C#
const wv = window.chrome && window.chrome.webview ? window.chrome.webview : (window.__mock || null);
const pending = new Map();
let seq = 0;
const handlers = {};
function send(cmd, args = {}, files) {
  return new Promise((resolve, reject) => {
    const id = 'm' + (++seq);
    pending.set(id, { resolve, reject });
    const msg = { id, cmd, args };
    if (!wv) { reject(Object.assign(new Error('Moteur indisponible'), { code: 'NO_HOST' })); return; }
    if (files && files.length && wv.postMessageWithAdditionalObjects) wv.postMessageWithAdditionalObjects(msg, files);
    else wv.postMessage(msg);
  });
}
if (wv) wv.addEventListener('message', e => {
  const m = typeof e.data === 'string' ? JSON.parse(e.data) : e.data;
  if (m.id && pending.has(m.id)) {
    const p = pending.get(m.id); pending.delete(m.id);
    if (m.ok) p.resolve(m.data); else p.reject(Object.assign(new Error(m.error || 'Erreur'), { code: m.code }));
  } else if (m.event && handlers[m.event]) {
    try { handlers[m.event](m.data); } catch (err) { errors.push('event ' + m.event + ': ' + err.message); }
  }
});
const on = (evt, f) => (handlers[evt] = f);

/** Appel au moteur avec gestion des cas prévus : moteur vidéo / voix à installer, confirmation demandée. */
async function api(cmd, args = {}, files) {
  try { return await send(cmd, args, files); }
  catch (err) {
    err.handled = true;
    if (err.code === 'NEED_FFMPEG' || err.code === 'NEED_VOICES') {
      const what = err.code === 'NEED_FFMPEG' ? 'ffmpeg' : 'voices';
      if (await ask(err.message + '\n\nInstaller maintenant ?', 'Installer', what === 'ffmpeg' ? 'Moteur vidéo' : 'Voix off')) {
        showProgress('engine', 0, 'Installation…');
        try { await send('engine.install', { what }); } catch (e2) { toast(e2.message, 'error'); hideProgress('engine'); throw Object.assign(e2, { handled: true }); }
        hideProgress('engine');
        return api(cmd, args, files);
      }
      throw err;
    }
    if (err.code === 'NEED_MODEL') {
      if (await ask(err.message + '\n\nTélécharger maintenant ?', 'Télécharger', 'Détourage')) {
        try { await send('mini.install'); } catch (e2) { toast(e2.message, 'error'); throw Object.assign(e2, { handled: true }); }
        return api(cmd, args, files);
      }
      throw err;
    }
    if (err.code === 'CONFIRM') {
      if (await ask(err.message, 'Continuer')) return api(cmd, { ...args, confirmed: true }, files);
      throw err;
    }
    if (err.code !== 'CANCELLED') toast(err.message, err.code === 'EMPTY' || err.code === 'NOT_READY' || err.code === 'COMBINE' ? 'warn' : 'error');
    throw err;
  }
}
const quiet = p => p.catch(() => {});

// ===================================================================== état
const S = {
  tab: 'rename', vehicles: [], regions: [], voices: [], moods: [], version: '',
  rename: { items: [], sel: null, summary: {} },
  video: { clips: [], sel: null, detail: null, checked: new Set() },
  auto: { rushes: [], sel: null, detail: null, seg: null, options: {} },
  settings: null, settingsDirty: false, theme: 'sunset',
  busy: { rename: false, video: false, auto: false },
};

// ===================================================================== fenêtre
document.addEventListener('mousedown', e => {
  if (e.button !== 0) return;
  const edge = e.target.closest('[data-edge]');
  if (edge) { e.preventDefault(); quiet(send('win.drag', { edge: edge.dataset.edge })); return; }
  const tb = e.target.closest('#titlebar');
  if (tb && !e.target.closest('button, a, input, select, .tabs, .chip')) { e.preventDefault(); quiet(send('win.drag', { edge: 'caption' })); }
});
$('#titlebar').addEventListener('dblclick', e => { if (!e.target.closest('button, .tabs')) quiet(send('win.maximize')); });
$('#wMin').onclick = () => quiet(send('win.minimize'));
$('#wMax').onclick = () => quiet(send('win.maximize'));
$('#wClose').onclick = () => quiet(send('win.close'));
on('win.state', d => document.body.classList.toggle('maximized', !!d.maximized));

// ===================================================================== onglets (pastille liquide)
let lastInkX = null;
let inkTimer = 0;
function placeInk(btn, animate = true) {
  const ink = $('#tabInk'), box = $('#tabs').getBoundingClientRect(), r = btn.getBoundingClientRect();
  const x = r.left - box.left, w = r.width;
  const set = (px, pw, sy) => { ink.style.setProperty('--x', px + 'px'); ink.style.width = pw + 'px'; ink.style.setProperty('--sy', sy); };
  clearTimeout(inkTimer);
  if (!animate || lastInkX === null) { ink.style.transition = 'none'; set(x, w, 1); ink.offsetWidth; ink.style.transition = ''; }
  else {
    // goutte de liquide : elle s'étire vers l'onglet visé en s'aplatissant, puis se rétracte avec un rebond (ressort)
    const from = lastInkX, fromW = parseFloat(ink.style.width) || w;
    const left = Math.min(from, x), right = Math.max(from + fromW, x + w);
    ink.classList.add('stretch');
    set(left, right - left, 0.8);
    inkTimer = setTimeout(() => { ink.classList.remove('stretch'); set(x, w, 1); }, 190);
  }
  lastInkX = x;
}
const order = ['rename', 'video', 'auto', 'mini', 'settings'];
function setTab(name, animate = true) {
  const prev = S.tab;
  S.tab = name;
  $$('.tab').forEach(b => b.classList.toggle('on', b.dataset.tab === name));
  placeInk($(`.tab[data-tab="${name}"]`), animate);
  const dir = order.indexOf(name) - order.indexOf(prev);
  $$('.view').forEach(v => {
    const isOn = v.dataset.view === name;
    v.classList.toggle('left', !isOn && order.indexOf(v.dataset.view) < order.indexOf(name));
    v.classList.toggle('on', isOn);
  });
  // zones de la page en cascade (barre d'actions, puis panneau gauche, puis panneau droit) + reflet qui balaie
  if (animate && dir !== 0) {
    const v = $(`.view[data-view="${name}"]`);
    v.classList.remove('cascade', 'back'); void v.offsetWidth;
    v.classList.add('cascade'); v.classList.toggle('back', dir < 0);
    const panel = v.querySelector('.split > .panel, .settings-grid > *, .panel');
    if (panel && getComputedStyle(panel).position !== 'static') { const sw = document.createElement('i'); sw.className = 'cascade-sweep'; panel.appendChild(sw); setTimeout(() => sw.remove(), 800); }
    clearTimeout(v.__casc); v.__casc = setTimeout(() => v.classList.remove('cascade', 'back'), 750);
  }
  if (name === 'settings' && !S.settingsDirty) loadSettings();
  if (name === 'video' && dir !== 0) renderVideo();
  if (name === 'auto' && dir !== 0) renderAuto();
  if (name === 'mini' && LS.mini) LS.mini.shown();
}
$$('.tab').forEach(b => (b.onclick = () => setTab(b.dataset.tab)));
window.addEventListener('resize', debounce(() => placeInk($('.tab.on') || $('.tab'), false), 60));

// ===================================================================== thème
function applyTheme(t) {
  S.theme = t === 'ocean' ? 'ocean' : 'sunset';
  document.documentElement.dataset.theme = S.theme;
  $('#themeBtn').textContent = S.theme === 'ocean' ? '🏖 Ocean Drive Day' : '🌅 Sunset';
  $$('#sTheme button').forEach(b => b.classList.toggle('on', b.dataset.v === S.theme));
}
async function setTheme(t) { applyTheme(t); await quiet(send('settings.theme', { theme: S.theme })); }
$('#themeBtn').onclick = () => setTheme(S.theme === 'ocean' ? 'sunset' : 'ocean');
$$('#sTheme button').forEach(b => (b.onclick = () => setTheme(b.dataset.v)));

// ===================================================================== toasts, modales, progression
function toast(text, kind = 'info', ms) {
  const el = document.createElement('div');
  el.className = `toast glass ${kind}`;
  el.textContent = text;
  $('#toasts').appendChild(el);
  const life = ms ?? (kind === 'error' ? 9000 : kind === 'mini' ? 3500 : 5200);
  setTimeout(() => { el.classList.add('out'); setTimeout(() => el.remove(), 320); }, life);
  while ($('#toasts').children.length > 5) $('#toasts').firstChild.remove();
}
let lastAi = '';
on('toast', d => toast(d.text, d.kind));
on('ai.status', d => { if (d.text !== lastAi) { lastAi = d.text; toast('🤖 ' + d.text, 'mini'); setTimeout(() => (lastAi = ''), 4000); } });

let modalClose = null;
function openModal(html, cls = '') {
  const m = $('#modal');
  if ($('#modalLayer').classList.contains('closing')) modalOpening = true;
  $('#modalLayer').classList.remove('closing');
  m.className = 'modal glass ' + cls;
  if (typeof html === 'string') m.innerHTML = html; else { m.innerHTML = ''; m.appendChild(html); }
  $('#modalLayer').hidden = false;
  $$('[data-close]', m).forEach(b => (b.onclick = () => closeModal()));
  return m;
}
function closeModal(result) {
  const layer = $('#modalLayer');
  if (layer.hidden) return;
  $$('video, audio', $('#modal')).forEach(v => { try { v.pause(); v.removeAttribute('src'); v.load(); } catch {} });
  const f = modalClose; modalClose = null;
  if (f) f(result);
  // fermeture « liquide » : la fenêtre se rétracte puis disparaît
  layer.classList.add('closing');
  setTimeout(() => { layer.classList.remove('closing'); if (!modalOpening) { layer.hidden = true; $('#modal').innerHTML = ''; } modalOpening = false; }, 250);
}
let modalOpening = false;
$('#modalLayer').addEventListener('mousedown', e => { if (e.target.id === 'modalLayer') closeModal(false); });
document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('#modalLayer').hidden) closeModal(false); });
function ask(message, okLabel = 'OK', title = 'Leonida Studio') {
  return new Promise(res => {
    const m = openModal(`<div class="mhead"><h2 class="gta-title">${esc(title)}</h2></div><p class="msg">${esc(message)}</p>
      <div class="mfoot"><button class="pill glass-pill" data-no>Annuler</button><button class="pill primary" data-yes>${esc(okLabel)}</button></div>`, 'small');
    modalClose = r => res(!!r);
    $('[data-no]', m).onclick = () => closeModal(false);
    $('[data-yes]', m).onclick = () => closeModal(true);
    $('[data-yes]', m).focus();
  });
}

function progressEl(scope) { return $(`.progress[data-scope="${scope}"]`); }
function showProgress(scope, p, label) {
  const el = progressEl(scope);
  if (!el) { if (label) toast(label, 'mini', 2500); return; }
  el.hidden = false;
  el.querySelector('.bar i').style.width = Math.round(p * 1000) / 10 + '%';
  el.querySelector('.bar').classList.toggle('indeterminate', p <= 0.001);
  el.querySelector('.plabel').textContent = label || '';
}
function hideProgress(scope) { const el = progressEl(scope); if (el && !S.busy[scope]) el.hidden = true; }
on('progress', d => {
  if (d.scope === 'engine' || d.scope === 'update') { showModalProgress(d); return; }
  if (!d.label && d.p === 0) { if (!S.busy[d.scope]) hideProgress(d.scope); return; }
  showProgress(d.scope, d.p, d.label);
});
function showModalProgress(d) {
  let el = $('#engineProg');
  if (!el) {
    el = document.createElement('div');
    el.id = 'engineProg';
    el.className = 'toast glass';
    el.innerHTML = '<div class="plabel"></div><div class="progress" style="padding:6px 0 0;border:0;background:none;box-shadow:none"><div class="bar"><i></i></div></div>';
    $('#toasts').appendChild(el);
  }
  el.querySelector('.plabel').textContent = d.label;
  el.querySelector('.bar i').style.width = (d.p * 100).toFixed(1) + '%';
  if (d.p >= 1) setTimeout(() => el.remove(), 2500);
}
on('busy', d => {
  S.busy[d.scope] = d.on;
  const btn = { rename: '#rAnalyze', video: '#vAnalyze', auto: '#aAnalyze' }[d.scope];
  if (btn) $(btn).textContent = d.on ? '⏹ Arrêter' : '🔍 Analyser';
  const el = progressEl(d.scope);
  if (el) { if (d.on) { el.hidden = false; } else setTimeout(() => { if (!S.busy[d.scope]) el.hidden = true; }, 600); }
  $$(`.view[data-view="${d.scope}"] .pill.primary`).forEach(b => b.classList.toggle('disabled', d.on && d.scope !== 'rename'));
});
$$('[data-stop]').forEach(b => (b.onclick = () => quiet(send(b.dataset.stop))));

// ===================================================================== recherche de véhicule
function vehicleSearch(root, onPick) {
  const input = $('input', root), list = $('.vlist', root);
  let hits = [], hi = 0;
  const render = () => {
    const q = norm(input.value);
    if (!q) { root.classList.remove('open'); return; }
    const words = q.split(' ');
    hits = S.vehicles.filter(v => { const t = v._n || (v._n = norm(`${v.display} ${v.set} ${v.type} ${v.typeFr}`)); return words.every(w => t.includes(w)); }).slice(0, 60);
    hi = 0;
    list.innerHTML = hits.length ? hits.map((v, i) => `<div data-i="${i}" class="${i === 0 ? 'hi' : ''}"><span>${esc(v.display)}</span><small>${esc(v.set)} · ${esc(v.type)}</small></div>`).join('') : '<div class="muted">Aucun véhicule</div>';
    root.classList.add('open');
  };
  input.addEventListener('input', render);
  input.addEventListener('focus', render);
  input.addEventListener('blur', () => setTimeout(() => root.classList.remove('open'), 150));
  input.addEventListener('keydown', e => {
    if (!root.classList.contains('open')) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault(); hi = (hi + (e.key === 'ArrowDown' ? 1 : -1) + hits.length) % Math.max(1, hits.length);
      $$('div', list).forEach((d, i) => d.classList.toggle('hi', i === hi));
    } else if (e.key === 'Enter' && hits[hi]) { e.preventDefault(); pick(hits[hi]); }
  });
  list.addEventListener('mousedown', e => { const d = e.target.closest('[data-i]'); if (d) { e.preventDefault(); pick(hits[+d.dataset.i]); } });
  function pick(v) { input.value = ''; root.classList.remove('open'); input.blur(); onPick(v); }
  return { set: txt => (input.placeholder = txt ? `🔎 ${txt}` : '🔎 Chercher un véhicule (nom, marque, set)…') };
}

// ===================================================================== RENOMMER
const statusClass = s => /Trouvé|Choisi|Renommé|Prêt|Déjà/.test(s) ? 'ok' : /vérifier|\?/.test(s) ? 'warn' : /Non trouvé|Erreur|✖/.test(s) ? 'bad' : /Analyse|en cours/.test(s) ? 'run' : 'idle';
function renderRename() {
  const items = S.rename.items;
  $('#rDetail').classList.toggle('nosel', S.rename.sel == null);
  $('#rEmpty').hidden = items.length > 0;
  $('#rGrid').hidden = items.length === 0;
  $('#rGrid tbody').innerHTML = items.map(rowRename).join('');
  const s = S.rename.summary || {};
  $('#rStats').textContent = `${s.total ?? 0} fichier(s) • renommés : ${s.renamed ?? 0} • à vérifier : ${s.toCheck ?? 0} • base : ${s.vehicles ?? S.vehicles.length} véhicules`;
}
function rowRename(it) {
  return `<tr data-id="${it.id}" class="${S.rename.sel === it.id ? 'sel' : ''} ${it.renamed ? 'done' : ''}">
    <td><input type="checkbox" ${it.checked ? 'checked' : ''} ${it.renamed || it.vehicle < 0 ? 'disabled' : ''}></td>
    <td><span class="st ${statusClass(it.status)}">${esc(it.status)}</span></td>
    <td title="${esc(it.path)}">${it.isImage ? '📷' : '🎬'} ${esc(it.file)}${it.isImage ? ' <span class="badge thumb">SCREEN</span>' : ''}${it.source !== 'manuel' ? ` <span class="badge src">${esc(it.source)}</span>` : ''}</td>
    <td>${esc(it.date)}</td><td>${esc(it.vehicleName || '—')}</td><td>${esc(it.set)}</td><td>${esc(it.type)}</td>
    <td class="mono" title="${esc(it.newName)}">${esc(it.newName)}</td></tr>`;
}
function updateRenameRow(it) {
  const i = S.rename.items.findIndex(x => x.id === it.id);
  if (i < 0) { S.rename.items.push(it); renderRename(); return; }
  S.rename.items[i] = it;
  const tr = $(`#rGrid tr[data-id="${it.id}"]`);
  if (tr) tr.outerHTML = rowRename(it); else renderRename();
  if (S.rename.sel === it.id) refreshRenameDetail();
}
on('rename.list', d => { S.rename.items = d.items; S.rename.summary = d.summary; renderRename(); if (S.rename.sel != null) refreshRenameDetail(); });
on('rename.item', it => updateRenameRow(it));
$('#rGrid tbody').addEventListener('click', e => {
  const tr = e.target.closest('tr'); if (!tr) return;
  const id = +tr.dataset.id;
  if (e.target.matches('input[type=checkbox]')) { quiet(api('rename.check', { id, on: e.target.checked })); return; }
  selectRename(id);
});
$('#rAll').onchange = async e => { const d = await api('rename.checkAll', { on: e.target.checked }); S.rename.items = d.items; S.rename.summary = d.summary; renderRename(); };
async function selectRename(id) {
  S.rename.sel = id;
  $('#rDetail').classList.remove('nosel');
  $$('#rGrid tbody tr').forEach(r => r.classList.toggle('sel', +r.dataset.id === id));
  await refreshRenameDetail(true);
}
let lastPreview = '';
async function refreshRenameDetail(media = false) {
  if (S.rename.sel == null) return;
  let d; try { d = await api('rename.select', { id: S.rename.sel }); } catch { return; }
  const it = d.item;
  $('#rSelFile').textContent = (it.isImage ? '📷 ' : '🎬 ') + it.file;
  $('#rThumbBadge').hidden = !it.isImage;
  $('#rCopyThumb').hidden = !it.isImage;
  const p = $('#rProposal');
  if (it.renamed) { p.textContent = '✔ Déjà renommé'; p.className = 'gta-title proposal'; }
  else if (it.vehicle >= 0) { p.textContent = (it.sure ? '✔ ' : '❓ ') + it.vehicleName; p.className = 'gta-title proposal' + (it.sure ? '' : ' unsure'); }
  else { p.textContent = /Analyse|attente/.test(it.status) ? '⏳ ' + it.status : '❌ Véhicule non reconnu'; p.className = 'gta-title proposal unsure'; }
  $('#rNewName').textContent = it.renamed ? '' : (it.newName ? '→ ' + it.newName : '');
  $('#rDetailText').textContent = it.detail || '';
  $('#rOcr').textContent = d.ocr || '';
  $('#rSuggest').innerHTML = it.renamed ? '' : d.suggestions.map(s => `<button class="pill glass-pill xs" data-v="${s.id}">${esc(s.label)}</button>`).join('');
  $('#rValidate').classList.toggle('disabled', it.renamed || it.vehicle < 0);
  const key = (d.image || '') + '|' + (d.video || '');
  if (media || key !== lastPreview) {
    lastPreview = key;
    const box = $('#rPreview');
    box.classList.remove('zoomed');
    if (d.video) box.innerHTML = `<video src="${esc(d.video)}" ${d.image ? `poster="${esc(d.image)}"` : ''} controls preload="metadata"></video>`;
    else if (d.image) box.innerHTML = `<img src="${esc(d.image)}" alt="">`;
    else box.innerHTML = '<div class="ph">Aperçu après l\'analyse</div>';
  }
}
// aperçu HD zoomable des captures
$('#rPreview').addEventListener('click', e => {
  const img = $('img', e.currentTarget); if (!img) return;
  const box = e.currentTarget, r = box.getBoundingClientRect();
  if (box.classList.toggle('zoomed')) { img.style.transformOrigin = `${((e.clientX - r.left) / r.width) * 100}% ${((e.clientY - r.top) / r.height) * 100}%`; img.style.transform = 'scale(2.4)'; }
  else img.style.transform = '';
});
$('#rPreview').addEventListener('mousemove', e => {
  const box = e.currentTarget, img = $('img', box);
  if (!img || !box.classList.contains('zoomed')) return;
  const r = box.getBoundingClientRect();
  img.style.transformOrigin = `${((e.clientX - r.left) / r.width) * 100}% ${((e.clientY - r.top) / r.height) * 100}%`;
});
$('#rSuggest').addEventListener('click', e => { const b = e.target.closest('[data-v]'); if (b) setRenameVehicle(+b.dataset.v); });
const rSearch = vehicleSearch($('#rSearch'), v => setRenameVehicle(v.id));
async function setRenameVehicle(vid) {
  if (S.rename.sel == null) return;
  await quiet(api('rename.setVehicle', { id: S.rename.sel, vehicle: vid }));
  refreshRenameDetail();
}
$('#rValidate').onclick = async () => {
  if (S.rename.sel == null) return;
  const r = await api('rename.validate', { id: S.rename.sel });
  if (r && r.next != null) selectRename(r.next); else refreshRenameDetail();
};
$('#rCopyThumb').onclick = () => S.rename.sel != null && quiet(api('rename.exportThumbs', { ids: [S.rename.sel] }));
$('#rExportThumbs').onclick = () => quiet(api('rename.exportThumbs', { ids: [] }));
const pickFiles = async (kind = 'media', multi = true) => (await api('dialog.files', { kind, multi })) || [];
$('#rAdd').onclick = $('#rAdd2').onclick = async () => { const f = await pickFiles(); if (f.length) quiet(api('rename.add', { paths: f })); };
$('#rPs5').onclick = $('#rPs52').onclick = async () => {
  const dir = await api('dialog.folder', { title: 'Choisis ta clé USB PS5 (ou son dossier PS5 / CREATE)' });
  if (dir) quiet(api('rename.add', { paths: [dir], source: 'PS5' }));
};
$('#rAnalyze').onclick = () => quiet(api('rename.analyze', { auto: $('#rAuto').checked }));
$('#rRenameChecked').onclick = () => quiet(api('rename.renameChecked'));
$('#rToVideo').onclick = async () => { const r = await quiet(api('rename.toVideo')); if (r && r.added >= 0) setTab('video'); };
$('#rClear').onclick = async () => { if (await ask('Vider la liste ? (les fichiers ne sont pas supprimés)', 'Vider')) { S.rename.sel = null; quiet(api('rename.clear')); } };
$('#rDb').onclick = async () => {
  if (await ask(`La base contient ${S.vehicles.length} véhicules (vehicules.csv). Ouvrir le fichier pour le modifier ? (puis « Recharger la base » dans Réglages)`, 'Ouvrir')) quiet(send('db.open'));
};
$('#rAuto').onchange = e => quiet(api('settings.save', { settings: { renameAuto: e.target.checked } }));
document.addEventListener('keydown', e => {
  if (S.tab !== 'rename' || e.target.matches('input, select, textarea') || !$('#modalLayer').hidden) return;
  if (e.key === 'Enter') $('#rValidate').click();
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
    e.preventDefault();
    const i = S.rename.items.findIndex(x => x.id === S.rename.sel);
    const n = S.rename.items[Math.max(0, Math.min(S.rename.items.length - 1, i + (e.key === 'ArrowDown' ? 1 : -1)))];
    if (n) selectRename(n.id);
  }
});

// ===================================================================== MONTAGE VÉHICULES
function renderVideo() {
  const clips = S.video.clips;
  $('#vEmpty').hidden = clips.length > 0;
  $('#vGrid').hidden = clips.length === 0;
  $('#vGrid tbody').innerHTML = clips.map(rowVideo).join('');
}
function rowVideo(c) {
  return `<tr data-id="${esc(c.id)}" class="${S.video.sel === c.id ? 'sel' : ''}">
    <td><input type="checkbox" ${S.video.checked.has(c.id) ? 'checked' : ''}></td>
    <td><span class="st ${statusClass(c.status)}">${esc(c.status)}</span></td>
    <td>${esc(c.vehicleName)}</td><td>${esc(c.set)}</td><td>${esc(c.region)}</td><td class="mono">${esc(c.map)}</td>
    <td><span class="st ${c.shortStatus ? statusClass(c.shortStatus) : 'idle'}">${esc(c.shortStatus || '—')}</span></td><td title="${esc(c.id)}">${esc(c.file)}</td></tr>`;
}
function fillRegions(sel, list, withEmpty) {
  sel.innerHTML = (withEmpty ? '<option value="">— région —</option>' : '') + list.map(r => `<option value="${esc(r.name ?? r)}">${esc(r.name ?? r)}${r.count != null ? ` (${r.count})` : ''}</option>`).join('');
}
on('video.list', d => {
  S.video.clips = d.clips;
  const keep = $('#vRegion').value;
  fillRegions($('#vRegion'), d.regions, false);
  if (keep) $('#vRegion').value = keep;
  renderVideo();
  if (S.video.sel && !d.clips.some(c => c.id === S.video.sel)) { S.video.sel = null; clearVideoDetail(); }
});
on('video.item', c => {
  const i = S.video.clips.findIndex(x => x.id === c.id);
  if (i < 0) return;
  S.video.clips[i] = c;
  const tr = $(`#vGrid tr[data-id="${CSS.escape(c.id)}"]`);
  if (tr) tr.outerHTML = rowVideo(c);
  if (c.id === S.video.sel) selectVideo(c.id);   // état « analysé » et images à jour tout de suite
});
$('#vGrid tbody').addEventListener('click', e => {
  const tr = e.target.closest('tr'); if (!tr) return;
  const id = tr.dataset.id;
  if (e.target.matches('input[type=checkbox]')) { e.target.checked ? S.video.checked.add(id) : S.video.checked.delete(id); return; }
  selectVideo(id);
});
$('#vAll').onchange = e => { S.video.checked = new Set(e.target.checked ? S.video.clips.map(c => c.id) : []); renderVideo(); };
// image fixe : visible seulement une fois chargée ; échec → masquée et notée au journal
function setFrame(img, url) {
  if (!url) { img.classList.remove('ok'); uiLog('image fixe absente (' + img.id + ')'); return; }
  img.onload = () => img.classList.add('ok');
  img.onerror = () => { img.classList.remove('ok'); uiLog('image fixe illisible : ' + url); };
  img.src = url;
}
function clearVideoDetail() {
  S.video.detail = null;
  ['#vClipRegion', '#vStart', '#vEnd', '#vHint', '#vHintFr'].forEach(s => ($(s).value = ''));
  vSearch.set('');
  $('#vTitle').textContent = 'Sélectionne un clip'; $('#vSeg').textContent = ''; ['#vArrival', '#vMap', '#vReveal'].forEach(s => ($(s).style.backgroundImage = '')); $('#vPin').style.display = $('#vCrop').style.display = 'none'; }
async function selectVideo(id) {
  S.video.sel = id;
  $$('#vGrid tbody tr').forEach(r => r.classList.toggle('sel', r.dataset.id === id));
  let d; try { d = await api('video.select', { id }); } catch { return; }
  showVideoDetail(d);
  loadFrames();
}
function showVideoDetail(d) {
  S.video.detail = d;
  const c = d.clip;
  $('#vTitle').textContent = c.vehicle >= 0 ? c.vehicleName : 'Véhicule inconnu';
  $('#vSeg').textContent = !c.analyzed ? 'Pas encore analysé : clique sur « Analyser ».' : `Clip ${stampShort(c.duration)} • ${c.sure ? 'carte repérée automatiquement' : 'carte à vérifier (regarde les images et ajuste début / fin)'}`;
  $('#vClipRegion').value = c.region || '';
  $('#vStart').value = d.mapStart >= 0 ? d.mapStart.toFixed(1) : '';
  $('#vEnd').value = d.mapEnd >= 0 ? d.mapEnd.toFixed(1) : '';
  if (document.activeElement !== $('#vHint')) $('#vHint').value = d.hint || '';
  if (document.activeElement !== $('#vHintFr')) $('#vHintFr').value = d.hintFr || '';
  vSearch.set(c.vehicle >= 0 ? c.vehicleName : '');
  const pin = $('#vPin'); pin.style.left = d.pinX * 100 + '%'; pin.style.top = d.pinY * 100 + '%';
  const crop = $('#vCrop'); crop.style.width = d.cropWidth * 100 + '%'; crop.style.left = d.cropLeft * (1 - d.cropWidth) * 100 + '%';
}
async function loadFrames() {
  const id = S.video.sel;
  const d = S.video.detail;
  if (!d || !d.clip.hasSegments) { ['#vArrival', '#vMap', '#vReveal'].forEach(s => ($(s).style.backgroundImage = '')); $('#vPin').style.display = $('#vCrop').style.display = 'none'; return; }
  let f; try { f = await send('video.frames', { id }); } catch { return; }
  if (S.video.sel !== id) return;
  $('#vArrival').style.backgroundImage = f.arrival ? `url("${f.arrival}")` : '';
  $('#vMap').style.backgroundImage = f.map ? `url("${f.map}")` : '';
  $('#vReveal').style.backgroundImage = f.reveal ? `url("${f.reveal}")` : '';
  $('#vPin').style.display = f.map ? 'block' : 'none';
  $('#vCrop').style.display = f.reveal ? 'block' : 'none';
}
const loadFramesSoon = debounce(loadFrames, 350);
async function patchVideo(patch, frames = false) {
  if (!S.video.sel) return;
  try { const d = await api('video.update', { id: S.video.sel, patch }); showVideoDetail(d); if (frames) loadFramesSoon(); } catch {}
}
const vSearch = vehicleSearch($('#vSearch'), v => patchVideo({ vehicle: v.id }));
$('#vClipRegion').onchange = e => patchVideo({ region: e.target.value });
$('#vStart').onchange = () => patchVideo({ mapStart: +$('#vStart').value, mapEnd: +$('#vEnd').value }, true);
$('#vEnd').onchange = () => patchVideo({ mapStart: +$('#vStart').value, mapEnd: +$('#vEnd').value }, true);
$('#vHint').oninput = debounce(() => patchVideo({ hint: $('#vHint').value }), 500);
$('#vHintFr').oninput = debounce(() => patchVideo({ hintFr: $('#vHintFr').value }), 500);
$('#vMap').onclick = e => { if (!S.video.detail) return; const r = e.currentTarget.getBoundingClientRect(); patchVideo({ pinX: (e.clientX - r.left) / r.width, pinY: (e.clientY - r.top) / r.height }); };
$('#vReveal').onclick = e => { if (!S.video.detail) return; const r = e.currentTarget.getBoundingClientRect(); patchVideo({ focusX: (e.clientX - r.left) / r.width }); };
$('#vArrival').parentElement.ondblclick = $('#vMap').ondblclick = () => openFraming('map');
$('#vReveal').ondblclick = () => openFraming('vehicle');
$('#vAdd').onclick = async () => { const f = await pickFiles('video'); if (f.length) quiet(api('video.add', { paths: f })); };
$('#vAnalyze').onclick = () => quiet(api('video.analyze', { ids: [...S.video.checked] }));
$('#vRedetect').onclick = () => S.video.sel && quiet(api('video.analyze', { ids: [S.video.sel], redetect: true }).then(() => selectVideo(S.video.sel)));
const checkedOrSel = () => { const ids = [...S.video.checked]; if (!ids.length && S.video.sel) ids.push(S.video.sel); return ids; };
$('#vShorts').onclick = () => quiet(api('video.shorts', { ids: checkedOrSel(), combine: false }).then(openResult));
$('#vCombine').onclick = () => quiet(api('video.shorts', { ids: [...S.video.checked], combine: true }).then(openResult));
$('#vOneShort').onclick = () => S.video.sel && quiet(api('video.shorts', { ids: [S.video.sel], combine: false }).then(openResult));
$('#vRegionBtn').onclick = () => quiet(api('video.region', { region: $('#vRegion').value, ids: [...S.video.checked] }).then(openResult));
$('#vFolder').onclick = () => quiet(send('video.openFolder', {}));
$('#vRemove').onclick = async () => {
  const ids = checkedOrSel(); if (!ids.length) return;
  let list = null;
  for (const id of ids) list = await quiet(api('video.remove', { id })) || list;
  if (list) handlers['video.list'](list);
  S.video.checked.clear(); S.video.sel = null; clearVideoDetail();
};
$('#vBig').onclick = () => openFraming('map');
function openResult(r) { if (r && r.dir && r.files && r.files.length) quiet(send('app.open', { path: r.dir })); }

// ---- grande fenêtre de cadrage
async function openFraming(mode = 'map') {
  const d = S.video.detail;
  if (!d || !d.clip.hasSegments) { toast('Analyse d\'abord ce clip (la carte doit être repérée).', 'warn'); return; }
  const node = $('#tplFraming').content.cloneNode(true);
  const m = openModal(node);
  const st = { mode, mapStart: d.mapStart, mapEnd: d.mapEnd, pinX: d.pinX, pinY: d.pinY, focusX: d.focusX, shotTime: d.shotTime, cropWidth: d.cropWidth };
  const v = $('#fVideo', m), img = $('#fImg', m), seek = $('#fSeek', m), dur = d.clip.duration || 60;
  seek.max = dur;
  let t = 0;
  const frameAt = debounce(async time => { try { const r = await send('video.frameAt', { id: d.clip.id, t: time, width: 1280 }); setFrame(img, r.url); } catch {} }, 120);
  if (d.playable && d.video) {
    v.src = d.video;
    // vidéo illisible ici (codec absent) : images extraites par ffmpeg à la place
    v.addEventListener('error', () => { v.remove(); img.style.visibility = ''; frameAt(t); }, { once: true });
    // à l'arrêt : image exacte extraite par ffmpeg par-dessus (la vidéo peut rester noire avec les clips HEVC / HDR de la PS5)
    v.onplay = () => (img.style.visibility = 'hidden');
    v.onpause = () => { img.style.visibility = ''; frameAt(v.currentTime); };
  } else { v.remove(); }
  frameAt(t);
  const go = time => {
    t = Math.max(0, Math.min(dur, time)); seek.value = t; $('#fTime', m).textContent = stamp(t);
    if (v.isConnected) { try { v.currentTime = t; } catch {} }
    if (!v.isConnected || v.paused) frameAt(t);
    draw();
  };
  const cropLeft = () => { const w = d.width, h = d.height, cw = h * 9 / 16; if (w <= cw) return 0; return Math.max(0, Math.min(1, (st.focusX * w - cw / 2) / (w - cw))); };
  function draw() {
    const pin = $('#fPin', m), crop = $('#fCrop', m);
    pin.style.display = st.mode === 'map' ? 'block' : 'none';
    crop.style.display = st.mode === 'vehicle' ? 'block' : 'none';
    pin.style.left = st.pinX * 100 + '%'; pin.style.top = st.pinY * 100 + '%';
    crop.style.width = st.cropWidth * 100 + '%'; crop.style.left = cropLeft() * (1 - st.cropWidth) * 100 + '%';
    $('#fMapRange', m).style.left = (st.mapStart / dur) * 100 + '%';
    $('#fMapRange', m).style.width = Math.max(0.5, ((st.mapEnd - st.mapStart) / dur) * 100) + '%';
    $('#fShot', m).style.left = (st.shotTime / dur) * 100 + '%';
    $('#fHead', m).style.left = (t / dur) * 100 + '%';
    $('#fMapTools', m).hidden = st.mode !== 'map';
    $('#fVehTools', m).hidden = st.mode !== 'vehicle';
    $$('#fMode button', m).forEach(b => b.classList.toggle('on', b.dataset.v === st.mode));
  }
  const setMode = md => { st.mode = md; go(md === 'map' ? st.mapStart + Math.min(2, (st.mapEnd - st.mapStart) / 2) : st.shotTime); };
  $$('#fMode button', m).forEach(b => (b.onclick = () => setMode(b.dataset.v)));
  seek.oninput = () => go(+seek.value);
  if (v.isConnected) v.ontimeupdate = () => { if (!v.paused) { t = v.currentTime; seek.value = t; $('#fTime', m).textContent = stamp(t); draw(); } };
  $('#fPlay', m).onclick = () => { if (!v.isConnected) return; if (v.paused) { v.play(); $('#fPlay', m).textContent = '⏸'; } else { v.pause(); $('#fPlay', m).textContent = '▶'; } };
  $('#fTrack', m).onclick = e => { const r = e.currentTarget.getBoundingClientRect(); go(((e.clientX - r.left) / r.width) * dur); };
  const stage = $('#fStage', m);
  let dragging = false;
  const place = e => {
    const r = stage.getBoundingClientRect(), x = Math.max(0, Math.min(1, (e.clientX - r.left) / r.width)), y = Math.max(0, Math.min(1, (e.clientY - r.top) / r.height));
    if (st.mode === 'map') { st.pinX = x; st.pinY = y; } else st.focusX = x;
    draw();
  };
  stage.onmousedown = e => { dragging = true; place(e); };
  stage.onmousemove = e => { if (dragging) place(e); };
  window.addEventListener('mouseup', () => (dragging = false), { once: false });
  $('#fStart', m).onclick = () => { st.mapStart = Math.round(t * 10) / 10; if (st.mapEnd <= st.mapStart) st.mapEnd = st.mapStart + 1; draw(); };
  $('#fEnd', m).onclick = () => { st.mapEnd = Math.max(st.mapStart + 0.5, Math.round(t * 10) / 10); draw(); };
  $('#fCenter', m).onclick = () => { st.pinX = 0.5; st.pinY = 0.5; draw(); };
  $('#fShotHere', m).onclick = () => { st.shotTime = Math.round(t * 10) / 10; draw(); };
  $('#fSave', m).onclick = async () => {
    await patchVideo({ mapStart: st.mapStart, mapEnd: st.mapEnd, pinX: st.pinX, pinY: st.pinY, focusX: st.focusX, shotTime: st.shotTime }, true);
    closeModal(true);
  };
  setMode(mode);
}

// ===================================================================== MONTAGE AUTO
function renderAuto() {
  const rs = S.auto.rushes;
  $('#aEmpty').hidden = rs.length > 0;
  $('#aGrid').hidden = rs.length === 0;
  $('#aGrid tbody').innerHTML = rs.map(r => `<tr data-id="${esc(r.id)}" class="${S.auto.sel === r.id ? 'sel' : ''}">
    <td title="${esc(r.id)}">🎞 ${esc(r.file)}</td><td class="mono">${esc(r.durationText)}</td>
    <td title="${esc(r.status)}"><span class="st ${r.analyzed ? 'ok' : 'idle'}">${esc(r.status)}</span></td><td class="mono">${r.analyzed ? esc(r.kept) : '—'}</td></tr>`).join('');
  const o = S.auto.options || {};
  if (document.activeElement !== $('#aGame')) $('#aGame').value = o.game ?? 'GTA 6';
  if (document.activeElement !== $('#aMinutes')) $('#aMinutes').value = o.youTubeMinutes ?? 0;
  if (document.activeElement !== $('#aShortsN')) $('#aShortsN').value = o.shorts ?? 1;
  $('#aBlur').checked = !!o.shortBlurBackground; $('#aLight').checked = !!o.fixLight; $('#aSpeed').checked = !!o.speedUpCalm;
}
on('auto.list', d => { S.auto.rushes = d.rushes; S.auto.options = d.options; renderAuto(); if (S.auto.sel) selectRush(S.auto.sel, false); });
$('#aGrid tbody').addEventListener('click', e => { const tr = e.target.closest('tr'); if (tr) selectRush(tr.dataset.id); });
async function selectRush(id, media = true) {
  S.auto.sel = id;
  $$('#aGrid tbody tr').forEach(r => r.classList.toggle('sel', r.dataset.id === id));
  let d; try { d = await api('auto.select', { id }); } catch { return; }
  S.auto.detail = d;
  $('#aTitle').textContent = d.analyzed ? `${d.name} · ${stampShort(d.duration)} → ${d.keptText} gardées` : d.name;
  if (document.activeElement !== $('#aGoal')) $('#aGoal').value = d.goal || '';
  $('#aStory').hidden = !d.story;
  $('#aStory').innerHTML = d.story ? `<b>Fil conducteur</b> · ${esc(d.story)}` : '';
  const v = $('#aVideo'), img = $('#aFrame');
  if (media) {
    if (d.playable && d.video) { if (v.dataset.src !== d.video) { v.src = d.video; v.dataset.src = d.video; } v.hidden = false; }
    else { v.hidden = true; v.removeAttribute('src'); v.dataset.src = ''; }
    seekRush(0);
  }
  renderTimeline();
  renderSegs();
}
function segOf(i) { return S.auto.detail && S.auto.detail.segs[i]; }
function renderTimeline() {
  const d = S.auto.detail, box = $('#aTimeline .tl-segs'), ticks = $('#aTimeline .tl-ticks');
  if (!d || !d.segs.length) { box.innerHTML = ''; ticks.innerHTML = ''; return; }
  const dur = d.duration || 1;
  box.innerHTML = d.segs.map(s => {
    const h = 30 + Math.min(10, Math.max(0, s.interest)) * 7;
    return `<div class="seg ${s.cls} ${s.keep ? '' : 'cut'} ${s.forced && s.keep ? 'locked' : ''} ${s.key ? 'key' : ''} ${S.auto.seg === s.index ? 'sel' : ''}" data-i="${s.index}"
      title="${esc(s.label)} · ${stamp(s.start)} → ${stamp(s.end)}${s.desc ? ' · ' + esc(s.desc) : ''}"
      style="left:${(s.start / dur) * 100}%;width:max(3px,calc(${((s.end - s.start) / dur) * 100}% - 2px));height:${h}%"></div>`;
  }).join('');
  const step = [30, 60, 120, 300, 600, 900, 1800, 3600].find(x => dur / x <= 10) || 3600;
  let html = ''; for (let t = 0; t <= dur; t += step) html += `<span style="left:${(t / dur) * 100}%">${stampShort(t)}</span>`;
  ticks.innerHTML = html;
}
function renderSegs() {
  const d = S.auto.detail;
  $('#aSegs tbody').innerHTML = d ? d.segs.map(s => `<tr data-i="${s.index}" class="${S.auto.seg === s.index ? 'sel' : ''} ${s.keep ? '' : 'done'}">
    <td><input type="checkbox" ${s.keep ? 'checked' : ''}>${s.forced ? ' 🔒' : ''}</td><td class="mono">${stamp(s.start)}</td><td class="mono">${(s.end - s.start).toFixed(1)} s</td>
    <td><span class="legend"><span><i class="c-${s.cls}"></i>${s.key ? '★ ' : ''}${esc(s.label)}</span></span></td><td>${s.interest.toFixed(0)}/10${s.ai ? ' 🤖' : ''}</td>
    <td title="${esc(s.desc)}">${esc(s.desc)}${s.events.length ? ` <span class="muted">[jeu : ${esc(s.events.join(' · '))}]</span>` : ''}</td></tr>`).join('') : '';
  showSegInfo();
}
function showSegInfo() {
  const s = segOf(S.auto.seg), box = $('#aSegInfo');
  if (!s) { box.hidden = true; return; }
  box.hidden = false;
  $('.seg-text', box).innerHTML = `<b>${esc(s.label)}</b> · ${stamp(s.start)} → ${stamp(s.end)} · son ${s.loud} dB${s.gamma > 1.001 ? ` · éclaircie ×${s.gamma.toFixed(2)}` : ''}${s.key ? ' · ★ moment clé' : ''}<br>${esc(s.desc || '')}
    <br><span class="muted">${s.forced ? (s.keep ? '🔒 Verrouillé : toujours gardé' : '✂ Supprimé à la main') : s.keep ? 'Gardé par le choix automatique' : 'Coupé par le choix automatique'}</span>`;
}
function seekRush(t) {
  const d = S.auto.detail; if (!d) return;
  const v = $('#aVideo');
  if (!v.hidden && v.src) { try { v.currentTime = t; } catch {} }
  if (v.hidden || v.paused) quiet(send('auto.frame', { id: d.id, t }).then(r => setFrame($('#aFrame'), r.url)));
  $('#aTimeline .tl-head').style.left = `calc(6px + (100% - 12px) * ${t / (d.duration || 1)})`;
}
function selectSeg(i) {
  S.auto.seg = i;
  $$('#aTimeline .seg').forEach(e => e.classList.toggle('sel', +e.dataset.i === i));
  $$('#aSegs tbody tr').forEach(e => e.classList.toggle('sel', +e.dataset.i === i));
  const s = segOf(i); if (s) seekRush(s.start + Math.min(1, (s.end - s.start) / 3));
  showSegInfo();
}
$('#aTimeline').addEventListener('click', e => {
  const seg = e.target.closest('.seg');
  if (seg) { selectSeg(+seg.dataset.i); return; }
  const d = S.auto.detail; if (!d) return;
  const r = $('#aTimeline .tl-segs').getBoundingClientRect();
  seekRush(Math.max(0, Math.min(1, (e.clientX - r.left) / r.width)) * d.duration);
});
$('#aTimeline').addEventListener('dblclick', e => { const seg = e.target.closest('.seg'); if (seg) { const s = segOf(+seg.dataset.i); setSeg(s.index, s.keep ? 'cut' : 'lock'); } });
$('#aVideo').addEventListener('timeupdate', e => { const d = S.auto.detail; if (d) $('#aTimeline .tl-head').style.left = `calc(6px + (100% - 12px) * ${e.target.currentTime / (d.duration || 1)})`; });
$('#aVideo').addEventListener('click', e => (e.target.paused ? e.target.play() : e.target.pause()));
$('#aFrame').addEventListener('click', () => $('#aVideo').play());
$('#aVideo').addEventListener('error', e => { if (!e.target.getAttribute('src')) return; uiLog('vidéo illisible dans WebView2 : ' + (e.target.error?.code || '?')); e.target.hidden = true; seekRush(0); });
$('#aVideo').addEventListener('play', () => ($('#aFrame').style.visibility = 'hidden'));
$('#aVideo').addEventListener('pause', e => { $('#aFrame').style.visibility = ''; seekRush(e.target.currentTime); });
$('#aSegs tbody').addEventListener('click', e => {
  const tr = e.target.closest('tr'); if (!tr) return;
  const i = +tr.dataset.i;
  if (e.target.matches('input[type=checkbox]')) { setSeg(i, e.target.checked ? 'lock' : 'cut'); return; }
  selectSeg(i);
});
$$('#aSegInfo [data-seg]').forEach(b => (b.onclick = () => S.auto.seg != null && setSeg(S.auto.seg, b.dataset.seg)));
async function setSeg(i, mode) {
  const d = S.auto.detail; if (!d) return;
  try {
    const nd = await api('auto.seg', { id: d.id, index: i, mode });
    S.auto.detail = nd; S.auto.seg = i;
    $('#aTitle').textContent = `${nd.name} · ${stampShort(nd.duration)} → ${nd.keptText} gardées`;
    renderTimeline(); renderSegs();
  } catch {}
}
$('#aGoal').oninput = debounce(() => S.auto.sel && quiet(api('auto.goal', { id: S.auto.sel, goal: $('#aGoal').value })), 500);
const saveAutoOptions = debounce(async () => {
  const options = { game: $('#aGame').value, youTubeMinutes: +$('#aMinutes').value || 0, shorts: +$('#aShortsN').value || 0,
    shortBlurBackground: $('#aBlur').checked, fixLight: $('#aLight').checked, speedUpCalm: $('#aSpeed').checked };
  try { S.auto.options = await api('auto.options', { options }); } catch {}
}, 400);
['#aGame', '#aMinutes', '#aShortsN', '#aBlur', '#aLight', '#aSpeed'].forEach(s => $(s).addEventListener('change', saveAutoOptions));
$('#aAdd').onclick = async () => { const f = await pickFiles('video'); if (f.length) quiet(api('auto.add', { paths: f })); };
$('#aAnalyze').onclick = () => quiet(api('auto.analyze', { ids: [] }).then(() => S.auto.sel && selectRush(S.auto.sel, false)));
// 🚀 production complète : analyse → vidéo YouTube → Shorts → 3 meilleures images → miniatures CTR (A/B, 16:9 + 9:16)
let fullRunning = false;
$('#aFull').onclick = async () => {
  if (fullRunning) return;
  const list = (S.auto.rushes || []).filter(r => !S.auto.sel || r.id === S.auto.sel);
  if (!list.length) { toast('Ajoute d\'abord un rush (ou branche OBS / la clé USB PS5).', 'warn'); return; }
  fullRunning = true; $('#aFull').classList.add('disabled');
  const total = list.length, done = [];
  const dock = (detail, p, k) => LeonidaProgress.update({ mode: 'PRODUCTION IA', heading: `Production complète ${k + 1}/${total}`, detail, percent: ((k + p) / total) * 100, cancel: false });
  try {
    for (let k = 0; k < total; k++) {
      const r = list[k], id = r.id;
      if (!r.analyzed) { dock('Analyse du rush (fenêtres temporelles)…', 0.02, k); await api('auto.analyze', { ids: [id] }); }
      dock('Montage de la vidéo YouTube…', 0.25, k); const yt = await api('auto.build', { id, kind: 'youtube' });
      dock('Montage des Shorts…', 0.5, k); await api('auto.build', { id, kind: 'short' });
      dock('Extraction des 3 meilleures images HD…', 0.7, k); const fr = await api('auto.bestFrames', { id, n: 3 });
      const title = fr.name;
      const th = await LS.mini.produce(fr.files, title, (t, p) => dock(t, 0.72 + p * 0.27, k));
      done.push({ name: r.name || title, dir: yt && yt.dir, thumbs: th.dir });
    }
    LeonidaProgress.update({ mode: 'TERMINÉ', heading: 'Production complète terminée !', detail: `${done.length} rush(s) : vidéo YouTube, Shorts et 6 miniatures chacun`, percent: 100, done: true });
    dockS.scope = 'auto'; dockS.done = { file: done[0].dir || '', dir: done[0].dir || done[0].thumbs }; dockHide(30000);
    toast(`🚀 Production terminée : ${done.map(d => d.name).join(', ')}`, 'ok');
  } catch (e) {
    LeonidaProgress.hide();
    if (!e.handled) toast('Production interrompue : ' + e.message, 'error');
  } finally { fullRunning = false; $('#aFull').classList.remove('disabled'); }
};
$('#aYouTube').onclick = () => S.auto.sel ? quiet(api('auto.build', { id: S.auto.sel, kind: 'youtube' }).then(openResult)) : toast('Sélectionne un rush.', 'warn');
$('#aShorts').onclick = () => S.auto.sel ? quiet(api('auto.build', { id: S.auto.sel, kind: 'short' }).then(openResult)) : toast('Sélectionne un rush.', 'warn');
$('#aFolder').onclick = () => quiet(send('auto.openFolder', { id: S.auto.sel || '' }));
$('#aRemove').onclick = async () => { if (!S.auto.sel) return; const d = await quiet(api('auto.remove', { id: S.auto.sel })); S.auto.sel = null; S.auto.detail = null; $('#aTitle').textContent = 'Sélectionne un rush'; renderTimeline(); renderSegs(); if (d) { S.auto.rushes = d.rushes; renderAuto(); } };

// ===================================================================== RÉGLAGES
const getPath = (o, k) => k.split('.').reduce((a, p) => (a == null ? a : a[p]), o);
const setPath = (o, k, v) => { const ps = k.split('.'); let a = o; ps.slice(0, -1).forEach(p => (a = a[p] ??= {})); a[ps.at(-1)] = v; };
async function loadSettings() {
  let d; try { d = await api('settings.get'); } catch { return; }
  S.settings = d;
  const s = d.settings;
  $$('#settingsForm [data-k]').forEach(el => {
    const v = getPath(s, el.dataset.k);
    if (el.type === 'checkbox') el.checked = !!v;
    else el.value = v ?? '';
    if (el.dataset.ph && d.defaults[el.dataset.ph]) el.placeholder = d.defaults[el.dataset.ph];
    if (el.type === 'range') el.nextElementSibling.textContent = Math.round(el.value * 100) + ' %';
  });
  showKeys(d.keys); cloudState(); catStats(); catSearch();
  $('#sEncoder').textContent = d.engine.encoderLabel ? `Encodeur détecté : ${d.engine.encoderLabel} (${d.engine.encoder}).` : (d.engine.ffmpeg ? 'Encodeur choisi au premier montage.' : 'Moteur vidéo pas encore installé (proposé au premier montage).');
  $('#sDbInfo').textContent = `La base contient ${S.vehicles.length} véhicules (vehicules.csv à côté du programme).`;
  applyObs(d.obs);
  $$('#sTheme button').forEach(b => b.classList.toggle('on', b.dataset.v === S.theme));
  S.settingsDirty = false; $('#sDirty').textContent = '';
}
$('#settingsForm').addEventListener('input', e => {
  if (e.target.type === 'range') e.target.nextElementSibling.textContent = Math.round(e.target.value * 100) + ' %';
  if (e.target.closest('[data-k]') || e.target.matches('#sGemKey, #sClaudeKey, #sOrKey')) { S.settingsDirty = true; $('#sDirty').textContent = 'Modifications non enregistrées'; }
});
$('#settingsForm').addEventListener('change', e => { if (e.target.matches('[data-k], #sGemKey, #sClaudeKey, #sOrKey')) { S.settingsDirty = true; $('#sDirty').textContent = 'Modifications non enregistrées'; } });
function collectSettings() {
  const o = {};
  $$('#settingsForm [data-k]').forEach(el => {
    let v = el.type === 'checkbox' ? el.checked : el.value;
    if (el.type === 'number' || el.type === 'range') v = +el.value;
    setPath(o, el.dataset.k, v);
  });
  if (S.settings) o.enhance = { ...S.settings.settings.enhance, ...o.enhance };
  o.geminiKey = $('#sGemKey').value; o.claudeKey = $('#sClaudeKey').value; o.openrouterKey = $('#sOrKey').value;
  return o;
}
async function saveSettings(silent) {
  try {
    const d = await api('settings.save', { settings: collectSettings() });
    S.settings = d; S.settingsDirty = false; $('#sDirty').textContent = '';
    showKeys(d.keys);
    $('#rAuto').checked = d.settings.renameAuto;
    $('[data-k="aiProvider"]').value = d.settings.aiProvider;
    applyObs(d.obs);
    if (!silent) toast('Réglages enregistrés.', 'ok');
    return true;
  } catch { return false; }
}
$('#sSave').onclick = () => saveSettings(false);
$('#sCancel').onclick = () => { S.settingsDirty = false; loadSettings(); };
$$('[data-browse]').forEach(b => (b.onclick = async () => {
  const k = b.dataset.browse, input = $(`[data-k="${k}"]`);
  const dir = await api('dialog.folder', { title: 'Choisis un dossier', start: input.value });
  if (dir) { input.value = dir; S.settingsDirty = true; $('#sDirty').textContent = 'Modifications non enregistrées'; }
}));
$$('[data-browse-file]').forEach(b => (b.onclick = async () => {
  const k = b.dataset.browseFile, input = $(`[data-k="${k}"]`);
  const f = await pickFiles('image', false);
  if (f.length) { input.value = f[0]; S.settingsDirty = true; }
}));
// clés : jamais affichées en clair, mais on montre qu'elles sont bien enregistrées (début et fin)
function showKeys(k) {
  $('#sGemKey').value = ''; $('#sClaudeKey').value = ''; $('#sOrKey').value = '';
  $('#sOrKey').placeholder = k.openrouter ? `✔ enregistrée : ${k.openrouterHint} (colle une autre clé pour la changer)` : 'colle ta clé (sk-or-…)';
  $('#sGemKey').placeholder = k.gemini ? `✔ enregistrée : ${k.geminiHint} (colle une autre clé pour la changer)` : 'colle ta clé (AQ.… ou AIza…)';
  $('#sClaudeKey').placeholder = k.claude ? `✔ enregistrée : ${k.claudeHint} (colle une autre clé pour la changer)` : 'colle ta clé (sk-ant-…)';
}
// « Tester l'IA » : teste la clé tapée (même pas enregistrée), affiche chaque étape, enregistre si ça marche
let aiSteps = null;
on('ai.test', d => { if (aiSteps) { aiSteps.push(d.text); renderAiSteps(); } });
function renderAiSteps(final, ok) {
  const out = $('#sAiLog');
  out.hidden = false;
  out.className = 'ailog ' + (final ? (ok ? 'ok' : 'bad') : '');
  out.innerHTML = (aiSteps || []).map(t => `<div>${esc(t)}</div>`).join('') + (final ? `<div class="final">${esc(final)}</div>` : '');
  out.scrollTop = out.scrollHeight;
}
$('#sTestAi').onclick = async () => {
  const btn = $('#sTestAi');
  if (btn.classList.contains('disabled')) return;
  let provider = $('[data-k="aiProvider"]').value;
  const geminiKey = $('#sGemKey').value.trim(), claudeKey = $('#sClaudeKey').value.trim(), openrouterKey = $('#sOrKey').value.trim();
  if ((provider === 'None' || provider === 'Cloud') && (geminiKey || claudeKey || openrouterKey)) { provider = geminiKey ? 'Gemini' : openrouterKey ? 'OpenRouter' : 'Claude'; $('[data-k="aiProvider"]').value = provider; }
  aiSteps = [];
  const out = $('#sAiResult'); const t0 = Date.now();
  btn.classList.add('disabled');
  const timer = setInterval(() => (out.textContent = `Test en cours… ${Math.floor((Date.now() - t0) / 1000)} s`), 250);
  renderAiSteps();
  try {
    const r = await Promise.race([
      send('ai.test', { provider, geminiKey, claudeKey, openrouterKey }),
      new Promise((_, rej) => setTimeout(() => rej(new Error('Pas de réponse du moteur après 70 s.')), 70000)),
    ]);
    out.textContent = '✔ OK';
    renderAiSteps('✔ ' + r.text, true);
    if (S.settings) { S.settings.settings.aiProvider = r.provider; }
    const k = S.settings ? S.settings.keys : {};
    if (r.provider === 'Gemini') { k.gemini = true; k.geminiHint = r.hint; } else if (r.provider === 'OpenRouter') { k.openrouter = true; k.openrouterHint = r.hint; } else { k.claude = true; k.claudeHint = r.hint; }
    showKeys(k);
    cloudLed({ ok: true, active: true, deployed: true, text: `Connecté : ${r.provider === 'OpenRouter' ? 'OpenRouter Free' : r.provider} (${r.model || 'modèle auto'}) — ta clé` });
    toast(`${r.provider} fonctionne, clé enregistrée.`, 'ok');
  } catch (e) {
    out.textContent = '✖ Échec';
    renderAiSteps('✖ ' + e.message, false);
  } finally { clearInterval(timer); btn.classList.remove('disabled'); }
};
// ---- IA intégrée (relais gratuit) : voyant + activation en 1 clic
function cloudLed(st) {
  const led = $('#sCloudLed'), txt = $('#sCloudText'), btn = $('#sCloudAi');
  led.className = 'ai-led ' + (st.ok ? (st.active ? 'on' : 'ready') : st.deployed ? 'bad' : 'off');
  txt.textContent = st.ok && !st.active ? st.text + ' — clique « Activer » pour l\'utiliser' : st.text;
  btn.innerHTML = st.active && st.ok ? '✔ IA intégrée activée' : '✨ Activer l\'IA intégrée <small>(Gratuit — 1 clic)</small>';
  btn.classList.toggle('on', !!(st.active && st.ok));
  $('#sCloudMsg').hidden = !st.message; $('#sCloudMsg').textContent = st.message || '';
}
async function cloudState() { try { cloudLed(await send('ai.cloud.status')); } catch {} }
// « Tester l'IA » : l'IA intégrée si elle est choisie, sinon ta clé perso (mode avancé)
$('#sTestTop').onclick = () => {
  const prov = $('[data-k="aiProvider"]').value;
  if (prov === 'Cloud' || prov === 'None') $('#sCloudAi').click();
  else { $('#sAiAdvanced').open = true; $('#sTestAi').click(); }
};
$('#sCloudAi').onclick = async () => {
  const btn = $('#sCloudAi'); if (btn.classList.contains('disabled')) return;
  btn.classList.add('disabled'); $('#sCloudText').textContent = 'Connexion à l\'IA intégrée…'; $('#sCloudLed').className = 'ai-led busy';
  try {
    const r = await send('ai.cloud.enable');
    if (S.settings) S.settings.settings.aiProvider = 'Cloud';
    $('[data-k="aiProvider"]').value = 'Cloud';
    cloudLed({ ok: true, active: true, deployed: true, text: r.text });
    toast('✨ IA intégrée activée', 'ok');
  } catch (e) { cloudLed({ ok: false, deployed: true, active: false, text: e.message }); }
  finally { btn.classList.remove('disabled'); }
};
// ===================================================================== base Leonida (Réglages)
const CAT = { filter: '', names: {} };
async function catStats() {
  try {
    const st = await send('catalog.stats');
    CAT.names = st.names;
    $('#catInfo').textContent = `— ${st.total} éléments · version ${st.version}${st.user ? ` · ${st.user} ajouté(s) par toi ou l'IA` : ''}`;
    $('#catChips').innerHTML = `<button data-c="" class="${CAT.filter ? '' : 'on'}">Tout<b>${st.total}</b></button>` +
      Object.entries(st.counts).map(([c, n]) => `<button data-c="${c}" class="${CAT.filter === c ? 'on' : ''}">${esc(st.names[c] || c)}<b>${n}</b></button>`).join('');
    $$('#catChips button').forEach(b => (b.onclick = () => { CAT.filter = b.dataset.c; catStats(); catSearch(); }));
  } catch {}
}
const catSearch = debounce(async () => {
  try {
    const list = await send('catalog.search', { q: $('#catSearch').value, cat: CAT.filter });
    $('#catList').innerHTML = list.length ? list.map(e => `<div class="cat-row">
        <span class="cat-tag" title="${esc(CAT.names[e.categorie] || e.categorie)}">${esc(e.tagFichier)}</span>
        <div><b>${esc(e.nomFr)}</b>${e.nomEn !== e.nomFr ? ` <span class="sub">(${esc(e.nomEn)})</span>` : ''}<div class="sub">${esc([e.region, e.sousZone, e.indiceFr].filter(Boolean).join(' · '))}</div></div>
        <span class="row"><span class="rar ${e.rarete === 'à vérifier' ? 'chk' : ''}">${esc(e.rarete || '')}</span>${e.user ? `<button data-id="${esc(e.id)}" title="Supprimer">✕</button>` : ''}</span></div>`).join('')
      : '<div class="cat-empty">Rien trouvé.</div>';
    $$('#catList button[data-id]').forEach(b => (b.onclick = async () => { await quiet(send('catalog.remove', { id: b.dataset.id })); catStats(); catSearch(); }));
  } catch {}
}, 140);
$('#catSearch').addEventListener('input', catSearch);
$('#catAdd').onclick = () => {
  const cats = Object.entries(CAT.names);
  const m = openModal(`<div class="mhead"><h2 class="gta-title">Ajouter à la base Leonida</h2></div>
    <div class="form">
      <label>Catégorie</label><select class="glass-select" id="caCat">${cats.map(([c, n]) => `<option value="${c}" ${c === (CAT.filter || 'easter_eggs') ? 'selected' : ''}>${esc(n)}</option>`).join('')}</select>
      <label>Nom (français)</label><input type="text" id="caFr" placeholder="ex. Requin à deux têtes">
      <label>Nom (anglais, comme dans le jeu)</label><input type="text" id="caEn" placeholder="ex. Two-Headed Shark">
      <label>Région</label><select class="glass-select" id="caReg"><option value="">—</option>${['Vice City', 'Leonida Keys', 'Grassrivers', 'Port Gellhorn', 'Ambrosia', 'Mount Kalaga National Park'].map(r => `<option>${r}</option>`).join('')}</select>
      <label>Lieu précis</label><input type="text" id="caZone" placeholder="ex. sous le pont de Key Lento">
      <label>Rareté</label><select class="glass-select" id="caRar"><option>commun</option><option>rare</option><option>unique</option><option>secret</option></select>
      <label>Mots-clés visuels</label><input type="text" id="caMots" placeholder="séparés par des virgules">
      <label>Indice</label><input type="text" id="caInd" placeholder="ce qu'on voit / comment le trouver">
    </div>
    <div class="mfoot"><button class="pill glass-pill" data-close>Annuler</button><button class="pill primary" id="caOk">Ajouter</button></div>`);
  $('#caOk', m).onclick = async () => {
    try {
      const e = await api('catalog.add', { categorie: $('#caCat', m).value, nomFr: $('#caFr', m).value, nomEn: $('#caEn', m).value, region: $('#caReg', m).value, sousZone: $('#caZone', m).value, rarete: $('#caRar', m).value, mots: $('#caMots', m).value, indiceFr: $('#caInd', m).value });
      closeModal(); toast(`Ajouté : ${e.nomFr} (${e.tagFichier})`, 'ok'); catStats(); catSearch();
    } catch {}
  };
};
$('#catUpdate').onclick = async () => {
  try { const r = await api('catalog.update'); toast(r.updated ? `Base mise à jour : version ${r.version} (${r.count} éléments).` : `Base déjà à jour (version ${r.version}).`, 'ok'); catStats(); catSearch(); } catch {}
};
$('#catExport').onclick = async () => { try { const r = await api('catalog.export', { cat: CAT.filter }); toast('Exportée : ' + r.file, 'ok'); } catch {} };
$('#catImport').onclick = async () => {
  const f = await pickFiles('csv', false); if (!f.length) return;
  try { const r = await api('catalog.import', { path: f[0] }); toast(`${r.added} élément(s) importé(s).`, 'ok'); catStats(); catSearch(); } catch {}
};
$('#sDbOpen').onclick = () => quiet(send('db.open'));
$('#sDbReload').onclick = async () => { const r = await quiet(api('db.reload')); if (r) toast(`Base rechargée : ${r.count} véhicules.`, 'ok'); };
$('#sUpdate').onclick = () => checkUpdate(true);
$('#sMusic').onclick = () => openMusic();
on('vehicles', list => { S.vehicles = list; });

// ---- musique libre de droits
function openMusic() {
  const m = openModal($('#tplMusic').content.cloneNode(true));
  let page = 1, q = 'synthwave';
  const audio = $('#mAudio', m);
  $('#mMoods', m).innerHTML = S.moods.map(x => `<button class="pill glass-pill xs" data-q="${esc(x)}">${esc(x)}</button>`).join('');
  const search = async (reset) => {
    if (reset) { page = 1; $('#mList', m).innerHTML = ''; }
    $('#mList', m).insertAdjacentHTML('beforeend', '<div class="muted small" data-loading>Recherche…</div>');
    let list = [];
    try { list = await api('music.search', { q, page }); } catch { }
    $$('[data-loading]', m).forEach(x => x.remove());
    if (!list.length && reset) $('#mList', m).innerHTML = '<div class="muted">Aucun résultat.</div>';
    $('#mList', m).insertAdjacentHTML('beforeend', list.map(t => `<div class="track-row">
      <button class="pill glass-pill xs" data-play="${esc(t.url)}">▶</button>
      <div class="t"><b>${esc(t.title)}</b><span class="muted small">${esc(t.creator)} · ${esc(t.license)} · ${stampShort(t.seconds)}</span></div>
      <button class="pill primary xs" data-add='${esc(JSON.stringify(t.raw))}'>＋ Ajouter</button></div>`).join(''));
  };
  $('#mGo', m).onclick = () => { q = $('#mQ', m).value || 'synthwave'; search(true); };
  $('#mQ', m).onkeydown = e => { if (e.key === 'Enter') $('#mGo', m).click(); };
  $('#mMoods', m).onclick = e => { const b = e.target.closest('[data-q]'); if (b) { q = b.dataset.q; $('#mQ', m).value = q; search(true); } };
  $('#mMore', m).onclick = () => { page++; search(false); };
  $('#mList', m).onclick = async e => {
    const p = e.target.closest('[data-play]');
    if (p) { if (audio.src === p.dataset.play && !audio.paused) { audio.pause(); p.textContent = '▶'; } else { $$('[data-play]', m).forEach(x => (x.textContent = '▶')); audio.src = p.dataset.play; audio.play().catch(() => toast('Écoute impossible pour ce morceau.', 'warn')); p.textContent = '⏸'; } return; }
    const a = e.target.closest('[data-add]');
    if (a) { a.classList.add('disabled'); a.textContent = '…'; try { const r = await api('music.add', { track: JSON.parse(a.dataset.add) }); a.textContent = '✔ Ajoutée'; toast(`Ajoutée dans ${r.dir}`, 'ok'); } catch { a.textContent = '＋ Ajouter'; a.classList.remove('disabled'); } }
  };
  search(true);
}

// ===================================================================== sources : OBS et clé USB PS5
function applyObs(o) {
  const active = !!(o && o.active);
  $('#obsChip').classList.toggle('on', active);
  $('#obsChip .txt').textContent = active ? 'OBS actif' : 'OBS';
  $('#obsChip').title = active ? 'Surveillance OBS active : ' + (o.folders || []).join(' · ') : 'Surveillance OBS désactivée (Réglages → Sources & Automatisation)';
  $('#obsInline').hidden = !active;
  $('#obsInline').classList.toggle('on', active);
}
on('obs', applyObs);
$('#obsChip').onclick = () => setTab('settings');
on('obs.file', d => { if (d.state === 'waiting') toast(`⏺ OBS : ${d.file} — en attente de la fin de l'enregistrement…`, 'mini'); });
let usbRoot = null;
on('usb', d => {
  usbRoot = d.root;
  $('#usbDetail').textContent = `(${d.newCount} nouveau(x) fichier(s) sur ${d.root})`;
  $('#usbBanner').hidden = false;
});
$('#usbImport').onclick = async () => { $('#usbBanner').hidden = true; setTab('rename'); if (usbRoot) quiet(api('usb.import', { root: usbRoot, onlyNew: true })); };
$('#usbLater').onclick = () => ($('#usbBanner').hidden = true);

// ===================================================================== mises à jour
async function checkUpdate(manual) {
  let u; try { u = await api('update.check'); } catch { return; }
  showUpdate(u, manual);
}
function showUpdate(u, manual) {
  const btn = $('#versionBtn');
  if (!u || !u.available) { btn.textContent = `v${S.version} · à jour`; btn.className = 'pill glass-pill sm ghost'; if (manual) toast(`Tu as déjà la dernière version (${S.version}). 👍`, 'ok'); return; }
  btn.textContent = `⬆ v${u.latest} disponible`; btn.className = 'pill sm update';
  if (!manual && u.snoozed) return;
  const m = openModal(`<div class="mhead"><h2 class="gta-title">Mise à jour ${esc(u.latest)}</h2><button class="pill glass-pill xs" data-close>✕</button></div>
    <p class="muted">Tu as la version ${esc(u.current)}.</p><pre class="ocr" style="white-space:pre-wrap;max-height:40vh;overflow:auto">${esc(u.notes)}</pre>
    <div class="mfoot"><button class="pill glass-pill" data-later>Plus tard</button><button class="pill glass-pill" data-page>Voir la page</button><button class="pill primary" data-install>⬆ Installer maintenant</button></div>`, 'small');
  $('[data-later]', m).onclick = () => { quiet(send('update.snooze')); closeModal(); };
  $('[data-page]', m).onclick = () => quiet(send('update.page'));
  $('[data-install]', m).onclick = () => { closeModal(); installUpdate(u.latest); };
}
on('update', u => showUpdate(u, false));
// mise à jour entièrement dans l'appli : téléchargement, installation invisible, redémarrage automatique
function installUpdate(version) {
  const ov = $('#updating');
  ov.hidden = false;
  $('#updTitle').textContent = `Mise à jour ${version || ''}`;
  $('#updText').textContent = 'Téléchargement…';
  $('#updating .bar i').style.width = '0%';
  api('update.install').then(r => { if (!r || !r.started) ov.hidden = true; }).catch(() => (ov.hidden = true));
}
on('update.progress', d => {
  const ov = $('#updating'); ov.hidden = false;
  if (d.stage === 'install') {
    $('#updText').textContent = 'Installation… Leonida Studio redémarre tout seul dans quelques secondes.';
    $('#updating .bar').classList.add('indeterminate');
  } else {
    $('#updText').textContent = `Téléchargement de la version ${d.version}… ${Math.round(d.p * 100)} %`;
    $('#updating .bar i').style.width = (d.p * 100).toFixed(1) + '%';
  }
});
$('#versionBtn').onclick = () => checkUpdate(true);

// ===================================================================== glisser-déposer (vrais chemins via WebView2)
let dragDepth = 0;
document.addEventListener('dragenter', e => { e.preventDefault(); dragDepth++; document.body.classList.add('dragging'); });
document.addEventListener('dragleave', e => { e.preventDefault(); if (--dragDepth <= 0) { dragDepth = 0; document.body.classList.remove('dragging'); } });
document.addEventListener('dragover', e => { e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; });
document.addEventListener('drop', e => {
  e.preventDefault(); dragDepth = 0; document.body.classList.remove('dragging');
  const files = Array.from(e.dataTransfer.files || []);
  if (!files.length) return;
  const target = S.tab === 'video' ? 'video' : S.tab === 'auto' ? 'auto' : S.tab === 'mini' ? 'mini' : 'rename';
  if (S.tab === 'settings') setTab('rename');
  if (target === 'mini') { api('drop', { target }, files).then(p => LS.mini && LS.mini.open(p && p[0])).catch(() => {}); return; }
  quiet(api('drop', { target }, files));
});

// ===================================================================== intro vidéo au lancement
const intro = (() => {
  const overlay = $('#intro'), video = $('#introVideo'), muteBtn = $('#introMute'), skipBtn = $('#introSkip');
  let closed = false;
  const KEY = 'leonida_intro_muted';
  const saved = () => { try { return localStorage.getItem(KEY) === 'true'; } catch { return false; } };
  const sync = () => (muteBtn.textContent = video.muted ? '🔇 Muet' : '🔊 Son activé');
  function close() {
    if (closed) return;
    closed = true;
    try { video.pause(); } catch {}
    overlay.classList.add('hide');
    document.body.classList.remove('intro-on');
    setTimeout(() => { overlay.remove(); placeInk($('.tab.on') || $('.tab'), false); }, 900);
  }
  document.body.classList.add('intro-on');
  video.muted = saved();
  sync();
  // son bloqué par le navigateur : on relance en muet
  video.play().catch(() => { video.muted = true; sync(); video.play().catch(close); });
  muteBtn.addEventListener('click', e => {
    e.stopPropagation();
    video.muted = !video.muted;
    try { localStorage.setItem(KEY, String(video.muted)); } catch {}
    sync();
  });
  skipBtn.addEventListener('click', e => { e.stopPropagation(); close(); });
  video.addEventListener('ended', close);
  video.addEventListener('error', close);
  $$('source', video).forEach(s => s.addEventListener('error', () => { if (video.networkState === 3) close(); }));
  setTimeout(close, 8500);
  document.addEventListener('keydown', e => { if (!closed && (e.key === 'Escape' || e.key === ' ' || e.key === 'Enter')) { e.preventDefault(); close(); } });
  return { close };
})();

// ===================================================================== fond vivant : parallaxe, bokeh, particules
(() => {
  const root = document.documentElement;
  let tx = 0, ty = 0, raf = 0;
  const layer = $('#modalLayer');
  window.addEventListener('mousemove', e => {
    if (!layer.hidden) return;
    tx = (e.clientX / window.innerWidth - 0.5) * -1;
    ty = (e.clientY / window.innerHeight - 0.5) * -0.7;
    if (!raf) raf = requestAnimationFrame(() => { raf = 0; root.style.setProperty('--mx', tx.toFixed(3)); root.style.setProperty('--my', ty.toFixed(3)); });
  }, { passive: true });
  // grosses taches de lumière floues (animations CSS, compositeur)
  const bokeh = $('#bokeh');
  for (let i = 0; i < 16; i++) {
    const b = document.createElement('i');
    const size = 10 + Math.random() * 46;
    b.style.cssText = `left:${Math.random() * 100}%;width:${size}px;height:${size}px;animation-duration:${18 + Math.random() * 22}s;animation-delay:${-Math.random() * 30}s;--o:${(0.18 + Math.random() * 0.35).toFixed(2)};--dx:${(Math.random() * 160 - 80).toFixed(0)}px;filter:blur(${(size / 14).toFixed(1)}px)`;
    bokeh.appendChild(b);
  }
  // fines particules atmosphériques (canvas, 60 i/s, en pause quand la fenêtre est cachée)
  const canvas = $('#bg-particles-canvas'), ctx = canvas.getContext('2d');
  let w = 0, h = 0, dpr = 1;
  const resize = () => { dpr = Math.min(2, window.devicePixelRatio || 1); w = window.innerWidth; h = window.innerHeight; canvas.width = w * dpr; canvas.height = h * dpr; ctx.setTransform(dpr, 0, 0, dpr, 0, 0); };
  resize(); window.addEventListener('resize', debounce(resize, 120));
  const dots = Array.from({ length: 34 }, () => ({ x: Math.random() * w, y: Math.random() * h, r: 0.8 + Math.random() * 1.8, vx: (Math.random() - 0.5) * 0.28, vy: -0.12 - Math.random() * 0.32, a: 0.2 + Math.random() * 0.45, p: Math.random() * 6.28 }));
  let last = performance.now();
  function frame(now) {
    const k = Math.min(3, (now - last) / 16.7); last = now;
    ctx.clearRect(0, 0, w, h);
    const ocean = document.documentElement.dataset.theme === 'ocean';
    for (const d of dots) {
      d.x += d.vx * k; d.y += d.vy * k; d.p += 0.02 * k;
      if (d.y < -10) { d.y = h + 10; d.x = Math.random() * w; }
      if (d.x < -10) d.x = w + 10; else if (d.x > w + 10) d.x = -10;
      const a = d.a * (0.65 + 0.35 * Math.sin(d.p));
      ctx.beginPath(); ctx.arc(d.x, d.y, d.r, 0, 6.2832);
      ctx.fillStyle = ocean ? `rgba(255,255,250,${a})` : `rgba(255,220,245,${a})`;
      ctx.fill();
    }
    if (!document.hidden) requestAnimationFrame(frame);
  }
  requestAnimationFrame(frame);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) { last = performance.now(); requestAnimationFrame(frame); } });
})();

// ===================================================================== ondes liquides au clic
document.addEventListener('pointerdown', e => {
  const el = e.target.closest('.pill, .tab, .card, .seg, .seg-toggle button, .winbtns button');
  if (!el || el.classList.contains('disabled')) return;
  const r = el.getBoundingClientRect();
  const size = Math.max(r.width, r.height) * 2.2;
  const rp = document.createElement('span');
  rp.className = 'ripple';
  rp.style.width = rp.style.height = size + 'px';
  rp.style.left = (e.clientX - r.left) + 'px';
  rp.style.top = (e.clientY - r.top) + 'px';
  if (getComputedStyle(el).position === 'static') el.style.position = 'relative';
  el.appendChild(rp);
  setTimeout(() => rp.remove(), 720);
}, { passive: true });
// éclat des bordures décalé d'une carte à l'autre (moins mécanique)
$$('.card').forEach((c, i) => c.style.setProperty('--i', i));

// ===================================================================== démarrage
async function init() {
  let d;
  try { d = await send('app.init'); } catch (e) { errors.length = errors.length; return; }
  S.vehicles = d.vehicles; S.regions = d.regions; S.voices = d.voices; S.moods = d.moods; S.version = d.version;
  applyTheme(d.theme);
  document.body.classList.toggle('maximized', !!d.maximized);
  $('#versionBtn').textContent = `v${d.version}`;
  fillRegions($('#vRegion'), d.regions.map(r => ({ name: r })), false);
  fillRegions($('#vClipRegion'), d.regions, true);
  $('#sVoiceFr').innerHTML = d.voices.filter(v => v.lang === 'fr').map(v => `<option value="${esc(v.id)}">${esc(v.label)}</option>`).join('');
  $('#sVoiceEn').innerHTML = d.voices.filter(v => v.lang === 'en').map(v => `<option value="${esc(v.id)}">${esc(v.label)}</option>`).join('');
  setTab('rename', false);
  const [r, v, a, s] = await Promise.all([send('rename.list'), send('video.list'), send('auto.list'), send('settings.get')].map(p => p.catch(() => null)));
  if (r) handlers['rename.list'](r);
  if (v) handlers['video.list'](v);
  if (a) handlers['auto.list'](a);
  if (s) { S.settings = s; $('#rAuto').checked = s.settings.renameAuto; applyObs(s.obs); }
  quiet(send('obs.status').then(applyObs));
  setTimeout(() => { if (s && !s.keys.gemini) askGeminiKey(); }, 9000);
}

// Pop-up : clé Google AI Studio perso = secours gratuit de l'IA intégrée (OpenRouter)
function askGeminiKey(force = false) {
  let later = false; try { later = localStorage.getItem('gemAskLater') === '1'; } catch { }
  if (S.noAsk || (!force && later) || !$('#modalLayer').hidden) return;
  const m = openModal(`
    <h3 class="gta-title">IA de secours gratuite</h3>
    <p>L'IA intégrée est gratuite mais partagée entre tous les utilisateurs. Ajoute ta clé <b>Google AI Studio</b> (gratuite, 1 minute) : si l'IA intégrée est saturée, l'appli utilise ta clé Gemini à la place.</p>
    <ol class="small"><li>Ouvre <a href="https://aistudio.google.com/apikey" target="_blank">aistudio.google.com/apikey</a> et connecte-toi avec Google.</li><li>Clique « Create API key », puis copie la clé (elle commence par <code>AQ.</code> ou <code>AIza</code>).</li><li>Colle-la ici :</li></ol>
    <input id="gaKey" placeholder="AQ.… ou AIza…" autocomplete="off" spellcheck="false">
    <div class="muted small" id="gaMsg"></div>
    <div class="row"><button class="pill primary" id="gaSave">Enregistrer et tester</button><button class="pill glass-pill" id="gaLater">Plus tard</button></div>`, 'gem-ask');
  $('#gaLater', m).onclick = () => { try { localStorage.setItem('gemAskLater', '1'); } catch { } closeModal(); };
  $('#gaSave', m).onclick = async () => {
    const key = $('#gaKey', m).value.trim(); if (!key) return;
    $('#gaSave', m).disabled = true; $('#gaMsg', m).textContent = 'Test de la clé…';
    try {
      await send('ai.test', { provider: 'Gemini', geminiKey: key, backup: true });
      if (S.settings) S.settings.keys.gemini = true;
      $('#gaMsg', m).textContent = '✔ Clé enregistrée : Gemini prendra le relais si besoin.';
      setTimeout(() => closeModal(), 1500);
    } catch (e) { $('#gaMsg', m).textContent = '✖ ' + (e.message || e); $('#gaSave', m).disabled = false; }
  };
}
document.fonts.ready.then(() => placeInk($('.tab.on') || $('.tab'), false));
init();

// ===================================================================== crochets pour l'autotest
LS.test = {
  skipIntro: () => { S.noAsk = true; intro.close(); },
  theme: t => applyTheme(t),
  tab: t => { intro.close(); setTab(t, false); },
  framing: async () => { const c = S.video.clips.find(x => x.hasSegments); if (c) { await selectVideo(c.id); openFraming('map'); } },
  music: () => openMusic(),
  closeModal: () => closeModal(),
  usbBanner: () => handlers.usb({ root: 'E:\\', create: 'E:\\PS5\\CREATE', count: 42, newCount: 7 }),
  errors: () => errors.slice(),
  state: () => S,
};

// ===================================================================== dock de progression liquide (simulation 2D, 60 i/s)
class LiquidTank {
  constructor(canvas, opts = {}) {
    this.canvas = canvas;
    this.ctx = canvas.getContext('2d');
    this.N = opts.points || 64;
    this.heights = new Float32Array(this.N);
    this.velocities = new Float32Array(this.N);
    this.progress = 0;
    this.targetProgress = 0;
    this.completed = false;
    this.bubbles = Array.from({ length: opts.bubbles || 16 }, () => this.spawnBubble(true));
    this.phase = Math.random() * Math.PI * 2;
    this.bindMouse();
  }
  spawnBubble(randomX = false) {
    return { x: randomX ? Math.random() : Math.random() * Math.max(0.05, this.progress), y: 1 + Math.random() * 0.3, r: 1.2 + Math.random() * 2.4, vy: 0.008 + Math.random() * 0.014, wobble: Math.random() * Math.PI * 2 };
  }
  bindMouse() {
    const parent = this.canvas.parentElement;
    if (!parent) return;
    parent.addEventListener('mousemove', e => {
      const rect = parent.getBoundingClientRect();
      this.splash((e.clientX - rect.left) / Math.max(1, rect.width), 3.2);
    }, { passive: true });
  }
  splash(normX, force = 4.5) {
    const idx = Math.max(1, Math.min(this.N - 2, Math.floor(normX * this.N)));
    this.velocities[idx] += force;
    if (idx > 1) this.velocities[idx - 1] += force * 0.55;
    if (idx < this.N - 2) this.velocities[idx + 1] += force * 0.55;
  }
  setProgress(pct, isDone = false) {
    const clamped = Math.max(0, Math.min(1, pct / 100));
    const delta = clamped - this.targetProgress;
    if (Math.abs(delta) > 0.005) this.splash(clamped, Math.min(7, delta * 38));
    this.targetProgress = clamped;
    this.completed = isDone || clamped >= 0.999;
  }
  step() {
    this.phase += 0.055;
    this.progress += (this.targetProgress - this.progress) * 0.12;
    const k = 0.032, damp = 0.935, spread = 0.22;
    for (let i = 0; i < this.N; i++) {
      const ambient = Math.sin(this.phase + i * 0.26) * 0.22 + Math.cos(this.phase * 0.7 - i * 0.18) * 0.14;
      this.velocities[i] = (this.velocities[i] - k * (this.heights[i] - ambient)) * damp;
      this.heights[i] += this.velocities[i];
    }
    for (let pass = 0; pass < 2; pass++)
      for (let i = 0; i < this.N; i++) {
        if (i > 0) this.velocities[i - 1] += spread * (this.heights[i] - this.heights[i - 1]);
        if (i < this.N - 1) this.velocities[i + 1] += spread * (this.heights[i] - this.heights[i + 1]);
      }
  }
  draw() {
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    const rect = this.canvas.getBoundingClientRect();
    if (!rect.width || !rect.height) return;
    const cw = Math.round(rect.width * dpr), ch = Math.round(rect.height * dpr);
    if (this.canvas.width !== cw || this.canvas.height !== ch) { this.canvas.width = cw; this.canvas.height = ch; }
    const ctx = this.ctx, w = cw, h = ch;
    ctx.clearRect(0, 0, w, h);
    if (this.progress <= 0.002) return;
    const fillX = w * this.progress;
    const grad = ctx.createLinearGradient(0, 0, Math.max(fillX, w * 0.35), 0);
    if (this.completed) { grad.addColorStop(0, 'rgba(16, 185, 129, 0.88)'); grad.addColorStop(0.5, 'rgba(52, 211, 153, 0.92)'); grad.addColorStop(1, 'rgba(110, 231, 183, 0.96)'); }
    else { grad.addColorStop(0, 'rgba(34, 211, 238, 0.88)'); grad.addColorStop(0.52, 'rgba(244, 63, 142, 0.92)'); grad.addColorStop(1, 'rgba(251, 146, 60, 0.95)'); }
    ctx.save();
    ctx.beginPath(); ctx.moveTo(0, 0);
    const stepY = h / (this.N - 1);
    for (let i = 0; i < this.N; i++) ctx.lineTo(Math.min(w, Math.max(0, fillX + this.heights[i] * dpr * 1.4)), i * stepY);
    ctx.lineTo(0, h); ctx.closePath();
    ctx.fillStyle = grad; ctx.fill();
    ctx.strokeStyle = 'rgba(255, 255, 255, 0.85)'; ctx.lineWidth = 2 * dpr; ctx.stroke();   // ménisque brillant
    ctx.clip();
    for (const b of this.bubbles) {   // bulles qui dérivent vers le front
      b.x += b.vy * 0.55; b.wobble += 0.08;
      if (b.x > this.progress) Object.assign(b, this.spawnBubble(false));
      ctx.beginPath(); ctx.arc(b.x * w, (0.2 + 0.6 * ((Math.sin(b.wobble) + 1) * 0.5)) * h, b.r * dpr, 0, Math.PI * 2);
      ctx.fillStyle = 'rgba(255, 255, 255, 0.42)'; ctx.fill();
    }
    ctx.restore();
  }
}

window.LeonidaProgress = (() => {
  const dock = document.getElementById('liquid-progress-dock');
  const badge = document.getElementById('liquid-dock-badge'), title = document.getElementById('liquid-dock-title'), sub = document.getElementById('liquid-dock-sub');
  const pctEl = document.getElementById('liquid-dock-pct'), gpuRow = document.getElementById('liquid-gpu-capsules');
  const btnVideo = document.getElementById('liquid-open-video-btn'), btnFolder = document.getElementById('liquid-open-folder-btn');
  const btnCancel = document.getElementById('liquid-cancel-btn'), btnClose = document.getElementById('liquid-close-btn');
  const mainCanvas = document.getElementById('liquid-main-canvas');
  if (!dock || !mainCanvas) return { update() {}, hide() {} };
  const mainTank = new LiquidTank(mainCanvas, { points: 64, bubbles: 20 });
  const capTanks = [0, 1, 2, 3].map(i => { const c = document.getElementById(`liquid-cap-${i}`); return c ? new LiquidTank(c, { points: 32, bubbles: 6 }) : null; });
  function loop() {
    if (!dock.classList.contains('is-hidden') && !document.hidden) {
      mainTank.step(); mainTank.draw();
      if (!gpuRow.classList.contains('is-hidden')) capTanks.forEach(t => { if (t) { t.step(); t.draw(); } });
    }
    requestAnimationFrame(loop);
  }
  requestAnimationFrame(loop);
  return {
    /** steps : avancement 0..100 de chaque capsule (voix off, netteté & couleurs, rendu GPU, mixage audio). */
    update({ mode = 'ANALYSE IA', heading = '', detail = '', percent = 0, stepIndex = -1, stepPercent = 0, steps = null, done = false, cancel = true }) {
      dock.classList.remove('is-hidden');
      dock.classList.toggle('done', !!done);
      dock.classList.toggle('gpu', !!steps || stepIndex >= 0);
      if (badge) badge.textContent = mode;
      if (title && heading) title.textContent = heading;
      if (sub) { sub.textContent = detail; sub.title = detail; }
      if (pctEl) pctEl.textContent = `${Math.round(percent)}%`;
      mainTank.setProgress(percent, done);
      const showCapsules = !!steps || stepIndex >= 0;
      gpuRow.classList.toggle('is-hidden', !showCapsules);
      if (steps) capTanks.forEach((t, i) => t && t.setProgress(done ? 100 : steps[i] || 0, done || steps[i] >= 100));
      else if (showCapsules)
        capTanks.forEach((t, idx) => {
          if (!t) return;
          if (idx < stepIndex || done) t.setProgress(100, true);
          else if (idx === stepIndex) t.setProgress(stepPercent, false);
          else t.setProgress(0, false);
        });
      btnVideo.classList.toggle('is-hidden', !done);
      btnFolder.classList.toggle('is-hidden', !done);
      btnClose.classList.toggle('is-hidden', !done);
      btnCancel.classList.toggle('is-hidden', !!done || !cancel);
    },
    hide() { dock.classList.add('is-hidden'); },
  };
})();

// ---- branchement : la progression envoyée par le moteur C# alimente le dock
const DOCK = { rename: ['ANALYSE IA', 'Renommage des clips'], video: ['ANALYSE', 'Montage véhicules'], auto: ['ANALYSE IA', 'Montage auto'], mini: ['DÉTOURAGE', 'MiniaMaker'] };
const dockS = { scope: null, steps: null, done: null, hideT: 0, pct: 0, label: '' };
function dockRefresh() {
  const sc = dockS.scope; if (!sc) return;
  const [mode, head] = DOCK[sc];
  const done = !!dockS.done;
  LeonidaProgress.update({
    mode: done ? 'TERMINÉ' : dockS.steps ? 'MONTAGE GPU' : mode,
    heading: done ? 'Vidéo prête !' : dockS.steps ? 'Rendu de la vidéo' : head,
    detail: done ? dockS.done.file.split(/[\\/]/).pop() : dockS.label,
    percent: done ? 100 : dockS.pct * 100, steps: dockS.steps, done, cancel: sc !== 'mini',
  });
}
function dockHide(ms) { clearTimeout(dockS.hideT); dockS.hideT = setTimeout(() => { LeonidaProgress.hide(); dockS.scope = null; dockS.steps = null; dockS.done = null; }, ms); }
on('progress', d => {
  if (!DOCK[d.scope]) return;
  if (!d.label && d.p === 0) { if (!dockS.done && dockS.scope === d.scope && !S.busy[d.scope]) dockHide(1200); return; }
  clearTimeout(dockS.hideT);
  if (dockS.scope !== d.scope) { dockS.steps = null; dockS.done = null; }
  dockS.scope = d.scope; dockS.pct = d.p; dockS.label = d.label || '';
  dockRefresh();
});
on('busy', d => {
  if (!DOCK[d.scope]) return;
  if (d.on) { clearTimeout(dockS.hideT); dockS.scope = d.scope; dockS.steps = null; dockS.done = null; dockS.pct = 0; dockS.label = 'Démarrage…'; dockRefresh(); }
  else if (dockS.scope === d.scope && !dockS.done) dockHide(1200);
});
on('dock.step', d => {
  if (!dockS.scope) return;
  dockS.steps = dockS.steps || [0, 0, 0, 0];
  dockS.steps[d.step] = Math.round(d.p * 100);
  if (d.step >= 1) dockS.steps[0] = 100;                         // la voix off est écrite avant le rendu
  if (d.step === 3) dockS.steps[1] = dockS.steps[2] = 100;      // le mixage vient après le rendu
  dockRefresh();
});
on('dock.done', d => { dockS.scope = d.scope; dockS.done = d; dockRefresh(); dockHide(30000); });
$('#liquid-cancel-btn').onclick = () => { if (dockS.scope && dockS.scope !== 'mini') quiet(send(dockS.scope + '.stop')); };
$('#liquid-open-video-btn').onclick = () => dockS.done && quiet(api('app.open', { path: dockS.done.file }));
$('#liquid-open-folder-btn').onclick = () => dockS.done && quiet(api('app.open', { path: dockS.done.dir }));
$('#liquid-close-btn').onclick = () => dockHide(0);

LS.api = api;
// boîte à outils partagée avec mini.js (Mini-Maker)
LS.k = { $, $$, esc, api, send, on, quiet, debounce, toast, openModal, closeModal, ask, showProgress, hideProgress, setTab, S, pickFiles, errors, log: uiLog };
})();
