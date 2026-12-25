using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A line of text in our own hand-cut capitals (<see cref="Letters"/>) that is not an element: the Gl2D twin of the WPF <c>Lettering</c>. The WPF one
/// widens the letter lines into one filled shape; the toolkit has no widening, so each letter's lines are stroked with the same broad flat pen
/// (the stroke is the letter, as in <see cref="LetteredText"/>) and the edge is a broader stroke of the same lines underneath. A fill that is a
/// <see cref="LinearGradientBrush"/> top to bottom is laid in horizontal bands (the toolkit has no gradient pen).
/// </summary>
public sealed class Lettering
{
    private readonly record struct Glyph(Geometry Shape, Matrix2D Place, double Size);

    private static readonly Dictionary<string, Geometry> LineCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<(string, double, double), Lettering> Known = new();
    private const int Bands = 10;

    private readonly List<Glyph> glyphs = new();
    private readonly double unit, heavy;
    private CardLetters.Laid other;
    private readonly bool useOther;

    /// <summary>How wide the line is, its top left corner at 0, 0.</summary>
    public double Width { get; }

    /// <summary>How high a capital is.</summary>
    public double Height { get; }

    /// <summary>True when there is nothing to draw (an empty text).</summary>
    public bool IsEmpty => glyphs.Count == 0 && !useOther;

    /// <summary>The same words at the same size come again and again, so each is built once.</summary>
    public static Lettering Of(string text, double height, double heavy = 1)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (Known)
        {
            if (Known.Count > 4000) Known.Clear();       // numbers come and go
            if (!Known.TryGetValue((text, height, heavy), out var made)) Known[(text, height, heavy)] = made = new Lettering(text, height, heavy);
            return made;
        }
    }

    /// <param name="height">How high a capital is.</param>
    /// <param name="heavy">How broad the pen is against the usual one.</param>
    public Lettering(string text, double height, double heavy = 1)
    {
        ArgumentNullException.ThrowIfNull(text);
        Height = height;
        this.heavy = heavy;
        unit = height / 10;
        if (text.Length == 0) return;
        if (!Letters.CanWrite(text))        // a name in another alphabet: the outlines of Lato Bold, filled
        {
            other = CardLetters.Lay(text, height * 1.32, 0, 1);
            useOther = true;
            Width = other.Width;
            return;
        }
        var (placed, width) = Letters.Set(text);
        foreach (var (x, size, lines) in placed)
        {
            Geometry shape;
            lock (LineCache)
            {
                if (!LineCache.TryGetValue(lines, out shape!)) LineCache[lines] = shape = Geometry.Parse(lines);
            }
            glyphs.Add(new Glyph(shape, new Matrix2D((float)(unit * size), 0, 0, (float)(unit * size), (float)(x * unit), (float)((1 - size) * height)), size));
        }
        Width = width * unit;
    }

    /// <summary>The breadth of the pen in the units of the line.</summary>
    public double PenWidth => Letters.Pen * heavy * unit;

    /// <summary>
    /// Draws it with its top left corner there, shrunk when it is wider than <paramref name="mostWide"/>. <paramref name="edge"/> goes behind the letters,
    /// <paramref name="edgeWidth"/> broader than the pen (as the WPF edge pen, half of it shows outside the letter).
    /// </summary>
    public void Draw(DrawingContext dc, double x, double y, Brush fill, Brush? edge = null, double edgeWidth = 0, double mostWide = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(fill);
        if (IsEmpty) return;
        double k = Width > mostWide && Width > 0 ? mostWide / Width : 1;
        dc.PushTransform(new Matrix2D((float)k, 0, 0, (float)k, (float)x, (float)(y + Height * (1 - k) / 2)));
        if (useOther)
        {
            double off = Height - 0.987 * Height * 1.32;       // the baseline of Lato on the line under the capitals
            dc.PushTransform(Matrix2D.Translate(0, (float)off));
            if (edge is not null && edgeWidth > 0) dc.DrawGeometry(null, ChromeKit.RoundPen(edge, edgeWidth), other.Letters);
            dc.DrawGeometry(fill is LinearGradientBrush lgo ? Sample(lgo, 0.5) : fill, null, other.Letters);
            dc.Pop();
        }
        else
        {
            if (edge is not null && edgeWidth > 0) Strokes(dc, edge, edgeWidth, round: true);
            if (fill is LinearGradientBrush lg && lg.GradientStops.Count > 1)
            {
                for (int i = 0; i < Bands; i++)
                {
                    double top = i == 0 ? -1e4 : Height * i / Bands, bottom = i == Bands - 1 ? 1e4 : Height * (i + 1) / Bands;
                    dc.PushClip(new Rect(-1e4, top, 2e4, bottom - top));
                    Strokes(dc, Sample(lg, (i + 0.5) / Bands), 0, round: false);
                    dc.Pop();
                }
            }
            else Strokes(dc, fill, 0, round: false);
        }
        dc.Pop();
    }

    /// <summary>It can be painted as one picture (<see cref="Paint"/>): not a name in another alphabet.</summary>
    internal bool IsOurs => !useOther && glyphs.Count > 0;

    /// <summary>One layer of a word: its colour from top to bottom, how much broader than the pen it is, and where it lies.</summary>
    internal readonly record struct Layer(Brush Colour, double Extra, bool Round, double X, double Y);

    /// <summary>
    /// The word as one picture (straight red green blue alpha, top row first), <paramref name="s"/> pixels for a unit, with <paramref name="room"/> units round it: every letter of every layer is
    /// cut out once and laid on the one before. Drawn letter by letter, the words of a big duel took more than half of every frame.
    /// </summary>
    internal byte[] Paint(IReadOnlyList<Layer> layers, float s, double room, int w, int h)
    {
        var to = new float[w * h * 4];         // with the colours times the alpha
        foreach (var layer in layers)
        {
            var rows = new ColorF[h];
            var gradient = layer.Colour as LinearGradientBrush;
            for (int y = 0; y < h; y++)
                rows[y] = (gradient is { GradientStops.Count: > 1 } ? Sample(gradient, ((y + .5) / s - room - layer.Y) / Height) : (SolidColorBrush)layer.Colour).Color.ToColorF();
            foreach (var g in glyphs)
            {
                double width = (PenWidth + layer.Extra) / (unit * g.Size);
                var pen = layer.Round ? new StrokePen((float)width, LineCap.Round, LineJoin.Round, 2.2f) : new StrokePen((float)width, LineCap.Flat, LineJoin.Miter, 2.2f);
                var place = Matrix2D.Multiply(g.Place, Matrix2D.Multiply(Matrix2D.Translate((float)(room + layer.X), (float)(room + layer.Y)), Matrix2D.Scale(s, s)));
                var mask = Raster.Stroke(g.Shape.Path, pen, w, h, place);
                for (int y = 0; y < mask.Height; y++)
                {
                    var c = rows[y + mask.OffsetY];
                    int at = ((y + mask.OffsetY) * w + mask.OffsetX) * 4;
                    for (int x = 0; x < mask.Width; x++, at += 4)
                    {
                        float a = mask.Alpha[y * mask.Width + x] * c.A / 255f;
                        if (a <= 0) continue;
                        (to[at], to[at + 1], to[at + 2], to[at + 3]) = (c.R * a + to[at] * (1 - a), c.G * a + to[at + 1] * (1 - a), c.B * a + to[at + 2] * (1 - a), a + to[at + 3] * (1 - a));
                    }
                }
            }
        }
        var made = new byte[to.Length];
        for (int i = 0; i < to.Length; i += 4)
        {
            float a = to[i + 3];
            if (a <= 0) continue;
            for (int j = 0; j < 3; j++) made[i + j] = (byte)Math.Clamp(to[i + j] / a * 255 + .5f, 0, 255);
            made[i + 3] = (byte)Math.Clamp(a * 255 + .5f, 0, 255);
        }
        return made;
    }

    private void Strokes(DrawingContext dc, Brush brush, double extra, bool round)
    {
        foreach (var g in glyphs)
        {
            double width = (PenWidth + extra) / (unit * g.Size);      // in the units of the letter
            dc.PushTransform(g.Place);
            dc.DrawGeometry(null, round ? new Pen(brush, width, NewLook.On ? LineCap.Round : LineCap.Flat, LineJoin.Round) : new Pen(brush, width, LineCap.Flat, LineJoin.Miter, 2.2), g.Shape);
            dc.Pop();
        }
    }

    /// <summary>The colour of a top-to-bottom gradient at a place (0 top, 1 bottom), as a solid brush.</summary>
    internal static SolidColorBrush Sample(LinearGradientBrush lg, double t)
    {
        var s = lg.GradientStops;
        if (t <= s[0].Offset) return new SolidColorBrush(s[0].Color) { Opacity = lg.Opacity };
        for (int i = 1; i < s.Count; i++)
        {
            if (t > s[i].Offset) continue;
            double span = s[i].Offset - s[i - 1].Offset, f = span > 1e-9 ? (t - s[i - 1].Offset) / span : 1;
            byte L(byte a, byte b) => (byte)Math.Round(a + (b - a) * f);
            var a0 = s[i - 1].Color;
            var b0 = s[i].Color;
            return new SolidColorBrush(Color.FromArgb(L(a0.A, b0.A), L(a0.R, b0.R), L(a0.G, b0.G), L(a0.B, b0.B))) { Opacity = lg.Opacity };
        }
        return new SolidColorBrush(s[^1].Color) { Opacity = lg.Opacity };
    }
}
