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
            OverlayRenderer.ShortOutro(new[] { v }, "@FroZn", 259, Path.Combine(o, "short-outro.png"));
            OverlayRenderer.ChapterTitle(v2, 3, 12, "Vice City", Path.Combine(o, "yt-chapter.png"));
            OverlayRenderer.LowerThird(v2, 3, Path.Combine(o, "yt-lower.png"));
            OverlayRenderer.WideReveal("Behind the gas station, next to the dumpsters", Path.Combine(o, "yt-reveal.png"));
            OverlayRenderer.IntroCard("Vice City", 12, Path.Combine(o, "yt-intro.png"));
            OverlayRenderer.OutroCard("Vice City", "@FroZn", 259, Path.Combine(o, "yt-outro.png"));
            L("Incrustations dessinées : " + Directory.GetFiles(o).Length);
        }
        catch (Exception ex) { fails++; L("ERREUR incrustations : " + ex); }

        var ff = Ffmpeg.Find();
        if (ff == null) { L("ffmpeg absent : montage non testé"); return fails; }
        try
        {
            ff.DetectEncoderAsync().GetAwaiter().GetResult();
            L("Encodeur : " + ff.EncoderName);
            var media = Path.Combine(outDir, "media"); Directory.CreateDirectory(media);
            string clip = Path.Combine(media, "clip.mp4");
            var gen = new List<string> { "-hide_banner", "-v", "error", "-y",
                "-f", "lavfi", "-i", "testsrc2=s=1920x1080:r=60:d=10", "-f", "lavfi", "-i", "smptehdbars=s=1920x1080:r=60:d=14",
                "-f", "lavfi", "-i", "testsrc=s=1920x1080:r=60:d=18", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:d=42",
                "-filter_complex", "[0:v][1:v][2:v]concat=n=3:v=1:a=0[v]", "-map", "[v]", "-map", "3:a",
                "-c:v", "libx264", "-preset", "ultrafast", "-crf", "30", "-c:a", "aac", "-shortest", clip };
            var r = ff.RunAsync(gen, null, 0, CancellationToken.None).GetAwaiter().GetResult();
            if (r.ExitCode != 0) throw new Exception("génération du clip d'essai : " + r.Log);
            string music = Path.Combine(media, "music.m4a");
            ff.RunAsync(new List<string> { "-hide_banner", "-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=220:sample_rate=44100:d=20", "-c:a", "aac", music }, null, 0, CancellationToken.None).GetAwaiter().GetResult();

            var c = new VideoClip { Path = clip, VehicleName = "Thirsty Grouse", Region = "Vice City", MapStart = 10, MapEnd = 24, SegmentsSure = true, Analyzed = true,
                PinX = 0.7, PinY = 0.55, Hint = "Inside the parking garage behind the motel, level 2" };
            ff.ProbeAsync(c, CancellationToken.None).GetAwaiter().GetResult();
            var c2 = new VideoClip { Path = clip, VehicleName = "Dirt Rocket Zombie Bobber", Region = "Vice City", MapStart = 10, MapEnd = 24, SegmentsSure = true, Analyzed = true, PinX = 0.3, Hint = "" };
            ff.ProbeAsync(c2, CancellationToken.None).GetAwaiter().GetResult();
            var vehicles = new Dictionary<string, Vehicle>
            {
                ["Thirsty Grouse"] = new() { Name = "Thirsty Grouse", Make = "Willard", Set = "Demolition Derby", Type = "Sedan" },
                ["Dirt Rocket Zombie Bobber"] = new() { Name = "Dirt Rocket Zombie Bobber", Make = "Western", Set = "All-Terrain", Type = "Chopper" },
            };
            var settings = new VideoSettings { OutputDir = Path.Combine(outDir, "videos"), MusicDir = media, Channel = "@FroZn" };
            var b = new VideoBuilder(ff, settings, n => vehicles.GetValueOrDefault(n));
            var sw = Stopwatch.StartNew();
            var shortFile = b.BuildShortAsync(new[] { c }, null, CancellationToken.None).GetAwaiter().GetResult();
            var probe = new VideoClip { Path = shortFile }; ff.ProbeAsync(probe, CancellationToken.None).GetAwaiter().GetResult();
            bool ok = Math.Abs(probe.Duration - 61) < 0.05 && probe.Width == 1080 && probe.Height == 1920;
            if (!ok) fails++;
            L($"{(ok ? "OK" : "ECHEC")} short : {probe.Duration:0.000}s {probe.Width}x{probe.Height} en {sw.Elapsed.TotalSeconds:0}s");
            sw.Restart();
            var reg = b.BuildRegionAsync("Vice City", new[] { c, c2 }, null, CancellationToken.None).GetAwaiter().GetResult();
            var p2 = new VideoClip { Path = reg.Video }; ff.ProbeAsync(p2, CancellationToken.None).GetAwaiter().GetResult();
            bool ok2 = Math.Abs(p2.Duration - reg.Duration) < 0.5 && p2.Width == 1920 && File.Exists(reg.Thumbnail) && File.Exists(reg.Description);
            if (!ok2) fails++;
            L($"{(ok2 ? "OK" : "ECHEC")} YouTube : {p2.Duration:0.00}s (prévu {reg.Duration:0.00}) {p2.Width}x{p2.Height} en {sw.Elapsed.TotalSeconds:0}s");
            L(File.ReadAllText(reg.Description));
        }
        catch (Exception ex) { fails++; L("ERREUR montage : " + ex); }
        L(fails == 0 ? "AUTOTEST OK" : $"AUTOTEST : {fails} échec(s)");
        return fails;
    }
}
