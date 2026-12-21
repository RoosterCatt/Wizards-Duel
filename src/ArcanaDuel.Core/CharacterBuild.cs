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

    /// <summary>For school pips, see the same names on <see cref="Combatant"/>. Gear adds to the archmastery.</summary>
    public double Archmastery { get; init; }
    public double DeckFullness { get; init; } = 1.0;
    public string? FirstPipSchool { get; init; }

    /// <summary>Critical and block rating before gear (a boss's sheet), see <see cref="Core.Gear.CritRating"/>.</summary>
    public double BaseCritRating { get; init; }
    public double BaseBlockRating { get; init; }

    /// <summary>The shadow rating of its level, before gear: see <see cref="Combatant.ShadowRating"/>. Whoever seats the wizard sets it.</summary>
    public double BaseShadowRating { get; init; }

    /// <summary>The mana of its level, before gear. null = it needs none, whatever it wears (a character of the card file). Whoever seats a wizard sets it.</summary>
    public int? BaseMana { get; init; }

    /// <summary>Builds the live <see cref="Combatant"/>, with a hand if <paramref name="cards"/> is given. Draws no
    /// randomness.</summary>
    public Combatant Build(CardPiles? cards = null)
    {
        var baseStats = new EffectiveStats(
            BaseMaxHealth, BaseStartingPips, BaseStartingPowerPips, BaseAccuracyBonus,
            BaseCritChance, BaseBlockChance, BasePierce, BasePowerPipChance, BaseResist, BaseDamageBoost, BaseHealingOut, BaseHealingIn,
            CritRating: BaseCritRating, BlockRating: BaseBlockRating, Archmastery: Archmastery, ShadowRating: BaseShadowRating, MaxMana: BaseMana ?? 0);

        var s = StatAggregator.Aggregate(baseStats, Level, HealthPerLevel, Gear);

        var built = new Combatant(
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
            Level = Level, Archmastery = s.Archmastery, DeckFullness = DeckFullness, FirstPipSchool = FirstPipSchool,
            DamageBoost = s.DamageBoost, HealingOut = s.HealingOut, HealingIn = s.HealingIn,
            DamageBySchool = s.DamageBySchool, AccuracyBySchool = s.AccuracyBySchool, CritBySchool = s.CritBySchool,
            BlockBySchool = s.BlockBySchool, PierceBySchool = s.PierceBySchool,
            CritRating = s.CritRating, BlockRating = s.BlockRating, CritRatingBySchool = s.CritRatingBySchool, BlockRatingBySchool = s.BlockRatingBySchool,
            StunResist = s.StunResist, ShadowRating = s.ShadowRating, PipConversion = s.PipConversion, PipConversionBySchool = s.PipConversionBySchool,
            StunImmune = StunImmune, Unbeguilable = Unbeguilable, Cheats = Cheats, IsCharacter = IsCharacter,
        };
        if (BaseMana is not null) built.GiveMana(s.MaxMana);
        return built;
    }
}
