using System.Text;
using static ArcanaDuel.Art.Look.PenBox;

namespace ArcanaDuel.Art.Look;

/// <summary>How a sheet of paper lies on a page.</summary>
/// <param name="Colour">Of the paper.</param>
/// <param name="Ink">How thick its line is.</param>
/// <param name="Seed">Another number tears it another way.</param>
/// <param name="Ruled">How far apart the lines on it are, 0 = none.</param>
/// <param name="Top">Where the first line is.</param>
/// <param name="Tape">How many strips of tape hold it: none, one in the middle, one near each end.</param>
/// <param name="Edge">The colour of the edge outside the ink.</param>
/// <param name="Lift">How far its shadow falls.</param>
public readonly record struct SheetOf(string Colour = PaperLook.Paper, double Ink = 3.4, int Seed = 0, double Ruled = 0, double Top = 60, int Tape = 0, string? Edge = null, double Lift = 6, double Round = 10);

/// <summary>Sheets of the sketchbook: any size, so they are drawn and not painted.</summary>
public static class PaperLook
{
    public const string Paper = "#fdf1d0", Pale = "#fffaf0", Gold = "#ffcf3f", Ink = "#2a1230", Red = "#a3253b", Blue = "#3a6a8a", Purple = "#6a2a4a", Green = "#3f8a49", Light = "#fff0c8";

    /// <summary>The outline of a sheet: no side is quite straight.</summary>
    public static string Outline(double w, double h, int seed, double round = 10, double rough = 1)
    {
        double r = Math.Min(round, Math.Min(w, h) / 3), much = Math.Min(4, Math.Min(w, h) * .05) * rough;
        double J(int i) => Shaky.Wave(i * 1.9, w * .13 + h * .07 + seed) * much;
        return P($"M{r} {J(1)} Q{w * .3} {J(2) * 1.5} {w * .5} {J(3)} T{w - r} {J(4)} Q{w} {J(5)} {w + J(6)} {r} Q{w + J(7) * 1.5} {h * .5} {w + J(8)} {h - r} Q{w} {h} {w - r} {h + J(9)} Q{w * .5} {h + J(10) * 1.5} {r} {h + J(11)} Q0 {h} {J(12)} {h - r} Q{J(13) * 1.5} {h * .5} {J(14)} {r} Q0 0 {r} {J(1)} Z");
    }

    public static void Sheet(IBoard on, double x, double y, double w, double h, in SheetOf s)
    {
        if (w <= 2 || h <= 2) return;
        string shape = Outline(w, h, s.Seed, s.Round);
        double thin = Math.Min(1, Math.Min(w, h) / 40);
        on.Push(x, y);
        if (s.Lift > 0)
        {
            on.Push(s.Lift * .8, s.Lift);
            on.Shape(shape, "#1a081c5c", "#1a081c5c", s.Ink);
            on.Pop();
        }
        on.Shape(shape, s.Edge ?? ArtColours.Halo, s.Edge ?? ArtColours.Halo, s.Ink + 5.5 * thin);
        on.Shape(shape, $"{ArtColours.Mix(s.Colour, "#fffff4", .6)}>{ArtColours.Mix(s.Colour, "#8a5a80", .87)}", Ink, s.Ink);
        if (h > 26 && w > 40) on.Shape(Hatching(w, h, thin), null, "#3c194633", 1.6);
        on.Shape(Outline(w, h, s.Seed + 7, s.Round, 1.5), null, Ink + "b0", s.Ink * .34);       // the pen went round twice
        if (s.Ruled > 0) on.Shape(Lines(w, h, s.Top, s.Ruled), null, "#5a96d252", 1.6);
        if (s.Tape == 1) Tape(on, w / 2, 0, -2);
        if (s.Tape == 2) { Tape(on, w * .14, 0, -7); Tape(on, w * .86, 0, 6); }
        on.Pop();
    }

    private static readonly Dictionary<(string, double, double, double, double), string> Known = new();

    private static string Keep((string, double, double, double, double) key, Func<string> make)
    {
        lock (Known)
        {
            if (Known.TryGetValue(key, out var made)) return made;
            if (Known.Count > 600) Known.Clear();
            return Known[key] = make();
        }
    }

    /// <summary>Pencil strokes along the lower and the right edge.</summary>
    private static string Hatching(double w, double h, double k) => Keep(("hatch", w, h, k, 0), () =>
    {
        var b = new StringBuilder();
        for (double u = 10; u < w - 20; u += 7) b.Append(P($"M{u} {h - 5} L{u + 9 * k} {h - 5 - (10 + 4 * Shaky.Wave(u * .05)) * k} "));
        for (double u = 26; u < h - 12; u += 7) b.Append(P($"M{w - 5 - (10 + 4 * Shaky.Wave(u * .05, 3)) * k} {u} L{w - 5} {u - 9 * k} "));
        return b.Length == 0 ? "M0 0" : b.ToString();
    });

    private static string Lines(double w, double h, double top, double apart) => Keep(("lines", w, h, top, apart), () =>
    {
        var b = new StringBuilder();
        for (double y = top; y < h - 12; y += apart) b.Append(P($"M10 {y} L{w - 10} {y + Shaky.Wave(y) * 1.5} "));
        return b.Length == 0 ? "M0 0" : b.ToString();
    });

    private static void Tape(IBoard on, double x, double y, double turn)
    {
        on.Push(x, y, 1, turn);
        on.Shape("M-46 -14 L-51 -5 L-46 4 L-51 13 L46 13 L51 4 L46 -5 L51 -14 Z", "#ffe278d1", "#78501459", 2);
        on.Pop();
    }

    // ---- small things on paper

    /// <summary>A box with round corners.</summary>
    public static void Box(IBoard on, double x, double y, double w, double h, double round, string? fill, string? line = null, double width = 0) => on.Shape(PenBox.Box(x, y, w, h, Math.Min(round, Math.Min(w, h) / 2)), fill, line, width);

    public static void Disc(IBoard on, double x, double y, double r, string? fill, string? line = null, double width = 0) => on.Shape(Circle(x, y, r), fill, line, width);

    /// <summary>A bar that shows how much there is of something.</summary>
    public static void Bar(IBoard on, double x, double y, double w, double h, double part, string colour)
    {
        double b = Math.Max(1, h * .17), full = w - 2 * b, u = Math.Clamp(part, 0, 1);
        Box(on, x, y, w, h, h * .42, Ink);
        if (u <= 0) return;
        double wide = Math.Round(Math.Max(h * .4, full * u), 1);
        Box(on, x + b, y + b, wide, h - 2 * b, h * .3, colour);
        if (wide > h) Box(on, x + b + h * .2, y + b + (h - 2 * b) * .14, wide - h * .4, (h - 2 * b) * .25, h * .1, "#ffffff59");
    }

    /// <summary>A line of dashes round an oval.</summary>
    public static string Dashes(double x, double y, double rx, double ry, int count, double share = .62)
    {
        var b = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            double a = i * 2 * Math.PI / count, to = a + share * 2 * Math.PI / count;
            for (int k = 0; k <= 3; k++)
            {
                double v = a + (to - a) * k / 3;
                b.Append(P($"{(k == 0 ? "M" : "L")}{Math.Round(x + rx * Math.Cos(v), 1)} {Math.Round(y + ry * Math.Sin(v), 1)} "));
            }
        }
        return b.ToString();
    }

    /// <summary>The part of a ring that is left, from the top round to the right.</summary>
    public static string Arc(double x, double y, double r, double part)
    {
        if (part >= .999) return Circle(x, y, r);
        double a = part * 2 * Math.PI;
        return P($"M{x} {y - r} A{r} {r} 0 {(part > .5 ? 1 : 0)} 1 {Math.Round(x + r * Math.Sin(a), 2)} {Math.Round(y - r * Math.Cos(a), 2)}");
    }
}
