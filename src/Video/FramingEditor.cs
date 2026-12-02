using System.Drawing;
using System.Drawing.Drawing2D;

namespace GtaClipNamer;

/// <summary>
/// Grand éditeur de cadrage : on fait défiler le clip, on clique sur la carte pour poser le repère
/// (là où est le curseur du jeu) ou sur le véhicule pour cadrer le short vertical.
/// Les changements ne sont appliqués qu'avec « Valider ».
/// </summary>
public sealed class FramingEditor : GlassForm
{
    readonly VideoClip _clip;
    readonly Ffmpeg _ff;
    readonly PictureBox _pic = new();
    readonly TrackBar _track = new();
    readonly Label _time = new(), _help = new();
    readonly RadioButton _modeMap = new(), _modeVehicle = new();
    readonly System.Windows.Forms.Timer _debounce = new() { Interval = 180 };
    readonly Button _btnStart = new(), _btnEnd = new(), _btnCenter = new(), _btnOk = new(), _btnCancel = new();
    // valeurs en cours d'édition (copiées dans le clip à la validation)
    double _pinX, _pinY, _focusX, _mapStart, _mapEnd, _shot;
    int _loadId;

    const int Steps = 1000;

    public FramingEditor(VideoClip clip, Ffmpeg ff, bool vehicle)
    {
        _clip = clip; _ff = ff;
        _pinX = clip.PinX; _pinY = clip.PinY; _focusX = clip.FocusX;
        _mapStart = clip.MapStart; _mapEnd = clip.MapEnd; _shot = clip.VehicleShotTime;

        Text = "Ajuster le cadrage — " + Path.GetFileName(clip.Path);
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1360, 940); MinimumSize = new Size(900, 640);
        BackColor = Theme.Bg; ForeColor = Theme.Ink; Font = Theme.Body(10.5f);
        Icon = Theme.LoadIcon(); KeyPreview = true;
        Theme.DarkTitleBar(this);

        var top = Theme.Toolbar(Theme.Bg, new Padding(14, 10, 10, 4));
        foreach (var (rb, txt) in new[] { (_modeMap, "🗺  CARTE — clique sur le curseur du jeu"), (_modeVehicle, "🚗  VÉHICULE — clique sur le véhicule (cadrage du short)") })
        {
            rb.Text = txt; rb.Appearance = Appearance.Button; rb.AutoSize = true; rb.FlatStyle = FlatStyle.Flat;
            rb.FlatAppearance.BorderColor = Theme.Line; rb.FlatAppearance.CheckedBackColor = Theme.Magenta;
            rb.BackColor = Theme.Raised; rb.ForeColor = Theme.Ink; rb.Font = Theme.Label(12f); rb.Padding = new Padding(10, 4, 10, 4);
            rb.Margin = new Padding(0, 0, 10, 6);
            rb.CheckedChanged += (_, _) => { if (rb.Checked) ModeChanged(); };
        }
        top.Controls.AddRange(new Control[] { _modeMap, _modeVehicle });

        _pic.Dock = DockStyle.Fill; _pic.SizeMode = PictureBoxSizeMode.Zoom; _pic.BackColor = Color.Black; _pic.Cursor = Cursors.Cross;
        _pic.MouseClick += OnPicClick;
        _pic.Paint += (_, e) =>
        {
            if (_pic.Image == null) return;
            var r = ImageRect(_pic);
            var tmp = Snapshot();
            if (_modeMap.Checked) DrawMapGuides(e.Graphics, r, tmp, small: false);
            else DrawVehicleGuides(e.Graphics, r, tmp);
        };

        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(14, 6, 14, 10), BackColor = Theme.Surface };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _track.Dock = DockStyle.Fill; _track.BackColor = Theme.Surface; _track.Minimum = 0; _track.Maximum = Steps; _track.TickStyle = TickStyle.None; _track.Height = 40;
        _track.ValueChanged += (_, _) => { _time.Text = Stamp(CurrentTime) + "  /  " + Stamp(_clip.Duration) + PartName(CurrentTime); _debounce.Stop(); _debounce.Start(); };
        _debounce.Tick += async (_, _) => { _debounce.Stop(); await LoadFrameAsync(); };
        _time.AutoSize = true; _time.Font = Theme.Label(12f); _time.ForeColor = Theme.Gold;
        _help.AutoSize = true; _help.ForeColor = Theme.Muted; _help.Margin = new Padding(12, 4, 0, 0);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        Theme.Secondary(_btnStart, "⏮  La carte commence ici"); _btnStart.Click += (_, _) => { _mapStart = Math.Min(CurrentTime, _mapEnd - 0.5); RefreshLabels(); };
        Theme.Secondary(_btnEnd, "La carte finit ici  ⏭"); _btnEnd.Click += (_, _) => { _mapEnd = Math.Max(CurrentTime, _mapStart + 0.5); RefreshLabels(); };
        Theme.Secondary(_btnCenter, "◎  Repère au centre"); _btnCenter.Click += (_, _) => { _pinX = 0.5; _pinY = 0.5; _pic.Invalidate(); };
        Theme.Primary(_btnOk, "✔  Valider"); _btnOk.Click += (_, _) => Apply();
        Theme.Secondary(_btnCancel, "Annuler"); _btnCancel.DialogResult = DialogResult.Cancel;
        buttons.Controls.AddRange(new Control[] { _btnStart, _btnEnd, _btnCenter, new Label { Width = 30 }, _btnOk, _btnCancel });

        var info = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        bottom.Resize += (_, _) => { int w = Math.Max(300, bottom.ClientSize.Width - 30); _help.MaximumSize = new Size(w, 0); };
        info.Controls.AddRange(new Control[] { _time, _help });
        bottom.Controls.Add(info); bottom.Controls.Add(_track); bottom.Controls.Add(buttons);

        Controls.Add(_pic); Controls.Add(bottom); Controls.Add(top);
        CancelButton = _btnCancel;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Left) { _track.Value = Math.Max(0, _track.Value - Math.Max(1, (int)(Steps / Math.Max(1, _clip.Duration) * 0.5))); e.Handled = true; }
            if (e.KeyCode == Keys.Right) { _track.Value = Math.Min(Steps, _track.Value + Math.Max(1, (int)(Steps / Math.Max(1, _clip.Duration) * 0.5))); e.Handled = true; }
        };

        (vehicle ? _modeVehicle : _modeMap).Checked = true;
        if (!_modeMap.Checked && !_modeVehicle.Checked) _modeMap.Checked = true;
        ModeChanged();
        FormClosed += (_, _) => { var old = _pic.Image; _pic.Image = null; old?.Dispose(); };
    }

    double CurrentTime => _clip.Duration * _track.Value / Steps;

    void SetTime(double t) => _track.Value = (int)Math.Clamp(Math.Round(t / Math.Max(0.001, _clip.Duration) * Steps), 0, Steps);

    static string Stamp(double s) => TimeSpan.FromSeconds(Math.Max(0, s)).ToString(@"m\:ss\.f");

    string PartName(double t) => t < _mapStart ? "   ·   arrivée" : t <= _mapEnd ? "   ·   CARTE" : "   ·   véhicule";

    void ModeChanged()
    {
        if (_modeMap.Checked)
        {
            SetTime(_mapStart + Math.Min(3, (_mapEnd - _mapStart) / 2));
            _help.Text = "Clique sur le curseur rond du jeu : c'est là que sera posé le repère (flèche + cercle). Le cadre pointillé = ce qu'on voit dans le short.";
        }
        else
        {
            SetTime(_shot);
            _help.Text = "Clique sur le véhicule : la bande claire = ce qu'on voit dans le short vertical. Cette image sert aussi de miniature.";
        }
        RefreshLabels();
        _ = LoadFrameAsync();
    }

    void RefreshLabels()
    {
        _btnStart.Text = $"⏮  La carte commence ici  ({Stamp(_mapStart)})";
        _btnEnd.Text = $"La carte finit ici  ({Stamp(_mapEnd)})  ⏭";
        _time.Text = Stamp(CurrentTime) + "  /  " + Stamp(_clip.Duration) + PartName(CurrentTime);
        _btnCenter.Visible = _modeMap.Checked;
        _pic.Invalidate();
    }

    async Task LoadFrameAsync()
    {
        int id = ++_loadId;
        double t = Math.Round(CurrentTime, 1);
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "GtaClipNamer", "thumbs");
            Directory.CreateDirectory(dir);
            var f = Path.Combine(dir, $"{(uint)_clip.Path.GetHashCode():x8}_big_{t:0.0}.jpg".Replace(',', '.'));
            if (!File.Exists(f)) await _ff.RunAsync(FfmpegCommands.ExtractFrame(_clip.Path, t, f, 1600), null, 0, CancellationToken.None);
            if (id != _loadId || IsDisposed || !File.Exists(f)) return;
            using var fs = File.OpenRead(f);
            var img = Image.FromStream(fs);
            var old = _pic.Image; _pic.Image = img; old?.Dispose();
            RefreshLabels();
        }
        catch { }
    }

    void OnPicClick(object? s, MouseEventArgs e)
    {
        if (_pic.Image == null || e.Button != MouseButtons.Left) return;
        var r = ImageRect(_pic);
        if (!r.Contains(e.Location)) return;
        double fx = (e.X - r.X) / r.Width, fy = (e.Y - r.Y) / r.Height;
        if (_modeMap.Checked) { _pinX = fx; _pinY = fy; }
        else { _focusX = fx; _shot = CurrentTime; }
        _pic.Invalidate();
    }

    /// <summary>Copie du clip avec les valeurs en cours (pour dessiner les guides).</summary>
    VideoClip Snapshot() => new()
    {
        Width = _clip.Width, Height = _clip.Height, Duration = _clip.Duration,
        PinX = _pinX, PinY = _pinY, FocusX = _focusX, MapStart = _mapStart, MapEnd = _mapEnd
    };

    void Apply()
    {
        _clip.PinX = _pinX; _clip.PinY = _pinY; _clip.FocusX = _focusX;
        _clip.MapStart = Math.Round(_mapStart, 1); _clip.MapEnd = Math.Round(_mapEnd, 1);
        if (Math.Abs(_shot - _clip.VehicleShotTime) > 0.05) _clip.PinTime = _shot;
        DialogResult = DialogResult.OK;
        Close();
    }

    // ================================================================== dessin des guides (partagé avec les aperçus)
    public static RectangleF ImageRect(PictureBox p)
    {
        if (p.Image == null) return RectangleF.Empty;
        float s = Math.Min((float)p.Width / p.Image.Width, (float)p.Height / p.Image.Height);
        float w = p.Image.Width * s, h = p.Image.Height * s;
        return new RectangleF((p.Width - w) / 2, (p.Height - h) / 2, w, h);
    }

    static void Dim(Graphics g, RectangleF all, RectangleF keep)
    {
        using var br = new SolidBrush(Color.FromArgb(120, 0, 0, 0));
        if (keep.Left > all.Left) g.FillRectangle(br, all.Left, all.Top, keep.Left - all.Left, all.Height);
        if (keep.Right < all.Right) g.FillRectangle(br, keep.Right, all.Top, all.Right - keep.Right, all.Height);
    }

    /// <summary>Carte : carré montré dans le short + repère (cercle + flèche) à l'endroit du curseur.</summary>
    public static void DrawMapGuides(Graphics g, RectangleF r, VideoClip c, bool small)
    {
        if (r.IsEmpty) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        double w = c.Width > 0 ? c.Width : 1920, h = c.Height > 0 ? c.Height : 1080;
        float left = r.X + (float)(FfmpegCommands.MapSquareX(c) / w) * r.Width, sw = (float)(h / w) * r.Width;
        var square = new RectangleF(left, r.Y, Math.Min(sw, r.Right - left), r.Height);
        Dim(g, r, square);
        using (var dash = new Pen(Color.FromArgb(200, Theme.Ink), small ? 1 : 2) { DashStyle = DashStyle.Dash })
            g.DrawRectangle(dash, square.X, square.Y, square.Width - 1, square.Height - 1);

        float x = r.X + (float)c.PinX * r.Width, y = r.Y + (float)c.PinY * r.Height;
        float rad = Math.Max(small ? 8 : 14, r.Height * 70f / 1080f);
        using (var ring = new Pen(Theme.Gold, small ? 2.5f : 5f)) g.DrawEllipse(ring, x - rad, y - rad, rad * 2, rad * 2);
        float aw = rad * 0.45f, top = y - rad * 3.2f, tip = y - rad * 1.25f;
        using var arrow = new GraphicsPath();
        arrow.AddPolygon(new[]
        {
            new PointF(x, tip), new PointF(x - aw * 1.25f, tip - aw * 1.6f), new PointF(x - aw * 0.5f, tip - aw * 1.6f),
            new PointF(x - aw * 0.5f, top), new PointF(x + aw * 0.5f, top), new PointF(x + aw * 0.5f, tip - aw * 1.6f), new PointF(x + aw * 1.25f, tip - aw * 1.6f)
        });
        using (var br = new SolidBrush(Theme.Pink)) g.FillPath(br, arrow);
    }

    /// <summary>Véhicule : bande 9:16 gardée dans le short vertical.</summary>
    public static void DrawVehicleGuides(Graphics g, RectangleF r, VideoClip c)
    {
        if (r.IsEmpty) return;
        double w = c.Width > 0 ? c.Width : 1920, h = c.Height > 0 ? c.Height : 1080;
        double cw = Math.Min(1, h * 9.0 / 16.0 / w);
        float fx = (float)FfmpegCommands.CropFraction(c, c.FocusX);
        float left = r.X + (float)((1 - cw) * fx) * r.Width, width = (float)cw * r.Width;
        var band = new RectangleF(left, r.Y, width, r.Height);
        Dim(g, r, band);
        using var dash = new Pen(Color.FromArgb(220, Theme.Gold), 2) { DashStyle = DashStyle.Dash };
        g.DrawRectangle(dash, band.X, band.Y, band.Width - 1, band.Height - 1);
    }
}
