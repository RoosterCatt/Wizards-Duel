using System;
using System.Collections.Generic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The small things the combat chrome (the boards, the plate, the ball, the place signs, the clock) all draw with: the colours of the WPF <c>Sketch</c>
/// they share, the three-stop "across" gradient each of them builds for itself, a faded brush, and a kept ring (the toolkit cuts a stroked path out
/// once per path object, so a ring drawn every frame has to be the same object every frame).
/// </summary>
internal static class ChromeKit
{
    /// <summary>The dark line round a board and the pen line of the doodles.</summary>
    public const string Pen = "#1d0f05";
    /// <summary>The sticker edge round a doodle.</summary>
    public const string Edge = "#f3e4c0";
    public const string Rim = "#d9b558", RimOver = "#f0d27a", RimDim = "#9c8248";
    public const string Letters = "#fbeed2", LettersOver = "#ffffff", LettersDim = "#d8c3a4", LetterEdge = "#2a0a0a";
    /// <summary>The yellow of headings.</summary>
    public const string Heading = "#ffd84a";

    /// <summary>A gradient of three colours from <paramref name="start"/> to <paramref name="end"/> (relative to the painted box), the middle one at <paramref name="mid"/>.</summary>
    public static LinearGradientBrush Across(string a, string b, string c, Point start, Point end, double mid)
    {
        var g = new LinearGradientBrush(start, end);
        g.GradientStops.Add(new GradientStop(Color.Parse(a), 0));
        g.GradientStops.Add(new GradientStop(Color.Parse(b), mid));
        g.GradientStops.Add(new GradientStop(Color.Parse(c), 1));
        return g;
    }

    /// <summary>A gradient from <paramref name="top"/> to <paramref name="bottom"/> (WPF's <c>LinearGradientBrush(a, b, 90)</c>).</summary>
    public static LinearGradientBrush Down(string top, string bottom)
    {
        var g = new LinearGradientBrush(new Point(0.5, 0), new Point(0.5, 1));
        g.GradientStops.Add(new GradientStop(Color.Parse(top), 0));
        g.GradientStops.Add(new GradientStop(Color.Parse(bottom), 1));
        return g;
    }

    /// <summary>A gradient from the middle out: <paramref name="inside"/> at the centre, <paramref name="outside"/> at the rim (WPF's <c>RadialGradientBrush(a, b)</c>).</summary>
    public static RadialGradientBrush Radial(string inside, double a, string outside, double b)
    {
        var g = new RadialGradientBrush();
        g.GradientStops.Add(new GradientStop(Faded(inside, a), 0));
        g.GradientStops.Add(new GradientStop(Faded(outside, b), 1));
        return g;
    }

    /// <summary>A colour with an opacity, as a straight alpha.</summary>
    public static Color Faded(string hex, double opacity)
    {
        var c = Color.Parse(hex);
        return Color.FromArgb((byte)(255 * opacity * c.A / 255.0), c.R, c.G, c.B);
    }

    /// <summary>A new solid brush of a colour at an opacity (shared brushes of <see cref="GlTheme"/> are never changed).</summary>
    public static SolidColorBrush Clear(string hex, double opacity) => new(Color.Parse(hex)) { Opacity = opacity };

    /// <summary>A pen with round caps and joins, as the WPF <c>DoodlePart.RoundPen</c>.</summary>
    public static Pen RoundPen(Brush brush, double width) => new(brush, width, LineCap.Round, LineJoin.Round);

    private static readonly Dictionary<(double, double), Geometry> Ellipses = new();

    /// <summary>The outline of an ellipse (the pen stands on its edge) from a path that is kept, so the toolkit cuts it out once and not at every frame.</summary>
    public static void Ring(DrawingContext dc, Pen pen, Point c, double rx, double ry)
    {
        if (!(rx > 0) || !(ry > 0)) return;
        Geometry g;
        lock (Ellipses)
        {
            if (!Ellipses.TryGetValue((rx, ry), out g!))
            {
                var p = new PathGeometry();
                p.MoveTo(-rx, 0).ArcTo(rx, ry, 0, false, true, rx, 0).ArcTo(rx, ry, 0, false, true, -rx, 0).Close();
                Ellipses[(rx, ry)] = g = new Geometry(p);
            }
        }
        dc.PushTransform(Matrix2D.Translate((float)c.X, (float)c.Y));
        dc.DrawGeometry(null, pen, g);
        dc.Pop();
    }

    /// <summary>A circle filled and/or outlined (the outline from a kept ring).</summary>
    public static void Disc(DrawingContext dc, Brush? fill, Pen? pen, Point c, double rx, double ry)
    {
        if (fill is not null) dc.DrawEllipse(fill, null, c, rx, ry);
        if (pen is not null) Ring(dc, pen, c, rx, ry);
    }
}
