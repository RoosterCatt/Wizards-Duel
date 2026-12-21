namespace ArcanaDuel.Core;

/// <summary>
/// Pure stat aggregation. <b>Order (PINNED):</b> base, then level, then gear (additive stack), then clamp.
/// </summary>
public static class StatAggregator
{
    /// <summary>
    /// Aggregates <paramref name="baseStats"/> with a level bonus and every gear piece.
    /// <list type="bullet">
    /// <item>Level: <c>MaxHealth += (level - 1) * healthPerLevel</c>; nothing else scales with level.</item>
    /// <item>Gear: all pieces sum additively (Resist and the per-school damage / accuracy / crit / block / pierce sum per school); starting pips
    /// and power pips, mana, damage boost and healing out / in add to the base.</item>
    /// <item>Clamp (after summing): CritChance, BlockChance, PowerPipChance, Pierce, StunResist and each crit, block and pierce entry to [0,1];
    /// each Resist entry to [-1,1] (below 0 is a weakness); MaxHealth floored at 1, MaxMana at 0. <b>AccuracyBonus (and the per-school accuracy) is deliberately UNCLAMPED</b>: it is a flat offset on spell
    /// accuracy, not a probability, so values outside [0,1] are meaningful. DamageBoost, HealingOut and HealingIn (flat and per school)
    /// are not clamped either, as they never were. The ratings (critical, block and pip conversion, flat and per school, archmastery and shadow) are
    /// numbers, not chances: 0 or more, no top.</item>
    /// </list>
    /// Inputs are not mutated.
    /// </summary>
    public static EffectiveStats Aggregate(EffectiveStats baseStats, int level, int healthPerLevel,
        IReadOnlyList<Gear> gear)
    {
        ArgumentNullException.ThrowIfNull(baseStats);
        ArgumentNullException.ThrowIfNull(gear);

        // base -> level
        long maxHealth = (long)baseStats.MaxHealth + (long)(level - 1) * healthPerLevel;
        double acc = baseStats.AccuracyBonus;
        double crit = baseStats.CritChance;
        double block = baseStats.BlockChance;
        double pierce = baseStats.Pierce;
        double powerPip = baseStats.PowerPipChance;
        var resist = new Dictionary<string, double>(baseStats.Resist);
        long pips = baseStats.StartingPips, powerPips = baseStats.StartingPowerPips, maxMana = baseStats.MaxMana;
        double damage = baseStats.DamageBoost, healOut = baseStats.HealingOut, healIn = baseStats.HealingIn;
        var damageBy = new Dictionary<string, double>(baseStats.DamageBySchool);
        var accBy = new Dictionary<string, double>(baseStats.AccuracyBySchool);
        var critBy = new Dictionary<string, double>(baseStats.CritBySchool);
        var blockBy = new Dictionary<string, double>(baseStats.BlockBySchool);
        var pierceBy = new Dictionary<string, double>(baseStats.PierceBySchool);
        double critRating = baseStats.CritRating, blockRating = baseStats.BlockRating;
        var critRatingBy = new Dictionary<string, double>(baseStats.CritRatingBySchool);
        var blockRatingBy = new Dictionary<string, double>(baseStats.BlockRatingBySchool);
        double stunResist = baseStats.StunResist, archmastery = baseStats.Archmastery, shadowRating = baseStats.ShadowRating, conversion = baseStats.PipConversion;
        var conversionBy = new Dictionary<string, double>(baseStats.PipConversionBySchool);

        static void Add(Dictionary<string, double> into, IReadOnlyDictionary<string, double> from)
        {
            foreach (var (school, value) in from)
                into[school] = into.TryGetValue(school, out var cur) ? cur + value : value;
        }

        // gear (additive)
        foreach (var g in gear)
        {
            maxHealth += g.MaxHealth;
            maxMana += g.MaxMana;
            acc += g.AccuracyBonus;
            crit += g.CritChance;
            block += g.BlockChance;
            pierce += g.Pierce;
            powerPip += g.PowerPipChance;
            pips += g.StartingPips;
            powerPips += g.StartingPowerPips;
            damage += g.DamageBoost;
            healOut += g.HealingOut;
            healIn += g.HealingIn;
            Add(resist, g.Resist);
            Add(damageBy, g.DamageBySchool);
            Add(accBy, g.AccuracyBySchool);
            Add(critBy, g.CritBySchool);
            Add(blockBy, g.BlockBySchool);
            Add(pierceBy, g.PierceBySchool);
            critRating += g.CritRating;
            blockRating += g.BlockRating;
            Add(critRatingBy, g.CritRatingBySchool);
            Add(blockRatingBy, g.BlockRatingBySchool);
            stunResist += g.StunResist;
            archmastery += g.Archmastery;
            shadowRating += g.ShadowRating;
            conversion += g.PipConversion;
            Add(conversionBy, g.PipConversionBySchool);
        }

        // clamp
        foreach (var school in resist.Keys.ToArray())
            resist[school] = Math.Clamp(resist[school], -1.0, 1.0);
        foreach (var by in new[] { critBy, blockBy, pierceBy })
            foreach (var school in by.Keys.ToArray())
                by[school] = Clamp01(by[school]);
        foreach (var by in new[] { critRatingBy, blockRatingBy, conversionBy })
            foreach (var school in by.Keys.ToArray())
                by[school] = Math.Max(0.0, by[school]);

        return new EffectiveStats(
            MaxHealth: (int)Math.Clamp(maxHealth, 1L, int.MaxValue),
            StartingPips: (int)Math.Clamp(pips, int.MinValue, int.MaxValue),
            StartingPowerPips: (int)Math.Clamp(powerPips, int.MinValue, int.MaxValue),
            AccuracyBonus: acc,
            CritChance: Clamp01(crit),
            BlockChance: Clamp01(block),
            Pierce: Clamp01(pierce),
            PowerPipChance: Clamp01(powerPip),
            Resist: resist,
            DamageBoost: damage, HealingOut: healOut, HealingIn: healIn,
            DamageBySchool: damageBy, AccuracyBySchool: accBy, CritBySchool: critBy, BlockBySchool: blockBy, PierceBySchool: pierceBy,
            CritRating: Math.Max(0.0, critRating), BlockRating: Math.Max(0.0, blockRating), CritRatingBySchool: critRatingBy, BlockRatingBySchool: blockRatingBy,
            StunResist: Clamp01(stunResist), Archmastery: Math.Max(0.0, archmastery), ShadowRating: Math.Max(0.0, shadowRating),
            PipConversion: Math.Max(0.0, conversion), PipConversionBySchool: conversionBy,
            MaxMana: (int)Math.Clamp(maxMana, 0L, int.MaxValue));
    }

    private static double Clamp01(double v) => Math.Clamp(v, 0.0, 1.0);
}
