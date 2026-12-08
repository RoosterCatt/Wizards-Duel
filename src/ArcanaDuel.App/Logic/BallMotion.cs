namespace ArcanaDuel.App.Logic;

/// <summary>How the health ball moves: the liquid runs to where it belongs, a blow shakes the glass, below a quarter it has cracks. Knows no clock and no screen.
/// Pure, unit-tested.</summary>
public sealed class BallMotion
{
    /// <summary>Below this share of the health the glass has cracks. Theirs cracks too when it gets dangerous; where exactly is OURS.</summary>
    public const double CrackBelow = 0.25;

    private double _shown, _target;
    private bool _known;

    public int Max { get; private set; } = 1;
    /// <summary>The number on the glass.</summary>
    public int Health => (int)Math.Round(_shown);
    /// <summary>How full it is, 0 to 1.</summary>
    public double Level => Math.Clamp(_shown / Max, 0, 1);
    /// <summary>1 right after a blow, then down to 0.</summary>
    public double Shake { get; private set; }
    /// <summary>1 right after a heal, then down to 0.</summary>
    public double Shine { get; private set; }
    public bool IsCracked => _known && _target > 0 && _target < CrackBelow * Max;
    public bool IsEmpty => _known && _target <= 0;
    public double Ms { get; private set; }

    /// <returns>True when this is what cracked the glass.</returns>
    public bool Set(int health, int max, bool atOnce = false)
    {
        bool was = IsCracked || IsEmpty;
        double before = _target;
        (_target, Max) = (Math.Max(0, health), Math.Max(1, max));
        if (!_known || atOnce) _shown = _target;
        else if (_target < before) Shake = Math.Clamp(0.35 + (before - _target) / Max * 2, Shake, 1);
        else if (_target > before) Shine = 1;
        bool first = !_known;
        _known = true;
        return !first && !was && IsCracked;
    }

    public void Tick(double ms)
    {
        ms = Math.Clamp(ms, 0, 200);
        Ms += ms;
        _shown += (_target - _shown) * (1 - Math.Exp(-ms / 150));
        if (Math.Abs(_target - _shown) < 0.5) _shown = _target;
        Shake = Math.Max(0, Shake - ms / 550);
        Shine = Math.Max(0, Shine - ms / 900);
    }
}
