using System.Collections.Concurrent;
using System.Threading.Channels;

namespace GtaClipNamer;

/// <summary>Types de fichiers pris en charge.</summary>
public static class MediaFiles
{
    public static readonly string[] VideoExt = { ".mp4", ".webm", ".mkv", ".mov", ".m4v", ".avi" };
    public static readonly string[] ImageExt = { ".jpg", ".jpeg", ".png", ".webp" };
    public static bool IsVideo(string p) => VideoExt.Contains(Path.GetExtension(p).ToLowerInvariant());
    public static bool IsImage(string p) => ImageExt.Contains(Path.GetExtension(p).ToLowerInvariant());
    public static bool IsMedia(string p) => IsVideo(p) || IsImage(p);
}

/// <summary>
/// Attente qu'un fichier soit complètement écrit (OBS enregistre encore tant que le fichier grossit ou reste verrouillé).
/// </summary>
public static class FileReady
{
    /// <summary>Attente entre deux contrôles (remplaçable dans les tests).</summary>
    public static Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;
    /// <summary>Lecture de la taille (remplaçable dans les tests).</summary>
    public static Func<string, long> Length { get; set; } = p => new FileInfo(p).Length;
    /// <summary>Ouverture exclusive : true si personne d'autre n'écrit dans le fichier (remplaçable dans les tests).</summary>
    public static Func<string, bool> CanOpenExclusive { get; set; } = p =>
    {
        try { using var fs = File.Open(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    };

    /// <summary>
    /// Attend que : 1) la taille soit &gt; 0 et identique sur 3 contrôles espacés de 1 s (3 s de stabilité),
    /// 2) l'ouverture en lecture/écriture exclusive réussisse (OBS a fini d'écrire).
    /// Renvoie false si le fichier a disparu ou si le délai maximum est dépassé.
    /// </summary>
    public static async Task<bool> WaitUntilFileReadyAsync(string path, CancellationToken ct = default, TimeSpan? interval = null, TimeSpan? timeout = null)
    {
        var step = interval ?? TimeSpan.FromMilliseconds(1000);
        var limit = timeout ?? TimeSpan.FromHours(6);   // un enregistrement OBS peut durer longtemps
        var waited = TimeSpan.Zero;
        long last = -1; int stable = 0;
        while (waited <= limit)
        {
            ct.ThrowIfCancellationRequested();
            long len;
            try { len = Length(path); }
            catch (FileNotFoundException) { return false; }      // fichier supprimé ou renommé entre-temps
            catch (DirectoryNotFoundException) { return false; }
            catch (IOException) { len = -1; }
            if (len > 0 && len == last) stable++;
            else stable = len > 0 ? 1 : 0;
            last = len;
            if (stable >= 3 && CanOpenExclusive(path)) return true;
            await Delay(step, ct);
            waited += step;
        }
        return false;
    }
}

/// <summary>Fichiers que l'appli vient de renommer elle-même : le surveillant les ignore (sinon boucle infinie).</summary>
public sealed class RenamedCache
{
    readonly ConcurrentDictionary<string, DateTime> _paths = new(StringComparer.OrdinalIgnoreCase);
    readonly TimeSpan _keep;
    public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;
    public RenamedCache(TimeSpan? keep = null) => _keep = keep ?? TimeSpan.FromMinutes(10);

    public void Add(params string[] paths) { foreach (var p in paths) _paths[Path.GetFullPath(p)] = Now(); }

    public bool Contains(string path)
    {
        var now = Now();
        foreach (var kv in _paths) if (now - kv.Value > _keep) _paths.TryRemove(kv.Key, out _);
        return _paths.ContainsKey(Path.GetFullPath(path));
    }
}

/// <summary>
/// Surveillance des dossiers OBS (enregistrements et captures) : chaque nouveau fichier est mis en file,
/// attendu jusqu'à ce qu'OBS ait fini d'écrire, puis signalé (un seul traitement à la fois).
/// </summary>
public sealed class ObsWatcher : IDisposable
{
    readonly List<FileSystemWatcher> _watchers = new();
    readonly Channel<string> _queue = Channel.CreateUnbounded<string>();
    readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.OrdinalIgnoreCase);
    readonly CancellationTokenSource _cts = new();
    public RenamedCache Renamed { get; } = new();
    /// <summary>Un fichier est prêt (fini d'écrire).</summary>
    public event Action<string>? FileReady;
    /// <summary>Un fichier vient d'apparaître et attend la fin de l'enregistrement.</summary>
    public event Action<string>? FileWaiting;
    public bool Active => _watchers.Count > 0;
    public IReadOnlyList<string> Folders => _watchers.Select(w => w.Path).ToList();

    public ObsWatcher() => _ = Task.Run(WorkAsync);

    /// <summary>(Re)démarre la surveillance sur ces dossiers (ceux qui n'existent pas sont ignorés).</summary>
    public void Start(IEnumerable<string?> folders)
    {
        Stop();
        foreach (var f in folders.Where(f => !string.IsNullOrWhiteSpace(f) && Directory.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var w = new FileSystemWatcher(f!) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite };
            w.Created += (_, e) => Enqueue(e.FullPath);
            w.Renamed += (_, e) => Enqueue(e.FullPath);   // OBS « remux » / renommage après coup
            w.EnableRaisingEvents = true;
            _watchers.Add(w);
        }
    }

    public void Stop()
    {
        foreach (var w in _watchers) { w.EnableRaisingEvents = false; w.Dispose(); }
        _watchers.Clear();
    }

    /// <summary>Ajoute un fichier à la file (aussi utilisable à la main).</summary>
    public void Enqueue(string path)
    {
        if (!MediaFiles.IsMedia(path) || Renamed.Contains(path) || Path.GetFileName(path).StartsWith("[")) return;
        if (!_pending.TryAdd(path, 0)) return;
        FileWaiting?.Invoke(path);
        _queue.Writer.TryWrite(path);
    }

    async Task WorkAsync()
    {
        try
        {
            await foreach (var p in _queue.Reader.ReadAllAsync(_cts.Token))
            {
                try
                {
                    // chaque fichier attend sa fin d'écriture sans bloquer les suivants
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            if (await global::GtaClipNamer.FileReady.WaitUntilFileReadyAsync(p, _cts.Token) && !Renamed.Contains(p))
                                FileReady?.Invoke(p);
                        }
                        catch (OperationCanceledException) { }
                        catch { }
                        finally { _pending.TryRemove(p, out _); }
                    });
                }
                catch { _pending.TryRemove(p, out _); }
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose() { Stop(); _cts.Cancel(); _queue.Writer.TryComplete(); }
}

/// <summary>Clé USB de PS5 : dossier PS5\CREATE (Video Clips, Screenshots).</summary>
public static class Ps5Usb
{
    /// <summary>Racines « X:\PS5\CREATE » des clés USB branchées.</summary>
    public static List<string> FindCreateFolders()
    {
        var res = new List<string>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.DriveType is not (DriveType.Removable or DriveType.Fixed)) continue;
                if (d.DriveType == DriveType.Fixed && d.RootDirectory.FullName.StartsWith(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:", StringComparison.OrdinalIgnoreCase)) continue;
                var create = CreateFolderIn(d.RootDirectory.FullName);
                if (create != null) res.Add(create);
            }
            catch { }
        }
        return res;
    }

    /// <summary>Dossier PS5\CREATE sous cette racine (nom insensible à la casse), sinon null.</summary>
    public static string? CreateFolderIn(string root)
    {
        try
        {
            var ps5 = Directory.EnumerateDirectories(root).FirstOrDefault(x => Path.GetFileName(x).Equals("PS5", StringComparison.OrdinalIgnoreCase));
            if (ps5 == null) return Path.GetFileName(root.TrimEnd('\\', '/')).Equals("PS5", StringComparison.OrdinalIgnoreCase) ? CreateFolderIn(Path.GetDirectoryName(root.TrimEnd('\\', '/'))!) : null;
            return Directory.EnumerateDirectories(ps5).FirstOrDefault(x => Path.GetFileName(x).Equals("CREATE", StringComparison.OrdinalIgnoreCase));
        }
        catch { return null; }
    }

    /// <summary>Tous les clips et captures sous PS5\CREATE (Video Clips, Screenshots, sous-dossiers par jeu), récursivement.</summary>
    public static List<string> EnumerateMedia(string createFolder)
        => Directory.EnumerateFiles(createFolder, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .Where(MediaFiles.IsMedia).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Accepte une clé, le dossier PS5, ou le dossier CREATE et renvoie les médias.</summary>
    public static List<string> MediaFrom(string anyFolder)
    {
        var create = Path.GetFileName(anyFolder.TrimEnd('\\', '/')).Equals("CREATE", StringComparison.OrdinalIgnoreCase) ? anyFolder : CreateFolderIn(anyFolder);
        return EnumerateMedia(create ?? anyFolder);
    }
}

/// <summary>Mémoire des fichiers déjà importés depuis une clé PS5 (pour ne proposer que les nouveaux).</summary>
public sealed class ImportLog
{
    readonly string _file;
    readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    public ImportLog(string? file = null)
    {
        _file = file ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "ps5-imports.txt");
        try { if (File.Exists(_file)) foreach (var l in File.ReadAllLines(_file)) _seen.Add(l); } catch { }
    }

    /// <summary>Clé d'un fichier : nom + taille (la lettre du lecteur change d'une fois à l'autre).</summary>
    public static string KeyOf(string path)
    {
        long len = 0; try { len = new FileInfo(path).Length; } catch { }
        return Path.GetFileName(path) + "|" + len;
    }

    public List<string> NewOnly(IEnumerable<string> files) => files.Where(f => !_seen.Contains(KeyOf(f))).ToList();

    public void Mark(IEnumerable<string> files)
    {
        var keys = files.Select(KeyOf).Where(k => _seen.Add(k)).ToList();
        if (keys.Count == 0) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(_file)!); File.AppendAllLines(_file, keys); } catch { }
    }
}
