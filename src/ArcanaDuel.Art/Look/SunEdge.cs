namespace ArcanaDuel.Art.Look;

/// <summary>The spiky sun edge round a damage card with a damage sun card on it. The stronger that card, the larger the spikes (user 2026-12-22): really small for the weakest, largest for the strongest.</summary>
public static class SunEdge
{
    /// <summary>The damage of the sun cards the six sizes were drawn for.</summary>
    private static readonly int[] Damage = { 100, 125, 175, 225, 275, 300 };
    private static readonly double[] Away = { 5.6, 5.9, 6.3, 6.8, 7.4, 8 }, Length = { 3.6, 5, 6.8, 8.8, 10.9, 13 };

    /// <summary>1 to 6; what lies between two of the drawn ones lies between their sizes. Never more than 6.</summary>
    public static double Size(int damage)
    {
        if (damage <= Damage[0]) return 1;
        for (int i = 1; i < Damage.Length; i++)
            if (damage <= Damage[i]) return i + (double)(damage - Damage[i - 1]) / (Damage[i] - Damage[i - 1]);
        return Damage.Length;
    }

    /// <summary>How far the edge starts outside the card and how long its spikes are, in units of a card 132 wide.</summary>
    internal static (double Away, double Length) Of(double size)
    {
        int i = Math.Clamp((int)size, 1, Damage.Length - 1);
        double t = Math.Clamp(size - i, 0, 1);
        return (Away[i - 1] + (Away[i] - Away[i - 1]) * t, Length[i - 1] + (Length[i] - Length[i - 1]) * t);
    }

    internal static void Draw(PenBox p, double size, double w, double h)
    {
        var (e, length) = Of(size);
        p.F("#e8791a", PenBox.Path(Rim(e, 0, w, h).SelectMany(t => new[] { t.A, t.Tip }), true), 2, true);
        int i = 0;
        foreach (var t in Rim(e, length, w, h)) p.F(i++ % 2 == 1 ? "#ffd21a" : "#e8791a", PenBox.Path(new[] { t.A, t.Tip, t.B }, true), 1.8, true);
    }

    private static List<((double X, double Y) A, (double X, double Y) Tip, (double X, double Y) B)> Rim(double e, double length, double w, double h)
    {
        var all = new List<((double, double), (double, double), (double, double))>();
        void Side(double x0, double y0, double x1, double y1, double nx, double ny)
        {
            int n = (int)Math.Round(Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) / 15);
            double dx = (x1 - x0) / n, dy = (y1 - y0) / n;
            for (int i = 0; i < n; i++)
            {
                double ax = x0 + dx * i, ay = y0 + dy * i, r = length * (.7 + .65 * Shaky.Roll(i * 1.3 + 1 + x0 + y1));
                all.Add(((ax, ay), (ax + dx * .5 + nx * r, ay + dy * .5 + ny * r), (ax + dx, ay + dy)));
            }
        }
        Side(-e, -e, w + e, -e, 0, -1);
        Side(w + e, -e, w + e, h + e, 1, 0);
        Side(w + e, h + e, -e, h + e, 0, 1);
        Side(-e, h + e, -e, -e, -1, 0);
        return all;
    }
}
