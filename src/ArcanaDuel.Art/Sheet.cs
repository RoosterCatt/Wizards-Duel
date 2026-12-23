namespace ArcanaDuel.Art;

/// <summary>The picture while it is painted: red green blue alpha, premultiplied, 0 to 1.</summary>
internal sealed class Sheet(int width, int height)
{
    public readonly int Width = width, Height = height;
    public readonly float[] P = new float[width * height * 4];

    /// <summary>One colour through the ink.</summary>
    public void Paint(Ink ink, string hex)
    {
        float strength = ArtColours.Alpha(hex);
        var (r, g, b) = ArtColours.Rgb(hex);
        r /= 255; g /= 255; b /= 255;
        for (int y = 0; y < ink.H; y++)
        {
            int from = y * ink.W, to = ((y + ink.Y0) * Width + ink.X0) * 4;
            for (int x = 0; x < ink.W; x++, to += 4)
                if (ink.A[from + x] is > 0 and var a) Over(to, r, g, b, a * strength);
        }
    }

    /// <summary>A colour over what is there.</summary>
    public void Over(int at, float r, float g, float b, float a)
    {
        float left = 1 - a;
        P[at] = P[at] * left + r * a;
        P[at + 1] = P[at + 1] * left + g * a;
        P[at + 2] = P[at + 2] * left + b * a;
        P[at + 3] = P[at + 3] * left + a;
    }

    /// <summary>Grain over what is there: above one half makes light places lighter, below makes dark ones darker.</summary>
    public void Grain(int at, float grain, float strength)
    {
        float a = P[at + 3];
        if (a <= 0) return;
        for (int c = at; c < at + 3; c++)
        {
            float v = P[c] / a, laid = v <= 0.5f ? 2 * v * grain : 1 - 2 * (1 - v) * (1 - grain);
            P[c] = (v + (laid - v) * strength) * a;
        }
    }

    /// <summary>A dark copy of everything there is, this many pixels to the right and down, under it. From the last pixel to the first, so what is read is still as it was painted.</summary>
    public void Under(double dx, double dy, float strength)
    {
        int sx = (int)Math.Round(dx), sy = (int)Math.Round(dy);
        for (int y = Height - 1; y >= sy; y--)
            for (int x = Width - 1; x >= sx; x--)
            {
                int at = (y * Width + x) * 4;
                float a = P[((y - sy) * Width + x - sx) * 4 + 3] * strength * (1 - P[at + 3]);
                if (a <= 0) continue;
                P[at] += a * 23 / 255; P[at + 1] += a * 10 / 255; P[at + 2] += a * 36 / 255; P[at + 3] += a;
            }
    }

    /// <summary>The bytes for a screen (blue green red alpha, premultiplied). <paramref name="grey"/> 0 to 1 takes colour out and makes it a little lighter.</summary>
    public byte[] Bytes(double grey)
    {
        var bytes = new byte[P.Length];
        float g = (float)grey, keep = 1 - g, dark = 1 - g * 0.373f, lift = g * 77 / 255;
        for (int i = 0; i < P.Length; i += 4)
        {
            float r = P[i], gr = P[i + 1], b = P[i + 2], a = P[i + 3];
            if (a <= 0) continue;
            if (g > 0)
            {
                float even = (0.30f * r + 0.59f * gr + 0.11f * b) * g;
                r = (r * keep + even) * dark + lift * a; gr = (gr * keep + even) * dark + lift * a; b = (b * keep + even) * dark + lift * a;
            }
            byte top = To(a);
            bytes[i] = Math.Min(top, To(b)); bytes[i + 1] = Math.Min(top, To(gr)); bytes[i + 2] = Math.Min(top, To(r)); bytes[i + 3] = top;
        }
        return bytes;

        static byte To(float v) => (byte)Math.Clamp(v * 255 + 0.5f, 0, 255);
    }
}
