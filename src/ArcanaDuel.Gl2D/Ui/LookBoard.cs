using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The board of the new look on the GL screen, with its 0 0 at the top left corner of <paramref name="at"/>.</summary>
internal sealed class LookBoard(DrawingContext dc, Rect at = default) : IWideBoard
{
    /// <summary>For what is drawn under the board in another way.</summary>
    internal DrawingContext Context => dc;

    public bool Piece(string name, string colour, double x, double y, double scale = 1, in Placed how = default)
    {
        var m = Matrix2D.Scale((float)(how.Flip ? -scale : scale), (float)(how.Taller > 0 ? scale * how.Taller : scale));
        if (how.Turn != 0) m *= Matrix2D.RotateDegrees((float)how.Turn);
        dc.PushTransform(m * Matrix2D.Translate((float)(at.X + x), (float)(at.Y + y)));
        if (how.Lighter > 0) dc.PushOpacity(1 - how.Lighter);
        bool drawn = PaintedArt.Draw(dc, name, colour, how.Dim, wear: how.Wear ?? "", grows: how.Grows);
        if (how.Lighter > 0) dc.Pop();
        dc.Pop();
        return drawn;
    }

    public void Ask(string name, string colour, double scale) => PaintedArt.Ask(new PictureKey(name, false, ArtColours.Fresh(colour), PaintedArt.StepAbove(dc.Scale() * scale)));

    public void Photo(Picture picture, double x, double y, double w, double h, double strength = 1)
    {
        if (strength < 1) dc.PushOpacity(strength);
        dc.DrawImage(PaintedArt.TextureOf(dc, picture), new Rect(at.X + x, at.Y + y, w, h));
        if (strength < 1) dc.Pop();
    }

    public void Moving(byte[] points, int wide, int high, double x, double y, double w, double h) =>
        dc.DrawImage(PaintedArt.MovingOf(dc, points, wide, high), new Rect(at.X + x, at.Y + y, w, h));

    public void Clip(double x, double y, double w, double h)
    {
        dc.PushTransform(Matrix2D.Translate(0, 0));
        dc.PushClip(new Rect(at.X + x, at.Y + y, Math.Max(0, w), Math.Max(0, h)));
        faded.Push(true);        // two to take off
    }

    private static readonly Dictionary<(string, string?, string?), Brush> Fills = new();

    public double Wide(string text, double size) => Lettering.Of(text, 20).Width * size / 20;

    public void Words(string text, double x, double y, double size, in Inked ink, double align = 0.5)
    {
        if (string.IsNullOrEmpty(text) || size <= 0) return;
        var all = Lettering.Of(text, 20);
        double k = size / 20;
        dc.PushTransform(Matrix2D.Scale((float)k, (float)k) * Matrix2D.Translate((float)(at.X + x - all.Width * k * align), (float)(at.Y + y)));
        if (all.IsOurs)
        {
            var paint = ink;
            double room = 6.4 * ink.Rim + 6;       // for the edges
            if (dc.DrawKept(new WordsId(text, ink), new Rect(-room, -room, all.Width + 2 * room, 20 + 2 * room), (s, w, h) => all.Paint(Layers(paint), s, room, w, h)))
            {
                dc.Pop();
                return;
            }
        }
        if (ink.Halo is { } halo) all.Draw(dc, 0, .2, GlTheme.Brush(halo), GlTheme.Brush(halo), 12.8 * ink.Rim);
        all.Draw(dc, .7, 1.5, GlTheme.Brush(ink.Edge), GlTheme.Brush(ink.Edge), 2.4);
        all.Draw(dc, 0, 0, Fill(ink), GlTheme.Brush(ink.Edge), 3);
        dc.Pop();
    }

    private readonly record struct WordsId(string Text, Inked Ink);

    /// <summary>What <see cref="Words"/> lays over each other.</summary>
    private static List<Lettering.Layer> Layers(in Inked ink)
    {
        var edge = GlTheme.Brush(ink.Edge);
        var all = new List<Lettering.Layer>();
        if (ink.Halo is { } halo) { all.Add(new(GlTheme.Brush(halo), 12.8 * ink.Rim, true, 0, .2)); all.Add(new(GlTheme.Brush(halo), 0, false, 0, .2)); }
        all.AddRange([new(edge, 2.4, true, .7, 1.5), new(edge, 0, false, .7, 1.5), new(edge, 3, true, 0, 0), new(Fill(ink), 0, false, 0, 0)]);
        return all;
    }

    private static readonly Dictionary<string, Geometry> Shapes = new();

    public void Shape(string path, string? fill, string? line = null, double width = 0)
    {
        Geometry? g;
        lock (Shapes)
            if (!Shapes.TryGetValue(path, out g))
            {
                if (Shapes.Count > 2000) Shapes.Clear();
                Shapes[path] = g = Geometry.Parse(path);
            }
        dc.PushTransform(Matrix2D.Translate((float)at.X, (float)at.Y));
        dc.DrawGeometry(fill is null ? null : Paint(fill), line is null ? null : CardShapes.RoundPen(ArtColours.Old(line), width), g);
        dc.Pop();
    }

    private static Brush Paint(string fill)
    {
        var ends = fill.Split('>');
        if (ends.Length == 1) return GlTheme.Brush(ArtColours.Old(fill));
        lock (Fills)
        {
            if (Fills.TryGetValue((fill, null, null), out var made)) return made;
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            brush.GradientStops.Add(new GradientStop(Color.Parse(ArtColours.Old(ends[0])), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(ArtColours.Old(ends[1])), 1));
            return Fills[(fill, null, null)] = brush;
        }
    }

    public void Glow(double x, double y, double rx, double ry, string colour, double strength)
    {
        string name = FormattableString.Invariant($"glow{colour}{strength:0.##}");
        Brush? brush;
        lock (Fills)
            if (!Fills.TryGetValue((name, null, null), out brush))
            {
                var c = Color.Parse(colour);
                Color With(double a) => Color.FromArgb((byte)(255 * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);
                var made = new RadialGradientBrush();
                made.GradientStops.Add(new GradientStop(With(strength), 0));
                made.GradientStops.Add(new GradientStop(With(strength * .4), .45));
                made.GradientStops.Add(new GradientStop(With(0), 1));
                Fills[(name, null, null)] = brush = made;
            }
        dc.DrawEllipse(brush, null, new Point(at.X + x, at.Y + y), rx, ry);
    }

    public double TextWide(string text, double size, bool bold = true) => dc.Fonts.Atlas(bold, size).Measure(text, kern: true).Width;

    public void Text(string text, double x, double y, double size, string colour, double align = 0, bool bold = true)
    {
        if (text.Length == 0) return;
        double wide = align == 0 ? 0 : TextWide(text, size, bold) * align;
        dc.DrawText(text, bold, size, GlTheme.Brush(ArtColours.Old(colour)), new Point(at.X + x - wide, at.Y + y - dc.Fonts.Atlas(bold, size).Ascent));
    }

    private readonly Stack<bool> faded = new();

    public void Push(double x, double y, double scale = 1, double turn = 0, double strength = 1)
    {
        // Round the corner of the element: what follows is drawn from there.
        var m = Matrix2D.Translate((float)-at.X, (float)-at.Y) * Matrix2D.Scale((float)scale, (float)scale);
        if (turn != 0) m *= Matrix2D.RotateDegrees((float)turn);
        dc.PushTransform(m * Matrix2D.Translate((float)(at.X + x), (float)(at.Y + y)));
        faded.Push(strength < 1);
        if (strength < 1) dc.PushOpacity(Math.Max(0, strength));
    }

    public void Pop()
    {
        if (faded.Pop()) dc.Pop();
        dc.Pop();
    }

    private static Brush Fill(in Inked ink)
    {
        if (ink.Middle is null && ink.Bottom is null) return GlTheme.Brush(ink.Top);
        var key = (ink.Top, ink.Middle, ink.Bottom);
        lock (Fills)
        {
            if (Fills.TryGetValue(key, out var made)) return made;
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(Color.Parse(ink.Top), 0));
            if (ink.Middle is { } middle) brush.GradientStops.Add(new GradientStop(Color.Parse(middle), .5));
            if (ink.Bottom is { } bottom) brush.GradientStops.Add(new GradientStop(Color.Parse(bottom), 1));
            return Fills[key] = brush;
        }
    }
}
