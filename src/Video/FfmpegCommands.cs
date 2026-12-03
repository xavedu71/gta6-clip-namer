using System.Globalization;
using System.Text;

namespace GtaClipNamer;

/// <summary>Image PNG (transparente) posée sur la vidéo entre Start et End, en position X/Y.</summary>
public sealed class Overlay
{
    public string Path = "";
    public double Start, End;
    public int X, Y;
    public bool Fade = true;
}

/// <summary>Construit les commandes ffmpeg du montage (indépendant de Windows : testable partout).</summary>
public static class FfmpegCommands
{
    public static readonly string[] X264 = { "-c:v", "libx264", "-preset", "veryfast", "-crf", "20" };
    public static readonly string[] Nvenc = { "-c:v", "h264_nvenc", "-preset", "p5", "-rc", "vbr", "-cq", "21", "-b:v", "0" };
    public static readonly string[] Amf = { "-c:v", "h264_amf", "-quality", "quality", "-rc", "cqp", "-qp_i", "20", "-qp_p", "22", "-qp_b", "24" };
    public static readonly string[] Qsv = { "-c:v", "h264_qsv", "-preset", "medium", "-global_quality", "22" };

    /// <summary>Encodeurs essayés au démarrage, du plus rapide au plus sûr : NVIDIA, AMD, Intel, puis processeur.</summary>
    public static readonly string[][] EncoderOrder = { Nvenc, Amf, Qsv, X264 };

    /// <summary>Petit encodage d'essai pour savoir si un encodeur matériel répond sur ce PC.</summary>
    public static List<string> EncoderProbe(string[] codec)
    {
        var a = new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-f", "lavfi", "-i", "color=c=black:s=256x256:d=0.2", "-pix_fmt", "yuv420p" };
        a.AddRange(codec);
        a.AddRange(new[] { "-f", "null", "-" });
        return a;
    }

    /// <summary>« Sublimer l'image » appliqué à toutes les images du jeu des montages (null = désactivé).</summary>
    public static EnhanceSettings? Look { get; set; }
    /// <summary>Le filtre « cas » (netteté adaptative) existe dans ce ffmpeg ; sinon « unsharp ».</summary>
    public static bool HasCas { get; set; } = true;

    /// <summary>
    /// Chaîne de filtres « Sublimer l'image » : netteté adaptative (cas, ou unsharp doux), contraste / luminosité / saturation,
    /// courbe douce qui débouche les ombres sans brûler les hautes lumières. Vide si désactivé.
    /// </summary>
    public static string EnhanceFilter(EnhanceSettings? e, bool hasCas = true)
    {
        if (e == null || !e.On) return "";
        var parts = new List<string>();
        double sh = Math.Clamp(e.Sharpen, 0, 1), co = Math.Clamp(e.Color, 0, 1.5);
        if (sh > 0.01)
            parts.Add(e.UseCas && hasCas ? $"cas={F(sh)}" : $"unsharp=5:5:{F(Math.Round(sh / 0.45 * 0.65, 3))}:5:5:0.0");
        if (co > 0.01)
        {
            parts.Add($"eq=contrast={F(1 + 0.06 * co)}:brightness={F(0.015 * co)}:saturation={F(1 + 0.14 * co)}");
            if (e.SoftCurve) parts.Add("curves=all='0/0 0.18/0.215 0.5/0.52 0.82/0.83 1/1'");
        }
        return string.Join(",", parts);
    }

    static string LookSuffix() { var f = EnhanceFilter(Look, HasCas); return f.Length > 0 ? "," + f : ""; }

    public static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    static readonly string AudioFmt = "aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo";

    static string Atempo(double speed)
    {
        if (Math.Abs(speed - 1) < 0.001) return "";
        var parts = new List<string>();
        double s = speed;
        while (s > 2.0) { parts.Add("atempo=2.0"); s /= 2.0; }
        while (s < 0.5) { parts.Add("atempo=0.5"); s /= 0.5; }
        parts.Add("atempo=" + F(s));
        return "," + string.Join(",", parts);
    }

    /// <summary>
    /// Une vidéo montée à partir d'un plan : morceaux de clips + incrustations + musique.
    /// vertical = short 9:16 (1080x1920) ; sinon 16:9 (1920x1080).
    /// </summary>
    public static List<string> Render(Plan plan, IList<VideoClip> clips, IList<Overlay> overlays, string? music,
        double gameVolume, double musicVolume, string[] videoCodec, int fps, string output, bool vertical)
    {
        int W = vertical ? 1080 : 1920, H = vertical ? 1920 : 1080;
        double T = plan.Total;
        var args = new List<string> { "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats" };

        foreach (var c in clips) { args.Add("-i"); args.Add(c.Path); }
        int ovBase = clips.Count;
        foreach (var o in overlays)
        {
            args.AddRange(new[] { "-loop", "1", "-framerate", fps.ToString(CultureInfo.InvariantCulture), "-t", F(T), "-i", o.Path });
        }
        int musicIndex = -1;
        if (!string.IsNullOrEmpty(music))
        {
            musicIndex = ovBase + overlays.Count;
            args.AddRange(new[] { "-stream_loop", "-1", "-i", music });
        }

        var g = new StringBuilder();
        // découpe des entrées (une copie par morceau utilisé)
        var perClip = plan.Segs.GroupBy(s => s.ClipIndex).ToDictionary(k => k.Key, v => v.ToList());
        var vLabel = new Dictionary<Seg, string>();
        var aLabel = new Dictionary<Seg, string>();
        foreach (var (ci, segs) in perClip)
        {
            int k = segs.Count;
            if (k == 1) { vLabel[segs[0]] = $"{ci}:v"; }
            else
            {
                g.Append($"[{ci}:v]split={k}");
                for (int j = 0; j < k; j++) { g.Append($"[c{ci}v{j}]"); vLabel[segs[j]] = $"c{ci}v{j}"; }
                g.Append(";\n");
            }
            if (clips[ci].HasAudio)
            {
                if (k == 1) aLabel[segs[0]] = $"{ci}:a";
                else
                {
                    g.Append($"[{ci}:a]asplit={k}");
                    for (int j = 0; j < k; j++) { g.Append($"[c{ci}a{j}]"); aLabel[segs[j]] = $"c{ci}a{j}"; }
                    g.Append(";\n");
                }
            }
        }

        // chaque morceau : coupe, vitesse, mise en page
        for (int n = 0; n < plan.Segs.Count; n++)
        {
            var s = plan.Segs[n];
            var c = clips[s.ClipIndex];
            string trim = $"trim=start={F(s.SrcStart)}:end={F(s.SrcEnd)},setpts=(PTS-STARTPTS)/{F(s.Speed)},fps={fps}{LookSuffix()}";
            if (vertical && s.Kind == SegKind.Map)
            {
                // carte : grande vignette carrée au centre sur fond flouté
                int y = (H - W) / 2;
                g.Append($"[{vLabel[s]}]{trim},split=2[mb{n}][mf{n}];\n");
                g.Append($"[mb{n}]scale={W}:{H}:force_original_aspect_ratio=increase,crop={W}:{H},boxblur=24:2,eq=brightness=-0.18[mbb{n}];\n");
                g.Append($"[mf{n}]crop=ih:ih:{MapSquareX(c)}:0,scale={W}:{W}[mff{n}];\n");
                g.Append($"[mbb{n}][mff{n}]overlay=0:{y},setsar=1,format=yuv420p[v{n}];\n");
            }
            else if (vertical)
            {
                // jeu : recadrage 9:16 ; pour la partie "véhicule", centré là où l'utilisateur a cadré
                double fx = s.Kind == SegKind.Reveal ? CropFraction(c, c.FocusX) : 0.5;
                g.Append($"[{vLabel[s]}]{trim},crop=ih*9/16:ih:(iw-ih*9/16)*{F(fx)}:0,scale={W}:{H},setsar=1,format=yuv420p[v{n}];\n");
            }
            else
            {
                g.Append($"[{vLabel[s]}]{trim},scale={W}:{H}:force_original_aspect_ratio=decrease,pad={W}:{H}:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p[v{n}];\n");
            }

            if (aLabel.TryGetValue(s, out var al))
                g.Append($"[{al}]atrim=start={F(s.SrcStart)}:end={F(s.SrcEnd)},asetpts=PTS-STARTPTS{Atempo(s.Speed)},volume={F(gameVolume)},{AudioFmt}[a{n}];\n");
            else
                g.Append($"anullsrc=channel_layout=stereo:sample_rate=48000,atrim=duration={F(s.OutDuration)},{AudioFmt}[a{n}];\n");
        }

        // assemblage
        for (int n = 0; n < plan.Segs.Count; n++) g.Append($"[v{n}][a{n}]");
        g.Append($"concat=n={plan.Segs.Count}:v=1:a=1[cv][ca];\n");
        string baseLabel = "cv";
        if (plan.Hold > 0.01)
        {
            g.Append($"[cv]tpad=stop_mode=clone:stop_duration={F(plan.Hold + 0.5)}[b0];\n");
            baseLabel = "b0";
        }
        g.Append($"[ca]apad=whole_dur={F(T)}[ga];\n");

        // incrustations
        for (int k = 0; k < overlays.Count; k++)
        {
            var o = overlays[k];
            double a = Math.Max(0, o.Start), b = Math.Min(T, o.End);
            string fade = o.Fade
                ? $",fade=t=in:st={F(a)}:d=0.3:alpha=1,fade=t=out:st={F(Math.Max(a, b - 0.3))}:d=0.3:alpha=1"
                : "";
            g.Append($"[{ovBase + k}:v]format=rgba{fade}[ov{k}];\n");
            string next = $"o{k}";
            g.Append($"[{baseLabel}][ov{k}]overlay=x={o.X}:y={o.Y}:enable='between(t,{F(a)},{F(b)})':eof_action=pass[{next}];\n");
            baseLabel = next;
        }
        g.Append($"[{baseLabel}]trim=duration={F(T)},setpts=PTS-STARTPTS,format=yuv420p[vout];\n");

        if (musicIndex >= 0)
        {
            g.Append($"[{musicIndex}:a]atrim=duration={F(T)},asetpts=PTS-STARTPTS,{AudioFmt},volume={F(musicVolume)},");
            g.Append($"afade=t=in:st=0:d=1.5,afade=t=out:st={F(Math.Max(0, T - 2.5))}:d=2.5[mus];\n");
            g.Append($"[ga][mus]amix=inputs=2:duration=first:dropout_transition=0:normalize=0,atrim=duration={F(T)}[aout]");
        }
        else g.Append($"[ga]atrim=duration={F(T)}[aout]");

        args.Add("-filter_complex"); args.Add(g.ToString());
        args.AddRange(new[] { "-map", "[vout]", "-map", "[aout]" });
        args.AddRange(videoCodec);
        args.AddRange(new[] { "-pix_fmt", "yuv420p", "-r", fps.ToString(CultureInfo.InvariantCulture),
            "-t", F(T) });
        args.AddRange(AudioOut(output));
        args.Add(output);
        return args;
    }

    /// <summary>Position horizontale (0..1) du recadrage 9:16 pour garder le repère du véhicule dans l'image.</summary>
    public static double CropFraction(VideoClip c, double pinX)
    {
        double w = c.Width > 0 ? c.Width : 1920, h = c.Height > 0 ? c.Height : 1080;
        double cw = h * 9.0 / 16.0;
        if (w <= cw) return 0.5;
        double x = pinX * w - cw / 2;
        return Math.Clamp(x / (w - cw), 0, 1);
    }

    /// <summary>Bord gauche (pixels source) du carré de carte montré dans le short : centré sur le curseur.</summary>
    public static int MapSquareX(VideoClip c)
    {
        double w = c.Width > 0 ? c.Width : 1920, h = c.Height > 0 ? c.Height : 1080;
        if (w <= h) return 0;
        return (int)Math.Round(Math.Clamp(c.PinX * w - h / 2, 0, w - h));
    }

    /// <summary>Position (pixels) du repère sur la carte dans la vidéo finale.</summary>
    public static (int x, int y) MapPinPosition(VideoClip c, bool vertical)
    {
        if (!vertical) return ((int)Math.Round(c.PinX * 1920), (int)Math.Round(c.PinY * 1080));
        double w = c.Width > 0 ? c.Width : 1920, h = c.Height > 0 ? c.Height : 1080;
        double px = (c.PinX * w - MapSquareX(c)) / h * 1080;
        return ((int)Math.Round(Math.Clamp(px, 0, 1080)), (int)Math.Round((1920 - 1080) / 2 + c.PinY * 1080));
    }

    /// <summary>Carte plein écran (intro / fin) avec un son silencieux, aux mêmes réglages que les parties.</summary>
    public static List<string> Card(string png, double seconds, string[] videoCodec, int fps, string output)
    {
        var a = new List<string>
        {
            "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats",
            "-loop", "1", "-framerate", fps.ToString(CultureInfo.InvariantCulture), "-t", F(seconds), "-i", png,
            "-f", "lavfi", "-t", F(seconds), "-i", "anullsrc=channel_layout=stereo:sample_rate=48000",
            "-filter_complex", $"[0:v]scale=1920:1080,setsar=1,format=yuv420p,fade=t=in:st=0:d=0.5,fade=t=out:st={F(Math.Max(0, seconds - 0.5))}:d=0.5[v]",
            "-map", "[v]", "-map", "1:a",
        };
        a.AddRange(videoCodec);
        a.AddRange(new[]
        {
            "-pix_fmt", "yuv420p", "-r", fps.ToString(CultureInfo.InvariantCulture),
            "-t", F(seconds)
        });
        a.AddRange(AudioOut(output));
        a.Add(output);
        return a;
    }

    /// <summary>Son : PCM dans un .mkv intermédiaire (pas de décalage à l'assemblage), AAC dans un .mp4.</summary>
    public static string[] AudioOut(string output) => output.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase)
        ? new[] { "-c:a", "pcm_s16le", "-ar", "48000" }
        : new[] { "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-movflags", "+faststart" };

    /// <summary>Liste pour le "concat demuxer" (chemins entre apostrophes, échappées).</summary>
    public static string ConcatList(IEnumerable<string> files)
        => string.Join("\n", files.Select(f => "file '" + f.Replace("\\", "/").Replace("'", "'\\''") + "'")) + "\n";

    public static List<string> Concat(string listFile, string output)
    {
        var a = new List<string> { "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats",
                                   "-f", "concat", "-safe", "0", "-i", listFile, "-c", "copy" };
        if (!output.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase)) a.AddRange(new[] { "-movflags", "+faststart" });
        a.Add(output);
        return a;
    }

    /// <summary>Ajoute la musique sous le son du jeu (vidéo copiée sans réencodage).</summary>
    public static List<string> AddMusic(string video, double total, string music, double musicVolume, string output)
        => new()
        {
            "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats",
            "-i", video, "-stream_loop", "-1", "-i", music,
            "-filter_complex",
            $"[1:a]atrim=duration={F(total)},asetpts=PTS-STARTPTS,{AudioFmt},volume={F(musicVolume)},afade=t=in:st=0:d=2,afade=t=out:st={F(Math.Max(0, total - 4))}:d=4[mus];" +
            $"[0:a][mus]amix=inputs=2:duration=first:dropout_transition=0:normalize=0,atrim=duration={F(total)}[aout]",
            "-map", "0:v", "-map", "[aout]", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-ar", "48000",
            "-movflags", "+faststart", output
        };

    /// <summary>Son coupé pile à la durée voulue (vidéo copiée) : la durée finale tombe juste.</summary>
    public static List<string> TrimAudio(string video, double total, string output)
        => new()
        {
            "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats", "-i", video,
            "-map", "0:v", "-map", "0:a", "-c:v", "copy", "-af", $"atrim=duration={F(total)}", "-c:a", "aac", "-b:a", "192k", "-ar", "48000",
            "-movflags", "+faststart", output
        };

    /// <summary>
    /// Pose la voix off sur une vidéo déjà montée : chaque phrase à son instant ; le son du jeu et la musique
    /// baissent automatiquement quand la voix parle (vidéo copiée sans réencodage).
    /// </summary>
    public static List<string> MixVoice(string video, double total, IList<(string file, double at)> lines, double voiceVolume, string output)
    {
        var a = new List<string> { "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats", "-i", video };
        foreach (var l in lines) { a.Add("-i"); a.Add(l.file); }
        var g = new StringBuilder();
        for (int k = 0; k < lines.Count; k++)
        {
            long ms = (long)Math.Round(Math.Max(0, lines[k].at) * 1000);
            g.Append($"[{k + 1}:a]{AudioFmt},volume={F(voiceVolume)},adelay={ms}|{ms}[v{k}];");
        }
        for (int k = 0; k < lines.Count; k++) g.Append($"[v{k}]");
        g.Append($"amix=inputs={lines.Count}:duration=longest:dropout_transition=0:normalize=0,apad=whole_dur={F(total)},atrim=duration={F(total)},asplit=2[vsc][vmix];");
        g.Append($"[0:a]{AudioFmt}[base];");
        g.Append("[base][vsc]sidechaincompress=threshold=0.015:ratio=8:attack=20:release=400:makeup=1[duck];");
        g.Append($"[duck][vmix]amix=inputs=2:duration=first:dropout_transition=0:normalize=0,alimiter=limit=0.97,atrim=duration={F(total)}[aout]");
        a.AddRange(new[] { "-filter_complex", g.ToString(), "-map", "0:v", "-map", "[aout]", "-c:v", "copy",
            "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-movflags", "+faststart", output });
        return a;
    }

    public static List<string> ExtractFrame(string clip, double time, string output, int width = 1280)
        => new() { "-hide_banner", "-nostdin", "-y", "-ss", F(Math.Max(0, time)), "-i", clip, "-frames:v", "1",
                   "-vf", $"scale={width}:-2", "-q:v", "3", output };

    /// <summary>Petites images en niveaux de gris (2 par seconde) pour repérer les changements de plan.</summary>
    public static List<string> GrayFrames(string clip, int w = 96, int h = 54, double perSecond = 2)
        => new() { "-hide_banner", "-nostdin", "-v", "error", "-i", clip,
                   "-vf", $"fps={F(perSecond)},scale={w}:{h},format=gray", "-f", "rawvideo", "-pix_fmt", "gray", "-" };

    /// <summary>Petites images en couleur (RVB) pour reconnaître les couleurs de la carte du jeu.</summary>
    public static List<string> RgbFrames(string clip, int w = 64, int h = 36, double perSecond = 4)
        => new() { "-hide_banner", "-nostdin", "-v", "error", "-i", clip,
                   "-vf", $"fps={F(perSecond)},scale={w}:{h}", "-f", "rawvideo", "-pix_fmt", "rgb24", "-" };

    /// <summary>Petites images RGB d'une fenêtre [start, start+duration] du fichier (recherche rapide avant l'entrée).</summary>
    public static List<string> RgbFramesWindow(string clip, double start, double duration, int w, int h, double perSecond)
        => new() { "-hide_banner", "-nostdin", "-v", "error", "-ss", F(start), "-t", F(duration), "-i", clip,
                   "-vf", $"fps={F(perSecond)},scale={w}:{h}", "-f", "rawvideo", "-pix_fmt", "rgb24", "-" };

    /// <summary>Volume (RMS) d'une fenêtre du fichier, une valeur toutes les step secondes.</summary>
    public static List<string> LoudnessWindow(string clip, double start, double duration, double step, int sampleRate = 8000)
    {
        int n = (int)Math.Round(sampleRate * step);
        return new() { "-hide_banner", "-nostdin", "-v", "error", "-ss", F(start), "-t", F(duration), "-i", clip, "-vn", "-ac", "1",
            "-af", $"aresample={sampleRate},asetnsamples=n={n}:p=1,astats=metadata=1:reset=1,ametadata=print:key=lavfi.astats.Overall.RMS_level:file=-",
            "-f", "null", "-" };
    }

    public static List<string> Probe(string file)
        => new() { "-v", "error", "-print_format", "json", "-show_streams", "-show_format", file };
}

/// <summary>Textes à publier : titre, description, chapitres, hashtags.</summary>
public static class PublishText
{
    public static string ShortCaption(IList<Vehicle> vehicles, string region, Lang lang = Lang.En, Socials? so = null)
    {
        var txt = lang == Lang.Fr ? ShortCaptionFr(vehicles, region) : ShortCaptionEn(vehicles, region);
        if (so != null && so.Any)
        {
            txt += Environment.NewLine + (lang == Lang.Fr ? "RÉSEAUX :" : "SOCIALS:") + Environment.NewLine;
            if (so.YouTube.Length > 0) txt += "YouTube : " + so.YouTube + Environment.NewLine;
            if (so.TikTok.Length > 0) txt += "TikTok : " + so.TikTok + Environment.NewLine;
        }
        return txt;
    }

    static string ShortCaptionEn(IList<Vehicle> vehicles, string region)
    {
        var v = vehicles[0];
        string names = string.Join(" + ", vehicles.Select(x => x.Display));
        string where = string.IsNullOrWhiteSpace(region) ? "" : $" in {region}";
        var sb = new StringBuilder();
        sb.AppendLine("TITLE (YouTube Shorts / TikTok):");
        sb.AppendLine(vehicles.Count == 1
            ? $"Where to find the {v.Display}{where} – GTA 6 Standout Vehicle"
            : $"{vehicles.Count} GTA 6 Standout Vehicles{where}: {names}");
        sb.AppendLine();
        sb.AppendLine("DESCRIPTION:");
        foreach (var x in vehicles)
            sb.AppendLine($"📍 {x.Display} — Set: {x.Set} · Type: {x.TypeEn}{where}");
        sb.AppendLine("Follow for every GTA 6 standout vehicle location! 🚗");
        sb.AppendLine();
        sb.AppendLine("#gta6 #gtavi #gta6cars #gta6standout #leonida #vicecity #gaming #shorts");
        return sb.ToString();
    }

    static string ShortCaptionFr(IList<Vehicle> vehicles, string region)
    {
        var v = vehicles[0];
        string names = string.Join(" + ", vehicles.Select(x => x.Display));
        string where = string.IsNullOrWhiteSpace(region) ? "" : $" à {region}";
        var sb = new StringBuilder();
        sb.AppendLine("TITRE (YouTube Shorts / TikTok) :");
        sb.AppendLine(vehicles.Count == 1
            ? $"Où trouver {Txt.ArticleFr(v)}{v.Display}{where} – Véhicule unique GTA 6"
            : $"{vehicles.Count} véhicules uniques GTA 6{where} : {names}");
        sb.AppendLine();
        sb.AppendLine("DESCRIPTION :");
        foreach (var x in vehicles)
            sb.AppendLine($"📍 {x.Display} — Set : {x.Set} · Type : {(string.IsNullOrWhiteSpace(x.TypeFr) ? x.TypeEn : x.TypeFr)}{where}");
        sb.AppendLine("Abonne-toi pour tous les véhicules uniques de GTA 6 ! 🚗");
        sb.AppendLine();
        sb.AppendLine("#gta6 #gtavi #gta6fr #gta6voitures #leonida #vicecity #gaming #shorts");
        return sb.ToString();
    }

    public static string YouTubeDescription(string region, IList<(Vehicle v, double start)> chapters, double introLength, string channel, Lang lang = Lang.En, string tiktok = "")
    {
        var d = YouTubeDescriptionCore(region, chapters, introLength, channel, lang);
        if (!string.IsNullOrWhiteSpace(tiktok))
        {
            var marker = lang == Lang.Fr ? "CHAPITRES :" : "CHAPTERS:";
            int i = d.IndexOf(marker, StringComparison.Ordinal);
            var line = (lang == Lang.Fr ? "Retrouve aussi les shorts sur TikTok : " : "More shorts on TikTok: ") + tiktok.Trim() + Environment.NewLine + Environment.NewLine;
            d = i >= 0 ? d.Insert(i, line) : d + Environment.NewLine + line;
        }
        return d;
    }

    static string YouTubeDescriptionCore(string region, IList<(Vehicle v, double start)> chapters, double introLength, string channel, Lang lang)
    {
        if (lang == Lang.Fr)
        {
            var f = new StringBuilder();
            f.AppendLine("TITRE :");
            f.AppendLine($"GTA 6 – Les {chapters.Count} véhicules uniques de {region} (emplacements)");
            f.AppendLine();
            f.AppendLine("DESCRIPTION :");
            f.AppendLine($"Tous les véhicules uniques (icône jaune) de {region} dans GTA 6. Pour chacun : la position sur la carte, puis l'endroit exact où il est garé ou caché.");
            if (!string.IsNullOrWhiteSpace(channel)) f.AppendLine($"Abonne-toi à {channel} pour toutes les régions de Leonida !");
            f.AppendLine();
            f.AppendLine("CHAPITRES :");
            f.AppendLine("0:00 Intro");
            int j = 1;
            foreach (var (v, start) in chapters)
                f.AppendLine($"{Timeline.Stamp(start)} #{j++} {v.Display} ({v.Set})");
            f.AppendLine();
            f.AppendLine("TAGS :");
            f.AppendLine($"gta 6, gta vi, gta 6 fr, gta 6 voitures, véhicules uniques gta 6, {region.ToLowerInvariant()}, leonida, gta 6 emplacements, gta 6 carte");
            return f.ToString();
        }
        var sb = new StringBuilder();
        sb.AppendLine("TITLE:");
        sb.AppendLine($"GTA 6 – All {chapters.Count} Standout Vehicles in {region} (Locations Guide)");
        sb.AppendLine();
        sb.AppendLine("DESCRIPTION:");
        sb.AppendLine($"Every standout vehicle (yellow icon) in {region}, GTA 6. For each one: where it is on the map, then exactly where it is parked or hidden.");
        if (!string.IsNullOrWhiteSpace(channel)) sb.AppendLine($"Subscribe {channel} for every region of Leonida!");
        sb.AppendLine();
        sb.AppendLine("CHAPTERS:");
        sb.AppendLine("0:00 Intro");
        int i = 1;
        foreach (var (v, start) in chapters)
            sb.AppendLine($"{Timeline.Stamp(start)} #{i++} {v.Display} ({v.Set})");
        sb.AppendLine();
        sb.AppendLine("TAGS:");
        sb.AppendLine($"gta 6, gta vi, gta 6 cars, gta 6 standout vehicles, gta 6 rare cars, {region.ToLowerInvariant()}, leonida, gta 6 vehicle locations, gta 6 map");
        return sb.ToString();
    }
}
