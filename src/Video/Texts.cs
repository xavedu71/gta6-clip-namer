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
