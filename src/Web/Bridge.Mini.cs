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
        On("mini.brief", BriefPresets);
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


    /// <summary>
    /// CTR-Optimizer : 3 combos « titre + concept visuel » (curiosité / mystère, contraste / avant-après, choc / enjeu fort).
    /// Règle anti-redondance : le texte de la miniature (0 à 4 mots en 16:9, 0 à 3 en 9:16) ne répète jamais le titre.
    /// </summary>
    /// <summary>10 types de miniatures, du plus sûr au plus audacieux (chacun noté par l'IA de 7 à 10).</summary>
    static readonly (string Id, string Name, string Angle)[] CtrTypes =
    {
        ("mystere", "Mystère / caché", "curiosite"), ("rarete", "Rareté / introuvable", "choc"), ("record", "Record / extrême", "choc"),
        ("avant_apres", "Avant / après", "contraste"), ("comparaison", "Comparaison / duel", "contraste"), ("danger", "Danger / enjeu", "choc"),
        ("lieu", "Lieu emblématique", "curiosite"), ("question", "Question / défi", "curiosite"), ("secret", "Secret / easter egg", "curiosite"),
        ("emotion", "Réaction / émotion", "contraste"),
    };

    /// <summary>Ce que l'analyse sait de la vidéo : véhicule / région du clip, fil conducteur et moments clés du rush, avec leurs instants.</summary>
    string AnalysisContext(JsonNode? a)
    {
        var sb = new StringBuilder();
        var clipId = Str(a, "clipId");
        var c = clipId.Length > 0 ? _proj.Clips.FirstOrDefault(x => string.Equals(x.Path, clipId, StringComparison.OrdinalIgnoreCase)) : null;
        if (c != null)
        {
            sb.AppendLine($"Clip analysé : véhicule « {(c.VehicleName.Length > 0 ? c.VehicleName : "inconnu")} »{(c.Region.Length > 0 ? ", région " + c.Region : "")}, durée {c.Duration:0} s.");
            if (c.MapStart >= 0) sb.AppendLine($"Carte du jeu de {c.MapStart:0.0} s à {c.MapEnd:0.0} s, véhicule révélé ensuite.");
            if (c.HintFr.Length > 0 || c.Hint.Length > 0) sb.AppendLine("Indice de lieu : " + (c.HintFr.Length > 0 ? c.HintFr : c.Hint));
        }
        var rushId = Str(a, "rushId");
        var r = rushId.Length > 0 ? _auto.Rushes.FirstOrDefault(x => string.Equals(x.Path, rushId, StringComparison.OrdinalIgnoreCase)) : null;
        if (r != null)
        {
            sb.AppendLine($"Rush analysé ({r.Duration / 60:0.0} min){(r.Goal.Length > 0 ? ", but : " + r.Goal : "")}.");
            if (r.Story.Length > 0) sb.AppendLine("Fil conducteur : " + r.Story);
            foreach (var s in r.Segs.Where(s => s.Keep && s.DescFr.Length > 0).OrderByDescending(s => (s.Key ? 2 : 0) + (s.AiInterest ?? s.Score)).Take(8).OrderBy(s => s.Start))
                sb.AppendLine($"- {s.Start:0} s{(s.Key ? " (moment clé)" : "")} : {s.DescFr}");
            foreach (var e in r.GameEvents.Where(e => e.Strong).Take(5)) sb.AppendLine($"- {e.T:0} s, texte du jeu : {e.Text}");
        }
        return sb.ToString();
    }

    /// <summary>Pré-réponses du questionnaire CTR (2 à 3 par question), tirées de l'analyse du clip / rush quand elle existe.</summary>
    object BriefPresets(JsonNode? a)
    {
        var angles = new List<string>(); var texts = new List<string>();
        var clipId = Str(a, "clipId");
        var c = clipId.Length > 0 ? _proj.Clips.FirstOrDefault(x => string.Equals(x.Path, clipId, StringComparison.OrdinalIgnoreCase)) : null;
        if (c != null && c.VehicleName.Length > 0)
        {
            angles.Add($"Où trouver la {c.VehicleName}");
            if (c.Region.Length > 0) angles.Add($"La {c.VehicleName} cachée à {c.Region}");
            texts.Add("INTROUVABLE");
        }
        var rushId = Str(a, "rushId");
        var r = rushId.Length > 0 ? _auto.Rushes.FirstOrDefault(x => string.Equals(x.Path, rushId, StringComparison.OrdinalIgnoreCase)) : null;
        if (r != null)
        {
            if (r.Goal.Length > 0) angles.Add(r.Goal);
            foreach (var s in r.Segs.Where(s => s.Key && s.DescFr.Length > 0).Take(2)) angles.Add(s.DescFr.Length > 60 ? s.DescFr[..60] + "…" : s.DescFr);
        }
        foreach (var g in new[] { "Le véhicule le plus rare de GTA 6", "Un secret de Leonida", "Mon meilleur moment" }) if (angles.Count < 3) angles.Add(g);
        foreach (var g in new[] { "ULTRA RARE", "SECRET", "IL EXISTE ?" }) if (texts.Count < 3 && !texts.Contains(g)) texts.Add(g);
        return new
        {
            questions = new object[]
            {
                new { id = "angle", label = "Sujet / angle de la vidéo", options = angles.Distinct().Take(3) },
                new { id = "emotion", label = "Émotion recherchée", options = new[] { "Curiosité", "Choc / surprise", "Fierté / exploit" } },
                new { id = "scene", label = "Mise en scène", options = new[] { "Gros plan sur le sujet", "Sujet + décor du lieu", "Avant / après" } },
                new { id = "text", label = "Texte de la miniature (0 à 4 mots, complète le titre)", options = texts.Take(3) },
            },
        };
    }

    async Task<object> CtrAsync(JsonNode? a)
    {
        var ai = AiFactory.Create(Settings) ?? throw new BridgeException("AI", "Active l'IA (Réglages → IA) pour le CTR-Optimizer.");
        var path = await ReadableImageAsync(Str(a, "path"));
        bool vertical = Str(a, "format") == "short";
        int maxWords = vertical ? 3 : 4;
        var lang = Str(a, "lang", "fr");
        var context = Str(a, "context");
        var analysis = AnalysisContext(a);
        var hints = LeonidaCatalog.Current?.PromptHints(60) ?? "";
        var sb = new StringBuilder();
        sb.AppendLine($"Miniature {(vertical ? "Short / TikTok 9:16" : "YouTube 16:9")} pour une vidéo GTA 6, en {(lang == "en" ? "anglais" : "français")}.");
        if (context.Length > 0) sb.AppendLine("Titre ou sujet donné par le créateur : " + context);
        var brief = Str(a, "brief");
        if (brief.Length > 0) sb.AppendLine("CHOIX DU CRÉATEUR (à respecter en priorité) :\n" + brief);
        if (a?["vehicles"] is JsonArray va && va.Count > 0) sb.AppendLine("Véhicules à montrer ensemble sur la miniature : " + string.Join(", ", va.Select(v => v?.ToString()).Take(5)) + ".");
        if (analysis.Length > 0) sb.AppendLine("ANALYSE RÉELLE DE LA VIDÉO (base-toi dessus, pas sur des idées génériques) :\n" + analysis);
        if (hints.Length > 0) sb.AppendLine("Repères connus du jeu (noms exacts) : " + hints);
        sb.AppendLine("Propose exactement 10 miniatures, une par type, dans cet ordre (champ \"type\") : " + string.Join(", ", CtrTypes.Select(t => $"\"{t.Id}\" ({t.Name})")) + ".");
        sb.AppendLine($"Pour chacune : \"title\" = titre de la vidéo YouTube (40 à 70 caractères, honnête par rapport à la vidéo) ; \"text\" = accroche de la miniature de 0 à {maxWords} mots en MAJUSCULES, " +
                      "qui COMPLÈTE le titre sans JAMAIS le répéter (aucun mot important en commun) ; \"concept\" = idée visuelle en 8 à 16 mots, tirée de l'analyse ; " +
                      "\"element\" = l'unique élément d'attention : \"fleche\", \"cercle\" ou \"badge\" ; \"badge\" = 1 à 2 mots si element = badge ; " +
                      "\"style\" = neon, ocean, wanted, loading, clean ou mystere ; \"behind\" = true si le texte passe derrière le sujet ; " +
                      "\"scores\" = notes sur 10 de \"lisibilite\" (lisible en 1 s sur mobile), \"contraste\", \"synergie\" (titre + miniature sans répétition), \"hook\" ; " +
                      "\"score\" = note globale sur 10 entre 7.0 et 10.0, sévère et honnête. Le texte ne va jamais en bas à droite (minuteur YouTube).");
        sb.AppendLine("Règle des 3 éléments : sujet principal + 1 élément d'attention + texte. Rien d'autre.");
        sb.AppendLine("JSON : {\"combos\":[{\"type\":\"mystere\",\"title\":\"…\",\"text\":\"…\",\"concept\":\"…\",\"element\":\"fleche\",\"badge\":\"\",\"style\":\"mystere\",\"behind\":false,\"scores\":{\"lisibilite\":9,\"contraste\":8,\"synergie\":9,\"hook\":8},\"score\":8.6}, …]}");
        JsonNode node;
        try { node = AiFactory.ParseJson(await ai.AskAsync("Tu es un expert des miniatures YouTube gaming à fort taux de clic (CTR), honnête avec le spectateur.", sb.ToString(), new[] { RenameService.JpegForAi(path, 1024) }, true, CancellationToken.None)); }
        catch (AiException ex) { throw new BridgeException("AI", ex.Message); }
        var combos = new List<(double Score, object Combo)>();
        var seen = new HashSet<string>();
        int k = 0;
        foreach (var c in node["combos"] as JsonArray ?? new JsonArray())
        {
            var type = c?["type"]?.ToString() ?? "";
            var t = CtrTypes.FirstOrDefault(x => x.Id == type);
            if (t.Id == null || !seen.Add(t.Id)) { t = CtrTypes.FirstOrDefault(x => !seen.Contains(x.Id)); if (t.Id == null) break; seen.Add(t.Id); }
            var title = c?["title"]?.ToString()?.Trim() ?? "";
            var text = CtrRules.ThumbText(c?["text"]?.ToString() ?? "", title, maxWords);
            var el = c?["element"]?.ToString() ?? "badge";
            var style = c?["style"]?.ToString() ?? "neon";
            double Sc(JsonNode? n) => double.TryParse(n?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 7.5;
            var sc = c?["scores"];
            double score = Math.Round(Math.Clamp(Sc(c?["score"]), 7, 10), 1);
            combos.Add((score, new
            {
                type = t.Id, typeName = t.Name, angle = t.Angle, score, title, text, concept = c?["concept"]?.ToString() ?? "",
                scores = new { lisibilite = Math.Clamp(Sc(sc?["lisibilite"]), 0, 10), contraste = Math.Clamp(Sc(sc?["contraste"]), 0, 10), synergie = Math.Clamp(Sc(sc?["synergie"]), 0, 10), hook = Math.Clamp(Sc(sc?["hook"]), 0, 10) },
                element = el is "fleche" or "cercle" or "badge" ? el : "badge", badge = (c?["badge"]?.ToString() ?? "").ToUpperInvariant(),
                style = style is "neon" or "ocean" or "wanted" or "loading" or "clean" or "mystere" ? style : "neon",
                behind = c?["behind"]?.ToString() is "true" or "True",
            }));
            if (++k == 10) break;
        }
        if (combos.Count == 0) throw new BridgeException("AI", "L'IA n'a pas proposé de miniature, réessaie.");
        return combos.OrderByDescending(x => x.Score).Select(x => x.Combo).ToList();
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
