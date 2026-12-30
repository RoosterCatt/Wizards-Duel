using ArcanaDuel.Content;
using ArcanaDuel.Core;
using Deal = ArcanaDuel.Play.Roguelike.Bazaar.Deal;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>The four tabs of the bazaar's sell list (user 2026-12-18), in the order they stand. The names travel in a choice online (<see cref="Net.RogueSession.BazaarSellSpell"/>).</summary>
public enum SellTab { Gear, Collection, Treasure, MainDeck }

/// <summary>
/// The bazaar's sell list, for both games, solo and with others: what the tabs are called, what stands in them, their counts, the words and the sale of a card out of the open tab. The screens only draw it.
/// The rules and the prices of a sale are in <see cref="Bazaar"/>.
/// </summary>
public static class SellList
{
    public const string Heading = "Sell cards and gear";

    public static IReadOnlyList<SellTab> Tabs { get; } = new[] { SellTab.Gear, SellTab.Collection, SellTab.Treasure, SellTab.MainDeck };

    /// <summary>What stands on a tab: its name and how many things in it can be sold.</summary>
    public static string TabText(Run run, ContentPack pack, SellTab tab) => $"{Name(tab)} ({Count(run, pack, tab)})";

    private static string Name(SellTab tab) => tab switch { SellTab.Gear => "Gear", SellTab.Collection => "Collection", SellTab.Treasure => "Treasure cards", _ => "Main deck" };

    /// <summary>One line of the Gear tab: a piece, whether it is worn (its sale asks first) and what it sells for.</summary>
    public sealed record GearRow(Gear Piece, bool Worn, int Price);

    /// <summary>The Gear tab: what the wizard wears, then the bag.</summary>
    public static IReadOnlyList<GearRow> Gear(Run run, ContentPack pack)
    {
        GearRow Row(Gear piece, bool worn) => new(piece, worn, Bazaar.GearSellPrice(RunGear.Price(piece)));
        return RunGear.Worn(run, pack).Select(g => Row(g, true)).Concat(RunGear.Bag(run, pack).Select(g => Row(g, false))).ToArray();
    }

    /// <summary>How many things can be sold in a tab: pieces of gear, or copies of cards.</summary>
    public static int Count(Run run, ContentPack pack, SellTab tab) => tab == SellTab.Gear ? Gear(run, pack).Count : Bazaar.SellRows(run, pack, tab).Sum(r => r.Copies);

    /// <summary>What a tab with nothing to sell says.</summary>
    public static string Empty(Run run, SellTab tab)
    {
        if (tab == SellTab.Gear) return "You have no gear to sell.";
        bool treasure = tab == SellTab.Treasure;
        int here = tab == SellTab.Collection ? run.Collection.Keys.Sum(id => Runs.FreeCopies(run, id)) : run.Deck is { } d ? DeckRules.Count(d, treasure) : 0;
        if (here == 0) return tab == SellTab.Collection ? "You have no cards outside your deck." : treasure ? "You have no treasure cards in your deck." : "You have no cards in your main deck.";
        if (tab != SellTab.Collection && DeckRules.Count(run.Deck!, !treasure) + here <= Bazaar.DeckFloor) return "The last card of your deck is not for sale.";
        return "No card here has a price.";
    }

    /// <summary>True when a card sold from this tab comes out of the deck: the screen asks <see cref="Question"/> first.</summary>
    public static bool AsksFirst(SellTab tab) => tab is SellTab.Treasure or SellTab.MainDeck;

    public static string Question(Run run, ContentPack pack, Spell spell) => $"Sell {spell.Name} for {Bazaar.SpellSellPrice(run, pack, spell)} gold? This takes it out of your deck.";

    public static string WornQuestion(Gear piece) => $"Take off {piece.Name} and sell it for {Bazaar.GearSellPrice(RunGear.Price(piece))} gold?";

    /// <summary>What a sale of a worn piece did (<see cref="Bazaar.SellWorn"/>): the gold, and the piece that took its place, which is the last one put on.</summary>
    public static string WornSold(Run was, Run now, ContentPack pack, string gearId) =>
        $"You sold {pack.GearById(gearId).Name} for {now.Gold - was.Gold} gold{(now.GearWorn.Count == was.GearWorn.Count ? $" and put on {pack.GearById(now.GearWorn[^1]).Name}" : "")}.";

    /// <summary>Sells one copy out of the pile of the tab, at the price of <see cref="Bazaar"/>. Refused as there, and when no copy lies in that pile.</summary>
    public static Deal Sell(Run run, ContentPack pack, Spell spell, SellTab tab) => tab switch
    {
        SellTab.Collection when Runs.FreeCopies(run, spell.Id) > 0 => Bazaar.Sell(run, spell, pack),
        SellTab.Treasure or SellTab.MainDeck => Bazaar.SellFromDeck(run, pack, spell, tab == SellTab.Treasure),
        _ => new Deal(run, false, $"There is no {spell.Name} here to sell."),
    };
}
