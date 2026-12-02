using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace GtaClipNamer;

/// <summary>
/// Dessine les textes et repères incrustés dans les vidéos (PNG transparents), au style Leonida :
/// Bebas Neue, jaune des véhicules remarquables, rose néon, bande coucher de soleil. Textes en anglais.
/// </summary>
public static class OverlayRenderer
{
    // ------------------------------------------------------------------ outils de dessin
    static Bitmap Canvas(int w, int h, out Graphics g)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
        return bmp;
    }

    static string Save(Bitmap bmp, Graphics g, string path)
    {
        g.Dispose();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bmp.Save(path, ImageFormat.Png);
        bmp.Dispose();
        return path;
    }

    /// <summary>
    /// Texte dans une boîte : taille réduite automatiquement pour tenir (retour à la ligne permis),
    /// avec contour sombre et halo optionnel. Renvoie la hauteur réellement utilisée.
    /// </summary>
    static float Text(Graphics g, string text, FontFamily fam, float size, RectangleF box, Color fill,
        StringAlignment align = StringAlignment.Center, Color? glow = null, float outline = 6, float minSize = 20, bool wrap = true)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var fmt = new StringFormat { Alignment = align, LineAlignment = StringAlignment.Near };
        if (!wrap) fmt.FormatFlags |= StringFormatFlags.NoWrap;
        GraphicsPath? path = null;
        RectangleF bounds = default;
        for (float s = size; s >= minSize; s -= 2)
        {
            path?.Dispose();
            path = new GraphicsPath();
            path.AddString(text, fam, (int)FontStyle.Regular, s, box, fmt);
            bounds = path.GetBounds();
            if (bounds.Width <= box.Width + 1 && bounds.Height <= box.Height + 1) break;
        }
        if (path == null) return 0;
        if (glow is Color gc)
            for (int i = 5; i >= 1; i--)
            {
                using var pen = new Pen(Color.FromArgb(28, gc), i * 7f) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
        if (outline > 0)
        {
            using var pen = new Pen(Color.FromArgb(200, 10, 6, 22), outline) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, path);
        }
        using (var br = new SolidBrush(fill)) g.FillPath(br, path);
        float used = bounds.Bottom - box.Top;
        path.Dispose();
        return used;
    }

    static void SunsetBar(Graphics g, RectangleF r)
    {
        using var br = new LinearGradientBrush(r, Theme.Cobalt, Theme.Orange, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = new[] { Theme.Cobalt, Theme.Magenta, Theme.Pink, Theme.Orange },
                Positions = new[] { 0f, 0.4f, 0.6f, 1f }
            }
        };
        g.FillRectangle(br, r);
    }

    static void Shade(Graphics g, RectangleF r, bool fromTop, int alpha = 215)
    {
        using var br = new LinearGradientBrush(r,
            fromTop ? Color.FromArgb(alpha, Theme.Bg) : Color.FromArgb(0, Theme.Bg),
            fromTop ? Color.FromArgb(0, Theme.Bg) : Color.FromArgb(alpha, Theme.Bg), LinearGradientMode.Vertical);
        g.FillRectangle(br, r);
    }

    static void Pill(Graphics g, string text, FontFamily fam, float size, PointF center, Color back, Color fore)
    {
        using var f = new Font(fam, size, FontStyle.Regular, GraphicsUnit.Pixel);
        var sz = g.MeasureString(text, f);
        var r = new RectangleF(center.X - sz.Width / 2 - 22, center.Y - sz.Height / 2 - 6, sz.Width + 44, sz.Height + 12);
        using (var path = Theme.Rounded(r, r.Height / 2))
        using (var br = new SolidBrush(back)) g.FillPath(br, path);
        using var fb = new SolidBrush(fore);
        g.DrawString(text, f, fb, r.X + 22, r.Y + 6);
    }

    static void Panel(Graphics g, RectangleF r, int alpha = 200)
    {
        using var path = Theme.Rounded(r, 22);
        using (var br = new SolidBrush(Color.FromArgb(alpha, Theme.Bg))) g.FillPath(br, path);
        using var pen = new Pen(Color.FromArgb(200, Theme.Pink), 3);
        g.DrawPath(pen, path);
    }

    static string Up(string s) => (s ?? "").ToUpperInvariant();

    // ------------------------------------------------------------------ SHORT (1080 x 1920)
    /// <summary>Accroche des 3 premières secondes : WHERE TO FIND + nom du véhicule + set.</summary>
    public static string ShortHook(Vehicle v, string region, string path)
    {
        var bmp = Canvas(1080, 1920, out var g);
        Shade(g, new RectangleF(0, 0, 1080, 760), fromTop: true, alpha: 235);
        SunsetBar(g, new RectangleF(0, 0, 1080, 12));
        float y = 90;
        y += Text(g, "WHERE TO FIND THE", Theme.DisplayFamily, 84, new RectangleF(50, y, 980, 100), Theme.Ink, outline: 5) + 14;
        y += Text(g, Up(v.Display), Theme.DisplayFamily, 150, new RectangleF(40, y, 1000, 330), Theme.Gold, glow: Theme.Orange, outline: 8, minSize: 70) + 34;
        Pill(g, "SET: " + Up(v.Set), Theme.LabelFamily, 44, new PointF(540, y + 30), Theme.Pink, Theme.OnAccent);
        if (!string.IsNullOrWhiteSpace(region))
            Text(g, "IN " + Up(region), Theme.LabelFamily, 46, new RectangleF(50, y + 80, 980, 70), Theme.Ink, outline: 4);
        return Save(bmp, g, path);
    }

    /// <summary>Pendant la carte : où on est (région) + consigne.</summary>
    public static string ShortMap(string region, bool replay, string path)
    {
        var bmp = Canvas(1080, 1920, out var g);
        Text(g, replay ? "ONE MORE LOOK AT THE MAP" : "LOCATION ON THE MAP", Theme.DisplayFamily, 78, new RectangleF(40, 150, 1000, 110), Theme.Ink, glow: Theme.Pink, outline: 5);
        if (!string.IsNullOrWhiteSpace(region))
            Text(g, Up(region), Theme.DisplayFamily, 110, new RectangleF(40, 255, 1000, 140), Theme.Gold, glow: Theme.Orange, outline: 6);
        SunsetBar(g, new RectangleF(0, 1508, 1080, 8));
        Text(g, "Follow the marker on the map", Theme.StrongFamily, 46, new RectangleF(60, 1560, 960, 80), Theme.Ink, outline: 4);
        return Save(bmp, g, path);
    }

    /// <summary>Arrivée sur le véhicule : HERE IT IS + indice.</summary>
    public static string ShortReveal(string hint, bool replay, string path)
    {
        var bmp = Canvas(1080, 1920, out var g);
        Shade(g, new RectangleF(0, 0, 1080, 420), fromTop: true, alpha: 170);
        Text(g, replay ? "ONE MORE TIME" : "HERE IT IS!", Theme.DisplayFamily, 150, new RectangleF(40, 110, 1000, 190), Theme.Pink, glow: Theme.Pink, outline: 8);
        DrawHintPanel(g, hint, new RectangleF(60, 1500, 960, 300), 52);
        return Save(bmp, g, path);
    }

    /// <summary>Cadre de l'indice, ajusté à la hauteur réelle du texte (en bas de la zone).</summary>
    static void DrawHintPanel(Graphics g, string hint, RectangleF area, float size)
    {
        if (string.IsNullOrWhiteSpace(hint)) return;
        const float padX = 34, padY = 24;
        float textW = area.Width - 2 * padX;
        float s = size;
        SizeF measured;
        while (true)
        {
            using var f = new Font(Theme.StrongFamily, s, FontStyle.Regular, GraphicsUnit.Pixel);
            measured = g.MeasureString(hint, f, (int)textW);
            if (measured.Height + 2 * padY <= area.Height || s <= 24) break;
            s -= 2;
        }
        float h = Math.Min(area.Height, measured.Height + 2 * padY);
        var r = new RectangleF(area.X, area.Bottom - h, area.Width, h);
        Panel(g, r);
        using var font = new Font(Theme.StrongFamily, s, FontStyle.Regular, GraphicsUnit.Pixel);
        using var br = new SolidBrush(Theme.Ink);
        var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(hint, font, br, new RectangleF(r.X + padX, r.Y + padY * 0.6f, textW, r.Height - padY * 1.2f), fmt);
    }

    /// <summary>Repère animé posé sur le véhicule : flèche + cercle. Point visé = (150, 330) dans l'image.</summary>
    public static string Pin(string path)
    {
        var bmp = Canvas(300, 420, out var g);
        for (int i = 6; i >= 1; i--)
        {
            using var glow = new Pen(Color.FromArgb(30, Theme.Gold), 10 + i * 6);
            g.DrawEllipse(glow, 150 - 70, 330 - 70, 140, 140);
        }
        using (var ring = new Pen(Theme.Gold, 12)) g.DrawEllipse(ring, 150 - 70, 330 - 70, 140, 140);
        var arrow = new[] { new PointF(150, 240), new PointF(95, 160), new PointF(128, 160), new PointF(128, 20), new PointF(172, 20), new PointF(172, 160), new PointF(205, 160) };
        using (var gp = new GraphicsPath())
        {
            gp.AddPolygon(arrow);
            using var outline = new Pen(Color.FromArgb(220, Theme.Bg), 10) { LineJoin = LineJoin.Round };
            g.DrawPath(outline, gp);
            using var br = new SolidBrush(Theme.Pink);
            g.FillPath(br, gp);
        }
        return Save(bmp, g, path);
    }
    public const int PinAnchorX = 150, PinAnchorY = 330;

    /// <summary>Fin du short : appel à s'abonner.</summary>
    public static string ShortOutro(IList<Vehicle> vehicles, string channel, int total, string path)
    {
        var bmp = Canvas(1080, 1920, out var g);
        using (var br = new SolidBrush(Color.FromArgb(185, Theme.Bg))) g.FillRectangle(br, 0, 0, 1080, 1920);
        SunsetBar(g, new RectangleF(0, 560, 1080, 12));
        float y = 620;
        y += Text(g, "FOLLOW", Theme.DisplayFamily, 190, new RectangleF(40, y, 1000, 210), Theme.Pink, glow: Theme.Pink, outline: 8) + 10;
        y += Text(g, $"FOR ALL {total} STANDOUT VEHICLES", Theme.DisplayFamily, 92, new RectangleF(40, y, 1000, 220), Theme.Ink, outline: 6) + 40;
        foreach (var v in vehicles.Take(3))
            y += Text(g, Up(v.Display) + "  ·  " + Up(v.Set), Theme.LabelFamily, 46, new RectangleF(40, y, 1000, 70), Theme.Gold, outline: 4) + 14;
        if (!string.IsNullOrWhiteSpace(channel))
            Text(g, channel, Theme.StrongFamily, 56, new RectangleF(40, 1560, 1000, 90), Theme.Ink, outline: 4);
        SunsetBar(g, new RectangleF(0, 1700, 1080, 12));
        return Save(bmp, g, path);
    }

    // ------------------------------------------------------------------ YOUTUBE (1920 x 1080)
    /// <summary>Titre de chapitre (début de chaque véhicule).</summary>
    public static string ChapterTitle(Vehicle v, int number, int count, string region, string path)
    {
        var bmp = Canvas(1920, 1080, out var g);
        Shade(g, new RectangleF(0, 560, 1920, 520), fromTop: false, alpha: 230);
        SunsetBar(g, new RectangleF(80, 788, 520, 8));
        Text(g, $"#{number} / {count}", Theme.DisplayFamily, 84, new RectangleF(80, 690, 900, 100), Theme.Pink, StringAlignment.Near, glow: Theme.Pink, outline: 5);
        Text(g, Up(v.Display), Theme.DisplayFamily, 130, new RectangleF(76, 808, 1700, 150), Theme.Gold, StringAlignment.Near, glow: Theme.Orange, outline: 7, wrap: false, minSize: 60);
        Text(g, $"SET: {Up(v.Set)}   •   {Up(v.TypeEn)}   •   {Up(region)}", Theme.LabelFamily, 46, new RectangleF(82, 960, 1700, 70), Theme.Ink, StringAlignment.Near, outline: 4, wrap: false);
        return Save(bmp, g, path);
    }

    /// <summary>Petit rappel en bas à gauche pendant la carte et le véhicule.</summary>
    public static string LowerThird(Vehicle v, int number, string path)
    {
        var bmp = Canvas(1920, 1080, out var g);
        string name = $"#{number}  " + Up(v.Display);
        float w;
        using (var f = new Font(Theme.DisplayFamily, 54, FontStyle.Regular, GraphicsUnit.Pixel))
            w = Math.Clamp(g.MeasureString(name, f).Width + 60, 520, 1300);
        var r = new RectangleF(40, 930, w, 110);
        using (var p = Theme.Rounded(r, 18)) using (var br = new SolidBrush(Color.FromArgb(205, Theme.Bg))) g.FillPath(br, p);
        SunsetBar(g, new RectangleF(40, 1032, w, 8));
        Text(g, name, Theme.DisplayFamily, 54, new RectangleF(64, 938, w - 40, 64), Theme.Gold, StringAlignment.Near, outline: 0, wrap: false, minSize: 26);
        Text(g, "SET: " + Up(v.Set), Theme.LabelFamily, 30, new RectangleF(66, 994, w - 40, 40), Theme.Muted, StringAlignment.Near, outline: 0, wrap: false);
        return Save(bmp, g, path);
    }

    /// <summary>"HERE IT IS" + indice pour la vidéo YouTube.</summary>
    public static string WideReveal(string hint, string path)
    {
        var bmp = Canvas(1920, 1080, out var g);
        Text(g, "HERE IT IS!", Theme.DisplayFamily, 120, new RectangleF(100, 60, 1720, 150), Theme.Pink, glow: Theme.Pink, outline: 7);
        DrawHintPanel(g, hint, new RectangleF(860, 760, 1000, 260), 44);
        return Save(bmp, g, path);
    }

    /// <summary>Panneau plein écran (intro / fin) sur le panorama de Vice City.</summary>
    static Bitmap Backdrop(out Graphics g)
    {
        var bmp = Canvas(1920, 1080, out g);
        g.Clear(Theme.Bg);
        using var img = Theme.LoadImage("assets.accueil.jpg");
        if (img != null)
        {
            float s = Math.Max(1920f / img.Width, 1080f / img.Height);
            float w = img.Width * s, h = img.Height * s;
            g.DrawImage(img, (1920 - w) / 2, 1080 - h, w, h);
        }
        using (var br = new SolidBrush(Color.FromArgb(120, Theme.Bg))) g.FillRectangle(br, 0, 0, 1920, 1080);
        return bmp;
    }

    public static string IntroCard(string region, int count, string path)
    {
        var bmp = Backdrop(out var g);
        Text(g, "GTA 6  •  STANDOUT VEHICLES", Theme.LabelFamily, 54, new RectangleF(100, 210, 1720, 80), Theme.Pink, outline: 4);
        Text(g, $"ALL {count} IN", Theme.DisplayFamily, 120, new RectangleF(100, 290, 1720, 150), Theme.Ink, glow: Theme.Pink, outline: 7);
        Text(g, Up(region), Theme.DisplayFamily, 230, new RectangleF(60, 420, 1800, 260), Theme.Gold, glow: Theme.Orange, outline: 9, minSize: 80);
        SunsetBar(g, new RectangleF(660, 700, 600, 10));
        Text(g, "Map location + exact spot for every vehicle", Theme.StrongFamily, 46, new RectangleF(100, 740, 1720, 70), Theme.Ink, outline: 4);
        return Save(bmp, g, path);
    }

    public static string OutroCard(string region, string channel, int total, string path)
    {
        var bmp = Backdrop(out var g);
        Text(g, "SUBSCRIBE", Theme.DisplayFamily, 210, new RectangleF(60, 230, 1800, 240), Theme.Pink, glow: Theme.Pink, outline: 9);
        Text(g, $"FOR EVERY REGION OF LEONIDA  •  ALL {total} STANDOUT VEHICLES", Theme.DisplayFamily, 70, new RectangleF(100, 480, 1720, 100), Theme.Ink, outline: 6);
        SunsetBar(g, new RectangleF(660, 600, 600, 10));
        Text(g, "A Short for each vehicle on the channel", Theme.StrongFamily, 46, new RectangleF(100, 640, 1720, 70), Theme.Gold, outline: 4);
        if (!string.IsNullOrWhiteSpace(channel))
            Text(g, channel, Theme.StrongFamily, 60, new RectangleF(100, 760, 1720, 90), Theme.Ink, outline: 4);
        return Save(bmp, g, path);
    }

    /// <summary>Miniature YouTube 1280x720 à partir d'une image du jeu.</summary>
    public static string Thumbnail(string framePath, string region, int count, string path)
    {
        var bmp = new Bitmap(1280, 720, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Theme.Bg);
            if (File.Exists(framePath))
            {
                using var img = Image.FromFile(framePath);
                float s = Math.Max(1280f / img.Width, 720f / img.Height);
                g.DrawImage(img, (1280 - img.Width * s) / 2, (720 - img.Height * s) / 2, img.Width * s, img.Height * s);
            }
            using (var br = new LinearGradientBrush(new RectangleF(0, 0, 820, 720), Color.FromArgb(235, Theme.Bg), Color.FromArgb(0, Theme.Bg), LinearGradientMode.Horizontal))
                g.FillRectangle(br, 0, 0, 820, 720);
            Text(g, "GTA 6", Theme.DisplayFamily, 90, new RectangleF(50, 60, 700, 100), Theme.Pink, StringAlignment.Near, glow: Theme.Pink, outline: 6);
            Text(g, $"ALL {count} STANDOUT VEHICLES", Theme.DisplayFamily, 96, new RectangleF(48, 160, 720, 230), Theme.Ink, StringAlignment.Near, outline: 7);
            Text(g, Up(region), Theme.DisplayFamily, 150, new RectangleF(44, 400, 760, 190), Theme.Gold, StringAlignment.Near, glow: Theme.Orange, outline: 8, minSize: 70);
            SunsetBar(g, new RectangleF(50, 610, 520, 12));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var enc = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
        using var ep = new EncoderParameters(1);
        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
        bmp.Save(path, enc, ep);
        bmp.Dispose();
        return path;
    }
}
