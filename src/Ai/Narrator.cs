using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>Texte de la voix off d'un clip, par moment (accroche, carte, véhicule…), dans une ou deux langues.</summary>
public sealed class ClipScript
{
    public string LocationEn { get; set; } = "";
    public string LocationFr { get; set; } = "";
    public Dictionary<string, string> En { get; set; } = new();
    public Dictionary<string, string> Fr { get; set; } = new();
    public bool FromAi { get; set; }

    public string Line(Lang l, string moment) => (l == Lang.Fr ? Fr : En).TryGetValue(moment, out var s) ? s.Trim() : "";
    public string Location(Lang l) => l == Lang.Fr ? LocationFr : LocationEn;
}

/// <summary>Durées (secondes) des moments d'un clip dans la vidéo finale : elles fixent la longueur des phrases.</summary>
public sealed record MomentTimes(double Hook, double Map, double Reveal);

/// <summary>
/// Écrit la voix off comme un humain : l'IA regarde des images du clip (arrivée, carte, véhicule) et
/// décrit ce qu'on voit au moment où on le voit, en variant les tournures d'un véhicule à l'autre.
/// Sans IA : banques de phrases variées, jamais deux fois la même d'affilée.
/// </summary>
public sealed class Narrator
{
    readonly IVisionAi? _ai;
    readonly Ffmpeg _ff;
    public Narrator(IVisionAi? ai, Ffmpeg ff) { _ai = ai; _ff = ff; }

    public bool HasAi => _ai != null;

    /// <summary>Dernier souci avec l'IA (la vidéo est quand même faite avec les phrases intégrées).</summary>
    public string? LastWarning { get; private set; }

    // vitesse de parole moyenne des voix (mots / seconde) : sert à ne pas écrire des phrases trop longues
    public static double WordsPerSecond(Lang l) => l == Lang.Fr ? 2.25 : 2.45;

    public static int MaxWords(Lang l, double seconds, int min = 4) => Math.Max(min, (int)Math.Floor(seconds * WordsPerSecond(l) * 0.85));

    const string SystemPrompt =
        "Tu écris la voix off de vidéos YouTube et TikTok sur GTA 6 (GTA VI) qui montrent où trouver des véhicules uniques. " +
        "Tu parles comme un vrai créateur de contenu passionné : naturel, oral, chaleureux, jamais robotique. " +
        "Tu varies sans cesse : longueur des phrases, tournures, vocabulaire, rythme (parfois une question, parfois une exclamation, parfois une phrase courte et sèche). " +
        "Tu décris PRÉCISÉMENT ce qu'on voit sur les images au moment où on le voit (où est garé le véhicule : derrière une maison, sous un porche, dans une ruelle, au bord de l'eau…, avec des repères visuels : couleur d'un bâtiment, palmiers, enseigne, garage…). " +
        "Tu n'inventes rien qui ne soit pas visible ou donné. Pas d'emoji, pas de hashtag, pas de guillemets autour des phrases. " +
        "En français tu tutoies le spectateur et tu dis « GTA 6 ». En anglais tu dis \"GTA 6\".";

    /// <summary>Lieux connus de Leonida (base), pour que la voix off cite les vrais noms des quartiers et monuments.</summary>
    public static Func<string> PlaceHints { get; set; } = () => "";
    static string Sys() { var h = PlaceHints(); return h.Length > 0 ? SystemPrompt + " Lieux connus de Leonida (noms exacts) : " + h + "." : SystemPrompt; }

    static string Key(VideoClip c, Vehicle v, string mode, IEnumerable<Lang> langs, MomentTimes t, string provider, string series)
    {
        var raw = string.Join("|", c.Path, v.Display, c.Region, c.Hint, c.HintFr, c.MapStart.ToString("0.0"), c.MapEnd.ToString("0.0"), mode,
            string.Join(",", langs), t.Hook.ToString("0"), t.Map.ToString("0"), t.Reveal.ToString("0"), provider, series, "v2");
        return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(raw)))[..16];
    }

    /// <summary>Images clés du clip (petites JPEG) avec leur légende.</summary>
    async Task<(List<byte[]> images, List<string> labels)> KeyFramesAsync(VideoClip c, CancellationToken ct)
    {
        double revealLen = Math.Max(0.5, c.Duration - c.MapEnd);
        var shots = new List<(double t, string label)>
        {
            (Math.Max(0, c.MapStart * 0.5), "arrivée sur place, avant d'ouvrir la carte"),
            (c.MapStart + Math.Min(1.5, (c.MapEnd - c.MapStart) * 0.25), "carte du jeu (le curseur rond au centre = l'emplacement du véhicule)"),
            (Math.Max(c.MapStart, c.MapEnd - 1.0), "carte du jeu, zoomée sur l'emplacement"),
            (c.MapEnd + Math.Min(1.0, revealLen * 0.15), "retour au jeu : début de la présentation du véhicule"),
            (c.MapEnd + revealLen * 0.45, "le véhicule et ce qui l'entoure"),
            (c.MapEnd + revealLen * 0.85, "le véhicule, fin du clip"),
        };
        var tmp = Path.Combine(Path.GetTempPath(), "GtaClipNamer", "ai-frames");
        Directory.CreateDirectory(tmp);
        var imgs = new List<byte[]>(); var labels = new List<string>();
        foreach (var (t, label) in shots)
        {
            var f = Path.Combine(tmp, Guid.NewGuid().ToString("N") + ".jpg");
            await _ff.RunAsync(FfmpegCommands.ExtractFrame(c.Path, Math.Clamp(t, 0, Math.Max(0, c.Duration - 0.2)), f, 768), null, 0, ct);
            if (File.Exists(f)) { imgs.Add(await File.ReadAllBytesAsync(f, ct)); labels.Add(label); try { File.Delete(f); } catch { } }
        }
        return (imgs, labels);
    }

    /// <summary>
    /// Voix off d'un clip. mode = "short" (accroche, carte, véhicule, détail, fin) ou "youtube" (chapitre, carte, véhicule, détail).
    /// alreadyUsed = phrases déjà dites dans la vidéo (pour ne pas se répéter).
    /// </summary>
    /// <summary>Fil conducteur de toute la vidéo / du lot (ex. « chasse aux 12 véhicules du set Demolition Derby, région Vice City »).</summary>
    public string Series { get; set; } = "";

    /// <summary>Fil conducteur d'un lot de véhicules : même set, même région, ou chasse générale.</summary>
    public static string SeriesOf(IList<Vehicle> vehicles, IEnumerable<string?> regions)
    {
        if (vehicles.Count == 0) return "";
        var sets = vehicles.Select(v => v.Set).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
        var regs = regions.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct().ToList();
        var what = sets.Count == 1 ? $"chasse aux véhicules du set « {sets[0]} »" : "chasse aux véhicules uniques (logo jaune)";
        return $"{what}, {vehicles.Count} véhicule(s)" + (regs.Count == 1 ? $", région {regs[0]}" : regs.Count > 1 ? $", {regs.Count} régions" : "");
    }

    public async Task<ClipScript> ForClipAsync(VideoClip c, Vehicle v, string mode, MomentTimes t, IList<Lang> langs, int index, int count,
        IList<string> alreadyUsed, int totalVehicles, CancellationToken ct)
    {
        string provider = _ai?.Name ?? "none";
        string key = Key(c, v, mode, langs, t, provider, Series);
        if (_ai != null && c.AiScriptKey == key && !string.IsNullOrWhiteSpace(c.AiScript))
        {
            try { var cached = JsonSerializer.Deserialize<ClipScript>(c.AiScript); if (cached != null) return cached; } catch { }
        }
        if (_ai == null) return Fallback(c, v, mode, langs, index, totalVehicles);

        var (images, labels) = await KeyFramesAsync(c, ct);
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(Series)) sb.AppendLine($"Fil conducteur de la vidéo : {Series}.");
        sb.AppendLine($"Véhicule : {v.Display} (marque {v.Make}, modèle « {v.Name} ») — set « {v.Set} », type {v.TypeEn}.");
        if (!string.IsNullOrWhiteSpace(c.Region)) sb.AppendLine($"Région de la carte : {c.Region}.");
        if (!string.IsNullOrWhiteSpace(c.Hint)) sb.AppendLine($"Indice donné par le joueur (anglais) : {c.Hint}");
        if (!string.IsNullOrWhiteSpace(c.HintFr)) sb.AppendLine($"Indice donné par le joueur (français) : {c.HintFr}");
        if (mode == "youtube") sb.AppendLine($"C'est le véhicule n°{index + 1} sur {count} de la vidéo YouTube de la région.");
        else sb.AppendLine($"C'est un short vertical de 61 secondes (la chaîne veut montrer les {totalVehicles} véhicules uniques).");
        sb.AppendLine();
        sb.AppendLine("Images, dans l'ordre :");
        for (int i = 0; i < labels.Count; i++) sb.AppendLine($"Image {i + 1} : {labels[i]}");
        sb.AppendLine();
        sb.AppendLine("Écris une phrase de voix off pour chaque moment, dite PENDANT ce moment (la phrase doit coller à ce qu'on voit à cet instant) :");
        var moments = new List<(string id, string what, double sec)>();
        if (mode == "youtube")
        {
            moments.Add(("chapter", "titre du chapitre à l'écran : annonce le véhicule (nom exact) de façon chaque fois différente", t.Hook));
            moments.Add(("map", "la carte est ouverte : situe l'endroit (quartier, repères lisibles sur la carte, côte, autoroute…)", t.Map));
            moments.Add(("reveal", "retour au jeu : dis exactement où il est garé / caché, avec des repères visuels", Math.Min(t.Reveal * 0.45, 9)));
            moments.Add(("detail", "ce qu'il faut faire ensuite : comment l'atteindre ou le repérer (repère visible, indice), ou un détail sur le véhicule (optionnel)", Math.Min(t.Reveal * 0.4, 7)));
        }
        else
        {
            moments.Add(("hook", "accroche du short, première seconde : donne envie de rester (nom exact du véhicule)", t.Hook));
            moments.Add(("map", "la carte est ouverte : situe l'endroit (quartier, repères lisibles sur la carte…)", t.Map));
            moments.Add(("reveal", "retour au jeu : dis exactement où il est garé / caché, avec des repères visuels", Math.Min(t.Reveal * 0.45, 9)));
            moments.Add(("detail", "ce qu'il faut faire ensuite : comment l'atteindre ou le repérer (repère visible, indice), ou une astuce (optionnel)", Math.Min(t.Reveal * 0.35, 6)));
            moments.Add(("outro", $"fin : invite à s'abonner pour les {totalVehicles} véhicules uniques, formulé autrement que d'habitude", 3.2));
        }
        foreach (var l in langs)
        {
            sb.AppendLine(l == Lang.Fr ? "En FRANÇAIS (clé \"fr\") — nombre de mots MAXIMUM par moment :" : "In ENGLISH (key \"en\") — MAXIMUM words per moment:");
            foreach (var (id, what, sec) in moments) sb.AppendLine($"  - {id} ({what}) : {MaxWords(l, sec)} mots max");
        }
        if (alreadyUsed.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Phrases DÉJÀ dites dans cette vidéo : ne les répète pas et n'utilise pas les mêmes tournures ni les mêmes débuts de phrase :");
            foreach (var u in alreadyUsed.TakeLast(30)) sb.AppendLine("  • " + u);
        }
        sb.AppendLine();
        sb.AppendLine("Ajoute aussi \"location_en\" et \"location_fr\" : où se trouve le véhicule, en 4 à 9 mots, style indice à l'écran (ex. \"Under the carport behind the pink house\").");
        sb.AppendLine("Réponds en JSON : {\"location_en\":\"…\",\"location_fr\":\"…\"" + string.Concat(langs.Select(l => $",\"{(l == Lang.Fr ? "fr" : "en")}\":{{" + string.Join(",", moments.Select(m => $"\"{m.id}\":\"…\"")) + "}")) + "}");

        try
        {
            var answer = await _ai.AskAsync(Sys(), sb.ToString(), images, json: true, ct);
            var node = AiFactory.ParseJson(answer);
            var script = new ClipScript
            {
                FromAi = true,
                LocationEn = node["location_en"]?.GetValue<string>() ?? "",
                LocationFr = node["location_fr"]?.GetValue<string>() ?? "",
            };
            foreach (var l in langs)
            {
                var o = node[l == Lang.Fr ? "fr" : "en"] as JsonObject;
                if (o == null) continue;
                var dict = l == Lang.Fr ? script.Fr : script.En;
                foreach (var (id, _, sec) in moments)
                    dict[id] = Trim(o[id]?.GetValue<string>() ?? "", MaxWords(l, sec) + 3);
            }
            c.AiScript = JsonSerializer.Serialize(script);
            c.AiScriptKey = key;
            return script;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            LastWarning = ex.Message;
            // l'IA ne répond pas : on ne bloque pas la vidéo, on prend les phrases variées intégrées
            var fb = Fallback(c, v, mode, langs, index, totalVehicles);
            fb.FromAi = false;
            return fb;
        }
    }

    /// <summary>Phrases d'intro et de fin de la vidéo YouTube d'une région.</summary>
    public async Task<(string intro, string outro)> RegionEndsAsync(Lang lang, string region, IList<Vehicle> vehicles, CancellationToken ct)
    {
        var tx = Txt.Of(lang);
        if (_ai == null) return (tx.SayIntro(region, vehicles.Count), tx.SayYouTubeOutro());
        try
        {
            var p = $"Vidéo YouTube : les {vehicles.Count} véhicules uniques de la région {region} dans GTA 6 ({string.Join(", ", vehicles.Select(v => v.Display))}).\n" +
                    $"Écris en {(lang == Lang.Fr ? "français" : "anglais")} : \"intro\" (dite sur la carte titre de 5 s, {MaxWords(lang, 4.5)} mots max, donne envie de regarder jusqu'au bout) " +
                    $"et \"outro\" (fin de 6 s, {MaxWords(lang, 5)} mots max, invite à s'abonner pour les autres régions de Leonida). JSON : {{\"intro\":\"…\",\"outro\":\"…\"}}";
            var node = AiFactory.ParseJson(await _ai.AskAsync(Sys(), p, Array.Empty<byte[]>(), true, ct));
            return (Trim(node["intro"]?.GetValue<string>() ?? tx.SayIntro(region, vehicles.Count), MaxWords(lang, 4.5) + 3),
                    Trim(node["outro"]?.GetValue<string>() ?? tx.SayYouTubeOutro(), MaxWords(lang, 5) + 3));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { LastWarning = ex.Message; return (tx.SayIntro(region, vehicles.Count), tx.SayYouTubeOutro()); }
    }

    /// <summary>Coupe une phrase trop longue à la fin d'une phrase ou d'un mot (l'IA déborde parfois).</summary>
    public static string Trim(string s, int maxWords)
    {
        s = s.Trim().Trim('"', '«', '»').Trim();
        var words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length <= maxWords) return s;
        var cut = string.Join(' ', words.Take(maxWords));
        int end = cut.LastIndexOfAny(new[] { '.', '!', '?' });
        if (end > cut.Length / 2) return cut[..(end + 1)];
        int comma = cut.LastIndexOfAny(new[] { ',', ';', ':' });
        if (comma > cut.Length * 0.55) return cut[..comma] + ".";
        // pas de ponctuation : on enlève les petits mots qui laisseraient la phrase en suspens
        var small = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "la", "le", "les", "l'", "de", "du", "des", "un", "une", "et", "à", "au", "aux", "en", "sur", "sous", "derrière", "devant", "dans", "pour", "avec", "the", "a", "an", "of", "to", "and", "in", "on", "under", "behind", "at", "for", "with", "by" };
        var keep = cut.TrimEnd(',', ';', ':').Split(' ').ToList();
        while (keep.Count > 3 && small.Contains(keep[^1])) keep.RemoveAt(keep.Count - 1);
        return string.Join(' ', keep).TrimEnd(',', ';', ':') + ".";
    }

    // ================================================================== sans IA : phrases variées
    public static ClipScript Fallback(VideoClip c, Vehicle v, string mode, IList<Lang> langs, int index, int totalVehicles)
    {
        var s = new ClipScript { LocationEn = c.Hint.Trim(), LocationFr = c.HintFr.Trim() };
        foreach (var l in langs)
        {
            var tx = Txt.Of(l);
            var d = l == Lang.Fr ? s.Fr : s.En;
            int seed = index + (int)(Math.Abs((long)v.Display.GetHashCode()) % 7);
            if (mode == "youtube") d["chapter"] = Pick(tx.ChapterVariants(v, index + 1), seed);
            else d["hook"] = Pick(tx.HookVariants(v), seed);
            d["map"] = Pick(tx.MapVariants(c.Region), seed + 1);
            d["reveal"] = tx.SayReveal(v, tx.HintOf(c, true), seed + 2);
            d["detail"] = "";
            if (mode != "youtube") d["outro"] = Pick(tx.OutroVariants(totalVehicles), seed + 3);
        }
        return s;
    }

    static string Pick(IReadOnlyList<string> list, int seed) => list[((seed % list.Count) + list.Count) % list.Count];
}
