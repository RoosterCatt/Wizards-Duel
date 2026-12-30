using System.Globalization;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Logic;

/// <summary>What a box of a page is in the new look.</summary>
public enum BoxKind
{
    /// <summary>As the page says it: see-through, a cover over the page, a light sheet of its own colour.</summary>
    Plain,
    /// <summary>A sheet of paper.</summary>
    Sheet,
}

/// <summary>
/// The pages in the new look, for both versions. The pages say their colours for the old look: dark boxes on dark felt with light words. Here every box that was dark becomes a sheet of
/// paper, and the words on it get ink of the same kind (quiet, warning, good), so no page has to know about it. Words on the desk stay light.
/// </summary>
internal static class PageLook
{
    /// <summary>The desk every page lies on.</summary>
    public const string Desk = "#2c6a62";
    public const string Pale = "#fffaf0", Chosen = "#ffdf7a";

    /// <summary>How dark words on paper have to be at least (as the web counts contrast).</summary>
    public const double Contrast = 4.5;

    private static readonly Dictionary<string, string> Inks = new();
    private static readonly Dictionary<(string, bool), (BoxKind, string)> Boxes = new();

    /// <summary>The colour of words on paper for the colour they have on the dark felt (<c>#rrggbb</c> or <c>#aarrggbb</c>; the answer is <c>#rrggbb</c>).</summary>
    public static string OnPaper(string hex)
    {
        lock (Inks) return Inks.TryGetValue(hex, out var made) ? made : Inks[hex] = Ink(hex);
    }

    private static string Ink(string hex)
    {
        var (h, s, l) = Hsl(Six(hex));
        string word = Six(hex);
        if (Between(word, PaperLook.Paper) >= Contrast) return word;
        // Nearly white is the usual ink, a pale grey green the quiet one; a colour stays that colour.
        if (l > .93) return PaperLook.Ink;
        if (s < .32) return l > .85 ? PaperLook.Ink : "#5a4060";
        for (double dark = .42; dark > .05; dark -= .02)
        {
            string tried = Hex(h, Math.Max(s * .85, .55), dark);
            if (Between(tried, PaperLook.Paper) >= Contrast) return tried;
        }
        return PaperLook.Ink;
    }

    /// <summary>What a box of this colour is, and its new colour.</summary>
    /// <param name="onPaper">It lies on paper itself.</param>
    public static (BoxKind Kind, string Colour) Box(string hex, bool onPaper)
    {
        lock (Boxes) return Boxes.TryGetValue((hex, onPaper), out var made) ? made : Boxes[(hex, onPaper)] = Turned(hex, onPaper);
    }

    private static (BoxKind, string) Turned(string hex, bool onPaper)
    {
        if (hex.Length == 9 && int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) < 0xd4) return (BoxKind.Plain, hex);
        string six = Six(hex);
        var (h, s, l) = Hsl(six);
        if (l > .62) return (BoxKind.Sheet, six);
        bool felt = h is > 145 and < 200;
        if (felt && l > .245) return (BoxKind.Sheet, Chosen);
        if (felt || s < .12) return (BoxKind.Sheet, onPaper ? Pale : PaperLook.Paper);
        return (BoxKind.Sheet, Hex(h, Math.Min(.9, s * 1.1 + .1), l > .4 ? .74 : .84));
    }

    /// <summary>The line round a box when it says something: a colour of its own. Null for the usual rims.</summary>
    public static string? Edge(string hex)
    {
        string six = Six(hex);
        if (six is "#d9b558" or "#9c8248" or "#8a7340" or "#5a3a16" or "#f0d27a") return null;
        var (h, s, l) = Hsl(six);
        return s < .2 || l < .3 || h is > 145 and < 200 ? null : Hex(h, Math.Min(1, s + .15), Math.Clamp(l, .45, .65));
    }

    /// <summary>A sheet for a box.</summary>
    /// <param name="round">The corners it had: a disc stays one.</param>
    /// <param name="lifted">It lies on top of the page with a shadow.</param>
    public static void Sheet(IBoard on, double w, double h, string colour, string? edge, double round, bool lifted)
    {
        if (round >= Math.Min(w, h) * .42)
        {
            PaperLook.Box(on, 1, 1, w - 2, h - 2, round, colour, edge ?? ArtColours.WildInk, edge is null ? 2 : 3);
            return;
        }
        bool small = Math.Min(w, h) < 30;
        if (colour.Length == 9) colour = "#" + colour[3..];
        PaperLook.Sheet(on, 1, 1, w - 2, h - 2, new SheetOf(colour, small ? 1.8 : lifted ? 3 : 2.2, (int)(w * 3 + h) % 97, Edge: edge, Lift: lifted ? 6 : small ? 0 : 2.5, Round: small ? 4 : Math.Max(8, round > 12 ? round : 0)));
    }

    /// <summary>The desk under a page.</summary>
    public static void DeskOf(IBoard on, double w, double h, string colour = Desk)
    {
        string box = string.Create(CultureInfo.InvariantCulture, $"M0 0 H{w:0} V{h:0} H0 Z");
        on.Shape(box, ArtColours.Mix(colour, "#0a1020", .5));
        on.Glow(w * .5, h * .4, w * .78, h * .95, colour, 1);
        on.Shape(Strokes(w, h, 0), null, "#ffffff0c", 5);
        on.Shape(Strokes(w, h, 1), null, "#00000016", 7);
    }

    /// <summary>The marks of a dry brush, all one way.</summary>
    private static string Strokes(double w, double h, int which)
    {
        var b = new System.Text.StringBuilder();
        int n = (int)(w * h / 9000);
        for (int i = 0; i < n; i++)
        {
            double x = Roll(i * 2 + which * .37) * (w + 200) - 100, y = Roll(i * 3 + 7 + which * .61) * (h + 100) - 50, l = 40 + 130 * Roll(i * 5 + which);
            b.Append(CultureInfo.InvariantCulture, $"M{x:0} {y:0} l{l:0} {-l * .55:0} ");
        }
        return b.ToString();
    }

    private static double Roll(double s)
    {
        double v = Math.Sin(s * 127.1 + 311.7) * 43758.5453;
        return v - Math.Floor(v);
    }

    /// <summary>The tile of a school: the chosen one in the school's colour, the others pale.</summary>
    public static string Tile(string school, bool chosen) => chosen ? ArtColours.Fresh(school) : ArtColours.Mix(ArtColours.Fresh(school), "#ffffff", .36);

    /// <summary>
    /// The lines a heading has to be cut in and how large, when its words took <paramref name="lines"/> lines there: the cut letters are wider or narrower than the words of the page, so they are
    /// laid anew and shrunk until they fit.
    /// </summary>
    public static (IReadOnlyList<string> Lines, double Size) Lay(Func<string, double, double> wide, string text, double size, double width, int lines)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (double z = size; ; z *= .94)
        {
            var made = new List<string>();
            foreach (string word in words)
                if (made.Count > 0 && wide(made[^1] + " " + word, z) <= width) made[^1] += " " + word;
                else made.Add(word);
            if (z < size * .4 || made.Count <= lines && made.All(l => wide(l, z) <= width)) return (made, z);
        }
    }

    /// <summary>Whether words that take more than one line are a heading: a sentence is not.</summary>
    public static bool IsLongHeading(string text) => !text.EndsWith('.') && !text.EndsWith('?') && !text.Contains(". ");

    /// <summary>How the words of a heading are filled: yellow, or in a colour when that says something.</summary>
    public static Inked Heading(string hex)
    {
        var (h, s, l) = Hsl(Six(hex));
        if (s < .3 || l > .9 || l < .25 || h is > 30 and < 62) return Inked.Title;
        return new Inked(Hex(h, .85, .72), null, Hex(h, .85, .5), Halo: Inked.Title.Halo);
    }

    /// <summary>The words on a button: the chosen one of a row is brighter.</summary>
    public static Inked OnButton(bool chosen, bool over) => chosen || over ? new Inked("#ffffff", null, "#fff08a") : Inked.Gold;

    /// <summary>The colour of a button: one to press, one that is not chosen, the chosen one.</summary>
    public static string Button(bool bright, bool chosen) => chosen ? "#d8432a" : bright ? PaperLook.Red : PaperLook.Purple;

    /// <summary>A board of a page that was given its size and its letters, or (with <paramref name="openTab"/>) a tab of the page.</summary>
    public static void Board(IBoard on, string text, double w, double h, double letters, string colour, bool enabled, bool over, bool down, bool chosen, bool? openTab)
    {
        if (openTab is not { } open)
        {
            DuelLook.Button(on, "", w, h, colour, enabled, over || chosen, down, 0);
            double wide = Math.Max(1, on.Wide(text, letters)), z = Math.Min(letters, letters * (w - h * .5) / wide);
            on.Words(text, w / 2, h / 2 - z / 2 + (down ? h * .035 : 0), z, !enabled ? Inked.Grey : OnButton(chosen, over));
            return;
        }
        DuelLook.Tab(on, w, h, colour, open, over);
        double face = h * .98, free = w - face - 22, size = Math.Min(letters, letters * free / Math.Max(1, on.Wide(text, letters)));
        on.Words(text, face, h * .5 - size / 2, size, DuelLook.OnTab(open, over), 0);
    }

    /// <summary>The cog of the settings on its board: gold like the letters.</summary>
    public static void Cog(IBoard on, double w, double h, bool over, bool down)
    {
        DuelLook.Button(on, "", w, h, PaperLook.Purple, true, over, down, 0);
        var shape = new System.Text.StringBuilder();
        for (int i = 0; i < 32; i++)
        {
            double turn = (i - .5) * Math.PI / 16, r = i % 4 < 2 ? 17.5 : 12.5;
            shape.Append(CultureInfo.InvariantCulture, $"{(i == 0 ? "M" : "L")}{Math.Cos(turn) * r:0.##} {Math.Sin(turn) * r:0.##} ");
        }
        on.Push(w / 2, h / 2 + (down ? h * .035 : 0), h / 60);
        on.Shape(shape + "Z", over ? "#fff6c8>#ffcf3f" : "#ffe06a>#f0a020", PaperLook.Ink, 3.6);
        PaperLook.Disc(on, 0, 0, 5.6, "#5a2a6a", PaperLook.Ink, 3);
        on.Pop();
    }

    // ---- scroll bars: a faint groove and a bar of the colour of the buttons
    public const string Groove = "#382a1230", Grip = "#8a3a5e", GripOver = "#c03a4e";

    /// <summary>Behind the name of a spell in the log, and its ink.</summary>
    public const string SpellGround = "#ffdf86", SpellInk = "#4a1c50";

    /// <summary>The colour of a tab, by its words.</summary>
    public static string TabColour(string words) => words switch
    {
        "Gear" or "Rules" => "#d8432a",
        "Cards" or "Stats" or "Wizard stats" => "#3a8fcb",
        "Potions" or "Deck" => "#7348c4",
        "Sell" or "Settings" => "#3f9e49",
        _ => "#d3a013",
    };

    /// <summary>How much room the face of a tab takes at its left.</summary>
    public const double TabFace = 44;

    // ---- the posters of the modes
    /// <summary>The paper of the poster at this place of the list.</summary>
    public static string Poster(int index) => (index % 4) switch { 0 => "#f8d9d2", 1 => "#fbeab4", 2 => "#ddd5f6", _ => "#d2ebdd" };

    /// <summary>The line round the poster that is chosen.</summary>
    public const string PosterChosen = "#e0452c";

    // ---- the map of a run
    /// <summary>The line of a road: its colour, its width and how long its dashes are.</summary>
    public static (string Colour, double Wide, double Dash) Road(bool taken, bool open) => taken ? ("#d8432a", 9, 18) : open ? ("#5a3416", 8, 16) : ("#a07a50", 5, 14);

    /// <summary>The sheet of a place on the map.</summary>
    public static string Spot(bool open, bool done) => done ? "#cfc49c" : open ? "#ffe06a" : "#fffdf6";

    // ---- colours

    private static string Six(string hex) => hex.Length == 9 ? "#" + hex[3..].ToLowerInvariant() : hex.ToLowerInvariant();

    private static (double R, double G, double B) Rgb(string six)
    {
        int v = int.Parse(six.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((v >> 16 & 255) / 255.0, (v >> 8 & 255) / 255.0, (v & 255) / 255.0);
    }

    internal static (double H, double S, double L) Hsl(string six)
    {
        var (r, g, b) = Rgb(six);
        double hi = Math.Max(r, Math.Max(g, b)), lo = Math.Min(r, Math.Min(g, b)), l = (hi + lo) / 2, d = hi - lo;
        if (d < 1e-6) return (0, 0, l);
        double s = d / (1 - Math.Abs(2 * l - 1)), h = hi == r ? (g - b) / d % 6 : hi == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((h * 60 + 360) % 360, s, l);
    }

    private static string Hex(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        var (r, g, b) = (int)(h / 60) switch { 0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x), 3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x) };
        int V(double v) => (int)Math.Round(Math.Clamp(v + m, 0, 1) * 255);
        return $"#{V(r):x2}{V(g):x2}{V(b):x2}";
    }

    /// <summary>How well one colour reads on another, 1 to 21.</summary>
    internal static double Between(string a, string b)
    {
        double Bright(string c)
        {
            var (r, g, bl) = Rgb(Six(c));
            double F(double v) => v <= .03928 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
            return .2126 * F(r) + .7152 * F(g) + .0722 * F(bl);
        }
        double x = Bright(a), y = Bright(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}
