using System.Diagnostics;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>Un morceau de musique libre trouvé sur Openverse.</summary>
public sealed record FreeTrack(string Id, string Title, string Creator, string Url, string FileType, double Seconds,
    string License, string LicenseVersion, string LicenseUrl, string Page, string Source)
{
    public string LicenseLabel => License.ToLowerInvariant() switch
    {
        "cc0" => "CC0 (domaine public)",
        "pdm" => "Domaine public",
        _ => "CC " + License.ToUpperInvariant() + (LicenseVersion.Length > 0 ? " " + LicenseVersion : ""),
    };

    /// <summary>Crédit à mettre dans la description (obligatoire en CC BY).</summary>
    public string Credit => $"Music: \"{Title}\" by {Creator} ({LicenseLabel}) – {Page}";
}

/// <summary>
/// Musique libre de droits via Openverse (catalogue Creative Commons : Jamendo, Freesound, Wikimedia…).
/// On ne garde que les licences sans restriction commerciale et sans interdiction de modification
/// (CC0, domaine public, CC BY) : utilisables dans des vidéos monétisées, avec crédit pour CC BY.
/// </summary>
public static class MusicLibrary
{
    const string Api = "https://api.openverse.org/v1/audio/";
    static readonly HttpClient Http = Create();

    static HttpClient Create()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("GtaClipNamer/3 (+https://github.com/xavedu71/gta6-clip-namer)");
        return h;
    }

    public static readonly string[] Moods = { "synthwave", "retrowave", "electronic", "hip hop", "trap", "chill", "lofi", "action", "rock", "funk", "cinematic", "dance" };

    public static string Query(string q, int page = 1)
        => $"{Api}?q={Uri.EscapeDataString(q)}&category=music&license=cc0,by,pdm&page_size=20&page={page}&mature=false";   // sans compte : 20 résultats max par page (au-delà, 401)

    public static async Task<List<FreeTrack>> SearchAsync(string q, CancellationToken ct, int page = 1)
    {
        using var resp = await Http.GetAsync(Query(q, page), ct);
        if ((int)resp.StatusCode == 429)
            throw new InvalidOperationException("Openverse limite les recherches (20 par minute, 200 par jour) : réessaie dans un moment.");
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Openverse a répondu {(int)resp.StatusCode} ({resp.ReasonPhrase}).");
        return Parse(await resp.Content.ReadAsStringAsync(ct));
    }

    public static List<FreeTrack> Parse(string body)
    {
        var list = new List<FreeTrack>();
        foreach (var r in JsonNode.Parse(body)?["results"]?.AsArray() ?? new JsonArray())
        {
            if (r == null) continue;
            string S(string k) => r[k]?.ToString() ?? "";
            var url = S("url");
            if (url.Length == 0) continue;
            double.TryParse(S("duration"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms);
            var lic = S("license").ToLowerInvariant();
            if (lic is not ("cc0" or "by" or "pdm")) continue;   // sécurité : jamais NC / ND / SA
            list.Add(new FreeTrack(S("id"), S("title").Trim(), S("creator").Trim().Length > 0 ? S("creator").Trim() : "Unknown artist", url,
                S("filetype"), ms / 1000.0, lic, S("license_version"), S("license_url"), S("foreign_landing_url"), S("source")));
        }
        return list;
    }

    static string Safe(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();

    /// <summary>Télécharge le morceau dans le dossier musique et renvoie le chemin.</summary>
    public static async Task<string> DownloadAsync(FreeTrack t, string dir, CancellationToken ct)
    {
        Directory.CreateDirectory(dir);
        var ext = t.FileType.Length is > 0 and < 6 ? "." + t.FileType.ToLowerInvariant() : Path.GetExtension(new Uri(t.Url).AbsolutePath);
        if (string.IsNullOrWhiteSpace(ext)) ext = ".mp3";
        var file = Path.Combine(dir, Safe($"{t.Creator} - {t.Title}") + ext);
        if (!File.Exists(file))
        {
            var tmp = file + ".part";
            using (var resp = await Http.GetAsync(t.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                await using var fs = File.Create(tmp);
                await resp.Content.CopyToAsync(fs, ct);
            }
            File.Move(tmp, file, overwrite: true);
        }
        return file;
    }

    public static string DefaultDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Clip Namer");
}

