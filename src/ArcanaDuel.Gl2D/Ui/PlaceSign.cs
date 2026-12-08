using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The sign of a place in the ring, the Gl2D twin of the WPF <c>PlaceSign</c>: your side stands at the sun, the eye, the star and the moon, the other side at the
/// dagger, the key, the ruby and the spiral (the fifth to the eighth are ours). It stands on the floor in front of the wizard and in the diamond of their plate.
/// The paths are the WPF ones, in a box from -10 to 10, read by <see cref="GlTheme.ParseGeometry"/> (they begin with the fill-rule command <c>F0</c> where the WPF ones do).
/// </summary>
public static class PlaceSign
{
    /// <summary>Of each side the first to the eighth place.</summary>
    public static readonly string[][] Names =
    {
        new[] { "sun", "eye", "star", "moon", "leaf", "bell", "cloud", "heart" },
        new[] { "dagger", "key", "ruby", "spiral", "crown", "anchor", "flame", "bolt" },
    };
    private static readonly string[][] Colours =
    {
        new[] { "#4fb93a", "#35b3ab", "#3c86d0", "#8468d8", "#7fbf4a", "#2f9e8f", "#5a9fe0", "#b06ad8" },
        new[] { "#e0901c", "#f2571e", "#d8322c", "#d9bd2a", "#e8b43c", "#c9682a", "#e5512f", "#f0d24a" },
    };

    public static string Name(int team, int mark) => Names[team == 0 ? 0 : 1][Math.Clamp(mark, 1, 8) - 1];
    public static string Colour(int team, int mark) => Colours[team == 0 ? 0 : 1][Math.Clamp(mark, 1, 8) - 1];

    private static readonly Dictionary<string, (Geometry? Filled, Geometry? Lines)> Shapes = new()
    {
        ["sun"] = (Rays(), P("M-2.6 -1.2 h.1 M2.5 -1.2 h.1 M-2.6 1.6 C-1.4 3.2 1.4 3.2 2.6 1.6")),
        ["eye"] = (P("F0 M-9.6 0 C-5 -7.4 5 -7.4 9.6 0 C5 7.4 -5 7.4 -9.6 0 Z M0 -4.4 A4.4 4.4 0 1 0 .01 -4.4 Z M0 -2 A2 2 0 1 1 -.01 -2 Z"), P("M-6 -7.2 L-7.4 -9.4 M0 -8.4 V-10 M6 -7.2 L7.4 -9.4")),
        ["star"] = (Star(5, 10, 4.3), null),
        ["moon"] = (P("M3.8 -9.4 A9.6 9.6 0 1 0 8.6 4.6 A7.9 7.9 0 0 1 3.8 -9.4 Z"), null),
        ["dagger"] = (P("M0 -10 L2.3 -6.6 L1.9 2.6 H5.6 V4.6 H1.4 V8 A1.7 1.7 0 1 1 -1.4 8 V4.6 H-5.6 V2.6 H-1.9 L-2.3 -6.6 Z"), P("M0 -7.4 V1.6")),
        ["key"] = (P("F0 M-1.1 -1.6 V8.8 H4.2 V6.6 H1.1 V5.2 H3.2 V3 H1.1 V-1.6 A4.3 4.3 0 1 0 -1.1 -1.6 Z M0 -7.9 A2.1 2.1 0 1 1 -.01 -7.9 Z"), null),
        ["ruby"] = (P("M-5.2 -7.6 H5.2 L9.4 -2.2 L0 9 L-9.4 -2.2 Z"), P("M-9 -2.2 H9 M-5 -7.4 L-3 -2.2 L0 8.4 L3 -2.2 L5 -7.4 M-3 -2.2 L0 -7.4 L3 -2.2")),
        ["leaf"] = (P("M0 -10 C7 -6 8 3 0 10 C-8 3 -7 -6 0 -10 Z"), P("M0 -7 V9 M0 -2 L3.6 -5 M0 2 L-3.6 -1.4")),
        ["bell"] = (P("M0 -9.6 C4.8 -9.6 5.6 -4 5.8 1.8 L8.6 5.6 H-8.6 L-5.8 1.8 C-5.6 -4 -4.8 -9.6 0 -9.6 Z M-2.2 6.6 A2.2 2.2 0 0 0 2.2 6.6 Z"), null),
        ["cloud"] = (P("M-7.6 6 A4.2 4.2 0 0 1 -6.8 -2.2 A5.2 5.2 0 0 1 2.2 -6 A4.6 4.6 0 0 1 8.2 -0.8 A3.6 3.6 0 0 1 7.4 6 Z"), null),
        ["heart"] = (P("M0 9 C-6 4 -10 0 -10 -4.2 C-10 -8 -5.6 -9.8 -2.8 -8 C-1.4 -7.1 -.5 -5.8 0 -4.6 C.5 -5.8 1.4 -7.1 2.8 -8 C5.6 -9.8 10 -8 10 -4.2 C10 0 6 4 0 9 Z"), null),
        ["crown"] = (P("M-9.4 7.4 L-9.4 -6.4 L-4.6 -1.2 L0 -8.8 L4.6 -1.2 L9.4 -6.4 L9.4 7.4 Z"), P("M-9.4 3.6 H9.4")),
        ["anchor"] = (P("F0 M-1.2 -5 V6.6 C-4.4 6.2 -6.6 4.4 -7.6 1.8 L-9.6 3.4 L-9 -1.6 L-4.2 -.2 L-6.2 1 C-5.4 2.8 -3.8 4 -1.2 4.3 Z M1.2 -5 V6.6 C4.4 6.2 6.6 4.4 7.6 1.8 L9.6 3.4 L9 -1.6 L4.2 -.2 L6.2 1 C5.4 2.8 3.8 4 1.2 4.3 Z M0 -10 A2.8 2.8 0 1 1 -.01 -10 Z M-4 -4.6 H4 V-2.8 H-4 Z"), null),
        ["flame"] = (P("M0 10 C-6.4 10 -8.4 4.6 -6.6 .2 C-5.4 -2.8 -3 -4.4 -2.6 -8 C.6 -6.4 1.6 -3.4 1.2 -1 C2.8 -2 3.6 -3.8 3.6 -5.6 C7.4 -2 8.6 3 6.6 6.4 C5.2 8.8 2.8 10 0 10 Z"), P("M0 8 C-2.6 8 -3.4 5.4 -2.2 3.4 C-1.4 2 -.2 1 0 -.6 C2 1 3 3.6 2.4 5.6 C2 7.2 1.2 8 0 8 Z")),
        ["bolt"] = (P("M2.6 -10 L-6.4 1.4 H-.8 L-3 10 L6.6 -2.2 H.8 Z"), null),
        ["spiral"] = (null, P("M0 .4 C1.8 -1.6 3.4 1.2 1.6 2.9 C-.9 5.2 -4.8 2.6 -4.2 -1 C-3.4 -5.6 2.6 -7.2 5.9 -3.9 C10 .4 7.3 7.6 1 8.6 C-5 9.4 -9.6 4.6 -9 -1.6")),
    };

    /// <summary>Every sign there is, by name (the sheet and the tests walk it).</summary>
    public static IEnumerable<string> All => Names.SelectMany(n => n);

    /// <summary>The sign in one colour with its lines in another, in a box twice <paramref name="r"/> wide and, on the floor, flatter than that.</summary>
    public static void Draw(DrawingContext dc, string name, Point at, double r, Brush fill, Brush lines, double flat = 1)
    {
        ArgumentNullException.ThrowIfNull(dc);
        var (filled, line) = Shapes[name];
        dc.PushTransform(new Matrix2D((float)(r / 10), 0, 0, (float)(r / 10 * flat), (float)at.X, (float)at.Y));
        if (filled is not null) dc.DrawGeometry(fill, null, filled);
        if (line is not null)
        {
            bool alone = filled is null, outside = name == "eye";
            dc.DrawGeometry(null, new Pen(alone || outside ? fill : lines, alone ? 2.5 : outside ? 1.6 : 1.1, LineCap.Round, LineJoin.Round), line);
        }
        dc.Pop();
    }

    private static Geometry Star(int points, double outer, double inner) =>
        CardStuff.Shape(true, Enumerable.Range(0, points * 2).Select(i =>
        {
            double a = i * Math.PI / points - Math.PI / 2, r = i % 2 == 0 ? outer : inner;
            return (r * Math.Cos(a), r * Math.Sin(a));
        }).ToArray());

    /// <summary>The sun: a disc with ten rays (one path, the rays do not touch the disc or each other, so the fill rule does not matter).</summary>
    private static Geometry Rays()
    {
        var g = new PathGeometry();
        g.MoveTo(-5.4, 0).ArcTo(5.4, 5.4, 0, false, true, 5.4, 0).ArcTo(5.4, 5.4, 0, false, true, -5.4, 0).Close();
        for (int i = 0; i < 10; i++)
        {
            double a = i * Math.PI / 5;
            (double X, double Y) At(double r, double d) => (r * Math.Cos(a + d), r * Math.Sin(a + d));
            var p0 = At(6, -0.2);
            var p1 = At(10, 0.1);
            var p2 = At(6, 0.22);
            g.MoveTo(p0.X, p0.Y).LineTo(p1.X, p1.Y).LineTo(p2.X, p2.Y).Close();
        }
        return new Geometry(g);
    }

    private static Geometry P(string path) => GlTheme.ParseGeometry(path);
}
