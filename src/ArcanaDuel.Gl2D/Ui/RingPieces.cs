using System;
using System.Collections.Generic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The small shared pieces of <see cref="SignArt"/>, <see cref="RingLayer"/> and <see cref="SigilDisc"/> that the toolkit has no twin of yet:
/// the unsteady hand's ellipse (WPF <c>DoodlePart.Wobbly</c>), the polygon cut (WPF clips to a geometry, the toolkit clips to a rectangle only),
/// a dashed ellipse (the toolkit's <see cref="Pen"/> has no dash) and a closed polygon.
/// </summary>
internal static class RingPieces
{
    // ------------------------------------------------------------------ the unsteady ellipse

    /// <summary>An ellipse drawn by a hand that is not quite steady (72 points). The same seed always wobbles the same way. As WPF <c>DoodlePart.Wobbly</c>.</summary>
    public static Geometry Wobbly(Point c, double rx, double ry, double seed, double amount = 0.008)
    {
        const int n = 72;
        var g = new PathGeometry();
        for (int i = 0; i < n; i++)
        {
            double a = i * 2 * Math.PI / n;
            double k = 1 + amount * (Math.Sin(3 * a + seed) + 0.7 * Math.Sin(5 * a + seed * 2.3) + 0.5 * Math.Sin(11 * a + seed * 4.1));
            double x = c.X + rx * k * Math.Cos(a), y = c.Y + ry * k * Math.Sin(a);
            if (i == 0) g.MoveTo(x, y); else g.LineTo(x, y);
        }
        g.Close();
        return new Geometry(g);
    }

    /// <summary>A closed polygon of straight sides.</summary>
    public static Geometry Polygon(IReadOnlyList<PointD> points)
    {
        var g = new PathGeometry();
        for (int i = 0; i < points.Count; i++)
        {
            if (i == 0) g.MoveTo(points[i].X, points[i].Y); else g.LineTo(points[i].X, points[i].Y);
        }
        g.Close();
        return new Geometry(g);
    }

    /// <summary>A circle round the origin as a path (the toolkit's <c>DrawEllipse</c> with a pen builds a new path each time it is called; this one is kept).</summary>
    public static Geometry Circle(double r)
    {
        var g = new PathGeometry();
        g.MoveTo(-r, 0).ArcTo(r, r, 0, false, true, r, 0).ArcTo(r, r, 0, false, true, -r, 0).Close();
        return new Geometry(g);
    }

    // ------------------------------------------------------------------ polygon cut

    /// <summary>
    /// The part of <paramref name="subject"/> (any polygon) that lies inside <paramref name="clip"/> (a CONVEX polygon, either way round): Sutherland-Hodgman.
    /// A concave subject may come out with hair-thin bridges along the clip's edge (zero area, so they paint nothing). Empty when nothing is left.
    /// </summary>
    public static List<PointD> ClipConvex(IReadOnlyList<PointD> subject, IReadOnlyList<PointD> clip)
    {
        double area = 0;
        for (int i = 0; i < clip.Count; i++)
        {
            var a = clip[i];
            var b = clip[(i + 1) % clip.Count];
            area += a.X * b.Y - b.X * a.Y;
        }
        double sign = area >= 0 ? 1 : -1;
        var output = new List<PointD>(subject);
        for (int e = 0; e < clip.Count && output.Count > 0; e++)
        {
            var a = clip[e];
            var b = clip[(e + 1) % clip.Count];
            double Side(PointD p) => sign * ((b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X));
            var input = output;
            output = new List<PointD>(input.Count + 4);
            for (int i = 0; i < input.Count; i++)
            {
                var cur = input[i];
                var prev = input[(i + input.Count - 1) % input.Count];
                double sc = Side(cur), sp = Side(prev);
                if (sc >= 0)
                {
                    if (sp < 0) output.Add(Cross(prev, cur, sp, sc));
                    output.Add(cur);
                }
                else if (sp >= 0) output.Add(Cross(prev, cur, sp, sc));
            }
        }
        return output;
    }

    private static PointD Cross(PointD p, PointD q, double sp, double sq)
    {
        double t = sp / (sp - sq);
        return new PointD(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t);
    }

    /// <summary>The corners of every closed piece of a geometry, curves cut into short straight sides.</summary>
    public static List<List<PointD>> Corners(Geometry g, double tolerance = 0.03)
    {
        var all = new List<List<PointD>>();
        foreach (var poly in g.Path.Flatten(tolerance, Matrix2D.Identity))
        {
            var pts = new List<PointD>(poly.Points);
            if (pts.Count > 1 && pts[0] == pts[^1]) pts.RemoveAt(pts.Count - 1);
            if (pts.Count >= 3) all.Add(pts);
        }
        return all;
    }

    // ------------------------------------------------------------------ dashed ellipse

    /// <summary>
    /// The outline of an ellipse as separate dashes: <paramref name="on"/> long, then <paramref name="off"/> of gap, walked along the true length of the
    /// outline from its right-hand point, clockwise on screen. One path of many pieces, to be stroked with a flat-capped pen (a WPF dashed ellipse).
    /// </summary>
    public static Geometry DashedEllipse(Point c, double rx, double ry, double on, double off)
    {
        const int steps = 720;
        var pts = new (double X, double Y, double Along)[steps + 1];
        double len = 0;
        for (int i = 0; i <= steps; i++)
        {
            double a = i * 2 * Math.PI / steps;
            double x = c.X + rx * Math.Cos(a), y = c.Y + ry * Math.Sin(a);
            if (i > 0) len += Math.Sqrt((x - pts[i - 1].X) * (x - pts[i - 1].X) + (y - pts[i - 1].Y) * (y - pts[i - 1].Y));
            pts[i] = (x, y, len);
        }
        var g = new PathGeometry();
        double period = on + off;
        (double X, double Y) At(double d)
        {
            int lo = 0, hi = steps;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (pts[mid].Along <= d) lo = mid; else hi = mid; }
            double span = pts[hi].Along - pts[lo].Along, f = span > 1e-9 ? (d - pts[lo].Along) / span : 0;
            return (pts[lo].X + (pts[hi].X - pts[lo].X) * f, pts[lo].Y + (pts[hi].Y - pts[lo].Y) * f);
        }
        for (double start = 0; start < len; start += period)
        {
            double end = Math.Min(start + on, len);
            var (x0, y0) = At(start);
            g.MoveTo(x0, y0);
            // Follow the outline's own corners between the two ends of the dash, so a dash round a bend does not cut across it.
            for (int i = 1; i < steps; i++)
                if (pts[i].Along > start && pts[i].Along < end) g.LineTo(pts[i].X, pts[i].Y);
            var (x1, y1) = At(end);
            g.LineTo(x1, y1);
        }
        return new Geometry(g);
    }

}
