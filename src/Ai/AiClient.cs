using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>Cloud = IA intégrée (relais gratuit, sans clé) ; OpenRouter = clé personnelle OpenRouter.</summary>
public enum AiProvider { None, Gemini, Claude, Cloud, OpenRouter }

/// <summary>IA qui voit : on lui donne des images et une consigne, elle répond (en JSON si demandé).</summary>
public interface IVisionAi
{
    string Name { get; }
    /// <summary>Nouveaux essais si le service est saturé (0 pour un test rapide).</summary>
    int MaxRetries { get; set; }
    Task<string> AskAsync(string system, string prompt, IReadOnlyList<byte[]> jpegs, bool json, CancellationToken ct);
}

public class AiException : Exception
{
    public AiException(string msg) : base(msg) { }
    /// <summary>Code HTTP de la réponse (0 si sans objet).</summary>
    public int Status { get; init; }
}

/// <summary>Quota épuisé ou modèle indisponible pour cette clé : on peut essayer un autre modèle.</summary>
public class AiModelUnavailableException : AiException
{
    public AiModelUnavailableException(string msg) : base(msg) { }
}

/// <summary>Modèle encore saturé (503 / 429 « trop de demandes ») après les nouveaux essais : on passe au modèle de secours.</summary>
public sealed class AiOverloadedException : AiModelUnavailableException
{
    public AiOverloadedException(string msg) : base(msg) { }
}

/// <summary>
/// Clés API rangées dans le profil Windows de l'utilisateur, chiffrées avec DPAPI
/// (illisibles depuis un autre compte ou un autre PC).
/// </summary>
public static class KeyStore
{
    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "keys");

    public static string Get(string name)
    {
        try
        {
            var f = Path.Combine(Dir, name + ".bin");
            if (!File.Exists(f)) return "";
            var data = File.ReadAllBytes(f);
            return Encoding.UTF8.GetString(OperatingSystem.IsWindows() ? Unprotect(data) : data);
        }
        catch { return ""; }
    }

    /// <summary>Aperçu sans dévoiler la clé : début et 4 derniers caractères (« AIza…1a2B »).</summary>
    public static string Hint(string name)
    {
        var k = Get(name);
        return k.Length < 10 ? "" : k[..4] + "…" + k[^4..];
    }

    /// <summary>Vérifie la forme d'une clé (avertissement seulement : les formats peuvent évoluer).</summary>
    public static string? FormatWarning(AiProvider p, string key)
    {
        key = key.Trim();
        if (key.Length == 0) return null;
        if (key.Any(char.IsWhiteSpace)) return "La clé contient des espaces ou un retour à la ligne : recopie-la d'un seul bloc.";
        // Google AI Studio crée maintenant des clés « AQ. » (nouveau format) ; les anciennes commencent par « AIza »
        if (p == AiProvider.Gemini && !key.StartsWith("AIza") && !key.StartsWith("AQ."))
            return "Une clé Gemini commence par « AQ. » (nouveau format de Google AI Studio) ou « AIza » (ancien format), à créer sur aistudio.google.com/apikey. " +
                   (key.StartsWith("GOCSPX") || key.Contains(".apps.googleusercontent.com") ? "Ce que tu as collé ressemble à un identifiant OAuth Google Cloud, pas à une clé API." : "Vérifie que tu as copié la bonne valeur.");
        if (p == AiProvider.OpenRouter && !key.StartsWith("sk-or-"))
            return "Une clé OpenRouter commence par « sk-or- » (openrouter.ai/keys).";
        if (p == AiProvider.Claude && !key.StartsWith("sk-ant-"))
            return "Une clé Claude commence par « sk-ant- » (console.anthropic.com → API Keys).";
        return null;
    }

    public static void Set(string name, string value)
    {
        Directory.CreateDirectory(Dir);
        var f = Path.Combine(Dir, name + ".bin");
        if (string.IsNullOrWhiteSpace(value)) { try { File.Delete(f); } catch { } return; }
        var data = Encoding.UTF8.GetBytes(value.Trim());
        File.WriteAllBytes(f, OperatingSystem.IsWindows() ? Protect(data) : data);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Blob { public int cbData; public IntPtr pbData; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref Blob pDataIn, string? desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptUnprotectData(ref Blob pDataIn, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob pDataOut);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr h);

    static byte[] Run(byte[] input, bool protect)
    {
        var inB = new Blob { cbData = input.Length, pbData = Marshal.AllocHGlobal(input.Length) };
        var outB = new Blob();
        try
        {
            Marshal.Copy(input, 0, inB.pbData, input.Length);
            bool ok = protect
                ? CryptProtectData(ref inB, "GtaClipNamer", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref outB)
                : CryptUnprotectData(ref inB, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref outB);
            if (!ok) throw new InvalidOperationException("DPAPI");
            var res = new byte[outB.cbData];
            Marshal.Copy(outB.pbData, res, 0, outB.cbData);
            return res;
        }
        finally
        {
            Marshal.FreeHGlobal(inB.pbData);
            if (outB.pbData != IntPtr.Zero) LocalFree(outB.pbData);
        }
    }

    static byte[] Protect(byte[] d) => Run(d, true);
    static byte[] Unprotect(byte[] d) => Run(d, false);
}

public static class AiFactory
{
    /// <summary>IA avec une clé donnée (pour tester une clé avant de l'enregistrer).</summary>
    public static IVisionAi? Create(VideoSettings s, AiProvider p, string key)
        => key.Trim().Length == 0 ? null : p switch
        {
            AiProvider.Gemini => new GeminiAi(key.Trim(), s),
            AiProvider.Claude => new ClaudeAi(key.Trim(), s),
            AiProvider.OpenRouter => new OpenRouterAi(key.Trim(), s),
            _ => null,
        };

    /// <summary>
    /// L'IA choisie dans les réglages, en cascade : si elle est saturée (503 / 429) ou indisponible, on passe aux autres IA
    /// dont l'utilisateur a la clé (OpenRouter « :free » → Gemini → Claude). Sans aucune IA : null (repli hors ligne :
    /// lecture du texte du jeu, Matcher, base Leonida, analyse FFmpeg).
    /// </summary>
    public static IVisionAi? Create(VideoSettings s)
    {
        var chain = new List<IVisionAi>();
        if (s.AiProvider == AiProvider.Cloud && !RelayConfig.KnownEmpty) chain.Add(new CloudAi());
        var first = s.AiProvider == AiProvider.Cloud ? null : Single(s);
        if (first != null) chain.Add(first);
        // clés perso en secours, dans l'ordre OpenRouter (gratuit) → Gemini (gratuit) → Claude
        foreach (var p in new[] { AiProvider.OpenRouter, AiProvider.Gemini, AiProvider.Claude })
            if (p != s.AiProvider && Single(s, p) is IVisionAi alt) chain.Add(alt);
        return chain.Count switch { 0 => null, 1 => chain[0], _ => new CascadeAi(chain) };
    }

    /// <summary>Une seule IA (celle des réglages, ou celle demandée), sans cascade.</summary>
    public static IVisionAi? Single(VideoSettings s, AiProvider? which = null)
    {
        switch (which ?? s.AiProvider)
        {
            case AiProvider.Gemini:
                var g = KeyStore.Get("gemini");
                return g.Length > 0 ? new GeminiAi(g, s) : null;
            case AiProvider.Claude:
                var c = KeyStore.Get("claude");
                return c.Length > 0 ? new ClaudeAi(c, s) : null;
            case AiProvider.OpenRouter:
                var o = KeyStore.Get("openrouter");
                return o.Length > 0 ? new OpenRouterAi(o, s) : null;
            case AiProvider.Cloud:
                return RelayConfig.KnownEmpty ? null : new CloudAi();
            default: return null;
        }
    }

    internal static HttpClient Http { get; set; } = new() { Timeout = TimeSpan.FromMinutes(4) };

    /// <summary>Attente entre deux essais (remplaçable dans les tests).</summary>
    internal static Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>Attentes avant chaque nouvel essai quand le service est saturé : 1,5 s, 3 s, 6 s.</summary>
    public static readonly TimeSpan[] Backoff = { TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(6) };

    /// <summary>Messages d'état non bloquants (« Gemini saturé, nouvel essai dans 3 s… »), affichés en petit dans l'interface.</summary>
    public static event Action<string>? Status;
    internal static void Report(string msg) { try { Status?.Invoke(msg); } catch { } }

    /// <summary>Étapes détaillées (utilisé par « Tester l'IA » pour montrer où ça bloque).</summary>
    public static Action<string>? Trace { get; set; }
    internal static void Step(string msg) { try { Trace?.Invoke(msg); } catch { } }

    /// <summary>Extrait l'objet JSON d'une réponse (enlève les ``` éventuels).</summary>
    public static JsonNode ParseJson(string text)
    {
        var t = text.Trim();
        if (t.StartsWith("```"))
        {
            int nl = t.IndexOf('\n');
            t = nl >= 0 ? t[(nl + 1)..] : t[3..];
            int end = t.LastIndexOf("```", StringComparison.Ordinal);
            if (end >= 0) t = t[..end];
        }
        int a = t.IndexOfAny(new[] { '{', '[' });
        int b = Math.Max(t.LastIndexOf('}'), t.LastIndexOf(']'));
        if (a < 0 || b <= a) throw new AiException("Réponse de l'IA illisible.");
        return JsonNode.Parse(t[a..(b + 1)]) ?? throw new AiException("Réponse de l'IA vide.");
    }

    /// <summary>
    /// Envoie une requête. Service momentanément saturé (429 / 5xx) : quelques nouveaux essais courts.
    /// Quota épuisé ou modèle introuvable : erreur immédiate (l'appelant peut essayer un autre modèle).
    /// </summary>
    internal static async Task<string> SendAsync(Func<HttpRequestMessage> make, string who, CancellationToken ct, int maxRetries = 3)
    {
        int tries = Math.Clamp(maxRetries, 0, Backoff.Length);
        for (int attempt = 0; ; attempt++)
        {
            using var req = make();
            Step($"{who} : requête {req.Method} {req.RequestUri?.AbsolutePath}…");
            HttpResponseMessage resp;
            try { resp = await Http.SendAsync(req, ct); }
            catch (HttpRequestException) when (attempt < tries)
            {
                Report($"{who} : connexion coupée, nouvel essai {attempt + 1}/{tries} dans {Backoff[attempt].TotalSeconds:0.#} s…");
                await Delay(Backoff[attempt], ct);
                continue;
            }
            catch (HttpRequestException ex) { throw new AiException($"{who} : connexion impossible ({ex.Message})."); }
            using (resp)
            {
                var body = await resp.Content.ReadAsStringAsync(ct);
                if (resp.IsSuccessStatusCode) return body;
                string msg = body;
                try { var err = JsonNode.Parse(body)?["error"]; msg = err is JsonValue ? err.ToString() : err?["message"]?.GetValue<string>() ?? body; } catch { }
                int code = (int)resp.StatusCode;
                Step($"{who} : réponse {code} — {Short(msg)}");
                if (code is 401 or 403 || msg.Contains("API key not valid", StringComparison.OrdinalIgnoreCase) || msg.Contains("invalid x-api-key", StringComparison.OrdinalIgnoreCase))
                    throw new AiException($"{who} : clé API refusée (erreur {code}). Vérifie-la dans Réglages → IA.\n({Short(msg)})") { Status = code };
                bool quota = code == 429 && (msg.Contains("quota", StringComparison.OrdinalIgnoreCase) || msg.Contains("limit: 0", StringComparison.OrdinalIgnoreCase)
                                             || msg.Contains("credit balance", StringComparison.OrdinalIgnoreCase));
                if (code == 404 || quota || (code == 400 && msg.Contains("model", StringComparison.OrdinalIgnoreCase)))
                    throw new AiModelUnavailableException($"{who} : {(quota ? "quota épuisé pour ce modèle" : "modèle indisponible")}. {Short(msg)}");
                bool busy = code == 429 || code >= 500;   // 503 « overloaded », 529, 500… : momentané
                if (!busy) throw new AiException($"{who} : erreur {code}. {Short(msg)}");
                if (attempt >= tries)
                    throw new AiOverloadedException($"{who} : service saturé (erreur {code}) après {tries} nouveaux essais. {Short(msg)}");
                Report($"{who} saturé (erreur {code}) : nouvel essai {attempt + 1}/{tries} dans {Backoff[attempt].TotalSeconds:0.#} s…");
                await Delay(Backoff[attempt], ct);
            }
        }
    }

    static string Short(string s) => s.Length > 300 ? s[..300] + "…" : s;
}

/// <summary>Google Gemini (clé gratuite sur aistudio.google.com).</summary>
public sealed class GeminiAi : IVisionAi
{
    readonly string _key;
    readonly VideoSettings _s;
    public string Name => "Gemini";
    const string Base = "https://generativelanguage.googleapis.com/v1beta";

    public GeminiAi(string key, VideoSettings s) { _key = key; _s = s; }

    /// <summary>Clé passée dans l'adresse (?key=) au lieu de l'en-tête x-goog-api-key.</summary>
    bool _keyInUrl;

    HttpRequestMessage Req(HttpMethod m, string url, string? json = null)
    {
        var r = new HttpRequestMessage(m, _keyInUrl ? url + (url.Contains('?') ? "&" : "?") + "key=" + Uri.EscapeDataString(_key) : url);
        if (!_keyInUrl) r.Headers.Add("x-goog-api-key", _key);
        if (json != null) r.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return r;
    }

    /// <summary>
    /// Envoie la requête ; si Google refuse la clé dans l'en-tête (401 / 403, fréquent avec les nouvelles clés « AQ. »),
    /// réessaie une fois avec la clé dans l'adresse.
    /// </summary>
    async Task<string> CallAsync(HttpMethod m, string url, string? json, CancellationToken ct)
    {
        try { return await AiFactory.SendAsync(() => Req(m, url, json), Name, ct, MaxRetries); }
        catch (AiException ex) when (!_keyInUrl && ex.Status is 401 or 403)
        {
            AiFactory.Step("Gemini : clé refusée dans l'en-tête, nouvel essai avec la clé dans l'adresse (?key=)…");
            _keyInUrl = true;
            try { return await AiFactory.SendAsync(() => Req(m, url, json), Name, ct, MaxRetries); }
            catch (AiException ex2) when (ex2.Status is 401 or 403)
            {
                _keyInUrl = false;
                throw new AiException(ex2.Message + (_key.StartsWith("AQ.")
                    ? "\nClé « AQ. » : vérifie dans Google AI Studio que la clé est active et liée à un projet où l'API Gemini est activée (créer une nouvelle clé depuis aistudio.google.com/apikey règle souvent le problème)."
                    : "")) { Status = ex2.Status };
            }
        }
    }

    public int MaxRetries { get; set; } = 3;
    List<string>? _candidates;

    /// <summary>Modèles « Flash » disponibles pour cette clé, du meilleur au moins bon (gratuits, rapides, voient les images).</summary>
    async Task<List<string>> CandidatesAsync(CancellationToken ct)
    {
        if (_candidates != null) return _candidates;
        var list = new List<string>();
        try
        {
            string body = await CallAsync(HttpMethod.Get, Base + "/models?pageSize=200", null, ct);
            var names = (JsonNode.Parse(body)?["models"]?.AsArray() ?? new JsonArray())
                .Where(m => m?["supportedGenerationMethods"]?.AsArray().Any(x => x?.GetValue<string>() == "generateContent") == true)
                .Select(m => m!["name"]!.GetValue<string>().Replace("models/", ""))
                .ToList();
            list.AddRange(Rank(names));
        }
        catch (AiModelUnavailableException) { }
        // valeurs sûres en dernier recours
        foreach (var n in new[] { "gemini-flash-latest", "gemini-2.5-flash", "gemini-flash-lite-latest", "gemini-2.5-flash-lite", "gemini-2.0-flash-lite" })
            if (!list.Contains(n)) list.Add(n);
        if (!string.IsNullOrWhiteSpace(_s.GeminiModel)) { list.Remove(_s.GeminiModel); list.Insert(0, _s.GeminiModel); }
        return _candidates = list;
    }

    public async Task<string> ModelAsync(CancellationToken ct) => (await CandidatesAsync(ct))[0];

    public static string? PickBest(IEnumerable<string> names) => Rank(names).FirstOrDefault();

    /// <summary>Modèles « flash » classés : stables avant preview, plus récents d'abord, hors lite / live / tts / image / audio.</summary>
    public static List<string> Rank(IEnumerable<string> names)
    {
        var bad = new[] { "lite", "live", "tts", "image", "audio", "embedding", "thinking", "exp", "learnlm", "8b", "computer" };
        var cands = names.Where(n => n.StartsWith("gemini-") && n.Contains("flash") && !bad.Any(b => n.Contains(b))).ToList();
        static (double v, int stable) Score(string n)
        {
            var parts = n.Split('-');
            double.TryParse(parts.Length > 1 ? parts[1] : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v);
            return (v, n.Contains("preview") ? 0 : 1);
        }
        return cands.OrderByDescending(n => Score(n).stable).ThenByDescending(n => Score(n).v).ThenBy(n => n.Length).ToList();
    }

    public async Task<string> AskAsync(string system, string prompt, IReadOnlyList<byte[]> jpegs, bool json, CancellationToken ct)
    {
        var parts = new JsonArray();
        foreach (var j in jpegs)
            parts.Add(new JsonObject { ["inline_data"] = new JsonObject { ["mime_type"] = "image/jpeg", ["data"] = Convert.ToBase64String(j) } });
        parts.Add(new JsonObject { ["text"] = prompt });
        var payload = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = system }) },
            ["contents"] = new JsonArray(new JsonObject { ["role"] = "user", ["parts"] = parts }),
            ["generationConfig"] = json
                ? new JsonObject { ["temperature"] = 1.0, ["responseMimeType"] = "application/json" }
                : new JsonObject { ["temperature"] = 1.0 },
        };
        AiException? last = null;
        var cands = await CandidatesAsync(ct);
        AiFactory.Step("Gemini : modèles disponibles pour cette clé : " + string.Join(", ", cands.Take(4)));
        foreach (var model in cands.Take(4))
        {
            try
            {
                AiFactory.Step($"Gemini : essai du modèle {model}…");
                string body = await CallAsync(HttpMethod.Post, $"{Base}/models/{model}:generateContent", payload.ToJsonString(), ct);
                var cand = JsonNode.Parse(body)?["candidates"]?.AsArray().FirstOrDefault();
                var text = string.Concat((cand?["content"]?["parts"]?.AsArray() ?? new JsonArray()).Select(p => p?["text"]?.GetValue<string>() ?? ""));
                if (string.IsNullOrWhiteSpace(text))
                    throw new AiException("Gemini n'a rien répondu (" + (cand?["finishReason"]?.GetValue<string>() ?? "réponse vide") + ").");
                _s.GeminiModel = model;   // ce modèle marche avec cette clé : on le garde
                return text;
            }
            catch (AiModelUnavailableException ex)
            {
                // quota épuisé, modèle indisponible ou encore saturé : on passe au modèle de secours
                last = ex;
                AiFactory.Report($"Gemini : {model} indisponible, bascule sur le modèle de secours…");
            }
        }
        throw last ?? new AiException("Gemini : aucun modèle disponible pour cette clé.");
    }
}

/// <summary>Claude (API Anthropic, clé payante sur console.anthropic.com).</summary>
public sealed class ClaudeAi : IVisionAi
{
    readonly string _key;
    readonly VideoSettings _s;
    public string Name => "Claude";
    public int MaxRetries { get; set; } = 3;
    const string Base = "https://api.anthropic.com/v1";

    public ClaudeAi(string key, VideoSettings s) { _key = key; _s = s; }

    HttpRequestMessage Req(HttpMethod m, string url, string? json = null)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.Add("x-api-key", _key);
        r.Headers.Add("anthropic-version", "2023-06-01");
        if (json != null) r.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return r;
    }

    /// <summary>Le plus récent des modèles Sonnet (bon équilibre qualité / prix), sinon le plus récent tout court.</summary>
    public async Task<string> ModelAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_s.ClaudeModel)) return _s.ClaudeModel;
        try
        {
            string body = await AiFactory.SendAsync(() => Req(HttpMethod.Get, Base + "/models?limit=100"), Name, ct, MaxRetries);
            var ids = (JsonNode.Parse(body)?["data"]?.AsArray() ?? new JsonArray()).Select(m => m?["id"]?.GetValue<string>() ?? "").Where(i => i.Length > 0).ToList();
            _s.ClaudeModel = ids.FirstOrDefault(i => i.Contains("sonnet")) ?? ids.FirstOrDefault() ?? "claude-sonnet-5-5";
        }
        catch (AiException) { throw; }
        catch { _s.ClaudeModel = "claude-sonnet-5-5"; }
        return _s.ClaudeModel;
    }

    public async Task<string> AskAsync(string system, string prompt, IReadOnlyList<byte[]> jpegs, bool json, CancellationToken ct)
    {
        var model = await ModelAsync(ct);
        var content = new JsonArray();
        foreach (var j in jpegs)
            content.Add(new JsonObject { ["type"] = "image", ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/jpeg", ["data"] = Convert.ToBase64String(j) } });
        content.Add(new JsonObject { ["type"] = "text", ["text"] = prompt + (json ? "\n\nRéponds uniquement avec le JSON demandé, sans texte autour." : "") });
        var payload = new JsonObject
        {
            ["model"] = model, ["max_tokens"] = 4000, ["system"] = system,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = content }),
        };
        string body;
        try { body = await AiFactory.SendAsync(() => Req(HttpMethod.Post, Base + "/messages", payload.ToJsonString()), Name, ct, MaxRetries); }
        catch (AiOverloadedException) when (!model.Contains("haiku"))
        {
            // modèle principal saturé : modèle de secours plus léger
            AiFactory.Report("Claude saturé : bascule sur le modèle de secours (Haiku)…");
            payload["model"] = "claude-haiku-5-5";
            body = await AiFactory.SendAsync(() => Req(HttpMethod.Post, Base + "/messages", payload.ToJsonString()), Name, ct, MaxRetries);
        }
        var text = string.Concat((JsonNode.Parse(body)?["content"]?.AsArray() ?? new JsonArray())
            .Where(c => c?["type"]?.GetValue<string>() == "text").Select(c => c!["text"]!.GetValue<string>()));
        if (string.IsNullOrWhiteSpace(text)) throw new AiException("Claude n'a rien répondu.");
        return text;
    }
}
