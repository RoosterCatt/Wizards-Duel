using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Careers;

/// <summary>One light that floats over the ground: red gives health, blue mana.</summary>
public sealed class Wisp
{
    public bool IsMana { get; internal init; }
    public double X { get; internal set; }
    public double Z { get; internal set; }
    /// <summary>0 = not there, 1 = all there.</summary>
    public double Shown { get; internal set; }
    /// <summary>Its own clock, for floating up and down.</summary>
    public double Time { get; internal set; }
    internal double GoneFor;
}

/// <summary>The wisps of the place a wizard is in. Everybody has their own: they are seen and caught at one computer only and never sent. They come to a wizard who needs them, keep away from one who is full, and one
/// that was caught comes back somewhere else after a while.</summary>
public sealed class CareerWisps
{
    public const double Notices = 250, Caught = 56, GoneSeconds = 14;

    private readonly List<Wisp> _all = new();
    private IRandom _dice = new SeededRandom(1);
    private string _at = "";

    public IReadOnlyList<Wisp> All => _all;

    /// <summary>Puts the wisps of a place out, when it is another one than before.</summary>
    internal void In(string key, int count, int seed, bool mana, string place = CareerMap.Square)
    {
        if (key == _at) return;
        _place = place;
        _at = key;
        _all.Clear();
        _dice = new SeededRandom(seed);
        double each = (End - 900) / Math.Max(1, count);
        for (int i = 0; i < count; i++)
        {
            double x = 600 + (i + _dice.NextDouble()) * each;
            _all.Add(new Wisp { IsMana = mana && i % 2 == 1, X = x, Z = AnyZ(x), Time = _dice.NextDouble() * 9 });
        }
    }

    private string _place = CareerMap.Square;
    private double End => CareerWalk.Deep ? PlaceLayout.Of(_place).Roads.DefaultIfEmpty().Max(r => r?.Line.Max(p => p.X) ?? CareerWalk.Right) : CareerWalk.Right;
    private double AnyZ(double x) => CareerWalk.Deep ? PlaceLayout.Of(_place).MiddleAt(x) + (_dice.NextDouble() - .5) * PlaceLayout.RoadWide : CareerWalk.Near + _dice.NextDouble() * (CareerWalk.Far - CareerWalk.Near);

    /// <summary>One moment. Gives the wisps that were caught in it.</summary>
    internal IReadOnlyList<Wisp> Step(double seconds, double x, double z, bool needsHealth, bool needsMana)
    {
        List<Wisp>? caught = null;
        seconds = Math.Clamp(seconds, 0, .1);
        foreach (var w in _all)
        {
            if (w.GoneFor > 0)
            {
                if ((w.GoneFor -= seconds) > 0) continue;
                w.X = 600 + _dice.NextDouble() * (End - 900);
                w.Z = AnyZ(w.X);
            }
            w.Shown = Math.Min(1, w.Shown + seconds * 2);
            w.Time += seconds;
            w.X += Math.Sin(w.Time * .7) * 43 * seconds;
            w.Z += Math.Cos(w.Time * .53) * 56 * seconds;
            bool needs = w.IsMana ? needsMana : needsHealth;
            double dx = x - w.X, dz = z - w.Z, away = Math.Max(1, Math.Sqrt(dx * dx + dz * dz));
            if (needs && away < Notices)
            {
                double step = Math.Min(away, 500 * seconds);
                w.X += dx / away * step;
                w.Z += dz / away * step;
                if (away - step < Caught)
                {
                    (w.GoneFor, w.Shown) = (GoneSeconds, 0);
                    (caught ??= new()).Add(w);
                    if (w.IsMana) needsMana = false; else needsHealth = false;       // one of a kind at a time: the next may not be needed any more
                }
            }
            else if (!needs && away < Notices * .75) { w.X -= dx / away * 200 * seconds; w.Z -= dz / away * 200 * seconds; }
            if (CareerWalk.Deep) (w.X, w.Z) = PlaceLayout.Of(_place).Hold(w.X, w.Z);
            else w.Z = Math.Clamp(w.Z, CareerWalk.Near, CareerWalk.Far);
        }
        return caught is null ? Array.Empty<Wisp>() : caught;
    }
}
