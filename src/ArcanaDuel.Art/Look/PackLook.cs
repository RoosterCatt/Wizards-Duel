using System.Text;
using static ArcanaDuel.Art.Look.PenBox;

namespace ArcanaDuel.Art.Look;

/// <summary>A pack of cards of a draft in the new look, 92 x 132 before it is made larger. It is drawn and not painted, so it is there in the first picture.</summary>
public static class PackLook
{
    public const double W = 92, H = 132;

    /// <summary>Where the top tears off, and where the middle of the emblem is.</summary>
    private const double Tear = 26.4, MarkY = 53;
    private const int Teeth = 9;

    /// <param name="emblem"><c>shadow fusion minion enchant support universal all basic</c>, or <c>school</c>: its round mark is put there by the page.</param>
    /// <param name="top">Only the part that is torn off.</param>
    public static void Draw(IBoard on, double scale, string colour, string emblem, string name, bool top = false)
    {
        string c = ArtColours.Fresh(colour), dark = ArtColours.Mix(c, "#1a081c", .62), light = ArtColours.Mix(c, "#ffffff", .66);
        string shape = top ? Outline(Tear, true) : Outline(H, false);
        on.Push(0, 0, scale);
        if (!top) on.Shape(P($"M7 9 L{W + 1} 9 L{W + 1} {H + 1} L7 {H + 1} Z"), "#1a081c50");
        on.Shape(shape, ArtColours.Halo, ArtColours.Halo, 7);
        // The top is a piece of the same pack: its colour runs only as far as it has come at the tear, and so do the rays.
        string whole = top ? shape + " M89 130 L89 130 Z" : shape;          // a speck where the pack ends: the colour runs over the box of the shape
        on.Shape(whole, $"{light}>{c}");
        on.Shape(shape, null, PaperLook.Ink, 3);
        if (top) on.Shape(P($"M20 17 L38 17 L40.1 {Tear} L26.8 {Tear} Z M55 17 L72 17 L65.2 {Tear} L52.7 {Tear} Z"), "#ffffff26");
        else
        {
            on.Shape("M46 53 L20 17 L38 17 Z M46 53 L55 17 L72 17 Z M46 53 L87 34 L87 54 Z M46 53 L87 74 L87 96 Z M46 53 L72 115 L54 115 Z M46 53 L36 115 L18 115 Z M46 53 L5 92 L5 72 Z M46 53 L5 52 L5 32 Z", "#ffffff26");
            on.Shape("M12 112 L22 100 M20 114 L33 99 M29 114 L41 101 M62 114 L74 100 M71 114 L85 98 M80 114 L87 106", null, "#3c194640", 1.8);
        }
        Band(on, 4, 16, dark);
        if (!top) Band(on, 116, 128, dark);
        on.Shape(top ? P($"M10.3 {Tear} Q11.7 20 18 20 L25 20 Q20.5 22.3 18.2 {Tear} Z") : "M9 60 L10 28 Q11 20 18 20 L25 20 Q17 24 16 34 L15 60 Z", "#ffffff70");
        if (!top)
        {
            if (emblem != "school") Emblem(on, emblem, c, dark);
            double size = Math.Min(13, 13 * 76 / Math.Max(1, on.Wide(name, 13)));
            on.Words(name, W / 2, 94 - size / 2, size, Inked.Title);
        }
        on.Pop();
    }

    /// <summary>The pack from the top to <paramref name="to"/>: teeth at its ends, a little belly, or a torn edge.</summary>
    private static string Outline(double to, bool torn)
    {
        const double step = (W - 6) / Teeth;
        var b = new StringBuilder("M3 16 L3 6 ");
        for (int i = 0; i < Teeth; i++) b.Append(P($"L{3 + step * (i + .5)} 2 L{3 + step * (i + 1)} 6 "));
        b.Append("L89 16 ");
        if (torn)
        {
            b.Append(P($"L88.5 {to} "));
            for (int i = 1; i < 12; i++) b.Append(P($"L{88 - i * 7} {to + (i % 2 == 0 ? 2 : -2)} "));
            return b.Append(P($"L3.5 {to} Z")).ToString();
        }
        b.Append("Q86.5 66 89 116 L89 126 ");
        for (int i = Teeth - 1; i >= 0; i--) b.Append(P($"L{3 + step * (i + .5)} 130 L{3 + step * i} 126 "));
        return b.Append("L3 116 Q5.5 66 3 16 Z").ToString();
    }

    private static void Band(IBoard on, double from, double to, string dark)
    {
        var ribs = new StringBuilder();
        for (double x = 9; x < W - 6; x += 6.2) ribs.Append(P($"M{x} {from + 3} L{x + .6} {to - 3} "));
        on.Shape(ribs.ToString(), null, dark, 1.8);
        double line = from < 60 ? to : from;
        on.Shape(P($"M3 {line} Q46 {line + 1.6} 89 {line}"), null, PaperLook.Ink, 2);
    }

    private static void Emblem(IBoard on, string which, string c, string dark)
    {
        const string ink = PaperLook.Ink;
        on.Push(W / 2, MarkY);
        on.Shape(Circle(0, 0, 21), "#fff4da", ink, 2.6);
        switch (which)
        {
            case "shadow":
                on.Shape("M5 -14 A14 14 0 1 0 14 7 A12 12 0 0 1 5 -14 Z", c, ink, 2.2);
                on.Shape(Star(8, -5, 4.6, 2), "#ffd24a", ink, 1.4);
                break;
            case "fusion":
                foreach (double x in new[] { -5.0, 5.0 })
                {
                    on.Shape(Circle(x, 0, 8), null, ink, 6.4);
                    on.Shape(Circle(x, 0, 8), null, x < 0 ? c : "#ffd24a", 3);
                }
                break;
            case "minion":
                on.Shape("M-5 -8 L-9 -15 M5 -8 L9 -15", null, ink, 2.4);
                on.Shape(Circle(-9, -15, 2.4) + " " + Circle(9, -15, 2.4), "#ffd24a", ink, 1.4);
                on.Shape("M-12 3 Q-12 -10 0 -10 Q12 -10 12 3 Q12 14 0 14 Q-12 14 -12 3 Z", c, ink, 2.2);
                on.Shape(Circle(-4.6, 0, 3.6) + " " + Circle(4.6, 0, 3.6), "#ffffff", ink, 1.4);
                on.Shape(Circle(-4, .6, 1.5) + " " + Circle(5.2, .6, 1.5), ink);
                on.Shape("M-5 7 Q0 11 5 7", null, ink, 1.8);
                break;
            case "enchant":
                on.Shape("M-2 -15 Q0 -2 12 0 Q0 2 -2 15 Q-4 2 -16 0 Q-4 -2 -2 -15 Z", c, ink, 2.2);
                on.Shape("M11 -15 Q12 -10 16 -9 Q12 -8 11 -3 Q10 -8 6 -9 Q10 -10 11 -15 Z", "#ffd24a", ink, 1.4);
                break;
            case "support":
                on.Shape("M-12 -12 L0 -15 L12 -12 Q13 6 0 15 Q-13 6 -12 -12 Z", c, ink, 2.2);
                on.Shape("M-2.6 -10 L2.6 -10 L2.6 -4 L8 -4 L8 1.4 L2.6 1.4 L2.6 7.4 L-2.6 7.4 L-2.6 1.4 L-8 1.4 L-8 -4 L-2.6 -4 Z", "#fffaf0", ink, 1.4);
                break;
            case "universal":
                on.Shape(Star(0, 1, 15.5, 7), "#ffd24a", ink, 2.2);
                break;
            default:
                foreach (int i in which == "all" ? new[] { -1, 0, 1 } : new[] { 0 })
                {
                    on.Push(i * 6, Math.Abs(i) * 1.5, 1, i * 17);
                    on.Shape(PenBox.Box(-6.5, -11, 13, 21, 2.4), "#fffaf0", ink, 1.9);
                    on.Shape(PenBox.Box(-3.8, -8, 7.6, 8, 1.2), i < 0 ? "#3f8ad0" : i > 0 ? "#3f8a49" : c, dark, .8);
                    on.Pop();
                }
                break;
        }
        on.Pop();
    }

    private static string Star(double x, double y, double far, double near) =>
        Path(Enumerable.Range(0, 10).Select(i => (x + Math.Sin(i * Math.PI / 5) * (i % 2 == 0 ? far : near), y - Math.Cos(i * Math.PI / 5) * (i % 2 == 0 ? far : near))), true);

    /// <summary>A box to tick, <paramref name="size"/> wide, for both versions.</summary>
    public static void Tick(IBoard on, double size, bool ticked, bool over = false)
    {
        on.Push(0, 0, size / 24);
        const string box = "M3 4 Q12 2.4 21 3.4 Q21.8 12 20.8 21 Q12 21.8 3.4 20.6 Q2.4 12 3 4 Z";
        on.Shape(box, ArtColours.Halo, ArtColours.Halo, 5.4);
        on.Shape(box, over ? "#fff0a8" : "#fffaf0", PaperLook.Ink, 2.4);
        if (ticked)
        {
            on.Shape("M6.5 11.5 L11 17 L21 2.5", null, PaperLook.Ink, 6.4);
            on.Shape("M6.5 11.5 L11 17 L21 2.5", null, "#5fc04a", 3.4);
        }
        on.Pop();
    }
}
