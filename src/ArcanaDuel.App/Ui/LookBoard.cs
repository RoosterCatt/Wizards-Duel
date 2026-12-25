using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Ui;

/// <summary>The board of the new look on a WPF element. An element that draws a piece which is not painted yet draws itself again when it is.</summary>
internal sealed class LookBoard(DrawingContext dc, UIElement? owner) : IWideBoard
{
    /// <summary>Pixels for one unit of the screen: pages and the duel are made larger to fill the window.</summary>
    private const double Dense = 2;

    public bool Piece(string name, string colour, double x, double y, double scale = 1, in Placed how = default)
    {
        var made = Doodles.Piece(new PictureKey(name, false, ArtColours.Fresh(colour), Pixels(how.Grows > 0 ? scale * how.Grows : scale), how.Dim, how.Wear ?? ""), owner is null ? null : owner.InvalidateVisual);
        if (made is null) return false;
        var m = Matrix.Identity;
        m.Scale(how.Flip ? -scale : scale, how.Taller > 0 ? scale * how.Taller : scale);
        if (how.Turn != 0) m.Rotate(how.Turn);
        m.Translate(x, y);
        dc.PushTransform(new MatrixTransform(m));
        if (how.Lighter > 0) dc.PushOpacity(1 - how.Lighter);
        dc.DrawDrawing(made);
        if (how.Lighter > 0) dc.Pop();
        dc.Pop();
        return true;
    }

    private static double Pixels(double scale) => Math.Clamp(Math.Pow(2, Math.Ceiling(Math.Log2(scale * Dense) * 2 - .05) / 2), .5, 8);

    public void Ask(string name, string colour, double scale) => Doodles.Ask(new PictureKey(name, false, ArtColours.Fresh(colour), Pixels(scale)));

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Picture, System.Windows.Media.Imaging.BitmapSource> Photos = new();

    public void Photo(Picture picture, double x, double y, double w, double h, double strength = 1)
    {
        var bitmap = Photos.GetValue(picture, p =>
        {
            var made = System.Windows.Media.Imaging.BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Pbgra32, null, p.Pixels, p.Width * 4);
            made.Freeze();
            return made;
        });
        if (strength < 1) dc.PushOpacity(strength);
        dc.DrawImage(bitmap, new Rect(x, y, w, h));
        if (strength < 1) dc.Pop();
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], System.Windows.Media.Imaging.WriteableBitmap> Movings = new();

    public void Moving(byte[] points, int wide, int high, double x, double y, double w, double h)
    {
        var bitmap = Movings.GetValue(points, _ => new System.Windows.Media.Imaging.WriteableBitmap(wide, high, 96, 96, PixelFormats.Bgr32, null));
        bitmap.WritePixels(new Int32Rect(0, 0, wide, high), points, wide * 4, 0);
        dc.DrawImage(bitmap, new Rect(x, y, w, h));
    }

    public void Clip(double x, double y, double w, double h)
    {
        dc.PushTransform(Transform.Identity);
        dc.PushClip(new RectangleGeometry(new Rect(x, y, Math.Max(0, w), Math.Max(0, h))));
        _faded.Push(true);       // two to take off
    }

    [ThreadStatic] private static Dictionary<(string, double), Lettering>? _known;
    private static Dictionary<(string, double), Lettering> Known => _known ??= new();
    [ThreadStatic] private static Dictionary<(string, string?, string?), Brush>? _brushes;
    private static Dictionary<(string, string?, string?), Brush> Brushes => _brushes ??= new();

    /// <summary>The same words at another size have the same shape, so they are cut once, 20 high.</summary>
    private const double Cut = 20;

    private static Lettering Of(string text)
    {
        if (Known.TryGetValue((text, Cut), out var made)) return made;
        if (Known.Count > 3000) Known.Clear();       // numbers come and go
        return Known[(text, Cut)] = new Lettering(text, Cut);
    }

    /// <summary>What is drawn never stands still: its words are pictures, painted once and then only moved. Cutting them out again in every frame costs more than all the rest.</summary>
    public bool Moves { get; init; }

    [ThreadStatic] private static Dictionary<(string, Inked, double), ImageSource>? _ready;

    /// <summary>The room round the letters for their edges, for letters <see cref="Cut"/> high.</summary>
    private const double Room = 10;

    private static ImageSource Ready(string text, in Inked ink, double pixels)
    {
        var kept = _ready ??= new();
        if (kept.TryGetValue((text, ink, pixels), out var made)) return made;
        if (kept.Count > 600) kept.Clear();
        double k = pixels / Cut;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(k, k));
            new LookBoard(dc, null).Words(text, Room, Room, Cut, ink, 0);
            dc.Pop();
        }
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling((Of(text).Width + 2 * Room) * k), (int)Math.Ceiling((Cut + 2 * Room) * k), 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return kept[(text, ink, pixels)] = picture;
    }

    public double Wide(string text, double size) => Of(text).Width * size / Cut;

    public void Words(string text, double x, double y, double size, in Inked ink, double align = 0.5)
    {
        if (string.IsNullOrEmpty(text) || size <= 0) return;
        var all = Of(text);
        double k = size / Cut;
        if (Moves)
        {
            double pixels = Math.Pow(2, Math.Ceiling(Math.Log2(size * Dense) * 2) / 2);
            var picture = Ready(text, ink, pixels);
            double small = size / pixels;
            dc.DrawImage(picture, new Rect(x - all.Width * k * align - Room * k, y - Room * k, picture.Width * small, picture.Height * small));
            return;
        }
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, x - all.Width * k * align, y));
        if (ink.Halo is { } halo) all.Draw(dc, 0, .2, Theme.Brush(halo), DoodlePart.RoundPen(halo, 6.4 * ink.Rim * Cut / 10));
        all.Draw(dc, .7, 1.5, Theme.Brush(ink.Edge), DoodlePart.RoundPen(ink.Edge, 1.2 * Cut / 10));
        all.Draw(dc, 0, 0, Fill(ink), DoodlePart.RoundPen(ink.Edge, 1.5 * Cut / 10));
        dc.Pop();
    }

    [ThreadStatic] private static Dictionary<string, Geometry>? _shapes;
    private static Dictionary<string, Geometry> Shapes => _shapes ??= new();

    public void Shape(string path, string? fill, string? line = null, double width = 0)
    {
        if (!Shapes.TryGetValue(path, out var g))
        {
            if (Shapes.Count > 2000) Shapes.Clear();
            g = Geometry.Parse(path);
            g.Freeze();
            Shapes[path] = g;
        }
        dc.DrawGeometry(fill is null ? null : Paint(fill), line is null ? null : DoodlePart.RoundPen(ArtColours.Old(line), width), g);
    }

    private static Brush Paint(string fill)
    {
        if (Brushes.TryGetValue((fill, null, null), out var made)) return made;
        var ends = fill.Split('>');
        if (ends.Length == 1) return Theme.Brush(ArtColours.Old(fill));
        var brush = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(ArtColours.Old(ends[0])), (Color)ColorConverter.ConvertFromString(ArtColours.Old(ends[1])), new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        return Brushes[(fill, null, null)] = brush;
    }

    public void Glow(double x, double y, double rx, double ry, string colour, double strength)
    {
        string name = FormattableString.Invariant($"glow{colour}{strength:0.##}");
        if (!Brushes.TryGetValue((name, null, null), out var brush))
        {
            var c = (Color)ColorConverter.ConvertFromString(colour);
            Color With(double a) => Color.FromArgb((byte)(255 * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);
            brush = new RadialGradientBrush(new GradientStopCollection { new(With(strength), 0), new(With(strength * .4), .45), new(With(0), 1) });
            brush.Freeze();
            Brushes[(name, null, null)] = brush;
        }
        dc.DrawEllipse(brush, null, new Point(x, y), rx, ry);
    }

    [ThreadStatic] private static Dictionary<(string, bool, string), FormattedText>? _printed;
    private static Dictionary<(string, bool, string), FormattedText> Printed => _printed ??= new();

    /// <summary>Printed words, cut at one size and made larger or smaller: they keep their shape while something moves.</summary>
    private const double PrintSize = 20;

    private static FormattedText Print(string text, bool bold, string colour)
    {
        if (Printed.TryGetValue((text, bold, colour), out var made)) return made;
        if (Printed.Count > 3000) Printed.Clear();
        return Printed[(text, bold, colour)] = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Theme.Heading, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), PrintSize, Theme.Brush(ArtColours.Old(colour)), 1.0);
    }

    public double TextWide(string text, double size, bool bold = true) => Print(text, bold, "#000000").WidthIncludingTrailingWhitespace * size / PrintSize;

    public void Text(string text, double x, double y, double size, string colour, double align = 0, bool bold = true)
    {
        if (text.Length == 0) return;
        var t = Print(text, bold, colour);
        double k = size / PrintSize;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, x - t.WidthIncludingTrailingWhitespace * k * align, y - t.Baseline * k));
        dc.DrawText(t, new Point());
        dc.Pop();
    }

    private readonly Stack<bool> _faded = new();

    public void Push(double x, double y, double scale = 1, double turn = 0, double strength = 1)
    {
        var m = Matrix.Identity;
        m.Scale(scale, scale);
        if (turn != 0) m.Rotate(turn);
        m.Translate(x, y);
        dc.PushTransform(new MatrixTransform(m));
        _faded.Push(strength < 1);
        if (strength < 1) dc.PushOpacity(Math.Max(0, strength));
    }

    public void Pop()
    {
        if (_faded.Pop()) dc.Pop();
        dc.Pop();
    }

    private static Brush Fill(in Inked ink)
    {
        if (ink.Middle is null && ink.Bottom is null) return Theme.Brush(ink.Top);
        var key = (ink.Top, ink.Middle, ink.Bottom);
        if (Brushes.TryGetValue(key, out var made)) return made;
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(ink.Top), 0));
        if (ink.Middle is { } middle) brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(middle), .5));
        if (ink.Bottom is { } bottom) brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(bottom), 1));
        brush.Freeze();
        return Brushes[key] = brush;
    }
}
