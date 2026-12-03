namespace GtaClipNamer;

/// <summary>
/// Montage automatique d'un rush : analyse, avis de l'IA, choix des passages, correction de lumière,
/// vidéo YouTube 16:9 et shorts verticaux de durée exacte, avec voix off, musique et textes.
/// </summary>
public sealed class AutoBuilder
{
    readonly Ffmpeg _ff;
    readonly VideoSettings _vs;
    readonly AutoSettings _as;
    readonly ITts _tts;
    public IVisionAi? Ai { get; set; }
    /// <summary>Lecture des textes à l'écran (OCR Windows) : (fichier, pas en s, progression, annulation) → textes lus.</summary>
    public Func<string, double, IProgress<double>?, CancellationToken, Task<List<OcrFrame>>>? Ocr { get; set; }
    public string? Warning { get; private set; }
    const int Fps = 60;

    public AutoBuilder(Ffmpeg ff, VideoSettings vs, AutoSettings auto, ITts? tts = null)
    {
        _ff = ff; _vs = vs; _as = auto; _tts = tts ?? new Voices();
        Ai = AiFactory.Create(vs);
    }

    /// <summary>
    /// Les N meilleures images HD du rush pour les miniatures : passages les mieux notés, sans menu / écran noir,
    /// au moins 20 s d'écart entre elles, prises au milieu du passage (hors fondus et interface qui apparaît en début de plan).
    /// </summary>
    public async Task<List<string>> BestFramesAsync(Rush r, int n, CancellationToken ct)
    {
        var picks = new List<RushSeg>();
        foreach (var s in r.Segs.Where(s => s.Class is not (SegClass.Black or SegClass.Menu) && s.End - s.Start >= 1.5).OrderByDescending(RushAnalyzer.FinalScore))
        {
            if (picks.Any(p => Math.Abs(p.Mid - s.Mid) < 20)) continue;
            picks.Add(s);
            if (picks.Count == n) break;
        }
        var dir = Path.Combine(OutDir(r), "Images pour miniatures");
        Directory.CreateDirectory(dir);
        var files = new List<string>();
        int k = 1;
        foreach (var s in picks)
        {
            var f = Path.Combine(dir, $"{VideoBuilder.SafeName(r.Name)} - image {k++}.jpg");
            await _ff.RunOrThrowAsync(FfmpegCommands.ExtractFrame(r.Path, s.Mid, f, 1920), null, 0, ct);
            if (File.Exists(f)) files.Add(f);
        }
        return files;
    }

    string OutDir(Rush r)
    {
        var root = string.IsNullOrWhiteSpace(_vs.OutputDir)
            ? AppInfo.VideosDir
            : _vs.OutputDir;
        var d = Path.Combine(root, "Montage auto", VideoBuilder.SafeName(r.Name));
        Directory.CreateDirectory(d);
        return d;
    }

    // ================================================================== analyse
    public Task AnalyzeAsync(Rush r, IProgress<(double p, string label)>? progress, CancellationToken ct)
        => AnalyzeBatchAsync(new[] { r }, progress, ct);

    /// <summary>
    /// Analyse un lot de rushs : mesures et textes du jeu pour chacun, puis l'IA trouve le fil conducteur GLOBAL du lot,
    /// puis juge et décrit les passages de chaque rush à la lumière de ce fil, et choisit les moments.
    /// </summary>
    public async Task AnalyzeBatchAsync(IList<Rush> rushes, IProgress<(double p, string label)>? progress, CancellationToken ct)
    {
        int n = Math.Max(1, rushes.Count);
        for (int i = 0; i < rushes.Count; i++)
        {
            int k = i;
            await MeasureRushAsync(rushes[i], new Progress<(double p, string label)>(x => progress?.Report(((k + x.p) / n * 0.5, Prefix(rushes, k) + x.label))), ct);
        }
        if (Ai != null)
        {
            try
            {
                progress?.Report((0.5, $"{Ai.Name} cherche le fil conducteur du lot…"));
                var thread = await AutoAi.StoryAsync(Ai, _ff, rushes, _as.Game, ct);
                if (thread.Length > 0) progress?.Report((0.53, "Fil conducteur : " + thread));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Warning = "Fil conducteur non trouvé : " + ex.Message; }
        }
        for (int i = 0; i < rushes.Count; i++)
        {
            int k = i; var r = rushes[i];
            if (Ai != null)
            {
                try
                {
                    await AutoAi.AnnotateAsync(Ai, _ff, r, _as.Game,
                        new Progress<double>(x => progress?.Report((0.55 + (k + x) / n * 0.43, Prefix(rushes, k) + $"{Ai.Name} regarde le rush…"))), ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Warning = "IA indisponible, choix automatique sans elle : " + ex.Message; }
            }
            RushAnalyzer.ChooseForYouTube(r, _as.YouTubeMinutes * 60);
            r.Analyzed = true;
            int keys = r.Segs.Count(s => s.Key), trips = r.Segs.Count(s => s.Class == SegClass.Travel);
            r.Status = $"{r.Segs.Count} passages · {keys} moment(s) clé(s) · {trips} trajet(s) · {r.Segs.Count(s => s.Keep)} gardés ({Timeline.Stamp(r.KeptSeconds)})";
        }
        progress?.Report((1, "Analyse terminée."));
    }

    static string Prefix(IList<Rush> rushes, int k) => rushes.Count > 1 ? $"[{k + 1}/{rushes.Count}] " : "";

    /// <summary>Mesures (image, son, textes du jeu) et découpage en passages d'un rush, sans IA.</summary>
    async Task MeasureRushAsync(Rush r, IProgress<(double p, string label)>? progress, CancellationToken ct)
    {
        progress?.Report((0, "Lecture du rush…"));
        var c = r.AsClip();
        await _ff.ProbeAsync(c, ct);
        r.Duration = c.Duration; r.Width = c.Width; r.Height = c.Height; r.Fps = c.Fps; r.HasAudio = c.HasAudio;
        double mp = 0; string ml = "Mesure de l'image et du son…";
        var f = await RushAnalyzer.MeasureAsync(_ff, r,
            new Progress<double>(x => { mp = x; progress?.Report((x * 0.6, ml)); }), ct,
            new Progress<string>(l => { ml = "Mesure — " + l; progress?.Report((mp * 0.6, ml)); }));
        r.MotionTrack = f.Motion.Select(x => (float)x).ToList();
        r.LoudTrack = f.Loud.Select(x => (float)x).ToList();
        r.Segs = RushAnalyzer.Segment(f, r.Duration);
        r.GameEvents.Clear();
        if (Ocr != null)
        {
            try
            {
                double step = r.Duration > 1200 ? 2.0 : 1.0;
                var frames = await Ocr(r.Path, step, new Progress<double>(x => progress?.Report((0.6 + x * 0.4, "Lecture des textes du jeu…"))), ct);
                r.GameEvents = RushAnalyzer.Events(frames, r.Goal);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Warning = "Lecture des textes impossible : " + ex.Message; }
        }
        RushAnalyzer.Enrich(r);
        r.AiDone = false; r.Edits.Clear(); r.Story = "";
        progress?.Report((1, "Mesures terminées."));
    }

    // ================================================================== plans
    public List<PlacedSeg> PlanYouTube(Rush r)
    {
        var res = new List<PlacedSeg>();
        double t = 0;
        foreach (var s in RushAnalyzer.Pieces(r))
        {
            double sp = RushAnalyzer.Speed(s, _as.SpeedUpCalm);
            double d = AutoCommands.Frames(s.Duration / sp, Fps);
            if (d < 0.3) continue;
            res.Add(new PlacedSeg(s, t, d, sp, _as.FixLight ? RushAnalyzer.Gamma(s.Luma) : 1));
            t += d;
        }
        return res;
    }

    /// <summary>Plan d'un short de durée exacte : meilleurs moments, le dernier raccourci pour tomber pile.</summary>
    public List<PlacedSeg> PlanShort(Rush r, double seconds, ISet<RushSeg> exclude)
    {
        var picks = RushAnalyzer.ChooseForShort(r, seconds, exclude);
        if (picks.Sum(p => p.Duration) < seconds)   // rush court : on complète avec ce qui reste
            picks = picks.Concat(r.Segs.Where(s => !picks.Contains(s) && s.Class is not (SegClass.Black or SegClass.Menu)).OrderByDescending(RushAnalyzer.FinalScore))
                         .Aggregate(new List<RushSeg>(), (acc, s) => { if (acc.Sum(x => x.Duration) < seconds) acc.Add(s); return acc; })
                         .OrderBy(s => s.Start).ToList();
        var res = new List<PlacedSeg>();
        double t = 0, target = AutoCommands.Frames(seconds, Fps);
        foreach (var s in picks)
        {
            double left = target - t;
            if (left < 0.5) break;
            double d = AutoCommands.Frames(Math.Min(s.Duration, left), Fps);
            res.Add(new PlacedSeg(s, t, d, 1, _as.FixLight ? RushAnalyzer.Gamma(s.Luma) : 1));
            t += d;
        }
        if (res.Count > 0 && t < target)   // pas assez de matière : le dernier passage tient l'image jusqu'au bout
        {
            var last = res[^1];
            res[^1] = last with { OutDuration = AutoCommands.Frames(last.OutDuration + target - t, Fps) };
        }
        return res;
    }

    // ================================================================== rendu
    async Task<List<string>> RenderPartsAsync(Rush r, IList<PlacedSeg> plan, bool vertical, string tmp, Func<int, IList<Overlay>> overlaysFor,
        IProgress<double>? progress, CancellationToken ct)
    {
        var parts = new List<string>();
        double total = plan.Sum(p => p.OutDuration), done = 0;
        for (int i = 0; i < plan.Count; i++)
        {
            var p = plan[i];
            var file = Path.Combine(tmp, $"part{i:0000}.mkv");
            double srcDur = Math.Min(p.Seg.Duration, p.OutDuration * p.Speed);
            var args = AutoCommands.Part(r.Path, r.HasAudio, p.Seg.Start, srcDur, p.Speed, p.Gamma, _as.FixLight, vertical, _as.ShortBlurBackground,
                overlaysFor(i), _ff.VideoCodec, Fps, p.OutDuration, file);
            double d0 = done;
            await _ff.RunOrThrowAsync(args, new Progress<double>(x => progress?.Report((d0 + x * p.OutDuration) / Math.Max(1, total))), p.OutDuration, ct);
            parts.Add(file);
            done += p.OutDuration;
        }
        return parts;
    }

    async Task<string> FinishAsync(string joined, double total, Lang lang, bool voice, RushEdit edit, string tmp, string output, CancellationToken ct)
    {
        var music = new VideoBuilder(_ff, _vs, _ => null, _tts).PickMusic();
        var withMusic = voice ? Path.Combine(tmp, "music.mp4") : output;
        var mixP = RenderSteps.Track(RenderSteps.Mix);
        if (music != null)
            await _ff.RunOrThrowAsync(FfmpegCommands.AddMusic(joined, total, music, _vs.MusicVolume * 0.55, withMusic), voice ? null : mixP, total, ct);
        else await _ff.RunOrThrowAsync(FfmpegCommands.TrimAudio(joined, total, withMusic), voice ? null : mixP, total, ct);
        RenderSteps.Set(RenderSteps.Mix, voice ? 0.4 : 1);
        if (voice && edit.Lines.Count > 0)
        {
            var got = new List<(string file, double at, double dur)>();
            int k = 0;
            foreach (var l in edit.Lines.OrderBy(l => l.At))
            {
                var f = Path.Combine(tmp, $"v{k++:000}.mp3");
                await _tts.SynthesizeAsync(lang == Lang.Fr ? _vs.VoiceIdFr : _vs.VoiceIdEn, l.Text, f, ct);
                got.Add((f, l.At, await _ff.MediaDurationAsync(f, ct)));
            }
            var lines = VideoBuilder.PlaceLines(got, total);
            await _ff.RunOrThrowAsync(FfmpegCommands.MixVoice(withMusic, total, lines, 1.0, output), new Progress<double>(x => RenderSteps.Set(RenderSteps.Mix, 0.4 + x * 0.6)), total, ct);
        }
        else if (voice) File.Copy(withMusic, output, overwrite: true);
        RenderSteps.Set(RenderSteps.Mix, 1);
        return music ?? "";
    }

    string Credit(string music) => music.Length > 0 && _vs.MusicCredits.TryGetValue(Path.GetFileName(music), out var c) ? Environment.NewLine + c : "";

    string Footer(Lang lang)
    {
        var so = _vs.Socials;
        var s = "";
        if (so.YouTube.Length > 0) s += Environment.NewLine + "YouTube : " + so.YouTube;
        if (so.TikTok.Length > 0) s += Environment.NewLine + "TikTok : " + so.TikTok;
        return s;
    }

    /// <summary>Vidéo YouTube 16:9 du rush, dans chaque langue demandée.</summary>
    public async Task<List<string>> BuildYouTubeAsync(Rush r, IProgress<double>? progress, CancellationToken ct)
    {
        FfmpegCommands.Look = _vs.Enhance;   // « Sublimer l'image »
        var plan = PlanYouTube(r);
        if (plan.Count == 0) throw new InvalidOperationException("Aucun passage gardé : coche des passages ou relance l'analyse.");
        double body = plan.Sum(p => p.OutDuration);
        const double outro = 6;
        var outputs = _vs.Outputs; var made = new List<string>();
        var dir = OutDir(r);
        for (int li = 0; li < outputs.Count; li++)
        {
            var (lang, voice) = outputs[li];
            OverlayRenderer.T = Txt.Of(lang);
            double w0 = (double)li / outputs.Count, w1 = 1.0 / outputs.Count;
            var tmp = Path.Combine(Path.GetTempPath(), "GtaClipNamer", "auto-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(tmp);
            try
            {
                RenderSteps.Set(RenderSteps.Voice, 0.1);
                var edit = await ScriptAsync(r, plan, lang, "youtube", body + outro, ct);
                RenderSteps.Set(RenderSteps.Voice, 1);
                var title = OverlayRenderer.AutoTitle(edit.Title, _as.Game, false, Path.Combine(tmp, "title.png"));
                var parts = await RenderPartsAsync(r, plan, false, tmp,
                    i => i == 0 ? new List<Overlay> { new() { Path = title, Start = 0.3, End = Math.Min(plan[0].OutDuration, 5), Fade = true } } : new List<Overlay>(),
                    new Progress<double>(x => { RenderSteps.Set(RenderSteps.Look, x); progress?.Report(w0 + w1 * x * 0.9); }), ct);
                RenderSteps.Set(RenderSteps.Render, 0.2);
                var card = Path.Combine(tmp, "zz-outro.mkv");
                await _ff.RunOrThrowAsync(AutoCommands.Card(OverlayRenderer.AutoOutro(_vs.Socials, false, Path.Combine(tmp, "outro.png")), outro, false, _ff.VideoCodec, Fps, card), null, outro, ct);
                parts.Add(card);
                var list = Path.Combine(tmp, "list.txt");
                File.WriteAllText(list, FfmpegCommands.ConcatList(parts));
                var joined = Path.Combine(tmp, "joined.mkv");
                await _ff.RunOrThrowAsync(FfmpegCommands.Concat(list, joined), null, 0, ct);
                RenderSteps.Set(RenderSteps.Render, 1);
                var name = VideoBuilder.SafeName(edit.Title.Length > 0 ? edit.Title : r.Name) + (outputs.Count > 1 || lang == Lang.Fr ? $" ({Txt.Of(lang).Suffix})" : "");
                var output = Path.Combine(dir, name + ".mp4");
                var music = await FinishAsync(joined, body + outro, lang, voice, edit, tmp, output, ct);

                var best = r.Segs.Where(s => s.Keep).OrderByDescending(RushAnalyzer.FinalScore).FirstOrDefault() ?? plan[0].Seg;
                var frame = Path.Combine(tmp, "thumb.jpg");
                await _ff.RunOrThrowAsync(FfmpegCommands.ExtractFrame(r.Path, best.Mid, frame, 1920), null, 0, ct);
                OverlayRenderer.AutoThumbnail(frame, edit.Title, _as.Game, Path.Combine(dir, name + " - miniature.jpg"));
                File.WriteAllText(Path.Combine(dir, name + " - description.txt"),
                    (lang == Lang.Fr ? "TITRE :" : "TITLE:") + Environment.NewLine + edit.Title + Environment.NewLine + Environment.NewLine +
                    "DESCRIPTION :" + Environment.NewLine + edit.Description + Environment.NewLine + Footer(lang) + Credit(music));
                made.Add(output);
            }
            finally { try { Directory.Delete(tmp, true); } catch { } OverlayRenderer.T = Txt.En; }
        }
        progress?.Report(1);
        return made;
    }

    /// <summary>Shorts verticaux (1:01 pile par défaut) : les meilleurs moments du rush, un short par paquet de moments.</summary>
    public async Task<List<string>> BuildShortsAsync(Rush r, IProgress<double>? progress, CancellationToken ct)
    {
        FfmpegCommands.Look = _vs.Enhance;   // « Sublimer l'image »
        double seconds = _vs.ShortSeconds;
        var outputs = _vs.Outputs; var made = new List<string>();
        var dir = OutDir(r);
        var used = new HashSet<RushSeg>();
        int count = Math.Clamp(_as.Shorts, 1, 5);
        for (int n = 0; n < count; n++)
        {
            var plan = PlanShort(r, seconds, used);
            if (plan.Count == 0) break;
            foreach (var p in plan) used.Add(p.Seg);
            for (int li = 0; li < outputs.Count; li++)
            {
                var (lang, voice) = outputs[li];
                OverlayRenderer.T = Txt.Of(lang);
                double w0 = (n * outputs.Count + li) / (double)(count * outputs.Count), w1 = 1.0 / (count * outputs.Count);
                var tmp = Path.Combine(Path.GetTempPath(), "GtaClipNamer", "autos-" + Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(tmp);
                try
                {
                    double total = plan.Sum(p => p.OutDuration);
                    RenderSteps.Set(RenderSteps.Voice, 0.1);
                    var edit = await ScriptAsync(r, plan, lang, "short", total, ct);
                    RenderSteps.Set(RenderSteps.Voice, 1);
                    var title = OverlayRenderer.AutoTitle(edit.Title, _as.Game, true, Path.Combine(tmp, "title.png"));
                    var outroPng = OverlayRenderer.AutoOutro(_vs.Socials, true, Path.Combine(tmp, "outro.png"));
                    double outroLen = Math.Min(3.5, plan[^1].OutDuration);
                    var parts = await RenderPartsAsync(r, plan, true, tmp, i =>
                    {
                        var ov = new List<Overlay>();
                        if (i == 0) ov.Add(new Overlay { Path = title, Start = 0.2, End = Math.Min(plan[0].OutDuration, 3.6), Fade = true });
                        if (i == plan.Count - 1) ov.Add(new Overlay { Path = outroPng, Start = plan[i].OutDuration - outroLen, End = plan[i].OutDuration + 1, Fade = true });
                        return ov;
                    }, new Progress<double>(x => { RenderSteps.Set(RenderSteps.Look, x); progress?.Report(w0 + w1 * x * 0.9); }), ct);
                    RenderSteps.Set(RenderSteps.Render, 0.3);
                    var list = Path.Combine(tmp, "list.txt");
                    File.WriteAllText(list, FfmpegCommands.ConcatList(parts));
                    var joined = Path.Combine(tmp, "joined.mkv");
                    await _ff.RunOrThrowAsync(FfmpegCommands.Concat(list, joined), null, 0, ct);
                    RenderSteps.Set(RenderSteps.Render, 1);
                    var name = $"Short {n + 1} - " + VideoBuilder.SafeName(edit.Title.Length > 0 ? edit.Title : r.Name) + (outputs.Count > 1 || lang == Lang.Fr ? $" ({Txt.Of(lang).Suffix})" : "");
                    var output = Path.Combine(dir, name + ".mp4");
                    var music = await FinishAsync(joined, total, lang, voice, edit, tmp, output, ct);
                    File.WriteAllText(Path.Combine(dir, name + (lang == Lang.Fr ? " - texte a publier.txt" : " - text to post.txt")),
                        edit.Title + Environment.NewLine + Environment.NewLine + edit.Description + Environment.NewLine + Footer(lang) + Credit(music));
                    made.Add(output);
                }
                finally { try { Directory.Delete(tmp, true); } catch { } OverlayRenderer.T = Txt.En; }
            }
        }
        progress?.Report(1);
        return made;
    }

    async Task<RushEdit> ScriptAsync(Rush r, IList<PlacedSeg> plan, Lang lang, string kind, double total, CancellationToken ct)
    {
        try { return await AutoAi.ScriptAsync(Ai, r, plan, lang, kind, total, _as.Game, _vs.Socials, ct, _ff); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Warning = "IA indisponible pour la voix off, phrases simples utilisées : " + ex.Message;
            return AutoAi.Fallback(r, plan, lang, kind, total, _as.Game);
        }
    }
}
