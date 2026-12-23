using static ArcanaDuel.Art.Look.PenBox;

namespace ArcanaDuel.Art.Look;

/// <summary>What stands round the cards in a duel: the ring, the discs, the health ball, the clock, the buttons.</summary>
public static partial class Pieces
{
    // ---- buttons

    /// <summary>A board with a gold rim and a field in the pen's colour, its corner at 0 0.</summary>
    /// <param name="rim">Its rim: gold, paler under the mouse.</param>
    private static Shadow Button(PenBox p, double w, double h, string rim)
    {
        double b = Math.Min(10, h * .17), r = Math.Min(5, h * .09);        // the rim and how far the sides bow, for one 60 high
        p.F(rim, P($"M2 {r} Q{w / 2} {-r * .8} {w - 2} {r * .6} Q{w + r} {h / 2} {w - 3} {h - r * .6} Q{w / 2} {h + r * .8} 4 {h - r * .4} Q{-r * .8} {h / 2} 2 {r} Z"), Math.Min(3, h * .06));
        p.Q("c", P($"M{b} {b * 1.15} Q{w / 2} {b * .6} {w - b} {b * 1.1} Q{w - b * .6} {h / 2} {w - b} {h - b * 1.1} Q{w / 2} {h - b * .6} {b * 1.1} {h - b} Q{b * .6} {h / 2} {b} {b * 1.15} Z"), Math.Min(2.2, h * .045));
        return new Shadow(3, 4, .4);
    }

    // ---- the ring

    /// <summary>How wide the ring is painted, from its middle, for four a side and for more: it is drawn to size.</summary>
    internal const double RingX = 428, WideRingX = 600;

    /// <summary>The slab, two rows of stones, the hoop and the felt. The star lies on it apart, for a global spell may cover its face.</summary>
    private static Shadow Ring(PenBox p, double rx, double ry)
    {
        (double, double) E(double r, double a) => (Math.Cos(a) * rx * r, Math.Sin(a) * ry * r);
        string Oval(double r, double dy = 0) => Path(Enumerable.Range(0, 65).Select(i => E(r, i / 64.0 * 2 * Math.PI)).Select(q => (q.Item1, q.Item2 + dy)), true);
        bool wide = rx > 500;
        string[] stones = { "#d8d0de", "#b8aec8", "#c8c4d8", "#a89cb8" };
        p.F("#6a6078", Oval(1, 24), 5).F("#b8b0c4", Oval(1), 5);
        foreach (var (r0, r1, n, s) in new[] { (.9, 1.0, wide ? 44 : 34, 1), (.795, .9, wide ? 38 : 28, 5) })
            for (int i = 0; i < n; i++)
            {
                double a = (i + .12 * Shaky.Wave(i, s)) / n * 2 * Math.PI, b = (i + 1 + .12 * Shaky.Wave(i + 1, s)) / n * 2 * Math.PI, m = (a + b) / 2;
                p.Q(ArtColours.Mix(stones[(int)Math.Floor(Shaky.Roll(i * 3 + s) * 4)], "#8a7aa0", .86), Path(new[] { E(r1, a), E(r1, m), E(r1, b), E(r0, b), E(r0, m), E(r0, a) }, true), 3);
            }
        p.F("#ffcf3f", Oval(.795), 4.4).Q("c", Oval(.745), 4).Thin(3, "#ffffff59", Oval(.69)).Thin(2.6, "#ffffff47", Oval(.43));
        return new Shadow(10, 18, .35);
    }

    private static Shadow RingFace(PenBox p)
    {
        p.Eye(-24, -4, 15, .2, .5).Eye(24, -6, 12, .2, .5).F("#7a0a2a", "M-28 20 Q4 30 34 16 Q26 42 2 42 Q-22 40 -28 20 Z", 3).Teeth(new[] { (-24.0, 22.0), (4, 26), (30, 18) }, 5, 8);
        return default;
    }

    /// <summary>What a wizard stands on, 58 from its middle, seen from above; it is drawn flat.</summary>
    private static Shadow Disc(PenBox p, bool on)
    {
        p.Disc(0, 0, 58, on ? "#ffd21a" : ArtColours.Mix(p.Colour, "#fff6e0", .72), 4.5).Inner(0, 0, 44, ArtColours.Mix(p.Colour, "#ffffff", .5), ArtColours.WildInk, 2.4);
        for (int i = 0; i < 8; i++) p.At(0, 0, 1, i * 45 + 10, q => q.Thin(3, "#2a123080", "M0 -49 L0 -55"));
        return default;
    }

    // ---- the plate's diamond

    private static Shadow Diamond(PenBox p)
    {
        const string shape = "M1 -38 L38 1 L-1 38 L-38 -1 Z";
        p.F("c", shape, 3.6).At(0, 0, .8, 0, q => q.Thin(2.6, "l", shape));
        return new Shadow(3, 4, .35);
    }

    // ---- the health ball, 100 from its middle

    private static Shadow BallFeet(PenBox p)
    {
        foreach (int s in new[] { -1, 1 })
            p.F("#ffcf3f", P($"M{s * 14} 104 Q{s * 30} 88 {s * 62} 96 Q{s * 98} 108 {s * 112} 84 Q{s * 124} 74 {s * 122} 96 Q{s * 116} 128 {s * 70} 126 L{s * 20} 124 Z"), 3.6).Disc(s * 116, 80, 9, "#d8432a", 3);
        return new Shadow(8, 10, .4);
    }

    /// <summary>The face on the ball. 0 = fine, 1 = hurt, 2 = nearly down, 3 = down.</summary>
    /// <param name="shut">It blinks, or something hits it.</param>
    private static Shadow BallFace(PenBox p, int mood, bool shut)
    {
        const string ink = ArtColours.WildInk;
        if (mood == 3)
        {
            p.Thin(6, "#fffdf0", "M-48 -38 L-22 -14 M-22 -38 L-48 -14 M22 -38 L48 -14 M48 -38 L22 -14").Thin(5, "#fffdf0", "M-24 64 Q0 48 24 64");
            return default;
        }
        double[] left = { 22, 20, 25 }, right = { 18, 17, 22 }, dx = { .2, -.3, 0 }, dy = { .2, .3, -.5 };
        if (shut) p.Thin(7, "#fffdf0", "M-56 -30 Q-34 -20 -14 -30 M16 -32 Q34 -22 52 -32");
        else p.Eye(-34, -30, left[mood], dx[mood], dy[mood], "#ffd21a", mood > 0).Eye(34, -33, right[mood], dx[mood], dy[mood], "#ffd21a");
        switch (mood)
        {
            case 0:
                p.Thin(6, ink, "M-60 -58 L-16 -60 M18 -60 L58 -62").Q("#5a0a1e", "M-46 34 Q0 48 48 30 Q36 78 0 78 Q-36 76 -46 34 Z", 4).Teeth(new[] { (-42.0, 37.0), (0, 44), (44, 33) }, 7, 13);
                break;
            case 1:
                p.Thin(6, ink, "M-60 -52 L-16 -62 M18 -62 L58 -54").Thin(6, ink, "M-32 56 Q-16 44 0 54 Q16 64 32 50");
                break;
            default:
                p.Thin(6, ink, "M-62 -52 L-22 -70 M22 -72 L60 -56").Q("#5a0a1e", "M-34 68 Q0 32 36 64 Q0 60 -34 68 Z", 4).Q("#7fd8ff", "M74 -66 Q88 -46 76 -40 Q62 -44 74 -66 Z", 3).Q("#7fd8ff", "M-82 -56 Q-70 -38 -82 -32 Q-94 -38 -82 -56 Z", 3);
                break;
        }
        return default;
    }

    // ---- the clock, 50 from its middle

    private static Shadow Clock(PenBox p)
    {
        p.F("#ffcf3f", "M-40 -36 Q-58 -52 -40 -58 Q-26 -58 -26 -44 Z", 3).F("#ffcf3f", "M40 -36 Q58 -52 40 -58 Q26 -58 26 -44 Z", 3).Thin(7, ArtColours.WildInk, "M-26 42 L-36 56 M26 42 L36 56");
        p.Disc(0, 0, 50, "#ffcf3f", 4).Disc(0, 0, 41, "c", 3);
        return new Shadow(5, 7, .4);
    }
}
