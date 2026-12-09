using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// One thing in a doodle: a shape in doodle units, the matrix that puts it in the frame, and how it is painted. A filled shape (or a line)
/// has a dark pen line round it; a <see cref="Detail"/> gets no cream sticker edge. Same meaning as the WPF <c>DoodlePart</c>.
/// </summary>
/// <param name="Shape">The shape in the doodle's own units.</param>
/// <param name="Place">The matrix from doodle units into the frame (scale, turn, move of every <c>use</c> and <c>T</c> above it).</param>
/// <param name="Scale">The size of <paramref name="Place"/> (the cream edge is a fixed number of frame pixels, so it is divided by it).</param>
/// <param name="Fill">The fill colour (hex), or null for a line alone.</param>
/// <param name="Line">The pen colour (hex), or null for no pen line.</param>
/// <param name="Width">The pen width in shape units as written in the file; <paramref name="Place"/> scales it on the way into the frame.</param>
public sealed record DoodlePart(Geometry Shape, Matrix2D Place, double Scale, string? Fill, string? Line, double Width, bool Detail);

/// <summary>
/// A <b>minimal</b> reader of <c>Art/doodles.txt</c> (embedded as the resource <c>doodles.txt</c>), the card pictures. It reads one
/// <c>== id</c> block and understands the whole line language the file's header lists, as the WPF <c>Doodles</c> does:
/// <c>F Q f</c> (shapes), <c>L l W</c> (lines), <c>o .</c> (circles), <c>E</c> (eye), <c>g</c> (stick leg), <c>T</c> (move what follows) and
/// <c>use</c> (another doodle, with a place). Colour tokens: <c>c</c> the school colour you pass in, <c>d</c> dark and <c>l</c> light of it,
/// the named ones of the file's header, or <c>#rrggbb</c>. It does not fade for a card that cannot be paid for, nor fit to a frame: that
/// is for the full doodle engine (Phase B). The demo draws <c>blade1</c> (commands used: <c>F f use</c>; its <c>hilt</c> adds <c>W o F</c>).
/// </summary>
public static class DoodleRender
{
    /// <summary>The brown pen of the doodles.</summary>
    public const string Ink = "#4a2c17";
    /// <summary>The cream sticker edge round a doodle.</summary>
    public const string Halo = "#f7ead0";
    /// <summary>How far the sticker edge goes out of the pen line, in frame pixels.</summary>
    public const double HaloWidth = 2.2;

    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["k"] = Ink, ["w"] = "#ffffff", ["y"] = "#ffd24a", ["o"] = "#ff9a2e", ["r"] = "#d9463a", ["p"] = "#f2a0a0",
        ["t"] = "#f2cb9b", ["b"] = "#9a6633", ["g"] = "#8fd06a", ["G"] = "#3d7a38", ["s"] = "#c9c4b8", ["S"] = "#8b8678",
        ["i"] = "#c8ecff", ["I"] = "#5c9cc4", ["n"] = "#efe8d4", ["u"] = "#b4bfca", ["U"] = "#66727f",
    };

    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> Entries = new(Load);

    /// <summary>True when the file has a doodle of this id.</summary>
    public static bool Has(string id) => Entries.Value.ContainsKey(id);

    /// <summary>The parts of a doodle, in drawing order, in the 120 x 90 frame of the file (origin at the frame's own 0,0).</summary>
    /// <param name="id">The id after <c>==</c>, e.g. <c>blade1</c>.</param>
    /// <param name="schoolColour">What the token <c>c</c> means: a <c>#rrggbb</c> colour (e.g. <c>Palette.SchoolColour("fire")</c>).</param>
    public static IReadOnlyList<DoodlePart> Parts(string id, string schoolColour)
    {
        var parts = new List<DoodlePart>();
        Read(id, schoolColour, Matrix2D.Identity, parts, 0);
        return parts;
    }

    /// <summary>The parts of a doodle as they are, moved by <paramref name="place"/> and not fitted to the card frame: for a drawing that draws them itself (the gear a wizard wears, in the
    /// wizard's own frame). The twin of the WPF <c>Doodles.Parts</c>.</summary>
    public static IReadOnlyList<DoodlePart> Parts(string id, string schoolColour, Matrix2D place)
    {
        var parts = new List<DoodlePart>();
        Read(id, schoolColour, place, parts, 0);
        return parts;
    }

    /// <summary>
    /// Draw the parts as the WPF <c>DoodlePart.Draw</c> does: first the cream edge under everything (not for details), then the parts in order.
    /// <paramref name="dc"/> is already positioned: the doodle's 0,0 is the current origin.
    /// </summary>
    public static void Draw(DrawingContext dc, IReadOnlyList<DoodlePart> parts)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(parts);
        var halo = SolidColorBrush.Hex(Halo);
        foreach (var p in parts)
        {
            if (p.Detail) continue;
            dc.PushTransform(p.Place);
            // The edge is HaloWidth of frame pixels each side of the pen line; the pen here is in doodle units, so divide by the part's size.
            dc.DrawGeometry(p.Fill is null ? null : halo, RoundPen(halo, p.Width + 2 * HaloWidth / p.Scale), p.Shape);
            dc.Pop();
        }
        foreach (var p in parts)
        {
            dc.PushTransform(p.Place);
            var pen = p.Line is not null && p.Width > 0 ? RoundPen(SolidColorBrush.Hex(p.Line), p.Width) : null;
            dc.DrawGeometry(p.Fill is null ? null : SolidColorBrush.Hex(p.Fill), pen, p.Shape);
            dc.Pop();
        }
    }

    private static Pen RoundPen(Brush brush, double width) => new(brush, width, LineCap.Round, LineJoin.Round);

    private static IReadOnlyDictionary<string, string[]> Load()
    {
        using var stream = typeof(DoodleRender).Assembly.GetManifestResourceStream("doodles.txt")
            ?? throw new InvalidOperationException("The doodles (doodles.txt) are missing from the program.");
        using var reader = new StreamReader(stream);
        var entries = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string? name = null;
        var lines = new List<string>();
        while (reader.ReadLine() is { } raw)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("== ", StringComparison.Ordinal))
            {
                if (name is not null) entries.Add(name, lines.ToArray());
                name = line[3..].Trim();
                lines.Clear();
            }
            else lines.Add(line);
        }
        if (name is not null) entries.Add(name, lines.ToArray());
        return entries;
    }

    private static void Read(string name, string school, Matrix2D outer, List<DoodlePart> parts, int depth)
    {
        if (depth > 6) throw new FormatException($"Doodle '{name}' uses itself.");
        if (!Entries.Value.TryGetValue(name, out var lines)) throw new FormatException($"There is no doodle '{name}'.");

        var m = outer;
        foreach (string line in lines)
        {
            string[] w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double scale = Math.Sqrt(Math.Abs(m.Determinant));
            string Colour(string token) => Resolve(token, school);
            string Rest(int from) => string.Join(' ', w[from..]);
            // `width` is in frame units in the file; the pen here is in shape units and the part's Place scales it, so it stays as written.
            void Add(Geometry g, string? fill, string? pen, double width, bool detail) =>
                parts.Add(new DoodlePart(g, m, scale, fill, pen, width, detail));

            try
            {
                switch (w[0])
                {
                    case "F": Add(Shape(Rest(2)), Colour(w[1]), Ink, 2.2, false); break;
                    case "Q": Add(Shape(Rest(2)), Colour(w[1]), Ink, 1.9, true); break;
                    case "f": Add(Shape(Rest(2)), Colour(w[1]), null, 0, true); break;
                    case "L": Add(Shape(Rest(3)), null, Colour(w[2]), N(w[1]), false); break;
                    case "l": Add(Shape(Rest(3)), null, Colour(w[2]), N(w[1]), true); break;
                    case "W":
                        Add(Shape(Rest(3)), null, Ink, N(w[1]) + 3, false);
                        Add(Shape(Rest(3)), null, Colour(w[2]), N(w[1]), true);
                        break;
                    case "o": Add(Circle(N(w[1]), N(w[2]), N(w[3])), Colour(w[4]), Ink, 2, false); break;
                    case ".": Add(Circle(N(w[1]), N(w[2]), N(w[3])), Colour(w[4]), null, 0, true); break;
                    case "E":
                        double x = N(w[1]), y = N(w[2]), r = N(w[3]);
                        Add(Circle(x, y, r, 1.25), Ink, null, 0, true);
                        Add(Circle(x + r * 0.3, y - r * 0.5, r * 0.36), "#ffffff", null, 0, true);
                        break;
                    case "g":
                        Add(Shape(FormattableString.Invariant($"M{N(w[1])} {N(w[2])} l0 {N(w[3])} l6 0")), null, Ink, 3, false);
                        break;
                    case "T": m = Place(w, 1, outer); break;
                    case "use":
                        Read(w[1], w.Length > 6 ? Resolve(w[6], school) : school, Place(w, 2, m), parts, depth + 1);
                        break;
                    default: throw new FormatException("unknown command");
                }
            }
            catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException)
            {
                throw new FormatException($"Doodle '{name}', line '{line}': {ex.Message}", ex);
            }
        }
    }

    /// <summary>"x y scale [turn]" at <paramref name="from"/>: scale, then turn (degrees), then move, then the outer matrix (as the WPF reader).</summary>
    private static Matrix2D Place(string[] w, int from, Matrix2D outer)
    {
        float s = (float)N(w[from + 2]);
        float turn = w.Length > from + 3 ? (float)N(w[from + 3]) : 0;
        var m = Matrix2D.Multiply(Matrix2D.Scale(s, s), Matrix2D.RotateDegrees(turn));
        m = Matrix2D.Multiply(m, Matrix2D.Translate((float)N(w[from]), (float)N(w[from + 1])));
        return Matrix2D.Multiply(m, outer);
    }

    private static double N(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static Geometry Shape(string path)
    {
        var g = PathGeometry.Parse(path);
        // The toolkit skips a shape whose box is flat (a straight up-down or sideways line has no width or height): give such a line a
        // hair-long stub at its start, hidden inside the round cap of the pen, so its box has a size and the line is drawn.
        var b = g.Bounds(Matrix2D.Identity);
        if (!g.IsEmpty && b.IsEmpty) g.MoveTo(b.X, b.Y).LineTo(b.X + 0.02, b.Y + 0.02);
        return new Geometry(g);
    }

    private static Geometry Circle(double x, double y, double r, double tall = 1)
    {
        double ry = r * tall;
        var g = new PathGeometry();
        g.MoveTo(x - r, y)
         .ArcTo(r, ry, 0, false, true, x + r, y)
         .ArcTo(r, ry, 0, false, true, x - r, y).Close();
        return new Geometry(g);
    }

    private static string Resolve(string token, string school) => token switch
    {
        "c" => school,
        "d" => Mix(school, "#1a1420", 0.66),
        "l" => Mix(school, "#ffffff", 0.66),
        _ when token[0] == '#' => token,
        _ => Named.TryGetValue(token, out var hex) ? hex : throw new FormatException($"unknown colour '{token}'"),
    };

    private static string Mix(string hex, string onto, double amount)
    {
        var a = Color.Parse(hex);
        var b = Color.Parse(onto);
        byte M(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        return $"#{M(a.R, b.R):X2}{M(a.G, b.G):X2}{M(a.B, b.B):X2}";
    }
}

/// <summary>
/// An element that draws one doodle at a size, as the WPF <c>CardPicture</c> does (frame 120 x 90 units, scaled to fit the element; the
/// doodle's 0,0 sits at <see cref="Origin"/>, a point of the frame, since the file's pictures are drawn round 0,0 for small ones).
/// </summary>
public sealed class DoodleView : Element
{
    private IReadOnlyList<DoodlePart>? parts;
    private string builtId = "", builtColour = "";

    /// <summary>The doodle's id in <c>doodles.txt</c>.</summary>
    public string Id { get; set; } = "";

    /// <summary>What the token <c>c</c> in the file means (a <c>#rrggbb</c> colour).</summary>
    public string SchoolColour { get; set; } = "#6b7a7f";

    /// <summary>How many pixels one doodle unit is.</summary>
    public double Scale { get; set; } = 1;

    /// <summary>Where the doodle's 0,0 is, in doodle units from the element's top-left corner (so the pictures drawn round 0,0 sit in the middle).</summary>
    public Point Origin { get; set; } = new(0, 0);

    /// <summary>The absolute pixel of a point in doodle units (for pointing at a spot of the picture).</summary>
    public Point ToPixel(double x, double y) => new(RenderBounds.X + (Origin.X + x) * Scale, RenderBounds.Y + (Origin.Y + y) * Scale);

    protected override Size MeasureOverride(Size availableSize) => Size.Empty;

    public override void OnRender(DrawingContext dc)
    {
        if (Id.Length == 0) return;
        if (parts is null || builtId != Id || builtColour != SchoolColour)
        {
            parts = DoodleRender.Parts(Id, SchoolColour);
            builtId = Id;
            builtColour = SchoolColour;
        }
        var origin = ToPixel(0, 0);
        dc.PushTransform(Matrix2D.Multiply(Matrix2D.Scale((float)Scale, (float)Scale), Matrix2D.Translate((float)origin.X, (float)origin.Y)));
        DoodleRender.Draw(dc, parts);
        dc.Pop();
    }
}
