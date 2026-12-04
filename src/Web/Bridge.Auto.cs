using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>Onglet Montage auto : rushs de gameplay (jusqu'à 3 h), frise interactive, vidéo YouTube et shorts.</summary>
public sealed partial class WebBridge
{
    CancellationTokenSource? _acts;

    void RegisterAuto()
    {
        On("auto.list", _ => AutoList());
        On("auto.add", a => AutoAdd(StrList(a, "paths")));
        On("auto.remove", a => { var r = GetRush(a); _auto.Rushes.Remove(r); _auto.Save(); return AutoList(); });
        On("auto.select", a => RushDetail(GetRush(a)));
        On("auto.goal", a => { var r = GetRush(a); r.Goal = Str(a, "goal"); _auto.Save(); return null; });
        On("auto.options", a =>
        {
            var p = a?["options"] as JsonObject;
            if (p != null)
            {
                var merged = JsonSerializer.SerializeToNode(_auto.Settings, Json)!.AsObject();
                foreach (var kv in p) merged[kv.Key] = kv.Value?.DeepClone();
                _auto.Settings = merged.Deserialize<AutoSettings>(Json) ?? _auto.Settings;
                _auto.Save();
            }
            return _auto.Settings;
        });
        // frise : « auto » (choix de l'appli), « lock » (toujours gardé), « cut » (supprimé)
        On("auto.seg", a =>
        {
            var r = GetRush(a);
            int i = (int)Num(a, "index", -1);
            if (i < 0 || i >= r.Segs.Count) throw new BridgeException("GONE", "Passage introuvable.");
            var s = r.Segs[i];
            switch (Str(a, "mode"))
            {
                case "lock": s.Forced = true; s.Keep = true; break;
                case "cut": s.Forced = true; s.Keep = false; break;
                default:
                    s.Forced = false;
                    RushAnalyzer.ChooseForYouTube(r, _auto.Settings.YouTubeMinutes * 60);
                    break;
            }
            _auto.Save();
            return RushDetail(r);
        });
        OnAsync("auto.frame", async a =>
        {
            var r = GetRush(a);
            var ff = await FF();
            return new { url = FrameUrl(await FrameAsync(ff, r.Path, Num(a, "t"), 960, r.Duration)) };
        });
        OnAsync("auto.analyze", async a =>
        {
            if (_acts != null) { _acts.Cancel(); return new { stopped = true }; }
            var ids = StrList(a, "ids");
            var todo = ids.Count > 0 ? _auto.Rushes.Where(r => ids.Contains(r.Path)).ToList() : _auto.Rushes.Where(r => !r.Analyzed).ToList();
            if (todo.Count == 0) todo = _auto.Rushes.ToList();
            if (todo.Count == 0) throw new BridgeException("EMPTY", "Ajoute d'abord un rush.");
            var ff = await FF();
            var b = new AutoBuilder(ff, Settings, _auto.Settings);
            try
            {
                var ocr = new ClipAnalyzer(new Matcher(Array.Empty<Vehicle>()));
                b.Ocr = async (path, step, prog, ct) => (await ocr.ReadTimelineAsync(path, false, prog, ct, step)).frames;
            }
            catch { /* OCR Windows indisponible : analyse sans lire les textes */ }
            _acts = new CancellationTokenSource();
            Emit("busy", new { scope = "auto", on = true });
            try
            {
                var tok = _acts.Token;
                var prog = new Progress<(double p, string label)>(x => Progress("auto", x.p, x.label));
                await Task.Run(() => b.AnalyzeBatchAsync(todo, prog, tok));
                _auto.Save();
                Toast("Analyse terminée. Vérifie les passages sur la frise (verrouiller / supprimer), puis crée la vidéo." +
                      (b.Warning is string w ? "  ⚠ " + w : b.Ai != null ? $"  · {b.Ai.Name} a regardé les rushs" : "  · sans IA (Réglages → IA pour des descriptions et une voix off sur mesure)"), b.Warning != null ? "warn" : "ok");
            }
            catch (OperationCanceledException) { Toast("Analyse arrêtée.", "info"); }
            finally
            {
                _acts.Dispose(); _acts = null; _auto.Save();
                Emit("busy", new { scope = "auto", on = false }); Progress("auto", 0, "", true);
            }
            return AutoList();
        });
        On("auto.stop", _ => { _acts?.Cancel(); return null; });
        // production complète : 3 meilleures images HD (sans menus) pour les miniatures
        OnAsync("auto.bestFrames", async a =>
        {
            var r = GetRush(a);
            if (!r.Analyzed) throw new BridgeException("NOT_READY", "Analyse d'abord ce rush.");
            var ff = await FF();
            var b = new AutoBuilder(ff, Settings, _auto.Settings);
            var files = await b.BestFramesAsync(r, Math.Clamp((int)Num(a, "n", 3), 1, 6), CancellationToken.None);
            return new { files, name = r.Name };
        });
        OnAsync("auto.build", async a =>
        {
            if (_acts != null) throw new BridgeException("BUSY", "Un travail est déjà en cours.");
            var r = GetRush(a);
            bool youtube = Str(a, "kind", "youtube") == "youtube";
            if (!r.Analyzed) throw new BridgeException("NOT_READY", "Analyse d'abord ce rush.");
            var ff = await FF();
            NeedVoices();
            var b = new AutoBuilder(ff, Settings, _auto.Settings);
            _acts = new CancellationTokenSource();
            Emit("busy", new { scope = "auto", on = true });
            try
            {
                var tok = _acts.Token;
                var label = youtube ? $"Montage de la vidéo YouTube (encodage : {ff.EncoderLabel})…" : $"Montage des shorts (encodage : {ff.EncoderLabel})…";
                Progress("auto", 0, label, true);
                var prog = new Progress<double>(x => Progress("auto", x, label));
                var made = await Task.Run(() => youtube ? b.BuildYouTubeAsync(r, prog, tok) : b.BuildShortsAsync(r, prog, tok));
                Toast($"{made.Count} vidéo(s) créée(s) : {string.Join(" · ", made.Select(Path.GetFileName))}" + (b.Warning is string w ? "  ⚠ " + w : ""), "ok");
                if (made.Count > 0) Emit("dock.done", new { scope = "auto", file = made[0], dir = Path.GetDirectoryName(made[0]) });
                return new { files = made, dir = made.Count > 0 ? Path.GetDirectoryName(made[0]) : null };
            }
            catch (OperationCanceledException) { Toast("Montage arrêté.", "info"); return new { files = new List<string>(), dir = (string?)null }; }
            finally { _acts.Dispose(); _acts = null; Emit("busy", new { scope = "auto", on = false }); Progress("auto", 0, "", true); }
        });
        On("auto.openFolder", a =>
        {
            var root = Path.Combine(string.IsNullOrWhiteSpace(Settings.OutputDir) ? AppInfo.VideosDir : Settings.OutputDir, "Montage auto");
            var dir = root;
            var id = Str(a, "id");
            var r = _auto.Rushes.FirstOrDefault(x => x.Path == id);
            if (r != null && Directory.Exists(Path.Combine(root, VideoBuilder.SafeName(r.Name)))) dir = Path.Combine(root, VideoBuilder.SafeName(r.Name));
            try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch { }
            return null;
        });
    }

    Rush GetRush(JsonNode? a)
    {
        var id = Str(a, "id");
        return _auto.Rushes.FirstOrDefault(r => string.Equals(r.Path, id, StringComparison.OrdinalIgnoreCase))
               ?? throw new BridgeException("GONE", "Ce rush n'est plus dans la liste.");
    }

    public int AutoAdd(IEnumerable<string> paths)
    {
        int n = 0;
        foreach (var p in paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories) : new[] { p }))
        {
            if (!MediaFiles.IsVideo(p)) continue;
            if (_auto.Rushes.Any(r => string.Equals(r.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
            _auto.Rushes.Add(new Rush { Path = p }); n++;
        }
        _auto.Save();
        Emit("auto.list", AutoList());
        if (n > 0) Toast($"{n} rush(s) ajouté(s). Clique sur « Analyser » (plusieurs rushs : l'IA cherche d'abord le fil conducteur du lot).", "ok");
        return n;
    }

    object AutoList() => new
    {
        rushes = _auto.Rushes.Select(r => new
        {
            id = r.Path, name = r.Name, file = Path.GetFileName(r.Path), duration = r.Duration, durationText = Timeline.Stamp(r.Duration),
            status = r.Analyzed ? r.Status : "À analyser", analyzed = r.Analyzed, kept = Timeline.Stamp(r.KeptSeconds), story = r.Story,
        }).ToList(),
        options = _auto.Settings,
        busy = _acts != null,
    };

    object RushDetail(Rush r) => new
    {
        id = r.Path, name = r.Name, duration = r.Duration, goal = r.Goal, story = r.Story, status = r.Status, analyzed = r.Analyzed,
        kept = r.KeptSeconds, keptText = Timeline.Stamp(r.KeptSeconds),
        video = MediaUrl(r.Path),
        playable = Path.GetExtension(r.Path).ToLowerInvariant() is ".mp4" or ".webm" or ".mov" or ".m4v",
        segs = r.Segs.Select((s, i) => new
        {
            index = i, start = s.Start, end = s.End, cls = s.Class.ToString(), label = s.ClassLabel,
            keep = s.Keep, forced = s.Forced, key = s.Key,
            interest = s.AiInterest ?? Math.Round(s.Score * 10, 1), ai = s.AiInterest != null,
            desc = s.DescFr.Length > 0 ? s.DescFr : s.DescEn, events = s.Events,
            gamma = RushAnalyzer.Gamma(s.Luma), loud = Math.Round(s.Loudness),
        }).ToList(),
    };
}
