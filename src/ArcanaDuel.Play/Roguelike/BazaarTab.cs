namespace ArcanaDuel.Play.Roguelike;

/// <summary>The places of the bazaar, in the order their boards stand (user, playtest of 0.8.4.4: cards, gear, potions, sell and stash each have their own).</summary>
public enum BazaarPlace { Gear, Cards, Potions, Sell, Stash }

/// <summary>Which place of the bazaar a page shows: the page's own, never sent. Both games, alone and with others. The cards have three lists when a pool file is in play.</summary>
public sealed class BazaarTab
{
    /// <summary>The lists of cards: the name a board is known by and its words.</summary>
    public static IReadOnlyList<(string Name, string Label)> Lists { get; } = new[] { ("School", "Your school"), ("Universal", "Universal"), ("Other", "Other schools") };

    public static IReadOnlyList<BazaarPlace> Places(bool stash, bool cards = true) => Enum.GetValues<BazaarPlace>().Where(p => (stash || p != BazaarPlace.Stash) && (cards || p != BazaarPlace.Cards)).ToArray();

    public BazaarPlace Place { get; private set; }
    public string List { get; private set; } = "School";

    /// <summary>True when the cards come as three lists (a pool file made the stock); once seen they stay, also when everything on them is sold.</summary>
    public bool HasLists { get; private set; }

    private bool _opened;

    /// <summary>Every page tells it the shelves it shows. The first time, a bazaar without gear (the first ones of a run) opens on the cards.</summary>
    public void See(BazaarStock stock)
    {
        HasLists |= stock.SchoolSpells.Count + stock.UniversalSpells.Count + stock.OtherSpells.Count > 0;
        if (!_opened && stock.Gear.Count == 0) Place = BazaarPlace.Cards;
        _opened = true;
    }

    /// <summary>The name of what is on show: the place, or the list of cards.</summary>
    public string Shown => Place == BazaarPlace.Cards && HasLists ? List : Place.ToString();

    /// <summary>Opens a place or a list of cards by its name. An unknown name changes nothing.</summary>
    public bool Choose(string name)
    {
        if (Lists.Any(l => l.Name == name)) (Place, List) = (BazaarPlace.Cards, name);
        else if (Enum.GetNames<BazaarPlace>().Contains(name)) Place = Enum.Parse<BazaarPlace>(name);
        else return false;
        _opened = true;
        return true;
    }
}
