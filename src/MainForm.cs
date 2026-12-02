using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;

namespace GtaClipNamer;

public sealed class ClipItem
{
    public string Path = "";
    public DateTime Captured;
    public Vehicle? Vehicle;
    public List<Vehicle> Suggestions = new();
    public string Status = "En attente";
    public bool Sure;
    public bool Renamed;
    public string OcrText = "";
    public string Detail = "";
    public Bitmap? Preview;
    public DataGridViewRow Row = null!;
    public bool IsImage => ClipAnalyzer.IsImage(Path);
}

public sealed class MainForm : Form
{
    // ---- couleurs ----
    static readonly Color Bg = Color.FromArgb(24, 26, 32), Panel2 = Color.FromArgb(34, 37, 46),
        Fg = Color.FromArgb(230, 232, 238), Muted = Color.FromArgb(150, 155, 170),
        Accent = Color.FromArgb(255, 196, 0), Ok = Color.FromArgb(90, 200, 120),
        Warn = Color.FromArgb(255, 170, 60), Bad = Color.FromArgb(235, 90, 90);

    readonly string _dbPath = System.IO.Path.Combine(AppContext.BaseDirectory, "vehicules.csv");
    List<Vehicle> _vehicles = new();
    Matcher _matcher = null!;
    readonly List<ClipItem> _items = new();
    CancellationTokenSource? _cts;
    bool _analyzeAgain;

    readonly DataGridView _grid = new();
    readonly Button _btnAdd = new(), _btnAnalyze = new(), _btnRename = new(), _btnDb = new(), _btnClear = new();
    readonly CheckBox _chkAuto = new();
    readonly Label _lblInfo = new(), _lblDrop = new();
    readonly PictureBox _preview = new();
    readonly ComboBox _cbVehicle = new();
    readonly TextBox _txtOcr = new();
    readonly CheckBox _chkOcr = new();
    readonly Label _lblSel = new(), _lblProposal = new(), _lblNewName = new(), _lblDetail = new();
    readonly FlowLayoutPanel _suggest = new();
    readonly Button _btnValidate = new();
    bool _updatingCombo;

    public MainForm()
    {
        Text = "GTA VI — Renommeur automatique de clips et captures";
        Width = 1300; Height = 860; MinimumSize = new Size(1050, 680);
        BackColor = Bg; ForeColor = Fg; Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        DragEnter += OnDragEnter; DragDrop += OnDragDrop;

        BuildUi();
        LoadDb();
    }

    // ===================================================================== UI
    void BuildUi()
    {
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(10, 10, 10, 0), BackColor = Bg, WrapContents = false };
        StyleButton(_btnAdd, "➕  Ajouter des fichiers…", Panel2); _btnAdd.Click += (_, _) => PickFiles();
        StyleButton(_btnAnalyze, "🔍  Analyser", Accent, Color.Black); _btnAnalyze.Click += async (_, _) => await AnalyzeOrStop();
        StyleButton(_btnRename, "✏️  Renommer les cochés", Ok, Color.Black); _btnRename.Click += (_, _) => RenameChecked(ask: true);
        StyleButton(_btnClear, "Vider la liste", Panel2); _btnClear.Click += (_, _) => ClearList();
        StyleButton(_btnDb, "Base des véhicules…", Panel2); _btnDb.Click += (_, _) => OpenDb();
        _chkAuto.Text = "⚡ Tout automatique"; _chkAuto.Checked = true; _chkAuto.AutoSize = true;
        _chkAuto.ForeColor = Accent; _chkAuto.Margin = new Padding(6, 8, 0, 0);
        new ToolTip().SetToolTip(_chkAuto, "Analyse dès que tu déposes des fichiers et renomme tout seul ceux reconnus avec certitude.\nLes autres restent en orange/rouge pour que tu choisisses.");
        _lblInfo.AutoSize = true; _lblInfo.ForeColor = Muted; _lblInfo.Margin = new Padding(14, 9, 0, 0);
        top.Controls.AddRange(new Control[] { _btnAdd, _btnAnalyze, _btnRename, _btnClear, _btnDb, _chkAuto, _lblInfo });

        _lblDrop.Text = "⬇  Glisse ici tes clips (MP4 / WebM) et captures (JPG / PNG), ou tout le dossier PS5 de la clé USB  ⬇";
        _lblDrop.Dock = DockStyle.Top; _lblDrop.Height = 30; _lblDrop.ForeColor = Accent;
        _lblDrop.Font = new Font("Segoe UI Semibold", 10f);
        _lblDrop.TextAlign = ContentAlignment.MiddleCenter; _lblDrop.BackColor = Panel2;

        // ---- grille ----
        _grid.Dock = DockStyle.Fill;
        _grid.BackgroundColor = Bg; _grid.BorderStyle = BorderStyle.None; _grid.GridColor = Panel2;
        _grid.EnableHeadersVisualStyles = false;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Panel2;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Fg;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 9.5f);
        _grid.DefaultCellStyle.BackColor = Bg; _grid.DefaultCellStyle.ForeColor = Fg;
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(60, 64, 80);
        _grid.DefaultCellStyle.SelectionForeColor = Fg;
        _grid.RowHeadersVisible = false; _grid.AllowUserToAddRows = false; _grid.AllowUserToDeleteRows = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; _grid.MultiSelect = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.RowTemplate.Height = 26;
        _grid.AllowDrop = true; _grid.DragEnter += OnDragEnter; _grid.DragDrop += OnDragDrop;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "ok", HeaderText = "✔", FillWeight = 4 });
        AddCol("statut", "Statut", 11); AddCol("clip", "Fichier", 22); AddCol("date", "Capture", 9);
        AddCol("vehicule", "Véhicule", 18); AddCol("set", "Set", 11); AddCol("type", "Type", 11);
        AddCol("nouveau", "Nouveau nom", 30);
        _grid.SelectionChanged += (_, _) => ShowSelected();
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };

        // ---- panneau du bas : ce que le logiciel propose pour le fichier sélectionné ----
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 300, ColumnCount = 2, BackColor = Panel2, Padding = new Padding(8) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 470));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _preview.Dock = DockStyle.Fill; _preview.SizeMode = PictureBoxSizeMode.Zoom; _preview.BackColor = Color.Black;

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12, 0, 0, 0) };
        for (int i = 0; i < 8; i++) right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _lblSel.AutoSize = true; _lblSel.ForeColor = Muted; _lblSel.Text = "Sélectionne un fichier dans la liste";
        _lblProposal.AutoSize = true; _lblProposal.ForeColor = Accent; _lblProposal.Font = new Font("Segoe UI Semibold", 15f);
        _lblProposal.Margin = new Padding(0, 4, 0, 0);
        _lblNewName.AutoSize = true; _lblNewName.ForeColor = Fg; _lblNewName.Font = new Font("Consolas", 10f);
        _lblDetail.AutoSize = true; _lblDetail.ForeColor = Muted; _lblDetail.Margin = new Padding(0, 2, 0, 6);

        StyleButton(_btnValidate, "✔  C'est bon : renommer et passer au suivant", Ok, Color.Black);
        _btnValidate.Font = new Font("Segoe UI Semibold", 10.5f); _btnValidate.Click += (_, _) => ValidateCurrent();

        var lblSug = new Label { AutoSize = true, ForeColor = Muted, Text = "Pas le bon ? Clique sur le bon véhicule :", Margin = new Padding(0, 10, 0, 2) };
        _suggest.AutoSize = true; _suggest.WrapContents = true; _suggest.Dock = DockStyle.Top; _suggest.MaximumSize = new Size(800, 0);

        var searchRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        var lblCb = new Label { AutoSize = true, ForeColor = Muted, Text = "…ou cherche-le :", Margin = new Padding(0, 7, 6, 0) };
        _cbVehicle.Width = 520; _cbVehicle.DropDownStyle = ComboBoxStyle.DropDown;
        _cbVehicle.AutoCompleteMode = AutoCompleteMode.SuggestAppend; _cbVehicle.AutoCompleteSource = AutoCompleteSource.ListItems;
        _cbVehicle.Font = new Font("Segoe UI", 10.5f); _cbVehicle.Enabled = false;
        _cbVehicle.SelectedIndexChanged += (_, _) => ApplyComboChoice();
        _cbVehicle.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { ApplyComboText(); e.SuppressKeyPress = true; } };
        _chkOcr.Text = "Voir le texte lu"; _chkOcr.AutoSize = true; _chkOcr.ForeColor = Muted; _chkOcr.Margin = new Padding(14, 6, 0, 0);
        _chkOcr.CheckedChanged += (_, _) => _txtOcr.Visible = _chkOcr.Checked;
        searchRow.Controls.AddRange(new Control[] { lblCb, _cbVehicle, _chkOcr });

        _txtOcr.Dock = DockStyle.Fill; _txtOcr.Multiline = true; _txtOcr.ReadOnly = true; _txtOcr.ScrollBars = ScrollBars.Vertical;
        _txtOcr.BackColor = Bg; _txtOcr.ForeColor = Muted; _txtOcr.BorderStyle = BorderStyle.None; _txtOcr.Font = new Font("Consolas", 8.5f);
        _txtOcr.Visible = false;

        right.Controls.Add(_lblSel, 0, 0); right.Controls.Add(_lblProposal, 0, 1); right.Controls.Add(_lblNewName, 0, 2);
        right.Controls.Add(_lblDetail, 0, 3); right.Controls.Add(_btnValidate, 0, 4); right.Controls.Add(lblSug, 0, 5);
        right.Controls.Add(_suggest, 0, 6); right.Controls.Add(searchRow, 0, 7); right.Controls.Add(_txtOcr, 0, 8);
        bottom.Controls.Add(_preview, 0, 0); bottom.Controls.Add(right, 1, 0);

        Controls.Add(_grid);
        Controls.Add(bottom);
        Controls.Add(_lblDrop);
        Controls.Add(top);
        ShowSelected();
    }

    void AddCol(string name, string header, float weight)
        => _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight, ReadOnly = true });

    static void StyleButton(Button b, string text, Color back, Color? fore = null)
    {
        b.Text = text; b.AutoSize = true; b.FlatStyle = FlatStyle.Flat; b.BackColor = back;
        b.ForeColor = fore ?? Fg; b.FlatAppearance.BorderSize = 0; b.Padding = new Padding(8, 3, 8, 3);
        b.Margin = new Padding(0, 0, 8, 0); b.Cursor = Cursors.Hand;
    }

    // ===================================================================== Base de véhicules
    void LoadDb()
    {
        try
        {
            string embedded;
            using (var s = typeof(MainForm).Assembly.GetManifestResourceStream("vehicules.csv")!)
            using (var rd = new StreamReader(s)) embedded = rd.ReadToEnd();

            if (File.Exists(_dbPath) && !VehicleDb.IsCurrentFormat(File.ReadAllText(_dbPath)))
            {   // ancienne version de la base : on la garde de côté et on installe la nouvelle
                var old = System.IO.Path.Combine(AppContext.BaseDirectory, "vehicules_ancienne_version.csv");
                File.Copy(_dbPath, old, overwrite: true);
                File.Delete(_dbPath);
            }
            if (!File.Exists(_dbPath)) File.WriteAllText(_dbPath, embedded, new System.Text.UTF8Encoding(true));
            _vehicles = VehicleDb.Parse(File.ReadAllText(_dbPath));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Impossible de lire la base des véhicules :\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        _matcher = new Matcher(_vehicles);
        _cbVehicle.Items.Clear();
        _cbVehicle.Items.AddRange(_vehicles.OrderBy(v => v.Name).Cast<object>().ToArray());
        UpdateInfo();
    }

    void OpenDb()
    {
        var r = MessageBox.Show(this,
            $"La base contient {_vehicles.Count} véhicules (fichier vehicules.csv à côté du programme).\n\n" +
            "Oui = ouvrir le fichier pour le modifier\nNon = recharger la base après modification",
            "Base des véhicules", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
        if (r == DialogResult.Yes) Process.Start(new ProcessStartInfo(_dbPath) { UseShellExecute = true });
        else if (r == DialogResult.No) { LoadDb(); foreach (var it in _items) RefreshRow(it); ShowSelected(); }
    }

    void UpdateInfo()
    {
        int toCheck = _items.Count(i => !i.Renamed && i.Status is "À vérifier" or "Non trouvé");
        int ren = _items.Count(i => i.Renamed);
        _lblInfo.Text = $"{_items.Count} fichier(s)   •   renommés : {ren}   •   à vérifier : {toCheck}   •   base : {_vehicles.Count} véhicules";
    }

    // ===================================================================== Ajout de fichiers
    void OnDragEnter(object? s, DragEventArgs e)
        => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;

    void OnDragDrop(object? s, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) AddPaths(paths);
    }

    void PickFiles()
    {
        using var dlg = new OpenFileDialog
        {
            Multiselect = true, Title = "Choisis tes clips et captures GTA VI",
            Filter = "Clips et captures (*.mp4;*.webm;*.jpg;*.jpeg;*.png)|*.mp4;*.webm;*.jpg;*.jpeg;*.png|Tous les fichiers|*.*"
        };
        if (dlg.ShowDialog(this) == DialogResult.OK) AddPaths(dlg.FileNames);
    }

    static readonly Regex PsDate = new(@"(\d{14})", RegexOptions.Compiled);

    async void AddPaths(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
                files.AddRange(Directory.EnumerateFiles(p, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }));
            else if (File.Exists(p)) files.Add(p);
        }
        int added = 0;
        foreach (var f in files.Where(x => ClipAnalyzer.IsVideo(x) || ClipAnalyzer.IsImage(x)))
        {
            if (_items.Any(i => string.Equals(i.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
            var it = new ClipItem { Path = f, Captured = CaptureDate(f) };
            if (System.IO.Path.GetFileName(f).StartsWith("[")) { it.Status = "Déjà renommé"; it.Renamed = true; }
            _items.Add(it); added++;
        }
        RebuildGrid();
        if (added > 0 && _chkAuto.Checked)
        {
            if (_cts != null) _analyzeAgain = true;   // une analyse tourne déjà : on enchaînera
            else await AnalyzeOrStop();
        }
    }

    static DateTime CaptureDate(string f)
    {
        var m = PsDate.Match(System.IO.Path.GetFileNameWithoutExtension(f));
        if (m.Success && DateTime.TryParseExact(m.Value, "yyyyMMddHHmmss", null, System.Globalization.DateTimeStyles.None, out var d)) return d;
        return File.GetLastWriteTime(f);
    }

    void RebuildGrid()
    {
        var current = _grid.CurrentRow?.Tag as ClipItem;
        _grid.Rows.Clear();
        foreach (var it in _items.OrderBy(i => i.Captured))
        {
            int idx = _grid.Rows.Add();
            it.Row = _grid.Rows[idx];
            it.Row.Tag = it;
            RefreshRow(it);
        }
        if (current?.Row?.DataGridView != null) SelectItem(current);
        UpdateInfo();
    }

    void ClearList()
    {
        if (_cts != null) return;
        foreach (var it in _items) it.Preview?.Dispose();
        _items.Clear(); RebuildGrid(); ShowSelected();
    }

    void RemoveSelected()
    {
        if (_cts != null || _grid.CurrentRow?.Tag is not ClipItem it) return;
        it.Preview?.Dispose(); _items.Remove(it); RebuildGrid();
    }

    // ===================================================================== Lignes et nom final
    /// <summary>[Set DEMOLITION DERBY][SEDAN] Willard Thirsty Grouse.mp4 — tout en anglais.</summary>
    static string NewName(ClipItem it)
    {
        var v = it.Vehicle!;
        var name = $"[Set {v.Set.ToUpperInvariant()}][{v.TypeEn.ToUpperInvariant()}] {v.Display}";
        foreach (var ch in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(ch, '-');
        name = Regex.Replace(name, @"\s+", " ").Trim();
        return name + System.IO.Path.GetExtension(it.Path).ToLowerInvariant();
    }

    void RefreshRow(ClipItem it)
    {
        var r = it.Row;
        if (r == null || r.DataGridView == null) return;
        r.Cells["statut"].Value = it.Status;
        r.Cells["clip"].Value = (it.IsImage ? "📷 " : "🎬 ") + System.IO.Path.GetFileName(it.Path);
        r.Cells["date"].Value = it.Captured.ToString("dd/MM HH:mm:ss");
        r.Cells["vehicule"].Value = it.Vehicle?.Display ?? "—";
        r.Cells["set"].Value = it.Vehicle?.Set ?? "";
        r.Cells["type"].Value = it.Vehicle?.TypeBoth ?? "";
        r.Cells["nouveau"].Value = it.Renamed ? "" : (it.Vehicle == null ? "" : NewName(it));
        if (it.Renamed) r.Cells["ok"].Value = false;
        r.Cells["statut"].Style.ForeColor = it.Status switch
        {
            "Trouvé" or "Choisi" or "Renommé" => Ok,
            "À vérifier" => Warn,
            "Non trouvé" or "Erreur" => Bad,
            _ => Muted
        };
        r.DefaultCellStyle.ForeColor = it.Renamed ? Muted : Fg;
    }

    void SelectItem(ClipItem it)
    {
        if (it.Row?.DataGridView == null) return;
        _grid.CurrentCell = it.Row.Cells["statut"];
        _grid.FirstDisplayedScrollingRowIndex = Math.Max(0, it.Row.Index - 3);
    }

    void ShowSelected()
    {
        var it = _grid.CurrentRow?.Tag as ClipItem;
        _preview.Image = it?.Preview;
        _txtOcr.Text = it == null ? "" : it.OcrText;
        _lblSel.Text = it == null ? "Sélectionne un fichier dans la liste" : (it.IsImage ? "📷  " : "🎬  ") + System.IO.Path.GetFileName(it.Path);

        if (it == null) { _lblProposal.Text = ""; _lblNewName.Text = ""; _lblDetail.Text = ""; }
        else if (it.Renamed) { _lblProposal.Text = "✔ Déjà renommé"; _lblNewName.Text = ""; _lblDetail.Text = ""; }
        else if (it.Vehicle != null)
        {
            _lblProposal.Text = (it.Sure ? "✔ " : "❓ ") + it.Vehicle.Display;
            _lblNewName.Text = "→ " + NewName(it);
            _lblDetail.Text = it.Detail;
        }
        else
        {
            _lblProposal.Text = it.Status.StartsWith("Analyse") || it.Status == "En attente" ? "⏳ " + it.Status : "❌ Véhicule non reconnu";
            _lblNewName.Text = "";
            _lblDetail.Text = it.Detail;
        }
        _btnValidate.Enabled = it != null && !it.Renamed && it.Vehicle != null;

        // suggestions en un clic
        _suggest.SuspendLayout();
        _suggest.Controls.Clear();
        if (it != null && !it.Renamed)
            foreach (var v in it.Suggestions.Where(v => v != it.Vehicle).Take(4))
            {
                var b = new Button();
                StyleButton(b, $"{v.Display}  ·  {v.Set}", Color.FromArgb(55, 60, 75));
                b.Margin = new Padding(0, 0, 6, 6);
                b.Click += (_, _) => { SetVehicle(it, v); };
                _suggest.Controls.Add(b);
            }
        _suggest.ResumeLayout();

        _updatingCombo = true;
        _cbVehicle.Enabled = it != null && !it.Renamed;
        _cbVehicle.SelectedItem = it?.Vehicle;
        if (it?.Vehicle == null) _cbVehicle.Text = "";
        _updatingCombo = false;
    }

    void ApplyComboChoice()
    {
        if (_updatingCombo || _grid.CurrentRow?.Tag is not ClipItem it || it.Renamed) return;
        if (_cbVehicle.SelectedItem is Vehicle v && v != it.Vehicle) SetVehicle(it, v);
    }

    void ApplyComboText()
    {
        if (_updatingCombo || _grid.CurrentRow?.Tag is not ClipItem it || it.Renamed) return;
        var txt = Matcher.Norm(_cbVehicle.Text);
        if (txt.Length == 0) return;
        var v = _vehicles.FirstOrDefault(x => Matcher.Norm(x.ToString()) == txt || Matcher.Norm(x.Display) == txt || Matcher.Norm(x.Name) == txt)
             ?? _vehicles.Where(x => Matcher.Norm(x.Display).Contains(txt)).OrderBy(x => x.Name.Length).FirstOrDefault();
        if (v != null) SetVehicle(it, v);
    }

    void SetVehicle(ClipItem it, Vehicle v)
    {
        if (it.Vehicle != null && it.Vehicle != v && !it.Suggestions.Contains(it.Vehicle)) it.Suggestions.Insert(0, it.Vehicle);
        it.Vehicle = v; it.Status = "Choisi"; it.Sure = true;
        it.Row.Cells["ok"].Value = true;
        RefreshRow(it); UpdateInfo(); ShowSelected();
        _btnValidate.Focus();
    }

    /// <summary>Bouton vert : renomme le fichier affiché puis passe au suivant à vérifier.</summary>
    void ValidateCurrent()
    {
        if (_grid.CurrentRow?.Tag is not ClipItem it || it.Vehicle == null || it.Renamed) return;
        it.Sure = true;
        RenameItems(new List<ClipItem> { it }, quiet: true);
        GoToNextToCheck();
    }

    void GoToNextToCheck()
    {
        var next = _items.Where(i => !i.Renamed && i.Status is "À vérifier" or "Non trouvé" or "Choisi" or "Trouvé")
                         .OrderBy(i => i.Captured).FirstOrDefault();
        if (next != null) { SelectItem(next); ShowSelected(); _btnValidate.Focus(); }
        else ShowSelected();
    }

    // ===================================================================== Analyse
    async Task AnalyzeOrStop()
    {
        if (_cts != null) { _cts.Cancel(); return; }
        ClipAnalyzer analyzer;
        try { analyzer = new ClipAnalyzer(_matcher); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); return; }

        _cts = new CancellationTokenSource();
        _btnAnalyze.Text = "⏹  Arrêter";
        _btnRename.Enabled = _btnClear.Enabled = _btnDb.Enabled = false;
        try
        {
            do
            {
                _analyzeAgain = false;
                var todo = _items.Where(i => !i.Renamed && i.Status is "En attente" or "Erreur").OrderBy(i => i.Captured).ToList();
                foreach (var item in todo)
                {
                    if (_cts.IsCancellationRequested) break;
                    var prog = new Progress<double>(p => { item.Status = $"Analyse… {p:P0}"; RefreshRow(item); if (_grid.CurrentRow?.Tag == item) ShowSelected(); });
                    item.Status = "Analyse…"; RefreshRow(item);
                    try
                    {
                        var token = _cts.Token;
                        var res = await Task.Run(() => analyzer.AnalyzeAsync(item.Path, prog, token));
                        await Task.Delay(50); // laisse passer le dernier rapport de progression
                        item.Preview?.Dispose();
                        item.Preview = res.Preview; item.OcrText = res.OcrText; item.Detail = res.Detail;
                        item.Vehicle = res.Vehicle; item.Sure = res.Sure; item.Suggestions = res.Suggestions;
                        item.Status = res.Vehicle == null ? "Non trouvé" : res.Sure ? "Trouvé" : "À vérifier";
                        item.Row.Cells["ok"].Value = res.Vehicle != null && res.Sure;
                    }
                    catch (OperationCanceledException) { item.Status = "En attente"; }
                    catch (Exception ex) { item.Status = "Erreur"; item.Detail = ex.Message; item.OcrText = ex.ToString(); }
                    RefreshRow(item); UpdateInfo();
                    if (_grid.CurrentRow?.Tag == item) ShowSelected();

                    // mode automatique : renommage immédiat de ce qui est sûr
                    if (_chkAuto.Checked && item.Status == "Trouvé") RenameItems(new List<ClipItem> { item }, quiet: true);
                }
            } while (_analyzeAgain && !_cts.IsCancellationRequested);
        }
        finally
        {
            _cts.Dispose(); _cts = null;
            _btnAnalyze.Text = "🔍  Analyser";
            _btnRename.Enabled = _btnClear.Enabled = _btnDb.Enabled = true;
        }

        int toCheck = _items.Count(i => !i.Renamed && i.Status is "À vérifier" or "Non trouvé");
        int done = _items.Count(i => i.Status == "Renommé");
        if (toCheck > 0)
        {
            GoToNextToCheck();
            MessageBox.Show(this,
                $"Analyse terminée : {done} fichier(s) renommé(s) automatiquement.\n\n" +
                $"{toCheck} fichier(s) à vérifier : pour chacun, regarde le véhicule proposé en bas,\n" +
                "clique sur « C'est bon » ou sur le bon véhicule dans les suggestions.", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else if (done > 0)
            MessageBox.Show(this, $"Terminé : {done} fichier(s) renommé(s) automatiquement. 👍", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        ShowSelected();
    }

    // ===================================================================== Renommage
    void RenameChecked(bool ask)
    {
        _grid.EndEdit();
        var list = _items.Where(i => !i.Renamed && i.Vehicle != null && i.Row.Cells["ok"].Value is true).ToList();
        if (list.Count == 0) { MessageBox.Show(this, "Coche les fichiers à renommer (colonne ✔).", Text); return; }
        if (ask)
        {
            var dup = list.GroupBy(i => (i.Vehicle, i.IsImage)).Where(g => g.Count() > 1)
                          .Select(g => g.Key.Vehicle!.Display + (g.Key.IsImage ? " (captures)" : " (clips)")).ToList();
            string msg = $"Renommer {list.Count} fichier(s) ?";
            if (dup.Count > 0) msg += "\n\nAttention, même véhicule plusieurs fois :\n• " + string.Join("\n• ", dup);
            if (MessageBox.Show(this, msg, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        }
        RenameItems(list, quiet: false);
    }

    void RenameItems(List<ClipItem> list, bool quiet)
    {
        int ok = 0;
        var errors = new List<string>();
        foreach (var it in list)
        {
            try
            {
                var dir = System.IO.Path.GetDirectoryName(it.Path)!;
                var name = NewName(it);
                var target = System.IO.Path.Combine(dir, name);
                int n = 2;
                while (File.Exists(target))
                    target = System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(name) + $" ({n++})" + System.IO.Path.GetExtension(name));
                File.Move(it.Path, target);
                Log($"{System.IO.Path.GetFileName(it.Path)}  ->  {System.IO.Path.GetFileName(target)}");
                it.Path = target; it.Renamed = true; it.Status = "Renommé";
                ok++;
            }
            catch (Exception ex) { it.Status = "Erreur"; it.Detail = ex.Message; errors.Add($"{System.IO.Path.GetFileName(it.Path)} : {ex.Message}"); }
            RefreshRow(it);
        }
        UpdateInfo(); ShowSelected();
        if (errors.Count > 0 || !quiet)
            MessageBox.Show(this, $"{ok} fichier(s) renommé(s)." + (errors.Count > 0 ? "\n\nErreurs :\n" + string.Join("\n", errors) : ""), Text,
                MessageBoxButtons.OK, errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }

    static void Log(string line)
    {
        try
        {
            File.AppendAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "journal.txt"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}{Environment.NewLine}");
        }
        catch { }
    }
}
