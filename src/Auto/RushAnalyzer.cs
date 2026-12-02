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

    /// <summary>Mesure le rush (2 passes ffmpeg : images couleur 2/s, son).</summary>
    public static async Task<RushFeatures> MeasureAsync(Ffmpeg ff, Rush r, IProgress<double>? progress, CancellationToken ct)
    {
        var f = new RushFeatures();
        progress?.Report(0.05);
        var rgb = await ff.RgbFramesAsync(r.Path, W, H, 1 / f.Step, ct);
        AddFrames(f, rgb);
        progress?.Report(0.6);
        int n = f.Count;
        f.Loud.AddRange(r.HasAudio ? await LoudnessAsync(ff, r.Path, f.Step, ct) : Enumerable.Repeat(-90.0, n));
        while (f.Loud.Count < n) f.Loud.Add(f.Loud.Count > 0 ? f.Loud[^1] : -90);
        if (f.Loud.Count > n) f.Loud.RemoveRange(n, f.Loud.Count - n);
        progress?.Report(1);
        return f;
    }

    /// <summary>Lumière, mouvement et couleurs de la carte de chaque petite image.</summary>
    public static void AddFrames(RushFeatures f, byte[] rgb)
    {
        int frame = W * H * 3, n = rgb.Length / frame;
        double[]? prev = null;
        for (int i = 0; i < n; i++)
        {
            var span = rgb.AsSpan(i * frame, frame);
            var gray = new double[W * H];
            double sum = 0;
            for (int p = 0; p < W * H; p++)
            {
                double y = (0.299 * span[p * 3] + 0.587 * span[p * 3 + 1] + 0.114 * span[p * 3 + 2]) / 255.0;
                gray[p] = y; sum += y;
            }
            f.Luma.Add(sum / (W * H));
            double d = 0;
            if (prev != null) { for (int p = 0; p < gray.Length; p++) d += Math.Abs(gray[p] - prev[p]); d /= gray.Length; }
            f.Motion.Add(d);
            f.MapShare.Add(SegmentDetector.MapColorShare(span, W, H));
            prev = gray;
        }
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
        const int maxLen = 50;   // 25 s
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

    // ================================================================== choix du montage
    /// <summary>Note finale d'un passage (avec l'avis de l'IA si disponible).</summary>
    public static double FinalScore(RushSeg s) => s.AiInterest is double ai ? 0.4 * s.Score + 0.6 * (ai / 10.0) : s.Score;

    /// <summary>
    /// Choisit les passages gardés pour la vidéo YouTube : jamais les écrans noirs / menus, les temps morts
    /// seulement s'ils sont courts, puis les meilleurs passages jusqu'à la durée visée (ordre chronologique conservé).
    /// </summary>
    public static void ChooseForYouTube(Rush r, double targetSeconds)
    {
        if (targetSeconds <= 0) targetSeconds = Math.Clamp(r.Duration * 0.33, 240, 1200);
        targetSeconds = Math.Min(targetSeconds, r.Segs.Where(s => s.Class is not (SegClass.Black or SegClass.Menu)).Sum(s => s.Duration));
        foreach (var s in r.Segs) if (!s.Forced) s.Keep = false;
        double total = r.Segs.Where(s => s.Keep).Sum(s => s.Duration);
        foreach (var s in r.Segs.Where(s => !s.Forced && s.Class is not (SegClass.Black or SegClass.Menu))
                                .OrderByDescending(s => FinalScore(s) - (s.Class == SegClass.Idle ? 0.3 : 0)))
        {
            if (total >= targetSeconds) break;
            s.Keep = true; total += s.Duration;
        }
    }

    /// <summary>Passages pour un short : les meilleurs moments d'action, environ seconds secondes, sans ceux déjà pris.</summary>
    public static List<RushSeg> ChooseForShort(Rush r, double seconds, ISet<RushSeg> exclude)
    {
        var pick = new List<RushSeg>();
        double total = 0;
        foreach (var s in r.Segs.Where(s => !exclude.Contains(s) && s.Class is SegClass.Action or SegClass.Calm && s.Duration >= 2)
                                .OrderByDescending(FinalScore))
        {
            if (total >= seconds) break;
            pick.Add(s); total += s.Duration;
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
        if (!speedUpCalm) return 1.0;
        if (s.Class == SegClass.Idle && s.Duration > 6) return 2.0;
        if (s.Class == SegClass.Calm && s.Duration > 14 && FinalScore(s) < 0.35) return 1.5;
        return 1.0;
    }
}
