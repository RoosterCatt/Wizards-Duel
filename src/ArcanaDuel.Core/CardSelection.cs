namespace ArcanaDuel.Core;

/// <summary>The answer to a discard or treasure draw request. Anything but <see cref="Done"/> changed nothing.</summary>
public enum CardRequestResult
{
    Done,

    /// <summary>The controller already returned its action, so this selection is closed.</summary>
    SelectionEnded,

    /// <summary>That card is not in this wizard's hand.</summary>
    NotInHand,

    /// <summary>A treasure card cannot be discarded on the turn it was drawn.</summary>
    DrawnThisTurn,

    /// <summary>A treasure card can only be drawn while holding fewer than seven cards.</summary>
    HandFull,

    SideDeckEmpty,

    /// <summary>That enchant does not go on that card, or the two cards do not become another one.</summary>
    DoesNotFit,
}

/// <summary>
/// What a wizard can do while choosing its action: look at its cards, discard, draw treasure cards and choose the school of its next
/// school pips, any number of times and in any order. The controller gets one per selection, and it stops working once the action is chosen.
/// </summary>
public sealed class CardSelection
{
    private readonly Combatant _wizard;
    private readonly CardPiles _cards;
    private readonly IRandom _rng;
    private readonly Action<DuelEvent>? _onEvent;
    private readonly HashSet<Card> _drawnThisTurn = new();
    private bool _ended;

    internal CardSelection(Combatant wizard, CardPiles cards, IRandom rng, Action<DuelEvent>? onEvent)
    {
        _wizard = wizard;
        _cards = cards;
        _rng = rng;
        _onEvent = onEvent;
    }

    public IReadOnlyList<Card> Hand => _cards.Hand;
    public int MainCount => _cards.MainCount;
    public int SideCount => _cards.SideCount;

    /// <summary>Discards a card from the hand. The slot stays empty until the next refill or a treasure draw.</summary>
    public CardRequestResult Discard(Card card)
    {
        if (_ended) return CardRequestResult.SelectionEnded;
        if (!_cards.Hand.Contains(card)) return CardRequestResult.NotInHand;
        if (_drawnThisTurn.Contains(card)) return CardRequestResult.DrawnThisTurn;

        _cards.Discard(card);
        _onEvent?.Invoke(new DuelEvent.CardDiscarded(_wizard, card));
        return CardRequestResult.Done;
    }

    /// <summary>Draws one random treasure card from the side deck. It can be cast this turn.</summary>
    public CardRequestResult DrawTreasure(out Card? card)
    {
        card = null;
        if (_ended) return CardRequestResult.SelectionEnded;
        if (_cards.Hand.Count >= CardPiles.MaxHand) return CardRequestResult.HandFull;
        if (_cards.SideCount == 0) return CardRequestResult.SideDeckEmpty;

        card = _cards.DrawTreasure(_rng);
        _drawnThisTurn.Add(card);
        _onEvent?.Invoke(new DuelEvent.TreasureDrawn(_wizard, card));
        return CardRequestResult.Done;
    }

    /// <summary>Puts an enchant from the hand on another card of the hand. Its slot stays empty until the next refill or a treasure draw.</summary>
    public CardRequestResult Enchant(Card enchant, Card on)
    {
        if (_ended) return CardRequestResult.SelectionEnded;
        if (!_cards.Hand.Contains(enchant) || !_cards.Hand.Contains(on)) return CardRequestResult.NotInHand;
        if (!_cards.Enchant(enchant, on)) return CardRequestResult.DoesNotFit;
        _onEvent?.Invoke(new DuelEvent.CardEnchanted(_wizard, enchant, on));
        return CardRequestResult.Done;
    }

    /// <summary>What a card of the hand can become, see <see cref="CardPiles.FusionsOf"/>.</summary>
    public IReadOnlyList<FusionChance> FusionsOf(Card card) => _cards.FusionsOf(card);

    /// <summary>The versions these two can become.</summary>
    public IReadOnlyList<Spell> FusionsOf(Card a, Card b) => _cards.FusionsOf(a, b);

    /// <summary>Makes one card out of two of the hand. One slot stays empty until the next refill or a treasure draw.</summary>
    /// <param name="version">The spell id of the card to make, when the two can become several versions. Null = the first.</param>
    public CardRequestResult Fuse(Card a, Card b, out Card? made, string? version = null)
    {
        made = null;
        if (_ended) return CardRequestResult.SelectionEnded;
        if (!_cards.Hand.Contains(a) || !_cards.Hand.Contains(b)) return CardRequestResult.NotInHand;
        made = _cards.Fuse(a, b, version);
        if (made is null) return CardRequestResult.DoesNotFit;
        _onEvent?.Invoke(new DuelEvent.CardsFused(_wizard, a, b, made));
        return CardRequestResult.Done;
    }

    /// <summary>Chooses the school of the school pips to come, one of the seven. The power stored so far is kept.</summary>
    public CardRequestResult ChoosePipSchool(string school)
    {
        if (_ended) return CardRequestResult.SelectionEnded;
        if (!Spell.SevenSchools.Contains(school)) throw new ArgumentException($"There are no pips of '{school}'.", nameof(school));
        _wizard.PipSchool = school;
        return CardRequestResult.Done;
    }

    internal void End() => _ended = true;
}
