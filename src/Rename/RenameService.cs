using System.Drawing;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;

namespace GtaClipNamer;

/// <summary>Un clip ou une capture à renommer.</summary>
public sealed class RenameItem
{
    static int _next;
    public int Id { get; } = Interlocked.Increment(ref _next);
    public string Path { get; set; } = "";
    public DateTime CapturedUtc { get; set; }
    public Vehicle? Vehicle { get; set; }
    public List<Vehicle> Suggestions { get; set; } = new();
    public string Status { get; set; } = "En attente";
    public bool Sure { get; set; }
    public bool Renamed { get; set; }
    public bool Checked { get; set; }
    public string OcrText { get; set; } = "";
    public string Detail { get; set; } = "";
    /// <summary>Image d'aperçu (cache) pour les clips ; pour les captures on affiche le fichier lui-même.</summary>
    public string PreviewFile { get; set; } = "";
    /// <summary>« manuel », « OBS » ou « PS5 ».</summary>
    public string Source { get; set; } = "manuel";
    public bool IsImage => MediaFiles.IsImage(Path);
    /// <summary>Une capture d'écran est une « miniature » (vignette de vidéo).</summary>
    public bool IsThumbnail => IsImage;
}

/// <summary>
/// Renommage des clips et captures : analyse (textes du jeu lus par OCR Windows, IA qui regarde l'image pour les captures sans texte,
/// association avec un clip pris moins de 2 minutes avant / après), proposition, renommage, export des miniatures.
/// Indépendant de l'interface : l'écran (WebView2) reçoit les changements par événements.
/// </summary>
public sealed class RenameService
{
    readonly Func<List<Vehicle>> _vehicles;
    readonly Func<Matcher> _matcher;
    readonly Func<VideoSettings> _settings;
    readonly List<RenameItem> _items = new();
    CancellationTokenSource? _cts;
    bool _again;

    /// <summary>Fichiers renommés par l'appli (le surveillant OBS les ignore).</summary>
    public RenamedCache RenamedByApp { get; } = new();
    public Func<Task<Ffmpeg?>>? FfmpegProvider { get; set; }
    public event Action<RenameItem>? Changed;
    public event Action? ListChanged;
    public event Action<double, string>? Progress;
    public event Action<string, string>? Toast;   // (texte, type)

    public bool Busy => _cts != null;
    public IReadOnlyList<RenameItem> Items => _items;

    public RenameService(Func<List<Vehicle>> vehicles, Func<Matcher> matcher, Func<VideoSettings> settings)
    {
        _vehicles = vehicles; _matcher = matcher; _settings = settings;
    }

    static string CacheDir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "cache", "previews");

    // ===================================================================== liste
    /// <summary>Ajoute des fichiers ou dossiers (récursif ; une clé PS5 entière marche aussi). Renvoie les éléments ajoutés.</summary>
    public List<RenameItem> Add(IEnumerable<string> paths, string source = "manuel")
    {
        var files = new List<string>();
        foreach (var p in paths)
        {
            try
            {
                if (Directory.Exists(p))
                {
                    var create = Ps5Usb.CreateFolderIn(p);
                    files.AddRange(create != null ? Ps5Usb.EnumerateMedia(create)
                        : Directory.EnumerateFiles(p, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }));
                }
                else if (File.Exists(p)) files.Add(p);
            }
            catch { }
        }
        var added = new List<RenameItem>();
        foreach (var f in files.Where(MediaFiles.IsMedia))
        {
            if (_items.Any(i => string.Equals(i.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
            var it = new RenameItem { Path = f, Source = source };
            try { it.CapturedUtc = MediaTime.GetMediaTimestampUtc(f); } catch { it.CapturedUtc = DateTime.UtcNow; }
            if (System.IO.Path.GetFileName(f).StartsWith("[")) { it.Status = "Déjà renommé"; it.Renamed = true; }
            _items.Add(it); added.Add(it);
        }
        if (added.Count > 0) ListChanged?.Invoke();
        return added;
    }

    public RenameItem? Get(int id) => _items.FirstOrDefault(i => i.Id == id);

    public void Remove(int id)
    {
        if (Busy) return;
        var it = Get(id);
        if (it != null) { _items.Remove(it); ListChanged?.Invoke(); }
    }

    public void Clear()
    {
        if (Busy) return;
        _items.Clear(); ListChanged?.Invoke();
    }

    public int ToCheck => _items.Count(i => !i.Renamed && i.Status is "À vérifier" or "Non trouvé");
    public int RenamedCount => _items.Count(i => i.Renamed);

    // ===================================================================== noms
    /// <summary>[Set DEMOLITION DERBY][SEDAN] Willard Thirsty Grouse — tout en anglais (sans extension).</summary>
    public static string BaseName(Vehicle v)
    {
        var name = v.Category.Length > 0
            ? $"[{v.TypeEn.ToUpperInvariant()}]" + (v.Region.Length > 0 ? $"[{v.Region.ToUpperInvariant()}]" : "") + $" {v.Display}"   // base Leonida : « [EASTER EGG][GRASSRIVERS] Skunk Ape »
            : $"[Set {v.Set.ToUpperInvariant()}][{v.TypeEn.ToUpperInvariant()}] {v.Display}";
        foreach (var ch in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(ch, '-');
        return Regex.Replace(name, @"\s+", " ").Trim();
    }

    /// <summary>Nom final proposé (les captures portent le suffixe miniature et un index _01, _02… si besoin).</summary>
    public string NewName(RenameItem it, IEnumerable<string>? planned = null)
    {
        if (it.Vehicle == null) return "";
        var ext = System.IO.Path.GetExtension(it.Path).ToLowerInvariant();
        var b = BaseName(it.Vehicle);
        if (!it.IsImage) return b + ext;
        var suffix = _settings().ThumbSuffix;
        var dir = System.IO.Path.GetDirectoryName(it.Path) ?? "";
        // autres captures du même véhicule dans la liste (pas encore renommées) : elles prendront les index suivants
        var same = _items.Where(i => i.IsImage && !i.Renamed && i.Vehicle == it.Vehicle && string.Equals(System.IO.Path.GetDirectoryName(i.Path), dir, StringComparison.OrdinalIgnoreCase))
                         .OrderBy(i => i.CapturedUtc).ToList();
        int index = ThumbnailNaming.NextIndex(dir, b, suffix, planned) + Math.Max(0, same.IndexOf(it));
        bool several = same.Count > 1 || index > 1;
        return ThumbnailNaming.Name(b, suffix, index, several ? 2 : 1, ext);
    }

    // ===================================================================== choix manuels
    public void SetVehicle(RenameItem it, Vehicle v)
    {
        if (it.Renamed) return;
        if (it.Vehicle != null && it.Vehicle != v && !it.Suggestions.Contains(it.Vehicle)) it.Suggestions.Insert(0, it.Vehicle);
        it.Vehicle = v; it.Status = "Choisi"; it.Sure = true; it.Checked = true;
        Changed?.Invoke(it);
    }

    public Vehicle? FindVehicle(string text)
    {
        var txt = Matcher.Norm(text);
        if (txt.Length == 0) return null;
        var all = _vehicles();
        return all.FirstOrDefault(x => Matcher.Norm(x.ToString()) == txt || Matcher.Norm(x.Display) == txt || Matcher.Norm(x.Name) == txt)
            ?? all.Where(x => Matcher.Norm(x.Display).Contains(txt)).OrderBy(x => x.Name.Length).FirstOrDefault();
    }

    // ===================================================================== analyse
    public void Stop() => _cts?.Cancel();

    /// <summary>Analyse ce qui attend (clips d'abord, puis captures pour pouvoir les associer aux clips). autoRename : renomme ce qui est sûr.</summary>
    public async Task AnalyzeAsync(bool autoRename)
    {
        if (_cts != null) { _again = true; return; }
        ClipAnalyzer analyzer;
        try { analyzer = new ClipAnalyzer(_matcher()); }
        catch (Exception ex) { Toast?.Invoke(ex.Message, "error"); return; }
        _cts = new CancellationTokenSource();
        var ai = AiFactory.Create(_settings());
        try
        {
            do
            {
                _again = false;
                var todo = _items.Where(i => !i.Renamed && i.Status is "En attente" or "Erreur")
                                 .OrderBy(i => i.IsImage).ThenBy(i => i.CapturedUtc).ToList();
                for (int k = 0; k < todo.Count; k++)
                {
                    var item = todo[k];
                    if (_cts.IsCancellationRequested) break;
                    var tok = _cts.Token;
                    item.Status = "Analyse…"; Changed?.Invoke(item);
                    int kk = k;
                    var prog = new Progress<double>(p => { item.Status = $"Analyse… {p:P0}"; Changed?.Invoke(item); Progress?.Invoke((kk + p) / todo.Count, System.IO.Path.GetFileName(item.Path)); });
                    try
                    {
                        var path = await PlayablePathAsync(item.Path, tok);
                        var res = await Task.Run(() => analyzer.AnalyzeAsync(path, prog, tok));
                        await Task.Delay(30);
                        item.OcrText = res.OcrText; item.Detail = res.Detail;
                        item.Vehicle = res.Vehicle; item.Sure = res.Sure; item.Suggestions = res.Suggestions;
                        if (res.Preview != null) { item.PreviewFile = SavePreview(item, res.Preview); res.Preview.Dispose(); }
                        if (item.IsImage) await ImageExtrasAsync(item, ai, tok);
                        else if (item.Vehicle == null && item.PreviewFile.Length > 0) await CatalogExtrasAsync(item, ai, item.PreviewFile, tok);   // clip sans véhicule : easter egg, animal, lieu… ?
                        item.Status = item.Vehicle == null ? "Non trouvé" : item.Sure ? "Trouvé" : "À vérifier";
                        item.Checked = item.Vehicle != null && item.Sure;
                    }
                    catch (OperationCanceledException) { item.Status = "En attente"; }
                    catch (Exception ex) { item.Status = "Erreur"; item.Detail = ex.Message; item.OcrText = ex.ToString(); }
                    Changed?.Invoke(item);
                    if (autoRename && item.Status == "Trouvé") Rename(new[] { item }, quiet: true);
                }
            } while (_again && !_cts.IsCancellationRequested);
        }
        finally { _cts.Dispose(); _cts = null; Progress?.Invoke(0, ""); ListChanged?.Invoke(); }
    }

    /// <summary>
    /// Captures : si le texte du jeu n'a pas suffi, l'IA regarde la carrosserie, la calandre, les feux… ;
    /// et si un clip a été pris moins de 2 minutes avant / après, on reprend son véhicule.
    /// </summary>
    async Task ImageExtrasAsync(RenameItem item, IVisionAi? ai, CancellationToken ct)
    {
        var s = _settings();
        if ((item.Vehicle == null || !item.Sure) && ai != null && s.ThumbVisualAi)
        {
            try
            {
                var jpeg = JpegForAi(item.Path, 1280);
                var m = await VisualMatcher.IdentifyAsync(ai, jpeg, _vehicles(), ct, item.Vehicle != null ? $"le texte lu fait penser à {item.Vehicle.Display}" : null);
                if (m.Vehicle != null)
                {
                    if (item.Vehicle != null && item.Vehicle != m.Vehicle && !item.Suggestions.Contains(item.Vehicle)) item.Suggestions.Insert(0, item.Vehicle);
                    item.Vehicle = m.Vehicle;
                    item.Sure = m.Confidence >= 0.8;
                    item.Detail = $"Reconnu à l'image par {ai.Name} ({m.Confidence:P0}) : {m.Why}";
                    foreach (var o in m.Alternatives) if (!item.Suggestions.Contains(o)) item.Suggestions.Add(o);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { item.Detail = (item.Detail.Length > 0 ? item.Detail + " · " : "") + "IA : " + ex.Message.Split('\n')[0]; }
        }
        await CatalogExtrasAsync(item, ai, item.Path, ct);
        if (item.Vehicle == null || !item.Sure)
        {
            var clip = ThumbnailNaming.NearestClip(item.CapturedUtc,
                _items.Where(i => !i.IsImage && i.Vehicle != null && i.Sure).Select(i => (i, i.CapturedUtc)));
            if (clip != null)
            {
                if (item.Vehicle != null && item.Vehicle != clip.Vehicle && !item.Suggestions.Contains(item.Vehicle)) item.Suggestions.Insert(0, item.Vehicle);
                item.Vehicle = clip.Vehicle; item.Sure = true;
                var gap = (clip.CapturedUtc - item.CapturedUtc).Duration();
                item.Detail = $"Associée au clip {System.IO.Path.GetFileName(clip.Path)} (écart {gap.TotalSeconds:0} s).";
            }
        }
    }

    /// <summary>
    /// Ni véhicule ni clip associé : l'IA cherche dans la base Leonida (easter egg, animal rare, lieu, personnage, collectible…).
    /// Un élément nouveau vu avec assurance est appris (ajouté à la base perso, « à vérifier »).
    /// </summary>
    async Task CatalogExtrasAsync(RenameItem item, IVisionAi? ai, string imagePath, CancellationToken ct)
    {
        var cat = LeonidaCatalog.Current;
        if (item.Vehicle != null || cat == null) return;
        // nom d'un animal, d'un lieu, d'un collectible… écrit à l'écran : pas besoin de l'IA
        if (cat.MentionIn(item.OcrText) is CatalogEntry seen)
        {
            item.Vehicle = LeonidaCatalog.ToVehicle(seen); item.Sure = true;
            item.Detail = $"Lu à l'écran : {seen.NomEn} ({LeonidaCatalog.CategoryNames[seen.Categorie]})";
            return;
        }
        if (ai == null || !_settings().ThumbVisualAi || !File.Exists(imagePath)) return;
        try
        {
            var m = await CatalogVision.IdentifyAsync(ai, JpegForAi(imagePath, 1280), cat, ct);
            if (m.Entry == null) return;
            item.Vehicle = LeonidaCatalog.ToVehicle(m.Entry);
            item.Sure = m.Confidence >= 0.8;
            item.Detail = $"{(m.Learned ? "Nouvel élément appris" : "Reconnu dans la base Leonida")} par {ai.Name} ({m.Confidence:P0}) : {m.Why}";
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { item.Detail = (item.Detail.Length > 0 ? item.Detail + " · " : "") + "IA (base Leonida) : " + ex.Message.Split('\n')[0]; }
    }

    /// <summary>Le moteur vidéo de Windows ne lit pas le MKV (format d'OBS par défaut) : copie rapide en MP4 temporaire.</summary>
    async Task<string> PlayablePathAsync(string path, CancellationToken ct)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".mkv" or ".mov") || FfmpegProvider == null) return path;
        var ff = await FfmpegProvider();
        if (ff == null) return path;
        var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GtaClipNamer", "remux");
        Directory.CreateDirectory(tmp);
        var outp = System.IO.Path.Combine(tmp, $"{(uint)path.GetHashCode():x8}.mp4");
        if (!File.Exists(outp))
            await ff.RunAsync(new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-y", "-i", path, "-map", "0:v:0", "-map", "0:a?", "-c", "copy", "-movflags", "+faststart", outp }, null, 0, ct);
        return File.Exists(outp) ? outp : path;
    }

    static string SavePreview(RenameItem it, Bitmap bmp)
    {
        Directory.CreateDirectory(CacheDir);
        var f = System.IO.Path.Combine(CacheDir, $"{(uint)it.Path.GetHashCode():x8}-{it.Id}.jpg");
        try { bmp.Save(f, ImageFormat.Jpeg); } catch { return ""; }
        return f;
    }

    /// <summary>Image réduite en JPEG pour l'IA.</summary>
    public static byte[] JpegForAi(string path, int maxSide)
    {
        using var src = Image.FromFile(path);
        double k = Math.Min(1.0, (double)maxSide / Math.Max(src.Width, src.Height));
        using var bmp = new Bitmap(Math.Max(1, (int)(src.Width * k)), Math.Max(1, (int)(src.Height * k)));
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, 0, 0, bmp.Width, bmp.Height);
        }
        using var ms = new MemoryStream();
        var enc = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
        using var ep = new EncoderParameters(1);
        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
        bmp.Save(ms, enc, ep);
        return ms.ToArray();
    }

    // ===================================================================== renommage
    public record RenameReport(int Ok, List<string> Errors, List<(string from, string to)> Moves);

    public RenameReport Rename(IEnumerable<RenameItem> list, bool quiet)
    {
        int ok = 0;
        var errors = new List<string>();
        var moves = new List<(string, string)>();
        var planned = new List<string>();
        foreach (var it in list.Where(i => !i.Renamed && i.Vehicle != null).OrderBy(i => i.CapturedUtc).ToList())
        {
            try
            {
                var dir = System.IO.Path.GetDirectoryName(it.Path)!;
                var name = NewName(it, planned);
                var target = System.IO.Path.Combine(dir, name);
                int n = 2;
                while (File.Exists(target))
                    target = System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(name) + $" ({n++})" + System.IO.Path.GetExtension(name));
                RenamedByApp.Add(it.Path, target);
                File.Move(it.Path, target);
                Journal($"{System.IO.Path.GetFileName(it.Path)}  ->  {System.IO.Path.GetFileName(target)}");
                moves.Add((it.Path, target));
                planned.Add(target);
                it.Path = target; it.Renamed = true; it.Status = "Renommé"; it.Checked = false;
                ok++;
            }
            catch (Exception ex) { it.Status = "Erreur"; it.Detail = ex.Message; errors.Add($"{System.IO.Path.GetFileName(it.Path)} : {ex.Message}"); }
            Changed?.Invoke(it);
        }
        if (!quiet || errors.Count > 0)
            Toast?.Invoke($"{ok} fichier(s) renommé(s)." + (errors.Count > 0 ? " Erreurs : " + string.Join(" ; ", errors) : ""), errors.Count > 0 ? "warn" : "ok");
        return new RenameReport(ok, errors, moves);
    }

    /// <summary>Copie les captures miniatures vers le dossier Miniatures (réglable) ; renvoie le dossier.</summary>
    public string ExportThumbnails(IEnumerable<RenameItem> list)
    {
        var s = _settings();
        var dir = string.IsNullOrWhiteSpace(s.ThumbDir)
            ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Leonida Studio", "Miniatures")
            : s.ThumbDir;
        Directory.CreateDirectory(dir);
        int n = 0;
        foreach (var it in list.Where(i => i.IsImage && File.Exists(i.Path)))
        {
            var name = it.Renamed || it.Vehicle == null ? System.IO.Path.GetFileName(it.Path) : NewName(it);
            var target = System.IO.Path.Combine(dir, name);
            int k = 2;
            while (File.Exists(target))
                target = System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(name) + $" ({k++})" + System.IO.Path.GetExtension(name));
            File.Copy(it.Path, target);
            n++;
        }
        Toast?.Invoke($"{n} miniature(s) copiée(s) dans {dir}", "ok");
        return dir;
    }

    public static void Journal(string line)
    {
        try
        {
            File.AppendAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "journal.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}{Environment.NewLine}");
        }
        catch { }
    }
}
