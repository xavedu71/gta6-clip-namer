/**
 * Leonida Studio — relais IA (Cloudflare Workers, offre gratuite : 100 000 requêtes / jour).
 *
 * L'application envoie ici sa question (+ images JPEG) ; le relais choisit un modèle gratuit et répond.
 * Les clés ne sont JAMAIS dans l'application : uniquement dans les secrets Cloudflare
 *   OPENROUTER_KEYS (https://openrouter.ai/keys)        — une ou plusieurs clés séparées par des virgules
 *   GEMINI_KEYS     (https://aistudio.google.com/apikey) — idem (OPENROUTER_KEY / GEMINI_KEY seules acceptées aussi)
 * Plusieurs clés = secours : si une clé est refusée, sans crédit ou saturée, la suivante est utilisée.
 *
 * Cascade anti-saturation (503 / 429 / panne) : chaque modèle de la liste est essayé à son tour,
 * OpenRouter puis Gemini (ordre réglable avec la variable PROVIDER_ORDER).
 *
 * Routes :
 *   GET  /status   → état du relais, modèles utilisés, message à afficher dans l'appli (réglable sans recompiler l'appli)
 *   POST /v1/ask   → { system, prompt, images: [base64 jpeg], json: bool } → { text, provider, model }
 *
 * Variables (wrangler.toml [vars] ou tableau de bord, modifiables à chaud) :
 *   PROVIDER_ORDER     "openrouter,gemini"
 *   OPENROUTER_MODELS  liste séparée par des virgules ; vide = modèles gratuits qui voient les images, découverts tout seuls
 *   GEMINI_MODELS      "gemini-2.5-flash-lite,gemini-2.5-flash,gemini-2.0-flash-lite"
 *   RATE_PER_MIN       20   (requêtes par minute et par adresse IP)
 *   RATE_PER_DAY       400  (requêtes par jour et par adresse IP, si l'espace KV « RATE » est relié)
 *   STATUS_MESSAGE     texte affiché sous le voyant dans l'appli (ex. « Maintenance ce soir »)
 *   MIN_APP_VERSION    version minimale de l'appli acceptée (ex. « 4.3.0 »)
 */

const VERSION = '1.1.0';
const keysOf = (env, name) => String(env[name + 'S'] || env[name] || '').split(',').map(s => s.trim()).filter(Boolean);
const PREFERRED_OR = ['qwen/qwen2.5-vl-72b-instruct:free', 'meta-llama/llama-4-scout:free'];
const APP_CLIENT = 'LeonidaStudio';
const MAX_BODY = 9 * 1024 * 1024;

// ------------------------------------------------------------------ banque d'assets partagée (Mode Créateur)
// Secrets : ADMIN_KEYS (clés créateur, séparées par des virgules), SUPABASE_URL, SUPABASE_SERVICE_KEY.
// La clé service Supabase ne quitte jamais le relais ; l'appli et l'extension n'ont que la clé créateur.
const BANK_CATEGORIES = ['vehicules', 'personnages', 'armes', 'items', 'interface_hud', 'effets_badges'];
async function isAdmin(request, env) {
  const key = request.headers.get('X-Admin-Key') || '';
  const keys = String(env.ADMIN_KEYS || env.ADMIN_KEY || '').split(',').map(s => s.trim()).filter(Boolean);
  if (!key || !keys.length) return false;
  const enc = new TextEncoder(), h = async s => new Uint8Array(await crypto.subtle.digest('SHA-256', enc.encode(s)));
  const a = await h(key);
  for (const k of keys) { const b = await h(k); if (a.every((x, i) => x === b[i])) return true; }
  return false;
}
const slug = s => String(s).normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '').slice(0, 80);
async function publish(request, env) {
  if (!(await isAdmin(request, env))) return json({ error: 'Clé créateur refusée.' }, 403);
  if (!env.SUPABASE_URL || !env.SUPABASE_SERVICE_KEY) return json({ error: 'Banque non configurée sur le relais.' }, 503);
  const b = await request.json().catch(() => ({}));
  const category = BANK_CATEGORIES.includes(b.category) ? b.category : null, name = String(b.name || '').trim().slice(0, 120);
  const ext = ['png', 'jpg', 'jpeg', 'webp'].includes(String(b.ext).toLowerCase()) ? String(b.ext).toLowerCase() : 'png';
  if (!category || !name || !b.image) return json({ error: 'Catégorie, nom et image obligatoires.' }, 400);
  const bytes = Uint8Array.from(atob(b.image), c => c.charCodeAt(0));
  if (bytes.length > 12 * 1024 * 1024) return json({ error: 'Image trop lourde (12 Mo max).' }, 413);
  const path = `${category}/${slug(name)}.${ext}`, sb = env.SUPABASE_URL.replace(/\/$/, '');
  const auth = { apikey: env.SUPABASE_SERVICE_KEY, Authorization: 'Bearer ' + env.SUPABASE_SERVICE_KEY };
  const up = await fetch(`${sb}/storage/v1/object/assets-bank/${path}`, { method: 'POST', headers: { ...auth, 'Content-Type': ext === 'jpg' ? 'image/jpeg' : 'image/' + ext, 'x-upsert': 'true' }, body: bytes });
  if (!up.ok) return json({ error: 'Envoi de l\'image refusé (' + up.status + ').' }, 502);
  const row = { category, name, path, width: b.width | 0 || null, height: b.height | 0 || null, source_url: String(b.source || '').slice(0, 500) };
  const ins = await fetch(`${sb}/rest/v1/bank_assets?on_conflict=category,name`, { method: 'POST', headers: { ...auth, 'Content-Type': 'application/json', Prefer: 'resolution=merge-duplicates,return=minimal' }, body: JSON.stringify(row) });
  if (!ins.ok) return json({ error: 'Enregistrement refusé (' + ins.status + ').' }, 502);
  return json({ ok: true, path });
}

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    try {
      if (request.method === 'OPTIONS') return cors(new Response(null, { status: 204 }));
      if (url.pathname === '/status' && request.method === 'GET') return cors(json(await status(env)));
      if (url.pathname === '/v1/ask' && request.method === 'POST') return cors(await ask(request, env, ctx));
      if (url.pathname === '/bank/check' && request.method === 'POST') return cors(json({ ok: await isAdmin(request, env) }));
      if (url.pathname === '/bank/publish' && request.method === 'POST') return cors(await publish(request, env));
      return cors(json({ error: 'Route inconnue' }, 404));
    } catch (e) {
      return cors(json({ error: 'Erreur du relais : ' + (e && e.message || e) }, 500));
    }
  },
};

// ===================================================================== état
async function status(env) {
  const or = await openRouterModels(env, true).catch(() => []);
  return {
    ok: keysOf(env, 'OPENROUTER_KEY').length + keysOf(env, 'GEMINI_KEY').length > 0,
    service: 'leonida-relay', version: VERSION,
    providers: { openrouter: keysOf(env, 'OPENROUTER_KEY').length, gemini: keysOf(env, 'GEMINI_KEY').length },
    order: order(env),
    models: { openrouter: keysOf(env, 'OPENROUTER_KEY').length ? or.slice(0, 6) : [], gemini: keysOf(env, 'GEMINI_KEY').length ? geminiModels(env) : [] },
    message: env.STATUS_MESSAGE || '',
    minApp: env.MIN_APP_VERSION || '',
  };
}

// ===================================================================== question
async function ask(request, env, ctx) {
  if (request.headers.get('X-App-Client') !== APP_CLIENT) return json({ error: 'Client non autorisé' }, 403);
  const min = env.MIN_APP_VERSION;
  const appV = request.headers.get('X-App-Version') || '0';
  if (min && cmpVersion(appV, min) < 0) return json({ error: `Mets à jour Leonida Studio (version ${min} ou plus) pour utiliser l'IA intégrée.`, code: 'UPDATE' }, 426);
  const len = +request.headers.get('content-length') || 0;
  if (len > MAX_BODY) return json({ error: 'Requête trop lourde (images trop grandes).' }, 413);
  const limited = await rateLimit(request, env, ctx);
  if (limited) return limited;

  const body = await request.json().catch(() => null);
  if (!body || typeof body.prompt !== 'string') return json({ error: 'Requête invalide' }, 400);
  const images = (Array.isArray(body.images) ? body.images : []).slice(0, 12).filter(x => typeof x === 'string');
  const q = { system: String(body.system || ''), prompt: body.prompt, images, json: !!body.json };

  const tried = [];
  for (const prov of order(env)) {
    if (prov === 'openrouter') for (const [ki, key] of keysOf(env, 'OPENROUTER_KEY').entries()) {
      for (const model of (await openRouterModels(env, images.length > 0)).slice(0, 6)) {
        const r = await tryOpenRouter(key, model, q);
        tried.push(`or#${ki + 1} ${model}: ${r.ok ? 'ok' : r.status}`);
        if (r.ok) return json({ text: r.text, provider: 'openrouter', model, tried });
        if (r.status === 401 || r.status === 402 || r.status === 403) break;   // clé refusée / sans crédit : clé suivante
      }
    }
    if (prov === 'gemini') for (const [ki, key] of keysOf(env, 'GEMINI_KEY').entries()) {
      for (const model of geminiModels(env)) {
        const r = await tryGemini(key, model, q);
        tried.push(`gem#${ki + 1} ${model}: ${r.ok ? 'ok' : r.status}`);
        if (r.ok) return json({ text: r.text, provider: 'gemini', model, tried });
        if (r.status === 401 || r.status === 403) break;
      }
    }
  }
  return json({ error: 'Toutes les IA gratuites sont saturées pour le moment. Réessaie dans une minute.', tried }, 503);
}

function order(env) {
  return String(env.PROVIDER_ORDER || 'openrouter,gemini').split(',').map(s => s.trim().toLowerCase()).filter(s => s === 'openrouter' || s === 'gemini');
}
function geminiModels(env) {
  return String(env.GEMINI_MODELS || 'gemini-2.5-flash-lite,gemini-2.5-flash,gemini-2.0-flash-lite').split(',').map(s => s.trim()).filter(Boolean);
}

// ---- OpenRouter : modèles gratuits (« :free »), ceux qui voient les images quand il y a des images
let orCache = { at: 0, vision: [], text: [] };
async function openRouterModels(env, vision) {
  const fixed = String(env.OPENROUTER_MODELS || '').split(',').map(s => s.trim()).filter(Boolean);
  if (fixed.length) return fixed;
  const withPreferred = list => [...PREFERRED_OR.filter(p => !orCache.text.length || orCache.text.includes(p)), ...list.filter(m => !PREFERRED_OR.includes(m) && m !== 'openrouter/free'), 'openrouter/free'];
  if (Date.now() - orCache.at > 6 * 3600 * 1000 || !orCache.text.length) {
    const res = await fetch('https://openrouter.ai/api/v1/models', { cf: { cacheTtl: 3600 } });
    if (res.ok) {
      const data = (await res.json()).data || [];
      const free = data.filter(m => typeof m.id === 'string' && (m.id.endsWith(':free') || m.id === 'openrouter/free'));
      const ctx = m => +(m.context_length || 0);
      const sees = m => ((m.architecture && m.architecture.input_modalities) || []).includes('image');
      free.sort((a, b) => ctx(b) - ctx(a));
      orCache = { at: Date.now(), vision: free.filter(sees).map(m => m.id), text: free.map(m => m.id) };
    }
  }
  return withPreferred(vision ? orCache.vision : orCache.text);
}

async function tryOpenRouter(key, model, q) {
  const content = [{ type: 'text', text: q.prompt }];
  for (const b64 of q.images) content.push({ type: 'image_url', image_url: { url: 'data:image/jpeg;base64,' + b64 } });
  const payload = {
    model,
    messages: [...(q.system ? [{ role: 'system', content: q.system }] : []), { role: 'user', content }],
    temperature: 0.7,
  };
  if (q.json) payload.response_format = { type: 'json_object' };
  let r = await post('https://openrouter.ai/api/v1/chat/completions', payload, {
    Authorization: 'Bearer ' + key,
    'HTTP-Referer': 'https://github.com/xavedu71/gta6-clip-namer',
    'X-Title': 'Leonida Studio',
  });
  if (r.status === 404 || (r.status === 400 && q.images.length && !q.json)) return { ok: false, status: r.status };   // modèle absent ou sans images : suivant
  if (r.status === 400 && q.json) {   // certains modèles gratuits refusent le mode JSON : on redemande sans
    delete payload.response_format;
    r = await post('https://openrouter.ai/api/v1/chat/completions', payload, { Authorization: 'Bearer ' + key, 'HTTP-Referer': 'https://github.com/xavedu71/gta6-clip-namer', 'X-Title': 'Leonida Studio' });
  }
  if (!r.ok) return r;
  const text = r.data && r.data.choices && r.data.choices[0] && r.data.choices[0].message && r.data.choices[0].message.content;
  return text ? { ok: true, text: stripFences(text) } : { ok: false, status: 502 };
}

async function tryGemini(key, model, q) {
  const parts = q.images.map(b64 => ({ inline_data: { mime_type: 'image/jpeg', data: b64 } }));
  parts.push({ text: q.prompt });
  const payload = {
    contents: [{ role: 'user', parts }],
    generationConfig: { temperature: 0.7, ...(q.json ? { responseMimeType: 'application/json' } : {}) },
  };
  if (q.system) payload.systemInstruction = { parts: [{ text: q.system }] };
  const r = await post(`https://generativelanguage.googleapis.com/v1beta/models/${encodeURIComponent(model)}:generateContent`, payload, { 'x-goog-api-key': key });
  if (!r.ok) return r;
  const text = (((r.data.candidates || [])[0] || {}).content || {}).parts?.map(p => p.text || '').join('') || '';
  return text ? { ok: true, text: stripFences(text) } : { ok: false, status: 502 };
}

async function post(url, payload, headers) {
  try {
    const res = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json', ...headers }, body: JSON.stringify(payload) });
    const data = await res.json().catch(() => null);
    return { ok: res.ok, status: res.status, data };
  } catch {
    return { ok: false, status: 599 };
  }
}
const stripFences = t => String(t).replace(/^\s*```(?:json)?\s*/i, '').replace(/\s*```\s*$/, '').trim();

// ===================================================================== limite douce par adresse IP
const minuteHits = new Map();
async function rateLimit(request, env, ctx) {
  const ip = request.headers.get('CF-Connecting-IP') || 'inconnu';
  const perMin = +(env.RATE_PER_MIN || 20), perDay = +(env.RATE_PER_DAY || 400);
  const now = Date.now(), win = Math.floor(now / 60000);
  const k = ip + ':' + win;
  const n = (minuteHits.get(k) || 0) + 1;
  minuteHits.set(k, n);
  if (minuteHits.size > 5000) for (const key of minuteHits.keys()) if (!key.endsWith(':' + win)) minuteHits.delete(key);
  if (n > perMin) return json({ error: 'Trop de demandes en une minute : patiente un peu.', code: 'RATE' }, 429);
  if (env.RATE) {   // compteur du jour (espace KV « RATE » facultatif)
    const day = new Date().toISOString().slice(0, 10), dk = `d:${day}:${ip}`;
    const used = +(await env.RATE.get(dk)) || 0;
    if (used >= perDay) return json({ error: "Limite du jour atteinte pour l'IA intégrée. Elle revient demain, ou mets ta propre clé dans le mode avancé.", code: 'RATE_DAY' }, 429);
    ctx.waitUntil(env.RATE.put(dk, String(used + 1), { expirationTtl: 2 * 86400 }));
  }
  return null;
}

// ===================================================================== outils
function json(obj, status = 200) {
  return new Response(JSON.stringify(obj), { status, headers: { 'Content-Type': 'application/json; charset=utf-8' } });
}
function cors(res) {
  res.headers.set('Access-Control-Allow-Origin', '*');
  res.headers.set('Access-Control-Allow-Headers', 'Content-Type, X-App-Client, X-App-Version, X-Admin-Key');
  return res;
}
function cmpVersion(a, b) {
  const pa = String(a).split('.').map(Number), pb = String(b).split('.').map(Number);
  for (let i = 0; i < 3; i++) { const d = (pa[i] || 0) - (pb[i] || 0); if (d) return d; }
  return 0;
}
