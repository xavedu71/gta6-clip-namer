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
    public string OcrText = "";
    public System.Drawing.Bitmap? Preview;
}

/// <summary>Extrait des images du clip (moteur vidéo de Windows) et lit le texte (OCR de Windows).</summary>
public sealed class ClipAnalyzer
{
    private readonly Matcher _matcher;
    private readonly OcrEngine _ocr;
    public string OcrLanguage => _ocr.RecognizerLanguage.DisplayName;

    public ClipAnalyzer(Matcher matcher)
    {
        _matcher = matcher;
        _ocr = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"))
               ?? OcrEngine.TryCreateFromUserProfileLanguages()
               ?? throw new InvalidOperationException("Aucune langue OCR n'est installée dans Windows.");
    }

    /// <summary>Instants à lire : dense au début (entrée dans le véhicule), puis plus espacé.</summary>
    public static List<TimeSpan> SampleTimes(TimeSpan duration)
    {
        var list = new List<TimeSpan>();
        double d = Math.Max(0.5, duration.TotalSeconds - 0.2);
        for (double t = 0.3; t < d && t <= 30; t += 1.0) list.Add(TimeSpan.FromSeconds(t));
        for (double t = 31; t < d; t += 2.0) list.Add(TimeSpan.FromSeconds(t));
        if (list.Count > 150)   // très long clip : on répartit 150 images
        {
            list.Clear();
            for (int i = 0; i < 150; i++) list.Add(TimeSpan.FromSeconds(d * i / 150.0));
        }
        if (list.Count == 0) list.Add(TimeSpan.Zero);
        return list;
    }

    public static bool IsImage(string path)
    {
        var e = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return e == ".jpg" || e == ".jpeg" || e == ".png";
    }

    public static bool IsVideo(string path)
    {
        var e = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return e == ".mp4" || e == ".webm";
    }

    public Task<AnalysisResult> AnalyzeAsync(string path, IProgress<double>? progress, CancellationToken ct)
        => IsImage(path) ? AnalyzeImageAsync(path, progress, ct) : AnalyzeVideoAsync(path, progress, ct);

    /// <summary>Capture d'écran : image entière + 4 zones agrandies (petits textes du HUD).</summary>
    private async Task<AnalysisResult> AnalyzeImageAsync(string path, IProgress<double>? progress, CancellationToken ct)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var stream = await file.OpenReadAsync();
        var dec = await BitmapDecoder.CreateAsync(stream);
        uint W = dec.OrientedPixelWidth, H = dec.OrientedPixelHeight;
        double maxDim = OcrEngine.MaxImageDimension;

        // (x, y, largeur, hauteur, zoom max)
        var regions = new List<(double x, double y, double w, double h, double zoom, string label)>
        {
            (0, 0, W, H, 1.0, "image entière")
        };
        double tw = W * 0.55, th = H * 0.55;            // 4 zones qui se chevauchent
        foreach (var (x, y, lbl) in new[] { (0.0, 0.0, "haut gauche"), (W - tw, 0.0, "haut droite"),
                                            (0.0, H - th, "bas gauche"), (W - tw, H - th, "bas droite") })
            regions.Add((x, y, tw, th, 2.0, lbl));

        var vote = new ClipVote();
        var allText = new List<string>();
        for (int i = 0; i < regions.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report((double)i / regions.Count);
            var r = regions[i];
            double s = Math.Min(r.zoom, maxDim / Math.Max(r.w, r.h));
            var tr = new BitmapTransform
            {
                ScaledWidth = (uint)Math.Round(W * s),
                ScaledHeight = (uint)Math.Round(H * s),
                InterpolationMode = BitmapInterpolationMode.Fant,
                Bounds = new BitmapBounds
                {
                    X = (uint)Math.Round(r.x * s), Y = (uint)Math.Round(r.y * s),
                    Width = (uint)Math.Min(Math.Round(r.w * s), Math.Round(W * s) - Math.Round(r.x * s)),
                    Height = (uint)Math.Min(Math.Round(r.h * s), Math.Round(H * s) - Math.Round(r.y * s))
                }
            };
            using var bmp = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                tr, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
            var ocr = await _ocr.RecognizeAsync(bmp);
            var lines = ocr.Lines.Select(l => l.Text).ToList();
            vote.Add(_matcher.MatchFrame(lines));
            if (lines.Count > 0) allText.Add($"[{r.label}] " + string.Join("  |  ", lines));
        }
        progress?.Report(1);

        var (vehicle, sure, detail) = vote.Result();
        var res = new AnalysisResult
        {
            Vehicle = vehicle, Sure = sure, Detail = detail.Replace("image(s)", "zone(s)"),
            OcrText = allText.Count == 0 ? "(aucun texte lu)" : string.Join(Environment.NewLine, allText)
        };
        double ps = Math.Min(1.0, 640.0 / W);
        using var prev = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            new BitmapTransform { ScaledWidth = (uint)Math.Round(W * ps), ScaledHeight = (uint)Math.Round(H * ps), InterpolationMode = BitmapInterpolationMode.Fant },
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        res.Preview = await ToBitmapAsync(prev, 640);
        return res;
    }

    private async Task<AnalysisResult> AnalyzeVideoAsync(string path, IProgress<double>? progress, CancellationToken ct)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        var clip = await MediaClip.CreateFromFileAsync(file);
        var comp = new MediaComposition();
        comp.Clips.Add(clip);

        var props = clip.GetVideoEncodingProperties();
        int w = (int)props.Width, h = (int)props.Height;
        if (w <= 0 || h <= 0) { w = 1920; h = 1080; }
        if (w > 1920) { h = (int)(h * 1920.0 / w); w = 1920; }   // 4K -> 1080p suffit pour lire le texte

        var times = SampleTimes(clip.OriginalDuration);
        var vote = new ClipVote();
        var allText = new List<string>();
        SoftwareBitmap? previewFrame = null, firstFrame = null;
        double previewScore = -1;

        for (int i = 0; i < times.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report((double)i / times.Count);
            SoftwareBitmap bmp;
            try
            {
                using var stream = await comp.GetThumbnailAsync(times[i], w, h, VideoFramePrecision.NearestFrame);
                var dec = await BitmapDecoder.CreateAsync(stream);
                bmp = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            }
            catch { continue; }

            var ocr = await _ocr.RecognizeAsync(bmp);
            var lines = ocr.Lines.Select(l => l.Text).ToList();
            var hits = _matcher.MatchFrame(lines);
            vote.Add(hits);

            if (lines.Count > 0)
                allText.Add($"[{times[i]:mm\\:ss}] " + string.Join("  |  ", lines));

            double s = hits.Count == 1 ? hits[0].Similarity : 0;
            if (s > previewScore) { previewFrame?.Dispose(); previewFrame = bmp; previewScore = s; }
            else if (firstFrame == null && i >= times.Count / 3) firstFrame = bmp;
            else bmp.Dispose();

            if (vote.Decisive) break;
        }
        progress?.Report(1);

        var (vehicle, sure, detail) = vote.Result();
        var res = new AnalysisResult
        {
            Vehicle = vehicle, Sure = sure, Detail = detail,
            OcrText = allText.Count == 0 ? "(aucun texte lu)" : string.Join(Environment.NewLine, allText)
        };
        var frame = previewScore > 0 ? previewFrame : (firstFrame ?? previewFrame);
        if (frame != null) res.Preview = await ToBitmapAsync(frame, 640);
        previewFrame?.Dispose();
        if (!ReferenceEquals(firstFrame, previewFrame)) firstFrame?.Dispose();
        return res;
    }

    private static async Task<System.Drawing.Bitmap> ToBitmapAsync(SoftwareBitmap sb, int maxWidth)
    {
        using var mem = new InMemoryRandomAccessStream();
        var enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, mem);
        enc.SetSoftwareBitmap(sb);
        if (sb.PixelWidth > maxWidth)
        {
            enc.BitmapTransform.ScaledWidth = (uint)maxWidth;
            enc.BitmapTransform.ScaledHeight = (uint)(sb.PixelHeight * (double)maxWidth / sb.PixelWidth);
            enc.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Fant;
        }
        await enc.FlushAsync();
        mem.Seek(0);
        var ms = new MemoryStream();
        await mem.AsStreamForRead().CopyToAsync(ms);
        ms.Position = 0;
        return new System.Drawing.Bitmap(ms);
    }
}
