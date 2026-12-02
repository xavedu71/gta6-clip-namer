using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace GtaClipNamer;

/// <summary>Moteur vidéo : trouve (ou télécharge une seule fois) ffmpeg, lance les commandes, suit la progression.</summary>
public sealed class Ffmpeg
{
    public string FfmpegPath { get; }
    public string FfprobePath { get; }
    public string[] VideoCodec { get; private set; } = FfmpegCommands.X264;
    public string EncoderName => VideoCodec[1];

    Ffmpeg(string ffmpeg, string ffprobe) { FfmpegPath = ffmpeg; FfprobePath = ffprobe; }

    static string ToolsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "ffmpeg");
    static string Exe(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;

    /// <summary>Cherche ffmpeg : à côté du programme, dans le dossier du logiciel, puis dans le PATH.</summary>
    public static Ffmpeg? Find()
    {
        var dirs = new List<string> { AppContext.BaseDirectory, ToolsDir };
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        foreach (var d in dirs)
        {
            try
            {
                string f = Path.Combine(d, Exe("ffmpeg")), p = Path.Combine(d, Exe("ffprobe"));
                if (File.Exists(f) && File.Exists(p)) return new Ffmpeg(f, p);
            }
            catch { }
        }
        return null;
    }

    /// <summary>URL de la version Windows 64 bits officielle (builds BtbN sur GitHub).</summary>
    public const string DownloadUrl = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";

    /// <summary>Télécharge ffmpeg dans le profil de l'utilisateur (une seule fois, ~150 Mo).</summary>
    public static async Task<Ffmpeg> DownloadAsync(IProgress<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ToolsDir);
        var zip = Path.Combine(ToolsDir, "ffmpeg.zip");
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("GtaClipNamer");
            using var resp = await http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1, done = 0;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(zip);
            var buf = new byte[1 << 16];
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress.Report(0.95 * done / total);
            }
        }
        using (var archive = ZipFile.OpenRead(zip))
        {
            foreach (var e in archive.Entries)
            {
                var name = Path.GetFileName(e.FullName);
                if (name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) || name.Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("LICENSE.txt", StringComparison.OrdinalIgnoreCase))
                    e.ExtractToFile(Path.Combine(ToolsDir, name), overwrite: true);
            }
        }
        try { File.Delete(zip); } catch { }
        progress.Report(1);
        return Find() ?? throw new InvalidOperationException("ffmpeg introuvable après le téléchargement.");
    }

    /// <summary>Choisit l'encodeur : carte NVIDIA (rapide) si elle répond, sinon x264.</summary>
    public async Task DetectEncoderAsync()
    {
        try
        {
            var r = await RunAsync(new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-f", "lavfi", "-i", "color=c=black:s=256x256:d=0.2",
                "-c:v", "h264_nvenc", "-f", "null", "-" }, null, 0, CancellationToken.None);
            VideoCodec = r.ExitCode == 0 ? FfmpegCommands.Nvenc : FfmpegCommands.X264;
        }
        catch { VideoCodec = FfmpegCommands.X264; }
    }

    public sealed record Result(int ExitCode, string Log);

    /// <summary>Lance ffmpeg ; la progression suit "out_time" par rapport à <paramref name="total"/> secondes.</summary>
    public Task<Result> RunAsync(List<string> args, IProgress<double>? progress, double total, CancellationToken ct)
        => RunToolAsync(FfmpegPath, args, progress, total, ct);

    static async Task<Result> RunToolAsync(string exe, List<string> args, IProgress<double>? progress, double total, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        var log = new StringBuilder();
        p.Start();
        var errTask = Task.Run(async () =>
        {
            string? line;
            while ((line = await p.StandardError.ReadLineAsync()) != null)
            {
                lock (log) { log.AppendLine(line); if (log.Length > 200_000) log.Remove(0, 100_000); }
            }
        });
        var outTask = Task.Run(async () =>
        {
            string? line;
            while ((line = await p.StandardOutput.ReadLineAsync()) != null)
            {
                if (progress != null && total > 0 && line.StartsWith("out_time_us=") &&
                    long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us))
                    progress.Report(Math.Clamp(us / 1e6 / total, 0, 1));
            }
        });
        using (ct.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } }))
        {
            await p.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(errTask, outTask);
        }
        ct.ThrowIfCancellationRequested();
        return new Result(p.ExitCode, log.ToString());
    }

    /// <summary>Lance ffmpeg et lève une erreur lisible s'il échoue.</summary>
    public async Task RunOrThrowAsync(List<string> args, IProgress<double>? progress, double total, CancellationToken ct)
    {
        var r = await RunAsync(args, progress, total, ct);
        if (r.ExitCode != 0)
        {
            var tail = string.Join("\n", r.Log.Split('\n').Where(l => l.Trim().Length > 0).TakeLast(12));
            throw new InvalidOperationException("ffmpeg a échoué :\n" + tail);
        }
    }

    /// <summary>Durée, taille, images par seconde et présence du son.</summary>
    public async Task ProbeAsync(VideoClip c, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(FfprobePath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in FfmpegCommands.Probe(c.Path)) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var json = await p.StandardOutput.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        c.HasAudio = false;
        foreach (var s in root.GetProperty("streams").EnumerateArray())
        {
            var type = s.GetProperty("codec_type").GetString();
            if (type == "audio") c.HasAudio = true;
            if (type == "video")
            {
                if (s.TryGetProperty("width", out var w)) c.Width = w.GetInt32();
                if (s.TryGetProperty("height", out var h)) c.Height = h.GetInt32();
                if (s.TryGetProperty("avg_frame_rate", out var fr))
                {
                    double f = ParseRate(fr.GetString());
                    if (f > 0) c.Fps = f;
                }
            }
        }
        if (root.TryGetProperty("format", out var fmt) && fmt.TryGetProperty("duration", out var d) &&
            double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var dur))
            c.Duration = dur;
    }

    static double ParseRate(string? r)
    {
        if (string.IsNullOrEmpty(r)) return 0;
        var p = r.Split('/');
        if (p.Length == 2 && double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var a) &&
            double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && b > 0) return a / b;
        return double.TryParse(r, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    /// <summary>Petites images grises du clip (pour les changements de plan).</summary>
    public Task<byte[]> GrayFramesAsync(string clip, int w, int h, double perSecond, CancellationToken ct)
        => RawAsync(FfmpegCommands.GrayFrames(clip, w, h, perSecond), ct);

    /// <summary>Petites images couleur (RVB 24 bits) du clip (pour reconnaître la carte du jeu).</summary>
    public Task<byte[]> RgbFramesAsync(string clip, int w, int h, double perSecond, CancellationToken ct)
        => RawAsync(FfmpegCommands.RgbFrames(clip, w, h, perSecond), ct);

    /// <summary>Durée d'un fichier audio ou vidéo (secondes).</summary>
    public async Task<double> MediaDurationAsync(string file, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(FfprobePath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in new[] { "-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", file }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var txt = await p.StandardOutput.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return double.TryParse(txt.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
    }

    async Task<byte[]> RawAsync(List<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(FfmpegPath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        using var ms = new MemoryStream();
        var err = p.StandardError.ReadToEndAsync(ct);
        await p.StandardOutput.BaseStream.CopyToAsync(ms, ct);
        await p.WaitForExitAsync(ct);
        await err;
        return ms.ToArray();
    }

    /// <summary>Choisit la fréquence d'images de sortie : 60 si la source est à 50+ i/s, sinon 30.</summary>
    public static int OutputFps(IEnumerable<VideoClip> clips) => clips.All(c => c.Fps >= 49) ? 60 : 30;
}
