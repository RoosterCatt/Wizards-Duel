using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A picture made on the CPU, straight-alpha RGBA, top row first: the little canvas the card materials are baked on. It is not GL: the baking
/// needs no graphics context (so it can happen while a window is painting), and it is exact and repeatable (the same numbers give the same bytes).
/// Everything is drawn in "design" units; <c>scale</c> is how many pixels one unit is.
/// </summary>
internal sealed class SoftImage
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Rgba { get; }

    public SoftImage(int width, int height)
    {
        Width = width;
        Height = height;
        Rgba = new byte[width * height * 4];
    }

    public void Fill(Color c)
    {
        for (int i = 0; i < Rgba.Length; i += 4)
        {
            Rgba[i] = c.R; Rgba[i + 1] = c.G; Rgba[i + 2] = c.B; Rgba[i + 3] = 255;
        }
    }

    /// <summary>Lay <paramref name="c"/> over the pixel with the given opacity (0..1). The picture stays opaque.</summary>
    private void Over(int x, int y, Color c, double alpha)
    {
        if (alpha <= 0 || (uint)x >= (uint)Width || (uint)y >= (uint)Height) return;
        if (alpha > 1) alpha = 1;
        int i = (y * Width + x) * 4;
        Rgba[i] = (byte)Math.Round(Rgba[i] * (1 - alpha) + c.R * alpha);
        Rgba[i + 1] = (byte)Math.Round(Rgba[i + 1] * (1 - alpha) + c.G * alpha);
        Rgba[i + 2] = (byte)Math.Round(Rgba[i + 2] * (1 - alpha) + c.B * alpha);
    }

    /// <summary>A rectangle with exact edge coverage (the part of a pixel it covers is the part of the colour that lands on it).</summary>
    public void Rectangle(double x, double y, double w, double h, Color c, double alpha, double scale)
    {
        double x0 = x * scale, y0 = y * scale, x1 = (x + w) * scale, y1 = (y + h) * scale;
        int ix0 = Math.Max(0, (int)Math.Floor(x0)), ix1 = Math.Min(Width, (int)Math.Ceiling(x1));
        int iy0 = Math.Max(0, (int)Math.Floor(y0)), iy1 = Math.Min(Height, (int)Math.Ceiling(y1));
        for (int py = iy0; py < iy1; py++)
        {
            double cy = Math.Min(py + 1, y1) - Math.Max(py, y0);
            if (cy <= 0) continue;
            for (int px = ix0; px < ix1; px++)
            {
                double cx = Math.Min(px + 1, x1) - Math.Max(px, x0);
                if (cx > 0) Over(px, py, c, alpha * cx * cy);
            }
        }
    }

    /// <summary>A filled ellipse (centre and radii in design units).</summary>
    public void Ellipse(double cx, double cy, double rx, double ry, Color c, double alpha, double scale)
    {
        var path = new PathGeometry();
        path.MoveTo(cx - rx, cy).ArcTo(rx, ry, 0, false, true, cx + rx, cy).ArcTo(rx, ry, 0, false, true, cx - rx, cy).Close();
        Cover(Raster.Fill(path, FillRule.NonZero, Width, Height, Matrix2D.Scale((float)scale, (float)scale)), c, alpha);
    }

    /// <summary>The line of a path, with a round pen of the given width (design units).</summary>
    public void Stroke(PathGeometry path, double width, Color c, double alpha, double scale)
    {
        var pen = new StrokePen((float)width, LineCap.Round, LineJoin.Round);
        Cover(Raster.Stroke(path, pen, Width, Height, Matrix2D.Scale((float)scale, (float)scale)), c, alpha);
    }

    public void Cover(CoverageMask mask, Color c, double alpha)
    {
        if (mask.IsEmpty) return;
        for (int j = 0; j < mask.Height; j++)
            for (int i = 0; i < mask.Width; i++)
            {
                byte cov = mask.Alpha[j * mask.Width + i];
                if (cov != 0) Over(mask.OffsetX + i, mask.OffsetY + j, c, alpha * cov / 255.0);
            }
    }
}

/// <summary>
/// One baked material of a card (the painted frame, the parchment, the swirl): a small picture made once on the CPU (twice as many pixels as
/// units, as the WPF game bakes it) and kept. It is put on a canvas as a texture the first time that canvas draws it, and kept there. The GL twin of
/// the WPF <c>ImageBrush</c> over a <c>RenderTargetBitmap</c>.
/// </summary>
public sealed class CardMaterial
{
    private static readonly ConditionalWeakTable<Canvas2D, Dictionary<TexKey, int>> Textures = new();
    private readonly Dictionary<(int W, int H, int R, Stretch S), byte[]> variants = new();
    private readonly byte[] rgba;

    private readonly record struct TexKey(CardMaterial Material, int W, int H, int Radius100, Stretch Stretch);

    internal CardMaterial(SoftImage image)
    {
        rgba = image.Rgba;
        PixelWidth = image.Width;
        PixelHeight = image.Height;
    }

    /// <summary>The baked size in pixels.</summary>
    public int PixelWidth { get; }
    public int PixelHeight { get; }

    /// <summary>The baked pixel at (x, y) (top-left origin), for looking at what the bake made.</summary>
    public Color PixelAt(int x, int y)
    {
        int i = (Math.Clamp(y, 0, PixelHeight - 1) * PixelWidth + Math.Clamp(x, 0, PixelWidth - 1)) * 4;
        return new Color(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
    }

    /// <summary>
    /// Draw the material over <paramref name="rect"/>: <see cref="Stretch.Fill"/> stretches it to the rectangle, <see cref="Stretch.UniformToFill"/>
    /// scales it until it covers the rectangle and cuts what sticks out (as a WPF <c>ImageBrush</c>). With a <paramref name="radius"/> the corners are
    /// cut round, as a WPF <c>Border</c> with a corner radius fills its background.
    /// </summary>
    public void Draw(DrawingContext dc, Rect rect, double radius = 0, Stretch stretch = Stretch.Fill)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (rect.IsEmpty) return;
        bool plain = radius <= 0 && stretch == Stretch.Fill;
        int w = plain ? 0 : (int)Math.Round(rect.Width * CardStuff.Sharp), h = plain ? 0 : (int)Math.Round(rect.Height * CardStuff.Sharp);
        if (!plain && (w <= 0 || h <= 0)) return;
        var key = new TexKey(this, w, h, (int)Math.Round(radius * 100), stretch);
        var table = Textures.GetOrCreateValue(dc.Canvas);
        if (!table.TryGetValue(key, out int tex))
        {
            tex = plain
                ? dc.Canvas.CreateTexture(rgba, PixelWidth, PixelHeight, alphaOnly: false)
                : dc.Canvas.CreateTexture(Variant(w, h, radius * CardStuff.Sharp, stretch), w, h, alphaOnly: false);
            table[key] = tex;
        }
        dc.DrawImage(tex, rect);
    }

    /// <summary>The material cut to <paramref name="w"/> x <paramref name="h"/> pixels with round corners.</summary>
    private byte[] Variant(int w, int h, double radiusPx, Stretch stretch)
    {
        var key = (w, h, (int)Math.Round(radiusPx * 100), stretch);
        lock (variants)
        {
            if (variants.TryGetValue(key, out var done)) return done;
            var o = new byte[w * h * 4];
            double hx = w / 2.0, hy = h / 2.0;
            double cover = Math.Max((double)w / PixelWidth, (double)h / PixelHeight);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double coverage = 1;
                    if (radiusPx > 0)
                    {
                        double qx = Math.Abs(x + 0.5 - hx) - (hx - radiusPx), qy = Math.Abs(y + 0.5 - hy) - (hy - radiusPx);
                        double outside = Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0));
                        double sd = outside + Math.Min(Math.Max(qx, qy), 0) - radiusPx;
                        coverage = Math.Clamp(0.5 - sd, 0, 1);
                        if (coverage <= 0) continue;
                    }
                    double u, v;
                    if (stretch == Stretch.UniformToFill)
                    {
                        u = (x + 0.5 - hx) / cover + PixelWidth / 2.0 - 0.5;
                        v = (y + 0.5 - hy) / cover + PixelHeight / 2.0 - 0.5;
                    }
                    else
                    {
                        u = (x + 0.5) * PixelWidth / w - 0.5;
                        v = (y + 0.5) * PixelHeight / h - 0.5;
                    }
                    Bilinear(u, v, o, (y * w + x) * 4, coverage);
                }
            return variants[key] = o;
        }
    }

    private void Bilinear(double u, double v, byte[] o, int at, double coverage)
    {
        u = Math.Clamp(u, 0, PixelWidth - 1);
        v = Math.Clamp(v, 0, PixelHeight - 1);
        int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v);
        int x1 = Math.Min(x0 + 1, PixelWidth - 1), y1 = Math.Min(y0 + 1, PixelHeight - 1);
        double fx = u - x0, fy = v - y0;
        for (int c = 0; c < 3; c++)
        {
            double a = rgba[(y0 * PixelWidth + x0) * 4 + c] * (1 - fx) + rgba[(y0 * PixelWidth + x1) * 4 + c] * fx;
            double b = rgba[(y1 * PixelWidth + x0) * 4 + c] * (1 - fx) + rgba[(y1 * PixelWidth + x1) * 4 + c] * fx;
            o[at + c] = (byte)Math.Round(a * (1 - fy) + b * fy);
        }
        o[at + 3] = (byte)Math.Round(255 * coverage);
    }
}

/// <summary>
/// The materials of a card: the brushed frame in its school's colour, the parchment, the stone of the signs. All of it is drawn here by us (the
/// layout of a card follows Wizard101, see PROJECT.md section 1). Every one is painted once for each colour and kept as a small picture
/// (<see cref="CardMaterial"/>). The same dry-brush streaks and stains as the WPF game: same seeds, same numbers.
/// </summary>
public static class CardStuff
{
    public const string Number = "#ffe94a";       // the yellow of pips, accuracy and levels
    public const string Edge = "#20130b";         // the dark line round letters and signs
    public const string Shade = "#12060a";        // what a colour is mixed with to darken it
    public const string Stone = "#a39d8f", StoneLight = "#d3cdbd", StoneDark = "#6c675b";

    /// <summary>Pixels for each unit of a baked material.</summary>
    public const int Sharp = 2;

    private static readonly Dictionary<(string What, string Colour), CardMaterial> Cache = new();

    private static CardMaterial Once(string what, string colour, Func<SoftImage> bake)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue((what, colour), out var done)) return done;
            return Cache[(what, colour)] = new CardMaterial(bake());
        }
    }

    /// <summary>Paint put on with a dry brush: long streaks, a little lighter and darker than the colour.</summary>
    public static CardMaterial Painted(string colour) => Once("painted", colour, () => PaintedImage(colour));

    private static SoftImage PaintedImage(string colour)
    {
        var img = new SoftImage(168 * Sharp, 256 * Sharp);
        img.Fill(Color.Parse(colour));
        var dark = Color.Parse(Shade);
        var light = Color.White;
        var rng = new Random(11);
        for (int i = 0; i < 90; i++)
        {
            // The arguments are worked out left to right, as in the WPF game.
            double x = rng.NextDouble() * 168, y = rng.NextDouble() * 300 - 60, w = 1 + rng.NextDouble() * 3.4, h = 24 + rng.NextDouble() * 110;
            img.Rectangle(x, y, w, h, i % 2 == 0 ? dark : light, i % 2 == 0 ? 0.15 : 0.10, Sharp);
        }
        return img;
    }

    /// <summary>The painted frame of a card that is made out of two: its own colour at the top left, the maker's at the bottom right.</summary>
    public static CardMaterial PaintedTwo(string colour, string maker) => Once("painted with " + maker, colour, () =>
    {
        var own = Painted(colour);
        var other = Painted(maker);
        var img = new SoftImage(own.PixelWidth, own.PixelHeight);
        // The line from (0, 194) to (168, 62): below it the maker's colour. The edge is anti-aliased by the pixel's distance to the line.
        double dx = 168, dy = 62 - 194, len = Math.Sqrt(dx * dx + dy * dy);
        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
            {
                double ux = (x + 0.5) / Sharp, uy = (y + 0.5) / Sharp;
                // Signed distance in units, positive below the line (the maker's side).
                double d = (dx * (uy - 194) - dy * (ux - 0)) / len;
                double cov = Math.Clamp(d * Sharp + 0.5, 0, 1);
                var a = own.PixelAt(x, y);
                var b = other.PixelAt(x, y);
                int i = (y * img.Width + x) * 4;
                img.Rgba[i] = (byte)Math.Round(a.R * (1 - cov) + b.R * cov);
                img.Rgba[i + 1] = (byte)Math.Round(a.G * (1 - cov) + b.G * cov);
                img.Rgba[i + 2] = (byte)Math.Round(a.B * (1 - cov) + b.B * cov);
                img.Rgba[i + 3] = 255;
            }
        var line = new PathGeometry();
        line.MoveTo(0, 194).LineTo(168, 62);
        img.Stroke(line, 2, Color.Parse(Number), 1, Sharp);
        return img;
    });

    private static void DrawParchment(SoftImage img, string colour, double width, double height)
    {
        img.Fill(Color.Parse(colour));
        var dark = Color.Parse("#6b4a1e");
        var light = Color.Parse("#fffbe8");
        var rng = new Random(4);
        for (int i = 0; i < 34; i++)
        {
            double cx = rng.NextDouble() * width, cy = rng.NextDouble() * height, rx = 6 + rng.NextDouble() * 26, ry = 3 + rng.NextDouble() * 12;
            img.Ellipse(cx, cy, rx, ry, i % 2 == 0 ? dark : light, i % 2 == 0 ? 0.055 : 0.16, Sharp);
        }
    }

    /// <summary>Old paper with a few stains, for the words.</summary>
    public static CardMaterial Parchment(string colour) => Once("parchment", colour, () =>
    {
        var img = new SoftImage(160 * Sharp, 110 * Sharp);
        DrawParchment(img, colour, 160, 110);
        return img;
    });

    /// <summary>What stands behind every picture: parchment with one big slow swirl.</summary>
    public static CardMaterial Swirl(string paper, string line) => Once("swirl " + paper, line, () =>
    {
        var img = new SoftImage(156 * Sharp, 112 * Sharp);
        DrawParchment(img, paper, 156, 112);
        img.Stroke(Spiral(new Point(78, 56), 7, 92, 3.1).Path, 10, Color.Parse(line), 1, Sharp);
        return img;
    });

    public static Geometry Spiral(Point c, double from, double to, double turns)
    {
        const int n = 150;
        var g = new PathGeometry();
        for (int i = 0; i <= n; i++)
        {
            double f = (double)i / n, a = f * turns * 2 * Math.PI, r = from + (to - from) * f + 1.6 * Math.Sin(a * 2.3);
            double x = c.X + r * Math.Cos(a), y = c.Y + r * 0.86 * Math.Sin(a);
            if (i == 0) g.MoveTo(x, y); else g.LineTo(x, y);
        }
        return new Geometry(g);
    }

    public static Geometry Shape(bool closed, params (double X, double Y)[] points)
    {
        var g = new PathGeometry();
        g.MoveTo(points[0].X, points[0].Y);
        for (int i = 1; i < points.Length; i++) g.LineTo(points[i].X, points[i].Y);
        if (closed) g.Close();
        return new Geometry(g);
    }

    /// <summary>Two crossed swords in a box of 100.</summary>
    public static readonly Geometry Swords = GlTheme.ParseGeometry(
        "F1 M12 6 L26 10 L74 62 L82 54 L89 61 L80 70 L94 85 L85 94 L70 80 L61 89 L54 82 L62 74 L10 26 Z "
        + "M88 6 L90 26 L38 74 L46 82 L39 89 L30 80 L15 94 L6 85 L20 70 L11 61 L18 54 L26 62 L74 10 Z");
}

/// <summary>Small drawing helpers for the card parts. A line or a ring is drawn from a path that is kept, so the toolkit cuts it out once and not at every frame.</summary>
internal static class CardShapes
{
    private static readonly Dictionary<(double, double, double, double), Geometry> Lines = new();
    private static readonly Dictionary<double, Geometry> Circles = new();

    public static Pen RoundPen(string colour, double width) => new(GlTheme.Brush(colour), width, LineCap.Round, LineJoin.Round);

    public static Pen RoundPen(Brush brush, double width) => new(brush, width, LineCap.Round, LineJoin.Round);

    /// <summary>A line from <paramref name="a"/> to <paramref name="b"/> (a path of its own, kept for next time).</summary>
    public static void Line(DrawingContext dc, Pen pen, Point a, Point b)
    {
        Geometry g;
        lock (Lines)
        {
            if (!Lines.TryGetValue((a.X, a.Y, b.X, b.Y), out g!))
            {
                var p = new PathGeometry();
                p.MoveTo(a.X, a.Y).LineTo(b.X, b.Y);
                // The toolkit cuts nothing out of a flat box: a hair-long stub inside the pen's round cap gives a straight line a size.
                if (a.X == b.X || a.Y == b.Y) p.LineTo(b.X + 0.02, b.Y + 0.02);
                Lines[(a.X, a.Y, b.X, b.Y)] = g = new Geometry(p);
            }
        }
        dc.DrawGeometry(null, pen, g);
    }

    /// <summary>The outline of a circle (the pen stands on its edge).</summary>
    public static void Ring(DrawingContext dc, Pen pen, Point centre, double r)
    {
        if (!(r > 0)) return;
        Geometry g;
        lock (Circles)
        {
            if (!Circles.TryGetValue(r, out g!))
            {
                var p = new PathGeometry();
                p.MoveTo(-r, 0).ArcTo(r, r, 0, false, true, r, 0).ArcTo(r, r, 0, false, true, -r, 0).Close();
                Circles[r] = g = new Geometry(p);
            }
        }
        dc.PushTransform(Matrix2D.Translate((float)centre.X, (float)centre.Y));
        dc.DrawGeometry(null, pen, g);
        dc.Pop();
    }

    /// <summary>The (x, y) of a point of an angle round <paramref name="x"/>, <paramref name="y"/>.</summary>
    public static Point Around(double x, double y, double r, double a) => new(x + r * Math.Cos(a), y + r * Math.Sin(a));
}

/// <summary>
/// Letters with a dark line round them, always in the middle of their place. The letters are the outlines of Lato Bold (cut by the toolkit's own
/// font reader), so the line can be drawn round them as the WPF game does round its text geometry.
/// </summary>
public sealed class OutlineText : Element
{
    private string text = "";
    private double size = 15;
    private SolidColorBrush fill = GlTheme.Paper;

    public OutlineText() => IsHitTestVisible = false;

    public string Text { get => text; set => text = value ?? ""; }
    public double FontSize { get => size; set => size = value; }
    public SolidColorBrush Foreground { get => fill; set => fill = value; }
    public double EdgeWidth { get; init; } = 3;

    /// <summary>How many lines the words may take. With one line nothing is ever broken or cut off.</summary>
    public int Lines { get; init; } = 1;

    /// <summary>The size of the words as they would stand in a place this wide (width matters when there are several lines).</summary>
    internal CardLetters.Laid Letters(double width) => CardLetters.Lay(text, size, Lines > 1 ? width : 0, Lines);

    protected override Size MeasureOverride(Size available)
    {
        var laid = Letters(double.IsInfinity(available.Width) ? 10000 : available.Width);
        return new Size(Math.Min(available.Width, Math.Ceiling(laid.Width)), Math.Min(available.Height, Math.Ceiling(laid.Height)));
    }

    public override void OnRender(DrawingContext dc)
    {
        if (text.Length == 0) return;
        var laid = Letters(RenderBounds.Width);
        if (laid.Letters.Path.IsEmpty) return;
        double ox = RenderBounds.X + (Lines > 1 ? 0 : (RenderBounds.Width - laid.Width) / 2), oy = RenderBounds.Y + (RenderBounds.Height - laid.Height) / 2;
        dc.PushTransform(Matrix2D.Translate((float)(ox + 0.4), (float)(oy + 0.7)));     // a little thicker below and to the right
        dc.DrawGeometry(null, CardShapes.RoundPen(CardStuff.Edge, EdgeWidth + 0.8), laid.Letters);
        dc.Pop();
        dc.PushTransform(Matrix2D.Translate((float)ox, (float)oy));
        dc.DrawGeometry(fill, null, laid.Letters);
        dc.Pop();
    }
}

/// <summary>The stone signs round a card's picture.</summary>
public enum CardSignKind
{
    /// <summary>A triangle on its point: the pip cost.</summary>
    Pips,
    /// <summary>A ring, with the school's own mark or a number.</summary>
    Ring,
    /// <summary>A dark disc: the accuracy.</summary>
    Accuracy,
    /// <summary>A square with what kind of card it is.</summary>
    Kind,
    /// <summary>A blue round mark with a shield: the card may be used against the computer (PvE). Dimmed when it may not.</summary>
    PvEMark,
    /// <summary>A hexagon with the wizard level of the card (empty when it has none).</summary>
    LevelBox,
    /// <summary>A red round mark with swords: the card may be used in PvP. Dimmed when it may not.</summary>
    PvPMark,
}

/// <summary>One sign, with its number when it has one.</summary>
public sealed class CardSign : Element
{
    private static readonly Dictionary<(CardSignKind, double, double), Geometry[]> Shapes = new();

    private readonly OutlineText number;
    private Element? overlay;
    private Brush inside = new SolidColorBrush(Color.Transparent);
    private Geometry? glyph;
    private Brush ink = new SolidColorBrush(Color.Black);
    private CardDrawing? picture;

    /// <summary>One of our signs round 0 0, in place of the glyph of a <see cref="CardSignKind.Kind"/>.</summary>
    public CardDrawing? Picture { get => picture; set => picture = value; }

    public CardSignKind Kind { get; private set; }

    /// <summary>How the new look draws it, round its middle; null = nothing of its own.</summary>
    public Action<IBoard, double, double>? Look { get; set; }

    /// <summary>Something laid over the sign (the school's mark on a ring). Null for nothing.</summary>
    public Element? Overlay
    {
        get => overlay;
        set
        {
            if (overlay is not null) RemoveChild(overlay);
            overlay = value;
            if (value is not null) AddChild(value);
        }
    }

    public CardSign(CardSignKind kind, double width, double height, double numberSize = 1)
    {
        Kind = kind;
        Width = width;
        Height = height;
        IsHitTestVisible = false;
        number = new OutlineText
        {
            FontSize = numberSize, EdgeWidth = 3.2, VerticalAlignment = VerticalAlignment.Center,
            // Wide numbers may stand out over the sign. In a triangle the number sits high, where there is room.
            Margin = kind == CardSignKind.Pips ? new Thickness(-8, 0, -8, height * 0.34) : new Thickness(-12, 0, -12, 0),
        };
        AddChild(number);
        if (NewLook.On) number.Visibility = Visibility.Hidden;     // the new look writes it itself
    }

    public string Number => number.Text;

    /// <summary>A round mark of a mode the card is not allowed in: dimmed (dark disc, faint drawing), never crossed out.</summary>
    public bool Muted { get; private set; }
    public Color NumberColour => number.Foreground.Color;

    public void Say(string value, string colour = CardStuff.Number)
    {
        number.Text = value;
        number.Foreground = GlTheme.Brush(colour);
    }

    /// <param name="kind">What the sign is.</param>
    /// <param name="inside">The colour inside the stone edge.</param>
    /// <param name="glyph">The glyph of a kind sign.</param>
    /// <param name="ink">The glyph, or the drawing of a round mark.</param>
    /// <param name="muted">A <see cref="CardSignKind.PvEMark"/> or <see cref="CardSignKind.PvPMark"/> of a mode that is not allowed: only drawn dimmer, see <see cref="Muted"/>.</param>
    public void Paint(CardSignKind kind, Brush inside, Geometry? glyph = null, Brush? ink = null, bool muted = false)
    {
        Kind = kind;
        Muted = muted;
        this.inside = inside;
        this.glyph = glyph;
        this.ink = ink ?? new SolidColorBrush(Color.Black);
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in VisualChildren) child.Measure(available);
        return Size.Empty;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in VisualChildren) child.Arrange(RenderBounds);
        return finalSize;
    }

    private Geometry[] ShapesFor(double w, double h)
    {
        lock (Shapes)
        {
            if (Shapes.TryGetValue((Kind, w, h), out var known)) return known;
            Geometry[] made = Kind switch
            {
                CardSignKind.Pips => new[]
                {
                    CardStuff.Shape(true, (1.5, 2), (w - 1.5, 2), (w / 2, h - 1)),
                    CardStuff.Shape(true, (7.5, 5.5), (w - 7.5, 5.5), (w / 2, h - 8)),
                    CardStuff.Shape(false, (w / 2, h - 4), (4.5, 3.8), (w - 4.5, 3.8)),
                },
                CardSignKind.LevelBox => new[] { Hexagon(w / 2, h / 2, w / 2 - 1, h / 2 - 1), Hexagon(w / 2, h / 2, w / 2 - 4.2, h / 2 - 3.6), Hexagon(w / 2, h / 2, w / 2 - 2.6, h / 2 - 2.3) },
                CardSignKind.PvEMark => new[] { Shield(w / 2, h / 2, (Math.Min(w, h) / 2 - 1.2) * 0.5) },
                _ => Array.Empty<Geometry>(),
            };
            return Shapes[(Kind, w, h)] = made;
        }
    }

    /// <summary>A hexagon with a point at the left and right and a flat top and bottom, <paramref name="rx"/> wide and <paramref name="ry"/> high from its middle.</summary>
    private static Geometry Hexagon(double x, double y, double rx, double ry) => CardStuff.Shape(true,
        (x - rx, y), (x - rx * 0.5, y - ry), (x + rx * 0.5, y - ry),
        (x + rx, y), (x + rx * 0.5, y + ry), (x - rx * 0.5, y + ry));

    /// <summary>The shield of the PvE mark, <paramref name="s"/> from its middle to its sides.</summary>
    private static Geometry Shield(double x, double y, double s) => CardStuff.Shape(true,
        (x - s, y - s * 1.05), (x + s, y - s * 1.05), (x + s, y + s * 0.15), (x, y + s * 1.1), (x - s, y + s * 0.15));

    public override void OnRender(DrawingContext dc)
    {
        double w = RenderBounds.Width, h = RenderBounds.Height;
        if (w <= 0 || h <= 0) return;
        if (NewLook.On)
        {
            Look?.Invoke(new LookBoard(dc, RenderBounds), w / 2, h / 2);
            return;
        }
        var edge = CardShapes.RoundPen(CardStuff.Edge, 1.5);
        var thin = CardShapes.RoundPen(CardStuff.Edge, 1);
        var light = CardShapes.RoundPen(CardStuff.StoneLight, 1);
        var mid = new Point(w / 2, h / 2);
        var stone = GlTheme.Brush(CardStuff.Stone);
        var parts = ShapesFor(w, h);

        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
        switch (Kind)
        {
            case CardSignKind.Pips:
                dc.DrawGeometry(stone, edge, parts[0]);
                dc.DrawGeometry(inside, thin, parts[1]);
                dc.DrawGeometry(null, light, parts[2]);
                break;

            case CardSignKind.Ring:
            case CardSignKind.Accuracy:
                double r = Math.Min(w, h) / 2 - 1, wall = r * 0.2;
                dc.DrawEllipse(stone, null, mid, r, r);
                CardShapes.Ring(dc, edge, mid, r);
                CardShapes.Ring(dc, light, mid, r - wall * 0.45);
                dc.DrawEllipse(inside, null, mid, r - wall, r - wall);
                CardShapes.Ring(dc, thin, mid, r - wall);
                if (Kind == CardSignKind.Accuracy)
                {
                    CardShapes.Ring(dc, CardShapes.RoundPen("#7f93b8", 1.8), mid, r * 0.52);
                    dc.DrawEllipse(GlTheme.Brush("#7f93b8"), null, mid, r * 0.18, r * 0.18);
                }
                break;

            case CardSignKind.Kind:
                dc.DrawRoundedRectangle(stone, edge, new Rect(1, 1, w - 2, h - 2), 2, 2);
                dc.DrawRoundedRectangle(null, light, new Rect(2.5, 2.5, w - 5, h - 5), 1.5, 1.5);
                dc.DrawRectangle(inside, thin, new Rect(4.4, 4.4, w - 8.8, h - 8.8));
                if (picture is not null)
                {
                    double s = (Math.Min(w, h) - 11) / (2 * CardArt.SignReach);
                    dc.PushTransform(new Matrix2D((float)s, 0, 0, (float)s, (float)mid.X, (float)mid.Y));
                    picture.Draw(dc);
                    dc.Pop();
                }
                else if (glyph is not null)
                {
                    var b = glyph.Path.Bounds(Matrix2D.Identity);
                    double k = (Math.Min(w, h) - 12) / Math.Max(b.W, b.H);
                    dc.PushTransform(new Matrix2D((float)k, 0, 0, (float)k, (float)(mid.X - k * (b.X + b.W / 2)), (float)(mid.Y - k * (b.Y + b.H / 2))));
                    dc.DrawGeometry(ink, null, glyph);
                    dc.Pop();
                }
                break;

            case CardSignKind.LevelBox:
                // A flat hexagon in a stone rim, the number on a dark field (empty: no number).
                dc.DrawGeometry(stone, edge, parts[0]);
                dc.DrawGeometry(inside, thin, parts[1]);
                dc.DrawGeometry(null, light, parts[2]);
                break;

            case CardSignKind.PvEMark:
            case CardSignKind.PvPMark:
                // A round stone mark: blue with a shield (PvE) or red with swords (PvP). A mode that is not allowed is the same mark dimmed.
                double c = Math.Min(w, h) / 2 - 1.2, rim = c * 0.2;
                dc.DrawEllipse(GlTheme.Brush(Muted ? CardStuff.StoneDark : CardStuff.Stone), null, mid, c, c);
                CardShapes.Ring(dc, edge, mid, c);
                dc.DrawEllipse(inside, null, mid, c - rim, c - rim);
                CardShapes.Ring(dc, thin, mid, c - rim);
                if (Kind == CardSignKind.PvPMark) DrawSwords(dc, mid, c * 1.25, ink);
                else dc.DrawGeometry(ink, CardShapes.RoundPen(CardStuff.Edge, 0.9), parts[0]);
                break;
        }
        dc.Pop();
    }

    private static void DrawSwords(DrawingContext dc, Point mid, double size, Brush fill)
    {
        double k = size / 100;
        dc.PushTransform(new Matrix2D((float)k, 0, 0, (float)k, (float)(mid.X - size / 2), (float)(mid.Y - size / 2)));
        dc.DrawGeometry(fill, CardShapes.RoundPen(CardStuff.Edge, 1.1 / k), CardStuff.Swords);
        dc.Pop();
    }
}

/// <summary>The place of a card that is not there, in the new look: a dashed line on the ground.</summary>
internal sealed class EmptyPlace : Element
{
    private static readonly Dictionary<(double, double), Geometry> Dashes = new();

    public override void OnRender(DrawingContext dc) => Draw(dc, RenderBounds);

    internal static void Draw(DrawingContext dc, Rect at)
    {
        if (at.Width < 12 || at.Height < 12) return;
        dc.DrawRoundedRectangle(GlTheme.Brush("#471e0e32"), null, new Rect(at.X + 4, at.Y + 4, at.Width - 8, at.Height - 8), 13, 13);
        Geometry dashes;
        lock (Dashes)
            if (!Dashes.TryGetValue((at.Width, at.Height), out dashes!)) Dashes[(at.Width, at.Height)] = dashes = Dashed(at.Width - 8, at.Height - 8, 13);
        dc.PushTransform(Matrix2D.Translate((float)at.X + 4, (float)at.Y + 4));
        dc.DrawGeometry(null, CardShapes.RoundPen("#c0fff6d6", 4.5), dashes);
        dc.Pop();
    }

    /// <summary>The line round a box with round corners, cut into dashes (the toolkit has no dashed pen).</summary>
    private static Geometry Dashed(double w, double h, double r)
    {
        var p = new PathGeometry();
        double straightW = w - 2 * r, straightH = h - 2 * r, arc = Math.PI * r / 2, all = 2 * (straightW + straightH) + 4 * arc;
        int n = (int)Math.Round(all / 26);
        (double X, double Y) At(double s)
        {
            s %= all;
            for (int side = 0; side < 4; side++)
            {
                double run = side % 2 == 0 ? straightW : straightH, turn = side * Math.PI / 2;
                double cx = side is 0 or 3 ? r : w - r, cy = side is 0 or 1 ? r : h - r;        // the corner this side starts at
                double ux = Math.Cos(turn), uy = Math.Sin(turn), nx = uy, ny = -ux;             // along the side, and out of the box
                if (s < run) return (cx + nx * r + ux * s, cy + ny * r + uy * s);
                s -= run;
                double ex = cx + ux * run, ey = cy + uy * run;
                if (s < arc)
                {
                    double a = turn - Math.PI / 2 + s / r;
                    return (ex + r * Math.Cos(a), ey + r * Math.Sin(a));
                }
                s -= arc;
            }
            return (r, 0);
        }
        for (int i = 0; i < n; i++)
            for (int k = 0; k <= 6; k++)
            {
                var (x, y) = At((i + k / 6.0 * .5) * all / n);
                if (k == 0) p.MoveTo(x, y); else p.LineTo(x, y);
            }
        return new Geometry(p);
    }
}

/// <summary>Something small the new look draws round its middle.</summary>
internal sealed class LookSpot(Action<IBoard, double, double> draw) : Element
{
    public override void OnRender(DrawingContext dc) => draw(new LookBoard(dc, RenderBounds), RenderBounds.Width / 2, RenderBounds.Height / 2);
}

/// <summary>The main deck, face down: a pile that gets thinner, with the number of cards left on it. An empty one is only an outline.</summary>
public sealed class DeckPile : Element
{
    private const double Step = 3;
    private const int MostLayers = 5;
    private static readonly string[] SchoolOrder = ArcanaDuel.App.Logic.Palette.SchoolOrder.ToArray();
    private static BackArt? back;

    private readonly CardSign left = new(CardSignKind.Ring, 54, 54, 25)
    {
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness((CardControl.CardWidth - 54) / 2, 0, 0, 18),
    };

    public DeckPile()
    {
        Width = CardControl.CardWidth + (MostLayers - 1) * Step;
        Height = CardControl.CardHeight;
        left.Paint(CardSignKind.Ring, GlTheme.Brush("#2b2238"));
        left.Look = (on, x, y) => { if (Cards > 0) CardLook.Count(on, x, y, left.Number); };
        AddChild(left);
    }

    public int Cards { get; private set; }

    public void Show(int cards)
    {
        Cards = cards;
        left.Say(cards.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>One card to look at for every twelve in the deck.</summary>
    public static int Layers(int cards) => cards <= 0 ? 0 : Math.Min(MostLayers, 1 + (cards - 1) / 12);

    protected override Size MeasureOverride(Size available)
    {
        left.Measure(available);
        return Size.Empty;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        left.Arrange(RenderBounds);
        return finalSize;
    }

    public override void OnRender(DrawingContext dc)
    {
        int layers = Layers(Cards);
        const double w = CardControl.CardWidth, h = CardControl.CardHeight;
        if (NewLook.On)
        {
            if (layers == 0) EmptyPlace.Draw(dc, new Rect(RenderBounds.X, RenderBounds.Y, w, h));
            else CardLook.Deck(new LookBoard(dc, RenderBounds), layers, Step);
            return;
        }
        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
        if (layers == 0)
        {
            dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush("#3b7173"), 4), new Rect(2, 2, w - 4, h - 4), 8, 8);
            dc.Pop();
            return;
        }
        // The lower cards stick out to the right.
        for (int i = layers - 1; i >= 1; i--)
            dc.DrawRoundedRectangle(GlTheme.Brush(i % 2 == 0 ? "#d9c79c" : "#b9a473"), CardShapes.RoundPen(CardStuff.Edge, 1.2),
                new Rect(i * Step + 0.6, i * 1.5 + 0.6, w - 1.2, h - i * 3 - 1.2), 9, 9);
        (back ??= new BackArt(w, h)).Draw(dc);
        dc.Pop();
    }

    /// <summary>The back of every card: a night-blue field, a swirl, a star with a grin, and the seven schools round it.</summary>
    private sealed class BackArt
    {
        private readonly double w, h;
        private readonly Geometry spiral, star, smile;
        private readonly Point mid;

        public BackArt(double w, double h)
        {
            this.w = w;
            this.h = h;
            mid = new Point(w / 2, h / 2 - 26);
            spiral = CardStuff.Spiral(mid, 8, 200, 6);
            var points = new (double, double)[10];
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 38 : 19;
                points[i] = (mid.X + r * Math.Cos(a), mid.Y + r * Math.Sin(a));
            }
            star = CardStuff.Shape(true, points);
            smile = GlTheme.ParseGeometry(FormattableString.Invariant($"M{mid.X - 8} {mid.Y + 4} Q{mid.X + 1} {mid.Y + 13} {mid.X + 9} {mid.Y + 3}"));
        }

        public void Draw(DrawingContext dc)
        {
            var edge16 = CardShapes.RoundPen(CardStuff.Edge, 1.6);
            var outer = new Rect(0.8, 0.8, w - 1.6, h - 1.6);
            CardStuff.Painted("#7a4a24").Draw(dc, outer, 9);
            dc.DrawRoundedRectangle(null, edge16, outer, 9, 9);
            dc.DrawRoundedRectangle(null, CardShapes.RoundPen("#e2b64a", 2), new Rect(6, 6, w - 12, h - 12), 6, 6);
            var field = new Rect(12, 12, w - 24, h - 24);
            CardStuff.Painted("#2c2a5e").Draw(dc, field, 5);
            dc.DrawRoundedRectangle(null, CardShapes.RoundPen(CardStuff.Edge, 1.8), field, 5, 5);

            dc.PushClip(field);
            dc.DrawGeometry(null, CardShapes.RoundPen("#3d3a7c", 9), spiral);
            dc.Pop();

            for (int i = 0; i < SchoolOrder.Length; i++)
            {
                double a = -Math.PI / 2 + i * 2 * Math.PI / SchoolOrder.Length;
                var at = new Point(mid.X + 56 * Math.Cos(a), mid.Y + 60 * Math.Sin(a));
                dc.DrawEllipse(GlTheme.Brush(CardStuff.StoneLight), null, at, 10, 10);
                CardShapes.Ring(dc, CardShapes.RoundPen(CardStuff.Edge, 1.4), at, 10);
                dc.DrawEllipse(GlTheme.Brush(ArcanaDuel.App.Logic.Palette.SchoolColour(SchoolOrder[i])), null, at, 7, 7);
            }

            dc.DrawGeometry(null, CardShapes.RoundPen(DoodleRender.Halo, 7), star);
            dc.DrawGeometry(GlTheme.Brush("#f2c14b"), CardShapes.RoundPen(DoodleRender.Ink, 2.4), star);
            dc.DrawEllipse(GlTheme.Brush(DoodleRender.Ink), null, new Point(mid.X - 6.5, mid.Y - 4), 2.2, 2.8);
            dc.DrawEllipse(GlTheme.Brush(DoodleRender.Ink), null, new Point(mid.X + 6.5, mid.Y - 4), 2.2, 2.8);
            dc.DrawGeometry(null, CardShapes.RoundPen(DoodleRender.Ink, 2), smile);
        }
    }
}
