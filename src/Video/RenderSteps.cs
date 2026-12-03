namespace GtaClipNamer;

/// <summary>
/// Étapes d'un montage, pour les 4 capsules du dock de progression :
/// 0 = voix off écrite par l'IA, 1 = netteté et couleurs (passages encodés), 2 = rendu GPU (assemblage), 3 = mixage audio (musique + voix).
/// </summary>
public static class RenderSteps
{
    public const int Voice = 0, Look = 1, Render = 2, Mix = 3;
    public static Action<int, double>? Report;
    public static void Set(int step, double p) { try { Report?.Invoke(step, Math.Clamp(p, 0, 1)); } catch { } }
    public static IProgress<double> Track(int step, IProgress<double>? also = null) =>
        new Progress<double>(x => { Set(step, x); also?.Report(x); });
}
