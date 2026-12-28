using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The bazaar page of update 0.8.4.3, E4 (W2), the Gl2D twin of the WPF <c>BazaarTabsScreenTests</c>: with a pool file the shelves are four tabs (Gear, Your school, Universal, Other schools), the
/// Gear tab holds two rows of up to four pieces and a Discount column, a piece of gear shows its stats on hover (<see cref="HoverTip"/>) and a card in the sell list shows the card. The screen only
/// shows what <see cref="Bazaar"/> stocks (the prices are the stock's own, never worked out here), so every number a test asserts is read from the stock the page holds, and the structure (which tab,
/// which row, how many tiles) is what is pinned. Layout was checked by structure and by the page-fit test only, never by looking at a picture. Runs serial with the rest of the suite (the GL atlas is shared).</summary>
[Collection("GlSounds")]
public sealed class BazaarTabsGlTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    private static UiHost Mount(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
        return host;
    }

    private static List<T> All<T>(Element e) where T : Element
    {
        var found = new List<T>();
        void Walk(Element x)
        {
            if (x is T t) found.Add(t);
            foreach (var c in x.VisualChildren) Walk(c);
        }
        Walk(e);
        return found;
    }

    private static List<string> Words(Element e) => Seen.Words(e).ToList();

    private static void Press(RunEventPage page, string id) => page.Button(id)!.OnKeyDown(new KeyEventArgs(Key.Enter));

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

    private static RogueRun Rich(ContentPack pack) => Runs.New(7, "fire", 2, pack) with { Gold = 5000 };

    internal static MapNode At(int level = 25) => new(40, 5, 2, EventKind.Bazaar, level, Array.Empty<int>());

    private static IReadOnlyList<ActionButton> BuyBoards(RunEventPage page) =>
        page.ButtonIds.Where(i => i.StartsWith("BazaarBuy_", StringComparison.Ordinal)).Select(i => page.Button(i)!).ToList();

    /// <summary>Makes the tip of an element as the host does at its first draw, and returns what it holds.</summary>
    private static Element TipContent(Element on, UiHost host)
    {
        var tip = Assert.IsType<HoverTip>(on.ToolTip);
        Assert.Null(tip.Content);                                                           // made only when wanted
        tip.OwnerHost = host;
        tip.Measure(new Size(1280, 720));
        Assert.True(tip.IsReady);
        return tip.Content!;
    }

    [Fact]
    public void WithAFile_TheShelvesAreFourTabs_AndTheGearTabIsShownFirst() => Quiet(() =>
    {
        var (pack, _, _, _) = FilePack();
        var page = new RunEventPage(Rich(pack), At(), pack);
        Mount(page);
        Assert.True(page.HasTabs);
        Assert.Equal("Gear", page.BazaarTabShown);
        Assert.Null(page.Button("BazaarTab_School"));                                       // the lists belong to the cards
        Assert.Empty(All<CardControl>(page));                                               // the Gear tab holds no spell card
        Assert.NotEmpty(page.GearRows["Row1"]);                                             // ... it holds the gear
        Press(page, "BazaarTab_Cards");
        Mount(page);
        foreach (var (name, label) in new[] { ("School", "Your school"), ("Universal", "Universal"), ("Other", "Other schools") }) Assert.Equal(label, page.Button($"BazaarTab_{name}")!.Text);
        Assert.Equal("School", page.BazaarTabShown);
        // CONTROL: the same page without a file has one list of cards, so the check can tell the two apart.
        var plain = new RunEventPage(Runs.New(7, "fire", 2, Pack) with { Gold = 900 }, At(50), Pack);
        Mount(plain);
        Assert.False(plain.HasTabs);
        Press(plain, "BazaarTab_Cards");
        Mount(plain);
        Assert.Null(plain.Button("BazaarTab_School"));
        Assert.Equal(plain.Stock.Spells.Select(o => $"Buy {o.Price}"), BuyBoards(plain).Select(b => b.Text));
    });

    [Fact]
    public void TheGearTab_ShowsRowOneOnTop_RowTwoUnderIt_AndTheDiscountPiecesAtTheirOwnPrice() => Quiet(() =>
    {
        var (pack, _, _, _) = FilePack();
        var page = new RunEventPage(Rich(pack), At(25), pack);                               // level 25: row 20 on top, row 30 under it, row 10 for the discount
        var host = Mount(page);
        var stock = page.Stock;
        Assert.Equal(Bazaar.GearRowSlots, stock.GearRow1.Count);
        Assert.Equal(stock.GearRow1, page.GearRows["Row1"]);                                // the top row IS the stock's first row ...
        Assert.Equal(stock.GearRow2, page.GearRows["Row2"]);                                // ... and the second row the second
        Assert.NotEqual(stock.GearRow1, stock.GearRow2);
        Assert.Equal(Bazaar.GearDiscountSlots, stock.GearDiscount.Count);
        Assert.Equal(stock.GearDiscount.Select(d => d.Id), page.GearRows["Discount"]);
        if (!Seen.New) Assert.Contains("Discount", Words(page));
        // The row pieces stand above the next row's, and the discount column beside them.
        double Top(string id) => HoverTip.OnScreen(page.GearTiles[id]).Top;
        Assert.True(Top(stock.GearRow1[0]) < Top(stock.GearRow2[0]));
        foreach (var sale in stock.GearDiscount)
        {
            int full = RunGear.Price(pack.GearById(sale.Id));
            Assert.True(sale.Price < full);
            Assert.Equal($"Buy {sale.Price}", page.Button($"BazaarBuyGear_{sale.Id}")!.Text);                // the discounted price on the board ...
            if (Seen.New) Assert.Equal($"was {full}", Seen.Said(Seen.The(page, $"BazaarWas_{sale.Id}")));     // ... and what it was
            else Assert.Contains($"Was {full}, now {sale.Price}", Words(page));
        }
        foreach (var id in stock.GearRow1.Concat(stock.GearRow2))                                              // a row piece: the full price, as the stock says
            Assert.Equal($"Buy {stock.GearOffers.First(o => o.Id == id).Price}", page.Button($"BazaarBuyGear_{id}")!.Text);
        // Buying a discount piece charges the discounted price (the page asks Bazaar.BuyGear) and takes it off the column.
        var first = stock.GearDiscount[0];
        int gold = page.Run.Gold;
        Sketch.Answer = _ => false;                                                                            // N-bazaar item 4b: a buy that takes a worn piece off asks first; "No" is the buy as it always was (the old piece to the bag, no gold back)
        Press(page, $"BazaarBuyGear_{first.Id}");
        Sketch.Answer = _ => true;
        Assert.Equal(gold - first.Price, page.Run.Gold);
        Mount(page);
        Assert.DoesNotContain(first.Id, page.GearRows["Discount"]);
        Assert.Equal("Gear", page.BazaarTabShown);                                           // the tab stays on Gear after a buy
        // CONTROL: at level 12 the lowest present row (10) is row one, so there is no row below it and NO discount section.
        var low = new RunEventPage(Rich(pack), At(12), pack);
        Mount(low);
        Assert.Empty(low.Stock.GearDiscount);
        Assert.False(low.GearRows.ContainsKey("Discount"));
        Assert.DoesNotContain("Discount", Words(low));
        Assert.Empty(Seen.Ids(low, "BazaarWas_"));
    });

    [Fact]
    public void EachSpellTab_ListsItsOwnOffers_WithTheirOwnPrice_AndABuyKeepsTheTab() => Quiet(() =>
    {
        var (pack, school, universal, other) = FilePack();
        var page = new RunEventPage(Rich(pack), At(25), pack);
        Mount(page);
        var stock = page.Stock;
        Assert.Equal(school.Length, stock.SchoolSpells.Count);
        Assert.Equal(universal.Length, stock.UniversalSpells.Count);
        Assert.Equal(other.Length, stock.OtherSpells.Count);
        Press(page, "BazaarTab_Cards");
        Mount(page);
        foreach (var (tab, offers) in new[] { ("School", stock.SchoolSpells), ("Universal", stock.UniversalSpells), ("Other", stock.OtherSpells) })
        {
            Press(page, $"BazaarTab_{tab}");
            Mount(page);
            Assert.Equal(tab, page.BazaarTabShown);
            Assert.Equal(offers.Count, All<CardControl>(page).Count);                                           // this tab's cards only
            Assert.Equal(offers.Select(o => $"Buy {o.Price}").Order(), BuyBoards(page).Select(b => b.Text).Order());   // each at its own tab price
            Assert.Empty(page.GearTiles);                                                                       // no gear tile on a spell tab
        }
        // Buying from the Other tab takes that offer off it and the page stays on the tab (the page rebuilds after every deal).
        int others = stock.OtherSpells.Count;
        int at = page.Stock.Spells.ToList().FindIndex(o => ReferenceEquals(o, page.Stock.OtherSpells[0]));
        int gold = page.Run.Gold, price = page.Stock.OtherSpells[0].Price;
        Press(page, $"BazaarBuy_{at}");
        Assert.Equal(gold - price, page.Run.Gold);
        Assert.Equal("Other", page.BazaarTabShown);
        Mount(page);
        Assert.Equal(others - 1, All<CardControl>(page).Count);
        // And back on Gear the gear is there again.
        Press(page, "BazaarTab_Gear");
        Mount(page);
        Assert.Empty(All<CardControl>(page));
        Assert.NotEmpty(page.GearRows["Row1"]);
    });

    [Fact]
    public void AGearTile_ShowsAllItsStatsOnHover_InTheRowsTheDiscountAndTheSellList() => Quiet(() =>
    {
        var (pack, _, _, _) = FilePack();
        var page = new RunEventPage(Rich(pack), At(25), pack) { EquipNewGear = false };      // the piece bought at the end goes to the bag, also where the start set left a slot empty
        var host = Mount(page);
        // The pieces of the file's rows have several words each, more than the tile shows (it cuts at one line and says "and N more").
        Assert.Equal(2 * Bazaar.GearRowSlots + Bazaar.GearDiscountSlots, page.GearTiles.Count);
        bool cut = false;
        foreach (var (id, tile) in page.GearTiles)
        {
            var piece = pack.GearById(id);
            var said = Words(TipContent(tile, host));
            Assert.Contains(piece.Name, said);
            foreach (var s in GearText.Stats(piece)) Assert.Contains($"{s.Label} {s.Text}", said);            // EVERY stat, not the first line
            Assert.DoesNotContain(said, w => w.StartsWith("and ", StringComparison.Ordinal) && w.EndsWith(" more", StringComparison.Ordinal));
            // CONTROL: the tile itself is cut, so the tooltip is what shows the rest.
            int shown = page.Stock.GearDiscount.Any(d => d.Id == piece.Id) ? 1 : 4;
            if (Seen.New) shown = GearText.Stats(piece).Select(s => $"{s.Label} {s.Text}").Concat(GearText.Cards(piece, pack)).Append(GearText.DeckLine(piece) ?? "").Count(l => l.Length > 0 && Words(tile).Any(w => w.Contains(l, StringComparison.Ordinal)));      // the new tile has as many lines as it has room for
            if (GearRows(piece, pack) > shown) { cut = true; Assert.Contains(Words(tile), w => w.StartsWith("and ", StringComparison.Ordinal) && w.Contains(" more", StringComparison.Ordinal)); }
        }
        Assert.True(cut || Seen.New, "no piece with more words than a tile shows: the control did not run");
        // The sell-your-gear list too: buy a piece, and its line in "Sell your gear" has the same tooltip.
        string bought = page.Stock.GearRow1[0];
        page.BuyGear(bought);
        page.ChooseBazaarTab("Sell");
        host = Mount(page);
        var line = Seen.Line(page, $"SellPiece_{bought}", page.Button($"BazaarSellGear_{bought}"));
        Assert.Contains(pack.GearById(bought).Name, Words(TipContent(line, host)));
    });

    [Fact]
    public void ACardInTheSellList_ShowsTheWholeCardOnHover_AndNothingIsInTheListWhenThereIsNoCard() => Quiet(() =>
    {
        var spell = Pack.Spells.First(s => s.GoesInDecks && s.Level == 1 && s.SchoolId == "fire");
        var run = Runs.WithCards(Runs.New(3, "fire", 1) with { Level = 12, Gold = 100 }, new[] { spell, spell });      // a run with no deck yet: both copies are free to sell
        var page = new RunEventPage(run, At(12), Pack);
        page.ChooseSellTab(SellTab.Collection);
        var host = Mount(page);
        Assert.True(Runs.FreeCopies(page.Run, spell.Id) >= 1);
        var line = Seen.Line(page, $"SellCard_{spell.Id}", page.Button($"BazaarSell_{spell.Id}"));
        var card = Assert.IsType<CardControl>(TipContent(line, host));                      // made only when wanted, and it is the card
        Assert.Equal(spell.Name, card.Title);
        // CONTROL: a run with no spare card has no sell line, so no preview to make.
        var none = new RunEventPage(Runs.New(3, "fire", 1) with { Level = 12, Gold = 100 }, At(12), Pack);
        none.ChooseSellTab(SellTab.Collection);
        Mount(none);
        Assert.Null(none.Button($"BazaarSell_{spell.Id}"));
    });
}
