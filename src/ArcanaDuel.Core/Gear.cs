namespace ArcanaDuel.Core;

/// <summary>
/// An equippable piece of gear: a bundle of additive stat bonuses. Every field defaults to a
/// neutral value (0 / empty), so a piece only needs to set what it changes. Pure domain data:
/// no I/O, no serialization concerns. Summed (additively) by <see cref="StatAggregator"/>.
/// </summary>
public sealed record Gear(string Id, string Name)
{
    private static readonly IReadOnlyDictionary<string, double> NoResist = new Dictionary<string, double>();

    public int MaxHealth { get; init; }
    public double AccuracyBonus { get; init; }
    public double CritChance { get; init; }
    public double BlockChance { get; init; }
    public double Pierce { get; init; }
    public double PowerPipChance { get; init; }

    /// <summary>Per-school resist bonus (school id to additive amount). Empty by default.</summary>
    public IReadOnlyDictionary<string, double> Resist { get; init; } = NoResist;
}
