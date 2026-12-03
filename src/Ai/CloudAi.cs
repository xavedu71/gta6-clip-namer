using System.Text;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>
/// Adresse du relais IA (cloudflare-worker/). Elle est lue dans relay.json sur GitHub (branche main) et gardée 6 h :
/// changer l'adresse du relais ne demande pas de nouvelle version de l'appli.
/// </summary>
public static class RelayConfig
{
    public const string RemoteJson = "https://raw.githubusercontent.com/xavedu71/gta6-clip-namer/main/relay.json";
    static string CacheFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "relay.json");
    /// <summary>Adresse imposée (tests, ou relais perso) ; vide = celle de GitHub.</summary>
    public static string Override { get; set; } = "";
    static string? _url;
    static DateTime _at;

    public static async Task<string> UrlAsync(CancellationToken ct, bool refresh = false)
    {
        if (Override.Length > 0) return Override.TrimEnd('/');
        if (!refresh && _url != null && DateTime.UtcNow - _at < TimeSpan.FromHours(6)) return _url;
        string? found = null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(8));
            var txt = await AiFactory.Http.GetStringAsync(RemoteJson + "?t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerHour, cts.Token);
            found = JsonNode.Parse(txt)?["url"]?.ToString()?.Trim() ?? "";
            try { Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!); File.WriteAllText(CacheFile, txt); } catch { }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        catch (HttpRequestException) { }
        if (found == null)   // hors ligne : dernière adresse connue
            try { found = File.Exists(CacheFile) ? JsonNode.Parse(File.ReadAllText(CacheFile))?["url"]?.ToString()?.Trim() ?? "" : ""; } catch { found = ""; }
        _url = found.TrimEnd('/'); _at = DateTime.UtcNow;
        return _url;
    }

    /// <summary>État du relais (route /status) ; null si injoignable.</summary>
    public static async Task<JsonNode?> StatusAsync(CancellationToken ct)
    {
        var url = await UrlAsync(ct, refresh: true);
        if (url.Length == 0) return null;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        return JsonNode.Parse(await AiFactory.Http.GetStringAsync(url + "/status", cts.Token));
    }
}

/// <summary>IA intégrée : passe par le relais gratuit (aucune clé à saisir). Le relais choisit le modèle (OpenRouter « :free » puis Gemini).</summary>
public sealed class CloudAi : IVisionAi
{
    public string Name => "IA intégrée";
    public int MaxRetries { get; set; } = 2;
    /// <summary>Dernier modèle qui a répondu (affiché dans le test).</summary>
    public string LastModel { get; private set; } = "";

    public async Task<string> AskAsync(string system, string prompt, IReadOnlyList<byte[]> jpegs, bool json, CancellationToken ct)
    {
        var url = await RelayConfig.UrlAsync(ct);
        if (url.Length == 0) throw new AiException("L'IA intégrée n'est pas encore en ligne (relais non installé). Utilise ta propre clé dans « Mode avancé ».");
        var payload = new JsonObject
        {
            ["system"] = system, ["prompt"] = prompt, ["json"] = json,
            ["images"] = new JsonArray(jpegs.Select(j => (JsonNode)Convert.ToBase64String(j)).ToArray()),
        }.ToJsonString();
        var body = await AiFactory.SendAsync(() =>
        {
            var r = new HttpRequestMessage(HttpMethod.Post, url + "/v1/ask") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
            r.Headers.Add("X-App-Client", "LeonidaStudio");
            r.Headers.Add("X-App-Version", AppInfo.Version);
            return r;
        }, Name, ct, MaxRetries);
        var node = JsonNode.Parse(body);
        LastModel = $"{node?["provider"]} · {node?["model"]}";
        AiFactory.Step($"{Name} : réponse de {LastModel}");
        return node?["text"]?.ToString() ?? throw new AiException($"{Name} : réponse vide du relais.");
    }
}

/// <summary>Clé personnelle OpenRouter (mode avancé) : modèles gratuits « :free » qui voient les images, découverts tout seuls.</summary>
public sealed class OpenRouterAi : IVisionAi
{
    readonly string _key;
    readonly VideoSettings _s;
    List<string>? _models;
    public string Name => "OpenRouter";
    public int MaxRetries { get; set; } = 2;
    public string Model { get; private set; } = "";

    public OpenRouterAi(string key, VideoSettings s) { _key = key; _s = s; }

    /// <summary>Modèles à essayer : celui retenu au dernier test, puis les gratuits qui voient les images (plus grand contexte d'abord).</summary>
    public async Task<List<string>> ModelsAsync(bool vision, CancellationToken ct)
    {
        if (_models != null) return _models;
        var list = new List<string>();
        try
        {
            var txt = await AiFactory.Http.GetStringAsync("https://openrouter.ai/api/v1/models", ct);
            var data = JsonNode.Parse(txt)?["data"]?.AsArray() ?? new JsonArray();
            list = data.Where(m => m?["id"]?.ToString() is string id && id.EndsWith(":free")
                                   && (!vision || (m["architecture"]?["input_modalities"]?.AsArray().Any(x => x?.ToString() == "image") ?? false)))
                       .OrderByDescending(m => m!["context_length"]?.GetValue<double>() ?? 0)
                       .Select(m => m!["id"]!.ToString()).ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException) { }
        if (!string.IsNullOrWhiteSpace(_s.OpenRouterModel)) { list.Remove(_s.OpenRouterModel); list.Insert(0, _s.OpenRouterModel); }
        if (list.Count == 0) list.Add("openrouter/free");
        return _models = list;
    }

    public async Task<string> AskAsync(string system, string prompt, IReadOnlyList<byte[]> jpegs, bool json, CancellationToken ct)
    {
        var content = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = prompt } };
        foreach (var j in jpegs) content.Add(new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(j) } });
        AiException? last = null;
        foreach (var model in (await ModelsAsync(jpegs.Count > 0, ct)).Take(5))
        {
            var p = new JsonObject
            {
                ["model"] = model,
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = system }, new JsonObject { ["role"] = "user", ["content"] = content.DeepClone() }),
                ["temperature"] = 0.7,
            };
            if (json) p["response_format"] = new JsonObject { ["type"] = "json_object" };
            var payload = p.ToJsonString();
            try
            {
                var body = await AiFactory.SendAsync(() =>
                {
                    var r = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
                    r.Headers.Add("Authorization", "Bearer " + _key);
                    r.Headers.Add("X-Title", "Leonida Studio");
                    return r;
                }, Name, ct, MaxRetries);
                var text = JsonNode.Parse(body)?["choices"]?[0]?["message"]?["content"]?.ToString();
                if (string.IsNullOrWhiteSpace(text)) { last = new AiException($"{Name} ({model}) : réponse vide."); continue; }
                Model = model; _s.OpenRouterModel = model;
                return text;
            }
            catch (AiOverloadedException ex) { last = ex; AiFactory.Report($"{Name} : {model} saturé, modèle suivant…"); }
            catch (AiModelUnavailableException ex) { last = ex; }
            catch (AiException ex) when (ex.Status == 0 || ex.Status == 400) { last = ex; }
        }
        throw last ?? new AiException($"{Name} : aucun modèle gratuit disponible.");
    }
}
