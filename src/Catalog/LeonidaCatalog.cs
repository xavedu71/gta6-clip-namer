using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GtaClipNamer;

/// <summary>Une fiche de la base Leonida (véhicule, easter egg, animal, lieu, personnage, arme, activité, radio / marque, collectible).</summary>
public sealed class CatalogEntry
{
    public string Id { get; set; } = "";
    public string Categorie { get; set; } = "";
    public string NomFr { get; set; } = "";
    public string NomEn { get; set; } = "";
    public string Region { get; set; } = "";
    public string SousZone { get; set; } = "";
    public string Rarete { get; set; } = "";
    public List<string> MotsClesVisuels { get; set; } = new();
    public string IndiceFr { get; set; } = "";
    public string IndiceEn { get; set; } = "";
    public string TagFichier { get; set; } = "";
    public string Source { get; set; } = "";
    /// <summary>Ajoutée par l'utilisateur ou apprise par l'IA (gardée à part, jamais écrasée par une mise à jour).</summary>
    [JsonIgnore] public bool User { get; set; }
}

/// <summary>
/// Base complète GTA VI / Leonida en 9 catégories (data/leonida_catalog.json) : intégrée à l'appli, mise à jour depuis GitHub,
/// enrichie par l'utilisateur et par l'IA (fichier séparé). Sert au renommage multi-catégories, aux consignes de l'IA,
/// au bonus d'intérêt du montage et aux badges des miniatures.
/// </summary>
public sealed class LeonidaCatalog
{
    public static readonly string[] Categories = { "vehicules", "collectibles", "easter_eggs", "animaux", "monuments_lieux", "personnages", "armes_equipements", "activites_events", "culture_radios" };
    public static readonly Dictionary<string, string> CategoryNames = new()
    {
        ["vehicules"] = "Véhicules", ["collectibles"] = "Collectibles", ["easter_eggs"] = "Easter eggs", ["animaux"] = "Animaux",
        ["monuments_lieux"] = "Lieux & monuments", ["personnages"] = "Personnages", ["armes_equipements"] = "Armes & équipements",
        ["activites_events"] = "Activités & événements", ["culture_radios"] = "Radios & marques",
    };
    public const string RemoteUrl = "https://raw.githubusercontent.com/xavedu71/gta6-clip-namer/main/data/leonida_catalog.json";

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Base en service (null tant qu'elle n'est pas chargée).</summary>
    public static LeonidaCatalog? Current { get; set; }

    public string Version { get; private set; } = "";
    public List<CatalogEntry> Items { get; } = new();
    readonly string _userFile;

    LeonidaCatalog(string userFile) => _userFile = userFile;

    static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer");
    public static string DownloadedFile => Path.Combine(DataDir, "leonida_catalog.json");
    public static string UserFileDefault => Path.Combine(DataDir, "leonida_catalog-perso.json");

    /// <summary>Charge la base : version intégrée ou téléchargée (la plus récente), puis les ajouts perso.</summary>
    public static LeonidaCatalog Load(string? embeddedJson, string? userFile = null, string? downloaded = null)
    {
        var c = new LeonidaCatalog(userFile ?? UserFileDefault);
        downloaded ??= DownloadedFile;
        string? best = embeddedJson;
        try
        {
            if (File.Exists(downloaded))
            {
                var dl = File.ReadAllText(downloaded);
                if (best == null || string.CompareOrdinal(VersionOf(dl), VersionOf(best)) > 0) best = dl;
            }
        }
        catch { }
        if (best != null) c.Merge(best, user: false);
        try { if (File.Exists(c._userFile)) c.Merge(File.ReadAllText(c._userFile), user: true); } catch { }
        return c;
    }

    static string VersionOf(string json) { try { return JsonNode.Parse(json)?["version"]?.ToString() ?? ""; } catch { return ""; } }

    void Merge(string json, bool user)
    {
        var node = JsonNode.Parse(json);
        if (!user) Version = node?["version"]?.ToString() ?? Version;
        foreach (var it in node?["items"]?.AsArray() ?? new JsonArray())
        {
            var e = it.Deserialize<CatalogEntry>(Json);
            if (e == null || e.NomEn.Length == 0 && e.NomFr.Length == 0) continue;
            if (e.NomEn.Length == 0) e.NomEn = e.NomFr;
            if (e.NomFr.Length == 0) e.NomFr = e.NomEn;
            e.User = user;
            int i = Items.FindIndex(x => x.Id == e.Id || (x.Categorie == e.Categorie && Matcher.Norm(x.NomEn) == Matcher.Norm(e.NomEn)));
            if (i >= 0) { if (user) Items[i] = e; } else Items.Add(e);
        }
    }

    public Dictionary<string, int> Stats() => Categories.ToDictionary(c => c, c => Items.Count(e => e.Categorie == c));

    /// <summary>Recherche instantanée (nom FR / EN, région, mots-clés, indice), tolérante aux accents.</summary>
    public List<CatalogEntry> Search(string query, string? category = null, int limit = 200)
    {
        var q = Matcher.Norm(query ?? "");
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Items.Where(e => category is null or "" || e.Categorie == category)
                    .Select(e => (e, hay: Matcher.Norm($"{e.NomFr} {e.NomEn} {e.Region} {e.SousZone} {string.Join(' ', e.MotsClesVisuels)} {e.IndiceFr} {e.TagFichier}")))
                    .Where(x => words.All(w => x.hay.Contains(w)))
                    .OrderByDescending(x => Matcher.Norm(x.e.NomFr).StartsWith(q) || Matcher.Norm(x.e.NomEn).StartsWith(q))
                    .ThenBy(x => x.e.NomFr, StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), true))
                    .Take(limit).Select(x => x.e).ToList();
    }

    public CatalogEntry? Find(string name, string? category = null)
    {
        var n = Matcher.Norm(name);
        if (n.Length == 0) return null;
        var pool = Items.Where(e => category is null or "" || e.Categorie == category);
        return pool.FirstOrDefault(e => Matcher.Norm(e.NomEn) == n || Matcher.Norm(e.NomFr) == n)
               ?? pool.Select(e => (e, s: Math.Max(Matcher.Similarity(Matcher.Norm(e.NomEn), n), Matcher.Similarity(Matcher.Norm(e.NomFr), n))))
                      .Where(x => x.s >= 0.82).OrderByDescending(x => x.s).Select(x => x.e).FirstOrDefault();
    }

    /// <summary>Ajoute une fiche (utilisateur ou IA). Renvoie la fiche existante si elle y est déjà.</summary>
    public CatalogEntry Add(CatalogEntry e, bool learned = false)
    {
        if (!Categories.Contains(e.Categorie)) throw new ArgumentException("Catégorie inconnue : " + e.Categorie);
        if (e.NomEn.Length == 0) e.NomEn = e.NomFr;
        if (e.NomFr.Length == 0) e.NomFr = e.NomEn;
        var existing = Find(e.NomEn, e.Categorie);
        if (existing != null) return existing;
        e.Id = e.Id.Length > 0 ? e.Id : $"{e.Categorie[..3]}-{Slug(e.NomEn)}";
        if (e.TagFichier.Length == 0) e.TagFichier = DefaultTag(e.Categorie);
        if (e.Source.Length == 0) e.Source = learned ? "appris par l'IA" : "ajouté dans l'appli";
        if (e.Rarete.Length == 0) e.Rarete = learned ? "à vérifier" : "commun";
        e.User = true;
        Items.Add(e);
        SaveUser();
        return e;
    }

    public bool Remove(string id)
    {
        var e = Items.FirstOrDefault(x => x.Id == id && x.User);
        if (e == null) return false;
        Items.Remove(e); SaveUser(); return true;
    }

    void SaveUser()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_userFile)!);
        var doc = new JsonObject { ["version"] = "perso", ["items"] = JsonSerializer.SerializeToNode(Items.Where(x => x.User).ToList(), Json) };
        File.WriteAllText(_userFile, doc.ToJsonString(Json));
    }

    public static string DefaultTag(string cat) => cat switch
    {
        "vehicules" => "VEHICULE", "collectibles" => "COLLECTIBLE", "easter_eggs" => "EASTER EGG", "animaux" => "FAUNE",
        "monuments_lieux" => "LIEU", "personnages" => "PERSO", "armes_equipements" => "ARME", "activites_events" => "ACTIVITE", _ => "RADIO",
    };

    static string Slug(string s)
    {
        var n = Matcher.Norm(s).Replace(' ', '-');
        return n.Length > 0 ? n : Guid.NewGuid().ToString("N")[..8];
    }

    // ===================================================================== CSV (export / import)
    static readonly string[] CsvCols = { "id", "categorie", "nom_fr", "nom_en", "region", "sous_zone", "rarete", "mots_cles_visuels", "indice_fr", "indice_en", "tag_fichier", "source" };

    public void ExportCsv(string path, string? category = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(";", CsvCols));
        foreach (var e in Items.Where(x => category is null or "" || x.Categorie == category))
            sb.AppendLine(string.Join(";", new[] { e.Id, e.Categorie, e.NomFr, e.NomEn, e.Region, e.SousZone, e.Rarete, string.Join("|", e.MotsClesVisuels), e.IndiceFr, e.IndiceEn, e.TagFichier, e.Source }.Select(Csv)));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    static string Csv(string v) => v.Contains(';') || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

    /// <summary>Importe un CSV (même colonnes que l'export) : les nouvelles fiches rejoignent les ajouts perso. Renvoie le nombre ajouté.</summary>
    public int ImportCsv(string path)
    {
        var lines = File.ReadAllLines(path, Encoding.UTF8);
        if (lines.Length < 2) return 0;
        var head = SplitCsv(lines[0]).Select(h => h.Trim().TrimStart('﻿').ToLowerInvariant()).ToList();
        int Col(string n) => head.IndexOf(n);
        int added = 0;
        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var c = SplitCsv(line);
            string G(string n) { int i = Col(n); return i >= 0 && i < c.Count ? c[i].Trim() : ""; }
            var cat = G("categorie");
            if (!Categories.Contains(cat) || (G("nom_en").Length == 0 && G("nom_fr").Length == 0)) continue;
            int before = Items.Count;
            var e = new CatalogEntry
            {
                Id = G("id"), Categorie = cat, NomFr = G("nom_fr"), NomEn = G("nom_en"), Region = G("region"), SousZone = G("sous_zone"), Rarete = G("rarete"),
                MotsClesVisuels = G("mots_cles_visuels").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
                IndiceFr = G("indice_fr"), IndiceEn = G("indice_en"), TagFichier = G("tag_fichier"), Source = G("source"),
            };
            if (Items.Any(x => x.Id == e.Id && e.Id.Length > 0)) continue;
            Add(e);
            if (Items.Count > before) added++;
        }
        return added;
    }

    static List<string> SplitCsv(string line)
    {
        var res = new List<string>(); var cur = new StringBuilder(); bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (q) { if (ch == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; } else q = false; } else cur.Append(ch); }
            else if (ch == '"') q = true;
            else if (ch == ';') { res.Add(cur.ToString()); cur.Clear(); }
            else cur.Append(ch);
        }
        res.Add(cur.ToString());
        return res;
    }

    // ===================================================================== mise à jour depuis GitHub
    /// <summary>Télécharge la dernière base publiée sur GitHub (branche main). Renvoie (nouvelle version ?, version).</summary>
    public static async Task<(bool updated, string version, int count)> UpdateFromGitHubAsync(HttpClient http, string? embeddedVersion, CancellationToken ct)
    {
        var txt = await http.GetStringAsync(RemoteUrl + "?t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute, ct);
        var node = JsonNode.Parse(txt);
        var v = node?["version"]?.ToString() ?? "";
        int n = node?["items"]?.AsArray().Count ?? 0;
        if (n < 100) throw new InvalidOperationException("Base reçue incomplète.");
        var cur = File.Exists(DownloadedFile) ? VersionOf(File.ReadAllText(DownloadedFile)) : embeddedVersion ?? "";
        if (string.CompareOrdinal(v, cur) <= 0) return (false, cur, n);
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(DownloadedFile, txt);
        return (true, v, n);
    }

    // ===================================================================== pour l'IA
    /// <summary>Repères connus (easter eggs, lieux, personnages, animaux rares, collectibles) pour les consignes de l'IA.</summary>
    public string PromptHints(int max = 90)
    {
        var picks = Items.Where(e => e.Categorie is "easter_eggs" or "monuments_lieux" or "personnages" or "collectibles"
                                     || (e.Categorie == "animaux" && e.Rarete is "unique" or "rare"))
                         .OrderBy(e => Array.IndexOf(new[] { "easter_eggs", "personnages", "monuments_lieux", "collectibles", "animaux" }, e.Categorie))
                         .Take(max).Select(e => e.NomEn);
        return string.Join(", ", picks);
    }

    /// <summary>Liste numérotée des fiches (hors véhicules et armes) que l'IA peut reconnaître sur une image.</summary>
    public List<CatalogEntry> VisualCandidates() =>
        Items.Where(e => e.Categorie is "easter_eggs" or "animaux" or "monuments_lieux" or "personnages" or "collectibles" or "activites_events").ToList();

    /// <summary>Description courte d'un passage qui cite un élément rare de la base (pour le bonus d'intérêt du montage).</summary>
    public CatalogEntry? RareMention(string text)
    {
        var t = Words(text);
        if (t.Trim().Length == 0) return null;
        bool Has(string name) { var n = Words(StripParens(name)); return n.Trim().Length > 4 && t.Contains(n); }
        return Items.Where(e => e.Categorie is "easter_eggs" or "collectibles" || (e.Categorie == "animaux" && e.Rarete is "unique" or "rare"))
                    .FirstOrDefault(e => Has(e.NomEn) || Has(e.NomFr));
    }

    /// <summary>Mots normalisés entourés d'espaces (« Leonida Panther » → « leonlda panther »).</summary>
    static string Words(string s) => " " + string.Join(" ", Matcher.Tokens(s)) + " ";
    static string StripParens(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s*\(.*?\)", "");

    /// <summary>Élément de la base (hors véhicules) dont le nom est écrit dans le texte lu à l'écran (le plus long gagne).</summary>
    public CatalogEntry? MentionIn(string ocrText)
    {
        var t = Words(ocrText);
        if (t.Trim().Length < 4) return null;
        return Items.Where(e => e.Categorie != "vehicules")
                    .Select(e => (e, n: Words(StripParens(e.NomEn))))
                    .Where(x => x.n.Trim().Length >= 6 && t.Contains(x.n))
                    .OrderByDescending(x => x.n.Length).Select(x => x.e).FirstOrDefault();
    }

    /// <summary>Fiche vue comme un « véhicule » pour le renommage : le nom de fichier devient « [EASTER EGG][GRASSRIVERS] Skunk Ape ».</summary>
    public static Vehicle ToVehicle(CatalogEntry e) => new()
    {
        Name = e.NomEn, Make = "", Set = e.Region, Type = e.TagFichier, TypeFr = CategoryNames.GetValueOrDefault(e.Categorie, e.Categorie), Category = e.Categorie, Region = e.Region,
    };
}
