using System.Globalization;
using System.Text;

namespace GtaClipNamer;

public sealed class Vehicle
{
    public string Name = "";
    public string Make = "";
    public string Set = "";
    public string Type = "";
    public string TypeFr = "";
    public string ToCheck = "";
    /// <summary>Fiche de la base Leonida (easter egg, animal, lieu…) vue comme un véhicule pour le renommage ; vide pour un vrai véhicule.</summary>
    public string Category = "";
    public string Region = "";
    internal string[] Keys = Array.Empty<string>();
    internal HashSet<string>[] KeyBigrams = Array.Empty<HashSet<string>>();
    internal string[] Words = Array.Empty<string>();
    internal string Model = "";                       // dernier mot du nom = modèle de base (BMX, Erode, Mallard…)
    internal string[] MakeWords = Array.Empty<string>();

    /// <summary>Marque + nom, en anglais comme dans le jeu (ex. "Willard Thirsty Grouse").</summary>
    public string Display => string.IsNullOrWhiteSpace(Make) ? Name : Make + " " + Name;
    public string TypeEn => string.IsNullOrWhiteSpace(Type) ? "Unknown" : Type;
    /// <summary>"Sedan (Berline)"</summary>
    public string TypeBoth => string.IsNullOrWhiteSpace(TypeFr) || TypeFr.Equals(TypeEn, StringComparison.OrdinalIgnoreCase)
        ? TypeEn : $"{TypeEn} ({TypeFr})";

    /// <summary>Texte de la liste de recherche : commence par le nom pour l'auto-complétion.</summary>
    public override string ToString()
        => $"{Name}   —   {(string.IsNullOrWhiteSpace(Make) ? "" : Make + " · ")}{Set} · {TypeBoth}";
}

public static class VehicleDb
{
    /// <summary>Lit le CSV (Nom;Marque;Set;Type;TypeFR;AVerifier). Accepte aussi l'ancien format sans TypeFR.</summary>
    public static List<Vehicle> Parse(string csvText)
    {
        var list = new List<Vehicle>();
        var lines = csvText.TrimStart('﻿').Split('\n');
        if (lines.Length == 0) return list;
        var header = lines[0].TrimEnd('\r').Split(';').Select(h => h.Trim().Trim('"').ToLowerInvariant()).ToList();
        int Col(string n, int def) { int i = header.IndexOf(n); return i >= 0 ? i : def; }
        int cNom = Col("nom", 0), cMarque = Col("marque", 1), cSet = Col("set", 2), cType = Col("type", 3),
            cTypeFr = Col("typefr", -1), cCheck = Col("averifier", -1);
        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line)) continue;
            var p = line.Split(';').Select(x => x.Trim().Trim('"')).ToArray();
            string Get(int c) => c >= 0 && c < p.Length ? p[c] : "";
            if (Get(cNom).Length == 0) continue;
            list.Add(new Vehicle
            {
                Name = Get(cNom), Make = Get(cMarque), Set = Get(cSet), Type = Get(cType),
                TypeFr = Get(cTypeFr), ToCheck = Get(cCheck)
            });
        }
        return list;
    }

    public static bool IsCurrentFormat(string csvText)
        => csvText.TrimStart('﻿').Split('\n')[0].ToLowerInvariant().Contains("typefr");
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
    public const double FuzzyThreshold = 0.80;
    public const double WordThreshold = 0.78;   // un mot est "lu" s'il ressemble à 78 % ou plus
    static readonly HashSet<string> StopWords = new() { "the", "and", "of", "de", "des", "les", "la", "le" };
    // mots trop courants pour désigner un modèle à eux seuls
    static readonly HashSet<string> GenericWords = new() { "car", "kit", "bike", "boat", "plane", "set", "new", "one" };

    public IReadOnlyList<Vehicle> Vehicles => _vehicles;

    public Matcher(IEnumerable<Vehicle> vehicles)
    {
        _vehicles = vehicles.ToList();
        foreach (var v in _vehicles)
        {
            v.Keys = new[] { Norm(v.Name), Norm(v.Make + " " + v.Name) }
                .Where(k => k.Length >= 5).Distinct().ToArray();
            v.KeyBigrams = v.Keys.Select(Bigrams).ToArray();
            v.Words = Tokens(v.Name).Where(w => w.Length >= 3 && !StopWords.Contains(w)).Distinct().ToArray();
            var last = Tokens(v.Name).LastOrDefault() ?? "";
            v.Model = last.Length >= 3 && last.Any(char.IsLetter) && !GenericWords.Contains(last) ? last : "";
            v.MakeWords = Tokens(v.Make).Where(w => w.Length >= 3).ToArray();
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

    /// <summary>Découpe en mots normalisés ("Andrew Node's" -> andrew, nodes).</summary>
    public static IEnumerable<string> Tokens(string? s)
    {
        if (string.IsNullOrEmpty(s)) yield break;
        s = s.Replace("&", " and ").Replace("'", "").Replace("’", "");
        foreach (var raw in s.Split(new[] { ' ', '\t', '-', '_', '/', ',', '.', ':', ';', '(', ')', '[', ']', '"', '|' },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            var n = Norm(raw);
            if (n.Length > 0) yield return n;
        }
    }

    private static HashSet<string> Bigrams(string s)
    {
        var h = new HashSet<string>();
        for (int i = 0; i + 1 < s.Length; i++) h.Add(s.Substring(i, 2));
        return h;
    }

    /// <summary>Nom complet retrouvé (exact ou presque) dans le texte d'une image.</summary>
    public List<FrameHit> MatchFrame(IList<string> ocrLines)
    {
        var cands = new List<string>();
        var normLines = ocrLines.Select(Norm).Where(x => x.Length >= 3).ToList();
        cands.AddRange(normLines);
        for (int i = 0; i + 1 < normLines.Count; i++) cands.Add(normLines[i] + normLines[i + 1]); // nom sur 2 lignes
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
            foreach (var v in exact) result.Add(new FrameHit { Vehicle = v, Similarity = 1.0 });
            return result;
        }

        // 2) correspondance approximative du nom complet (erreurs de lecture)
        Vehicle? best = null; double bestSim = 0;
        foreach (var c in cands.Distinct())
        {
            if (c.Length < 5 || c.Length > 80) continue;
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
                    if (common < kb.Count * 0.55) continue;           // pré-filtre rapide
                    double sim = BestWindowSimilarity(c, k);
                    if (sim > bestSim) { bestSim = sim; best = v; }
                }
            }
        }
        if (best != null && bestSim >= FuzzyThreshold)
            result.Add(new FrameHit { Vehicle = best, Similarity = bestSim });
        return result;
    }

    /// <summary>
    /// Score mot par mot : part des mots du nom du véhicule retrouvés n'importe où dans le texte
    /// (dans le désordre, sur plusieurs lignes, avec erreurs de lecture). 1.0 = tous les mots lus.
    /// </summary>
    public Dictionary<Vehicle, double> WordScores(IList<string> ocrLines)
    {
        var toks = new HashSet<string>();
        var shortToks = new HashSet<string>();   // mots des lignes courtes (étiquette de nom de véhicule)
        foreach (var line in ocrLines)
        {
            var t = Tokens(line).ToList();
            if (t.Count is > 0 and <= 4) foreach (var x in t) shortToks.Add(x);
            foreach (var x in t) if (x.Length >= 2) toks.Add(x);
            for (int i = 0; i + 1 < t.Count; i++) toks.Add(t[i] + t[i + 1]);   // mot coupé en deux par l'OCR
        }
        var res = new Dictionary<Vehicle, double>();
        if (toks.Count == 0) return res;
        var wordCache = new Dictionary<string, double>();
        foreach (var v in _vehicles)
        {
            if (v.Words.Length == 0) continue;
            double total = 0, got = 0;
            foreach (var w in v.Words)
            {
                total += w.Length;
                if (!wordCache.TryGetValue(w, out var s)) { s = BestWordSim(w, toks); wordCache[w] = s; }
                if (s >= WordThreshold) got += w.Length * s;
            }
            double score = got / total;
            // Le jeu n'affiche parfois que le modèle de base (« Tuff BMX », « Erode ») : on propose
            // alors les véhicules uniques de ce modèle, sans être sûr (l'utilisateur choisit).
            if (v.Model.Length > 0 && shortToks.Contains(v.Model))
            {
                bool make = v.MakeWords.Length > 0 && v.MakeWords.All(shortToks.Contains);
                score = Math.Max(score, make ? 0.68 : 0.62);
            }
            if (score >= 0.45) res[v] = score;
        }
        return res;
    }

    private static double BestWordSim(string w, HashSet<string> toks)
    {
        double best = 0;
        foreach (var t in toks)
        {
            if (t == w) return 1;
            if (t.Length > w.Length && w.Length >= 4 && t.Contains(w, StringComparison.Ordinal)) { best = Math.Max(best, 0.95); continue; }
            if (Math.Abs(t.Length - w.Length) > Math.Max(2, w.Length / 3)) continue;
            double s = Similarity(t, w);
            if (s > best) best = s;
        }
        return best;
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

public sealed class ClipResult
{
    public Vehicle? Vehicle;
    public bool Sure;
    public string Detail = "";
    public List<Vehicle> Suggestions = new();
}

/// <summary>Cumule les détections image par image pour un clip (ou zone par zone pour une capture).</summary>
public sealed class ClipVote
{
    private readonly Dictionary<Vehicle, double> _score = new();
    private readonly Dictionary<Vehicle, int> _exactFrames = new();
    private readonly Dictionary<Vehicle, double> _wordMax = new();
    private readonly Dictionary<Vehicle, int> _wordFrames = new();
    public int FramesRead;

    public void Add(List<FrameHit> hits, Dictionary<Vehicle, double>? words = null)
    {
        FramesRead++;
        if (hits.Count > 0)
        {
            double share = 1.0 / hits.Count;   // égalité entre plusieurs noms : vote partagé
            foreach (var h in hits)
            {
                double pts = (h.Exact ? 1.0 : 0.6 * h.Similarity) * share;
                _score[h.Vehicle] = _score.GetValueOrDefault(h.Vehicle) + pts;
                if (h.Exact && hits.Count == 1) _exactFrames[h.Vehicle] = _exactFrames.GetValueOrDefault(h.Vehicle) + 1;
            }
        }
        if (words != null)
            foreach (var (v, s) in words)
            {
                if (s > _wordMax.GetValueOrDefault(v)) _wordMax[v] = s;
                if (s >= 0.75) _wordFrames[v] = _wordFrames.GetValueOrDefault(v) + 1;
            }
    }

    /// <summary>Assez de preuves pour arrêter de lire le clip.</summary>
    public bool Decisive => _exactFrames.Values.Any(n => n >= 3);

    /// <summary>Classement global : nom complet lu > mots lus (score) > nombre d'images.</summary>
    private double Rank(Vehicle v)
        => 10 * _score.GetValueOrDefault(v) + 3 * _wordMax.GetValueOrDefault(v) + 0.2 * Math.Min(5, _wordFrames.GetValueOrDefault(v));

    public ClipResult Result()
    {
        var all = _score.Keys.Union(_wordMax.Keys).Distinct()
            .OrderByDescending(Rank).ThenBy(v => v.Name.Length).ToList();
        var res = new ClipResult { Suggestions = all.Take(5).ToList() };
        if (all.Count == 0) { res.Detail = "Aucun nom de véhicule reconnu dans le texte lu."; return res; }

        var best = all[0];
        var second = all.Count > 1 ? all[1] : null;
        int exactN = _exactFrames.GetValueOrDefault(best);
        double w1 = _wordMax.GetValueOrDefault(best), w2 = second == null ? 0 : _wordMax.GetValueOrDefault(second);

        if (_score.ContainsKey(best))
        {
            double s1 = _score[best], s2 = second == null ? 0 : _score.GetValueOrDefault(second);
            res.Sure = exactN >= 1 && s2 <= s1 * 0.5;
            res.Vehicle = best;
            res.Detail = exactN > 0 ? $"Nom complet lu sur {exactN} image(s)." : "Nom lu avec quelques erreurs.";
        }
        else if (w1 >= 0.6)
        {
            res.Vehicle = best;
            res.Sure = w1 >= 0.97 && _wordFrames.GetValueOrDefault(best) >= 2 && w1 - w2 >= 0.25;
            res.Detail = $"Mots du nom retrouvés à {w1:P0}.";
        }
        else
        {
            res.Detail = "Nom pas lu clairement : voici les véhicules les plus proches.";
        }
        return res;
    }
}
