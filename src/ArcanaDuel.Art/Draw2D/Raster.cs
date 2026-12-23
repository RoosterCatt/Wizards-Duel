namespace ArcanaDuel.Render.Draw2D;

/// <summary>
/// How a stroke is drawn. <see cref="Width"/> is in the units of the path (the transform given to <see cref="Raster.Stroke"/> scales it, as a WPF Pen is scaled).
/// <see cref="MiterLimit"/> is the SVG one: a miter longer than this many times half the width turns into a bevel.
/// </summary>
public readonly record struct StrokePen
{
    public float Width { get; init; }
    public LineCap Cap { get; init; }
    public LineJoin Join { get; init; }
    public float MiterLimit { get; init; }

    public StrokePen()
    {
        Width = 1f;
        Cap = LineCap.Flat;
        Join = LineJoin.Round;
        MiterLimit = 10f;
    }

    public StrokePen(float width, LineCap cap = LineCap.Flat, LineJoin join = LineJoin.Round, float miterLimit = 10f)
    {
        Width = width;
        Cap = cap;
        Join = join;
        MiterLimit = miterLimit;
    }
}

/// <summary>
/// Coverage 0..255 per pixel for a window of the target: <see cref="Alpha"/> is <see cref="Width"/> x <see cref="Height"/> bytes, top row first,
/// and its top-left pixel is pixel (<see cref="OffsetX"/>, <see cref="OffsetY"/>) of the target. The window is the tight pixel box round the shape
/// (clipped to the target), so an empty shape gives a 0 x 0 mask.
/// </summary>
public sealed class CoverageMask
{
    public byte[] Alpha { get; }
    public int Width { get; }
    public int Height { get; }
    public int OffsetX { get; }
    public int OffsetY { get; }

    public CoverageMask(byte[] alpha, int width, int height, int offsetX, int offsetY)
    {
        ArgumentNullException.ThrowIfNull(alpha);
        if (width < 0 || height < 0 || alpha.Length != width * height) throw new ArgumentException("alpha must be width * height bytes.");
        Alpha = alpha;
        Width = width;
        Height = height;
        OffsetX = offsetX;
        OffsetY = offsetY;
    }

    public static CoverageMask Empty { get; } = new(Array.Empty<byte>(), 0, 0, 0, 0);

    public bool IsEmpty => Width == 0 || Height == 0;

    /// <summary>The coverage of target pixel (x, y); 0 outside the window.</summary>
    public byte At(int x, int y)
    {
        int lx = x - OffsetX, ly = y - OffsetY;
        return (uint)lx < (uint)Width && (uint)ly < (uint)Height ? Alpha[ly * Width + lx] : (byte)0;
    }
}

/// <summary>
/// The CPU drawing of shapes into coverage: exact-area antialiasing. Every edge adds the exact signed area it covers to each pixel it crosses
/// (trapezoids, not samples), and a running sum along the row gives the winding-weighted area of the pixel. Nonzero clamps that to 1, even-odd folds it.
/// Where two edges of one overlapping shape both cut the SAME pixel the sum can overshoot a little (it is then area-weighted, not the exact union);
/// everywhere else it is exact.
/// </summary>
public static class Raster
{
    /// <summary>How far (in pixels) a flattened curve may stray from the true curve.</summary>
    private const double FlattenTolerance = 0.01;

    /// <summary>Fills the inside of the path. The transform takes path coordinates to pixels (y down); the target is <paramref name="width"/> x <paramref name="height"/> pixels.</summary>
    public static CoverageMask Fill(PathGeometry p, FillRule rule, int width, int height, Matrix2D transform)
    {
        ArgumentNullException.ThrowIfNull(p);
        var contours = new List<PointD[]>();
        foreach (var poly in p.Flatten(FlattenTolerance, transform))
            if (poly.Points.Count >= 3) contours.Add(poly.Points.ToArray()); // every subpath is closed by the fill
        return Rasterize(contours, rule, width, height);
    }

    /// <summary>
    /// Draws the line of the path with the pen: the stroke is cut out as one outline per line (both sides, with the joins and caps), then filled nonzero.
    /// The pen width is in path units and follows the transform.
    /// </summary>
    public static CoverageMask Stroke(PathGeometry p, StrokePen pen, int width, int height, Matrix2D transform)
    {
        ArgumentNullException.ThrowIfNull(p);
        double scale = MatrixMath.LengthScale(transform);
        if (!(pen.Width > 0f) || !(scale > 1e-9) || !double.IsFinite(scale)) return CoverageMask.Empty;

        double halfWidth = pen.Width / 2.0;
        // A round join or cap is cut into arcs so that it strays from the circle by FlattenTolerance pixels at most.
        double devRadius = halfWidth * scale;
        double dTheta = devRadius <= FlattenTolerance ? Math.PI / 2 : Math.Clamp(2 * Math.Acos(1 - FlattenTolerance / devRadius), 1e-3, Math.PI / 2);
        var builder = new StrokeBuilder(halfWidth, pen.Cap, pen.Join, Math.Max(1.0, pen.MiterLimit), dTheta);

        var user = new List<PointD[]>();
        foreach (var poly in p.Flatten(FlattenTolerance / scale, Matrix2D.Identity))
            builder.Add(poly, user);

        var device = new List<PointD[]>(user.Count);
        foreach (var contour in user)
        {
            var d = new PointD[contour.Length];
            for (int i = 0; i < d.Length; i++) d[i] = MatrixMath.Apply(transform, contour[i]);
            device.Add(d);
        }
        return Rasterize(device, FillRule.NonZero, width, height);
    }

    // ------------------------------------------------------------------------------------------------ area accumulation

    private static CoverageMask Rasterize(List<PointD[]> contours, FillRule rule, int width, int height)
    {
        if (width <= 0 || height <= 0) return CoverageMask.Empty;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var c in contours)
            foreach (var pt in c)
            {
                if (!double.IsFinite(pt.X) || !double.IsFinite(pt.Y)) return CoverageMask.Empty;
                if (pt.X < minX) minX = pt.X;
                if (pt.X > maxX) maxX = pt.X;
                if (pt.Y < minY) minY = pt.Y;
                if (pt.Y > maxY) maxY = pt.Y;
            }
        if (minX > maxX) return CoverageMask.Empty;

        int x0 = (int)Math.Max(0, Math.Floor(Math.Max(minX, -1e9)));
        int y0 = (int)Math.Max(0, Math.Floor(Math.Max(minY, -1e9)));
        int x1 = (int)Math.Min(width, Math.Ceiling(Math.Min(maxX, 1e9)));
        int y1 = (int)Math.Min(height, Math.Ceiling(Math.Min(maxY, 1e9)));
        if (x1 <= x0 || y1 <= y0) return CoverageMask.Empty;

        int rw = x1 - x0, rh = y1 - y0, stride = rw + 2;
        var acc = new float[stride * rh];
        foreach (var c in contours)
        {
            int n = c.Length;
            for (int i = 0; i < n; i++)
            {
                var a = c[i];
                var b = c[i + 1 == n ? 0 : i + 1];
                AddEdge(acc, stride, rw, rh, a.X - x0, a.Y - y0, b.X - x0, b.Y - y0);
            }
        }

        var alpha = new byte[rw * rh];
        bool evenOdd = rule == FillRule.EvenOdd;
        for (int y = 0; y < rh; y++)
        {
            float run = 0f;
            int row = y * stride, o = y * rw;
            for (int x = 0; x < rw; x++)
            {
                run += acc[row + x];
                float v = MathF.Abs(run);
                if (evenOdd)
                {
                    v %= 2f;
                    if (v > 1f) v = 2f - v;
                }
                else if (v > 1f) v = 1f;
                alpha[o + x] = (byte)(v * 255f + 0.5f);
            }
        }
        return new CoverageMask(alpha, rw, rh, x0, y0);
    }

    // One edge into the accumulation buffer. Rows above/below the window are trimmed; the parts left of the window are replaced by a straight edge on its left
    // border (they still cover everything to their right), the parts right of it by one on the right border (stride has two spare columns for that).
    private static void AddEdge(float[] acc, int stride, int rw, int rh, double ax, double ay, double bx, double by)
    {
        if (ay == by) return;
        float dir = 1f;
        if (ay > by)
        {
            (ax, bx) = (bx, ax);
            (ay, by) = (by, ay);
            dir = -1f;
        }
        if (by <= 0 || ay >= rh) return;
        double dxdy = (bx - ax) / (by - ay);
        if (ay < 0) { ax -= ay * dxdy; ay = 0; }
        if (by > rh) { bx -= (by - rh) * dxdy; by = rh; }

        if (Math.Min(ax, bx) >= 0 && Math.Max(ax, bx) <= rw)
        {
            Line(acc, stride, ax, ay, bx, by, dir);
            return;
        }

        // Cut where the edge crosses the left and right borders, then handle each piece.
        Span<double> cuts = stackalloc double[4];
        int nc = 0;
        cuts[nc++] = ay;
        if (dxdy != 0)
        {
            double ya = ay + (0 - ax) / dxdy, yb = ay + (rw - ax) / dxdy;
            if (ya > yb) (ya, yb) = (yb, ya);
            if (ya > ay && ya < by) cuts[nc++] = ya;
            if (yb > ay && yb < by) cuts[nc++] = yb;
        }
        cuts[nc++] = by;
        for (int i = 0; i + 1 < nc; i++)
        {
            double ys = cuts[i], ye = cuts[i + 1];
            if (ye <= ys) continue;
            double xs = ax + dxdy * (ys - ay), xe = ax + dxdy * (ye - ay);
            double xm = 0.5 * (xs + xe);
            if (xm <= 0) Line(acc, stride, 0, ys, 0, ye, dir);
            else if (xm >= rw) Line(acc, stride, rw, ys, rw, ye, dir);
            else Line(acc, stride, Math.Clamp(xs, 0, rw), ys, Math.Clamp(xe, 0, rw), ye, dir);
        }
    }

    // The exact-area core: an edge from (x0,y0) down to (x1,y1) (y0 < y1, all inside the window). For each row it crosses, the signed area it leaves to the
    // RIGHT of itself is added pixel by pixel; the running sum along the row turns those steps into coverage.
    private static void Line(float[] a, int stride, double x0, double y0, double x1, double y1, float dir)
    {
        double dxdy = (x1 - x0) / (y1 - y0);
        double x = x0;
        int yStart = (int)y0;
        int yEnd = (int)Math.Ceiling(y1);
        for (int y = yStart; y < yEnd; y++)
        {
            int line = y * stride;
            double dy = Math.Min(y + 1, y1) - Math.Max(y, y0);
            double xnext = Math.Clamp(x + dxdy * dy, 0, stride - 2); // float noise must not step outside the window
            float d = (float)(dy * dir);
            double xa = Math.Min(x, xnext), xb = Math.Max(x, xnext);
            double xaFloor = Math.Floor(xa);
            int xai = (int)xaFloor;
            double xbCeil = Math.Ceiling(xb);
            int xbi = (int)xbCeil;
            if (xbi <= xai + 1)
            {
                // inside one pixel column: the edge's mean x says how the row's area splits between this pixel and the next
                float xmf = (float)(0.5 * (x + xnext) - xaFloor);
                a[line + xai] += d - d * xmf;
                a[line + xai + 1] += d * xmf;
            }
            else
            {
                // across several columns: a triangle in the first, a triangle in the last, and a constant strip between
                double s = 1.0 / (xb - xa);
                double xaf = xa - xaFloor;
                float a0 = (float)(0.5 * s * (1 - xaf) * (1 - xaf));
                double xbf = xb - xbCeil + 1;
                float am = (float)(0.5 * s * xbf * xbf);
                a[line + xai] += d * a0;
                if (xbi == xai + 2)
                {
                    a[line + xai + 1] += d * (1f - a0 - am);
                }
                else
                {
                    float a1 = (float)(s * (1.5 - xaf));
                    a[line + xai + 1] += d * (a1 - a0);
                    for (int xi = xai + 2; xi < xbi - 1; xi++) a[line + xi] += d * (float)s;
                    float a2 = a1 + (xbi - xai - 3) * (float)s;
                    a[line + xbi - 1] += d * (1f - a2 - am);
                }
                a[line + xbi] += d * am;
            }
            x = xnext;
        }
    }

    // ------------------------------------------------------------------------------------------------ stroke outline

    // Cuts the stroke of one polyline into closed outlines (in path space) whose nonzero fill is the stroke.
    // An open line is ONE outline: the left side forward, the end cap, the right side back, the start cap. A closed line is two (outer ring and inner ring).
    // On the inside of a corner the outline goes to the centre point and back out (as Skia does), which keeps the winding the same all through the line.
    private sealed class StrokeBuilder
    {
        private const double Dup = 1e-9;
        private readonly double hw;
        private readonly LineCap cap;
        private readonly LineJoin join;
        private readonly double miterLimit, dTheta;

        public StrokeBuilder(double halfWidth, LineCap cap, LineJoin join, double miterLimit, double dTheta)
        {
            hw = halfWidth; this.cap = cap; this.join = join; this.miterLimit = miterLimit; this.dTheta = dTheta;
        }

        public void Add(Polyline poly, List<PointD[]> output)
        {
            var q = new List<PointD>(poly.Points.Count);
            foreach (var pt in poly.Points)
                if (q.Count == 0 || Dist(q[^1], pt) > Dup) q.Add(pt);
            bool closed = poly.Closed;
            if (closed && q.Count > 1 && Dist(q[0], q[^1]) <= Dup) q.RemoveAt(q.Count - 1);

            if (q.Count == 1)
            {
                if (cap == LineCap.Round && (closed || poly.Points.Count > 1)) output.Add(Circle(q[0]));
                return;
            }
            if (q.Count < 2) return;
            if (closed && q.Count < 3) closed = false; // a "closed" pair is the same line out and back

            var back = new List<PointD>(q);
            back.Reverse();
            if (closed)
            {
                output.Add(Chain(q, true).ToArray());
                output.Add(Chain(back, true).ToArray());
                return;
            }

            var outline = Chain(q, false);
            Vec endNormal = Normal(q[^2], q[^1]);
            Cap(outline, q[^1], endNormal);
            outline.AddRange(Chain(back, false));
            Vec startNormal = Normal(back[^2], back[^1]);
            Cap(outline, back[^1], startNormal);
            output.Add(outline.ToArray());
        }

        // Which way is "left" of a step: the step turned a quarter turn the positive way.
        private readonly record struct Vec(double X, double Y);

        private static double Dist(PointD a, PointD b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static Vec Dir(PointD a, PointD b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
            return new Vec(dx / l, dy / l);
        }

        private static Vec Normal(PointD a, PointD b)
        {
            var d = Dir(a, b);
            return new Vec(-d.Y, d.X);
        }

        private static Vec Rotate(Vec v, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return new Vec(v.X * c - v.Y * s, v.X * s + v.Y * c);
        }

        private PointD At(PointD p, Vec n) => new(p.X + n.X * hw, p.Y + n.Y * hw);

        // The left-hand offset of a polyline, with a join at each corner.
        private List<PointD> Chain(List<PointD> pts, bool closed)
        {
            int n = pts.Count;
            var res = new List<PointD>(n * 2);
            if (!closed)
            {
                Vec nPrev = Normal(pts[0], pts[1]);
                res.Add(At(pts[0], nPrev));
                for (int i = 1; i < n - 1; i++)
                {
                    Vec nNext = Normal(pts[i], pts[i + 1]);
                    Join(res, pts[i], Dir(pts[i - 1], pts[i]), Dir(pts[i], pts[i + 1]), nPrev, nNext, Dist(pts[i - 1], pts[i]), Dist(pts[i], pts[i + 1]));
                    nPrev = nNext;
                }
                res.Add(At(pts[n - 1], nPrev));
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    var before = pts[(i + n - 1) % n];
                    var here = pts[i];
                    var after = pts[(i + 1) % n];
                    Join(res, here, Dir(before, here), Dir(here, after), Normal(before, here), Normal(here, after), Dist(before, here), Dist(here, after));
                }
            }
            return res;
        }

        private void Join(List<PointD> res, PointD p, Vec dA, Vec dB, Vec nA, Vec nB, double lenA, double lenB)
        {
            double cross = dA.X * dB.Y - dA.Y * dB.X, dot = dA.X * dB.X + dA.Y * dB.Y;
            var a = At(p, nA);
            if (Math.Abs(cross) < 1e-9 && dot > 0) { res.Add(a); return; }
            var b = At(p, nB);
            if (cross > 0)
            {
                // The left side is the inside of the corner. The two offset lines cross at the point hw / cos(half turn) out along the bisector, hw * tan(half turn)
                // back from the corner on each segment. When both segments are twice that long, that crossing is the exact inside edge: use it (no overlap at all).
                double tanHalf = cross / (1 + dot);
                if (1 + dot > 1e-9 && lenA >= 2 * hw * tanHalf && lenB >= 2 * hw * tanHalf)
                {
                    double k = 1.0 / (1 + dot);
                    res.Add(new PointD(p.X + (nA.X + nB.X) * hw * k, p.Y + (nA.Y + nB.Y) * hw * k));
                    return;
                }
                // Short segments (or a sharp turn): go to the corner point and back out, as Skia does; the winding stays the same all through the line.
                res.Add(a);
                res.Add(p);
                res.Add(b);
                return;
            }
            res.Add(a);
            if (join == LineJoin.Round)
            {
                double delta = Math.Abs(cross) < 1e-9 ? -Math.PI : Math.Atan2(cross, dot);
                int steps = (int)Math.Ceiling(Math.Abs(delta) / dTheta);
                for (int k = 1; k < steps; k++) res.Add(At(p, Rotate(nA, delta * k / steps)));
            }
            else
            {
                double cosHalf = Math.Sqrt(Math.Max(0, (1 + dot) / 2));
                if (cosHalf > 1e-9 && 1.0 / cosHalf <= miterLimit)
                {
                    double k = 1.0 / (1 + dot);
                    res.Add(new PointD(p.X + (nA.X + nB.X) * hw * k, p.Y + (nA.Y + nB.Y) * hw * k));
                }
            }
            res.Add(b);
        }

        // The points of a cap strictly between its two ends, from the offset point "from" round to the opposite one (half a turn, clockwise).
        private void Cap(List<PointD> res, PointD p, Vec from)
        {
            if (cap != LineCap.Round) return;
            int steps = (int)Math.Ceiling(Math.PI / dTheta);
            for (int k = 1; k < steps; k++) res.Add(At(p, Rotate(from, -Math.PI * k / steps)));
        }

        private PointD[] Circle(PointD c)
        {
            int steps = Math.Max(8, (int)Math.Ceiling(2 * Math.PI / dTheta));
            var pts = new PointD[steps];
            for (int i = 0; i < steps; i++) pts[i] = At(c, Rotate(new Vec(1, 0), 2 * Math.PI * i / steps));
            return pts;
        }
    }
}
