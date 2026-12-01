using System.Globalization;
using System.Text;

namespace GtaClipNamer;

public sealed class Vehicle
{
    public string Name = "";
    public string Make = "";
    public string Set = "";
    public string Type = "";
    public string ToCheck = "";
    internal string[] Keys = Array.Empty<string>();
    internal HashSet<string>[] KeyBigrams = Array.Empty<HashSet<string>>();

    public string Display => string.IsNullOrWhiteSpace(Make) ? Name : Make + " " + Name;
    public override string ToString() => string.IsNullOrWhiteSpace(Make) ? $"{Name}   ({Set})" : $"{Name}   — {Make}, {Set}";
}

public static class VehicleDb
{
    public static List<Vehicle> Parse(string csvText)
    {
        var list = new List<Vehicle>();
        var lines = csvText.TrimStart('﻿').Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line)) continue;
            var p = line.Split(';').Select(x => x.Trim().Trim('"')).ToArray();
            if (p.Length < 4 || p[0].Length == 0) continue;
            list.Add(new Vehicle
            {
                Name = p[0], Make = p[1], Set = p[2], Type = p[3],
                ToCheck = p.Length > 4 ? p[4] : ""
            });
        }
        return list;
    }
}

public sealed class FrameHit
{
    public Vehicle Vehicle = null!;
    public double Similarity;   // 1.0 = texte exact
    public bool Exact => Similarity >= 0.999;
}

/// <summary>Retrouve un véhicule de la base dans le texte lu (OCR) sur une image.</summary>
public sealed class Matcher
{
    private readonly List<Vehicle> _vehicles;
    public const double FuzzyThreshold = 0.82;

    public Matcher(IEnumerable<Vehicle> vehicles)
    {
        _vehicles = vehicles.ToList();
        foreach (var v in _vehicles)
        {
            v.Keys = new[] { Norm(v.Name), Norm(v.Make + " " + v.Name) }
                .Where(k => k.Length >= 5).Distinct().ToArray();
            v.KeyBigrams = v.Keys.Select(Bigrams).ToArray();
        }
    }

    /// <summary>Minuscules, sans accents ni espaces/ponctuation ; confusions OCR courantes unifiées.</summary>
    public static string Norm(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("&", " and ");
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c0 in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c0) == UnicodeCategory.NonSpacingMark) continue;
            char c = char.ToLowerInvariant(c0);
            switch (c)
            {
                case '0': c = 'o'; break;
                case '1': case 'i': case '|': case '!': c = 'l'; break;
            }
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    private static HashSet<string> Bigrams(string s)
    {
        var h = new HashSet<string>();
        for (int i = 0; i + 1 < s.Length; i++) h.Add(s.Substring(i, 2));
        return h;
    }

    /// <summary>Analyse les lignes de texte d'une image et renvoie le(s) meilleur(s) véhicule(s).</summary>
    public List<FrameHit> MatchFrame(IList<string> ocrLines)
    {
        var cands = new List<string>();
        var normLines = ocrLines.Select(Norm).Where(x => x.Length >= 3).ToList();
        cands.AddRange(normLines);
        for (int i = 0; i + 1 < normLines.Count; i++) cands.Add(normLines[i] + normLines[i + 1]); // nom sur 2 lignes
        cands.Add(string.Concat(normLines));
        var result = new List<FrameHit>();
        if (cands.Count == 0) return result;

        // 1) correspondance exacte : on garde la clé la plus longue (évite "Emerus" vs "Royal Ruby Emerus")
        int bestLen = 0;
        var exact = new List<Vehicle>();
        foreach (var v in _vehicles)
        {
            int len = 0;
            foreach (var k in v.Keys)
                if (k.Length > len && cands.Any(c => c.Contains(k, StringComparison.Ordinal))) len = k.Length;
            if (len == 0) continue;
            if (len > bestLen) { bestLen = len; exact.Clear(); }
            if (len == bestLen) exact.Add(v);
        }
        if (exact.Count > 0)
        {
            // si un nom trouvé est contenu dans un autre nom trouvé, garder le plus long
            foreach (var v in exact) result.Add(new FrameHit { Vehicle = v, Similarity = 1.0 });
            return result;
        }

        // 2) correspondance approximative (erreurs de lecture)
        Vehicle? best = null; double bestSim = 0;
        foreach (var c in normLines.Concat(cands.Skip(normLines.Count)).Distinct())
        {
            if (c.Length < 5) continue;
            var cb = Bigrams(c);
            foreach (var v in _vehicles)
            {
                for (int ki = 0; ki < v.Keys.Length; ki++)
                {
                    var k = v.Keys[ki];
                    var kb = v.KeyBigrams[ki];
                    if (kb.Count == 0) continue;
                    int common = 0;
                    foreach (var b in kb) if (cb.Contains(b)) common++;
                    if (common < kb.Count * 0.6) continue;           // pré-filtre rapide
                    double sim = BestWindowSimilarity(c, k);
                    if (sim > bestSim) { bestSim = sim; best = v; }
                }
            }
        }
        if (best != null && bestSim >= FuzzyThreshold)
            result.Add(new FrameHit { Vehicle = best, Similarity = bestSim });
        return result;
    }

    /// <summary>Similarité entre la clé et le meilleur morceau du texte de même longueur (±2).</summary>
    public static double BestWindowSimilarity(string text, string key)
    {
        if (text.Length <= key.Length + 2) return Similarity(text, key);
        double best = 0;
        for (int len = key.Length - 2; len <= key.Length + 2; len++)
        {
            if (len <= 0 || len > text.Length) continue;
            for (int start = 0; start + len <= text.Length; start++)
            {
                double s = Similarity(text.Substring(start, len), key);
                if (s > best) best = s;
            }
        }
        return best;
    }

    public static double Similarity(string a, string b)
    {
        int max = Math.Max(a.Length, b.Length);
        if (max == 0) return 1;
        return 1.0 - (double)Levenshtein(a, b) / max;
    }

    public static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}

/// <summary>Cumule les détections image par image pour un clip.</summary>
public sealed class ClipVote
{
    private readonly Dictionary<Vehicle, double> _score = new();
    private readonly Dictionary<Vehicle, int> _exactFrames = new();
    public int FramesRead;

    public void Add(List<FrameHit> hits)
    {
        FramesRead++;
        if (hits.Count == 0) return;
        double share = 1.0 / hits.Count;   // égalité entre plusieurs noms : vote partagé
        foreach (var h in hits)
        {
            double pts = (h.Exact ? 1.0 : 0.6 * h.Similarity) * share;
            _score[h.Vehicle] = _score.GetValueOrDefault(h.Vehicle) + pts;
            if (h.Exact && hits.Count == 1) _exactFrames[h.Vehicle] = _exactFrames.GetValueOrDefault(h.Vehicle) + 1;
        }
    }

    /// <summary>Assez de preuves pour arrêter de lire le clip.</summary>
    public bool Decisive => _exactFrames.Values.Any(n => n >= 3);

    public (Vehicle? vehicle, bool sure, string detail) Result()
    {
        if (_score.Count == 0) return (null, false, "aucun nom reconnu");
        var ordered = _score.OrderByDescending(kv => kv.Value).ToList();
        var best = ordered[0];
        double second = ordered.Count > 1 ? ordered[1].Value : 0;
        int exactN = _exactFrames.GetValueOrDefault(best.Key);
        bool sure = exactN >= 1 && second <= best.Value * 0.5;
        string detail = $"{exactN} image(s) avec le nom exact, score {best.Value:0.0}"
                        + (ordered.Count > 1 ? $" — 2e : {ordered[1].Key.Display} ({second:0.0})" : "");
        return (best.Key, sure, detail);
    }
}
