namespace GtaClipNamer;

/// <summary>Texte lu à un instant du clip.</summary>
public sealed record OcrFrame(double Time, IReadOnlyList<string> Lines);

public sealed class Segmentation
{
    public double MapStart, MapEnd;
    public bool Sure;
    public string Method = "";
    public string? Region;
}

/// <summary>
/// Trouve le passage "carte" dans un clip : arrivée → ouverture de la carte (zooms) → retour au jeu → véhicule.
/// Deux indices combinés : les mots du menu carte lus à l'écran, et les changements brusques d'image
/// (ouvrir / fermer la carte remplace toute l'image d'un coup).
/// </summary>
public static class SegmentDetector
{
    /// <summary>Mots des menus et aides de la carte, en anglais et en français (normalisés comme Matcher.Norm).</summary>
    static readonly string[] MapWords = new[]
    {
        "map", "carte", "legend", "legende", "waypoint", "pointdepassage", "zoom", "quickgps", "gpsrapide",
        "setwaypoint", "placer", "marker", "repere", "blip", "filter", "filtre", "back", "retour",
        "select", "selectionner", "brief", "journal", "stats", "settings", "parametres", "collectibles",
        "objectifs", "objectives", "navigate", "naviguer",
        // onglets du menu pause de GTA VI (EN / FR)
        "infos", "info", "progression", "progress", "jasonetlucia", "jasonandlucia", "jasonlucia"
    }.Select(Matcher.Norm).Distinct().ToArray();

    public static int MapScore(IEnumerable<string> lines)
    {
        var toks = new HashSet<string>();
        foreach (var l in lines)
        {
            var t = Matcher.Tokens(l).ToList();
            foreach (var x in t) toks.Add(x);
            for (int i = 0; i + 1 < t.Count; i++) toks.Add(t[i] + t[i + 1]);
            for (int i = 0; i + 2 < t.Count; i++) toks.Add(t[i] + t[i + 1] + t[i + 2]);
        }
        return MapWords.Count(toks.Contains);
    }

    /// <param name="diffTimes">instant de chaque différence (fin de l'intervalle)</param>
    /// <param name="diffs">différence moyenne entre deux petites images successives (0..255)</param>
    // ------------------------------------------------------------------ couleurs de la carte
    /// <summary>
    /// Part de l'image (0..1) aux couleurs de la carte de GTA VI : terre vert d'eau, eau violette, routes lavande.
    /// Le jeu filmé (jour comme nuit) n'a quasiment jamais ces teintes sur une grande surface.
    /// </summary>
    public static double MapColorShare(ReadOnlySpan<byte> rgb, int w, int h)
    {
        int y0 = h / 8, y1 = h - h / 10, n = 0, hit = 0;
        for (int y = y0; y < y1; y++)
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * 3;
                n++;
                if (IsMapColor(rgb[o], rgb[o + 1], rgb[o + 2])) hit++;
            }
        return n == 0 ? 0 : (double)hit / n;
    }

    public static bool IsMapColor(byte r8, byte g8, byte b8)
    {
        double r = r8 / 255.0, g = g8 / 255.0, b = b8 / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double v = max, s = max <= 0 ? 0 : d / max, hue;
        if (d < 1e-6) hue = 0;
        else if (max == r) hue = 60 * (((g - b) / d) % 6);
        else if (max == g) hue = 60 * ((b - r) / d + 2);
        else hue = 60 * ((r - g) / d + 4);
        if (hue < 0) hue += 360;
        if (hue >= 160 && hue <= 195 && s >= 0.30 && s <= 0.80 && v >= 0.30 && v <= 0.70) return true;   // terre
        if (hue >= 225 && hue <= 265 && s >= 0.30 && s <= 0.75 && v >= 0.45 && v <= 0.85) return true;   // eau
        if (hue >= 220 && hue <= 270 && s >= 0.05 && s <= 0.30 && v >= 0.55 && v <= 0.90) return true;   // routes
        return false;
    }

    /// <summary>Score "carte" de chaque petite image RVB.</summary>
    public static List<double> MapColorScores(byte[] rgb, int w, int h)
    {
        int frame = w * h * 3, n = rgb.Length / frame;
        var list = new List<double>(n);
        for (int i = 0; i < n; i++) list.Add(MapColorShare(rgb.AsSpan(i * frame, frame), w, h));
        return list;
    }

    /// <summary>Plus long passage où l'image a les couleurs de la carte (petits trous tolérés).</summary>
    public static (double start, double end)? MapColorBlock(IReadOnlyList<double> scores, double perSecond, double threshold = 0.30, double maxGap = 1.0)
    {
        (double, double)? best = null;
        int i = 0, n = scores.Count;
        double step = 1 / perSecond;
        while (i < n)
        {
            if (scores[i] < threshold) { i++; continue; }
            int first = i, last = i, gap = 0;
            for (int j = i + 1; j < n; j++)
            {
                if (scores[j] >= threshold) { last = j; gap = 0; }
                else if (++gap * step > maxGap) break;
            }
            double a = first * step - step / 2, b = last * step + step / 2;
            if (best == null || b - a > best.Value.Item2 - best.Value.Item1) best = (Math.Max(0, a), b);
            i = last + 1;
        }
        return best;
    }

    public static Segmentation Detect(double duration, IReadOnlyList<double> diffTimes, IReadOnlyList<double> diffs, IReadOnlyList<OcrFrame> ocr,
        IReadOnlyList<double>? mapColorScores = null, double colorPerSecond = 4)
    {
        var res = new Segmentation();

        // région citée à l'écran (souvent sur la carte)
        foreach (var f in ocr)
        {
            var r = Regions.Find(f.Lines);
            if (r != null) { res.Region = r; if (MapScore(f.Lines) >= 1) break; }
        }

        // 1) mots du menu carte : le plus long bloc d'images "carte"
        var mapTimes = ocr.Where(f => MapScore(f.Lines) >= 2).Select(f => f.Time).OrderBy(t => t).ToList();
        (double a, double b)? block = null;
        if (mapTimes.Count >= 2)
        {
            double s = mapTimes[0], prev = mapTimes[0];
            foreach (var t in mapTimes.Skip(1).Append(double.MaxValue))
            {
                if (t - prev > 2.6)
                {
                    if (block == null || prev - s > block.Value.b - block.Value.a) block = (s, prev);
                    s = t;
                }
                prev = t;
            }
        }

        var spikes = Spikes(diffTimes, diffs);
        var colorBlock = mapColorScores == null ? null : MapColorBlock(mapColorScores, colorPerSecond);
        if (colorBlock != null && colorBlock.Value.end - colorBlock.Value.start >= 1.5)
        {
            // 0) couleurs de la carte : le plus précis (4 images/s), insensible aux zooms
            res.MapStart = colorBlock.Value.start; res.MapEnd = colorBlock.Value.end; res.Sure = true; res.Method = "couleurs de la carte";
        }
        else if (block != null && block.Value.b - block.Value.a >= 1.0)
        {
            double start = Nearest(spikes, block.Value.a - 2.0, block.Value.a + 0.5) ?? block.Value.a - 0.5;
            double end = Nearest(spikes, block.Value.b - 0.5, block.Value.b + 2.0) ?? block.Value.b + 0.5;
            res.MapStart = start; res.MapEnd = end; res.Sure = true; res.Method = "menu carte lu à l'écran";
        }
        else if (spikes.Count >= 2)
        {
            // 2) les deux plus gros changements d'image séparés d'au moins 3 s
            double best = -1; (double, double) pair = (0, 0);
            for (int i = 0; i < spikes.Count; i++)
                for (int j = i + 1; j < spikes.Count; j++)
                {
                    double gap = spikes[j].t - spikes[i].t;
                    if (gap < 3 || gap > 120) continue;
                    double score = spikes[i].v + spikes[j].v;
                    if (score > best) { best = score; pair = (spikes[i].t, spikes[j].t); }
                }
            if (best > 0) { res.MapStart = pair.Item1; res.MapEnd = pair.Item2; res.Method = "changements d'image (à vérifier)"; }
        }

        if (res.MapEnd <= res.MapStart)
        {
            // 3) rien de fiable : estimation au milieu du clip
            res.MapStart = duration * 0.35; res.MapEnd = duration * 0.6; res.Method = "estimation (à régler)";
        }

        res.MapStart = Math.Clamp(res.MapStart, 0, Math.Max(0, duration - 2));
        res.MapEnd = Math.Clamp(res.MapEnd, res.MapStart + 1, Math.Max(res.MapStart + 1, duration - 0.5));
        return res;
    }

    /// <summary>Pics de différence (changements de plan) : au-dessus de la moyenne + 3 écarts-types, ou très forts.</summary>
    public static List<(double t, double v)> Spikes(IReadOnlyList<double> times, IReadOnlyList<double> diffs)
    {
        var list = new List<(double t, double v)>();
        if (diffs.Count < 3) return list;
        double mean = diffs.Average();
        double sd = Math.Sqrt(diffs.Select(d => (d - mean) * (d - mean)).Average());
        double thr = Math.Max(18, Math.Min(mean + 3 * sd, 45));
        for (int i = 0; i < diffs.Count; i++)
        {
            double d = diffs[i];
            if (d < thr) continue;
            bool localMax = (i == 0 || d >= diffs[i - 1]) && (i == diffs.Count - 1 || d >= diffs[i + 1]);
            if (localMax) list.Add((times[i], d));
        }
        return list;
    }

    static double? Nearest(List<(double t, double v)> spikes, double from, double to)
    {
        var c = spikes.Where(s => s.t >= from && s.t <= to).OrderByDescending(s => s.v).ToList();
        return c.Count > 0 ? c[0].t : null;
    }

    /// <summary>Différences moyennes entre images successives (octets gris w*h par image).</summary>
    public static (List<double> times, List<double> diffs) Diffs(byte[] raw, int w, int h, double perSecond)
    {
        int frame = w * h, n = raw.Length / frame;
        var times = new List<double>(); var diffs = new List<double>();
        for (int i = 1; i < n; i++)
        {
            long sum = 0;
            int o1 = (i - 1) * frame, o2 = i * frame;
            for (int p = 0; p < frame; p++) sum += Math.Abs(raw[o2 + p] - raw[o1 + p]);
            diffs.Add((double)sum / frame);
            times.Add(i / perSecond);
        }
        return (times, diffs);
    }
}
