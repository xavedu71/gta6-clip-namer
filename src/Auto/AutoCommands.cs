using System.Globalization;
using System.Text;

namespace GtaClipNamer;

/// <summary>Commandes ffmpeg du montage automatique (un fichier par passage, puis assemblage sans réencodage).</summary>
public static class AutoCommands
{
    static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    const string AudioFmt = "aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo";

    /// <summary>Arrondi à l'image près (les morceaux mis bout à bout tombent juste).</summary>
    public static double Frames(double seconds, int fps) => Math.Round(seconds * fps) / fps;

    static string Atempo(double speed)
    {
        if (Math.Abs(speed - 1) < 0.001) return "";
        var parts = new List<string>();
        double s = speed;
        while (s > 2.0) { parts.Add("atempo=2.0"); s /= 2.0; }
        parts.Add("atempo=" + F(s));
        return string.Join(",", parts) + ",";
    }

    /// <summary>
    /// Un passage du rush, réencodé : vitesse, correction de lumière, format 16:9 ou vertical 9:16
    /// (recadré ou sur fond flou), incrustations PNG éventuelles, durée exacte.
    /// </summary>
    public static List<string> Part(string rush, bool hasAudio, double srcStart, double srcDur, double speed, double gamma, bool colorBoost,
        bool vertical, bool blurBg, IList<Overlay> overlays, string[] videoCodec, int fps, double outDur, string output)
    {
        var a = new List<string> { "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats",
            "-ss", F(srcStart), "-t", F(srcDur + 0.5), "-i", rush };
        if (!hasAudio) a.AddRange(new[] { "-f", "lavfi", "-t", F(outDur + 1), "-i", "anullsrc=channel_layout=stereo:sample_rate=48000" });
        int first = hasAudio ? 1 : 2;
        foreach (var o in overlays) { a.Add("-i"); a.Add(o.Path); }

        var g = new StringBuilder();
        var look = new List<string> { $"setpts=(PTS-STARTPTS)/{F(speed)}" };
        if (gamma > 1.001 || colorBoost)
            look.Add($"eq=gamma={F(Math.Max(1, gamma))}:saturation={F(colorBoost ? 1.08 : 1)}:contrast={F(colorBoost ? 1.03 : 1)}");
        var enhance = FfmpegCommands.EnhanceFilter(FfmpegCommands.Look, FfmpegCommands.HasCas);
        if (enhance.Length > 0) look.Add(enhance);   // « Sublimer l'image »
        // image figée en fin de passage si la sortie dure plus longtemps que la source (avant les incrustations,
        // pour qu'elles restent visibles pendant l'arrêt sur image)
        double pad = Math.Max(2, outDur - srcDur / Math.Max(0.01, speed) + 1);
        g.Append($"[0:v]{string.Join(",", look)},fps={fps},tpad=stop_mode=clone:stop_duration={F(pad)}[src];");
        if (!vertical)
            g.Append("[src]scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2,setsar=1[base];");
        else if (blurBg)
            g.Append("[src]split=2[b1][b2];[b1]scale=1080:1920:force_original_aspect_ratio=increase,crop=1080:1920,boxblur=24:2,eq=brightness=-0.10[bg];" +
                     "[b2]scale=1080:-2[fg];[bg][fg]overlay=(W-w)/2:(H-h)/2,setsar=1[base];");
        else
            g.Append("[src]crop=ih*9/16:ih,scale=1080:1920,setsar=1[base];");
        string cur = "base";
        for (int i = 0; i < overlays.Count; i++)
        {
            var o = overlays[i];
            string fade = o.Fade ? $",fade=t=in:st={F(o.Start)}:d=0.3:alpha=1,fade=t=out:st={F(Math.Max(o.Start, o.End - 0.3))}:d=0.3:alpha=1" : "";
            g.Append($"[{first + i}:v]format=rgba,loop=loop=-1:size=1:start=0,setpts=N/{fps}/TB{fade}[o{i}];");
            g.Append($"[{cur}][o{i}]overlay=x={o.X}:y={o.Y}:enable='between(t,{F(o.Start)},{F(o.End)})':eof_action=pass[v{i}];");
            cur = $"v{i}";
        }
        g.Append($"[{cur}]format=yuv420p[vout];");
        string ain = hasAudio ? "[0:a]" : "[1:a]";
        // son recalé sur l'image (départ à 0, sans dérive) ; morceaux en PCM pour que l'assemblage ne décale rien
        g.Append($"{ain}asetpts=PTS-STARTPTS,aresample=async=1000:first_pts=0,{Atempo(hasAudio ? speed : 1)}{AudioFmt},afade=t=in:st=0:d=0.06,apad[aout]");

        a.AddRange(new[] { "-filter_complex", g.ToString(), "-map", "[vout]", "-map", "[aout]" });
        a.AddRange(videoCodec);
        a.AddRange(new[] { "-pix_fmt", "yuv420p", "-r", fps.ToString(CultureInfo.InvariantCulture) });
        a.AddRange(AudioOut(output));
        a.AddRange(new[] { "-t", F(outDur), output });
        return a;
    }

    /// <summary>
    /// Son des morceaux : PCM dans un .mkv (aucun décalage quand on les met bout à bout) ; AAC si on vise un .mp4.
    /// L'AAC ajoute un petit silence au début de chaque morceau : sur 50 morceaux, le son finissait en retard.
    /// </summary>
    static string[] AudioOut(string output) => output.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase)
        ? new[] { "-c:a", "pcm_s16le", "-ar", "48000" }
        : new[] { "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-movflags", "+faststart" };

    /// <summary>Carte fixe (fin de vidéo) en 16:9 ou en vertical.</summary>
    public static List<string> Card(string png, double seconds, bool vertical, string[] videoCodec, int fps, string output)
    {
        string size = vertical ? "1080:1920" : "1920:1080";
        var a = new List<string>
        {
            "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats",
            "-loop", "1", "-framerate", fps.ToString(CultureInfo.InvariantCulture), "-t", F(seconds), "-i", png,
            "-f", "lavfi", "-t", F(seconds), "-i", "anullsrc=channel_layout=stereo:sample_rate=48000",
            "-filter_complex", $"[0:v]scale={size},setsar=1,format=yuv420p,fade=t=in:st=0:d=0.4[v]",
            "-map", "[v]", "-map", "1:a",
        };
        a.AddRange(videoCodec);
        a.AddRange(new[] { "-pix_fmt", "yuv420p", "-r", fps.ToString(CultureInfo.InvariantCulture) });
        a.AddRange(AudioOut(output));
        a.AddRange(new[] { "-t", F(seconds), output });
        return a;
    }
}
