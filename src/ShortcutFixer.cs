using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GtaClipNamer;

/// <summary>
/// Raccourcis Windows : supprime les anciens (GTA VI Clip Namer…) qui pointent vers l'app, met le nouveau logo
/// sur les raccourcis « Leonida Studio » et vide le cache d'icônes de Windows (sinon l'ancien logo reste affiché).
/// Une seule fois par version.
/// </summary>
public static class ShortcutFixer
{
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, uint flags, IntPtr a, IntPtr b);
    const int SHCNE_ASSOCCHANGED = 0x08000000;

    static string Marker => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "shortcuts.v");

    /// <summary>Fichier .ico du logo à côté de l'exe (un nouveau nom de fichier contourne le cache d'icônes).</summary>
    public static string IconPath
    {
        get
        {
            var p = Path.Combine(AppContext.BaseDirectory, "leonida.ico");
            if (File.Exists(p)) return p;
            // version portable : le logo est copié depuis l'exe
            p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "leonida.ico");
            try
            {
                if (!File.Exists(p))
                {
                    using var s = typeof(ShortcutFixer).Assembly.GetManifestResourceStream("assets.app.ico");
                    if (s != null) { Directory.CreateDirectory(Path.GetDirectoryName(p)!); using var f = File.Create(p); s.CopyTo(f); }
                }
            }
            catch { }
            return p;
        }
    }

    public static void RunOnce()
    {
        try
        {
            if (File.Exists(Marker) && File.ReadAllText(Marker).Trim() == Updater.CurrentText) return;
            var log = Fix();
            Directory.CreateDirectory(Path.GetDirectoryName(Marker)!);
            File.WriteAllText(Marker, Updater.CurrentText);
            if (log.Count > 0) RenameService.Journal("RACCOURCIS : " + string.Join(" | ", log));
        }
        catch (Exception ex) { RenameService.Journal("RACCOURCIS ERREUR : " + ex.Message); }
    }

    public static List<string> Fix()
    {
        var log = new List<string>();
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "GtaClipNamer.exe");
        var exeName = Path.GetFileName(exe);
        var ip = IconPath;
        var icon = File.Exists(ip) ? ip : exe;
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return log;
        dynamic shell = Activator.CreateInstance(shellType)!;
        var dirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"),
        };
        foreach (var dir in dirs.Where(d => d.Length > 0 && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IEnumerable<string> links;
            try { links = Directory.EnumerateFiles(dir, "*.lnk", SearchOption.TopDirectoryOnly).ToList(); } catch { continue; }
            foreach (var lnkPath in links)
            {
                try
                {
                    dynamic lnk = shell.CreateShortcut(lnkPath);
                    string target = lnk.TargetPath ?? "";
                    if (!string.Equals(Path.GetFileName(target), exeName, StringComparison.OrdinalIgnoreCase)) continue;
                    var name = Path.GetFileNameWithoutExtension(lnkPath);
                    bool pinned = dir.EndsWith("TaskBar", StringComparison.OrdinalIgnoreCase);
                    if (!pinned && !name.StartsWith(AppInfo.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(lnkPath);
                        log.Add("supprimé « " + name + " »");
                        continue;
                    }
                    string loc = lnk.IconLocation ?? "";
                    if (!loc.StartsWith(icon, StringComparison.OrdinalIgnoreCase))
                    {
                        lnk.IconLocation = icon + ",0";
                        lnk.Save();
                        log.Add("nouveau logo sur « " + name + " »");
                    }
                }
                catch { }
            }
        }
        // Windows garde les icônes en cache : on lui demande de les relire
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
        try
        {
            var ie4 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "ie4uinit.exe");
            if (File.Exists(ie4)) Process.Start(new ProcessStartInfo(ie4, "-show") { CreateNoWindow = true, UseShellExecute = false })?.WaitForExit(5000);
        }
        catch { }
        return log;
    }
}
