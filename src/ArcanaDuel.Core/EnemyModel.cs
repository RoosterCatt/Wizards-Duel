namespace ArcanaDuel.Core;

/// <summary>What <see cref="EnemyModel.Predict"/> expects the enemy to do: a hit of <paramref name="Damage"/> of
/// <paramref name="School"/>, <paramref name="Turn"/> own-turns from now (1 = it can hit next turn). Damage 0 = the
/// model has seen too little to say, and the planner's own flat guess should stand.</summary>
public readonly record struct PredictedHit(int Turn, double Damage, string School);

/// <summary>
/// One enemy, as Hard has SEEN it fight (fed the duel's events by <see cref="HardAiController"/> through
/// <see cref="IDuelWatcher"/>). It remembers only what a player could see: the schools it hits with, how big its
/// attacks are (pip value and damage), and how often it shields, heals, blades or traps. From that it
/// <see cref="Predict"/>s the enemy's next big hit so the planner shields the right school, holds a counter for a
/// saved-up hit and heals before — not after — a charged one. Pure: it rolls nothing and decides nothing itself.
///
/// <para><b>Determinism:</b> the schools it has seen are kept in FIRST-SEEN order, and ties in "most hit with" break
/// by that order — never by a dictionary's hash order — so the same fight gives the same prediction on every machine.</para>
/// </summary>
public sealed class EnemyModel
{
    private readonly string _ownSchool;
    private readonly List<string> _schoolsSeen = new();          // first-seen order (deterministic)
    private readonly Dictionary<string, int> _schoolHits = new();

    private int _casts;
    private int _attacks, _shields, _heals, _blades, _traps;
    private double _pipSum;           // summed pip value of attacks
    private double _damagePerPipSum;  // summed (attack damage / pip value)
    private int _damagePerPipN;

    // Priors (Task 2.3): a starting picture before the fight shows anything. Null here means a blank model.
    private readonly IReadOnlyList<string> _priorSchools;
    private readonly double _priorAvgPips;
    private readonly double _priorPerPip;   // observed damage-per-pip from past fights; 0 = none known

    public EnemyModel(string ownSchool, HabitPrior? prior = null)
    {
        _ownSchool = ownSchool;
        _priorSchools = prior?.FavouriteSchools ?? Array.Empty<string>();
        _priorAvgPips = prior?.AvgPipsBeforeBigHit ?? 0.0;
        _priorPerPip = prior?.AvgDamagePerPip ?? 0.0;
    }

    /// <summary>How many casts have been seen (priors aside).</summary>
    public int CastsSeen => _casts;

    /// <summary>The raw counts of what has been SEEN so far (priors aside), for the Play layer to keep between fights. Pure read:
    /// the schools are in first-seen order, nothing here changes what the model predicts.</summary>
    public HabitCounts Counts() => new(_casts, _attacks, _pipSum, _shields, _heals, _blades,
        _schoolsSeen.ToDictionary(s => s, s => _schoolHits[s]), _damagePerPipSum, _damagePerPipN);

    /// <summary>Takes one cast the enemy made into the picture. Only the visible facts of the cast are read.</summary>
    public void Observe(CastResult cast)
    {
        ArgumentNullException.ThrowIfNull(cast);
        if (!cast.Landed) return;
        var spell = cast.Spell;
        _casts++;

        var effects = spell.AllEffects.ToList();
        if (effects.Any(e => e is BladeEffect)) _blades++;
        if (effects.Any(e => e is ShieldEffect)) _shields++;
        if (effects.Any(e => e is HealEffect or HotEffect)) _heals++;
        if (effects.Any(e => e is TrapEffect)) _traps++;

        if (spell.IsDamaging && spell.PipValue > 0)
        {
            _attacks++;
            _pipSum += spell.PipValue;
            // The school its hits actually used: a damage effect's own school, else the spell's.
            foreach (var de in effects.OfType<DamageEffect>())
            {
                string school = de.School ?? spell.SchoolId;
                if (!_schoolHits.ContainsKey(school)) _schoolsSeen.Add(school);
                _schoolHits[school] = _schoolHits.GetValueOrDefault(school) + 1;
            }
            int dealt = cast.TotalDamage;
            if (dealt > 0) { _damagePerPipSum += dealt / (double)spell.PipValue; _damagePerPipN++; }
        }
    }

    /// <summary>The schools it has been seen to hit with, most-used first (ties by first-seen). Falls back to the
    /// prior's favourites, then its own school, so there is always at least one. Feeds the planner's shield fit and
    /// its picture of the incoming hit.</summary>
    public IReadOnlyList<string> SchoolsSeen()
    {
        if (_schoolsSeen.Count > 0)
            // Stable sort by hit count descending; _schoolsSeen is already in first-seen order, so equal counts keep it.
            return _schoolsSeen.OrderByDescending(s => _schoolHits[s]).ToList();
        if (_priorSchools.Count > 0) return _priorSchools.ToList();
        return new[] { _ownSchool };
    }

    /// <summary>Observed damage per pip of this enemy's attacks. Falls back to the prior's remembered per-pip when the fight
    /// has shown no cast yet, so a seeded model expects a real hit from turn one; 0 only when neither is known (then the
    /// planner keeps its own flat guess).</summary>
    public double DamagePerPip() => _damagePerPipN > 0 ? _damagePerPipSum / _damagePerPipN : _priorPerPip;

    /// <summary>The enemy's next big hit as the model expects it. <paramref name="enemy"/> supplies its live, visible
    /// pips. Damage 0 when nothing has been seen and no prior spoke.</summary>
    public PredictedHit Predict(Combatant enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        string school = SchoolsSeen()[0];

        double avgPips = _attacks > 0 ? _pipSum / _attacks : _priorAvgPips;
        double perPip = DamagePerPip();

        int payable = enemy.Pips.PayableValue(true);
        // How many of its own turns until it could pay for a typical attack. 1 = it can swing next turn.
        int turn = avgPips <= 0 || payable >= avgPips ? 1 : (int)Math.Ceiling((avgPips - payable) / 2.0);

        // The hit it would make when it swings: the pips it will then hold, at its observed damage per pip.
        double pipsAtHit = Math.Max(payable, avgPips);
        double damage = perPip > 0 ? pipsAtHit * perPip : 0.0;
        return new PredictedHit(Math.Max(1, turn), damage, school);
    }
}
