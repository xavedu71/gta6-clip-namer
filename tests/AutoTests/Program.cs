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

// ============================================================ v4 : IA résiliente (503 / 429), modèle de secours
{
    var delays = new List<double>();
    var status = new List<string>();
    AiFactory.Delay = (t, _) => { delays.Add(t.TotalSeconds); return Task.CompletedTask; };
    Action<string> onStatus = m => status.Add(m);
    AiFactory.Status += onStatus;
    var codes = new Queue<int>(new[] { 503, 503, 200 });
    AiFactory.Http = new HttpClient(new FakeHandler(req => (codes.Count > 0 ? codes.Dequeue() : 200, "{\"ok\":1}")));
    var body = await AiFactory.SendAsync(() => new HttpRequestMessage(HttpMethod.Get, "https://x/"), "Gemini", CancellationToken.None);
    Check(body.Contains("ok") && delays.SequenceEqual(new[] { 1.5, 3.0 }) && status.Count == 2,
          $"503 : 2 nouveaux essais après 1,5 s puis 3 s, statut non bloquant ({string.Join(" ; ", status)})");
    delays.Clear();
    AiFactory.Http = new HttpClient(new FakeHandler(_ => (503, "{\"error\":{\"message\":\"The model is overloaded\"}}")));
    Exception? caught = null;
    try { await AiFactory.SendAsync(() => new HttpRequestMessage(HttpMethod.Get, "https://x/"), "Gemini", CancellationToken.None); } catch (Exception ex) { caught = ex; }
    Check(caught is AiOverloadedException && delays.SequenceEqual(new[] { 1.5, 3.0, 6.0 }), "503 persistant : 3 essais (1,5 / 3 / 6 s) puis « saturé »");
    delays.Clear();
    AiFactory.Http = new HttpClient(new FakeHandler(_ => (429, "{\"error\":{\"message\":\"Resource has been exhausted (e.g. check quota).\"}}")));
    caught = null;
    try { await AiFactory.SendAsync(() => new HttpRequestMessage(HttpMethod.Get, "https://x/"), "Gemini", CancellationToken.None); } catch (Exception ex) { caught = ex; }
    Check(caught is AiModelUnavailableException && caught is not AiOverloadedException && delays.Count == 0, "429 quota épuisé : pas d'attente inutile, modèle suivant");
    // Gemini : principal saturé → modèle de secours
    var vs = new VideoSettings { GeminiModel = "" };
    AiFactory.Http = new HttpClient(new FakeHandler(req =>
    {
        var u = req.RequestUri!.ToString();
        if (u.Contains("/models?")) return (200, "{\"models\":[{\"name\":\"models/gemini-3.5-flash\",\"supportedGenerationMethods\":[\"generateContent\"]},{\"name\":\"models/gemini-2.5-flash\",\"supportedGenerationMethods\":[\"generateContent\"]}]}");
        if (u.Contains("gemini-3.5-flash:")) return (503, "{\"error\":{\"message\":\"overloaded\"}}");
        return (200, "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"réponse du secours\"}]}}]}");
    }));
    var g = new GeminiAi("k", vs);
    var ans = await g.AskAsync("s", "p", Array.Empty<byte[]>(), false, CancellationToken.None);
    Check(ans == "réponse du secours" && vs.GeminiModel == "gemini-2.5-flash", $"Gemini saturé : bascule automatique sur le modèle de secours ({vs.GeminiModel})");
    AiFactory.Status -= onStatus;
    AiFactory.Delay = Task.Delay;
}

Check(KeyStore.FormatWarning(AiProvider.Gemini, "AIzaSyA1234567890abcdefghijklmnopqrstuv") == null, "clé Gemini au bon format acceptée");
Check(KeyStore.FormatWarning(AiProvider.Gemini, "AQ.Ab8RN6KxYz0123456789abcdefghijklmnop") == null, "nouvelle clé Google « AQ. » acceptée sans avertissement");
{
    // clé « AQ. » refusée dans l'en-tête mais acceptée dans l'adresse
    var seen = new List<string>();
    AiFactory.Http = new HttpClient(new FakeHandler(req =>
    {
        var u = req.RequestUri!.ToString(); bool inUrl = u.Contains("key=AQ.");
        seen.Add(inUrl ? "url" : "header");
        if (!inUrl) return (401, "{\"error\":{\"message\":\"Request had invalid authentication credentials. ACCESS_TOKEN_TYPE_UNSUPPORTED\"}}");
        if (u.Contains("/models?")) return (200, "{\"models\":[{\"name\":\"models/gemini-2.5-flash\",\"supportedGenerationMethods\":[\"generateContent\"]}]}");
        return (200, "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"OK\"}]}}]}");
    }));
    var aqAns = await new GeminiAi("AQ.Ab8RN6Kx", new VideoSettings()) { MaxRetries = 0 }.AskAsync("s", "p", Array.Empty<byte[]>(), false, CancellationToken.None);
    Check(aqAns == "OK" && seen[0] == "header" && seen.Skip(1).All(x => x == "url"), "clé « AQ. » refusée dans l'en-tête : bascule automatique sur ?key= (" + string.Join(",", seen) + ")");
}
{
    // IA intégrée : relais trouvé, en-têtes de l'appli envoyés, réponse lue ; saturé → nouvel essai
    RelayConfig.Override = "https://relay.test";
    AiFactory.Delay = (_, _) => Task.CompletedTask;
    var hits = new List<string>(); int n503 = 1;
    AiFactory.Http = new HttpClient(new FakeHandler(req =>
    {
        hits.Add(req.RequestUri!.AbsolutePath + "|" + (req.Headers.TryGetValues("X-App-Client", out var v) ? v.First() : "-"));
        if (n503-- > 0) return (503, "{\"error\":\"Toutes les IA gratuites sont saturées\"}");
        return (200, "{\"text\":\"OK\",\"provider\":\"gemini\",\"model\":\"gemini-2.5-flash\"}");
    }));
    var cloud = new CloudAi();
    var cAns = await cloud.AskAsync("s", "p", new[] { new byte[] { 1, 2, 3 } }, true, CancellationToken.None);
    Check(cAns == "OK" && hits.Count == 2 && hits.All(h => h == "/v1/ask|LeonidaStudio") && cloud.LastModel.Contains("gemini"), $"IA intégrée : relais saturé puis réponse ({string.Join(", ", hits)}, {cloud.LastModel})");
    Check(AiFactory.Create(new VideoSettings { AiProvider = AiProvider.Cloud }) is CloudAi, "IA intégrée choisie dans les réglages : aucune clé demandée");
    RelayConfig.Override = "";
    // clé perso OpenRouter : modèles gratuits qui voient découverts, saturé → modèle suivant
    var orSeen = new List<string>();
    AiFactory.Http = new HttpClient(new FakeHandler(req =>
    {
        var u = req.RequestUri!.ToString();
        if (u.EndsWith("/api/v1/models")) return (200, "{\"data\":[{\"id\":\"a/vision-big:free\",\"context_length\":200000,\"architecture\":{\"input_modalities\":[\"text\",\"image\"]}},{\"id\":\"b/text:free\",\"context_length\":900000,\"architecture\":{\"input_modalities\":[\"text\"]}},{\"id\":\"c/vision-small:free\",\"context_length\":32000,\"architecture\":{\"input_modalities\":[\"text\",\"image\"]}}]}");
        var body = req.Content!.ReadAsStringAsync().Result;
        var model = System.Text.Json.Nodes.JsonNode.Parse(body)!["model"]!.ToString(); orSeen.Add(model);
        return model == "a/vision-big:free" ? (429, "{\"error\":{\"message\":\"Rate limit exceeded: free-models-per-min\"}}") : (200, "{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}");
    }));
    var ors = new VideoSettings();
    var orAi = new OpenRouterAi("sk-or-v1-test", ors) { MaxRetries = 0 };
    var orAns = await orAi.AskAsync("s", "p", new[] { new byte[] { 1 } }, false, CancellationToken.None);
    Check(orAns == "OK" && string.Join(",", orSeen) == "a/vision-big:free,c/vision-small:free" && ors.OpenRouterModel == "c/vision-small:free", "OpenRouter (clé perso) : modèle gratuit saturé → suivant, modèle texte seul ignoré (" + string.Join(",", orSeen) + ")");
    Check(KeyStore.FormatWarning(AiProvider.OpenRouter, "sk-or-v1-abc") == null && KeyStore.FormatWarning(AiProvider.OpenRouter, "AIzaXX") != null, "format des clés OpenRouter vérifié");
    AiFactory.Delay = Task.Delay;
}
Check(KeyStore.FormatWarning(AiProvider.Gemini, "GOCSPX-abc")?.Contains("OAuth") == true, "identifiant OAuth collé à la place d'une clé : expliqué");
Check(KeyStore.FormatWarning(AiProvider.Gemini, "AIza Sy12")?.Contains("espaces") == true, "clé coupée par un espace : signalé");
{
    var steps = new List<string>();
    AiFactory.Trace = steps.Add;
    AiFactory.Http = new HttpClient(new FakeHandler(_ => (400, "{\"error\":{\"message\":\"API key not valid. Please pass a valid API key.\"}}")));
    Exception? bad = null;
    try { await new GeminiAi("AIzaBAD", new VideoSettings()) { MaxRetries = 0 }.AskAsync("s", "p", Array.Empty<byte[]>(), false, CancellationToken.None); } catch (Exception ex) { bad = ex; }
    AiFactory.Trace = null;
    Check(bad is AiException && bad.Message.Contains("clé API refusée") && steps.Any(x => x.Contains("400")), "clé refusée par Google : message clair et étapes visibles (" + steps.Count + " étapes)");
}

// ============================================================ Mini-Maker : traitement du masque de détourage
{
    // masque synthétique : un gros disque + un petit point isolé + bord flou
    int w = 200, h = 120; var mk = new float[w * h];
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
    {
        double d = Math.Sqrt((x - 80) * (x - 80) + (y - 60) * (y - 60));
        mk[y * w + x] = (float)Math.Clamp((45 - d) / 4 + 0.5, 0, 1);
        if (Math.Abs(x - 180) < 3 && Math.Abs(y - 15) < 3) mk[y * w + x] = 1;
    }
    var al = MaskOps.ToAlpha(mk);
    int removed = MaskOps.RemoveIslands(al, w, h);
    var bb = MaskOps.Bounds(al, w, h);
    Check(removed == 1 && al[15 * w + 180] == 0 && al[60 * w + 80] == 255 && bb is { } b0 && b0.x > 25 && b0.x + b0.w < 140,
          $"détourage : petit morceau isolé supprimé, sujet gardé, cadre {bb}");
    // liseré : pixels de bord teintés de vert (ancien fond) → couleur du sujet (rouge)
    var mpx = new byte[w * h * 4];
    for (int i = 0; i < w * h; i++) { bool fg = al[i] >= 235; mpx[i * 4] = 0; mpx[i * 4 + 1] = (byte)(fg ? 0 : 200); mpx[i * 4 + 2] = (byte)(fg ? 220 : 60); mpx[i * 4 + 3] = 255; }
    int edge = Enumerable.Range(0, w * h).First(i => al[i] > 40 && al[i] < 180);
    MaskOps.Decontaminate(mpx, al, w, h, 4);
    Check(mpx[edge * 4 + 2] > 150 && mpx[edge * 4 + 1] < 80, $"bord nettoyé : plus de liseré de l'ancien fond (R={mpx[edge * 4 + 2]} V={mpx[edge * 4 + 1]})");
    var up = MaskOps.Resize(new float[] { 0, 1, 0, 1 }, 2, 2, 4, 4);
    Check(Math.Abs(up[0]) < 1e-6 && Math.Abs(up[3] - 1) < 1e-6 && up[1] > 0 && up[1] < 1, "agrandissement bilinéaire du masque");
    // vrai masque ISNet (préparé par le script de test) si présent
    if (File.Exists("/tmp/bg/mask1024.f32") && File.Exists("/tmp/bg/car2.bgra"))
    {
        var raw = File.ReadAllBytes("/tmp/bg/mask1024.f32"); var mm = new float[raw.Length / 4]; Buffer.BlockCopy(raw, 0, mm, 0, raw.Length);
        int W = 756, H = 340;
        MaskOps.Normalize(mm);
        var full = MaskOps.Resize(mm, 1024, 1024, W, H);
        var a2 = MaskOps.ToAlpha(full);
        int isl = MaskOps.RemoveIslands(a2, W, H);
        var img = File.ReadAllBytes("/tmp/bg/car2.bgra");
        MaskOps.Decontaminate(img, a2, W, H, 6);
        for (int i = 0; i < W * H; i++) img[i * 4 + 3] = a2[i];
        File.WriteAllBytes("/tmp/bg/car2-cut.bgra", img);
        Check(MaskOps.Bounds(a2, W, H) is { } bc && bc.w > 400, $"vraie voiture détourée (ISNet) : {isl} morceau(x) parasite(s) supprimé(s), cadre {MaskOps.Bounds(a2, W, H)}");
    }
}

// ============================================================ détourage : fusion des 2 modèles + filtre guidé (comparé au prototype Python)
{
    var sq = new float[64 * 64]; for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) sq[y * 64 + x] = x >= 16 && x < 48 && y >= 16 && y < 48 ? (x >= 28 && x < 34 && y >= 28 && y < 34 ? 0.4f : x >= 20 && x < 26 && y >= 20 && y < 26 ? 0 : 1) : 0;
    var so = MaskOps.Solidify(sq, null, 64, 64, "object", out _);
    Check(so[31 * 64 + 31] == 1 && so[22 * 64 + 22] == 0 && so[5 * 64 + 5] == 0, "silhouette pleine : zone « à moitié vue » bouchée, vrai trou et fond gardés vides");
    var gI = new float[64 * 64]; for (int q9 = 0; q9 < gI.Length; q9++) gI[q9] = q9 % 64 < 32 ? 0.1f : 0.9f;
    var soft = new float[64 * 64]; for (int q9 = 0; q9 < soft.Length; q9++) soft[q9] = Math.Clamp((q9 % 64 - 26) / 12f, 0, 1);
    var gq = MaskOps.GuidedFilter(gI, soft, 64, 64, 3, 1e-3f);
    Check(gq[10 * 64 + 29] < 0.25f && gq[10 * 64 + 35] > 0.75f, $"filtre guidé : le bord flou se cale sur le vrai contour ({gq[10 * 64 + 29]:0.00} / {gq[10 * 64 + 35]:0.00})");
    if (File.Exists("/tmp/bg/lucia-mi.f32"))
    {
        int W = 1663, H = 834;
        float[] F(string f) { var by = File.ReadAllBytes(f); var o = new float[by.Length / 4]; Buffer.BlockCopy(by, 0, o, 0, by.Length); return o; }
        var mi = F("/tmp/bg/lucia-mi.f32"); var mh = F("/tmp/bg/lucia-mh.f32"); var bgra = File.ReadAllBytes("/tmp/bg/lucia.bgra"); var refA = File.ReadAllBytes("/tmp/bg/lucia-ref.a8");
        var swL = System.Diagnostics.Stopwatch.StartNew();
        var core = MaskOps.Solidify(mi, mh, W, H, "auto", out bool person);
        var al = MaskOps.ToAlpha(MaskOps.GuidedFilter(MaskOps.Gray(bgra), core, W, H, Math.Max(2, Math.Min(W, H) / 300), 2e-3f), 0.25f, 0.75f);
        long inter = 0, uni = 0; for (int q9 = 0; q9 < al.Length; q9++) { bool p1 = al[q9] > 128, p2 = refA[q9] > 128; if (p1 && p2) inter++; if (p1 || p2) uni++; }
        double iou = (double)inter / Math.Max(1, uni);
        long semi = al.LongCount(v => v > 12 && v < 243);
        Check(person && iou > 0.98, $"vraie photo (Lucia) : personnage vu = {person}, accord avec le prototype {iou:P2}, {semi * 100.0 / al.Length:0.0} % de pixels semi-transparents, {swL.ElapsedMilliseconds} ms");
        for (int q9 = 0; q9 < al.Length; q9++) bgra[q9 * 4 + 3] = al[q9];
        File.WriteAllBytes("/tmp/bg/lucia-cs.bgra", bgra);
    }
}

// ============================================================ base Leonida (9 catégories)
{
    var repoDir = new DirectoryInfo(AppContext.BaseDirectory);
    while (repoDir != null && !File.Exists(Path.Combine(repoDir.FullName, "data", "leonida_catalog.json"))) repoDir = repoDir.Parent;
    var catJson = File.ReadAllText(Path.Combine(repoDir!.FullName, "data", "leonida_catalog.json"));
    var tmpUser = Path.Combine(Path.GetTempPath(), "leo-perso-" + Guid.NewGuid().ToString("N")[..6] + ".json");
    var lc = LeonidaCatalog.Load(catJson, tmpUser, Path.Combine(Path.GetTempPath(), "absent.json"));
    var st = lc.Stats();
    Check(LeonidaCatalog.Categories.All(c => st[c] > 0) && st["vehicules"] >= 281, "base Leonida : 9 catégories remplies (" + string.Join(", ", st.Select(kv => $"{kv.Key} {kv.Value}")) + ")");
    Check(lc.Items.All(e => e.Source.Length > 0 && e.TagFichier.Length > 0 && e.Id.Length > 0) && lc.Items.Select(e => e.Id).Distinct().Count() == lc.Items.Count, "chaque fiche a un identifiant unique, une source et un tag de fichier");
    Check(lc.Search("skunk").Any(e => e.Categorie == "easter_eggs") && lc.Search("panthere", "animaux").Any(e => e.NomEn == "Leonida Panther"), "recherche instantanée (accents ignorés, filtre par catégorie)");
    Check(lc.Find("Leonida Panthr", "animaux")?.NomEn == "Leonida Panther", "nom approché retrouvé");
    var added = lc.Add(new CatalogEntry { Categorie = "easter_eggs", NomFr = "Requin à deux têtes", NomEn = "Two-Headed Shark", Region = "Leonida Keys" });
    var reload = LeonidaCatalog.Load(catJson, tmpUser, Path.Combine(Path.GetTempPath(), "absent.json"));
    Check(added.User && added.TagFichier == "EASTER EGG" && reload.Find("Two-Headed Shark") != null, "ajout perso gardé à part et rechargé");
    var csv = Path.Combine(Path.GetTempPath(), "leo-" + Guid.NewGuid().ToString("N")[..6] + ".csv");
    lc.ExportCsv(csv, "personnages");
    var fresh = LeonidaCatalog.Load("{\"version\":\"x\",\"items\":[]}", Path.Combine(Path.GetTempPath(), "leo-p2-" + Guid.NewGuid().ToString("N")[..6] + ".json"), Path.Combine(Path.GetTempPath(), "absent.json"));
    int imported = fresh.ImportCsv(csv);
    Check(imported == st["personnages"] && fresh.Find("Dre'Quan Priest")?.Categorie == "personnages", $"export CSV puis import : {imported} fiches (apostrophes, accents, points-virgules conservés)");
    Check(lc.MentionIn("RECORD: LEONIDA PANTHER studied")?.NomEn == "Leonida Panther" && lc.MentionIn("rien de spécial ici") == null, "nom d'animal lu à l'écran reconnu sans IA");
    Check(lc.RareMention("Jason croise le Skunk Ape (Bigfoot) dans le marais") != null && lc.RareMention("trajet en voiture sur l'autoroute") == null, "bonus d'intérêt : élément rare cité dans la description");
    Check(LeonidaCatalog.ToVehicle(lc.Find("Skunk Ape (Bigfoot)")!) is { Category: "easter_eggs", Region: "Grassrivers", Type: "EASTER EGG" }, "fiche vue comme véhicule pour le renommage ([EASTER EGG][GRASSRIVERS] …)");
    Check(lc.PromptHints().Contains("Skunk Ape") && lc.PromptHints().Contains("Lucia Caminos"), "repères envoyés à l'IA (easter eggs, personnages, lieux)");
    // reconnaissance à l'image (IA simulée) : élément connu, puis nouvel élément appris
    var cands = lc.VisualCandidates(); int idxApe = cands.FindIndex(e => e.NomEn.StartsWith("Skunk Ape")) + 1;
    var m1 = await CatalogVision.IdentifyAsync(new FakeAi($"{{\"index\":{idxApe},\"confidence\":0.9,\"why\":\"silhouette poilue dans le marais\"}}"), new byte[] { 1 }, lc, CancellationToken.None);
    var m2 = await CatalogVision.IdentifyAsync(new FakeAi("{\"index\":0,\"new_name\":\"Golden Manatee Statue\",\"category\":\"monuments_lieux\",\"region\":\"Vice City\",\"confidence\":0.86,\"why\":\"statue dorée\"}"), new byte[] { 1 }, lc, CancellationToken.None);
    var m3 = await CatalogVision.IdentifyAsync(new FakeAi("{\"index\":0,\"new_name\":\"Something\",\"category\":\"animaux\",\"confidence\":0.4}"), new byte[] { 1 }, lc, CancellationToken.None);
    Check(m1.Entry?.NomEn == "Skunk Ape (Bigfoot)" && !m1.Learned && m2.Learned && m2.Entry?.Rarete == "à vérifier" && m2.Confidence < 0.8 && m3.Entry == null && lc.Find("Something") == null,
          "IA : élément connu reconnu, nouvel élément appris « à vérifier », doute = rien d'appris");
    foreach (var tf in new[] { tmpUser, csv }) try { File.Delete(tf); } catch { }
}

// ============================================================ détourage : bord net au pixel près
{
    var al = new byte[] { 0, 10, 128, 240, 255 };
    MaskOps.RefineEdges(al);
    Check(al[0] == 0 && al[1] == 0 && al[2] < 128 && al[3] == 255 && al[4] == 255, "détourage : frange resserrée, cœur intact " + string.Join(",", al));
    int DW = 6, DH = 3; var dpx = new byte[DW * DH * 4]; var am = new byte[DW * DH];
    for (int y = 0; y < DH; y++) for (int x = 0; x < DW; x++) { int i = y * DW + x; am[i] = (byte)(x < 3 ? 255 : 0); dpx[i * 4 + 2] = (byte)(x < 2 ? 200 : 0); dpx[i * 4 + 1] = (byte)(x == 2 ? 200 : 0); }
    MaskOps.Decontaminate(dpx, am, DW, DH, 1);
    Check(dpx[(1 * DW + 2) * 4 + 2] > 50, "détourage : anneau du contour reteinté avec la couleur du sujet");
}

// ============================================================ banque d'assets + lien extension
{
    var bl = AssetBank.Parse("[{\"id\":\"vehicules_progen_emerus\",\"category\":\"vehicules\",\"name\":\"Emerus\",\"brand\":\"Progen\",\"is_standout\":true,\"image_url\":\"https://x.supabase.co/storage/v1/object/public/assets-bank/a.png\"},{\"id\":\"b\",\"category\":\"pirate\",\"name\":\"x\",\"image_url\":\"https://x/b.png\"},{\"id\":\"../../c\",\"category\":\"items\",\"name\":\"y\",\"image_url\":\"file:///c:/evil.png\"}]");
    Check(bl.Count == 1 && bl[0].Brand == "Progen" && bl[0].Standout, "banque : colonnes Supabase lues, catégorie inconnue et lien non https écartés");
    Check(!AssetBank.LocalFile(new AssetBank.Asset("../../x", "items", "x", "", false, "https://h/x.png")).Contains(".."), "banque : copie locale sans « .. »");
    ExtensionLink.Start();
    using var extHttp = new HttpClient();
    var ping = await extHttp.GetStringAsync($"http://127.0.0.1:{ExtensionLink.Port}/ping");
    Check(ping.Contains("Leonida Studio"), "extension : l'appli répond sur 127.0.0.1 " + ping);
    using var bad = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{ExtensionLink.Port}/ping"); bad.Headers.Add("Origin", "https://site-malveillant.com");
    Check((int)(await extHttp.SendAsync(bad)).StatusCode == 403, "extension : une page web ne peut pas parler à l'appli");
    RelayConfig.Override = "";
}

// ============================================================ chaîne IA gratuite : OpenRouter :free → Gemini (faux serveur)
foreach (var (ok, what) in await AiSelfCheck.RunAsync()) Check(ok, what);
Check(new VideoSettings().AiProvider == AiProvider.Cloud, "IA intégrée choisie par défaut (zéro clé)");

// ============================================================ CTR-Optimizer : règle anti-redondance
Check(CtrRules.ThumbText("Skunk Ape introuvable caché", "Le Skunk Ape existe dans GTA 6", 4) == "INTROUVABLE CACHÉ", "texte de miniature : les mots du titre sont retirés (« " + CtrRules.ThumbText("Skunk Ape introuvable caché", "Le Skunk Ape existe dans GTA 6", 4) + " »)");
Check(CtrRules.ThumbText("un deux trois quatre cinq", "titre", 3).Split(' ').Length == 3 && CtrRules.ThumbText("le la les", "x", 4) == "", "texte limité à N mots (3 en 9:16) ; que des petits mots = pas de texte");

// ============================================================ fil conducteur : réponse de l'IA → texte
Check(AutoAi.StoryText("easter egg / secret", "fragment de météorite sur le toit du phare") == "[easter egg / secret] fragment de météorite sur le toit du phare", "fil conducteur : type + phrase");
{
    var rr = new Rush { Duration = 600, Segs = new() { new RushSeg { Start = 0, End = 5, Class = SegClass.Black }, new RushSeg { Start = 5, End = 300, Class = SegClass.Calm }, new RushSeg { Start = 300, End = 320, Class = SegClass.Action, Key = true }, new RushSeg { Start = 320, End = 600, Class = SegClass.Travel } } };
    var ts = AutoAi.StoryTimes(rr, 3);
    Check(ts.Count == 3 && ts.Contains(310) && ts.All(t => t >= 5), "fil conducteur : images prises dans les bons passages, moment clé compris (" + string.Join(", ", ts) + ")");
}

// ============================================================ horodatage OBS / PS5
{
    var utc = TimeZoneInfo.Utc;
    var paris = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");
    var ps5 = Path.Combine(dir, "Grand Theft Auto VI_20261202153012.mp4"); File.WriteAllText(ps5, "x");
    Check(MediaTime.GetMediaTimestampUtc(ps5, paris) == new DateTime(2026, 12, 2, 14, 30, 12, DateTimeKind.Utc), "PS5 : horodatage du nom (_AAAAMMJJHHMMSS), heure de Paris → UTC");
    var obs = Path.Combine(dir, "2026-12-02 21-14-33.mkv"); File.WriteAllText(obs, "x");
    Check(MediaTime.GetMediaTimestampUtc(obs, utc) == new DateTime(2026, 12, 2, 21, 14, 33, DateTimeKind.Utc), "OBS : date du nom par défaut d'OBS");
    var plain = Path.Combine(dir, "capture sans date.png"); File.WriteAllText(plain, "x");
    var when = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc); File.SetLastWriteTimeUtc(plain, when);
    Check(MediaTime.GetMediaTimestampUtc(plain, utc) == when, "OBS : date de dernière écriture sinon");
    var jpg = Path.Combine(dir, "IMG.jpg"); File.WriteAllBytes(jpg, ExifJpeg("2026:12:01 18:45:10")); File.SetLastWriteTimeUtc(jpg, when);
    Check(MediaTime.GetMediaTimestampUtc(jpg, utc) == new DateTime(2026, 12, 1, 18, 45, 10, DateTimeKind.Utc), "EXIF DateTimeOriginal lu (avant la date du fichier)");
}

// ============================================================ captures « miniature » : nom, doublons, association
{
    var td = Path.Combine(dir, "thumbs"); if (Directory.Exists(td)) Directory.Delete(td, true); Directory.CreateDirectory(td);
    var baseName = "[Set DEMOLITION DERBY][SEDAN] Willard Thirsty Grouse";
    var n1 = ThumbnailNaming.Name(baseName, "[MINIATURE]", 1, 1, ".PNG");
    Check(n1 == baseName + " [MINIATURE].png", "capture seule : « … [MINIATURE].png »");
    File.WriteAllText(Path.Combine(td, n1), "x");
    int next = ThumbnailNaming.NextIndex(td, baseName, "[MINIATURE]");
    var n2 = ThumbnailNaming.Name(baseName, "[MINIATURE]", next, next, ".jpg");
    Check(next == 2 && n2.EndsWith("[MINIATURE]_02.jpg"), "2e capture du même véhicule : _02 (" + n2 + ")");
    File.WriteAllText(Path.Combine(td, n2), "x");
    Check(ThumbnailNaming.NextIndex(td, baseName, "[MINIATURE]", new[] { baseName + " [MINIATURE]_03.jpg" }) == 4, "index suivant tient compte des noms déjà prévus (_04)");
    Check(ThumbnailNaming.Name(baseName, "- Miniature", 1, 1, ".jpg") == baseName + " - Miniature.jpg", "suffixe « - Miniature » configurable");
    var t0 = new DateTime(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);
    var clipsT = new List<(string, DateTime)> { ("clip A", t0.AddMinutes(-5)), ("clip B", t0.AddSeconds(-70)), ("clip C", t0.AddSeconds(150)) };
    Check(ThumbnailNaming.NearestClip(t0, clipsT) == "clip B", "capture à 70 s d'un clip : même véhicule que ce clip");
    Check(ThumbnailNaming.NearestClip(t0.AddMinutes(30), clipsT) == null, "capture à plus de 2 min de tout clip : pas d'association");
}

// ============================================================ fichier prêt (OBS encore en train d'écrire)
{
    var sizes = new Queue<long>(new long[] { 0, 1000, 5000, 9000, 9000, 9000, 9000, 9000 });
    int opens = 0, waits = 0;
    FileReady.Length = _ => sizes.Count > 1 ? sizes.Dequeue() : sizes.Peek();
    FileReady.CanOpenExclusive = _ => ++opens >= 2;   // verrouillé une fois encore après la stabilisation
    FileReady.Delay = (_, _) => { waits++; return Task.CompletedTask; };
    var ok = await FileReady.WaitUntilFileReadyAsync("rec.mkv");
    Check(ok && opens == 2 && waits == 6, $"fichier prêt seulement après 3 tailles identiques puis ouverture exclusive (attentes {waits}, ouvertures {opens})");
    FileReady.Length = _ => throw new FileNotFoundException();
    Check(!await FileReady.WaitUntilFileReadyAsync("gone.mkv"), "fichier disparu : abandon");
    FileReady.Length = p => new FileInfo(p).Length;
    FileReady.CanOpenExclusive = p => { try { using var fs = File.Open(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return true; } catch (IOException) { return false; } };
    FileReady.Delay = Task.Delay;
    // vrai dossier surveillé
    var wd = Path.Combine(dir, "obs"); if (Directory.Exists(wd)) Directory.Delete(wd, true); Directory.CreateDirectory(wd);
    using var w = new ObsWatcher();
    var got = new List<string>(); var tcs = new TaskCompletionSource();
    w.FileReady += p => { lock (got) got.Add(Path.GetFileName(p)); tcs.TrySetResult(); };
    w.Start(new[] { wd, null, "/n/existe/pas" });
    var already = Path.Combine(wd, "[Set X][SEDAN] Deja renomme.mp4");
    w.Renamed.Add(Path.Combine(wd, "renamed-by-app.mp4"));
    File.WriteAllText(Path.Combine(wd, "renamed-by-app.mp4"), "x");
    File.WriteAllText(already, "x");
    File.WriteAllText(Path.Combine(wd, "notes.txt"), "x");
    await File.WriteAllBytesAsync(Path.Combine(wd, "2026-12-02 21-14-33.mp4"), new byte[4096]);
    await Task.WhenAny(tcs.Task, Task.Delay(15000));
    await Task.Delay(1500);
    Check(got.SequenceEqual(new[] { "2026-12-02 21-14-33.mp4" }), "surveillance OBS : nouveau clip signalé une fois prêt ; fichiers renommés par l'appli, déjà nommés ou non vidéo ignorés (" + string.Join(", ", got) + ")");
    var cache = new RenamedCache(TimeSpan.FromMinutes(10)); var now = DateTime.UtcNow; cache.Now = () => now;
    cache.Add("/x/a.mp4"); now = now.AddMinutes(11);
    Check(!cache.Contains("/x/a.mp4"), "cache anti-boucle : oublié après 10 min");
}

// ============================================================ clé USB PS5
{
    var usb = Path.Combine(dir, "usb"); if (Directory.Exists(usb)) Directory.Delete(usb, true);
    var vc = Path.Combine(usb, "PS5", "CREATE", "Video Clips", "Grand Theft Auto VI"); Directory.CreateDirectory(vc);
    var sc = Path.Combine(usb, "PS5", "CREATE", "Screenshots", "Grand Theft Auto VI"); Directory.CreateDirectory(sc);
    File.WriteAllText(Path.Combine(vc, "GTA_20261202153012.mp4"), "x"); File.WriteAllText(Path.Combine(vc, "GTA_20261202153512.webm"), "x");
    File.WriteAllText(Path.Combine(sc, "GTA_20261202153100.jpg"), "x"); File.WriteAllText(Path.Combine(sc, "desktop.ini"), "x");
    Check(Ps5Usb.CreateFolderIn(usb)?.EndsWith("CREATE") == true, "dossier PS5\\CREATE trouvé à la racine de la clé");
    var media = Ps5Usb.MediaFrom(usb);
    Check(media.Count == 3, "import PS5 récursif : Video Clips + Screenshots (" + media.Count + " fichiers)");
    var log = new ImportLog(Path.Combine(dir, "imports.txt"));
    log.Mark(media.Take(2));
    Check(new ImportLog(Path.Combine(dir, "imports.txt")).NewOnly(media).Count == 1, "seuls les nouveaux fichiers de la clé sont proposés");
    File.Delete(Path.Combine(dir, "imports.txt"));
}

// ============================================================ reconnaissance visuelle : réponse de l'IA → base
{
    var vlist = new List<Vehicle> { new() { Make = "Willard", Name = "Thirsty Grouse", Set = "Demolition Derby", Type = "Sedan" }, new() { Make = "Declasse", Name = "Martha's Vamos", Set = "X", Type = "Muscle" } };
    var m1 = VisualMatcher.Resolve(System.Text.Json.Nodes.JsonNode.Parse("{\"index\":1,\"name\":\"Declasse Marthas Vamos\",\"confidence\":0.8,\"why\":\"calandre chromée\",\"others\":[1]}")!, vlist);
    Check(m1.Vehicle == vlist[1] && m1.Confidence == 0.8 && m1.Alternatives.Count == 1, "reconnaissance visuelle : le nom donné par l'IA corrige un mauvais numéro");
    Check(VisualMatcher.Catalog(vlist).Contains("2 | Declasse Martha's Vamos | X | Muscle"), "liste des véhicules envoyée à l'IA");
}

// ============================================================ longs rushs : analyse par fenêtres
{
    var ch = RushAnalyzer.Chunks(3 * 3600);
    Check(ch.Count == 15 && ch.All(c => c.length == 720) && ch[^1].start == 14 * 720, "rush de 3 h : 15 fenêtres de 12 min");
    var ch2 = RushAnalyzer.Chunks(723);
    Check(ch2.Count == 1 && ch2[0].length == 723, "petite fin de rush collée à la fenêtre précédente");
    var rr = new Rush { Path = rush }; var rc = rr.AsClip(); await ff.ProbeAsync(rc, CancellationToken.None); rr.Duration = rc.Duration; rr.HasAudio = rc.HasAudio;
    var whole = await RushAnalyzer.MeasureAsync(ff, rr, null, CancellationToken.None, null, 1e9);
    var stages = new List<string>();
    var chunked = await RushAnalyzer.MeasureAsync(ff, rr, null, CancellationToken.None, new SyncProgress<string>(stages.Add), 10);
    double maxDiff = Enumerable.Range(0, Math.Min(whole.Count, chunked.Count)).Max(i => Math.Abs(whole.Luma[i] - chunked.Luma[i]));
    Check(whole.Count == chunked.Count && whole.Count == RushAnalyzer.Expected(rr.Duration, 0.5) && whole.Loud.Count == whole.Count && maxDiff < 0.06,
          $"analyse par fenêtres de 10 s = analyse d'un bloc ({chunked.Count} mesures, écart lumière max {maxDiff:0.000}, {stages.Count / 2} fenêtres)");
    var segs = RushAnalyzer.Segment(chunked, rr.Duration);
    Check(segs.Any(x => x.Class == SegClass.Black && x.Start < 1) && segs.Any(x => x.Class == SegClass.Menu), "fenêtres : écran noir et carte toujours reconnus");
}

// ============================================================ « Sublimer l'image » et encodeur
{
    var e = new EnhanceSettings();
    var f1 = FfmpegCommands.EnhanceFilter(e, true);
    Check(f1 == "unsharp=5:5:0.65:5:5:0.0,eq=contrast=1.06:brightness=0.015:saturation=1.14,curves=all='0/0 0.18/0.215 0.5/0.52 0.82/0.83 1/1'", "Sublimer (rapide) : " + f1);
    var fc = FfmpegCommands.EnhanceFilter(new EnhanceSettings { UseCas = true }, true);
    Check(fc.StartsWith("cas=0.45,eq="), "Sublimer (netteté adaptative CAS) : " + fc);
    Check(FfmpegCommands.EnhanceFilter(new EnhanceSettings { UseCas = true }, false).StartsWith("unsharp=5:5:0.65:5:5:0.0,"), "CAS absent de ffmpeg : repli sur unsharp");
    Check(FfmpegCommands.EnhanceFilter(new EnhanceSettings { On = false }) == "", "Sublimer désactivé : aucun filtre");
    var outp = Path.Combine(dir, "enh.mp4");
    var args2 = new List<string> { "-hide_banner", "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=s=640x360:r=30:d=1", "-vf", f1 };
    args2.AddRange(FfmpegCommands.X264); args2.Add(outp);
    var rr2 = await ff.RunAsync(args2, null, 0, CancellationToken.None);
    var args3 = new List<string> { "-hide_banner", "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=s=640x360:r=30:d=1", "-vf", fc };
    args3.AddRange(FfmpegCommands.X264); args3.Add(outp + ".cas.mp4");
    Check((await ff.RunAsync(args3, null, 0, CancellationToken.None)).ExitCode == 0, "Sublimer CAS : ffmpeg accepte la chaîne");
    Check(rr2.ExitCode == 0 && new FileInfo(outp).Length > 1000, "Sublimer : ffmpeg accepte la chaîne de filtres");
    FfmpegCommands.Look = e;
    var part = AutoCommands.Part("r.mp4", true, 0, 5, 1, 1, false, false, false, new List<Overlay>(), FfmpegCommands.X264, 60, 5, "o.mkv");
    Check(string.Join(" ", part).Contains("unsharp=5:5:0.65"), "Sublimer appliqué aux passages du montage auto");
    FfmpegCommands.Look = null;
    Check(FfmpegCommands.EncoderOrder.Select(c => c[1]).SequenceEqual(new[] { "h264_nvenc", "h264_amf", "h264_qsv", "libx264" }), "encodeurs essayés : NVIDIA, AMD, Intel, puis processeur");
    await ff.DetectEncoderAsync("libx264");
    Check(ff.EncoderName == "libx264" && FfmpegCommands.HasCas, $"pas de carte graphique ici : repli sur {ff.EncoderName} ; filtre cas détecté");
}

Console.WriteLine(fails == 0 ? "TOUS LES TESTS OK" : $"{fails} ÉCHEC(S)");
return fails;


static byte[] ExifJpeg(string date)
{
    // JPEG minimal : SOI, APP1 « Exif » (TIFF II, IFD0 → ExifIFD → DateTimeOriginal), EOI
    var tiff = new List<byte>();
    void U16(int v) { tiff.Add((byte)v); tiff.Add((byte)(v >> 8)); }
    void U32(int v) { U16(v & 0xFFFF); U16(v >> 16); }
    tiff.AddRange(new byte[] { (byte)'I', (byte)'I', 42, 0 }); U32(8);
    U16(1); U16(0x8769); U16(4); U32(1); U32(26); U32(0);          // IFD0 (8..25) : pointeur ExifIFD → 26
    U16(1); U16(0x9003); U16(2); U32(20); U32(44); U32(0);          // ExifIFD (26..43) : DateTimeOriginal → 44
    tiff.AddRange(System.Text.Encoding.ASCII.GetBytes(date)); tiff.Add(0);
    var app1 = new List<byte> { 0xFF, 0xE1 };
    int len = 2 + 6 + tiff.Count; app1.Add((byte)(len >> 8)); app1.Add((byte)len);
    app1.AddRange(System.Text.Encoding.ASCII.GetBytes("Exif")); app1.Add(0); app1.Add(0); app1.AddRange(tiff);
    var all = new List<byte> { 0xFF, 0xD8 }; all.AddRange(app1); all.AddRange(new byte[] { 0xFF, 0xD9 });
    return all.ToArray();
}

sealed class FakeAi : IVisionAi
{
    readonly string _answer; public FakeAi(string answer) => _answer = answer;
    public string Name => "IA de test"; public int MaxRetries { get; set; }
    public Task<string> AskAsync(string system, string prompt, IReadOnlyList<byte[]> jpegs, bool json, CancellationToken ct) => Task.FromResult(_answer);
}

sealed class FakeHandler : HttpMessageHandler
{
    readonly Func<HttpRequestMessage, (int code, string body)> _f;
    public FakeHandler(Func<HttpRequestMessage, (int, string)> f) => _f = f;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var (c, b) = _f(request);
        return Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)c) { Content = new StringContent(b) });
    }
}

sealed class SyncProgress<T> : IProgress<T>
{
    readonly Action<T> _a; public SyncProgress(Action<T> a) => _a = a;
    public void Report(T value) => _a(value);
}
