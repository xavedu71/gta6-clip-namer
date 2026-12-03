using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace GtaClipNamer;

/// <summary>
/// Analyse d'un rush GTA VI : toutes les 0,5 s on mesure la lumière, le mouvement, les couleurs de la carte
/// (menus / carte) et le volume du son, puis on découpe en passages (action, calme, temps mort, écran noir, menu)
/// et on note leur intérêt.
/// </summary>
public static class RushAnalyzer
{
    public const int W = 96, H = 54;

    /// <summary>Durée d'une fenêtre d'analyse (12 minutes) : la mémoire reste constante même pour un rush de 3 heures.</summary>
    public const double ChunkSeconds = 720;

    /// <summary>Fenêtres successives [début, durée] couvrant tout le rush.</summary>
    public static List<(double start, double length)> Chunks(double duration, double chunk = ChunkSeconds)
    {
        var res = new List<(double, double)>();
        if (duration <= 0) return res;
        chunk = Math.Max(1, chunk);
        int n = (int)Math.Ceiling(duration / chunk - 1e-9);
        for (int i = 0; i < n; i++)
        {
            double st = i * chunk;
            res.Add((st, Math.Min(chunk, duration - st)));
        }
        // dernière fenêtre minuscule : on la colle à la précédente
        if (res.Count > 1 && res[^1].Item2 < 5)
        {
            var last = res[^1]; res.RemoveAt(res.Count - 1);
            res[^1] = (res[^1].Item1, res[^1].Item2 + last.Item2);
        }
        return res;
    }

    /// <summary>Nombre de mesures attendues pour une fenêtre (une toutes les step secondes).</summary>
    public static int Expected(double length, double step) => Math.Max(0, (int)Math.Round(length / step));

    /// <summary>
    /// Mesure le rush fenêtre par fenêtre (12 min) : petites images couleur 2/s lues au fil de l'eau (jamais tout le rush en mémoire)
    /// puis le son de la même fenêtre. Progression détaillée par fenêtre.
    /// </summary>
    public static async Task<RushFeatures> MeasureAsync(Ffmpeg ff, Rush r, IProgress<double>? progress, CancellationToken ct, IProgress<string>? stage = null, double chunkSeconds = ChunkSeconds)
    {
        var f = new RushFeatures();
        var acc = new FrameAccumulator(f);
        var chunks = Chunks(r.Duration > 0 ? r.Duration : await ff.MediaDurationAsync(r.Path, ct), chunkSeconds);
        progress?.Report(0.01);
        for (int k = 0; k < chunks.Count; k++)
        {
            ct.ThrowIfCancellationRequested();
            var (st, len) = chunks[k];
            int want = Expected(len, f.Step);
            stage?.Report($"Fenêtre {k + 1}/{chunks.Count} ({Timeline.Stamp(st)} → {Timeline.Stamp(st + len)}) : image");
            int before = f.Count;
            await ff.StreamRawAsync(FfmpegCommands.RgbFramesWindow(r.Path, st, len, W, H, 1 / f.Step), W * H * 3, frame =>
            {
                if (f.Count - before < want) acc.Add(frame);
            }, ct);
            acc.PadTo(before + want);   // garde l'alignement temps ↔ mesures d'une fenêtre à l'autre
            progress?.Report((k + 0.7) / chunks.Count);
            stage?.Report($"Fenêtre {k + 1}/{chunks.Count} : son");
            var loud = r.HasAudio ? await LoudnessWindowAsync(ff, r.Path, st, len, f.Step, ct) : new List<double>();
            for (int i = 0; i < want; i++) f.Loud.Add(i < loud.Count ? loud[i] : (loud.Count > 0 ? loud[^1] : -90));
            progress?.Report((k + 1.0) / chunks.Count);
            GC.Collect(0, GCCollectionMode.Optimized, false);   // libère la fenêtre précédente
        }
        progress?.Report(1);
        return f;
    }

    /// <summary>Ajoute les mesures image par image en gardant seulement l'image précédente (mouvement).</summary>
    public sealed class FrameAccumulator
    {
        readonly RushFeatures _f;
        double[]? _prev;
        public FrameAccumulator(RushFeatures f) => _f = f;

        public void Add(ReadOnlySpan<byte> frame)
        {
            var gray = new double[W * H];
            double sum = 0;
            for (int p = 0; p < W * H; p++)
            {
                double y = (0.299 * frame[p * 3] + 0.587 * frame[p * 3 + 1] + 0.114 * frame[p * 3 + 2]) / 255.0;
                gray[p] = y; sum += y;
            }
            _f.Luma.Add(sum / (W * H));
            double d = 0;
            if (_prev != null) { for (int p = 0; p < gray.Length; p++) d += Math.Abs(gray[p] - _prev[p]); d /= gray.Length; }
            _f.Motion.Add(d);
            _f.MapShare.Add(SegmentDetector.MapColorShare(frame, W, H));
            _prev = gray;
        }

        /// <summary>Complète une fenêtre trop courte (fin de fichier, image manquante) en répétant la dernière mesure.</summary>
        public void PadTo(int count)
        {
            while (_f.Luma.Count < count)
            {
                _f.Luma.Add(_f.Luma.Count > 0 ? _f.Luma[^1] : 0);
                _f.Motion.Add(0);
                _f.MapShare.Add(_f.MapShare.Count > 0 ? _f.MapShare[^1] : 0);
            }
        }
    }

    /// <summary>Lumière, mouvement et couleurs de la carte de chaque petite image (tout un bloc d'images).</summary>
    public static void AddFrames(RushFeatures f, byte[] rgb)
    {
        int frame = W * H * 3, n = rgb.Length / frame;
        var acc = new FrameAccumulator(f);
        for (int i = 0; i < n; i++) acc.Add(rgb.AsSpan(i * frame, frame));
    }

    static async Task<List<double>> LoudnessWindowAsync(Ffmpeg ff, string file, double start, double len, double step, CancellationToken ct)
        => ParseLoudness(await ff.LinesAsync(FfmpegCommands.LoudnessWindow(file, start, len, step), ct));

    /// <summary>Valeurs RMS lues dans la sortie d'astats.</summary>
    public static List<double> ParseLoudness(IEnumerable<string> lines)
    {
        var list = new List<double>();
        foreach (var line in lines)
        {
            int i = line.IndexOf("RMS_level=", StringComparison.Ordinal);
            if (i < 0) continue;
            var v = line[(i + 10)..].Trim();
            list.Add(double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var db) && !double.IsInfinity(db) ? Math.Max(-90, db) : -90);
        }
        return list;
    }

    /// <summary>Volume (dB RMS) par tranche de step secondes.</summary>
    public static async Task<List<double>> LoudnessAsync(Ffmpeg ff, string file, double step, CancellationToken ct)
    {
        int sr = 8000, n = (int)Math.Round(sr * step);
        var psi = new ProcessStartInfo(ff.FfmpegPath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in new[] { "-hide_banner", "-nostdin", "-v", "error", "-i", file, "-vn", "-ac", "1",
            "-af", $"aresample={sr},asetnsamples=n={n}:p=1,astats=metadata=1:reset=1,ametadata=print:key=lavfi.astats.Overall.RMS_level:file=-",
            "-f", "null", "-" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync(ct);
        var list = new List<double>();
        string? line;
        using (ct.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } }))
            while ((line = await p.StandardOutput.ReadLineAsync(ct)) != null)
            {
                int i = line.IndexOf("RMS_level=", StringComparison.Ordinal);
                if (i < 0) continue;
                var v = line[(i + 10)..].Trim();
                list.Add(double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var db) && !double.IsInfinity(db) ? Math.Max(-90, db) : -90);
            }
        await p.WaitForExitAsync(CancellationToken.None);
        await err;
        return list;
    }

    // ================================================================== découpage
    static double Pct(IEnumerable<double> v, double q)
    {
        var a = v.OrderBy(x => x).ToArray();
        if (a.Length == 0) return 0;
        return a[Math.Clamp((int)Math.Round(q * (a.Length - 1)), 0, a.Length - 1)];
    }

    static SegClass ClassOf(RushFeatures f, int i, double motionLow, double actionLevel, double score)
    {
        if (f.Luma[i] < 0.045) return SegClass.Black;
        if (f.MapShare[i] >= 0.30) return SegClass.Menu;
        if (f.Motion[i] < motionLow) return SegClass.Idle;
        return score >= actionLevel ? SegClass.Action : SegClass.Calm;
    }

    /// <summary>Note d'intérêt brute (0..1) de chaque tranche.</summary>
    public static double[] RawScores(RushFeatures f)
    {
        int n = f.Count;
        double m95 = Math.Max(1e-4, Pct(f.Motion, 0.95)), lLo = Pct(f.Loud.Where(x => x > -89), 0.2), lHi = Pct(f.Loud.Where(x => x > -89), 0.95);
        var s = new double[n];
        for (int i = 0; i < n; i++)
        {
            double mot = Math.Clamp(f.Motion[i] / m95, 0, 1);
            double loud = lHi - lLo < 1 ? 0.3 : Math.Clamp((f.Loud[i] - lLo) / (lHi - lLo), 0, 1);
            // pic sonore (explosion, crash, tir) : le son monte d'un coup
            double jump = i > 2 ? Math.Clamp((f.Loud[i] - f.Loud.Skip(i - 3).Take(3).Average()) / 12.0, 0, 1) : 0;
            s[i] = 0.5 * mot + 0.3 * loud + 0.2 * jump;
        }
        // lissage sur 2 s
        var sm = new double[n];
        for (int i = 0; i < n; i++)
        {
            int a = Math.Max(0, i - 2), b = Math.Min(n - 1, i + 2);
            double t = 0; for (int k = a; k <= b; k++) t += s[k];
            sm[i] = t / (b - a + 1);
        }
        return sm;
    }

    /// <summary>Changements de plan (grosses variations d'image).</summary>
    public static HashSet<int> Cuts(RushFeatures f)
    {
        var set = new HashSet<int>();
        double thr = Math.Max(0.08, Pct(f.Motion, 0.97) * 1.4);
        for (int i = 1; i < f.Count; i++)
            if (f.Motion[i] > thr && f.Motion[i] > 2.5 * Math.Max(1e-4, f.Motion[i - 1])) set.Add(i);
        return set;
    }

    /// <summary>Découpe le rush en passages homogènes (2 s minimum, 25 s maximum).</summary>
    public static List<RushSeg> Segment(RushFeatures f, double duration)
    {
        int n = f.Count;
        var segs = new List<RushSeg>();
        if (n == 0) return segs;
        var score = RawScores(f);
        double motionLow = Math.Max(0.004, Pct(f.Motion, 0.12) * 1.2);
        double actionLevel = Math.Max(0.45, Pct(score, 0.7));
        var cls = new SegClass[n];
        for (int i = 0; i < n; i++) cls[i] = ClassOf(f, i, motionLow, actionLevel, score[i]);
        // une tranche isolée prend la nature de ses voisines (évite le découpage en confettis)
        for (int i = 1; i < n - 1; i++) if (cls[i - 1] == cls[i + 1] && cls[i] != cls[i - 1]) cls[i] = cls[i - 1];
        var cuts = Cuts(f);

        int start = 0;
        const int maxLen = 80;   // 40 s
        for (int i = 1; i <= n; i++)
        {
            bool split = i == n || cls[i] != cls[start] || cuts.Contains(i) || i - start >= maxLen;
            if (!split) continue;
            segs.Add(Make(f, score, cls[start], start, i, duration));
            start = i;
        }
        // fusionne les passages trop courts (< 2 s) avec le voisin
        for (int k = 0; k < segs.Count && segs.Count > 1; )
        {
            if (segs[k].Duration >= 2 || segs[k].Class is SegClass.Black or SegClass.Menu && segs[k].Duration >= 1) { k++; continue; }
            // on colle le petit passage au voisin de même nature, sinon au voisin « jeu » (pas un écran noir ni un menu)
            int prevI = k - 1, nextI = k + 1 < segs.Count ? k + 1 : -1;
            int j = prevI < 0 ? nextI
                  : nextI < 0 ? prevI
                  : segs[prevI].Class == segs[k].Class ? prevI
                  : segs[nextI].Class == segs[k].Class ? nextI
                  : segs[prevI].Class is SegClass.Black or SegClass.Menu ? nextI : prevI;
            var a = segs[Math.Min(k, j)]; var b = segs[Math.Max(k, j)];
            var merged = Merge(f, score, a, b, duration, segs[j].Class);
            segs[Math.Min(k, j)] = merged; segs.RemoveAt(Math.Max(k, j));
            k = Math.Max(0, Math.Min(k, j));
        }
        return segs;
    }

    static RushSeg Make(RushFeatures f, double[] score, SegClass c, int a, int b, double duration)
    {
        double st = f.Step;
        return new RushSeg
        {
            Start = Math.Round(a * st, 2), End = Math.Round(Math.Min(duration, b * st), 2), Class = c,
            Score = Avg(score, a, b), Motion = Avg(f.Motion, a, b), Loudness = Avg(f.Loud, a, b), Luma = Avg(f.Luma, a, b),
        };
    }

    static RushSeg Merge(RushFeatures f, double[] score, RushSeg a, RushSeg b, double duration, SegClass c)
    {
        int ia = (int)Math.Round(a.Start / f.Step), ib = (int)Math.Round(b.End / f.Step);
        return Make(f, score, c, ia, Math.Min(f.Count, ib), duration);
    }

    static double Avg(IReadOnlyList<double> v, int a, int b)
    {
        b = Math.Min(b, v.Count);
        if (b <= a) return a < v.Count ? v[a] : 0;
        double t = 0; for (int i = a; i < b; i++) t += v[i];
        return t / (b - a);
    }

    // ================================================================== textes du jeu, trajets
    static readonly string[] StrongWords =
    {
        "ramass", "récupér", "recuper", "obtenu", "obtenue", "collect", "picked", "acquired", "débloqu", "debloqu", "unlock",
        "fragment", "météor", "meteor", "arme", "weapon", "trouvé", "trouve", "found", "secret", "easter", "récompense", "recompense",
        "reward", "nouveau", "nouvelle", "new ", "mission", "objectif", "objective", "terminé", "termine", "complete", "réussi", "reussi",
        "passed", "ajouté", "ajoute", "added", "relique", "relic", "trésor", "tresor", "treasure", "rare", "unique", "légendaire", "legendary",
    };

    static string NormText(string s) => new string(s.ToLowerInvariant().Where(ch => char.IsLetterOrDigit(ch) || ch == ' ').ToArray()).Trim();

    /// <summary>
    /// Textes qui apparaissent à l'écran (notifications du jeu) : un texte nouveau, lisible, qui reste au moins
    /// une lecture. « Fort » s'il parle de ramasser / débloquer / récompense, ou s'il contient un mot du but du rush.
    /// </summary>
    public static List<GameEvent> Events(IReadOnlyList<OcrFrame> ocr, string goal)
    {
        var goalWords = NormText(goal).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4).ToList();
        var res = new List<GameEvent>();
        var seen = new Dictionary<string, double>();
        for (int i = 0; i < ocr.Count; i++)
        {
            foreach (var raw in ocr[i].Lines)
            {
                var n = NormText(raw);
                if (n.Length < 6 || n.Count(char.IsLetter) < 5) continue;
                if (seen.TryGetValue(n, out var last) && ocr[i].Time - last < 20) { seen[n] = ocr[i].Time; continue; }
                seen[n] = ocr[i].Time;
                bool strong = StrongWords.Any(w => n.Contains(w)) || goalWords.Any(w => n.Contains(w));
                // texte faible : on ne le garde que s'il est encore là à la lecture suivante (évite les faux textes)
                bool persists = i + 1 < ocr.Count && ocr[i + 1].Lines.Any(l => NormText(l) == n);
                if (strong || persists) res.Add(new GameEvent { T = ocr[i].Time, Text = raw.Trim(), Strong = strong });
            }
        }
        // les HUD fixes (mini-carte, argent…) reviennent sans cesse : on enlève les textes trop fréquents
        var freq = res.GroupBy(e => NormText(e.Text)).Where(g => g.Count() > 6).Select(g => g.Key).ToHashSet();
        return res.Where(e => !freq.Contains(NormText(e.Text))).ToList();
    }

    /// <summary>
    /// Après le découpage : rattache les textes du jeu aux passages (moments clés), repère les trajets
    /// (mouvement régulier et long, sans rien de nouveau à l'écran : taxi, conduite pour se rendre quelque part).
    /// </summary>
    public static void Enrich(Rush r)
    {
        foreach (var s in r.Segs)
        {
            var ev = r.GameEvents.Where(e => e.T >= s.Start && e.T < s.End).ToList();
            s.Events = ev.Select(e => e.Text).Distinct().Take(6).ToList();
            if (ev.Any(e => e.Strong)) { s.Key = true; s.Score = Math.Max(s.Score, 0.9); }
            else if (ev.Count > 0) s.Score = Math.Min(1, s.Score + 0.1);
            if (s.Class is SegClass.Calm or SegClass.Action && s.Duration >= 12 && !s.Key && ev.Count == 0 && Steady(r, s))
                s.Class = SegClass.Travel;
        }
    }

    /// <summary>Mouvement régulier (peu de variations) pendant tout le passage.</summary>
    static bool Steady(Rush r, RushSeg s)
    {
        int a = (int)(s.Start / 0.5), b = Math.Min(r.MotionTrack.Count, (int)(s.End / 0.5));
        if (b - a < 10) return false;
        var m = r.MotionTrack.Skip(a).Take(b - a).Select(x => (double)x).ToList();
        double mean = m.Average();
        if (mean < 0.01) return false;
        double sd = Math.Sqrt(m.Sum(x => (x - mean) * (x - mean)) / m.Count);
        var l = r.LoudTrack.Skip(a).Take(b - a).Select(x => (double)x).ToList();
        double lmean = l.Count > 0 ? l.Average() : -90, lsd = l.Count > 0 ? Math.Sqrt(l.Sum(x => (x - lmean) * (x - lmean)) / l.Count) : 0;
        return sd / mean < 0.45 && lsd < 5;   // ni coups de caméra ni pics de son
    }

    // ================================================================== choix du montage
    /// <summary>Note finale d'un passage (avec l'avis de l'IA si disponible).</summary>
    public static double FinalScore(RushSeg s)
    {
        double v = s.AiInterest is double ai ? 0.3 * s.Score + 0.7 * (ai / 10.0) : s.Score;
        if (s.Class == SegClass.Travel) v *= s.AiInterest is double a2 && a2 >= 6 ? 0.9 : 0.35;
        if (s.Class == SegClass.Idle) v *= 0.5;
        if (s.Key) v = Math.Max(v, 0.95);
        return v;
    }

    /// <summary>
    /// Choisit les passages gardés pour la vidéo YouTube : jamais les écrans noirs / menus, les temps morts
    /// seulement s'ils sont courts, puis les meilleurs passages jusqu'à la durée visée (ordre chronologique conservé).
    /// </summary>
    public static void ChooseForYouTube(Rush r, double targetSeconds)
    {
        var usable = r.Segs.Where(s => s.Class is not (SegClass.Black or SegClass.Menu)).ToList();
        if (targetSeconds <= 0)
        {
            // automatique : tous les moments clés et intéressants, sans les trajets ni les temps morts
            double good = usable.Where(s => FinalScore(s) >= 0.45 || s.Key).Sum(s => s.Duration);
            targetSeconds = Math.Clamp(good, Math.Min(120, usable.Sum(s => s.Duration)), 1200);
        }
        targetSeconds = Math.Min(targetSeconds, usable.Sum(s => s.Duration));
        foreach (var s in r.Segs) if (!s.Forced) s.Keep = false;
        // 1) les moments clés + le passage qui les amène (on voit le joueur arriver / chercher)
        for (int i = 0; i < r.Segs.Count; i++)
        {
            var s = r.Segs[i];
            if (!s.Key || s.Forced) continue;
            s.Keep = true;
            if (i > 0 && !r.Segs[i - 1].Forced && r.Segs[i - 1].Class is SegClass.Action or SegClass.Calm) r.Segs[i - 1].Keep = true;
        }
        double total = r.Segs.Where(s => s.Keep).Sum(s => s.Duration);
        // 2) les meilleurs passages ensuite (les trajets et temps morts passent en dernier)
        foreach (var s in usable.Where(s => !s.Forced && !s.Keep).OrderByDescending(FinalScore))
        {
            if (total >= targetSeconds) break;
            if (FinalScore(s) < 0.2 && total >= targetSeconds * 0.6) break;
            s.Keep = true; total += s.Duration;
        }
        // 3) continuité : un petit trou entre deux passages gardés est gardé aussi (pas de coupe sèche au milieu d'une action)
        for (int i = 1; i < r.Segs.Count - 1; i++)
        {
            var s = r.Segs[i];
            if (!s.Keep && !s.Forced && r.Segs[i - 1].Keep && r.Segs[i + 1].Keep && s.Duration <= 4 && s.Class is not (SegClass.Black or SegClass.Menu))
                s.Keep = true;
        }
    }

    /// <summary>
    /// Morceaux réellement montés : passages gardés regroupés, bords recalés sur un moment calme
    /// (on ne coupe pas au milieu d'un bruit ou d'un mouvement brusque), découpés aux limites des passages.
    /// </summary>
    public static List<RushSeg> Pieces(Rush r)
    {
        var kept = r.Segs.Where(s => s.Keep).OrderBy(s => s.Start).ToList();
        var ranges = new List<(double a, double b)>();
        foreach (var s in kept)
        {
            if (ranges.Count > 0 && s.Start - ranges[^1].b < 0.6) ranges[^1] = (ranges[^1].a, s.End);
            else ranges.Add((s.Start, s.End));
        }
        var res = new List<RushSeg>();
        foreach (var (a0, b0) in ranges)
        {
            double a = Snap(r, a0, a0 - 1.5, a0 + 0.5), b = Snap(r, b0, b0 - 0.5, b0 + 1.5);
            if (b - a < 1) continue;
            foreach (var s in r.Segs.Where(s => s.End > a && s.Start < b && (s.Keep || s.Class is not (SegClass.Black or SegClass.Menu))))
            {
                double ps = Math.Max(a, s.Start), pe = Math.Min(b, s.End);
                if (pe - ps < 0.2) continue;
                res.Add(new RushSeg
                {
                    Start = ps, End = pe, Class = s.Class, Score = s.Score, Motion = s.Motion, Loudness = s.Loudness, Luma = s.Luma,
                    Keep = true, Key = s.Key, AiInterest = s.AiInterest, DescEn = s.DescEn, DescFr = s.DescFr, Events = s.Events,
                });
            }
        }
        return res;
    }

    /// <summary>Instant le plus calme (son + mouvement) entre lo et hi, pour couper proprement.</summary>
    public static double Snap(Rush r, double t, double lo, double hi)
    {
        lo = Math.Max(0, lo); hi = Math.Min(r.Duration, hi);
        if (r.MotionTrack.Count == 0 || hi <= lo) return Math.Clamp(t, 0, r.Duration);
        double best = t, bestV = double.MaxValue;
        double mMax = Math.Max(1e-4, r.MotionTrack.Max());
        for (double x = lo; x <= hi + 1e-6; x += 0.5)
        {
            int i = Math.Clamp((int)(x / 0.5), 0, r.MotionTrack.Count - 1);
            double loud = i < r.LoudTrack.Count ? (r.LoudTrack[i] + 90) / 90.0 : 0;
            double v = r.MotionTrack[i] / mMax + loud + Math.Abs(x - t) * 0.05;
            if (v < bestV) { bestV = v; best = x; }
        }
        return Math.Round(best, 2);
    }

    /// <summary>Passages pour un short : les meilleurs moments d'action, environ seconds secondes, sans ceux déjà pris.</summary>
    public static List<RushSeg> ChooseForShort(Rush r, double seconds, ISet<RushSeg> exclude)
    {
        var pick = new List<RushSeg>();
        double total = 0;
        // moments clés d'abord (avec ce qui les amène), puis l'action ; jamais de trajet ni de temps mort
        var order = r.Segs.Where(s => !exclude.Contains(s) && s.Duration >= 2 && s.Class is SegClass.Action or SegClass.Calm)
                          .OrderByDescending(s => s.Key).ThenByDescending(FinalScore).ToList();
        foreach (var s in order)
        {
            if (total >= seconds) break;
            if (!s.Key && FinalScore(s) < 0.25 && total > 0) break;
            pick.Add(s); total += s.Duration;
            int i = r.Segs.IndexOf(s);
            if (s.Key && i > 0 && !pick.Contains(r.Segs[i - 1]) && !exclude.Contains(r.Segs[i - 1]) && r.Segs[i - 1].Class is SegClass.Action or SegClass.Calm && total < seconds)
            { pick.Add(r.Segs[i - 1]); total += r.Segs[i - 1].Duration; }
        }
        return pick.OrderBy(s => s.Start).ToList();
    }

    /// <summary>Correction de lumière d'un passage : gamma pour ramener une image trop sombre vers une luminosité moyenne correcte.</summary>
    public static double Gamma(double luma, double target = 0.40)
    {
        if (luma <= 0.02 || luma >= target - 0.04) return 1.0;
        double g = Math.Log(luma) / Math.Log(target);
        return Math.Round(Math.Clamp(g, 1.0, 1.6), 2);
    }

    /// <summary>Vitesse d'un passage : les longs passages calmes sont accélérés (×1,5 / ×2), le reste à vitesse normale.</summary>
    public static double Speed(RushSeg s, bool speedUpCalm)
    {
        if (!speedUpCalm || s.Key) return 1.0;
        if (s.Class == SegClass.Travel && s.Duration > 8) return 2.0;
        if (s.Class == SegClass.Idle && s.Duration > 6) return 2.0;
        if (s.Class == SegClass.Calm && s.Duration > 14 && FinalScore(s) < 0.35) return 1.5;
        return 1.0;
    }
}
