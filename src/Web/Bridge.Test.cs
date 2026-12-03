namespace GtaClipNamer;

public sealed partial class WebBridge
{
    /// <summary>Autotest : remplit l'onglet Renommer avec un clip reconnu et une capture miniature associée.</summary>
    internal void SelfTestSeed(string clip, string shot)
    {
        var added = _rename.Add(new[] { clip, shot }, "PS5");
        var v = _vehicles.FirstOrDefault(x => x.Name == "Thirsty Grouse") ?? _vehicles.FirstOrDefault();
        foreach (var it in added)
        {
            it.Vehicle = v; it.Sure = !it.IsImage; it.Status = it.IsImage ? "À vérifier" : "Trouvé"; it.Checked = true;
            it.Detail = it.IsImage ? "Associée au clip clip.mp4 (écart 48 s)." : "Nom lu à l'écran (3 images).";
            it.OcrText = "[bas droite] WILLARD THIRSTY GROUSE";
            if (v != null) it.Suggestions = _vehicles.Where(x => x != v).Take(3).ToList();
        }
        Emit("rename.list", RenameList());
        Emit("video.list", VideoList());
        Emit("auto.list", AutoList());
        Emit("obs", new { active = true, folders = new[] { @"C:\Users\FroZn\Videos\OBS" }, autoRename = true });
    }
}
