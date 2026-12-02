using System.Diagnostics;
using System.Drawing;

namespace GtaClipNamer;

/// <summary>Fenêtre « Musique libre » : chercher, écouter, ajouter à son dossier musique.</summary>
public sealed class MusicLibraryForm : Form
{
    readonly VideoSettings _s;
    readonly Action _save;
    readonly TextBox _q = new();
    readonly DataGridView _grid = new();
    readonly Label _status = new();
    readonly Button _search = new(), _play = new(), _add = new(), _more = new();
    readonly FlowLayoutPanel _moods = Theme.Toolbar(Theme.Bg, new Padding(14, 0, 14, 6));
    List<FreeTrack> _tracks = new();
    int _page = 1;
    System.Media.SoundPlayer? _player;
    CancellationTokenSource? _cts;

    public MusicLibraryForm(VideoSettings s, Action save)
    {
        _s = s; _save = save;
        Text = "Musique libre de droits — Openverse";
        StartPosition = FormStartPosition.CenterParent; Size = new Size(1000, 680); MinimumSize = new Size(640, 420);
        BackColor = Theme.Bg; ForeColor = Theme.Ink; Font = Theme.Body(10.5f); Icon = Theme.LoadIcon();
        Theme.DarkTitleBar(this);

        var top = Theme.Toolbar(Theme.Bg, new Padding(14, 12, 14, 6));
        _q.Width = 320; _q.PlaceholderText = "style, ambiance… (ex : synthwave, trap, chill)"; _q.Font = Theme.Body(11.5f); _q.Margin = new Padding(0, 8, 8, 0);
        _q.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SearchAsync(true); } };
        Theme.Primary(_search, "🔍  Chercher"); _search.Click += async (_, _) => await SearchAsync(true);
        Theme.Secondary(_play, "▶  Écouter"); _play.Click += async (_, _) => await PlayAsync();
        Theme.Secondary(_add, "⬇  Ajouter à ma musique"); _add.Click += async (_, _) => await AddAsync();
        Theme.Secondary(_more, "Plus de résultats"); _more.Click += async (_, _) => { _page++; await SearchAsync(false); };
        top.Controls.AddRange(new Control[] { _q, _search, _play, _add, _more });

        foreach (var m in MusicLibrary.Moods)
        {
            var b = new Button(); Theme.Secondary(b, m); b.Font = Theme.Body(9.5f); b.Margin = new Padding(0, 0, 6, 4);
            b.Click += async (_, _) => { _q.Text = m; await SearchAsync(true); };
            _moods.Controls.Add(b);
        }

        _grid.Dock = DockStyle.Fill; Theme.StyleGrid(_grid);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "title", HeaderText = "Titre", FillWeight = 34, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "artist", HeaderText = "Artiste", FillWeight = 22, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "len", HeaderText = "Durée", FillWeight = 8, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "lic", HeaderText = "Licence", FillWeight = 16, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "src", HeaderText = "Source", FillWeight = 10, ReadOnly = true });
        _grid.CellDoubleClick += async (_, _) => await PlayAsync();

        var foot = new Panel { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(14, 6, 14, 8), BackColor = Theme.Bg };
        _status.Dock = DockStyle.Fill; _status.ForeColor = Theme.Muted; _status.AutoEllipsis = true;
        _status.Text = "Uniquement des licences utilisables en vidéo monétisée : CC0, domaine public et CC BY (le crédit est ajouté tout seul aux descriptions).";
        foot.Controls.Add(_status);

        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 14, 0), BackColor = Theme.Bg };
        host.Controls.Add(_grid);
        Controls.Add(host); Controls.Add(foot); Controls.Add(_moods); Controls.Add(top);
        Theme.DarkInputs(this);
        FormClosed += (_, _) => { _player?.Stop(); _cts?.Cancel(); };
    }

    FreeTrack? Selected => _grid.CurrentRow?.Tag as FreeTrack;

    async Task SearchAsync(bool fresh)
    {
        if (string.IsNullOrWhiteSpace(_q.Text)) _q.Text = "synthwave";
        if (fresh) _page = 1;
        _status.Text = "Recherche…";
        try
        {
            var res = await MusicLibrary.SearchAsync(_q.Text.Trim(), CancellationToken.None, _page);
            if (fresh) { _tracks = res; _grid.Rows.Clear(); } else _tracks.AddRange(res);
            foreach (var t in res)
            {
                int i = _grid.Rows.Add(t.Title, t.Creator, t.Seconds > 0 ? TimeSpan.FromSeconds(t.Seconds).ToString(@"m\:ss") : "", t.LicenseLabel, t.Source);
                _grid.Rows[i].Tag = t;
            }
            _status.Text = $"{_tracks.Count} morceau(x). Double-clic = écouter. « Ajouter » le range dans ton dossier musique.";
        }
        catch (Exception ex) { _status.Text = "Recherche impossible (connexion ?) : " + ex.Message; }
    }

    async Task<string?> FetchPreviewAsync(FreeTrack t)
    {
        var dir = Path.Combine(Path.GetTempPath(), "GtaClipNamer", "music-preview");
        return await MusicLibrary.DownloadAsync(t, dir, CancellationToken.None);
    }

    async Task PlayAsync()
    {
        if (Selected is not FreeTrack t) return;
        _status.Text = $"Chargement de « {t.Title} »…";
        try
        {
            var f = await FetchPreviewAsync(t);
            var ff = Ffmpeg.Find();
            _player?.Stop();
            if (ff != null && f != null)
            {
                var wav = Path.ChangeExtension(f, ".preview.wav");
                if (!File.Exists(wav))
                    await ff.RunAsync(new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-y", "-i", f, "-t", "45", "-ar", "44100", "-ac", "2", wav }, null, 0, CancellationToken.None);
                _player = new System.Media.SoundPlayer(wav); _player.Play();
                _status.Text = $"▶ {t.Title} — {t.Creator} (45 premières secondes)";
            }
            else if (f != null) Process.Start(new ProcessStartInfo(f) { UseShellExecute = true });
        }
        catch (Exception ex) { _status.Text = "Lecture impossible : " + ex.Message; }
    }

    async Task AddAsync()
    {
        if (Selected is not FreeTrack t) return;
        if (string.IsNullOrWhiteSpace(_s.MusicDir)) _s.MusicDir = MusicLibrary.DefaultDir;
        _status.Text = $"Téléchargement de « {t.Title} »…";
        try
        {
            var f = await MusicLibrary.DownloadAsync(t, _s.MusicDir, CancellationToken.None);
            _s.MusicCredits[Path.GetFileName(f)] = t.Credit;
            _save();
            _status.Text = $"✔ Ajouté : {Path.GetFileName(f)}  →  {_s.MusicDir}";
        }
        catch (Exception ex) { _status.Text = "Téléchargement impossible : " + ex.Message; }
    }
}
