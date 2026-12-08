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
    /// <item>Gear: all pieces sum additively (Resist sums per school); starting pips pass through from base.</item>
    /// <item>Clamp (after summing): CritChance, BlockChance, PowerPipChance, Pierce and each Resist entry to [0,1];
    /// MaxHealth floored at 1. <b>AccuracyBonus is deliberately UNCLAMPED</b>: it is a flat offset on spell
    /// accuracy, not a probability, so values outside [0,1] are meaningful.</item>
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

        // gear (additive)
        foreach (var g in gear)
        {
            maxHealth += g.MaxHealth;
            acc += g.AccuracyBonus;
            crit += g.CritChance;
            block += g.BlockChance;
            pierce += g.Pierce;
            powerPip += g.PowerPipChance;
            foreach (var (school, value) in g.Resist)
                resist[school] = resist.TryGetValue(school, out var cur) ? cur + value : value;
        }

        // clamp
        foreach (var school in resist.Keys.ToArray())
            resist[school] = Clamp01(resist[school]);

        return new EffectiveStats(
            MaxHealth: (int)Math.Clamp(maxHealth, 1L, int.MaxValue),
            StartingPips: baseStats.StartingPips,
            StartingPowerPips: baseStats.StartingPowerPips,
            AccuracyBonus: acc,
            CritChance: Clamp01(crit),
            BlockChance: Clamp01(block),
            Pierce: Clamp01(pierce),
            PowerPipChance: Clamp01(powerPip),
            Resist: resist);
    }

    private static double Clamp01(double v) => Math.Clamp(v, 0.0, 1.0);
}
