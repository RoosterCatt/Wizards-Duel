using System.Globalization;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Art;

/// <summary>One stroke of a drawing: a shape, where it goes, and how it is painted. Without a fill it is a line alone. A <paramref name="Detail"/> has no sticker edge of its own.</summary>
/// <param name="Path">The path as written.</param>
/// <param name="Width">The pen, already in the units of the whole drawing.</param>
/// <param name="Eye">Part of a small eye: drawn plainly, never shaky.</param>
internal readonly record struct ArtPart(string Path, Matrix2D Place, string? Fill, string? Line, double Width, bool Detail, bool Eye)
{
    /// <summary>One plain colour, without light and shadow.</summary>
    public bool Flat { get; init; }
}

/// <summary>
/// The two files of drawings and the rule which one is taken. The old one (<c>doodles.txt</c>) holds the pictures of the cards for the middle look and stays as it is; the new one
/// (<c>wilder.txt</c>) holds everything else and the wild pictures of the cards (<c>wild.*</c>). A new drawing may use an old part, an old drawing never takes a new one.
/// </summary>
public sealed class ArtBook
{
    private readonly Dictionary<string, string[]> _old, _new;

    /// <summary>The book of the game.</summary>
    public static ArtBook Game => Lazily.Value;
    private static readonly Lazy<ArtBook> Lazily = new(() => new ArtBook(Resource("art.doodles.txt"), Resource("art.wilder.txt")));

    public ArtBook(string oldText, string newText) => (_old, _new) = (Read(oldText), Read(newText));

    public IReadOnlyCollection<string> OldNames => _old.Keys;
    public IReadOnlyCollection<string> NewNames => _new.Keys;

    /// <summary>
    /// The drawing for a name. A card (a name of the old file that is no figure, sign or other thing the new file draws anew) is its old drawing in the middle look; with <paramref name="wild"/>
    /// it is its wild one. Everything else is the new drawing. What the new file does not have is the old drawing in the wild lines. Null when neither file has it.
    /// </summary>
    public ArtPick? Pick(string name, bool wild = false)
    {
        if (Look.Pieces.Is(name)) return new ArtPick(name, true, ArtStyle.Wild);
        bool card = _new.ContainsKey("wild." + name);
        if (card && wild) return new ArtPick("wild." + name, true, ArtStyle.Wild);
        if (card && _old.ContainsKey(name)) return new ArtPick(name, false, ArtStyle.Middle);
        if (_new.ContainsKey(name)) return new ArtPick(name, true, ArtStyle.Wild);
        return _old.ContainsKey(name) ? new ArtPick(name, false, ArtStyle.Wild) : null;
    }

    public bool Has(string name) => Pick(name) is not null;

    /// <summary>The strokes in the order they are painted, and how large the drawing was made (1 = drawn in the frame itself; the lines of the wild look go by it).</summary>
    internal (List<ArtPart> Parts, double Size) Parts(ArtPick pick, string school, string wear = "")
    {
        var parts = new List<ArtPart>();
        double size = 1;
        if (pick.New && _new.TryGetValue(pick.Entry, out var lines) && lines.Length > 0 && lines[0].StartsWith("S ", StringComparison.Ordinal)) size = N(lines[0][2..]);
        Add(pick.Entry, pick.New, school, Matrix2D.Identity, parts, 0, wear.Split('|', StringSplitOptions.RemoveEmptyEntries));
        return (parts, size);
    }

    private void Add(string name, bool isNew, string school, Matrix2D outer, List<ArtPart> parts, int depth, string[] wear)
    {
        if (depth > 6) throw new FormatException($"Drawing '{name}' uses itself.");
        string[]? lines = null;
        if (isNew && !_new.TryGetValue(name, out lines)) isNew = false;
        if (lines is null && !_old.TryGetValue(name, out lines)) throw new FormatException($"There is no drawing '{name}'.");

        var m = outer;
        foreach (string line in lines)
        {
            string[] w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double scale = Math.Sqrt(Math.Abs((double)m.M11 * m.M22 - (double)m.M12 * m.M21));
            string Rest(int from) => string.Join(' ', w[from..]);
            string Colour(int at) => ArtColours.Resolve(w[at], school, isNew);
            void Put(string path, string? fill, string? pen, double width, bool detail, bool eye = false) => parts.Add(new ArtPart(path, m, fill, pen, width * scale, detail, eye));
            try
            {
                switch (w[0])
                {
                    case "S": break;     // the size of a new drawing, read above
                    case "F": Put(Rest(2), Colour(1), ArtColours.Ink, 2.2, false); break;
                    case "Q": Put(Rest(2), Colour(1), ArtColours.Ink, 1.8, true); break;
                    case "f": Put(Rest(2), Colour(1), null, 0, true); break;
                    case "L": Put(Rest(3), null, Colour(2), N(w[1]), false); break;
                    case "l": Put(Rest(3), null, Colour(2), N(w[1]), true); break;
                    case "W":
                        Put(Rest(3), null, ArtColours.Ink, N(w[1]) + 3, false);
                        Put(Rest(3), null, Colour(2), N(w[1]), true);
                        break;
                    case "o": Put(Circle(N(w[1]), N(w[2]), N(w[3])), Colour(4), ArtColours.Ink, 2, false); break;
                    case ".": Put(Circle(N(w[1]), N(w[2]), N(w[3])), Colour(4), null, 0, true); break;
                    case "E":
                        double x = N(w[1]), y = N(w[2]), r = N(w[3]);
                        Put(Circle(x, y, r, 1.25), ArtColours.Ink, null, 0, true, true);
                        Put(Circle(x + r * 0.32, y - r * 0.5, r * 0.4), "#ffffff", null, 0, true, true);
                        Put(Circle(x - r * 0.35, y + r * 0.55, r * 0.2), "#ffffff", null, 0, true, true);
                        break;
                    case "g": Put($"M{w[1]} {w[2]} l0 {w[3]} l6 0", null, ArtColours.OldInk, 3, false); break;
                    case "T": m = Place(w, 1, outer); break;
                    case "use": Add(isNew ? Worn(w[1], wear) : w[1], isNew, w.Length > 6 ? Colour(6) : school, Place(w, 2, m), parts, depth + 1, wear); break;
                    default: throw new FormatException("unknown command");
                }
            }
            catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException) { throw new FormatException($"Drawing '{name}', line '{line}': {ex.Message}", ex); }
        }
    }

    /// <summary>A wizard's drawing says where its own hat goes (<c>use gear.hat.fire</c>): another hat it wears goes to the same place, from behind (<c>gear.hat.fire.back</c>) the back of it. One without a drawing changes nothing.</summary>
    private string Worn(string part, string[] wear)
    {
        if (wear.Length == 0 || !part.StartsWith("gear.", StringComparison.Ordinal)) return part;
        string slot = part[..(part.IndexOf('.', 5) + 1)], back = part.EndsWith(".back", StringComparison.Ordinal) ? ".back" : "";
        return wear.FirstOrDefault(w => w.StartsWith(slot, StringComparison.Ordinal) && _new.ContainsKey(w + back)) is { } worn ? worn + back : part;
    }

    private static Matrix2D Place(string[] w, int from, Matrix2D outer)
    {
        float s = (float)N(w[from + 2]);
        var m = Matrix2D.Scale(s, s) * Matrix2D.RotateDegrees(w.Length > from + 3 ? (float)N(w[from + 3]) : 0) * Matrix2D.Translate((float)N(w[from]), (float)N(w[from + 1]));
        return m * outer;
    }

    private static string Circle(double x, double y, double r, double tall = 1) =>
        FormattableString.Invariant($"M{x - r} {y} A{r} {r * tall} 0 1 0 {x + r} {y} A{r} {r * tall} 0 1 0 {x - r} {y} Z");

    private static double N(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static string Resource(string name)
    {
        using var stream = typeof(ArtBook).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"The drawings ({name}) are missing from the program.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static Dictionary<string, string[]> Read(string text)
    {
        var entries = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string? name = null;
        var lines = new List<string>();
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("== "))
            {
                if (name is not null) entries.Add(name, lines.ToArray());
                name = line[3..].Trim().ToString();
                lines.Clear();
            }
            else lines.Add(line.ToString());
        }
        if (name is not null) entries.Add(name, lines.ToArray());
        return entries;
    }
}
