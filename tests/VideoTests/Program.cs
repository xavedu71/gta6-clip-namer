// Tests du moteur de montage : nécessite ffmpeg/ffprobe dans le PATH et un dossier de médias d'essai.
// Usage : dotnet run -- <dossier médias>   (clipA.mp4 46 s avec son, clipB_noaudio.mp4 95 s, overlays PNG, music.m4a)
using System.Globalization;
using GtaClipNamer;

var dir = args.Length > 0 ? args[0] : "/tmp/vt/media";
var outDir = Path.Combine(dir, "out"); Directory.CreateDirectory(outDir);
int fails = 0;
void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}"); if (!ok) fails++; }

// ---------- 1. Plans de montage (logique pure) ----------
VideoClip Clip(double d, double m0, double m1, bool audio = true) => new() { Path = "x", Duration = d, MapStart = m0, MapEnd = m1, HasAudio = audio, Width = 1920, Height = 1080, Fps = 60 };
foreach (var (name, c) in new[] {
    ("normal 46s carte 12-26", Clip(46, 12, 26)),
    ("long 95s carte 20-60", Clip(95, 20, 60)),
    ("court 20s carte 3-9", Clip(20, 3, 9)),
    ("très long 300s carte 100-250", Clip(300, 100, 250)),
    ("sans arrivée 30s carte 0-10", Clip(30, 0, 10)) })
{
    var p = Timeline.Short(new[] { c });
    double sum = p.FootageEnd + p.Hold;
    Check(Math.Abs(sum - 61.0) < 0.001 && p.Segs.All(s => s.Speed <= 2.5 && s.Speed >= 0.79 && s.SrcStart >= -0.001 && s.SrcEnd <= c.Duration + 0.001),
          $"short {name}: footage {p.FootageEnd:0.00} + fin {p.Hold:0.00} (figé en plus {p.FrozenExtra:0.0}) = {sum:0.000} | " + string.Join(" ; ", p.Segs.Select(s => $"{(s.Replay ? "REPLAY " : "")}{s.Kind} {s.SrcStart:0.#}-{s.SrcEnd:0.#} x{s.Speed:0.##}")));
}
var p2 = Timeline.Short(new[] { Clip(46, 12, 26), Clip(95, 20, 60) });
Check(Math.Abs(p2.FootageEnd + p2.Hold - 61) < 0.001, $"short 2 véhicules : {p2.FootageEnd:0.00} + {p2.Hold:0.00}, débuts {string.Join(", ", p2.ClipStarts.Select(x => x.ToString("0.0")))}");

// ---------- 2. Détection de la carte ----------
var ocr = new List<OcrFrame>();
for (int t = 0; t < 46; t++)
{
    var lines = t >= 12 && t < 26
        ? new[] { "MAP", "BRIEF", "STATS", "Vice City", "Zoom", "Legend", "Set Waypoint" }
        : new[] { "$12,450", "Press X to enter" };
    ocr.Add(new OcrFrame(t + 0.3, lines));
}
var ff = Ffmpeg.Find();
Check(ff != null, "ffmpeg trouvé : " + ff?.FfmpegPath);
if (ff == null) return 1;
var raw = await ff.GrayFramesAsync(Path.Combine(dir, "clipA.mp4"), 96, 54, 2, CancellationToken.None);
var (times, diffs) = SegmentDetector.Diffs(raw, 96, 54, 2);
var seg = SegmentDetector.Detect(46, times, diffs, ocr);
Check(Math.Abs(seg.MapStart - 12) <= 0.6 && Math.Abs(seg.MapEnd - 26) <= 0.6 && seg.Sure && seg.Region == "Vice City",
      $"carte détectée {seg.MapStart:0.0}-{seg.MapEnd:0.0} (attendu 12-26), sûr={seg.Sure}, région={seg.Region}, méthode={seg.Method}");
var segNoOcr = SegmentDetector.Detect(46, times, diffs, new List<OcrFrame>());
Check(Math.Abs(segNoOcr.MapStart - 12) <= 0.6 && Math.Abs(segNoOcr.MapEnd - 26) <= 0.6,
      $"sans texte (changements d'image seuls) : {segNoOcr.MapStart:0.0}-{segNoOcr.MapEnd:0.0}, {segNoOcr.Method}");
Check(SegmentDetector.MapScore(new[] { "Carte", "Légende", "Placer un point de passage" }) >= 2, "mots du menu carte en français");
Check(SegmentDetector.MapScore(new[] { "Willard Thirsty Grouse", "Berline" }) == 0, "pas de faux positif sur un nom de véhicule");

// ---------- 3. Rendu réel ----------
await ff.DetectEncoderAsync();
Console.WriteLine("Encodeur : " + ff.EncoderName);
var cA = new VideoClip { Path = Path.Combine(dir, "clipA.mp4"), MapStart = seg.MapStart, MapEnd = seg.MapEnd, PinX = 0.8, PinY = 0.5 };
var cB = new VideoClip { Path = Path.Combine(dir, "clipB_noaudio.mp4"), MapStart = 20, MapEnd = 60, PinX = 0.2 };
await ff.ProbeAsync(cA, CancellationToken.None); await ff.ProbeAsync(cB, CancellationToken.None);
Check(Math.Abs(cA.Duration - 46) < 0.2 && cA.HasAudio && cA.Width == 1920 && Math.Abs(cA.Fps - 60) < 0.1, $"probe A : {cA.Duration:0.00}s {cA.Width}x{cA.Height} {cA.Fps:0}fps son={cA.HasAudio}");
Check(!cB.HasAudio, $"probe B : {cB.Duration:0.00}s son={cB.HasAudio}");

async Task<(double dur, int w, int h, bool audio)> Info(string f)
{
    var v = new VideoClip { Path = f }; await ff.ProbeAsync(v, CancellationToken.None); return (v.Duration, v.Width, v.Height, v.HasAudio);
}

// Short 1 véhicule
var plan = Timeline.Short(new[] { cA });
var pin = FfmpegCommands.PinPosition(cA, true);
var pinOut = Timeline.MapTime(plan, 0, cA.EffectivePinTime) ?? plan.FootageEnd - 1;
var ovs = new List<Overlay> {
    new() { Path = Path.Combine(dir, "hook.png"), Start = 0, End = 3 },
    new() { Path = Path.Combine(dir, "maplabel.png"), Start = plan.Segs.First(s => s.Kind == SegKind.Map).OutStart, End = plan.Segs.First(s => s.Kind == SegKind.Map).OutEnd },
    new() { Path = Path.Combine(dir, "pin.png"), Start = pinOut, End = pinOut + 3, X = pin.x - 100, Y = pin.y - 100 },
    new() { Path = Path.Combine(dir, "outro.png"), Start = plan.Total - Timeline.OutroSeconds, End = plan.Total, Fade = true },
};
var outShort = Path.Combine(outDir, "short.mp4");
var last = 0.0;
var prog = new Progress<double>(x => last = x);
var sw = System.Diagnostics.Stopwatch.StartNew();
await ff.RunOrThrowAsync(FfmpegCommands.Render(plan, new[] { cA }, ovs, Path.Combine(dir, "music.m4a"), 0.35, 0.55, ff.VideoCodec, 60, outShort, true), prog, plan.Total, CancellationToken.None);
var i1 = await Info(outShort);
Check(Math.Abs(i1.dur - 61.0) < 0.05 && i1.w == 1080 && i1.h == 1920 && i1.audio, $"SHORT 1 véhicule : {i1.dur:0.000}s {i1.w}x{i1.h} son={i1.audio} ({sw.Elapsed.TotalSeconds:0}s de rendu, progression {last:P0})");

// Short 2 véhicules dont un sans son
var plan2 = Timeline.Short(new[] { cA, cB });
var outShort2 = Path.Combine(outDir, "short2.mp4");
await ff.RunOrThrowAsync(FfmpegCommands.Render(plan2, new[] { cA, cB }, new List<Overlay>(), null, 0.35, 0.55, ff.VideoCodec, 60, outShort2, true), null, plan2.Total, CancellationToken.None);
var i2 = await Info(outShort2);
Check(Math.Abs(i2.dur - 61.0) < 0.05 && i2.audio, $"SHORT 2 véhicules (B sans son, sans musique) : {i2.dur:0.000}s son={i2.audio}");

// Vidéo YouTube : intro + 2 parties + fin, concat, musique
var parts = new List<string>();
var card = Path.Combine(outDir, "intro.mp4");
await ff.RunOrThrowAsync(FfmpegCommands.Card(Path.Combine(dir, "card.png"), 5, ff.VideoCodec, 60, card), null, 5, CancellationToken.None);
parts.Add(card);
var chapters = new List<double>(); double tpos = 5;
foreach (var (c, k) in new[] { (cA, 1), (cB, 2) })
{
    var pp = Timeline.YouTubePart(c);
    var part = Path.Combine(outDir, $"part{k}.mp4");
    var o = new List<Overlay> { new() { Path = Path.Combine(dir, "lower.png"), Start = 0, End = 3.5 } };
    await ff.RunOrThrowAsync(FfmpegCommands.Render(pp, new[] { c }, o, null, 0.35, 0.55, ff.VideoCodec, 60, part, false), null, pp.Total, CancellationToken.None);
    var ip = await Info(part);
    Check(ip.w == 1920 && ip.h == 1080 && Math.Abs(ip.dur - pp.Total) < 0.1, $"partie YouTube {k} : {ip.dur:0.00}s (plan {pp.Total:0.00}) {ip.w}x{ip.h}");
    chapters.Add(tpos); tpos += ip.dur; parts.Add(part);
}
var outro = Path.Combine(outDir, "outro.mp4");
await ff.RunOrThrowAsync(FfmpegCommands.Card(Path.Combine(dir, "card.png"), 6, ff.VideoCodec, 60, outro), null, 6, CancellationToken.None);
parts.Add(outro);
var list = Path.Combine(outDir, "list.txt"); File.WriteAllText(list, FfmpegCommands.ConcatList(parts));
var joined = Path.Combine(outDir, "joined.mp4");
await ff.RunOrThrowAsync(FfmpegCommands.Concat(list, joined), null, 0, CancellationToken.None);
var ij = await Info(joined);
var final = Path.Combine(outDir, "youtube.mp4");
await ff.RunOrThrowAsync(FfmpegCommands.AddMusic(joined, ij.dur, Path.Combine(dir, "music.m4a"), 0.5, final), null, ij.dur, CancellationToken.None);
var iy = await Info(final);
tpos += 6; // fin
Check(Math.Abs(iy.dur - tpos) < 0.3 && iy.w == 1920 && iy.audio, $"VIDÉO YOUTUBE : {iy.dur:0.00}s (attendu {tpos:0.00}) {iy.w}x{iy.h} son={iy.audio}");
var vA = new Vehicle { Name = "Thirsty Grouse", Make = "Willard", Set = "Demolition Derby", Type = "Sedan" };
var vB = new Vehicle { Name = "Royal Ruby Emerus", Make = "Progen", Set = "Ultra-Luxe", Type = "Super" };
var desc = PublishText.YouTubeDescription("Vice City", new List<(Vehicle, double)> { (vA, chapters[0]), (vB, chapters[1]) }, 5, "@FroZn");
Console.WriteLine(desc);
Check(desc.Contains("0:05 #1 Willard Thirsty Grouse"), "chapitres YouTube");
Console.WriteLine(PublishText.ShortCaption(new[] { vA }, "Vice City"));

// frame extraite
var jpg = Path.Combine(outDir, "frame.jpg");
await ff.RunOrThrowAsync(FfmpegCommands.ExtractFrame(cA.Path, 30, jpg), null, 0, CancellationToken.None);
Check(File.Exists(jpg) && new FileInfo(jpg).Length > 1000, "image extraite pour aperçu / miniature");

Console.WriteLine(fails == 0 ? "TOUS LES TESTS VIDÉO OK" : $"{fails} ÉCHEC(S)");
return fails == 0 ? 0 : 1;
