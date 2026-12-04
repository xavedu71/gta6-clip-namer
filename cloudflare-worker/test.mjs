// Test local du relais (node cloudflare-worker/test.mjs) : la cascade passe au modèle suivant sur 429 / 503.
import worker from './worker.js';
const calls = [];
globalThis.fetch = async (url, init = {}) => {
  calls.push(String(url).replace(/\?.*/, ''));
  const J = (o, s = 200) => new Response(JSON.stringify(o), { status: s, headers: { 'Content-Type': 'application/json' } });
  if (String(url).endsWith('/api/v1/models')) return J({ data: [
    { id: 'vendor/vision-a:free', context_length: 128000, architecture: { input_modalities: ['text', 'image'] } },
    { id: 'vendor/text-b:free', context_length: 64000, architecture: { input_modalities: ['text'] } },
    { id: 'vendor/paid-c', context_length: 1, architecture: { input_modalities: ['text', 'image'] } } ] });
  if (String(url).includes('openrouter.ai/api/v1/chat')) return J({ error: 'rate' }, 429);
  if (String(url).includes('gemini-2.5-flash-lite')) return J({ error: 'busy' }, 503);
  if (String(url).includes('/storage/v1/object/assets-bank/')) return J({ Key: 'ok' });
  if (String(url).includes('/rest/v1/bank_assets')) return new Response(null, { status: 201 });
  if (String(url).includes('gemini-2.5-flash:')) return J({ candidates: [{ content: { parts: [{ text: '```json\n{"ok":true}\n```' }] } }] });
  return J({}, 404);
};
const env = { OPENROUTER_KEYS: 'k1, k1b', GEMINI_KEY: 'k2' };
const ctx = { waitUntil() {} };
const req = (path, body, headers = {}) => new Request('https://relay.test' + path, { method: body ? 'POST' : 'GET', body: body && JSON.stringify(body), headers: { 'Content-Type': 'application/json', ...headers } });
let ok = 0, bad = 0;
const check = (c, m) => { if (c) { ok++; console.log('OK  ', m); } else { bad++; console.log('FAIL', m); } };

let r = await worker.fetch(req('/status'), env, ctx); let d = await r.json();
check(d.ok && d.providers.openrouter === 2 && d.models.openrouter.includes('vendor/vision-a:free') && d.models.openrouter.at(-1) === 'openrouter/free', 'status : modèles gratuits découverts ' + JSON.stringify(d.models));
r = await worker.fetch(req('/v1/ask', { prompt: 'x' }), env, ctx);
check(r.status === 403, 'sans X-App-Client : refusé');
r = await worker.fetch(req('/v1/ask', { system: 's', prompt: 'Réponds OK', images: ['AAAA'], json: true }, { 'X-App-Client': 'LeonidaStudio' }), env, ctx); d = await r.json();
check(r.status === 200 && d.provider === 'gemini' && d.model === 'gemini-2.5-flash' && d.text === '{"ok":true}' && d.tried.some(t => t.startsWith('or#2')), 'cascade 2 clés OpenRouter 429 → Gemini lite 503 → Gemini flash : ' + JSON.stringify(d.tried));
check(!calls.some(u => u.includes('text-b')), 'avec images : seulement les modèles qui voient');
for (let i = 0; i < 25; i++) r = await worker.fetch(req('/v1/ask', { prompt: 'x' }, { 'X-App-Client': 'LeonidaStudio', 'CF-Connecting-IP': '9.9.9.9' }), env, ctx);
check(r.status === 429, 'limite par minute et par IP');
r = await worker.fetch(req('/v1/ask', { prompt: 'x' }, { 'X-App-Client': 'LeonidaStudio', 'X-App-Version': '4.0.0' }), { ...env, MIN_APP_VERSION: '4.3.0' }, ctx);
check(r.status === 426, 'version minimale de l\'appli');
const benv = { ...env, ADMIN_KEYS: 'secret-a, secret-b', SUPABASE_URL: 'https://x.supabase.co', SUPABASE_SERVICE_KEY: 'svc' };
const asset = { category: 'vehicules', name: 'Progen Emerus', ext: 'png', image: btoa('PNGDATA') };
r = await worker.fetch(req('/bank/publish', asset, { 'X-Admin-Key': 'faux' }), benv, ctx);
check(r.status === 403, 'banque : clé créateur fausse refusée');
r = await worker.fetch(req('/bank/check', {}, { 'X-Admin-Key': 'secret-b' }), benv, ctx); d = await r.json();
check(d.ok === true, 'banque : clé créateur valide reconnue');
r = await worker.fetch(req('/bank/publish', asset, { 'X-Admin-Key': 'secret-b' }), benv, ctx); d = await r.json();
check(r.status === 200 && d.path === 'vehicules/progen-emerus.png' && calls.some(u => u.endsWith('/storage/v1/object/assets-bank/vehicules/progen-emerus.png')), 'banque : publication (Storage + table) ' + JSON.stringify(d));
console.log(bad ? `${bad} ÉCHEC(S)` : 'TOUS LES TESTS DU RELAIS SONT OK');
process.exit(bad ? 1 : 0);
