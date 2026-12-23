namespace ArcanaDuel.Art;

/// <summary>The crayon grain laid over every painted shape: a square that repeats, grey with short light and dark strokes. Made once by our own code, always the same.</summary>
internal static class PaperGrain
{
    private const int N = 512;
    private static readonly Lazy<float[]> Tile = new(Make, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<float[]> Half = new(() => Shrink(Tile.Value, N)), Quarter = new(() => Shrink(Half.Value, N / 2)), Eighth = new(() => Shrink(Quarter.Value, N / 4));

    /// <summary>0 to 1 (0.5 changes nothing) at a point of the picture, when one step of the grain is <paramref name="step"/> pixels large. Small pictures take a shrunk square, or the grain would flicker.</summary>
    public static Reader At(double step)
    {
        if (step >= 0.75) return new Reader(Tile.Value, N, 1 / step);
        if (step >= 0.375) return new Reader(Half.Value, N / 2, 0.5 / step);
        return step >= 0.1875 ? new Reader(Quarter.Value, N / 4, 0.25 / step) : new Reader(Eighth.Value, N / 8, 0.125 / step);
    }

    public readonly struct Reader(float[] tile, int size, double step)
    {
        /// <summary>The grain at a pixel counted from the drawing's 0 0.</summary>
        public float this[double x, double y]
        {
            get
            {
                double u = x * step - 0.5, v = y * step - 0.5, fu = Math.Floor(u), fv = Math.Floor(v);
                int m = size - 1, a = (int)fu & m, b = a + 1 & m, c = ((int)fv & m) * size, d = ((int)fv + 1 & m) * size;
                float p = (float)(u - fu), q = (float)(v - fv);
                return (tile[c + a] * (1 - p) + tile[c + b] * p) * (1 - q) + (tile[d + a] * (1 - p) + tile[d + b] * p) * q;
            }
        }
    }

    private static float[] Shrink(float[] from, int n)
    {
        int h = n / 2;
        var to = new float[h * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < h; x++)
            {
                int i = 2 * y * n + 2 * x;
                to[y * h + x] = (from[i] + from[i + 1] + from[i + n] + from[i + n + 1]) / 4;
            }
        return to;
    }

    private static float[] Make()
    {
        var tile = new float[N * N];
        Array.Fill(tile, 128 / 255f);
        var ink = new Ink();
        for (int i = 0; i < 5200; i++)
        {
            double a = Shaky.Roll(i) * N, b = Shaky.Roll(i + .3) * N, l = 8 + Shaky.Roll(i + .6) * 34, r = (.8 + Shaky.Roll(i + .8) * 2.2) / 2;
            float shade = Shaky.Roll(i + .17) > .5 ? 1 : 0;
            foreach (int ox in new[] { -N, 0, N })
                foreach (int oy in new[] { -N, 0, N })
                {
                    double x = a + ox, y = b + oy, x2 = x + l * .8, y2 = y - l * .62;
                    if (x2 + r < 0 || x - r > N || y + r < 0 || y2 - r > N) continue;
                    ink.Clear(x - r - 1, y2 - r - 1, x2 + r + 1, y + r + 1, N, N);
                    ink.Line(x, y, x2, y2, r);
                    for (int v = 0; v < ink.H; v++)
                        for (int u = 0; u < ink.W; u++)
                            if (ink.A[v * ink.W + u] is > 0 and var k)
                            {
                                ref float t = ref tile[(v + ink.Y0) * N + u + ink.X0];
                                t += (shade - t) * .10f * k;
                            }
                }
        }
        return tile;
    }
}
