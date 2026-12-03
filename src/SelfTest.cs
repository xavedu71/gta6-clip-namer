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
        // garde-fou : au bout de 28 minutes, on écrit le journal et on quitte
        new Thread(() =>
        {
            var start = DateTime.UtcNow; bool told = false;
            while (DateTime.UtcNow - start < TimeSpan.FromMinutes(28))
            {
                Thread.Sleep(1000);
                if (!told && PumpAt is DateTime p && DateTime.UtcNow - p > TimeSpan.FromSeconds(20)) { told = true; L("ERREUR : la boucle de messages ne rend plus la main (dessin en boucle ?)"); }
            }
            L("ERREUR : autotest bloqué, arrêt forcé"); Environment.Exit(3);
        }) { IsBackground = true }.Start();
        try
        {
            Brand.LoadFonts();
            L("Polices : Bebas=" + Brand.DisplayFamily.Name + " Barlow=" + Brand.StrongFamily.Name + " Condensed=" + Brand.LabelFamily.Name);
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

        // chaîne IA gratuite (faux serveur, hors ligne) : format OpenRouter + bascule 503 / 429 → Gemini
        foreach (var (ok, what) in Wait(AiSelfCheck.RunAsync(), 60))
        {
            if (!ok) fails++;
            L((ok ? "IA OK : " : "ERREUR IA : ") + what);
        }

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
    /// <summary>Attend une tâche en laissant tourner la boucle de messages (WebView2 en a besoin).</summary>
    static T Wait<T>(Task<T> t, double timeoutSeconds = 60)
    {
        var sw = Stopwatch.StartNew();
        while (!t.IsCompleted && sw.Elapsed.TotalSeconds < timeoutSeconds) { PumpAt = DateTime.UtcNow; Application.DoEvents(); PumpAt = null; Thread.Sleep(10); }
        if (!t.IsCompleted) throw new TimeoutException("délai dépassé");
        return t.GetAwaiter().GetResult();
    }
    static void Wait(Task t, double timeoutSeconds = 60) => Wait(t.ContinueWith(x => { x.GetAwaiter().GetResult(); return 0; }), timeoutSeconds);

    /// <summary>Capture de la page affichée par WebView2 (PNG).</summary>
    static void CapturePage(MainForm f, string file)
    {
        _log?.Invoke("capture " + Path.GetFileName(file));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var fs = File.Create(file);
        Wait(f.Web.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, fs));
    }

    static string Js(MainForm f, string script) => Wait(f.Web.CoreWebView2.ExecuteScriptAsync(script));

    /// <summary>
    /// Captures de l'interface WebView2 : chaque onglet, les deux ambiances, plusieurs tailles de fenêtre, la fenêtre de cadrage,
    /// les réglages et la musique. Vérifie aussi que la page n'a eu aucune erreur JavaScript.
    /// </summary>
    static void Screens(string outDir, string clip, Ffmpeg ff, Action<string> L)
    {
        var dir = Path.Combine(outDir, "screens");
        _log = L;
        L("captures : début");
        var backups = new[] { VideoProject.DefaultPath, AutoProject.DefaultPath }.Select(p => (p, bak: p + ".selftest-bak")).ToList();
        foreach (var (p, bak) in backups) if (File.Exists(p)) File.Copy(p, bak, true);
        try
        {
            // projet d'essai : un clip analysé, un rush analysé
            var proj = VideoProject.Shared;
            proj.Clips.Clear();
            proj.Clips.Add(new VideoClip { Path = clip, VehicleName = "Thirsty Grouse", Region = "Vice City", MapStart = 10, MapEnd = 24, SegmentsSure = true, Analyzed = true, Duration = 42,
                Hint = "Inside the parking garage behind the motel, level 2", HintFr = "Dans le parking derrière le motel, niveau 2", ShortStatus = "✔ 02/12 21:14" });
            proj.Clips.Add(new VideoClip { Path = Path.Combine(Path.GetDirectoryName(clip)!, "clip-b.mp4"), VehicleName = "", Region = "", Analyzed = false });
            proj.Settings.Channel = "@FroZn"; proj.Settings.TikTok = "@frozn.gta";
            proj.Save();
            var ap = AutoProject.Load(Path.Combine(outDir, "auto-project.json"));
            foreach (var r in ap.Rushes) { r.Goal = "easter egg : fragment de météorite + arme unique"; r.Story = "[easter egg / secret] fragment de météorite sur le toit du phare — ici : la montée et la récompense"; }
            ap.Save();

            var data = Path.Combine(Path.GetTempPath(), "GtaClipNamer-selftest-webview");
            using var f = new MainForm(data) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0), ShowInTaskbar = false };
            f.Size = new System.Drawing.Size(1440, 900);
            f.Show();
            Wait(f.Ready.Task, 90);
            L("page chargée");
            Pump(2.5);
            CapturePage(f, Path.Combine(dir, "intro.png"));
            L("intro : " + Js(f, "(() => { const v = document.querySelector('#introVideo'); return v ? `${v.currentSrc.split('/').pop()} t=${v.currentTime.toFixed(1)} muet=${v.muted}` : 'déjà fermée'; })()"));
            Js(f, "LS.test.skipIntro()");
            Pump(1.2);
            var shot = Path.Combine(Path.GetDirectoryName(clip)!, "GTA_20261202153100.png");
            ff.RunAsync(new List<string> { "-hide_banner", "-v", "error", "-y", "-ss", "3", "-i", clip, "-frames:v", "1", shot }, null, 0, CancellationToken.None).GetAwaiter().GetResult();
            f.Bridge!.SelfTestSeed(clip, shot);
            Pump(1);
            foreach (var theme in new[] { "sunset", "ocean" })
            {
                Js(f, $"LS.test.theme('{theme}')");
                foreach (var tab in new[] { "rename", "video", "auto", "mini", "settings" })
                {
                    Js(f, $"LS.test.tab('{tab}')");
                    Pump(tab == "rename" ? 1.6 : 1.2);
                    CapturePage(f, Path.Combine(dir, $"{theme}-{tab}-1440.png"));
                }
            }
            Js(f, "LS.test.theme('sunset')");
            foreach (var (w, h) in new[] { (1100, 720), (900, 620) })
            {
                f.Size = new System.Drawing.Size(w, h); Pump(1);
                foreach (var tab in new[] { "rename", "video", "auto" })
                {
                    Js(f, $"LS.test.tab('{tab}')"); Pump(1);
                    CapturePage(f, Path.Combine(dir, $"sunset-{tab}-{w}.png"));
                }
            }
            f.Size = new System.Drawing.Size(1440, 900); Pump(1);
            Js(f, "LS.test.tab('video')"); Pump(0.6);
            Js(f, "LS.test.framing()"); Pump(2.5);
            CapturePage(f, Path.Combine(dir, "sunset-cadrage.png"));
            Js(f, "LS.test.closeModal()"); Pump(0.5);
            Js(f, "LS.test.music()"); Pump(1.5);
            CapturePage(f, Path.Combine(dir, "sunset-musique.png"));
            Js(f, "LS.test.closeModal()"); Pump(0.5);
            Js(f, "LS.test.usbBanner()"); Js(f, "LS.test.tab('rename')"); Pump(1.2);
            CapturePage(f, Path.Combine(dir, "sunset-usb-banner.png"));
            MiniMaker(f, dir, L);
            var errors = Js(f, "JSON.stringify(LS.test.errors())");
            L("erreurs JavaScript : " + errors);
            if (errors.Trim('"') != "[]" && errors != "\"[]\"") throw new Exception("erreurs JavaScript dans l'interface : " + errors);
            f.Close();
            L("Captures d'écran : " + Directory.GetFiles(dir).Length);
        }
        finally
        {
            foreach (var (p, bak) in backups)
            {
                try { if (File.Exists(bak)) { File.Copy(bak, p, true); File.Delete(bak); } else if (File.Exists(p)) File.Delete(p); } catch { }
            }
        }
    }

    /// <summary>
    /// Mini-Maker : vrai détourage (modèle ISNet téléchargé si besoin) d'une image GTA du dépôt, contrôle du masque,
    /// puis miniatures YouTube / Short dans plusieurs styles.
    /// </summary>
    static void MiniMaker(MainForm f, string dir, Action<string> L)
    {
        var img = new[] { Path.Combine(Environment.CurrentDirectory, "assets", "banner.jpg"), Path.Combine(AppContext.BaseDirectory, "..", "assets", "banner.jpg") }
            .Select(Path.GetFullPath).FirstOrDefault(File.Exists);
        if (img == null) { L("mini-maker : image d'essai introuvable, étape sautée"); return; }
        if (!BackgroundRemover.ModelInstalled)
        {
            L("mini-maker : téléchargement du modèle…");
            Wait(BackgroundRemover.DownloadModelAsync(new Progress<double>(), CancellationToken.None), 600);
        }
        using (var rm = new BackgroundRemover())
        {
            var r = Wait(rm.CutAsync(img, Path.Combine(dir, "..", "mini"), CancellationToken.None), 300);
            using var bmp = new System.Drawing.Bitmap(r.CutPath);
            long opaque = 0, total = (long)r.SourceWidth * r.SourceHeight;
            for (int y = 0; y < bmp.Height; y += 2) for (int x = 0; x < bmp.Width; x += 2) if (bmp.GetPixel(x, y).A > 128) opaque += 4;
            double cover = (double)opaque / total;
            L($"mini-maker : détourage {r.Seconds:0.0} s, sujet {r.Width}×{r.Height} à ({r.X},{r.Y}), {cover:P1} de l'image");
            if (cover < 0.02 || cover > 0.85) throw new Exception($"détourage suspect : {cover:P1} de l'image gardée");
        }
        Js(f, "LS.test.tab('mini')"); Pump(0.5);
        Js(f, $"LS.mini.test({System.Text.Json.JsonSerializer.Serialize(img)}, 'youtube', 'neon')");
        for (int i = 0; i < 240 && !Js(f, "LS.mini.state().cut").Contains("true"); i++) Pump(0.5);
        if (!Js(f, "LS.mini.state().cut").Contains("true")) throw new Exception("Mini-Maker : le détourage n'est pas arrivé dans l'interface");
        L("mini-maker : " + Js(f, "JSON.stringify(LS.mini.state())"));
        foreach (var (fmt, tpl) in new[] { ("youtube", "neon"), ("youtube", "ocean"), ("youtube", "loading"), ("short", "wanted"), ("short", "clean") })
        {
            Js(f, $"LS.mini.set('{fmt}', '{tpl}')"); Pump(1.4);
            CapturePage(f, Path.Combine(dir, $"mini-{fmt}-{tpl}.png"));
        }
        // usage intensif (zooms, styles, formats) : l'aperçu ne doit jamais devenir vide ni clignoter
        Js(f, "LS.mini.set('youtube', 'neon')"); Pump(0.8);
        for (int i = 0; i < 40; i++) { Js(f, $"LS.mini.move('sub', {(i % 7) * 0.01:0.00}, 0, {0.6 + (i % 20) * 0.08:0.00}, 0)"); Pump(0.05); }
        foreach (var tpl in new[] { "ocean", "wanted", "loading", "clean", "mystere", "neon" }) { Js(f, $"LS.mini.set(null, '{tpl}')"); Pump(0.3); }
        Js(f, "LS.mini.set('short', null)"); Pump(0.5); Js(f, "LS.mini.set('youtube', null)"); Pump(1.5);
        var px = Js(f, "(()=>{const c=document.querySelector('#mCanvas');const d=c.getContext('2d').getImageData(0,0,c.width,c.height).data;let n=0,t=0;for(let i=3;i<d.length;i+=400){t++;if(d[i]>0)n++}return n+'/'+t})()");
        var thumbs = Js(f, "[...document.querySelectorAll('.mini-tpl canvas')].filter(c=>{const d=c.getContext('2d').getImageData(0,0,c.width,c.height).data;for(let i=3;i<d.length;i+=40)if(d[i]>0)return true;return false}).length");
        L($"mini-maker : après usage intensif, aperçu {px} pixels dessinés, {thumbs} vignettes affichées, mesures {Js(f, "JSON.stringify(LS.mini.perf())")}");
        CapturePage(f, Path.Combine(dir, "mini-stress.png"));
        var parts = px.Trim('"').Split('/');
        if (parts.Length != 2 || parts[0] != parts[1] || !thumbs.Contains("6")) throw new Exception("Mini-Maker : aperçu ou vignettes vides après usage intensif");
        // MiniaMaker-CTR : combo appliqué, audit /10, déclinaison 9:16
        Js(f, "LS.mini.combo({angle:'curiosite',title:'La voiture la plus rare de GTA 6',text:'INTROUVABLE ICI',concept:'',element:'fleche',badge:'',style:'neon',behind:false})"); Pump(1.2);
        var auditTxt = Js(f, "JSON.stringify(LS.mini.audit())");
        L("miniamaker-ctr : audit " + auditTxt);
        if (!auditTxt.Contains("score")) throw new Exception("Audit CTR indisponible");
        CapturePage(f, Path.Combine(dir, "ctr-youtube.png"));
        Js(f, "LS.mini.decline()"); Pump(1.5);
        CapturePage(f, Path.Combine(dir, "ctr-short.png"));
        // dock de progression liquide (étapes réelles affichées par les capsules)
        Js(f, "LeonidaProgress.update({mode:'MONTAGE GPU',heading:'Rendu de la vidéo',detail:'Autotest',percent:63,steps:[100,70,60,0]})"); Pump(1.2);
        CapturePage(f, Path.Combine(dir, "dock.png"));
        Js(f, "LeonidaProgress.hide()");
        // base Leonida chargée (9 catégories)
        var cat = LeonidaCatalog.Current ?? throw new Exception("Base Leonida non chargée");
        var stats = cat.Stats();
        L("base Leonida : " + string.Join(", ", stats.Select(kv => $"{kv.Key} {kv.Value}")) + $" (version {cat.Version})");
        if (stats.Values.Any(v => v == 0) || cat.Items.Count < 700) throw new Exception("Base Leonida incomplète");
    }
}
