using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace GtaClipNamer;

/// <summary>
/// Charte « Vice City 2026 × verre fluide » : ambiance Sunset (crépuscule) ou Ocean Drive Day, polices GTA (Bebas Neue)
/// pour les titres et Segoe UI pour le texte.
/// </summary>
public static class Theme
{
    // ---- couleurs (changent selon l'ambiance : voir ApplyMode) ----
    public static Color Bg = Hex("#2A1452"), Surface = Hex("#3A1E66"), Raised = Hex("#4B2C7E"), Line = Hex("#9C7BD0");
    public static Color Ink = Hex("#FFFFFF"), Muted = Hex("#EBDFFF");
    public static Color Cobalt = Hex("#3B82F6"), Magenta = Hex("#FF3B8D"), Pink = Hex("#FF4E9B"), Orange = Hex("#FF8E53");
    public static Color Gold = Hex("#FFD166"), Teal = Hex("#2EC4F1");
    public static Color Success = Hex("#4BE3A0"), Warning = Hex("#FFD166"), Danger = Hex("#FF6B7F"), OnAccent = Hex("#FFFFFF");
    public static UiMode Mode { get; private set; } = UiMode.Sunset;

    /// <summary>Change l'ambiance (à appeler avant de construire les fenêtres).</summary>
    public static void ApplyMode(UiMode mode)
    {
        Mode = mode;
        if (mode == UiMode.OceanDay)
        {
            Bg = Hex("#134B63"); Surface = Hex("#1B5B76"); Raised = Hex("#23708F"); Line = Hex("#8FD3E3");
            Muted = Hex("#E6FAFF"); Teal = Hex("#20D3C2");
        }
        else
        {
            Bg = Hex("#2A1452"); Surface = Hex("#3A1E66"); Raised = Hex("#4B2C7E"); Line = Hex("#9C7BD0");
            Muted = Hex("#EBDFFF"); Teal = Hex("#2EC4F1");
        }
    }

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
    public static Font Body(float size) => Sys(new[] { "Segoe UI Variable Text", "Segoe UI" }, size, FontStyle.Regular);
    public static Font BodyStrong(float size) => Sys(new[] { "Segoe UI Variable Text Semibold", "Segoe UI Semibold" }, size, FontStyle.Regular);
    public static Font Label(float size) => Sys(new[] { "Segoe UI Variable Display Semib", "Segoe UI Semibold" }, size, FontStyle.Regular);

    static readonly HashSet<string> Installed = new(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

    /// <summary>Police système nette (SF Pro n'existe pas sous Windows : Segoe UI Variable sur Windows 11, Segoe UI sinon).</summary>
    static Font Sys(string[] names, float size, FontStyle style)
    {
        foreach (var n in names) if (Installed.Contains(n)) return new Font(n, size, style);
        return new Font("Segoe UI", size, style);
    }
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

    // ---- boutons (pilules) ----
    public enum ButtonKind { Glass, Primary, Accent, Tab }

    /// <summary>Bouton d'action principal : dégradé rose → corail avec lueur.</summary>
    public static void Primary(Button b, string text) { Style(b, text, Pink, Ink, Magenta); Kind(b, ButtonKind.Primary); b.Font = BodyStrong(10.5f); }

    /// <summary>Bouton secondaire : pilule en verre.</summary>
    public static void Secondary(Button b, string text) { Style(b, text, Raised, Ink, Line); Kind(b, ButtonKind.Glass); }

    /// <summary>Bouton d'outil (cadrage, détection) : verre teinté bleu électrique → cyan.</summary>
    public static void Accent(Button b, string text) { Style(b, text, Cobalt, Ink, Teal); Kind(b, ButtonKind.Accent); b.Font = BodyStrong(10f); }

    public static void Style(Button b, string text, Color back, Color fore, Color hover)
    {
        b.Text = text; b.AutoSize = true; b.FlatStyle = FlatStyle.Flat;
        b.UseCompatibleTextRendering = true;   // le texte d'origine (transparent) n'est pas dessiné : c'est l'appli qui l'écrit
        b.UseVisualStyleBackColor = false;
        try { b.BackColor = Color.Transparent; } catch { b.BackColor = back; }
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Color.Transparent;
        b.FlatAppearance.MouseDownBackColor = Color.Transparent;
        b.FlatAppearance.CheckedBackColor = Color.Transparent;
        b.Padding = new Padding(16, 6, 16, 6); b.Margin = new Padding(0, 0, 8, 8); b.Cursor = Cursors.Hand;
        b.Font = Body(10.5f);
        b.MinimumSize = new Size(0, 40);
        var st = Rounded(b);
        st.Fore = fore;
        if (st.Kind == ButtonKind.Glass && back == Surface) st.Kind = ButtonKind.Tab;
        b.ForeColor = Color.Transparent;   // le texte est dessiné par l'appli (au-dessus du verre)
    }

    static void Kind(Button b, ButtonKind k) { if (BtnStates.TryGetValue(b, out var st)) { st.Kind = k; b.Invalidate(); } }

    /// <summary>Onglet actif : texte doré et liseré lumineux.</summary>
    public static void SetTab(Button b, bool active)
    {
        var st = Rounded(b);
        st.Kind = ButtonKind.Tab; st.Active = active; st.Fore = active ? Gold : Muted;
        b.Invalidate();
    }

    sealed class BtnState
    {
        public bool Hover, Down, Active;
        public ButtonKind Kind = ButtonKind.Glass;
        public Color Fore = Color.White;
        public float Hot;          // 0 → 1 au survol (animé)
        public float Shine = -1;   // position du reflet qui glisse (-1 = aucun)
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, BtnState> BtnStates = new();

    // une seule minuterie pour toutes les animations de boutons (60 images/s seulement pendant une animation)
    static readonly System.Windows.Forms.Timer Anim = new() { Interval = 16 };
    static readonly List<(Button b, BtnState st)> Animating = new();
    static DateTime _lastTick = DateTime.UtcNow;

    static Theme()
    {
        Anim.Tick += (_, _) =>
        {
            var now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.05, (now - _lastTick).TotalSeconds); _lastTick = now;
            for (int i = Animating.Count - 1; i >= 0; i--)
            {
                var (b, st) = Animating[i];
                if (b.IsDisposed) { Animating.RemoveAt(i); continue; }
                float target = st.Hover && b.Enabled ? 1 : 0;
                st.Hot += Math.Sign(target - st.Hot) * dt / 0.25f;   // 250 ms
                st.Hot = Math.Clamp(st.Hot, 0, 1);
                if (st.Shine >= 0) { st.Shine += dt / 0.75f; if (st.Shine > 1.4f) st.Shine = -1; }
                b.Invalidate();
                if (Math.Abs(st.Hot - target) < 0.001f && st.Shine < 0) Animating.RemoveAt(i);
            }
            if (Animating.Count == 0) Anim.Stop();
        };
    }

    static void Animate(Button b, BtnState st)
    {
        if (!Animating.Any(x => ReferenceEquals(x.b, b))) Animating.Add((b, st));
        if (!Anim.Enabled) { _lastTick = DateTime.UtcNow; Anim.Start(); }
    }

    /// <summary>Courbe « ease out » proche de cubic-bezier(0.22, 1, 0.36, 1).</summary>
    static float Ease(float t) => 1 - (float)Math.Pow(1 - Math.Clamp(t, 0, 1), 4);

    static BtnState Rounded(Button b)
    {
        if (BtnStates.TryGetValue(b, out var existing)) return existing;
        var st = new BtnState();
        BtnStates.Add(b, st);
        b.MouseEnter += (_, _) => { st.Hover = true; if (st.Kind is ButtonKind.Primary or ButtonKind.Accent or ButtonKind.Glass) st.Shine = 0; Animate(b, st); };
        b.MouseLeave += (_, _) => { st.Hover = false; st.Down = false; Animate(b, st); };
        b.MouseDown += (_, _) => { st.Down = true; b.Invalidate(); };
        b.MouseUp += (_, _) => { st.Down = false; b.Invalidate(); };
        b.EnabledChanged += (_, _) => b.Invalidate();
        b.ForeColorChanged += (_, _) => { if (b.ForeColor.A > 0) { st.Fore = b.ForeColor; b.ForeColor = Color.Transparent; } };
        b.Paint += (_, e) => { if (b.Width < 12 || b.Height < 12) return; try { PaintButton(b, st, e.Graphics); } catch { } };
        return st;
    }

    static Color Mix(Color a, Color b, float t)
        => Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    static void PaintButton(Button b, BtnState st, Graphics g)
    {
        // efface ce que Windows a dessiné (bordure « bouton par défaut », texte d'origine) : on repart du fond du parent
        try { ButtonRenderer.DrawParentBackground(g, b.ClientRectangle, b); } catch { }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float hot = Ease(st.Hot);
        float lift = st.Down ? 0 : hot;   // soulèvement de 1 px au survol
        var r = new RectangleF(3f, 3f - lift, b.Width - 6.5f, b.Height - 7f);
        float radius = r.Height / 2f;      // pilule
        using var path = Rounded(r, radius);
        bool on = b.Enabled;
        switch (st.Kind)
        {
            case ButtonKind.Primary:
            case ButtonKind.Accent:
            {
                bool primary = st.Kind == ButtonKind.Primary;
                var c1 = primary ? Hex("#FF3B8D") : Hex("#2EC4F1");
                var c2 = primary ? Hex("#FF8E53") : Hex("#3B82F6");
                if (!on) { c1 = Color.FromArgb(110, c1); c2 = Color.FromArgb(110, c2); }
                // lueur externe douce
                if (on)
                    for (int i = 3; i >= 1; i--)
                    {
                        var gr = new RectangleF(r.X - i, r.Y - i + 2, r.Width + 2 * i, r.Height + 2 * i);
                        using var gp = Rounded(gr, gr.Height / 2);
                        using var gb = new SolidBrush(Color.FromArgb((int)(18 + 14 * hot), primary ? Color.FromArgb(255, 59, 141) : Color.FromArgb(46, 140, 241)));
                        g.FillPath(gb, gp);
                    }
                using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height)), c1, c2, 35f))
                    g.FillPath(br, path);
                if (st.Down) using (var dk = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillPath(dk, path);
                using (var shine = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, Math.Max(2, r.Height * 0.55f)),
                           Color.FromArgb((int)(70 + 40 * hot), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    g.FillPath(shine, path);
                using (var edge = new Pen(Color.FromArgb(120, 255, 255, 255), 1f)) g.DrawPath(edge, path);
                break;
            }
            default:
            {
                // pilule de verre (ou onglet)
                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                Glass.PaintFrost(b, g, Rectangle.Ceiling(r));
                var tint = st.Kind == ButtonKind.Tab && st.Active ? Color.FromArgb(120, 40, 20, 70) : Mix(Color.FromArgb(46, 255, 255, 255), Color.FromArgb(78, 255, 255, 255), hot);
                if (st.Down) tint = Color.FromArgb(95, 255, 255, 255);
                using (var br = new SolidBrush(tint)) g.FillPath(br, path);
                using (var hi = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, Math.Max(2, r.Height * 0.5f)),
                           Color.FromArgb(55, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    g.FillRectangle(hi, r.X, r.Y, r.Width, r.Height * 0.5f);
                g.Restore(state);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var border = st.Kind == ButtonKind.Tab && st.Active ? Gold : Color.FromArgb((int)(90 + 70 * hot), 255, 255, 255);
                if (st.Kind == ButtonKind.Tab && st.Active)
                    for (int i = 3; i >= 1; i--)
                    {
                        var gr = new RectangleF(r.X - i, r.Y - i, r.Width + 2 * i, r.Height + 2 * i);
                        using var gp = Rounded(gr, gr.Height / 2);
                        using var gpn = new Pen(Color.FromArgb(28, Gold), 1.5f);
                        g.DrawPath(gpn, gp);
                    }
                using (var pen = new Pen(border, st.Kind == ButtonKind.Tab && st.Active ? 1.6f : 1f)) g.DrawPath(pen, path);
                break;
            }
        }
        // reflet qui glisse sur le verre au survol
        if (st.Shine >= 0 && on)
        {
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            float x = r.X - r.Height + (r.Width + 2 * r.Height) * st.Shine;
            using var sp = new GraphicsPath();
            sp.AddPolygon(new[] { new PointF(x, r.Y), new PointF(x + r.Height * 0.7f, r.Y), new PointF(x + r.Height * 0.2f, r.Bottom), new PointF(x - r.Height * 0.5f, r.Bottom) });
            using var sb = new SolidBrush(Color.FromArgb(70, 255, 255, 255));
            g.FillPath(sb, sp);
            g.Restore(state);
        }
        var fore = on ? st.Fore : Color.FromArgb(150, st.Fore);
        var tr = new Rectangle((int)r.X + 4, (int)r.Y, (int)r.Width - 8, (int)r.Height);
        if (st.Kind is ButtonKind.Primary or ButtonKind.Accent)
            TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(tr.X + 1, tr.Y + 1, tr.Width, tr.Height), Color.FromArgb(90, 60, 10, 40),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, b.Text, b.Font, tr, fore,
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
                var cap = Mode == UiMode.Sunset ? Hex("#4B23B8") : Hex("#3E8FB0");
                int caption = cap.R | (cap.G << 8) | (cap.B << 16);   // COLORREF 0x00BBGGRR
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
        g.BackgroundColor = Surface; g.BorderStyle = BorderStyle.None; g.GridColor = Line;
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersDefaultCellStyle.BackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Surface;
        g.ColumnHeadersDefaultCellStyle.Font = Label(10f);
        g.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
        g.ColumnHeadersHeight = 38; g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.DefaultCellStyle.Font = Body(10f);
        g.DefaultCellStyle.BackColor = Surface; g.DefaultCellStyle.ForeColor = Ink;
        g.DefaultCellStyle.Padding = new Padding(6, 0, 4, 0);
        g.AlternatingRowsDefaultCellStyle.BackColor = Surface;
        g.DefaultCellStyle.SelectionBackColor = Magenta; g.DefaultCellStyle.SelectionForeColor = Color.White;
        g.RowHeadersVisible = false; g.AllowUserToAddRows = false; g.AllowUserToDeleteRows = false; g.AllowUserToResizeRows = false;
        g.SelectionMode = DataGridViewSelectionMode.FullRowSelect; g.MultiSelect = false;
        g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        g.RowTemplate.Height = 36;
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

/// <summary>Fine bande lumineuse au dégradé du crépuscule, qui « respire » doucement (seule animation permanente, très légère).</summary>
public sealed class SunsetStrip : Control
{
    static readonly System.Windows.Forms.Timer Breath = new() { Interval = 66 };
    static readonly List<SunsetStrip> All = new();
    static float _phase;
    static SunsetStrip() => Breath.Tick += (_, _) => { _phase += 0.012f; foreach (var s in All.ToArray()) if (s.IsDisposed) All.Remove(s); else if (s.Visible) s.Invalidate(); };

    public SunsetStrip()
    {
        Height = 4; Dock = DockStyle.Top; DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent;
        All.Add(this); if (!Breath.Enabled) Breath.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        float shift = (float)(Math.Sin(_phase) * 0.5 + 0.5) * 0.25f;
        using var br = new LinearGradientBrush(ClientRectangle, Theme.Cobalt, Theme.Orange, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = new[] { Theme.Teal, Theme.Hex("#6C3CE9"), Theme.Pink, Theme.Hex("#FF8A4C"), Theme.Gold },
                Positions = new[] { 0f, 0.2f + shift, 0.45f + shift, 0.75f + shift * 0.5f, 1f }
            }
        };
        e.Graphics.FillRectangle(br, ClientRectangle);
        int a = (int)(60 + 50 * Math.Sin(_phase * 1.7));
        using var glow = new SolidBrush(Color.FromArgb(Math.Clamp(a, 0, 255), 255, 255, 255));
        e.Graphics.FillRectangle(glow, 0, 0, Width, Math.Max(1, Height / 3));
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
            using var veil = new SolidBrush(Color.FromArgb(40, Theme.Bg));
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


/// <summary>Carte en verre fluide : décor flouté derrière, teinte, reflet du haut, liseré spéculaire, ombre douce.</summary>
public sealed class Card : Panel
{
    public Color Fill { get; set; } = Theme.Surface;
    public Card()
    {
        DoubleBuffered = true; ResizeRedraw = true; Padding = new Padding(14);
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.Transparent;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var r = new RectangleF(5.5f, 4.5f, Width - 11.5f, Height - 11f);
        if (r.Width < 4 || r.Height < 4) return;
        try { Glass.Shadow(e.Graphics, r, 18); Glass.PaintPanel(this, e.Graphics, r, 18); } catch { }
    }
}

/// <summary>Barre de progression arrondie au dégradé coucher de soleil.</summary>
public sealed class SunsetProgress : Control
{
    int _value, _max = 100;
    public int Maximum { get => _max; set { _max = Math.Max(1, value); Invalidate(); } }
    public int Value { get => _value; set { _value = Math.Clamp(value, 0, _max); Invalidate(); } }
    public SunsetProgress() { DoubleBuffered = true; Height = 10; SetStyle(ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float h = Math.Min(10, Height - 2), y = (Height - h) / 2f;
        var track = new RectangleF(1, y, Width - 2, h);
        using (var p = Theme.Rounded(track, h / 2)) using (var br = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillPath(br, p);
        if (_value <= 0 || Width < 4) return;
        float w = Math.Max(h, (Width - 2) * (float)_value / _max);
        var fill = new RectangleF(1, y, w, h);
        using var path = Theme.Rounded(fill, h / 2);
        using var grad = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(2, Width), h), Theme.Cobalt, Theme.Orange, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend { Colors = new[] { Theme.Teal, Theme.Cobalt, Theme.Pink, Theme.Orange }, Positions = new[] { 0f, 0.35f, 0.65f, 1f } }
        };
        g.FillPath(grad, path);
    }
}

/// <summary>Bandeau du haut : barre de verre fluide sur toute la largeur.</summary>
public sealed class HeaderBar : FlowLayoutPanel
{
    public HeaderBar()
    {
        Dock = DockStyle.Top; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = true;
        Padding = new Padding(16, 10, 14, 8); DoubleBuffered = true; ResizeRedraw = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent;
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        var g = e.Graphics;
        Glass.PaintFrost(this, g, ClientRectangle);
        using (var tint = new SolidBrush(Glass.TintStrong)) g.FillRectangle(tint, ClientRectangle);
        using (var hi = new LinearGradientBrush(ClientRectangle, Color.FromArgb(40, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
            g.FillRectangle(hi, ClientRectangle);
        using var line = new Pen(Color.FromArgb(110, 255, 255, 255));
        g.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }
}
