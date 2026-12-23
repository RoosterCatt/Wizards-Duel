using System.Globalization;

namespace ArcanaDuel.Render.Draw2D;

/// <summary>A point in double precision (path coordinates are kept in double so tiny parts of big letters do not drift).</summary>
public readonly record struct PointD(double X, double Y);

/// <summary>What one segment of a subpath is: a straight line, a quadratic Bezier or a cubic Bezier.</summary>
public enum SegmentKind { Line, Quad, Cubic }

/// <summary>
/// One segment of a subpath. It runs from the end of the one before (or the subpath start) to <see cref="End"/>.
/// <see cref="C1"/> is the control of a Quad and the first control of a Cubic; <see cref="C2"/> is the second control of a Cubic.
/// Both are unused (default) for a Line.
/// </summary>
public readonly record struct PathSegment(SegmentKind Kind, PointD C1, PointD C2, PointD End);

/// <summary>A start point and the segments that follow it. <see cref="Closed"/> after a Z: a straight line back to <see cref="Start"/> is implied.</summary>
public sealed class SubPath
{
    public PointD Start;
    public readonly List<PathSegment> Segments = new();
    public bool Closed;
}

/// <summary>A flattened subpath: straight points only. When <see cref="Closed"/>, the last point joins the first.</summary>
public sealed class Polyline
{
    public readonly List<PointD> Points = new();
    public bool Closed;
}

/// <summary>
/// A path: a list of subpaths of lines, quadratic and cubic Beziers. Build it with <see cref="MoveTo"/>, <see cref="LineTo"/>,
/// <see cref="QuadTo"/>, <see cref="CubicTo"/>, <see cref="ArcTo"/>, <see cref="Close"/>, or read the WPF path mini-language with <see cref="Parse"/>.
/// Coordinates are in whatever space the caller uses; a <see cref="Matrix2D"/> moves them to pixels at <see cref="Flatten"/> / raster time.
/// </summary>
public sealed class PathGeometry
{
    private readonly List<SubPath> subPaths = new();
    private PointD current;
    private PointD figureStart;

    public IReadOnlyList<SubPath> SubPaths => subPaths;

    /// <summary>Where the pen is now (after Z: where the figure began).</summary>
    public PointD Current => current;

    public bool IsEmpty => subPaths.Count == 0;

    public PathGeometry MoveTo(double x, double y)
    {
        var last = subPaths.Count > 0 ? subPaths[^1] : null;
        if (last is { Closed: false, Segments.Count: 0 })
            last.Start = new PointD(x, y); // a lone M followed by another M: the first one drew nothing
        else
            subPaths.Add(new SubPath { Start = new PointD(x, y) });
        current = figureStart = new PointD(x, y);
        return this;
    }

    public PathGeometry LineTo(double x, double y)
    {
        Open().Segments.Add(new PathSegment(SegmentKind.Line, default, default, new PointD(x, y)));
        current = new PointD(x, y);
        return this;
    }

    public PathGeometry QuadTo(double cx, double cy, double x, double y)
    {
        Open().Segments.Add(new PathSegment(SegmentKind.Quad, new PointD(cx, cy), default, new PointD(x, y)));
        current = new PointD(x, y);
        return this;
    }

    public PathGeometry CubicTo(double c1x, double c1y, double c2x, double c2y, double x, double y)
    {
        Open().Segments.Add(new PathSegment(SegmentKind.Cubic, new PointD(c1x, c1y), new PointD(c2x, c2y), new PointD(x, y)));
        current = new PointD(x, y);
        return this;
    }

    public PathGeometry Close()
    {
        if (subPaths.Count == 0) return this;
        subPaths[^1].Closed = true;
        current = figureStart;
        return this;
    }

    /// <summary>
    /// An elliptical arc from the current point to (x, y), as the SVG / WPF "A" command: radii, x-axis rotation in degrees,
    /// large-arc flag, sweep flag (true = clockwise on screen, y down). Becomes cubic Beziers of at most a quarter turn each.
    /// </summary>
    public PathGeometry ArcTo(double rx, double ry, double rotationDegrees, bool largeArc, bool sweepClockwise, double x, double y)
    {
        if (subPaths.Count == 0) MoveTo(0, 0);
        double x1 = current.X, y1 = current.Y;
        if (x1 == x && y1 == y) return this;
        rx = Math.Abs(rx); ry = Math.Abs(ry);
        if (rx == 0 || ry == 0) return LineTo(x, y);

        double phi = rotationDegrees * Math.PI / 180.0, cos = Math.Cos(phi), sin = Math.Sin(phi);
        double dx2 = (x1 - x) / 2, dy2 = (y1 - y) / 2;
        double x1p = cos * dx2 + sin * dy2, y1p = -sin * dx2 + cos * dy2;
        double lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
        if (lambda > 1) { double k = Math.Sqrt(lambda); rx *= k; ry *= k; }

        double rx2 = rx * rx, ry2 = ry * ry;
        double den = rx2 * y1p * y1p + ry2 * x1p * x1p;
        double coef = den == 0 ? 0 : Math.Sqrt(Math.Max(0, (rx2 * ry2 - den) / den));
        if (largeArc == sweepClockwise) coef = -coef;
        double cxp = coef * (rx * y1p / ry), cyp = coef * -(ry * x1p / rx);
        double cx = cos * cxp - sin * cyp + (x1 + x) / 2, cy = sin * cxp + cos * cyp + (y1 + y) / 2;

        double ux = (x1p - cxp) / rx, uy = (y1p - cyp) / ry;
        double vx = (-x1p - cxp) / rx, vy = (-y1p - cyp) / ry;
        double theta1 = Math.Atan2(uy, ux);
        double dtheta = Math.Atan2(vy, vx) - theta1;
        if (!sweepClockwise && dtheta > 0) dtheta -= 2 * Math.PI;
        else if (sweepClockwise && dtheta < 0) dtheta += 2 * Math.PI;

        int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(dtheta) / (Math.PI / 2) - 1e-9));
        double delta = dtheta / n, t = 4.0 / 3.0 * Math.Tan(delta / 4);
        for (int i = 0; i < n; i++)
        {
            double a = theta1 + i * delta, b = a + delta;
            double ca = Math.Cos(a), sa = Math.Sin(a), cb = Math.Cos(b), sb = Math.Sin(b);
            PointD Map(double ex, double ey) => new(cx + rx * cos * ex - ry * sin * ey, cy + rx * sin * ex + ry * cos * ey);
            var c1 = Map(ca - t * sa, sa + t * ca);
            var c2 = Map(cb + t * sb, sb - t * cb);
            var end = i == n - 1 ? new PointD(x, y) : Map(cb, sb);
            CubicTo(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y);
        }
        return this;
    }

    // After a Z the next drawing command starts a new figure at the figure's start (as WPF and SVG do).
    private SubPath Open()
    {
        if (subPaths.Count == 0) MoveTo(0, 0);
        else if (subPaths[^1].Closed)
        {
            subPaths.Add(new SubPath { Start = figureStart });
            current = figureStart;
        }
        return subPaths[^1];
    }

    // ------------------------------------------------------------------------------------------------ flatten

    /// <summary>
    /// The path as straight pieces in the transformed space: every control point goes through <paramref name="transform"/>, then every curve is cut into
    /// equal steps in t so that it strays from the true curve by no more than <paramref name="tolerance"/> (in that same space).
    /// A subpath of a single M gives nothing, unless it was closed (a closed point can still get a round dot when stroked).
    /// </summary>
    public List<Polyline> Flatten(double tolerance, Matrix2D transform)
    {
        if (!(tolerance > 1e-6)) tolerance = 1e-6;
        var result = new List<Polyline>(subPaths.Count);
        foreach (var sp in subPaths)
        {
            if (sp.Segments.Count == 0 && !sp.Closed) continue;
            var poly = new Polyline { Closed = sp.Closed };
            var pts = poly.Points;
            var p0 = MatrixMath.Apply(transform, sp.Start);
            pts.Add(p0);
            foreach (var seg in sp.Segments)
            {
                var end = MatrixMath.Apply(transform, seg.End);
                switch (seg.Kind)
                {
                    case SegmentKind.Line:
                        pts.Add(end);
                        break;
                    case SegmentKind.Quad:
                    {
                        var c = MatrixMath.Apply(transform, seg.C1);
                        double ddx = p0.X - 2 * c.X + end.X, ddy = p0.Y - 2 * c.Y + end.Y;
                        int n = StepsFor(0.25 * Math.Sqrt(ddx * ddx + ddy * ddy), tolerance);
                        for (int i = 1; i < n; i++)
                        {
                            double t = (double)i / n, u = 1 - t;
                            pts.Add(new PointD(u * u * p0.X + 2 * u * t * c.X + t * t * end.X, u * u * p0.Y + 2 * u * t * c.Y + t * t * end.Y));
                        }
                        pts.Add(end);
                        break;
                    }
                    default:
                    {
                        var c1 = MatrixMath.Apply(transform, seg.C1);
                        var c2 = MatrixMath.Apply(transform, seg.C2);
                        double d1x = p0.X - 2 * c1.X + c2.X, d1y = p0.Y - 2 * c1.Y + c2.Y;
                        double d2x = c1.X - 2 * c2.X + end.X, d2y = c1.Y - 2 * c2.Y + end.Y;
                        double m = Math.Max(Math.Sqrt(d1x * d1x + d1y * d1y), Math.Sqrt(d2x * d2x + d2y * d2y));
                        int n = StepsFor(0.75 * m, tolerance);
                        for (int i = 1; i < n; i++)
                        {
                            double t = (double)i / n, u = 1 - t;
                            double b0 = u * u * u, b1 = 3 * u * u * t, b2 = 3 * u * t * t, b3 = t * t * t;
                            pts.Add(new PointD(b0 * p0.X + b1 * c1.X + b2 * c2.X + b3 * end.X, b0 * p0.Y + b1 * c1.Y + b2 * c2.Y + b3 * end.Y));
                        }
                        pts.Add(end);
                        break;
                    }
                }
                p0 = end;
            }
            result.Add(poly);
        }
        return result;
    }

    // A curve cut into n equal steps in t strays by at most (second-difference bound) / n^2, so n = sqrt(bound / tolerance).
    private static int StepsFor(double bound, double tolerance)
    {
        if (!(bound > tolerance)) return 1;
        return Math.Min(400, (int)Math.Ceiling(Math.Sqrt(bound / tolerance)));
    }

    /// <summary>The box round the path after <paramref name="transform"/> (curves flattened to 0.05; an empty path gives a zero rectangle).</summary>
    public RectF Bounds(Matrix2D transform)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var poly in Flatten(0.05, transform))
            foreach (var p in poly.Points)
            {
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
        if (minX > maxX) return new RectF(0, 0, 0, 0);
        return new RectF((float)minX, (float)minY, (float)(maxX - minX), (float)(maxY - minY));
    }

    // ------------------------------------------------------------------------------------------------ parse

    /// <summary>
    /// Reads the WPF <c>Geometry.Parse</c> path mini-language: M m L l H h V v C c Q q S s T t A a Z z. Numbers may be packed ("M.9 10 L3 .9", "1.5.5", "-.5"),
    /// separated by spaces or commas; a command with more numbers than it needs repeats (after M the repeat is L); lowercase is relative;
    /// S and T reflect the previous control point; A is an ellipse arc (flags may be packed "a1 1 0 011 1"). Always the invariant culture.
    /// </summary>
    /// <exception cref="FormatException">The text is not a path.</exception>
    public static PathGeometry Parse(string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var g = new PathGeometry();
        int pos = 0;
        char cmd = ' ';
        // What the previous command left for S / T to reflect: 'C' (cubic second control), 'Q' (quad control), or ' ' (nothing).
        char prev = ' ';
        double rx = 0, ry = 0; // reflected control point

        while (true)
        {
            SkipSeparators(data, ref pos);
            if (pos >= data.Length) break;
            char c = data[pos];
            if (char.IsLetter(c))
            {
                cmd = c;
                pos++;
            }
            else if (IsNumberStart(c))
            {
                if (cmd == ' ' || cmd == 'Z' || cmd == 'z') throw new FormatException($"A number with no command to use it at {pos} in \"{data}\".");
                if (cmd == 'M') cmd = 'L';
                else if (cmd == 'm') cmd = 'l';
            }
            else throw new FormatException($"Unexpected '{c}' at {pos} in \"{data}\".");

            bool rel = char.IsLower(cmd);
            double cx = g.current.X, cy = g.current.Y;
            double ox = rel ? cx : 0, oy = rel ? cy : 0;
            char next = ' ';
            switch (char.ToUpperInvariant(cmd))
            {
                case 'M':
                {
                    double x = Num(data, ref pos) + ox, y = Num(data, ref pos) + oy;
                    g.MoveTo(x, y);
                    break;
                }
                case 'L':
                {
                    double x = Num(data, ref pos) + ox, y = Num(data, ref pos) + oy;
                    g.LineTo(x, y);
                    break;
                }
                case 'H':
                    g.LineTo(Num(data, ref pos) + ox, cy);
                    break;
                case 'V':
                    g.LineTo(cx, Num(data, ref pos) + oy);
                    break;
                case 'C':
                {
                    double x1 = Num(data, ref pos) + ox, y1 = Num(data, ref pos) + oy;
                    double x2 = Num(data, ref pos) + ox, y2 = Num(data, ref pos) + oy;
                    double x = Num(data, ref pos) + ox, y = Num(data, ref pos) + oy;
                    g.CubicTo(x1, y1, x2, y2, x, y);
                    rx = x2; ry = y2; next = 'C';
                    break;
                }
                case 'S':
                {
                    double x1 = cx, y1 = cy;
                    if (prev == 'C') { x1 = 2 * cx - rx; y1 = 2 * cy - ry; }
                    double x2 = Num(data, ref pos) + ox, y2 = Num(data, ref pos) + oy;
                    double x = Num(data, ref pos) + ox, y = Num(data, ref pos) + oy;
                    g.CubicTo(x1, y1, x2, y2, x, y);
                    rx = x2; ry = y2; next = 'C';
                    break;
                }
                case 'Q':
                {
                    double x1 = Num(data, ref pos) + ox, y1 = Num(data, ref pos) + oy;
                    double x = Num(data, ref pos) + ox, y = Num(data, ref pos) + oy;
                    g.QuadTo(x1, y1, x, y);
                    rx = x1; ry = y1; next = 'Q';
                    break;
                }
                case 'T':
                {
                    double x1 = cx, y1 = cy;
                    if (prev == 'Q') { x1 = 2 * cx - rx; y1 = 2 * cy - ry; }
                    double x = Num(data, ref pos) + ox, y = Num(data, ref pos) + oy;
                    g.QuadTo(x1, y1, x, y);
                    rx = x1; ry = y1; next = 'Q';
                    break;
                }
                case 'A':
                {
                    double arx = Num(data, ref pos), ary = Num(data, ref pos), rot = Num(data, ref pos);
                    bool large = Flag(data, ref pos), sweep = Flag(data, ref pos);
                    double x = Num(data, ref pos) + ox, y = Num(data, ref pos) + oy;
                    g.ArcTo(arx, ary, rot, large, sweep, x, y);
                    break;
                }
                case 'Z':
                    g.Close();
                    break;
                default:
                    throw new FormatException($"Unknown command '{cmd}' at {pos - 1} in \"{data}\".");
            }
            prev = next;
        }
        return g;
    }

    private static void SkipSeparators(string s, ref int pos)
    {
        while (pos < s.Length && (char.IsWhiteSpace(s[pos]) || s[pos] == ',')) pos++;
    }

    private static bool IsNumberStart(char c) => (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '+';

    private static bool Flag(string s, ref int pos)
    {
        SkipSeparators(s, ref pos);
        if (pos < s.Length && (s[pos] == '0' || s[pos] == '1')) return s[pos++] == '1';
        throw new FormatException($"Expected an arc flag 0 or 1 at {pos} in \"{s}\".");
    }

    private static double Num(string s, ref int pos)
    {
        SkipSeparators(s, ref pos);
        int start = pos;
        if (pos < s.Length && (s[pos] == '-' || s[pos] == '+')) pos++;
        int digits = 0;
        while (pos < s.Length && s[pos] >= '0' && s[pos] <= '9') { pos++; digits++; }
        if (pos < s.Length && s[pos] == '.')
        {
            pos++;
            while (pos < s.Length && s[pos] >= '0' && s[pos] <= '9') { pos++; digits++; }
        }
        if (digits == 0) throw new FormatException($"Expected a number at {start} in \"{s}\".");
        if (pos < s.Length && (s[pos] == 'e' || s[pos] == 'E'))
        {
            int save = pos++;
            if (pos < s.Length && (s[pos] == '-' || s[pos] == '+')) pos++;
            int ed = 0;
            while (pos < s.Length && s[pos] >= '0' && s[pos] <= '9') { pos++; ed++; }
            if (ed == 0) pos = save;
        }
        return double.Parse(s.AsSpan(start, pos - start), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}

/// <summary>The only place Draw2D's double-precision geometry reads the fields of <see cref="Matrix2D"/>.</summary>
internal static class MatrixMath
{
    public static PointD Apply(Matrix2D m, PointD p)
        => new(p.X * m.M11 + p.Y * m.M21 + m.Dx, p.X * m.M12 + p.Y * m.M22 + m.Dy);

    /// <summary>How much the transform scales lengths on average: the square root of the area factor.</summary>
    public static double LengthScale(Matrix2D m) => Math.Sqrt(Math.Abs((double)m.M11 * m.M22 - (double)m.M12 * m.M21));
}
