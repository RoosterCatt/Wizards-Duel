using System;

namespace ArcanaDuel.Render.Draw2D;

/// <summary>
/// An axis-aligned rectangle in pixels, top-left origin (y grows downward): left <see cref="X"/>, top <see cref="Y"/>,
/// width <see cref="W"/>, height <see cref="H"/>.
/// </summary>
public readonly record struct RectF(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;

    /// <summary>True when the rectangle covers no area (width or height not positive).</summary>
    public bool IsEmpty => !(W > 0f) || !(H > 0f);

    /// <summary>True when the point is inside (left/top edges inclusive, right/bottom exclusive).</summary>
    public bool Contains(float px, float py) => px >= X && px < X + W && py >= Y && py < Y + H;

    /// <summary>The overlap of two rectangles; an empty rectangle (0, 0 size) when they do not overlap.</summary>
    public RectF Intersect(RectF o)
    {
        float l = MathF.Max(X, o.X), t = MathF.Max(Y, o.Y);
        float r = MathF.Min(Right, o.Right), b = MathF.Min(Bottom, o.Bottom);
        return r > l && b > t ? new RectF(l, t, r - l, b - t) : new RectF(l, t, 0f, 0f);
    }
}

/// <summary>
/// A colour with each channel 0..1 and <b>straight (non-premultiplied) alpha</b>: (1, 0, 0, 0.5) is half-transparent
/// pure red. The canvas premultiplies internally; callers never do.
/// </summary>
public readonly record struct ColorF(float R, float G, float B, float A)
{
    public static ColorF Transparent => new(0f, 0f, 0f, 0f);
    public static ColorF Black => new(0f, 0f, 0f, 1f);
    public static ColorF White => new(1f, 1f, 1f, 1f);

    /// <summary>From 0..255 straight-alpha channels.</summary>
    public static ColorF FromBytes(byte r, byte g, byte b, byte a = 255)
        => new(r / 255f, g / 255f, b / 255f, a / 255f);
}

/// <summary>One colour stop of a gradient: <see cref="Offset"/> 0..1 along the gradient line, straight-alpha colour.</summary>
public readonly record struct GradientStop(float Offset, ColorF Color);

/// <summary>How the inside of a shape is decided where a path crosses itself.</summary>
public enum FillRule { NonZero, EvenOdd }

/// <summary>The end of an open stroked line.</summary>
public enum LineCap { Flat, Round }

/// <summary>The corner of a stroked line.</summary>
public enum LineJoin { Round, Miter }

/// <summary>
/// A 2x3 affine transform in the WPF layout and row-vector convention:
/// <c>x' = x*M11 + y*M21 + Dx</c>, <c>y' = x*M12 + y*M22 + Dy</c>. Pixels, y down.
/// <see cref="Multiply"/>(a, b) applies <c>a</c> first and then <c>b</c> (same as WPF <c>a * b</c>).
/// </summary>
public readonly record struct Matrix2D(float M11, float M12, float M21, float M22, float Dx, float Dy)
{
    public static Matrix2D Identity => new(1f, 0f, 0f, 1f, 0f, 0f);

    public static Matrix2D Translate(float dx, float dy) => new(1f, 0f, 0f, 1f, dx, dy);

    public static Matrix2D Scale(float sx, float sy) => new(sx, 0f, 0f, sy, 0f, 0f);

    /// <summary>Rotation about the origin; positive is clockwise on screen (y down), as in WPF. Angle in radians.</summary>
    public static Matrix2D Rotate(float radians)
    {
        float c = MathF.Cos(radians), s = MathF.Sin(radians);
        return new Matrix2D(c, s, -s, c, 0f, 0f);
    }

    /// <summary>Rotation about the origin, angle in degrees (as WPF <c>RotateTransform.Angle</c>).</summary>
    public static Matrix2D RotateDegrees(float degrees) => Rotate(degrees * (MathF.PI / 180f));

    /// <summary>The transform that applies <paramref name="a"/> first and then <paramref name="b"/>.</summary>
    public static Matrix2D Multiply(Matrix2D a, Matrix2D b) => new(
        a.M11 * b.M11 + a.M12 * b.M21,
        a.M11 * b.M12 + a.M12 * b.M22,
        a.M21 * b.M11 + a.M22 * b.M21,
        a.M21 * b.M12 + a.M22 * b.M22,
        a.Dx * b.M11 + a.Dy * b.M21 + b.Dx,
        a.Dx * b.M12 + a.Dy * b.M22 + b.Dy);

    public static Matrix2D operator *(Matrix2D a, Matrix2D b) => Multiply(a, b);

    public float Determinant => M11 * M22 - M12 * M21;

    public (float X, float Y) TransformPoint(float x, float y)
        => (x * M11 + y * M21 + Dx, x * M12 + y * M22 + Dy);

    /// <summary>The transform that undoes this one, or false when it is not invertible (zero area).</summary>
    public bool TryInvert(out Matrix2D inverse)
    {
        float det = Determinant;
        if (!(MathF.Abs(det) > 1e-12f)) { inverse = Identity; return false; }
        float id = 1f / det;
        float a = M22 * id, b = -M12 * id, c = -M21 * id, d = M11 * id;
        inverse = new Matrix2D(a, b, c, d, -(Dx * a + Dy * c), -(Dx * b + Dy * d));
        return true;
    }
}
