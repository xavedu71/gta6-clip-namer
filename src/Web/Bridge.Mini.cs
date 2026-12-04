using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>
/// Onglet Mini-Maker : détourage parfait d'une image GTA (personnage, véhicule…) puis miniatures YouTube / Shorts
/// composées dans la page (canvas) et enregistrées ici.
/// </summary>
public sealed partial class WebBridge
{
    BackgroundRemover? _remover;

    /// <summary>Dossier de l'interface (servi sur https://app.leonida/).</summary>
    public static string UiDir { get; set; } = "";

    /// <summary>
    /// Copie une image dans ui/work et renvoie son adresse relative à la page : même origine que l'interface,
    /// donc le canvas peut l'utiliser et exporter la miniature sans être « bloqué » par le navigateur.
    /// </summary>
    static string WorkUrl(string file)
    {
        var dir = Path.Combine(UiDir, "work");
        Directory.CreateDirectory(dir);
        var name = $"{(uint)(file + File.GetLastWriteTimeUtc(file).Ticks).GetHashCode():x8}{Path.GetExtension(file).ToLowerInvariant()}";
        var dst = Path.Combine(dir, name);
        if (!File.Exists(dst)) File.Copy(file, dst, true);
        return "work/" + name;
    }
    static string MyFonts => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "fonts");

    /// <summary>Pricedown sur ce PC : choisie dans l'appli, installée pour tous ou « pour moi seul » (dossier Fonts de l'utilisateur, que le navigateur ne voit pas).</summary>
    static string? PricedownFile()
    {
        var dirs = new[] { MyFonts, Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts") };
        foreach (var d in dirs.Where(Directory.Exists))
            foreach (var f in Directory.EnumerateFiles(d))
                if (Path.GetFileName(f).Contains("pricedown", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(Path.GetExtension(f), @"^\.(otf|ttf)$", RegexOptions.IgnoreCase)) return f;
        return null;
    }
    static string MiniCache => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "cache", "mini");

    string ThumbsRoot => string.IsNullOrWhiteSpace(Settings.ThumbDir)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AppInfo.Name, "Miniatures")
        : Settings.ThumbDir;

    void RegisterMini()
    {
        // erreurs de l'interface écrites dans le journal (diagnostic sans avoir l'écran sous les yeux)
        On("ui.log", a => { RenameService.Journal("UI : " + Str(a, "text")); return null; });
        On("mini.font", _ => PricedownFile() is string f ? new { url = WorkUrl(f) } : new { url = (string?)null });
        On("mini.fontPick", a =>
        {
            var src = Str(a, "path");
            if (!File.Exists(src) || !Regex.IsMatch(Path.GetExtension(src), @"^\.(otf|ttf)$", RegexOptions.IgnoreCase)) throw new BridgeException("FONT", "Choisis le fichier de la police (.otf ou .ttf).");
            Directory.CreateDirectory(MyFonts);
            var dst = Path.Combine(MyFonts, "pricedown" + Path.GetExtension(src).ToLowerInvariant());
            File.Copy(src, dst, true);
            return new { url = WorkUrl(dst) };
        });
        On("mini.status", _ => new { model = BackgroundRemover.ModelInstalled, dir = ThumbsRoot });
        OnAsync("mini.install", async _ =>
        {
            Progress("engine", 0, $"Téléchargement des modèles de détourage (≈ {BackgroundRemover.MissingMb} Mo, une seule fois)…", true);
            await BackgroundRemover.DownloadModelAsync(new Progress<double>(p => Progress("engine", p, $"Téléchargement du modèle de détourage… {p:P0}")), CancellationToken.None);
            Progress("engine", 1, "Modèle de détourage prêt.", true);
            return new { model = true };
        });
        // ouvrir une image : son adresse pour la page (aperçu, retouche)
        OnAsync("mini.open", async a =>
        {
            var path = await ReadableImageAsync(Str(a, "path"));
            var (w, h) = ImageSize(path);
            return new { path, url = WorkUrl(path), width = w, height = h };
        });
        OnAsync("mini.cut", async a =>
        {
            if (!BackgroundRemover.ModelInstalled)
                throw new BridgeException("NEED_MODEL", $"Le détourage se fait sur ton PC (rien n'est envoyé sur Internet) avec des modèles d'IA à télécharger une seule fois (≈ {BackgroundRemover.MissingMb} Mo).");
            var path = await ReadableImageAsync(Str(a, "path"));
            _remover ??= new BackgroundRemover();
            Progress("mini", 0, "Détourage en cours…", true);
            try
            {
                var mode = Str(a, "mode", "auto");
                var r = await _remover.CutAsync(path, MiniCache, CancellationToken.None, mode is "person" or "object" ? mode : "auto");
                return new
                {
                    cutPath = r.CutPath, cutUrl = WorkUrl(r.CutPath), x = r.X, y = r.Y, w = r.Width, h = r.Height,
                    sw = r.SourceWidth, sh = r.SourceHeight, seconds = Math.Round(r.Seconds, 1), person = _remover.LastWasPerson, srcUrl = WorkUrl(path), srcPath = path,
                };
            }
            catch (Exception ex) when (ex is not BridgeException)
            {
                RenameService.Journal("DÉTOURAGE ERREUR : " + ex);
                throw new BridgeException("CUT", "Détourage impossible : " + ex.Message);
            }
            finally { Progress("mini", 0, "", true); }
        });
        // enregistre une image produite par la page (miniature, détourage retouché) : data URL PNG ou JPEG
        On("mini.save", a =>
        {
            var data = Str(a, "data");
            int comma = data.IndexOf(',');
            if (!data.StartsWith("data:image/") || comma < 0) throw new BridgeException("SAVE", "Image invalide.");
            var bytes = Convert.FromBase64String(data[(comma + 1)..]);
            var ext = data.StartsWith("data:image/png") ? ".png" : ".jpg";
            var kind = Str(a, "kind", "youtube");
            var dir = Path.Combine(ThumbsRoot, kind switch { "short" => "Shorts", "cut" => "Détourages", _ => "YouTube" });
            Directory.CreateDirectory(dir);
            var name = Str(a, "name", "miniature");
            foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '-');
            name = name.Trim();
            if (name.Length == 0) name = "miniature";
            var file = Path.Combine(dir, name + ext);
            int k = 2;
            while (File.Exists(file)) file = Path.Combine(dir, $"{name} ({k++}){ext}");
            File.WriteAllBytes(file, bytes);
            return new { file, dir, kb = bytes.Length / 1024 };
        });
        On("mini.openFolder", a =>
        {
            var dir = Str(a, "dir"); if (dir.Length == 0) dir = ThumbsRoot;
            try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch { }
            return null;
        });
        OnAsync("mini.ctr", async a => await CtrAsync(a));
        OnAsync("mini.style", async a => await StyleAsync(a));
        // idées de textes par l'IA, qui regarde l'image
        OnAsync("mini.ideas", async a =>
        {
            var ai = AiFactory.Create(Settings) ?? throw new BridgeException("AI", "Choisis une IA dans Réglages → IA pour avoir des idées de titres.");
            var path = await ReadableImageAsync(Str(a, "path"));
            var lang = Str(a, "lang", "fr");
            var context = Str(a, "context");
            var jpeg = RenameService.JpegForAi(path, 1024);
            var sb = new StringBuilder();
            sb.AppendLine($"Image tirée de GTA 6 (Leonida, Vice City). Écris des textes de MINIATURE YouTube / Shorts en {(lang == "en" ? "anglais" : "français")}, style gaming tendance 2026 :");
            sb.AppendLine("- très courts : ligne 1 de 1 à 3 mots, ligne 2 de 1 à 3 mots, en MAJUSCULES, percutants, qui donnent envie de cliquer sans mentir sur l'image ;");
            sb.AppendLine("- varie les angles : secret / caché, rareté, défi, record, comparaison, réaction, lieu exact, « 1 seul dans le jeu » ;");
            sb.AppendLine("- \"badge\" = 1 à 3 mots en petit (ex. « NOUVEAU », « INTROUVABLE », « EASTER EGG »).");
            if (context.Length > 0) sb.AppendLine("Sujet de la vidéo (dit par le créateur) : " + context);
            sb.AppendLine("JSON : {\"ideas\":[{\"l1\":\"…\",\"l2\":\"…\",\"badge\":\"…\"}] } avec 6 idées.");
            try
            {
                var node = AiFactory.ParseJson(await ai.AskAsync("Tu es un expert des miniatures YouTube gaming à fort taux de clic.", sb.ToString(), new[] { jpeg }, true, CancellationToken.None));
                return (node["ideas"] as JsonArray ?? new JsonArray())
                    .Select(x => new { l1 = x?["l1"]?.ToString() ?? "", l2 = x?["l2"]?.ToString() ?? "", badge = x?["badge"]?.ToString() ?? "" })
                    .Where(x => x.l1.Length > 0).Take(8).ToList();
            }
            catch (AiException ex) { throw new BridgeException("AI", ex.Message); }
        });
    }

    static readonly string[] Angles = { "curiosite", "contraste", "choc" };

    /// <summary>
    /// CTR-Optimizer : 3 combos « titre + concept visuel » (curiosité / mystère, contraste / avant-après, choc / enjeu fort).
    /// Règle anti-redondance : le texte de la miniature (0 à 4 mots en 16:9, 0 à 3 en 9:16) ne répète jamais le titre.
    /// </summary>
    async Task<object> CtrAsync(JsonNode? a)
    {
        var ai = AiFactory.Create(Settings) ?? throw new BridgeException("AI", "Active l'IA (Réglages → IA) pour le CTR-Optimizer.");
        var path = await ReadableImageAsync(Str(a, "path"));
        bool vertical = Str(a, "format") == "short";
        int maxWords = vertical ? 3 : 4;
        var lang = Str(a, "lang", "fr");
        var context = Str(a, "context");
        var hints = LeonidaCatalog.Current?.PromptHints(60) ?? "";
        var sb = new StringBuilder();
        sb.AppendLine($"Miniature {(vertical ? "Short / TikTok 9:16" : "YouTube 16:9")} pour une vidéo GTA 6, en {(lang == "en" ? "anglais" : "français")}.");
        if (context.Length > 0) sb.AppendLine("Sujet de la vidéo (dit par le créateur) : " + context);
        if (hints.Length > 0) sb.AppendLine("Repères connus du jeu (noms exacts) : " + hints);
        sb.AppendLine("Propose 3 combos, un par angle psychologique :");
        sb.AppendLine("1. \"curiosite\" : curiosité / mystère (on veut savoir ce qui est caché) ;");
        sb.AppendLine("2. \"contraste\" : contraste / avant-après / comparaison ;");
        sb.AppendLine("3. \"choc\" : choc / enjeu fort (record, danger, introuvable).");
        sb.AppendLine($"Pour chacun : \"title\" = titre de la vidéo YouTube (40 à 70 caractères, honnête par rapport à l'image) ; \"text\" = texte de la miniature de 0 à {maxWords} mots en MAJUSCULES, " +
                      "qui COMPLÈTE le titre sans JAMAIS le répéter (aucun mot important en commun) ; \"concept\" = idée visuelle en 8 à 16 mots ; " +
                      "\"element\" = l'unique élément d'attention : \"fleche\", \"cercle\" ou \"badge\" ; \"badge\" = 1 à 2 mots si element = badge ; " +
                      "\"style\" = un style parmi neon, ocean, wanted, loading, clean, mystere ; \"behind\" = true si le texte passe derrière le sujet.");
        sb.AppendLine("Règle des 3 éléments : sujet principal + 1 élément d'attention + texte. Rien d'autre.");
        sb.AppendLine("JSON : {\"combos\":[{\"angle\":\"curiosite\",\"title\":\"…\",\"text\":\"…\",\"concept\":\"…\",\"element\":\"fleche\",\"badge\":\"\",\"style\":\"mystere\",\"behind\":false}, …]}");
        JsonNode node;
        try { node = AiFactory.ParseJson(await ai.AskAsync("Tu es un expert des miniatures YouTube gaming à fort taux de clic (CTR), honnête avec le spectateur.", sb.ToString(), new[] { RenameService.JpegForAi(path, 1024) }, true, CancellationToken.None)); }
        catch (AiException ex) { throw new BridgeException("AI", ex.Message); }
        var combos = new List<object>();
        int k = 0;
        foreach (var c in node["combos"] as JsonArray ?? new JsonArray())
        {
            var title = c?["title"]?.ToString()?.Trim() ?? "";
            var text = CtrRules.ThumbText(c?["text"]?.ToString() ?? "", title, maxWords);
            var angle = c?["angle"]?.ToString() ?? Angles[Math.Min(k, 2)];
            var el = c?["element"]?.ToString() ?? "badge";
            var style = c?["style"]?.ToString() ?? "neon";
            combos.Add(new
            {
                angle = Angles.Contains(angle) ? angle : Angles[Math.Min(k, 2)], title, text, concept = c?["concept"]?.ToString() ?? "",
                element = el is "fleche" or "cercle" or "badge" ? el : "badge", badge = (c?["badge"]?.ToString() ?? "").ToUpperInvariant(),
                style = style is "neon" or "ocean" or "wanted" or "loading" or "clean" or "mystere" ? style : "neon",
                behind = c?["behind"]?.ToString() is "true" or "True",
            });
            if (++k == 3) break;
        }
        if (combos.Count == 0) throw new BridgeException("AI", "L'IA n'a pas proposé de combo, réessaie.");
        return combos;
    }

    /// <summary>Style de miniature décrit par une phrase libre ou copié d'une miniature de référence (couleurs, effets, ambiance).</summary>
    async Task<object> StyleAsync(JsonNode? a)
    {
        var ai = AiFactory.Create(Settings) ?? throw new BridgeException("AI", "Active l'IA (Réglages → IA) pour créer un style.");
        var prompt = Str(a, "prompt").Trim();
        var refPath = Str(a, "refPath");
        var images = new List<byte[]>();
        if (refPath.Length > 0) images.Add(RenameService.JpegForAi(await ReadableImageAsync(refPath), 1024));
        if (prompt.Length == 0 && images.Count == 0) throw new BridgeException("STYLE", "Décris le style voulu ou choisis une miniature de référence.");
        var sb = new StringBuilder();
        sb.AppendLine(images.Count > 0 ? "Analyse le STYLE de cette miniature de référence (pas son sujet) pour le reproduire sur une miniature GTA 6 : palette, effets, ambiance."
                                       : "Crée un style de miniature GTA 6 d'après cette demande : " + prompt);
        if (images.Count > 0 && prompt.Length > 0) sb.AppendLine("Précision du créateur : " + prompt);
        sb.AppendLine("Couleurs en hexadécimal (#RRGGBB). JSON : {\"name\":\"2 à 3 mots\",\"base\":\"neon|ocean|wanted|loading|clean|mystere\",\"accent\":\"#…\",\"title1\":\"#…\",\"title2\":\"#…\"," +
                      "\"stroke\":\"#…\",\"extrude\":\"#…\",\"badge\":\"#…\",\"grade1\":\"#…\",\"grade2\":\"#…\",\"gradeStrength\":0 à 1,\"rays\":true|false,\"halftone\":true|false," +
                      "\"palms\":true|false,\"sun\":true|false,\"stars\":true|false,\"bokeh\":true|false,\"vignette\":0 à 1,\"blur\":0 à 30,\"brightness\":30 à 130,\"contrast\":0.8 à 1.6}");
        try { return AiFactory.ParseJson(await ai.AskAsync("Tu es directeur artistique de miniatures YouTube gaming.", sb.ToString(), images, true, CancellationToken.None)); }
        catch (AiException ex) { throw new BridgeException("AI", ex.Message); }
    }

    /// <summary>Image lisible par Windows (les WebP / AVIF / HEIC sont convertis en PNG par ffmpeg).</summary>
    async Task<string> ReadableImageAsync(string path)
    {
        if (!File.Exists(path)) throw new BridgeException("GONE", "Image introuvable.");
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".jpg" or ".jpeg" or ".png" or ".bmp") return path;
        var ff = await FF();
        Directory.CreateDirectory(MiniCache);
        var outp = Path.Combine(MiniCache, $"{(uint)path.GetHashCode():x8}.png");
        if (!File.Exists(outp))
            await ff.RunAsync(new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-y", "-i", path, "-frames:v", "1", outp }, null, 0, CancellationToken.None);
        if (!File.Exists(outp)) throw new BridgeException("FORMAT", "Format d'image non pris en charge.");
        return outp;
    }

    static (int w, int h) ImageSize(string path)
    {
        try { using var fs = File.OpenRead(path); using var img = System.Drawing.Image.FromStream(fs, false, false); return (img.Width, img.Height); }
        catch { return (0, 0); }
    }
}
