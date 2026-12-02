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

    // Repère du véhicule (position relative dans l'image, à l'instant PinTime de la source)
    public double PinX { get; set; } = 0.5;
    public double PinY { get; set; } = 0.55;
    public double PinTime { get; set; } = -1;

    /// <summary>Indice en anglais affiché à l'écran (ex. "Inside the parking garage, level 2").</summary>
    public string Hint { get; set; } = "";

    public string ShortStatus { get; set; } = "";
    public string ShortPath { get; set; } = "";

    [JsonIgnore] public bool HasSegments => MapStart >= 0 && MapEnd > MapStart && Duration > 0;
    [JsonIgnore] public double RevealStart => MapEnd;
    [JsonIgnore] public double EffectivePinTime => PinTime >= 0 ? PinTime : Math.Min(Duration - 0.2, MapEnd + 1.5);
}

public sealed class VideoSettings
{
    public string OutputDir { get; set; } = "";
    public string MusicDir { get; set; } = "";
    public double GameVolume { get; set; } = 0.35;
    public double MusicVolume { get; set; } = 0.55;
    public double ShortSeconds { get; set; } = 61.0;
    public string Channel { get; set; } = "";          // ex. "@FroZn" (affiché en fin de vidéo)
    public int TotalVehicles { get; set; } = 259;       // objectif de la collection (texte de fin)
}

public sealed class VideoProject
{
    public List<VideoClip> Clips { get; set; } = new();
    public VideoSettings Settings { get; set; } = new();
    /// <summary>Région mémorisée par véhicule (Name → région).</summary>
    public Dictionary<string, string> VehicleRegions { get; set; } = new();

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "montage.json");

    public static VideoProject Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<VideoProject>(File.ReadAllText(path), Json) ?? new VideoProject();
        }
        catch { }
        return new VideoProject();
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
