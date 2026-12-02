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
        "objectifs", "objectives", "navigate", "naviguer"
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
    public static Segmentation Detect(double duration, IReadOnlyList<double> diffTimes, IReadOnlyList<double> diffs, IReadOnlyList<OcrFrame> ocr)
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
        if (block != null && block.Value.b - block.Value.a >= 1.0)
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
