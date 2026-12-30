using System;
using System.Collections.Generic;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Where the small duels of a lane are drawn, so that none ever lies over another or over what stands round a wizard (user, 2026-12-29: "Dont let duels overlap please"). Only the picture: where a duel is for the
/// match does not change, and whoever comes out of it walks on from there.
/// </summary>
internal static class LaneRoom
{
    /// <summary>What a duel needs over and under its middle, for one unit of its size: the bars of the back row, and the bars and the stones in front.</summary>
    public const double Up = 148, Down = 92;
    /// <summary>The heads of my guards, and of those who attack me; the bars of theirs, and of mine who attack them.</summary>
    private const double MyHome = 706, MyDuel = 620, TheirHome = 165, TheirDuel = 208;
    private static readonly double[] Sizes = [.92, .86, .8, .74, .68];

    /// <summary>How large things are at this height of the screen, and how far along the lane it is.</summary>
    public static (double Along, double Size) Depth(double y)
    {
        double part = (LaneLook.Near - y) / (LaneLook.Near - LaneLook.Far), along = part / (1.42 - .42 * part);
        return (along, 1.24 / (1 + .42 * along));
    }

    /// <summary>The heights on the screen for the duels of one lane, and how much smaller they are drawn.</summary>
    /// <param name="wanted">Where they are for the match, the nearest to me first.</param>
    /// <param name="mine">My wizard is in a duel in front of this lane.</param>
    /// <param name="theirs">The other wizard is.</param>
    public static (double[] Y, double Small) Spread(IReadOnlyList<double> wanted, bool mine, bool theirs)
    {
        foreach (double small in Sizes) if (Fit(wanted, mine ? MyDuel : MyHome, theirs ? TheirDuel : TheirHome, small) is { } fits) return (fits, small);
        // More than there is room for: side by side as well as it goes.
        var y = new double[wanted.Count];
        for (int i = 0; i < y.Length; i++) y[i] = 620 - 320 * (i + .5) / y.Length;
        return (y, Sizes[^1]);
    }

    private static double[]? Fit(IReadOnlyList<double> wanted, double low, double high, double small)
    {
        double Head(double y) => y - Up * small * Depth(y).Size;
        double Foot(double y) => y + Down * small * Depth(y).Size;
        // The lowest place under which there is still room, the highest one over which there is.
        double Above(double edge) { double y = edge - 60; for (int i = 0; i < 24; i++) y = edge - Down * small * Depth(y).Size; return y; }
        double Below(double edge) { double y = edge + 100; for (int i = 0; i < 24; i++) y = edge + Up * small * Depth(y).Size; return y; }

        int n = wanted.Count;
        var (nearest, farthest) = (new double[n], new double[n]);
        for (int i = 0; i < n; i++) nearest[i] = Above(i == 0 ? low : Head(nearest[i - 1]));
        for (int i = n - 1; i >= 0; i--) farthest[i] = Below(i == n - 1 ? high : Foot(farthest[i + 1]));
        for (int i = 0; i < n; i++) if (nearest[i] < farthest[i]) return null;
        var y = new double[n];
        for (int i = 0; i < n; i++) y[i] = Math.Clamp(wanted[i], farthest[i], nearest[i]);
        // Two that are too close make room for each other, each half of the way.
        for (int i = 1; i < n; i++)
        {
            double over = y[i] - Above(Head(y[i - 1]));
            if (over <= 0) continue;
            y[i - 1] = Math.Clamp(y[i - 1] + over / 2, farthest[i - 1], nearest[i - 1]);
            y[i] = Math.Max(farthest[i], Math.Min(y[i], Above(Head(y[i - 1]))));
            y[i - 1] = Math.Min(nearest[i - 1], Math.Max(y[i - 1], Below(Foot(y[i]))));
        }
        return y;
    }
}
