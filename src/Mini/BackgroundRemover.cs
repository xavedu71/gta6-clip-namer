using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace GtaClipNamer;

/// <summary>Résultat d'un détourage : PNG transparent recadré sur le sujet, et sa position dans l'image d'origine.</summary>
public sealed record CutResult(string CutPath, int X, int Y, int Width, int Height, int SourceWidth, int SourceHeight, double Seconds);

/// <summary>
/// Détourage automatique hors ligne avec le modèle ISNet (IS-Net « general use », réseau de segmentation d'objets),
/// exécuté sur le PC par ONNX Runtime : aucune image n'est envoyée sur Internet. Le modèle (≈ 170 Mo) est téléchargé
/// une seule fois. Le masque est ensuite affiné (bords, morceaux isolés, couleurs de bord).
/// </summary>
public sealed class BackgroundRemover : IDisposable
{
    public const string ModelUrl = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx";
    public const long ModelMinBytes = 150_000_000;
    const int Size = 1024;

    public static string ModelDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "models");
    public static string ModelPath => Path.Combine(ModelDir, "isnet-general-use.onnx");
    public static bool ModelInstalled => File.Exists(ModelPath) && new FileInfo(ModelPath).Length >= ModelMinBytes;

    InferenceSession? _session;
    readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Télécharge le modèle (une seule fois).</summary>
    public static async Task DownloadModelAsync(IProgress<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ModelDir);
        var tmp = ModelPath + ".part";
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) })
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LeonidaStudio/" + Updater.CurrentText);
            using var resp = await http.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? 178_648_008, done = 0;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using (var dst = File.Create(tmp))
            {
                var buf = new byte[1 << 16];
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    progress.Report(Math.Min(1, (double)done / total));
                }
            }
        }
        if (new FileInfo(tmp).Length < ModelMinBytes) { File.Delete(tmp); throw new InvalidOperationException("Téléchargement du modèle de détourage incomplet."); }
        File.Move(tmp, ModelPath, overwrite: true);
    }

    InferenceSession Session()
    {
        if (_session != null) return _session;
        var o = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount - 1),
        };
        return _session = new InferenceSession(ModelPath, o);
    }

    /// <summary>Détoure une image ; le PNG est écrit dans <paramref name="outDir"/>.</summary>
    public async Task<CutResult> CutAsync(string imagePath, string outDir, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try { return await Task.Run(() => Cut(imagePath, outDir), ct); }
        finally { _lock.Release(); }
    }

    CutResult Cut(string imagePath, string outDir)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using var src = LoadBitmap(imagePath);
        int W = src.Width, H = src.Height;
        // 1) entrée du modèle : 1024×1024
        byte[] small;
        using (var s1 = new Bitmap(Size, Size, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(s1))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, Size, Size));
            }
            small = ReadBgra(s1);
        }
        var input = new DenseTensor<float>(MaskOps.IsNetInput(small, Size), new[] { 1, 3, Size, Size });
        var session = Session();
        var name = session.InputMetadata.Keys.First();
        float[] mask;
        using (var results = session.Run(new[] { NamedOnnxValue.CreateFromTensor(name, input) }))
            mask = results.First().AsTensor<float>().ToArray();
        // 2) masque à la taille de l'image, bords affûtés, morceaux isolés supprimés
        MaskOps.Normalize(mask);
        var full = MaskOps.Resize(mask, Size, Size, W, H);
        var alpha = MaskOps.ToAlpha(full);
        MaskOps.RemoveIslands(alpha, W, H);
        // 3) couleurs de bord nettoyées, puis recadrage sur le sujet
        var px = ReadBgra(src);
        MaskOps.Decontaminate(px, alpha, W, H, Math.Clamp(Math.Max(W, H) / 300, 3, 12));
        var b = MaskOps.Bounds(alpha, W, H) ?? (0, 0, W, H);
        int m = 2;
        int x0 = Math.Max(0, b.x - m), y0 = Math.Max(0, b.y - m), x1 = Math.Min(W, b.x + b.w + m), y1 = Math.Min(H, b.y + b.h + m);
        int cw = x1 - x0, ch = y1 - y0;
        var outPx = new byte[cw * ch * 4];
        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                int si = (y + y0) * W + (x + x0), di = y * cw + x;
                outPx[di * 4] = px[si * 4]; outPx[di * 4 + 1] = px[si * 4 + 1]; outPx[di * 4 + 2] = px[si * 4 + 2];
                outPx[di * 4 + 3] = alpha[si];
            }
        Directory.CreateDirectory(outDir);
        var file = Path.Combine(outDir, $"{Path.GetFileNameWithoutExtension(imagePath)}-detoure-{DateTime.Now:HHmmss}.png");
        using (var bmp = new Bitmap(cw, ch, PixelFormat.Format32bppArgb))
        {
            WriteBgra(bmp, outPx);
            bmp.Save(file, ImageFormat.Png);
        }
        return new CutResult(file, x0, y0, cw, ch, W, H, sw.Elapsed.TotalSeconds);
    }

    /// <summary>Charge une image (JPG, PNG, BMP, WebP via WIC si pris en charge par Windows) sans garder le fichier ouvert.</summary>
    static Bitmap LoadBitmap(string path)
    {
        using var fs = File.OpenRead(path);
        using var img = Image.FromStream(fs);
        var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
        return bmp;
    }

    static byte[] ReadBgra(Bitmap b)
    {
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var res = new byte[b.Width * b.Height * 4];
            for (int y = 0; y < b.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, res, y * b.Width * 4, b.Width * 4);
            return res;
        }
        finally { b.UnlockBits(data); }
    }

    static void WriteBgra(Bitmap b, byte[] px)
    {
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < b.Height; y++) Marshal.Copy(px, y * b.Width * 4, data.Scan0 + y * data.Stride, b.Width * 4); }
        finally { b.UnlockBits(data); }
    }

    public void Dispose() { _session?.Dispose(); _lock.Dispose(); }
}
