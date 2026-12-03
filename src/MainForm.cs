using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace GtaClipNamer;

/// <summary>
/// Fenêtre de Leonida Studio : un WebView2 plein cadre qui affiche l'interface HTML (dossier ui/).
/// Fenêtre sans barre Windows (barre de titre dessinée par la page : réduire, agrandir, fermer) mais avec le cadre natif
/// conservé en coulisses : ombre, coins arrondis de Windows 11, aimantation et Win+flèches fonctionnent.
/// </summary>
public sealed class MainForm : Form
{
    readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    WebBridge? _bridge;
    readonly string? _dataDir;
    readonly System.Windows.Forms.Timer _usbDelay = new() { Interval = 1500 };

    /// <summary>Page prête (utilisé par l'autotest).</summary>
    public TaskCompletionSource Ready { get; } = new();
    public WebView2 Web => _web;
    public WebBridge? Bridge => _bridge;

    public MainForm(string? userDataDir = null)
    {
        _dataDir = userDataDir;
        Text = AppInfo.Name;
        Icon = Brand.LoadIcon();
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 620);
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1600, 900);
        Size = new Size(Math.Min(1440, wa.Width - 40), Math.Min(920, wa.Height - 40));
        BackColor = Color.FromArgb(42, 20, 82);
        FormBorderStyle = FormBorderStyle.Sizable;
        _web.DefaultBackgroundColor = Color.FromArgb(42, 20, 82);   // pas de flash blanc au démarrage
        Controls.Add(_web);
        _usbDelay.Tick += (_, _) => { _usbDelay.Stop(); _bridge?.ScanUsb(announce: true); };
        Load += async (_, _) => await InitAsync();
        Resize += (_, _) => _bridge?.NotifyWindowState();
    }

    async Task InitAsync()
    {
        try
        {
            var data = _dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "webview");
            var opts = new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection --autoplay-policy=no-user-gesture-required");
            var env = await CoreWebView2Environment.CreateAsync(null, data, opts);
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(this, "Leonida Studio a besoin du composant Microsoft Edge WebView2 (inclus dans Windows 10/11 à jour).\n\n" +
                "Installe-le depuis https://go.microsoft.com/fwlink/p/?LinkId=2124703 puis relance l'appli.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        var wv = _web.CoreWebView2;
        var s = wv.Settings;
        // clic droit : menu Couper / Copier / Coller seulement dans les champs de saisie (coller une clé API…)
        s.AreDefaultContextMenusEnabled = true;
        wv.ContextMenuRequested += (_, e) =>
        {
            if (!e.ContextMenuTarget.IsEditable) { e.Handled = true; return; }
            var keep = new HashSet<string> { "cut", "copy", "paste", "pasteAndMatchStyle", "selectAll", "undo", "redo" };
            for (int i = e.MenuItems.Count - 1; i >= 0; i--)
                if (!keep.Contains(e.MenuItems[i].Name)) e.MenuItems.RemoveAt(i);
        };
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
#if DEBUG
        s.AreDevToolsEnabled = true;
#else
        s.AreDevToolsEnabled = false;
#endif
        // l'interface est servie depuis le dossier ui/ à côté du programme (aucune requête réseau)
        var ui = UiFiles.Extract();
        WebBridge.UiDir = ui;
        wv.SetVirtualHostNameToFolderMapping(WebBridge.AppHost, ui, CoreWebView2HostResourceAccessKind.Allow);
        // liens externes : navigateur de Windows ; la fenêtre ne quitte jamais l'interface
        wv.NewWindowRequested += (_, e) => { e.Handled = true; OpenExternal(e.Uri); };
        wv.NavigationStarting += (_, e) =>
        {
            if (!e.Uri.StartsWith($"https://{WebBridge.AppHost}/", StringComparison.OrdinalIgnoreCase)) { e.Cancel = true; OpenExternal(e.Uri); }
        };
        wv.NavigationCompleted += (_, e) => { if (e.IsSuccess) Ready.TrySetResult(); };
        // moteur d'affichage planté (mémoire graphique, pilote…) : noté dans le journal et page rechargée au lieu d'un écran vide
        wv.ProcessFailed += (_, e) =>
        {
            RenameService.Journal($"WEBVIEW2 : processus {e.ProcessFailedKind} arrêté ({e.Reason}, code {e.ExitCode})");
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive
                or CoreWebView2ProcessFailedKind.FrameRenderProcessExited)
                BeginInvoke(new Action(() => { try { wv.Reload(); } catch { } }));
        };

        _bridge = new WebBridge(this, wv);
        _bridge.LoadDb();
        wv.Navigate($"https://{WebBridge.AppHost}/index.html");
        await Ready.Task;
        _bridge.ApplySources();
        _bridge.ScanUsb(announce: true);
        _ = _bridge.CheckUpdatesQuietAsync();
    }

    static void OpenExternal(string uri)
    {
        if (!uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _bridge?.Dispose();
        base.OnFormClosed(e);
    }

    // ===================================================================== cadre de fenêtre
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct NCCALCSIZE_PARAMS { public RECT R0, R1, R2; public IntPtr Pos; }
    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    const int WM_NCCALCSIZE = 0x83, WM_DEVICECHANGE = 0x219, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            var m = new MARGINS { L = 0, R = 0, T = 0, B = 1 };   // garde l'ombre de Windows
            DwmExtendFrameIntoClientArea(Handle, ref m);
            int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4);          // coins arrondis (Windows 11)
            int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            int border = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(Handle, 34, ref border, 4);   // pas de liseré de couleur
        }
        catch { }
        // force le recalcul du cadre (WM_NCCALCSIZE) dès la création
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0020);
    }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
        {
            // toute la fenêtre devient « client » (la page dessine sa barre de titre) ;
            // agrandie, Windows déborde de l'écran de l'épaisseur du cadre : on la retire
            if (WindowState == FormWindowState.Maximized)
            {
                var p = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(m.LParam);
                int fx = GetSystemMetrics(32) + GetSystemMetrics(92), fy = GetSystemMetrics(33) + GetSystemMetrics(92);
                p.R0.Left += fx; p.R0.Top += fy; p.R0.Right -= fx; p.R0.Bottom -= fy;
                Marshal.StructureToPtr(p, m.LParam, false);
            }
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == WM_DEVICECHANGE)
        {
            int ev = (int)m.WParam;
            if (ev == DBT_DEVICEARRIVAL) { _usbDelay.Stop(); _usbDelay.Start(); }   // laisse le lecteur se monter
            else if (ev == DBT_DEVICEREMOVECOMPLETE) _bridge?.ForgetUsb();
        }
        base.WndProc(ref m);
    }
}

/// <summary>Fichiers de l'interface, intégrés au programme : extraits dans le profil (un dossier par version).</summary>
public static class UiFiles
{
    public static string Extract()
    {
        var asm = typeof(UiFiles).Assembly;
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "ui", Updater.CurrentText);
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("ui/") || n.StartsWith("ui\\")))
        {
            var rel = name[3..].Replace('\\', '/');
            var target = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                using var s = asm.GetManifestResourceStream(name)!;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var f = File.Create(target);
                s.CopyTo(f);
            }
            catch { /* fichier ouvert : on garde la copie existante */ }
        }
        // dossier de travail du Mini-Maker (même adresse que la page : les images restent exportables depuis le canvas)
        try { var work = Path.Combine(dir, "work"); if (Directory.Exists(work)) Directory.Delete(work, true); Directory.CreateDirectory(work); } catch { }
        return dir;
    }
}
