namespace GtaClipNamer;

/// <summary>Nom du logiciel et dossiers par défaut (les anciens dossiers « Clip Namer » restent utilisés s'ils existent).</summary>
public static class AppInfo
{
    public const string Name = "Leonida Studio";

    /// <summary>Version de l'appli (« 4.3.0 »).</summary>
    public static string Version { get { var v = typeof(AppInfo).Assembly.GetName().Version ?? new Version(0, 0, 0); return $"{v.Major}.{v.Minor}.{v.Build}"; } }

    static string Pick(Environment.SpecialFolder root)
    {
        var baseDir = Environment.GetFolderPath(root);
        var old = Path.Combine(baseDir, "Clip Namer");
        return Directory.Exists(old) ? old : Path.Combine(baseDir, Name);
    }

    public static string VideosDir => Pick(Environment.SpecialFolder.MyVideos);
    public static string MusicDir => Pick(Environment.SpecialFolder.MyMusic);
}
