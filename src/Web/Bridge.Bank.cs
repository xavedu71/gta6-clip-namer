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
            var (sb, _) = await RelayConfig.SupabaseAsync(CancellationToken.None);
            return new
            {
                online, error, categories = AssetBank.Categories,
                items = items.Select(i =>
                {
                    var local = Path.Combine(AssetBank.Dir, "files", i.Path.Replace('/', Path.DirectorySeparatorChar));
                    var thumb = File.Exists(local) ? WorkUrl(local) : sb.Length > 0 ? $"{sb}/storage/v1/object/public/assets-bank/{string.Join('/', i.Path.Split('/').Select(Uri.EscapeDataString))}" : "";
                    return new { id = i.Id, category = i.Category, name = i.Name, thumb, w = i.Width, h = i.Height };
                }),
            };
        });
        OnAsync("bank.file", async a =>
        {
            var (items, _, _) = await AssetBank.ListAsync(false, CancellationToken.None);
            var it = items.FirstOrDefault(i => i.Id == (long)Num(a, "id")) ?? throw new BridgeException("GONE", "Asset introuvable, actualise la banque.");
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
