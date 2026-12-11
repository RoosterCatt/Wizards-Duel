using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// C5 scope 0a: the rules of buying, selling and rerolling (Bazaar.Buy / Sell / Reroll). Every number is worked out by hand from C4's own prices, which
/// BazaarTests already pins: pip cost 1, no school pips is B x 0.925 with B = 10 + 5 x level, so level 1 costs 14 (13.875), level 3 costs 23 (23.125), level 4
/// costs 28 (27.75). A spell sells for 10% of its price, half away from zero: 1.4 -> 1, 2.3 -> 2, 2.8 -> 3. A reroll is 20 x (n + 1).
/// </summary>
public class BazaarDealsTests
{
    private static readonly Spell A = Fx.S("storm.a", "storm", 1);      // price 14, sells for 1
    private static readonly Spell C = Fx.S("storm.c", "storm", 3);      // price 9 (formula A: 10 x 0.925 = 9.25), sells for 2 (1.8)
    private static readonly Spell U = Fx.S("sun.u", "sun", 4);          // price 11 (12 x 0.925 = 11.1), sells for 2 (2.2)

    private static BazaarStock Shelves() =>
        new(new[] { new BazaarOffer(A, 14), new BazaarOffer(C, 23), new BazaarOffer(U, 28) }, Array.Empty<string>());

    private static Run Rich(int gold, params (string Id, int Copies)[] owned) =>
        Fx.RunOf("storm", 50, gold: gold) with { Collection = owned.ToDictionary(o => o.Id, o => o.Copies) };

    private static string Ids(BazaarStock s) => string.Join(",", s.Spells.Select(o => o.Spell.Id));

    // ---- buy ----

    [Fact]
    public void Buy_TakesThePrice_AddsOneCopy_RemovesTheOffer()
    {
        var run = Rich(100);
        var deal = Bazaar.Buy(run, Shelves(), new BazaarOffer(C, 23));
        Assert.True(deal.Ok);
        Assert.Null(deal.Why);
        Assert.Equal(77, deal.Run.Gold);                                         // 100 - 23
        Assert.Equal(new[] { ("storm.c", 1) }, deal.Run.Collection.Select(p => (p.Key, p.Value)));
        Assert.Equal("storm.a,sun.u", Ids(deal.Stock!));                         // c is gone, the others stay in order
        Assert.Equal(new[] { 14, 28 }, deal.Stock!.Spells.Select(o => o.Price));
        // Nothing else of the run moves, and the run that went in is not touched.
        Assert.Equal(run with { Gold = 77, Collection = deal.Run.Collection }, deal.Run);
        Assert.Equal((100, 0), (run.Gold, run.Collection.Count));
        // CONTROL: a dearer spell takes more (28 for sun.u).
        Assert.Equal(72, Bazaar.Buy(run, Shelves(), new BazaarOffer(U, 28)).Run.Gold);
    }

    [Fact]
    public void Buy_Stacks_WithCopiesAlreadyOwned()
    {
        // Two copies of storm.c and one of storm.b already: one more c makes three, b stays one, nothing else appears.
        var deal = Bazaar.Buy(Rich(30, ("storm.c", 2), ("storm.b", 1)), Shelves(), new BazaarOffer(C, 23));
        Assert.True(deal.Ok);
        Assert.Equal(7, deal.Run.Gold);                                          // 30 - 23
        Assert.Equal(new[] { ("storm.b", 1), ("storm.c", 3) }, deal.Run.Collection.OrderBy(p => p.Key).Select(p => (p.Key, p.Value)));
        // CONTROL: a first copy of another spell leaves the stack alone.
        var other = Bazaar.Buy(Rich(30, ("storm.c", 2)), Shelves(), new BazaarOffer(A, 14));
        Assert.Equal(new[] { ("storm.a", 1), ("storm.c", 2) }, other.Run.Collection.OrderBy(p => p.Key).Select(p => (p.Key, p.Value)));
        Assert.Equal(16, other.Run.Gold);                                        // 30 - 14
    }

    [Fact]
    public void Buy_Refuses_WhenGoldIsShort_AndGoesThroughAtExactlyThePrice()
    {
        var shelves = Shelves();
        var run = Rich(22, ("storm.a", 1));
        var no = Bazaar.Buy(run, shelves, new BazaarOffer(C, 23));
        Assert.False(no.Ok);
        Assert.Contains("23", no.Why);
        Assert.Contains("22", no.Why);
        Assert.Same(run, no.Run);                                                // nothing changed at all
        Assert.Same(shelves, no.Stock);                                          // the shelves are as they were
        // CONTROL: one gold more is exactly the price: it goes through and leaves 0.
        var yes = Bazaar.Buy(run with { Gold = 23 }, shelves, new BazaarOffer(C, 23));
        Assert.True(yes.Ok);
        Assert.Equal(0, yes.Run.Gold);
        Assert.Equal(1, yes.Run.Collection["storm.c"]);
    }

    [Fact]
    public void Buy_Refuses_AnOfferThatIsNotOnSale_EvenWithGold()
    {
        var shelves = Shelves();
        var run = Rich(1000);
        // Never on these shelves.
        var d = Fx.S("storm.d", "storm", 5);
        var none = Bazaar.Buy(run, shelves, new BazaarOffer(d, 35));
        Assert.False(none.Ok);
        Assert.Contains("storm.d", none.Why);
        Assert.Same(run, none.Run);

        // Bought once, then gone: buying the same offer from the shelves that came back is refused and costs nothing.
        var first = Bazaar.Buy(run, shelves, new BazaarOffer(C, 23));
        Assert.True(first.Ok);
        var again = Bazaar.Buy(first.Run, first.Stock!, new BazaarOffer(C, 23));
        Assert.False(again.Ok);
        Assert.Same(first.Run, again.Run);
        Assert.Equal((977, 1), (again.Run.Gold, again.Run.Collection["storm.c"]));   // 1000 - 23, one copy, not two
        // CONTROL: the other offers are still there to buy.
        Assert.True(Bazaar.Buy(first.Run, first.Stock!, new BazaarOffer(A, 14)).Ok);
    }

    [Fact]
    public void Buy_PaysTheShelfPrice_NotThePriceTheCallerNames()
    {
        // An offer that says 1 gold for storm.c: the shelf says 23, so 23 is paid.
        var deal = Bazaar.Buy(Rich(100), Shelves(), new BazaarOffer(C, 1));
        Assert.True(deal.Ok);
        Assert.Equal(77, deal.Run.Gold);
        // ...and with 22 gold the cheap offer does not help.
        Assert.False(Bazaar.Buy(Rich(22), Shelves(), new BazaarOffer(C, 1)).Ok);
    }

    [Fact]
    public void Buy_FromTheRealStock_EndsWithOneShelfLess()
    {
        // The real card file, level 50 storm: six shelves; with exactly the first one's price in gold, the buy leaves 0 gold, five shelves, and the spell owned.
        var pack = SampleContent.StarterPack;
        var run = Fx.RunOf("storm", 50);
        var node = Fx.Node(50, EventKind.Bazaar, 5);
        var stock = Bazaar.Stock(run, node, pack);
        Assert.Equal(6, stock.Spells.Count);
        var pick = stock.Spells[2];
        var deal = Bazaar.Buy(run with { Gold = pick.Price }, stock, pick);
        Assert.True(deal.Ok);
        Assert.Equal(0, deal.Run.Gold);
        Assert.Equal(1, deal.Run.Collection[pick.Spell.Id]);
        Assert.Equal(5, deal.Stock!.Spells.Count);
        Assert.DoesNotContain(pick.Spell.Id, deal.Stock.Spells.Select(o => o.Spell.Id));
        // The shelves for the same node and reroll count are the same on a reload: the caller's own stock is not changed by the sale.
        Assert.Equal(6, stock.Spells.Count);
    }

    // ---- sell ----

    [Fact]
    public void Sell_PaysTwentyPercent_TakesOneCopy_DropsTheKeyAtZero()
    {
        // Two copies of storm.c (sells for 2): 10 -> 12 with one copy left, then 14 and the key is gone.
        var run = Rich(10, ("storm.c", 2), ("sun.u", 1));
        var one = Bazaar.Sell(run, C);
        Assert.True(one.Ok);
        Assert.Null(one.Why);
        Assert.Equal(12, one.Run.Gold);
        Assert.Equal(1, one.Run.Collection["storm.c"]);
        Assert.Equal(1, one.Run.Collection["sun.u"]);                            // another spell untouched
        Assert.Equal((10, 2), (run.Gold, run.Collection["storm.c"]));            // the run that went in is not touched
        Assert.Null(one.Stock);                                                  // only a buy changes shelves

        var two = Bazaar.Sell(one.Run, C);
        Assert.True(two.Ok);
        Assert.Equal(14, two.Run.Gold);
        Assert.False(two.Run.Collection.ContainsKey("storm.c"));                 // dropped at 0, not kept as 0
        Assert.Equal(new[] { ("sun.u", 1) }, two.Run.Collection.Select(p => (p.Key, p.Value)));

        // CONTROL: the pay is the sold card's own: a level 25 card (54 x 0.925 = 49.95 -> 50) sells for 10, not 2.
        var z = Fx.S("storm.z", "storm", 25);
        Assert.Equal(50, Bazaar.SpellPrice(z));
        Assert.Equal(20, Bazaar.Sell(Rich(10, ("storm.z", 1)), z).Run.Gold);
    }

    [Fact]
    public void Sell_Refuses_WhenNoCopyIsOwned()
    {
        var run = Rich(14, ("storm.a", 1));
        var none = Bazaar.Sell(run, C);
        Assert.False(none.Ok);
        Assert.Contains("storm.c", none.Why);
        Assert.Same(run, none.Run);
        // A sold-out spell can not be sold again: the last copy goes, then the second sale is refused and gold stays.
        var sold = Bazaar.Sell(run, A);
        Assert.True(sold.Ok);
        Assert.Equal((15, 0), (sold.Run.Gold, sold.Run.Collection.Count));       // 14 + 1
        var twice = Bazaar.Sell(sold.Run, A);
        Assert.False(twice.Ok);
        Assert.Equal(15, twice.Run.Gold);
        // CONTROL: the empty collection of a fresh run refuses everything.
        Assert.False(Bazaar.Sell(Fx.RunOf("storm", 50), A).Ok);
    }

    [Fact]
    public void Sell_Refuses_ASpellWithNoLevel_BecauseItHasNoPrice()
    {
        var run = Rich(5, ("storm.nolevel", 1));
        var deal = Bazaar.Sell(run, Fx.S("storm.nolevel", "storm", null));
        Assert.False(deal.Ok);
        Assert.Same(run, deal.Run);
        Assert.Equal(1, deal.Run.Collection["storm.nolevel"]);
    }

    [Fact]
    public void BuyThenSell_LosesToTheSpread()
    {
        // The round trip of storm.c: pays 23, gets back 2. The bazaar keeps 21.
        var bought = Bazaar.Buy(Rich(100), Shelves(), new BazaarOffer(C, 23));
        var sold = Bazaar.Sell(bought.Run, C);
        Assert.Equal(79, sold.Run.Gold);                                         // 100 - 23 + 2
        Assert.Empty(sold.Run.Collection);
    }

    // ---- reroll ----

    [Fact]
    public void Reroll_PaysTwentyTimesNPlusOne_AndMovesOnlyGold()
    {
        var run = Rich(100, ("storm.a", 3));
        var first = Bazaar.Reroll(run, 0);                                       // 20
        Assert.True(first.Ok);
        Assert.Null(first.Why);
        Assert.Equal(80, first.Run.Gold);
        Assert.Equal(run with { Gold = 80 }, first.Run);                         // only gold moved
        var second = Bazaar.Reroll(first.Run, 1);                                // 40
        Assert.Equal(40, second.Run.Gold);
        var third = Bazaar.Reroll(second.Run, 2);                                // 60 > 40
        Assert.False(third.Ok);
        Assert.Contains("60", third.Why);
        Assert.Contains("40", third.Why);
        Assert.Same(second.Run, third.Run);
        Assert.Null(first.Stock);
        // CONTROL: the price counts rerolls: the fifth reroll (n = 4) costs 100, and exactly 100 gold buys it, leaving 0.
        var fifth = Bazaar.Reroll(run, 4);
        Assert.True(fifth.Ok);
        Assert.Equal(0, fifth.Run.Gold);
        Assert.False(Bazaar.Reroll(run with { Gold = 99 }, 4).Ok);
    }

    [Fact]
    public void Reroll_NegativeCount_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Bazaar.Reroll(Rich(100), -1));
    }
}
