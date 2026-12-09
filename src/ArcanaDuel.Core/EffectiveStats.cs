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
    IReadOnlyDictionary<string, double> Resist,
    double DamageBoost = 0.0,
    double HealingOut = 0.0,
    double HealingIn = 0.0,
    IReadOnlyDictionary<string, double>? DamageBySchool = null,
    IReadOnlyDictionary<string, double>? AccuracyBySchool = null,
    IReadOnlyDictionary<string, double>? CritBySchool = null,
    IReadOnlyDictionary<string, double>? BlockBySchool = null,
    IReadOnlyDictionary<string, double>? PierceBySchool = null)
{
    private static readonly IReadOnlyDictionary<string, double> None = new Dictionary<string, double>();

    /// <summary>Per-school parts of the numbers above (school id to additive amount), met only by a spell of that school. Empty when no gear gives one.</summary>
    public IReadOnlyDictionary<string, double> DamageBySchool { get; init; } = DamageBySchool ?? None;
    public IReadOnlyDictionary<string, double> AccuracyBySchool { get; init; } = AccuracyBySchool ?? None;
    public IReadOnlyDictionary<string, double> CritBySchool { get; init; } = CritBySchool ?? None;
    public IReadOnlyDictionary<string, double> BlockBySchool { get; init; } = BlockBySchool ?? None;
    public IReadOnlyDictionary<string, double> PierceBySchool { get; init; } = PierceBySchool ?? None;
}
