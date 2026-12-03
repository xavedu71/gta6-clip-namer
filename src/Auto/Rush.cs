using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GtaClipNamer;

/// <summary>Nature d'un passage du rush.</summary>
public enum SegClass { Action, Calm, Idle, Black, Menu, Travel }

/// <summary>Un passage du rush (entre deux changements de plan / d'activité).</summary>
public sealed class RushSeg
{
    public double Start { get; set; }
    public double End { get; set; }
    public SegClass Class { get; set; }
    /// <summary>Intérêt 0..1 (mouvement, son, changements de plan, avis de l'IA).</summary>
    public double Score { get; set; }
    public double Motion { get; set; }
    public double Loudness { get; set; }     // dB (RMS), -90 = silence
    public double Luma { get; set; }         // luminosité moyenne 0..1
    public bool Keep { get; set; }
    /// <summary>Gardé à la main (l'utilisateur a cliqué) : le choix automatique ne le change plus.</summary>
    public bool Forced { get; set; }
    public string DescEn { get; set; } = "";
    public string DescFr { get; set; } = "";
    public double? AiInterest { get; set; }
    /// <summary>Moment clé (objet ramassé, récompense, texte du jeu, avis de l'IA) : toujours gardé avec ce qui l'amène.</summary>
    public bool Key { get; set; }
    /// <summary>Textes du jeu apparus pendant ce passage (« Fragment de météorite ramassé »…).</summary>
    public List<string> Events { get; set; } = new();

    [JsonIgnore] public double Duration => End - Start;
    [JsonIgnore] public double Mid => (Start + End) / 2;

    public string ClassLabel => Class switch
    {
        SegClass.Action => "Action",
        SegClass.Calm => "Calme",
        SegClass.Idle => "Temps mort",
        SegClass.Black => "Écran noir",
        SegClass.Menu => "Menu / carte",
        SegClass.Travel => "Trajet",
        _ => "",
    };
}

public sealed class GameEvent
{
    public double T { get; set; }
    public string Text { get; set; } = "";
    /// <summary>Texte qui ressemble à une récompense / un objet ramassé / un objectif (ou qui contient un mot du but).</summary>
    public bool Strong { get; set; }
}

/// <summary>Une ligne de voix off du montage auto (instant dans la vidéo finale).</summary>
public sealed class NarrationLine
{
    public double At { get; set; }
    public string Text { get; set; } = "";
}

public sealed class RushEdit
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public List<NarrationLine> Lines { get; set; } = new();
}

/// <summary>Un rush (longue vidéo brute) à monter automatiquement.</summary>
public sealed class Rush
{
    public string Path { get; set; } = "";
    public double Duration { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double Fps { get; set; }
    public bool HasAudio { get; set; }
    public bool Analyzed { get; set; }
    public bool AiDone { get; set; }
    public string Status { get; set; } = "";
    public List<RushSeg> Segs { get; set; } = new();
    /// <summary>Ce que le joueur fait dans ce rush (ex. « easter egg : fragment de météorite + arme unique ») : guide le choix des moments.</summary>
    public string Goal { get; set; } = "";
    /// <summary>Fil conducteur trouvé par l'IA sur tout le lot (ex. « chasse aux véhicules du set Demolition Derby ») et le rôle de ce rush dedans.</summary>
    public string Story { get; set; } = "";
    /// <summary>Moments où le jeu affiche un texte (secondes, texte).</summary>
    public List<GameEvent> GameEvents { get; set; } = new();
    /// <summary>Mouvement et volume toutes les 0,5 s (pour couper au bon moment).</summary>
    public List<float> MotionTrack { get; set; } = new();
    public List<float> LoudTrack { get; set; } = new();
    /// <summary>Titre / description / voix off écrits par l'IA, par langue ("en", "fr").</summary>
    public Dictionary<string, RushEdit> Edits { get; set; } = new();

    [JsonIgnore] public double KeptSeconds => Segs.Where(s => s.Keep).Sum(s => s.Duration);
    [JsonIgnore] public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public VideoClip AsClip() => new() { Path = Path, Duration = Duration, Width = Width, Height = Height, Fps = Fps, HasAudio = HasAudio };
}

public sealed class AutoSettings
{
    /// <summary>Durée visée de la vidéo YouTube (minutes) ; 0 = automatique (environ un tiers du rush, 4 à 20 min).</summary>
    public double YouTubeMinutes { get; set; }
    public int Shorts { get; set; } = 1;
    /// <summary>Short : true = vidéo entière sur fond flou ; false = recadrée au centre (plein écran vertical).</summary>
    public bool ShortBlurBackground { get; set; } = true;
    public bool FixLight { get; set; } = true;
    public bool SpeedUpCalm { get; set; } = true;
    public string Game { get; set; } = "GTA 6";
}

public sealed class AutoProject
{
    public List<Rush> Rushes { get; set; } = new();
    public AutoSettings Settings { get; set; } = new();

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    public static string DefaultPath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "auto.json");

    public static AutoProject Load(string? path = null)
    {
        path ??= DefaultPath;
        try { if (File.Exists(path)) return JsonSerializer.Deserialize<AutoProject>(File.ReadAllText(path), Json) ?? new(); } catch { }
        return new AutoProject();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }
}

/// <summary>Mesures du rush toutes les 0,5 s.</summary>
public sealed class RushFeatures
{
    public double Step = 0.5;
    public List<double> Luma = new(), Motion = new(), MapShare = new(), Loud = new();
    public int Count => Luma.Count;

    public static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
