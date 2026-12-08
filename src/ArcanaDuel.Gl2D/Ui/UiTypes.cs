using System;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A margin or padding: four sides in device-independent units, as WPF <c>Thickness</c>.</summary>
public readonly record struct Thickness(double Left, double Top, double Right, double Bottom)
{
    /// <summary>The same amount on every side.</summary>
    public Thickness(double uniform) : this(uniform, uniform, uniform, uniform) { }

    /// <summary>Left plus right.</summary>
    public double Horizontal => Left + Right;

    /// <summary>Top plus bottom.</summary>
    public double Vertical => Top + Bottom;

    public static Thickness Zero => default;
}

/// <summary>A width and a height in device-independent units, as WPF <c>Size</c> (never negative).</summary>
public readonly record struct Size(double Width, double Height)
{
    public static Size Empty => default;

    /// <summary>A size with each dimension clamped to be at least zero.</summary>
    public Size Clamped() => new(Math.Max(0, Width), Math.Max(0, Height));
}

/// <summary>A point in device-independent units, top-left origin, y down, as WPF <c>Point</c>.</summary>
public readonly record struct Point(double X, double Y);

/// <summary>An axis-aligned rectangle (double), top-left origin, as WPF <c>Rect</c>.</summary>
public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public bool IsEmpty => !(Width > 0) || !(Height > 0);

    /// <summary>Left/top inclusive, right/bottom exclusive.</summary>
    public bool Contains(Point p) => p.X >= X && p.X < X + Width && p.Y >= Y && p.Y < Y + Height;
    public bool Contains(double px, double py) => px >= X && px < X + Width && py >= Y && py < Y + Height;

    /// <summary>The overlap of two rectangles; an empty (0-size) rectangle when they do not meet.</summary>
    public Rect Intersect(Rect o)
    {
        double l = Math.Max(X, o.X), t = Math.Max(Y, o.Y);
        double r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom);
        return r > l && b > t ? new Rect(l, t, r - l, b - t) : new Rect(l, t, 0, 0);
    }

    /// <summary>Shrink the rectangle inward by a thickness (a padding), clamped to non-negative size.</summary>
    public Rect Deflate(Thickness t) => new(X + t.Left, Y + t.Top, Math.Max(0, Width - t.Horizontal), Math.Max(0, Height - t.Vertical));

    public RectF ToRectF() => new((float)X, (float)Y, (float)Width, (float)Height);
}

/// <summary>Where a child sits across the width of the slot it was given, as WPF <c>HorizontalAlignment</c>.</summary>
public enum HorizontalAlignment { Left, Center, Right, Stretch }

/// <summary>Where a child sits down the height of the slot it was given, as WPF <c>VerticalAlignment</c>.</summary>
public enum VerticalAlignment { Top, Center, Bottom, Stretch }

/// <summary>Whether an element is shown and whether it still takes room, as WPF <c>Visibility</c>.</summary>
public enum Visibility
{
    /// <summary>Shown and takes room.</summary>
    Visible,
    /// <summary>Not shown and takes no room (left out of layout).</summary>
    Collapsed,
    /// <summary>Not shown but still takes its room.</summary>
    Hidden,
}

/// <summary>Which way a stack or wrap runs, as WPF <c>Orientation</c>.</summary>
public enum Orientation { Horizontal, Vertical }

/// <summary>How a <see cref="Viewbox"/> or image scales its content, as WPF <c>Stretch</c>.</summary>
public enum Stretch { None, Fill, Uniform, UniformToFill }

/// <summary>The four corner radii of a rounded border, as WPF <c>CornerRadius</c>.</summary>
public readonly record struct CornerRadius(double TopLeft, double TopRight, double BottomRight, double BottomLeft)
{
    public CornerRadius(double uniform) : this(uniform, uniform, uniform, uniform) { }

    /// <summary>The largest of the four corner radii (used where only one radius can be drawn).</summary>
    public double Max => Math.Max(Math.Max(TopLeft, TopRight), Math.Max(BottomRight, BottomLeft));
}

/// <summary>What a <see cref="GridLength"/> measures: fixed pixels, auto (to content) or a weighted star share.</summary>
public enum GridUnitType { Pixel, Auto, Star }

/// <summary>A grid row or column size, as WPF <c>GridLength</c>: a fixed count of pixels, Auto, or a star weight.</summary>
public readonly record struct GridLength(double Value, GridUnitType GridUnitType)
{
    /// <summary>A fixed pixel length.</summary>
    public GridLength(double pixels) : this(pixels, GridUnitType.Pixel) { }

    public static GridLength Auto => new(0, GridUnitType.Auto);

    /// <summary>A star share of the leftover space (<paramref name="weight"/> is the relative weight).</summary>
    public static GridLength Star(double weight = 1) => new(weight, GridUnitType.Star);

    public bool IsAbsolute => GridUnitType == GridUnitType.Pixel;
    public bool IsAuto => GridUnitType == GridUnitType.Auto;
    public bool IsStar => GridUnitType == GridUnitType.Star;
}
