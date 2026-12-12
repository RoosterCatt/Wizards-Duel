namespace ArcanaDuel.Play.Roguelike;

/// <summary>[ours, 0.8.4.3, U36] Where a won card goes besides the collection, which always keeps a copy (<see cref="Runs.GainCards"/>): the reward page's 3-way choice.</summary>
public enum CardDestination
{
    /// <summary>The collection only; the deck is untouched.</summary>
    Collection,
    /// <summary>The run's main deck, if its limits allow a copy, else the collection only.</summary>
    MainDeck,
    /// <summary>The run's treasure pile (<see cref="Deck.SideCards"/>), if its treasure limit allows a copy, else the collection only.</summary>
    Treasure,
}
