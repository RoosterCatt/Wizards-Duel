using static ArcanaDuel.Art.Look.PenBox;

namespace ArcanaDuel.Art.Look;

/// <summary>What flies, bursts and falls when a spell is cast: 100 from the middle to the farthest point.</summary>
public static partial class Pieces
{
    private static Shadow Spell(PenBox p, string what)
    {
        string c = p.Colour, light = ArtColours.Mix(c, "#ffffff", .55), pale = ArtColours.Mix(c, "#ffffff", .22);
        switch (what)
        {
            case "burst":
                p.F("c", Spikes(100, 56, 13, 1), 4.5).Fill(light, Spikes(74, 42, 13, 1), true).Fill(pale, Spikes(52, 29, 13, 1), true).Fill("#fffdf0", Spikes(32, 17, 13, 1), true);
                return new Shadow(6, 8, .3);
            case "blast":
                // Behind a number: nothing pale in it.
                p.F("c", Spikes(100, 56, 13, 1), 4.5).Fill(ArtColours.Mix(c, "#ffc08a", .6), Spikes(70, 40, 13, 1), true);
                return new Shadow(6, 8, .3);
            case "spark":
                p.F(light, "M6 -100 Q14 -26 96 -10 Q22 12 6 98 Q-14 20 -98 8 Q-20 -14 6 -100 Z", 15).Fill("#fffdf0", "M4 -48 Q8 -12 46 -4 Q10 4 4 40 Q-6 8 -40 2 Q-8 -8 4 -48 Z", true);
                return default;
            case "heart":
                p.F("c", "M2 -46 Q-28 -92 -72 -70 Q-112 -42 -84 8 Q-58 52 4 92 Q62 54 88 4 Q110 -46 70 -72 Q28 -90 2 -46 Z", 13)
                    .Fill(light, "M-70 -34 Q-66 -58 -42 -58 Q-54 -46 -58 -22 Z", true).Thin(8, ArtColours.WildInk, "M-18 14 Q6 36 32 10");
                return default;
            case "cloud":
                p.F("c", "M-74 42 Q-110 34 -98 4 Q-88 -22 -58 -18 Q-52 -54 -14 -52 Q20 -54 28 -26 Q64 -40 76 -8 Q110 -4 98 26 Q92 42 70 42 Q0 50 -74 42 Z", 5.5)
                    .Fill(light, "M-46 -16 Q-40 -42 -12 -42 Q-32 -30 -34 -8 Z", true).Thin(3, ArtColours.Mix(c, ArtColours.WildInk, .6), "M-60 30 Q-20 38 16 32 M36 30 L62 28");
                return new Shadow(5, 7, .3);
            case "teeth":
                // A ring of teeth on the floor, seen from above and in front.
                p.F("c", Oval(100, 58) + " " + Oval(80, 44), 5);
                for (int i = 0; i < 11; i++)
                {
                    double a = (i + .5) * 2 * Math.PI / 11;
                    (double X, double Y) On(double v, double r) => (Math.Cos(v) * 90 * r, Math.Sin(v) * 51 * r);
                    p.F("#fffbe6", Path(new[] { On(a - .2, 1), On(a + .03, .46), On(a + .2, 1) }, true), 4);
                }
                return new Shadow(4, 6, .3);
            default: throw new FormatException($"There is no spell piece '{what}'.");
        }
    }

    private static string Oval(double rx, double ry) => P($"M{-rx} 0 A{rx} {ry} 0 1 0 {rx} 0 A{rx} {ry} 0 1 0 {-rx} 0 Z");

    /// <summary>A star with uneven points.</summary>
    private static string Spikes(double far, double near, int points, double seed) => Path(Enumerable.Range(0, points * 2).Select(i =>
    {
        double a = (i + (i % 2 == 0 ? .35 * Shaky.Wave(i * 1.3, seed) : 0)) * Math.PI / points - 1.4, r = i % 2 == 0 ? far * (.76 + .24 * Shaky.Roll(i + seed)) : near * (.88 + .2 * Shaky.Roll(i + seed + 9));
        return (Math.Cos(a) * r, Math.Sin(a) * r);
    }), true);
}
