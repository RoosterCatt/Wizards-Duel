namespace ArcanaDuel.Art;

/// <summary>The lines of the pen: thick and thin as a hand presses, and in the wild look a second loose line beside the first.</summary>
internal static class PenLine
{
    /// <summary>A line that swells and thins; an open one runs out at both ends.</summary>
    public static void Pressed(Ink ink, Stroke.Track track, double width, double seed, double k, double ox, double oy)
    {
        var p = track.Points;
        for (int i = 1; i < p.Length; i++)
        {
            double press = .78 + .42 * Shaky.Wave(i * .09, seed);
            if (!track.Closed && width > 1.2) press *= Math.Min(1, .55 + Math.Min(i, p.Length - i) * .12);
            ink.Line(p[i - 1].X * k + ox, p[i - 1].Y * k + oy, p[i].X * k + ox, p[i].Y * k + oy, width * (press + .12) * k / 2);
        }
    }

    /// <summary>An even line.</summary>
    public static void Even(Ink ink, Stroke.Track track, double width, double k, double ox, double oy)
    {
        var p = track.Points;
        for (int i = 1; i < p.Length; i++) ink.Line(p[i - 1].X * k + ox, p[i - 1].Y * k + oy, p[i].X * k + ox, p[i].Y * k + oy, width * k / 2);
    }

    /// <summary>The second line of the wild look: thin, and it does not follow well.</summary>
    public static void Loose(Ink ink, Stroke.Track track, double seed, double k, double ox, double oy)
    {
        const double width = .95, stray = LooseStray;
        var p = track.Points;
        if (p.Length < 8) return;
        double lastX = 0, lastY = 0;
        for (int i = 0; i < p.Length + (track.Closed ? 6 : 0); i++)
        {
            var v = p[i % p.Length];
            double u = i * .055, x = (v.X + stray * Shaky.Wave(u, seed)) * k + ox, y = (v.Y + stray * Shaky.Wave(u + 31, seed)) * k + oy;
            if (i > 0) ink.Line(lastX, lastY, x, y, width * k / 2);
            (lastX, lastY) = (x, y);
        }
    }

    /// <summary>How far the second line strays.</summary>
    public const double LooseStray = 5.2;

    /// <summary>The widest a pressed line gets, times its width.</summary>
    public const double Swell = 1.32;
}
