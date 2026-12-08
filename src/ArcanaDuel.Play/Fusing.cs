using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>A card of the player's hand that can become another one together with a second card. One entry for each thing it can become.</summary>
/// <param name="PartnerId">A card of the hand that goes with it, or null while the other one is still in the deck.</param>
public sealed record FusionView(int CardId, int? PartnerId, Spell Into);

/// <summary>Which cards of the hand go together.</summary>
public static class Fusing
{
    /// <summary>What two cards of the hand become, in either order, or null when they do not go together. Of several versions the first.</summary>
    public static Spell? Into(DuelView view, int aId, int bId) => Versions(view, aId, bId).FirstOrDefault();

    /// <summary>Everything two cards of the hand can become, in either order: one card, and its other versions after it. Empty when they do not go together.</summary>
    public static IReadOnlyList<Spell> Versions(DuelView view, int aId, int bId)
    {
        ArgumentNullException.ThrowIfNull(view);
        // The other one needs an entry of its own: a treasure card and an enchanted card have none.
        return view.Hand.FirstOrDefault(c => c.Id == bId) is { } b && aId != bId && view.Hand.FirstOrDefault(c => c.Id == aId) is { } a
            && view.Fusions.Any(g => g.CardId == bId)
            ? view.Fusions.Where(f => f.CardId == aId && f.Into.Fusion!.Other(a.Spell.Family) == b.Spell.Family).Select(f => f.Into).DistinctBy(s => s.Id).ToArray()
            : Array.Empty<Spell>();
    }

    /// <summary>The ids of the cards that go with this one, in the order of the hand.</summary>
    public static IReadOnlyList<int> Partners(DuelView view, int cardId)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Fusions.Any(f => f.CardId == cardId) ? view.Hand.Where(c => Into(view, cardId, c.Id) is not null).Select(c => c.Id).ToArray() : Array.Empty<int>();
    }
}
