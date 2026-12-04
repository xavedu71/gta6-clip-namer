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
/// Détourage automatique hors ligne, exécuté sur le PC par ONNX Runtime (aucune image n'est envoyée sur Internet) :
/// modèle général ISNet (contours fins) fusionné avec U²-Net « personnes » (silhouette pleine, cheveux) quand un personnage
/// est vu, 2e passage zoomé si le sujet est petit, bords calés sur l'image par filtre guidé, couleurs de bord nettoyées.
/// </summary>
public sealed class BackgroundRemover : IDisposable
{
    const string Base = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/";
    /// <summary>Modèles : général (objets, véhicules, contours fins) + personnes (silhouette pleine, cheveux).</summary>
    public static readonly (string File, long MinBytes, long Size)[] Models =
    {
        ("isnet-general-use.onnx", 150_000_000, 178_648_008),
        ("u2net_human_seg.onnx", 150_000_000, 175_997_641),
    };
    const int Size = 1024, HSize = 320;

    public static string ModelDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GtaClipNamer", "models");
    static string PathOf(string file) => Path.Combine(ModelDir, file);
    static bool Has((string File, long MinBytes, long Size) m) => File.Exists(PathOf(m.File)) && new FileInfo(PathOf(m.File)).Length >= m.MinBytes;
    public static bool ModelInstalled => Models.All(Has);
    /// <summary>Taille restant à télécharger (Mo).</summary>
    public static int MissingMb => (int)(Models.Where(m => !Has(m)).Sum(m => m.Size) / 1_000_000);

    InferenceSession? _general, _human;
    readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Télécharge les modèles manquants (une seule fois).</summary>
    public static async Task DownloadModelAsync(IProgress<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ModelDir);
        var todo = Models.Where(m => !Has(m)).ToList();
        long total = Math.Max(1, todo.Sum(m => m.Size)), done = 0;
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("LeonidaStudio/" + Updater.CurrentText);
        foreach (var m in todo)
        {
            var tmp = PathOf(m.File) + ".part";
            using (var resp = await http.GetAsync(Base + m.File, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(tmp);
                var buf = new byte[1 << 16];
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    progress.Report(Math.Min(1, (double)done / total));
                }
            }
            if (new FileInfo(tmp).Length < m.MinBytes) { File.Delete(tmp); throw new InvalidOperationException("Téléchargement du modèle de détourage incomplet."); }
            File.Move(tmp, PathOf(m.File), overwrite: true);
        }
    }

    static InferenceSession Open(string file) => new(PathOf(file), new SessionOptions
    {
        GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
        IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount - 1),
    });

    /// <summary>Passe une image (BGRA) dans un modèle carré ; renvoie son masque 0..1 à la taille d'origine.</summary>
    static float[] Run(InferenceSession s, Bitmap img, int size, Func<byte[], int, float[]> input)
    {
        byte[] small;
        using (var s1 = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(s1))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, new Rectangle(0, 0, size, size));
            }
            small = ReadBgra(s1);
        }
        var t = new DenseTensor<float>(input(small, size), new[] { 1, 3, size, size });
        float[] m;
        using (var res = s.Run(new[] { NamedOnnxValue.CreateFromTensor(s.InputMetadata.Keys.First(), t) }))
            m = res.First().AsTensor<float>().ToArray();
        MaskOps.Normalize(m);
        return MaskOps.Resize(m, size, size, img.Width, img.Height);
    }

    /// <summary>Détoure une image ; le PNG est écrit dans <paramref name="outDir"/>. <paramref name="mode"/> : auto, person, object.</summary>
    public async Task<CutResult> CutAsync(string imagePath, string outDir, CancellationToken ct, string mode = "auto")
    {
        await _lock.WaitAsync(ct);
        try { return await Task.Run(() => Cut(imagePath, outDir, mode), ct); }
        finally { _lock.Release(); }
    }

    public bool LastWasPerson { get; private set; }

    CutResult Cut(string imagePath, string outDir, string mode)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using var src = LoadBitmap(imagePath);
        int W = src.Width, H = src.Height;
        _general ??= Open(Models[0].File);
        _human ??= Open(Models[1].File);
        // 1) les deux modèles regardent l'image entière
        var mi = Run(_general, src, Size, (b, s) => MaskOps.IsNetInput(b, s));
        var mh = mode == "object" ? null : Run(_human, src, HSize, (b, s) => MaskOps.U2NetInput(b, s));
        var core = MaskOps.Solidify(mi, mh, W, H, mode, out bool person);
        // 2) sujet petit dans l'image : 2e passage zoomé sur lui pour un contour bien plus précis
        var box = BoundsOf(core, W, H);
        if (box is { } bb && (double)bb.w * bb.h < 0.35 * W * H)
        {
            int mx = bb.w * 12 / 100 + 16, my = bb.h * 12 / 100 + 16;
            var r = Rectangle.FromLTRB(Math.Max(0, bb.x - mx), Math.Max(0, bb.y - my), Math.Min(W, bb.x + bb.w + mx), Math.Min(H, bb.y + bb.h + my));
            using var crop = src.Clone(r, PixelFormat.Format32bppArgb);
            var mc = Run(_general, crop, Size, (b, s) => MaskOps.IsNetInput(b, s));
            var mi2 = new float[W * H];
            for (int y = 0; y < r.Height; y++) Array.Copy(mc, y * r.Width, mi2, (y + r.Y) * W + r.X, r.Width);
            float[]? mh2 = null;
            if (person && mh != null) { mh2 = new float[W * H]; for (int y = 0; y < r.Height; y++) Array.Copy(mh, (y + r.Y) * W + r.X, mh2, (y + r.Y) * W + r.X, r.Width); }
            core = MaskOps.Solidify(mi2, mh2, W, H, person ? "person" : "object", out _);
        }
        LastWasPerson = person;
        // 3) bord calé sur les contours réels de l'image (filtre guidé), puis opacité nette
        var px = ReadBgra(src);
        var q = MaskOps.GuidedFilter(MaskOps.Gray(px), core, W, H, Math.Max(2, Math.Min(W, H) / 300), 2e-3f);
        var alpha = MaskOps.ToAlpha(q, 0.25f, 0.75f);
        MaskOps.RemoveIslands(alpha, W, H);
        MaskOps.RefineEdges(alpha);
        // 4) couleurs de bord nettoyées, puis recadrage sur le sujet
        MaskOps.Decontaminate(px, alpha, W, H, Math.Clamp(Math.Max(W, H) / 400, 2, 8));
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
        var file = Path.Combine(outDir, $"{Path.GetFileNameWithoutExtension(imagePath)}-detoure-{DateTime.Now:HHmmssfff}.png");
        using (var bmp = new Bitmap(cw, ch, PixelFormat.Format32bppArgb))
        {
            WriteBgra(bmp, outPx);
            bmp.Save(file, ImageFormat.Png);
        }
        return new CutResult(file, x0, y0, cw, ch, W, H, sw.Elapsed.TotalSeconds);
    }

    static (int x, int y, int w, int h)? BoundsOf(float[] core, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (core[y * w + x] > 0.5f) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        return x1 < 0 ? null : (x0, y0, x1 - x0 + 1, y1 - y0 + 1);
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

    public void Dispose() { _general?.Dispose(); _human?.Dispose(); _lock.Dispose(); }
}
