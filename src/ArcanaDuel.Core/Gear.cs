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

    /// <summary>Per-school resist bonus (school id to additive amount). Empty by default.</summary>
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

    // --- Stored on the piece, never aggregated and no effect in a duel (Play and the screens wire them). ---

    /// <summary>Mana: STORED, NO EFFECT (ruling: mana comes later and only to the roguelike).</summary>
    public int MaxMana { get; init; }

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
}
