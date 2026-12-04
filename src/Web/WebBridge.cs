using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Web.WebView2.Core;

namespace GtaClipNamer;

/// <summary>Erreur renvoyée à l'interface avec un code qu'elle sait traiter (NEED_FFMPEG, NEED_VOICES, CONFIRM…).</summary>
public sealed class BridgeException : Exception
{
    public string Code { get; }
    public BridgeException(string code, string message) : base(message) => Code = code;
}

/// <summary>
/// Pont entre l'interface HTML (dossier ui/, affichée par WebView2) et le moteur C#.
/// L'interface envoie {id, cmd, args} ; le pont répond {id, ok, data | error, code} et pousse des événements {event, data}
/// (progression, changements de liste, toasts, clé USB PS5, surveillance OBS, mise à jour…).
/// </summary>
public sealed partial class WebBridge : IDisposable
{
    readonly Form _form;
    readonly CoreWebView2 _wv;
    readonly Dictionary<string, Func<JsonNode?, IReadOnlyList<string>, Task<object?>>> _handlers = new(StringComparer.Ordinal);
    readonly HashSet<string> _mapped = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTime> _lastProgress = new();

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public const string AppHost = "app.leonida";

    public WebBridge(Form form, CoreWebView2 wv)
    {
        _form = form; _wv = wv;
        _wv.WebMessageReceived += OnMessage;
        RegisterApp();
        RegisterRename();
        RegisterVideo();
        RegisterAuto();
        RegisterSettings();
        // capsules du dock : étapes réelles du montage
        DateTime lastStep = DateTime.MinValue;
        RenderSteps.Report = (step, p) =>
        {
            var now = DateTime.UtcNow;
            if (p > 0 && p < 1 && (now - lastStep).TotalMilliseconds < 60) return;
            lastStep = now;
            Emit("dock.step", new { step, p });
        };
        _ = RelayConfig.UrlAsync(CancellationToken.None);   // relais de l'IA intégrée en ligne ? (sinon : IA perso / hors ligne)
        RegisterServices();
        RegisterMini();
        RegisterCatalog();
        RegisterBank();
        AiFactory.Status += OnAiStatus;
    }

    void OnAsync(string cmd, Func<JsonNode?, Task<object?>> h) => _handlers[cmd] = (a, _) => h(a);
    void On(string cmd, Func<JsonNode?, object?> h) => _handlers[cmd] = (a, _) => Task.FromResult(h(a));
    void OnFiles(string cmd, Func<JsonNode?, IReadOnlyList<string>, Task<object?>> h) => _handlers[cmd] = h;

    // ===================================================================== messages
    async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string id = "";
        try
        {
            var msg = JsonNode.Parse(e.WebMessageAsJson);
            id = msg?["id"]?.ToString() ?? "";
            var cmd = msg?["cmd"]?.ToString() ?? "";
            var args = msg?["args"];
            var files = new List<string>();
            try
            {
                if (e.AdditionalObjects != null)
                    foreach (var o in e.AdditionalObjects)
                        if (o is CoreWebView2File f && !string.IsNullOrEmpty(f.Path)) files.Add(f.Path);
            }
            catch { }
            if (!_handlers.TryGetValue(cmd, out var h)) throw new BridgeException("UNKNOWN", "Commande inconnue : " + cmd);
            var data = await h(args, files);
            Reply(id, true, data, null, null);
        }
        catch (BridgeException ex) { Reply(id, false, null, ex.Message, ex.Code); }
        catch (OperationCanceledException) { Reply(id, false, null, "Arrêté.", "CANCELLED"); }
        catch (Exception ex)
        {
            RenameService.Journal("ERREUR interface : " + ex);
            Reply(id, false, null, ex.Message, "ERROR");
        }
    }

    void Reply(string id, bool ok, object? data, string? error, string? code)
    {
        if (id.Length == 0) return;
        Post(new JsonObject
        {
            ["id"] = id, ["ok"] = ok,
            ["data"] = data == null ? null : JsonSerializer.SerializeToNode(data, Json),
            ["error"] = error, ["code"] = code,
        });
    }

    /// <summary>Événement poussé vers l'interface (depuis n'importe quel fil).</summary>
    public void Emit(string evt, object? data = null)
        => Post(new JsonObject { ["event"] = evt, ["data"] = data == null ? null : JsonSerializer.SerializeToNode(data, Json) });

    /// <summary>Progression (limitée à ~25 messages/s par zone pour garder l'interface fluide).</summary>
    public void Progress(string scope, double p, string label, bool force = false)
    {
        lock (_lastProgress)
        {
            var now = DateTime.UtcNow;
            if (!force && _lastProgress.TryGetValue(scope, out var last) && (now - last).TotalMilliseconds < 40 && p > 0 && p < 1) return;
            _lastProgress[scope] = now;
        }
        Emit("progress", new { scope, p = Math.Clamp(double.IsFinite(p) ? p : 0, 0, 1), label });
    }

    public void Toast(string text, string kind = "info") => Emit("toast", new { text, kind });

    void Post(JsonObject o)
    {
        var json = o.ToJsonString(Json);
        void Send() { try { _wv.PostWebMessageAsJson(json); } catch { /* fenêtre fermée */ } }
        if (_form.IsDisposed) return;
        if (_form.InvokeRequired) { try { _form.BeginInvoke(new Action(Send)); } catch { } }
        else Send();
    }

    void OnAiStatus(string msg) => Emit("ai.status", new { text = msg });

    static string Str(JsonNode? a, string key, string def = "") => a?[key]?.ToString() ?? def;
    static bool Bool(JsonNode? a, string key, bool def = false) => a?[key] is JsonNode n && bool.TryParse(n.ToString(), out var b) ? b : def;
    static double Num(JsonNode? a, string key, double def = 0)
        => a?[key] is JsonNode n && double.TryParse(n.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : def;
    static List<string> StrList(JsonNode? a, string key)
        => a?[key] is JsonArray arr ? arr.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0).ToList() : new List<string>();

    // ===================================================================== fichiers locaux → adresses lisibles par la page
    /// <summary>
    /// Adresse https d'un fichier local, servie par WebView2 sans problème de CORS : chaque lecteur est relié à un nom d'hôte
    /// virtuel (C:\ → https://drive-c.leonida/). Lecture directe des vidéos dans &lt;video&gt; et des captures en HD.
    /// </summary>
    public string? MediaUrl(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':') return null;   // chemins réseau : non servis
            char drive = char.ToLowerInvariant(root[0]);
            var host = $"drive-{drive}.leonida";
            if (_mapped.Add(host))
                _wv.SetVirtualHostNameToFolderMapping(host, root, CoreWebView2HostResourceAccessKind.Allow);
            var rel = full[root.Length..].Replace('\\', '/');
            var url = $"https://{host}/" + string.Join("/", rel.Split('/').Select(Uri.EscapeDataString));
            long v = 0; try { v = File.GetLastWriteTimeUtc(full).Ticks % 1_000_000_007; } catch { }
            return url + "?v=" + v;
        }
        catch { return null; }
    }

    // ===================================================================== fenêtre, boîtes de dialogue, application
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    const int WM_NCLBUTTONDOWN = 0xA1;
    static readonly Dictionary<string, int> Edges = new()
    {
        ["caption"] = 2, ["left"] = 10, ["right"] = 11, ["top"] = 12, ["topleft"] = 13, ["topright"] = 14,
        ["bottom"] = 15, ["bottomleft"] = 16, ["bottomright"] = 17,
    };

    void RegisterApp()
    {
        On("win.minimize", _ => { _form.WindowState = FormWindowState.Minimized; return null; });
        On("win.maximize", _ =>
        {
            _form.WindowState = _form.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            return new { maximized = _form.WindowState == FormWindowState.Maximized };
        });
        On("win.close", _ => { _form.BeginInvoke(new Action(_form.Close)); return null; });
        On("win.drag", a =>
        {
            // déplacement / redimensionnement natifs (aimantation Windows comprise) depuis la barre de titre et les bords de la page
            var edge = Str(a, "edge", "caption");
            if (_form.WindowState == FormWindowState.Maximized && edge != "caption") return null;
            if (!Edges.TryGetValue(edge, out var ht)) return null;
            ReleaseCapture();
            SendMessage(_form.Handle, WM_NCLBUTTONDOWN, (IntPtr)ht, IntPtr.Zero);
            return null;
        });
        On("app.open", a =>
        {
            var p = Str(a, "path");
            if (p.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || Directory.Exists(p) || File.Exists(p))
                try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch { }
            return null;
        });
        On("app.reveal", a =>
        {
            var p = Str(a, "path");
            if (File.Exists(p)) try { Process.Start("explorer.exe", $"/select,\"{p}\""); } catch { }
            return null;
        });
        On("dialog.files", a =>
        {
            var kind = Str(a, "kind", "media");
            using var d = new OpenFileDialog
            {
                Multiselect = Bool(a, "multi", true),
                Title = Str(a, "title", "Choisis tes fichiers"),
                Filter = kind switch
                {
                    "video" => "Vidéos|*.mp4;*.webm;*.mkv;*.mov;*.avi;*.m4v|Tous les fichiers|*.*",
                    "image" => "Images|*.png;*.jpg;*.jpeg;*.webp|Tous les fichiers|*.*",
                    "audio" => "Musiques|*.mp3;*.wav;*.flac;*.ogg;*.opus;*.m4a;*.aac;*.aiff|Tous les fichiers|*.*",
                    "csv" => "Tableaux CSV|*.csv|Tous les fichiers|*.*",
                    "font" => "Polices|*.otf;*.ttf|Tous les fichiers|*.*",
                    _ => "Clips et captures|*.mp4;*.webm;*.mkv;*.mov;*.jpg;*.jpeg;*.png;*.webp|Tous les fichiers|*.*",
                },
            };
            return d.ShowDialog(_form) == DialogResult.OK ? d.FileNames : Array.Empty<string>();
        });
        On("dialog.folder", a =>
        {
            using var d = new FolderBrowserDialog { Description = Str(a, "title", "Choisis un dossier"), UseDescriptionForTitle = true, SelectedPath = Str(a, "start") };
            return d.ShowDialog(_form) == DialogResult.OK ? d.SelectedPath : null;
        });
        // fichiers glissés dans la page : WebView2 transmet leurs vrais chemins
        OnFiles("drop", async (a, files) =>
        {
            var target = Str(a, "target");
            if (files.Count == 0) return 0;
            if (target == "mini") return files;   // le Mini-Maker ouvre lui-même l'image
            if (target == "video") return VideoAdd(files);
            if (target == "auto") return AutoAdd(files);
            return await RenameAddAsync(files, "manuel");
        });
        On("app.init", _ => new
        {
            name = AppInfo.Name,
            version = Updater.CurrentText,
            theme = Settings.Theme,
            maximized = _form.WindowState == FormWindowState.Maximized,
            vehicles = VehicleList(),
            regions = Regions.All,
            voices = Voices.All.Select(v => new { id = v.Id, label = v.Label, lang = v.Lang.ToString().ToLowerInvariant() }),
            moods = MusicLibrary.Moods,
            storyKinds = AutoAi.StoryKinds,
        });
    }

    public void NotifyWindowState() => Emit("win.state", new { maximized = _form.WindowState == FormWindowState.Maximized });

    public void Dispose()
    {
        AiFactory.Status -= OnAiStatus;
        try { _wv.WebMessageReceived -= OnMessage; } catch { }
        DisposeServices();
        _remover?.Dispose();
    }
}
