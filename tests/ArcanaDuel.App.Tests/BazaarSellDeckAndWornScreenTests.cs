using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// N-bazaar items 3 and 4 on the solo bazaar page (WPF): a card that sits in the deck is listed ("Name xN (M in deck)") and its Sell ASKS first ("This takes it out of your deck.") before
/// <see cref="Bazaar.SellFromDeck"/> takes the copy out and pays; a "You wear" list shows each worn piece with the gear hover and a Sell that asks first (<see cref="Bazaar.SellWorn"/>); and buying a piece for a
/// slot already worn asks "You wear X. Sell it for N gold and wear Y?" (Yes: <see cref="Bazaar.BuyGearReplacing"/>; No: the buy as it was). The screens decide nothing: every price and every word asked is read
/// from <see cref="Bazaar"/>; the questions are answered through the <see cref="Sketch.Answer"/> shim and recorded, so a test can see that one WAS asked (and that a free copy's sale asks none).
/// </summary>
public sealed class BazaarSellDeckAndWornScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Run(Action body) => Sta.Run(() =>
    {
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    /// <summary>Answers every question with <paramref name="yes"/> and records the words asked.</summary>
    private static List<string> Answering(bool yes)
    {
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return yes; };
        return asked;
    }

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);
    private static bool Has(FrameworkElement page, string id) => Sta.Descendants(page).OfType<FrameworkElement>().Any(b => AutomationProperties.GetAutomationId(b) == id);
    private static void Click(FrameworkElement page, string id) { Sta.Layout(page, 1280, 720); Btn(page, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
    private static IEnumerable<string> Words(FrameworkElement page) => Sta.Words(page);

    private static RunEventPage Page(Run run, int level = 50, string place = "Sell")
    {
        var page = new RunEventPage(run, BazaarTabsScreenTests.At(level), Pack);
        page.ChooseBazaarTab(place);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static Run Fresh() => Runs.New(7, "fire", 2, Pack) with { Gold = 100 };

    private static int InDeck(Run run, string id) => DeckRules.Copies(run.Deck!, id, false) + DeckRules.Copies(run.Deck!, id, true);

    // ------------------------------------------------------------ item 3: a card in the deck

    [Fact]
    public void ACardInTheDeck_IsListedInTheMainDeckTabWithHowManyAreInIt_AsksBeforeSelling_AndNoMeansNothingChanges() => Run(() =>
    {
        var run = Fresh();
        string id = run.Deck!.Cards[0].SpellId;                       // a start card: in the deck, not in the collection
        var spell = Pack.Spell(id);
        int copies = InDeck(run, id);
        var page = Page(run);
        page.ChooseSellTab(SellTab.MainDeck);
        Sta.Layout(page, 1280, 720);
        Assert.Contains($"{spell.Name} x{copies}", Words(page));          // the label: owned, and how many of them are in the deck
        int price = Bazaar.SpellSellPrice(run, Pack, spell);
        Assert.Equal($"Sell {price}", Sta.Said(Btn(page, $"BazaarSell_{id}")));                  // the existing price

        var asked = Answering(yes: false);
        Click(page, $"BazaarSell_{id}");
        Assert.Single(asked);
        Assert.Contains("This takes it out of your deck.", asked[0]);                         // asked first
        Assert.Equal(100, page.Run.Gold);                                                      // "No": nothing paid ...
        Assert.Equal(copies, InDeck(page.Run, id));                                            // ... nothing taken out of the deck

        asked = Answering(yes: true);
        Click(page, $"BazaarSell_{id}");
        Assert.Single(asked);
        Assert.Equal(100 + price, page.Run.Gold);                                              // "Yes": paid ...
        Assert.Equal(copies - 1, InDeck(page.Run, id));                                        // ... one copy out of the deck ...
        Assert.Equal(copies - 1, Runs.DeckPool(page.Run, page.Run.Deck!)[id]);                // ... and owned one less
        Sta.Layout(page, 1280, 720);
        Assert.Contains($"{spell.Name} x{copies - 1}", Words(page));    // the row shows the new count
    });

    [Fact]
    public void AFreeCopyIsSoldWithNoQuestion_AndTheLastCardOfTheDeckIsNotOffered() => Run(() =>
    {
        // CONTROL: a card of the collection that is not in the deck sells at once (the question is only for a copy taken out of the deck).
        var free = Pack.Spells.First(s => s.Level is not null && s.GoesInDecks && s.SchoolId == "fire" && s.VersionOf is null && InDeck(Fresh(), s.Id) == 0);
        var run = Runs.WithCards(Fresh(), new[] { free });
        var page = Page(run);
        page.ChooseSellTab(SellTab.Collection);
        Sta.Layout(page, 1280, 720);
        var asked = Answering(yes: true);
        Click(page, $"BazaarSell_{free.Id}");
        Assert.Empty(asked);
        Assert.Equal(100 + Bazaar.SpellSellPrice(run, Pack, free), page.Run.Gold);

        // The last card of the deck: no row, and a call that gets through anyway (the page's own method) is refused with no question and no sale.
        string id = run.Deck!.Cards[0].SpellId;
        var one = run with { Deck = new Deck("d", "d", "fire", new[] { new DeckCard(id, 1) }), Collection = new Dictionary<string, int>() };
        var alone = Page(one);
        alone.ChooseSellTab(SellTab.MainDeck);
        Sta.Layout(alone, 1280, 720);
        Assert.False(Has(alone, $"BazaarSell_{id}"));
        asked = Answering(yes: true);
        alone.Sell(id);
        Assert.Empty(asked);
        Assert.Equal(100, alone.Run.Gold);
        Assert.Equal(1, InDeck(alone.Run, id));
        // CONTROL: one more card in the deck and the row is there.
        var two = Page(one with { Deck = new Deck("d", "d", "fire", new[] { new DeckCard(id, 2) }) });
        two.ChooseSellTab(SellTab.MainDeck);
        Sta.Layout(two, 1280, 720);
        Assert.True(Has(two, $"BazaarSell_{id}"));
    });

    // ------------------------------------------------------------ item 4a: what you wear

    [Fact]
    public void YouWear_ListsEveryWornPieceWithTheGearHover_AndItsSellAsksThenTakesItOffAndPays() => Run(() =>
    {
        var run = Fresh();
        var worn = RunGear.Worn(run, Pack);
        Assert.NotEmpty(worn);
        var page = Page(run);
        Assert.Contains("You wear", Words(page));
        foreach (var piece in worn)
        {
            var sell = Btn(page, $"BazaarSellWorn_{piece.Id}");
            Assert.Equal($"Sell {Bazaar.GearSellPrice(RunGear.Price(piece))}", Sta.Said(sell));
            var line = ArcanaDuel.Art.NewLook.On ? Sta.Part(page, $"SellPiece_{piece.Id}")! : Assert.IsAssignableFrom<FrameworkElement>(((FrameworkElement)sell).Parent);           // the row (a DockPanel) holds the hover
            var tip = Assert.IsType<ToolTip>(line.ToolTip);
            Assert.Equal($"GearTip_{piece.Id}", AutomationProperties.GetAutomationId((UIElement)tip.Content));   // the same tip the other gear rows use
        }

        var target = worn[0];
        int price = Bazaar.GearSellPrice(RunGear.Price(target));
        var bagBefore = run.GearBag.ToArray();
        var asked = Answering(yes: false);
        Click(page, $"BazaarSellWorn_{target.Id}");
        Assert.Single(asked);
        Assert.Contains(target.Name, asked[0]);
        Assert.Contains($"{price} gold", asked[0]);
        Assert.Contains(target.Id, page.Run.GearWorn);                                         // "No": still worn, nothing paid
        Assert.Equal(100, page.Run.Gold);

        asked = Answering(yes: true);
        Click(page, $"BazaarSellWorn_{target.Id}");
        Assert.Single(asked);
        Assert.DoesNotContain(target.Id, page.Run.GearWorn);                                   // taken off ...
        Assert.Equal(100 + price, page.Run.Gold);                                              // ... paid ...
        Assert.Equal(bagBefore, page.Run.GearBag);                                             // ... and NOT left in the bag
        Sta.Layout(page, 1280, 720);
        Assert.False(Has(page, $"BazaarSellWorn_{target.Id}"));                                // its line is gone
        Assert.True(Has(page, $"BazaarSellWorn_{worn[1].Id}"));                                // the others are still there
    });

    /// <summary>[user 2026-12-22] With "Equip new gear" on, the best piece of the bag takes the place of the one that is sold, and the page says so.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SellingWhatYouWear_PutsOnTheBestOfTheBag_WhenEquipIsOn(bool equip) => Run(() =>
    {
        var run = Fresh();
        var worn = RunGear.Worn(run, Pack)[0];
        var next = Pack.Gear.First(g => g.Slot == worn.Slot && g.Id != worn.Id && RunGear.CanWear(run, g));
        var page = Page(run with { GearBag = new[] { next.Id } });
        page.EquipNewGear = equip;
        Sta.Layout(page, 1280, 720);
        Answering(yes: true);
        Click(page, $"BazaarSellWorn_{worn.Id}");
        Assert.DoesNotContain(worn.Id, page.Run.GearWorn);
        Assert.Equal(equip, page.Run.GearWorn.Contains(next.Id));
        Assert.Equal(!equip, page.Run.GearBag.Contains(next.Id));
        Sta.Layout(page, 1280, 720);
        Assert.Contains($"You sold {worn.Name} for {Bazaar.GearSellPrice(RunGear.Price(worn))} gold{(equip ? $" and put on {next.Name}" : "")}.", Words(page));
    });

    // ------------------------------------------------------------ item 4b: buying for a worn slot

    /// <summary>A level-50 fire wizard in the start set with 5000 gold, and a shelf piece (of the page's own stock) the buy of which would replace a worn one: the first seed whose bazaar has one.</summary>
    private static (Run Run, string Piece) ARunWhereABuyReplaces()
    {
        for (int seed = 1; seed < 80; seed++)
        {
            var run = Runs.New(seed, "fire", 2, Pack) with { Gold = 5000 };
            var stock = Page(run).Stock;
            foreach (var id in stock.Gear)
                if (Bazaar.WouldReplace(run, stock, Pack, id, equip: true) is { } swap && swap.Old.Id != id) return (run, id);      // a shelf can hold the very piece that is worn
        }
        throw new InvalidOperationException("no seed has a shelf piece that replaces a worn one");
    }

    [Fact]
    public void BuyingForAWornSlot_Asks_YesSellsTheOldOne_NoKeepsItInTheBag_AndNothingWornMeansNoQuestion() => Run(() =>
    {
        var (run, id) = ARunWhereABuyReplaces();
        var stock = Page(run).Stock;
        var ask = Bazaar.WouldReplace(run, stock, Pack, id, equip: true)!;
        int price = stock.GearOffers.FirstOrDefault(o => o.Id == id)?.Price ?? RunGear.Price(Pack.GearById(id));

        // Yes: bought, worn, the old piece sold (its gold comes back), and the bag holds no leftover.
        var page = Page(run, place: "Gear");
        var asked = Answering(yes: true);
        Click(page, $"BazaarBuyGear_{id}");
        Assert.Equal(new[] { ask.Question }, asked);                                           // "You wear X. Sell it for N gold and wear Y?"
        Assert.Contains($"You wear {ask.Old.Name}. Sell it for {ask.SellPrice} gold and wear {ask.New.Name}?", asked[0]);
        Assert.Equal(5000 - price + ask.SellPrice, page.Run.Gold);
        Assert.Contains(id, page.Run.GearWorn);
        Assert.DoesNotContain(ask.Old.Id, page.Run.GearWorn);
        Assert.Equal(run.GearBag.Count, page.Run.GearBag.Count);                               // the old piece is sold, not in the bag
        Assert.DoesNotContain(id, page.Stock.Gear);                                            // off the shelves

        // No: today's buy. The new piece is worn and the old one goes to the bag; no gold back.
        var pageNo = Page(run, place: "Gear");
        asked = Answering(yes: false);
        Click(pageNo, $"BazaarBuyGear_{id}");
        Assert.Single(asked);
        Assert.Equal(5000 - price, pageNo.Run.Gold);
        Assert.Contains(id, pageNo.Run.GearWorn);
        Assert.Contains(ask.Old.Id, pageNo.Run.GearBag);                                       // CONTROL: this is what the Yes path sells
        Assert.Equal(run.GearBag.Count + 1, pageNo.Run.GearBag.Count);

        // CONTROL: with the Equip tick off the buy replaces nothing, so no question is asked and the piece goes to the bag.
        var pageOff = Page(run, place: "Gear");
        pageOff.EquipNewGear = false;
        asked = Answering(yes: true);
        Click(pageOff, $"BazaarBuyGear_{id}");
        Assert.Empty(asked);
        Assert.Contains(id, pageOff.Run.GearBag);
        Assert.Equal(5000 - price, pageOff.Run.Gold);
    });
}
