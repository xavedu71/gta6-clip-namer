using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace GtaClipNamer;

/// <summary>Charte « Leonida » : couleurs du thème Nuit et polices libres intégrées (Bebas Neue, Barlow).</summary>
public static class Theme
{
    // ---- couleurs (tokens Leonida, thème Nuit) ----
    public static readonly Color Bg = Hex("#0f0a1e"), Surface = Hex("#1a1330"), Raised = Hex("#261c45"), Line = Hex("#3a2d63");
    public static readonly Color Ink = Hex("#f7f0ff"), Muted = Hex("#b3a6d6");
    public static readonly Color Cobalt = Hex("#5577ff"), Magenta = Hex("#e0359b"), Pink = Hex("#ff5aa8"), Orange = Hex("#ff8a3d");
    public static readonly Color Gold = Hex("#ffc531"), Teal = Hex("#26d0ce");
    public static readonly Color Success = Hex("#3dd68c"), Warning = Hex("#ffc531"), Danger = Hex("#ff5c70"), OnAccent = Hex("#0f0a1e");

    public static Color Hex(string h) => ColorTranslator.FromHtml(h);

    // ---- polices ----
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern int AddFontResourceEx(string name, uint fl, IntPtr res);
    private const uint FR_PRIVATE = 0x10;
    private static readonly PrivateFontCollection Pfc = new();
    private static bool _loaded;

    /// <summary>Extrait les polices dans le profil de l'utilisateur et les rend utilisables par le programme.</summary>
    public static void LoadFonts()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "fonts");
            Directory.CreateDirectory(dir);
            var asm = typeof(Theme).Assembly;
            foreach (var name in new[] { "BebasNeue-Regular.ttf", "Barlow-Regular.ttf", "Barlow-SemiBold.ttf", "BarlowCondensed-SemiBold.ttf" })
            {
                try
                {
                    var path = Path.Combine(dir, name);
                    using var s = asm.GetManifestResourceStream("fonts." + name);
                    if (s == null) continue;
                    if (!File.Exists(path) || new FileInfo(path).Length != s.Length)
                        using (var f = File.Create(path)) s.CopyTo(f);
                    AddFontResourceEx(path, FR_PRIVATE, IntPtr.Zero);   // pour le rendu GDI des contrôles
                    Pfc.AddFontFile(path);                              // pour GDI+
                }
                catch { /* police indisponible : repli sur Segoe UI */ }
            }
        }
        catch { }
    }

    private static Font Make(string family, float size, FontStyle style, string fallback)
    {
        var fam = Pfc.Families.FirstOrDefault(f => f.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
        try { return fam != null ? new Font(fam, size, style) : new Font(fallback, size, style); }
        catch { return new Font(fallback, size, style); }
    }

    /// <summary>Famille de police (pour dessiner du texte en contour/halo dans les images de montage).</summary>
    public static FontFamily Family(string name, string fallback = "Segoe UI")
    {
        var fam = Pfc.Families.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (fam != null) return fam;
        try { return new FontFamily(fallback); } catch { return FontFamily.GenericSansSerif; }
    }
    public static FontFamily DisplayFamily => Family("Bebas Neue", "Impact");
    public static FontFamily StrongFamily => Family("Barlow SemiBold", "Segoe UI Semibold");
    public static FontFamily LabelFamily => Family("Barlow Condensed SemiBold", "Segoe UI Semibold");

    /// <summary>Titres (Bebas Neue, toujours en majuscules).</summary>
    public static Font Display(float size) => Make("Bebas Neue", size, FontStyle.Regular, "Segoe UI Semibold");
    public static Font Body(float size) => Make("Barlow", size, FontStyle.Regular, "Segoe UI");
    public static Font BodyStrong(float size) => Make("Barlow SemiBold", size, FontStyle.Regular, "Segoe UI Semibold");
    public static Font Label(float size) => Make("Barlow Condensed SemiBold", size, FontStyle.Regular, "Segoe UI Semibold");
    public static Font Mono(float size) => new("Consolas", size);

    // ---- ressources ----
    public static Image? LoadImage(string resource)
    {
        try
        {
            using var s = typeof(Theme).Assembly.GetManifestResourceStream(resource);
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
            using var s = typeof(Theme).Assembly.GetManifestResourceStream("assets.app.ico");
            return s == null ? null : new Icon(s);
        }
        catch { return null; }
    }

    // ---- boutons ----
    public static void Primary(Button b, string text)
    {
        Style(b, text, Pink, OnAccent, Magenta);
        b.Font = BodyStrong(11f);
    }

    public static void Secondary(Button b, string text) => Style(b, text, Raised, Ink, Line);

    public static void Style(Button b, string text, Color back, Color fore, Color hover)
    {
        b.Text = text; b.AutoSize = true; b.FlatStyle = FlatStyle.Flat; b.BackColor = back; b.ForeColor = fore;
        b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = hover;
        b.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(hover, 0.05f);
        b.Padding = new Padding(10, 4, 10, 4); b.Margin = new Padding(0, 0, 8, 0); b.Cursor = Cursors.Hand;
        b.Font = Body(10.5f);
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>Fine bande au dégradé du coucher de soleil (cobalt → magenta → rose → orange).</summary>
public sealed class SunsetStrip : Control
{
    public SunsetStrip() { Height = 4; Dock = DockStyle.Top; DoubleBuffered = true; }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0) return;
        using var br = new LinearGradientBrush(ClientRectangle, Theme.Cobalt, Theme.Orange, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = new[] { Theme.Cobalt, Theme.Magenta, Theme.Pink, Theme.Orange },
                Positions = new[] { 0f, 0.4f, 0.6f, 1f }
            }
        };
        e.Graphics.FillRectangle(br, ClientRectangle);
    }
}

/// <summary>Écran d'accueil quand la liste est vide : panorama de Vice City + enseigne néon + invitation à déposer.</summary>
public sealed class WelcomePanel : Control
{
    private readonly Image? _bg = Theme.LoadImage("assets.accueil.jpg");
    private readonly Image? _logo = Theme.LoadImage("assets.logo-neon.jpg");
    private readonly Font _title = Theme.Display(34f);
    private readonly Font _sub = Theme.Body(12f);

    public WelcomePanel()
    {
        DoubleBuffered = true; Dock = DockStyle.Fill; BackColor = Theme.Bg; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Theme.Bg);

        // panorama en "cover", calé en bas (la ville et la mer restent visibles)
        if (_bg != null && Width > 0 && Height > 0)
        {
            float s = Math.Max((float)Width / _bg.Width, (float)Height / _bg.Height);
            float w = _bg.Width * s, h = _bg.Height * s;
            g.DrawImage(_bg, (Width - w) / 2f, Height - h, w, h);
            using var veil = new SolidBrush(Color.FromArgb(70, Theme.Bg));
            g.FillRectangle(veil, ClientRectangle);
        }

        // enseigne néon (logo) au centre, coins arrondis + liseré rose
        float y = Height * 0.07f;
        if (_logo != null)
        {
            float lw = Math.Min(560f, Width * 0.46f), lh = lw * _logo.Height / _logo.Width;
            if (lh > Height * 0.5f) { lh = Height * 0.5f; lw = lh * _logo.Width / _logo.Height; }
            var r = new RectangleF((Width - lw) / 2f, y, lw, lh);
            using (var path = Theme.Rounded(r, 12))
            {
                g.SetClip(path);
                g.DrawImage(_logo, r);
                g.ResetClip();
                using var pen = new Pen(Color.FromArgb(200, Theme.Pink), 2f);
                g.DrawPath(pen, path);
            }
            y = r.Bottom + 22;
        }

        // invitation
        var title = "GLISSE TES CLIPS ET CAPTURES ICI";
        var ts = g.MeasureString(title, _title);
        using (var shadow = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
            g.DrawString(title, _title, shadow, (Width - ts.Width) / 2f + 2, y + 2);
        using (var ink = new SolidBrush(Theme.Ink))
            g.DrawString(title, _title, ink, (Width - ts.Width) / 2f, y);
        y += ts.Height;
        var sub = "Clips MP4 / WebM et captures JPG / PNG, ou tout le dossier PS5 de la clé USB  •  ou clique ici";
        var ss = g.MeasureString(sub, _sub);
        using (var muted = new SolidBrush(Theme.Muted))
            g.DrawString(sub, _sub, muted, (Width - ss.Width) / 2f, y);
    }
}
