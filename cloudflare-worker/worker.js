/**
 * Leonida Studio — relais IA (Cloudflare Workers, offre gratuite : 100 000 requêtes / jour).
 *
 * L'application envoie ici sa question (+ images JPEG) ; le relais choisit un modèle gratuit et répond.
 * Les clés ne sont JAMAIS dans l'application : uniquement dans les secrets Cloudflare
 *   OPENROUTER_KEY  (https://openrouter.ai/keys)       — modèles « :free »
 *   GEMINI_KEY      (https://aistudio.google.com/apikey) — Gemini Flash / Flash-Lite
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

const VERSION = '1.0.0';
const APP_CLIENT = 'LeonidaStudio';
const MAX_BODY = 9 * 1024 * 1024;

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    try {
      if (request.method === 'OPTIONS') return cors(new Response(null, { status: 204 }));
      if (url.pathname === '/status' && request.method === 'GET') return cors(json(await status(env)));
      if (url.pathname === '/v1/ask' && request.method === 'POST') return cors(await ask(request, env, ctx));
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
    ok: !!(env.OPENROUTER_KEY || env.GEMINI_KEY),
    service: 'leonida-relay', version: VERSION,
    providers: { openrouter: !!env.OPENROUTER_KEY, gemini: !!env.GEMINI_KEY },
    order: order(env),
    models: { openrouter: env.OPENROUTER_KEY ? or.slice(0, 6) : [], gemini: env.GEMINI_KEY ? geminiModels(env) : [] },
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
    if (prov === 'openrouter' && env.OPENROUTER_KEY) {
      for (const model of (await openRouterModels(env, images.length > 0)).slice(0, 5)) {
        const r = await tryOpenRouter(env, model, q);
        tried.push(`${model}: ${r.ok ? 'ok' : r.status}`);
        if (r.ok) return json({ text: r.text, provider: 'openrouter', model, tried });
        if (r.status === 401 || r.status === 403) break;   // clé refusée : on passe au fournisseur suivant
      }
    }
    if (prov === 'gemini' && env.GEMINI_KEY) {
      for (const model of geminiModels(env)) {
        const r = await tryGemini(env, model, q);
        tried.push(`${model}: ${r.ok ? 'ok' : r.status}`);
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
  return vision ? orCache.vision : orCache.text;
}

async function tryOpenRouter(env, model, q) {
  const content = [{ type: 'text', text: q.prompt }];
  for (const b64 of q.images) content.push({ type: 'image_url', image_url: { url: 'data:image/jpeg;base64,' + b64 } });
  const payload = {
    model,
    messages: [...(q.system ? [{ role: 'system', content: q.system }] : []), { role: 'user', content }],
    temperature: 0.7,
  };
  if (q.json) payload.response_format = { type: 'json_object' };
  let r = await post('https://openrouter.ai/api/v1/chat/completions', payload, {
    Authorization: 'Bearer ' + env.OPENROUTER_KEY,
    'HTTP-Referer': 'https://github.com/xavedu71/gta6-clip-namer',
    'X-Title': 'Leonida Studio',
  });
  if (r.status === 400 && q.json) {   // certains modèles gratuits refusent le mode JSON : on redemande sans
    delete payload.response_format;
    r = await post('https://openrouter.ai/api/v1/chat/completions', payload, { Authorization: 'Bearer ' + env.OPENROUTER_KEY, 'X-Title': 'Leonida Studio' });
  }
  if (!r.ok) return r;
  const text = r.data && r.data.choices && r.data.choices[0] && r.data.choices[0].message && r.data.choices[0].message.content;
  return text ? { ok: true, text: stripFences(text) } : { ok: false, status: 502 };
}

async function tryGemini(env, model, q) {
  const parts = q.images.map(b64 => ({ inline_data: { mime_type: 'image/jpeg', data: b64 } }));
  parts.push({ text: q.prompt });
  const payload = {
    contents: [{ role: 'user', parts }],
    generationConfig: { temperature: 0.7, ...(q.json ? { responseMimeType: 'application/json' } : {}) },
  };
  if (q.system) payload.systemInstruction = { parts: [{ text: q.system }] };
  const r = await post(`https://generativelanguage.googleapis.com/v1beta/models/${encodeURIComponent(model)}:generateContent`, payload, { 'x-goog-api-key': env.GEMINI_KEY });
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
  res.headers.set('Access-Control-Allow-Headers', 'Content-Type, X-App-Client, X-App-Version');
  return res;
}
function cmpVersion(a, b) {
  const pa = String(a).split('.').map(Number), pb = String(b).split('.').map(Number);
  for (let i = 0; i < 3; i++) { const d = (pa[i] || 0) - (pb[i] || 0); if (d) return d; }
  return 0;
}
