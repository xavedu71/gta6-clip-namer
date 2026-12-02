using System.Diagnostics;

namespace GtaClipNamer;

/// <summary>
/// Autotest (utilisé par la compilation GitHub) : dessine toutes les incrustations et, si ffmpeg est présent,
/// monte un short et une vidéo de région à partir de clips d'essai. Usage : GtaClipNamer.exe --selftest &lt;dossier&gt;
/// </summary>
public static class SelfTest
{
    public static int Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var log = new List<string>();
        void L(string s) { log.Add($"{DateTime.Now:HH:mm:ss} {s}"); File.WriteAllLines(Path.Combine(outDir, "selftest.log"), log); }
        int fails = 0;
        // jamais de boîte d'erreur bloquante pendant l'autotest : on note l'erreur et on continue
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => { fails++; L("ERREUR interface : " + e.Exception); };
        // garde-fou : au bout de 12 minutes, on écrit le journal et on quitte
        new Thread(() =>
        {
            var start = DateTime.UtcNow; bool told = false;
            while (DateTime.UtcNow - start < TimeSpan.FromMinutes(12))
            {
                Thread.Sleep(1000);
                if (!told && PumpAt is DateTime p && DateTime.UtcNow - p > TimeSpan.FromSeconds(20)) { told = true; L("ERREUR : la boucle de messages ne rend plus la main (dessin en boucle ?)"); }
            }
            L("ERREUR : autotest bloqué, arrêt forcé"); Environment.Exit(3);
        }) { IsBackground = true }.Start();
        try
        {
            Theme.LoadFonts();
            L("Polices : Bebas=" + Theme.DisplayFamily.Name + " Barlow=" + Theme.StrongFamily.Name + " Condensed=" + Theme.LabelFamily.Name);
            var v = new Vehicle { Name = "Thirsty Grouse", Make = "Willard", Set = "Demolition Derby", Type = "Sedan", TypeFr = "Berline" };
            var v2 = new Vehicle { Name = "Dirt Rocket Zombie Bobber", Make = "Western", Set = "All-Terrain", Type = "Chopper" };
            var o = Path.Combine(outDir, "overlays");
            OverlayRenderer.ShortHook(v, "Vice City", Path.Combine(o, "short-hook.png"));
            OverlayRenderer.ShortMap("Vice City", false, Path.Combine(o, "short-map.png"));
            OverlayRenderer.ShortReveal("Inside the parking garage behind the motel, level 2", false, Path.Combine(o, "short-reveal.png"));
            OverlayRenderer.Pin(Path.Combine(o, "pin.png"));
            OverlayRenderer.ShortOutro(new[] { v }, new Socials("@FroZn", "@frozn.gta"), 259, Path.Combine(o, "short-outro.png"));
            OverlayRenderer.ChapterTitle(v2, 3, 12, "Vice City", Path.Combine(o, "yt-chapter.png"));
            OverlayRenderer.LowerThird(v2, 3, Path.Combine(o, "yt-lower.png"));
            OverlayRenderer.WideReveal("Behind the gas station, next to the dumpsters", Path.Combine(o, "yt-reveal.png"));
            OverlayRenderer.IntroCard("Vice City", 12, Path.Combine(o, "yt-intro.png"));
            OverlayRenderer.OutroCard("Vice City", new Socials("@FroZn", "@frozn.gta"), 259, Path.Combine(o, "yt-outro.png"));
            OverlayRenderer.T = Txt.Fr;
            OverlayRenderer.ShortHook(v, "Vice City", Path.Combine(o, "fr-short-hook.png"));
            OverlayRenderer.ShortMap("Vice City", false, Path.Combine(o, "fr-short-map.png"));
            OverlayRenderer.ShortReveal("Dans le parking derrière le motel, niveau 2", false, Path.Combine(o, "fr-short-reveal.png"));
            OverlayRenderer.ShortOutro(new[] { v }, new Socials("@FroZn", "@frozn.gta"), 259, Path.Combine(o, "fr-short-outro.png"));
            OverlayRenderer.ChapterTitle(v2, 3, 12, "Vice City", Path.Combine(o, "fr-yt-chapter.png"));
            OverlayRenderer.IntroCard("Vice City", 12, Path.Combine(o, "fr-yt-intro.png"));
            OverlayRenderer.T = Txt.En;
            L("Incrustations dessinées : " + Directory.GetFiles(o).Length);
        }
        catch (Exception ex) { fails++; L("ERREUR incrustations : " + ex); }

        var ff = Ffmpeg.Find();
        if (ff == null) { L("ffmpeg absent : montage non testé"); return fails; }
        try { ApplicationConfiguration.Initialize(); } catch { }
        try
        {
            ff.DetectEncoderAsync().GetAwaiter().GetResult();
            L("Encodeur : " + ff.EncoderName);
            var media = Path.Combine(outDir, "media"); Directory.CreateDirectory(media);
            string clip = Path.Combine(media, "clip.mp4");
            var gen = new List<string> { "-hide_banner", "-v", "error", "-y",
                "-f", "lavfi", "-i", "testsrc2=s=1920x1080:r=60:d=10", "-f", "lavfi", "-i", "color=c=0x2f8a84:s=1920x1080:r=60:d=14,drawgrid=w=160:h=120:t=6:c=0xa9a4c8,drawbox=x=0:y=700:w=1920:h=380:c=0x5f5ac0:t=fill",
                "-f", "lavfi", "-i", "testsrc=s=1920x1080:r=60:d=18", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:d=42",
                "-filter_complex", "[0:v][1:v][2:v]concat=n=3:v=1:a=0[v]", "-map", "[v]", "-map", "3:a",
                "-c:v", "libx264", "-preset", "ultrafast", "-crf", "30", "-c:a", "aac", "-shortest", clip };
            var r = ff.RunAsync(gen, null, 0, CancellationToken.None).GetAwaiter().GetResult();
            if (r.ExitCode != 0) throw new Exception("génération du clip d'essai : " + r.Log);
            string music = Path.Combine(media, "music.m4a");
            ff.RunAsync(new List<string> { "-hide_banner", "-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=220:sample_rate=44100:d=20", "-c:a", "aac", music }, null, 0, CancellationToken.None).GetAwaiter().GetResult();

            var c = new VideoClip { Path = clip, VehicleName = "Thirsty Grouse", Region = "Vice City", MapStart = 10, MapEnd = 24, SegmentsSure = true, Analyzed = true,
                PinX = 0.5, PinY = 0.5, FocusX = 0.75, Hint = "Inside the parking garage behind the motel, level 2", HintFr = "Dans le parking derrière le motel, niveau 2" };
            ff.ProbeAsync(c, CancellationToken.None).GetAwaiter().GetResult();
            var c2 = new VideoClip { Path = clip, VehicleName = "Dirt Rocket Zombie Bobber", Region = "Vice City", MapStart = 10, MapEnd = 24, SegmentsSure = true, Analyzed = true, PinX = 0.3, Hint = "" };
            ff.ProbeAsync(c2, CancellationToken.None).GetAwaiter().GetResult();
            var vehicles = new Dictionary<string, Vehicle>
            {
                ["Thirsty Grouse"] = new() { Name = "Thirsty Grouse", Make = "Willard", Set = "Demolition Derby", Type = "Sedan" },
                ["Dirt Rocket Zombie Bobber"] = new() { Name = "Dirt Rocket Zombie Bobber", Make = "Western", Set = "All-Terrain", Type = "Chopper" },
            };
            // détection de la carte par ses couleurs (passage 10-24 s du clip d'essai)
            var rgb = ff.RgbFramesAsync(clip, 64, 36, 4, CancellationToken.None).GetAwaiter().GetResult();
            var seg = SegmentDetector.Detect(c.Duration, new List<double>(), new List<double>(), new List<OcrFrame>(), SegmentDetector.MapColorScores(rgb, 64, 36), 4);
            bool okSeg = Math.Abs(seg.MapStart - 10) < 0.6 && Math.Abs(seg.MapEnd - 24) < 0.6;
            if (!okSeg) fails++;
            L($"{(okSeg ? "OK" : "ECHEC")} carte détectée par couleurs : {seg.MapStart:0.00}-{seg.MapEnd:0.00} ({seg.Method})");

            if (Environment.GetEnvironmentVariable("GTACN_SELFTEST_UI_ONLY") == "1")
            {
                L("Mode interface seule : montage non refait");
                goto screens;
            }
            // moteur de voix (Python portable + edge-tts)
            var sw = Stopwatch.StartNew();
            bool voices = false;
            try
            {
                Voices.InstallAsync(new Progress<(double p, string label)>(x => { }), CancellationToken.None).GetAwaiter().GetResult();
                L($"OK voix installées en {sw.Elapsed.TotalSeconds:0}s");
                var vdir = Path.Combine(outDir, "voices"); Directory.CreateDirectory(vdir);
                foreach (var vo in Voices.All.Where(x => x.Id == Voices.DefaultFr || x.Id == Voices.DefaultEn))
                {
                    var f = Path.Combine(vdir, vo.Id + ".mp3");
                    new Voices().SynthesizeAsync(vo.Id, Voices.SampleText(vo.Lang), f, CancellationToken.None).GetAwaiter().GetResult();
                    double d = ff.MediaDurationAsync(f, CancellationToken.None).GetAwaiter().GetResult();
                    bool okV = d > 2 && d < 15;
                    if (!okV) fails++;
                    L($"{(okV ? "OK" : "ECHEC")} voix {vo.Id} : {d:0.0}s, {new FileInfo(f).Length / 1024} Ko");
                }
                voices = true;
            }
            catch (Exception ex) { fails++; L("ERREUR voix : " + ex.Message); }

            var settings = new VideoSettings { OutputDir = Path.Combine(outDir, "videos"), MusicDir = media, Channel = "@FroZn", TikTok = "@frozn.gta", VoiceFr = voices, VoiceEn = voices };
            var b = new VideoBuilder(ff, settings, n => vehicles.GetValueOrDefault(n));
            sw.Restart();
            var shorts = b.BuildShortAsync(new[] { c }, null, CancellationToken.None).GetAwaiter().GetResult();
            foreach (var shortFile in shorts)
            {
                var probe = new VideoClip { Path = shortFile }; ff.ProbeAsync(probe, CancellationToken.None).GetAwaiter().GetResult();
                bool ok = Math.Abs(probe.Duration - 61) < 0.05 && probe.Width == 1080 && probe.Height == 1920 && probe.HasAudio;
                if (!ok) fails++;
                L($"{(ok ? "OK" : "ECHEC")} short {Path.GetFileName(shortFile)} : {probe.Duration:0.000}s {probe.Width}x{probe.Height}");
            }
            if (shorts.Count != (voices ? 2 : 1)) { fails++; L($"ECHEC nombre de shorts : {shorts.Count}"); }
            L($"shorts en {sw.Elapsed.TotalSeconds:0}s");
            sw.Restart();
            var regs = b.BuildRegionAsync("Vice City", new[] { c, c2 }, null, CancellationToken.None).GetAwaiter().GetResult();
            foreach (var reg in regs)
            {
                var p2 = new VideoClip { Path = reg.Video }; ff.ProbeAsync(p2, CancellationToken.None).GetAwaiter().GetResult();
                bool ok2 = Math.Abs(p2.Duration - reg.Duration) < 0.5 && p2.Width == 1920 && File.Exists(reg.Thumbnail) && File.Exists(reg.Description);
                if (!ok2) fails++;
                L($"{(ok2 ? "OK" : "ECHEC")} YouTube {Path.GetFileName(reg.Video)} : {p2.Duration:0.00}s (prévu {reg.Duration:0.00}) {p2.Width}x{p2.Height}");
            }
            L($"YouTube en {sw.Elapsed.TotalSeconds:0}s");
            L(File.ReadAllText(regs[^1].Description));
            foreach (var t in Directory.GetFiles(Path.Combine(outDir, "videos", "Shorts"), "*.txt")) L(File.ReadAllText(t));
        }
        catch (Exception ex) { fails++; L("ERREUR montage : " + ex); }
        screens:
        try { fails += AutoMontage(outDir, ff, L, uiOnly: Environment.GetEnvironmentVariable("GTACN_SELFTEST_UI_ONLY") == "1"); }
        catch (Exception ex) { fails++; L("ERREUR montage auto : " + ex); }
        try { Screens(outDir, Path.Combine(outDir, "media", "clip.mp4"), ff, L); }
        catch (Exception ex) { fails++; L("ERREUR captures d'écran : " + ex); }
        L(fails == 0 ? "AUTOTEST OK" : $"AUTOTEST : {fails} échec(s)");
        return fails;
    }

    /// <summary>Rush d'essai de 40 s : noir, action, carte, temps mort, action.</summary>
    public static string MakeRush(Ffmpeg ff, string dir)
    {
        var rush = Path.Combine(dir, "rush.mp4");
        if (File.Exists(rush)) return rush;
        var a = new List<string> { "-hide_banner", "-v", "error", "-y",
            "-f", "lavfi", "-i", "color=c=black:s=1280x720:r=30:d=3",
            "-f", "lavfi", "-i", "testsrc2=s=1280x720:r=30:d=12",
            "-f", "lavfi", "-i", "color=c=0x2f8a84:s=1280x720:r=30:d=6,drawgrid=w=120:h=90:t=5:c=0xa9a4c8",
            "-f", "lavfi", "-i", "color=c=0x202028:s=1280x720:r=30:d=8,drawbox=x=500:y=300:w=200:h=120:c=0x303040:t=fill",
            "-f", "lavfi", "-i", "mandelbrot=s=1280x720:r=30,trim=duration=11,setpts=PTS-STARTPTS",
            "-f", "lavfi", "-i", "anoisesrc=d=40:c=pink:a=0.02:r=48000",
            "-f", "lavfi", "-i", "sine=f=330:d=40:r=48000",
            "-filter_complex",
            "[0:v][1:v][2:v][3:v][4:v]concat=n=5:v=1:a=0,format=yuv420p[v];" +
            "[6:a]volume='if(between(t,3,15)+between(t,29,40),0.6,0.0)':eval=frame[s];[5:a][s]amix=inputs=2:normalize=0[a]",
            "-map", "[v]", "-map", "[a]", "-c:v", "libx264", "-preset", "veryfast", "-crf", "26", "-c:a", "aac", "-t", "40", rush };
        var r = ff.RunAsync(a, null, 0, CancellationToken.None).GetAwaiter().GetResult();
        if (r.ExitCode != 0) throw new Exception("rush d'essai : " + r.Log);
        return rush;
    }

    /// <summary>Montage auto de bout en bout sur le rush d'essai (sans IA : pas de clé en CI).</summary>
    static int AutoMontage(string outDir, Ffmpeg ff, Action<string> L, bool uiOnly)
    {
        int fails = 0;
        var media = Path.Combine(outDir, "media");
        Directory.CreateDirectory(media);
        var rush = MakeRush(ff, media);
        var vs = new VideoSettings { OutputDir = Path.Combine(outDir, "videos"), MusicDir = media, Channel = "@FroZn", TikTok = "@frozn.gta", VoiceEn = !uiOnly && Voices.Installed };
        var aset = new AutoSettings { YouTubeMinutes = 0.3, Shorts = 1 };
        var b = new AutoBuilder(ff, vs, aset) { Ai = null };
        var r = new Rush { Path = rush };
        var sw = Stopwatch.StartNew();
        b.AnalyzeAsync(r, null, CancellationToken.None).GetAwaiter().GetResult();
        L($"montage auto : analyse en {sw.Elapsed.TotalSeconds:0.0}s — {r.Status}");
        foreach (var s in r.Segs) L($"   {s.Start,5:0.0}-{s.End,5:0.0} {s.ClassLabel,-12} {(s.Keep ? "GARDÉ" : "")}");
        bool okA = r.Segs.Any(s => s.Class == SegClass.Black) && r.Segs.Any(s => s.Class == SegClass.Menu) && !r.Segs.Any(s => s.Keep && s.Class is SegClass.Black or SegClass.Menu);
        if (!okA) fails++;
        L($"{(okA ? "OK" : "ECHEC")} montage auto : noir et carte reconnus et coupés");
        var proj = new AutoProject(); proj.Rushes.Add(r); proj.Save(Path.Combine(outDir, "auto-project.json"));
        if (uiOnly) return fails;

        sw.Restart();
        var yt = b.BuildYouTubeAsync(r, null, CancellationToken.None).GetAwaiter().GetResult();
        foreach (var f in yt)
        {
            var c = new VideoClip { Path = f }; ff.ProbeAsync(c, CancellationToken.None).GetAwaiter().GetResult();
            double expected = b.PlanYouTube(r).Sum(p => p.OutDuration) + 6;
            bool ok = Math.Abs(c.Duration - expected) < 0.2 && c.Width == 1920 && c.HasAudio;
            if (!ok) fails++;
            L($"{(ok ? "OK" : "ECHEC")} montage auto YouTube {Path.GetFileName(f)} : {c.Duration:0.00}s (prévu {expected:0.00}) {c.Width}x{c.Height} en {sw.Elapsed.TotalSeconds:0}s");
        }
        sw.Restart();
        var sh = b.BuildShortsAsync(r, null, CancellationToken.None).GetAwaiter().GetResult();
        foreach (var f in sh)
        {
            var c = new VideoClip { Path = f }; ff.ProbeAsync(c, CancellationToken.None).GetAwaiter().GetResult();
            bool ok = Math.Abs(c.Duration - 61) < 0.05 && c.Width == 1080 && c.Height == 1920;
            if (!ok) fails++;
            L($"{(ok ? "OK" : "ECHEC")} montage auto short {Path.GetFileName(f)} : {c.Duration:0.000}s {c.Width}x{c.Height} en {sw.Elapsed.TotalSeconds:0}s");
        }
        if (yt.Count == 0 || sh.Count == 0) { fails++; L("ECHEC montage auto : aucune vidéo"); }
        foreach (var t in Directory.GetFiles(Path.Combine(outDir, "videos", "Montage auto"), "*.txt", SearchOption.AllDirectories)) L(File.ReadAllText(t));
        return fails;
    }

    static void Pump(double seconds)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds) { PumpAt = DateTime.UtcNow; Application.DoEvents(); PumpAt = null; Thread.Sleep(15); }
        _log?.Invoke($"  attente {seconds:0.#} s → {sw.Elapsed.TotalSeconds:0.0} s");
    }

    static Action<string>? _log;
    static volatile object? _pumpAt;
    static DateTime? PumpAt { get => (DateTime?)_pumpAt; set => _pumpAt = value; }
    static void Capture(Control c, string file)
    {
        _log?.Invoke("capture " + Path.GetFileName(file));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var bmp = new System.Drawing.Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height));
        c.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, c.Width, c.Height));
        bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }

    /// <summary>Captures de l'interface à plusieurs tailles de fenêtre (vérifie que rien n'est caché).</summary>
    static void Screens(string outDir, string clip, Ffmpeg ff, Action<string> L)
    {
        var dir = Path.Combine(outDir, "screens");
        _log = L;
        L("captures : début");
        var proj = VideoProject.DefaultPath;
        string? backup = File.Exists(proj) ? File.ReadAllText(proj) : null;
        try
        {
            var p = new VideoProject { Version = 2 };
            p.Clips.Add(new VideoClip { Path = clip, VehicleName = "Thirsty Grouse", Region = "Vice City", Duration = 42, MapStart = 10, MapEnd = 24, SegmentsSure = true, Analyzed = true, ShortStatus = "✔ 02/12 18:00", Hint = "Inside the parking garage behind the motel, level 2", Captured = DateTime.Now.AddMinutes(-3) });
            p.Clips.Add(new VideoClip { Path = clip.Replace("clip.mp4", "clip2.mp4"), VehicleName = "Dirt Rocket Zombie Bobber", Region = "Vice City", Duration = 42, MapStart = 10, MapEnd = 24, SegmentsSure = false, Analyzed = true, Captured = DateTime.Now.AddMinutes(-2) });
            p.Clips.Add(new VideoClip { Path = clip.Replace("clip.mp4", "clip3.mp4"), Captured = DateTime.Now.AddMinutes(-1) });
            p.Save();

            using var f = new MainForm { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0), ShowInTaskbar = false };
            L("fenêtre principale créée");
            f.Show();
            L("fenêtre principale affichée");
            Pump(2);
            var sizes = new[] { (1320, 880), (1024, 700), (860, 600) };
            foreach (var (w, h) in sizes) { f.Size = new System.Drawing.Size(w, h); Pump(1.2); Capture(f, Path.Combine(dir, $"renommer-{w}.png")); }
            f.ShowTab(true);
            Pump(1);
            foreach (var (w, h) in sizes) { f.Size = new System.Drawing.Size(w, h); Pump(3); Capture(f, Path.Combine(dir, $"montage-{w}.png")); }
            f.Close();

            // onglet Montage auto avec le rush analysé
            var autoPath = AutoProject.DefaultPath;
            string? autoBackup = File.Exists(autoPath) ? File.ReadAllText(autoPath) : null;
            try
            {
                var ap = Path.Combine(outDir, "auto-project.json");
                if (File.Exists(ap)) { Directory.CreateDirectory(Path.GetDirectoryName(autoPath)!); File.Copy(ap, autoPath, true); }
                using var f2 = new MainForm { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0), ShowInTaskbar = false };
                f2.Show(); Pump(2);
                L("onglet Montage auto : ouverture");
                f2.ShowTab(2);
                L("onglet Montage auto : créé");
                Pump(2);
                foreach (var (w, h) in sizes) { f2.Size = new System.Drawing.Size(w, h); Pump(3); Capture(f2, Path.Combine(dir, $"auto-{w}.png")); }
                f2.Close();
            }
            finally { if (autoBackup != null) File.WriteAllText(autoPath, autoBackup); else try { File.Delete(autoPath); } catch { } }

            using (var sf = new SettingsForm(new VideoSettings { Channel = "@FroZn", TikTok = "@frozn.gta", VoiceFr = true }, () => { }) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0), ShowInTaskbar = false })
            {
                sf.Show(); Pump(1.5); Capture(sf, Path.Combine(dir, "reglages-860.png"));
                sf.Size = new System.Drawing.Size(600, 520); Pump(1); Capture(sf, Path.Combine(dir, "reglages-600.png"));
                sf.Close();
            }
            using (var mf = new MusicLibraryForm(new VideoSettings(), () => { }) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0), ShowInTaskbar = false })
            {
                mf.Show(); Pump(1.5); Capture(mf, Path.Combine(dir, "musique.png")); mf.Close();
            }

            var c = new VideoClip { Path = clip, MapStart = 10, MapEnd = 24, PinX = 0.5, PinY = 0.5, FocusX = 0.7 };
            ff.ProbeAsync(c, CancellationToken.None).GetAwaiter().GetResult();
            using var ed = new FramingEditor(c, ff, false) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0), ShowInTaskbar = false };
            ed.Show(); Pump(4);
            Capture(ed, Path.Combine(dir, "editeur-1360.png"));
            ed.Size = new System.Drawing.Size(900, 640); Pump(3);
            Capture(ed, Path.Combine(dir, "editeur-900.png"));
            ed.Close();
            // ambiance Ocean Drive Day
            Theme.ApplyMode(UiMode.OceanDay);
            try
            {
                using var fo = new MainForm { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0), ShowInTaskbar = false };
                fo.Show(); Pump(2);
                fo.Size = new System.Drawing.Size(1320, 880); Pump(1.2); Capture(fo, Path.Combine(dir, "ocean-renommer-1320.png"));
                fo.ShowTab(true); Pump(2); Capture(fo, Path.Combine(dir, "ocean-montage-1320.png"));
                fo.Close();
                using var so = new SettingsForm(new VideoSettings { Channel = "@FroZn", TikTok = "@frozn.gta" }, () => { }) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0), ShowInTaskbar = false };
                so.Show(); Pump(1.5); Capture(so, Path.Combine(dir, "ocean-reglages.png")); so.Close();
            }
            finally { Theme.ApplyMode(UiMode.Sunset); }
            L("Captures d'écran : " + Directory.GetFiles(dir).Length);
        }
        finally
        {
            if (backup != null) File.WriteAllText(proj, backup); else try { File.Delete(proj); } catch { }
        }
    }
}
