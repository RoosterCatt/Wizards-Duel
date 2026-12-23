namespace ArcanaDuel.Art;

/// <summary>What gives a flat shape its body: light from the upper left, a drawn shadow on the other side, a bright rim and the grain of the crayon. Everything stays inside the shape.</summary>
internal static class Shading
{
    private readonly record struct Stop(float At, float R, float G, float B, float A);
    private static Stop S(double at, int r, int g, int b, double a) => new((float)at, r / 255f, g / 255f, b / 255f, (float)a);

    private static readonly Stop[] MiddleLight = { S(0, 255, 240, 190, .42), S(.42, 255, 240, 190, 0), S(1, 58, 16, 88, .27) };
    private static readonly Stop[] WildLight = { S(0, 255, 246, 150, .6), S(.38, 255, 246, 150, 0), S(.6, 70, 0, 130, 0), S(1, 70, 0, 130, .42) };

    /// <summary>Shades one shape. <paramref name="inside"/> = where it is, <paramref name="k"/> = pixels for one unit, <paramref name="ox"/> <paramref name="oy"/> = the pixel of the drawing's 0 0.</summary>
    public static void Lay(Sheet sheet, Stroke s, Ink inside, Ink lines, bool wild, double k, double ox, double oy, double seed)
    {
        double least = s.Least, bw = s.X1 - s.X0, bh = s.Y1 - s.Y0;
        if (s.Part.Eye || s.Part.Flat || least < (wild ? 5 : 3.4)) return;

        // The light, slanting across the box of the shape.
        double gx = bw * (wild ? .7 : .75) * k, gy = bh * k, g2 = gx * gx + gy * gy, x0 = s.X0 * k + ox, y0 = s.Y0 * k + oy;
        var light = wild ? WildLight : MiddleLight;

        bool shadow = s.Part.Line is not null && least > (wild ? 9 : 6);
        double off = wild ? Math.Min(least * .2, 15) : Math.Min(least * .17, 9), offY = off * (wild ? .7 : .8);
        double rim = wild ? Math.Min(least * .075, 4.2) : Math.Min(least * .055, 2.6);
        bool scribble = shadow && (wild || least > 13);
        if (scribble) Scribble(lines, inside, s, wild, k, ox, oy, seed, sheet);

        bool grain = least > 7;
        var paper = PaperGrain.At((wild ? .42 : .3) * k);
        for (int y = 0; y < inside.H; y++)
            for (int x = 0; x < inside.W; x++)
            {
                float c = inside.A[y * inside.W + x];
                if (c <= 0) continue;
                int px = x + inside.X0, py = y + inside.Y0, at = (py * sheet.Width + px) * 4;
                Light(sheet, at, light, (float)(((px + .5 - x0) * gx + (py + .5 - y0) * gy) / g2), c);
                if (shadow)
                {
                    float dark = c * (1 - Moved(inside, x, y, -off * k, -offY * k));
                    if (!wild && dark > 0) sheet.Over(at, 58 / 255f, 16 / 255f, 88 / 255f, .25f * dark);
                    if (scribble && dark > 0 && lines.A[y * inside.W + x] is > 0 and var l)
                    {
                        if (wild) sheet.Over(at, 52 / 255f, 0, 96 / 255f, .5f * dark * l);
                        else sheet.Over(at, 50 / 255f, 18 / 255f, 30 / 255f, .34f * dark * l);
                    }
                    if (wild)
                    {
                        float back = c * (1 - Moved(inside, x, y, -rim * k, -rim * .6 * k));
                        if (back > 0) sheet.Over(at, 1, 244 / 255f, 218 / 255f, .28f * back);
                    }
                    float edge = c * (1 - Moved(inside, x, y, (rim + (wild ? 1.4 : 1)) * k, (rim + 1) * k));
                    if (edge > 0) sheet.Over(at, 1, wild ? 1 : 252 / 255f, wild ? 240 / 255f : 232 / 255f, (wild ? .7f : .55f) * edge);
                }
                if (grain) sheet.Grain(at, paper[px + .5 - ox, py + .5 - oy], (wild ? 1 : .85f) * c);
            }
    }

    private static void Light(Sheet sheet, int at, Stop[] stops, float t, float cover)
    {
        int i = 1;
        while (i < stops.Length - 1 && t > stops[i].At) i++;
        Stop a = stops[i - 1], b = stops[i];
        float u = Math.Clamp((t - a.At) / (b.At - a.At), 0, 1), alpha = (a.A + (b.A - a.A) * u) * cover;
        if (alpha > 0) sheet.Over(at, a.R + (b.R - a.R) * u, a.G + (b.G - a.G) * u, a.B + (b.B - a.B) * u, alpha);
    }

    /// <summary>The shape pushed this far aside, at a pixel of its own window.</summary>
    private static float Moved(Ink ink, int x, int y, double dx, double dy)
    {
        double sx = x - dx, sy = y - dy, fx = Math.Floor(sx), fy = Math.Floor(sy);
        int a = (int)fx, b = (int)fy;
        float u = (float)(sx - fx), v = (float)(sy - fy);
        float At(int px, int py) => px < 0 || py < 0 || px >= ink.W || py >= ink.H ? 0 : ink.A[py * ink.W + px];
        return (At(a, b) * (1 - u) + At(a + 1, b) * u) * (1 - v) + (At(a, b + 1) * (1 - u) + At(a + 1, b + 1) * u) * v;
    }

    /// <summary>The shadow's pen strokes: hatching in the middle look, one long zigzag in the wild one.</summary>
    private static void Scribble(Ink lines, Ink inside, Stroke s, bool wild, double k, double ox, double oy, double seed, Sheet sheet)
    {
        lines.Clear(inside.X0, inside.Y0, inside.X0 + inside.W, inside.Y0 + inside.H, sheet.Width, sheet.Height);
        double bh = s.Y1 - s.Y0;
        void Pen(double ax, double ay, double bx, double by, double w) => lines.Line(ax * k + ox, ay * k + oy, bx * k + ox, by * k + oy, w * k / 2);
        if (!wild)
        {
            for (double u = s.X0 - bh; u < s.X1; u += 3.1)
            {
                double a = u + Shaky.Wave(u * .7, seed) * 1.1;
                Pen(a, s.Y1 + 1, a + bh * .86, s.Y0 - 1, .62);
            }
            return;
        }
        double lastX = 0, lastY = 0;
        int n = 0;
        for (double u = s.X0 - bh; u < s.X1 + 6; u += 3.6, n++)
        {
            double a = u + Shaky.Wave(u * .3, seed) * 3, x = n % 2 == 1 ? a + bh * .8 : a, y = n % 2 == 1 ? s.Y0 - 2 : s.Y1 + 2;
            if (n > 0) Pen(lastX, lastY, x, y, 1.5);
            (lastX, lastY) = (x, y);
        }
    }
}
