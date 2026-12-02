using System.Diagnostics;
using System.Drawing;

namespace GtaClipNamer;

/// <summary>
/// Réglages communs aux deux ateliers de montage : dossiers, son, réseaux (YouTube / TikTok), voix off, IA, musique libre.
/// Fenêtre redimensionnable, sections empilées, défilement si la fenêtre est petite.
/// </summary>
public sealed class SettingsForm : GlassForm
{
    readonly VideoSettings _s;
    readonly Action _save;
    readonly TableLayoutPanel _t = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(22, 14, 22, 14) };
    int _row;
    System.Media.SoundPlayer? _player;

    ComboBox _mood = null!;
    TextBox _outDir = null!, _musicDir = null!, _yt = null!, _tt = null!, _ytLogo = null!, _ttLogo = null!, _gemKey = null!, _claudeKey = null!;
    TrackBar _game = null!, _music = null!;
    NumericUpDown _total = null!, _dur = null!;
    CheckBox _vFr = null!, _vEn = null!;
    ComboBox _vFrCombo = null!, _vEnCombo = null!, _ai = null!;
    readonly Label _aiStatus = new() { AutoSize = true, ForeColor = Theme.Muted };

    public SettingsForm(VideoSettings s, Action save)
    {
        _s = s; _save = save;
        Text = "Réglages du montage";
        StartPosition = FormStartPosition.CenterParent; Size = new Size(860, 820); MinimumSize = new Size(560, 420);
        BackColor = Theme.Bg; ForeColor = Theme.Ink; Font = Theme.Body(10.5f); Icon = Theme.LoadIcon();
        Theme.DarkTitleBar(this);
        _t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Build();

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(0, 0, 0, 8) };
        scroll.Controls.Add(_t);
        var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(18, 8, 18, 12), BackColor = Color.Transparent };
        var ok = new Button(); Theme.Primary(ok, "✔  Enregistrer"); ok.Click += (_, _) => { Apply(); DialogResult = DialogResult.OK; Close(); };
        var cancel = new Button(); Theme.Secondary(cancel, "Annuler"); cancel.DialogResult = DialogResult.Cancel;
        foot.Controls.AddRange(new Control[] { ok, cancel });
        Controls.Add(scroll); Controls.Add(foot);
        AcceptButton = ok; CancelButton = cancel;
        Theme.DarkInputs(this);
        FormClosed += (_, _) => _player?.Stop();
    }

    // ------------------------------------------------------------------ construction
    void Section(string title, string? help = null)
    {
        var l = new Label { Text = title, AutoSize = true, UseMnemonic = false, ForeColor = Theme.Gold, Font = Theme.Display(19f), Margin = new Padding(0, _row == 0 ? 0 : 18, 0, 0) };
        _t.Controls.Add(l, 0, _row); _t.SetColumnSpan(l, 3); _row++;
        var bar = new SunsetStrip { Height = 3, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 6) };
        _t.Controls.Add(bar, 0, _row); _t.SetColumnSpan(bar, 3); _row++;
        if (help != null) Help(help);
    }

    void Help(string text)
    {
        var h = new Label { Text = text, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Body(9.5f), Margin = new Padding(0, 0, 0, 6), MaximumSize = new Size(760, 0) };
        _t.Controls.Add(h, 0, _row); _t.SetColumnSpan(h, 3); _row++;
    }

    Label Lbl(string t) => new() { Text = t, AutoSize = true, Margin = new Padding(0, 9, 14, 0), ForeColor = Theme.Ink };

    void Row(string label, Control c, Control? extra = null)
    {
        _t.Controls.Add(Lbl(label), 0, _row);
        if (c is NumericUpDown) c.Anchor = AnchorStyles.Left; else c.Dock = DockStyle.Fill;
        c.Margin = new Padding(0, 5, 8, 5);
        _t.Controls.Add(c, 1, _row);
        if (extra != null) { extra.Margin = new Padding(0, 2, 0, 2); _t.Controls.Add(extra, 2, _row); }
        _row++;
    }

    TextBox PathRow(string label, string value, string hint, bool folder, string filter = "")
    {
        var tb = new TextBox { Text = value, PlaceholderText = hint };
        var b = new Button(); Theme.Secondary(b, "Parcourir…"); b.Font = Theme.Body(9.5f); b.MinimumSize = new Size(0, 30); b.Padding = new Padding(8, 2, 8, 2);
        b.Click += (_, _) =>
        {
            if (folder) { using var d = new FolderBrowserDialog { SelectedPath = tb.Text }; if (d.ShowDialog(this) == DialogResult.OK) tb.Text = d.SelectedPath; }
            else { using var d = new OpenFileDialog { Filter = filter }; if (d.ShowDialog(this) == DialogResult.OK) tb.Text = d.FileName; }
        };
        Row(label, tb, b);
        return tb;
    }

    TrackBar SliderRow(string label, double v)
    {
        var tr = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, Value = (int)Math.Round(Math.Clamp(v, 0, 1) * 100), TickStyle = TickStyle.None, Height = 32 };
        var lbl = new Label { AutoSize = true, Text = tr.Value + " %", ForeColor = Theme.Muted, Margin = new Padding(0, 8, 0, 0) };
        tr.ValueChanged += (_, _) => lbl.Text = tr.Value + " %";
        Row(label, tr, lbl);
        return tr;
    }

    void Build()
    {
        Section("APPARENCE", "Ambiance de l'interface (les vidéos gardent toujours leur propre style). Prise en compte au prochain démarrage.");
        _mood = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        _mood.Items.AddRange(new object[] { "🌅  Sunset (crépuscule Vice City)", "🏖  Ocean Drive Day (journée)" });
        _mood.SelectedIndex = Theme.Mode == UiMode.Sunset ? 0 : 1;
        Row("Ambiance", _mood);
        Section("DOSSIERS & SON");
        _outDir = PathRow("Dossier des vidéos", _s.OutputDir, "par défaut : Vidéos\\Clip Namer", true);
        _musicDir = PathRow("Dossier musique", _s.MusicDir, "mp3, wav, m4a, flac, ogg… (sous-dossiers compris)", true);
        var lib = new Button(); Theme.Primary(lib, "🎵  Musique libre de droits…");
        lib.Click += (_, _) =>
        {
            _s.MusicDir = _musicDir.Text.Trim();
            using var f = new MusicLibraryForm(_s, _save);
            f.ShowDialog(this);
            _musicDir.Text = _s.MusicDir;
        };
        var libRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        libRow.Controls.Add(lib);
        libRow.Controls.Add(new Label { Text = "cherche, écoute et ajoute des musiques utilisables en vidéo monétisée (crédit ajouté tout seul)", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(8, 12, 0, 0), MaximumSize = new Size(420, 0) });
        Row("", libRow);
        _game = SliderRow("Son du jeu", _s.GameVolume);
        _music = SliderRow("Musique", _s.MusicVolume);
        _total = new NumericUpDown { Minimum = 1, Maximum = 999, Value = Math.Clamp(_s.TotalVehicles, 1, 999), Width = 100 };
        Row("Véhicules à trouver", _total);
        _dur = new NumericUpDown { Minimum = 15, Maximum = 180, DecimalPlaces = 1, Increment = 0.5M, Value = (decimal)Math.Clamp(_s.ShortSeconds, 15, 180), Width = 100 };
        Row("Durée des shorts (s)", _dur);

        Section("RÉSEAUX", "Affichés à la fin des vidéos avec leur logo, et ajoutés aux descriptions. Les logos YouTube et TikTok sont intégrés à l'appli ; choisis une autre image seulement si tu veux la remplacer.");
        _yt = new TextBox { Text = _s.Channel, PlaceholderText = "ex : @FroZn" };
        Row("Chaîne YouTube", _yt);
        _tt = new TextBox { Text = _s.TikTok, PlaceholderText = "ex : @frozn.gta" };
        Row("Compte TikTok", _tt);
        _ytLogo = PathRow("Logo YouTube (option)", _s.YouTubeLogo, "vide = logo intégré", false, "Images|*.png;*.jpg;*.jpeg;*.webp");
        _ttLogo = PathRow("Logo TikTok (option)", _s.TikTokLogo, "vide = logo intégré", false, "Images|*.png;*.jpg;*.jpeg;*.webp");
        var credit = new LinkLabel { Text = "Pictos YouTube et TikTok : picto designed by get-picto.com", AutoSize = true, Margin = new Padding(0, 2, 0, 6), LinkColor = Theme.Teal, ActiveLinkColor = Theme.Gold, ForeColor = Theme.Muted, Font = Theme.Body(9f) };
        credit.LinkArea = new LinkArea(credit.Text.IndexOf("get-picto.com", StringComparison.Ordinal), "get-picto.com".Length);
        credit.LinkClicked += (_, _) => Open("https://www.get-picto.com");
        _t.Controls.Add(credit, 0, _row); _t.SetColumnSpan(credit, 3); _row++;

        Section("VOIX OFF", "Rien de coché : pas de voix. Les deux cochées : une vidéo en français ET une en anglais. Voix gratuites de Microsoft Edge (installées une fois, ~30 Mo).");
        (CheckBox, ComboBox) VoiceRow(string label, bool on, Lang lang, string current)
        {
            var cb = new CheckBox { Text = label, Checked = on, AutoSize = true, Margin = new Padding(0, 9, 14, 0) };
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(0, 5, 8, 5) };
            combo.Items.AddRange(Voices.All.Where(v => v.Lang == lang).Cast<object>().ToArray());
            combo.SelectedItem = Voices.All.FirstOrDefault(v => v.Id == current) ?? combo.Items[0];
            var play = new Button(); Theme.Secondary(play, "▶ Écouter");
            play.Click += async (_, _) => await PreviewVoiceAsync(play, ((VoiceOption)combo.SelectedItem!).Id, lang);
            _t.Controls.Add(cb, 0, _row); _t.Controls.Add(combo, 1, _row); _t.Controls.Add(play, 2, _row); _row++;
            return (cb, combo);
        }
        (_vFr, _vFrCombo) = VoiceRow("Voix française", _s.VoiceFr, Lang.Fr, _s.VoiceIdFr);
        (_vEn, _vEnCombo) = VoiceRow("Voix anglaise", _s.VoiceEn, Lang.En, _s.VoiceIdEn);

        Section("IA QUI REGARDE LES IMAGES",
            "Elle regarde des images de tes clips et écrit une voix off qui décrit ce qu'on voit (« sous le porche, derrière la maison rose »), avec des phrases toujours différentes. " +
            "Sans IA : phrases intégrées variées. Ton abonnement Claude ou Gemini ne donne pas de clé API : il en faut une à part. " +
            "Gemini : clé GRATUITE sur aistudio.google.com/apikey (limite quotidienne, les images de l'offre gratuite peuvent servir à Google). " +
            "Claude : clé payante sur console.anthropic.com (quelques centimes par vidéo).");
        _ai = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _ai.Items.AddRange(new object[] { "Aucune (phrases intégrées)", "Gemini (Google) — gratuit", "Claude (Anthropic) — payant" });
        _ai.SelectedIndex = (int)_s.AiProvider;
        Row("IA utilisée", _ai);
        _gemKey = new TextBox { Text = KeyStore.Get("gemini"), UseSystemPasswordChar = true, PlaceholderText = "colle ta clé Gemini (AIza…)" };
        var gLink = new Button(); Theme.Secondary(gLink, "Obtenir une clé");
        gLink.Click += (_, _) => Open("https://aistudio.google.com/apikey");
        Row("Clé Gemini", _gemKey, gLink);
        _claudeKey = new TextBox { Text = KeyStore.Get("claude"), UseSystemPasswordChar = true, PlaceholderText = "colle ta clé Claude (sk-ant-…)" };
        var cLink = new Button(); Theme.Secondary(cLink, "Obtenir une clé");
        cLink.Click += (_, _) => Open("https://console.anthropic.com/settings/keys");
        Row("Clé Claude", _claudeKey, cLink);
        var test = new Button(); Theme.Secondary(test, "🧪  Tester l'IA");
        test.Click += async (_, _) => await TestAiAsync(test);
        var testRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        testRow.Controls.Add(test); _aiStatus.Margin = new Padding(8, 12, 0, 0); _aiStatus.MaximumSize = new Size(480, 0); testRow.Controls.Add(_aiStatus);
        Row("", testRow);
        Help("Les clés sont rangées chiffrées dans ton profil Windows (jamais dans les vidéos ni sur GitHub).");
    }

    static void Open(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

    void Apply()
    {
        _s.OutputDir = _outDir.Text.Trim(); _s.MusicDir = _musicDir.Text.Trim();
        _s.GameVolume = _game.Value / 100.0; _s.MusicVolume = _music.Value / 100.0;
        _s.TotalVehicles = (int)_total.Value; _s.ShortSeconds = (double)_dur.Value;
        _s.Channel = _yt.Text.Trim(); _s.TikTok = _tt.Text.Trim(); _s.YouTubeLogo = _ytLogo.Text.Trim(); _s.TikTokLogo = _ttLogo.Text.Trim();
        _s.VoiceFr = _vFr.Checked; _s.VoiceEn = _vEn.Checked;
        _s.VoiceIdFr = ((VoiceOption)_vFrCombo.SelectedItem!).Id; _s.VoiceIdEn = ((VoiceOption)_vEnCombo.SelectedItem!).Id;
        var provider = (AiProvider)Math.Max(0, _ai.SelectedIndex);
        if (provider != _s.AiProvider) { _s.GeminiModel = ""; _s.ClaudeModel = ""; }
        _s.AiProvider = provider;
        KeyStore.Set("gemini", _gemKey.Text); KeyStore.Set("claude", _claudeKey.Text);
        _save();
        var mood = _mood.SelectedIndex == 1 ? UiMode.OceanDay : UiMode.Sunset;
        if (mood != Theme.Mode)
        {
            new UiSettings { Mode = mood }.Save();
            if (MessageBox.Show(this, "Nouvelle ambiance enregistrée. Redémarrer l'appli maintenant pour l'appliquer ?", "Ambiance",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                Application.Restart();
        }
    }

    async Task TestAiAsync(Button b)
    {
        var tmp = new VideoSettings { AiProvider = (AiProvider)Math.Max(0, _ai.SelectedIndex) };
        KeyStore.Set("gemini", _gemKey.Text); KeyStore.Set("claude", _claudeKey.Text);
        var ai = AiFactory.Create(tmp);
        if (ai == null) { _aiStatus.Text = "Choisis une IA et colle sa clé."; _aiStatus.ForeColor = Theme.Warning; return; }
        b.Enabled = false; _aiStatus.ForeColor = Theme.Muted;
        ai.MaxRetries = 0;   // test : pas d'attente, on veut savoir tout de suite
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using var tick = new System.Windows.Forms.Timer { Interval = 500 };
        tick.Tick += (_, _) => _aiStatus.Text = $"Test en cours… {sw.Elapsed.TotalSeconds:0} s";
        tick.Start(); _aiStatus.Text = "Test en cours…";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try
        {
            var answer = await ai.AskAsync("Tu réponds en une phrase courte.", "Dis bonjour à FroZn en une phrase, façon commentateur de GTA 6.", Array.Empty<byte[]>(), false, cts.Token);
            tick.Stop();
            _aiStatus.Text = $"✔ {ai.Name} ({(tmp.AiProvider == AiProvider.Gemini ? tmp.GeminiModel : tmp.ClaudeModel)}, {sw.Elapsed.TotalSeconds:0} s) : {answer.Trim()}";
            _aiStatus.ForeColor = Theme.Success;
            _s.GeminiModel = tmp.GeminiModel; _s.ClaudeModel = tmp.ClaudeModel;
        }
        catch (OperationCanceledException)
        {
            tick.Stop();
            _aiStatus.Text = "✖ Pas de réponse en 45 s (connexion, pare-feu ou service saturé). Réessaie dans une minute.";
            _aiStatus.ForeColor = Theme.Danger;
        }
        catch (Exception ex) { tick.Stop(); _aiStatus.Text = "✖ " + ex.Message; _aiStatus.ForeColor = Theme.Danger; }
        finally { b.Enabled = true; }
    }

    async Task PreviewVoiceAsync(Button btn, string voiceId, Lang lang)
    {
        if (!Voices.Installed &&
            MessageBox.Show(this, "Pour écouter les voix, le moteur de voix (≈ 30 Mo, gratuit) doit être téléchargé une fois.\n\nInstaller maintenant ?",
                "Voix off", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        string old = btn.Text;
        btn.Enabled = false; btn.Text = "…";
        try
        {
            if (!Voices.Installed)
                await Task.Run(() => Voices.InstallAsync(new Progress<(double p, string label)>(x => btn.Text = $"{x.p:P0}"), CancellationToken.None));
            var file = Path.Combine(Path.GetTempPath(), "GtaClipNamer", $"apercu-{voiceId}.mp3");
            await new Voices().SynthesizeAsync(voiceId, Voices.SampleText(lang), file, CancellationToken.None);
            var ff = Ffmpeg.Find();
            if (ff != null)
            {
                var wav = Path.ChangeExtension(file, ".wav");
                await ff.RunAsync(new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-y", "-i", file, "-ar", "44100", "-ac", "1", wav }, null, 0, CancellationToken.None);
                if (File.Exists(wav)) { _player?.Stop(); _player = new System.Media.SoundPlayer(wav); _player.Play(); return; }
            }
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Voix off", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { btn.Enabled = true; btn.Text = old; }
    }
}
