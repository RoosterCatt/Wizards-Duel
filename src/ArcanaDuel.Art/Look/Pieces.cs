using System.Globalization;
using static ArcanaDuel.Art.Look.PenBox;

namespace ArcanaDuel.Art.Look;

/// <summary>A dark copy of a drawing a little aside, painted under it, and the colour of its sticker edge when that is not paper.</summary>
internal readonly record struct Shadow(double X, double Y, double Strength, string? Halo = null);

/// <summary>
/// The parts of the screens that are drawn by code because their size changes: frames, boards, buttons, plates. Each has a name that says everything about it, <c>ui/card/58/#d8432a</c>, so it is
/// painted and kept like any drawing (<see cref="PictureStore{T}"/>). Units: those the piece is drawn in; its 0 0 is what the caller puts somewhere.
/// </summary>
public static partial class Pieces
{
    private const string Start = "ui/";

    public static bool Is(string name) => name.StartsWith(Start, StringComparison.Ordinal);

    internal static (List<ArtPart> Parts, Shadow Shadow) Make(ArtBook book, string name, string colour)
    {
        var w = name[Start.Length..].Split('/');
        double N(int i) => i < w.Length ? double.Parse(w[i], NumberStyles.Float, CultureInfo.InvariantCulture) : 0;
        string S(int i) => i < w.Length ? w[i] : "";
        var p = new PenBox(colour);
        var shadow = w[0] switch
        {
            "card" => Card(p, N(1), S(2), S(3)),
            "knobs" => Knobs(p),
            "sun" => Sun(p, N(1)),
            "pips" => Plain(p, q => q.F("c", "M-18 -16.5 L18 -16.5 L0 16.5 Z", 2.8)),
            "sign" => SchoolSign(book, p, S(1), S(2), S(3), S(4)),
            "medal" => Plain(p, q => Medal(book, q, S(1))),
            "accuracy" => Plain(p, q => q.Disc(0, 0, 14.5, "c", 2.6).Inner(0, 0, 11.6, null, "#ffd24a", 1.8)),
            "kind" => Plain(p, q => q.F("c", Box(-13, -13, 26, 26, 5), 2.8)),
            "letter" => Plain(p, q => q.Disc(0, 0, 9.5, "c", 2.4)),
            "modes" => Plain(p, q => q.Disc(-17, 0, 7.6, S(1) == "0" ? "#5a5266" : "#3f8ad0", 2.2).Disc(17, 0, 7.6, S(2) == "0" ? "#5a5266" : "#d8322c", 2.2).F("c", "M-14 0 L-8 -8 L8 -8 L14 0 L8 8 L-8 8 Z", 2.4)),
            "back" => Back(book, p),
            "count" => Plain(p, q => q.Disc(0, 0, 17, "#ffd21a", 3).Disc(0, 0, 13, "c", 2.2)),
            "button" => Button(p, N(1), N(2), S(3)),
            "ring" => Ring(p, N(1), N(2)),
            "ringstar" => Plain(p, q => q.F("c", StarShape, 5)),
            "ringface" => RingFace(p),
            "disc" => Disc(p, S(1) == "1"),
            "diamond" => Diamond(p),
            "ballfeet" => BallFeet(p),
            "ballface" => BallFace(p, (int)N(1), S(2) == "1"),
            "clock" => Clock(p),
            "gear" => Gear(book, p, w),
            "fx" => Spell(p, S(1)),
            _ => throw new FormatException($"There is no piece '{name}'."),
        };
        return (p.Parts, shadow);
    }

    private static Shadow Plain(PenBox p, Action<PenBox> draw)
    {
        draw(p);
        return default;
    }

    /// <summary>The name of a gear piece put together from its parts, laid one on the other. The first is the piece itself.</summary>
    public static string GearName(IEnumerable<(string Part, string Colour, double X, double Y, double Scale, double Turn)> parts) =>
        "ui/gear" + string.Concat(parts.Select(q => P($"/{q.Part}/{q.Colour}/{q.X}/{q.Y}/{q.Scale}/{q.Turn}")));

    private static Shadow Gear(ArtBook book, PenBox p, string[] w)
    {
        double N(int i) => double.Parse(w[i], NumberStyles.Float, CultureInfo.InvariantCulture);
        for (int i = 1; i + 5 < w.Length; i += 6)
        {
            int at = i;
            p.At(N(at + 2), N(at + 3), N(at + 4), N(at + 5), q => q.Use(book, w[at], 0, 0, 1, w[at + 1]));
        }
        return default;
    }

    /// <summary>A school's round mark, 20 from its middle to its edge.</summary>
    private static void Medal(ArtBook book, PenBox p, string school)
    {
        p.Disc(0, 0, 20, "c", 2.4).Inner(0, 0, 16.4, null, "#ffe9a8", 1.3);
        if (book.Has("school." + school)) p.Use(book, "school." + school, 0, .2, .86);
    }

    // ---- cards, 132 x 198

    internal const double CardW = 132, CardH = 198;

    /// <summary>The frame of a card: its board, the paper behind the picture, the ground, the sheet for the words and the band for the name.</summary>
    /// <param name="words">How high the sheet for the words is.</param>
    /// <param name="maker">The colour of the second school of a card made out of two, or empty.</param>
    /// <param name="edge">The colour of the edge round it all, or empty for paper: gold for a treasure card, yellow for the one that is picked up.</param>
    private static Shadow Card(PenBox p, double words, string maker, string edge)
    {
        string c = p.Colour;
        double foot = 184.5, top = foot - words, ground = top - 7;       // where the sheet ends, where it starts, and the lower edge of the picture
        p.F("c", Box(0, 0, CardW, CardH, 11), 3, true);
        if (maker.Length > 0)
        {
            p.Fill(maker, "M131 46 L131 187 Q131 197 121 197 L11 197 Q1 197 1 187 L1 146 Z", true);
            p.Thin(2, "#ffe27a", "M1 146 L131 46");
        }
        for (int i = 0; i < 9; i++)
            p.Thin(1.4, ArtColours.Mix(c, "#ffffff", .8), P($"M{6 + i * 15} {3 + Shaky.Roll(i) * 4} L{7 + i * 15 + Shaky.Wave(i) * 3} {193 - Shaky.Roll(i + 3) * 6}"));

        // The paper behind the picture with its rays, and the ground the picture stands on.
        double h = ground - 24;
        p.Q(ArtColours.Mix(c, "#fff1c0", .35), Box(8, 24, 116, h, 6), 2.4, true);
        for (int i = 0; i < 14; i++)
        {
            double a = i / 14.0 * 2 * Math.PI, mid = 24 + h * .51;
            (double, double) To(double v) => (Math.Clamp(66 + Math.Cos(v) * 150, 9.5, 122.5), Math.Clamp(mid + Math.Sin(v) * 120, 25.5, ground - 1.5));
            p.Fill(ArtColours.Mix(c, "#fff8dc", .16), Path(new[] { (66, mid), To(a), To(a + .22) }, true), true);
        }
        double g = ground - Math.Min(17, h * .19);
        p.Q(ArtColours.Mix(c, "#fff1c0", .72), P($"M8.8 {g} Q40 {g - 10} 66 {g - 4} Q100 {g + 2} 123.2 {g - 8} L123.2 {ground - 6} Q123.2 {ground - .8} 118 {ground - .8} L14 {ground - .8} Q8.8 {ground - .8} 8.8 {ground - 6} Z"), 1.8);
        p.Q("#fff6dc", Box(8, top, 116, words, 6), 2.4, true);
        p.F(ArtColours.Mix(c, "#fff0a0", .75), "M-3 5 Q66 -7 135 5 L132 23 Q66 12 0 23 Z", 2.6);
        return new Shadow(4, 6, .4, edge.Length > 0 ? edge : null);
    }

    /// <summary>The knobs on the corners of a treasure card's gold edge.</summary>
    private static Shadow Knobs(PenBox p)
    {
        foreach (var (x, y) in new[] { (-3.0, -3.0), (CardW + 3, -3), (-3, CardH + 3), (CardW + 3, CardH + 3) }) p.Disc(x, y, 6.5, "c");
        return default;
    }

    private static Shadow Sun(PenBox p, double size)
    {
        SunEdge.Draw(p, size, CardW, CardH);
        return new Shadow(4, 6, .35);
    }

    private const string StarShape = "M4 -128 L40 -42 L128 -34 L58 20 L84 110 L2 62 L-80 112 L-58 22 L-128 -36 L-38 -42 Z";
    internal static readonly string[] SevenSchools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    /// <summary>The back of every card: a night-blue field, rings, a star with a grin and the seven schools round it.</summary>
    private static Shadow Back(ArtBook book, PenBox p)
    {
        p.F("#ffb01a", Box(0, 0, CardW, CardH, 11), 3.2, true).F("c", Box(8, 8, 116, 182, 7), 2.6, true);
        for (int i = 0; i < 5; i++) p.Thin(3, "#5a48c0", Circle(66, 86, 17 + i * 9));
        for (int i = 0; i < SevenSchools.Length; i++)
        {
            double a = (-90 + i * 360.0 / 7) * Math.PI / 180;
            string school = SevenSchools[i];
            var medal = new PenBox(ArtColours.School(school)!);
            Medal(book, medal, school);
            p.At(66 + Math.Cos(a) * 46, 86 + Math.Sin(a) * 58, .48, 0, q => q.Take(medal));
        }
        p.At(66, 86, .4, 8, q => q.F("#ffd21a", StarShape, 7));
        p.Eye(56, 83, 8, .3, .3).Eye(76, 82, 6.4, .3, .3).F("#7a0a2a", "M53 96 Q68 101 81 94 Q77 108 66 108 Q55 106 53 96 Z", 2).Teeth(new[] { (55.0, 97.0), (67, 100), (79, 95) }, 4, 4);
        return new Shadow(4, 6, .4);
    }
}
