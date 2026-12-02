using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;

namespace GtaClipNamer;

/// <summary>Onglet « Montage vidéo » : clips de véhicules → shorts 1:01 et vidéos YouTube par région.</summary>
public sealed class VideoTab : UserControl
{
    static readonly Color Bg = Theme.Bg, Panel2 = Theme.Surface, Fg = Theme.Ink, Muted = Theme.Muted;

    readonly Func<List<Vehicle>> _vehicles;
    readonly Func<Matcher> _matcher;
    readonly VideoProject _proj = VideoProject.Load();
    Ffmpeg? _ff;
    CancellationTokenSource? _cts;

    readonly DataGridView _grid = new();
    readonly Button _btnAdd = new(), _btnAnalyze = new(), _btnShorts = new(), _btnRegion = new(), _btnSettings = new(), _btnFolder = new(), _btnRemove = new();
    readonly ComboBox _cbRegionVideo = new();
    readonly SunsetProgress _bar = new();
    readonly Label _status = new();
    readonly PictureBox _picArrival = new(), _picMap = new(), _picReveal = new();
    readonly Label _capArrival = new(), _capMap = new(), _capReveal = new();
    readonly ComboBox _cbVehicle = new(), _cbRegion = new();
    readonly NumericUpDown _numStart = new(), _numEnd = new();
    readonly TextBox _txtHint = new(), _txtHintFr = new();
    readonly Label _lblTitle = new(), _lblSeg = new();
    readonly Button _btnRedetect = new(), _btnOneShort = new(), _btnBig = new();
    readonly System.Windows.Forms.Timer _thumbTimer = new() { Interval = 350 };
    bool _loading;
    System.Media.SoundPlayer? _player;

    public VideoTab(Func<List<Vehicle>> vehicles, Func<Matcher> matcher)
    {
        _vehicles = vehicles; _matcher = matcher;
        Dock = DockStyle.Fill; BackColor = Bg; ForeColor = Fg; Font = Theme.Body(10f);
        AllowDrop = true; DragEnter += OnDragEnter; DragDrop += OnDragDrop;
        BuildUi();
        _thumbTimer.Tick += async (_, _) => { _thumbTimer.Stop(); await RefreshThumbsAsync(); };
        RebuildGrid();
    }

    // ===================================================================== UI
    void BuildUi()
    {
        var top = Theme.Toolbar(Bg, new Padding(12, 10, 10, 2));
        Theme.Secondary(_btnAdd, "＋  Ajouter des clips…"); _btnAdd.Click += (_, _) => PickFiles();
        Theme.Secondary(_btnAnalyze, "🔍  Analyser"); _btnAnalyze.Click += async (_, _) => await AnalyzeOrStop();
        Theme.Primary(_btnShorts, "🎬  Créer les shorts 1:01"); _btnShorts.Click += async (_, _) => await BuildShortsAsync(combine: false);
        _cbRegionVideo.DropDownStyle = ComboBoxStyle.DropDownList; _cbRegionVideo.Width = 170; _cbRegionVideo.Font = Theme.Body(10.5f);
        _cbRegionVideo.Margin = new Padding(8, 6, 4, 6); _cbRegionVideo.BackColor = Theme.Raised; _cbRegionVideo.ForeColor = Fg; _cbRegionVideo.FlatStyle = FlatStyle.Flat;
        _cbRegionVideo.Items.AddRange(Regions.All); _cbRegionVideo.SelectedIndex = 0;
        Theme.Secondary(_btnRegion, "📺  Vidéo YouTube de la région"); _btnRegion.Click += async (_, _) => await BuildRegionAsync();
        Theme.Secondary(_btnSettings, "⚙  Réglages"); _btnSettings.Click += (_, _) => OpenSettings();
        Theme.Secondary(_btnFolder, "📂  Vidéos créées"); _btnFolder.Click += (_, _) => OpenFolder();
        Theme.Secondary(_btnRemove, "Retirer"); _btnRemove.Click += (_, _) => RemoveSelected();
        var combine = new ContextMenuStrip();
        combine.Items.Add("Un seul short avec les véhicules cochés (2 ou 3)", null, async (_, _) => await BuildShortsAsync(combine: true));
        _btnShorts.ContextMenuStrip = combine;
        new ToolTip().SetToolTip(_btnShorts, "Un short vertical de 1:01 pile par véhicule coché.\nClic droit : un seul short avec 2 ou 3 véhicules cochés.");
        top.Controls.AddRange(new Control[] { _btnAdd, _btnAnalyze, _btnShorts, _cbRegionVideo, _btnRegion, _btnSettings, _btnFolder, _btnRemove });

        // ---- liste des clips ----
        _grid.Dock = DockStyle.Fill;
        Theme.StyleGrid(_grid);
        _grid.AllowDrop = true; _grid.DragEnter += OnDragEnter; _grid.DragDrop += OnDragDrop;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "ok", HeaderText = "✔", FillWeight = 4 });
        AddCol("statut", "Statut", 12); AddCol("vehicule", "Véhicule", 20); AddCol("set", "Set", 11); AddCol("region", "Région", 11);
        AddCol("carte", "Carte", 10); AddCol("short", "Short", 14); AddCol("fichier", "Fichier", 22);
        _grid.SelectionChanged += (_, _) => ShowSelected();
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };

        // ---- détail du clip sélectionné ----
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Panel2, Padding = new Padding(0) };

        var pics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, BackColor = Panel2 };
        for (int i = 0; i < 3; i++) pics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
        pics.RowStyles.Add(new RowStyle(SizeType.AutoSize)); pics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (var (pic, cap, text) in new[] { (_picArrival, _capArrival, "1 · ARRIVÉE"), (_picMap, _capMap, "2 · CARTE · clic = repère"), (_picReveal, _capReveal, "3 · VÉHICULE · clic = cadrage") })
        {
            cap.Text = text; cap.AutoSize = true; cap.ForeColor = Theme.Gold; cap.Font = Theme.Label(10.5f); cap.Margin = new Padding(4, 2, 4, 2);
            pic.Dock = DockStyle.Fill; pic.SizeMode = PictureBoxSizeMode.Zoom; pic.BackColor = Color.Black; pic.Margin = new Padding(4);
            pic.MinimumSize = new Size(60, 40);
        }
        pics.Controls.Add(_capArrival, 0, 0); pics.Controls.Add(_capMap, 1, 0); pics.Controls.Add(_capReveal, 2, 0);
        pics.Controls.Add(_picArrival, 0, 1); pics.Controls.Add(_picMap, 1, 1); pics.Controls.Add(_picReveal, 2, 1);
        _picMap.Cursor = Cursors.Cross; _picReveal.Cursor = Cursors.Cross;
        _picMap.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left && e.Clicks == 1) PlaceOnPreview(_picMap, e.Location, map: true); };
        _picReveal.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left && e.Clicks == 1) PlaceOnPreview(_picReveal, e.Location, map: false); };
        _picMap.Paint += (_, e) => { if (Current is VideoClip c && _picMap.Image != null) FramingEditor.DrawMapGuides(e.Graphics, ImageRect(_picMap), c, small: true); };
        _picReveal.Paint += (_, e) => { if (Current is VideoClip c && _picReveal.Image != null) FramingEditor.DrawVehicleGuides(e.Graphics, ImageRect(_picReveal), c); };
        foreach (var pb in new[] { _picArrival, _picMap, _picReveal }) { var me = pb; me.DoubleClick += (_, _) => OpenBigEditor(me == _picReveal); }

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12, 0, 8, 0), AutoScroll = true, BackColor = Panel2 };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _lblTitle.AutoSize = true; _lblTitle.Font = Theme.Display(24f); _lblTitle.ForeColor = Theme.Gold; _lblTitle.Text = "Sélectionne un clip";
        _lblSeg.AutoSize = true; _lblSeg.ForeColor = Muted; _lblSeg.Font = Theme.Body(9.5f);
        right.Controls.Add(_lblTitle, 0, 0); right.SetColumnSpan(_lblTitle, 2);
        right.Controls.Add(_lblSeg, 0, 1); right.SetColumnSpan(_lblSeg, 2);

        Label L(string t) => new() { Text = t, AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 7, 8, 0) };
        _cbVehicle.DropDownStyle = ComboBoxStyle.DropDown; _cbVehicle.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        _cbVehicle.AutoCompleteSource = AutoCompleteSource.ListItems; _cbVehicle.Dock = DockStyle.Fill;
        _cbVehicle.SelectedIndexChanged += (_, _) => { if (!_loading && Current is VideoClip c && _cbVehicle.SelectedItem is Vehicle v) { c.VehicleName = v.Name; ApplyRegionMemory(c); Changed(c); } };
        _cbRegion.DropDownStyle = ComboBoxStyle.DropDownList; _cbRegion.Items.AddRange(Regions.All); _cbRegion.Dock = DockStyle.Fill;
        _cbRegion.SelectedIndexChanged += (_, _) => { if (!_loading && Current is VideoClip c && _cbRegion.SelectedItem is string r) { c.Region = r; if (c.VehicleName.Length > 0) _proj.VehicleRegions[c.VehicleName] = r; Changed(c); } };
        foreach (var n in new[] { _numStart, _numEnd })
        {
            n.DecimalPlaces = 1; n.Increment = 0.5M; n.Minimum = 0; n.Maximum = 36000; n.Width = 90; n.Font = Theme.Body(11f);
            n.ValueChanged += (_, _) => OnTimeChanged();
        }
        var times = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        times.Controls.AddRange(new Control[] { new Label { Text = "début", AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 7, 4, 0) }, _numStart,
            new Label { Text = "fin", AutoSize = true, ForeColor = Muted, Margin = new Padding(10, 7, 4, 0) }, _numEnd,
            new Label { Text = "s", AutoSize = true, ForeColor = Muted, Margin = new Padding(4, 7, 0, 0) } });
        _txtHint.Dock = DockStyle.Fill; _txtHint.Font = Theme.Body(11f); _txtHint.PlaceholderText = "ex : Inside the parking garage, level 2";
        _txtHint.TextChanged += (_, _) => { if (!_loading && Current is VideoClip c) { c.Hint = _txtHint.Text; _proj.Save(); } };
        _txtHintFr.Dock = DockStyle.Fill; _txtHintFr.Font = Theme.Body(11f); _txtHintFr.PlaceholderText = "ex : Dans le parking derrière le motel, niveau 2";
        _txtHintFr.TextChanged += (_, _) => { if (!_loading && Current is VideoClip c) { c.HintFr = _txtHintFr.Text; _proj.Save(); } };
        Theme.Secondary(_btnBig, "🔍 Ajuster en grand"); _btnBig.Click += (_, _) => OpenBigEditor(false);
        Theme.Secondary(_btnRedetect, "↺ Re-détecter la carte"); _btnRedetect.Click += async (_, _) => { if (Current is VideoClip c) { c.Analyzed = false; await AnalyzeOrStop(only: c); } };
        Theme.Secondary(_btnOneShort, "🎬 Short de ce véhicule"); _btnOneShort.Click += async (_, _) => { if (Current is VideoClip c) await BuildShortsAsync(false, new List<VideoClip> { c }); };
        var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 10, 0, 0) };
        btns.Controls.AddRange(new Control[] { _btnBig, _btnRedetect, _btnOneShort });

        int row = 2;
        void AddRow(string label, Control c) { right.Controls.Add(L(label), 0, row); right.Controls.Add(c, 1, row); row++; }
        AddRow("Véhicule", _cbVehicle);
        AddRow("Région", _cbRegion);
        AddRow("Carte (s)", times);
        AddRow("Indice (EN)", _txtHint);
        AddRow("Indice (FR)", _txtHintFr);
        right.Controls.Add(btns, 1, row);

        // côte à côte quand il y a de la place, l'un sous l'autre quand la fenêtre est étroite
        bool? narrow = null;
        void Arrange()
        {
            bool n = bottom.Width < 1000;
            if (narrow == n) return;
            narrow = n;
            bottom.SuspendLayout();
            bottom.Controls.Clear(); bottom.ColumnStyles.Clear(); bottom.RowStyles.Clear();
            if (n)
            {
                bottom.ColumnCount = 1; bottom.RowCount = 2;
                bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 42)); bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
                bottom.Controls.Add(pics, 0, 0); bottom.Controls.Add(right, 0, 1);
            }
            else
            {
                bottom.ColumnCount = 2; bottom.RowCount = 1;
                bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56)); bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
                bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                bottom.Controls.Add(pics, 0, 0); bottom.Controls.Add(right, 1, 0);
            }
            bottom.ResumeLayout(true);
        }
        bottom.Resize += (_, _) => Arrange();
        Arrange();
        right.Resize += (_, _) => { int w = Math.Max(160, right.ClientSize.Width - 30); _lblTitle.MaximumSize = new Size(w, 0); _lblSeg.MaximumSize = new Size(w, 0); btns.MaximumSize = new Size(Math.Max(160, w - 90), 0); };

        var card = new Card { Dock = DockStyle.Fill, Fill = Panel2, Padding = new Padding(12) };
        card.Controls.Add(bottom);
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Bg, SplitterWidth = 8,
            FixedPanel = FixedPanel.None, Panel1MinSize = 110, Panel2MinSize = 220,
        };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Padding = new Padding(10, 0, 10, 4);
        split.Panel2.Controls.Add(card);
        Theme.InitialSplit(split, 0.5);

        var foot = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Bg, Padding = new Padding(14, 6, 14, 6) };
        _bar.Dock = DockStyle.Right; _bar.Width = 260; _bar.Maximum = 1000;
        _status.Dock = DockStyle.Fill; _status.ForeColor = Muted; _status.TextAlign = ContentAlignment.MiddleLeft; _status.AutoEllipsis = true;
        _status.Text = "Glisse ici tes clips de véhicules (déjà renommés ou non). Chaque clip : arrivée → carte (zooms) → véhicule.";
        foot.Controls.Add(_status); foot.Controls.Add(_bar);

        Controls.Add(split); Controls.Add(foot); Controls.Add(top);
        SetDetailEnabled(false);
    }

    void AddCol(string name, string header, float weight)
        => _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight, ReadOnly = true });

    /// <summary>À appeler quand la base des véhicules a été (re)chargée.</summary>
    public void RefreshAll() => RebuildGrid();

    // ===================================================================== données
    VideoClip? Current => _grid.CurrentRow?.Tag as VideoClip;

    public Vehicle? FindVehicle(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var n = Matcher.Norm(name);
        return _vehicles().FirstOrDefault(v => Matcher.Norm(v.Name) == n || Matcher.Norm(v.Display) == n);
    }

    static readonly Regex Renamed = new(@"^\[[^\]]*\]\[[^\]]*\]\s*(.+?)(\s*\(\d+\))?$", RegexOptions.Compiled);
    static readonly Regex PsDate = new(@"(\d{14})", RegexOptions.Compiled);

    /// <summary>Ajoute des clips (renommés : le véhicule est lu dans le nom du fichier).</summary>
    public void AddFiles(IEnumerable<string> paths)
    {
        int added = 0;
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p)) files.AddRange(Directory.EnumerateFiles(p, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }));
            else if (File.Exists(p)) files.Add(p);
        }
        foreach (var f in files.Where(ClipAnalyzer.IsVideo))
        {
            if (_proj.Clips.Any(c => string.Equals(c.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
            var c = new VideoClip { Path = f, Captured = CaptureDate(f) };
            var m = Renamed.Match(Path.GetFileNameWithoutExtension(f));
            if (m.Success && FindVehicle(m.Groups[1].Value) is Vehicle v) c.VehicleName = v.Name;
            ApplyRegionMemory(c);
            _proj.Clips.Add(c); added++;
        }
        _proj.Save();
        RebuildGrid();
        _status.Text = added > 0 ? $"{added} clip(s) ajouté(s). Clique sur « Analyser » pour repérer la carte dans chaque clip." : "Aucun nouveau clip vidéo.";
    }

    void ApplyRegionMemory(VideoClip c)
    {
        if (string.IsNullOrWhiteSpace(c.Region) && c.VehicleName.Length > 0 && _proj.VehicleRegions.TryGetValue(c.VehicleName, out var r)) c.Region = r;
    }

    static DateTime CaptureDate(string f)
    {
        var m = PsDate.Match(Path.GetFileNameWithoutExtension(f));
        if (m.Success && DateTime.TryParseExact(m.Value, "yyyyMMddHHmmss", null, System.Globalization.DateTimeStyles.None, out var d)) return d;
        try { return File.GetLastWriteTime(f); } catch { return DateTime.Now; }
    }

    void OnDragEnter(object? s, DragEventArgs e)
        => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
    void OnDragDrop(object? s, DragEventArgs e) { if (e.Data?.GetData(DataFormats.FileDrop) is string[] p) AddFiles(p); }

    void PickFiles()
    {
        using var dlg = new OpenFileDialog { Multiselect = true, Title = "Clips de véhicules", Filter = "Clips vidéo (*.mp4;*.webm)|*.mp4;*.webm|Tous les fichiers|*.*" };
        if (dlg.ShowDialog(this) == DialogResult.OK) AddFiles(dlg.FileNames);
    }

    void RemoveSelected()
    {
        if (_cts != null || Current is not VideoClip c) return;
        _proj.Clips.Remove(c); _proj.Save(); RebuildGrid();
    }

    void RebuildGrid()
    {
        var cur = Current;
        _grid.Rows.Clear();
        foreach (var c in _proj.Clips.OrderBy(c => c.Region).ThenBy(c => c.Captured))
        {
            int i = _grid.Rows.Add();
            _grid.Rows[i].Tag = c;
            RefreshRow(_grid.Rows[i]);
            if (c == cur) _grid.CurrentCell = _grid.Rows[i].Cells["statut"];
        }
        ShowSelected();
    }

    DataGridViewRow? RowOf(VideoClip c) => _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag == c);

    void RefreshRow(DataGridViewRow r)
    {
        if (r.Tag is not VideoClip c) return;
        var v = FindVehicle(c.VehicleName);
        string status = !c.Analyzed ? "À analyser" : !c.HasSegments ? "Carte à régler" : c.SegmentsSure ? "Prêt" : "Carte à vérifier";
        if (v == null && c.Analyzed) status = "Véhicule ?";
        if (string.IsNullOrWhiteSpace(c.Region) && c.Analyzed) status = "Région ?";
        r.Cells["statut"].Value = status;
        r.Cells["statut"].Style.ForeColor = status == "Prêt" ? Theme.Success : status == "À analyser" ? Muted : Theme.Warning;
        r.Cells["vehicule"].Value = v?.Display ?? (c.VehicleName.Length > 0 ? c.VehicleName : "—");
        r.Cells["set"].Value = v?.Set ?? "";
        r.Cells["region"].Value = c.Region;
        r.Cells["carte"].Value = c.HasSegments ? $"{Timeline.Stamp(c.MapStart)}–{Timeline.Stamp(c.MapEnd)}" : "";
        r.Cells["short"].Value = c.ShortStatus;
        r.Cells["short"].Style.ForeColor = c.ShortStatus.StartsWith("✔") ? Theme.Success : c.ShortStatus.StartsWith("✖") ? Theme.Danger : Muted;
        r.Cells["fichier"].Value = Path.GetFileName(c.Path);
    }

    void Changed(VideoClip c)
    {
        _proj.Save();
        if (RowOf(c) is DataGridViewRow r) RefreshRow(r);
        UpdateSegLabel(c);
    }

    void SetDetailEnabled(bool on)
    {
        foreach (var c in new Control[] { _cbVehicle, _cbRegion, _numStart, _numEnd, _txtHint, _txtHintFr, _btnBig, _btnRedetect, _btnOneShort }) c.Enabled = on;
    }

    void ShowSelected()
    {
        var c = Current;
        _loading = true;
        try
        {
            SetDetailEnabled(c != null);
            if (c == null) { _lblTitle.Text = "Sélectionne un clip"; _lblSeg.Text = ""; _picArrival.Image = _picMap.Image = _picReveal.Image = null; return; }
            var v = FindVehicle(c.VehicleName);
            _lblTitle.Text = (v?.Display ?? "Véhicule inconnu").ToUpperInvariant();
            if (_cbVehicle.Items.Count != _vehicles().Count)
            {
                _cbVehicle.Items.Clear();
                _cbVehicle.Items.AddRange(_vehicles().OrderBy(x => x.Name).Cast<object>().ToArray());
            }
            _cbVehicle.SelectedItem = v;
            if (v == null) _cbVehicle.Text = "";
            _cbRegion.SelectedItem = Regions.All.Contains(c.Region) ? c.Region : null;
            decimal max = (decimal)Math.Max(1, c.Duration > 0 ? c.Duration : 36000);
            foreach (var n in new[] { _numStart, _numEnd }) n.Maximum = max;
            _numStart.Value = Clamp((decimal)Math.Max(0, c.MapStart), max);
            _numEnd.Value = Clamp((decimal)Math.Max(0, c.MapEnd), max);
            _txtHint.Text = c.Hint;
            _txtHintFr.Text = c.HintFr;
            UpdateSegLabel(c);
        }
        finally { _loading = false; }
        _thumbTimer.Stop(); _thumbTimer.Start();
    }

    static decimal Clamp(decimal v, decimal max) => Math.Min(Math.Max(0, Math.Round(v, 1)), max);

    void UpdateSegLabel(VideoClip c)
    {
        if (!c.Analyzed) { _lblSeg.Text = "Pas encore analysé : clique sur « Analyser »."; return; }
        string sure = c.SegmentsSure ? "carte repérée automatiquement" : "carte à vérifier (regarde les images et ajuste début / fin)";
        _lblSeg.Text = $"Clip {Timeline.Stamp(c.Duration)}  •  {sure}";
    }

    void OnTimeChanged()
    {
        if (_loading || Current is not VideoClip c) return;
        c.MapStart = (double)_numStart.Value;
        c.MapEnd = Math.Max(c.MapStart + 0.5, (double)_numEnd.Value);
        c.SegmentsSure = true;   // réglé à la main
        Changed(c);
        _thumbTimer.Stop(); _thumbTimer.Start();
    }

    // ===================================================================== aperçus
    static string ThumbDir => Path.Combine(Path.GetTempPath(), "GtaClipNamer", "thumbs");

    async Task RefreshThumbsAsync()
    {
        if (Current is not VideoClip c || !c.HasSegments) return;
        if (!await EnsureFfmpegAsync(ask: false)) return;
        var times = new[] { Math.Max(0, c.MapStart - 1.0), Math.Min(c.MapEnd - 0.5, c.MapStart + Math.Min(3, (c.MapEnd - c.MapStart) / 2)), c.VehicleShotTime };
        var pics = new[] { _picArrival, _picMap, _picReveal };
        for (int i = 0; i < 3; i++)
        {
            if (Current != c) return;
            try
            {
                Directory.CreateDirectory(ThumbDir);
                var f = Path.Combine(ThumbDir, $"{(uint)c.Path.GetHashCode():x8}_{times[i]:0.0}.jpg".Replace(',', '.'));
                if (!File.Exists(f)) await _ff!.RunAsync(FfmpegCommands.ExtractFrame(c.Path, times[i], f, 640), null, 0, CancellationToken.None);
                if (File.Exists(f))
                {
                    using var fs = File.OpenRead(f);
                    var img = Image.FromStream(fs);
                    var old = pics[i].Image; pics[i].Image = img; old?.Dispose();
                }
            }
            catch { }
        }
        _picMap.Invalidate(); _picReveal.Invalidate();
    }

    static RectangleF ImageRect(PictureBox p) => FramingEditor.ImageRect(p);

    void PlaceOnPreview(PictureBox pb, Point pt, bool map)
    {
        if (Current is not VideoClip c || pb.Image == null) return;
        var r = ImageRect(pb);
        if (!r.Contains(pt)) return;
        double fx = (pt.X - r.X) / r.Width, fy = (pt.Y - r.Y) / r.Height;
        if (map) { c.PinX = fx; c.PinY = fy; } else c.FocusX = fx;
        Changed(c);
        pb.Invalidate();
    }

    async void OpenBigEditor(bool vehicle)
    {
        if (Current is not VideoClip c || !c.HasSegments) return;
        if (!await EnsureFfmpegAsync()) return;
        using var f = new FramingEditor(c, _ff!, vehicle);
        if (f.ShowDialog(this) == DialogResult.OK)
        {
            c.SegmentsSure = true;
            Changed(c);
            ShowSelected();
        }
    }

    // ===================================================================== moteur vidéo
    async Task<bool> EnsureFfmpegAsync(bool ask = true)
    {
        if (_ff != null) return true;
        _ff = Ffmpeg.Find();
        if (_ff != null) { await _ff.DetectEncoderAsync(); return true; }
        if (!ask) return false;
        if (MessageBox.Show(this, "Le montage utilise le moteur vidéo gratuit ffmpeg.\nIl va être téléchargé une seule fois (environ 150 Mo) depuis GitHub.\n\nTélécharger maintenant ?",
                "Montage vidéo", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
        try
        {
            _status.Text = "Téléchargement du moteur vidéo…";
            var prog = new Progress<double>(p => { _bar.Value = (int)(p * 1000); _status.Text = $"Téléchargement du moteur vidéo… {p:P0}"; });
            _ff = await Ffmpeg.DownloadAsync(prog, CancellationToken.None);
            await _ff.DetectEncoderAsync();
            _status.Text = "Moteur vidéo prêt (" + (_ff.EncoderName == "h264_nvenc" ? "accélération NVIDIA" : "encodage processeur") + ").";
            _bar.Value = 0;
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Impossible de télécharger ffmpeg :\n" + ex.Message, "Montage vidéo", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    /// <summary>Installe le moteur de voix (une fois) si une voix off est cochée dans les réglages.</summary>
    async Task<bool> EnsureVoicesAsync()
    {
        var s = _proj.Settings;
        if (!s.VoiceFr && !s.VoiceEn) return true;
        if (Voices.Installed) return true;
        if (MessageBox.Show(this, "La voix off utilise les voix gratuites de Microsoft Edge (outil libre edge-tts).\n" +
                "Un petit Python portable + edge-tts (environ 30 Mo) va être téléchargé une seule fois dans ton profil.\n\nInstaller maintenant ?",
                "Voix off", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
        try
        {
            var prog = new Progress<(double p, string label)>(x => { _bar.Value = (int)(Math.Clamp(x.p, 0, 1) * 1000); _status.Text = x.label; });
            await Task.Run(() => Voices.InstallAsync(prog, CancellationToken.None));
            _bar.Value = 0;
            return true;
        }
        catch (Exception ex)
        {
            _bar.Value = 0;
            MessageBox.Show(this, ex.Message, "Voix off", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    void Busy(bool on, string label = "")
    {
        foreach (var b in new Control[] { _btnAdd, _btnShorts, _btnRegion, _btnSettings, _btnRemove, _btnRedetect, _btnOneShort, _btnBig }) b.Enabled = !on;
        _btnAnalyze.Text = on ? "⏹  Arrêter" : "🔍  Analyser";
        if (!on) { _bar.Value = 0; }
        if (label.Length > 0) _status.Text = label;
    }

    // ===================================================================== analyse
    async Task AnalyzeOrStop(VideoClip? only = null)
    {
        if (_cts != null) { _cts.Cancel(); return; }
        if (!await EnsureFfmpegAsync()) return;
        var todo = only != null ? new List<VideoClip> { only } : _proj.Clips.Where(c => !c.Analyzed).OrderBy(c => c.Captured).ToList();
        if (todo.Count == 0) { _status.Text = "Tous les clips sont déjà analysés (« Re-détecter la carte » pour recommencer un clip)."; return; }
        ClipAnalyzer analyzer;
        try { analyzer = new ClipAnalyzer(_matcher()); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); return; }

        _cts = new CancellationTokenSource();
        Busy(true);
        int k = 0;
        try
        {
            foreach (var c in todo)
            {
                k++;
                var tok = _cts.Token;
                string head = $"Analyse {k}/{todo.Count} — {Path.GetFileName(c.Path)}";
                _status.Text = head;
                var prog = new Progress<double>(p => { _bar.Value = (int)(Math.Clamp(p, 0, 1) * 1000); });
                await _ff!.ProbeAsync(c, tok);
                var raw = await _ff.GrayFramesAsync(c.Path, 96, 54, 2, tok);
                var (times, diffs) = SegmentDetector.Diffs(raw, 96, 54, 2);
                var rgb = await _ff.RgbFramesAsync(c.Path, 64, 36, 4, tok);
                var colors = SegmentDetector.MapColorScores(rgb, 64, 36);
                bool needVehicle = FindVehicle(c.VehicleName) == null;
                var (frames, veh) = await Task.Run(() => analyzer.ReadTimelineAsync(c.Path, needVehicle, prog, tok));
                var seg = SegmentDetector.Detect(c.Duration, times, diffs, frames, colors, 4);
                c.MapStart = Math.Round(seg.MapStart, 1); c.MapEnd = Math.Round(seg.MapEnd, 1); c.SegmentsSure = seg.Sure;
                c.PinTime = -1; c.PinX = 0.5; c.PinY = 0.5;   // curseur du jeu : centre de l'écran
                if (needVehicle && veh?.Vehicle != null) c.VehicleName = veh.Vehicle.Name;
                ApplyRegionMemory(c);
                if (string.IsNullOrWhiteSpace(c.Region) && seg.Region != null) c.Region = seg.Region;
                if (c.VehicleName.Length > 0 && !string.IsNullOrWhiteSpace(c.Region)) _proj.VehicleRegions[c.VehicleName] = c.Region;
                c.Analyzed = true;
                Changed(c);
                if (Current == c) ShowSelected();
            }
            _status.Text = $"Analyse terminée. Vérifie les lignes en orange (carte, véhicule ou région), puis crée les shorts.";
        }
        catch (OperationCanceledException) { _status.Text = "Analyse arrêtée."; }
        catch (Exception ex) { _status.Text = "Erreur : " + ex.Message; }
        finally { _cts.Dispose(); _cts = null; Busy(false); RebuildGrid(); }
    }

    // ===================================================================== création
    List<VideoClip> Checked()
        => _grid.Rows.Cast<DataGridViewRow>().Where(r => r.Cells["ok"].Value is true && r.Tag is VideoClip).Select(r => (VideoClip)r.Tag!).ToList();

    async Task BuildShortsAsync(bool combine, List<VideoClip>? list = null)
    {
        if (_cts != null) return;
        list ??= Checked();
        if (list.Count == 0 && Current is VideoClip cur) list = new List<VideoClip> { cur };
        if (list.Count == 0) { MessageBox.Show(this, "Coche les clips dont tu veux un short (colonne ✔)."); return; }
        var notReady = list.Where(c => !c.Analyzed || !c.HasSegments).ToList();
        if (notReady.Count > 0) { MessageBox.Show(this, $"{notReady.Count} clip(s) pas encore analysé(s) : clique d'abord sur « Analyser »."); return; }
        if (combine && (list.Count < 2 || list.Count > 3)) { MessageBox.Show(this, "Pour un short à plusieurs véhicules, coche 2 ou 3 clips."); return; }
        if (!await EnsureFfmpegAsync()) return;

        if (!await EnsureVoicesAsync()) return;
        var builder = new VideoBuilder(_ff!, _proj.Settings, FindVehicle);
        if (builder.PickMusic() == null &&
            MessageBox.Show(this, "Aucune musique trouvée (Réglages → dossier musique).\nContinuer avec le son du jeu seulement ?", "Montage vidéo",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        _cts = new CancellationTokenSource();
        Busy(true);
        var groups = combine ? new List<List<VideoClip>> { list } : list.Select(c => new List<VideoClip> { c }).ToList();
        var made = new List<string>();
        try
        {
            int k = 0;
            foreach (var g in groups)
            {
                k++;
                foreach (var c in g) { c.ShortStatus = "⏳ en cours…"; Changed(c); }
                _status.Text = $"Short {k}/{groups.Count} — {string.Join(" + ", g.Select(c => FindVehicle(c.VehicleName)?.Display ?? Path.GetFileName(c.Path)))} (encodeur {_ff!.EncoderName})";
                var prog = new Progress<double>(p => _bar.Value = (int)(Math.Clamp(p, 0, 1) * 1000));
                try
                {
                    var files = await Task.Run(() => builder.BuildShortAsync(g, prog, _cts.Token));
                    made.AddRange(files);
                    foreach (var c in g) { c.ShortStatus = "✔ " + DateTime.Now.ToString("dd/MM HH:mm") + (files.Count > 1 ? $" ({files.Count} langues)" : ""); c.ShortPath = files[0]; Changed(c); }
                }
                catch (OperationCanceledException) { foreach (var c in g) { c.ShortStatus = ""; Changed(c); } throw; }
                catch (Exception ex) { foreach (var c in g) { c.ShortStatus = "✖ erreur"; Changed(c); } Log(ex); }
            }
            _status.Text = $"{made.Count} short(s) créé(s) dans {Path.Combine(builder.OutputDir, "Shorts")}";
            if (made.Count > 0) OpenFolder(Path.Combine(builder.OutputDir, "Shorts"));
        }
        catch (OperationCanceledException) { _status.Text = "Création arrêtée."; }
        finally { _cts.Dispose(); _cts = null; Busy(false); }
    }

    async Task BuildRegionAsync()
    {
        if (_cts != null) return;
        var region = _cbRegionVideo.SelectedItem as string ?? Regions.All[0];
        var clips = _proj.Clips.Where(c => c.Region == region).OrderBy(c => c.Captured).ToList();
        var checkedIn = Checked().Where(c => c.Region == region).ToList();
        if (checkedIn.Count >= 2) clips = checkedIn.OrderBy(c => c.Captured).ToList();
        if (clips.Count == 0) { MessageBox.Show(this, $"Aucun clip dans la région {region}.\nRègle la région des clips en bas (ou analyse-les)."); return; }
        var notReady = clips.Where(c => !c.Analyzed || !c.HasSegments).ToList();
        if (notReady.Count > 0) { MessageBox.Show(this, $"{notReady.Count} clip(s) de {region} pas encore analysé(s) : clique d'abord sur « Analyser »."); return; }
        if (MessageBox.Show(this, $"Créer la vidéo YouTube « {region} » avec {clips.Count} véhicule(s) ?\n(dans l'ordre de capture ; coche-en au moins 2 pour n'en garder qu'une partie)",
                "Vidéo YouTube", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (!await EnsureFfmpegAsync()) return;

        if (!await EnsureVoicesAsync()) return;
        var builder = new VideoBuilder(_ff!, _proj.Settings, FindVehicle);
        _cts = new CancellationTokenSource();
        Busy(true, $"Vidéo YouTube {region} : {clips.Count} véhicule(s)… (encodeur {_ff!.EncoderName})");
        try
        {
            var prog = new Progress<double>(p => _bar.Value = (int)(Math.Clamp(p, 0, 1) * 1000));
            var res = await Task.Run(() => builder.BuildRegionAsync(region, clips, prog, _cts.Token));
            _status.Text = $"{res.Count} vidéo(s) YouTube créée(s) ({Timeline.Stamp(res[0].Duration)}) + description avec chapitres + miniature.";
            OpenFolder(Path.GetDirectoryName(res[0].Video));
        }
        catch (OperationCanceledException) { _status.Text = "Création arrêtée."; }
        catch (Exception ex) { Log(ex); }
        finally { _cts.Dispose(); _cts = null; Busy(false); }
    }

    void Log(Exception ex)
    {
        _status.Text = "Erreur : " + ex.Message.Split('\n')[0];
        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "journal.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  MONTAGE ERREUR : {ex}{Environment.NewLine}");
        }
        catch { }
        MessageBox.Show(this, ex.Message, "Montage vidéo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void OpenFolder(string? dir = null)
    {
        dir ??= new VideoBuilder(_ff ?? Ffmpeg.Find()!, _proj.Settings, FindVehicle).OutputDir;
        try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch { }
    }

    // ===================================================================== réglages
    void OpenSettings()
    {
        var s = _proj.Settings;
        using var f = new Form
        {
            Text = "Réglages du montage", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ClientSize = new Size(720, 520), BackColor = Bg, ForeColor = Fg, Font = Theme.Body(10.5f),
            Icon = Theme.LoadIcon()
        };
        Theme.DarkTitleBar(f);
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(16), AutoScroll = true };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        int row = 0;
        TextBox Folder(string label, string value, string hint)
        {
            var tb = new TextBox { Text = value, Dock = DockStyle.Fill, PlaceholderText = hint };
            var b = new Button(); Theme.Secondary(b, "…");
            b.Click += (_, _) => { using var d = new FolderBrowserDialog { SelectedPath = tb.Text }; if (d.ShowDialog(f) == DialogResult.OK) tb.Text = d.SelectedPath; };
            t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 10, 0) }, 0, row);
            t.Controls.Add(tb, 1, row); t.Controls.Add(b, 2, row); row++;
            return tb;
        }
        TrackBar Slider(string label, double value)
        {
            var tr = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, Value = (int)Math.Round(value * 100), Dock = DockStyle.Fill };
            var lbl = new Label { AutoSize = true, Margin = new Padding(6, 8, 0, 0), Text = tr.Value + " %" };
            tr.ValueChanged += (_, _) => lbl.Text = tr.Value + " %";
            t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 10, 0) }, 0, row);
            t.Controls.Add(tr, 1, row); t.Controls.Add(lbl, 2, row); row++;
            return tr;
        }
        var outDir = Folder("Dossier des vidéos", s.OutputDir, "par défaut : Vidéos\\Clip Namer");
        var musicDir = Folder("Dossier musique", s.MusicDir, "mets-y des musiques libres de droits (mp3, m4a…)");
        var game = Slider("Son du jeu", s.GameVolume);
        var music = Slider("Musique", s.MusicVolume);
        var chan = new TextBox { Text = s.Channel, Dock = DockStyle.Fill, PlaceholderText = "ex : @FroZn (affiché à la fin des vidéos)" };
        t.Controls.Add(new Label { Text = "Ta chaîne", AutoSize = true, Margin = new Padding(0, 8, 10, 0) }, 0, row); t.Controls.Add(chan, 1, row); row++;
        var total = new NumericUpDown { Minimum = 1, Maximum = 999, Value = Math.Clamp(s.TotalVehicles, 1, 999), Width = 90 };
        t.Controls.Add(new Label { Text = "Véhicules à trouver", AutoSize = true, Margin = new Padding(0, 8, 10, 0) }, 0, row); t.Controls.Add(total, 1, row); row++;
        var dur = new NumericUpDown { Minimum = 15, Maximum = 180, DecimalPlaces = 1, Increment = 0.5M, Value = (decimal)Math.Clamp(s.ShortSeconds, 15, 180), Width = 90 };
        t.Controls.Add(new Label { Text = "Durée des shorts (s)", AutoSize = true, Margin = new Padding(0, 8, 10, 0) }, 0, row); t.Controls.Add(dur, 1, row); row++;
        // ---- voix off
        (CheckBox cb, ComboBox combo) VoiceRow(string label, bool on, Lang lang, string current)
        {
            var cb = new CheckBox { Text = label, Checked = on, AutoSize = true, Margin = new Padding(0, 8, 10, 0), ForeColor = Fg };
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, BackColor = Theme.Raised, ForeColor = Fg };
            combo.Items.AddRange(Voices.All.Where(v => v.Lang == lang).Cast<object>().ToArray());
            combo.SelectedItem = Voices.All.FirstOrDefault(v => v.Id == current) ?? combo.Items[0];
            var play = new Button(); Theme.Secondary(play, "▶ Écouter");
            play.Click += async (_, _) => await PreviewVoiceAsync(f, play, ((VoiceOption)combo.SelectedItem!).Id, lang);
            t.Controls.Add(cb, 0, row); t.Controls.Add(combo, 1, row); t.Controls.Add(play, 2, row); row++;
            return (cb, combo);
        }
        var voiceTitle = new Label { Text = "VOIX OFF — rien de coché : pas de voix  •  les deux : une vidéo FR + une vidéo EN", AutoSize = true, ForeColor = Theme.Gold, Font = Theme.Label(11f), Margin = new Padding(0, 14, 0, 2) };
        t.Controls.Add(voiceTitle, 0, row); t.SetColumnSpan(voiceTitle, 3); row++;
        var (vFr, vFrCombo) = VoiceRow("Voix française", s.VoiceFr, Lang.Fr, s.VoiceIdFr);
        var (vEn, vEnCombo) = VoiceRow("Voix anglaise", s.VoiceEn, Lang.En, s.VoiceIdEn);

        var ok = new Button(); Theme.Primary(ok, "Enregistrer"); ok.DialogResult = DialogResult.OK;
        t.Controls.Add(ok, 1, row);
        f.Controls.Add(t); f.AcceptButton = ok;
        if (f.ShowDialog(this) != DialogResult.OK) return;
        s.OutputDir = outDir.Text.Trim(); s.MusicDir = musicDir.Text.Trim();
        s.GameVolume = game.Value / 100.0; s.MusicVolume = music.Value / 100.0;
        s.Channel = chan.Text.Trim(); s.TotalVehicles = (int)total.Value; s.ShortSeconds = (double)dur.Value;
        s.VoiceFr = vFr.Checked; s.VoiceEn = vEn.Checked;
        s.VoiceIdFr = ((VoiceOption)vFrCombo.SelectedItem!).Id; s.VoiceIdEn = ((VoiceOption)vEnCombo.SelectedItem!).Id;
        _proj.Save();
        _status.Text = "Réglages enregistrés.";
    }

    /// <summary>Fait écouter une voix (phrase d'exemple).</summary>
    async Task PreviewVoiceAsync(Form owner, Button btn, string voiceId, Lang lang)
    {
        if (!Voices.Installed)
        {
            if (MessageBox.Show(owner, "Pour écouter les voix, le moteur de voix (≈ 30 Mo, gratuit) doit être téléchargé une fois.\n\nInstaller maintenant ?",
                    "Voix off", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        }
        string old = btn.Text;
        btn.Enabled = false; btn.Text = "…";
        try
        {
            if (!Voices.Installed)
                await Task.Run(() => Voices.InstallAsync(new Progress<(double p, string label)>(x => btn.Text = $"{x.p:P0}"), CancellationToken.None));
            var file = Path.Combine(Path.GetTempPath(), "GtaClipNamer", $"apercu-{voiceId}.mp3");
            await new Voices().SynthesizeAsync(voiceId, Voices.SampleText(lang), file, CancellationToken.None);
            var ff = _ff ?? Ffmpeg.Find();
            if (ff != null)
            {
                // lecture directe dans l'appli (sans ouvrir de lecteur)
                var wav = Path.ChangeExtension(file, ".wav");
                await ff.RunAsync(new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-y", "-i", file, "-ar", "44100", "-ac", "1", wav }, null, 0, CancellationToken.None);
                if (File.Exists(wav)) { _player?.Stop(); _player = new System.Media.SoundPlayer(wav); _player.Play(); return; }
            }
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(owner, ex.Message, "Voix off", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { btn.Enabled = true; btn.Text = old; }
    }
}
