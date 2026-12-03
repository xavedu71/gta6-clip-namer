using System.Globalization;
using System.Text;

namespace GtaClipNamer;

/// <summary>Résultat de la reconnaissance d'un élément de la base Leonida sur une image.</summary>
public sealed record CatalogMatch(CatalogEntry? Entry, double Confidence, string Why, bool Learned);

/// <summary>L'IA regarde une capture et cherche ce qu'elle montre dans la base Leonida (hors véhicules).</summary>
public static class CatalogVision
{
    const string SystemPrompt =
        "Tu es expert de GTA VI (État de Leonida). On te montre une capture du jeu et une liste d'éléments connus " +
        "(easter eggs, animaux, lieux et monuments, personnages, collectibles, activités). Tu dis quel élément est le sujet principal de l'image. " +
        "Si c'est clairement un élément du jeu absent de la liste, tu peux le nommer (nouvel élément). Si tu n'es pas sûr, confiance basse.";

    public static async Task<CatalogMatch> IdentifyAsync(IVisionAi ai, byte[] jpeg, LeonidaCatalog cat, CancellationToken ct)
    {
        var list = cat.VisualCandidates();
        var sb = new StringBuilder("Éléments connus (numéro | catégorie | nom | région) :\n");
        for (int i = 0; i < list.Count; i++) sb.Append(i + 1).Append(" | ").Append(list[i].Categorie).Append(" | ").Append(list[i].NomEn).Append(" | ").AppendLine(list[i].Region);
        sb.AppendLine();
        sb.AppendLine("Réponds en JSON : {\"index\": numéro (0 si absent ou si l'image ne montre rien de particulier), \"new_name\": \"nom anglais du jeu si nouvel élément, sinon vide\", " +
                      "\"category\": \"easter_eggs | animaux | monuments_lieux | personnages | collectibles | activites_events\", \"region\": \"région de Leonida si visible\", " +
                      "\"confidence\": 0 à 1, \"why\": \"indices visuels en 6 à 15 mots\"}");
        var node = AiFactory.ParseJson(await ai.AskAsync(SystemPrompt, sb.ToString(), new[] { jpeg }, true, ct));
        int.TryParse(node["index"]?.ToString(), out int idx);
        double.TryParse(node["confidence"]?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var conf);
        var why = node["why"]?.ToString() ?? "";
        if (idx >= 1 && idx <= list.Count) return new CatalogMatch(list[idx - 1], Math.Clamp(conf, 0, 1), why, false);
        var newName = node["new_name"]?.ToString()?.Trim() ?? "";
        var category = node["category"]?.ToString()?.Trim() ?? "";
        // nouvel élément : appris seulement si l'IA est sûre d'elle
        if (newName.Length >= 3 && conf >= 0.75 && LeonidaCatalog.Categories.Contains(category) && category != "vehicules")
        {
            var e = cat.Add(new CatalogEntry { Categorie = category, NomEn = newName, Region = node["region"]?.ToString()?.Trim() ?? "", IndiceFr = why }, learned: true);
            return new CatalogMatch(e, Math.Min(conf, 0.79), why, true);   // appris = « à vérifier »
        }
        return new CatalogMatch(null, conf, why, false);
    }
}
