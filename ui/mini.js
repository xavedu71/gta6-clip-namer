/* Leonida Studio — Mini-Maker : détourage + miniatures YouTube / Shorts style GTA 6 (rendu canvas, export par le moteur C#). */
'use strict';
(() => {
const LS = window.LS, K = LS.k;
const { $, $$, esc, api, quiet, debounce, toast, openModal, closeModal } = K;

// ===================================================================== état
const EL = ['sub', 'l1', 'l2', 'badge', 'mark'];
const EL_NAME = { sub: 'Sujet', l1: 'Ligne 1', l2: 'Ligne 2', badge: 'Badge', mark: 'Élément d\'attention' };
const freshPos = () => Object.fromEntries(EL.map(e => [e, { dx: 0, dy: 0, k: 1, rot: 0 }]));
const M = {
  path: '', src: null, cut: null, cutAt: { x: 0, y: 0 }, cutPath: '', person: false, mode: 'auto',
  format: 'youtube', tpl: 'neon',
  l1: 'INTROUVABLE', l2: 'DANS GTA 6', badge: 'GTA 6',
  font: 'Anton', textScale: 1, c1: '', c2: '', markColor: '', textBehind: false,
  subScale: 1, stroke: 10, glow: 40, flip: false,
  bg: 'clean', bgBlur: 6, bgBright: 90, bgImg: null, clean: null,
  pos: { youtube: freshPos(), short: freshPos() },
  sel: null, vehicles: [], hit: {}, pricedown: false, busy: false, upscale: 1,
  mark: 'none', rim: true, bokeh: false, contrast: 1.1, title: '', safe: false,
};
const SIZES = { youtube: [1920, 1080], short: [1080, 1920] };
const store = (() => { try { return window.localStorage; } catch { return null; } })();
try { const saved = JSON.parse(store?.getItem('leonida_mini') || '{}'); delete saved.bg; delete saved.pos; Object.assign(M, saved); } catch {}
const persist = debounce(() => { try { store?.setItem('leonida_mini', JSON.stringify({ format: M.format, tpl: M.tpl, font: M.font, bgBlur: M.bgBlur, bgBright: M.bgBright, textScale: M.textScale, mode: M.mode })); } catch {} }, 400);

// ===================================================================== styles « univers GTA 6 »
const TPL = {
  neon: {
    name: 'Néon Vice City', glow: '#ff2e88', stroke: '#ffffff', t1: ['#fff36b', '#ff9a3c'], t2: ['#ffffff', '#ffd6f2'], tStroke: '#16052b', extrude: '#ff2e88', badge: '#ff2e88',
    grade: ['rgba(40,8,80,.82)', 'rgba(255,46,136,.30)'], rays: true, halftone: 'rgba(255,46,136,.22)', grain: true,
  },
  ocean: {
    name: 'Ocean Drive', glow: '#2fe6ff', stroke: '#ffffff', t1: ['#ffffff', '#c9f7ff'], t2: ['#ffd36b', '#ff8a3d'], tStroke: '#082238', extrude: '#ff4e9b', badge: '#10bfd6',
    grade: ['rgba(8,46,80,.70)', 'rgba(255,120,60,.30)'], sun: true, palms: true, grain: true,
  },
  wanted: {
    name: 'Wanted', glow: '#ff2a2a', stroke: '#ffffff', t1: ['#ffffff', '#ffd9d9'], t2: ['#ff3030', '#b30000'], tStroke: '#000000', extrude: '#000000', badge: '#c1121f',
    grade: ['rgba(30,0,0,.80)', 'rgba(120,0,0,.45)'], stars: true, halftone: 'rgba(255,40,40,.18)', vignette: 0.85, grain: true,
  },
  loading: {
    name: 'Écran de chargement', glow: '#000000', stroke: '#ffffff', outline: '#000000', t1: ['#ffffff', '#ffffff'], t2: ['#ffe14d', '#ffc21a'], tStroke: '#000000', extrude: '#000000', badge: '#000000',
    panels: ['#ff3d8b', '#ffd23f', '#1ac8db'], halftone: 'rgba(0,0,0,.20)', grain: true,
  },
  clean: {
    name: 'Clean Pro', glow: '#ffffff', stroke: '#ffffff', t1: ['#ffffff', '#ffffff'], t2: ['#111111', '#111111'], t2box: '#ffd23f', tStroke: '#000000', extrude: 'rgba(0,0,0,.55)', badge: '#ff3b3b',
    grade: ['rgba(0,0,0,.40)', 'rgba(0,0,0,.15)'], vignette: 0.7, blurMore: true,
  },
  mystere: {
    name: 'Mystère', glow: '#ff2a2a', stroke: '#ff2a2a', t1: ['#ffffff', '#e6e6e6'], t2: ['#ff3b3b', '#ff3b3b'], tStroke: '#000000', extrude: '#000000', badge: '#ff2a2a',
    grade: ['rgba(0,0,0,.70)', 'rgba(60,0,0,.40)'], vignette: 0.9, arrow: true, question: true, grain: true,
  },
};
const TPL_ORDER = Object.keys(TPL);
const hexRgba = (h, a) => { const c = hexToRgb(h) || [255, 255, 255]; return `rgba(${c[0]},${c[1]},${c[2]},${a})`; };
/** Style créé par l'IA (phrase libre ou miniature de référence) : part d'un style existant et change couleurs et effets. */
function customTemplate(st) {
  const base = TPL[st.base] && st.base !== 'custom' ? TPL[st.base] : TPL.neon;
  const hex = (v, d) => (/^#[0-9a-f]{6}$/i.test(v || '') ? v : d);
  const k = Math.max(0, Math.min(1, +st.gradeStrength || 0.6));
  const t = {
    ...base, name: String(st.name || 'Mon style').slice(0, 24),
    glow: hex(st.accent, base.glow), stroke: hex(st.stroke, base.stroke), extrude: hex(st.extrude, base.extrude), badge: hex(st.badge, base.badge),
    t1: [hex(st.title1, base.t1[0]), shade(hex(st.title1, base.t1[0]), -0.25)], t2: base.t2box ? base.t2 : [hex(st.title2, base.t2[0]), shade(hex(st.title2, base.t2[0]), -0.3)],
    grade: [hexRgba(hex(st.grade1, '#20083c'), (0.75 * k).toFixed(2)), hexRgba(hex(st.grade2, '#ff2e88'), (0.35 * k).toFixed(2))],
    rays: !!st.rays, halftone: st.halftone ? hexRgba(hex(st.accent, '#ff2e88'), 0.2) : false, palms: !!st.palms, sun: !!st.sun, stars: !!st.stars,
    vignette: Math.max(0, Math.min(1, +st.vignette || 0)), panels: null, grain: true, custom: true,
  };
  TPL.custom = t;
  if (!TPL_ORDER.includes('custom')) TPL_ORDER.push('custom');
  if (st.blur !== undefined) M.bgBlur = Math.max(0, Math.min(30, +st.blur));
  if (st.brightness !== undefined) M.bgBright = Math.max(30, Math.min(130, +st.brightness));
  if (st.contrast !== undefined) M.contrast = Math.max(0.8, Math.min(1.6, +st.contrast));
  if (st.bokeh !== undefined) M.bokeh = !!st.bokeh;
  return t;
}

/** Emplacements par défaut (proportions du cadre). */
function layout(format, hasSubject) {
  if (format === 'short') return { sub: { x: 0.5, y: hasSubject ? 0.66 : 0.6, w: 1.22, h: 0.56 }, text: { x: 0.5, y: 0.10, w: 0.9, align: 'center' }, badge: { x: 0.5, y: 0.05 } };
  return { sub: { x: 0.67, y: 0.56, w: 0.64, h: 0.96 }, text: { x: 0.045, y: 0.20, w: 0.56, align: 'left' }, badge: { x: 0.045, y: 0.09 } };
}

// ===================================================================== polices
const FONT_STACK = f => `"${f}", "Anton", "Bebas Neue", Impact, sans-serif`;
async function detectFonts() {
  const opts = [];
  M.pricedown = false;
  // fichier trouvé par l'appli (installée « pour moi seul » incluse), sinon nom de police installée
  let src = 'local("Pricedown Bl"), local("Pricedown Black"), local("Pricedown"), local("PricedownBl-Regular")';
  try { const r = await api('mini.font'); if (r.url) src = `url("${r.url}"), ` + src; } catch {}
  try { const ff = new FontFace('Pricedown GTA', src); await ff.load(); document.fonts.add(ff); M.pricedown = true; opts.push(['Pricedown GTA', 'Pricedown (typo GTA)']); } catch {}
  try { await document.fonts.load('100px "Anton"'); } catch {}
  opts.push(['Anton', 'Anton (style affiche)'], ['Bebas Neue', 'Bebas Neue (fin)']);
  $('#mFont').innerHTML = opts.map(([v, l]) => `<option value="${esc(v)}">${esc(l)}</option>`).join('');
  if (!opts.some(o => o[0] === M.font) || (M.pricedown && !store?.getItem('leonida_mini_font'))) M.font = opts[0][0];
  $('#mFont').value = M.font;
  $('#mFontNote').hidden = M.pricedown;
}

// ===================================================================== outils de dessin
const cv = (w, h) => { const c = document.createElement('canvas'); c.width = Math.max(1, Math.round(w)); c.height = Math.max(1, Math.round(h)); return c; };
/** Rend tout de suite la mémoire graphique d'images de travail (sinon la carte graphique sature et Chromium efface tous les aperçus). */
const free = (...cs) => cs.forEach(c => { if (c && c.width !== undefined && c !== canvasRef()) { c.width = 0; c.height = 0; } });
const canvasRef = () => document.getElementById('mCanvas');
const rand = seed => () => ((seed = (seed * 16807) % 2147483647) - 1) / 2147483646;
function hexToRgb(h) { const m = /^#?([0-9a-f]{6})$/i.exec(h || ''); if (!m) return null; const n = parseInt(m[1], 16); return [n >> 16, (n >> 8) & 255, n & 255]; }
function shade(h, k) { const c = hexToRgb(h); if (!c) return h; const f = v => Math.max(0, Math.min(255, Math.round(k > 0 ? v + (255 - v) * k : v * (1 + k)))); return `rgb(${f(c[0])},${f(c[1])},${f(c[2])})`; }

function drawCover(ctx, img, W, H, zoom = 1, filter = 'none') {
  const iw = img.width, ih = img.height, k = Math.max(W / iw, H / ih) * zoom;
  ctx.save(); ctx.filter = filter;
  ctx.drawImage(img, (W - iw * k) / 2, (H - ih * k) / 2, iw * k, ih * k);
  ctx.restore();
}
function rays(ctx, x, y, R, color, n = 18, rot = 0) {
  ctx.save(); ctx.translate(x, y); ctx.rotate(rot); ctx.globalCompositeOperation = 'lighter';
  const g = ctx.createRadialGradient(0, 0, 0, 0, 0, R); g.addColorStop(0, color); g.addColorStop(1, 'rgba(0,0,0,0)');
  ctx.fillStyle = g; ctx.globalAlpha = 0.55;
  for (let i = 0; i < n; i++) {
    const a = (i / n) * Math.PI * 2, w = Math.PI / n * 0.55;
    ctx.beginPath(); ctx.moveTo(0, 0); ctx.arc(0, 0, R, a - w, a + w); ctx.closePath(); ctx.fill();
  }
  ctx.restore();
}
function halftone(ctx, W, H, color, U, fromRight = true) {
  const step = 13 * U; ctx.save(); ctx.fillStyle = color;
  for (let y = step / 2; y < H; y += step)
    for (let x = step / 2; x < W; x += step) {
      const t = fromRight ? x / W : 1 - x / W, r = step * 0.48 * Math.pow(Math.max(0, t - 0.25) / 0.75, 1.6);
      if (r < 0.6) continue;
      ctx.beginPath(); ctx.arc(x + ((y / step) % 2 ? step / 2 : 0), y, r, 0, 6.283); ctx.fill();
    }
  ctx.restore();
}
function vignette(ctx, W, H, k) {
  const g = ctx.createRadialGradient(W / 2, H / 2, Math.min(W, H) * 0.25, W / 2, H / 2, Math.hypot(W, H) * 0.62);
  g.addColorStop(0, 'rgba(0,0,0,0)'); g.addColorStop(1, `rgba(0,0,0,${k})`);
  ctx.fillStyle = g; ctx.fillRect(0, 0, W, H);
}
let grainTile = null;
function grain(ctx, W, H) {
  if (!grainTile) {
    grainTile = cv(160, 160); const g = grainTile.getContext('2d'), d = g.createImageData(160, 160), r = rand(7);
    for (let i = 0; i < d.data.length; i += 4) { const v = r() * 255; d.data[i] = d.data[i + 1] = d.data[i + 2] = v; d.data[i + 3] = 22; }
    g.putImageData(d, 0, 0);
  }
  ctx.save(); ctx.globalCompositeOperation = 'overlay'; ctx.fillStyle = ctx.createPattern(grainTile, 'repeat'); ctx.fillRect(0, 0, W, H); ctx.restore();
}
function star(ctx, x, y, r, fill, stroke, lw) {
  ctx.beginPath();
  for (let i = 0; i < 10; i++) { const a = -Math.PI / 2 + i * Math.PI / 5, rr = i % 2 ? r * 0.45 : r; ctx.lineTo(x + Math.cos(a) * rr, y + Math.sin(a) * rr); }
  ctx.closePath(); ctx.fillStyle = fill; ctx.fill(); if (lw) { ctx.lineWidth = lw; ctx.strokeStyle = stroke; ctx.lineJoin = 'round'; ctx.stroke(); }
}
/** Palmier en silhouette (tronc courbé + palmes). */
function palm(ctx, x, y, h, lean, color) {
  ctx.save(); ctx.fillStyle = ctx.strokeStyle = color; ctx.lineCap = 'round';
  const tx = x + lean * h, ty = y - h;
  ctx.lineWidth = h * 0.035;
  ctx.beginPath(); ctx.moveTo(x, y); ctx.quadraticCurveTo(x + lean * h * 0.15, y - h * 0.6, tx, ty); ctx.stroke();
  for (let i = 0; i < 9; i++) {
    const a = -Math.PI / 2 + (i - 4) * 0.42 + lean * 0.4, L = h * (0.42 + (i % 3) * 0.05), droop = 0.55;
    const ex = tx + Math.cos(a) * L, ey = ty + Math.sin(a) * L * 0.55 + L * droop * Math.abs(Math.cos(a));
    const cx = tx + Math.cos(a) * L * 0.5, cy = ty + Math.sin(a) * L * 0.5 - L * 0.12;
    ctx.beginPath(); ctx.moveTo(tx, ty); ctx.quadraticCurveTo(cx, cy - h * 0.03, ex, ey); ctx.quadraticCurveTo(cx, cy + h * 0.04, tx, ty); ctx.fill();
  }
  ctx.restore();
}
function retroSun(ctx, x, y, r) {
  ctx.save();
  const g = ctx.createLinearGradient(0, y - r, 0, y + r); g.addColorStop(0, '#ffe66b'); g.addColorStop(0.55, '#ff7a3d'); g.addColorStop(1, '#ff2e88');
  ctx.shadowColor = 'rgba(255,140,60,.9)'; ctx.shadowBlur = r * 0.5;
  ctx.beginPath(); ctx.arc(x, y, r, 0, 6.283); ctx.fillStyle = g; ctx.fill();
  ctx.shadowBlur = 0; ctx.globalCompositeOperation = 'destination-out';
  for (let i = 0; i < 6; i++) { const yy = y + r * (0.1 + i * 0.16), hh = r * (0.03 + i * 0.018); ctx.fillRect(x - r, yy, r * 2, hh); }
  ctx.restore();
}
function arrow(ctx, x1, y1, x2, y2, U, color) {
  const ang = Math.atan2(y2 - y1, x2 - x1), mx = (x1 + x2) / 2 - Math.sin(ang) * 60 * U, my = (y1 + y2) / 2 + Math.cos(ang) * 60 * U;
  const draw = (lw, c) => {
    ctx.strokeStyle = c; ctx.fillStyle = c; ctx.lineWidth = lw; ctx.lineCap = 'round'; ctx.lineJoin = 'round';
    ctx.beginPath(); ctx.moveTo(x1, y1); ctx.quadraticCurveTo(mx, my, x2, y2); ctx.stroke();
    const a2 = Math.atan2(y2 - my, x2 - mx), L = 46 * U + lw * 0.4;
    ctx.beginPath(); ctx.moveTo(x2 + Math.cos(a2) * lw * 0.2, y2 + Math.sin(a2) * lw * 0.2);
    ctx.lineTo(x2 - Math.cos(a2 - 0.5) * L, y2 - Math.sin(a2 - 0.5) * L); ctx.lineTo(x2 - Math.cos(a2 + 0.5) * L, y2 - Math.sin(a2 + 0.5) * L); ctx.closePath(); ctx.fill(); ctx.stroke();
  };
  ctx.save(); ctx.shadowColor = 'rgba(0,0,0,.6)'; ctx.shadowBlur = 14 * U; draw(30 * U, '#ffffff'); ctx.shadowBlur = 0; draw(18 * U, color); ctx.restore();
}

/** Flèche 3D (pointe vers la droite, origine à gauche) : relief sombre, contour blanc, dégradé. */
function arrow3d(ctx, U, color) {
  const L = 270 * U, T = 44 * U, Hh = 104 * U, depth = 12 * U;
  const path = (dx, dy) => { ctx.beginPath(); ctx.moveTo(dx, dy - T / 2); ctx.lineTo(dx + L - Hh, dy - T / 2); ctx.lineTo(dx + L - Hh, dy - Hh / 2); ctx.lineTo(dx + L, dy); ctx.lineTo(dx + L - Hh, dy + Hh / 2); ctx.lineTo(dx + L - Hh, dy + T / 2); ctx.lineTo(dx, dy + T / 2); ctx.closePath(); };
  ctx.save(); ctx.lineJoin = 'round';
  ctx.shadowColor = 'rgba(0,0,0,.55)'; ctx.shadowBlur = 16 * U;
  for (let i = depth; i > 0; i -= 2 * U) { path(i * 0.6, i); ctx.fillStyle = shade(/^#/.test(color) ? color : '#ff2a2a', -0.55); ctx.fill(); }
  ctx.shadowBlur = 0;
  path(0, 0); ctx.lineWidth = 9 * U; ctx.strokeStyle = '#fff'; ctx.stroke();
  const g = ctx.createLinearGradient(0, -Hh / 2, 0, Hh / 2); g.addColorStop(0, shade(/^#/.test(color) ? color : '#ff2a2a', 0.25)); g.addColorStop(1, color);
  ctx.fillStyle = g; ctx.fill();
  ctx.restore();
  return { x: -8 * U, y: -Hh / 2 - 8 * U, w: L + 22 * U, h: Hh + depth + 16 * U };
}
/** Cercle de mise en avant (anneau lumineux), centré sur son origine. */
function focusCircle(ctx, U, color) {
  const R = 150 * U;
  ctx.save();
  ctx.shadowColor = color; ctx.shadowBlur = 26 * U;
  ctx.lineWidth = 26 * U; ctx.strokeStyle = '#fff'; ctx.beginPath(); ctx.arc(0, 0, R, 0, 6.283); ctx.stroke();
  ctx.lineWidth = 16 * U; ctx.strokeStyle = color; ctx.stroke();
  ctx.restore();
  const m = R + 24 * U;
  return { x: -m, y: -m, w: m * 2, h: m * 2 };
}
/** Zones mortes : minuteur en bas à droite (16:9) ; bas 20 % et marge droite des boutons (9:16). */
function safeZones(fmt, W, H) {
  return fmt === 'short'
    ? [{ x: 0, y: H * 0.8, w: W, h: H * 0.2, label: 'Légende / titre du Short' }, { x: W * 0.86, y: H * 0.42, w: W * 0.14, h: H * 0.38, label: 'Boutons' }]
    : [{ x: W * 0.82, y: H * 0.84, w: W * 0.18, h: H * 0.16, label: 'Durée' }];
}

// ===================================================================== sujet détouré : netteté, contour + halo (mis en cache)
let fxCache = { key: '', canvas: null, pad: 0 };
/** Accentue la netteté d'un sujet agrandi (masque flou inverse 3×3), alpha conservé. */
function sharpen(c, amount) {
  if (amount <= 0.01) return;
  const g = c.getContext('2d'), w = c.width, h = c.height, d = g.getImageData(0, 0, w, h), s = new Uint8ClampedArray(d.data), o = d.data;
  for (let y = 1; y < h - 1; y++)
    for (let x = 1; x < w - 1; x++) {
      const i = (y * w + x) * 4;
      if (s[i + 3] < 8) continue;
      for (let ch = 0; ch < 3; ch++) {
        const v = s[i + ch], n = s[i + ch - 4] + s[i + ch + 4] + s[i + ch - w * 4] + s[i + ch + w * 4];
        o[i + ch] = v + amount * (4 * v - n);
      }
    }
  g.putImageData(d, 0, 0);
}
/** Côtés où le sujet touche le bord de la photo d'origine. */
function edgesCut() {
  if (!M.cut || !M.src) return {};
  const sw = M.src.width, sh = M.src.height, c = M.cut, a = M.cutAt;
  return { l: a.x <= 2, t: a.y <= 2, r: a.x + c.width >= sw - 2, b: a.y + c.height >= sh - 2 };
}
/** Lumière de la scène (photo d'origine) : côté le plus clair et sa couleur, pour un rim light cohérent. */
let lightCache = null;
function sceneLight() {
  const src = M.src; if (!src) return { dir: -1, color: '#ffffff' };
  if (lightCache && lightCache.src === src) return lightCache;
  const c = cv(32, 18), g = c.getContext('2d', { willReadFrequently: true }); g.drawImage(src, 0, 0, 32, 18);
  const d = g.getImageData(0, 0, 32, 18).data; let l = 0, r = 0, best = -1, bc = [255, 255, 255];
  for (let y = 0; y < 18; y++) for (let x = 0; x < 32; x++) {
    const i = (y * 32 + x) * 4, lum = d[i] * 0.3 + d[i + 1] * 0.59 + d[i + 2] * 0.11;
    if (x < 10) l += lum; else if (x > 21) r += lum;
    if (lum > best) { best = lum; bc = [d[i], d[i + 1], d[i + 2]]; }
  }
  free(c);
  // couleur de la lumière : la zone la plus claire, éclaircie (jamais grise)
  const mx = Math.max(...bc, 1), col = '#' + bc.map(v => Math.round(160 + (v / mx) * 95).toString(16).padStart(2, '0')).join('');
  return (lightCache = { src, dir: r > l * 1.08 ? 1 : -1, color: col });
}

function subjectFx(img, w, h, t, U, exportScale) {
  const stroke = M.stroke * U * 0.9, glow = M.glow * U, outline = t.outline ? 9 * U : 0;
  const accent = M.c2 || t.glow;
  const key = [img.__id, Math.round(w), Math.round(h), M.stroke, M.glow, M.flip, accent, t.stroke, t.outline, U.toFixed(3), M.tpl === 'mystere', M.rim, M.src && M.src.__id].join('|');
  const hitFx = cache.get('fx|' + key);
  if (hitFx) return (fxCache = hitFx);
  const pad = Math.ceil(stroke + outline + glow * 1.6 + 4);
  const W = w + pad * 2, H = h + pad * 2;
  const base = cv(W, H), b = base.getContext('2d', { willReadFrequently: true });
  b.imageSmoothingQuality = 'high';
  if (M.flip) { b.translate(W, 0); b.scale(-1, 1); }
  b.drawImage(img, pad, pad, w, h);
  b.setTransform(1, 0, 0, 1, 0, 0);
  // sujet agrandi au-delà de sa taille réelle : on rend du piqué
  const up = w / img.width;
  if (up > 1.08) sharpen(base, Math.min(0.55, (up - 1) * 0.45));
  // silhouette « dure » : le contour et le halo ne passent jamais à travers le sujet
  const hard = cv(W, H), hg = hard.getContext('2d', { willReadFrequently: true });
  { const d = b.getImageData(0, 0, W, H), o = hg.createImageData(W, H);
    for (let i = 3; i < d.data.length; i += 4) o.data[i] = d.data[i] > 110 ? 255 : 0;
    hg.putImageData(o, 0, 0); }
  const temps = [base, hard];
  const sil = color => { const c = cv(W, H), g = c.getContext('2d'); g.drawImage(hard, 0, 0); g.globalCompositeOperation = 'source-in'; g.fillStyle = color; g.fillRect(0, 0, W, H); temps.push(c); return c; };
  const ring = (src, r, into) => {
    const g = into.getContext('2d'), n = Math.max(16, Math.min(40, Math.round(r * 1.2)));
    for (const k of [1, 0.66, 0.33]) for (let i = 0; i < n; i++) { const a = (i / n) * Math.PI * 2; g.drawImage(src, Math.cos(a) * r * k, Math.sin(a) * r * k); }
    g.drawImage(src, 0, 0);
  };
  const out = cv(W, H), o = out.getContext('2d');
  if (glow > 0.5) {
    const shape = cv(W, H); temps.push(shape); ring(sil(accent), stroke + outline, shape);
    o.save(); o.shadowColor = accent; o.shadowBlur = glow; o.globalAlpha = 0.95;
    o.drawImage(shape, 0, 0); o.drawImage(shape, 0, 0); o.restore();
  }
  if (outline > 0) ring(sil(t.outline), stroke + outline, out);
  if (stroke > 0.5) ring(sil(M.tpl === 'mystere' ? accent : t.stroke), stroke, out);
  // on vide l'intérieur de la silhouette avant de poser le sujet (plus de cheveux « blanchis » par le halo)
  o.globalCompositeOperation = 'destination-out'; o.drawImage(hard, 0, 0);
  // sujet coupé par le bord de la photo (ex. buste) : pas de contour le long de la coupure
  const e = edgesCut(), l = M.flip ? e.r : e.l, r = M.flip ? e.l : e.r;
  if (e.b) o.fillRect(0, pad + h - 2, W, H); if (e.t) o.fillRect(0, 0, W, pad + 2);
  if (l) o.fillRect(0, 0, pad + 2, H); if (r) o.fillRect(pad + w - 2, 0, W, H);
  o.globalCompositeOperation = 'source-over';
  // ombre de contact au sol (sujet entier, pas coupé en bas)
  if (!e.b) {
    const gy = pad + h - 2, gr = o.createRadialGradient(W / 2, gy, 0, W / 2, gy, w * 0.45);
    gr.addColorStop(0, 'rgba(0,0,0,.55)'); gr.addColorStop(1, 'rgba(0,0,0,0)');
    o.save(); o.translate(0, gy); o.scale(1, 0.18); o.translate(0, -gy); o.fillStyle = gr; o.fillRect(0, gy - w * 0.45, W, w * 0.9); o.restore();
  }
  o.save(); o.shadowColor = 'rgba(0,0,0,.55)'; o.shadowBlur = 24 * U; o.shadowOffsetY = 10 * U;
  if (M.tpl === 'mystere') {
    const dark = cv(W, H), d = dark.getContext('2d'); temps.push(dark); d.drawImage(base, 0, 0); d.globalCompositeOperation = 'source-atop'; d.fillStyle = 'rgba(8,0,0,.88)'; d.fillRect(0, 0, W, H);
    o.drawImage(dark, 0, 0);
  } else o.drawImage(base, 0, 0);
  o.restore();
  // rim-light : liseré de lumière du côté d'où vient la lumière de la scène, de sa couleur (détache le sujet du fond)
  if (M.rim && M.tpl !== 'mystere') {
    const L = sceneLight(), dir = M.flip ? -L.dir : L.dir;
    const rr = Math.max(3, Math.round(h * 0.012)), rim = cv(W, H), rg = rim.getContext('2d'); temps.push(rim);
    rg.drawImage(hard, 0, 0); rg.globalCompositeOperation = 'source-in'; rg.fillStyle = L.color; rg.fillRect(0, 0, W, H);
    rg.globalCompositeOperation = 'destination-out'; rg.drawImage(hard, -dir * rr, rr * 1.2);
    rg.globalCompositeOperation = 'destination-in'; rg.drawImage(base, 0, 0);
    o.save(); o.globalCompositeOperation = 'screen'; o.filter = `blur(${Math.max(1, rr * 0.35).toFixed(1)}px)`; o.globalAlpha = 0.9; o.drawImage(rim, 0, 0); o.restore();
  }
  free(...temps);
  fxCache = { key, canvas: out, pad, w, h };
  remember('fx|' + key, fxCache);
  void exportScale;
  return fxCache;
}

// ===================================================================== fond : photo sans le sujet (remplissage du trou)
/** Image d'origine où le sujet est effacé et le trou rempli avec les couleurs autour (pyramide « push-pull »). */
function cleanBackground() {
  if (M.clean && M.clean.__for === M.cut) return M.clean;
  const src = M.src, sw = src.width, sh = src.height;
  const holed = cv(sw, sh), hg = holed.getContext('2d');
  hg.drawImage(src, 0, 0);
  if (M.cut) {
    const d = Math.max(6, Math.round(Math.max(sw, sh) * 0.012));
    const hole = cv(sw, sh), og = hole.getContext('2d');
    const sil = cv(M.cut.width, M.cut.height), sg = sil.getContext('2d');
    sg.drawImage(M.cut, 0, 0); sg.globalCompositeOperation = 'source-in'; sg.fillStyle = '#000'; sg.fillRect(0, 0, sil.width, sil.height);
    for (const k of [1, 0.5]) for (let i = 0; i < 24; i++) { const a = (i / 24) * Math.PI * 2; og.drawImage(sil, M.cutAt.x + Math.cos(a) * d * k, M.cutAt.y + Math.sin(a) * d * k); }
    og.drawImage(sil, M.cutAt.x, M.cutAt.y);
    hg.globalCompositeOperation = 'destination-out'; hg.drawImage(hole, 0, 0); hg.globalCompositeOperation = 'source-over';
    free(hole, sil);
    const levels = [holed];
    while (levels[levels.length - 1].width > 6 && levels[levels.length - 1].height > 6) {
      const p = levels[levels.length - 1], n = cv(Math.ceil(p.width / 2), Math.ceil(p.height / 2)), g = n.getContext('2d');
      g.imageSmoothingQuality = 'high'; g.drawImage(p, 0, 0, n.width, n.height); levels.push(n);
    }
    for (let i = levels.length - 2; i >= 0; i--) {
      const l = levels[i], f = cv(l.width, l.height), g = f.getContext('2d');
      g.imageSmoothingQuality = 'high'; g.drawImage(levels[i + 1], 0, 0, l.width, l.height);
      g.drawImage(levels[i + 1], 0, 0, l.width, l.height); g.drawImage(l, 0, 0);
      free(levels[i + 1], l);
      levels[i] = f;
    }
    if (M.clean) free(M.clean);
    M.clean = levels[0];
  } else M.clean = holed;
  M.clean.__for = M.cut;
  return M.clean;
}

// ===================================================================== textes
/** Une ligne de titre dessinée autour de (0,0) ; renvoie son cadre local. */
function titleLine(ctx, text, size, maxW, align, font, fill, t, U, box) {
  if (!text) return null;
  ctx.font = `${Math.round(size)}px ${FONT_STACK(font)}`;
  let w = ctx.measureText(text).width;
  if (w > maxW) { size *= maxW / w; ctx.font = `${Math.round(size)}px ${FONT_STACK(font)}`; w = ctx.measureText(text).width; }
  const x0 = align === 'center' ? -w / 2 : 0;
  ctx.textAlign = 'left'; ctx.textBaseline = 'alphabetic';
  const asc = size * 0.86, base = asc;
  if (box) {
    const px = size * 0.18, py = size * 0.08;
    ctx.save(); ctx.fillStyle = box; ctx.shadowColor = 'rgba(0,0,0,.5)'; ctx.shadowBlur = 16 * U; ctx.shadowOffsetY = 6 * U;
    ctx.beginPath(); ctx.roundRect(x0 - px, -py, w + px * 2, asc + py * 2.6, size * 0.08); ctx.fill(); ctx.restore();
  }
  const depth = Math.max(2, size * 0.055), steps = Math.ceil(depth / Math.max(1, U));
  ctx.lineJoin = 'round'; ctx.miterLimit = 2;
  ctx.fillStyle = t.extrude; ctx.strokeStyle = t.extrude; ctx.lineWidth = size * 0.11;
  if (!box) for (let i = steps; i >= 1; i--) { const o = (depth * i) / steps; ctx.strokeText(text, x0 + o * 0.55, base + o); ctx.fillText(text, x0 + o * 0.55, base + o); }
  if (!box) {
    ctx.save(); ctx.shadowColor = 'rgba(0,0,0,.6)'; ctx.shadowBlur = 18 * U;
    ctx.strokeStyle = t.tStroke; ctx.lineWidth = size * 0.11; ctx.strokeText(text, x0, base); ctx.restore();
  }
  const g = ctx.createLinearGradient(0, 0, 0, base);
  g.addColorStop(0, fill[0]); g.addColorStop(1, fill[1]);
  ctx.fillStyle = g; ctx.fillText(text, x0, base);
  const m = size * 0.08;
  return { x: x0 - m, y: -m, w: w + m * 2, h: asc + depth + m * 2 };
}
function badge(ctx, text, align, U, color, font) {
  if (!text) return null;
  const size = 50 * U; ctx.font = `${Math.round(size)}px ${FONT_STACK(font)}`;
  const w = ctx.measureText(text).width, px = size * 0.42, bw = w + px * 2, bh = size * 1.28;
  const x0 = align === 'center' ? -bw / 2 : 0;
  ctx.save(); ctx.translate(x0 + bw / 2, bh / 2); ctx.rotate(-0.045);
  ctx.shadowColor = 'rgba(0,0,0,.55)'; ctx.shadowBlur = 16 * U; ctx.shadowOffsetY = 6 * U;
  ctx.fillStyle = color; ctx.beginPath(); ctx.roundRect(-bw / 2, -bh / 2, bw, bh, bh * 0.22); ctx.fill();
  ctx.shadowColor = 'transparent'; ctx.lineWidth = 3.5 * U; ctx.strokeStyle = 'rgba(255,255,255,.9)'; ctx.stroke();
  ctx.fillStyle = '#fff'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText(text, 0, size * 0.06);
  ctx.restore();
  return { x: x0 - 6 * U, y: -6 * U, w: bw + 12 * U, h: bh + 12 * U };
}
/** Petit cache d'images pré-calculées (fond, textes) : l'aperçu ne recalcule que ce qui a changé. */
const cache = new Map();
const canvasOf = v => (v && (v.canvas || v.c)) || (v && v.width !== undefined ? v : null);
const pxOf = v => { const c = canvasOf(v); return c ? c.width * c.height : 0; };
let cachePx = 0;
const PX_BUDGET = 22e6;   // ≈ 90 Mo de mémoire graphique au plus pour les images gardées
function remember(key, v) {
  const old = cache.get(key); if (old) { cachePx -= pxOf(old); cache.delete(key); }
  cache.set(key, v); cachePx += pxOf(v);
  while ((cachePx > PX_BUDGET || cache.size > 60) && cache.size > 1) {
    const [k, ev] = cache.entries().next().value;
    cache.delete(k); cachePx -= pxOf(ev);
    if (ev !== fxCache && ev !== lastFx?.src) free(canvasOf(ev));
  }
}
function clearCaches() { cache.forEach(v => free(canvasOf(v))); cache.clear(); cachePx = 0; fxCache = { key: '' }; lastFx = null; }
function cached(key, make) {
  let v = cache.get(key);
  if (v) { cache.delete(key); cache.set(key, v); return v; }
  v = make();
  if (v) remember(key, v);
  return v;
}
const idOf = o => (o ? (o.__id || (o.__id = ++imgSeq)) : 0);
/** Dessine une fois un élément (texte, badge) dans sa propre image, avec la marge de son ombre. */
function sprite(key, U, drawFn) {
  return cached('spr|' + key, () => {
    const probe = cv(4, 4).getContext('2d');
    const r = drawFn(probe);
    if (!r) return null;
    const pad = Math.ceil(40 * U);
    const c = cv(r.w + pad * 2, r.h + pad * 2), g = c.getContext('2d');
    g.translate(pad - r.x, pad - r.y); drawFn(g);
    return { c, ox: r.x - pad, oy: r.y - pad, r };
  });
}
/** Pose un élément à son ancre + déplacement / taille / rotation choisis ; enregistre son cadre à l'écran. */
function placed(ctx, el, ax, ay, W, H, baseRot, spr) {
  if (!spr) { ctx.__hit[el] = null; return null; }
  const p = M.pos[ctx.__fmt][el];
  const x = ax + p.dx * W, y = ay + p.dy * H, rot = baseRot + (p.rot * Math.PI) / 180;
  ctx.save(); ctx.translate(x, y); ctx.rotate(rot); ctx.scale(p.k, p.k);
  ctx.drawImage(spr.c, spr.ox, spr.oy);
  ctx.restore();
  const r = spr.r, c = Math.cos(rot) * p.k, s = Math.sin(rot) * p.k;
  const pts = [[r.x, r.y], [r.x + r.w, r.y], [r.x, r.y + r.h], [r.x + r.w, r.y + r.h]].map(([u, v]) => [x + u * c - v * s, y + u * s + v * c]);
  const xs = pts.map(q => q[0]), ys = pts.map(q => q[1]);
  const box = { x: Math.min(...xs), y: Math.min(...ys), w: Math.max(...xs) - Math.min(...xs), h: Math.max(...ys) - Math.min(...ys), pts };
  ctx.__hit[el] = box;
  return box;
}

// ===================================================================== rendu complet
function photoFor(mode) {
  if (mode === 'other') return M.bgImg;
  if (mode === 'clean') return M.src ? cleanBackground() : null;
  if (mode === 'photo') return M.src;
  return null;
}
/** Fond complet (photo, couleurs, rayons, trame, palmiers, vignettage, étoiles) : calculé une fois par réglage. */
function backgroundLayer(W, H, fmt, tplName, t, U, L) {
  const photo = photoFor(M.bg), accent = M.c2 || t.glow;
  const key = ['bg', W, H, fmt, tplName, M.bg, M.bgBlur, M.bgBright, M.contrast, M.bokeh, idOf(photo), idOf(M.cut), accent, t.custom ? JSON.stringify(t) : ''].join('|');
  return cached(key, () => {
    const c = cv(W, H), ctx = c.getContext('2d');
    ctx.imageSmoothingQuality = 'high';
    const blur = M.bgBlur * U, filter = `${blur > 0.2 ? `blur(${blur.toFixed(1)}px) ` : ''}brightness(${(M.bgBright / 100).toFixed(2)}) contrast(${M.contrast.toFixed(2)}) saturate(1.2)`;
    const focusX = M.cut && M.bg !== 'other' && M.src ? (M.cutAt.x + M.cut.width / 2) / M.src.width : 0.5;
    const cover = (img, zoom, f) => {
      const k = Math.max(W / img.width, H / img.height) * zoom, iw = img.width * k, ih = img.height * k;
      const ox = Math.min(0, Math.max(W - iw, W / 2 - focusX * iw));
      ctx.save(); ctx.filter = f; ctx.drawImage(img, ox, (H - ih) / 2, iw, ih); ctx.restore();
    };
    if (t.panels) {
      const [a, b, cc] = t.panels;
      ctx.fillStyle = a; ctx.fillRect(0, 0, W, H);
      ctx.fillStyle = b; ctx.beginPath(); ctx.moveTo(W * 0.42, 0); ctx.lineTo(W, 0); ctx.lineTo(W, H); ctx.lineTo(W * 0.22, H); ctx.closePath(); ctx.fill();
      ctx.fillStyle = cc; ctx.beginPath(); ctx.moveTo(W * 0.78, 0); ctx.lineTo(W, 0); ctx.lineTo(W, H); ctx.lineTo(W * 0.62, H); ctx.closePath(); ctx.fill();
      if (photo) { ctx.save(); ctx.globalAlpha = 0.3; ctx.globalCompositeOperation = 'multiply'; cover(photo, 1.05, `grayscale(1) contrast(1.4) blur(${2 * U}px)`); ctx.restore(); }
    } else {
      const g = ctx.createLinearGradient(0, 0, W, H); g.addColorStop(0, '#1a0638'); g.addColorStop(0.6, '#5a0f5e'); g.addColorStop(1, '#ff6a3d');
      ctx.fillStyle = g; ctx.fillRect(0, 0, W, H);
      if (photo) cover(photo, blur > 0.2 ? 1.04 : 1, filter);
    }
    if (t.grade) {
      const g = ctx.createLinearGradient(0, 0, fmt === 'short' ? 0 : W, fmt === 'short' ? H : 0);
      g.addColorStop(0, t.grade[0]); g.addColorStop(1, t.grade[1]);
      ctx.save(); if (photo) ctx.globalAlpha = 0.75; ctx.fillStyle = g; ctx.fillRect(0, 0, W, H); ctx.restore();
    }
    if (M.bokeh) {   // bokeh : taches de lumière floues, couleurs du style
      const r = rand(42), cols = [accent, '#ffffff', t.t1[0]];
      ctx.save(); ctx.globalCompositeOperation = 'screen'; ctx.filter = `blur(${(3 * U).toFixed(1)}px)`;
      for (let i = 0; i < 28; i++) {
        const rad = Math.min(W, H) * (0.02 + r() * 0.07), x = r() * W, y = r() * H;
        const g = ctx.createRadialGradient(x, y, rad * 0.2, x, y, rad);
        g.addColorStop(0, hexRgba(/^#/.test(cols[i % 3]) ? cols[i % 3] : '#ffffff', 0.10 + r() * 0.22)); g.addColorStop(1, 'rgba(0,0,0,0)');
        ctx.fillStyle = g; ctx.beginPath(); ctx.arc(x, y, rad, 0, 6.283); ctx.fill();
      }
      ctx.restore();
    }
    if (t.sun) retroSun(ctx, fmt === 'short' ? W * 0.5 : W * 0.72, fmt === 'short' ? H * 0.40 : H * 0.42, Math.min(W, H) * 0.26);
    if (t.rays) rays(ctx, W * L.sub.x, H * (fmt === 'short' ? 0.62 : 0.52), Math.hypot(W, H), accent, 20, 0.15);
    if (t.halftone) halftone(ctx, W, H, t.halftone, U, fmt !== 'short');
    if (t.palms) {
      const pc = 'rgba(10,6,25,.88)';
      palm(ctx, W * 0.03, H * 1.02, H * 0.7, 0.18, pc); palm(ctx, W * 0.11, H * 1.02, H * 0.55, 0.28, pc);
      palm(ctx, W * 0.97, H * 1.02, H * 0.68, -0.2, pc);
    }
    if (t.vignette) vignette(ctx, W, H, t.vignette * (photo ? 0.85 : 1));
    if (t.stars) {
      const r = 30 * U, n = 5, gap = r * 2.3, x0 = fmt === 'short' ? W / 2 - (gap * (n - 1)) / 2 : W - gap * n - 10 * U, y0 = fmt === 'short' ? H * 0.95 : 52 * U;
      for (let i = 0; i < n; i++) star(ctx, x0 + i * gap + r, y0, r, i < 4 ? '#ffffff' : 'rgba(255,255,255,.25)', '#000', 5 * U);
    }
    return c;
  });
}
let lastFx = null, interactUntil = 0, refineTimer = 0;
/** Pendant un glisser / un redimensionnement : on réutilise le contour déjà calculé (agrandi), puis on l'affine à l'arrêt. */
function interacting() { interactUntil = performance.now() + 350; clearTimeout(refineTimer); refineTimer = setTimeout(() => draw(), 380); }
function render(ctx, W, H, opts = {}) {
  const fmt = opts.format || M.format, tplName = opts.tpl || M.tpl, t = TPL[tplName], U = Math.min(W, H) / 720;
  const L = layout(fmt, !!M.cut);
  ctx.__fmt = fmt; ctx.__hit = {};
  ctx.save(); ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(backgroundLayer(W, H, fmt, tplName, t, U, L), 0, 0);
  // ---- sujet : taille / position
  const img = M.cut, P = M.pos[fmt];
  let sub = null;
  if (img) {
    const fit = Math.min((W * L.sub.w) / img.width, (H * L.sub.h) / img.height) * M.subScale * P.sub.k;
    const sw = img.width * fit, sh = img.height * fit, e = edgesCut();
    const cy0 = e.b ? H - sh / 2 + 2 : H * L.sub.y;
    sub = { w: sw, h: sh, cx: W * L.sub.x + P.sub.dx * W, cy: cy0 + P.sub.dy * H };
    if (opts.preview) M.upscale = (sw * (SIZES[fmt][0] / W)) / img.width;
  }
  // ---- textes et sujet (ordre réglable : texte devant ou derrière le sujet)
  const font = opts.font || M.font;
  const big = (fmt === 'short' ? 168 : 150) * U * M.textScale, small = big * 0.72;
  const tx = W * L.text.x, ty = H * L.text.y, maxW = W * L.text.w * Math.max(1, M.textScale * 0.9);
  const t1 = M.c1 ? [M.c1, shade(M.c1, -0.25)] : t.t1;
  const t2 = t.t2box ? t.t2 : (M.c2 && tplName !== 'clean' ? [M.c2, shade(M.c2, -0.3)] : t.t2);
  const tilt = fmt === 'short' ? -0.02 : -0.035;
  const fontsOk = document.fonts.status === 'loaded' ? 1 : 0;
  const drawTexts = () => {
    const k1 = [tplName, M.l1, big.toFixed(2), maxW.toFixed(1), L.text.align, font, t1, fontsOk].join('|');
    placed(ctx, 'l1', tx, ty, W, H, tilt, M.l1 ? sprite('l1|' + k1, U, g => titleLine(g, M.l1, big, maxW, L.text.align, font, t1, t, U)) : null);
    const k2 = [tplName, M.l2, small.toFixed(2), maxW.toFixed(1), L.text.align, font, t2, t.t2box || '', fontsOk].join('|');
    placed(ctx, 'l2', tx, ty + big * 0.98, W, H, tilt, M.l2 ? sprite('l2|' + k2, U, g => titleLine(g, M.l2, small, maxW, L.text.align, font, t2, t, U, t.t2box)) : null);
  };
  const drawSubject = () => {
    if (!sub) return;
    let fx;
    if (opts.preview && lastFx && performance.now() < interactUntil && lastFx.img === img && lastFx.canvas.width > 0) {
      fx = lastFx; // contour de l'étape précédente, juste agrandi : fluide pendant le geste
    } else {
      fx = subjectFx(img, sub.w, sub.h, t, U);
      if (opts.preview) lastFx = { ...fx, img, src: fx, w: fx.w, h: fx.h };
    }
    const kx = sub.w / (fx.w || sub.w), ky = sub.h / (fx.h || sub.h);
    const p = P.sub, rot = (p.rot * Math.PI) / 180;
    ctx.save(); ctx.translate(sub.cx, sub.cy); ctx.rotate(rot); ctx.scale(kx, ky);
    const fw = fx.w || sub.w, fh = fx.h || sub.h;
    ctx.drawImage(fx.canvas, -fw / 2 - fx.pad, -fh / 2 - fx.pad);
    ctx.restore();
    const c = Math.cos(rot), s = Math.sin(rot), hw = sub.w / 2, hh = sub.h / 2;
    const pts = [[-hw, -hh], [hw, -hh], [-hw, hh], [hw, hh]].map(([u, v]) => [sub.cx + u * c - v * s, sub.cy + u * s + v * c]);
    const xs = pts.map(q => q[0]), ys = pts.map(q => q[1]);
    ctx.__hit.sub = { x: Math.min(...xs), y: Math.min(...ys), w: Math.max(...xs) - Math.min(...xs), h: Math.max(...ys) - Math.min(...ys), pts };
  };
  if (M.textBehind) { drawTexts(); drawSubject(); } else { drawSubject(); drawTexts(); }
  if (t.question && sub) {
    ctx.save(); ctx.font = `${Math.round(300 * U)}px ${FONT_STACK(font)}`; ctx.textAlign = 'center';
    ctx.lineWidth = 14 * U; ctx.strokeStyle = '#000'; ctx.fillStyle = '#ff2a2a'; ctx.shadowColor = '#ff2a2a'; ctx.shadowBlur = 40 * U;
    ctx.strokeText('?', sub.cx, sub.cy + 100 * U); ctx.fillText('?', sub.cx, sub.cy + 100 * U); ctx.restore();
  }
  if (M.mark !== 'none') {
    // flèche : à gauche du sujet (au-dessus en 9:16) ; cercle : sur le haut du sujet (visage, détail)
    const circ = M.mark === 'cercle';
    const pm = M.pos[fmt].mark;
    let mx = sub ? (circ ? sub.cx - (fmt === 'short' ? 0 : sub.w * 0.08) : fmt === 'short' ? sub.cx : sub.cx - sub.w * 0.5) : W * 0.5;
    let my = sub ? (circ ? sub.cy - sub.h * 0.22 : fmt === 'short' ? sub.cy - sub.h * 0.5 : sub.cy - sub.h * 0.08) : H * 0.5;
    // flèche en 16:9 : jamais sur le texte, elle passe sous le bloc de titre
    const tbx = ctx.__hit.l2 || ctx.__hit.l1;
    if (!circ && fmt !== 'short' && tbx && mx < tbx.x + tbx.w + 40 * U) my = Math.max(my, tbx.y + tbx.h + 70 * U);
    // déplacée à la main : ne suit plus le sujet ni le texte
    if (pm.ax != null) { mx = pm.ax * W; my = pm.ay * H; } else M.markAnchor = { x: mx / W, y: my / H };
    const col = M.markColor || (M.c2 && !t.panels ? M.c2 : '#ff2a2a');
    placed(ctx, 'mark', mx, my, W, H, M.mark === 'fleche' && fmt === 'short' ? Math.PI / 2 : 0,
      sprite(['mark', M.mark, U.toFixed(3), col].join('|'), U, g => (M.mark === 'cercle' ? focusCircle(g, U, col) : arrow3d(g, U, col))));
  } else ctx.__hit.mark = null;
  if (M.badge) {
    const by = Math.max(14 * U, ty - (fmt === 'short' ? 74 : 82) * U), txt = M.badge.toUpperCase(), col = M.c2 && !t.panels ? M.c2 : t.badge;
    placed(ctx, 'badge', fmt === 'short' ? tx : tx + 4 * U, by, W, H, 0, sprite(['badge', txt, L.text.align, U.toFixed(3), col, font, fontsOk].join('|'), U, g => badge(g, txt, L.text.align, U, col, font)));
  } else ctx.__hit.badge = null;
  if (t.grain) grain(ctx, W, H);
  // ---- zones mortes (aperçu seulement) : minuteur YouTube, boutons et légende des Shorts
  if (opts.preview && M.safe) {
    ctx.save(); ctx.setLineDash([10 * U, 7 * U]); ctx.lineWidth = 2.5 * U; ctx.strokeStyle = '#ff4d4d'; ctx.fillStyle = 'rgba(255,40,40,.16)';
    ctx.font = `700 ${Math.round(16 * U)}px sans-serif`;
    for (const z of safeZones(fmt, W, H)) { ctx.fillRect(z.x, z.y, z.w, z.h); ctx.strokeRect(z.x, z.y, z.w, z.h); ctx.fillStyle = '#fff'; ctx.fillText(z.label, z.x + 8 * U, z.y + 22 * U); ctx.fillStyle = 'rgba(255,40,40,.16)'; }
    ctx.restore();
  }
  // ---- sélection (aperçu seulement, jamais dans l'export)
  if (opts.preview && M.sel && ctx.__hit[M.sel]) {
    const b = ctx.__hit[M.sel], pts = b.pts;
    ctx.save(); ctx.lineWidth = Math.max(1.5, 2 * U); ctx.setLineDash([8 * U, 6 * U]); ctx.strokeStyle = '#fff'; ctx.shadowColor = 'rgba(0,0,0,.8)'; ctx.shadowBlur = 4;
    ctx.beginPath(); ctx.moveTo(...pts[0]); ctx.lineTo(...pts[1]); ctx.lineTo(...pts[3]); ctx.lineTo(...pts[2]); ctx.closePath(); ctx.stroke(); ctx.restore();
  }
  ctx.restore();
  return ctx.__hit;
}

// ===================================================================== aperçu, vignettes de styles
const canvas = $('#mCanvas');
function fitCanvas() {
  const st = $('#mStage'), [w, h] = SIZES[M.format];
  const availW = st.clientWidth - 32, availH = st.clientHeight - 40;
  if (availW < 50 || availH < 50) return false;
  const k = Math.min(availW / w, availH / h), dpr = Math.min(1.5, window.devicePixelRatio || 1);
  const cw = Math.round(w * k), ch = Math.round(h * k);
  canvas.style.width = cw + 'px'; canvas.style.height = ch + 'px';
  const pw = Math.round(cw * dpr), ph = Math.round(ch * dpr);
  if (canvas.width !== pw || canvas.height !== ph) { canvas.width = pw; canvas.height = ph; }
  return true;
}
let raf = 0;
function draw() {
  cancelAnimationFrame(raf);
  raf = requestAnimationFrame(() => {
    const has = !!M.src || M.bg === 'other' && !!M.bgImg;
    canvas.hidden = !has; $('#mEmpty').hidden = has; $('#mHint').hidden = !has;
    if (!has || !fitCanvas()) return;
    M.hit = render(canvas.getContext('2d'), canvas.width, canvas.height, { preview: true });
    recordUndo(); runAudit();
    const warn = M.cut && M.upscale > 1.6;
    $('#mHint').textContent = warn
      ? `⚠ Image source petite : le sujet est agrandi ×${M.upscale.toFixed(1)} (peut manquer de netteté) — réduis-le ou prends une capture plus grande`
      : 'Clique un élément pour le choisir · glisse pour le déplacer · molette = taille · Maj + molette = rotation · double-clic = recentrer';
    $('#mHint').classList.toggle('warn', !!warn);
    syncSel();
  });
}
const thumbs = debounce(() => {
  const box = $('#mTemplates');
  const [w, h] = M.format === 'short' ? [108, 192] : [192, 108];
  TPL_ORDER.forEach(k => {
    let b = box.querySelector(`[data-t="${k}"]`);
    if (!b) {
      b = document.createElement('button'); b.className = 'mini-tpl'; b.dataset.t = k;
      b.innerHTML = `<canvas></canvas><span>${esc(TPL[k].name)}</span>`;
      b.title = TPL[k].name; b.onclick = () => setTpl(k);
      box.appendChild(b);
    }
    b.classList.toggle('on', k === M.tpl);
    const c = b.querySelector('canvas'); c.width = w * 2; c.height = h * 2;
    try { render(c.getContext('2d'), c.width, c.height, { tpl: k }); } catch (e) { K.errors.push('mini thumb ' + e.message); }
  });
  box.style.gridTemplateColumns = M.format === 'short' ? 'repeat(6, 1fr)' : 'repeat(3, 1fr)';
  box.classList.toggle('tall', M.format === 'short');
}, 220);
function refresh(all = true) { draw(); if (all) thumbs(); }

function setTpl(k) {
  M.tpl = k; M.c1 = ''; M.c2 = '';
  if (TPL[k].arrow && M.mark === 'none') { M.mark = 'fleche'; const sel = $('#mMark'); if (sel) sel.value = 'fleche'; }
  syncColors(); persist(); refresh();
}
function syncColors() {
  const t = TPL[M.tpl];
  const toHex = c => (/^#[0-9a-f]{6}$/i.test(c) ? c : '#ffffff');
  $('#mC1').value = toHex(M.c1 || t.t1[0]); $('#mC2').value = toHex(M.c2 || t.glow);
}

// ===================================================================== élément choisi : déplacer, taille, rotation
function select(el) { M.sel = el; draw(); }
function syncSel() {
  const box = $('#mSelBox'), el = M.sel;
  box.hidden = !el;
  if (!el) return;
  const p = M.pos[M.format][el];
  $('#mSelName').textContent = el === 'mark' ? (M.mark === 'cercle' ? 'Cercle' : 'Flèche') : EL_NAME[el];
  const rr = el === 'mark' ? 180 : 45; $('#mSelRot').min = -rr; $('#mSelRot').max = rr;
  $('#mSelMark').hidden = el !== 'mark';
  if (el === 'mark') $('#mSelColor').value = M.markColor || (/^#/.test(M.c2) ? M.c2 : '#ff2a2a');
  $('#mSelSize').value = Math.round(p.k * 100);
  $('#mSelRot').value = Math.round(p.rot);
  $('#mSelRotV').textContent = Math.round(p.rot) + '°';
}
$('#mSelSize').oninput = e => { if (!M.sel) return; M.pos[M.format][M.sel].k = +e.target.value / 100; interacting(); draw(); };
$('#mSelRot').oninput = e => { if (!M.sel) return; M.pos[M.format][M.sel].rot = +e.target.value; draw(); };
$('#mSelReset').onclick = () => { if (!M.sel) return; M.pos[M.format][M.sel] = { dx: 0, dy: 0, k: 1, rot: 0 }; draw(); };
$('#mResetAll').onclick = () => { M.pos[M.format] = freshPos(); draw(); };
$('#mSelNone').onclick = () => select(null);
$('#mSelFlip').onclick = () => { const p = M.pos[M.format].mark; p.rot = p.rot > 0 ? p.rot - 180 : p.rot + 180; draw(); };
$('#mSelColor').oninput = e => { M.markColor = e.target.value; draw(); };
$('#mMarkEdit').onclick = () => { if (M.mark === 'none') { M.mark = 'fleche'; $('#mMark').value = 'fleche'; } select('mark'); };

let drag = null;
function toCanvas(e) { const r = canvas.getBoundingClientRect(); return [(e.clientX - r.left) * canvas.width / r.width, (e.clientY - r.top) * canvas.height / r.height]; }
/** Point dans le cadre (tourné) d'un élément. */
function within(b, x, y) {
  if (!b) return false;
  const [p0, p1, p2] = b.pts, ux = p1[0] - p0[0], uy = p1[1] - p0[1], vx = p2[0] - p0[0], vy = p2[1] - p0[1];
  const qx = x - p0[0], qy = y - p0[1];
  const a = (qx * ux + qy * uy) / (ux * ux + uy * uy), c = (qx * vx + qy * vy) / (vx * vx + vy * vy);
  return a >= -0.02 && a <= 1.02 && c >= -0.04 && c <= 1.04;
}
function targetAt(x, y) {
  const order = M.textBehind ? ['badge', 'mark', 'sub', 'l2', 'l1'] : ['badge', 'mark', 'l2', 'l1', 'sub'];
  return order.find(el => within(M.hit[el], x, y)) || null;
}
canvas.addEventListener('pointerdown', e => {
  const [x, y] = toCanvas(e), tg = targetAt(x, y);
  M.sel = tg;
  if (!tg) { draw(); return; }
  const p = M.pos[M.format][tg];
  if (tg === 'mark' && p.ax == null && M.markAnchor) { p.ax = M.markAnchor.x; p.ay = M.markAnchor.y; }
  drag = { tg, x, y, dx: p.dx, dy: p.dy };
  canvas.setPointerCapture(e.pointerId); canvas.classList.add('dragging');
  draw();
});
canvas.addEventListener('pointermove', e => {
  const [x, y] = toCanvas(e);
  if (!drag) { canvas.style.cursor = targetAt(x, y) ? 'grab' : 'default'; return; }
  const p = M.pos[M.format][drag.tg];
  p.dx = drag.dx + (x - drag.x) / canvas.width; p.dy = drag.dy + (y - drag.y) / canvas.height;
  interacting(); draw();
});
const endDrag = () => { if (drag) { drag = null; canvas.classList.remove('dragging'); draw(); } };
canvas.addEventListener('pointerup', endDrag); canvas.addEventListener('pointercancel', endDrag);
canvas.addEventListener('wheel', e => {
  e.preventDefault();
  const [x, y] = toCanvas(e), tg = targetAt(x, y) || M.sel || 'sub';
  const p = M.pos[M.format][tg];
  if (e.shiftKey) p.rot = Math.max(-180, Math.min(180, p.rot + (e.deltaY < 0 ? 2 : -2)));
  else p.k = Math.max(0.2, Math.min(4, p.k * (e.deltaY < 0 ? 1.06 : 1 / 1.06)));
  M.sel = tg; interacting(); draw();
}, { passive: false });
canvas.addEventListener('dblclick', e => {
  const [x, y] = toCanvas(e), tg = targetAt(x, y);
  if (tg) M.pos[M.format][tg] = { dx: 0, dy: 0, k: 1, rot: 0 }; else M.pos[M.format] = freshPos();
  draw();
});
// clavier : flèches = déplacer, + / − = taille, Suppr = désélectionner
document.addEventListener('keydown', e => {
  if (K.S.tab !== 'mini' || !M.sel || e.target.closest('input, textarea, select') || !$('#modalLayer').hidden) return;
  const p = M.pos[M.format][M.sel], st = e.shiftKey ? 0.02 : 0.004;
  const map = { ArrowLeft: () => (p.dx -= st), ArrowRight: () => (p.dx += st), ArrowUp: () => (p.dy -= st), ArrowDown: () => (p.dy += st), '+': () => (p.k *= 1.05), '=': () => (p.k *= 1.05), '-': () => (p.k /= 1.05), Escape: () => (M.sel = null) };
  if (!map[e.key]) return;
  e.preventDefault(); map[e.key](); draw();
});
new ResizeObserver(() => { interacting(); draw(); }).observe($('#mStage'));
canvas.addEventListener('contextlost', () => { K.log('Mini-Maker : contexte graphique perdu (mémoire graphique saturée ?)'); clearCaches(); });
canvas.addEventListener('contextrestored', () => { clearCaches(); refresh(); });

// ===================================================================== contrôles
const bind = (sel, key, conv = v => v, evt = 'input') => {
  const el = $(sel);
  el.addEventListener(evt, () => { M[key] = conv(el.type === 'checkbox' ? el.checked : el.value); persist(); draw(); thumbs(); });
};
bind('#mL1', 'l1', v => v.toUpperCase()); bind('#mL2', 'l2', v => v.toUpperCase()); bind('#mBadge', 'badge');
bind('#mFont', 'font', v => { try { store?.setItem('leonida_mini_font', '1'); } catch {} return v; }, 'change');
bind('#mTextSize', 'textScale', v => +v / 100);
bind('#mC1', 'c1'); bind('#mC2', 'c2');
bind('#mSubScale', 'subScale', v => { interacting(); return +v / 100; });
bind('#mStroke', 'stroke', v => +v); bind('#mGlow', 'glow', v => +v);
bind('#mFlip', 'flip', v => !!v, 'change');
bind('#mBehind', 'textBehind', v => !!v, 'change');
bind('#mBgBlur', 'bgBlur', v => +v); bind('#mBgBright', 'bgBright', v => +v);
bind('#mContrast', 'contrast', v => +v / 100); bind('#mBokeh', 'bokeh', v => !!v, 'change'); bind('#mRim', 'rim', v => !!v, 'change');
bind('#mMark', 'mark', v => v, 'change'); bind('#mTitle', 'title');
$('#mBg').addEventListener('change', async e => {
  const v = e.target.value;
  if (v === 'other') {
    const f = await K.pickFiles('image', false);
    if (!f.length) { e.target.value = M.bg; return; }
    try { const r = await api('mini.open', { path: f[0] }); M.bgImg = await loadImage(r.url); }
    catch { e.target.value = M.bg; return; }
  }
  M.bg = v; refresh();
});
$('#mMode').addEventListener('change', e => { M.mode = e.target.value; persist(); if (M.path) quiet(cut()); });
$$('#mFormat button').forEach(b => (b.onclick = () => {
  M.format = b.dataset.v; $$('#mFormat button').forEach(x => x.classList.toggle('on', x === b));
  persist(); fxCache = { key: '' }; refresh();
}));
$('#mFontPick').onclick = async () => {
  const [p] = await api('dialog.files', { kind: 'font', multi: false, title: 'Choisis le fichier Pricedown (.otf / .ttf)' }); if (!p) return;
  try { await api('mini.fontPick', { path: p }); await detectFonts(); M.font = 'Pricedown GTA'; $('#mFont').value = M.font; draw(); } catch (e) { K.toast?.(e.message, 'error'); }
};
$('#mFontLink').onclick = () => quiet(api('app.open', { path: 'https://typodermicfonts.com/pricedown/' }));
function syncInputs() {
  $('#mL1').value = M.l1; $('#mL2').value = M.l2; $('#mBadge').value = M.badge;
  $('#mTextSize').value = Math.round(M.textScale * 100); $('#mSubScale').value = Math.round(M.subScale * 100);
  $('#mStroke').value = M.stroke; $('#mGlow').value = M.glow; $('#mFlip').checked = M.flip; $('#mBehind').checked = M.textBehind;
  $('#mBg').value = M.bg; $('#mBgBlur').value = M.bgBlur; $('#mBgBright').value = M.bgBright; $('#mMode').value = M.mode;
  $('#mContrast').value = Math.round(M.contrast * 100); $('#mBokeh').checked = M.bokeh; $('#mRim').checked = M.rim; $('#mMark').value = M.mark; $('#mTitle').value = M.title;
  $$('#mFormat button').forEach(x => x.classList.toggle('on', x.dataset.v === M.format));
  syncColors();
}

// ===================================================================== ouverture, détourage
let imgSeq = 0;
function loadImage(url) {
  return new Promise((res, rej) => {
    const im = new Image();
    im.onload = () => { im.__id = ++imgSeq; res(im); };
    im.onerror = () => rej(new Error('Image illisible'));
    im.src = url + (url.includes('?') ? '&' : '?') + 'v=' + Date.now();
  });
}
async function open(path) {
  if (!path) return;
  const r = await api('mini.open', { path });
  M.path = r.path; M.src = await loadImage(r.url); M.cut = null; M.cutPath = ''; M.clean = null; M.sel = null;
  $('#mRetouch').disabled = true; $('#mSaveCut').disabled = true;
  fxCache = { key: '' }; refresh();
  await cut();
}
async function cut() {
  if (!M.path) { toast('Ouvre d\'abord une image.', 'warn'); return; }
  if (M.busy) return;
  M.busy = true; $('#mBusy').hidden = false;
  try {
    const r = await api('mini.cut', { path: M.path, mode: M.mode });
    M.cut = await loadImage(r.cutUrl); M.cutAt = { x: r.x, y: r.y }; M.cutPath = r.cutPath; M.person = !!r.person; M.clean = null;
    if (r.srcUrl && (!M.src || M.src.width !== r.sw)) M.src = await loadImage(r.srcUrl);
    $('#mRetouch').disabled = false; $('#mSaveCut').disabled = false;
    fxCache = { key: '' }; refresh();
    toast(`✂️ ${r.person ? 'Personnage' : 'Sujet'} détouré en ${r.seconds} s`, 'mini');
  } catch (e) { void e; }
  finally { M.busy = false; $('#mBusy').hidden = true; }
}
async function choose() { const f = await K.pickFiles('image', false); if (f.length) quiet(open(f[0])); }
$('#mOpen').onclick = $('#mOpen2').onclick = choose;
$('#mCut').onclick = () => (M.path ? quiet(cut()) : choose());

// ===================================================================== CTR-Optimizer : 3 combos titre + concept
const ANGLE = { curiosite: '🔍 Curiosité / mystère', contraste: '⚖️ Contraste / avant-après', choc: '💥 Choc / enjeu fort' };
let lastCombos = [];
/** Applique un combo : texte (empilé sur 2 lignes), style, élément d'attention unique, texte devant / derrière. */
function applyCombo(c) {
  const words = (c.text || '').split(/\s+/).filter(Boolean);
  const cut = words.length > 2 ? Math.ceil(words.length / 2) : 1;
  M.l1 = words.slice(0, cut).join(' '); M.l2 = words.slice(cut).join(' ');
  M.title = c.title || M.title;
  if (TPL[c.style]) { M.tpl = c.style; M.c1 = ''; M.c2 = ''; }
  M.mark = c.element === 'fleche' || c.element === 'cercle' ? c.element : 'none';
  M.badge = c.element === 'badge' ? (c.badge || M.badge || 'GTA 6') : '';
  M.textBehind = !!c.behind;
  syncInputs(); refresh();
}
// ===================================================================== véhicules : menu en cascade par marque (5 max)
const VMAX = 5;
const norm = s => String(s ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, ' ').trim();
// sous-menu posé sur la page : jamais coupé ni décalé par les panneaux en verre
document.body.append($('#mVehModels'));
let vpFilter = 'all';
function vehicleCatalog() {
  if (vehicleCatalog.list && vehicleCatalog.n === (K.S.vehicles || []).length) return vehicleCatalog.list;
  const stars = (K.S.vehicles || []).map(v => ({ make: v.make || 'Sans marque', name: v.name, star: true }));
  // modèle de base = dernier mot commun à plusieurs versions remarquables d'une marque (ex. Progen Emerus)
  const count = {};
  stars.forEach(v => { const b = v.name.split(' ').pop(); const k = v.make + '|' + b; count[k] = (count[k] || 0) + 1; });
  const bases = Object.entries(count).filter(([k, n]) => n >= 2).map(([k]) => { const [make, name] = k.split('|'); return { make, name, star: false }; })
    .filter(b => !stars.some(s => s.make === b.make && s.name === b.name));
  const coll = new Intl.Collator('fr', { sensitivity: 'base', numeric: true });
  vehicleCatalog.n = (K.S.vehicles || []).length;
  return (vehicleCatalog.list = [...stars, ...bases].sort((a, b) => coll.compare(a.make, b.make) || coll.compare(a.name, b.name)));
}
const vkey = v => v.make + ' ' + v.name;
function vpVisible() {
  const q = norm($('#mVehSearch').value);
  return vehicleCatalog().filter(v => (vpFilter === 'all' || (vpFilter === 'star') === v.star) && (!q || norm(vkey(v)).includes(q)));
}
function vpRender() {
  $('#mVehCount').textContent = `${M.vehicles.length}/${VMAX}`;
  $('#mVehChips').innerHTML = M.vehicles.map(k => `<span class="chip on">${esc(k)} <button data-del="${esc(k)}">✕</button></span>`).join('');
  const brands = [...new Set(vpVisible().map(v => v.make))];
  $('#mVehMenu .vp-brands').innerHTML = brands.length ? brands.map(b => `<div class="vp-brand" data-make="${esc(b)}">${esc(b)} <span>›</span></div>`).join('') : '<div class="muted small">Aucun véhicule</div>';
}
function vpOpenModels(el) {
  const make = el.dataset.make, box = $('#mVehModels');
  $$('#mVehMenu .vp-brand').forEach(b => b.classList.toggle('on', b === el));
  box.innerHTML = vpVisible().filter(v => v.make === make).map(v => {
    const k = vkey(v), on = M.vehicles.includes(k), full = !on && M.vehicles.length >= VMAX;
    return `<label class="vp-model${full ? ' off' : ''}"><input type="checkbox" data-k="${esc(k)}" ${on ? 'checked' : ''} ${full ? 'disabled' : ''}> ${esc(v.name)}${v.star ? ' <span class="vp-star">★ Remarquable</span>' : ''}</label>`;
  }).join('');
  box.hidden = false;
  // sous-menu à droite si la place existe dans la fenêtre, sinon à gauche
  const r = el.getBoundingClientRect(), w = Math.min(320, innerWidth - 16);
  box.style.width = w + 'px';
  const right = r.right + w + 8 <= innerWidth || r.left - w - 8 < 0;
  box.style.left = (right ? r.right + 4 : r.left - w - 4) + 'px';
  box.style.top = Math.max(8, Math.min(r.top, innerHeight - Math.min(box.scrollHeight, innerHeight * 0.7) - 8)) + 'px';
}
$('#mVehOpen').onclick = () => { const mm = $('#mVehMenu'); mm.hidden = !mm.hidden; $('#mVehModels').hidden = true; vpRender(); };
$('#mVehSearch').oninput = () => { $('#mVehMenu').hidden = false; $('#mVehModels').hidden = true; vpRender(); };
$('#mVehMenu').addEventListener('mouseover', e => { const b = e.target.closest('.vp-brand'); if (b && !b.classList.contains('on')) vpOpenModels(b); });
$('#mVehMenu').addEventListener('click', e => { const b = e.target.closest('.vp-brand'); if (b) vpOpenModels(b); });
const vpChange = e => {
  const k = e.target.dataset.k; if (!k) return;
  if (e.target.checked && M.vehicles.length < VMAX) M.vehicles.push(k); else M.vehicles = M.vehicles.filter(x => x !== k);
  vpRender(); const on = $('#mVehMenu .vp-brand.on'); if (on) vpOpenModels(on);
};
$('#mVehModels').addEventListener('change', vpChange);
$('#mVehChips').onclick = e => { const k = e.target.dataset?.del; if (k) { M.vehicles = M.vehicles.filter(x => x !== k); vpRender(); } };
$$('#mVehPick .vp-filter button').forEach(b => (b.onclick = () => { vpFilter = b.dataset.f; $$('#mVehPick .vp-filter button').forEach(x => x.classList.toggle('on', x === b)); vpRender(); const on = $('#mVehMenu .vp-brand.on'); if (on) vpOpenModels(on); }));
document.addEventListener('pointerdown', e => { if (!e.target.closest('#mVehPick, #mVehModels')) { $('#mVehMenu').hidden = true; $('#mVehModels').hidden = true; } });

// ===================================================================== banque d'assets partagée (lecture publique + cache local)
const BANK_CAT = { vehicules: 'Véhicules', personnages: 'Personnages', armes: 'Armes', items: 'Items', interface_hud: 'HUD', effets_badges: 'Effets / badges' };
let bank = { items: [], cat: 'vehicules' };
async function bankLoad(refresh = false) {
  $('#mBankMsg').textContent = refresh ? 'Actualisation…' : '';
  try { const r = await api('bank.list', { refresh }); bank.items = r.items; $('#mBankMsg').textContent = r.error || (r.items.length ? '' : 'Banque vide pour l\'instant.'); }
  catch (e) { $('#mBankMsg').textContent = e.message; }
  bankRender();
}
function bankRender() {
  $('#mBankCats').innerHTML = Object.entries(BANK_CAT).map(([k, l]) => `<button class="pill glass-pill xs${k === bank.cat ? ' on' : ''}" data-cat="${k}">${l} <small>${bank.items.filter(i => i.category === k).length}</small></button>`).join('');
  const q = norm($('#mBankSearch').value);
  const list = bank.items.filter(i => i.category === bank.cat && (!q || norm(i.brand + ' ' + i.name).includes(q))).slice(0, 120);
  $('#mBankGrid').innerHTML = list.map(i => `<figure data-id="${esc(i.id)}" title="${esc(i.name)}">${i.thumb ? `<img loading="lazy" src="${esc(i.thumb)}" alt="">` : ''}<figcaption>${i.star ? '★ ' : ''}${esc(i.brand ? i.brand + ' ' + i.name : i.name)}</figcaption>
    <div class="bank-act"><button class="pill primary xs" data-as="sub">Sujet</button><button class="pill glass-pill xs" data-as="bg">Fond</button></div></figure>`).join('');
}
$('#mBankCats').onclick = e => { const b = e.target.closest('[data-cat]'); if (b) { bank.cat = b.dataset.cat; bankRender(); } };
$('#mBankSearch').oninput = () => bankRender();
$('#mBankRefresh').onclick = () => bankLoad(true);
$('#mBankGrid').onclick = async e => {
  const b = e.target.closest('[data-as]'), f = e.target.closest('figure'); if (!b || !f) return;
  try {
    const r = await api('bank.file', { id: f.dataset.id });
    if (b.dataset.as === 'sub') await open(r.path);
    else { M.bgImg = await loadImage(r.url); M.bg = 'other'; $('#mBg').value = 'other'; refresh(); }
  } catch (err) { toast(err.message, 'error'); }
};
K.on('bank.published', () => bankLoad(true));
$('#mExt').onclick = () => {
  const m = openModal(`<div class="mhead"><h2 class="gta-title">Extension navigateur</h2></div>
    <p>Elle récupère l'image d'un véhicule, d'une arme ou d'un item <b>en haute qualité</b> avec son <b>nom exact</b>, rangée par catégorie dans Téléchargements/Leonida Studio.</p>
    <ol class="small"><li>Clique « Télécharger l'extension » puis décompresse le zip.</li>
    <li>Ouvre la page des extensions : <code>chrome://extensions</code> (Chrome), <code>edge://extensions</code> (Edge), <code>brave://extensions</code> (Brave), <code>opera://extensions</code> (Opera).</li>
    <li>Active le « Mode développeur », clique « Charger l'extension non empaquetée » et choisis le dossier décompressé.</li>
    <li>Sur une page : clic sur l'icône Leonida, ou clic droit sur une image → « Leonida Studio : capturer cette image ».</li></ol>
    <p class="muted small">Mode Standard par défaut : tout reste sur ton PC. Mode Créateur : avec une clé admin (dans l'extension), l'asset passe par Leonida Studio ouvert sur ce PC et est publié dans la banque partagée.</p>
    <div class="mfoot"><button class="pill glass-pill" data-close>Fermer</button><button class="pill accent" id="extDl">⬇ Télécharger l'extension</button></div>`, 'ext');
  $('#extDl', m).onclick = async () => { try { const r = await api('ext.download'); toast('Extension enregistrée : ' + r.path, 'ok'); } catch {} };
};
bankLoad();

// Questionnaire express : image + contexte + 🔥, ou 4 questions (2 à 3 pré-réponses + « Autre… »)
$('#mCtr').onclick = async () => {
  if (!M.path) { toast('Ouvre d\'abord une image : l\'IA la regarde pour proposer les miniatures.', 'warn'); return; }
  let pre; try { pre = await api('mini.brief', analysisIds()); } catch { pre = { questions: [] }; }
  const m = openModal(`<div class="mhead"><h2 class="gta-title">Brief miniature</h2><p class="muted small">Image + contexte + 🔥 pour aller vite, ou réponds aux questions pour viser juste.</p></div>
    <div class="brief-ctx row"><input id="bCtx" placeholder="Contexte : de quoi parle la vidéo ?" value="${esc(M.title || '')}"><button class="pill primary" id="bFire">🔥 Feu</button></div>
    ${pre.questions.map(q => `<div class="brief-q" data-q="${q.id}"><b>${esc(q.label)}</b><div class="row wrap">${q.options.map(o => `<button class="pill glass-pill xs" data-opt="${esc(o)}">${esc(o)}</button>`).join('')}<button class="pill glass-pill xs" data-other>Autre…</button></div>
      <textarea hidden rows="2" placeholder="Explique exactement : le sujet, l'enjeu, le moment clé ou la mise en scène voulue"></textarea></div>`).join('')}
    <textarea id="bMore" rows="2" placeholder="Précisions globales (facultatif)"></textarea>
    <div class="mfoot"><button class="pill glass-pill" data-close>Annuler</button><button class="pill accent" id="bGo">🎯 Générer les 10 miniatures</button></div>`, 'brief');
  $$('.brief-q', m).forEach(q => q.addEventListener('click', e => {
    const b = e.target.closest('button'); if (!b) return;
    $$('button', q).forEach(x => x.classList.toggle('on', x === b));
    const ta = $('textarea', q); ta.hidden = !b.hasAttribute('data-other'); if (!ta.hidden) ta.focus();
  }));
  const brief = withAnswers => {
    const lines = [];
    if ($('#bCtx', m).value.trim()) lines.push('Contexte : ' + $('#bCtx', m).value.trim());
    if (withAnswers) $$('.brief-q', m).forEach(q => {
      const on = $('button.on', q), ta = $('textarea', q);
      const v = on && on.hasAttribute('data-other') ? ta.value.trim() : on ? on.dataset.opt : '';
      if (v) lines.push(`${$('b', q).textContent} : ${v}`);
    });
    if ($('#bMore', m).value.trim()) lines.push('Précisions : ' + $('#bMore', m).value.trim());
    return lines.join('\n');
  };
  const go = withAnswers => { const b = brief(withAnswers); M.title = M.title || $('#bCtx', m).value.trim(); closeModal(); runCtr(b); };
  $('#bFire', m).onclick = () => go(false);
  $('#bGo', m).onclick = () => go(true);
};
async function runCtr(brief) {
  const btn = $('#mCtr'); btn.disabled = true; btn.textContent = '🎯 L\'IA réfléchit…';
  try {
    lastCombos = await api('mini.ctr', { path: M.path, format: M.format, lang: 'fr', context: M.title, brief, vehicles: M.vehicles, ...analysisIds() });
    const m = openModal(`<div class="mhead"><h2 class="gta-title">CTR-Optimizer</h2><p class="muted small">10 types de miniatures notés de 7 à 10 (lisibilité mobile, contraste, synergie titre, hook) · tirés de l'analyse de la vidéo · accroche de 0 à ${M.format === 'short' ? 3 : 4} mots qui ne répète jamais le titre</p></div>
      <div class="ctr-grid">${lastCombos.map((c, i) => `<div class="ctr-card">
        <span class="ctr-angle">${esc(c.typeName || ANGLE[c.angle] || c.angle)} · <b>${(+c.score || 0).toFixed(1)}/10</b></span>
        <canvas data-i="${i}"></canvas>
        <div class="ctr-title">${esc(c.title)}</div>
        <div class="ctr-text">${esc(c.text || '(sans texte)')}</div>
        ${c.scores ? `<div class="muted small">Lisibilité ${c.scores.lisibilite} · Contraste ${c.scores.contraste} · Synergie ${c.scores.synergie} · Hook ${c.scores.hook}</div>` : ''}
        <div class="ctr-concept">${esc(c.concept)} · ${esc({ fleche: 'flèche 3D', cercle: 'cercle de focus', badge: 'badge « ' + (c.badge || '') + ' »' }[c.element])} · style ${esc(TPL[c.style] ? TPL[c.style].name : c.style)}</div>
        <div class="row"><button class="pill primary xs" data-apply="${i}">Appliquer</button><button class="pill glass-pill xs" data-copy="${i}">Copier le titre</button></div>
      </div>`).join('')}</div>
      <div class="mfoot"><button class="pill glass-pill" data-close>Fermer</button><button class="pill accent" id="ctrAB">🅰🅱 Exporter les 3 meilleures (A/B)</button></div>`, 'wide');
    const saved = snapshot();
    $$('canvas[data-i]', m).forEach(c => {
      const [w, h] = M.format === 'short' ? [270, 480] : [480, 270];
      c.width = w; c.height = h;
      restore(saved); applyComboQuiet(lastCombos[+c.dataset.i]);
      render(c.getContext('2d'), w, h, {});
    });
    restore(saved); syncInputs(); draw();
    $$('[data-apply]', m).forEach(b => (b.onclick = () => { applyCombo(lastCombos[+b.dataset.apply]); closeModal(); toast('Combo appliqué', 'mini'); }));
    $$('[data-copy]', m).forEach(b => (b.onclick = () => { navigator.clipboard?.writeText(lastCombos[+b.dataset.copy].title); toast('Titre copié', 'mini'); }));
    $('#ctrAB', m).onclick = () => { closeModal(); exportAB(lastCombos.slice(0, 3)); };
  } catch {}
  finally { btn.disabled = false; btn.textContent = '🎯 CTR'; }
}
/** Clip (Montage véhicules) ou rush (Montage auto) sélectionné : le CTR part de son analyse. */
function analysisIds() {
  const S = K.S, o = {};
  if (S.video?.sel) o.clipId = S.video.sel;
  if (S.auto?.detail?.id) o.rushId = S.auto.detail.id;
  return o;
}
function applyComboQuiet(c) {
  const words = (c.text || '').split(/\s+/).filter(Boolean), cut = words.length > 2 ? Math.ceil(words.length / 2) : 1;
  M.l1 = words.slice(0, cut).join(' '); M.l2 = words.slice(cut).join(' ');
  if (TPL[c.style]) { M.tpl = c.style; M.c1 = ''; M.c2 = ''; }
  M.mark = c.element === 'fleche' || c.element === 'cercle' ? c.element : 'none';
  M.badge = c.element === 'badge' ? (c.badge || 'GTA 6') : ''; M.textBehind = !!c.behind;
}

// ===================================================================== état complet : annuler / rétablir (Ctrl+Z, Ctrl+Y), variations
const STYLE_KEYS = ['tpl', 'l1', 'l2', 'badge', 'font', 'textScale', 'c1', 'c2', 'textBehind', 'subScale', 'stroke', 'glow', 'flip', 'bg', 'bgBlur', 'bgBright', 'contrast', 'bokeh', 'rim', 'mark', 'markColor', 'title', 'format'];
function snapshot() { const o = {}; STYLE_KEYS.forEach(k => (o[k] = M[k])); o.pos = JSON.parse(JSON.stringify(M.pos)); o.custom = TPL.custom ? { ...TPL.custom } : null; return o; }
function restore(o) { STYLE_KEYS.forEach(k => (M[k] = o[k])); M.pos = JSON.parse(JSON.stringify(o.pos)); if (o.custom) TPL.custom = o.custom; }
const undo = [], redo = [];
let lastSnap = '';
const recordUndo = debounce(() => {
  const s = JSON.stringify(snapshot());
  if (s === lastSnap) return;
  if (lastSnap) { undo.push(lastSnap); if (undo.length > 60) undo.shift(); redo.length = 0; }
  lastSnap = s;
}, 350);
function stepUndo(back) {
  const from = back ? undo : redo, to = back ? redo : undo;
  if (!from.length) return;
  to.push(lastSnap); lastSnap = from.pop();
  restore(JSON.parse(lastSnap)); syncInputs(); refresh();
  toast(back ? '↶ Annulé' : '↷ Rétabli', 'mini');
}
document.addEventListener('keydown', e => {
  if (K.S.tab !== 'mini' || !$('#modalLayer').hidden || e.target.closest('input[type=text], textarea')) return;
  if (e.ctrlKey && !e.shiftKey && e.key.toLowerCase() === 'z') { e.preventDefault(); stepUndo(true); }
  else if (e.ctrlKey && (e.key.toLowerCase() === 'y' || (e.shiftKey && e.key.toLowerCase() === 'z'))) { e.preventDefault(); stepUndo(false); }
});

/** 6 variations / remix : styles, couleurs, élément d'attention, texte devant / derrière, miroir. */
$('#mVariants').onclick = () => {
  if (!M.src) { toast('Ouvre d\'abord une image.', 'warn'); return; }
  const base = snapshot(), r = rand(Date.now() % 100000 + 7), pick = a => a[Math.floor(r() * a.length)];
  const hues = ['#ff2e88', '#2fe6ff', '#ffd23f', '#7cff6b', '#b66bff', '#ff7a1a', '#ffffff'];
  const vars = Array.from({ length: 6 }, (_, i) => {
    const v = JSON.parse(JSON.stringify(base));
    v.tpl = TPL_ORDER[(TPL_ORDER.indexOf(base.tpl) + 1 + i) % TPL_ORDER.length];
    v.c1 = i % 2 ? pick(['#fff36b', '#ffffff', '#7cffea', '#ffb347']) : ''; v.c2 = i % 3 === 0 ? '' : pick(hues);
    v.mark = pick(['none', 'fleche', 'cercle', base.mark]); v.textBehind = r() < 0.35; v.flip = r() < 0.3 ? !base.flip : base.flip;
    v.bokeh = r() < 0.5; v.glow = Math.round(20 + r() * 50); v.rim = true;
    return v;
  });
  const [w, h] = M.format === 'short' ? [216, 384] : [384, 216];
  const m = openModal(`<div class="mhead"><h2 class="gta-title">6 variations</h2><p class="muted small">Clique celle qui te plaît (Ctrl+Z pour revenir).</p></div>
    <div class="var-grid ${M.format === 'short' ? 'tall' : ''}">${vars.map((_, i) => `<canvas data-v="${i}" width="${w * 2}" height="${h * 2}"></canvas>`).join('')}</div>
    <div class="mfoot"><button class="pill glass-pill" data-close>Fermer</button></div>`, 'wide');
  $$('canvas[data-v]', m).forEach(c => { restore(vars[+c.dataset.v]); render(c.getContext('2d'), c.width, c.height, {}); });
  restore(base);
  $$('canvas[data-v]', m).forEach(c => (c.onclick = () => { restore(vars[+c.dataset.v]); closeModal(); syncInputs(); refresh(); }));
};

// ===================================================================== styles infinis : phrase libre ou miniature de référence
async function aiStyle(args) {
  try {
    const st = await api('mini.style', args);
    customTemplate(st); M.tpl = 'custom'; M.c1 = ''; M.c2 = '';
    syncInputs(); refresh();
    toast(`🎨 Style « ${TPL.custom.name} » créé`, 'ok');
  } catch {}
}
$('#mStylePrompt').onclick = () => {
  const m = openModal(`<div class="mhead"><h2 class="gta-title">Style par prompt</h2></div>
    <textarea id="spTxt" rows="3" placeholder="ex. coucher de soleil rose et violet, néons cyan, ambiance rétro années 80, gros contraste"></textarea>
    <div class="mfoot"><button class="pill glass-pill" data-close>Annuler</button><button class="pill primary" id="spOk">Créer le style</button></div>`);
  $('#spOk', m).onclick = () => { const v = $('#spTxt', m).value.trim(); if (!v) return; closeModal(); aiStyle({ prompt: v }); };
};
$('#mStyleRef').onclick = async () => { const f = await K.pickFiles('image', false); if (f.length) aiStyle({ refPath: f[0] }); };

// ===================================================================== pipette
async function eyedrop(key) {
  if (!window.EyeDropper) { toast('Pipette indisponible ici.', 'warn'); return; }
  try { const r = await new window.EyeDropper().open(); M[key] = r.sRGBHex; syncColors(); refresh(); } catch {}
}
$('#mPick1').onclick = () => eyedrop('c1');
$('#mPick2').onclick = () => eyedrop('c2');

// ===================================================================== décliner dans l'autre format (16:9 ↔ 9:16)
$('#mDecline').onclick = () => {
  const from = M.format, to = from === 'short' ? 'youtube' : 'short', P = M.pos[from];
  // tailles et rotations gardées ; sujet recentré, texte empilé / repositionné par la mise en page de l'autre format
  M.pos[to] = Object.fromEntries(EL.map(e => [e, { dx: 0, dy: 0, k: P[e].k, rot: e === 'sub' ? P[e].rot : 0 }]));
  if (to === 'short' && !M.bokeh && M.bg !== 'none') M.bokeh = true;   // fond bokeh : remplit la hauteur du 9:16
  M.format = to; fxCache = { key: '' };
  syncInputs(); refresh();
  toast(`⇄ Décliné en ${to === 'short' ? 'Short 9:16' : 'YouTube 16:9'}`, 'mini');
};

// ===================================================================== audit CTR (/10) et zones mortes
const POWER = ['SECRET', 'CACHÉ', 'CACHE', 'RARE', 'INTROUVABLE', 'UNIQUE', 'INCROYABLE', 'JAMAIS', 'ENFIN', 'ATTENTION', 'NOUVEAU', 'GRATUIT', 'IMPOSSIBLE', 'RECORD', 'VS', 'AVANT', 'APRÈS', 'HIDDEN', 'NEVER', 'ONLY', 'NEW', 'FREE', '?', '!', 'TOP', '1'];
const lum = hex => { const c = hexToRgb(hex) || [255, 255, 255]; const f = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2]); };
const overlaps = (a, b) => a && b && a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;
function audit() {
  if (!M.src) return null;
  const fmt = M.format, [W, H] = fmt === 'short' ? [270, 480] : [480, 270], t = TPL[M.tpl];
  const c = cv(W, H), g = c.getContext('2d', { willReadFrequently: true });
  const U = Math.min(W, H) / 720, L = layout(fmt, !!M.cut);
  const hit = render(g, W, H, {});
  const words = [M.l1, M.l2].join(' ').split(/\s+/).filter(Boolean);
  const res = { parts: [], warn: [] };
  // 1. lisibilité mobile en 1 s : taille du texte et nombre de mots
  const th = hit.l1 ? hit.l1.h / H : 0;
  let s1 = words.length === 0 ? 2.0 : Math.min(1.5, Math.max(0, (th - 0.07) / 0.13) * 1.5) + (words.length <= 3 ? 1 : words.length === 4 ? 0.7 : 0.3);
  if (words.length > (fmt === 'short' ? 3 : 4)) res.warn.push({ t: `Trop de mots (${words.length}) : ${fmt === 'short' ? '3' : '4'} au plus`, fix: null });
  if (words.length && th < 0.12) res.warn.push({ t: 'Texte trop petit pour un téléphone', fix: 'bigger' });
  res.parts.push(['Lisibilité 1 s', Math.min(2.5, s1)]);
  // 2. contraste texte / fond sous le texte
  let s2 = 1.6;
  if (hit.l1) {
    const bg = backgroundLayer(W, H, fmt, M.tpl, t, U, L), bgc = bg.getContext('2d', { willReadFrequently: true });
    const b = hit.l1, d = bgc.getImageData(Math.max(0, b.x | 0), Math.max(0, b.y | 0), Math.max(1, Math.min(W - b.x, b.w) | 0), Math.max(1, Math.min(H - b.y, b.h) | 0)).data;
    let sum = 0, n = 0; for (let i = 0; i < d.length; i += 16) { sum += 0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]; n++; }
    const bgL = lum('#' + [0, 0, 0].map(() => Math.round(sum / n).toString(16).padStart(2, '0')).join(''));
    const txt = /^#/.test(M.c1) ? M.c1 : t.t1[0], tl = lum(/^#/.test(txt) ? txt : '#ffffff');
    const ratio = (Math.max(tl, bgL) + 0.05) / (Math.min(tl, bgL) + 0.05);
    s2 = Math.min(2.0, Math.max(0, (ratio - 1.5) / 3) * 2) + (t.tStroke ? 0.5 : 0);
    if (ratio < 3) res.warn.push({ t: `Contraste faible (${ratio.toFixed(1)}:1)`, fix: 'contrast' });
  }
  res.parts.push(['Contraste', Math.min(2.5, s2)]);
  // 3. synergie titre / miniature : la miniature complète le titre, elle ne le répète pas
  let s3 = 1.25;
  if (M.title.trim()) {
    const norm = w => w.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().replace(/[^a-z0-9]/g, '');
    const tw = new Set(M.title.split(/\s+/).map(norm).filter(w => w.length > 2 && !['gta', 'dans', 'les', 'des', 'the'].includes(w)));
    const shared = words.map(norm).filter(w => tw.has(w)).length;
    s3 = words.length ? 2.5 * (1 - shared / words.length) : 1.8;
    if (shared) res.warn.push({ t: `La miniature répète ${shared} mot(s) du titre`, fix: null });
  } else res.warn.push({ t: 'Écris le titre de la vidéo pour vérifier la synergie', fix: null });
  res.parts.push(['Synergie titre', s3]);
  // 4. force du hook : sujet assez grand, mots forts, 1 seul élément d'attention
  const subA = hit.sub ? (hit.sub.w * hit.sub.h) / (W * H) : 0;
  const power = words.some(w => POWER.includes(w.toUpperCase()) || /\d/.test(w)) || /[?!]/.test(M.l1 + M.l2);
  const attention = (M.mark !== 'none' ? 1 : 0) + (M.badge ? 1 : 0);
  let s4 = Math.min(1, subA / 0.22) + (power ? 0.75 : 0.2) + (attention === 1 ? 0.75 : attention === 0 ? 0.35 : 0.3);
  if (attention > 1) res.warn.push({ t: 'Règle des 3 éléments : garde un seul élément d\'attention (flèche, cercle OU badge)', fix: 'one' });
  if (subA < 0.15 && M.cut) res.warn.push({ t: 'Sujet trop petit', fix: 'subject' });
  res.parts.push(['Force du hook', Math.min(2.5, s4)]);
  // zones mortes
  const zones = safeZones(fmt, W, H);
  for (const el of ['l1', 'l2', 'badge', 'mark']) if (hit[el] && zones.some(z => overlaps(hit[el], z))) res.warn.unshift({ t: `${EL_NAME[el]} dans une zone morte`, fix: 'safe' });
  free(c);
  res.score = res.parts.reduce((a, p) => a + p[1], 0);
  return res;
}
const FIX = {
  safe: () => {   // sortir les éléments des zones mortes
    const [W, H] = SIZES[M.format];
    for (const el of ['l1', 'l2', 'badge', 'mark']) {
      const b = M.hit[el]; if (!b) continue;
      const k = canvas.width / W, zones = safeZones(M.format, canvas.width, canvas.height);
      for (const z of zones) if (overlaps(b, z)) { M.pos[M.format][el].dy -= ((b.y + b.h) - z.y) / canvas.height + 0.02; if (M.format === 'short' && z.label === 'Boutons') M.pos[M.format][el].dx -= ((b.x + b.w) - z.x) / canvas.width + 0.02; }
      void k; void H;
    }
  },
  bigger: () => { M.textScale = Math.min(1.5, M.textScale * 1.15); },
  contrast: () => { M.bgBright = Math.max(45, M.bgBright - 18); M.contrast = Math.min(1.5, M.contrast + 0.1); M.c1 = M.c1 || '#ffffff'; },
  one: () => { if (M.mark !== 'none') M.badge = ''; },
  subject: () => { M.subScale = Math.min(1.8, M.subScale * 1.2); },
};
const FIX_LABEL = { safe: 'Déplacer', bigger: 'Agrandir', contrast: 'Renforcer', one: 'Garder 1', subject: 'Agrandir' };
const runAudit = debounce(() => {
  const r = audit();
  if (!r) { $('#mAuditScore').textContent = '–/10'; $('#mAuditBars').innerHTML = ''; $('#mAuditWarn').innerHTML = ''; return; }
  const sc = $('#mAuditScore'); sc.textContent = `${r.score.toFixed(1)}/10`; sc.className = 'audit-score ' + (r.score >= 7.5 ? 'good' : r.score >= 5 ? 'mid' : 'bad');
  $('#mAuditBars').innerHTML = r.parts.map(([n, v]) => `<span>${esc(n)}</span><i><b style="width:${(v / 2.5) * 100}%;background-position:${(v / 2.5) * 100}% 0"></b></i><span>${v.toFixed(1)}</span>`).join('');
  const seen = new Set(), fixes = [];
  $('#mAuditWarn').innerHTML = r.warn.filter(w => !seen.has(w.t) && seen.add(w.t)).slice(0, 4).map((w, i) => { fixes[i] = w.fix; return `<div class="w"><span>⚠ ${esc(w.t)}</span>${w.fix ? `<button class="pill glass-pill xs" data-fx="${i}">${FIX_LABEL[w.fix]}</button>` : ''}</div>`; }).join('');
  $$('#mAuditWarn [data-fx]').forEach(b => (b.onclick = () => { FIX[fixes[+b.dataset.fx]](); syncInputs(); refresh(); }));
}, 450);
$('#mSafe').onchange = e => { M.safe = e.target.checked; draw(); };

// ===================================================================== simulateur : flux YouTube PC et grille Shorts mobile
$('#mSim').onclick = () => {
  if (!M.src) return;
  const saved = M.format;
  const m = openModal(`<div class="mhead"><h2 class="gta-title">Simulateur</h2><p class="muted small">Ta miniature en vrai, à la taille où on la voit dans le fil.</p></div>
    <div class="seg-toggle sim-tabs" id="simTab"><button data-v="yt" class="on">YouTube PC</button><button data-v="sh">Shorts mobile</button></div>
    <div id="simBody"></div>
    <div class="mfoot"><button class="pill glass-pill" data-close>Fermer</button></div>`, 'wide');
  const shot = (fmt, w, h) => { const c = cv(w, h); M.format = fmt; render(c.getContext('2d'), w, h, {}); M.format = saved; return c; };
  const show = v => {
    const body = $('#simBody', m);
    if (v === 'yt') {
      body.innerHTML = `<div class="sim-yt">${[0, 1, 2, 3, 4, 5, 6, 7].map(i => i === 1 ? `<div class="card"><div class="th" id="simMine"><span class="dur">12:47</span></div><div class="meta"><div class="av"></div><div><div class="tt">${esc(M.title || [M.l1, M.l2].join(' ') || 'Titre de ta vidéo')}</div><div class="ch">Ta chaîne · 12 k vues · il y a 2 heures</div></div></div></div>`
        : `<div class="card ph"><div class="th"></div><div class="meta"><div class="av"></div><div><div class="tt">placeholder title text here</div><div class="ch">channel</div></div></div></div>`).join('')}</div>`;
      $('#simMine', m).prepend(shot('youtube', 640, 360));
    } else {
      body.innerHTML = `<div class="sim-sh"><div class="sim-phone">${[0, 1, 2, 3].map(i => i === 0 ? `<div class="th" id="simMineS"><span class="vw">48 k vues</span></div>` : '<div class="th ph"></div>').join('')}</div></div>`;
      $('#simMineS', m).prepend(shot('short', 270, 480));
    }
  };
  $$('#simTab button', m).forEach(b => (b.onclick = () => { $$('#simTab button', m).forEach(x => x.classList.toggle('on', x === b)); show(b.dataset.v); }));
  show(M.format === 'short' ? 'sh' : 'yt');
  if (M.format === 'short') $$('#simTab button', m).forEach(x => x.classList.toggle('on', x.dataset.v === 'sh'));
};

// ===================================================================== export A/B : principale + 2 variantes pour YouTube Studio
async function exportAB(combos) {
  if (!M.src) { toast('Ouvre d\'abord une image.', 'warn'); return; }
  const base = snapshot(), fmt = M.format, res = [];
  const variants = combos && combos.length >= 3 ? combos.slice(0, 3).map(c => () => applyComboQuiet(c))
    : [() => {}, () => { M.tpl = TPL_ORDER[(TPL_ORDER.indexOf(base.tpl) + 2) % TPL_ORDER.length]; M.c1 = ''; M.c2 = ''; M.textBehind = !base.textBehind; },
       () => { M.tpl = TPL_ORDER[(TPL_ORDER.indexOf(base.tpl) + 4) % TPL_ORDER.length]; M.c1 = ''; M.c2 = ''; M.mark = base.mark === 'none' ? 'fleche' : 'none'; M.flip = !base.flip; }];
  try {
    await document.fonts.ready;
    for (let i = 0; i < 3; i++) {
      restore(base); variants[i]();
      const [w, h] = SIZES[fmt], c = cv(w, h);
      render(c.getContext('2d'), w, h, { format: fmt });
      const data = jpegUnder(c, 1.95 * 1024 * 1024); free(c);
      const name = ([base.l1, base.l2].filter(Boolean).join(' ').trim() || 'miniature') + ` - test ${'ABC'[i]}`;
      res.push(await api('mini.save', { data, kind: fmt, name }));
    }
    toast(`🅰🅱 3 miniatures pour le test A/B enregistrées (${res.map(r => r.kb + ' Ko').join(', ')})`, 'ok');
    M.lastDir = res[res.length - 1].dir;
  } catch {}
  finally { restore(base); syncInputs(); refresh(); }
}
$('#mExportAB').onclick = () => exportAB(lastCombos);

// ===================================================================== export
function jpegUnder(c, maxBytes) {
  let q = 0.95, data = c.toDataURL('image/jpeg', q);
  while (data.length * 0.75 > maxBytes && q > 0.55) { q -= 0.05; data = c.toDataURL('image/jpeg', q); }
  return data;
}
async function exportFmt(fmt) {
  const [w, h] = SIZES[fmt], c = cv(w, h);
  const saved = fxCache; fxCache = { key: '' };
  render(c.getContext('2d'), w, h, { format: fmt });
  fxCache = saved;
  const name = [M.l1, M.l2].filter(Boolean).join(' ').trim() || 'miniature';
  const data = jpegUnder(c, 1.95 * 1024 * 1024); free(c);
  return api('mini.save', { data, kind: fmt, name: `${name} - ${fmt === 'short' ? 'Short' : 'YouTube'}` });
}
async function doExport(fmts) {
  if (!M.src) { toast('Ouvre d\'abord une image.', 'warn'); return; }
  try {
    await document.fonts.ready;
    const res = [];
    for (const f of fmts) res.push(await exportFmt(f));
    toast(`💾 ${res.length > 1 ? 'Miniatures enregistrées' : 'Miniature enregistrée'} (${res.map(r => r.kb + ' Ko').join(', ')})`, 'ok');
    M.lastDir = res[res.length - 1].dir;
  } catch {}
}
$('#mExport').onclick = () => doExport([M.format]);
$('#mExportYt').onclick = () => doExport(['youtube']);
$('#mExportSh').onclick = () => doExport(['short']);
$('#mExportBoth').onclick = () => doExport(['youtube', 'short']);
$('#mFolder').onclick = () => quiet(api('mini.openFolder', { dir: M.lastDir || '' }));
$('#mSaveCut').onclick = async () => {
  if (!M.cut) return;
  const c = cv(M.cut.width, M.cut.height); c.getContext('2d').drawImage(M.cut, 0, 0);
  try { const r = await api('mini.save', { data: c.toDataURL('image/png'), kind: 'cut', name: (M.l1 || 'sujet') + ' - détouré' }); toast('💾 Détourage enregistré : ' + r.file, 'ok'); M.lastDir = r.dir; } catch {}
};

// ===================================================================== retouche du détourage (gomme / restaurer)
$('#mRetouch').onclick = () => openRetouch();
function openRetouch() {
  if (!M.cut || !M.src) return;
  const sw = M.src.width, sh = M.src.height;
  const mask = cv(sw, sh), mg = mask.getContext('2d');
  mg.drawImage(M.cut, M.cutAt.x, M.cutAt.y);
  const undo = [];
  const m = openModal(`<div class="mhead"><h2 class="gta-title">Retoucher le détourage</h2></div>
    <div class="retouch-stage" id="rtStage"><canvas id="rtCanvas"></canvas><div class="retouch-cursor erase" id="rtCur"></div></div>
    <div class="retouch-tools">
      <div class="seg-toggle" id="rtMode"><button data-v="erase" class="on">🧽 Gomme</button><button data-v="restore">🖌 Restaurer</button></div>
      <label>Taille <input type="range" id="rtSize" min="4" max="200" value="40"></label>
      <label>Douceur <input type="range" id="rtSoft" min="0" max="100" value="35"></label>
      <label><input type="checkbox" id="rtGhost" checked> Voir l'image d'origine</label>
      <button class="pill glass-pill" id="rtUndo">↶ Annuler</button>
    </div>
    <div class="mfoot"><button class="pill glass-pill" data-close>Fermer sans garder</button><button class="pill primary" id="rtOk">✔ Garder la retouche</button></div>`, 'retouch');
  const view = $('#rtCanvas', m), vg = view.getContext('2d'), stage = $('#rtStage', m), cur = $('#rtCur', m);
  let mode = 'erase', k = 1;
  const fit = () => {
    const aw = Math.min(stage.clientWidth || 1000, 1100), ah = Math.max(220, Math.min(window.innerHeight * 0.92 - 230, 760));
    k = Math.min(aw / sw, ah / sh, 1.5);
    view.width = Math.round(sw * k); view.height = Math.round(sh * k);
    paint();
  };
  const tmp = cv(1, 1);
  function paint() {
    const w = view.width, h = view.height;
    vg.clearRect(0, 0, w, h);
    if ($('#rtGhost', m).checked) { vg.globalAlpha = 0.28; vg.drawImage(M.src, 0, 0, w, h); vg.globalAlpha = 1; }
    tmp.width = w; tmp.height = h; const tg = tmp.getContext('2d');
    tg.drawImage(M.src, 0, 0, w, h); tg.globalCompositeOperation = 'destination-in'; tg.drawImage(mask, 0, 0, w, h); tg.globalCompositeOperation = 'source-over';
    vg.drawImage(tmp, 0, 0);
  }
  const brushR = () => +$('#rtSize', m).value / 2 / k;
  function dab(x, y) {
    const r = brushR(), soft = +$('#rtSoft', m).value / 100;
    const g = mg.createRadialGradient(x, y, r * (1 - soft) * 0.98, x, y, r);
    g.addColorStop(0, 'rgba(255,255,255,1)'); g.addColorStop(1, 'rgba(255,255,255,0)');
    mg.globalCompositeOperation = mode === 'erase' ? 'destination-out' : 'source-over';
    mg.fillStyle = g; mg.beginPath(); mg.arc(x, y, r, 0, 6.283); mg.fill();
    mg.globalCompositeOperation = 'source-over';
  }
  let down = null;
  const pt = e => { const r = view.getBoundingClientRect(); return [(e.clientX - r.left) / k * (view.width / r.width), (e.clientY - r.top) / k * (view.height / r.height)]; };
  const moveCur = e => {
    const r = stage.getBoundingClientRect(), d = +$('#rtSize', m).value * (view.getBoundingClientRect().width / view.width);
    cur.style.transform = `translate(${e.clientX - r.left - d / 2}px, ${e.clientY - r.top - d / 2}px)`; cur.style.width = cur.style.height = d + 'px'; cur.style.opacity = 1;
  };
  view.addEventListener('pointerdown', e => {
    const c = cv(sw, sh); c.getContext('2d').drawImage(mask, 0, 0); undo.push(c); if (undo.length > 15) undo.shift();
    down = pt(e); dab(...down); paint(); view.setPointerCapture(e.pointerId);
  });
  view.addEventListener('pointermove', e => {
    moveCur(e); if (!down) return;
    const p = pt(e), d = Math.hypot(p[0] - down[0], p[1] - down[1]), step = Math.max(1, brushR() / 4), n = Math.ceil(d / step);
    for (let i = 1; i <= n; i++) dab(down[0] + ((p[0] - down[0]) * i) / n, down[1] + ((p[1] - down[1]) * i) / n);
    down = p; paint();
  });
  view.addEventListener('pointerup', () => (down = null));
  view.addEventListener('pointerleave', () => (cur.style.opacity = 0));
  $$('#rtMode button', m).forEach(b => (b.onclick = () => { mode = b.dataset.v; $$('#rtMode button', m).forEach(x => x.classList.toggle('on', x === b)); cur.className = 'retouch-cursor ' + mode; }));
  $('#rtGhost', m).onchange = paint;
  $('#rtUndo', m).onclick = () => { const c = undo.pop(); if (c) { mg.clearRect(0, 0, sw, sh); mg.drawImage(c, 0, 0); paint(); } };
  $('#rtOk', m).onclick = () => {
    // sujet = image d'origine × masque, avec les couleurs de bord nettoyées du détourage automatique
    const full = cv(sw, sh), fg = full.getContext('2d');
    fg.drawImage(M.src, 0, 0); fg.globalCompositeOperation = 'destination-in'; fg.drawImage(mask, 0, 0);
    fg.globalCompositeOperation = 'source-atop'; fg.drawImage(M.cut, M.cutAt.x, M.cutAt.y); fg.globalCompositeOperation = 'source-over';
    const d = fg.getImageData(0, 0, sw, sh).data;
    let x0 = sw, y0 = sh, x1 = -1, y1 = -1;
    for (let y = 0; y < sh; y++) for (let x = 0; x < sw; x++) if (d[(y * sw + x) * 4 + 3] > 10) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
    if (x1 < 0) { toast('Le détourage est vide : rien n\'a été gardé.', 'warn'); return; }
    const out = cv(x1 - x0 + 1, y1 - y0 + 1); out.getContext('2d').drawImage(full, -x0, -y0);
    out.__id = ++imgSeq; M.cut = out; M.cutAt = { x: x0, y: y0 };
    fxCache = { key: '' }; closeModal(); refresh();
    toast('🖌 Retouche appliquée', 'mini');
  };
  requestAnimationFrame(fit);
}

// ===================================================================== démarrage
syncInputs();
detectFonts().then(() => refresh());
LS.mini = {
  open: p => quiet(open(p)),
  shown: () => { draw(); thumbs(); },
  // autotest : image + détourage fournis par le moteur (sans passer par le dialogue)
  select: el => select(el),
  move: (el, dx, dy, k, rot) => { Object.assign(M.pos[M.format][el], { dx, dy, k: k ?? 1, rot: rot ?? 0 }); M.sel = el; interacting(); draw(); },
  bg: v => { M.bg = v; syncInputs(); refresh(); },
  test: async (path, fmt, tpl) => { if (fmt) M.format = fmt; if (tpl) M.tpl = tpl; syncInputs(); if (path && path !== M.path) await open(path); else refresh(); return { cut: !!M.cut, w: M.cut?.width || 0, h: M.cut?.height || 0 }; },
  set: (fmt, tpl) => { M.format = fmt || M.format; M.tpl = tpl || M.tpl; syncInputs(); fxCache = { key: '' }; refresh(); },
  perf: () => { const c = document.querySelector('#mCanvas'), g = c.getContext('2d'), W = c.width, H = c.height, t = TPL[M.tpl], U = Math.min(W, H) / 720, out = {};
    const fl = () => g.getImageData(0, 0, 1, 1);
    const T = (k, f) => { fl(); const t0 = performance.now(); f(); fl(); out[k] = Math.round(performance.now() - t0); };
    render(g, W, H, { preview: true });
    const bgc = backgroundLayer(W, H, M.format, M.tpl, t, U, layout(M.format, true));
    T('drawBg', () => g.drawImage(bgc, 0, 0));
    T('drawFx', () => g.drawImage(fxCache.canvas, 0, 0));
    T('grain', () => grain(g, W, H));
    T('renderAll', () => render(g, W, H, { preview: true }));
    T('renderAll2', () => render(g, W, H, { preview: true }));
    out.size = [W, H, fxCache.canvas.width, fxCache.canvas.height, cache.size];
    return out; },
  /** Production complète : miniatures CTR à partir des meilleures images d'un rush (principale + 2 variantes, 16:9 puis 9:16). */
  produce: async (frames, title, onStep) => {
    if (!frames || !frames.length) throw new Error('Aucune image pour les miniatures.');
    const step = (t, p) => onStep && onStep(t, p);
    step('Détourage du sujet de la meilleure image…', 0.1);
    M.title = title || M.title; M.format = 'youtube'; M.pos = { youtube: freshPos(), short: freshPos() };
    await open(frames[0]);
    let combos = [];
    try { step('CTR-Optimizer : titres et concepts…', 0.35); combos = await api('mini.ctr', { path: M.path, format: 'youtube', lang: 'fr', context: M.title, ...analysisIds() }); }
    catch { combos = []; }   // sans IA : style et variantes automatiques
    if (combos.length) applyComboQuiet(combos[0]);
    syncInputs(); refresh();
    step('Miniatures YouTube (A/B)…', 0.55);
    await exportAB(combos.slice(0, 3));
    step('Déclinaison 9:16 et miniatures Shorts (A/B)…', 0.8);
    $('#mDecline').click();
    let shortCombos = [];
    try { if (combos.length) shortCombos = await api('mini.ctr', { path: M.path, format: 'short', lang: 'fr', context: M.title, ...analysisIds() }); } catch {}
    if (shortCombos.length) applyComboQuiet(shortCombos[0]);
    syncInputs(); refresh();
    await exportAB(shortCombos.slice(0, 3));
    step('Miniatures prêtes', 1);
    return { dir: M.lastDir, title: combos[0]?.title || M.title };
  },
  audit: () => { const r = audit(); return r ? { score: +r.score.toFixed(2), parts: r.parts, warn: r.warn.map(w => w.t) } : null; },
  combo: c => applyCombo(c),
  style: st => { customTemplate(st); M.tpl = 'custom'; syncInputs(); refresh(); },
  decline: () => $('#mDecline').click(),
  state: () => ({ path: M.path, cut: !!M.cut, person: M.person, tpl: M.tpl, format: M.format, font: M.font, pricedown: M.pricedown, upscale: +M.upscale.toFixed(2) }),
};
})();
