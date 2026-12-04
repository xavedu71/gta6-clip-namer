# Relais IA de Leonida Studio — mise en ligne (10 minutes, gratuit)

Le relais permet à tous les utilisateurs d'avoir l'IA **sans clé** : l'appli lui envoie la question,
le relais utilise **tes** clés (gardées dans les secrets Cloudflare, jamais dans l'appli ni sur GitHub).

## 1. Les clés (gratuites)
- **OpenRouter** : https://openrouter.ai/keys → « Create key ». Les modèles « :free » ne coûtent rien.
- **Gemini** : https://aistudio.google.com/apikey → « Créer une clé API ».

## 2. Compte Cloudflare
- https://dash.cloudflare.com/sign-up (gratuit). L'offre gratuite donne 100 000 requêtes par jour.

## 3. Mise en ligne (PowerShell, dans le dossier du dépôt)
```powershell
cd cloudflare-worker
npx wrangler login                     # ouvre le navigateur pour se connecter à Cloudflare
npx wrangler deploy                    # met le relais en ligne et affiche son adresse
npx wrangler secret put OPENROUTER_KEYS # colle la clé OpenRouter (plusieurs : séparées par des virgules)
npx wrangler secret put GEMINI_KEYS     # colle la clé Gemini (idem)
```
`wrangler deploy` affiche une adresse du type `https://leonida-ai-relay.<ton-compte>.workers.dev`.

Vérifie : ouvre `https://leonida-ai-relay.<ton-compte>.workers.dev/status` dans le navigateur → `"ok": true`.

## 4. Brancher l'appli
Mets l'adresse dans **`relay.json`** à la racine du dépôt, sur la branche `main` :
```json
{ "url": "https://leonida-ai-relay.<ton-compte>.workers.dev" }
```
Toutes les applis installées la lisent (au démarrage, puis toutes les 6 h) : **pas besoin de nouvelle version**.
Dans l'appli : Réglages → IA → **« ✨ Activer l'IA intégrée »**.

## 5. Régler à distance (sans recompiler l'appli)
Dans Cloudflare → Workers → leonida-ai-relay → Paramètres → Variables :
- `PROVIDER_ORDER` : `openrouter,gemini` ou `gemini,openrouter`
- `OPENROUTER_MODELS` : liste de modèles imposée (vide = les modèles gratuits qui voient les images, trouvés tout seuls)
- `GEMINI_MODELS` : `gemini-2.5-flash-lite,gemini-2.5-flash,gemini-2.0-flash-lite`
- `STATUS_MESSAGE` : petit message affiché sous le voyant de l'appli
- `MIN_APP_VERSION` : force une mise à jour de l'appli
- `RATE_PER_MIN` / `RATE_PER_DAY` : limites par adresse IP (le compteur du jour demande l'espace KV « RATE », voir `wrangler.toml`)

## Bon à savoir
- Les offres gratuites d'OpenRouter et de Gemini ont leurs propres limites par compte : si beaucoup de monde utilise
  l'appli en même temps, le relais répond « saturé » et l'appli garde son repli sans IA. Une clé payante (même avec
  un petit crédit) supprime ces limites.
- Plusieurs clés : chacune sert de secours à la précédente (clé refusée, sans crédit, saturée). Pratique pour une clé
  gratuite + une clé avec un peu de crédit. Attention : créer plusieurs comptes gratuits pour contourner les limites
  est interdit par les conditions d'OpenRouter et de Google (risque de blocage des clés).
- Test local du relais : `node cloudflare-worker/test.mjs`.

## Banque d'assets partagée (facultatif)

1. Crée un projet sur https://supabase.com, ouvre **SQL Editor** et colle le contenu de `supabase/schema.sql` (table `bank_assets` en lecture publique + bucket public `assets-bank`).
2. Dans `relay.json` (racine du dépôt), mets `supabaseUrl` (`https://xxx.supabase.co`) et `supabaseAnon` (clé **anon public** : elle est faite pour être publique, la sécurité vient du RLS).
3. Secrets du relais, pour le Mode Créateur de l'extension :
   ```
   npx wrangler secret put SUPABASE_URL
   npx wrangler secret put SUPABASE_SERVICE_KEY   # clé service_role : UNIQUEMENT ici, jamais dans l'appli
   npx wrangler secret put ADMIN_KEYS             # tes clés créateur, séparées par des virgules
   ```
4. Dans l'extension (popup → « Clé Admin / Créateur »), colle une de tes clés créateur : l'extension passe en Mode Créateur.
