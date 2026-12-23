namespace ArcanaDuel.Art;

/// <summary>The unsteady hand: always the same for the same number, so a drawing looks the same every time. Never a clock and never the dice of a duel.</summary>
internal static class Shaky
{
    /// <summary>0 to 1.</summary>
    public static double Roll(double s)
    {
        double v = Math.Sin(s * 127.1 + 311.7) * 43758.5453;
        return v - Math.Floor(v);
    }

    /// <summary>A smooth wave from -1 to 1 along <paramref name="x"/>.</summary>
    public static double Wave(double x, double seed = 0)
    {
        double i = Math.Floor(x), f = x - i, u = f * f * (3 - 2 * f), a = Roll(i + seed * 57.3), b = Roll(i + 1 + seed * 57.3);
        return (a + (b - a) * u) * 2 - 1;
    }
}
