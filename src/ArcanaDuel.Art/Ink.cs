using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Art;

/// <summary>Where paint goes, for a window of the picture: 0 to 1 for every pixel. Reused from stroke to stroke.</summary>
internal sealed class Ink
{
    public int X0, Y0, W, H;
    public float[] A = Array.Empty<float>();

    /// <summary>An empty window over these pixels, kept inside the picture.</summary>
    public Ink Clear(double x0, double y0, double x1, double y1, int width, int height)
    {
        X0 = (int)Math.Clamp(Math.Floor(x0), 0, width); Y0 = (int)Math.Clamp(Math.Floor(y0), 0, height);
        W = (int)Math.Clamp(Math.Ceiling(x1), X0, width) - X0; H = (int)Math.Clamp(Math.Ceiling(y1), Y0, height) - Y0;
        if (A.Length < W * H) A = new float[W * H];
        else Array.Clear(A, 0, W * H);
        return this;
    }

    /// <summary>A line with round ends from one point to the other. Lines laid over each other never get darker.</summary>
    public void Line(double ax, double ay, double bx, double by, double radius)
    {
        ax -= X0; bx -= X0; ay -= Y0; by -= Y0;
        // Thinner than a pixel: a pixel wide and paler.
        double strength = radius < 0.5 ? radius * 2 : 1, r = Math.Max(radius, 0.5), reach = r + 0.5;
        int y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, by) - reach)), y1 = Math.Min(H - 1, (int)Math.Ceiling(Math.Max(ay, by) + reach));
        double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy, len = Math.Sqrt(len2);
        double lo = Math.Min(ax, bx) - reach, hi = Math.Max(ax, bx) + reach;
        for (int y = y0; y <= y1; y++)
        {
            double py = y + 0.5, from = lo, to = hi;
            if (Math.Abs(dy) > 1e-6 && len > reach)
            {
                // Only the part of the row the line can reach.
                double mid = ax + (py - ay) * dx / dy, half = reach * len / Math.Abs(dy);
                from = Math.Max(from, mid - half); to = Math.Min(to, mid + half);
            }
            int x0 = Math.Max(0, (int)Math.Floor(from)), x1 = Math.Min(W - 1, (int)Math.Ceiling(to));
            int row = y * W;
            for (int x = x0; x <= x1; x++)
            {
                double px = x + 0.5, t = len2 > 0 ? Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len2, 0, 1) : 0, ex = px - ax - t * dx, ey = py - ay - t * dy, d2 = ex * ex + ey * ey;
                if (d2 >= reach * reach) continue;
                float a = (float)(Math.Min(1, reach - Math.Sqrt(d2)) * strength);
                if (a > A[row + x]) A[row + x] = a;
            }
        }
    }

    /// <summary>The inside of a shape, laid over what is there.</summary>
    public void Shape(CoverageMask mask)
    {
        int x0 = Math.Max(0, mask.OffsetX - X0), x1 = Math.Min(W, mask.OffsetX - X0 + mask.Width), y0 = Math.Max(0, mask.OffsetY - Y0), y1 = Math.Min(H, mask.OffsetY - Y0 + mask.Height);
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                float a = mask.Alpha[(y + Y0 - mask.OffsetY) * mask.Width + x + X0 - mask.OffsetX] / 255f;
                if (a > A[y * W + x]) A[y * W + x] = a;
            }
    }
}
