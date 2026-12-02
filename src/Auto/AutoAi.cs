using System.Text;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>Un passage placé dans la vidéo finale.</summary>
public sealed record PlacedSeg(RushSeg Seg, double OutStart, double OutDuration, double Speed, double Gamma);

/// <summary>
/// L'IA regarde le rush (une image par passage) pour noter l'intérêt de chaque passage et dire ce qui s'y passe,
/// puis écrit le titre, la description et la voix off du montage, phrase par phrase, au bon moment.
/// </summary>
public static class AutoAi
{
    const string SystemPrompt =
        "Tu es monteur vidéo et voix off d'une chaîne YouTube / TikTok de gameplay {GAME}. " +
        "Tu regardes des images du jeu et tu décris précisément ce qu'on voit (lieu, véhicule, action, météo, moment de la journée, ambiance). " +
        "Quand tu écris la voix off, tu parles comme un vrai créateur passionné : naturel, oral, varié (longueur des phrases, tournures, rythme), " +
        "jamais deux fois la même formule, et chaque phrase colle à ce qu'on voit à l'écran au moment où elle est dite. " +
        "Tu n'inventes rien qui ne soit pas visible. Pas d'emoji ni de hashtag dans la voix off. En français tu tutoies le spectateur.";

    static string Sys(string game) => SystemPrompt.Replace("{GAME}", game);
    static string T(double s) => TimeSpan.FromSeconds(Math.Max(0, s)).ToString(s >= 3600 ? @"h\:mm\:ss" : @"m\:ss");

    /// <summary>Note et décrit les passages (une image par passage, par paquets de 8).</summary>
    public static async Task AnnotateAsync(IVisionAi ai, Ffmpeg ff, Rush r, string game, IProgress<double>? progress, CancellationToken ct)
    {
        var cands = r.Segs.Where(s => s.Class is not (SegClass.Black or SegClass.Menu) && s.Duration >= 2).ToList();
        if (cands.Count > 72)   // rush très long : on garde les plus prometteurs, répartis sur toute la durée
        {
            var best = cands.OrderByDescending(s => s.Score).Take(48).ToHashSet();
            int stepN = Math.Max(1, cands.Count / 24);
            for (int i = 0; i < cands.Count; i += stepN) best.Add(cands[i]);
            cands = best.OrderBy(s => s.Start).ToList();
        }
        var tmp = Path.Combine(Path.GetTempPath(), "GtaClipNamer", "auto-frames");
        Directory.CreateDirectory(tmp);
        // 2 images par passage long (début / fin), 1 pour les courts : par paquets de 6 passages
        for (int b = 0; b < cands.Count; b += 6)
        {
            ct.ThrowIfCancellationRequested();
            var batch = cands.Skip(b).Take(6).ToList();
            var imgs = new List<byte[]>();
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(r.Goal))
                sb.AppendLine($"BUT DE CE RUSH (ce que le joueur veut montrer) : {r.Goal.Trim()}. Les passages qui servent ce but sont les plus importants ; le reste ne compte que s'il est spectaculaire ou drôle.");
            sb.AppendLine($"Rush de gameplay {game}. Passages à juger :");
            for (int i = 0; i < batch.Count; i++)
            {
                var s = batch[i];
                var times = s.Duration > 8 ? new[] { s.Start + s.Duration * 0.3, s.Start + s.Duration * 0.75 } : new[] { s.Mid };
                var labels = new List<string>();
                foreach (var t in times)
                {
                    var f = Path.Combine(tmp, Guid.NewGuid().ToString("N") + ".jpg");
                    await ff.RunAsync(FfmpegCommands.ExtractFrame(r.Path, t, f, 640), null, 0, ct);
                    if (!File.Exists(f)) continue;
                    imgs.Add(await File.ReadAllBytesAsync(f, ct)); try { File.Delete(f); } catch { }
                    labels.Add($"image {imgs.Count}");
                }
                sb.AppendLine($"Passage {i + 1} ({string.Join(" et ", labels)}) : de {T(s.Start)} à {T(s.End)}, {s.ClassLabel.ToLowerInvariant()}, son {(s.Loudness > -25 ? "fort" : "normal")}" +
                              (s.Events.Count > 0 ? $", texte du jeu à l'écran : « {string.Join(" » « ", s.Events)} »" : "") + ".");
            }
            sb.AppendLine();
            sb.AppendLine("Pour chaque passage : \"interest\" de 0 à 10 POUR UNE VIDÉO YOUTUBE MONTÉE. Barème : " +
                          "objet ramassé, récompense, découverte, secret / easter egg, arme obtenue, moment clé du but = 9-10 ; action spectaculaire, poursuite, crash, moment drôle = 7-9 ; " +
                          "recherche active de l'objectif, exploration utile = 5-7 ; TRAJET pour se rendre quelque part (taxi, conduite banale, marche), attente, menu, chargement = 0-2.");
            sb.AppendLine("\"key\" = true seulement si c'est un moment clé du but (ex. le joueur ramasse / obtient l'objet). \"en\" et \"fr\" = ce qu'on voit en 6 à 14 mots, précis (lieu, objet, action).");
            sb.AppendLine("JSON : {\"items\":[{\"i\":1,\"interest\":7,\"key\":false,\"en\":\"…\",\"fr\":\"…\"}, …]}");
            try
            {
                var node = AiFactory.ParseJson(await ai.AskAsync(Sys(game), sb.ToString(), imgs, true, ct));
                foreach (var it in node["items"]?.AsArray() ?? new JsonArray())
                {
                    int i = (it?["i"]?.GetValue<int>() ?? 0) - 1;
                    if (i < 0 || i >= batch.Count) continue;
                    var s = batch[i];
                    if (double.TryParse(it?["interest"]?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) s.AiInterest = Math.Clamp(v, 0, 10);
                    if (it?["key"]?.ToString() == "true" || it?["key"]?.ToString() == "True") s.Key = true;
                    s.DescEn = it?["en"]?.ToString() ?? s.DescEn;
                    s.DescFr = it?["fr"]?.ToString() ?? s.DescFr;
                    if (s.Class == SegClass.Travel && s.AiInterest >= 6) s.Class = SegClass.Calm;   // l'IA trouve ce trajet intéressant
                }
            }
            catch (AiException) { throw; }
            catch (OperationCanceledException) { throw; }
            catch { /* paquet illisible : on garde les notes automatiques */ }
            progress?.Report(Math.Min(1, (b + batch.Count) / (double)cands.Count));
        }
        r.AiDone = true;
    }

    /// <summary>
    /// Titre, description et voix off d'un montage. kind = "youtube" ou "short".
    /// Les phrases sont placées pendant le passage qu'elles décrivent, avec une longueur adaptée à sa durée.
    /// </summary>
    public static async Task<RushEdit> ScriptAsync(IVisionAi? ai, Rush r, IList<PlacedSeg> plan, Lang lang, string kind, double total, string game, Socials so, CancellationToken ct)
    {
        string lg = lang == Lang.Fr ? "français" : "anglais";
        if (ai == null) return Fallback(r, plan, lang, kind, total, game);
        var sb = new StringBuilder();
        sb.AppendLine($"Montage {(kind == "short" ? "d'un SHORT vertical (TikTok / YouTube Shorts)" : "d'une vidéo YouTube")} de {T(total)} fait à partir d'un rush de gameplay {game}.");
        if (!string.IsNullOrWhiteSpace(r.Goal)) sb.AppendLine($"Sujet de la vidéo (dit par le joueur) : {r.Goal.Trim()}. Le titre et la voix off tournent autour de ce sujet.");
        sb.AppendLine("Passages, dans l'ordre de la vidéo finale (instant de début dans la vidéo, durée, ce qu'on voit) :");
        int k = 1;
        foreach (var p in plan)
        {
            var d = lang == Lang.Fr ? (p.Seg.DescFr.Length > 0 ? p.Seg.DescFr : p.Seg.DescEn) : (p.Seg.DescEn.Length > 0 ? p.Seg.DescEn : p.Seg.DescFr);
            sb.AppendLine($"  P{k++} : à {p.OutStart:0.0} s, dure {p.OutDuration:0.0} s{(p.Speed > 1 ? $" (accéléré ×{p.Speed:0.#})" : "")}{(p.Seg.Key ? " [MOMENT CLÉ]" : "")} — {(d.Length > 0 ? d : p.Seg.ClassLabel)}" +
                          (p.Seg.Events.Count > 0 ? $" (texte du jeu : « {string.Join(" » « ", p.Seg.Events)} »)" : ""));
        }
        sb.AppendLine();
        sb.AppendLine($"Écris en {lg} :");
        sb.AppendLine(kind == "short"
            ? "- \"title\" : titre accrocheur de short (max 70 caractères)\n- \"description\" : 2 lignes + 4 hashtags pertinents"
            : "- \"title\" : titre YouTube accrocheur mais honnête (max 90 caractères)\n- \"description\" : 3 à 5 phrases + 6 tags séparés par des virgules à la fin\n- \"chapters\" : 3 à 8 chapitres {\"at\": secondes, \"title\": \"…\"} (le premier à 0)");
        double wps = Narrator.WordsPerSecond(lang);
        sb.AppendLine($"- \"lines\" : la voix off, liste de {{\"at\": secondes dans la vidéo finale, \"text\": \"…\"}}. Règles : " +
                      $"chaque phrase est dite PENDANT le passage qu'elle décrit et doit finir avant la fin de ce passage (on parle à environ {wps:0.0} mots par seconde) ; " +
                      "laisse respirer (parle sur environ la moitié de la vidéo, pas en continu) ; varie les tournures, les longueurs et les débuts de phrase ; " +
                      (kind == "short" ? "commence à 0.3 s par une accroche forte, et termine dans les 3 dernières secondes par une invitation à s'abonner formulée naturellement." :
                                         "commence par une intro de 1 ou 2 phrases, et termine par une conclusion qui invite à s'abonner."));
        if (so.Any) sb.AppendLine($"Les pseudos de la chaîne : {(so.YouTube.Length > 0 ? "YouTube " + so.YouTube : "")} {(so.TikTok.Length > 0 ? "TikTok " + so.TikTok : "")} (ne les épelle pas dans la voix off).");
        sb.AppendLine("JSON : {\"title\":\"…\",\"description\":\"…\"" + (kind == "short" ? "" : ",\"chapters\":[…]") + ",\"lines\":[{\"at\":0.3,\"text\":\"…\"}]}");
        var node = AiFactory.ParseJson(await ai.AskAsync(Sys(game), sb.ToString(), Array.Empty<byte[]>(), true, ct));
        var edit = new RushEdit
        {
            Title = node["title"]?.ToString()?.Trim() ?? r.Name,
            Description = node["description"]?.ToString()?.Trim() ?? "",
        };
        if (kind != "short" && node["chapters"] is JsonArray ch && ch.Count > 0)
        {
            var c = new StringBuilder();
            c.AppendLine(); c.AppendLine(lang == Lang.Fr ? "CHAPITRES :" : "CHAPTERS:");
            foreach (var x in ch)
            {
                double.TryParse(x?["at"]?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var at);
                c.AppendLine($"{Timeline.Stamp(at)} {x?["title"]}");
            }
            edit.Description += Environment.NewLine + c;
        }
        foreach (var l in node["lines"]?.AsArray() ?? new JsonArray())
        {
            double.TryParse(l?["at"]?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var at);
            var text = l?["text"]?.ToString()?.Trim() ?? "";
            if (text.Length == 0 || at < 0 || at >= total - 0.5) continue;
            // longueur max : jusqu'à la fin du passage en cours (ou 2 passages pour les très courts)
            var cur = plan.LastOrDefault(p => p.OutStart <= at + 0.01);
            double room = cur != null ? Math.Max(2.5, cur.OutStart + cur.OutDuration - at) : 4;
            edit.Lines.Add(new NarrationLine { At = at, Text = Narrator.Trim(text, Narrator.MaxWords(lang, room + 1.5)) });
        }
        return edit;
    }

    /// <summary>Sans IA : titre tiré du nom du rush, accroche et conclusion variées, pas de commentaire inventé.</summary>
    public static RushEdit Fallback(Rush r, IList<PlacedSeg> plan, Lang lang, string kind, double total, string game)
    {
        var rnd = new Random(r.Name.GetHashCode());
        string[] hooksFr = { "Regarde bien ce qui arrive.", "Ça part vite, accroche-toi.", $"Une session {game} comme on les aime.", "Reste jusqu'à la fin." };
        string[] hooksEn = { "Watch what happens next.", "This one escalates fast.", $"A proper {game} session.", "Stay till the end." };
        string[] outFr = { "Abonne-toi pour la suite !", "Si t'as aimé, abonne-toi, y'en a plein d'autres.", "La suite très vite, abonne-toi." };
        string[] outEn = { "Subscribe for more!", "Enjoyed that? Subscribe, there's plenty more.", "More soon, subscribe." };
        var fr = lang == Lang.Fr;
        var e = new RushEdit
        {
            Title = $"{game} – {r.Name}",
            Description = fr ? $"Session de gameplay {game}, montée automatiquement avec Clip Namer." : $"{game} gameplay session, auto-edited with Clip Namer.",
        };
        e.Lines.Add(new NarrationLine { At = 0.3, Text = (fr ? hooksFr : hooksEn)[rnd.Next(4)] });
        e.Lines.Add(new NarrationLine { At = Math.Max(1, total - 3.4), Text = (fr ? outFr : outEn)[rnd.Next(3)] });
        return e;
    }
}
