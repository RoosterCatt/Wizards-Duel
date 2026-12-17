namespace ArcanaDuel.Core;

/// <summary>
/// A plain record of a wizard's observed habits, used to SEED a fresh <see cref="EnemyModel"/> before the fight has
/// shown anything (Task 2.3 fills these from a human's past duels; null here). Counts and averages only — no state,
/// no behaviour. <paramref name="FavouriteSchools"/> are the schools the wizard hits with, strongest tendency first.
/// </summary>
/// <param name="FavouriteSchools">The schools it has been seen to attack with, in order of how often (most first).</param>
/// <param name="AvgPipsBeforeBigHit">Average pip value of the attacks it casts (how much it loads up).</param>
/// <param name="ShieldFrequency">Share of its casts that put up a shield (0..1).</param>
/// <param name="HealFrequency">Share of its casts that heal (0..1).</param>
/// <param name="BladeFrequency">Share of its casts that lay a blade (0..1).</param>
/// <param name="AvgDamagePerPip">Average damage its attacks dealt per pip spent (0 = none seen). Lets a seeded model
/// expect a real hit from turn one, before the fight shows a single cast.</param>
public sealed record HabitPrior(
    IReadOnlyList<string> FavouriteSchools,
    double AvgPipsBeforeBigHit = 0.0,
    double ShieldFrequency = 0.0,
    double HealFrequency = 0.0,
    double BladeFrequency = 0.0,
    double AvgDamagePerPip = 0.0);
