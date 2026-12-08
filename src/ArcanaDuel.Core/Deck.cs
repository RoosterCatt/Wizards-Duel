namespace ArcanaDuel.Core;

/// <summary>One deck entry: a spell id and how many copies of it.</summary>
public sealed record DeckCard(string SpellId, int Copies);

/// <summary>
/// A wizard's cards: the main deck (<see cref="Cards"/>) and the side deck of treasure cards
/// (<see cref="SideCards"/>), plus the limits the deck was built to. <see cref="Allows"/> is a plain set
/// membership test on the main deck. The limits are data for the pack validator; the engine does not check them.
/// </summary>
public sealed record Deck(string Id, string Name, string School, IReadOnlyList<DeckCard> Cards)
{
    // Limits of the starter deck, used when a deck gives none.
    public const int DefaultMaxCards = 14;
    public const int DefaultMaxCopies = 3;
    public const int DefaultMaxTreasure = 5;

    /// <summary>The treasure cards. Empty when the deck has none.</summary>
    public IReadOnlyList<DeckCard> SideCards { get; init; } = Array.Empty<DeckCard>();

    /// <summary>Most cards in the main deck, copies counted.</summary>
    public int MaxCards { get; init; } = DefaultMaxCards;

    /// <summary>Most copies of one spell in the main deck. The side deck has no copy limit.</summary>
    public int MaxCopies { get; init; } = DefaultMaxCopies;

    /// <summary>Most copies of one spell of the deck's own school in the main deck. Null = the same as <see cref="MaxCopies"/>.</summary>
    public int? MaxSchoolCopies { get; init; }

    /// <summary>Most cards in the side deck, copies counted.</summary>
    public int MaxTreasure { get; init; } = DefaultMaxTreasure;

    /// <summary>One line on how the deck is played, for the screens. Null = none.</summary>
    public string? About { get; init; }

    /// <summary>The school this wizard starts collecting pips for in a duel (archmastery, user 0.8.4.1 item 15/BH). Null = none chosen, so the
    /// duel works it out from the deck's cards as before (<c>DuelSetup.PipSchoolFor</c>); old decks without the field read as null. The in-duel
    /// pip-school button still changes it during the duel.</summary>
    public string? FirstPipSchool { get; init; }

    /// <summary>True iff some main-deck card has this spell id (set membership; copies are ignored).</summary>
    public bool Allows(string spellId) => Cards.Any(c => c.SpellId == spellId);
}
