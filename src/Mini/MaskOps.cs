namespace GtaClipNamer;

/// <summary>
/// Traitement du masque de détourage (indépendant de Windows, testable) : agrandissement, bords nets,
/// suppression des petits morceaux isolés et nettoyage des couleurs de bord (plus de liseré de l'ancien fond).
/// </summary>
public static class MaskOps
{
    /// <summary>Ramène le masque entre 0 et 1.</summary>
    public static void Normalize(float[] m)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var v in m) { if (v < lo) lo = v; if (v > hi) hi = v; }
        float d = hi - lo;
        if (d < 1e-6f) { Array.Fill(m, hi > 0.5f ? 1f : 0f); return; }
        for (int i = 0; i < m.Length; i++) m[i] = (m[i] - lo) / d;
    }

    /// <summary>Agrandissement / réduction bilinéaire (centres de pixels alignés).</summary>
    public static float[] Resize(float[] src, int sw, int sh, int dw, int dh)
    {
        var dst = new float[dw * dh];
        float sx = (float)sw / dw, sy = (float)sh / dh;
        for (int y = 0; y < dh; y++)
        {
            float fy = Math.Clamp((y + 0.5f) * sy - 0.5f, 0, sh - 1);
            int y0 = (int)fy, y1 = Math.Min(sh - 1, y0 + 1); float ty = fy - y0;
            for (int x = 0; x < dw; x++)
            {
                float fx = Math.Clamp((x + 0.5f) * sx - 0.5f, 0, sw - 1);
                int x0 = (int)fx, x1 = Math.Min(sw - 1, x0 + 1); float tx = fx - x0;
                float a = src[y0 * sw + x0] + (src[y0 * sw + x1] - src[y0 * sw + x0]) * tx;
                float b = src[y1 * sw + x0] + (src[y1 * sw + x1] - src[y1 * sw + x0]) * tx;
                dst[y * dw + x] = a + (b - a) * ty;
            }
        }
        return dst;
    }

    /// <summary>Masque → opacité 0..255 avec une courbe qui affûte le bord sans le crénelage (lo / hi : seuils doux).</summary>
    public static byte[] ToAlpha(float[] m, float lo = 0.06f, float hi = 0.94f)
    {
        var a = new byte[m.Length];
        float d = Math.Max(1e-3f, hi - lo);
        for (int i = 0; i < m.Length; i++)
        {
            float t = Math.Clamp((m[i] - lo) / d, 0, 1);
            t = t * t * (3 - 2 * t);   // smoothstep
            a[i] = (byte)(t * 255 + 0.5f);
        }
        return a;
    }

    /// <summary>
    /// Supprime les petits morceaux isolés (reflets, bouts de décor) : on garde les zones opaques d'au moins
    /// <paramref name="keepFraction"/> de la plus grande. Renvoie le nombre de zones supprimées.
    /// </summary>
    public static int RemoveIslands(byte[] a, int w, int h, double keepFraction = 0.02, byte threshold = 128)
    {
        var label = new int[a.Length];
        var sizes = new List<int> { 0 };
        var stack = new Stack<int>();
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] < threshold || label[i] != 0) continue;
            int id = sizes.Count, n = 0;
            label[i] = id; stack.Push(i);
            while (stack.Count > 0)
            {
                int p = stack.Pop(); n++;
                int x = p % w, y = p / w;
                if (x > 0) Visit(p - 1); if (x < w - 1) Visit(p + 1);
                if (y > 0) Visit(p - w); if (y < h - 1) Visit(p + w);
            }
            sizes.Add(n);
            void Visit(int q) { if (label[q] == 0 && a[q] >= threshold) { label[q] = id; stack.Push(q); } }
        }
        if (sizes.Count <= 2) return 0;
        int biggest = sizes.Max();
        var drop = new bool[sizes.Count];
        int removed = 0;
        for (int k = 1; k < sizes.Count; k++) if (sizes[k] < biggest * keepFraction) { drop[k] = true; removed++; }
        if (removed == 0) return 0;
        // les pixels doux autour d'une zone supprimée disparaissent aussi (dilatation de 2 px)
        var kill = new bool[a.Length];
        for (int i = 0; i < a.Length; i++) if (label[i] != 0 && drop[label[i]]) kill[i] = true;
        for (int pass = 0; pass < 2; pass++)
        {
            var next = (bool[])kill.Clone();
            for (int i = 0; i < a.Length; i++)
            {
                if (!kill[i]) continue;
                int x = i % w, y = i / w;
                if (x > 0 && a[i - 1] < threshold) next[i - 1] = true;
                if (x < w - 1 && a[i + 1] < threshold) next[i + 1] = true;
                if (y > 0 && a[i - w] < threshold) next[i - w] = true;
                if (y < h - 1 && a[i + w] < threshold) next[i + w] = true;
            }
            kill = next;
        }
        for (int i = 0; i < a.Length; i++) if (kill[i]) a[i] = 0;
        return removed;
    }

    /// <summary>Flou rectangulaire séparable (somme glissante), rayon r.</summary>
    static void BoxBlur(float[] v, int w, int h, int r)
    {
        var tmp = new float[Math.Max(w, h)];
        for (int y = 0; y < h; y++)
        {
            int o = y * w; float s = 0;
            for (int x = -r; x <= r; x++) s += v[o + Math.Clamp(x, 0, w - 1)];
            for (int x = 0; x < w; x++)
            {
                tmp[x] = s;
                s += v[o + Math.Min(w - 1, x + r + 1)] - v[o + Math.Max(0, x - r)];
            }
            Array.Copy(tmp, 0, v, o, w);
        }
        for (int x = 0; x < w; x++)
        {
            float s = 0;
            for (int y = -r; y <= r; y++) s += v[Math.Clamp(y, 0, h - 1) * w + x];
            for (int y = 0; y < h; y++)
            {
                tmp[y] = s;
                s += v[Math.Min(h - 1, y + r + 1) * w + x] - v[Math.Max(0, y - r) * w + x];
            }
            for (int y = 0; y < h; y++) v[y * w + x] = tmp[y];
        }
    }

    /// <summary>
    /// Nettoyage des couleurs de bord : sur les pixels semi-transparents, la couleur est remplacée par celle du sujet
    /// tout proche (moyenne pondérée des pixels bien opaques), pour qu'il ne reste pas de liseré de l'ancien fond.
    /// bgra : pixels B, G, R, A (A ignoré).
    /// </summary>
    public static void Decontaminate(byte[] bgra, byte[] alpha, int w, int h, int radius = 6)
    {
        int n = w * h;
        var wgt = new float[n];
        var cb = new float[n]; var cg = new float[n]; var cr = new float[n];
        bool any = false;
        for (int i = 0; i < n; i++)
        {
            if (alpha[i] > 0 && alpha[i] < 250) any = true;
            if (alpha[i] < 235) continue;
            float k = alpha[i] / 255f; k *= k;
            wgt[i] = k; cb[i] = bgra[i * 4] * k; cg[i] = bgra[i * 4 + 1] * k; cr[i] = bgra[i * 4 + 2] * k;
        }
        if (!any) return;
        foreach (var r in new[] { radius })
        {
            BoxBlur(wgt, w, h, r); BoxBlur(cb, w, h, r); BoxBlur(cg, w, h, r); BoxBlur(cr, w, h, r);
        }
        for (int i = 0; i < n; i++)
        {
            byte a = alpha[i];
            if (a == 0 || a >= 250 || wgt[i] < 1e-4f) continue;
            // plus le pixel est transparent, plus on prend la couleur du sujet voisin
            float t = 1 - a / 255f;
            t = Math.Min(1, t * 1.4f);
            bgra[i * 4] = (byte)Math.Clamp(bgra[i * 4] + (cb[i] / wgt[i] - bgra[i * 4]) * t, 0, 255);
            bgra[i * 4 + 1] = (byte)Math.Clamp(bgra[i * 4 + 1] + (cg[i] / wgt[i] - bgra[i * 4 + 1]) * t, 0, 255);
            bgra[i * 4 + 2] = (byte)Math.Clamp(bgra[i * 4 + 2] + (cr[i] / wgt[i] - bgra[i * 4 + 2]) * t, 0, 255);
        }
    }

    /// <summary>Rectangle englobant des pixels visibles (x, y, largeur, hauteur) ; null si vide.</summary>
    public static (int x, int y, int w, int h)? Bounds(byte[] a, int w, int h, byte min = 12)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (a[y * w + x] >= min) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        return x1 < 0 ? null : (x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    /// <summary>Prépare l'entrée du modèle ISNet : RVB 1024×1024 → tenseur 1×3×1024×1024, (v/255 − 0,5).</summary>
    public static float[] IsNetInput(byte[] bgra1024, int size = 1024)
    {
        int n = size * size;
        var t = new float[3 * n];
        for (int i = 0; i < n; i++)
        {
            t[i] = bgra1024[i * 4 + 2] / 255f - 0.5f;          // R
            t[n + i] = bgra1024[i * 4 + 1] / 255f - 0.5f;      // G
            t[2 * n + i] = bgra1024[i * 4] / 255f - 0.5f;      // B
        }
        return t;
    }
}
