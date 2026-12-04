using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>
/// Lien local avec l'extension navigateur (http://127.0.0.1:47613, ce PC uniquement).
/// Mode Créateur : l'extension envoie l'asset ici, l'appli le transmet à l'Edge Function Supabase « publish-asset »
/// qui vérifie la clé admin et publie. Aucune clé de base de données n'est dans l'appli ni dans l'extension.
/// </summary>
public static class ExtensionLink
{
    public const int Port = 47613;
    /// <summary>Asset publié (pour rafraîchir la banque dans l'interface).</summary>
    public static event Action<string>? Published;

    public static void Start()
    {
        TcpListener l;
        try { l = new TcpListener(IPAddress.Loopback, Port); l.Start(); }
        catch (SocketException) { return; }   // déjà ouvert (2e fenêtre) : on laisse
        _ = Task.Run(async () =>
        {
            while (true)
            {
                TcpClient c;
                try { c = await l.AcceptTcpClientAsync(); } catch { return; }
                _ = Task.Run(() => HandleAsync(c));
            }
        });
    }

    static async Task HandleAsync(TcpClient c)
    {
        using var _c = c;
        try
        {
            c.ReceiveTimeout = 15000;
            var s = c.GetStream();
            var (method, path, headers, body) = await ReadRequestAsync(s);
            var origin = headers.GetValueOrDefault("origin", "");
            // seules l'extension (ou un client sans origine, ex. tests) peuvent parler à l'appli
            bool allowed = origin.Length == 0 || origin.StartsWith("chrome-extension://") || origin.StartsWith("moz-extension://") || origin.StartsWith("extension://");
            if (!allowed) { await WriteAsync(s, 403, "{\"error\":\"origine refusée\"}", ""); return; }
            if (method == "OPTIONS") { await WriteAsync(s, 204, "", origin); return; }
            var (code, json) = (method, path) switch
            {
                ("GET", "/ping") => (200, new JsonObject { ["app"] = "Leonida Studio", ["version"] = AppInfo.Version }.ToJsonString()),
                ("POST", "/publish") => await PublishAsync(body, headers),
                _ => (404, "{\"error\":\"route inconnue\"}"),
            };
            if (path == "/publish" && code == 200) Published?.Invoke(JsonNode.Parse(body)?["name"]?.ToString() ?? "");
            await WriteAsync(s, code, json, origin);
        }
        catch { }
    }

    /// <summary>Envoie l'asset à l'Edge Function Supabase « publish-asset », qui vérifie la clé admin côté serveur.</summary>
    static async Task<(int, string)> PublishAsync(string body, Dictionary<string, string> headers)
    {
        var (url, anon) = await RelayConfig.SupabaseAsync(CancellationToken.None);
        if (url.Length == 0 || anon.Length == 0) return (503, "{\"error\":\"La banque partagée n'est pas encore configurée dans Leonida Studio.\"}");
        using var req = new HttpRequestMessage(HttpMethod.Post, url + "/functions/v1/publish-asset") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.Add("Authorization", "Bearer " + anon);
        req.Headers.Add("x-admin-key", headers.GetValueOrDefault("x-admin-key", ""));
        try
        {
            using var res = await AiFactory.Http.SendAsync(req);
            return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
        }
        catch (Exception ex) { return (502, new JsonObject { ["error"] = "Banque injoignable : " + ex.Message }.ToJsonString()); }
    }

    static async Task<(string, string, Dictionary<string, string>, string)> ReadRequestAsync(NetworkStream s)
    {
        var buf = new MemoryStream(); var one = new byte[8192]; int headerEnd = -1;
        while (headerEnd < 0)
        {
            int n = await s.ReadAsync(one); if (n == 0) break;
            buf.Write(one, 0, n);
            headerEnd = IndexOf(buf.GetBuffer(), (int)buf.Length, "\r\n\r\n"u8);
            if (buf.Length > 64 * 1024 && headerEnd < 0) throw new IOException("en-têtes trop longs");
        }
        var head = Encoding.ASCII.GetString(buf.GetBuffer(), 0, Math.Max(0, headerEnd));
        var lines = head.Split("\r\n");
        var first = lines[0].Split(' ');
        var headers = lines.Skip(1).Select(l => l.Split(':', 2)).Where(p => p.Length == 2)
                           .GroupBy(p => p[0].Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First()[1].Trim());
        int len = int.TryParse(headers.GetValueOrDefault("content-length"), out var cl) ? cl : 0;
        if (len > 20 * 1024 * 1024) throw new IOException("requête trop lourde");
        var body = new byte[len]; int have = (int)buf.Length - (headerEnd + 4);
        if (have > 0) Array.Copy(buf.GetBuffer(), headerEnd + 4, body, 0, Math.Min(have, len));
        while (have < len) { int n = await s.ReadAsync(body.AsMemory(have, len - have)); if (n == 0) break; have += n; }
        return (first[0], first.Length > 1 ? first[1].Split('?')[0] : "/", headers, Encoding.UTF8.GetString(body));
    }

    static int IndexOf(byte[] a, int len, ReadOnlySpan<byte> pat)
    {
        var i = a.AsSpan(0, len).IndexOf(pat);
        return i;
    }

    static async Task WriteAsync(NetworkStream s, int code, string json, string origin)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var sb = new StringBuilder($"HTTP/1.1 {code} {(code < 300 ? "OK" : "Error")}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n");
        if (origin.Length > 0) sb.Append($"Access-Control-Allow-Origin: {origin}\r\nAccess-Control-Allow-Headers: Content-Type, X-Admin-Key\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\nAccess-Control-Allow-Private-Network: true\r\n");
        sb.Append("\r\n");
        await s.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()));
        await s.WriteAsync(body);
    }
}
