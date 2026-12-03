using System.Text.Json;
using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>Réglages : dossiers et son, sources & automatisation, captures miniatures, image, réseaux, voix off, IA, apparence.</summary>
public sealed partial class WebBridge
{
    void RegisterSettings()
    {
        On("settings.get", _ => SettingsDto());
        On("settings.save", a =>
        {
            var p = a?["settings"] as JsonObject;
            if (p != null)
            {
                // fusion : seuls les champs envoyés changent
                var merged = JsonSerializer.SerializeToNode(Settings, Json)!.AsObject();
                foreach (var kv in p)
                {
                    if (kv.Key is "geminiKey" or "claudeKey" or "keys") continue;
                    merged[kv.Key] = kv.Value?.DeepClone();
                }
                var next = merged.Deserialize<VideoSettings>(Json);
                if (next != null) CopySettings(next, Settings);
            }
            // clés API : chiffrées à part (DPAPI) ; vide = inchangé, "-" = effacée
            foreach (var (field, name) in new[] { ("geminiKey", "gemini"), ("claudeKey", "claude"), ("openrouterKey", "openrouter") })
            {
                var k = Str(p, field);
                if (k.Trim().Length == 0) continue;
                // clé collée alors que l'IA est sur « Aucune » : on choisit l'IA de cette clé
                if (k != "-" && Settings.AiProvider == AiProvider.None) Settings.AiProvider = name switch { "gemini" => AiProvider.Gemini, "openrouter" => AiProvider.OpenRouter, _ => AiProvider.Claude };
                KeyStore.Set(name, k == "-" ? "" : k.Trim());
                // nouvelle clé : le modèle sera choisi à nouveau pour elle
                if (name == "gemini") Settings.GeminiModel = ""; else if (name == "openrouter") Settings.OpenRouterModel = ""; else Settings.ClaudeModel = "";
            }
            _proj.Save();
            ApplySources();
            if (_ff != null && p?.ContainsKey("encoder") == true) _ = _ff.DetectEncoderAsync(Settings.Encoder);
            return SettingsDto();
        });
        On("settings.theme", a =>
        {
            Settings.Theme = Str(a, "theme", "sunset") == "ocean" ? "ocean" : "sunset";
            _proj.Save();
            return new { theme = Settings.Theme };
        });
    }

    /// <summary>Recopie toutes les propriétés modifiables (l'objet réglages est partagé avec le moteur).</summary>
    static void CopySettings(VideoSettings from, VideoSettings to)
    {
        foreach (var prop in typeof(VideoSettings).GetProperties())
            if (prop.CanRead && prop.CanWrite) prop.SetValue(to, prop.GetValue(from));
    }

    object SettingsDto() => new
    {
        settings = Settings,
        keys = new
        {
            gemini = KeyStore.Get("gemini").Length > 0, claude = KeyStore.Get("claude").Length > 0,
            geminiHint = KeyStore.Hint("gemini"), claudeHint = KeyStore.Hint("claude"),
            openrouter = KeyStore.Get("openrouter").Length > 0, openrouterHint = KeyStore.Hint("openrouter"),
        },
        defaults = new
        {
            outputDir = AppInfo.VideosDir,
            musicDir = MusicLibrary.DefaultDir,
            thumbDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AppInfo.Name, "Miniatures"),
        },
        engine = EngineStatus(),
        obs = ObsStatus(),
        auto = _auto.Settings,
    };
}
