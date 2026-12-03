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

    bool _detected;

    /// <summary>
    /// Choisit l'encodeur au démarrage : NVIDIA (h264_nvenc), AMD (h264_amf), Intel (h264_qsv) si la carte répond à un essai,
    /// sinon le processeur (libx264). Vérifie aussi que le filtre de netteté « cas » existe.
    /// </summary>
    public async Task DetectEncoderAsync(string? preferred = null)
    {
        if (_detected && preferred == null) return;
        VideoCodec = FfmpegCommands.X264;
        var order = FfmpegCommands.EncoderOrder.ToList();
        if (!string.IsNullOrWhiteSpace(preferred) && preferred != "auto")
        {
            var p = order.FirstOrDefault(c => c[1] == preferred);
            if (p != null) { order.Remove(p); order.Insert(0, p); }
        }
        foreach (var codec in order)
        {
            if (codec == FfmpegCommands.X264) break;
            try
            {
                var r = await RunAsync(FfmpegCommands.EncoderProbe(codec), null, 0, CancellationToken.None);
                if (r.ExitCode == 0) { VideoCodec = codec; break; }
            }
            catch { }
        }
        try
        {
            var filters = await LinesAsync(new List<string> { "-hide_banner", "-v", "error", "-filters" }, CancellationToken.None);
            FfmpegCommands.HasCas = filters.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s*\S+\s+cas\s"));
        }
        catch { FfmpegCommands.HasCas = false; }
        _detected = true;
    }

    /// <summary>Nom lisible de l'encodeur choisi.</summary>
    public string EncoderLabel => EncoderName switch
    {
        "h264_nvenc" => "carte NVIDIA",
        "h264_amf" => "carte AMD",
        "h264_qsv" => "Intel Quick Sync",
        _ => "processeur",
    };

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

    /// <summary>
    /// Lit la sortie brute de ffmpeg morceau par morceau (taille fixe, ex. une image) sans tout garder en mémoire.
    /// Renvoie le nombre de morceaux lus.
    /// </summary>
    public async Task<int> StreamRawAsync(List<string> args, int chunkSize, Action<byte[]> onChunk, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(FfmpegPath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync(CancellationToken.None);
        var buf = new byte[chunkSize];
        int count = 0;
        using (ct.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } }))
        {
            var s = p.StandardOutput.BaseStream;
            while (true)
            {
                int got = 0;
                while (got < chunkSize)
                {
                    int r = await s.ReadAsync(buf.AsMemory(got, chunkSize - got), ct);
                    if (r == 0) break;
                    got += r;
                }
                if (got < chunkSize) break;
                onChunk(buf); count++;
            }
        }
        await p.WaitForExitAsync(CancellationToken.None);
        await err;
        ct.ThrowIfCancellationRequested();
        return count;
    }

    /// <summary>Lignes de sortie de ffmpeg (stdout), une par une.</summary>
    public async Task<List<string>> LinesAsync(List<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(FfmpegPath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync(CancellationToken.None);
        var list = new List<string>();
        string? line;
        using (ct.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } }))
            while ((line = await p.StandardOutput.ReadLineAsync(CancellationToken.None)) != null) list.Add(line);
        await p.WaitForExitAsync(CancellationToken.None);
        await err;
        ct.ThrowIfCancellationRequested();
        return list;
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
