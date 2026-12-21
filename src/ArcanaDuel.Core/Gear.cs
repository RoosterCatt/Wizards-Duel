namespace ArcanaDuel.Core;

/// <summary>
/// An equippable piece of gear: a bundle of additive stat bonuses. Every field defaults to a
/// neutral value (0 / empty), so a piece only needs to set what it changes. Pure domain data:
/// no I/O, no serialization concerns. Summed (additively) by <see cref="StatAggregator"/>.
/// </summary>
public sealed record Gear(string Id, string Name)
{
    private static readonly IReadOnlyDictionary<string, double> NoResist = new Dictionary<string, double>();

    /// <summary>[U22] How many copies of each of its item cards a wand brings into the deck, keyed on the WAND's own <see cref="Level"/> (not the wearer's):
    /// 5 from level 30, else 4 (was 1). Applied to pieces with <see cref="Slot"/> == "wand" only, at the one place every piece is built
    /// (<c>ContentPackMapper.MapGear</c>), so the card file and the pool file's edited/custom wands agree without writing the pool file.</summary>
    public static int WandHits(int gearLevel) => gearLevel >= 30 ? 5 : 4;

    public int MaxHealth { get; init; }
    public double AccuracyBonus { get; init; }
    public double CritChance { get; init; }
    public double BlockChance { get; init; }
    public double Pierce { get; init; }
    public double PowerPipChance { get; init; }

    /// <summary>Per-school resist bonus (school id to additive amount). Below 0 it takes resist away, and what is below 0 in the end is a weakness. Empty by default.</summary>
    public IReadOnlyDictionary<string, double> Resist { get; init; } = NoResist;

    // --- C7: every stat the gear data carries. Percent values are stored as FRACTIONS (0.12 = 12%); whoever builds the piece divides. ---

    /// <summary>All-school damage boost, added to the wizard's <see cref="Combatant.DamageBoost"/>: 0.10 = +10%.</summary>
    public double DamageBoost { get; init; }

    /// <summary>Boost to the healing the wearer gives / gets: 0.10 = +10%.</summary>
    public double HealingOut { get; init; }
    public double HealingIn { get; init; }

    /// <summary>Pips the wearer starts the duel with, on top of the base (a power pip is its own count).</summary>
    public int StartingPips { get; init; }
    public int StartingPowerPips { get; init; }

    /// <summary>Per-school damage boost (school id to additive fraction), met only by a spell cast as that school. Empty by default.</summary>
    public IReadOnlyDictionary<string, double> DamageBySchool { get; init; } = NoResist;

    /// <summary>Per-school accuracy, critical chance, block chance and armor piercing, met only by a spell of that school. Empty by default.</summary>
    public IReadOnlyDictionary<string, double> AccuracyBySchool { get; init; } = NoResist;
    public IReadOnlyDictionary<string, double> CritBySchool { get; init; } = NoResist;
    public IReadOnlyDictionary<string, double> BlockBySchool { get; init; } = NoResist;
    public IReadOnlyDictionary<string, double> PierceBySchool { get; init; } = NoResist;

    /// <summary>Mana on top of that of the wearer's level (<see cref="Combatant.MaxMana"/>). Nothing for a wearer that needs none.</summary>
    public int MaxMana { get; init; }

    // --- Stored on the piece, never aggregated and no effect in a duel (Play and the screens wire them). ---

    /// <summary>What a deck piece sets for the run's deck editor (null = the piece says nothing).</summary>
    public int? DeckSize { get; init; }
    public int? MaxCopies { get; init; }
    public int? MaxSchoolCopies { get; init; }
    public int? Sideboard { get; init; }

    /// <summary>Item cards: extra copies of a spell this piece brings into the deck (spell id, copies).</summary>
    public IReadOnlyList<(string SpellId, int Copies)> ItemCards { get; init; } = Array.Empty<(string, int)>();

    /// <summary>Where it is worn and how it is found: slot (ring, hat, ...), school ("universal" or a school id), whether only that school may
    /// wear it, the level it asks for and the key of its drawing. Empty / 0 / false when the piece says nothing.</summary>
    public string Slot { get; init; } = "";
    public string School { get; init; } = "";
    public bool SchoolOnly { get; init; }
    public int Level { get; init; }
    public string Look { get; init; } = "";

    /// <summary>Critical and block rating: numbers from 0 up, no percents (55 = 55). What they are worth against somebody says <see cref="CriticalCurve"/>.
    /// The ones by school are met only by a spell of that school. They stand beside the plain chances <see cref="CritChance"/> and <see cref="BlockChance"/>.</summary>
    public double CritRating { get; init; }
    public double BlockRating { get; init; }
    public IReadOnlyDictionary<string, double> CritRatingBySchool { get; init; } = NoResist;
    public IReadOnlyDictionary<string, double> BlockRatingBySchool { get; init; } = NoResist;

    /// <summary>Added to the chance that a stun does nothing to the wearer, beside what an aura gives: 0.25 = 25%.</summary>
    public double StunResist { get; init; }

    /// <summary>Three ratings, numbers from 0 up. Archmastery is added to the wizard's own (<see cref="DuelState.PowerPerRound"/>), the shadow rating to the one of
    /// its level (<see cref="DuelState.ShadowSpeed"/>), and pip conversion gives <see cref="PipPool.ConversionChance"/>, for every school and for one.</summary>
    public double Archmastery { get; init; }
    public double ShadowRating { get; init; }
    public double PipConversion { get; init; }
    public IReadOnlyDictionary<string, double> PipConversionBySchool { get; init; } = NoResist;

    /// <summary>Common, uncommon, rare or legendary: what the piece costs and how often a run offers it. No effect in a duel.</summary>
    public GearTier Tier { get; init; }
}
