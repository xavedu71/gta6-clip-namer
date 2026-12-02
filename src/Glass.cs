using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;

namespace GtaClipNamer;

/// <summary>Ambiance de l'interface.</summary>
public enum UiMode { Sunset, OceanDay }

/// <summary>Couleurs fixes des vidéos (charte Leonida d'origine) : l'interface peut changer, les vidéos gardent leur identité.</summary>
public static class Brand
{
    public static readonly Color Bg = Theme.Hex("#0f0a1e"), Surface = Theme.Hex("#1a1330"), Raised = Theme.Hex("#261c45"), Line = Theme.Hex("#3a2d63");
    public static readonly Color Ink = Theme.Hex("#f7f0ff"), Muted = Theme.Hex("#b3a6d6");
    public static readonly Color Cobalt = Theme.Hex("#5577ff"), Magenta = Theme.Hex("#e0359b"), Pink = Theme.Hex("#ff5aa8"), Orange = Theme.Hex("#ff8a3d");
    public static readonly Color Gold = Theme.Hex("#ffc531"), Teal = Theme.Hex("#26d0ce");
}

/// <summary>Réglages de l'interface (ambiance), gardés dans le profil.</summary>
public sealed class UiSettings
{
    public UiMode Mode { get; set; } = UiMode.Sunset;
    static string PathOf => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "ui.json");

    public static UiSettings Load()
    {
        try { if (File.Exists(PathOf)) return JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(PathOf)) ?? new(); } catch { }
        return new();
    }

    public void Save()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(PathOf)!); File.WriteAllText(PathOf, JsonSerializer.Serialize(this)); } catch { }
    }
}

/// <summary>
/// « Verre fluide » façon iOS 26 dans WinForms : un décor Vice City dessiné (dégradé du crépuscule, soleil, palmiers flous),
/// une copie très floutée de ce décor que chaque panneau de verre recopie derrière lui, une teinte, un liseré clair
/// et un reflet en haut. Les conteneurs deviennent transparents pour laisser voir le décor.
/// </summary>
public static class Glass
{
    // ------------------------------------------------------------------ décor
    sealed record Scene(Bitmap Sharp, Bitmap Blurred);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, Scene> Scenes = new();

    /// <summary>Teinte du verre (alpha, couleur) selon l'ambiance.</summary>
    public static Color Tint => Theme.Mode == UiMode.Sunset ? Color.FromArgb(78, 35, 20, 65) : Color.FromArgb(92, 14, 44, 78);
    public static Color TintStrong => Theme.Mode == UiMode.Sunset ? Color.FromArgb(120, 30, 16, 58) : Color.FromArgb(130, 12, 38, 70);

    /// <summary>Dessine le décor (net et flou) à la taille demandée.</summary>
    public static (Bitmap sharp, Bitmap blurred) Render(Size size)
    {
        int w = Math.Max(64, size.Width), h = Math.Max(64, size.Height);
        // décor dessiné en basse définition puis agrandi : les palmiers sont doux, le rendu est rapide
        using var low = new Bitmap(Math.Max(32, w / 3), Math.Max(32, h / 3), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(low)) DrawScene(g, low.Width, low.Height);
        var sharp = Scale(low, w, h);
        using var tiny = Scale(low, Math.Max(8, w / 24), Math.Max(8, h / 24));
        var blurred = Scale(tiny, w, h);
        return (sharp, blurred);
    }

    static Bitmap Scale(Bitmap src, int w, int h)
    {
        var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(b);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var ia = new ImageAttributes();
        ia.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
        return b;
    }

    static void DrawScene(Graphics g, int w, int h)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var full = new Rectangle(0, 0, w, h);
        bool sunset = Theme.Mode == UiMode.Sunset;
        // ciel
        using (var sky = new LinearGradientBrush(full, Color.Black, Color.Black, LinearGradientMode.Vertical))
        {
            sky.InterpolationColors = sunset
                ? new ColorBlend { Colors = new[] { Theme.Hex("#4B23B8"), Theme.Hex("#6C3CE9"), Theme.Hex("#FF4E9B"), Theme.Hex("#FF8A4C"), Theme.Hex("#2EC4F1"), Theme.Hex("#1B3F8F") },
                                   Positions = new[] { 0f, 0.22f, 0.52f, 0.72f, 0.86f, 1f } }
                : new ColorBlend { Colors = new[] { Theme.Hex("#7DD3F0"), Theme.Hex("#BFE9F7"), Theme.Hex("#FFC6D9"), Theme.Hex("#9FE7F5"), Theme.Hex("#20D3C2"), Theme.Hex("#F6D8A8") },
                                   Positions = new[] { 0f, 0.25f, 0.55f, 0.7f, 0.82f, 1f } };
            g.FillRectangle(sky, full);
        }
        // soleil / halo sur l'horizon
        float sx = w * 0.62f, sy = h * (sunset ? 0.70f : 0.30f), sr = Math.Max(w, h) * 0.42f;
        using (var p = new GraphicsPath())
        {
            p.AddEllipse(sx - sr, sy - sr, sr * 2, sr * 2);
            using var glow = new PathGradientBrush(p)
            {
                CenterColor = sunset ? Color.FromArgb(170, 255, 196, 120) : Color.FromArgb(150, 255, 255, 235),
                SurroundColors = new[] { Color.FromArgb(0, 255, 140, 80) },
            };
            g.FillEllipse(glow, sx - sr, sy - sr, sr * 2, sr * 2);
        }
        if (sunset)
            using (var sun = new SolidBrush(Color.FromArgb(200, 255, 214, 140))) g.FillEllipse(sun, sx - h * 0.08f, sy - h * 0.08f, h * 0.16f, h * 0.16f);
        // reflets de la mer : quelques traits clairs sur l'horizon
        using (var shine = new Pen(Color.FromArgb(sunset ? 70 : 90, 255, 255, 255), Math.Max(1, h / 300f)))
            for (int i = 0; i < 7; i++)
            {
                float y = h * (0.80f + i * 0.018f), len = w * (0.22f - i * 0.02f);
                g.DrawLine(shine, sx - len / 2, y, sx + len / 2, y);
            }
        // palmiers en silhouette (gauche, droite, lointains)
        var dark = sunset ? Color.FromArgb(210, 40, 12, 70) : Color.FromArgb(150, 16, 82, 98);
        var far = sunset ? Color.FromArgb(120, 70, 25, 110) : Color.FromArgb(90, 30, 120, 130);
        Palm(g, w * 0.06f, h * 1.02f, h * 0.92f, -0.10f, dark);
        Palm(g, w * 0.16f, h * 1.02f, h * 0.70f, 0.08f, dark);
        Palm(g, w * 0.93f, h * 1.02f, h * 0.86f, 0.12f, dark);
        Palm(g, w * 0.82f, h * 1.02f, h * 0.55f, -0.06f, far);
        Palm(g, w * 0.36f, h * 0.98f, h * 0.30f, 0.04f, far);
        Palm(g, w * 0.44f, h * 0.98f, h * 0.24f, -0.05f, far);
        // voile en haut pour que le texte blanc reste lisible
        using var veil = new LinearGradientBrush(full, Color.FromArgb(sunset ? 70 : 60, 20, 8, 45), Color.FromArgb(0, 20, 8, 45), LinearGradientMode.Vertical);
        g.FillRectangle(veil, full);
    }

    /// <summary>Palmier stylisé : tronc courbé + palmes en croissants.</summary>
    static void Palm(Graphics g, float x, float baseY, float height, float lean, Color c)
    {
        using var br = new SolidBrush(c);
        float topX = x + lean * height, topY = baseY - height, trunk = Math.Max(2, height * 0.035f);
        using (var t = new GraphicsPath())
        {
            t.AddBezier(x - trunk, baseY, x - trunk + lean * height * 0.2f, baseY - height * 0.5f, topX - trunk * 0.6f, topY + height * 0.15f, topX - trunk * 0.4f, topY);
            t.AddLine(topX - trunk * 0.4f, topY, topX + trunk * 0.4f, topY);
            t.AddBezier(topX + trunk * 0.4f, topY, topX + trunk * 0.6f, topY + height * 0.15f, x + trunk + lean * height * 0.2f, baseY - height * 0.5f, x + trunk, baseY);
            t.CloseFigure();
            g.FillPath(br, t);
        }
        float len = height * 0.42f;
        foreach (var ang in new[] { -170f, -140f, -112f, -68f, -40f, -10f, 160f, 20f })
        {
            double a = ang * Math.PI / 180;
            float ex = topX + (float)Math.Cos(a) * len, ey = topY + (float)Math.Sin(a) * len * 0.55f + len * 0.25f;
            float mx = topX + (float)Math.Cos(a) * len * 0.5f, my = topY + (float)Math.Sin(a) * len * 0.5f - len * 0.12f;
            using var f = new GraphicsPath();
            f.AddBezier(topX, topY, mx, my - len * 0.10f, ex, ey - len * 0.05f, ex, ey);
            f.AddBezier(ex, ey, ex - (ex - topX) * 0.2f, ey + len * 0.06f, mx, my + len * 0.10f, topX, topY + len * 0.03f);
            f.CloseFigure();
            g.FillPath(br, f);
        }
    }

    // ------------------------------------------------------------------ fenêtres
    public static void SetScene(Form f, Bitmap sharp, Bitmap blurred)
    {
        if (Scenes.TryGetValue(f, out var old)) { Scenes.Remove(f); old.Sharp.Dispose(); old.Blurred.Dispose(); }
        Scenes.Add(f, new Scene(sharp, blurred));
    }

    static Bitmap? Blurred(Control c, out Form? form)
    {
        form = c.FindForm();
        return form != null && Scenes.TryGetValue(form, out var s) ? s.Blurred : null;
    }

    /// <summary>Recopie le décor flouté qui se trouve derrière le contrôle (base du verre).</summary>
    public static void PaintFrost(Control c, Graphics g, Rectangle area)
    {
        var bmp = Blurred(c, out var form);
        if (bmp == null || form == null) { using var b = new SolidBrush(Theme.Surface); g.FillRectangle(b, area); return; }
        Point o;
        try { o = form.PointToClient(c.PointToScreen(area.Location)); } catch { o = area.Location; }
        float kx = (float)bmp.Width / Math.Max(1, form.ClientSize.Width), ky = (float)bmp.Height / Math.Max(1, form.ClientSize.Height);
        var src = new RectangleF(o.X * kx, o.Y * ky, area.Width * kx, area.Height * ky);
        var oldI = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.DrawImage(bmp, area, src, GraphicsUnit.Pixel);
        g.InterpolationMode = oldI;
    }

    /// <summary>Panneau de verre complet : décor flou + teinte + reflet + liseré spéculaire.</summary>
    public static void PaintPanel(Control c, Graphics g, RectangleF r, float radius, bool strong = false)
    {
        if (r.Width < 4 || r.Height < 4) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(r, radius);
        var state = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        PaintFrost(c, g, Rectangle.Ceiling(r));
        using (var tint = new SolidBrush(strong ? TintStrong : Tint)) g.FillPath(tint, path);
        // lumière du haut (verre bombé)
        using (var hi = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, Math.Max(2, r.Height * 0.55f)),
                   Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
            g.FillRectangle(hi, r.X, r.Y, r.Width, r.Height * 0.55f);
        g.Restore(state);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // liseré clair + reflet interne sur le bord haut
        using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1f)) g.DrawPath(pen, path);
        using var top = new Pen(Color.FromArgb(130, 255, 255, 255), 1f);
        var inner = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
        using var arc = new GraphicsPath();
        float d = Math.Max(2, radius * 2 - 2);
        arc.AddArc(inner.X, inner.Y, d, d, 200, 70);
        arc.AddLine(inner.X + d / 2, inner.Y, inner.Right - d / 2, inner.Y);
        arc.AddArc(inner.Right - d, inner.Y, d, d, 270, 70);
        g.DrawPath(top, arc);
    }

    /// <summary>Ombre douce sous un panneau (plusieurs halos très transparents).</summary>
    public static void Shadow(Graphics g, RectangleF r, float radius)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 4; i >= 1; i--)
        {
            var s = new RectangleF(r.X - i, r.Y - i + 3, r.Width + 2 * i, r.Height + 2 * i);
            using var p = Theme.Rounded(s, radius + i);
            using var b = new SolidBrush(Color.FromArgb(10, 20, 10, 45));
            g.FillPath(b, p);
        }
    }

    // ------------------------------------------------------------------ habillage automatique
    static bool IsThemeBack(Color c) => c.IsEmpty || c == SystemColors.Control || c.A == 0 ||
        c.ToArgb() == Theme.Bg.ToArgb() || c.ToArgb() == Theme.Surface.ToArgb() || c.ToArgb() == Theme.Raised.ToArgb();

    /// <summary>
    /// Rend transparents les conteneurs et textes (le décor et le verre se voient au travers) et habille les champs.
    /// S'applique aussi aux contrôles ajoutés plus tard.
    /// </summary>
    public static void Apply(Control root)
    {
        void One(Control c)
        {
            switch (c)
            {
                case Form: break;
                case PictureBox pb:
                    if (pb.BackColor.ToArgb() == Color.Black.ToArgb()) pb.BackColor = Color.Transparent;
                    break;
                case Card or GlassGrid or WelcomePanel or RushTimeline or SunsetProgress or SunsetStrip: break;
                case TrackBar tb:   // pas de transparence possible : couleur du verre sombre
                    tb.BackColor = Theme.Surface;
                    break;
                case TextBoxBase or NumericUpDown or ComboBox or ListBox or DataGridView: break;
                case HeaderBar: break;
                case Button: break;
                case Label or CheckBox or RadioButton or Panel or SplitContainer or UserControl:
                    if (c is RadioButton { Appearance: Appearance.Button }) break;
                    if (IsThemeBack(c.BackColor)) { try { c.BackColor = Color.Transparent; } catch { } }
                    break;
            }
            foreach (Control k in c.Controls) One(k);
        }
        One(root);
        void Hook(Control c)
        {
            c.ControlAdded += (_, e) => { if (e.Control != null) { One(e.Control); Hook(e.Control); } };
            foreach (Control k in c.Controls) Hook(k);
        }
        Hook(root);
    }

    /// <summary>Habille un titre en police GTA (majuscules, contour, ombre) ; la couleur de remplissage est celle du texte.</summary>
    public static void Title(GlassTitle l, Color? color = null)
    {
        if (color is Color c) l.ForeColor = c;
        l.UseMnemonic = false;
        l.Padding = new Padding(2, 2, 6, 4);
    }
}

/// <summary>
/// Fenêtre « verre fluide » : décor Vice City en fond (recalculé à la taille de la fenêtre), anti-scintillement,
/// conteneurs transparents.
/// </summary>
public class GlassForm : Form
{
    readonly System.Windows.Forms.Timer _rebuild = new() { Interval = 140 };
    bool _applied;

    public GlassForm()
    {
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        BackgroundImageLayout = ImageLayout.Stretch;
        _rebuild.Tick += (_, _) => { _rebuild.Stop(); RebuildScene(); };
    }

    // Composition de toute la fenêtre en une fois (WS_EX_COMPOSITED) seulement pendant un redimensionnement :
    // pas de scintillement quand on tire le bord, et pas de boucle de dessin le reste du temps.
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    void Composited(bool on)
    {
        if (!IsHandleCreated) return;
        try
        {
            long ex = GetWindowLongPtr(Handle, -20).ToInt64();
            long next = on ? ex | 0x02000000 : ex & ~0x02000000L;
            if (next != ex) SetWindowLongPtr(Handle, -20, new IntPtr(next));
        }
        catch { }
    }
    protected override void OnResizeBegin(EventArgs e) { Composited(true); base.OnResizeBegin(e); }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); Composited(false); Invalidate(true); }

    void RebuildScene()
    {
        if (ClientSize.Width < 10 || ClientSize.Height < 10) return;
        var (sharp, blurred) = Glass.Render(ClientSize);
        var old = BackgroundImage;
        BackgroundImage = sharp;
        Glass.SetScene(this, sharp, blurred);
        if (old != null && !ReferenceEquals(old, sharp)) old.Dispose();
        Invalidate(true);
    }

    protected override void OnLoad(EventArgs e)
    {
        RebuildScene();
        if (!_applied) { _applied = true; Glass.Apply(this); }
        base.OnLoad(e);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (IsHandleCreated) { _rebuild.Stop(); _rebuild.Start(); }
    }
}

/// <summary>Tableau en verre : le décor flouté passe derrière les lignes, sélection et survol lumineux.</summary>
public sealed class GlassGrid : DataGridView
{
    int _hover = -1;

    public GlassGrid()
    {
        CellPainting += OnCellPainting;
        CellMouseEnter += (_, e) => { if (e.RowIndex != _hover) { int old = _hover; _hover = e.RowIndex; if (old >= 0 && old < RowCount) InvalidateRow(old); if (_hover >= 0) InvalidateRow(_hover); } };
        MouseLeave += (_, _) => { int old = _hover; _hover = -1; if (old >= 0 && old < RowCount) InvalidateRow(old); };
        Scroll += (_, _) => Invalidate();
    }

    protected override void PaintBackground(Graphics g, Rectangle clip, Rectangle bounds)
    {
        Glass.PaintFrost(this, g, ClientRectangle);
        using var tint = new SolidBrush(Glass.Tint);
        g.FillRectangle(tint, ClientRectangle);
    }

    void OnCellPainting(object? s, DataGridViewCellPaintingEventArgs e)
    {
        var r = e.CellBounds;
        if (r.Width <= 0 || r.Height <= 0) return;
        try { PaintCell(e, r); } catch { }
    }

    void PaintCell(DataGridViewCellPaintingEventArgs e, Rectangle r)
    {
        var g = e.Graphics!;
        Glass.PaintFrost(this, g, r);
        bool header = e.RowIndex < 0;
        bool selected = !header && (e.State & DataGridViewElementStates.Selected) != 0;
        Color fill = header ? Glass.TintStrong
                   : selected ? Color.FromArgb(150, 255, 78, 155)
                   : e.RowIndex == _hover ? Color.FromArgb(70, 255, 255, 255)
                   : e.RowIndex % 2 == 1 ? Color.FromArgb(Glass.Tint.A + 14, Glass.Tint) : Glass.Tint;
        using (var br = new SolidBrush(fill)) g.FillRectangle(br, r);
        if (selected)
            using (var edge = new SolidBrush(Theme.Gold)) if (e.ColumnIndex == 0 || (e.ColumnIndex >= 0 && Columns[e.ColumnIndex].DisplayIndex == 0)) g.FillRectangle(edge, r.X, r.Y + 4, 3, r.Height - 8);
        using (var line = new Pen(Color.FromArgb(header ? 90 : 40, 255, 255, 255))) g.DrawLine(line, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
        e.Paint(r, DataGridViewPaintParts.All & ~DataGridViewPaintParts.Background & ~DataGridViewPaintParts.SelectionBackground & ~DataGridViewPaintParts.Border);
        e.Handled = true;
    }
}

/// <summary>Titre en police GTA : majuscules, contour sombre et ombre portée, sur fond transparent (verre).</summary>
public sealed class GlassTitle : Label
{
    public GlassTitle()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent; UseMnemonic = false;
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    // pas d'appel à base.OnPaint : le texte n'est dessiné qu'une fois, par nous
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 2 || Height < 2 || string.IsNullOrEmpty(Text)) return;
        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var text = Text.ToUpperInvariant();
            using var path = new GraphicsPath();
            float em = Font.SizeInPoints * g.DpiY / 72f;
            using var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            path.AddString(text, Font.FontFamily, (int)Font.Style, em, new PointF(Padding.Left, Padding.Top), sf);
            using (var m = new Matrix()) { m.Translate(1.5f, 2.5f); using var sh = (GraphicsPath)path.Clone(); sh.Transform(m); using var sb = new SolidBrush(Color.FromArgb(110, 15, 5, 35)); g.FillPath(sb, sh); }
            using (var outline = new Pen(Color.FromArgb(200, 25, 10, 50), Math.Max(2f, em / 14f)) { LineJoin = LineJoin.Round }) g.DrawPath(outline, path);
            using var br = new SolidBrush(Enabled ? ForeColor : Color.FromArgb(150, ForeColor));
            g.FillPath(br, path);
        }
        catch { }
    }
}
