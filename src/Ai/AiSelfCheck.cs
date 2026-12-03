using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>
/// Contrôle hors ligne de la chaîne IA (faux serveur) : format de la requête OpenRouter (texte + image base64, en-têtes),
/// cascade des modèles gratuits sur 503 / 429 / modèle sans images, puis bascule sur Gemini. Utilisé par l'autotest et les tests.
/// </summary>
public static class AiSelfCheck
{
    sealed class Fake : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, string, (int, string)> _f;
        public Fake(Func<HttpRequestMessage, string, (int, string)> f) => _f = f;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var body = r.Content == null ? "" : await r.Content.ReadAsStringAsync(ct);
            var (code, txt) = _f(r, body);
            return new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent(txt, Encoding.UTF8, "application/json") };
        }
    }

    public static async Task<List<(bool ok, string what)>> RunAsync()
    {
        var res = new List<(bool, string)>();
        var http = AiFactory.Http; var delay = AiFactory.Delay;
        try
        {
            AiFactory.Delay = (_, _) => Task.CompletedTask;
            var seen = new List<string>(); JsonNode? firstBody = null; HttpRequestMessage? firstReq = null;
            AiFactory.Http = new HttpClient(new Fake((req, body) =>
            {
                var u = req.RequestUri!.ToString();
                if (u.EndsWith("/api/v1/models"))
                    return (200, "{\"data\":[{\"id\":\"qwen/qwen2.5-vl-72b-instruct:free\",\"context_length\":32000,\"architecture\":{\"input_modalities\":[\"text\",\"image\"]}},{\"id\":\"meta-llama/llama-4-scout:free\",\"context_length\":64000,\"architecture\":{\"input_modalities\":[\"text\",\"image\"]}},{\"id\":\"openrouter/free\",\"context_length\":1,\"architecture\":{\"input_modalities\":[\"text\",\"image\"]}}]}");
                if (u.Contains("openrouter.ai/api/v1/chat/completions"))
                {
                    var node = JsonNode.Parse(body)!; var model = node["model"]!.ToString(); seen.Add(model);
                    if (firstBody == null) { firstBody = node; firstReq = req; }
                    return model switch
                    {
                        "qwen/qwen2.5-vl-72b-instruct:free" => (503, "{\"error\":{\"message\":\"Provider returned error: overloaded\"}}"),
                        "meta-llama/llama-4-scout:free" => (429, "{\"error\":{\"message\":\"Rate limit exceeded: free-models-per-min\"}}"),
                        _ => (404, "{\"error\":{\"message\":\"No endpoints found that support image input\"}}"),
                    };
                }
                if (u.Contains("generativelanguage.googleapis.com") && u.Contains("/models?")) return (200, "{\"models\":[{\"name\":\"models/gemini-2.5-flash\",\"supportedGenerationMethods\":[\"generateContent\"]}]}");
                if (u.Contains(":generateContent")) { seen.Add("gemini"); return (200, "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"ok\\\":true}\"}]}}]}"); }
                return (404, "{}");
            }));
            var s = new VideoSettings();
            var or = new OpenRouterAi("sk-or-v1-autotest", s) { MaxRetries = 0 };
            var gem = new GeminiAi("AQ.autotest", s) { MaxRetries = 0 };
            var chain = new CascadeAi(new List<IVisionAi> { or, gem });
            var ans = await chain.AskAsync("système", "Que vois-tu ?", new[] { new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 } }, true, CancellationToken.None);

            var content = firstBody?["messages"]?.AsArray().LastOrDefault()?["content"]?.AsArray();
            bool hasText = content?.Any(c => c?["type"]?.ToString() == "text" && c["text"]?.ToString() == "Que vois-tu ?") == true;
            bool hasImg = content?.Any(c => c?["type"]?.ToString() == "image_url" && (c["image_url"]?["url"]?.ToString() ?? "").StartsWith("data:image/jpeg;base64,/9j/")) == true;
            bool hdr = firstReq != null && firstReq.Headers.TryGetValues("Authorization", out var a) && a.First() == "Bearer sk-or-v1-autotest"
                       && firstReq.Headers.TryGetValues("HTTP-Referer", out var rf) && rf.First() == "https://github.com/xavedu71/gta6-clip-namer"
                       && firstReq.Headers.TryGetValues("X-Title", out var xt) && xt.First() == "Leonida Studio";
            bool jsonMode = firstBody?["response_format"]?["type"]?.ToString() == "json_object";
            res.Add((hasText && hasImg && jsonMode, "OpenRouter : requête compatible OpenAI (texte + image base64 « image_url », réponse JSON)"));
            res.Add((hdr, "OpenRouter : en-têtes Authorization, HTTP-Referer, X-Title"));
            var order = string.Join(" → ", seen);
            res.Add((order == "qwen/qwen2.5-vl-72b-instruct:free → meta-llama/llama-4-scout:free → openrouter/free → gemini" && ans.Contains("ok") && chain.Last == gem,
                     "cascade 503 / 429 / sans images → Gemini : " + order));
        }
        catch (Exception ex) { res.Add((false, "chaîne IA : " + ex.Message)); }
        finally { AiFactory.Http = http; AiFactory.Delay = delay; }
        return res;
    }
}
