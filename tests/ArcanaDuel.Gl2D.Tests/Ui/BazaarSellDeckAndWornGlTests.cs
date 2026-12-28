using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// N-bazaar items 3 and 4 on the solo bazaar page, the Gl2D twin of the WPF <c>BazaarSellDeckAndWornScreenTests</c>: a card in the deck is listed ("Name xN (M in deck)") and its Sell ASKS first ("This takes it out of
/// your deck.") before <see cref="Bazaar.SellFromDeck"/> takes it out and pays; "You wear" lists each worn piece with the gear hover and a Sell that asks first (<see cref="Bazaar.SellWorn"/>); buying for a slot
/// already worn asks "You wear X. Sell it for N gold and wear Y?" (Yes: <see cref="Bazaar.BuyGearReplacing"/>; No: the buy as it was). Every question is answered through <see cref="Sketch.Answer"/> (which answers
/// at once here) and recorded. Prices and words are read from <see cref="Bazaar"/>. Runs serial with the rest of the suite (the GL atlas is shared).
/// </summary>
[Collection("GlSounds")]
public sealed class BazaarSellDeckAndWornGlTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private static List<string> Answering(bool yes)
    {
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return yes; };
        return asked;
    }

    private static void Run(Action body)
    {
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    private static UiHost Mount(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
        return host;
    }

    private static List<string> Words(Element e)
    {
        var found = new List<string>();
        void Walk(Element x)
        {
            if (x is TextBlock t) found.Add(t.Text);
            if (x is PaperView.Back paper) found.AddRange(paper.Words);
            foreach (var c in x.VisualChildren) Walk(c);
        }
        Walk(e);
        return found;
    }

    private static void Press(RunEventPage page, string id) => page.Button(id)!.OnKeyDown(new KeyEventArgs(Key.Enter));

    private static RunEventPage Page(RogueRun run, int level = 50, string place = "Sell")
    {
        var page = new RunEventPage(run, BazaarTabsGlTests.At(level), Pack);
        page.ChooseBazaarTab(place);
        Mount(page);
        return page;
    }

    private static RogueRun Fresh() => Runs.New(7, "fire", 2, Pack) with { Gold = 100 };

    private static int InDeck(RogueRun run, string id) => DeckRules.Copies(run.Deck!, id, false) + DeckRules.Copies(run.Deck!, id, true);

    [Fact]
    public void ACardInTheDeck_IsListedInTheMainDeckTabWithHowManyAreInIt_AsksBeforeSelling_AndNoMeansNothingChanges() => Run(() =>
    {
        var run = Fresh();
        // A start card (in the deck, not in the collection) with the SHORTEST name: the toolkit cuts a line that runs past its room with dots, so a short one shows the whole label for the test to read.
        string id = run.Deck!.Cards.Select(c => c.SpellId).OrderBy(i => Pack.Spell(i).Name.Length).ThenBy(i => i, StringComparer.Ordinal).First();
        var spell = Pack.Spell(id);
        int copies = InDeck(run, id);
        var page = Page(run);
        page.ChooseSellTab(SellTab.MainDeck);
        Mount(page);
        Assert.Contains($"{spell.Name} x{copies}", Words(page));
        int price = Bazaar.SpellSellPrice(run, Pack, spell);
        Assert.Equal($"Sell {price}", page.Button($"BazaarSell_{id}")!.Text);

        var asked = Answering(yes: false);
        Press(page, $"BazaarSell_{id}");
        Assert.Single(asked);
        Assert.Contains("This takes it out of your deck.", asked[0]);
        Assert.Equal(100, page.Run.Gold);
        Assert.Equal(copies, InDeck(page.Run, id));

        asked = Answering(yes: true);
        Press(page, $"BazaarSell_{id}");
        Assert.Single(asked);
        Assert.Equal(100 + price, page.Run.Gold);
        Assert.Equal(copies - 1, InDeck(page.Run, id));
        Assert.Equal(copies - 1, Runs.DeckPool(page.Run, page.Run.Deck!)[id]);                 // owned one less
        Mount(page);
        Assert.Contains($"{spell.Name} x{copies - 1}", Words(page));
    });

    [Fact]
    public void AFreeCopyIsSoldWithNoQuestion_AndTheLastCardOfTheDeckIsNotOffered() => Run(() =>
    {
        // CONTROL: a card of the collection that is not in the deck sells at once.
        var free = Pack.Spells.First(s => s.Level is not null && s.GoesInDecks && s.SchoolId == "fire" && s.VersionOf is null && InDeck(Fresh(), s.Id) == 0);
        var run = Runs.WithCards(Fresh(), new[] { free });
        var page = Page(run);
        page.ChooseSellTab(SellTab.Collection);
        Mount(page);
        var asked = Answering(yes: true);
        Press(page, $"BazaarSell_{free.Id}");
        Assert.Empty(asked);
        Assert.Equal(100 + Bazaar.SpellSellPrice(run, Pack, free), page.Run.Gold);

        // The last card of the deck: no row, and a call that gets through anyway is refused with no question and no sale.
        string id = run.Deck!.Cards[0].SpellId;
        var one = run with { Deck = new Deck("d", "d", "fire", new[] { new DeckCard(id, 1) }), Collection = new Dictionary<string, int>() };
        var alone = Page(one);
        alone.ChooseSellTab(SellTab.MainDeck);
        Mount(alone);
        Assert.Null(alone.Button($"BazaarSell_{id}"));
        asked = Answering(yes: true);
        alone.Sell(id);
        Assert.Empty(asked);
        Assert.Equal(100, alone.Run.Gold);
        Assert.Equal(1, InDeck(alone.Run, id));
        // CONTROL: one more card in the deck and the row is there.
        var two = Page(one with { Deck = new Deck("d", "d", "fire", new[] { new DeckCard(id, 2) }) });
        two.ChooseSellTab(SellTab.MainDeck);
        Mount(two);
        Assert.NotNull(two.Button($"BazaarSell_{id}"));
    });

    [Fact]
    public void YouWear_ListsEveryWornPieceWithTheGearHover_AndItsSellAsksThenTakesItOffAndPays() => Run(() =>
    {
        var run = Fresh();
        var worn = RunGear.Worn(run, Pack);
        Assert.NotEmpty(worn);
        var page = Page(run);
        var host = Mount(page);
        Assert.Contains("You wear", Words(page));
        foreach (var piece in worn)
        {
            var sell = page.Button($"BazaarSellWorn_{piece.Id}")!;
            Assert.Equal($"Sell {Bazaar.GearSellPrice(RunGear.Price(piece))}", sell.Text);
            var line = Seen.Line(page, $"SellPiece_{piece.Id}", sell);                                                           // the row holds the hover
            var tip = Assert.IsType<HoverTip>(line.ToolTip);
            tip.OwnerHost = host;
            tip.Measure(new Size(1280, 720));
            Assert.True(tip.IsReady);
            Assert.Contains(piece.Name, Words(tip.Content!));                                   // the same tip the other gear rows use
        }

        var target = worn[0];
        int price = Bazaar.GearSellPrice(RunGear.Price(target));
        var bagBefore = run.GearBag.ToArray();
        var asked = Answering(yes: false);
        Press(page, $"BazaarSellWorn_{target.Id}");
        Assert.Single(asked);
        Assert.Contains(target.Name, asked[0]);
        Assert.Contains($"{price} gold", asked[0]);
        Assert.Contains(target.Id, page.Run.GearWorn);
        Assert.Equal(100, page.Run.Gold);

        asked = Answering(yes: true);
        Press(page, $"BazaarSellWorn_{target.Id}");
        Assert.Single(asked);
        Assert.DoesNotContain(target.Id, page.Run.GearWorn);
        Assert.Equal(100 + price, page.Run.Gold);
        Assert.Equal(bagBefore, page.Run.GearBag);                                             // NOT left in the bag
        Mount(page);
        Assert.Null(page.Button($"BazaarSellWorn_{target.Id}"));
        Assert.NotNull(page.Button($"BazaarSellWorn_{worn[1].Id}"));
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
        Mount(page);
        Answering(yes: true);
        Press(page, $"BazaarSellWorn_{worn.Id}");
        Assert.DoesNotContain(worn.Id, page.Run.GearWorn);
        Assert.Equal(equip, page.Run.GearWorn.Contains(next.Id));
        Assert.Equal(!equip, page.Run.GearBag.Contains(next.Id));
        Assert.Contains($"You sold {worn.Name} for {Bazaar.GearSellPrice(RunGear.Price(worn))} gold{(equip ? $" and put on {next.Name}" : "")}.", page.Note);
    });

    private static (RogueRun Run, string Piece) ARunWhereABuyReplaces()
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
    public void BuyingForAWornSlot_Asks_YesSellsTheOldOne_NoKeepsItInTheBag_AndEquipOffMeansNoQuestion() => Run(() =>
    {
        var (run, id) = ARunWhereABuyReplaces();
        var stock = Page(run).Stock;
        var ask = Bazaar.WouldReplace(run, stock, Pack, id, equip: true)!;
        int price = stock.GearOffers.FirstOrDefault(o => o.Id == id)?.Price ?? RunGear.Price(Pack.GearById(id));

        var page = Page(run, place: "Gear");
        var asked = Answering(yes: true);
        Press(page, $"BazaarBuyGear_{id}");
        Assert.Equal(new[] { ask.Question }, asked);
        Assert.Contains($"You wear {ask.Old.Name}. Sell it for {ask.SellPrice} gold and wear {ask.New.Name}?", asked[0]);
        Assert.Equal(5000 - price + ask.SellPrice, page.Run.Gold);
        Assert.Contains(id, page.Run.GearWorn);
        Assert.DoesNotContain(ask.Old.Id, page.Run.GearWorn);
        Assert.Equal(run.GearBag.Count, page.Run.GearBag.Count);
        Assert.DoesNotContain(id, page.Stock.Gear);

        var pageNo = Page(run, place: "Gear");
        asked = Answering(yes: false);
        Press(pageNo, $"BazaarBuyGear_{id}");
        Assert.Single(asked);
        Assert.Equal(5000 - price, pageNo.Run.Gold);
        Assert.Contains(id, pageNo.Run.GearWorn);
        Assert.Contains(ask.Old.Id, pageNo.Run.GearBag);                                        // CONTROL: this is what the Yes path sells
        Assert.Equal(run.GearBag.Count + 1, pageNo.Run.GearBag.Count);

        var pageOff = Page(run, place: "Gear");
        pageOff.EquipNewGear = false;
        asked = Answering(yes: true);
        Press(pageOff, $"BazaarBuyGear_{id}");
        Assert.Empty(asked);
        Assert.Contains(id, pageOff.Run.GearBag);
        Assert.Equal(5000 - price, pageOff.Run.Gold);
    });
}
