using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace GtaClipNamer;

public sealed class AnalysisResult
{
    public Vehicle? Vehicle;
    public bool Sure;
    public string Detail = "";
    public List<Vehicle> Suggestions = new();
    public string OcrText = "";
    public System.Drawing.Bitmap? Preview;
}

/// <summary>Zone de l'image à lire, en fractions de l'image (0..1), avec un zoom pour les petits textes.</summary>
public readonly record struct Region(double X, double Y, double W, double H, double Zoom, string Label);

/// <summary>Extrait des images (moteur vidéo de Windows) et lit le texte (OCR de Windows, toutes langues latines).</summary>
public sealed class ClipAnalyzer
{
    private readonly Matcher _matcher;
    private readonly OcrEngine _ocr;
    public string OcrLanguage => _ocr.RecognizerLanguage.DisplayName;

    // Clips : image entière + coin bas-droite agrandi (nom du véhicule quand on monte dedans).
    static readonly Region[] VideoRegions =
    {
        new(0, 0, 1, 1, 1.0, "image"),
        new(0.50, 0.55, 0.50, 0.45, 2.0, "bas droite"),
    };
    // Captures : on a le temps de tout lire en détail.
    static readonly Region[] ImageRegions =
    {
        new(0, 0, 1, 1, 1.0, "image entière"),
        new(0, 0, 0.55, 0.55, 2.0, "haut gauche"),
        new(0.45, 0, 0.55, 0.55, 2.0, "haut droite"),
        new(0, 0.45, 0.55, 0.55, 2.0, "bas gauche"),
        new(0.45, 0.45, 0.55, 0.55, 2.0, "bas droite"),
    };

    public ClipAnalyzer(Matcher matcher)
    {
        _matcher = matcher;
        _ocr = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"))
               ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("fr-FR"))
               ?? OcrEngine.TryCreateFromUserProfileLanguages()
               ?? throw new InvalidOperationException("Aucune langue de reconnaissance de texte (OCR) n'est installée dans Windows.");
    }

    public static bool IsImage(string path)
    {
        var e = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return e == ".jpg" || e == ".jpeg" || e == ".png" || e == ".webp";
    }

    public static bool IsVideo(string path)
    {
        var e = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return e == ".mp4" || e == ".webm" || e == ".mov" || e == ".mkv";
    }

    /// <summary>Un instant par seconde (le nom s'affiche quelques secondes en montant dans le véhicule).</summary>
    public static List<TimeSpan> SampleTimes(TimeSpan duration)
    {
        const int Max = 240;
        var list = new List<TimeSpan>();
        double d = Math.Max(0.5, duration.TotalSeconds - 0.2);
        for (double t = 0.3; t < d; t += 1.0) list.Add(TimeSpan.FromSeconds(t));
        if (list.Count > Max)
        {
            list.Clear();
            for (int i = 0; i < Max; i++) list.Add(TimeSpan.FromSeconds(d * i / Max));
        }
        if (list.Count == 0) list.Add(TimeSpan.Zero);
        return list;
    }

    public Task<AnalysisResult> AnalyzeAsync(string path, IProgress<double>? progress, CancellationToken ct)
        => IsImage(path) ? AnalyzeImageAsync(path, progress, ct) : AnalyzeVideoAsync(path, progress, ct);

    // ---------------------------------------------------------------- captures
    private async Task<AnalysisResult> AnalyzeImageAsync(string path, IProgress<double>? progress, CancellationToken ct)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var stream = await file.OpenReadAsync();
        var dec = await BitmapDecoder.CreateAsync(stream);
        var vote = new ClipVote();
        var allText = new List<string>();
        for (int i = 0; i < ImageRegions.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report((double)i / ImageRegions.Length);
            var lines = await OcrRegionAsync(dec, ImageRegions[i]);
            vote.Add(_matcher.MatchFrame(lines), _matcher.WordScores(lines));
            if (lines.Count > 0) allText.Add($"[{ImageRegions[i].Label}] " + string.Join("  |  ", lines));
        }
        progress?.Report(1);
        using var prev = await ScaledAsync(dec, 640);
        return await BuildResultAsync(vote, allText, prev);
    }

    // ---------------------------------------------------------------- clips
    private async Task<AnalysisResult> AnalyzeVideoAsync(string path, IProgress<double>? progress, CancellationToken ct)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        var clip = await MediaClip.CreateFromFileAsync(file);
        var comp = new MediaComposition();
        comp.Clips.Add(clip);

        var props = clip.GetVideoEncodingProperties();
        int w = (int)props.Width, h = (int)props.Height;
        if (w <= 0 || h <= 0) { w = 1920; h = 1080; }
        if (w > 3840) { h = (int)(h * 3840.0 / w); w = 3840; }

        var times = SampleTimes(clip.OriginalDuration);
        var vote = new ClipVote();
        var allText = new List<string>();
        SoftwareBitmap? preview = null;
        double previewScore = -1;

        for (int i = 0; i < times.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report((double)i / times.Count);
            BitmapDecoder dec;
            ImageStream? stream = null;
            try
            {
                stream = await comp.GetThumbnailAsync(times[i], w, h, VideoFramePrecision.NearestFrame);
                dec = await BitmapDecoder.CreateAsync(stream);
            }
            catch { stream?.Dispose(); continue; }

            using (stream)
            {
                double frameScore = 0;
                var frameText = new List<string>();
                foreach (var r in VideoRegions)
                {
                    var lines = await OcrRegionAsync(dec, r);
                    var hits = _matcher.MatchFrame(lines);
                    var words = _matcher.WordScores(lines);
                    vote.Add(hits, words);
                    frameText.AddRange(lines);
                    if (hits.Count == 1) frameScore = Math.Max(frameScore, 1 + hits[0].Similarity);
                    if (words.Count > 0) frameScore = Math.Max(frameScore, words.Values.Max());
                }
                if (frameText.Count > 0) allText.Add($"[{times[i]:mm\\:ss}] " + string.Join("  |  ", frameText));
                if (frameScore > previewScore || (preview == null) || (previewScore <= 0 && i == times.Count / 3))
                {
                    var p = await ScaledAsync(dec, 640);
                    preview?.Dispose();
                    preview = p;
                    previewScore = Math.Max(previewScore, frameScore);
                }
            }
            if (vote.Decisive) break;
        }
        progress?.Report(1);
        var res = await BuildResultAsync(vote, allText, preview);
        preview?.Dispose();
        return res;
    }

    // ---------------------------------------------------------------- montage
    /// <summary>
    /// Lit le texte de tout le clip, une image par seconde (pour repérer la carte et la région).
    /// Si <paramref name="withVehicle"/>, cherche aussi le nom du véhicule (coin bas-droite agrandi en plus).
    /// </summary>
    public async Task<(List<OcrFrame> frames, AnalysisResult? vehicle)> ReadTimelineAsync(string path, bool withVehicle,
        IProgress<double>? progress, CancellationToken ct, double step = 1.0)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        var clip = await MediaClip.CreateFromFileAsync(file);
        var comp = new MediaComposition();
        comp.Clips.Add(clip);
        var props = clip.GetVideoEncodingProperties();
        int w = (int)props.Width, h = (int)props.Height;
        if (w <= 0 || h <= 0) { w = 1920; h = 1080; }
        if (w > 3840) { h = (int)(h * 3840.0 / w); w = 3840; }

        double d = clip.OriginalDuration.TotalSeconds;
        var frames = new List<OcrFrame>();
        var vote = new ClipVote();
        var allText = new List<string>();
        int n = Math.Max(1, (int)Math.Floor(d / step));
        for (int i = 0; i < n; i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report((double)i / n);
            double t = Math.Min(d - 0.1, i * step + step / 2);
            ImageStream? stream = null;
            BitmapDecoder dec;
            try
            {
                stream = await comp.GetThumbnailAsync(TimeSpan.FromSeconds(t), w, h, VideoFramePrecision.NearestFrame);
                dec = await BitmapDecoder.CreateAsync(stream);
            }
            catch { stream?.Dispose(); continue; }
            using (stream)
            {
                var lines = new List<string>(await OcrRegionAsync(dec, VideoRegions[0]));
                if (withVehicle) lines.AddRange(await OcrRegionAsync(dec, VideoRegions[1]));
                if (withVehicle) vote.Add(_matcher.MatchFrame(lines), _matcher.WordScores(lines));
                frames.Add(new OcrFrame(t, lines));
                if (lines.Count > 0) allText.Add($"[{TimeSpan.FromSeconds(t):mm\\:ss}] " + string.Join("  |  ", lines));
            }
        }
        progress?.Report(1);
        AnalysisResult? res = null;
        if (withVehicle)
        {
            var r = vote.Result();
            res = new AnalysisResult { Vehicle = r.Vehicle, Sure = r.Sure, Detail = r.Detail, Suggestions = r.Suggestions,
                OcrText = string.Join(Environment.NewLine, allText) };
        }
        return (frames, res);
    }

    // ---------------------------------------------------------------- outils
    private async Task<AnalysisResult> BuildResultAsync(ClipVote vote, List<string> allText, SoftwareBitmap? preview)
    {
        var r = vote.Result();
        var res = new AnalysisResult
        {
            Vehicle = r.Vehicle, Sure = r.Sure, Detail = r.Detail, Suggestions = r.Suggestions,
            OcrText = allText.Count == 0 ? "(aucun texte lu)" : string.Join(Environment.NewLine, allText)
        };
        if (preview != null) res.Preview = await ToBitmapAsync(preview);
        return res;
    }

    private async Task<List<string>> OcrRegionAsync(BitmapDecoder dec, Region r)
    {
        double W = dec.OrientedPixelWidth, H = dec.OrientedPixelHeight;
        double rx = W * r.X, ry = H * r.Y, rw = W * r.W, rh = H * r.H;
        double s = Math.Min(r.Zoom, OcrEngine.MaxImageDimension / Math.Max(rw, rh));
        uint sw = (uint)Math.Round(W * s), sh = (uint)Math.Round(H * s);
        uint bx = Math.Min((uint)Math.Round(rx * s), sw - 1), by = Math.Min((uint)Math.Round(ry * s), sh - 1);
        uint bw = Math.Min((uint)Math.Round(rw * s), sw - bx), bh = Math.Min((uint)Math.Round(rh * s), sh - by);
        var tr = new BitmapTransform
        {
            ScaledWidth = sw, ScaledHeight = sh, InterpolationMode = BitmapInterpolationMode.Fant,
            Bounds = new BitmapBounds { X = bx, Y = by, Width = bw, Height = bh }
        };
        using var bmp = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, tr,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        var ocr = await _ocr.RecognizeAsync(bmp);
        return ocr.Lines.Select(l => l.Text).ToList();
    }

    private static async Task<SoftwareBitmap> ScaledAsync(BitmapDecoder dec, int maxWidth)
    {
        double W = dec.OrientedPixelWidth, H = dec.OrientedPixelHeight;
        double s = Math.Min(1.0, maxWidth / W);
        var tr = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(W * s)), ScaledHeight = (uint)Math.Max(1, Math.Round(H * s)),
            InterpolationMode = BitmapInterpolationMode.Fant
        };
        return await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, tr,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
    }

    private static async Task<System.Drawing.Bitmap> ToBitmapAsync(SoftwareBitmap sb)
    {
        using var mem = new InMemoryRandomAccessStream();
        var enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, mem);
        enc.SetSoftwareBitmap(sb);
        await enc.FlushAsync();
        mem.Seek(0);
        var ms = new MemoryStream();
        await mem.AsStreamForRead().CopyToAsync(ms);
        ms.Position = 0;
        return new System.Drawing.Bitmap(ms);
    }
}
