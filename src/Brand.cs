using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace GtaClipNamer;

/// <summary>
/// Identité visuelle des VIDÉOS produites (couleurs Leonida, polices Bebas Neue / Barlow intégrées, images de l'appli).
/// L'interface, elle, est en HTML/CSS (dossier ui/) : rien ici ne la concerne.
/// </summary>
public static class Brand
{
    // ---- couleurs des incrustations vidéo (charte Leonida, inchangées) ----
    public static readonly Color Bg = Hex("#0f0a1e"), Surface = Hex("#1a1330"), Raised = Hex("#261c45"), Line = Hex("#3a2d63");
    public static readonly Color Ink = Hex("#f7f0ff"), Muted = Hex("#b3a6d6");
    public static readonly Color Cobalt = Hex("#5577ff"), Magenta = Hex("#e0359b"), Pink = Hex("#ff5aa8"), Orange = Hex("#ff8a3d");
    public static readonly Color Gold = Hex("#ffc531"), Teal = Hex("#26d0ce");
    public static readonly Color Success = Hex("#3dd68c"), Warning = Hex("#ffc531"), Danger = Hex("#ff5c70"), OnAccent = Hex("#0f0a1e");

    public static Color Hex(string hex)
    {
        hex = hex.TrimStart('#');
        return Color.FromArgb(Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex[2..4], 16), Convert.ToInt32(hex[4..6], 16));
    }

    // ---- polices intégrées ----
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    static extern int AddFontResourceEx(string name, uint fl, IntPtr res);
    const uint FR_PRIVATE = 0x10;

    static readonly PrivateFontCollection Pfc = new();
    static bool _loaded;

    /// <summary>Extrait les polices dans le profil de l'utilisateur et les rend utilisables pour dessiner les incrustations.</summary>
    public static void LoadFonts()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "fonts");
            Directory.CreateDirectory(dir);
            var asm = typeof(Brand).Assembly;
            foreach (var name in new[] { "BebasNeue-Regular.ttf", "Barlow-Regular.ttf", "Barlow-SemiBold.ttf", "BarlowCondensed-SemiBold.ttf" })
            {
                try
                {
                    var path = Path.Combine(dir, name);
                    using var s = asm.GetManifestResourceStream("fonts." + name);
                    if (s == null) continue;
                    if (!File.Exists(path) || new FileInfo(path).Length != s.Length)
                        using (var f = File.Create(path)) s.CopyTo(f);
                    if (OperatingSystem.IsWindows()) AddFontResourceEx(path, FR_PRIVATE, IntPtr.Zero);
                    Pfc.AddFontFile(path);
                }
                catch { /* police indisponible : repli */ }
            }
        }
        catch { }
    }

    public static FontFamily Family(string name, string fallback = "Segoe UI")
    {
        var fam = Pfc.Families.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (fam != null) return fam;
        try { return new FontFamily(fallback); } catch { return FontFamily.GenericSansSerif; }
    }
    public static FontFamily DisplayFamily => Family("Bebas Neue", "Impact");
    public static FontFamily StrongFamily => Family("Barlow SemiBold", "Segoe UI Semibold");
    public static FontFamily LabelFamily => Family("Barlow Condensed SemiBold", "Segoe UI Semibold");

    // ---- ressources ----
    public static Image? LoadImage(string resource)
    {
        try
        {
            using var s = typeof(Brand).Assembly.GetManifestResourceStream(resource);
            if (s == null) return null;
            var ms = new MemoryStream(); s.CopyTo(ms); ms.Position = 0;
            return Image.FromStream(ms);
        }
        catch { return null; }
    }

    public static Icon? LoadIcon()
    {
        try
        {
            using var s = typeof(Brand).Assembly.GetManifestResourceStream("assets.app.ico");
            return s == null ? null : new Icon(s);
        }
        catch { return null; }
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Max(0.1f, radius * 2);
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

