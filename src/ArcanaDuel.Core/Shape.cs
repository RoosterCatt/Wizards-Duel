namespace ArcanaDuel.Core;

/// <summary>
/// What a polymorph turns a wizard into: another school, other health and other cards. What the wizard wears does not count meanwhile.
/// The sources are in docs/w101-reference/mechanics.md, section 20.
/// </summary>
/// <param name="Cards">Its whole deck, one entry for each card.</param>
public sealed record ShapeKind(string Id, string Name, string SchoolId, int MaxHealth, IReadOnlyList<Spell> Cards)
{
    /// <summary>What it takes less of, by school.</summary>
    public IReadOnlyDictionary<string, double> Resist { get; init; } = new Dictionary<string, double>();

    /// <summary>Everything else about it: more damage of its school, more healing, a weakness to a school.</summary>
    public IReadOnlyList<Modifier> Modifiers { get; init; } = Array.Empty<Modifier>();

    public double CritChance { get; init; }
    public double BlockChance { get; init; }
    public double PowerPipChance { get; init; }

    public bool Equals(ShapeKind? other) => other is not null && Id == other.Id;
    public override int GetHashCode() => Id.GetHashCode(StringComparison.Ordinal);
}

/// <summary>A wizard that is something else for now.</summary>
public sealed class ShapePart
{
    internal ShapePart(ShapeKind kind, int rounds, CardPiles cards) => (Kind, RoundsLeft, Cards) = (kind, rounds, cards);

    public ShapeKind Kind { get; }

    /// <summary>The rounds it still lasts, without the one it began in.</summary>
    public int RoundsLeft { get; internal set; }

    internal CardPiles Cards { get; }
    internal bool IsNew { get; set; } = true;
}
