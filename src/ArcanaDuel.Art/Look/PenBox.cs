using System.Globalization;
using System.Text;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Art.Look;

/// <summary>Collects the strokes of a drawing made by code (a frame, a board, a button). The words are those of the drawing files: <c>c</c> is the pen's own colour, <c>d</c> darker, <c>l</c> lighter.</summary>
internal sealed class PenBox(string colour)
{
    public readonly List<ArtPart> Parts = new();
    private Matrix2D _m = Matrix2D.Identity;

    public string Colour { get; } = colour;

    private static string N(double v) => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);

    /// <summary>A path written with numbers in it: <c>P($"M{x} {y}")</c>, always with a point in a number.</summary>
    public static string P(FormattableString path) => path.ToString(CultureInfo.InvariantCulture);

    private PenBox Add(string path, string? fill, string? line, double width, bool detail, bool flat = false, bool still = false)
    {
        double scale = Math.Sqrt(Math.Abs((double)_m.M11 * _m.M22 - (double)_m.M12 * _m.M21));
        Parts.Add(new ArtPart(path, _m, fill is null ? null : ArtColours.Resolve(fill, Colour), line is null ? null : ArtColours.Resolve(line, Colour), width * scale, detail, still) { Flat = flat });
        return this;
    }

    /// <summary>A filled shape with an ink line and a sticker edge.</summary>
    public PenBox F(string fill, string path, double width = 2.2, bool flat = false) => Add(path, fill, ArtColours.Ink, width, false, flat);
    /// <summary>A filled shape with an ink line, inside another.</summary>
    public PenBox Q(string fill, string path, double width = 1.8, bool flat = false) => Add(path, fill, ArtColours.Ink, width, true, flat);
    /// <summary>A filled shape without a line.</summary>
    public PenBox Fill(string fill, string path, bool flat = false) => Add(path, fill, null, 0, true, flat);
    /// <summary>A line with a sticker edge.</summary>
    public PenBox Line(double width, string line, string path) => Add(path, null, line, width, false);
    /// <summary>A line inside a shape.</summary>
    public PenBox Thin(double width, string line, string path) => Add(path, null, line, width, true);
    public PenBox Disc(double x, double y, double r, string fill, double width = 2) => Add(Circle(x, y, r), fill, ArtColours.Ink, width, false);
    /// <summary>A disc inside a shape, with its own line (null = none).</summary>
    public PenBox Inner(double x, double y, double r, string? fill, string? line, double width) => Add(Circle(x, y, r), fill, line, width, true);

    /// <summary>What <paramref name="draw"/> draws, moved, made larger and turned.</summary>
    public PenBox At(double x, double y, double scale, double turn, Action<PenBox> draw, double flip = 1)
    {
        var was = _m;
        _m = Matrix2D.Scale((float)(scale * flip), (float)scale) * Matrix2D.RotateDegrees((float)turn) * Matrix2D.Translate((float)x, (float)y) * was;
        draw(this);
        _m = was;
        return this;
    }

    /// <summary>A drawing of the new file in here.</summary>
    public PenBox Use(ArtBook book, string name, double x, double y, double scale, string? colour = null)
    {
        var place = Matrix2D.Scale((float)scale, (float)scale) * Matrix2D.Translate((float)x, (float)y) * _m;
        double k = Math.Sqrt(Math.Abs((double)place.M11 * place.M22 - (double)place.M12 * place.M21));
        if (book.Pick(name) is not { } pick) throw new FormatException($"There is no drawing '{name}'.");
        foreach (var part in book.Parts(pick, colour ?? Colour).Parts) Parts.Add(part with { Place = part.Place * place, Width = part.Width * k });
        return this;
    }

    /// <summary>Everything another pen drew.</summary>
    public PenBox Take(PenBox other)
    {
        double k = Math.Sqrt(Math.Abs((double)_m.M11 * _m.M22 - (double)_m.M12 * _m.M21));
        foreach (var part in other.Parts) Parts.Add(part with { Place = part.Place * _m, Width = part.Width * k });
        return this;
    }

    /// <summary>One of the wild eyes: large, round and looking somewhere.</summary>
    public PenBox Eye(double x, double y, double r, double dx = 0, double dy = 0, string iris = "#e8302a", bool veins = false)
    {
        Add(Circle(x, y, r, 1.08), "#fffdf0", ArtColours.Ink, 2.6, false, true);
        Add(Circle(x + dx * r * .42, y + dy * r * .42, r * .56), iris, ArtColours.Ink, 1.4, true, true);
        Add(Circle(x + dx * r * .5, y + dy * r * .5, r * .26), ArtColours.WildInk, null, 0, true, true);
        Add(Circle(x + dx * r * .42 - r * .2, y + dy * r * .42 - r * .24, r * .17), "#ffffff", null, 0, true, true);
        if (veins)
            for (int i = 0; i < 4; i++)
            {
                double a = 2.2 + i * .9;
                Thin(1, "#e8706a", P($"M{x + Math.Cos(a) * r * .95} {y + Math.Sin(a) * r} l{-Math.Cos(a + .4) * r * .3} {-Math.Sin(a + .4) * r * .3}"));
            }
        return this;
    }

    /// <summary>A row of teeth hanging from a line through the points.</summary>
    public PenBox Teeth((double X, double Y)[] points, int count, double length)
    {
        var q = Smooth(points, 12);
        int m = q.Count;
        for (int i = 0; i < count; i++)
        {
            var a = q[(int)((double)i / count * (m - 1))];
            var b = q[(int)((i + .92) / count * (m - 1))];
            double l = Math.Max(1e-6, Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y))), far = length * (.6 + .75 * Shaky.Roll(i + 1));
            double x = (a.X + b.X) / 2 - (b.Y - a.Y) / l * far + Shaky.Wave(i, 1) * 3, y = (a.Y + b.Y) / 2 + (b.X - a.X) / l * far;
            Q("#fffbe6", P($"M{a.X} {a.Y} L{x} {y} L{b.X} {b.Y} Z"), 1.7, true);
        }
        return this;
    }

    private static List<(double X, double Y)> Smooth((double X, double Y)[] p, int steps)
    {
        var r = new List<(double, double)>();
        int n = p.Length;
        (double X, double Y) G(int i) => p[Math.Clamp(i, 0, n - 1)];
        for (int i = 0; i < n - 1; i++)
            for (int j = 0; j < steps; j++)
            {
                double t = (double)j / steps;
                var (a, b, c, d) = (G(i - 1), G(i), G(i + 1), G(i + 2));
                double Q(double a, double b, double c, double d) => .5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
                r.Add((Q(a.X, b.X, c.X, d.X), Q(a.Y, b.Y, c.Y, d.Y)));
            }
        r.Add(p[n - 1]);
        return r;
    }

    public static string Circle(double x, double y, double r, double tall = 1) => P($"M{x - r} {y} A{r} {r * tall} 0 1 0 {x + r} {y} A{r} {r * tall} 0 1 0 {x - r} {y} Z");

    /// <summary>A box with round corners.</summary>
    public static string Box(double x, double y, double w, double h, double r) =>
        P($"M{x + r} {y} L{x + w - r} {y} Q{x + w} {y} {x + w} {y + r} L{x + w} {y + h - r} Q{x + w} {y + h} {x + w - r} {y + h} L{x + r} {y + h} Q{x} {y + h} {x} {y + h - r} L{x} {y + r} Q{x} {y} {x + r} {y} Z");

    public static string Path(IEnumerable<(double X, double Y)> points, bool closed)
    {
        var b = new StringBuilder();
        foreach (var (x, y) in points) b.Append(b.Length == 0 ? 'M' : 'L').Append(N(x)).Append(' ').Append(N(y)).Append(' ');
        return closed ? b.Append('Z').ToString() : b.ToString();
    }
}
