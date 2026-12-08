namespace ArcanaDuel.App.Logic;

/// <summary>One sign on its way round a wizard.</summary>
/// <param name="Angle">0 = right, a quarter = nearest to us.</param>
/// <param name="Coming">0 = just appeared, 1 = there.</param>
/// <param name="Going">0 = there, 1 = gone.</param>
public readonly record struct SignPlace(ArenaSign Sign, double Angle, double Coming, double Going);

/// <summary>
/// The signs of one ring round one wizard over time: they go round slowly and keep the same distance, a new one pops in, a used one bursts. Knows no clock and
/// no screen: somebody tells it how much time went by. Pure, unit-tested.
/// </summary>
public sealed class SignOrbit
{
    public const double PopMs = 320, BurstMs = 420;
    private const double TurnPerMs = 2 * Math.PI / 26000;

    private sealed class One
    {
        public required ArenaSign Sign;
        public double Offset, Age, Leaving = -1;
    }

    private readonly List<One> _all = new();
    private double _turn;
    private bool _shown;

    /// <param name="start">Where the first one stands.</param>
    public SignOrbit(double start = Math.PI / 2) => _turn = start;

    /// <summary>Whether anything pops in or bursts right now.</summary>
    public bool IsBusy => _all.Any(o => o.Leaving >= 0 || o.Age < PopMs);

    public int Count => _all.Count(o => o.Leaving < 0);

    /// <param name="atOnce">No popping and bursting.</param>
    public void Set(IEnumerable<ArenaSign> signs, bool atOnce = false)
    {
        ArgumentNullException.ThrowIfNull(signs);
        atOnce |= !_shown;
        _shown = true;
        var left = _all.Where(o => o.Leaving < 0).ToList();
        var now = new List<One>();
        foreach (var sign in signs)
        {
            var same = left.FirstOrDefault(o => o.Sign.Key == sign.Key && o.Sign.Look == sign.Look);
            if (same is not null) { left.Remove(same); now.Add(same); }
            else now.Add(new One { Sign = sign, Offset = double.NaN, Age = atOnce ? PopMs : 0 });
        }
        if (atOnce) _all.Clear();
        else
        {
            foreach (var gone in left) gone.Leaving = 0;
            _all.RemoveAll(o => o.Leaving < 0);
        }
        for (int i = 0; i < now.Count; i++)
            if (atOnce || double.IsNaN(now[i].Offset)) now[i].Offset = Place(i, now.Count);
        _all.AddRange(now);
    }

    private static double Place(int i, int n) => i * 2 * Math.PI / n;

    public void Tick(double ms)
    {
        ms = Math.Clamp(ms, 0, 200);
        _turn = (_turn + ms * TurnPerMs) % (2 * Math.PI);
        int n = Count, i = 0;
        foreach (var o in _all)
        {
            o.Age += ms;
            if (o.Leaving >= 0) { o.Leaving += ms; continue; }
            o.Offset += (Place(i++, n) - o.Offset) * (1 - Math.Exp(-ms / 160));       // the others close the gap
        }
        _all.RemoveAll(o => o.Leaving >= BurstMs);
    }

    /// <summary>Where they are now, the farthest first.</summary>
    public IReadOnlyList<SignPlace> Places() =>
        _all.Select(o => new SignPlace(o.Sign, (_turn + o.Offset) % (2 * Math.PI), Math.Clamp(o.Age / PopMs, 0, 1), Math.Clamp(o.Leaving / BurstMs, 0, 1)))
            .OrderBy(p => Math.Sin(p.Angle)).ToArray();
}
