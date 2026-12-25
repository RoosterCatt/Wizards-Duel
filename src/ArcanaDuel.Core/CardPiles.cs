namespace ArcanaDuel.Core;

/// <summary>
/// One physical card. Two copies of the same spell are two different cards, so this is a class compared by
/// reference. <see cref="Id"/> never changes and is unique within its wizard only.
/// </summary>
public sealed class Card
{
    public int Id { get; }

    /// <summary>What the card is now, with the enchant that is on it.</summary>
    public Spell Spell { get; private set; }
    public bool IsTreasure { get; }

    /// <summary>The enchant card that is on this one. It is in no pile until this card is cast or discarded.</summary>
    public Card? Enchant { get; private set; }

    /// <summary>PvP does not allow it, but it may become another card that PvP does allow. Until then it cannot be cast or enchanted.</summary>
    public bool OnlyForFusing { get; internal set; }

    /// <summary>It can be cast as it is, when its wizard can pay for it.</summary>
    public bool IsCastable => !Spell.IsEnchant && !OnlyForFusing;

    /// <summary>An item card (C7): a copy that a worn piece of gear brings into the main deck, beside the deck's own cards. It is cast like any card but
    /// can not be enchanted (user ruling 2026-12-07), the same way a treasure card or a fuse-only card can not.</summary>
    public bool IsItem { get; }

    private readonly Spell _printed;

    internal Card(int id, Spell spell, bool isTreasure, bool isItem = false)
    {
        Id = id;
        Spell = _printed = spell;
        IsTreasure = isTreasure;
        IsItem = isItem;
    }

    /// <summary>This card with that enchant on it, or null when it does not fit.</summary>
    public Spell? With(Card enchant) => IsTreasure || IsItem || OnlyForFusing || enchant.Spell.Effects[0] is not EnchantEffect e || e.On(Spell) is not { } made
        ? null : made with { EnchantSchool = enchant.Spell.SchoolId };

    internal void Put(Card enchant, Spell made) => (Enchant, Spell) = (enchant, made);

    /// <summary>The card as it was, and the enchant that was on it.</summary>
    internal Card? Bare()
    {
        var was = Enchant;
        (Enchant, Spell) = (null, _printed);
        return was;
    }

    public override string ToString() => $"#{Id} {Spell.Name}{(IsTreasure ? " (treasure)" : "")}";
}

/// <summary>
/// One wizard's cards for one duel: main deck, side deck (treasure cards), hand, discard pile and the cards that
/// are out of the duel. Every card is always in exactly one of them. Only the engine moves cards. The order of the
/// main and side decks cannot be read.
/// <para><b>Rolls:</b> a random draw uses one roll, index = (int)(roll * cards left), with the cards left kept in
/// order. There is no roll when there is nothing to choose: a refill that takes all that is left of the main deck,
/// or a treasure draw from a one-card side deck. Cards that go back into a deck join its end without a roll.</para>
/// </summary>
public sealed class CardPiles
{
    public const int MaxHand = 7;

    private readonly int _wizardLevel;
    private readonly List<Card> _main;
    private readonly List<Card> _side;
    private readonly List<Card> _hand = new();
    private readonly List<Card> _discard = new();
    private readonly List<Card> _out = new();
    private readonly List<Spell> _fusions;
    private int _lastId;

    /// <summary>Makes one card per list entry. <paramref name="wizardLevel"/> is checked against
    /// <see cref="Spell.PvPLevel"/> in PvP. <paramref name="fusions"/>: the cards this wizard knows how to make out of two others.
    /// <paramref name="itemCards"/> (C7): one extra <see cref="Card.IsItem"/> card per entry, joined to the END of the main deck with the ids after the side deck's,
    /// so every other card keeps its place and its id; none = the piles as before.</summary>
    public CardPiles(IReadOnlyList<Spell> mainDeck, IReadOnlyList<Spell> sideDeck, int wizardLevel, IReadOnlyList<Spell>? fusions = null, int firstId = 1,
        IReadOnlyList<Spell>? itemCards = null)
    {
        ArgumentNullException.ThrowIfNull(mainDeck);
        ArgumentNullException.ThrowIfNull(sideDeck);
        _wizardLevel = wizardLevel;
        _main = mainDeck.Select((s, i) => new Card(firstId + i, s, isTreasure: false)).ToList();
        _side = sideDeck.Select((s, i) => new Card(firstId + mainDeck.Count + i, s, isTreasure: true)).ToList();
        int after = firstId + mainDeck.Count + sideDeck.Count;
        _main.AddRange((itemCards ?? Array.Empty<Spell>()).Select((s, i) => new Card(after + i, s, isTreasure: false, isItem: true)));
        _lastId = firstId - 1 + _main.Count + _side.Count;
        _fusions = (fusions ?? Array.Empty<Spell>()).Where(s => s.Fusion is not null).ToList();
    }

    /// <summary>Every different spell of the main and the side deck, by id: what there is, not the order it comes in.</summary>
    public IReadOnlyList<Spell> DeckSpells => _main.Concat(_side).Select(c => c.Spell).DistinctBy(s => s.Id).OrderBy(s => s.Id, StringComparer.Ordinal).ToArray();

    public int MainCount => _main.Count;
    public int SideCount => _side.Count;

    /// <summary>No card in the hand, none in the main deck and none in the side (treasure) deck: the wizard has nothing left to play. That is the
    /// whole out-of-cards test (user 2026-12-09, "out of cards is a loss"): the discard pile is not counted, because only a Reshuffle card IN THE
    /// HAND can bring it back (a cast Reshuffle goes out of the duel for good, <see cref="Landed"/>), so an empty hand means no reshuffle is
    /// possible and "a reshuffle still possible counts as having cards" is already honoured. Exception: a <see cref="ReshuffleWhenEmpty"/> pile (a roguelike enemy) with a non-empty
    /// discard pile is not out, it reshuffles at its next refill. Read only, no roll.</summary>
    public bool OutOfCards => _hand.Count == 0 && _main.Count == 0 && _side.Count == 0 && !(ReshuffleWhenEmpty && _discard.Count > 0);

    /// <summary>[N-duel item 13, user ruling 2026-12-18, N-q5] A roguelike ENEMY wizard (<c>SeatPlan.ReshuffleWhenEmpty</c>, Play) whose main deck runs dry shuffles its discard pile
    /// back into the main deck at its next <see cref="Refill"/>, exactly as a cast Reshuffle card does (<see cref="Reshuffle"/>: no roll of its own, the cards are then drawn by the ordinary
    /// random draw), and is never knocked out for it: while there is a discard pile to bring back, <see cref="OutOfCards"/> is false. false (every player, every other duel) = today's rule.</summary>
    public bool ReshuffleWhenEmpty { get; set; }

    // Each read is a fresh copy, so a caller can discard while looping over the hand.
    public IReadOnlyList<Card> Hand => _hand.ToArray();

    /// <summary>Ordinary cards that were cast or discarded. Reshuffle returns these.</summary>
    public IReadOnlyList<Card> DiscardPile => _discard.ToArray();

    /// <summary>Cards gone for this duel: used or discarded treasure cards, used Reshuffles, cards that became another one, and cards
    /// that are not allowed in this kind of duel.</summary>
    public IReadOnlyList<Card> OutOfDuel => _out.ToArray();

    /// <summary>Some card it has, or can make, asks for a shadow pip.</summary>
    public bool NeedsShadow { get; private set; }

    /// <summary>Takes the cards that may not be used in this kind of duel out of both decks. A card of the main deck that PvP bans stays, only
    /// for fusing, when the other card of a formula is there as well (<see cref="Fusion.KeptInPvP"/>).</summary>
    internal void RemoveNotAllowed(DuelFormat format)
    {
        bool Never(Spell s) => format == DuelFormat.PvE
            ? !s.AllowedInPvE
            : !s.AllowedInPvP || s.PvPLevel > _wizardLevel;   // no level set: never above
        _fusions.RemoveAll(Never);
        if (format == DuelFormat.PvPAlternating)
        {
            var kept = Fusion.KeptInPvP(_main.Select(c => c.Spell).ToArray(), _fusions, _wizardLevel);
            foreach (var card in _main) card.OnlyForFusing = kept.Contains(card.Spell.Id);
        }
        bool NotAllowed(Card c) => Never(c.Spell) && !c.OnlyForFusing;

        foreach (var deck in new[] { _main, _side })
        {
            _out.AddRange(deck.Where(NotAllowed));
            deck.RemoveAll(NotAllowed);
        }

        var here = _main.Select(c => c.Spell.Family).ToHashSet();
        NeedsShadow = _main.Concat(_side).Any(c => c.Spell.ShadowPips > 0)
            || _fusions.Any(s => s.ShadowPips > 0 && here.Contains(s.Fusion!.A) && here.Contains(s.Fusion.B));
    }

    /// <summary>Draws from the main deck until the hand is full or the deck is empty. Returns the cards drawn.</summary>
    internal IReadOnlyList<Card> Refill(IRandom rng)
    {
        // [N-duel item 13] A flagged (roguelike enemy) pile whose main deck is dry, with room in the hand and a discard pile, reshuffles it back first: Reshuffle() rolls nothing, the draw below
        // is the ordinary one. An unflagged pile, or one whose main deck still has cards, never enters this branch, so every other duel rolls exactly as before.
        if (ReshuffleWhenEmpty && _main.Count == 0 && _discard.Count > 0 && _hand.Count < MaxHand) Reshuffle();
        int count = Math.Min(MaxHand - _hand.Count, _main.Count);
        var drawn = new List<Card>();
        if (count == _main.Count)
        {
            drawn.AddRange(_main);
            _main.Clear();
        }
        else
        {
            for (int i = 0; i < count; i++) drawn.Add(TakeRandom(_main, rng));
        }
        _hand.AddRange(drawn);
        return drawn;
    }

    /// <summary>Moves one random card from the side deck to the hand. The caller checks there is one, and room for it.</summary>
    internal Card DrawTreasure(IRandom rng)
    {
        var card = TakeRandom(_side, rng);
        _hand.Add(card);
        return card;
    }

    private static Card TakeRandom(List<Card> deck, IRandom rng)
    {
        int index = deck.Count == 1 ? 0 : (int)(rng.NextDouble() * deck.Count);
        var card = deck[index];
        deck.RemoveAt(index);
        return card;
    }

    /// <summary>A card that is given (a boss's cheat): a new treasure card of this spell in the hand, so it is gone once it is cast or discarded.
    /// Null when the hand is full.</summary>
    internal Card? Give(Spell spell)
    {
        if (_hand.Count >= MaxHand) return null;
        var card = new Card(++_lastId, spell, isTreasure: true);
        _hand.Add(card);
        return card;
    }

    /// <summary>Puts an enchant on another card of the hand. False = it does not fit there.</summary>
    internal bool Enchant(Card enchant, Card on)
    {
        if (on.With(enchant) is not { } made) return false;
        _hand.Remove(enchant);
        on.Put(enchant, made);
        return true;
    }

    private static bool CanBeFused(Card card) => !card.IsTreasure && card.Enchant is null;

    /// <summary>What this card of the hand can become, for every formula whose other card is in the hand as well or still to be drawn.</summary>
    public IReadOnlyList<FusionChance> FusionsOf(Card card)
    {
        if (_fusions.Count == 0 || !CanBeFused(card)) return Array.Empty<FusionChance>();
        string id = card.Spell.Family;
        return _fusions.Where(s => s.Fusion!.Uses(id)).Select(s => (Into: s, Other: s.Fusion!.Other(id)))
            .Select(f => new FusionChance(f.Into, _hand.FirstOrDefault(c => c != card && c.Spell.Family == f.Other && CanBeFused(c))))
            .Where(f => f.Partner is not null || _main.Any(c => c.Spell.Family == f.Into.Fusion!.Other(id) && CanBeFused(c))).ToArray();
    }

    /// <summary>The cards these two of the hand can become: one, or that one and its versions.</summary>
    public IReadOnlyList<Spell> FusionsOf(Card a, Card b) => a == b || !CanBeFused(a) || !CanBeFused(b) ? Array.Empty<Spell>()
        : _fusions.Where(s => s.Fusion!.Uses(a.Spell.Family) && s.Fusion.Other(a.Spell.Family) == b.Spell.Family).ToArray();

    /// <summary>Makes one card out of two of the hand, which are gone for this duel. Null = they do not go together.</summary>
    /// <param name="version">The spell id of the one to make. Null = the first there is.</param>
    internal Card? Fuse(Card a, Card b, string? version = null)
    {
        if (FusionsOf(a, b).FirstOrDefault(s => version is null || s.Id == version) is not { } into) return null;
        _hand.Remove(a);
        _hand.Remove(b);
        _out.Add(a);
        _out.Add(b);
        var made = new Card(++_lastId, into, isTreasure: false);
        _hand.Add(made);
        return made;
    }

    /// <summary>The enchant of a card that leaves the hand goes with it, as a card of its own again.</summary>
    private void Loosen(Card card)
    {
        if (card.Bare() is { } enchant) (enchant.IsTreasure ? _out : _discard).Add(enchant);
    }

    /// <summary>A treasure card that is discarded is out of the duel.</summary>
    internal void Discard(Card card)
    {
        _hand.Remove(card);
        Loosen(card);
        (card.IsTreasure ? _out : _discard).Add(card);
    }

    /// <summary>The card was cast and landed. A treasure card, a Reshuffle or a card that is used up is out of the duel.</summary>
    internal void Landed(Card card)
    {
        _hand.Remove(card);
        Loosen(card);
        (card.IsTreasure || card.Spell.IsReshuffle || card.Spell.UsedUp ? _out : _discard).Add(card);
    }

    /// <summary>The cast fizzled: the card goes back into the deck it came from, with its enchant.</summary>
    internal void Fizzled(Card card)
    {
        _hand.Remove(card);
        (card.IsTreasure ? _side : _main).Add(card);
    }

    /// <summary>Puts the whole discard pile back into the main deck.</summary>
    internal void Reshuffle()
    {
        _main.AddRange(_discard);
        _discard.Clear();
    }
}
