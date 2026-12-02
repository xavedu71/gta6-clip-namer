namespace GtaClipNamer;

public enum SegKind { Arrival, Map, Reveal }

/// <summary>Un morceau de clip source placé dans la vidéo finale.</summary>
public sealed class Seg
{
    public int ClipIndex;
    public SegKind Kind;
    public double SrcStart, SrcEnd;   // secondes dans le clip source
    public double Speed = 1.0;        // 1 = vitesse normale, 1.5 = accéléré, 0.8 = léger ralenti
    public bool Replay;               // passage montré une 2e fois (clip trop court pour 1:01)
    public double OutStart;           // position dans la vidéo finale
    public double OutDuration => (SrcEnd - SrcStart) / Speed;
    public double OutEnd => OutStart + OutDuration;
    public override string ToString() => $"{Kind} clip{ClipIndex} {SrcStart:0.00}-{SrcEnd:0.00} x{Speed:0.00} -> {OutStart:0.00}-{OutEnd:0.00}";
}

public sealed class Plan
{
    public List<Seg> Segs = new();
    public double FootageEnd;   // fin du dernier morceau filmé
    public double FrozenExtra;  // secondes d'image figée en plus de la carte de fin (clip vraiment trop court)
    public double Hold;         // image figée ajoutée à la fin (carte de fin + éventuel complément)
    public double Total;        // durée finale exacte
    /// <summary>Début de la partie de chaque véhicule dans la vidéo (chapitres).</summary>
    public List<double> ClipStarts = new();
}

/// <summary>Répartition du temps : short de durée exacte, et parties de la vidéo YouTube.</summary>
public static class Timeline
{
    public const double OutroSeconds = 4.0;

    /// <summary>
    /// Short vertical d'une durée EXACTE (61 s par défaut) avec 1 à 3 véhicules.
    /// Ordre : arrivée (raccourcie) → carte (vitesse normale si possible) → véhicule ; carte de fin sur la dernière image.
    /// </summary>
    public static Plan Short(IList<VideoClip> clips, double total = 61.0, double outro = OutroSeconds)
    {
        if (clips.Count == 0) throw new ArgumentException("Aucun clip.");
        var plan = new Plan { Total = total };
        double budget = (total - outro) / clips.Count;
        double t = 0;
        for (int i = 0; i < clips.Count; i++)
        {
            plan.ClipStarts.Add(t);
            var segs = FitClip(clips[i], i, budget, out double deficit);
            if (deficit > 0.05) segs.AddRange(Fill(clips[i], i, segs, deficit));
            foreach (var s in segs) { s.OutStart = t; t += s.OutDuration; plan.Segs.Add(s); }
        }
        plan.FootageEnd = t;
        plan.Hold = Math.Max(0, total - t);
        plan.FrozenExtra = Math.Max(0, plan.Hold - outro);
        return plan;
    }

    /// <summary>
    /// Clip trop court pour remplir le temps : léger ralenti sur le véhicule (jusqu'à 0,8x),
    /// puis replay de la carte (zoom sur le marqueur), puis replay du véhicule. Le reste devient image figée.
    /// </summary>
    static List<Seg> Fill(VideoClip c, int index, List<Seg> segs, double deficit)
    {
        var extra = new List<Seg>();
        var reveal = segs.LastOrDefault(s => s.Kind == SegKind.Reveal);
        if (reveal != null)
        {
            double len = reveal.SrcEnd - reveal.SrcStart;
            double slow = Math.Max(0.8, len / (len + deficit));
            deficit -= len / slow - len;
            reveal.Speed = slow;
        }
        var map = segs.FirstOrDefault(s => s.Kind == SegKind.Map);
        if (deficit > 1.5 && map != null)
        {
            double len = Math.Min(map.SrcEnd - map.SrcStart, Math.Min(deficit, 8.0));
            extra.Add(new Seg { ClipIndex = index, Kind = SegKind.Map, SrcStart = map.SrcEnd - len, SrcEnd = map.SrcEnd, Replay = true });
            deficit -= len;
        }
        if (deficit > 1.5 && reveal != null)
        {
            double len = Math.Min(reveal.SrcEnd - reveal.SrcStart, Math.Min(deficit, 8.0));
            extra.Add(new Seg { ClipIndex = index, Kind = SegKind.Reveal, SrcStart = reveal.SrcStart, SrcEnd = reveal.SrcStart + len, Replay = true });
        }
        return extra;
    }

    /// <summary>Choisit les morceaux d'un clip pour tenir dans <paramref name="budget"/> secondes.</summary>
    static List<Seg> FitClip(VideoClip c, int index, double budget, out double deficit)
    {
        double D = c.Duration, m0 = c.MapStart, m1 = c.MapEnd;
        double A = Math.Max(0, m0), M = Math.Max(0.5, m1 - m0), R = Math.Max(0, D - m1);

        double a = Math.Min(A, 6.0);            // arrivée : les dernières secondes avant la carte
        double mapSpeed = 1.0;
        double r = R;                           // véhicule : depuis la fermeture de la carte

        double Total() => a + M / mapSpeed + r;

        if (Total() > budget)
        {
            a = Math.Min(A, 2.5);
            if (Total() > budget) r = Math.Max(Math.Min(R, 10.0), budget - a - M);
            if (Total() > budget) mapSpeed = Math.Min(1.6, M / Math.Max(0.5, budget - a - r));
            if (Total() > budget) r = Math.Max(Math.Min(R, 6.0), budget - a - M / mapSpeed);
            if (Total() > budget) { a = Math.Min(A, 1.0); }
            if (Total() > budget)
            {
                // dernier recours : on accélère la carte au-delà, jusqu'à 2,5x, puis on coupe la fin de la carte
                mapSpeed = Math.Min(2.5, M / Math.Max(0.5, budget - a - r));
                if (Total() > budget) M = Math.Max(1.0, (budget - a - r) * mapSpeed);
            }
        }
        else
        {
            // trop court : on reprend plus d'arrivée (contexte) jusqu'à 12 s
            double missing = budget - Total();
            a = Math.Min(A, Math.Min(a + missing, 15.0));
        }

        var segs = new List<Seg>();
        if (a > 0.05) segs.Add(new Seg { ClipIndex = index, Kind = SegKind.Arrival, SrcStart = m0 - a, SrcEnd = m0 });
        segs.Add(new Seg { ClipIndex = index, Kind = SegKind.Map, SrcStart = m0, SrcEnd = m0 + M, Speed = mapSpeed });
        if (r > 0.05) segs.Add(new Seg { ClipIndex = index, Kind = SegKind.Reveal, SrcStart = m1, SrcEnd = m1 + r });
        double used = segs.Sum(s => s.OutDuration);
        deficit = Math.Max(0, budget - used);
        return segs;
    }

    /// <summary>Partie d'un véhicule dans la vidéo YouTube (16:9, vitesse normale autant que possible).</summary>
    public static Plan YouTubePart(VideoClip c, double maxArrival = 4.0, double maxMap = 30.0, double maxReveal = 25.0)
    {
        var plan = new Plan();
        double D = c.Duration, m0 = c.MapStart, m1 = c.MapEnd;
        double a = Math.Min(Math.Max(0, m0), maxArrival);
        double M = m1 - m0;
        double mapSpeed = M > maxMap ? Math.Min(1.6, M / maxMap) : 1.0;
        double r = Math.Min(Math.Max(0, D - m1), maxReveal);
        double t = 0;
        void Add(SegKind k, double s0, double s1, double sp)
        {
            if (s1 - s0 < 0.05) return;
            var s = new Seg { Kind = k, SrcStart = s0, SrcEnd = s1, Speed = sp, OutStart = t };
            plan.Segs.Add(s); t = s.OutEnd;
        }
        Add(SegKind.Arrival, m0 - a, m0, 1.0);
        Add(SegKind.Map, m0, m1, mapSpeed);
        Add(SegKind.Reveal, m1, m1 + r, 1.0);
        plan.FootageEnd = t;
        plan.Hold = 0.6;               // petite respiration sur la dernière image avant le véhicule suivant
        plan.Total = t + plan.Hold;
        plan.ClipStarts.Add(0);
        return plan;
    }

    /// <summary>Position dans la vidéo finale d'un instant de la source (null s'il a été coupé).</summary>
    public static double? MapTime(Plan p, int clipIndex, double srcTime)
    {
        foreach (var s in p.Segs)
            if (s.ClipIndex == clipIndex && srcTime >= s.SrcStart && srcTime <= s.SrcEnd)
                return s.OutStart + (srcTime - s.SrcStart) / s.Speed;
        return null;
    }

    public static string Stamp(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Floor(seconds));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"m\:ss");
    }
}
