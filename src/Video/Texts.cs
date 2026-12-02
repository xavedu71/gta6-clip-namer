namespace GtaClipNamer;

public enum Lang { En, Fr }

/// <summary>Textes des vidéos (incrustations, voix off, descriptions) en anglais et en français.</summary>
public sealed class Txt
{
    public Lang Lang { get; private init; }
    public string Suffix => Lang == Lang.Fr ? "FR" : "EN";

    // ---- incrustations : short
    public string WhereToFind = "", LocationOnMap = "", OneMoreLook = "", FollowMarker = "", HereItIs = "", OneMoreTime = "";
    public string Follow = "", In = "", Set = "";
    public Func<int, string> ForAllStandout = _ => "";
    // ---- incrustations : YouTube
    public string GtaStandout = "", MapPlusSpot = "", Subscribe = "", ShortForEach = "";
    public Func<int, string> AllNIn = _ => "";
    public Func<int, string> ForEveryRegion = _ => "";
    public Func<int, string> ThumbAll = _ => "";

    public static readonly Txt En = new()
    {
        Lang = Lang.En,
        WhereToFind = "WHERE TO FIND THE", LocationOnMap = "LOCATION ON THE MAP", OneMoreLook = "ONE MORE LOOK AT THE MAP",
        FollowMarker = "It's right under the marker", HereItIs = "HERE IT IS!", OneMoreTime = "ONE MORE TIME",
        Follow = "FOLLOW", In = "IN", Set = "SET",
        ForAllStandout = n => $"FOR ALL {n} STANDOUT VEHICLES",
        GtaStandout = "GTA 6  •  STANDOUT VEHICLES", MapPlusSpot = "Map location + exact spot for every vehicle",
        Subscribe = "SUBSCRIBE", ShortForEach = "A Short for each vehicle on the channel",
        AllNIn = n => $"ALL {n} IN",
        ForEveryRegion = n => $"FOR EVERY REGION OF LEONIDA  •  ALL {n} STANDOUT VEHICLES",
        ThumbAll = n => $"ALL {n} STANDOUT VEHICLES",
    };

    public static readonly Txt Fr = new()
    {
        Lang = Lang.Fr,
        WhereToFind = "OÙ TROUVER", LocationOnMap = "POSITION SUR LA CARTE", OneMoreLook = "ENCORE UNE FOIS LA CARTE",
        FollowMarker = "C'est pile sous le repère", HereItIs = "LE VOILÀ !", OneMoreTime = "ENCORE UNE FOIS",
        Follow = "ABONNE-TOI", In = "À", Set = "SET",
        ForAllStandout = n => $"POUR LES {n} VÉHICULES UNIQUES",
        GtaStandout = "GTA 6  •  VÉHICULES UNIQUES", MapPlusSpot = "La position sur la carte + l'endroit exact de chaque véhicule",
        Subscribe = "ABONNE-TOI", ShortForEach = "Un Short pour chaque véhicule sur la chaîne",
        AllNIn = n => $"LES {n} VÉHICULES DE",
        ForEveryRegion = n => $"TOUTES LES RÉGIONS DE LEONIDA  •  LES {n} VÉHICULES UNIQUES",
        ThumbAll = n => $"LES {n} VÉHICULES UNIQUES",
    };

    public static Txt Of(Lang l) => l == Lang.Fr ? Fr : En;

    /// <summary>Indice à afficher / dire dans cette langue.</summary>
    public string HintOf(VideoClip c, bool forVoice)
    {
        if (Lang == Lang.Fr)
            return !string.IsNullOrWhiteSpace(c.HintFr) ? c.HintFr.Trim() : forVoice ? "" : c.Hint.Trim();
        return c.Hint.Trim();
    }

    // ================================================================== voix off
    static bool Feminine(Vehicle v) => v.Type switch
    {
        "Bicycle" or "Boat" or "Personal Watercraft" or "Plane" or "Helicopter" or "Scooter" or "Quad Bike" => false,
        _ => true,   // voiture, moto
    };

    public static string ArticleFr(Vehicle v) => Article(v);

    static string Article(Vehicle v) => v.Type switch
    {
        "Plane" or "Helicopter" => "l'",
        _ => Feminine(v) ? "la " : "le ",
    };

    /// <summary>Phrase d'accroche (début du short / du chapitre).</summary>
    public string SayHook(Vehicle v) => Lang == Lang.Fr
        ? $"Tu cherches {Article(v)}{v.Display} ? Je te montre où {(Feminine(v) ? "la" : "le")} trouver."
        : $"Looking for the {v.Display}? Here's exactly where to find it.";

    public string SayMap(string region) => Lang == Lang.Fr
        ? (string.IsNullOrWhiteSpace(region) ? "" : $"Direction {region}. ") + "Sur la carte, c'est pile sous le repère."
        : (string.IsNullOrWhiteSpace(region) ? "" : $"Head to {region}. ") + "On the map, it's right under the marker.";

    public string SayReveal(Vehicle v, string hint)
    {
        string head = Lang == Lang.Fr ? (Feminine(v) ? "Et la voilà !" : "Et le voilà !") : "And here it is!";
        return string.IsNullOrWhiteSpace(hint) ? head : head + " " + hint.TrimEnd('.') + ".";
    }

    // ---- variantes (sans IA) : pour ne pas répéter la même phrase à chaque véhicule
    public IReadOnlyList<string> HookVariants(Vehicle v) => Lang == Lang.Fr
        ? new[]
        {
            $"Tu cherches {Article(v)}{v.Display} ? Je te montre où {(Feminine(v) ? "la" : "le")} trouver.",
            $"{Cap(Article(v))}{v.Display}, véhicule unique de GTA 6. Voilà où elle se cache.".Replace("elle se cache", Feminine(v) ? "elle se cache" : "il se cache"),
            $"Pas besoin de chercher des heures : {Article(v)}{v.Display}, c'est par ici.",
            $"Direction {Article(v)}{v.Display}. Suis-moi, c'est rapide.",
            $"Celle-là, peu de gens savent où elle est : {Article(v)}{v.Display}.".Replace("Celle-là", Feminine(v) ? "Celle-là" : "Celui-là").Replace("où elle est", Feminine(v) ? "où elle est" : "où il est"),
        }
        : new[]
        {
            $"Looking for the {v.Display}? Here's exactly where to find it.",
            $"The {v.Display}. One of GTA 6's standout vehicles, and here's where it hides.",
            $"Don't waste hours searching for the {v.Display}. It's right here.",
            $"Want the {v.Display}? Follow me, this is quick.",
            $"Most players walk right past the {v.Display}. Not you.",
        };

    public IReadOnlyList<string> ChapterVariants(Vehicle v, int n) => Lang == Lang.Fr
        ? new[]
        {
            $"Numéro {n} : {Article(v)}{v.Display}.",
            $"On passe {(n == 1 ? "au premier" : $"au numéro {n}")} : {Article(v)}{v.Display}.",
            $"Ensuite, {Article(v)}{v.Display}.",
            $"{Cap(Article(v))}{v.Display}, maintenant.",
            $"Au tour de {Article(v)}{v.Display}.".Replace("de le ", "du ").Replace("de les ", "des "),
        }
        : new[]
        {
            $"Number {n}: the {v.Display}.",
            $"Next up, the {v.Display}.",
            $"Now for the {v.Display}.",
            $"Moving on to the {v.Display}.",
            $"Here comes the {v.Display}.",
        };

    public IReadOnlyList<string> MapVariants(string region) => Lang == Lang.Fr
        ? new[]
        {
            (string.IsNullOrWhiteSpace(region) ? "" : $"Direction {region}. ") + "Sur la carte, c'est pile sous le repère.",
            "Ouvre ta carte : c'est exactement là où pointe la flèche.",
            (string.IsNullOrWhiteSpace(region) ? "Regarde bien la carte" : $"On est à {region}") + ", juste sous le repère.",
            "Le repère te montre l'endroit précis, zoome dessus.",
        }
        : new[]
        {
            (string.IsNullOrWhiteSpace(region) ? "" : $"Head to {region}. ") + "On the map, it's right under the marker.",
            "Open your map: it's exactly where the arrow points.",
            (string.IsNullOrWhiteSpace(region) ? "Check the map" : $"We're in {region}") + ", right under the marker.",
            "The marker shows the exact spot, zoom right in.",
        };

    public string SayReveal(Vehicle v, string hint, int seed)
    {
        string[] heads = Lang == Lang.Fr
            ? (Feminine(v) ? new[] { "Et la voilà !", "La voici.", "Et voilà, elle est là.", "Bingo, la voilà." } : new[] { "Et le voilà !", "Le voici.", "Et voilà, il est là.", "Bingo, le voilà." })
            : new[] { "And here it is!", "There it is.", "And there she is.", "Found it." };
        string head = heads[((seed % heads.Length) + heads.Length) % heads.Length];
        return string.IsNullOrWhiteSpace(hint) ? head : head + " " + hint.TrimEnd('.') + ".";
    }

    public IReadOnlyList<string> OutroVariants(int total) => Lang == Lang.Fr
        ? new[]
        {
            $"Abonne-toi pour découvrir les {total} véhicules uniques de GTA 6 !",
            $"Il en reste plein d'autres : abonne-toi pour les {total} véhicules uniques.",
            "Abonne-toi, le prochain véhicule arrive très vite.",
            $"Objectif : les {total} véhicules uniques. Abonne-toi pour ne rien rater.",
        }
        : new[]
        {
            $"Follow for all {total} standout vehicles in GTA 6!",
            $"Plenty more to find. Follow for all {total} standout vehicles.",
            "Follow, the next one drops soon.",
            $"The goal: all {total} standout vehicles. Follow so you don't miss one.",
        };

    static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    public string SayOutro(int total) => Lang == Lang.Fr
        ? $"Abonne-toi pour découvrir les {total} véhicules uniques de GTA 6 !"
        : $"Follow for all {total} standout vehicles in GTA 6!";

    public string SayChapter(Vehicle v, int number) => Lang == Lang.Fr
        ? $"Numéro {number} : {Article(v)}{v.Display}."
        : $"Number {number}: the {v.Display}.";

    public string SayMapShort() => Lang == Lang.Fr ? "Sur la carte, c'est pile sous le repère." : "On the map, it's right under the marker.";

    public string SayIntro(string region, int count) => Lang == Lang.Fr
        ? $"Voici les {count} véhicules uniques de {region}, dans GTA 6. C'est parti !"
        : $"Here are all {count} standout vehicles in {region}, in GTA 6. Let's go!";

    public string SayYouTubeOutro() => Lang == Lang.Fr
        ? "Abonne-toi pour toutes les autres régions de Leonida !"
        : "Subscribe for every other region of Leonida!";
}
