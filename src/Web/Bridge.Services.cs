using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>Services partagés : base de véhicules, réglages, moteur vidéo, voix, sources OBS / PS5, mises à jour, musique, IA.</summary>
public sealed partial class WebBridge
{
    readonly string _dbPath = Path.Combine(AppContext.BaseDirectory, "vehicules.csv");
    List<Vehicle> _vehicles = new();
    Matcher _matcher = new(Array.Empty<Vehicle>());
    Ffmpeg? _ff;
    readonly VideoProject _proj = VideoProject.Shared;
    readonly AutoProject _auto = AutoProject.Load();
    ObsWatcher? _obs;
    readonly ImportLog _imports = new();
    UpdateInfo? _update;
    readonly HashSet<string> _usbAnnounced = new(StringComparer.OrdinalIgnoreCase);

    public VideoSettings Settings => _proj.Settings;

    // ===================================================================== base des véhicules
    public void LoadDb()
    {
        try
        {
            string embedded;
            using (var s = typeof(WebBridge).Assembly.GetManifestResourceStream("vehicules.csv")!)
            using (var rd = new StreamReader(s)) embedded = rd.ReadToEnd();
            if (File.Exists(_dbPath) && !VehicleDb.IsCurrentFormat(File.ReadAllText(_dbPath)))
            {
                File.Copy(_dbPath, Path.Combine(AppContext.BaseDirectory, "vehicules_ancienne_version.csv"), overwrite: true);
                File.Delete(_dbPath);
            }
            if (!File.Exists(_dbPath)) File.WriteAllText(_dbPath, embedded, new System.Text.UTF8Encoding(true));
            _vehicles = VehicleDb.Parse(File.ReadAllText(_dbPath));
        }
        catch (Exception ex) { Toast("Impossible de lire la base des véhicules : " + ex.Message, "error"); }
        _matcher = new Matcher(_vehicles);
    }

    object VehicleList() => _vehicles.Select((v, i) => new
    {
        id = i, name = v.Name, make = v.Make, display = v.Display, set = v.Set, type = v.TypeEn, typeFr = v.TypeFr,
    }).ToList();

    int VehicleId(Vehicle? v) => v == null ? -1 : _vehicles.IndexOf(v);
    Vehicle? VehicleById(JsonNode? a, string key = "vehicle")
    {
        var n = a?[key];
        if (n == null) return null;
        if (int.TryParse(n.ToString(), out var i) && i >= 0 && i < _vehicles.Count) return _vehicles[i];
        return _rename.FindVehicle(n.ToString());
    }

    public Vehicle? FindVehicle(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var n = Matcher.Norm(name);
        return _vehicles.FirstOrDefault(v => Matcher.Norm(v.Name) == n || Matcher.Norm(v.Display) == n);
    }

    // ===================================================================== moteur vidéo et voix
    async Task<Ffmpeg> FF()
    {
        if (_ff != null) return _ff;
        _ff = Ffmpeg.Find();
        if (_ff == null) throw new BridgeException("NEED_FFMPEG", "Le montage utilise le moteur vidéo gratuit ffmpeg (environ 150 Mo, téléchargé une seule fois depuis GitHub).");
        await _ff.DetectEncoderAsync(Settings.Encoder);
        return _ff;
    }

    async Task<Ffmpeg?> FFQuiet()
    {
        try { return await FF(); } catch { return null; }
    }

    void NeedVoices()
    {
        if ((Settings.VoiceFr || Settings.VoiceEn) && !Voices.Installed)
            throw new BridgeException("NEED_VOICES", "La voix off utilise les voix gratuites de Microsoft Edge (edge-tts) : un petit moteur d'environ 30 Mo va être installé une seule fois dans ton profil.");
    }

    static void Confirm(JsonNode? a, string message)
    {
        if (!Bool(a, "confirmed")) throw new BridgeException("CONFIRM", message);
    }

    void RegisterServices()
    {
        OnAsync("engine.install", async a =>
        {
            var what = Str(a, "what");
            if (what == "ffmpeg")
            {
                Progress("engine", 0, "Téléchargement du moteur vidéo…", true);
                _ff = await Ffmpeg.DownloadAsync(new Progress<double>(p => Progress("engine", p, $"Téléchargement du moteur vidéo… {p:P0}")), CancellationToken.None);
                await _ff.DetectEncoderAsync(Settings.Encoder);
                Progress("engine", 1, $"Moteur vidéo prêt (encodage : {_ff.EncoderLabel}).", true);
            }
            else if (what == "voices")
            {
                await Task.Run(() => Voices.InstallAsync(new Progress<(double p, string label)>(x => Progress("engine", x.p, x.label)), CancellationToken.None));
                Progress("engine", 1, "Voix installées.", true);
            }
            return EngineStatus();
        });
        On("engine.status", _ => EngineStatus());

        // ---- base des véhicules
        On("db.open", _ => { try { Process.Start(new ProcessStartInfo(_dbPath) { UseShellExecute = true }); } catch { } return null; });
        On("db.reload", _ =>
        {
            LoadDb();
            Emit("vehicles", VehicleList());
            Emit("rename.list", RenameList());
            return new { count = _vehicles.Count };
        });

        // ---- sources : clé USB PS5
        On("usb.scan", _ => ScanUsb(announce: false));
        On("usb.import", a =>
        {
            var root = Str(a, "root");
            var files = Ps5Usb.MediaFrom(root);
            if (Bool(a, "onlyNew", true)) files = _imports.NewOnly(files);
            var added = _rename.Add(files, "PS5");
            _imports.Mark(files);
            if (added.Count > 0) _ = RenameAnalyzeAsync(Settings.RenameAuto);
            Toast($"{added.Count} fichier(s) importé(s) depuis la clé PS5.", "ok");
            return new { added = added.Count };
        });
        On("obs.status", _ => ObsStatus());

        // ---- mises à jour
        OnAsync("update.check", async a =>
        {
            _update = await Updater.CheckAsync();
            return UpdateDto();
        });
        OnAsync("update.install", async _ =>
        {
            if (_update == null) _update = await Updater.CheckAsync();
            if (_update == null) return new { started = false };
            var ok = await Updater.DownloadAndInstallAsync(_update, new Progress<double>(p => Emit("update.progress", new { p, stage = "download", version = _update.Version.ToString() })), CancellationToken.None);
            if (!ok) { Updater.OpenReleasePage(_update.PageUrl); return new { started = false }; }
            Emit("update.progress", new { p = 1.0, stage = "install", version = _update.Version.ToString() });
            // l'installateur (invisible) attend que l'appli soit fermée, puis la relance
            Task.Delay(1800).ContinueWith(t => _form.BeginInvoke(new Action(Application.Exit)));
            return new { started = true };
        });
        On("update.snooze", _ => { if (_update != null) Updater.Snooze(_update); return null; });
        On("update.page", _ => { Updater.OpenReleasePage(_update?.PageUrl); return null; });

        // ---- musique libre de droits (Openverse)
        OnAsync("music.search", async a =>
        {
            try
            {
                var list = await MusicLibrary.SearchAsync(Str(a, "q", "synthwave"), CancellationToken.None, (int)Num(a, "page", 1));
                return list.Select(t => new
                {
                    t.Id, t.Title, t.Creator, url = t.Url, t.FileType, t.Seconds, license = t.LicenseLabel, t.Page, t.Source,
                    raw = JsonSerializer.SerializeToNode(t, Json),
                }).ToList();
            }
            catch (Exception ex) { throw new BridgeException("MUSIC", ex.Message); }
        });
        OnAsync("music.add", async a =>
        {
            var t = a?["track"]?.Deserialize<FreeTrack>(Json) ?? throw new BridgeException("MUSIC", "Musique inconnue.");
            var dir = string.IsNullOrWhiteSpace(Settings.MusicDir) ? MusicLibrary.DefaultDir : Settings.MusicDir;
            var file = await MusicLibrary.DownloadAsync(t, dir, CancellationToken.None);
            Settings.MusicCredits[Path.GetFileName(file)] = t.Credit;
            if (string.IsNullOrWhiteSpace(Settings.MusicDir)) Settings.MusicDir = dir;
            _proj.Save();
            return new { file, dir };
        });

        // ---- IA
        OnAsync("ai.test", async a => await TestAiAsync(a));
        // IA intégrée (relais gratuit, sans clé) : voyant + activation en 1 clic
        OnAsync("ai.cloud.status", async _ => await CloudStatusAsync());
        OnAsync("ai.cloud.enable", async _ =>
        {
            var st = await CloudStatusAsync();
            if (!st.Ok) throw new BridgeException("AI", st.Text);
            var ai = new CloudAi { MaxRetries = 1 };
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var sw = Stopwatch.StartNew();
            try
            {
                var ans = await ai.AskAsync("Tu réponds très brièvement.", "Réponds juste : OK", Array.Empty<byte[]>(), false, cts.Token);
                Settings.AiProvider = AiProvider.Cloud;
                _proj.Save();
                return new { ok = true, text = $"Connecté : {Pretty(ai.LastModel)} — réponse en {sw.Elapsed.TotalSeconds:0.0} s" };
            }
            catch (OperationCanceledException) { throw new BridgeException("AI", "Le relais n'a pas répondu en 45 s (connexion bloquée ?)."); }
            catch (AiException ex) { throw new BridgeException("AI", ex.Message); }
        });
    }

    /// <summary>
    /// Test de l'IA : utilise la clé tapée dans le formulaire (même pas encore enregistrée) ou celle enregistrée,
    /// montre chaque étape, et n'enregistre la clé et le choix d'IA que si le test réussit.
    /// </summary>
    /// <summary>Voyant de l'IA intégrée : relais trouvé et prêt, message éventuel du relais.</summary>
    /// <summary>« openrouter · qwen/qwen2.5-vl-72b-instruct:free » → « OpenRouter Vision Free (qwen2.5-vl-72b-instruct) ».</summary>
    static string Pretty(string providerModel)
    {
        var parts = providerModel.Split('·', StringSplitOptions.TrimEntries);
        var prov = parts.Length > 0 ? parts[0] : "";
        var model = parts.Length > 1 ? parts[1] : "";
        var shortName = model.Contains('/') ? model[(model.IndexOf('/') + 1)..] : model;
        return prov switch
        {
            "openrouter" => $"OpenRouter {(model.Contains("vl") || model.Contains("vision") || model.Contains("scout") ? "Vision " : "")}Free ({shortName.Replace(":free", "")})",
            "gemini" => $"Google Gemini ({model})",
            _ => providerModel,
        };
    }

    public sealed record CloudState(bool Ok, bool Deployed, bool Active, string Text, string Message);

    async Task<CloudState> CloudStatusAsync()
    {
        try
        {
            var st = await RelayConfig.StatusAsync(CancellationToken.None);
            if (st == null) return new(false, false, Settings.AiProvider == AiProvider.Cloud, "IA intégrée pas encore en ligne : utilise ta propre clé dans « Mode avancé » en attendant.", "");
            bool ok = st["ok"]?.GetValue<bool>() == true;
            var min = st["minApp"]?.ToString() ?? "";
            if (min.Length > 0 && Version.TryParse(min, out var mv) && Version.TryParse(AppInfo.Version, out var cv) && cv < mv)
                return new(false, true, false, $"Mets à jour l'appli (version {min} ou plus) pour l'IA intégrée.", st["message"]?.ToString() ?? "");
            return new(ok, true, Settings.AiProvider == AiProvider.Cloud, ok ? "IA opérationnelle & à jour" : "Relais en ligne mais sans clé configurée.", st["message"]?.ToString() ?? "");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return new(false, true, Settings.AiProvider == AiProvider.Cloud, "Relais injoignable (pas d'Internet ?) : l'appli continue sans IA, avec la reconnaissance du texte du jeu.", "");
        }
    }

    async Task<object?> TestAiAsync(JsonNode? a)
    {
        var provider = Enum.TryParse<AiProvider>(Str(a, "provider", Settings.AiProvider.ToString()), true, out var pv) ? pv : Settings.AiProvider;
        var gem = Str(a, "geminiKey").Trim();
        var cla = Str(a, "claudeKey").Trim();
        var ork = Str(a, "openrouterKey").Trim();
        if (provider == AiProvider.None && ork.Length > 0) provider = AiProvider.OpenRouter;
        if (provider == AiProvider.Cloud) throw new BridgeException("AI", "L'IA intégrée se teste avec le bouton « ✨ Activer l'IA intégrée ».");
        // clé collée mais IA laissée sur « Aucune » : on devine
        if (provider == AiProvider.None) provider = gem.Length > 0 || (cla.Length == 0 && KeyStore.Get("gemini").Length > 0) ? AiProvider.Gemini : cla.Length > 0 || KeyStore.Get("claude").Length > 0 ? AiProvider.Claude : AiProvider.None;
        if (provider == AiProvider.None) throw new BridgeException("AI", "Choisis Gemini ou Claude dans « IA qui regarde les images », colle la clé, puis « Tester l'IA ».");
        var typed = provider switch { AiProvider.Gemini => gem, AiProvider.OpenRouter => ork, _ => cla };
        var keyName = provider switch { AiProvider.Gemini => "gemini", AiProvider.OpenRouter => "openrouter", _ => "claude" };
        var key = typed.Length > 0 ? typed : KeyStore.Get(keyName);
        if (key.Length == 0) throw new BridgeException("AI", $"Aucune clé {provider} : colle-la dans le champ puis « Tester l'IA ».");
        var warn = KeyStore.FormatWarning(provider, key);
        void step(string m) => Emit("ai.test", new { text = m });
        if (warn != null) step("⚠ " + warn);
        // modèle repris de zéro pour une nouvelle clé
        var probe = new VideoSettings { GeminiModel = typed.Length > 0 ? "" : Settings.GeminiModel, ClaudeModel = typed.Length > 0 ? "" : Settings.ClaudeModel, OpenRouterModel = typed.Length > 0 ? "" : Settings.OpenRouterModel };
        var ai = AiFactory.Create(probe, provider, key)!;
        ai.MaxRetries = 0;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var sw = Stopwatch.StartNew();
        AiFactory.Trace = step;
        step($"Connexion à {ai.Name} avec la clé {key[..Math.Min(4, key.Length)]}…{(key.Length > 8 ? key[^4..] : "")}…");
        try
        {
            var ans = await ai.AskAsync("Tu réponds très brièvement.", "Réponds juste : OK", Array.Empty<byte[]>(), false, cts.Token);
            // succès : la clé et le choix d'IA sont enregistrés
            if (typed.Length > 0) KeyStore.Set(keyName, typed);
            // « backup » : la clé sert de secours à l'IA intégrée, sans changer l'IA choisie
            if (!Bool(a, "backup")) Settings.AiProvider = provider;
            if (provider == AiProvider.Gemini) Settings.GeminiModel = probe.GeminiModel;
            else if (provider == AiProvider.OpenRouter) Settings.OpenRouterModel = probe.OpenRouterModel;
            else Settings.ClaudeModel = probe.ClaudeModel;
            _proj.Save();
            var model = provider switch { AiProvider.Gemini => probe.GeminiModel, AiProvider.OpenRouter => probe.OpenRouterModel, _ => probe.ClaudeModel };
            return new
            {
                ok = true, provider = provider.ToString(), model, hint = KeyStore.Hint(keyName),
                text = $"{ai.Name} répond ({model}) en {sw.Elapsed.TotalSeconds:0.0} s : « {ans.Trim()} ». Clé enregistrée.",
            };
        }
        catch (OperationCanceledException) { Fail($"{ai.Name} n'a pas répondu en 45 s (connexion bloquée ? pare-feu / antivirus / VPN)."); throw; }
        catch (AiException ex) { Fail(ex.Message); throw; }
        catch (Exception ex) { Fail($"{ai.Name} : erreur inattendue ({ex.GetType().Name}) : {ex.Message}"); throw; }
        finally { AiFactory.Trace = null; }

        void Fail(string msg)
        {
            RenameService.Journal("TEST IA ÉCHEC : " + msg);
            throw new BridgeException("AI", msg + (warn != null ? "\n" + warn : ""));
        }
    }

    object EngineStatus() => new
    {
        ffmpeg = _ff != null || Ffmpeg.Find() != null,
        voices = Voices.Installed,
        encoder = _ff?.EncoderName ?? "",
        encoderLabel = _ff?.EncoderLabel ?? "",
    };

    object? UpdateDto() => _update == null
        ? (object)new { available = false, current = Updater.CurrentText, latest = (string?)null, notes = "", snoozed = false }
        : new { available = true, current = Updater.CurrentText, latest = (string?)_update.Version.ToString(), notes = _update.Notes, snoozed = Updater.IsSnoozed(_update) };

    /// <summary>Vérification discrète au démarrage.</summary>
    public async Task CheckUpdatesQuietAsync()
    {
        try
        {
            _update = await Updater.CheckAsync();
            if (_update != null && !Updater.IsSnoozed(_update)) Emit("update", UpdateDto());
        }
        catch { }
    }

    // ===================================================================== sources OBS / PS5
    public void ApplySources()
    {
        var s = Settings;
        if (!s.WatchObs)
        {
            _obs?.Stop();
            Emit("obs", ObsStatus());
            return;
        }
        if (_obs == null)
        {
            _obs = new ObsWatcher();
            _obs.FileWaiting += p => Emit("obs.file", new { file = Path.GetFileName(p), state = "waiting" });
            _obs.FileReady += p => _form.BeginInvoke(new Action(async () => await OnObsFileAsync(p)));
        }
        // les fichiers renommés par l'appli ne doivent jamais revenir dans la file
        _obs.Start(new[] { s.ObsVideoDir, s.ObsShotDir });
        Emit("obs", ObsStatus());
    }

    async Task OnObsFileAsync(string path)
    {
        if (_rename.RenamedByApp.Contains(path)) return;
        var added = _rename.Add(new[] { path }, "OBS");
        if (added.Count == 0) return;
        Emit("obs.file", new { file = Path.GetFileName(path), state = "ready" });
        if (Settings.AutoRenameObs)
        {
            await RenameAnalyzeAsync(autoRename: true);
            var it = added[0];
            if (it.Renamed) Toast($"{(it.IsImage ? "📷" : "🎬")} {Path.GetFileName(it.Path)}", "ok");
            else Toast($"{Path.GetFileName(path)} : véhicule à vérifier dans Renommer.", "warn");
        }
        else Toast($"Nouveau fichier OBS en file : {Path.GetFileName(path)}", "info");
    }

    object ObsStatus() => new
    {
        active = _obs?.Active == true && Settings.WatchObs,
        folders = _obs?.Folders ?? new List<string>(),
        autoRename = Settings.AutoRenameObs,
    };

    /// <summary>Appelé quand Windows signale un lecteur branché : propose l'import des nouveautés d'une clé PS5.</summary>
    public object ScanUsb(bool announce)
    {
        var found = new List<object>();
        foreach (var create in Ps5Usb.FindCreateFolders())
        {
            var files = Ps5Usb.EnumerateMedia(create);
            var fresh = _imports.NewOnly(files);
            var root = Path.GetPathRoot(create) ?? create;
            found.Add(new { root, create, count = files.Count, newCount = fresh.Count });
            if (announce && Settings.WatchPs5Usb && fresh.Count > 0 && _usbAnnounced.Add(root + "|" + fresh.Count))
                Emit("usb", new { root, create, count = files.Count, newCount = fresh.Count });
        }
        return found;
    }

    public void ForgetUsb() => _usbAnnounced.Clear();

    void DisposeServices()
    {
        _obs?.Dispose();
        try { _proj.Save(); _auto.Save(); } catch { }
    }
}
