// Tests du montage automatique (analyse d'un rush synthétique, choix des passages, rendu exact) — ffmpeg réel.
using System.Diagnostics;
using GtaClipNamer;

int fails = 0;
void Check(bool ok, string what) { if (!ok) fails++; Console.WriteLine((ok ? "OK   " : "FAIL ") + what); }
var dir = args.Length > 0 ? args[0] : "/tmp/autotest";
Directory.CreateDirectory(dir);
var ff = Ffmpeg.Find() ?? throw new Exception("ffmpeg introuvable");
await ff.DetectEncoderAsync();

// rush : 0-3 noir | 3-15 action (mouvement + son fort) | 15-21 carte | 21-29 image figée silencieuse | 29-40 action
var rush = Path.Combine(dir, "rush.mp4");
if (!File.Exists(rush))
{
    var a = new List<string> { "-hide_banner", "-v", "error", "-y",
        "-f", "lavfi", "-i", "color=c=black:s=1280x720:r=30:d=3",
        "-f", "lavfi", "-i", "testsrc2=s=1280x720:r=30:d=12",
        "-f", "lavfi", "-i", "color=c=0x2f8a84:s=1280x720:r=30:d=6,drawgrid=w=120:h=90:t=5:c=0xa9a4c8",
        "-f", "lavfi", "-i", "color=c=0x404048:s=1280x720:r=30:d=8,drawbox=x=500:y=300:w=200:h=120:c=0x606070:t=fill",
        "-f", "lavfi", "-i", "mandelbrot=s=1280x720:r=30,trim=duration=11,setpts=PTS-STARTPTS",
        "-f", "lavfi", "-i", "anoisesrc=d=40:c=pink:a=0.02:r=48000",
        "-f", "lavfi", "-i", "sine=f=330:d=40:r=48000",
        "-filter_complex",
        "[0:v][1:v][2:v][3:v][4:v]concat=n=5:v=1:a=0,format=yuv420p[v];" +
        "[6:a]volume='if(between(t,3,15)+between(t,29,40),0.6,0.0)':eval=frame[s];[5:a][s]amix=inputs=2:normalize=0[a]",
        "-map", "[v]", "-map", "[a]", "-c:v", "libx264", "-preset", "veryfast", "-crf", "26", "-c:a", "aac", "-t", "40", rush };
    var psi = new ProcessStartInfo(ff.FfmpegPath) { UseShellExecute = false };
    foreach (var x in a) psi.ArgumentList.Add(x);
    Process.Start(psi)!.WaitForExit();
}
var r = new Rush { Path = rush };
var c = r.AsClip(); await ff.ProbeAsync(c, CancellationToken.None);
r.Duration = c.Duration; r.Width = c.Width; r.Height = c.Height; r.Fps = c.Fps; r.HasAudio = c.HasAudio;
var sw = Stopwatch.StartNew();
var f = await RushAnalyzer.MeasureAsync(ff, r, null, CancellationToken.None);
Console.WriteLine($"  mesures : {f.Count} tranches en {sw.Elapsed.TotalSeconds:0.0}s ; son {f.Loud.Count}");
r.Segs = RushAnalyzer.Segment(f, r.Duration);
foreach (var s in r.Segs) Console.WriteLine($"  {s.Start,5:0.0}-{s.End,5:0.0} {s.ClassLabel,-12} score {s.Score:0.00} mvt {s.Motion:0.000} son {s.Loudness:0} lum {s.Luma:0.00}");
SegClass At(double t) => r.Segs.First(s => s.Start <= t && t < s.End).Class;
Check(At(1.5) == SegClass.Black, "noir reconnu");
Check(At(18) == SegClass.Menu, "carte / menu reconnu");
Check(At(25) == SegClass.Idle, "image figée = temps mort");
Check(At(8) is SegClass.Action or SegClass.Calm && At(35) is SegClass.Action or SegClass.Calm, "gameplay en mouvement");
Check(r.Segs.All(s => s.Duration >= 1) && Math.Abs(r.Segs[^1].End - r.Duration) < 0.6 && r.Segs[0].Start == 0, "passages contigus, ≥ 1 s");

// textes du jeu : un objet ramassé devient un moment clé ; le HUD qui revient sans cesse est ignoré
var ocr = new List<OcrFrame>();
for (int t = 0; t < 40; t++)
{
    var lines = new List<string> { "$ 12 500" };
    if (t == 33 || t == 34) lines.Add("Fragment de météorite ramassé");
    if (t == 9) lines.Add("x");
    ocr.Add(new OcrFrame(t + 0.5, lines));
}
r.GameEvents = RushAnalyzer.Events(ocr, "easter egg fragment de météorite");
r.MotionTrack = f.Motion.Select(x => (float)x).ToList(); r.LoudTrack = f.Loud.Select(x => (float)x).ToList();
RushAnalyzer.Enrich(r);
Check(r.GameEvents.Count == 1 && r.GameEvents[0].Strong && r.Segs.Single(s => s.Key).Start <= 33.5, $"objet ramassé = moment clé ({r.GameEvents.Count} texte(s) retenu(s))");
RushAnalyzer.ChooseForYouTube(r, 18);
Check(r.Segs.Single(s => s.Key).Keep, "le moment clé est gardé");
var pieces = RushAnalyzer.Pieces(r);
Check(pieces.Count > 0 && pieces.All(p => p.Keep) && Math.Abs(pieces.Sum(p => p.Duration) - r.KeptSeconds) < 4, $"morceaux recalés sur des instants calmes : {string.Join(", ", pieces.Select(p => $"{p.Start:0.0}-{p.End:0.0}"))}");
Check(r.Segs.Where(s => s.Keep).All(s => s.Class is not (SegClass.Black or SegClass.Menu)) && r.KeptSeconds >= 18, $"choix YouTube : {r.KeptSeconds:0.0}s gardées, ni noir ni menu");
Check(Math.Abs(RushAnalyzer.Gamma(0.15) - 1.6) < 0.01 || RushAnalyzer.Gamma(0.15) > 1.3, $"image sombre éclaircie (gamma {RushAnalyzer.Gamma(0.15)})");
Check(RushAnalyzer.Gamma(0.5) == 1.0, "image claire inchangée");

// rendu de passages : durée exacte, vertical flou + recadré + 16:9
var parts = new List<string>();
int k = 0;
foreach (var (vert, blur) in new[] { (false, false), (true, true), (true, false) })
{
    var outp = Path.Combine(dir, $"part{k++}.mp4");
    sw.Restart();
    await ff.RunOrThrowAsync(AutoCommands.Part(rush, true, 4.0, 6.0, 1.5, 1.3, true, vert, blur, new List<Overlay>(), ff.VideoCodec, 60, AutoCommands.Frames(4.0, 60), outp), null, 4, CancellationToken.None);
    var pc = new VideoClip { Path = outp }; await ff.ProbeAsync(pc, CancellationToken.None);
    Check(Math.Abs(pc.Duration - 4.0) < 0.03 && pc.Width == (vert ? 1080 : 1920) && pc.HasAudio, $"passage {(vert ? (blur ? "vertical flou" : "vertical recadré") : "16:9")} ×1,5 gamma 1,3 : {pc.Duration:0.000}s {pc.Width}x{pc.Height} ({sw.Elapsed.TotalSeconds:0.0}s)");
    if (vert) parts.Add(outp);
}
var list = Path.Combine(dir, "list.txt");
File.WriteAllText(list, FfmpegCommands.ConcatList(parts));
var joined = Path.Combine(dir, "joined.mp4");
await ff.RunOrThrowAsync(FfmpegCommands.Concat(list, joined), null, 0, CancellationToken.None);
var jc = new VideoClip { Path = joined }; await ff.ProbeAsync(jc, CancellationToken.None);
Check(Math.Abs(jc.Duration - 8.0) < 0.05, $"assemblage sans réencodage : {jc.Duration:0.000}s");

// plan d'un short plus long que le rush gardé : complété, durée exacte
// pas de décalage du son : 24 morceaux d'1 s mis bout à bout (PCM en .mkv), puis son final en AAC
var many = new List<string>();
for (int i = 0; i < 24; i++)
{
    var pf = Path.Combine(dir, $"m{i:00}.mkv");
    await ff.RunOrThrowAsync(AutoCommands.Part(rush, true, 3 + i * 0.5, 1.0, 1, 1, false, false, false, new List<Overlay>(), ff.VideoCodec, 60, 1.0, pf), null, 1, CancellationToken.None);
    many.Add(pf);
}
var ml = Path.Combine(dir, "many.txt"); File.WriteAllText(ml, FfmpegCommands.ConcatList(many));
var mj = Path.Combine(dir, "many.mkv");
await ff.RunOrThrowAsync(FfmpegCommands.Concat(ml, mj), null, 0, CancellationToken.None);
var mfinal = Path.Combine(dir, "many.mp4");
await ff.RunOrThrowAsync(FfmpegCommands.TrimAudio(mj, 24, mfinal), null, 24, CancellationToken.None);
async Task<(double v, double a)> Streams(string file)
{
    var psi = new ProcessStartInfo(ff.FfprobePath) { RedirectStandardOutput = true, UseShellExecute = false };
    foreach (var x in new[] { "-v", "error", "-show_entries", "stream=codec_type,duration", "-of", "csv=p=0", file }) psi.ArgumentList.Add(x);
    var p = Process.Start(psi)!; var o = await p.StandardOutput.ReadToEndAsync(); p.WaitForExit();
    double v = 0, a = 0;
    foreach (var line in o.Split('\n', StringSplitOptions.RemoveEmptyEntries))
    {
        var parts = line.Split(',');
        if (parts.Length < 2 || !double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) continue;
        if (parts[0] == "video") v = d; else a = d;
    }
    return (v, a);
}
var (vd, ad) = await Streams(mfinal);
Check(Math.Abs(vd - 24) < 0.03 && Math.Abs(ad - vd) < 0.06, $"24 morceaux assemblés sans décalage : image {vd:0.000}s, son {ad:0.000}s");

// incrustation visible pendant l'arrêt sur image (sortie plus longue que la source)
var png = Path.Combine(dir, "ov.png");
await ff.RunOrThrowAsync(new List<string> { "-hide_banner", "-v", "error", "-y", "-f", "lavfi", "-i", "color=c=0xff00ff:s=400x300:d=1", "-frames:v", "1", png }, null, 0, CancellationToken.None);
var held = Path.Combine(dir, "held.mp4");
await ff.RunOrThrowAsync(AutoCommands.Part(rush, true, 30, 3, 1, 1, false, false, false,
    new List<Overlay> { new() { Path = png, Start = 6, End = 9, X = 100, Y = 100, Fade = false } }, ff.VideoCodec, 60, 8, held), null, 8, CancellationToken.None);
var hc = new VideoClip { Path = held }; await ff.ProbeAsync(hc, CancellationToken.None);
var px = Path.Combine(dir, "px.rgb");
await ff.RunOrThrowAsync(new List<string> { "-hide_banner", "-v", "error", "-y", "-ss", "7", "-i", held, "-frames:v", "1", "-vf", "crop=10:10:250:200", "-f", "rawvideo", "-pix_fmt", "rgb24", px }, null, 0, CancellationToken.None);
var pb = File.ReadAllBytes(px);
Check(Math.Abs(hc.Duration - 8) < 0.05 && pb.Length >= 3 && pb[0] > 200 && pb[1] < 60 && pb[2] > 200, $"arrêt sur image de 5 s avec incrustation visible : {hc.Duration:0.000}s, pixel {pb[0]},{pb[1]},{pb[2]}");

var pl = VoicePlacement.Place(new List<(string, double, double)> { ("a", 0.3, 3), ("b", 10, 4), ("c", 58.5, 3.5) }, 61);
Check(pl.Count == 3 && pl[2].Item2 + 3.5 <= 61 - 0.39, $"dernière phrase finit avant la fin : {pl[2].Item2:0.00}+3,5 ≤ 60,6");
// IA : choix du modèle Gemini, phrases coupées proprement, variété sans IA
Check(GeminiAi.PickBest(new[] { "gemini-2.5-flash", "gemini-3.1-flash-lite", "gemini-3.5-flash", "gemini-3.6-flash-preview", "gemini-2.5-pro", "gemini-3.5-flash-tts" }) == "gemini-3.5-flash",
      "Gemini : meilleur modèle Flash stable choisi");
Check(Narrator.Trim("Et la voilà, garée sous le porche derrière la maison rose, juste à côté du palmier géant.", 9).Split(' ').Length <= 10, "phrase trop longue raccourcie : " + Narrator.Trim("Et la voilà, garée sous le porche derrière la maison rose, juste à côté du palmier géant.", 9));
var veh = new Vehicle { Name = "Martha's Vamos", Make = "Declasse", Set = "X", Type = "Muscle" };
var hooks = Enumerable.Range(0, 4).Select(i => Narrator.Fallback(new VideoClip(), veh, "youtube", new[] { Lang.Fr }, i, 259).Line(Lang.Fr, "chapter")).ToList();
Console.WriteLine("  " + string.Join(" | ", hooks));
Check(hooks.Distinct().Count() >= 3, "sans IA : annonces différentes d'un véhicule à l'autre");
var json = "{\"results\":[{\"id\":\"1\",\"title\":\"Neon Drive\",\"creator\":\"Artist\",\"url\":\"https://x/a.mp3\",\"license\":\"by\",\"license_version\":\"4.0\",\"duration\":185000,\"filetype\":\"mp3\",\"foreign_landing_url\":\"https://x\"}," +
           "{\"id\":\"2\",\"title\":\"NC track\",\"creator\":\"B\",\"url\":\"https://x/b.mp3\",\"license\":\"by-nc\"}]}";
var tr = MusicLibrary.Parse(json);
Check(tr.Count == 1 && tr[0].Seconds == 185 && tr[0].Credit.Contains("CC BY 4.0"), "musique libre : licences non commerciales écartées, crédit prêt : " + (tr.Count > 0 ? tr[0].Credit : ""));
Console.WriteLine(fails == 0 ? "TOUS LES TESTS OK" : $"{fails} ÉCHEC(S)");
return fails;
