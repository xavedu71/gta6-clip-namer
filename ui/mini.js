/* Leonida Studio — Mini-Maker : détourage + miniatures YouTube / Shorts style GTA 6 (rendu canvas, export par le moteur C#). */
'use strict';
(() => {
const LS = window.LS, K = LS.k;
const { $, $$, esc, api, quiet, debounce, toast, openModal, closeModal } = K;

// ===================================================================== état
const EL = ['sub', 'l1', 'l2', 'badge'];
const EL_NAME = { sub: 'Sujet', l1: 'Ligne 1', l2: 'Ligne 2', badge: 'Badge' };
const freshPos = () => Object.fromEntries(EL.map(e => [e, { dx: 0, dy: 0, k: 1, rot: 0 }]));
const M = {
  path: '', src: null, cut: null, cutAt: { x: 0, y: 0 }, cutPath: '', person: false, mode: 'auto',
  format: 'youtube', tpl: 'neon',
  l1: 'INTROUVABLE', l2: 'DANS GTA 6', badge: 'GTA 6',
  font: 'Anton', textScale: 1, c1: '', c2: '', textBehind: false,
  subScale: 1, stroke: 10, glow: 40, flip: false,
  bg: 'clean', bgBlur: 6, bgBright: 90, bgImg: null, clean: null,
  pos: { youtube: freshPos(), short: freshPos() },
  sel: null, hit: {}, pricedown: false, busy: false, upscale: 1,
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

/** Emplacements par défaut (proportions du cadre). */
function layout(format, hasSubject) {
  if (format === 'short') return { sub: { x: 0.5, y: hasSubject ? 0.66 : 0.6, w: 1.22, h: 0.56 }, text: { x: 0.5, y: 0.10, w: 0.9, align: 'center' }, badge: { x: 0.5, y: 0.05 } };
  return { sub: { x: 0.67, y: 0.56, w: 0.64, h: 0.96 }, text: { x: 0.045, y: 0.20, w: 0.56, align: 'left' }, badge: { x: 0.045, y: 0.09 } };
}

// ===================================================================== polices
const FONT_STACK = f => `"${f}", "Anton", "Bebas Neue", Impact, sans-serif`;
async function detectFonts() {
  const opts = [];
  try {
    const ff = new FontFace('Pricedown GTA', 'local("Pricedown Bl"), local("Pricedown Black"), local("Pricedown"), local("PricedownBl-Regular")');
    await ff.load(); document.fonts.add(ff); M.pricedown = true; opts.push(['Pricedown GTA', 'Pricedown (typo GTA)']);
  } catch { M.pricedown = false; }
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
function subjectFx(img, w, h, t, U, exportScale) {
  const stroke = M.stroke * U * 0.9, glow = M.glow * U, outline = t.outline ? 9 * U : 0;
  const accent = M.c2 || t.glow;
  const key = [img.__id, Math.round(w), Math.round(h), M.stroke, M.glow, M.flip, accent, t.stroke, t.outline, U.toFixed(3), M.tpl === 'mystere'].join('|');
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
  o.save(); o.shadowColor = 'rgba(0,0,0,.55)'; o.shadowBlur = 24 * U; o.shadowOffsetY = 10 * U;
  if (M.tpl === 'mystere') {
    const dark = cv(W, H), d = dark.getContext('2d'); temps.push(dark); d.drawImage(base, 0, 0); d.globalCompositeOperation = 'source-atop'; d.fillStyle = 'rgba(8,0,0,.88)'; d.fillRect(0, 0, W, H);
    o.drawImage(dark, 0, 0);
  } else o.drawImage(base, 0, 0);
  o.restore();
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
  const key = ['bg', W, H, fmt, tplName, M.bg, M.bgBlur, M.bgBright, idOf(photo), idOf(M.cut), accent].join('|');
  return cached(key, () => {
    const c = cv(W, H), ctx = c.getContext('2d');
    ctx.imageSmoothingQuality = 'high';
    const blur = M.bgBlur * U, filter = `${blur > 0.2 ? `blur(${blur.toFixed(1)}px) ` : ''}brightness(${(M.bgBright / 100).toFixed(2)}) saturate(1.2)`;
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
  const tb = ctx.__hit.l2 || ctx.__hit.l1;
  if (t.arrow && sub && tb) {
    const ax = fmt === 'short' ? W * 0.5 : tb.x + tb.w * 0.6, ay = tb.y + tb.h + 30 * U;
    const bx = sub.cx - (fmt === 'short' ? 0 : sub.w * 0.32), by = sub.cy - sub.h * (fmt === 'short' ? 0.42 : 0.05);
    arrow(ctx, ax, ay, bx, by, U, '#ff2a2a');
  }
  if (M.badge) {
    const by = Math.max(14 * U, ty - (fmt === 'short' ? 74 : 82) * U), txt = M.badge.toUpperCase(), col = M.c2 && !t.panels ? M.c2 : t.badge;
    placed(ctx, 'badge', fmt === 'short' ? tx : tx + 4 * U, by, W, H, 0, sprite(['badge', txt, L.text.align, U.toFixed(3), col, font, fontsOk].join('|'), U, g => badge(g, txt, L.text.align, U, col, font)));
  } else ctx.__hit.badge = null;
  if (t.grain) grain(ctx, W, H);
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
  $('#mSelName').textContent = EL_NAME[el];
  $('#mSelSize').value = Math.round(p.k * 100);
  $('#mSelRot').value = Math.round(p.rot);
  $('#mSelRotV').textContent = Math.round(p.rot) + '°';
}
$('#mSelSize').oninput = e => { if (!M.sel) return; M.pos[M.format][M.sel].k = +e.target.value / 100; interacting(); draw(); };
$('#mSelRot').oninput = e => { if (!M.sel) return; M.pos[M.format][M.sel].rot = +e.target.value; draw(); };
$('#mSelReset').onclick = () => { if (!M.sel) return; M.pos[M.format][M.sel] = { dx: 0, dy: 0, k: 1, rot: 0 }; draw(); };
$('#mResetAll').onclick = () => { M.pos[M.format] = freshPos(); draw(); };
$('#mSelNone').onclick = () => select(null);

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
  const order = M.textBehind ? ['badge', 'sub', 'l2', 'l1'] : ['badge', 'l2', 'l1', 'sub'];
  return order.find(el => within(M.hit[el], x, y)) || null;
}
canvas.addEventListener('pointerdown', e => {
  const [x, y] = toCanvas(e), tg = targetAt(x, y);
  M.sel = tg;
  if (!tg) { draw(); return; }
  const p = M.pos[M.format][tg];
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
$('#mFontLink').onclick = () => quiet(api('app.open', { path: 'https://typodermicfonts.com/pricedown/' }));
function syncInputs() {
  $('#mL1').value = M.l1; $('#mL2').value = M.l2; $('#mBadge').value = M.badge;
  $('#mTextSize').value = Math.round(M.textScale * 100); $('#mSubScale').value = Math.round(M.subScale * 100);
  $('#mStroke').value = M.stroke; $('#mGlow').value = M.glow; $('#mFlip').checked = M.flip; $('#mBehind').checked = M.textBehind;
  $('#mBg').value = M.bg; $('#mBgBlur').value = M.bgBlur; $('#mBgBright').value = M.bgBright; $('#mMode').value = M.mode;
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

// ===================================================================== idées de titres par l'IA
$('#mIdeas').onclick = async () => {
  if (!M.path) { toast('Ouvre d\'abord une image : l\'IA la regarde pour proposer des titres.', 'warn'); return; }
  const btn = $('#mIdeas'); btn.disabled = true; btn.textContent = '💡 L\'IA réfléchit…';
  try {
    const ideas = await api('mini.ideas', { path: M.path, lang: 'fr' });
    $('#mIdeasList').innerHTML = ideas.map((x, i) => `<button data-i="${i}"><b>${esc(x.l1)}</b>${esc(x.l2)}${x.badge ? ` <i>· ${esc(x.badge)}</i>` : ''}</button>`).join('');
    $$('#mIdeasList button').forEach(b => (b.onclick = () => {
      const x = ideas[+b.dataset.i];
      M.l1 = (x.l1 || '').toUpperCase(); M.l2 = (x.l2 || '').toUpperCase(); if (x.badge) M.badge = x.badge.toUpperCase();
      syncInputs(); refresh();
    }));
  } catch {}
  finally { btn.disabled = false; btn.textContent = '💡 Titres IA'; }
};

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
  state: () => ({ path: M.path, cut: !!M.cut, person: M.person, tpl: M.tpl, format: M.format, font: M.font, pricedown: M.pricedown, upscale: +M.upscale.toFixed(2) }),
};
})();
