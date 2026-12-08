namespace ArcanaDuel.Render.Draw2D;

/// <summary>Blurs a coverage mask, for soft shadows and glows.</summary>
public static class MaskBlur
{
    /// <summary>
    /// A box blur run three times in each direction (close to a Gaussian). Each pass averages <c>2k+1</c> pixels with <c>k = ceil(radius / 3)</c>, so the blur
    /// reaches <c>3k</c> pixels (at least <paramref name="radius"/>) and the mask grows by that on every side. The coverage added up over the mask stays the same
    /// (to rounding). A radius of 0 or less gives a copy. The offset moves with the growth, so the shadow stays under its shape.
    /// </summary>
    public static CoverageMask Box(CoverageMask src, float radius)
    {
        ArgumentNullException.ThrowIfNull(src);
        if (src.IsEmpty) return src;
        if (!(radius > 0f)) return new CoverageMask((byte[])src.Alpha.Clone(), src.Width, src.Height, src.OffsetX, src.OffsetY);

        int k = Math.Max(1, (int)Math.Ceiling(radius / 3f));
        int grow = 3 * k;
        int w = src.Width + 2 * grow, h = src.Height + 2 * grow;
        var cur = new float[w * h];
        for (int y = 0; y < src.Height; y++)
            for (int x = 0; x < src.Width; x++)
                cur[(y + grow) * w + x + grow] = src.Alpha[y * src.Width + x];

        var tmp = new float[w * h];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxRows(cur, tmp, w, h, k);
            (cur, tmp) = (tmp, cur);
        }
        for (int pass = 0; pass < 3; pass++)
        {
            BoxColumns(cur, tmp, w, h, k);
            (cur, tmp) = (tmp, cur);
        }

        var alpha = new byte[w * h];
        for (int i = 0; i < alpha.Length; i++) alpha[i] = (byte)Math.Clamp(cur[i] + 0.5f, 0f, 255f);
        return new CoverageMask(alpha, w, h, src.OffsetX - grow, src.OffsetY - grow);
    }

    // out[x] = mean of in[x-k .. x+k], zero beyond the edges.
    private static void BoxRows(float[] src, float[] dst, int w, int h, int k)
    {
        float inv = 1f / (2 * k + 1);
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            double sum = 0;
            for (int x = 0; x <= k && x < w; x++) sum += src[row + x];
            for (int x = 0; x < w; x++)
            {
                dst[row + x] = (float)(sum * inv);
                int add = x + k + 1, drop = x - k;
                if (add < w) sum += src[row + add];
                if (drop >= 0) sum -= src[row + drop];
            }
        }
    }

    private static void BoxColumns(float[] src, float[] dst, int w, int h, int k)
    {
        float inv = 1f / (2 * k + 1);
        for (int x = 0; x < w; x++)
        {
            double sum = 0;
            for (int y = 0; y <= k && y < h; y++) sum += src[y * w + x];
            for (int y = 0; y < h; y++)
            {
                dst[y * w + x] = (float)(sum * inv);
                int add = y + k + 1, drop = y - k;
                if (add < h) sum += src[add * w + x];
                if (drop >= 0) sum -= src[drop * w + x];
            }
        }
    }
}
