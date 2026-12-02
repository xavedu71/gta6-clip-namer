namespace GtaClipNamer;

/// <summary>Fabrique les shorts (9:16, 1:01) et les vidéos YouTube par région (16:9).</summary>
public sealed class VideoBuilder
{
    readonly Ffmpeg _ff;
    readonly VideoSettings _s;
    readonly Func<string, Vehicle?> _vehicle;
    static readonly Random Rng = new();

    public VideoBuilder(Ffmpeg ff, VideoSettings settings, Func<string, Vehicle?> findVehicle)
    {
        _ff = ff; _s = settings; _vehicle = findVehicle;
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
    /// <summary>Short vertical de durée exacte (61 s) avec 1 à 3 véhicules. Renvoie le chemin de la vidéo.</summary>
    public async Task<string> BuildShortAsync(IList<VideoClip> clips, IProgress<double>? progress, CancellationToken ct)
    {
        if (clips.Count == 0) throw new ArgumentException("Aucun clip.");
        foreach (var c in clips)
            if (!c.HasSegments) throw new InvalidOperationException($"Le passage de la carte n'est pas réglé pour {Path.GetFileName(c.Path)}.");

        var vehicles = clips.Select(VehicleOf).ToList();
        var plan = Timeline.Short(clips, _s.ShortSeconds);
        int fps = Ffmpeg.OutputFps(clips);
        var tmp = NewTemp();
        try
        {
            var ov = new List<Overlay>();
            string pin = OverlayRenderer.Pin(Path.Combine(tmp, "pin.png"));
            for (int i = 0; i < clips.Count; i++)
            {
                var c = clips[i];
                string region = c.Region;
                double start = plan.ClipStarts[i];
                ov.Add(new Overlay { Path = OverlayRenderer.ShortHook(vehicles[i], region, Path.Combine(tmp, $"hook{i}.png")), Start = start, End = start + 3.2 });

                foreach (var s in plan.Segs.Where(s => s.ClipIndex == i))
                {
                    if (s.Kind == SegKind.Map)
                        ov.Add(new Overlay { Path = OverlayRenderer.ShortMap(region, s.Replay, Path.Combine(tmp, $"map{i}_{plan.Segs.IndexOf(s)}.png")), Start = Math.Max(s.OutStart, start + 3.2), End = s.OutEnd });
                    else if (s.Kind == SegKind.Reveal)
                        ov.Add(new Overlay { Path = OverlayRenderer.ShortReveal(c.Hint, s.Replay, Path.Combine(tmp, $"reveal{i}_{plan.Segs.IndexOf(s)}.png")), Start = s.OutStart + 0.2, End = s.OutEnd });
                }

                var tp = Timeline.MapTime(plan, i, c.EffectivePinTime);
                if (tp != null)
                {
                    var (px, py) = FfmpegCommands.PinPosition(c, vertical: true);
                    ov.Add(new Overlay { Path = pin, Start = tp.Value, End = tp.Value + 3.5, X = px - OverlayRenderer.PinAnchorX, Y = py - OverlayRenderer.PinAnchorY });
                }
            }
            double holdStart = plan.Total - Math.Max(Timeline.OutroSeconds, plan.Hold);
            ov.Add(new Overlay { Path = OverlayRenderer.ShortOutro(vehicles, _s.Channel, _s.TotalVehicles, Path.Combine(tmp, "outro.png")), Start = holdStart, End = plan.Total });

            var dir = Path.Combine(OutputDir, "Shorts");
            Directory.CreateDirectory(dir);
            var name = SafeName(string.Join(" + ", vehicles.Select(v => v.Display)));
            var output = Path.Combine(dir, name + ".mp4");
            var args = FfmpegCommands.Render(plan, clips, ov, PickMusic(), _s.GameVolume, _s.MusicVolume, _ff.VideoCodec, fps, output, vertical: true);
            await _ff.RunOrThrowAsync(args, progress, plan.Total, ct);

            var region0 = clips.Select(c => c.Region).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r)) ?? "";
            File.WriteAllText(Path.Combine(dir, name + " - texte a publier.txt"), PublishText.ShortCaption(vehicles, region0));
            return output;
        }
        finally { Cleanup(tmp); }
    }

    // ================================================================== YOUTUBE PAR RÉGION
    public sealed record RegionResult(string Video, string Description, string Thumbnail, double Duration);

    public async Task<RegionResult> BuildRegionAsync(string region, IList<VideoClip> clips, IProgress<double>? progress, CancellationToken ct)
    {
        if (clips.Count == 0) throw new ArgumentException("Aucun clip dans cette région.");
        foreach (var c in clips)
            if (!c.HasSegments) throw new InvalidOperationException($"Le passage de la carte n'est pas réglé pour {Path.GetFileName(c.Path)}.");

        const int fps = 60;
        const double intro = 5, outro = 6;
        var tmp = NewTemp();
        try
        {
            var plans = clips.Select(c => Timeline.YouTubePart(c)).ToList();
            double totalWork = intro + outro + plans.Sum(p => p.Total) * 1.0;
            double done = 0;
            IProgress<double> Step(double weight) => new Progress<double>(x => progress?.Report(Math.Min(0.97, (done + x * weight) / totalWork)));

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
                if (reveal != null)
                    ov.Add(new Overlay { Path = OverlayRenderer.WideReveal(c.Hint, Path.Combine(tmp, $"rv{i}.png")), Start = reveal.OutStart + 0.2, End = Math.Min(plan.Total, reveal.OutStart + 7) });
                var tp = Timeline.MapTime(plan, 0, c.EffectivePinTime);
                if (tp != null)
                {
                    var (px, py) = FfmpegCommands.PinPosition(c, vertical: false);
                    ov.Add(new Overlay { Path = pin, Start = tp.Value, End = tp.Value + 3.5, X = px - OverlayRenderer.PinAnchorX, Y = py - OverlayRenderer.PinAnchorY });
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
            var baseName = SafeName($"GTA 6 - All {clips.Count} Standout Vehicles in {region}");
            var list = Path.Combine(tmp, "list.txt");
            File.WriteAllText(list, FfmpegCommands.ConcatList(parts));
            var joined = Path.Combine(tmp, "joined.mp4");
            await _ff.RunOrThrowAsync(FfmpegCommands.Concat(list, joined), null, 0, ct);

            var output = Path.Combine(dir, baseName + ".mp4");
            var music = PickMusic();
            if (music != null)
                await _ff.RunOrThrowAsync(FfmpegCommands.AddMusic(joined, total, music, _s.MusicVolume * 0.6, output), null, total, ct);
            else
                File.Copy(joined, output, overwrite: true);

            // miniature : image du véhicule n°1 au moment du repère
            var frame = Path.Combine(tmp, "thumb-frame.jpg");
            var first = clips[0];
            await _ff.RunOrThrowAsync(FfmpegCommands.ExtractFrame(first.Path, first.EffectivePinTime, frame, 1920), null, 0, ct);
            var thumb = OverlayRenderer.Thumbnail(frame, region, clips.Count, Path.Combine(dir, baseName + " - miniature.jpg"));

            var desc = Path.Combine(dir, baseName + " - description.txt");
            File.WriteAllText(desc, PublishText.YouTubeDescription(region, chapters, intro, _s.Channel));
            progress?.Report(1);
            return new RegionResult(output, desc, thumb, total);
        }
        finally { Cleanup(tmp); }
    }
}
