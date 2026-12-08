using System.Text.RegularExpressions;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Tests.Draw2D;

/// <summary>The path mini-language reader, against the strings the 2D game really uses (Letters.cs, doodles.txt) and hand-worked values.</summary>
public class PathParseTests
{
    private static List<Polyline> Flat(PathGeometry g) => g.Flatten(0.01, Matrix2D.Identity);

    private static void Pt(PointD p, double x, double y, double eps = 1e-9)
    {
        Assert.True(Math.Abs(p.X - x) <= eps && Math.Abs(p.Y - y) <= eps, $"expected ({x}, {y}) but got ({p.X}, {p.Y})");
    }

    private static string RepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ArcanaDuel.slnx"))) dir = dir.Parent;
        Assert.True(dir != null, "ArcanaDuel.slnx not found above the test output folder");
        return Path.Combine(dir!.FullName, relative);
    }

    // ------------------------------------------------------------------------------------------------ Letters.cs

    [Fact]
    public void Letter_A_two_subpaths_with_packed_numbers_and_H()
    {
        // From Letters.cs: 'A' = "M.9 10 L3 .9 H4.6 L6.7 10 M1.9 6.9 H5.7"
        var g = PathGeometry.Parse("M.9 10 L3 .9 H4.6 L6.7 10 M1.9 6.9 H5.7");
        Assert.Equal(2, g.SubPaths.Count);
        Assert.Equal(3, g.SubPaths[0].Segments.Count);
        Assert.Single(g.SubPaths[1].Segments);
        Assert.All(g.SubPaths.SelectMany(s => s.Segments), s => Assert.Equal(SegmentKind.Line, s.Kind));
        Assert.False(g.SubPaths[0].Closed);

        var f = Flat(g);
        Assert.Equal(new[] { 4, 2 }, f.Select(p => p.Points.Count).ToArray());
        Pt(f[0].Points[0], 0.9, 10);
        Pt(f[0].Points[1], 3, 0.9);
        Pt(f[0].Points[2], 4.6, 0.9);   // H keeps the y of the point before it
        Pt(f[0].Points[3], 6.7, 10);
        Pt(f[1].Points[0], 1.9, 6.9);
        Pt(f[1].Points[1], 5.7, 6.9);
    }

    [Fact]
    public void Letter_B_has_a_cubic_and_V()
    {
        // 'B' = "M1.2 .95 H3.2 C5.9 .95 5.9 4.4 3.2 4.5 H1.2 M3 4.5 C6.8 4.5 6.8 9.05 3.2 9.05 H1.2 M1.2 0 V10"
        var g = PathGeometry.Parse("M1.2 .95 H3.2 C5.9 .95 5.9 4.4 3.2 4.5 H1.2 M3 4.5 C6.8 4.5 6.8 9.05 3.2 9.05 H1.2 M1.2 0 V10");
        Assert.Equal(new[] { 3, 2, 1 }, g.SubPaths.Select(s => s.Segments.Count).ToArray());
        var cubic = g.SubPaths[0].Segments[1];
        Assert.Equal(SegmentKind.Cubic, cubic.Kind);
        Assert.Equal(new PointD(5.9, 0.95), cubic.C1);
        Assert.Equal(new PointD(5.9, 4.4), cubic.C2);
        Assert.Equal(new PointD(3.2, 4.5), cubic.End);
        var v = g.SubPaths[2].Segments[0];
        Assert.Equal(new PointD(1.2, 10), v.End); // V keeps the x
        Assert.Equal(new PointD(1.2, 0), g.SubPaths[2].Start);

        // The flattened cubic: first point is where H left off (3.2, .95), last is its end (3.2, 4.5), and every point stays in the control box (convex hull).
        var pts = Flat(g)[0].Points;
        Pt(pts[0], 1.2, 0.95);
        Pt(pts[1], 3.2, 0.95);
        Pt(pts[^2], 3.2, 4.5);
        Pt(pts[^1], 1.2, 4.5);
        Assert.True(pts.Count > 6, "the cubic is cut into several pieces");
        foreach (var p in pts.Skip(1).Take(pts.Count - 2)) Assert.InRange(p.X, 3.2 - 1e-9, 5.9 + 1e-9);
        // The curve at t = 0.5 is (P0 + 3 C1 + 3 C2 + P3) / 8: x = (3.2 + 17.7 + 17.7 + 3.2) / 8 = 5.225, y = (0.95 + 2.85 + 13.2 + 4.5) / 8 = 21.5 / 8 = 2.6875.
        // The flattened line must pass within the flattening tolerance (0.01) of it, whether or not t = 0.5 is one of its sample points.
        double best = double.MaxValue;
        for (int i = 1; i + 1 < pts.Count - 1; i++)
        {
            double ax = pts[i].X, ay = pts[i].Y, dx = pts[i + 1].X - ax, dy = pts[i + 1].Y - ay;
            double u = Math.Clamp(((5.225 - ax) * dx + (2.6875 - ay) * dy) / (dx * dx + dy * dy), 0, 1);
            best = Math.Min(best, Math.Sqrt(Math.Pow(ax + u * dx - 5.225, 2) + Math.Pow(ay + u * dy - 2.6875, 2)));
        }
        Assert.True(best < 0.01, $"hand-worked curve midpoint is {best} from the flattened line");
    }

    [Fact]
    public void Letter_O_closed_loop_of_cubics()
    {
        // 'O' = "M3.85 .95 C.1 .95 .1 9.05 3.85 9.05 C7.6 9.05 7.6 .95 3.85 .95 Z"
        var g = PathGeometry.Parse("M3.85 .95 C.1 .95 .1 9.05 3.85 9.05 C7.6 9.05 7.6 .95 3.85 .95 Z");
        Assert.Single(g.SubPaths);
        Assert.True(g.SubPaths[0].Closed);
        Assert.Equal(2, g.SubPaths[0].Segments.Count);
        Assert.All(g.SubPaths[0].Segments, s => Assert.Equal(SegmentKind.Cubic, s.Kind));
        var b = g.Bounds(Matrix2D.Identity);
        // The leftmost x of the first cubic: x(t) = 3.85 (1-t)^3 + 0.3 (1-t)^2 t + 0.03?? worked: 3(1-t)^2 t * 0.1 + 3(1-t) t^2 * 0.1 + t^3 * 3.85 + (1-t)^3 * 3.85.
        // At t = 0.5: 3.85/8 + 0.3/8 + 0.3/8 + 3.85/8 = 1.0375. The minimum is a little left of that; it must be well inside 0.1 .. 3.85.
        Assert.InRange(b.X, 0.9, 1.1);
        Assert.InRange(b.Y, 0.9, 1.0);          // top at y = .95 (the shape starts and ends there)
        Assert.InRange(b.Bottom, 9.0, 9.1);     // bottom y = 9.05
    }

    [Fact]
    public void Every_letter_of_Letters_cs_parses_into_a_ten_high_box()
    {
        string src = File.ReadAllText(RepoFile(@"src\ArcanaDuel.App\Logic\Letters.cs"));
        var found = Regex.Matches(src, "new\\(\\s*[0-9.]+\\s*,\\s*\"([^\"]*)\"\\s*\\)").Select(m => m.Groups[1].Value).ToList();
        Assert.True(found.Count >= 49, $"found only {found.Count} letter strings");
        foreach (var lines in found)
        {
            var g = PathGeometry.Parse(lines);
            Assert.NotEmpty(g.SubPaths);
            var b = g.Bounds(Matrix2D.Identity);
            Assert.True(b.X >= -0.1 && b.Right <= 9.5 && b.Y >= -1.0 && b.Bottom <= 12.0, $"\"{lines}\" is outside the letter box: {b}");
            // and the pen can draw it: a stroke of the broad pen leaves ink
            var ink = Raster.Stroke(g, new StrokePen(1.9f, LineCap.Flat, LineJoin.Round), 40, 40, Matrix2D.Translate(2, 2));
            Assert.False(ink.IsEmpty, $"\"{lines}\" stroked to nothing");
        }
    }

    // ------------------------------------------------------------------------------------------------ doodles.txt

    [Fact]
    public void Flame_doodle_quadratics_and_hand_worked_bounds()
    {
        // doodles.txt "== flame": F o M0 2 Q-12 0 -10 -10 Q-8 -14 -6 -10 Q-6 -20 2 -27 Q2 -18 7 -13 Q12 -6 8 0 Q5 3 0 2 Z
        var g = PathGeometry.Parse("M0 2 Q-12 0 -10 -10 Q-8 -14 -6 -10 Q-6 -20 2 -27 Q2 -18 7 -13 Q12 -6 8 0 Q5 3 0 2 Z");
        Assert.Single(g.SubPaths);
        Assert.True(g.SubPaths[0].Closed);
        Assert.Equal(6, g.SubPaths[0].Segments.Count);
        Assert.All(g.SubPaths[0].Segments, s => Assert.Equal(SegmentKind.Quad, s.Kind));
        Assert.Equal(new PointD(-12, 0), g.SubPaths[0].Segments[0].C1);

        var b = g.Bounds(Matrix2D.Identity);
        // Top: the 3rd quad ends at (2,-27) with controls no higher than -20, so y = -27 is the highest point.
        Assert.InRange(b.Y, -27.0001, -26.99);
        // Bottom: the last quad (8,0) ctrl (5,3) end (0,2): y(t) = 6t(1-t) + 2t^2 = 6t - 4t^2, largest at t = 0.75: 4.5 - 2.25 = 2.25. (The start (0,2) is lower than the rest otherwise.)
        Assert.InRange(b.Bottom, 2.19, 2.2501);
    }

    [Fact]
    public void Relative_commands_and_implicit_repeats()
    {
        // m10 10 -> start (10,10); l5 0 0 5 -> two relative lines (15,10) then (15,15); h-5 -> (10,15); v-5 -> (10,10); z closes.
        var g = PathGeometry.Parse("m10 10 l5 0 0 5 h-5 v-5 z");
        Assert.Single(g.SubPaths);
        var s = g.SubPaths[0];
        Assert.Equal(new PointD(10, 10), s.Start);
        Assert.Equal(new[] { new PointD(15, 10), new PointD(15, 15), new PointD(10, 15), new PointD(10, 10) }, s.Segments.Select(x => x.End).ToArray());
        Assert.True(s.Closed);

        // An M with more pairs repeats as L (and m as l): "M0 0 10 0 10 10" is one move and two lines; the relative twin lands on the same points.
        var abs = PathGeometry.Parse("M0 0 10 0 10 10");
        var rel = PathGeometry.Parse("m0 0 10 0 0 10");
        Assert.Equal(2, abs.SubPaths[0].Segments.Count);
        Assert.Equal(abs.SubPaths[0].Segments.Select(x => x.End).ToArray(), rel.SubPaths[0].Segments.Select(x => x.End).ToArray());

        // CONTROL: absolute and relative differ for the same numbers once the pen is not at the origin.
        var a2 = PathGeometry.Parse("M5 5 L1 1");
        var r2 = PathGeometry.Parse("M5 5 l1 1");
        Assert.Equal(new PointD(1, 1), a2.SubPaths[0].Segments[0].End);
        Assert.Equal(new PointD(6, 6), r2.SubPaths[0].Segments[0].End);
    }

    [Fact]
    public void Packed_numbers_commas_and_signs()
    {
        // "1.5.5" is 1.5 then .5; "-.5-1" is -.5 then -1; commas or spaces; exponent.
        var g = PathGeometry.Parse("M1.5.5-.5-1,2,3 L1e1,-2E0");
        var s = g.SubPaths[0];
        Assert.Equal(new PointD(1.5, 0.5), s.Start);
        Assert.Equal(new PointD(-0.5, -1), s.Segments[0].End); // implicit L after M
        Assert.Equal(new PointD(2, 3), s.Segments[1].End);
        Assert.Equal(new PointD(10, -2), s.Segments[2].End);
    }

    [Fact]
    public void Smooth_cubic_and_quad_reflect_the_previous_control_point()
    {
        // C0 10 10 10 10 0 ends at (10,0) with second control (10,10); the S reflects it about (10,0): first control (10,-10).
        var g = PathGeometry.Parse("M0 0 C0 10 10 10 10 0 S20 -10 20 0");
        var s = g.SubPaths[0].Segments;
        Assert.Equal(new PointD(10, -10), s[1].C1);
        Assert.Equal(new PointD(20, -10), s[1].C2);
        Assert.Equal(new PointD(20, 0), s[1].End);
        // An S with no cubic before it uses the current point as its first control.
        var lone = PathGeometry.Parse("M3 4 S7 8 9 10");
        Assert.Equal(new PointD(3, 4), lone.SubPaths[0].Segments[0].C1);

        // Q5 10 10 0 ends at (10,0) with control (5,10); T reflects it: control (15,-10).
        var q = PathGeometry.Parse("M0 0 Q5 10 10 0 T20 0").SubPaths[0].Segments;
        Assert.Equal(SegmentKind.Quad, q[1].Kind);
        Assert.Equal(new PointD(15, -10), q[1].C1);
        Assert.Equal(new PointD(20, 0), q[1].End);
        // Relative t after a relative q: "q5 10 10 0 t10 0" lands on the same.
        var qr = PathGeometry.Parse("M0 0 q5 10 10 0 t10 0").SubPaths[0].Segments;
        Assert.Equal(new PointD(15, -10), qr[1].C1);
        Assert.Equal(new PointD(20, 0), qr[1].End);
    }

    [Fact]
    public void Arc_half_circle_goes_over_the_top_for_sweep_one_and_under_for_sweep_zero()
    {
        // From (0,0) to (10,0), radii 5: a half circle round (5,0). Sweep 1 is clockwise on screen (y down): from the left point it rises to (5,-5).
        var up = PathGeometry.Parse("M0 0 A5 5 0 0 1 10 0");
        Assert.Equal(2, up.SubPaths[0].Segments.Count); // two quarter turns
        Assert.All(up.SubPaths[0].Segments, s => Assert.Equal(SegmentKind.Cubic, s.Kind));
        var b = up.Bounds(Matrix2D.Identity);
        Assert.InRange(b.Y, -5.05, -4.95);
        Assert.InRange(b.Bottom, -0.01, 0.01);
        Assert.InRange(b.X, -0.01, 0.01);
        Assert.InRange(b.Right, 9.99, 10.01);
        // Sweep 0 is the other way: it dips to (5, 5). CONTROL: the sweep flag changes the answer.
        var down = PathGeometry.Parse("M0 0 A5 5 0 0 0 10 0").Bounds(Matrix2D.Identity);
        Assert.InRange(down.Bottom, 4.95, 5.05);
        Assert.InRange(down.Y, -0.01, 0.01);
        // Every flattened point of the arc sits 5 from (5,0), to the flattening tolerance.
        foreach (var p in Flat(up)[0].Points) Assert.InRange(Math.Sqrt((p.X - 5) * (p.X - 5) + p.Y * p.Y), 4.98, 5.02);
        // The end point is exact.
        Pt(Flat(up)[0].Points[^1], 10, 0);
    }

    [Fact]
    public void Arc_flags_may_be_packed_and_a_big_arc_is_the_long_way_round()
    {
        // From doodles.txt (an arm ring): "M60 23 A22 22 0 1 0 60.1 23": large arc, counter-clockwise, two points 0.1 apart: nearly a whole circle of radius 22.
        var ring = PathGeometry.Parse("M60 23 A22 22 0 1 0 60.1 23");
        Assert.True(ring.SubPaths[0].Segments.Count >= 4);
        var b = ring.Bounds(Matrix2D.Identity);
        Assert.InRange(b.W, 43.8, 44.2);
        Assert.InRange(b.H, 43.8, 44.2);
        // Flags written with no space between them and the next number: "a5 5 0 011 0" = flags 0 and 1, then x = 1, y = 0.  Hmm: "011 0" reads 0, 1, then 1, 0.
        var packed = PathGeometry.Parse("M0 0 a5 5 0 011 0");
        Assert.Equal(new PointD(1, 0), packed.SubPaths[0].Segments[^1].End);
        // Radii too small for the chord are scaled up to the smallest that reaches: radius 1 across a chord of 10 is a half circle of radius 5.
        var tiny = PathGeometry.Parse("M0 0 A1 1 0 0 1 10 0").Bounds(Matrix2D.Identity);
        Assert.InRange(tiny.Y, -5.05, -4.95);
        // A zero radius is a straight line.
        var line = PathGeometry.Parse("M0 0 A0 5 0 0 1 10 0");
        Assert.Equal(SegmentKind.Line, line.SubPaths[0].Segments[0].Kind);
    }

    [Fact]
    public void Every_path_of_doodles_txt_parses()
    {
        var lines = File.ReadAllLines(RepoFile(@"src\ArcanaDuel.App\Art\doodles.txt"));
        int count = 0, withArc = 0;
        foreach (var raw in lines)
        {
            if (raw.Length < 3 || raw[1] != ' ' || "FQfLlW".IndexOf(raw[0]) < 0) continue;
            int m = raw.IndexOf(" M", StringComparison.Ordinal);
            if (m < 0) continue; // a shape line always has a path; "use", "o", "E" etc. are not shapes
            string path = raw[(m + 1)..];
            var g = PathGeometry.Parse(path); // throws FormatException on anything the reader can not take
            Assert.NotEmpty(g.SubPaths);
            Assert.True(Flat(g).Sum(p => p.Points.Count) >= 2, path);
            count++;
            if (path.Contains('A')) withArc++;
        }
        Assert.True(count > 500, $"only {count} doodle paths found");
        Assert.True(withArc >= 1);
    }

    // ------------------------------------------------------------------------------------------------ fill round trip

    [Fact]
    public void Parsed_triangle_and_square_fill_their_areas()
    {
        // "M0 0 L10 0 L10 10 Z" is a right triangle with legs 10: area 50. (The brief called it 10 x 10; 10 x 10 is the square below.)
        var tri = Raster.Fill(PathGeometry.Parse("M0 0 L10 0 L10 10 Z"), FillRule.NonZero, 16, 16, Matrix2D.Identity);
        Assert.InRange(tri.Alpha.Sum(b => (int)b) / 255.0, 49.9, 50.1);
        // The 10 x 10 square: 100 whole pixels.
        var sq = Raster.Fill(PathGeometry.Parse("M0 0 L10 0 L10 10 L0 10 Z"), FillRule.NonZero, 16, 16, Matrix2D.Identity);
        Assert.Equal(100 * 255, sq.Alpha.Sum(b => (int)b));
        // The shorthand H/V square gives the same pixels.
        var hv = Raster.Fill(PathGeometry.Parse("M0 0 H10 V10 H0 Z"), FillRule.NonZero, 16, 16, Matrix2D.Identity);
        Assert.Equal(sq.Alpha, hv.Alpha);
    }

    [Fact]
    public void Bad_text_is_a_format_error()
    {
        Assert.Throws<FormatException>(() => PathGeometry.Parse("M0"));          // one number short
        Assert.Throws<FormatException>(() => PathGeometry.Parse("5 5"));         // numbers with no command
        Assert.Throws<FormatException>(() => PathGeometry.Parse("M0 0 X1 1"));   // unknown command
        Assert.Throws<FormatException>(() => PathGeometry.Parse("M0 0 Z 5 5"));  // numbers after Z
        Assert.Empty(PathGeometry.Parse("   ").SubPaths);
    }

    [Fact]
    public void Drawing_after_a_close_starts_a_new_figure_at_the_old_start()
    {
        // WPF: after Z the pen is back at the figure's start, and the next L begins a second figure there.
        var g = PathGeometry.Parse("M1 1 L5 1 L5 5 Z L1 9");
        Assert.Equal(2, g.SubPaths.Count);
        Assert.True(g.SubPaths[0].Closed);
        Assert.Equal(new PointD(1, 1), g.SubPaths[1].Start);
        Assert.Equal(new PointD(1, 9), g.SubPaths[1].Segments[0].End);
        // Relative after Z is relative to the figure start.
        var r = PathGeometry.Parse("M2 2 L6 2 Z l1 1");
        Assert.Equal(new PointD(3, 3), r.SubPaths[1].Segments[0].End);
    }
}
