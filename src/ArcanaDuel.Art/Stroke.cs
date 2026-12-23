using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Art;

/// <summary>One stroke of a drawing as the unsteady hand draws it: its lines as points a short step apart, in the units it is painted in.</summary>
internal sealed class Stroke
{
    /// <summary>One line of the stroke. A closed one ends where it began.</summary>
    internal readonly record struct Track(PointD[] Points, bool Closed);

    /// <summary>A point every so many units of the shape, never more than this many.</summary>
    private const double Step = 1.3;
    private const int Most = 260;

    public required ArtPart Part { get; init; }
    public required double Width { get; init; }
    public required IReadOnlyList<Track> Tracks { get; init; }
    public double X0, Y0, X1, Y1;

    /// <summary>The smaller side of its box: a small stroke gets less shading.</summary>
    public double Least => Math.Min(X1 - X0, Y1 - Y0);

    /// <summary>The strokes of a drawing. <paramref name="jitter"/> = how far the hand strays.</summary>
    public static List<Stroke> All(IReadOnlyList<ArtPart> parts, Matrix2D paint, double jitter, double seed)
    {
        var all = new List<Stroke>(parts.Count);
        double grow = MatrixMath.LengthScale(paint);
        for (int k = 0; k < parts.Count; k++)
        {
            var part = parts[k];
            var m = part.Place * paint;
            double big = MatrixMath.LengthScale(m), j = part.Eye ? 0 : jitter, x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9;
            var tracks = new List<Track>();
            int q = 0;
            foreach (var line in PathGeometry.Parse(part.Path).Flatten(0.03, Matrix2D.Identity))
            {
                if (Even(line) is not { } even) continue;
                var (points, step) = even;
                double s = seed + k * 3.1 + q;
                for (int i = 0; i < points.Length; i++)
                {
                    var p = MatrixMath.Apply(m, points[i]);
                    if (j > 0)
                    {
                        // A closed line has to meet its own start again.
                        double u = i * step * big / 11, e = line.Closed ? Math.Min(1, Math.Min(i, points.Length - 1 - i) / 4.0) : 1;
                        p = new PointD(p.X + j * e * Shaky.Wave(u, s), p.Y + j * e * Shaky.Wave(u + 40, s));
                    }
                    points[i] = p;
                    x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y);
                }
                tracks.Add(new Track(points, line.Closed));
                q++;
            }
            if (tracks.Count > 0) all.Add(new Stroke { Part = part, Width = part.Width * grow, Tracks = tracks, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 });
        }
        return all;
    }

    /// <summary>The line cut into equal steps; null when it has no length.</summary>
    private static (PointD[] Points, double Step)? Even(Polyline line)
    {
        var p = line.Points;
        int n = p.Count + (line.Closed ? 1 : 0);
        PointD At(int i) => p[i % p.Count];
        double length = 0;
        for (int i = 1; i < n; i++) length += Far(At(i - 1), At(i));
        if (length < 0.01) return null;

        int steps = (int)Math.Clamp(Math.Ceiling(length / Step), 3, Most);
        var points = new PointD[steps + 1];
        points[0] = At(0);
        points[steps] = At(n - 1);
        int at = 1;
        double behind = 0, here = Far(At(0), At(1));
        for (int i = 1; i < steps; i++)
        {
            double want = length * i / steps;
            while (behind + here < want && at < n - 1) { behind += here; at++; here = Far(At(at - 1), At(at)); }
            double t = here > 0 ? Math.Clamp((want - behind) / here, 0, 1) : 0;
            PointD a = At(at - 1), b = At(at);
            points[i] = new PointD(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }
        return (points, length / steps);
    }

    private static double Far(PointD a, PointD b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
