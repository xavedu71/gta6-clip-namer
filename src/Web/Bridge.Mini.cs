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
    static string MiniCache => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "cache", "mini");

    string ThumbsRoot => string.IsNullOrWhiteSpace(Settings.ThumbDir)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AppInfo.Name, "Miniatures")
        : Settings.ThumbDir;

    void RegisterMini()
    {
        // erreurs de l'interface écrites dans le journal (diagnostic sans avoir l'écran sous les yeux)
        On("ui.log", a => { RenameService.Journal("UI : " + Str(a, "text")); return null; });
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
