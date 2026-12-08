namespace ArcanaDuel.Play;

/// <summary>
/// The seven places a hand is drawn in. A card keeps the place it has; when a card leaves, its place stays empty and the
/// others do not move; new cards take the empty places from the left, in the order the hand lists them.
/// Pure: the same previous slots and the same hand always give the same slots.
/// </summary>
public static class HandSlots
{
    /// <summary>Places in a hand.</summary>
    public const int Count = 7;

    /// <summary>All places empty.</summary>
    public static IReadOnlyList<CardView?> Empty() => new CardView?[Count];

    /// <summary>
    /// The next slots. <paramref name="previous"/> is the slots you drew last time (<see cref="Empty"/> at the start);
    /// <paramref name="hand"/> is <see cref="DuelView.Hand"/> now. The result always has <see cref="Count"/> entries, null = empty.
    /// A card still in the hand is the new <see cref="CardView"/> (its <see cref="CardView.CanPay"/> may have changed) in its old place.
    /// </summary>
    public static IReadOnlyList<CardView?> Next(IReadOnlyList<CardView?>? previous, IReadOnlyList<CardView> hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        if (hand.Count > Count)
            throw new ArgumentException($"A hand holds at most {Count} cards, got {hand.Count}.", nameof(hand));

        var ids = Next(previous?.Select(c => c?.Id).ToArray(), hand.Select(c => c.Id).ToArray());
        var byId = hand.ToDictionary(c => c.Id);
        return ids.Select(id => id is { } i ? byId[i] : null).ToArray();
    }

    /// <summary>The same rule on card ids alone: null = empty place.</summary>
    public static IReadOnlyList<int?> Next(IReadOnlyList<int?>? previous, IReadOnlyList<int> hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        if (hand.Count > Count)
            throw new ArgumentException($"A hand holds at most {Count} cards, got {hand.Count}.", nameof(hand));
        if (hand.Distinct().Count() != hand.Count)
            throw new ArgumentException("Card ids in a hand must be different.", nameof(hand));

        var slots = new int?[Count];
        var inHand = new HashSet<int>(hand);

        // Cards that are still here keep their place. A repeated id in the old slots keeps only the first.
        var placed = new HashSet<int>();
        if (previous is not null)
            for (int i = 0; i < Math.Min(previous.Count, Count); i++)
                if (previous[i] is { } id && inHand.Contains(id) && placed.Add(id)) slots[i] = id;

        // New cards fill the empty places from the left, in hand order.
        int next = 0;
        foreach (int id in hand)
        {
            if (placed.Contains(id)) continue;
            while (slots[next] is not null) next++;   // room is guaranteed: at most Count cards in hand
            slots[next] = id;
        }
        return slots;
    }
}
