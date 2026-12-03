using System.Text.Json;
using System.Text.Json.Serialization;

namespace GtaClipNamer;

/// <summary>Un clip de véhicule dans l'atelier de montage.</summary>
public sealed class VideoClip
{
    public string Path { get; set; } = "";
    public string VehicleName { get; set; } = "";     // Vehicle.Name dans la base
    public string Region { get; set; } = "";
    public DateTime Captured { get; set; }

    // Infos techniques (ffprobe)
    public double Duration { get; set; }
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public double Fps { get; set; } = 60;
    public bool HasAudio { get; set; } = true;

    // Découpage : arrivée [0, MapStart] · carte [MapStart, MapEnd] · véhicule [MapEnd, Duration]
    public double MapStart { get; set; } = -1;
    public double MapEnd { get; set; } = -1;
    public bool SegmentsSure { get; set; }
    public bool Analyzed { get; set; }

    // Repère posé SUR LA CARTE, à l'endroit du curseur du jeu (position relative dans l'image de la carte).
    // Dans GTA VI le curseur reste au centre de l'écran (la carte glisse dessous) : 0.5 / 0.5 par défaut.
    public double PinX { get; set; } = 0.5;
    public double PinY { get; set; } = 0.5;
    /// <summary>Image utilisée pour la miniature (secondes dans la source ; -1 = auto).</summary>
    public double PinTime { get; set; } = -1;
    /// <summary>Cadrage du short vertical sur le véhicule : centre horizontal (0..1) de la bande 9:16.</summary>
    public double FocusX { get; set; } = 0.5;

    /// <summary>Indice en anglais affiché à l'écran (ex. "Inside the parking garage, level 2").</summary>
    public string Hint { get; set; } = "";
    /// <summary>Indice en français (vidéos en français ; vide = indice anglais à l'écran, rien à la voix).</summary>
    public string HintFr { get; set; } = "";

    /// <summary>Voix off écrite par l'IA (gardée pour ne pas la redemander à chaque montage).</summary>
    public string AiScript { get; set; } = "";
    public string AiScriptKey { get; set; } = "";

    public string ShortStatus { get; set; } = "";
    public string ShortPath { get; set; } = "";

    [JsonIgnore] public bool HasSegments => MapStart >= 0 && MapEnd > MapStart && Duration > 0;
    [JsonIgnore] public double RevealStart => MapEnd;
    /// <summary>Instant où l'on voit bien le véhicule (miniature, aperçu de cadrage).</summary>
    [JsonIgnore] public double VehicleShotTime => PinTime >= 0 ? PinTime : Math.Max(0, Math.Min(Duration - 0.2, MapEnd + Math.Min(4, Math.Max(0, Duration - MapEnd) * 0.4)));
}

public sealed class VideoSettings
{
    public string OutputDir { get; set; } = "";
    public string MusicDir { get; set; } = "";
    public double GameVolume { get; set; } = 0.35;
    public double MusicVolume { get; set; } = 0.55;
    public double ShortSeconds { get; set; } = 61.0;
    public string Channel { get; set; } = "";          // chaîne YouTube, ex. "@FroZn" (affichée en fin de vidéo)
    public string TikTok { get; set; } = "";           // compte TikTok, ex. "@frozn"
    /// <summary>Images de logo facultatives (PNG officiels téléchargés par l'utilisateur) ; sinon icônes génériques.</summary>
    public string YouTubeLogo { get; set; } = "";
    public string TikTokLogo { get; set; } = "";
    [JsonIgnore] public Socials Socials => new(Channel.Trim(), TikTok.Trim(), YouTubeLogo, TikTokLogo);
    public int TotalVehicles { get; set; } = 259;       // objectif de la collection (texte de fin)

    // Voix off : rien de coché = pas de voix (vidéo en anglais) ; FR et EN cochés = deux vidéos.
    public bool VoiceFr { get; set; }
    public bool VoiceEn { get; set; }
    public string VoiceIdFr { get; set; } = Voices.DefaultFr;
    public string VoiceIdEn { get; set; } = Voices.DefaultEn;

    // IA qui regarde les images pour écrire la voix off (clés rangées chiffrées à part, voir KeyStore)
    /// <summary>Par défaut : l'IA intégrée (relais gratuit, sans clé).</summary>
    public AiProvider AiProvider { get; set; } = AiProvider.Cloud;
    public string GeminiModel { get; set; } = "";
    public string ClaudeModel { get; set; } = "";
    public string OpenRouterModel { get; set; } = "";
    /// <summary>Crédits des musiques libres téléchargées (ajoutés aux descriptions).</summary>
    public Dictionary<string, string> MusicCredits { get; set; } = new();

    // Image : « Sublimer l'image » et encodeur (auto = carte graphique si possible)
    public EnhanceSettings Enhance { get; set; } = new();
    public string Encoder { get; set; } = "auto";

    // Sources & automatisation (OBS sur PC, clé USB PS5)
    public string ObsVideoDir { get; set; } = "";
    public string ObsShotDir { get; set; } = "";
    public bool WatchObs { get; set; }
    public bool AutoRenameObs { get; set; } = true;
    public bool WatchPs5Usb { get; set; } = true;

    // Captures « miniature »
    public string ThumbSuffix { get; set; } = "[MINIATURE]";
    public string ThumbDir { get; set; } = "";
    /// <summary>Reconnaître le véhicule d'une capture par l'image (IA) quand aucun texte du jeu n'est lisible.</summary>
    public bool ThumbVisualAi { get; set; } = true;

    // Renommer : « Tout automatique » (analyse dès l'ajout et renomme ce qui est sûr)
    public bool RenameAuto { get; set; } = true;

    // Interface
    public string Theme { get; set; } = "sunset";

    /// <summary>Langues à produire (une vidéo par langue).</summary>
    [JsonIgnore]
    public List<(Lang lang, bool voice)> Outputs
    {
        get
        {
            var l = new List<(Lang, bool)>();
            if (VoiceEn) l.Add((Lang.En, true));
            if (VoiceFr) l.Add((Lang.Fr, true));
            if (l.Count == 0) l.Add((Lang.En, false));
            return l;
        }
    }
}

public sealed class VideoProject
{
    /// <summary>2 = repère sur la carte (avant : repère cliqué sur le véhicule).</summary>
    public int Version { get; set; }
    public List<VideoClip> Clips { get; set; } = new();
    public VideoSettings Settings { get; set; } = new();
    /// <summary>Région mémorisée par véhicule (Name → région).</summary>
    public Dictionary<string, string> VehicleRegions { get; set; } = new();

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "montage.json");

    static VideoProject? _shared;
    /// <summary>Projet commun aux onglets (mêmes réglages partout).</summary>
    public static VideoProject Shared => _shared ??= Load();

    public static VideoProject Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var p = JsonSerializer.Deserialize<VideoProject>(File.ReadAllText(path), Json) ?? new VideoProject();
                if (p.Version < 2)
                {
                    // l'ancien repère était cliqué sur le véhicule : il devient le cadrage, et le repère retourne au curseur
                    foreach (var c in p.Clips) { c.FocusX = c.PinX; c.PinX = 0.5; c.PinY = 0.5; }
                    p.Version = 2;
                }
                return p;
            }
        }
        catch { }
        return new VideoProject { Version = 2 };
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, path, overwrite: true);
        }
        catch { }
    }
}

public static class Regions
{
    /// <summary>Les six régions officielles de Leonida.</summary>
    public static readonly string[] All =
        { "Vice City", "Leonida Keys", "Grassrivers", "Port Gellhorn", "Ambrosia", "Mount Kalaga" };

    /// <summary>Retrouve une région citée dans un texte lu à l'écran (carte du jeu).</summary>
    public static string? Find(IEnumerable<string> lines)
    {
        var text = Matcher.Norm(string.Join(" ", lines));
        foreach (var r in All)
            if (text.Contains(Matcher.Norm(r), StringComparison.Ordinal)) return r;
        if (text.Contains("kalaga", StringComparison.Ordinal)) return "Mount Kalaga";
        if (text.Contains("gellhorn", StringComparison.Ordinal)) return "Port Gellhorn";
        if (text.Contains("grassrlvers", StringComparison.Ordinal) || text.Contains("grassrivers", StringComparison.Ordinal)) return "Grassrivers";
        return null;
    }
}

/// <summary>Pseudos affichés en fin de vidéo, avec leur icône.</summary>
/// <summary>« Sublimer l'image » : netteté et couleurs des images du jeu dans les montages.</summary>
public sealed class EnhanceSettings
{
    public bool On { get; set; } = true;
    /// <summary>Netteté (0 à 1) ; 0,45 = réglage conseillé.</summary>
    public double Sharpen { get; set; } = 0.45;
    /// <summary>Intensité des couleurs (0 à 1,5) ; 1 = contraste 1,06, luminosité +0,015, saturation 1,14.</summary>
    public double Color { get; set; } = 1.0;
    /// <summary>Courbe tonale douce (débouche les ombres).</summary>
    public bool SoftCurve { get; set; } = true;
    /// <summary>Netteté adaptative CAS (plus fine mais environ 2,5 fois plus lente que unsharp) ; sinon unsharp doux sur la luminance.</summary>
    public bool UseCas { get; set; }
}

public sealed record Socials(string YouTube, string TikTok, string YouTubeLogo = "", string TikTokLogo = "")
{
    public bool Any => YouTube.Length > 0 || TikTok.Length > 0;
    public static readonly Socials None = new("", "");
}
