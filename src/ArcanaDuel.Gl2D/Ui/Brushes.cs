using System;
using System.Collections.Generic;
using System.Globalization;
using ArcanaDuel.Render.Draw2D;
using RGradientStop = ArcanaDuel.Render.Draw2D.GradientStop;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A colour with 0..255 straight-alpha channels, as WPF <c>Color</c>. The <see cref="Palette"/>/<see cref="Sketch"/> hex strings parse through
/// <see cref="Parse"/>; the renderer takes <see cref="ColorF"/>, got from <see cref="ToColorF"/>.
/// </summary>
public readonly record struct Color(byte R, byte G, byte B, byte A)
{
    public static Color Transparent => new(0, 0, 0, 0);
    public static Color Black => new(0, 0, 0, 255);
    public static Color White => new(255, 255, 255, 255);

    public static Color FromRgb(byte r, byte g, byte b) => new(r, g, b, 255);
    public static Color FromArgb(byte a, byte r, byte g, byte b) => new(r, g, b, a);

    /// <summary>Straight-alpha <see cref="ColorF"/> for the renderer (each channel 0..1).</summary>
    public ColorF ToColorF() => new(R / 255f, G / 255f, B / 255f, A / 255f);

    /// <summary>
    /// A WPF-style colour string: <c>#rgb</c>, <c>#argb</c>, <c>#rrggbb</c> or <c>#aarrggbb</c> (the leading '#' may be left off).
    /// Invariant culture; throws <see cref="FormatException"/> on anything else.
    /// </summary>
    public static Color Parse(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        string s = hex.Trim();
        if (s.StartsWith('#')) s = s[1..];
        static byte Hex(string t, int i) => byte.Parse(t.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        static byte Dup(char c) { byte v = byte.Parse(stackalloc char[] { c, c }, NumberStyles.HexNumber, CultureInfo.InvariantCulture); return v; }
        switch (s.Length)
        {
            case 3: return new Color(Dup(s[0]), Dup(s[1]), Dup(s[2]), 255);
            case 4: return new Color(Dup(s[1]), Dup(s[2]), Dup(s[3]), Dup(s[0]));
            case 6: return new Color(Hex(s, 0), Hex(s, 2), Hex(s, 4), 255);
            case 8: return new Color(Hex(s, 2), Hex(s, 4), Hex(s, 6), Hex(s, 0));
            default: throw new FormatException($"\"{hex}\" is not a #rgb/#argb/#rrggbb/#aarrggbb colour.");
        }
    }
}

/// <summary>What a shape is painted with, as WPF <c>Brush</c>: a solid colour or a gradient. See <see cref="SolidColorBrush"/>,
/// <see cref="LinearGradientBrush"/>, <see cref="RadialGradientBrush"/>.</summary>
public abstract class Brush
{
    /// <summary>0..1 extra opacity multiplied into the brush, as WPF <c>Brush.Opacity</c>.</summary>
    public double Opacity { get; set; } = 1.0;
}

/// <summary>One colour stop of a gradient, as WPF <c>GradientStop(Color, offset)</c>: the colour at <see cref="Offset"/> (0..1 along the line).</summary>
public readonly record struct GradientStop(Color Color, double Offset);

/// <summary>A flat fill of one colour, as WPF <c>SolidColorBrush</c>.</summary>
public sealed class SolidColorBrush : Brush
{
    public Color Color { get; set; }
    public SolidColorBrush(Color color) => Color = color;

    /// <summary>A solid brush from a WPF-style hex string.</summary>
    public static SolidColorBrush Hex(string hex) => new(Color.Parse(hex));
}

/// <summary>Shared base of the two gradient brushes: a list of colour stops.</summary>
public abstract class GradientBrush : Brush
{
    /// <summary>The colour stops, low offset to high (not sorted for you — give them in order, as WPF does).</summary>
    public List<GradientStop> GradientStops { get; } = new();

    internal RGradientStop[] ToRenderStops()
    {
        double o = Math.Clamp(Opacity, 0, 1);
        var arr = new RGradientStop[GradientStops.Count];
        for (int i = 0; i < arr.Length; i++)
        {
            var s = GradientStops[i];
            var c = s.Color.ToColorF();
            arr[i] = new RGradientStop((float)s.Offset, new ColorF(c.R, c.G, c.B, c.A * (float)o));
        }
        return arr;
    }
}

/// <summary>
/// A gradient along a line, as WPF <c>LinearGradientBrush</c>. <see cref="StartPoint"/> and <see cref="EndPoint"/> are relative to the
/// painted rectangle (0,0 top-left to 1,1 bottom-right), the WPF default mapping.
/// </summary>
public sealed class LinearGradientBrush : GradientBrush
{
    public Point StartPoint { get; set; } = new(0, 0);
    public Point EndPoint { get; set; } = new(1, 1);

    public LinearGradientBrush() { }

    public LinearGradientBrush(Point start, Point end) { StartPoint = start; EndPoint = end; }
}

/// <summary>
/// A gradient out from a centre, as WPF <c>RadialGradientBrush</c>. <see cref="Center"/> and the radii are relative to the painted
/// rectangle (0..1). Offset 0 is at the centre, 1 on the ellipse.
/// </summary>
public sealed class RadialGradientBrush : GradientBrush
{
    private Point? origin;

    public Point Center { get; set; } = new(0.5, 0.5);
    public double RadiusX { get; set; } = 0.5;
    public double RadiusY { get; set; } = 0.5;

    /// <summary>
    /// Where offset 0 lies (relative to the painted rectangle, as WPF <c>GradientOrigin</c>); offset 1 is still the ellipse of <see cref="Center"/> and the radii,
    /// so an origin off the middle gives a highlight (a pearl, a pip). When it is never set it follows <see cref="Center"/> (the gradient is plain, as before).
    /// </summary>
    public Point GradientOrigin
    {
        get => origin ?? Center;
        set => origin = value;
    }

    /// <summary>True when the origin is not the centre: the gradient then is not a function of the distance from one point, so the canvas's own radial shape cannot draw it.</summary>
    internal bool HasOwnOrigin => origin is { } o && o != Center;

    public RadialGradientBrush() { }
}

/// <summary>
/// A brush that paints itself: it is given the rectangle to fill (already clipped to it) and draws whatever it likes through the <see cref="DrawingContext"/>.
/// The Gl2D twin of WPF's tiled <c>DrawingBrush</c> (the felt of the pages). <see cref="DrawingContext.DrawRectangle"/> and
/// <see cref="DrawingContext.DrawRoundedRectangle"/> use it as a fill; anywhere else it paints nothing.
/// </summary>
public abstract class PaintBrush : Brush
{
    /// <summary>Paint <paramref name="area"/> (current coordinates).</summary>
    public abstract void Paint(DrawingContext dc, Rect area);
}

/// <summary>How a line is stroked, as WPF <c>Pen</c>: a brush, a thickness and the cap/join of the renderer's <see cref="StrokePen"/>.</summary>
public sealed class Pen
{
    public Brush? Brush { get; set; }
    public double Thickness { get; set; }
    public LineCap LineCap { get; set; }
    public LineJoin LineJoin { get; set; }
    public double MiterLimit { get; set; }

    public Pen(Brush? brush, double thickness, LineCap cap = LineCap.Flat, LineJoin join = LineJoin.Miter, double miterLimit = 10)
    {
        Brush = brush;
        Thickness = thickness;
        LineCap = cap;
        LineJoin = join;
        MiterLimit = miterLimit;
    }

    internal StrokePen ToStrokePen() => new((float)Thickness, LineCap, LineJoin, (float)MiterLimit);
}

/// <summary>
/// A path, as WPF <c>Geometry</c>: wraps a renderer <see cref="PathGeometry"/>. <see cref="Parse"/> reads the WPF path mini-language
/// (it delegates straight to <see cref="PathGeometry.Parse"/>).
/// </summary>
public sealed class Geometry
{
    public PathGeometry Path { get; }

    public Geometry(PathGeometry path) => Path = path ?? throw new ArgumentNullException(nameof(path));

    /// <summary>Read a WPF path string (<c>"M.. L.. C.. Z"</c>) into a geometry.</summary>
    public static Geometry Parse(string data) => new(PathGeometry.Parse(data));

    public FillRule FillRule { get; set; } = FillRule.NonZero;
}
