namespace GtaClipNamer;

/// <summary>Nom du logiciel et dossiers par défaut (les anciens dossiers « Clip Namer » restent utilisés s'ils existent).</summary>
public static class AppInfo
{
    public const string Name = "Leonida Studio";

    static string Pick(Environment.SpecialFolder root)
    {
        var baseDir = Environment.GetFolderPath(root);
        var old = Path.Combine(baseDir, "Clip Namer");
        return Directory.Exists(old) ? old : Path.Combine(baseDir, Name);
    }

    public static string VideosDir => Pick(Environment.SpecialFolder.MyVideos);
    public static string MusicDir => Pick(Environment.SpecialFolder.MyMusic);
}
