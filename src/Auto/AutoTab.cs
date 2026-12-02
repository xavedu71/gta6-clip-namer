using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace GtaClipNamer;

/// <summary>Frise du rush : chaque passage coloré selon sa nature, plein s'il est gardé, pâle s'il est coupé.</summary>
public sealed class RushTimeline : Control
{
    public Rush? Rush { get; set; }
    public RushSeg? Selected { get; set; }
    public event Action<RushSeg>? SegClicked, SegToggled;

    public RushTimeline()
    {
        DoubleBuffered = true; ResizeRedraw = true; Height = 64; Cursor = Cursors.Hand; BackColor = Theme.Raised;
    }

    public static Color ColorOf(SegClass c) => c switch
    {
        SegClass.Action => Theme.Hex("#FF4E9B"),   // rose néon
        SegClass.Calm => Theme.Hex("#3B82F6"),     // bleu électrique
        SegClass.Idle => Theme.Hex("#B9A6FF"),     // violet clair
        SegClass.Menu => Theme.Hex("#2EC4F1"),
        SegClass.Travel => Theme.Hex("#FFB547"),   // orange doré
        _ => Color.FromArgb(40, 40, 48),
    };

    RushSeg? At(int x)
    {
        if (Rush == null || Rush.Duration <= 0) return null;
        double t = (x - 6) / (double)Math.Max(1, Width - 12) * Rush.Duration;
        return Rush.Segs.FirstOrDefault(s => s.Start <= t && t < s.End) ?? Rush.Segs.LastOrDefault();
    }

    protected override void OnMouseClick(MouseEventArgs e) { if (At(e.X) is RushSeg s) SegClicked?.Invoke(s); base.OnMouseClick(e); }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { if (At(e.X) is RushSeg s) SegToggled?.Invoke(s); base.OnMouseDoubleClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var area = new RectangleF(6, 6, Width - 12, Height - 22);
        Glass.PaintFrost(this, g, ClientRectangle);
        using (var tint = new SolidBrush(Glass.Tint)) g.FillRectangle(tint, ClientRectangle);
        if (area.Width < 4 || area.Height < 4) return;
        Glass.PaintPanel(this, g, area, 12, strong: true);
        if (Rush == null || Rush.Duration <= 0 || Rush.Segs.Count == 0)
        {
            TextRenderer.DrawText(g, "Analyse le rush pour voir ses passages", Theme.Body(10f), Rectangle.Round(area), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        foreach (var s in Rush.Segs)
        {
            float x0 = area.X + (float)(s.Start / Rush.Duration) * area.Width, x1 = area.X + (float)(s.End / Rush.Duration) * area.Width;
            float h = area.Height * (0.35f + 0.65f * (float)Math.Clamp(RushAnalyzer.FinalScore(s), 0, 1));
            var c = ColorOf(s.Class);
            var seg = new RectangleF(x0 + 0.5f, area.Bottom - h + 2, Math.Max(1.5f, x1 - x0 - 1.5f), Math.Max(3f, h - 4));
            float rad = Math.Min(6, Math.Min(seg.Width, seg.Height) / 2);
            using (var sp = Theme.Rounded(seg, rad))
            {
                if (s.Keep && seg.Width > 3)
                    using (var glow = new Pen(Color.FromArgb(70, c), 3f)) g.DrawPath(glow, sp);   // lueur néon
                using (var br = new LinearGradientBrush(new RectangleF(seg.X, seg.Y - 1, seg.Width, seg.Height + 2), s.Keep ? Color.FromArgb(235, c) : Color.FromArgb(60, c), s.Keep ? Color.FromArgb(150, c) : Color.FromArgb(30, c), LinearGradientMode.Vertical))
                    g.FillPath(br, sp);
                if (seg.Width > 3)
                    using (var hl = new Pen(Color.FromArgb(s.Keep ? 120 : 40, 255, 255, 255), 1f)) g.DrawPath(hl, sp);
            }
            if (s.Key)
            {
                using var star = new SolidBrush(Theme.Gold);
                float cx = (x0 + x1) / 2;
                g.FillPolygon(star, new[] { new PointF(cx, area.Y + 2), new PointF(cx + 5, area.Y + 11), new PointF(cx - 5, area.Y + 11) });
            }
            if (s == Selected)
                using (var pen = new Pen(Theme.Gold, 2)) g.DrawRectangle(pen, x0, area.Y, Math.Max(2, x1 - x0 - 1), area.Height);
        }
        // graduations
        using var f = Theme.Body(8f);
        int marks = Math.Clamp(Width / 110, 2, 12);
        for (int i = 0; i <= marks; i++)
        {
            double t = Rush.Duration * i / marks;
            float x = area.X + area.Width * i / marks;
            TextRenderer.DrawText(g, Timeline.Stamp(t), f, new Point((int)x - 14, Height - 15), Theme.Muted);
        }
    }
}

/// <summary>
/// Onglet « Montage auto » : on dépose un rush de gameplay, l'appli l'analyse (et l'IA le regarde),
/// garde les meilleurs passages, corrige la lumière, et sort une vidéo YouTube + des shorts 1:01 avec voix off.
/// </summary>
public sealed class AutoTab : UserControl
{
    readonly AutoProject _proj = AutoProject.Load();
    readonly VideoProject _vp = VideoProject.Shared;
    Ffmpeg? _ff;
    CancellationTokenSource? _cts;

    readonly GlassGrid _grid = new(), _segGrid = new();
    readonly RushTimeline _timeline = new() { Dock = DockStyle.Top };
    readonly PictureBox _pic = new();
    readonly Label _segInfo = new(), _status = new();
    readonly GlassTitle _title = new();
    readonly SunsetProgress _bar = new();
    readonly Button _btnAdd = new(), _btnAnalyze = new(), _btnYouTube = new(), _btnShorts = new(), _btnSettings = new(), _btnFolder = new(), _btnRemove = new(), _btnAuto = new();
    readonly NumericUpDown _numMinutes = new(), _numShorts = new();
    readonly CheckBox _chkBlur = new(), _chkLight = new(), _chkSpeed = new();
    readonly TextBox _txtGame = new(), _txtGoal = new();
    readonly System.Windows.Forms.Timer _thumb = new() { Interval = 250 };
    bool _loading;

    public AutoTab()
    {
        Dock = DockStyle.Fill; BackColor = Theme.Bg; ForeColor = Theme.Ink; Font = Theme.Body(10f);
        AllowDrop = true; DragEnter += OnDragEnter; DragDrop += OnDragDrop;
        BuildUi();
        _thumb.Tick += async (_, _) => { _thumb.Stop(); await ShowSegFrameAsync(); };
        RefreshGrid();
    }

    // ===================================================================== UI
    void BuildUi()
    {
        var top = Theme.Toolbar(Theme.Bg, new Padding(12, 10, 10, 2));
        Theme.Secondary(_btnAdd, "＋  Ajouter des rushs…"); _btnAdd.Click += (_, _) => PickFiles();
        Theme.Secondary(_btnAnalyze, "🔍  Analyser"); _btnAnalyze.Click += async (_, _) => await AnalyzeOrStopAsync();
        Theme.Primary(_btnYouTube, "📺  Créer la vidéo YouTube"); _btnYouTube.Click += async (_, _) => await BuildAsync(youtube: true);
        Theme.Primary(_btnShorts, "🎬  Créer les shorts"); _btnShorts.Click += async (_, _) => await BuildAsync(youtube: false);
        Theme.Secondary(_btnSettings, "⚙  Réglages"); _btnSettings.Click += (_, _) => { using var f = new SettingsForm(_vp.Settings, () => _vp.Save()); f.ShowDialog(this); };
        Theme.Secondary(_btnFolder, "📂  Vidéos créées"); _btnFolder.Click += (_, _) => OpenFolder();
        Theme.Secondary(_btnRemove, "Retirer"); _btnRemove.Click += (_, _) => RemoveSelected();
        top.Controls.AddRange(new Control[] { _btnAdd, _btnAnalyze, _btnYouTube, _btnShorts, _btnSettings, _btnFolder, _btnRemove });

        // ---- options du montage
        var opts = Theme.Toolbar(Theme.Surface, new Padding(14, 8, 10, 6));
        Label L(string t) => new() { Text = t, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(6, 9, 4, 0) };
        _txtGame.Width = 90; _txtGame.Margin = new Padding(0, 5, 10, 0); _txtGame.Text = _proj.Settings.Game;
        _numMinutes.Minimum = 0; _numMinutes.Maximum = 120; _numMinutes.DecimalPlaces = 0; _numMinutes.Width = 64; _numMinutes.Margin = new Padding(0, 5, 2, 0);
        _numMinutes.Value = (decimal)Math.Clamp(_proj.Settings.YouTubeMinutes, 0, 120);
        _numShorts.Minimum = 1; _numShorts.Maximum = 5; _numShorts.Width = 52; _numShorts.Margin = new Padding(0, 5, 10, 0); _numShorts.Value = Math.Clamp(_proj.Settings.Shorts, 1, 5);
        _chkBlur.Text = "Short : vidéo entière sur fond flou"; _chkBlur.Checked = _proj.Settings.ShortBlurBackground;
        _chkLight.Text = "Corriger la lumière"; _chkLight.Checked = _proj.Settings.FixLight;
        _chkSpeed.Text = "Accélérer les temps calmes"; _chkSpeed.Checked = _proj.Settings.SpeedUpCalm;
        foreach (var ch in new[] { _chkBlur, _chkLight, _chkSpeed }) { ch.AutoSize = true; ch.Margin = new Padding(8, 8, 8, 0); ch.ForeColor = Theme.Ink; ch.CheckedChanged += (_, _) => SaveOptions(); }
        _txtGame.TextChanged += (_, _) => SaveOptions();
        _numMinutes.ValueChanged += (_, _) => { SaveOptions(); if (Current is Rush r && r.Analyzed) { RushAnalyzer.ChooseForYouTube(r, _proj.Settings.YouTubeMinutes * 60); ShowSelected(); } };
        _numShorts.ValueChanged += (_, _) => SaveOptions();
        Theme.Secondary(_btnAuto, "↺ Choix auto"); _btnAuto.Margin = new Padding(6, 2, 6, 0);
        _btnAuto.Click += (_, _) => { if (Current is Rush r && r.Analyzed) { foreach (var s in r.Segs) s.Forced = false; RushAnalyzer.ChooseForYouTube(r, _proj.Settings.YouTubeMinutes * 60); Save(); ShowSelected(); } };
        opts.Controls.AddRange(new Control[] { L("Jeu"), _txtGame, L("Vidéo YouTube (min, 0 = auto)"), _numMinutes, _btnAuto, L("Shorts"), _numShorts, _chkBlur, _chkLight, _chkSpeed });

        // ---- liste des rushs
        _grid.Dock = DockStyle.Fill; Theme.StyleGrid(_grid);
        _grid.AllowDrop = true; _grid.DragEnter += OnDragEnter; _grid.DragDrop += OnDragDrop;
        AddCol(_grid, "nom", "Rush", 36); AddCol(_grid, "duree", "Durée", 10); AddCol(_grid, "statut", "Analyse", 34); AddCol(_grid, "garde", "Gardé", 12);
        _grid.SelectionChanged += (_, _) => ShowSelected();
        _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };

        // ---- détail : frise + passages + image
        _title.AutoSize = true; _title.Font = Theme.Display(22f); _title.ForeColor = Theme.Gold; _title.Text = "Dépose un rush de gameplay";
        Glass.Title(_title);
        _title.Margin = new Padding(0, 0, 0, 4);
        _txtGoal.Dock = DockStyle.Top; _txtGoal.Font = Theme.Body(11f); _txtGoal.Margin = new Padding(0, 0, 0, 6);
        _txtGoal.PlaceholderText = "Ce que tu fais dans ce rush (aide à garder les bons moments) — ex : easter egg, je ramasse un fragment de météorite et une arme unique";
        _txtGoal.TextChanged += (_, _) => { if (!_loading && Current is Rush r) { r.Goal = _txtGoal.Text; Save(); } };
        _timeline.SegClicked += s => SelectSeg(s);
        _timeline.SegToggled += s => { s.Keep = !s.Keep; s.Forced = true; Save(); ShowSelected(); SelectSeg(s); };

        _segGrid.Dock = DockStyle.Fill; Theme.StyleGrid(_segGrid);
        _segGrid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "keep", HeaderText = "Garder", FillWeight = 8 });
        AddCol(_segGrid, "debut", "Début", 9); AddCol(_segGrid, "duree", "Durée", 8); AddCol(_segGrid, "type", "Type", 12); AddCol(_segGrid, "interet", "Intérêt", 9);
        AddCol(_segGrid, "desc", "Ce qu'on voit", 54);
        _segGrid.Columns["keep"].ReadOnly = false;
        foreach (var (col, w) in new[] { ("keep", 64), ("debut", 64), ("duree", 66), ("type", 104), ("interet", 66), ("desc", 160) })
            _segGrid.Columns[col].MinimumWidth = w;
        _segGrid.CurrentCellDirtyStateChanged += (_, _) => { if (_segGrid.IsCurrentCellDirty) _segGrid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _segGrid.CellValueChanged += (_, e) =>
        {
            if (_loading || e.RowIndex < 0 || e.ColumnIndex != 0 || _segGrid.Rows[e.RowIndex].Tag is not RushSeg s) return;
            s.Keep = _segGrid.Rows[e.RowIndex].Cells[0].Value is true; s.Forced = true;
            Save(); _timeline.Invalidate(); UpdateRushRow();
        };
        _segGrid.SelectionChanged += (_, _) => { if (!_loading && _segGrid.CurrentRow?.Tag is RushSeg s) { _timeline.Selected = s; _timeline.Invalidate(); _thumb.Stop(); _thumb.Start(); } };

        _pic.Dock = DockStyle.Fill; _pic.SizeMode = PictureBoxSizeMode.Zoom; _pic.BackColor = Color.Black;
        _segInfo.Dock = DockStyle.Bottom; _segInfo.AutoSize = false; _segInfo.Height = 64; _segInfo.ForeColor = Theme.Muted; _segInfo.Padding = new Padding(0, 6, 0, 0);
        var picHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(8, 0, 0, 0) };
        picHost.Controls.Add(_pic); picHost.Controls.Add(_segInfo);

        var lower = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, BackColor = Theme.Surface, SplitterWidth = 6 };
        lower.Panel1.Controls.Add(_segGrid);
        lower.Panel2.Controls.Add(picHost);
        Theme.InitialSplit(lower, 0.62, 260, 200);

        var legend = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = Theme.Surface, Margin = new Padding(0) };
        foreach (var c in new[] { SegClass.Action, SegClass.Calm, SegClass.Travel, SegClass.Idle, SegClass.Menu, SegClass.Black })
        {
            var sw = new Panel { Width = 12, Height = 12, BackColor = RushTimeline.ColorOf(c), Margin = new Padding(6, 7, 4, 0) };
            legend.Controls.Add(sw);
            legend.Controls.Add(new Label { Text = new RushSeg { Class = c }.ClassLabel, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 4, 10, 0) });
        }
        legend.Controls.Add(new Label { Text = "· ★ moment clé · plein = gardé, pâle = coupé · hauteur = intérêt · double-clic = garder / couper", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(4, 4, 0, 0) });

        var detail = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(4) };
        var goalHint = new Label { Text = "Ce que tu fais dans ce rush (puis « Analyser » de nouveau) :", AutoSize = true, Dock = DockStyle.Top, ForeColor = Theme.Muted, Padding = new Padding(0, 2, 0, 2) };
        detail.Controls.Add(lower); detail.Controls.Add(legend); detail.Controls.Add(_timeline); detail.Controls.Add(_txtGoal); detail.Controls.Add(goalHint); detail.Controls.Add(_title);
        _title.Dock = DockStyle.Top;
        var card = new Card { Dock = DockStyle.Fill, Fill = Theme.Surface, Padding = new Padding(12) };
        card.Controls.Add(detail);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Theme.Bg, SplitterWidth = 8 };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Padding = new Padding(10, 0, 10, 4);
        split.Panel2.Controls.Add(card);
        Theme.InitialSplit(split, 0.28, 90, 260);

        var foot = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Theme.Bg, Padding = new Padding(14, 6, 14, 6) };
        _bar.Dock = DockStyle.Right; _bar.Width = 260; _bar.Maximum = 1000;
        _status.Dock = DockStyle.Fill; _status.ForeColor = Theme.Muted; _status.TextAlign = ContentAlignment.MiddleLeft; _status.AutoEllipsis = true;
        _status.Text = "Glisse ici un rush de gameplay (même long) : l'appli garde les meilleurs moments, corrige la lumière et fait la vidéo YouTube + les shorts.";
        foot.Controls.Add(_status); foot.Controls.Add(_bar);

        Controls.Add(split); Controls.Add(foot); Controls.Add(opts); Controls.Add(top);
        Theme.DarkInputs(this);
    }

    static void AddCol(DataGridView g, string name, string header, float weight)
        => g.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight, ReadOnly = true });

    void SaveOptions()
    {
        var s = _proj.Settings;
        s.Game = string.IsNullOrWhiteSpace(_txtGame.Text) ? "GTA 6" : _txtGame.Text.Trim();
        s.YouTubeMinutes = (double)_numMinutes.Value; s.Shorts = (int)_numShorts.Value;
        s.ShortBlurBackground = _chkBlur.Checked; s.FixLight = _chkLight.Checked; s.SpeedUpCalm = _chkSpeed.Checked;
        Save();
    }

    void Save() => _proj.Save();

    // ===================================================================== données
    Rush? Current => _grid.CurrentRow?.Tag as Rush;

    void RefreshGrid()
    {
        var cur = Current;
        _grid.Rows.Clear();
        foreach (var r in _proj.Rushes)
        {
            int i = _grid.Rows.Add(Path.GetFileName(r.Path), r.Duration > 0 ? Timeline.Stamp(r.Duration) : "", r.Analyzed ? r.Status : "À analyser", r.Analyzed ? Timeline.Stamp(r.KeptSeconds) : "");
            _grid.Rows[i].Tag = r;
            if (r == cur) _grid.CurrentCell = _grid.Rows[i].Cells[0];
        }
        ShowSelected();
    }

    void UpdateRushRow()
    {
        if (_grid.CurrentRow?.Tag is Rush r)
        {
            _grid.CurrentRow.Cells["statut"].Value = r.Analyzed ? r.Status : "À analyser";
            _grid.CurrentRow.Cells["garde"].Value = r.Analyzed ? Timeline.Stamp(r.KeptSeconds) : "";
        }
        if (Current is Rush rr) _title.Text = $"{rr.Name}  ·  {Timeline.Stamp(rr.Duration)} → {Timeline.Stamp(rr.KeptSeconds)} gardées";
    }

    void ShowSelected()
    {
        _loading = true;
        try
        {
            var r = Current;
            _timeline.Rush = r; _timeline.Selected = null; _timeline.Invalidate();
            _segGrid.Rows.Clear();
            _txtGoal.Text = r?.Goal ?? ""; _txtGoal.Enabled = r != null;
            if (r == null) { _title.Text = _proj.Rushes.Count == 0 ? "Dépose un rush de gameplay" : "Sélectionne un rush"; return; }
            _title.Text = r.Analyzed ? $"{r.Name}  ·  {Timeline.Stamp(r.Duration)} → {Timeline.Stamp(r.KeptSeconds)} gardées" : $"{r.Name}  ·  à analyser";
            foreach (var s in r.Segs)
            {
                var desc = (s.DescFr.Length > 0 ? s.DescFr : s.DescEn) + (s.Events.Count > 0 ? $"  [jeu : {string.Join(" · ", s.Events)}]" : "");
                int i = _segGrid.Rows.Add(s.Keep, Timeline.Stamp(s.Start), $"{s.Duration:0.0} s", (s.Key ? "★ " : "") + s.ClassLabel,
                    s.AiInterest is double ai ? $"{ai:0}/10" : $"{s.Score * 10:0}/10", desc);
                var row = _segGrid.Rows[i];
                row.Tag = s;
                row.Cells["type"].Style.ForeColor = RushTimeline.ColorOf(s.Class) == Theme.Muted ? Theme.Muted : RushTimeline.ColorOf(s.Class);
                if (!s.Keep) row.DefaultCellStyle.ForeColor = Theme.Muted;
            }
        }
        finally { _loading = false; }
    }

    void SelectSeg(RushSeg s)
    {
        foreach (DataGridViewRow row in _segGrid.Rows)
            if (row.Tag == s) { _segGrid.CurrentCell = row.Cells[1]; _segGrid.FirstDisplayedScrollingRowIndex = Math.Max(0, row.Index - 2); break; }
        _timeline.Selected = s; _timeline.Invalidate();
        _thumb.Stop(); _thumb.Start();
    }

    async Task ShowSegFrameAsync()
    {
        if (Current is not Rush r || _timeline.Selected is not RushSeg s) return;
        _segInfo.Text = $"{Timeline.Stamp(s.Start)} → {Timeline.Stamp(s.End)} · {s.ClassLabel} · son {s.Loudness:0} dB · lumière {s.Luma * 100:0} %" +
                        (RushAnalyzer.Gamma(s.Luma) > 1 ? $" (éclaircie ×{RushAnalyzer.Gamma(s.Luma):0.00})" : "") +
                        (s.DescFr.Length > 0 ? "\n" + s.DescFr : s.DescEn.Length > 0 ? "\n" + s.DescEn : "");
        if (!await EnsureFfmpegAsync(ask: false)) return;
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "GtaClipNamer", "thumbs");
            Directory.CreateDirectory(dir);
            var f = Path.Combine(dir, $"{(uint)r.Path.GetHashCode():x8}_rush_{s.Mid:0.0}.jpg".Replace(',', '.'));
            if (!File.Exists(f)) await _ff!.RunAsync(FfmpegCommands.ExtractFrame(r.Path, s.Mid, f, 960), null, 0, CancellationToken.None);
            if (!File.Exists(f) || _timeline.Selected != s) return;
            using var fs = File.OpenRead(f);
            var img = Image.FromStream(fs);
            var old = _pic.Image; _pic.Image = img; old?.Dispose();
        }
        catch { }
    }

    // ===================================================================== fichiers
    static readonly string[] VideoExt = { ".mp4", ".webm", ".mkv", ".mov", ".avi", ".m4v" };

    void OnDragEnter(object? s, DragEventArgs e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
    void OnDragDrop(object? s, DragEventArgs e) { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files); }

    void PickFiles()
    {
        using var d = new OpenFileDialog { Multiselect = true, Filter = "Vidéos|*.mp4;*.webm;*.mkv;*.mov;*.avi;*.m4v|Tous les fichiers|*.*", Title = "Rushs de gameplay" };
        if (d.ShowDialog(this) == DialogResult.OK) AddFiles(d.FileNames);
    }

    void AddFiles(IEnumerable<string> paths)
    {
        int n = 0;
        foreach (var p in paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories) : new[] { p }))
        {
            if (!VideoExt.Contains(Path.GetExtension(p).ToLowerInvariant())) continue;
            if (_proj.Rushes.Any(r => string.Equals(r.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
            _proj.Rushes.Add(new Rush { Path = p }); n++;
        }
        Save(); RefreshGrid();
        if (n > 0) _status.Text = $"{n} rush(s) ajouté(s). Clique sur « Analyser ».";
    }

    void RemoveSelected()
    {
        if (Current is not Rush r) return;
        _proj.Rushes.Remove(r); Save(); RefreshGrid();
    }

    void OpenFolder()
    {
        var root = string.IsNullOrWhiteSpace(_vp.Settings.OutputDir) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clip Namer") : _vp.Settings.OutputDir;
        var dir = Path.Combine(root, "Montage auto");
        if (Current is Rush r && Directory.Exists(Path.Combine(dir, VideoBuilder.SafeName(r.Name)))) dir = Path.Combine(dir, VideoBuilder.SafeName(r.Name));
        try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch { }
    }

    // ===================================================================== moteur
    async Task<bool> EnsureFfmpegAsync(bool ask = true)
    {
        if (_ff != null) return true;
        _ff = Ffmpeg.Find();
        if (_ff != null) { await _ff.DetectEncoderAsync(); return true; }
        if (!ask) return false;
        if (MessageBox.Show(this, "Le moteur vidéo (ffmpeg, gratuit, ~80 Mo) doit être téléchargé une fois.\n\nTélécharger maintenant ?", "Montage auto",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
        Busy(true, "Téléchargement de ffmpeg…");
        try
        {
            _ff = await Ffmpeg.DownloadAsync(new Progress<double>(p => _bar.Value = (int)(p * 1000)), CancellationToken.None);
            await _ff.DetectEncoderAsync();
            return true;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "ffmpeg", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; }
        finally { Busy(false); }
    }

    async Task<bool> EnsureVoicesAsync()
    {
        var s = _vp.Settings;
        if (!s.VoiceFr && !s.VoiceEn || Voices.Installed) return true;
        if (MessageBox.Show(this, "La voix off utilise les voix gratuites de Microsoft Edge. Un petit moteur (~30 Mo) va être téléchargé une seule fois.\n\nInstaller maintenant ?",
                "Voix off", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
        try { await Task.Run(() => Voices.InstallAsync(new Progress<(double p, string label)>(x => { _bar.Value = (int)(x.p * 1000); _status.Text = x.label; }), CancellationToken.None)); return true; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Voix off", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; }
    }

    void Busy(bool on, string label = "")
    {
        foreach (var b in new Control[] { _btnAdd, _btnYouTube, _btnShorts, _btnSettings, _btnRemove }) b.Enabled = !on;
        _btnAnalyze.Text = on && _cts != null ? "⏹  Arrêter" : "🔍  Analyser";
        if (on && label.Length > 0) _status.Text = label;
        if (!on) _bar.Value = 0;
    }

    async Task AnalyzeOrStopAsync()
    {
        if (_cts != null) { _cts.Cancel(); return; }
        if (!await EnsureFfmpegAsync()) return;
        var todo = Current is Rush cur ? new List<Rush> { cur } : _proj.Rushes.Where(r => !r.Analyzed).ToList();
        if (todo.Count == 0) todo = _proj.Rushes.ToList();
        if (todo.Count == 0) { _status.Text = "Ajoute d'abord un rush."; return; }
        _cts = new CancellationTokenSource();
        Busy(true, "Analyse…");
        var b = new AutoBuilder(_ff!, _vp.Settings, _proj.Settings);
        try
        {
            var ocr = new ClipAnalyzer(new Matcher(Array.Empty<Vehicle>()));
            b.Ocr = async (path, step, prog, ct) => (await ocr.ReadTimelineAsync(path, false, prog, ct, step)).frames;
        }
        catch { /* OCR Windows indisponible : on analyse sans lire les textes */ }
        try
        {
            foreach (var r in todo)
            {
                var prog = new Progress<(double p, string label)>(x => { _bar.Value = (int)(Math.Clamp(x.p, 0, 1) * 1000); _status.Text = $"{r.Name} : {x.label}"; });
                await Task.Run(() => b.AnalyzeAsync(r, prog, _cts.Token));
                Save(); RefreshGrid();
            }
            _status.Text = "Analyse terminée. Vérifie les passages gardés (double-clic sur la frise pour changer), puis crée la vidéo." +
                           (b.Warning is string w ? "  ⚠ " + w : b.Ai != null ? $"  · {b.Ai.Name} a regardé le rush" : "  · sans IA (Réglages → IA pour des descriptions et une voix off sur mesure)");
        }
        catch (OperationCanceledException) { _status.Text = "Analyse arrêtée."; }
        catch (Exception ex) { _status.Text = "Erreur : " + ex.Message; }
        finally { _cts = null; Busy(false); RefreshGrid(); }
    }

    async Task BuildAsync(bool youtube)
    {
        if (Current is not Rush r) { _status.Text = "Sélectionne un rush."; return; }
        if (!await EnsureFfmpegAsync()) return;
        if (!r.Analyzed) { await AnalyzeOrStopAsync(); if (!r.Analyzed) return; }
        if (!await EnsureVoicesAsync()) return;
        SaveOptions();
        _cts = new CancellationTokenSource();
        Busy(true, youtube ? "Montage de la vidéo YouTube…" : "Montage des shorts…");
        var b = new AutoBuilder(_ff!, _vp.Settings, _proj.Settings);
        try
        {
            var prog = new Progress<double>(x => _bar.Value = (int)(Math.Clamp(x, 0, 1) * 1000));
            var made = await Task.Run(() => youtube ? b.BuildYouTubeAsync(r, prog, _cts.Token) : b.BuildShortsAsync(r, prog, _cts.Token));
            _status.Text = $"{made.Count} vidéo(s) créée(s) : {string.Join(" · ", made.Select(Path.GetFileName))}" + (b.Warning is string w ? "  ⚠ " + w : "");
            if (made.Count > 0) Process.Start(new ProcessStartInfo(Path.GetDirectoryName(made[0])!) { UseShellExecute = true });
        }
        catch (OperationCanceledException) { _status.Text = "Montage arrêté."; }
        catch (Exception ex) { _status.Text = "Erreur : " + ex.Message; }
        finally { _cts = null; Busy(false); }
    }
}
