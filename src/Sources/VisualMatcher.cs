using System.Globalization;
using System.Text;

namespace GtaClipNamer;

/// <summary>Résultat d'une reconnaissance visuelle de véhicule.</summary>
public sealed record VisualMatch(Vehicle? Vehicle, double Confidence, string Why, List<Vehicle> Alternatives);

/// <summary>
/// Reconnaissance d'un véhicule sur une capture d'écran SANS texte du jeu : l'IA regarde la carrosserie, la calandre,
/// les feux, la peinture et la catégorie, et choisit dans la base data/vehicules.csv. Le résultat est relié à la base
/// par <see cref="Matcher"/> (nom tolérant aux fautes).
/// </summary>
public static class VisualMatcher
{
    const string SystemPrompt =
        "Tu es expert des véhicules de GTA VI (Leonida). On te montre une capture d'écran du jeu et la liste exacte des véhicules uniques possibles. " +
        "Tu identifies le véhicule principal visible en regardant la carrosserie, la calandre, les feux, les jantes, la peinture / livrée et la catégorie " +
        "(voiture, moto, vélo, bateau, avion, hélicoptère…). Plusieurs véhicules uniques peuvent être le même modèle avec une peinture différente : " +
        "la livrée et les détails décident. Si tu n'es pas sûr, dis-le avec une confiance basse. Tu ne choisis QUE dans la liste.";

    /// <summary>Liste numérotée envoyée à l'IA (« 12 | Willard Thirsty Grouse | Demolition Derby | Sedan »).</summary>
    public static string Catalog(IList<Vehicle> vehicles)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < vehicles.Count; i++)
            sb.Append(i + 1).Append(" | ").Append(vehicles[i].Display).Append(" | ").Append(vehicles[i].Set).Append(" | ").AppendLine(vehicles[i].TypeEn);
        return sb.ToString();
    }

    public static async Task<VisualMatch> IdentifyAsync(IVisionAi ai, byte[] jpeg, IList<Vehicle> vehicles, CancellationToken ct, string? hint = null)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine("Véhicules possibles (numéro | marque et nom | set | type) :");
        prompt.Append(Catalog(vehicles));
        if (!string.IsNullOrWhiteSpace(hint)) prompt.AppendLine($"Indice : {hint}");
        prompt.AppendLine();
        prompt.AppendLine("Réponds en JSON : {\"index\": numéro du véhicule (0 si aucun), \"name\": \"marque et nom exacts\", \"confidence\": 0 à 1, " +
                          "\"why\": \"indices visuels en 6 à 15 mots\", \"others\": [numéros de 0 à 3 autres candidats plausibles]}");
        var node = AiFactory.ParseJson(await ai.AskAsync(SystemPrompt, prompt.ToString(), new[] { jpeg }, true, ct));
        return Resolve(node, vehicles);
    }

    /// <summary>Relie la réponse de l'IA à la base : par numéro, sinon par le nom (tolérant aux fautes).</summary>
    public static VisualMatch Resolve(System.Text.Json.Nodes.JsonNode node, IList<Vehicle> vehicles)
    {
        int.TryParse(node["index"]?.ToString(), out int idx);
        double.TryParse(node["confidence"]?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var conf);
        var name = node["name"]?.ToString() ?? "";
        Vehicle? v = idx >= 1 && idx <= vehicles.Count ? vehicles[idx - 1] : null;
        // le numéro ne correspond pas au nom donné : le nom fait foi
        if (name.Length > 0 && (v == null || Matcher.Similarity(Matcher.Norm(v.Display), Matcher.Norm(name)) < 0.6))
        {
            var byName = vehicles.Select(x => (x, s: Matcher.Similarity(Matcher.Norm(x.Display), Matcher.Norm(name))))
                                 .OrderByDescending(x => x.s).FirstOrDefault();
            if (byName.x != null && byName.s >= 0.75) v = byName.x;
            else if (v != null && Matcher.Similarity(Matcher.Norm(v.Display), Matcher.Norm(name)) < 0.6) { conf = Math.Min(conf, 0.4); }
        }
        var others = new List<Vehicle>();
        foreach (var o in node["others"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if (int.TryParse(o?.ToString(), out var k) && k >= 1 && k <= vehicles.Count && vehicles[k - 1] != v) others.Add(vehicles[k - 1]);
        return new VisualMatch(v, Math.Clamp(conf, 0, 1), node["why"]?.ToString() ?? "", others);
    }
}
