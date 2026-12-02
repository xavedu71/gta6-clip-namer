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
        b.Padding = new Padding(12, 6, 12, 6); b.Margin = new Padding(0, 0, 8, 6); b.Cursor = Cursors.Hand;
        b.Font = Body(10.5f);
        b.MinimumSize = new Size(0, 36);
        Rounded(b);
    }

    // ---- boutons arrondis dessinés à la main (dégradé coucher de soleil pour le bouton principal) ----
    sealed class BtnState { public bool Hover, Down; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, BtnState> BtnStates = new();

    static void Rounded(Button b)
    {
        if (BtnStates.TryGetValue(b, out _)) return;
        var st = new BtnState();
        BtnStates.Add(b, st);
        b.MouseEnter += (_, _) => { st.Hover = true; b.Invalidate(); };
        b.MouseLeave += (_, _) => { st.Hover = false; st.Down = false; b.Invalidate(); };
        b.MouseDown += (_, _) => { st.Down = true; b.Invalidate(); };
        b.MouseUp += (_, _) => { st.Down = false; b.Invalidate(); };
        b.EnabledChanged += (_, _) => b.Invalidate();
        b.Paint += (_, e) => PaintButton(b, st, e.Graphics);
    }

    static Color Mix(Color a, Color b, float t)
        => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    static Color ParentBack(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
            if (p.BackColor.A == 255) return p.BackColor;
        return Bg;
    }

    static void PaintButton(Button b, BtnState st, Graphics g)
    {
        var parent = ParentBack(b);
        g.Clear(parent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, b.Width - 1.5f, b.Height - 1.5f);
        float radius = Math.Min(10f, r.Height / 2f);
        bool primary = b.BackColor.ToArgb() == Pink.ToArgb();
        using var path = Rounded(r, radius);
        if (!b.Enabled)
        {
            using var br = new SolidBrush(Mix(b.BackColor, parent, 0.55f));
            g.FillPath(br, path);
        }
        else if (primary)
        {
            var c1 = st.Down ? Magenta : st.Hover ? Hex("#ff6fb5") : Pink;
            var c2 = st.Down ? Pink : st.Hover ? Hex("#ffa060") : Orange;
            using var br = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, b.Width), Math.Max(1, b.Height)), c1, c2, LinearGradientMode.Horizontal);
            g.FillPath(br, path);
            using var shine = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, b.Width), Math.Max(2, b.Height / 2f)),
                Color.FromArgb(60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical);
            g.FillPath(shine, path);
        }
        else
        {
            var back = st.Down ? b.FlatAppearance.MouseDownBackColor : st.Hover ? b.FlatAppearance.MouseOverBackColor : b.BackColor;
            using var br = new SolidBrush(back);
            g.FillPath(br, path);
            using var pen = new Pen(st.Hover ? Color.FromArgb(200, Pink) : Line, 1f);
            g.DrawPath(pen, path);
        }
        var fore = b.Enabled ? b.ForeColor : Mix(b.ForeColor, parent, 0.5f);
        TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(b.Padding.Left / 2, 0, b.Width - b.Padding.Horizontal / 2, b.Height), fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    // ---- barre de titre Windows sombre (Windows 10 20H1+ / 11) ----
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Barre de titre sombre, couleur de la charte (Windows 11) — sans effet sur les anciens Windows.</summary>
    public static void DarkTitleBar(Form f)
    {
        void Apply()
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                int caption = Surface.R | (Surface.G << 8) | (Surface.B << 16);   // COLORREF 0x00BBGGRR
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);
                int text = Ink.R | (Ink.G << 8) | (Ink.B << 16);
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);
            }
            catch { }
        }
        if (f.IsHandleCreated) Apply(); else f.HandleCreated += (_, _) => Apply();
    }

    /// <summary>Style commun des grilles (lignes alternées, en-têtes discrets, sélection colorée).</summary>
    public static void StyleGrid(DataGridView g)
    {
        g.BackgroundColor = Bg; g.BorderStyle = BorderStyle.None; g.GridColor = Line;
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersDefaultCellStyle.BackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.Font = Label(11f);
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
        g.ColumnHeadersHeight = 38; g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.DefaultCellStyle.Font = Body(10f);
        g.DefaultCellStyle.BackColor = Bg; g.DefaultCellStyle.ForeColor = Ink;
        g.DefaultCellStyle.Padding = new Padding(6, 0, 4, 0);
        g.AlternatingRowsDefaultCellStyle.BackColor = Hex("#150f28");
        g.DefaultCellStyle.SelectionBackColor = Hex("#3a2160"); g.DefaultCellStyle.SelectionForeColor = Ink;
        g.RowHeadersVisible = false; g.AllowUserToAddRows = false; g.AllowUserToDeleteRows = false; g.AllowUserToResizeRows = false;
        g.SelectionMode = DataGridViewSelectionMode.FullRowSelect; g.MultiSelect = false;
        g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        g.RowTemplate.Height = 34;
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(g, true);
    }

    /// <summary>Place la séparation à une proportion de la hauteur la première fois que la zone a une vraie taille.</summary>
    /// <summary>
    /// Position de départ de la séparation + tailles minimales des deux zones. Les minimums ne sont posés
    /// qu'une fois le conteneur assez grand (sinon WinForms lève une exception à la création).
    /// </summary>
    public static void InitialSplit(SplitContainer split, double ratio, int min1 = 100, int min2 = 150)
    {
        bool done = false;
        void Try()
        {
            int avail = split.Orientation == Orientation.Horizontal ? split.Height : split.Width;
            if (done || avail < min1 + min2 + split.SplitterWidth + 10) return;
            done = true;
            try
            {
                split.SplitterDistance = Math.Clamp((int)(avail * ratio), min1, avail - min2 - split.SplitterWidth);
                split.Panel1MinSize = min1;
                split.Panel2MinSize = min2;
            }
            catch { }
        }
        split.SizeChanged += (_, _) => Try();
        split.HandleCreated += (_, _) => Try();
    }

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    /// <summary>Barres de défilement sombres (thème sombre de Windows 10/11).</summary>
    public static void DarkScrollbars(Control c)
    {
        void Apply() { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } }
        if (c.IsHandleCreated) Apply(); else c.HandleCreated += (_, _) => Apply();
    }

    /// <summary>
    /// Habille en sombre les champs (texte, nombres, listes déroulantes) et les barres de défilement
    /// de tout un écran, y compris des contrôles ajoutés plus tard.
    /// </summary>
    public static void DarkInputs(Control root)
    {
        void One(Control c)
        {
            switch (c)
            {
                case TextBox tb:
                    tb.BackColor = Raised; tb.ForeColor = Ink; tb.BorderStyle = BorderStyle.FixedSingle;
                    if (tb.Multiline) DarkScrollbars(tb);
                    break;
                case NumericUpDown nu:
                    nu.BackColor = Raised; nu.ForeColor = Ink; nu.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case ComboBox cb: DarkCombo(cb); break;
                case DataGridView g: DarkScrollbars(g); foreach (Control sc in g.Controls) DarkScrollbars(sc); break;
                case ScrollableControl sc when sc.AutoScroll: DarkScrollbars(sc); break;
                case ListBox lb: lb.BackColor = Raised; lb.ForeColor = Ink; lb.BorderStyle = BorderStyle.FixedSingle; DarkScrollbars(lb); break;
                case CheckBox ch: ch.ForeColor = Ink; break;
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

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> Styled = new();

    /// <summary>Liste déroulante sombre (dessinée par l'appli : Windows la laisse blanche sinon).</summary>
    public static void DarkCombo(ComboBox cb)
    {
        if (Styled.TryGetValue(cb, out _)) return;
        Styled.Add(cb, new object());
        cb.FlatStyle = FlatStyle.Flat; cb.BackColor = Raised; cb.ForeColor = Ink;
        if (cb.DropDownStyle != ComboBoxStyle.DropDownList) { DarkScrollbars(cb); return; }
        cb.DrawMode = DrawMode.OwnerDrawFixed;
        cb.ItemHeight = Math.Max(cb.ItemHeight, (int)(cb.Font.Height * 1.35));
        cb.DrawItem += (_, e) =>
        {
            bool edit = (e.State & DrawItemState.ComboBoxEdit) != 0, sel = (e.State & DrawItemState.Selected) != 0;
            using (var br = new SolidBrush(sel && !edit ? Magenta : Raised)) e.Graphics.FillRectangle(br, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, cb.GetItemText(cb.Items[e.Index]), cb.Font, new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    sel && !edit ? Color.White : Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        DarkScrollbars(cb);
    }

    /// <summary>Barre d'outils qui passe à la ligne quand la fenêtre est étroite (rien n'est caché).</summary>
    public static FlowLayoutPanel Toolbar(Color back, Padding padding) => new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
        Padding = padding, BackColor = back,
    };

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


/// <summary>Panneau "carte" : fond arrondi un peu plus clair avec un liseré (sections de l'interface).</summary>
public sealed class Card : Panel
{
    public Color Fill { get; set; } = Theme.Surface;
    public Card()
    {
        DoubleBuffered = true; ResizeRedraw = true; BackColor = Theme.Bg; Padding = new Padding(12);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(Margin.Left > 0 ? 0.5f : 0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.Rounded(r, 14);
        using (var br = new SolidBrush(Fill)) g.FillPath(br, path);
        using var pen = new Pen(Theme.Line, 1f);
        g.DrawPath(pen, path);
    }
}

/// <summary>Barre de progression arrondie au dégradé coucher de soleil.</summary>
public sealed class SunsetProgress : Control
{
    int _value, _max = 100;
    public int Maximum { get => _max; set { _max = Math.Max(1, value); Invalidate(); } }
    public int Value { get => _value; set { _value = Math.Clamp(value, 0, _max); Invalidate(); } }
    public SunsetProgress() { DoubleBuffered = true; Height = 10; BackColor = Theme.Bg; SetStyle(ControlStyles.ResizeRedraw, true); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float h = Math.Min(10, Height - 2), y = (Height - h) / 2f;
        var track = new RectangleF(1, y, Width - 2, h);
        using (var p = Theme.Rounded(track, h / 2)) using (var br = new SolidBrush(Theme.Raised)) g.FillPath(br, p);
        if (_value <= 0 || Width < 4) return;
        float w = Math.Max(h, (Width - 2) * (float)_value / _max);
        var fill = new RectangleF(1, y, w, h);
        using var path = Theme.Rounded(fill, h / 2);
        using var grad = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(2, Width), h), Theme.Cobalt, Theme.Orange, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend { Colors = new[] { Theme.Cobalt, Theme.Magenta, Theme.Pink, Theme.Orange }, Positions = new[] { 0f, 0.4f, 0.6f, 1f } }
        };
        g.FillPath(grad, path);
    }
}

/// <summary>Bandeau du haut : léger dégradé nuit + icône de l'appli.</summary>
public sealed class HeaderBar : FlowLayoutPanel
{
    public HeaderBar()
    {
        Dock = DockStyle.Top; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = true;
        Padding = new Padding(14, 8, 12, 6); BackColor = Theme.Surface; DoubleBuffered = true; ResizeRedraw = true;
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        using var br = new LinearGradientBrush(ClientRectangle, Theme.Hex("#1f1640"), Theme.Hex("#130d26"), LinearGradientMode.Horizontal);
        e.Graphics.FillRectangle(br, ClientRectangle);
    }
}
