using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>
/// A bundle of authored content (schools, spells, gear, decks, characters, encounters). Every pack carries a
/// <see cref="Provenance"/> tag so the project can prove, per record, that its
/// content is our own — never extracted from a commercial client.
/// </summary>
public sealed record ContentPack(
    string Id,
    string Name,
    string Provenance,
    IReadOnlyList<School> Schools,
    IReadOnlyList<Spell> Spells)
{
    /// <summary>The only provenance value Phase 0 ships. Phase 2's loaders will validate this on every imported record.</summary>
    public const string OriginalAuthored = "original-authored";

    /// <summary>The minions cards can bring.</summary>
    public IReadOnlyList<MinionKind> Minions { get; init; } = Array.Empty<MinionKind>();

    /// <summary>Spells that only minions and shapes have. They go in no deck.</summary>
    public IReadOnlyList<Spell> MinionSpells { get; init; } = Array.Empty<Spell>();

    /// <summary>Spells that only bosses have (boss-4v8.md). They are only in the bosses' decks: no draft, no deck page, no wizard has them.</summary>
    public IReadOnlyList<Spell> BossSpells { get; init; } = Array.Empty<Spell>();

    /// <summary>What polymorph cards turn a wizard into.</summary>
    public IReadOnlyList<ShapeKind> Shapes { get; init; } = Array.Empty<ShapeKind>();

    /// <summary>Authored gear (Phase 3). Absent in a pack's JSON => empty. Not part of the positional ctor so existing 5-arg callers are unchanged.</summary>
    public IReadOnlyList<Gear> Gear { get; init; } = Array.Empty<Gear>();

    /// <summary>Authored decks (Phase 3). Absent in a pack's JSON => empty.</summary>
    public IReadOnlyList<Deck> Decks { get; init; } = Array.Empty<Deck>();

    /// <summary>Authored characters (Phase 4): assembly recipes resolved against this pack's gear and decks. Absent in a pack's JSON => empty.</summary>
    public IReadOnlyList<CharacterDef> Characters { get; init; } = Array.Empty<CharacterDef>();

    /// <summary>Authored encounters (Phase 4): named team layouts over <see cref="Characters"/>. Absent in a pack's JSON => empty.</summary>
    public IReadOnlyList<EncounterDef> Encounters { get; init; } = Array.Empty<EncounterDef>();

    public Spell Spell(string id) =>
        Spells.FirstOrDefault(s => s.Id == id)
        ?? throw new KeyNotFoundException($"No spell '{id}' in content pack '{Id}'.");

    /// <summary>A card, a spell of a minion or of a boss, or null.</summary>
    public Spell? AnySpell(string id) =>
        Spells.FirstOrDefault(s => s.Id == id) ?? MinionSpells.FirstOrDefault(s => s.Id == id) ?? BossSpells.FirstOrDefault(s => s.Id == id);

    /// <summary>The cards a wizard of this school knows how to make out of two others.</summary>
    public IReadOnlyList<Spell> FusionsOf(string school) =>
        Spells.Where(s => string.Equals(s.Fusion?.School, school, StringComparison.OrdinalIgnoreCase)).ToArray();

    public School School(string id) =>
        Schools.FirstOrDefault(s => s.Id == id)
        ?? throw new KeyNotFoundException($"No school '{id}' in content pack '{Id}'.");

    public Gear GearById(string id) =>
        Gear.FirstOrDefault(g => g.Id == id)
        ?? throw new KeyNotFoundException($"No gear '{id}' in content pack '{Id}'.");

    public Deck DeckById(string id) =>
        Decks.FirstOrDefault(d => d.Id == id)
        ?? throw new KeyNotFoundException($"No deck '{id}' in content pack '{Id}'.");

    public CharacterDef CharacterById(string id) =>
        Characters.FirstOrDefault(c => c.Id == id)
        ?? throw new KeyNotFoundException($"No character '{id}' in content pack '{Id}'.");

    public EncounterDef EncounterById(string id) =>
        Encounters.FirstOrDefault(e => e.Id == id)
        ?? throw new KeyNotFoundException($"No encounter '{id}' in content pack '{Id}'.");
}
