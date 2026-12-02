using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace GtaClipNamer;

public sealed record VoiceOption(string Id, string Label, Lang Lang)
{
    public override string ToString() => Label;
}

/// <summary>Synthèse vocale : texte → fichier audio.</summary>
public interface ITts
{
    Task SynthesizeAsync(string voiceId, string text, string output, CancellationToken ct);
}

/// <summary>
/// Voix off gratuites : voix neuronales de Microsoft Edge, via l'outil libre edge-tts.
/// edge-tts tourne dans un petit Python portable téléchargé une seule fois dans le profil de l'utilisateur
/// (rien n'est installé dans Windows). Les phrases déjà dites sont gardées en cache.
/// </summary>
public sealed class Voices : ITts
{
    public const string DefaultFr = "fr-FR-RemyMultilingualNeural";
    public const string DefaultEn = "en-US-AndrewMultilingualNeural";

    public static readonly VoiceOption[] All =
    {
        new("fr-FR-RemyMultilingualNeural", "Rémy (homme, très naturel)", Lang.Fr),
        new("fr-FR-VivienneMultilingualNeural", "Vivienne (femme, très naturelle)", Lang.Fr),
        new("fr-FR-HenriNeural", "Henri (homme)", Lang.Fr),
        new("fr-FR-DeniseNeural", "Denise (femme)", Lang.Fr),
        new("fr-FR-EloiseNeural", "Éloïse (femme, jeune)", Lang.Fr),
        new("en-US-AndrewMultilingualNeural", "Andrew (man, very natural)", Lang.En),
        new("en-US-AvaMultilingualNeural", "Ava (woman, very natural)", Lang.En),
        new("en-US-BrianMultilingualNeural", "Brian (man, casual)", Lang.En),
        new("en-US-EmmaMultilingualNeural", "Emma (woman, cheerful)", Lang.En),
        new("en-US-ChristopherNeural", "Christopher (man, deep)", Lang.En),
        new("en-GB-RyanNeural", "Ryan (man, British)", Lang.En),
        new("en-GB-SoniaNeural", "Sonia (woman, British)", Lang.En),
    };

    public static string SampleText(Lang l) => l == Lang.Fr
        ? "Tu cherches la Declasse Martha's Vamos ? Sur la carte, c'est pile sous le repère. Et la voilà !"
        : "Looking for the Declasse Martha's Vamos? On the map, it's right under the marker. And here it is!";

    const string PyVersion = "3.12.8";
    static string PyUrl => $"https://www.python.org/ftp/python/{PyVersion}/python-{PyVersion}-embed-amd64.zip";
    const string GetPipUrl = "https://bootstrap.pypa.io/get-pip.py";

    static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer");
    static string PyDir => Path.Combine(Root, "voice-python");
    static string PyExe => Path.Combine(PyDir, "python.exe");
    static string CacheDir => Path.Combine(Root, "voice-cache");
    static string Marker => Path.Combine(PyDir, "edge-tts.ok");

    /// <summary>Le moteur de voix est-il déjà installé ?</summary>
    public static bool Installed => File.Exists(PyExe) && File.Exists(Marker);

    public string Rate { get; set; } = "+4%";
    bool _upgraded;

    /// <summary>Installe Python portable + edge-tts (≈ 30 Mo, une seule fois).</summary>
    public static async Task InstallAsync(IProgress<(double p, string label)>? progress, CancellationToken ct)
    {
        if (Installed) return;
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("La voix off s'installe sous Windows.");
        Directory.CreateDirectory(PyDir);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GtaClipNamer");

        if (!File.Exists(PyExe))
        {
            progress?.Report((0.05, "Téléchargement de Python portable…"));
            var zip = Path.Combine(PyDir, "python.zip");
            await File.WriteAllBytesAsync(zip, await http.GetByteArrayAsync(PyUrl, ct), ct);
            ZipFile.ExtractToDirectory(zip, PyDir, overwriteFiles: true);
            File.Delete(zip);
            // active "import site" pour que pip et les modules installés soient trouvés
            foreach (var pth in Directory.GetFiles(PyDir, "python*._pth"))
            {
                var lines = File.ReadAllLines(pth).Select(l => l.Trim() == "#import site" ? "import site" : l).ToList();
                if (!lines.Contains("import site")) lines.Add("import site");
                File.WriteAllLines(pth, lines);
            }
        }
        progress?.Report((0.35, "Installation de pip…"));
        var getPip = Path.Combine(PyDir, "get-pip.py");
        await File.WriteAllBytesAsync(getPip, await http.GetByteArrayAsync(GetPipUrl, ct), ct);
        await RunPyAsync(new[] { getPip, "--no-warn-script-location", "--disable-pip-version-check" }, ct, throwOnError: true);
        progress?.Report((0.7, "Installation de edge-tts…"));
        await RunPyAsync(new[] { "-m", "pip", "install", "--no-warn-script-location", "--disable-pip-version-check", "edge-tts" }, ct, throwOnError: true);
        File.WriteAllText(Marker, DateTime.Now.ToString("s"));
        progress?.Report((1, "Voix prêtes."));
    }

    static async Task<(int code, string log)> RunPyAsync(IEnumerable<string> args, CancellationToken ct, bool throwOnError = false)
    {
        var psi = new ProcessStartInfo(PyExe)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = PyDir
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync(ct);
        var e = p.StandardError.ReadToEndAsync(ct);
        using (ct.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } }))
            await p.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        string log = (await o) + "\n" + (await e);
        if (throwOnError && p.ExitCode != 0)
            throw new InvalidOperationException("Installation des voix impossible :\n" + string.Join("\n", log.Split('\n').Where(l => l.Trim().Length > 0).TakeLast(6)));
        return (p.ExitCode, log);
    }

    static DateTime _last = DateTime.MinValue;
    static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Une demande à la fois, espacées d'au moins une seconde (évite d'être bloqué par le service).</summary>
    static async Task Throttle(CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var wait = _last.AddSeconds(1.2) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _last = DateTime.UtcNow;
        }
        finally { Gate.Release(); }
    }

    static string Key(string voice, string rate, string text)
        => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(voice + "|" + rate + "|" + text)))[..20];

    /// <summary>Dit le texte avec la voix choisie et l'enregistre (mp3). Utilise le cache si la phrase a déjà été dite.</summary>
    public async Task SynthesizeAsync(string voiceId, string text, string output, CancellationToken ct)
    {
        if (!Installed) throw new InvalidOperationException("Les voix ne sont pas installées (Réglages → Voix off).");
        Directory.CreateDirectory(CacheDir);
        var cached = Path.Combine(CacheDir, Key(voiceId, Rate, text) + ".mp3");
        if (!File.Exists(cached) || new FileInfo(cached).Length < 1000)
        {
            var txt = Path.Combine(CacheDir, Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(txt, text, new UTF8Encoding(false));
            try
            {
                // le service gratuit coupe parfois (surcharge, trop de demandes d'affilée) : on attend et on réessaie
                int[] waits = { 2, 4, 8, 15, 25 };
                for (int attempt = 0; ; attempt++)
                {
                    await Throttle(ct);
                    var (code, log) = await RunPyAsync(new[] { "-m", "edge_tts", "--voice", voiceId, "--rate=" + Rate, "--file", txt, "--write-media", cached }, ct);
                    if (code == 0 && File.Exists(cached) && new FileInfo(cached).Length > 1000) break;
                    try { File.Delete(cached); } catch { }
                    bool serviceHiccup = log.Contains("ConnectionClosed") || log.Contains("1006") || log.Contains("NoAudioReceived") || log.Contains("WSServerHandshakeError") || log.Contains("TimeoutError");
                    if (!serviceHiccup && !_upgraded)
                    {
                        // le protocole change parfois : on met edge-tts à jour une fois, puis on réessaie
                        _upgraded = true;
                        await RunPyAsync(new[] { "-m", "pip", "install", "-U", "--no-warn-script-location", "--disable-pip-version-check", "edge-tts" }, ct);
                        continue;
                    }
                    if (attempt >= waits.Length)
                        throw new InvalidOperationException("La voix n'a pas pu être générée (connexion Internet ou service des voix saturé, réessaie dans quelques minutes) :\n" +
                            string.Join("\n", log.Split('\n').Where(l => l.Trim().Length > 0).TakeLast(3)));
                    await Task.Delay(TimeSpan.FromSeconds(waits[attempt]), ct);
                }
            }
            finally { try { File.Delete(txt); } catch { } }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        File.Copy(cached, output, overwrite: true);
    }
}

/// <summary>Placement des phrases de voix off dans le temps.</summary>
public static class VoicePlacement
{
    /// <summary>
    /// Place les phrases : chacune à son instant, sans chevauchement, et la dernière finit avant la fin de la
    /// vidéo (on avance les phrases si besoin au lieu de couper la fin).
    /// </summary>
    public static List<(string file, double at)> Place(IList<(string file, double at, double dur)> lines, double total, double gap = 0.15, double tail = 0.4)
    {
        int n = lines.Count;
        var at = new double[n];
        double prevEnd = 0;
        for (int i = 0; i < n; i++) { at[i] = Math.Max(lines[i].at, prevEnd + (i == 0 ? 0 : gap)); prevEnd = at[i] + lines[i].dur; }
        double limit = total - tail;
        for (int i = n - 1; i >= 0; i--)
        {
            if (at[i] + lines[i].dur > limit) at[i] = limit - lines[i].dur;
            limit = at[i] - gap;
        }
        var res = new List<(string, double)>();
        for (int i = 0; i < n; i++)
            if (at[i] >= 0) res.Add((lines[i].file, at[i]));   // phrase impossible à caser (vidéo trop courte) : ignorée
        return res;
    }
}
