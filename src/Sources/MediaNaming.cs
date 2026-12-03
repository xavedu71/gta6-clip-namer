using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GtaClipNamer;

/// <summary>Horodatage des médias, que le fichier vienne d'une PS5 ou d'OBS Studio.</summary>
public static class MediaTime
{
    static readonly Regex Ps5Stamp = new(@"_(\d{14})(?!\d)", RegexOptions.Compiled);
    static readonly Regex AnyStamp = new(@"(?<!\d)(\d{14})(?!\d)", RegexOptions.Compiled);
    // OBS par défaut : « 2026-12-02 21-14-33.mp4 » (date de fin de fichier sinon)
    static readonly Regex ObsStamp = new(@"(\d{4})-(\d{2})-(\d{2})[ _](\d{2})-(\d{2})-(\d{2})", RegexOptions.Compiled);

    /// <summary>
    /// Instant de la prise, en UTC, dans cet ordre :
    /// 1) motif PS5 « _AAAAMMJJHHMMSS » dans le nom ; 2) EXIF DateTimeOriginal ; 3) date de dernière écriture (OBS).
    /// Les dates du nom et de l'EXIF sont en heure locale de la console / du PC.
    /// </summary>
    public static DateTime GetMediaTimestampUtc(string filePath, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        var name = Path.GetFileNameWithoutExtension(filePath);
        var m = Ps5Stamp.Match(name);
        if (!m.Success) m = AnyStamp.Match(name);
        if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return ToUtc(d, zone);
        if (MediaFiles.IsImage(filePath))
        {
            var exif = Exif.DateTimeOriginal(filePath);
            if (exif != null) return ToUtc(exif.Value, zone);
        }
        var o = ObsStamp.Match(name);
        if (o.Success && DateTime.TryParseExact(string.Join("", Enumerable.Range(1, 6).Select(i => o.Groups[i].Value)), "yyyyMMddHHmmss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var od))
            return ToUtc(od, zone);
        return File.GetLastWriteTimeUtc(filePath);
    }

    static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        try { return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone); }
        catch (ArgumentException) { return DateTime.SpecifyKind(local.AddHours(-zone.BaseUtcOffset.TotalHours), DateTimeKind.Utc); }   // heure inexistante (passage à l'heure d'été)
    }
}

/// <summary>Lecture minimale de l'EXIF (JPEG APP1, PNG eXIf, WebP EXIF) : DateTimeOriginal seulement, sans bibliothèque.</summary>
public static class Exif
{
    public static DateTime? DateTimeOriginal(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            var buf = new byte[Math.Min(fs.Length, 512 * 1024)];
            int n = fs.Read(buf, 0, buf.Length);
            return FromBytes(buf.AsSpan(0, n).ToArray());
        }
        catch { return null; }
    }

    public static DateTime? FromBytes(byte[] b)
    {
        int tiff = FindTiff(b);
        return tiff < 0 ? null : ReadTiff(b, tiff);
    }

    /// <summary>Position de l'en-tête TIFF (« II*\0 » ou « MM\0* ») du bloc EXIF.</summary>
    static int FindTiff(byte[] b)
    {
        // JPEG : FF E1 <len> "Exif\0\0" TIFF…
        if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8)
        {
            int i = 2;
            while (i + 4 < b.Length && b[i] == 0xFF)
            {
                int marker = b[i + 1], len = (b[i + 2] << 8) | b[i + 3];
                if (marker == 0xE1 && i + 10 < b.Length && Encoding.ASCII.GetString(b, i + 4, 4) == "Exif") return i + 10;
                if (marker == 0xDA) break;   // début de l'image : pas d'EXIF
                i += 2 + len;
            }
            return -1;
        }
        // PNG (chunk eXIf) ou WebP (chunk EXIF) : on cherche directement l'en-tête TIFF
        for (int i = 0; i + 8 < b.Length; i++)
        {
            bool ii = b[i] == 'I' && b[i + 1] == 'I' && b[i + 2] == 42 && b[i + 3] == 0;
            bool mm = b[i] == 'M' && b[i + 1] == 'M' && b[i + 2] == 0 && b[i + 3] == 42;
            if (!(ii || mm)) continue;
            bool chunk = i >= 4 && (Encoding.ASCII.GetString(b, i - 4, 4) is "eXIf" or "EXIF" or "Exif")
                      || i >= 8 && Encoding.ASCII.GetString(b, i - 8, 4) is "eXIf" or "EXIF"
                      || i >= 6 && Encoding.ASCII.GetString(b, i - 6, 4) == "Exif";
            if (chunk) return i;
        }
        return -1;
    }

    static DateTime? ReadTiff(byte[] b, int t)
    {
        bool le = b[t] == 'I';
        int U16(int o) => o + 1 < b.Length ? (le ? b[o] | (b[o + 1] << 8) : (b[o] << 8) | b[o + 1]) : 0;
        int U32(int o) => o + 3 < b.Length ? (le ? b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24) : (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]) : 0;
        DateTime? fallback = null;
        DateTime? Scan(int ifd, out int exifIfd)
        {
            exifIfd = -1;
            int at = t + ifd;
            if (at < 0 || at + 2 > b.Length) return null;
            int count = U16(at);
            for (int k = 0; k < count; k++)
            {
                int e = at + 2 + k * 12;
                if (e + 12 > b.Length) break;
                int tag = U16(e), type = U16(e + 2), cnt = U32(e + 4), val = U32(e + 8);
                if (tag == 0x8769) exifIfd = val;
                if ((tag == 0x9003 || tag == 0x0132) && type == 2 && cnt >= 19)
                {
                    int pos = t + val;
                    if (pos + 19 > b.Length) continue;
                    var s = Encoding.ASCII.GetString(b, pos, 19);
                    if (DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    {
                        if (tag == 0x9003) return d;
                        fallback ??= d;   // DateTime (0x0132) si pas de DateTimeOriginal
                    }
                }
            }
            return null;
        }
        var r = Scan(U32(t + 4), out int exif);
        if (r != null) return r;
        if (exif > 0) { r = Scan(exif, out _); if (r != null) return r; }
        return fallback;
    }
}

/// <summary>Nommage des captures d'écran « miniature » et association avec les clips proches dans le temps.</summary>
public static class ThumbnailNaming
{
    /// <summary>Écart maximum entre un clip et une capture pour leur donner le même véhicule.</summary>
    public static readonly TimeSpan PairWindow = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Nom d'une capture : même nomenclature que les vidéos + suffixe (« [MINIATURE] » ou « - Miniature »),
    /// et un index _01, _02… quand il y a plusieurs captures du même véhicule.
    /// </summary>
    public static string Name(string baseName, string suffix, int index, int countForVehicle, string ext)
    {
        suffix = (suffix ?? "").Trim();
        var name = baseName.Trim();
        if (suffix.Length > 0) name += " " + suffix;
        if (countForVehicle > 1 || index > 1) name += $"_{index:00}";
        foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '-');
        return Regex.Replace(name, @"\s+", " ").Trim() + ext.ToLowerInvariant();
    }

    /// <summary>
    /// Prochain index libre pour ce véhicule dans ce dossier (les captures déjà renommées comptent),
    /// pour ne jamais écraser une capture existante.
    /// </summary>
    public static int NextIndex(string folder, string baseName, string suffix, IEnumerable<string>? alsoTaken = null)
    {
        var stem = Name(baseName, suffix, 1, 1, "");
        var re = new Regex("^" + Regex.Escape(stem) + @"(?:_(\d{2,}))?$", RegexOptions.IgnoreCase);
        int max = 0;
        var names = new List<string>();
        try { if (Directory.Exists(folder)) names.AddRange(Directory.EnumerateFiles(folder).Select(f => Path.GetFileNameWithoutExtension(f))); } catch { }
        if (alsoTaken != null) names.AddRange(alsoTaken.Select(f => Path.GetFileNameWithoutExtension(f)));
        foreach (var n in names)
        {
            var m = re.Match(n ?? "");
            if (!m.Success) continue;
            max = Math.Max(max, m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 1);
        }
        return max + 1;
    }

    /// <summary>
    /// Pour une capture sans véhicule reconnu : le véhicule du clip le plus proche dans le temps (moins de 2 minutes d'écart).
    /// </summary>
    public static T? NearestClip<T>(DateTime shotUtc, IEnumerable<(T item, DateTime utc)> clips) where T : class
    {
        T? best = null; var gap = TimeSpan.MaxValue;
        foreach (var (item, utc) in clips)
        {
            var d = (utc - shotUtc).Duration();
            if (d <= PairWindow && d < gap) { gap = d; best = item; }
        }
        return best;
    }
}
