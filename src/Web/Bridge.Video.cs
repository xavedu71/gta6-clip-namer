using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GtaClipNamer;

/// <summary>Onglet Montage véhicules : shorts 1:01 et vidéos YouTube par région.</summary>
public sealed partial class WebBridge
{
    CancellationTokenSource? _vcts;
    static readonly Regex RenamedName = new(@"^\[[^\]]*\]\[[^\]]*\]\s*(.+?)(\s*\(\d+\))?$", RegexOptions.Compiled);
    static string FramesDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "cache", "frames");

    void RegisterVideo()
    {
        On("video.list", _ => VideoList());
        On("video.add", a => VideoAdd(StrList(a, "paths")));
        On("video.remove", a => { var c = Clip(a); _proj.Clips.Remove(c); _proj.Save(); return VideoList(); });
        On("video.select", a => ClipDetail(Clip(a)));
        On("video.update", a =>
        {
            var c = Clip(a);
            var p = a?["patch"] as JsonObject ?? new JsonObject();
            if (p.ContainsKey("vehicle")) { var v = VehicleById(p); c.VehicleName = v?.Name ?? ""; ApplyRegionMemory(c); }
            if (p.ContainsKey("region"))
            {
                c.Region = Str(p, "region");
                if (c.VehicleName.Length > 0 && c.Region.Length > 0) _proj.VehicleRegions[c.VehicleName] = c.Region;
            }
            if (p.ContainsKey("mapStart") || p.ContainsKey("mapEnd"))
            {
                double st = Math.Max(0, Num(p, "mapStart", c.MapStart));
                double en = Num(p, "mapEnd", c.MapEnd);
                c.MapStart = Math.Round(st, 1); c.MapEnd = Math.Round(Math.Max(st + 0.5, en), 1);
                c.SegmentsSure = true;   // réglé à la main
            }
            if (p.ContainsKey("hint")) c.Hint = Str(p, "hint");
            if (p.ContainsKey("hintFr")) c.HintFr = Str(p, "hintFr");
            if (p.ContainsKey("pinX")) c.PinX = Math.Clamp(Num(p, "pinX", 0.5), 0, 1);
            if (p.ContainsKey("pinY")) c.PinY = Math.Clamp(Num(p, "pinY", 0.5), 0, 1);
            if (p.ContainsKey("focusX")) c.FocusX = Math.Clamp(Num(p, "focusX", 0.5), 0, 1);
            if (p.ContainsKey("shotTime")) c.PinTime = Math.Clamp(Num(p, "shotTime", -1), -1, Math.Max(0, c.Duration));
            _proj.Save();
            Emit("video.item", ClipDto(c));
            return ClipDetail(c);
        });
        OnAsync("video.frames", async a =>
        {
            var c = Clip(a);
            if (!c.HasSegments) return new { arrival = (string?)null, map = (string?)null, reveal = (string?)null };
            var ff = await FF();
            var times = new[] { Math.Max(0, c.MapStart - 1.0), Math.Min(c.MapEnd - 0.5, c.MapStart + Math.Min(3, (c.MapEnd - c.MapStart) / 2)), c.VehicleShotTime };
            var urls = new string?[3];
            for (int i = 0; i < 3; i++) urls[i] = FrameUrl(await FrameAsync(ff, c.Path, times[i], 960, c.Duration));
            return new { arrival = urls[0], map = urls[1], reveal = urls[2], times };
        });
        OnAsync("video.frameAt", async a =>
        {
            var c = Clip(a);
            var ff = await FF();
            return new { url = FrameUrl(await FrameAsync(ff, c.Path, Num(a, "t"), (int)Num(a, "width", 1280), c.Duration)) };
        });
        OnAsync("video.analyze", async a =>
        {
            if (_vcts != null) { _vcts.Cancel(); return new { stopped = true }; }
            var ids = StrList(a, "ids");
            var todo = ids.Count > 0 ? _proj.Clips.Where(c => ids.Contains(c.Path)).ToList() : _proj.Clips.Where(c => !c.Analyzed).OrderBy(c => c.Captured).ToList();
            if (Bool(a, "redetect")) foreach (var c in todo) c.Analyzed = false;
            if (todo.Count == 0) throw new BridgeException("EMPTY", "Tous les clips sont déjà analysés (« Re-détecter la carte » pour recommencer un clip).");
            var ff = await FF();
            await VideoAnalyzeAsync(ff, todo);
            return VideoList();
        });
        On("video.stop", _ => { _vcts?.Cancel(); return null; });
        OnAsync("video.shorts", async a =>
        {
            if (_vcts != null) throw new BridgeException("BUSY", "Un travail est déjà en cours.");
            var ids = StrList(a, "ids");
            var list = _proj.Clips.Where(c => ids.Contains(c.Path)).ToList();
            bool combine = Bool(a, "combine");
            if (list.Count == 0) throw new BridgeException("EMPTY", "Coche les clips dont tu veux un short.");
            var notReady = list.Where(c => !c.Analyzed || !c.HasSegments).ToList();
            if (notReady.Count > 0) throw new BridgeException("NOT_READY", $"{notReady.Count} clip(s) pas encore analysé(s) : clique d'abord sur « Analyser ».");
            if (combine && (list.Count < 2 || list.Count > 3)) throw new BridgeException("COMBINE", "Pour un short à plusieurs véhicules, coche 2 ou 3 clips.");
            var ff = await FF();
            NeedVoices();
            var builder = new VideoBuilder(ff, Settings, FindVehicle);
            if (builder.PickMusic() == null) Confirm(a, "Aucune musique trouvée (Réglages → Dossiers & son). Continuer avec le son du jeu seulement ?");
            return await VideoShortsAsync(builder, ff, list, combine);
        });
        OnAsync("video.region", async a =>
        {
            if (_vcts != null) throw new BridgeException("BUSY", "Un travail est déjà en cours.");
            var region = Str(a, "region", Regions.All[0]);
            var ids = StrList(a, "ids");
            var clips = _proj.Clips.Where(c => c.Region == region).OrderBy(c => c.Captured).ToList();
            var checkedIn = clips.Where(c => ids.Contains(c.Path)).ToList();
            if (checkedIn.Count >= 2) clips = checkedIn;
            if (clips.Count == 0) throw new BridgeException("EMPTY", $"Aucun clip dans la région {region}. Règle la région des clips (ou analyse-les).");
            var notReady = clips.Where(c => !c.Analyzed || !c.HasSegments).ToList();
            if (notReady.Count > 0) throw new BridgeException("NOT_READY", $"{notReady.Count} clip(s) de {region} pas encore analysé(s) : clique d'abord sur « Analyser ».");
            Confirm(a, $"Créer la vidéo YouTube « {region} » avec {clips.Count} véhicule(s) ? (dans l'ordre de capture ; coche-en au moins 2 pour n'en garder qu'une partie)");
            var ff = await FF();
            NeedVoices();
            var builder = new VideoBuilder(ff, Settings, FindVehicle);
            _vcts = new CancellationTokenSource();
            Emit("busy", new { scope = "video", on = true });
            try
            {
                Progress("video", 0, $"Vidéo YouTube {region} : {clips.Count} véhicule(s)… (encodage : {ff.EncoderLabel})", true);
                var tok = _vcts.Token;
                var res = await Task.Run(() => builder.BuildRegionAsync(region, clips, new Progress<double>(p => Progress("video", p, $"Vidéo YouTube {region}… {p:P0}")), tok));
                var warn = builder.Narrator.LastWarning is string w ? $" ⚠ IA : {w}" : builder.Narrator.HasAi ? " · voix off écrite par l'IA" : "";
                Toast($"{res.Count} vidéo(s) YouTube créée(s) ({Timeline.Stamp(res[0].Duration)}) + description avec chapitres + miniature.{warn}", "ok");
                Emit("dock.done", new { scope = "video", file = res[0].Video, dir = Path.GetDirectoryName(res[0].Video) });
                return new { files = res.Select(r => r.Video).ToList(), dir = Path.GetDirectoryName(res[0].Video) };
            }
            finally { _vcts.Dispose(); _vcts = null; Emit("busy", new { scope = "video", on = false }); Progress("video", 0, "", true); }
        });
        On("video.openFolder", a =>
        {
            var dir = Str(a, "dir");
            if (dir.Length == 0) dir = Path.Combine(string.IsNullOrWhiteSpace(Settings.OutputDir) ? AppInfo.VideosDir : Settings.OutputDir, Str(a, "sub"));
            try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch { }
            return null;
        });
    }

    VideoClip Clip(JsonNode? a)
    {
        var id = Str(a, "id");
        return _proj.Clips.FirstOrDefault(c => string.Equals(c.Path, id, StringComparison.OrdinalIgnoreCase))
               ?? throw new BridgeException("GONE", "Ce clip n'est plus dans la liste.");
    }

    public int VideoAdd(IEnumerable<string> paths)
    {
        int added = 0;
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p)) files.AddRange(Directory.EnumerateFiles(p, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }));
            else if (File.Exists(p)) files.Add(p);
        }
        foreach (var f in files.Where(MediaFiles.IsVideo))
        {
            if (_proj.Clips.Any(c => string.Equals(c.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
            var c = new VideoClip { Path = f };
            try { c.Captured = MediaTime.GetMediaTimestampUtc(f).ToLocalTime(); } catch { c.Captured = DateTime.Now; }
            var m = RenamedName.Match(Path.GetFileNameWithoutExtension(f));
            if (m.Success && FindVehicle(m.Groups[1].Value) is Vehicle v) c.VehicleName = v.Name;
            ApplyRegionMemory(c);
            _proj.Clips.Add(c); added++;
        }
        _proj.Save();
        Emit("video.list", VideoList());
        if (added > 0) Toast($"{added} clip(s) ajouté(s) au montage. Clique sur « Analyser » pour repérer la carte dans chaque clip.", "ok");
        else if (files.Count > 0) Toast("Ces clips sont déjà dans la liste. Pour refaire leur analyse : sélectionne-les puis « Re-détecter la carte ».", "warn");
        return added;
    }

    void ApplyRegionMemory(VideoClip c)
    {
        if (string.IsNullOrWhiteSpace(c.Region) && c.VehicleName.Length > 0 && _proj.VehicleRegions.TryGetValue(c.VehicleName, out var r)) c.Region = r;
    }

    /// <summary>
    /// Image fixe d'un clip (cache %LocalAppData%\GtaClipNamer\cache\frames). Instant borné à la durée connue ;
    /// si FFmpeg ne sort rien (fin de fichier, HEVC / HDR PS5…), 2e essai plus tôt, puis l'erreur exacte va au journal.
    /// </summary>
    static async Task<string?> FrameAsync(Ffmpeg ff, string path, double t, int width, double duration = 0)
    {
        Directory.CreateDirectory(FramesDir);
        if (duration > 0.3) t = Math.Min(t, duration - 0.25);
        t = Math.Max(0, t);
        var f = Path.Combine(FramesDir, $"{(uint)path.GetHashCode():x8}_{t:0.0}_{width}.jpg".Replace(',', '.'));
        if (File.Exists(f) && new FileInfo(f).Length > 0) return f;
        string log = "";
        foreach (var at in new[] { t, Math.Max(0, t - 1) })
        {
            try { File.Delete(f); } catch { }
            var r = await ff.RunAsync(FfmpegCommands.ExtractFrame(path, at, f, width), null, 0, CancellationToken.None);
            if (File.Exists(f) && new FileInfo(f).Length > 0) return f;
            log = r.Log;
        }
        try { File.Delete(f); } catch { }
        var tail = string.Join(" | ", log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(4));
        RenameService.Journal($"Image fixe impossible : {Path.GetFileName(path)} à {t:0.0} s — FFmpeg : {tail}");
        return null;
    }

    /// <summary>Image fixe copiée dans ui/work : même origine que l'interface, donc jamais bloquée par WebView2.</summary>
    static string? FrameUrl(string? file) => file == null ? null : WorkUrl(file);

    async Task VideoAnalyzeAsync(Ffmpeg ff, List<VideoClip> todo)
    {
        ClipAnalyzer analyzer;
        try { analyzer = new ClipAnalyzer(_matcher); }
        catch (Exception ex) { throw new BridgeException("OCR", ex.Message); }
        _vcts = new CancellationTokenSource();
        Emit("busy", new { scope = "video", on = true });
        int k = 0;
        try
        {
            foreach (var c in todo)
            {
                k++;
                var tok = _vcts.Token;
                string head = $"Analyse {k}/{todo.Count} — {Path.GetFileName(c.Path)}";
                int kk = k;
                var prog = new Progress<double>(p => Progress("video", (kk - 1 + Math.Clamp(p, 0, 1)) / todo.Count, head));
                Progress("video", (k - 1.0) / todo.Count, head, true);
                await ff.ProbeAsync(c, tok);
                var raw = await ff.GrayFramesAsync(c.Path, 96, 54, 2, tok);
                var (times, diffs) = SegmentDetector.Diffs(raw, 96, 54, 2);
                var rgb = await ff.RgbFramesAsync(c.Path, 64, 36, 4, tok);
                var colors = SegmentDetector.MapColorScores(rgb, 64, 36);
                bool needVehicle = FindVehicle(c.VehicleName) == null;
                var ocrPath = c.Path;
                if (Path.GetExtension(c.Path).ToLowerInvariant() is ".mkv")
                {
                    // le moteur vidéo de Windows ne lit pas le MKV : copie rapide en MP4
                    var tmp = Path.Combine(Path.GetTempPath(), "GtaClipNamer", "remux"); Directory.CreateDirectory(tmp);
                    ocrPath = Path.Combine(tmp, $"{(uint)c.Path.GetHashCode():x8}.mp4");
                    if (!File.Exists(ocrPath)) await ff.RunAsync(new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-y", "-i", c.Path, "-map", "0:v:0", "-map", "0:a?", "-c", "copy", ocrPath }, null, 0, tok);
                }
                var (frames, veh) = await Task.Run(() => analyzer.ReadTimelineAsync(ocrPath, needVehicle, prog, tok));
                var seg = SegmentDetector.Detect(c.Duration, times, diffs, frames, colors, 4);
                c.MapStart = Math.Round(seg.MapStart, 1); c.MapEnd = Math.Round(seg.MapEnd, 1); c.SegmentsSure = seg.Sure;
                c.PinTime = -1; c.PinX = 0.5; c.PinY = 0.5;
                if (needVehicle && veh?.Vehicle != null) c.VehicleName = veh.Vehicle.Name;
                ApplyRegionMemory(c);
                if (string.IsNullOrWhiteSpace(c.Region) && seg.Region != null) c.Region = seg.Region;
                if (c.VehicleName.Length > 0 && !string.IsNullOrWhiteSpace(c.Region)) _proj.VehicleRegions[c.VehicleName] = c.Region;
                c.Analyzed = true;
                _proj.Save();
                Emit("video.item", ClipDto(c));
            }
            Toast("Analyse terminée. Vérifie les lignes en orange (carte, véhicule ou région), puis crée les shorts.", "ok");
        }
        catch (OperationCanceledException) { Toast("Analyse arrêtée.", "info"); }
        finally { _vcts.Dispose(); _vcts = null; Emit("busy", new { scope = "video", on = false }); Progress("video", 0, "", true); Emit("video.list", VideoList()); }
    }

    async Task<object?> VideoShortsAsync(VideoBuilder builder, Ffmpeg ff, List<VideoClip> list, bool combine)
    {
        _vcts = new CancellationTokenSource();
        Emit("busy", new { scope = "video", on = true });
        var groups = combine ? new List<List<VideoClip>> { list } : list.Select(c => new List<VideoClip> { c }).ToList();
        var made = new List<string>();
        try
        {
            int k = 0;
            foreach (var g in groups)
            {
                k++;
                foreach (var c in g) { c.ShortStatus = "⏳ en cours…"; Emit("video.item", ClipDto(c)); }
                string label = $"Short {k}/{groups.Count} — {string.Join(" + ", g.Select(c => FindVehicle(c.VehicleName)?.Display ?? Path.GetFileName(c.Path)))} (encodage : {ff.EncoderLabel})";
                int kk = k;
                var prog = new Progress<double>(p => Progress("video", (kk - 1 + Math.Clamp(p, 0, 1)) / groups.Count, label));
                var tok = _vcts.Token;
                try
                {
                    var files = await Task.Run(() => builder.BuildShortAsync(g, prog, tok));
                    made.AddRange(files);
                    foreach (var c in g) { c.ShortStatus = "✔ " + DateTime.Now.ToString("dd/MM HH:mm") + (files.Count > 1 ? $" ({files.Count} langues)" : ""); c.ShortPath = files[0]; }
                }
                catch (OperationCanceledException) { foreach (var c in g) c.ShortStatus = ""; throw; }
                catch (Exception ex)
                {
                    foreach (var c in g) c.ShortStatus = "✖ erreur";
                    RenameService.Journal("MONTAGE ERREUR : " + ex);
                    Toast("Erreur : " + ex.Message.Split('\n')[0], "error");
                }
                finally { _proj.Save(); foreach (var c in g) Emit("video.item", ClipDto(c)); }
            }
            var warn = builder.Narrator.LastWarning is string w ? $" ⚠ IA : {w}" : builder.Narrator.HasAi ? " · voix off écrite par l'IA" : "";
            Toast($"{made.Count} short(s) créé(s).{warn}", made.Count > 0 ? "ok" : "warn");
            if (made.Count > 0) Emit("dock.done", new { scope = "video", file = made[0], dir = Path.GetDirectoryName(made[0]) });
            return new { files = made, dir = Path.Combine(builder.OutputDir, "Shorts") };
        }
        catch (OperationCanceledException) { Toast("Création arrêtée.", "info"); return new { files = made, dir = (string?)null }; }
        finally { _vcts.Dispose(); _vcts = null; Emit("busy", new { scope = "video", on = false }); Progress("video", 0, "", true); }
    }

    object VideoList() => new
    {
        clips = _proj.Clips.OrderBy(c => c.Captured).Select(ClipDto).ToList(),
        regions = Regions.All.Select(r => new { name = r, count = _proj.Clips.Count(c => c.Region == r) }).ToList(),
        busy = _vcts != null,
    };

    object ClipDto(VideoClip c)
    {
        var v = FindVehicle(c.VehicleName);
        string status = !c.Analyzed ? "À analyser" : !c.HasSegments ? "Carte à régler" : c.SegmentsSure ? "Prêt" : "Carte à vérifier";
        if (v == null && c.Analyzed) status = "Véhicule ?";
        if (string.IsNullOrWhiteSpace(c.Region) && c.Analyzed) status = "Région ?";
        return new
        {
            id = c.Path, file = Path.GetFileName(c.Path), status,
            vehicle = VehicleId(v), vehicleName = v?.Display ?? (c.VehicleName.Length > 0 ? c.VehicleName : "—"), set = v?.Set ?? "",
            region = c.Region, map = c.HasSegments ? $"{Timeline.Stamp(c.MapStart)}–{Timeline.Stamp(c.MapEnd)}" : "",
            shortStatus = c.ShortStatus, shortPath = c.ShortPath, analyzed = c.Analyzed, hasSegments = c.HasSegments, sure = c.SegmentsSure,
            duration = c.Duration, captured = c.Captured.ToString("dd/MM HH:mm"),
        };
    }

    object ClipDetail(VideoClip c)
    {
        double w = c.Width > 0 ? c.Width : 1920, h = c.Height > 0 ? c.Height : 1080;
        return new
        {
            clip = ClipDto(c),
            mapStart = c.MapStart, mapEnd = c.MapEnd, pinX = c.PinX, pinY = c.PinY, focusX = c.FocusX,
            shotTime = c.VehicleShotTime, hint = c.Hint, hintFr = c.HintFr,
            width = w, height = h,
            // largeur du cadre vertical 9:16 dans l'image 16:9 (aperçu du recadrage du short)
            cropWidth = Math.Min(1, h * 9.0 / 16.0 / w),
            cropLeft = FfmpegCommands.CropFraction(c, c.FocusX),
            video = MediaUrl(c.Path),
            playable = Path.GetExtension(c.Path).ToLowerInvariant() is ".mp4" or ".webm" or ".mov" or ".m4v",
        };
    }
}
