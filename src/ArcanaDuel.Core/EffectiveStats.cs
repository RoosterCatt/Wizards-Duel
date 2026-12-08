namespace ArcanaDuel.Core;

/// <summary>
/// The aggregated numeric stat vector that feeds the <see cref="Combatant"/> constructor.
/// Identity (name, school) rides on <see cref="CharacterBuild"/>, not here.
/// </summary>
public sealed record EffectiveStats(
    int MaxHealth,
    int StartingPips,
    int StartingPowerPips,
    double AccuracyBonus,
    double CritChance,
    double BlockChance,
    double Pierce,
    double PowerPipChance,
    IReadOnlyDictionary<string, double> Resist);
