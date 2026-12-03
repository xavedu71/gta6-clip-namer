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
        Narrator = new Narrator(AiFactory.Create(settings), ff);
    }

    /// <summary>Écrit la voix off (avec l'IA si une clé est réglée).</summary>
    public Narrator Narrator { get; set; }

    /// <summary>Langues avec voix off demandées.</summary>
    List<Lang> VoiceLangs => _s.Outputs.Where(o => o.voice).Select(o => o.lang).ToList();

    /// <summary>Indice affiché à l'écran : celui du joueur, sinon l'emplacement décrit par l'IA.</summary>
    static string ShownHint(Txt T, VideoClip c, ClipScript? sc)
    {
        var h = T.HintOf(c, false);
        if (T.Lang == Lang.Fr && string.IsNullOrWhiteSpace(c.HintFr) && sc != null && sc.LocationFr.Length > 0) return sc.LocationFr;
        if (string.IsNullOrWhiteSpace(h) && sc != null) return sc.Location(T.Lang).Length > 0 ? sc.Location(T.Lang) : sc.LocationEn;
        return h;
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
        var got = new List<(string file, double at, double dur)>();
        int k = 0;
        foreach (var (text, at0) in wanted.Where(w => !string.IsNullOrWhiteSpace(w.text)).OrderBy(w => w.at))
        {
            var f = Path.Combine(tmp, $"voice{k++:00}.mp3");
            await _tts.SynthesizeAsync(VoiceId(lang), text, f, ct);
            got.Add((f, at0, await _ff.MediaDurationAsync(f, ct)));
        }
        return PlaceLines(got, total);
    }

    public static List<(string file, double at)> PlaceLines(IList<(string file, double at, double dur)> lines, double total, double gap = 0.15, double tail = 0.4)
        => VoicePlacement.Place(lines, total, gap, tail);

    public string OutputDir => string.IsNullOrWhiteSpace(_s.OutputDir)
        ? AppInfo.VideosDir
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
    public static readonly string[] MusicExtensions = { ".mp3", ".m4a", ".wav", ".wave", ".ogg", ".opus", ".flac", ".aac", ".wma", ".aif", ".aiff" };

    /// <summary>Musiques du dossier (sous-dossiers compris).</summary>
    public static List<string> MusicFiles(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Where(f => MusicExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()) && !f.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch { return new List<string>(); }
    }

    /// <summary>Crédit à ajouter à la description pour la musique utilisée (musiques libres téléchargées).</summary>
    string MusicCredit(string? music)
        => music != null && _s.MusicCredits.TryGetValue(Path.GetFileName(music), out var c) ? Environment.NewLine + c + Environment.NewLine : "";

    public string? PickMusic()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_s.MusicDir) || !Directory.Exists(_s.MusicDir)) return null;
            var files = MusicFiles(_s.MusicDir);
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
        FfmpegCommands.Look = _s.Enhance;   // « Sublimer l'image »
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

        // voix off : une seule demande à l'IA par clip, pour toutes les langues
        var scripts = new ClipScript?[clips.Count];
        var used = new List<string>();
        Narrator.Series = Narrator.SeriesOf(vehicles, clips.Select(c => c.Region));
        if (VoiceLangs.Count > 0 || Narrator.HasAi)
            for (int i = 0; i < clips.Count; i++)
            {
                double start = plan.ClipStarts[i];
                var map = plan.Segs.FirstOrDefault(x => x.ClipIndex == i && x.Kind == SegKind.Map && !x.Replay);
                var rev = plan.Segs.FirstOrDefault(x => x.ClipIndex == i && x.Kind == SegKind.Reveal && !x.Replay);
                var times = new MomentTimes((map?.OutStart ?? start + 3) - start, map?.OutDuration ?? 4, rev?.OutDuration ?? 6);
                var langs = VoiceLangs.Count > 0 ? VoiceLangs : new List<Lang> { Lang.En };
                scripts[i] = await Narrator.ForClipAsync(clips[i], vehicles[i], "short", times, langs, i, clips.Count, used, _s.TotalVehicles, ct);
                foreach (var l in langs) used.AddRange(new[] { "hook", "map", "reveal", "detail" }.Select(m => scripts[i]!.Line(l, m)).Where(x => x.Length > 0));
            }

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
                    var sc = scripts[i];
                    string Line(string moment, string fallback) { var l = sc?.Line(lang, moment) ?? ""; return l.Length > 0 ? l : fallback; }
                    ov.Add(new Overlay { Path = OverlayRenderer.ShortHook(v, region, Path.Combine(tmp, $"hook{i}.png")), Start = start, End = start + 3.2 });
                    say.Add((Line("hook", T.SayHook(v)), start + 0.3));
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
                            if (!saidMap && !s.Replay) { say.Add((Line("map", T.SayMap(region)), s.OutStart + 0.3)); saidMap = true; }
                        }
                        else if (s.Kind == SegKind.Reveal)
                        {
                            ov.Add(new Overlay { Path = OverlayRenderer.ShortReveal(ShownHint(T, c, sc), s.Replay, Path.Combine(tmp, $"reveal{i}_{si}.png")), Start = s.OutStart + 0.2, End = s.OutEnd });
                            if (!saidReveal && !s.Replay)
                            {
                                say.Add((Line("reveal", T.SayReveal(v, T.HintOf(c, true))), s.OutStart + 0.2));
                                var detail = sc?.Line(lang, "detail") ?? "";
                                if (detail.Length > 0) say.Add((detail, s.OutStart + Math.Max(3.0, s.OutDuration * 0.5)));
                                saidReveal = true;
                            }
                        }
                    }
                }
                double holdStart = plan.Total - Math.Max(Timeline.OutroSeconds, plan.Hold);
                ov.Add(new Overlay { Path = OverlayRenderer.ShortOutro(vehicles, _s.Socials, _s.TotalVehicles, Path.Combine(tmp, "outro.png")), Start = holdStart, End = plan.Total });
                var outroLine = scripts.LastOrDefault(x => x != null)?.Line(lang, "outro") ?? "";
                say.Add((outroLine.Length > 0 ? outroLine : T.SayOutro(_s.TotalVehicles), holdStart + 0.2));

                var output = Path.Combine(dir, baseName + LangSuffix(lang) + ".mp4");
                var rendered = voice ? Path.Combine(tmp, "base.mp4") : output;
                // la voix d'abord : si le service des voix ne répond pas, on le sait tout de suite
                RenderSteps.Set(RenderSteps.Voice, 0.5);
                var lines = voice ? await VoiceLinesAsync(lang, say, tmp, plan.Total, ct) : null;
                RenderSteps.Set(RenderSteps.Voice, 1);
                var args = FfmpegCommands.Render(plan, clips, ov, music, _s.GameVolume, _s.MusicVolume, _ff.VideoCodec, fps, rendered, vertical: true);
                // un short est rendu en une passe : netteté / couleurs, rendu GPU et musique en même temps
                await _ff.RunOrThrowAsync(args, new Progress<double>(x => { ((IProgress<double>?)prog)?.Report(x); RenderSteps.Set(RenderSteps.Look, x); RenderSteps.Set(RenderSteps.Render, x); }), plan.Total, ct);
                if (lines != null)
                    await _ff.RunOrThrowAsync(FfmpegCommands.MixVoice(rendered, plan.Total, lines, VoiceVolume, output), RenderSteps.Track(RenderSteps.Mix), plan.Total, ct);
                RenderSteps.Set(RenderSteps.Mix, 1);

                var region0 = clips.Select(c => c.Region).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r)) ?? "";
                File.WriteAllText(Path.Combine(dir, baseName + LangSuffix(lang) + (lang == Lang.Fr ? " - texte a publier.txt" : " - text to post.txt")),
                    PublishText.ShortCaption(vehicles, region0, lang, _s.Socials) + MusicCredit(music));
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
        FfmpegCommands.Look = _s.Enhance;   // « Sublimer l'image »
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
            IProgress<double> Step(double weight) => new Progress<double>(x => { progress?.Report(Math.Min(0.97, (done + x * weight) / totalWork)); RenderSteps.Set(RenderSteps.Look, (done + x * weight) / Math.Max(1, totalWork)); });
            RenderSteps.Set(RenderSteps.Voice, 0.05);
            // voix off écrite clip par clip (l'IA voit les images et sait ce qui a déjà été dit), placée d'après les plans
            var langs = VoiceLangs.Count > 0 ? VoiceLangs : new List<Lang> { Lang.En };
            var scripts = new List<ClipScript>();
            var used = new List<string>();
            Narrator.Series = Narrator.SeriesOf(clips.Select(VehicleOf).ToList(), clips.Select(c => c.Region));
            for (int i = 0; i < clips.Count; i++)
            {
                var plan = plans[i];
                var map = plan.Segs.FirstOrDefault(x => x.Kind == SegKind.Map);
                var rev = plan.Segs.FirstOrDefault(x => x.Kind == SegKind.Reveal);
                var times = new MomentTimes(Math.Max(2.5, map?.OutStart ?? 3), map?.OutDuration ?? 4, rev?.OutDuration ?? 8);
                var sc = voice || Narrator.HasAi
                    ? await Narrator.ForClipAsync(clips[i], VehicleOf(clips[i]), "youtube", times, langs, i, clips.Count, used, _s.TotalVehicles, ct)
                    : Narrator.Fallback(clips[i], VehicleOf(clips[i]), "youtube", langs, i, _s.TotalVehicles);
                scripts.Add(sc);
                used.AddRange(new[] { "chapter", "map", "reveal", "detail" }.Select(m => sc.Line(lang, m)).Where(x => x.Length > 0));
            }
            var (introLine, outroLine) = voice ? await Narrator.RegionEndsAsync(lang, region, clips.Select(VehicleOf).ToList(), ct) : ("", "");
            var say = new List<(string text, double at)> { (introLine, 0.6) };
            {
                double tt = intro;
                for (int i = 0; i < clips.Count; i++)
                {
                    var c = clips[i]; var plan = plans[i]; var v = VehicleOf(c); var sc = scripts[i];
                    string Line(string moment, string fallback) { var l = sc.Line(lang, moment); return l.Length > 0 ? l : fallback; }
                    say.Add((Line("chapter", T.SayChapter(v, i + 1)), tt + 0.4));
                    var map = plan.Segs.FirstOrDefault(s => s.Kind == SegKind.Map);
                    var reveal = plan.Segs.FirstOrDefault(s => s.Kind == SegKind.Reveal);
                    if (map != null) say.Add((Line("map", T.SayMapShort()), tt + map.OutStart + 0.3));
                    if (reveal != null)
                    {
                        say.Add((Line("reveal", T.SayReveal(v, T.HintOf(c, true))), tt + reveal.OutStart + 0.2));
                        var detail = sc.Line(lang, "detail");
                        if (detail.Length > 0) say.Add((detail, tt + reveal.OutStart + Math.Max(4, reveal.OutDuration * 0.5)));
                    }
                    tt += plan.Total;
                }
                say.Add((outroLine, tt + 0.5));
            }
            double plannedTotal = intro + plans.Sum(p => p.Total) + outro;
            RenderSteps.Set(RenderSteps.Voice, 0.6);
            var lines = voice ? await VoiceLinesAsync(lang, say, tmp, plannedTotal, ct) : null;
            RenderSteps.Set(RenderSteps.Voice, 1);

            var parts = new List<string>();
            var introFile = Path.Combine(tmp, "00-intro.mkv");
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
                    ov.Add(new Overlay { Path = OverlayRenderer.WideReveal(ShownHint(T, c, scripts[i]), Path.Combine(tmp, $"rv{i}.png")), Start = reveal.OutStart + 0.2, End = Math.Min(plan.Total, reveal.OutStart + 7) });
                }
                var partFile = Path.Combine(tmp, $"{i + 1:000}-part.mkv");
                await _ff.RunOrThrowAsync(FfmpegCommands.Render(plan, new[] { c }, ov, null, Math.Min(1.0, _s.GameVolume * 1.8), 0, _ff.VideoCodec, fps, partFile, vertical: false),
                    Step(plan.Total), plan.Total, ct);
                parts.Add(partFile);
                chapters.Add((v, t));
                t += plan.Total; done += plan.Total;
            }

            var outroFile = Path.Combine(tmp, "999-outro.mkv");
            await _ff.RunOrThrowAsync(FfmpegCommands.Card(OverlayRenderer.OutroCard(region, _s.Socials, _s.TotalVehicles, Path.Combine(tmp, "outro.png")), outro, _ff.VideoCodec, fps, outroFile), Step(outro), outro, ct);
            parts.Add(outroFile); done += outro;
            double total = t + outro;

            var dir = Path.Combine(OutputDir, "YouTube", SafeName(region));
            Directory.CreateDirectory(dir);
            var baseName = SafeName(lang == Lang.Fr
                ? $"GTA 6 - Les {clips.Count} vehicules uniques de {region}"
                : $"GTA 6 - All {clips.Count} Standout Vehicles in {region}") + LangSuffix(lang);
            var list = Path.Combine(tmp, "list.txt");
            File.WriteAllText(list, FfmpegCommands.ConcatList(parts));
            var joined = Path.Combine(tmp, "joined.mkv");
            RenderSteps.Set(RenderSteps.Look, 1); RenderSteps.Set(RenderSteps.Render, 0.3);
            await _ff.RunOrThrowAsync(FfmpegCommands.Concat(list, joined), null, 0, ct);
            RenderSteps.Set(RenderSteps.Render, 1);

            var output = Path.Combine(dir, baseName + ".mp4");
            var withMusic = voice ? Path.Combine(tmp, "music.mp4") : output;
            var music = PickMusic();
            var mixA = new Progress<double>(x => RenderSteps.Set(RenderSteps.Mix, lines != null ? x * 0.5 : x));
            if (music != null)
                await _ff.RunOrThrowAsync(FfmpegCommands.AddMusic(joined, total, music, _s.MusicVolume * 0.6, withMusic), mixA, total, ct);
            else
                await _ff.RunOrThrowAsync(FfmpegCommands.TrimAudio(joined, total, withMusic), mixA, total, ct);
            if (lines != null)
                await _ff.RunOrThrowAsync(FfmpegCommands.MixVoice(withMusic, total, lines, VoiceVolume, output), new Progress<double>(x => RenderSteps.Set(RenderSteps.Mix, 0.5 + x * 0.5)), total, ct);
            RenderSteps.Set(RenderSteps.Mix, 1);

            // miniature : image du véhicule n°1
            var frame = Path.Combine(tmp, "thumb-frame.jpg");
            var first = clips[0];
            await _ff.RunOrThrowAsync(FfmpegCommands.ExtractFrame(first.Path, first.VehicleShotTime, frame, 1920), null, 0, ct);
            var thumb = OverlayRenderer.Thumbnail(frame, region, clips.Count, Path.Combine(dir, baseName + " - miniature.jpg"));

            var desc = Path.Combine(dir, baseName + " - description.txt");
            File.WriteAllText(desc, PublishText.YouTubeDescription(region, chapters, intro, _s.Channel, lang, _s.TikTok) + MusicCredit(music));
            progress?.Report(1);
            return new RegionResult(output, desc, thumb, total);
        }
        finally { Cleanup(tmp); OverlayRenderer.T = Txt.En; }
    }
}
