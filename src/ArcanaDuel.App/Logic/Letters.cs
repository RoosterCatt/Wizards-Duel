namespace ArcanaDuel.App.Logic;

/// <summary>One letter: how wide it is and the lines of it, in a box ten high. The lines are drawn with a broad flat pen.</summary>
public readonly record struct Letter(double Width, string Lines);

/// <summary>
/// Our own hand cut capitals for the buttons, names and numbers of a duel, in the manner of Wizard101's (from the user's pictures): broad, with a low
/// belly on P and A and a high middle on E. No font file. Small letters are capitals a little smaller. Pure, unit-tested.
/// </summary>
public static class Letters
{
    /// <summary>How high a small letter is against a capital.</summary>
    public const double Small = 0.84;
    /// <summary>The breadth of the pen.</summary>
    public const double Pen = 1.9;
    public const double Space = 3.2, Gap = 0.5;

    private static readonly Dictionary<char, Letter> All = new()
    {
        ['A'] = new(7.6, "M.9 10 L3 .9 H4.6 L6.7 10 M1.9 6.9 H5.7"),
        ['B'] = new(6.9, "M1.2 .95 H3.2 C5.9 .95 5.9 4.4 3.2 4.5 H1.2 M3 4.5 C6.8 4.5 6.8 9.05 3.2 9.05 H1.2 M1.2 0 V10"),
        ['C'] = new(6.7, "M6 2.6 C5.2 .2 1.2 -.1 1.2 5 C1.2 10.1 5.2 9.8 6.1 7.3"),
        ['D'] = new(7.4, "M1.2 .95 H2.5 C7.7 .95 7.7 9.05 2.5 9.05 H1.2 M1.2 0 V10"),
        ['E'] = new(6.3, "M6 .95 H1.2 M1.2 0 V10 M1.2 9.05 H6.1 M1.2 4.5 H5.2"),
        ['F'] = new(6.0, "M5.9 .95 H1.2 M1.2 0 V10 M1.2 4.7 H5"),
        ['G'] = new(7.1, "M6.1 2.6 C5.1 .1 1.2 0 1.2 5 C1.2 10.2 6 9.7 6 5.6 H3.8"),
        ['H'] = new(7.1, "M1.2 0 V10 M5.9 0 V10 M1.2 5.7 H5.9"),
        ['I'] = new(2.4, "M1.2 0 V10"),
        ['J'] = new(5.6, "M4.4 0 V6.6 C4.4 9.7 1.6 9.8 .7 7.6"),
        ['K'] = new(6.8, "M1.2 0 V10 M6 .2 L1.7 5.6 M2.9 4.4 L6.2 9.9"),
        ['L'] = new(5.8, "M1.2 0 V10 M1.2 9.05 H5.7"),
        ['M'] = new(8.8, "M1.1 10 L1.9 1 L4.4 7 L6.9 1 L7.7 10"),
        ['N'] = new(7.2, "M1.2 10 V0 M1.2 .9 L6 9.1 M6 10 V0"),
        ['O'] = new(7.7, "M3.85 .95 C.1 .95 .1 9.05 3.85 9.05 C7.6 9.05 7.6 .95 3.85 .95 Z"),
        ['P'] = new(6.6, "M1.2 10 V0 M1.2 .95 H3 C6.9 .95 6.9 6.5 3 6.5 H1.2"),
        ['Q'] = new(7.9, "M3.85 .95 C.1 .95 .1 9.05 3.85 9.05 C7.6 9.05 7.6 .95 3.85 .95 Z M4.5 6.6 L7.2 10.2"),
        ['R'] = new(6.9, "M1.2 10 V0 M1.2 .95 H3 C6.8 .95 6.8 5.7 3 5.7 H1.2 M3.1 5.7 L6 10"),
        ['S'] = new(6.5, "M5.7 2.4 C4.8 .3 1.2 .5 1.2 3 C1.2 5.3 5.6 4.7 5.6 7.1 C5.6 9.7 1.7 9.6 .8 7.4"),
        ['T'] = new(6.5, "M.2 .95 H6.3 M3.25 0 V10"),
        ['U'] = new(7.1, "M1.2 0 V5.9 C1.2 10.1 5.9 10.1 5.9 5.9 V0"),
        ['V'] = new(7.3, "M.9 0 L3.65 9 L6.4 0"),
        ['W'] = new(9.4, "M.9 0 L2.7 8.9 L4.7 2.4 L6.7 8.9 L8.5 0"),
        ['X'] = new(7.0, "M1 .1 L6 9.9 M6 .1 L1 9.9"),
        ['Y'] = new(6.9, "M.9 0 L3.45 5.1 L6 0 M3.45 4.6 V10"),
        ['Z'] = new(6.6, "M.8 .95 H5.6 L1.2 9.05 H6.1"),
        ['0'] = new(6.5, "M3.25 .95 C.3 .95 .3 9.05 3.25 9.05 C6.2 9.05 6.2 .95 3.25 .95 Z"),
        ['1'] = new(4.2, "M.7 2.7 L2.7 1 M2.7 0 V10"),
        ['2'] = new(6.5, "M1 2.9 C1.5 .2 5.5 .4 5.4 3.3 C5.3 5.5 2.4 6.7 1.5 9.05 H6"),
        ['3'] = new(6.5, "M1 2 C2.3 .4 5.3 .6 5.2 2.8 C5.1 4.6 3.5 4.7 2.5 4.7 C4.3 4.7 5.7 5.2 5.6 7 C5.5 9.6 2.1 9.6 .8 8"),
        ['4'] = new(6.7, "M4.5 10 V0 M4.3 .9 L1.1 6.8 H6.3"),
        ['5'] = new(6.5, "M5.7 .95 H1.8 L1.6 4.6 C3.4 3.6 5.6 4.4 5.6 6.7 C5.6 9.6 2.1 9.6 .8 7.9"),
        ['6'] = new(6.6, "M5.1 1 C2.5 1.6 1.2 4.1 1.2 6.4 C1.2 9.9 5.5 9.9 5.5 6.7 C5.5 4.1 2.3 4.1 1.4 6.1"),
        ['7'] = new(6.0, "M.6 .95 H5.2 L2.5 10"),
        ['8'] = new(6.6, "M3.3 .95 C.8 .95 .9 4.4 3.3 4.7 C6.3 5.1 6.2 9.05 3.3 9.05 C.4 9.05 .3 5.1 3.3 4.7 C5.7 4.4 5.8 .95 3.3 .95 Z"),
        ['9'] = new(6.6, "M1.5 9 C4.1 8.4 5.4 5.9 5.4 3.6 C5.4 .1 1.1 .1 1.1 3.3 C1.1 5.9 4.3 5.9 5.2 3.9"),
        [','] = new(2.6, "M1.6 8.2 L1.1 11.3"),
        ['.'] = new(2.6, "M1.3 8.1 V10"),
        ['/'] = new(5.0, "M4.3 -.5 L.8 10.6"),
        ['\''] = new(2.2, "M1.2 0 L1 3"),
        ['-'] = new(4.4, "M.5 5.6 H3.9"),
        ['_'] = new(5.6, "M0 10 H5.6"),
        ['!'] = new(2.6, "M1.3 0 V6.4 M1.3 8.1 V10"),
        ['?'] = new(6.0, "M.9 2.6 C1.5 .2 5.1 .5 5 3.1 C4.9 4.8 3 4.9 3 6.6 M3 8.1 V10"),
        [':'] = new(2.6, "M1.3 3 V4.9 M1.3 8.1 V10"),
        ['+'] = new(6.2, "M3.1 2.8 V8.4 M.4 5.6 H5.8"),
        ['%'] = new(10.4, "M2.95 .95 C.3 .95 .3 5 2.95 5 C5.6 5 5.6 .95 2.95 .95 Z M7.5 5 C4.85 5 4.85 9.05 7.5 9.05 C10.15 9.05 10.15 5 7.5 5 Z M8 .2 L2.5 9.8"),
        ['('] = new(3.6, "M3.2 -.2 C.6 2.6 .6 7.4 3.2 10.2"),
        [')'] = new(3.6, "M.4 -.2 C3 2.6 3 7.4 .4 10.2"),
        ['&'] = new(7.4, "M6.6 9.9 L2 3.4 C.8 .6 4.8 .2 4.5 2.7 C4.2 4.7 1.1 4.9 1.1 7.2 C1.1 9.8 5.4 9.8 6.2 5.8"),
    };

    public static IEnumerable<char> Known => All.Keys;

    /// <summary>Whether every letter of it can be drawn. A name in another alphabet can not.</summary>
    public static bool CanWrite(string text) => text.All(c => c == ' ' || All.ContainsKey(char.ToUpperInvariant(c)));

    /// <summary>Where every letter of a line stands, for capitals ten high, and how wide the line is.</summary>
    public static (IReadOnlyList<(double X, double Size, string Lines)> Placed, double Width) Set(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var placed = new List<(double, double, string)>();
        double x = 0;
        foreach (char c in text)
        {
            if (c == ' ') { x += Space; continue; }
            var letter = All[char.ToUpperInvariant(c)];
            double size = char.IsLower(c) ? Small : 1;
            placed.Add((x, size, letter.Lines));
            x += letter.Width * size + Gap;
        }
        return (placed, Math.Max(0, x - Gap));
    }
}
