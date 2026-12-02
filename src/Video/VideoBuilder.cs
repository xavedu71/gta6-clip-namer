namespace GtaClipNamer;

/// <summary>Fabrique les shorts (9:16, 1:01) et les vidéos YouTube par région (16:9).</summary>
public sealed class VideoBuilder
{
    readonly Ffmpeg _ff;
    readonly VideoSettings _s;
    readonly Func<string, Vehicle?> _vehicle;
    readonly ITts _tts;
    static readonly Random Rng = new();

    public VideoBuilder(Ffmpeg ff, VideoSettings settings, Func<string, Vehicle?> findVehicle, ITts? tts = null)
    {
        _ff = ff; _s = settings; _vehicle = findVehicle; _tts = tts ?? new Voices();
    }

    /// <summary>Volume de la voix off.</summary>
    public double VoiceVolume { get; set; } = 1.0;

    /// <summary>Suffixe du nom de fichier quand plusieurs langues sont produites (ou en français).</summary>
    string LangSuffix(Lang l) => _s.Outputs.Count > 1 || l == Lang.Fr ? $" ({Txt.Of(l).Suffix})" : "";

    string VoiceId(Lang l) => l == Lang.Fr ? _s.VoiceIdFr : _s.VoiceIdEn;

    /// <summary>
    /// Génère les phrases de la voix off et les place dans le temps sans qu'elles se chevauchent.
    /// Renvoie (fichier, instant) pour chaque phrase.
    /// </summary>
    async Task<List<(string file, double at)>> VoiceLinesAsync(Lang lang, IList<(string text, double at)> wanted, string tmp, double total, CancellationToken ct)
    {
        var res = new List<(string, double)>();
        double prevEnd = 0;
        int k = 0;
        foreach (var (text, at0) in wanted.Where(w => !string.IsNullOrWhiteSpace(w.text)).OrderBy(w => w.at))
        {
            var f = Path.Combine(tmp, $"voice{k++:00}.mp3");
            await _tts.SynthesizeAsync(VoiceId(lang), text, f, ct);
            double d = await _ff.MediaDurationAsync(f, ct);
            double at = Math.Max(at0, prevEnd + 0.15);
            if (at + 0.5 > total) continue;
            res.Add((f, at));
            prevEnd = at + d;
        }
        return res;
    }

    public string OutputDir => string.IsNullOrWhiteSpace(_s.OutputDir)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clip Namer")
        : _s.OutputDir;

    static string NewTemp()
    {
        var d = Path.Combine(Path.GetTempPath(), "GtaClipNamer", DateTime.Now.ToString("yyyyMMdd-HHmmss-") + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    static void Cleanup(string dir) { try { Directory.Delete(dir, true); } catch { } }

    public static string SafeName(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
        return string.Join(" ", s.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim();
    }

    /// <summary>Une musique au hasard dans le dossier musique (null s'il n'y en a pas).</summary>
    public string? PickMusic()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_s.MusicDir) || !Directory.Exists(_s.MusicDir)) return null;
            var exts = new[] { ".mp3", ".m4a", ".wav", ".ogg", ".flac", ".aac" };
            var files = Directory.EnumerateFiles(_s.MusicDir).Where(f => exts.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList();
            return files.Count == 0 ? null : files[Rng.Next(files.Count)];
        }
        catch { return null; }
    }

    Vehicle VehicleOf(VideoClip c) => _vehicle(c.VehicleName)
        ?? new Vehicle { Name = string.IsNullOrWhiteSpace(c.VehicleName) ? "Standout vehicle" : c.VehicleName, Set = "Standout", Type = "" };

    // ================================================================== SHORT
    /// <summary>
    /// Short vertical de durée exacte (61 s) avec 1 à 3 véhicules, dans chaque langue demandée
    /// (voix off FR et/ou EN, ou aucune voix). Renvoie les chemins des vidéos.
    /// </summary>
    public async Task<List<string>> BuildShortAsync(IList<VideoClip> clips, IProgress<double>? progress, CancellationToken ct)
    {
        if (clips.Count == 0) throw new ArgumentException("Aucun clip.");
        foreach (var c in clips)
            if (!c.HasSegments) throw new InvalidOperationException($"Le passage de la carte n'est pas réglé pour {Path.GetFileName(c.Path)}.");

        var vehicles = clips.Select(VehicleOf).ToList();
        var plan = Timeline.Short(clips, _s.ShortSeconds);
        int fps = Ffmpeg.OutputFps(clips);
        var outputs = _s.Outputs;
        var made = new List<string>();
        var dir = Path.Combine(OutputDir, "Shorts");
        Directory.CreateDirectory(dir);
        var baseName = SafeName(string.Join(" + ", vehicles.Select(v => v.Display)));
        string? music = PickMusic();

        for (int li = 0; li < outputs.Count; li++)
        {
            var (lang, voice) = outputs[li];
            var T = Txt.Of(lang);
            OverlayRenderer.T = T;
            double w0 = (double)li / outputs.Count, w1 = 1.0 / outputs.Count;
            var prog = new Progress<double>(x => progress?.Report(w0 + x * w1 * 0.95));
            var tmp = NewTemp();
            try
            {
                var ov = new List<Overlay>();
                var say = new List<(string text, double at)>();
                string pin = OverlayRenderer.Pin(Path.Combine(tmp, "pin.png"));
                for (int i = 0; i < clips.Count; i++)
                {
                    var c = clips[i]; var v = vehicles[i];
                    string region = c.Region;
                    double start = plan.ClipStarts[i];
                    ov.Add(new Overlay { Path = OverlayRenderer.ShortHook(v, region, Path.Combine(tmp, $"hook{i}.png")), Start = start, End = start + 3.2 });
                    say.Add((T.SayHook(v), start + 0.3));
                    bool saidMap = false, saidReveal = false;
                    var (px, py) = FfmpegCommands.MapPinPosition(c, vertical: true);
                    foreach (var s in plan.Segs.Where(s => s.ClipIndex == i))
                    {
                        int si = plan.Segs.IndexOf(s);
                        if (s.Kind == SegKind.Map)
                        {
                            ov.Add(new Overlay { Path = OverlayRenderer.ShortMap(region, s.Replay, Path.Combine(tmp, $"map{i}_{si}.png")), Start = Math.Max(s.OutStart, start + 3.2), End = s.OutEnd });
                            // repère posé sur la carte, au curseur du jeu, pendant tout le passage de la carte
                            ov.Add(new Overlay { Path = pin, Start = s.OutStart + 0.3, End = s.OutEnd, X = px - OverlayRenderer.PinAnchorX, Y = py - OverlayRenderer.PinAnchorY });
                            if (!saidMap && !s.Replay) { say.Add((T.SayMap(region), s.OutStart + 0.3)); saidMap = true; }
                        }
                        else if (s.Kind == SegKind.Reveal)
                        {
                            ov.Add(new Overlay { Path = OverlayRenderer.ShortReveal(T.HintOf(c, false), s.Replay, Path.Combine(tmp, $"reveal{i}_{si}.png")), Start = s.OutStart + 0.2, End = s.OutEnd });
                            if (!saidReveal && !s.Replay) { say.Add((T.SayReveal(v, T.HintOf(c, true)), s.OutStart + 0.2)); saidReveal = true; }
                        }
                    }
                }
                double holdStart = plan.Total - Math.Max(Timeline.OutroSeconds, plan.Hold);
                ov.Add(new Overlay { Path = OverlayRenderer.ShortOutro(vehicles, _s.Channel, _s.TotalVehicles, Path.Combine(tmp, "outro.png")), Start = holdStart, End = plan.Total });
                say.Add((T.SayOutro(_s.TotalVehicles), holdStart + 0.2));

                var output = Path.Combine(dir, baseName + LangSuffix(lang) + ".mp4");
                var rendered = voice ? Path.Combine(tmp, "base.mp4") : output;
                // la voix d'abord : si le service des voix ne répond pas, on le sait tout de suite
                var lines = voice ? await VoiceLinesAsync(lang, say, tmp, plan.Total, ct) : null;
                var args = FfmpegCommands.Render(plan, clips, ov, music, _s.GameVolume, _s.MusicVolume, _ff.VideoCodec, fps, rendered, vertical: true);
                await _ff.RunOrThrowAsync(args, prog, plan.Total, ct);
                if (lines != null)
                    await _ff.RunOrThrowAsync(FfmpegCommands.MixVoice(rendered, plan.Total, lines, VoiceVolume, output), null, plan.Total, ct);

                var region0 = clips.Select(c => c.Region).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r)) ?? "";
                File.WriteAllText(Path.Combine(dir, baseName + LangSuffix(lang) + (lang == Lang.Fr ? " - texte a publier.txt" : " - text to post.txt")),
                    PublishText.ShortCaption(vehicles, region0, lang));
                made.Add(output);
            }
            finally { Cleanup(tmp); OverlayRenderer.T = Txt.En; }
        }
        progress?.Report(1);
        return made;
    }

    // ================================================================== YOUTUBE PAR RÉGION
    public sealed record RegionResult(string Video, string Description, string Thumbnail, double Duration);

    /// <summary>Vidéo YouTube 16:9 d'une région, dans chaque langue demandée.</summary>
    public async Task<List<RegionResult>> BuildRegionAsync(string region, IList<VideoClip> clips, IProgress<double>? progress, CancellationToken ct)
    {
        if (clips.Count == 0) throw new ArgumentException("Aucun clip dans cette région.");
        foreach (var c in clips)
            if (!c.HasSegments) throw new InvalidOperationException($"Le passage de la carte n'est pas réglé pour {Path.GetFileName(c.Path)}.");
        var outputs = _s.Outputs;
        var res = new List<RegionResult>();
        for (int li = 0; li < outputs.Count; li++)
        {
            double w0 = (double)li / outputs.Count, w1 = 1.0 / outputs.Count;
            var prog = new Progress<double>(x => progress?.Report(w0 + x * w1));
            res.Add(await BuildRegionOneAsync(region, clips, outputs[li].lang, outputs[li].voice, prog, ct));
        }
        return res;
    }

    async Task<RegionResult> BuildRegionOneAsync(string region, IList<VideoClip> clips, Lang lang, bool voice, IProgress<double>? progress, CancellationToken ct)
    {
        const int fps = 60;
        const double intro = 5, outro = 6;
        var T = Txt.Of(lang);
        OverlayRenderer.T = T;
        var tmp = NewTemp();
        try
        {
            var plans = clips.Select(c => Timeline.YouTubePart(c)).ToList();
            double totalWork = intro + outro + plans.Sum(p => p.Total) * 1.0;
            double done = 0;
            IProgress<double> Step(double weight) => new Progress<double>(x => progress?.Report(Math.Min(0.97, (done + x * weight) / totalWork)));
            // phrases de la voix off, placées d'après les plans (calculées avant le rendu)
            var say = new List<(string text, double at)> { (T.SayIntro(region, clips.Count), 0.6) };
            {
                double tt = intro;
                for (int i = 0; i < clips.Count; i++)
                {
                    var c = clips[i]; var plan = plans[i]; var v = VehicleOf(c);
                    say.Add((T.SayChapter(v, i + 1), tt + 0.4));
                    var map = plan.Segs.FirstOrDefault(s => s.Kind == SegKind.Map);
                    var reveal = plan.Segs.FirstOrDefault(s => s.Kind == SegKind.Reveal);
                    if (map != null) say.Add((T.SayMapShort(), tt + map.OutStart + 0.3));
                    if (reveal != null) say.Add((T.SayReveal(v, T.HintOf(c, true)), tt + reveal.OutStart + 0.2));
                    tt += plan.Total;
                }
                say.Add((T.SayYouTubeOutro(), tt + 0.5));
            }
            double plannedTotal = intro + plans.Sum(p => p.Total) + outro;
            var lines = voice ? await VoiceLinesAsync(lang, say, tmp, plannedTotal, ct) : null;

            var parts = new List<string>();
            var introFile = Path.Combine(tmp, "00-intro.mp4");
            await _ff.RunOrThrowAsync(FfmpegCommands.Card(OverlayRenderer.IntroCard(region, clips.Count, Path.Combine(tmp, "intro.png")), intro, _ff.VideoCodec, fps, introFile), Step(intro), intro, ct);
            parts.Add(introFile); done += intro;

            string pin = OverlayRenderer.Pin(Path.Combine(tmp, "pin.png"));
            var chapters = new List<(Vehicle v, double start)>();
            double t = intro;
            for (int i = 0; i < clips.Count; i++)
            {
                var c = clips[i]; var plan = plans[i]; var v = VehicleOf(c);
                var ov = new List<Overlay>
                {
                    new() { Path = OverlayRenderer.ChapterTitle(v, i + 1, clips.Count, region, Path.Combine(tmp, $"ch{i}.png")), Start = 0, End = 3.8 },
                };
                var map = plan.Segs.FirstOrDefault(s => s.Kind == SegKind.Map);
                var reveal = plan.Segs.FirstOrDefault(s => s.Kind == SegKind.Reveal);
                double lowerFrom = Math.Max(3.8, map?.OutStart ?? 3.8);
                ov.Add(new Overlay { Path = OverlayRenderer.LowerThird(v, i + 1, Path.Combine(tmp, $"lt{i}.png")), Start = lowerFrom, End = plan.Total });
                if (map != null)
                {
                    var (px, py) = FfmpegCommands.MapPinPosition(c, vertical: false);
                    ov.Add(new Overlay { Path = pin, Start = map.OutStart + 0.3, End = map.OutEnd, X = px - OverlayRenderer.PinAnchorX, Y = py - OverlayRenderer.PinAnchorY });
                }
                if (reveal != null)
                {
                    ov.Add(new Overlay { Path = OverlayRenderer.WideReveal(T.HintOf(c, false), Path.Combine(tmp, $"rv{i}.png")), Start = reveal.OutStart + 0.2, End = Math.Min(plan.Total, reveal.OutStart + 7) });
                }
                var partFile = Path.Combine(tmp, $"{i + 1:000}-part.mp4");
                await _ff.RunOrThrowAsync(FfmpegCommands.Render(plan, new[] { c }, ov, null, Math.Min(1.0, _s.GameVolume * 1.8), 0, _ff.VideoCodec, fps, partFile, vertical: false),
                    Step(plan.Total), plan.Total, ct);
                parts.Add(partFile);
                chapters.Add((v, t));
                t += plan.Total; done += plan.Total;
            }

            var outroFile = Path.Combine(tmp, "999-outro.mp4");
            await _ff.RunOrThrowAsync(FfmpegCommands.Card(OverlayRenderer.OutroCard(region, _s.Channel, _s.TotalVehicles, Path.Combine(tmp, "outro.png")), outro, _ff.VideoCodec, fps, outroFile), Step(outro), outro, ct);
            parts.Add(outroFile); done += outro;
            double total = t + outro;

            var dir = Path.Combine(OutputDir, "YouTube", SafeName(region));
            Directory.CreateDirectory(dir);
            var baseName = SafeName(lang == Lang.Fr
                ? $"GTA 6 - Les {clips.Count} vehicules uniques de {region}"
                : $"GTA 6 - All {clips.Count} Standout Vehicles in {region}") + LangSuffix(lang);
            var list = Path.Combine(tmp, "list.txt");
            File.WriteAllText(list, FfmpegCommands.ConcatList(parts));
            var joined = Path.Combine(tmp, "joined.mp4");
            await _ff.RunOrThrowAsync(FfmpegCommands.Concat(list, joined), null, 0, ct);

            var output = Path.Combine(dir, baseName + ".mp4");
            var withMusic = voice ? Path.Combine(tmp, "music.mp4") : output;
            var music = PickMusic();
            if (music != null)
                await _ff.RunOrThrowAsync(FfmpegCommands.AddMusic(joined, total, music, _s.MusicVolume * 0.6, withMusic), null, total, ct);
            else
                File.Copy(joined, withMusic, overwrite: true);
            if (lines != null)
                await _ff.RunOrThrowAsync(FfmpegCommands.MixVoice(withMusic, total, lines, VoiceVolume, output), null, total, ct);

            // miniature : image du véhicule n°1
            var frame = Path.Combine(tmp, "thumb-frame.jpg");
            var first = clips[0];
            await _ff.RunOrThrowAsync(FfmpegCommands.ExtractFrame(first.Path, first.VehicleShotTime, frame, 1920), null, 0, ct);
            var thumb = OverlayRenderer.Thumbnail(frame, region, clips.Count, Path.Combine(dir, baseName + " - miniature.jpg"));

            var desc = Path.Combine(dir, baseName + " - description.txt");
            File.WriteAllText(desc, PublishText.YouTubeDescription(region, chapters, intro, _s.Channel, lang));
            progress?.Report(1);
            return new RegionResult(output, desc, thumb, total);
        }
        finally { Cleanup(tmp); OverlayRenderer.T = Txt.En; }
    }
}
