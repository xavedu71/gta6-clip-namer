using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GtaClipNamer;

public sealed record UpdateInfo(Version Version, string Tag, string Notes, string? SetupUrl, string PageUrl);

/// <summary>Vérifie la dernière version publiée sur GitHub, télécharge et lance l'installateur.</summary>
public static class Updater
{
    public const string Repo = "xavedu71/gta6-clip-namer";
    const string Api = "https://api.github.com/repos/" + Repo + "/releases/latest";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";

    public static Version Current
    {
        get
        {
            var v = typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Current.Build}";

    /// <summary>Installé avec l'installateur (sinon : version portable).</summary>
    public static bool IsInstalled
    {
        get
        {
            var programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
            return AppContext.BaseDirectory.StartsWith(programs, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Renvoie la nouvelle version si elle est plus récente que celle-ci, sinon null (ou en cas d'erreur réseau).</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("GtaClipNamer/" + CurrentText);
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = await http.GetStringAsync(Api, ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;
            v = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            if (v <= Current) return null;

            string? setup = null;
            if (root.TryGetProperty("assets", out var assets))
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString() ?? "";
                    if (name.StartsWith("GtaClipNamer-Setup", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        setup = a.GetProperty("browser_download_url").GetString();
                }
            var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? ReleasesPage : ReleasesPage;
            return new UpdateInfo(v, tag, CleanNotes(notes), setup, page);
        }
        catch { return null; }
    }

    /// <summary>Garde la partie « Nouveautés » des notes de version, sans la syntaxe markdown.</summary>
    static string CleanNotes(string md)
    {
        var text = md.Replace("\r", "");
        int cut = text.IndexOf("## Télécharger", StringComparison.OrdinalIgnoreCase);
        if (cut > 0) text = text[..cut];
        text = Regex.Replace(text, @"^#+\s*", "", RegexOptions.Multiline);
        text = Regex.Replace(text, @"\*\*(.+?)\*\*", "$1");
        text = Regex.Replace(text, @"^\s*[-*]\s+", "•  ", RegexOptions.Multiline);
        return text.Trim();
    }

    /// <summary>Télécharge l'installateur puis le lance en mode silencieux (il relance le logiciel à la fin).</summary>
    public static async Task<bool> DownloadAndInstallAsync(UpdateInfo u, IProgress<double> progress, CancellationToken ct)
    {
        if (u.SetupUrl == null) return false;
        var path = Path.Combine(Path.GetTempPath(), $"GtaClipNamer-Setup-{u.Version}.exe");
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("GtaClipNamer/" + CurrentText);
            using var resp = await http.GetAsync(u.SetupUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1, done = 0;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(path);
            var buf = new byte[81920];
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress.Report((double)done / total);
            }
        }
        // installation invisible (aucune fenêtre d'installateur) : l'appli affiche elle-même la progression,
        // se ferme, et l'installateur la relance une fois la mise à jour posée
        Process.Start(new ProcessStartInfo(path, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /SP-") { UseShellExecute = true });
        return true;
    }

    public static void OpenReleasePage(string? url = null)
    {
        try { Process.Start(new ProcessStartInfo(url ?? ReleasesPage) { UseShellExecute = true }); } catch { }
    }

    // ---- « Plus tard » : on ne redemande pas la même version avant le lendemain ----
    static string SettingsFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "update.txt");

    public static void Snooze(UpdateInfo u)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
            File.WriteAllText(SettingsFile, $"{u.Version}|{DateTime.Now.AddHours(20):O}");
        }
        catch { }
    }

    public static bool IsSnoozed(UpdateInfo u)
    {
        try
        {
            if (!File.Exists(SettingsFile)) return false;
            var p = File.ReadAllText(SettingsFile).Split('|');
            return p.Length == 2 && p[0] == u.Version.ToString() && DateTime.TryParse(p[1], null, System.Globalization.DateTimeStyles.RoundtripKind, out var until) && DateTime.Now < until;
        }
        catch { return false; }
    }
}

public sealed class UpdateNotifierContext : ApplicationContext
{
    readonly NotifyIcon _tray = new();
    readonly System.Windows.Forms.Timer _timeout = new() { Interval = 30 * 60 * 1000 };
    UpdateInfo? _u;

    public UpdateNotifierContext()
    {
        // pas de fenêtre ici : on installe le contexte WinForms pour que la suite reste sur le fil de l'interface
        if (SynchronizationContext.Current is not WindowsFormsSynchronizationContext)
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        _tray.Icon = Brand.LoadIcon() ?? SystemIcons.Application;
        _tray.Text = "Leonida Studio";
        _timeout.Tick += (_, _) => Quit();
        _ = RunAsync();
    }

    async Task RunAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(20));   // laisse Windows et le réseau démarrer
        _u = await Updater.CheckAsync();
        if (_u == null || Updater.IsSnoozed(_u)) { Quit(); return; }

        var menu = new ContextMenuStrip();
        menu.Items.Add("Installer la mise à jour", null, (_, _) => ShowDialog());
        menu.Items.Add("Plus tard", null, (_, _) => { Updater.Snooze(_u); Quit(); });
        _tray.ContextMenuStrip = menu;
        _tray.Visible = true;
        _tray.BalloonTipClicked += (_, _) => ShowDialog();
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowDialog(); };
        _tray.ShowBalloonTip(15000, "Hey ! Une mise à jour de Leonida Studio est dispo",
            $"La version {_u.Version} est prête (tu as la {Updater.CurrentText}). Clique ici pour l'installer.", ToolTipIcon.Info);
        _timeout.Start();
    }

    /// <summary>Installe directement (la fenêtre de mise à jour est désormais dans l'appli elle-même).</summary>
    async void ShowDialog()
    {
        if (_u == null) return;
        _timeout.Stop();
        _tray.ShowBalloonTip(8000, "Leonida Studio", $"Téléchargement de la version {_u.Version}…", ToolTipIcon.Info);
        try
        {
            if (!await Updater.DownloadAndInstallAsync(_u, new Progress<double>(_ => { }), CancellationToken.None))
                Updater.OpenReleasePage(_u.PageUrl);
        }
        catch { Updater.OpenReleasePage(_u.PageUrl); }
        Quit();
    }

    void Quit()
    {
        _tray.Visible = false;
        _tray.Dispose();
        ExitThread();
    }
}
