namespace ArcanaDuel.Core;

/// <summary>
/// A character assembled in code: identity, level, base stats, equipped gear, optional deck, and
/// explicit nullable per-field overrides. <see cref="Build"/> aggregates (base, level, gear, clamp)
/// and THEN applies overrides, which replace the aggregated value and are authoritative
/// (NOT re-clamped): the pillar-4 "override any aggregated value" escape hatch.
/// </summary>
public sealed record CharacterBuild(string Name, string SchoolId)
{
    private static readonly IReadOnlyDictionary<string, double> NoResist = new Dictionary<string, double>();

    public int Level { get; init; } = 1;

    /// <summary>Placeholder level scaling (MaxHealth per level above 1). Default 0.</summary>
    public int HealthPerLevel { get; init; }

    public int BaseMaxHealth { get; init; }
    public int BaseStartingPips { get; init; }
    public int BaseStartingPowerPips { get; init; }
    public double BaseAccuracyBonus { get; init; }
    public double BaseCritChance { get; init; }
    public double BaseBlockChance { get; init; }
    public double BasePierce { get; init; }
    public double BasePowerPipChance { get; init; }
    public double BaseDamageBoost { get; init; }
    public double BaseHealingOut { get; init; }
    public double BaseHealingIn { get; init; }
    public IReadOnlyDictionary<string, double> BaseResist { get; init; } = NoResist;

    /// <summary>A boss's sheet (boss-4v8.md): stuns and beguiles do not land on it. See the same names on <see cref="Combatant"/>.</summary>
    public bool StunImmune { get; init; }
    public bool Unbeguilable { get; init; }

    /// <summary>The build is of a character of the card file played as a seat (see <see cref="Combatant.IsCharacter"/>).</summary>
    public bool IsCharacter { get; init; }

    /// <summary>A boss's cheats (boss-4v8.md part C).</summary>
    public IReadOnlyList<Cheat> Cheats { get; init; } = Array.Empty<Cheat>();

    public IReadOnlyList<Gear> Gear { get; init; } = Array.Empty<Gear>();
    public Deck? Deck { get; init; }

    // Overrides: non-null replaces the aggregated value verbatim (not re-clamped).
    public int? MaxHealthOverride { get; init; }
    public int? StartingPipsOverride { get; init; }
    public int? StartingPowerPipsOverride { get; init; }
    public double? AccuracyBonusOverride { get; init; }
    public double? CritChanceOverride { get; init; }
    public double? BlockChanceOverride { get; init; }
    public double? PierceOverride { get; init; }
    public double? PowerPipChanceOverride { get; init; }
    public IReadOnlyDictionary<string, double>? ResistOverride { get; init; }

    /// <summary>For school pips, see the same names on <see cref="Combatant"/>.</summary>
    public double Archmastery { get; init; }
    public double DeckFullness { get; init; } = 1.0;
    public string? FirstPipSchool { get; init; }

    /// <summary>Builds the live <see cref="Combatant"/>, with a hand if <paramref name="cards"/> is given. Draws no
    /// randomness.</summary>
    public Combatant Build(CardPiles? cards = null)
    {
        var baseStats = new EffectiveStats(
            BaseMaxHealth, BaseStartingPips, BaseStartingPowerPips, BaseAccuracyBonus,
            BaseCritChance, BaseBlockChance, BasePierce, BasePowerPipChance, BaseResist, BaseDamageBoost, BaseHealingOut, BaseHealingIn);

        var s = StatAggregator.Aggregate(baseStats, Level, HealthPerLevel, Gear);

        return new Combatant(
            Name,
            SchoolId,
            MaxHealthOverride ?? s.MaxHealth,
            StartingPipsOverride ?? s.StartingPips,
            StartingPowerPipsOverride ?? s.StartingPowerPips,
            ResistOverride ?? s.Resist,
            AccuracyBonusOverride ?? s.AccuracyBonus,
            CritChanceOverride ?? s.CritChance,
            BlockChanceOverride ?? s.BlockChance,
            PierceOverride ?? s.Pierce,
            PowerPipChanceOverride ?? s.PowerPipChance,
            Deck,
            cards)
        {
            Level = Level, Archmastery = Archmastery, DeckFullness = DeckFullness, FirstPipSchool = FirstPipSchool,
            DamageBoost = s.DamageBoost, HealingOut = s.HealingOut, HealingIn = s.HealingIn,
            DamageBySchool = s.DamageBySchool, AccuracyBySchool = s.AccuracyBySchool, CritBySchool = s.CritBySchool,
            BlockBySchool = s.BlockBySchool, PierceBySchool = s.PierceBySchool,
            StunImmune = StunImmune, Unbeguilable = Unbeguilable, Cheats = Cheats, IsCharacter = IsCharacter,
        };
    }
}
