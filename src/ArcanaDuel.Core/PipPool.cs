namespace ArcanaDuel.Core;

/// <summary>
/// A combatant's pips: plain ones, power pips and school pips. A plain pip pays 1. A power pip pays 2 toward a spell of the wizard's
/// own school and 1 toward any other. A school pip does the same and also pays 2 toward a spell of ITS school; and some cards cannot be
/// cast without one (<see cref="Spell.SchoolPips"/>). Shadow pips stand apart: they only pay for what asks for them (<see cref="Spell.ShadowPips"/>).
/// </summary>
/// <remarks>
/// <para>Determinism: the power-pip roll lives in the round engine (which owns the <see cref="IRandom"/>), not here: this type only
/// stores counts and does affordability / spend math. See <see cref="AddPip"/>.</para>
/// <para>Spend rule (PINNED, "fewest pips, then least valuable", [S8]): first exactly the school pips the card asks for, then the rest of
/// the cost with as few pips as possible, and of those the ones worth least: plain, then power, then school pips. No change is given:
/// a pip of 2 that pays the last 1 is gone, but only when nothing smaller is there.</para>
/// </remarks>
public sealed class PipPool
{
    public const int MaxPips = 7;

    /// <summary>What a full pool is worth: seven pips that count two.</summary>
    public const int MostValue = 2 * MaxPips;

    /// <summary>Plain pips (each worth 1).</summary>
    public int PlainPips { get; private set; }

    /// <summary>Power pips (worth 2 toward a same-school spell, 1 off-school).</summary>
    public int PowerPips { get; private set; }

    /// <summary>The school of every school pip, oldest first.</summary>
    public IReadOnlyList<string> SchoolPips => _schools;

    public const int MaxShadowPips = 2;

    /// <summary>Shadow pips. They do not count as one of the seven.</summary>
    public int ShadowPips { get; private set; }

    private string[] _schools;      // never changed in place, so it can be handed out and shared
    private string _own;

    /// <summary>Total number of pips held, at most <see cref="MaxPips"/>.</summary>
    public int Count => PlainPips + PowerPips + _schools.Length;

    /// <param name="ownSchool">The school of the wizard, for what its school pips are worth.</param>
    public PipPool(int startingPips = 0, int startingPowerPips = 0, string ownSchool = "", IReadOnlyList<string>? schoolPips = null, int shadowPips = 0)
    {
        if (startingPips < 0)
            throw new ArgumentOutOfRangeException(nameof(startingPips), "Pip count cannot be negative.");
        if (startingPowerPips < 0)
            throw new ArgumentOutOfRangeException(nameof(startingPowerPips), "Power-pip count cannot be negative.");
        // The better ones take priority within the cap; plain pips fill the rest.
        _own = ownSchool;
        _schools = schoolPips is null ? Array.Empty<string>() : schoolPips as string[] ?? schoolPips.Take(MaxPips).ToArray();
        ShadowPips = Math.Min(shadowPips, MaxShadowPips);
        PowerPips = Math.Min(startingPowerPips, MaxPips - _schools.Length);
        PlainPips = Math.Min(startingPips, MaxPips - _schools.Length - PowerPips);
    }

    /// <summary>Grants one plain pip at the start of a turn, capped at <see cref="MaxPips"/>.
    /// Kept for callers that want a deterministic plain pip with no roll.</summary>
    public void GenerateTurn() => AddPip(power: false);

    /// <summary>Grants one pip of the given kind, capped at <see cref="MaxPips"/>
    /// (a power pip is preferred to a plain one when the cap is hit). False = the pool did not change.</summary>
    public bool AddPip(bool power)
    {
        if (Count >= MaxPips) return power && PlainToPower();      // at the cap a new power pip pushes a plain one out
        if (power) PowerPips++;
        else PlainPips++;
        return true;
    }

    /// <summary>Grants a shadow pip. False = there are as many as there can be.</summary>
    public bool AddShadow()
    {
        if (ShadowPips >= MaxShadowPips) return false;
        ShadowPips++;
        return true;
    }

    /// <summary>Grants a pip of this school. In a full pool it pushes out a plain one, or else a power pip. False = there is neither.</summary>
    public bool AddSchool(string school)
    {
        if (Count >= MaxPips)
        {
            if (PlainPips > 0) PlainPips--;
            else if (PowerPips > 0) PowerPips--;
            else return false;
        }
        _schools = _schools.Append(school).ToArray();
        return true;
    }

    /// <summary>The wizard is of another school for now.</summary>
    internal void Become(string school) => _own = school;

    /// <summary>Turns a plain pip into a power pip. False = there is none.</summary>
    public bool PlainToPower()
    {
        if (PlainPips == 0) return false;
        PlainPips--;
        PowerPips++;
        return true;
    }

    /// <summary>Turns a power pip into a pip of this school. False = there is none.</summary>
    public bool PowerToSchool(string school)
    {
        if (PowerPips == 0) return false;
        PowerPips--;
        _schools = _schools.Append(school).ToArray();
        return true;
    }

    // ---- what they pay ----

    /// <summary>The maximum cost this pool can pay for a spell of the given school match.</summary>
    public int PayableValue(bool sameSchool) => PlainPips + (PowerPips + _schools.Length) * (sameSchool ? 2 : 1);

    /// <summary>What all these pips are worth for this spell.</summary>
    public int PayableValue(Spell spell) => Value(_schools, spell);

    private int Value(string[] schools, Spell spell)
    {
        bool own = spell.SchoolId == _own;
        int value = PlainPips + PowerPips * (own ? 2 : 1);
        foreach (string s in schools) value += own || s == spell.SchoolId ? 2 : 1;
        return value;
    }

    /// <summary>True if this pool can pay <paramref name="cost"/> for a spell of the given school match.</summary>
    public bool CanAfford(int cost, bool sameSchool)
    {
        if (cost < 0) throw new ArgumentOutOfRangeException(nameof(cost), "Cost cannot be negative.");
        return PayableValue(sameSchool) >= cost;
    }

    /// <summary>True if this pool has the shadow pips and the school pips the spell asks for and can pay the rest of its cost with the others.</summary>
    public bool CanAfford(Spell spell) => ShadowPips >= spell.ShadowPips && Without(spell.SchoolPips) is { } rest && Value(rest, spell) >= spell.PipCost;

    /// <summary>The school pips that stay when these are paid, or null when one is missing.</summary>
    private string[]? Without(IReadOnlyList<string> needed)
    {
        if (needed.Count == 0) return _schools;
        if (needed.Count > _schools.Length) return null;
        var rest = _schools.ToList();
        foreach (string s in needed)
            if (!rest.Remove(s)) return null;
        return rest.ToArray();
    }

    /// <summary>Spends pips for a spell of the given school match that asks for no school pips. False = it cannot be paid, nothing changes.</summary>
    public bool TrySpend(int cost, bool sameSchool)
    {
        if (!CanAfford(cost, sameSchool)) return false;
        Pay(cost, powerDouble: sameSchool, _ => sameSchool);
        return true;
    }

    /// <summary>Pays for the spell (see the spend rule). False = it cannot be paid, nothing changes.</summary>
    public bool TrySpend(Spell spell) => TrySpend(spell, out _);

    /// <summary>The same. <paramref name="overpaid"/>: what the pips were worth above the cost. The school pips the card asks for and the
    /// shadow pips do not count.</summary>
    public bool TrySpend(Spell spell, out int overpaid)
    {
        overpaid = 0;
        if (!CanAfford(spell)) return false;
        _schools = Without(spell.SchoolPips)!;
        ShadowPips -= spell.ShadowPips;
        bool own = spell.SchoolId == _own;
        int before = PayableValue(spell);
        Pay(spell.PipCost, powerDouble: own, s => own || s == spell.SchoolId);
        overpaid = before - PayableValue(spell) - spell.PipCost;
        return true;
    }

    /// <summary>The chance that a pip conversion of this rating works: r / (r + 600), so 600 is one in two. Nobody published one, it is OURS.</summary>
    public static double ConversionChance(double rating) => rating <= 0.0 ? 0.0 : rating / (rating + 600.0);

    private void Pay(int cost, bool powerDouble, Func<string, bool> isDouble)
    {
        int schoolTwos = _schools.Count(isDouble);
        int allTwos = schoolTwos + (powerDouble ? PowerPips : 0), allOnes = Count - allTwos;
        int twos = Math.Min(allTwos, cost / 2), ones = cost - 2 * twos;
        if (ones > allOnes) (twos, ones) = (twos + 1, 0);       // the last 1 takes a pip of 2

        int plain = Math.Min(PlainPips, ones);
        int power = powerDouble ? Math.Min(PowerPips, twos) : Math.Min(PowerPips, ones - plain);
        TakeSchools(twos - (powerDouble ? power : 0), isDouble);
        TakeSchools(ones - plain - (powerDouble ? 0 : power), s => !isDouble(s));
        PlainPips -= plain;
        PowerPips -= power;
    }

    /// <summary>Takes school pips of this kind: those of the own school first, then the oldest.</summary>
    private void TakeSchools(int count, Func<string, bool> which)
    {
        for (; count > 0; count--)
        {
            int at = Array.FindIndex(_schools, s => s == _own && which(s));
            if (at < 0) at = Array.FindIndex(_schools, s => which(s));
            _schools = _schools.Where((_, i) => i != at).ToArray();
        }
    }

    /// <summary>Takes pips away, plain ones first, then power pips, then school pips, whatever they are worth. Returns how many were there
    /// to take.</summary>
    public int Lose(int count)
    {
        count = Math.Min(Math.Max(0, count), Count);
        int plain = Math.Min(count, PlainPips);
        int power = Math.Min(count - plain, PowerPips);
        PlainPips -= plain;
        PowerPips -= power;
        TakeSchools(count - plain - power, _ => true);
        return count;
    }

    /// <summary>Phase-0 compatibility overload: spends plain-equivalent pips (no school bonus).</summary>
    public bool TrySpend(int amount) => TrySpend(amount, sameSchool: false);
}
