using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>
/// Banque d'assets partagée (Supabase, lecture seule avec la clé anon publique) + cache local
/// %LocalAppData%\GtaClipNamer\bank (liste + images déjà ouvertes), utilisable hors ligne.
/// </summary>
public static class AssetBank
{
    public static readonly string[] Categories = { "vehicules", "personnages", "armes", "items", "interface_hud", "effets_badges" };
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "bank");
    static string IndexFile => Path.Combine(Dir, "index.json");

    public sealed record Asset(string Id, string Category, string Name, string Brand, bool Standout, string ImageUrl);

    /// <summary>Liste des assets : cache local, ou Supabase si <paramref name="refresh"/> (ou pas de cache).</summary>
    public static async Task<(List<Asset> Items, bool Online, string? Error)> ListAsync(bool refresh, CancellationToken ct)
    {
        var cached = ReadIndex();
        if (!refresh && cached != null) return (cached, false, null);
        var (url, anon) = await RelayConfig.SupabaseAsync(ct);
        if (url.Length == 0 || anon.Length == 0) return (cached ?? new(), false, "La banque partagée n'est pas encore en ligne.");
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{url}/rest/v1/bank_assets?select=id,name,brand,is_standout,category,tags,image_url&order=category.asc,brand.asc,name.asc");
            req.Headers.Add("apikey", anon);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", anon);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(15));
            using var res = await AiFactory.Http.SendAsync(req, cts.Token);
            var txt = await res.Content.ReadAsStringAsync(cts.Token);
            if (!res.IsSuccessStatusCode) return (cached ?? new(), false, $"Banque injoignable ({(int)res.StatusCode}).");
            var items = Parse(txt);
            Directory.CreateDirectory(Dir);
            File.WriteAllText(IndexFile, txt);
            return (items, true, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (cached ?? new(), false, "Hors ligne : banque en cache affichée.");
        }
    }

    public static List<Asset> Parse(string json)
        => (JsonNode.Parse(json) as JsonArray ?? new JsonArray()).Select(n => new Asset(
               n?["id"]?.ToString() ?? "", n?["category"]?.ToString() ?? "", n?["name"]?.ToString() ?? "", n?["brand"]?.ToString() ?? "",
               n?["is_standout"]?.ToString() is "true" or "True", n?["image_url"]?.ToString() ?? ""))
           .Where(a => a.Id.Length > 0 && Categories.Contains(a.Category) && a.ImageUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)).ToList();

    static List<Asset>? ReadIndex()
    {
        try { return File.Exists(IndexFile) ? Parse(File.ReadAllText(IndexFile)) : null; } catch { return null; }
    }

    /// <summary>Copie locale : bank/files/&lt;catégorie&gt;/&lt;id&gt;.&lt;ext&gt; (id nettoyé, jamais de « .. »).</summary>
    public static string LocalFile(Asset a)
    {
        var id = new string(a.Id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
        var ext = System.IO.Path.GetExtension(new Uri(a.ImageUrl).AbsolutePath).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp")) ext = ".png";
        return System.IO.Path.Combine(Dir, "files", a.Category, id + ext);
    }

    /// <summary>Fichier local de l'asset (téléchargé une fois depuis le bucket public assets-bank).</summary>
    public static async Task<string> FileAsync(Asset a, CancellationToken ct)
    {
        var local = LocalFile(a);
        if (File.Exists(local) && new FileInfo(local).Length > 0) return local;
        var bytes = await AiFactory.Http.GetByteArrayAsync(a.ImageUrl, ct);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(local)!);
        await File.WriteAllBytesAsync(local, bytes, ct);
        return local;
    }
}
