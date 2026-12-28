using System.Reflection;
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

/// <summary>The bazaar page of update 0.8.4.3, E4 (W2): with a pool file the shelves are four tabs (Gear, Your school, Universal, Other schools), the Gear tab holds two rows of up to four pieces and a
/// Discount column, a piece of gear shows its stats on hover and a card in the sell list shows the card. The screen only shows what <see cref="Bazaar"/> stocks (the prices are the stock's own, never
/// worked out here), so every number a test asserts is read from the stock the page holds, and the structure (which tab, which row, how many tiles) is what is pinned. Layout was checked by
/// structure and by the page-fit test only, never by looking at a picture. No real window is shown.</summary>
public sealed class BazaarTabsScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static string Arr(IEnumerable<string> ids) => "[" + string.Join(",", ids.Select(i => $"\"{i}\"")) + "]";

    private static int GearRows(Gear g, ContentPack pack) => GearText.Stats(g).Count + (GearText.DeckLine(g) is null ? 0 : 1) + GearText.Cards(g, pack).Count;

    /// <summary>A COPY of the starter pack with a pool file attached (a fresh instance: the pools are tied to the instance, so the shared pack stays "no file"): the fire bazaar sells three cards at lanes
    /// 0, 5 and 10, the Universal bazaar two, the ice and death bazaars three between them (the "other schools" of a fire wizard); the universal gear has rows 10, 20 and 30 of four pieces each.
    /// The pieces of the gear rows are the ones of the card file with the most stat lines, so some have more words than a tile shows.</summary>
    internal static (ContentPack Pack, string[] School, string[] Universal, string[] Other) FilePack()
    {
        var spells = Pack.Spells.Where(s => s.Level is not null && s.VersionOf is null && s.GoesInDecks).ToList();
        string[] Take(string school, int skip, int n) => spells.Where(s => s.SchoolId == school).Skip(skip).Take(n).Select(s => s.Id).ToArray();
        var fire = Take("fire", 0, 3);
        var universal = Take("storm", 0, 2);
        var ice = Take("ice", 0, 2);
        var death = Take("death", 0, 1);
        var gear = Pack.Gear.Where(g => !g.SchoolOnly).OrderByDescending(g => GearRows(g, Pack)).ThenBy(g => g.Id, StringComparer.Ordinal).Take(12).Select(g => g.Id).ToArray();
        string json = "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},"
            + "\"bazaar\":{\"universal\":{\"3\":" + Arr(universal) + "},\"pools\":{"
            + "\"fire\":{\"0\":" + Arr(fire.Take(1)) + ",\"5\":" + Arr(fire.Skip(1).Take(1)) + ",\"10\":" + Arr(fire.Skip(2)) + "},"
            + "\"ice\":{\"4\":" + Arr(ice) + "},\"death\":{\"6\":" + Arr(death) + "}},\"prices\":{}},"
            + "\"gear\":{\"pools\":{\"universal\":{\"10\":" + Arr(gear.Take(4)) + ",\"20\":" + Arr(gear.Skip(4).Take(4)) + ",\"30\":" + Arr(gear.Skip(8)) + "}}}}";
        var file = RunPools.Apply(Pack with { Gear = Pack.Gear.ToArray() }, RunPools.Parse(json)!);
        Assert.NotNull(RunPools.Of(file));
        return (file, fire, universal, ice.Concat(death).ToArray());
    }

    private static Run Rich(ContentPack pack) => Runs.New(7, "fire", 2, pack) with { Gold = 5000 };

    internal static MapNode At(int level = 25) => new(40, 5, 2, EventKind.Bazaar, level, Array.Empty<int>());

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static bool Has(FrameworkElement page, string id) => Sta.Descendants(page).OfType<FrameworkElement>().Any(e => AutomationProperties.GetAutomationId(e) == id);

    private static void Click(FrameworkElement page, string id) => Btn(page, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Lay(FrameworkElement page) => Sta.Layout(page, 1280, 720);

    /// <summary>The pieces in a row, or among the discounts. The new page has them all in one list: the first row, the second, the discounts.</summary>
    private static string[] TileIds(RunEventPage page, string panelId)
    {
        if (ArcanaDuel.Art.NewLook.On)
        {
            var all = Sta.Ids(page, "Gear_").Select(i => i["Gear_".Length..]).ToArray();
            int one = page.Stock.GearRow1.Count, two = one + page.Stock.GearRow2.Count;
            Assert.Equal(two + page.Stock.GearDiscount.Count, all.Length);
            return panelId switch { "BazaarGearRow1" => all[..one], "BazaarGearRow2" => all[one..two], _ => all[two..] };
        }
        return Sta.Descendants(Sta.Descendants(page).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == panelId))
            .OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).Where(i => i.StartsWith("Gear_", StringComparison.Ordinal)).Select(i => i["Gear_".Length..]).ToArray();
    }

    private static IEnumerable<string> Words(DependencyObject root) => Sta.Words(root);

    private static string[] BuyTexts(FrameworkElement page) =>
        Sta.Descendants(page).OfType<FrameworkElement>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("BazaarBuy_", StringComparison.Ordinal)).Select(Sta.Said).ToArray();

    [Fact]
    public void WithAFile_TheShelvesAreFourTabs_AndTheGearTabIsShownFirst() => Quiet(() =>
    {
        var (pack, _, _, _) = FilePack();
        var page = new RunEventPage(Rich(pack), At(), pack);
        Lay(page);
        Assert.True(page.HasTabs);
        Assert.Equal("Gear", page.BazaarTabShown);
        Assert.False(Has(page, "BazaarTab_School"));                                         // the lists belong to the cards
        Assert.Empty(Sta.Descendants(page).OfType<CardControl>());                           // the Gear tab holds no spell card
        Assert.NotEmpty(TileIds(page, "BazaarGearRow1"));                                    // ... it holds the gear
        Click(page, "BazaarTab_Cards");
        Lay(page);
        foreach (var (name, label) in new[] { ("School", "Your school"), ("Universal", "Universal"), ("Other", "Other schools") }) Assert.Equal(label, Sta.Said(Btn(page, $"BazaarTab_{name}")));
        Assert.Equal("School", page.BazaarTabShown);
        // CONTROL: the same page without a file has one list of cards, so the check can tell the two apart.
        var plain = new RunEventPage(Runs.New(7, "fire", 2, Pack) with { Gold = 900 }, At(50), Pack);
        Lay(plain);
        Assert.False(plain.HasTabs);
        Click(plain, "BazaarTab_Cards");
        Lay(plain);
        Assert.False(Has(plain, "BazaarTab_School"));
        Assert.Equal(plain.Stock.Spells.Select(o => $"Buy {o.Price}"), BuyTexts(plain));
    });

    [Fact]
    public void TheGearTab_ShowsRowOneOnTop_RowTwoUnderIt_AndTheDiscountPiecesAtTheirOwnPrice() => Quiet(() =>
    {
        var (pack, _, _, _) = FilePack();
        var page = new RunEventPage(Rich(pack), At(25), pack);                                // level 25: row 20 on top, row 30 under it, row 10 for the discount
        Lay(page);
        var stock = page.Stock;
        Assert.Equal(Bazaar.GearRowSlots, stock.GearRow1.Count);
        Assert.Equal(stock.GearRow1, TileIds(page, "BazaarGearRow1"));                       // the top row IS the stock's first row ...
        Assert.Equal(stock.GearRow2, TileIds(page, "BazaarGearRow2"));                       // ... and the second row the second
        Assert.NotEqual(stock.GearRow1, stock.GearRow2);
        Assert.Equal(Bazaar.GearDiscountSlots, stock.GearDiscount.Count);
        Assert.Equal(stock.GearDiscount.Select(d => d.Id), TileIds(page, "BazaarGearDiscount"));
        if (!ArcanaDuel.Art.NewLook.On) Assert.Contains("Discount", Words(page));
        foreach (var sale in stock.GearDiscount)
        {
            int full = RunGear.Price(pack.GearById(sale.Id));
            Assert.True(sale.Price < full);
            Assert.Equal($"Buy {sale.Price}", Sta.Said(Btn(page, $"BazaarBuyGear_{sale.Id}")));              // the discounted price on the button ...
            Assert.Equal(ArcanaDuel.Art.NewLook.On ? $"was {full}" : $"Was {full}, now {sale.Price}", Sta.Said(Sta.Part(page, $"BazaarWas_{sale.Id}")));   // ... and what it was
        }
        foreach (var id in stock.GearRow1.Concat(stock.GearRow2))                                                       // a row piece: the full price, as the stock says
            Assert.Equal($"Buy {stock.GearOffers.First(o => o.Id == id).Price}", Sta.Said(Btn(page, $"BazaarBuyGear_{id}")));
        // Buying a discount piece charges the discounted price (the page asks Bazaar.BuyGear) and takes it off the column.
        var first = stock.GearDiscount[0];
        int gold = page.Run.Gold;
        Sketch.Answer = _ => false;                                                          // N-bazaar item 4b: a buy that takes a worn piece off asks first; "No" is the buy as it always was (the old piece to the bag, no gold back)
        Click(page, $"BazaarBuyGear_{first.Id}");
        Sketch.Answer = _ => true;
        Assert.Equal(gold - first.Price, page.Run.Gold);
        Lay(page);
        Assert.DoesNotContain(first.Id, TileIds(page, "BazaarGearDiscount"));
        Assert.Equal("Gear", page.BazaarTabShown);                                           // the tab stays on Gear after a buy
        // CONTROL: at level 12 the lowest present row (10) is row one, so there is no row below it and NO discount section.
        var low = new RunEventPage(Rich(pack), At(12), pack);
        Lay(low);
        Assert.Empty(low.Stock.GearDiscount);
        Assert.False(Has(low, "BazaarGearDiscount"));
        Assert.Empty(Sta.Ids(low, "BazaarWas_"));
        Assert.DoesNotContain("Discount", Words(low));
    });

    [Fact]
    public void EachSpellTab_ListsItsOwnOffers_WithTheirOwnPrice_AndABuyKeepsTheTab() => Quiet(() =>
    {
        var (pack, school, universal, other) = FilePack();
        var page = new RunEventPage(Rich(pack), At(25), pack);
        Lay(page);
        var stock = page.Stock;
        Assert.Equal(school.Length, stock.SchoolSpells.Count);
        Assert.Equal(universal.Length, stock.UniversalSpells.Count);
        Assert.Equal(other.Length, stock.OtherSpells.Count);
        Click(page, "BazaarTab_Cards");
        Lay(page);
        foreach (var (tab, offers) in new[] { ("School", stock.SchoolSpells), ("Universal", stock.UniversalSpells), ("Other", stock.OtherSpells) })
        {
            Click(page, $"BazaarTab_{tab}");
            Lay(page);
            Assert.Equal(tab, page.BazaarTabShown);
            Assert.Equal(offers.Count, Sta.Descendants(page).OfType<CardControl>().Count());                       // this tab's cards only
            Assert.Equal(offers.Select(o => $"Buy {o.Price}").Order(), BuyTexts(page).Order());                    // each at its own tab price
            Assert.DoesNotContain(Sta.Descendants(page).OfType<FrameworkElement>(), b => AutomationProperties.GetAutomationId(b).StartsWith("Gear_", StringComparison.Ordinal));   // no gear tile on a spell tab
        }
        // Buying from the Other tab takes that offer off it and the page stays on the tab (the page rebuilds after every deal).
        int others = stock.OtherSpells.Count;
        int at = page.Stock.Spells.ToList().FindIndex(o => ReferenceEquals(o, page.Stock.OtherSpells[0]));
        int gold = page.Run.Gold, price = page.Stock.OtherSpells[0].Price;
        Click(page, $"BazaarBuy_{at}");
        Assert.Equal(gold - price, page.Run.Gold);
        Assert.Equal("Other", page.BazaarTabShown);
        Lay(page);
        Assert.Equal(others - 1, Sta.Descendants(page).OfType<CardControl>().Count());
        // And back on Gear the gear is there again.
        Click(page, "BazaarTab_Gear");
        Lay(page);
        Assert.Empty(Sta.Descendants(page).OfType<CardControl>());
        Assert.NotEmpty(TileIds(page, "BazaarGearRow1"));
    });

    [Fact]
    public void AGearTile_ShowsAllItsStatsOnHover_InTheRowsTheDiscountAndTheSellList() => Quiet(() =>
    {
        var (pack, _, _, _) = FilePack();
        var page = new RunEventPage(Rich(pack), At(25), pack) { EquipNewGear = false };      // the piece bought at the end goes to the bag, also where the start set left a slot empty
        Lay(page);
        // The pieces of the file's rows have several words each, more than the tile shows (it cuts at one line and says "and N more").
        var tiles = Sta.Descendants(page).OfType<FrameworkElement>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("Gear_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2 * Bazaar.GearRowSlots + Bazaar.GearDiscountSlots, tiles.Length);
        bool cut = false;
        foreach (var tile in tiles)
        {
            var piece = pack.GearById(AutomationProperties.GetAutomationId(tile)["Gear_".Length..]);
            var tip = Assert.IsType<ToolTip>(tile.ToolTip);
            var said = Words((DependencyObject)tip.Content).ToArray();
            Assert.Contains(piece.Name, said);
            foreach (var s in GearText.Stats(piece)) Assert.Contains($"{s.Label} {s.Text}", said);            // EVERY stat, not the first line
            Assert.DoesNotContain(said, w => w.StartsWith("and ", StringComparison.Ordinal) && w.EndsWith(" more", StringComparison.Ordinal));
            // CONTROL: the tile itself is cut, so the tooltip is what shows the rest.
            if (ArcanaDuel.Art.NewLook.On)          // there the size of the tile says how many lines it has room for: one that does not say all says that there is more
            {
                string on = Sta.Said(tile);
                bool all = GearText.Stats(piece).All(s => on.Contains(s.Label, StringComparison.Ordinal)), more = on.Split('\n').Any(w => w.StartsWith("and ", StringComparison.Ordinal) && w.Contains(" more", StringComparison.Ordinal));
                Assert.True(all || more, $"{piece.Name}: {on}");
                continue;
            }
            int shown = page.Stock.GearDiscount.Any(d => d.Id == piece.Id) ? 1 : 4;
            if (GearRows(piece, pack) > shown) { cut = true; Assert.Contains(Sta.Said(tile).Split('\n'), w => w.StartsWith("and ", StringComparison.Ordinal) && w.Contains(" more", StringComparison.Ordinal)); }
        }
        if (!ArcanaDuel.Art.NewLook.On) Assert.True(cut, "no piece with more words than a tile shows: the control did not run");
        // The sell-your-gear list too: buy a piece, and its line in "Sell your gear" has the same tooltip.
        string id = page.Stock.GearRow1[0];
        page.BuyGear(id);
        page.ChooseBazaarTab("Sell");
        Lay(page);
        var line = Sta.Part(page, $"SellPiece_{id}") ?? (FrameworkElement)Btn(page, $"BazaarSellGear_{id}").Parent;
        Assert.Contains(pack.GearById(id).Name, Words((DependencyObject)Assert.IsType<ToolTip>(line.ToolTip).Content));
    });

    [Fact]
    public void ACardInTheSellList_ShowsTheWholeCardOnHover_AndNothingIsInTheListWhenThereIsNoCard() => Quiet(() =>
    {
        var spell = Pack.Spells.First(s => s.GoesInDecks && s.Level == 1 && s.SchoolId == "fire");
        var run = Runs.WithCards(Runs.New(3, "fire", 1) with { Level = 12, Gold = 100 }, new[] { spell, spell });      // a run with no deck yet: both copies are free to sell
        var page = new RunEventPage(run, At(12), Pack);
        Lay(page);
        page.ChooseSellTab(SellTab.Collection);
        Lay(page);
        Assert.True(Runs.FreeCopies(page.Run, spell.Id) >= 1);
        var line = Sta.Part(page, $"SellCard_{spell.Id}") ?? (FrameworkElement)Btn(page, $"BazaarSell_{spell.Id}").Parent;
        var tip = Assert.IsType<ToolTip>(line.ToolTip);
        Assert.Null(tip.Content);                                                             // made only when wanted ...
        var opening = (ToolTipEventArgs)typeof(ToolTipEventArgs).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, new[] { typeof(bool) })!.Invoke(new object[] { true });
        opening.RoutedEvent = FrameworkElement.ToolTipOpeningEvent;
        line.RaiseEvent(opening);                                                             // ... as the mouse rests on the line
        Assert.IsType<CardControl>(tip.Content);
        // CONTROL: a run with no spare card has no sell line, so no preview to make.
        var none = new RunEventPage(Runs.New(3, "fire", 1) with { Level = 12, Gold = 100 }, At(12), Pack);
        none.ChooseSellTab(SellTab.Collection);
        Lay(none);
        Assert.False(Has(none, $"BazaarSell_{spell.Id}"));
    });
}
