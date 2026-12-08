namespace ArcanaDuel.Core;

/// <summary>
/// The formula of a card that two others become: both leave the hand for good and this one takes their place. Only a wizard of
/// <paramref name="School"/> knows it, whatever the schools of the cards are, so the same two cards can become something else for another
/// school. The sources are in docs/w101-reference/mechanics.md, section 18.
/// </summary>
/// <param name="A">The spell id of one of the two, in no order. Any version of that spell will do.</param>
public sealed record Fusion(string A, string B, string School)
{
    /// <summary>The card may also stand in a deck by itself.</summary>
    public bool InDecks { get; init; }

    /// <summary>The names of the two, for the text of the card.</summary>
    public string NameA { get; init; } = A;
    public string NameB { get; init; } = B;

    public bool Uses(string spellId) => spellId == A || spellId == B;

    /// <summary>The spell id of the one that goes with this one.</summary>
    public string Other(string spellId) => spellId == A ? B : A;

    /// <summary>
    /// The cards of a main deck that PvP bans and that still stay in it, only to be fused (the user's rule of 2026-12-03: "just for fusing,
    /// if they don't do an AOE as the fuse spell"): the other card of the formula is in the deck as well, the wizard is high enough for both, and
    /// what they become is allowed in PvP and does not hurt every enemy.
    /// </summary>
    public static IReadOnlySet<string> KeptInPvP(IReadOnlyCollection<Spell> mainDeck, IEnumerable<Spell> known, int level)
    {
        var kept = new HashSet<string>();
        if (mainDeck.All(s => s.AllowedInPvP)) return kept;
        bool High(Spell s) => s.PvPLevel > level;
        var here = mainDeck.Where(s => !High(s)).ToLookup(s => s.Family);
        foreach (var made in known)
        {
            if (made is not { AllowedInPvP: true, HurtsAllEnemies: false, Fusion: { } f } || High(made)) continue;
            if (!here[f.A].Any() || !here[f.B].Any() || (f.A == f.B && here[f.A].Count() < 2)) continue;
            foreach (var part in here[f.A].Concat(here[f.B]))
                if (!part.AllowedInPvP) kept.Add(part.Id);
        }
        return kept;
    }
}

/// <summary>What a card of the hand can become, and with which other one. <paramref name="Partner"/> is null while that one is still in the deck.</summary>
public sealed record FusionChance(Spell Into, Card? Partner);

/// <summary>How a computer wizard fuses: at once, when the new card hits at least as hard for each pip as the better one of the two. Of several
/// versions it makes the first, the card itself.</summary>
internal static class Fuser
{
    public static void Use(CardSelection cards)
    {
        static double PerPip(Spell s) => DuelistPlanner.RawDamage(s) / Math.Max(1, s.PipValue);
        static double Alone(Card c) => c.IsCastable ? PerPip(c.Spell) : 0.0;
        while (cards.Hand.SelectMany(c => cards.FusionsOf(c).Where(f => f.Partner is not null && f.Into.Version is null).Select(f => (Card: c, f.Into, f.Partner)))
                   .Where(f => PerPip(f.Into) > 0 && PerPip(f.Into) >= Math.Max(Alone(f.Card), Alone(f.Partner!)))
                   .OrderByDescending(f => PerPip(f.Into)).ThenBy(f => f.Card.Id).FirstOrDefault() is { Partner: { } partner } best)
            cards.Fuse(best.Card, partner, out _);
    }
}
