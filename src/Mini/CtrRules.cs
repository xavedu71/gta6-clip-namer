namespace GtaClipNamer;

/// <summary>Règles du CTR-Optimizer (indépendantes de l'interface, testées).</summary>
public static class CtrRules
{
    static readonly HashSet<string> Stop = new() { "le", "la", "les", "un", "une", "des", "de", "du", "et", "a", "au", "en", "dans", "ce", "the", "of", "and", "in", "on", "to", "gta", "6", "vl", "vi" };

    /// <summary>Texte de miniature : majuscules, au plus N mots, et jamais un mot important du titre (règle anti-redondance).</summary>
    public static string ThumbText(string text, string title, int maxWords)
    {
        var titleWords = Matcher.Tokens(title).Where(w => w.Length > 2 && !Stop.Contains(w)).ToHashSet();
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Where(w => { var n = Matcher.Norm(w); return n.Length > 0 && (!titleWords.Contains(n) || Stop.Contains(n)); })
                        .Take(Math.Max(0, maxWords)).Select(w => w.ToUpperInvariant()).ToList();
        if (words.All(w => Stop.Contains(Matcher.Norm(w)))) return "";   // que des petits mots : pas de texte
        return string.Join(' ', words);
    }
}
