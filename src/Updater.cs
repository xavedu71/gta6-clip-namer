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
        Process.Start(new ProcessStartInfo(path, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = true });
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

/// <summary>Fenêtre « Mise à jour disponible ».</summary>
public sealed class UpdateDialog : GlassForm
{
    readonly UpdateInfo _u;
    readonly Button _install = new(), _later = new();
    readonly ProgressBar _bar = new();
    readonly Label _status = new();
    CancellationTokenSource? _cts;

    public UpdateDialog(UpdateInfo u)
    {
        _u = u;
        Text = "Clip Namer — mise à jour";
        Icon = Theme.LoadIcon();
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
        ClientSize = new Size(560, 400);
        Theme.DarkTitleBar(this);
        BackColor = Theme.Bg; ForeColor = Theme.Ink; Font = Theme.Body(10.5f);
        TopMost = true;

        var strip = new SunsetStrip();
        var title = new Label { Text = "MISE À JOUR DISPONIBLE", Font = Theme.Display(30f), ForeColor = Theme.Ink, AutoSize = true, Location = new Point(24, 22) };
        var line = new Label
        {
            Text = $"La version {u.Version} est sortie (tu as la {Updater.CurrentText}).",
            Font = Theme.BodyStrong(11.5f), ForeColor = Theme.Gold, AutoSize = true, Location = new Point(26, 74)
        };
        var notes = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
            BackColor = Theme.Surface, ForeColor = Theme.Ink, Font = Theme.Body(10.5f),
            Location = new Point(26, 108), Size = new Size(508, 180),
            Text = string.IsNullOrWhiteSpace(u.Notes) ? "Améliorations et corrections." : u.Notes.Replace("\n", Environment.NewLine)
        };
        _bar.Location = new Point(26, 300); _bar.Size = new Size(508, 8); _bar.Visible = false; _bar.Maximum = 1000;
        _status.Location = new Point(26, 312); _status.AutoSize = true; _status.ForeColor = Theme.Muted; _status.Font = Theme.Body(9.5f);

        bool canInstall = u.SetupUrl != null;
        Theme.Primary(_install, canInstall ? "Installer maintenant" : "Ouvrir la page de téléchargement");
        Theme.Secondary(_later, "Plus tard");
        _install.Location = new Point(26, 342);
        _later.Location = new Point(300, 342);
        _install.Click += async (_, _) => await InstallAsync();
        _later.Click += (_, _) => { Updater.Snooze(_u); Close(); };
        Controls.AddRange(new Control[] { strip, title, line, notes, _bar, _status, _install, _later });
        Shown += (_, _) => { _later.Left = _install.Right + 10; _install.Focus(); };
        FormClosing += (_, _) => _cts?.Cancel();
    }

    async Task InstallAsync()
    {
        if (_u.SetupUrl == null) { Updater.OpenReleasePage(_u.PageUrl); Close(); return; }
        _install.Enabled = _later.Enabled = false;
        _bar.Visible = true;
        _status.Text = "Téléchargement de la mise à jour…";
        _cts = new CancellationTokenSource();
        try
        {
            var prog = new Progress<double>(p => { _bar.Value = (int)(p * 1000); _status.Text = $"Téléchargement… {p:P0}"; });
            if (await Updater.DownloadAndInstallAsync(_u, prog, _cts.Token))
            {
                _status.Text = "Installation en cours, le logiciel va se relancer…";
                await Task.Delay(800);
                Application.Exit();
            }
        }
        catch (Exception ex)
        {
            _status.Text = "Échec du téléchargement : " + ex.Message;
            _install.Text = "Ouvrir la page de téléchargement";
            _install.Enabled = _later.Enabled = true;
            _install.Click += (_, _) => Updater.OpenReleasePage(_u.PageUrl);
        }
    }
}

/// <summary>
/// Mode « --check-update » (lancé à l'ouverture de session) : pas de fenêtre ; si une mise à jour existe,
/// notification Windows + icône dans la barre des tâches jusqu'à ce que tu choisisses.
/// </summary>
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
        _tray.Icon = Theme.LoadIcon() ?? SystemIcons.Application;
        _tray.Text = "GTA VI Clip Namer";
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
        _tray.ShowBalloonTip(15000, "Hey ! Une mise à jour de Clip Namer est dispo",
            $"La version {_u.Version} est prête (tu as la {Updater.CurrentText}). Clique ici pour l'installer.", ToolTipIcon.Info);
        _timeout.Start();
    }

    void ShowDialog()
    {
        if (_u == null) return;
        _timeout.Stop();
        using var dlg = new UpdateDialog(_u);
        dlg.ShowDialog();
        Quit();
    }

    void Quit()
    {
        _tray.Visible = false;
        _tray.Dispose();
        ExitThread();
    }
}
