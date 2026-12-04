using System.Diagnostics;
using System.IO.Compression;

namespace GtaClipNamer;

/// <summary>Banque d'assets partagée (lecture) et extension navigateur (téléchargement, lien Mode Créateur).</summary>
public sealed partial class WebBridge
{
    void RegisterBank()
    {
        OnAsync("bank.list", async a =>
        {
            var (items, online, error) = await AssetBank.ListAsync(Bool(a, "refresh"), CancellationToken.None);
            return new
            {
                online, error, categories = AssetBank.Categories,
                items = items.Select(i =>
                {
                    var local = AssetBank.LocalFile(i);
                    return new { id = i.Id, category = i.Category, name = i.Name, brand = i.Brand, star = i.Standout, thumb = File.Exists(local) ? WorkUrl(local) : i.ImageUrl };
                }),
            };
        });
        OnAsync("bank.file", async a =>
        {
            var (items, _, _) = await AssetBank.ListAsync(false, CancellationToken.None);
            var it = items.FirstOrDefault(i => i.Id == Str(a, "id")) ?? throw new BridgeException("GONE", "Asset introuvable, actualise la banque.");
            try { var f = await AssetBank.FileAsync(it, CancellationToken.None); return new { path = f, url = WorkUrl(f) }; }
            catch (Exception ex) when (ex is HttpRequestException or IOException) { throw new BridgeException("NET", "Image indisponible : " + ex.Message); }
        });
        On("ext.download", _ =>
        {
            var src = Path.Combine(UiDir, "ext");
            if (!Directory.Exists(src)) throw new BridgeException("GONE", "Extension absente de cette version.");
            var dst = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Leonida-Studio-Extension.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            if (File.Exists(dst)) File.Delete(dst);
            ZipFile.CreateFromDirectory(src, dst);
            try { Process.Start("explorer.exe", $"/select,\"{dst}\""); } catch { }
            return new { path = dst };
        });
        ExtensionLink.Published += name => { Emit("bank.published", new { name }); Toast($"« {name} » publié dans la banque partagée.", "ok"); };
        ExtensionLink.Start();
    }
}
