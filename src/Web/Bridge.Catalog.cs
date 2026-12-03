using System.Diagnostics;

namespace GtaClipNamer;

/// <summary>Base Leonida (9 catégories) : chargement, explorateur des Réglages, ajouts, import / export CSV, mise à jour GitHub.</summary>
public sealed partial class WebBridge
{
    static string? _embeddedCatalog;

    static string? EmbeddedCatalog()
    {
        if (_embeddedCatalog != null) return _embeddedCatalog;
        using var s = typeof(WebBridge).Assembly.GetManifestResourceStream("leonida_catalog.json");
        if (s == null) return null;
        using var rd = new StreamReader(s);
        return _embeddedCatalog = rd.ReadToEnd();
    }

    /// <summary>Charge la base et la branche sur l'IA (repères, bonus d'intérêt, lieux de la voix off).</summary>
    public static LeonidaCatalog LoadCatalog()
    {
        var cat = LeonidaCatalog.Load(EmbeddedCatalog());
        LeonidaCatalog.Current = cat;
        var hints = cat.PromptHints();
        var places = string.Join(", ", cat.Items.Where(e => e.Categorie == "monuments_lieux").Select(e => e.NomEn).Take(60));
        AutoAi.LeonidaHints = () => hints;
        AutoAi.RareBoost = text => LeonidaCatalog.Current?.RareMention(text)?.NomEn;
        Narrator.PlaceHints = () => places;
        return cat;
    }

    static object EntryDto(CatalogEntry e) => new
    {
        e.Id, e.Categorie, e.NomFr, e.NomEn, e.Region, e.SousZone, e.Rarete, mots = e.MotsClesVisuels, e.IndiceFr, e.TagFichier, e.Source, e.User,
    };

    void RegisterCatalog()
    {
        try { LoadCatalog(); } catch (Exception ex) { RenameService.Journal("BASE LEONIDA ERREUR : " + ex.Message); }
        LeonidaCatalog Cat() => LeonidaCatalog.Current ?? LoadCatalog();
        // à chaque démarrage : nouvelle version de la base sur GitHub ? (en arrière-plan, sans Internet = rien)
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(4000);
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var (updated, version, count) = await LeonidaCatalog.UpdateFromGitHubAsync(AiFactory.Http, JsonVersion(EmbeddedCatalog()), cts.Token);
                if (!updated) return;
                LoadCatalog();
                Toast($"📚 Base Leonida mise à jour : version {version} ({count} éléments).", "ok");
            }
            catch (Exception ex) { RenameService.Journal("BASE LEONIDA : pas de mise à jour au démarrage (" + ex.Message + ")"); }
        });
        On("catalog.stats", _ =>
        {
            var c = Cat();
            return new
            {
                version = c.Version, total = c.Items.Count, user = c.Items.Count(x => x.User),
                counts = c.Stats(), names = LeonidaCatalog.CategoryNames,
            };
        });
        On("catalog.search", a => Cat().Search(Str(a, "q"), Str(a, "cat"), 300).Select(EntryDto).ToList());
        On("catalog.add", a =>
        {
            var e = new CatalogEntry
            {
                Categorie = Str(a, "categorie"), NomFr = Str(a, "nomFr").Trim(), NomEn = Str(a, "nomEn").Trim(), Region = Str(a, "region").Trim(),
                SousZone = Str(a, "sousZone").Trim(), Rarete = Str(a, "rarete").Trim(), IndiceFr = Str(a, "indiceFr").Trim(),
                MotsClesVisuels = Str(a, "mots").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            };
            if (e.NomFr.Length == 0 && e.NomEn.Length == 0) throw new BridgeException("CATALOG", "Donne au moins un nom.");
            try { return EntryDto(Cat().Add(e)); }
            catch (ArgumentException ex) { throw new BridgeException("CATALOG", ex.Message); }
        });
        On("catalog.remove", a => Cat().Remove(Str(a, "id")));
        On("catalog.export", a =>
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), AppInfo.Name);
            Directory.CreateDirectory(dir);
            var cat = Str(a, "cat");
            var file = Path.Combine(dir, $"Base Leonida{(cat.Length > 0 ? " - " + cat : "")} {DateTime.Now:yyyy-MM-dd}.csv");
            Cat().ExportCsv(file, cat);
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true }); } catch { }
            return new { file };
        });
        On("catalog.import", a =>
        {
            var path = Str(a, "path");
            if (!File.Exists(path)) throw new BridgeException("CATALOG", "Fichier introuvable.");
            int n = Cat().ImportCsv(path);
            return new { added = n };
        });
        OnAsync("catalog.update", async _ =>
        {
            try
            {
                var (updated, version, count) = await LeonidaCatalog.UpdateFromGitHubAsync(AiFactory.Http, JsonVersion(EmbeddedCatalog()), CancellationToken.None);
                if (updated) LoadCatalog();
                return new { updated, version, count };
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
            {
                throw new BridgeException("CATALOG", "Mise à jour impossible : " + ex.Message);
            }
        });
    }

    static string JsonVersion(string? json)
    {
        try { return json == null ? "" : System.Text.Json.Nodes.JsonNode.Parse(json)?["version"]?.ToString() ?? ""; } catch { return ""; }
    }
}
