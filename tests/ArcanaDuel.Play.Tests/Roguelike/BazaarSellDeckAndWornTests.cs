using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// N-bazaar items 3 and 4 (solo bazaar): selling a card that sits IN THE DECK (<see cref="Bazaar.SellFromDeck"/>, <see cref="Bazaar.SellRows"/>), selling a WORN piece of gear (<see cref="Bazaar.SellWorn"/>)
/// and buying a piece for a slot already worn with the old one sold (<see cref="Bazaar.BuyGearReplacing"/>, <see cref="Bazaar.WouldReplace"/>). Prices are the EXISTING ones, worked out by hand:
/// a level 3 card sells for 2 (price 9, 20% = 1.8) and a level 25 card for 10 (price 50); a universal piece costs round((8 + 3L) x 1.2) and sells for 30% of that, half away from zero:
/// level 5 = 27.6 -> 28, sells 8.4 -> 8; level 10 = 45.6 -> 46, sells 13.8 -> 14; level 20 = 81.6 -> 82, sells 24.6 -> 25. Every pack, deck and run is built by hand; each rule has a control.
/// </summary>
public class BazaarSellDeckAndWornTests
{
    private const string C = "storm.c", Z = "storm.z", T = "storm.t", Plain = "storm.nolevel";

    private static readonly Spell CardC = Fx.S(C, "storm", 3);          // sells for 2
    private static readonly Spell CardZ = Fx.S(Z, "storm", 25);         // sells for 10
    private static readonly Spell CardT = Fx.S(T, "storm", 3);          // sells for 2
    private static readonly Spell NoLevel = Fx.S(Plain, "storm", null);

    private static readonly Gear HatA = new("hat.a", "Plain Hat") { Slot = "hat", Level = 10, MaxHealth = 30 };       // 46, sells 14
    private static readonly Gear HatB = new("hat.b", "Grand Hat") { Slot = "hat", Level = 20, MaxHealth = 50 };       // 82, sells 25
    private static readonly Gear HatLow = new("hat.low", "Scuffed Hat") { Slot = "hat", Level = 5, MaxHealth = 10 };  // 28, sells 8
    private static readonly Gear Boots = new("boots.a", "Plain Boots") { Slot = "boots", Level = 10, MaxHealth = 20 };    // 46, sells 14

    private static readonly ContentPack Pack = new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), new[] { CardC, CardZ, CardT, NoLevel }) { Gear = new[] { HatA, HatB, HatLow, Boots } };

    private static DeckCard Cards(string id, int copies) => new(id, copies);

    private static Deck DeckOf(DeckCard[] main, DeckCard[]? treasure = null) => new("d", "d", "storm", main) { SideCards = treasure ?? Array.Empty<DeckCard>() };

    private static Run RunWith(Deck? deck, params (string Id, int Copies)[] owned) =>
        Fx.RunOf("storm", 50, gold: 10) with { Collection = owned.ToDictionary(o => o.Id, o => o.Copies), Deck = deck };

    private static int InMain(Run r, string id) => DeckRules.Copies(r.Deck!, id, false);
    private static int Side(Run r, string id) => DeckRules.Copies(r.Deck!, id, true);
    private static int Owned(Run r, string id) => r.Collection.GetValueOrDefault(id);
    /// <summary>What the run owns of a card: the more of the collection and the deck, as the deck editor's pool counts it.</summary>
    private static int Pool(Run r, string id) => Runs.DeckPool(r, r.Deck!).GetValueOrDefault(id);

    // ============================================================ the rows of the sell list ============================================================

    // The tabs of the list (task 7.1): BazaarSellTabTests. Here what no tab ever lists.

    [Fact]
    public void SellRows_NeverOfferTheLastCardOfTheDeck_AndNeverACardWithNoLevel()
    {
        string[] Main(Run r) => Bazaar.SellRows(r, Pack, SellTab.MainDeck).Select(x => x.Spell.Id).ToArray();
        Assert.Empty(Main(RunWith(DeckOf(new[] { Cards(C, 1) }), (C, 1))));                                          // the only card in the deck is not for sale
        Assert.Equal(new[] { C, Z }, Main(RunWith(DeckOf(new[] { Cards(Z, 1), Cards(C, 1) }), (C, 1), (Z, 1))));     // CONTROL: one more card in the deck and both are offered, by name
        Assert.Equal(new[] { C }, Main(RunWith(DeckOf(new[] { Cards(C, 2) }), (C, 2))));                             // two copies of the one card: the deck has two cards, so a copy may go
        var noLevel = RunWith(DeckOf(new[] { Cards(C, 1), Cards(Plain, 1) }), (C, 1), (Plain, 3));
        Assert.Equal(new[] { C }, Main(noLevel));                                                                    // no level, no price: no row, deck or not
        Assert.Empty(Bazaar.SellRows(noLevel, Pack, SellTab.Collection));
        Assert.Equal(new[] { C }, Bazaar.SellRows(RunWith(null, (C, 1)), Pack, SellTab.Collection).Select(r => r.Spell.Id));      // a run with no deck of its own lists its collection only
    }

    // ============================================================ SellFromDeck ============================================================

    [Fact]
    public void SellFromDeck_TakesTheCopyOfThePileAskedFor_PaysTheExistingPrice_AndDropsOwnershipByOne()
    {
        // c: collection 2, main 1, treasure 1 (2 copies in the deck, none free); z x1 main keeps the deck above the floor. 10 gold.
        var run = RunWith(DeckOf(new[] { Cards(C, 1), Cards(Z, 1) }, new[] { Cards(C, 1) }), (C, 2), (Z, 1));
        Assert.Equal((0, 2), (Runs.FreeCopies(run, C), Pool(run, C)));

        var first = Bazaar.SellFromDeck(run, Pack, CardC, treasure: true);
        Assert.True(first.Ok);
        Assert.Null(first.Why);
        Assert.Equal(12, first.Run.Gold);                                                                 // 10 + 2: a level 3 card's existing sell price
        Assert.Equal((1, 0), (InMain(first.Run, C), Side(first.Run, C)));                                   // the TREASURE copy went, the main one stayed
        Assert.Equal(1, Owned(first.Run, C));                                                             // the collection lost one: it is really sold
        Assert.Equal(1, Pool(first.Run, C));                                                              // owned fell from 2 to 1: by exactly one
        Assert.Equal(0, Runs.FreeCopies(first.Run, C));                                                   // nothing became free by it
        Assert.Equal(1, InMain(first.Run, Z));                                                              // the other card is untouched
        Assert.Equal(1, Owned(first.Run, Z));
        Assert.Equal((10, 2), (run.Gold, Owned(run, C)));                                                 // the run that went in is not touched

        var second = Bazaar.SellFromDeck(first.Run, Pack, CardC, treasure: false);                                         // now only the main copy is left: it goes
        Assert.True(second.Ok);
        Assert.Equal(14, second.Run.Gold);
        Assert.Equal((0, 0), (InMain(second.Run, C), Side(second.Run, C)));
        Assert.False(second.Run.Collection.ContainsKey(C));                                               // the entry goes at zero, as Sell does
        Assert.Equal(0, Pool(second.Run, C));

        // CONTROL: with no treasure copy the main copy goes, and none is found among the treasure cards.
        var mainOnly = RunWith(DeckOf(new[] { Cards(C, 2), Cards(Z, 1) }), (C, 2), (Z, 1));
        Assert.Equal(1, InMain(Bazaar.SellFromDeck(mainOnly, Pack, CardC, false).Run, C));
        Assert.False(Bazaar.SellFromDeck(mainOnly, Pack, CardC, true).Ok);
    }

    [Fact]
    public void SellFromDeck_KeepsTheFreeCopies_AndLeavesAStartCardsCollectionAlone()
    {
        // c: collection 3, deck 1 (2 free). Selling the deck copy: collection 2, deck 0 of it, still 2 free: the player did not lose a free copy.
        var run = RunWith(DeckOf(new[] { Cards(C, 1), Cards(Z, 1) }), (C, 3), (Z, 1));
        var sold = Bazaar.SellFromDeck(run, Pack, CardC, false);
        Assert.True(sold.Ok);
        Assert.Equal((2, 0, 2), (Owned(sold.Run, C), InMain(sold.Run, C), Runs.FreeCopies(sold.Run, C)));
        Assert.Equal((3, 2), (Pool(run, C), Pool(sold.Run, C)));                                          // owned 3 before, 2 after: net one

        // A start card: in the deck only (collection empty). Nothing in the collection to take; owned still falls by one.
        var start = RunWith(DeckOf(new[] { Cards(T, 3), Cards(C, 1) }));
        var soldStart = Bazaar.SellFromDeck(start, Pack, CardT, false);
        Assert.True(soldStart.Ok);
        Assert.Equal(12, soldStart.Run.Gold);
        Assert.Equal(2, InMain(soldStart.Run, T));
        Assert.Empty(soldStart.Run.Collection);                                                           // untouched: not a copy of the collection that was sold
        Assert.Equal((3, 2), (Pool(start, T), Pool(soldStart.Run, T)));                                   // owned 3 -> 2: by exactly one

        // The price is the card's own (rule 5): the level 25 card pays 10, not 2.
        var big = RunWith(DeckOf(new[] { Cards(Z, 1), Cards(C, 1) }), (Z, 1), (C, 1));
        Assert.Equal(20, Bazaar.SellFromDeck(big, Pack, CardZ, false).Run.Gold);
        Assert.Equal(Bazaar.SpellSellPrice(big, Pack, CardZ), Bazaar.SellFromDeck(big, Pack, CardZ, false).Run.Gold - big.Gold);
    }

    [Fact]
    public void SellFromDeck_RefusesTheLastCardOfTheDeck_AndOtherSalesThatCannotHappen()
    {
        // The last card (main + treasure together is ONE card): refused, the run is the very same one, nothing paid.
        var last = RunWith(DeckOf(new[] { Cards(C, 1) }), (C, 1));
        var no = Bazaar.SellFromDeck(last, Pack, CardC, false);
        Assert.False(no.Ok);
        Assert.False(string.IsNullOrWhiteSpace(no.Why));
        Assert.Same(last, no.Run);
        // ... also when that one card is in the treasure pile.
        var lastSide = RunWith(DeckOf(Array.Empty<DeckCard>(), new[] { Cards(C, 1) }), (C, 1));
        Assert.False(Bazaar.SellFromDeck(lastSide, Pack, CardC, true).Ok);
        // CONTROL: one more card anywhere in the deck and the same sale goes through.
        Assert.True(Bazaar.SellFromDeck(RunWith(DeckOf(new[] { Cards(C, 1) }, new[] { Cards(Z, 1) }), (C, 1), (Z, 1)), Pack, CardC, false).Ok);
        // CONTROL: one card with two copies: the first copy sells (2 cards left to 1), the last one is then refused.
        var twice = RunWith(DeckOf(new[] { Cards(C, 2) }), (C, 2));
        var one = Bazaar.SellFromDeck(twice, Pack, CardC, false);
        Assert.True(one.Ok);
        Assert.False(Bazaar.SellFromDeck(one.Run, Pack, CardC, false).Ok);

        Assert.False(Bazaar.SellFromDeck(RunWith(DeckOf(new[] { Cards(Z, 1), Cards(Z, 1) }), (C, 1)), Pack, CardC, false).Ok);       // not in the deck (only in the collection)
        Assert.False(Bazaar.SellFromDeck(RunWith(null, (C, 2)), Pack, CardC, false).Ok);                                            // a run with no deck of its own
        Assert.False(Bazaar.SellFromDeck(RunWith(DeckOf(new[] { Cards(Plain, 1), Cards(C, 1) }), (Plain, 1), (C, 1)), Pack, NoLevel, false).Ok);   // no level: no price
    }

    // ============================================================ SellWorn ============================================================

    private static Run Wearing(IEnumerable<string> worn, IEnumerable<string> bag, int gold = 5)
    {
        var run = Fx.RunOf("storm", 50, health: 100, gold: gold) with { GearWorn = worn.ToArray(), GearBag = bag.ToArray() };
        return run with { GearHealth = Pack.Gear.Where(g => run.GearWorn.Contains(g.Id)).Sum(g => g.MaxHealth) };
    }

    [Fact]
    public void SellWorn_TakesThePieceOff_PaysItsPrice_AndLeavesTheBagExactlyAsItWas()
    {
        var run = Wearing(new[] { "hat.a", "boots.a" }, new[] { "hat.low" });                              // worn: 30 + 20 health. bag: one spare.
        var sold = Bazaar.SellWorn(run, Pack, "hat.a");
        Assert.True(sold.Ok);
        Assert.Null(sold.Why);
        Assert.Equal(5 + 14, sold.Run.Gold);                                                               // level 10 piece: round(45.6) = 46, 30% = 13.8 -> 14
        Assert.Equal(new[] { "boots.a" }, sold.Run.GearWorn);                                              // off, the other piece still worn
        Assert.Equal(new[] { "hat.low" }, sold.Run.GearBag);                                               // NOT left in the bag as a leftover
        Assert.Equal(20, sold.Run.GearHealth);                                                             // its 30 health left with it
        Assert.Equal(100 - 30, sold.Run.Health);                                                           // and the wizard's health follows (as Unequip does)
        Assert.Equal(new[] { "hat.a", "boots.a" }, run.GearWorn);                                          // the run that went in is not touched
        Assert.Equal(5, run.Gold);

        // The pay is the piece's own price: the level 20 hat sells for 25, not 14.
        Assert.Equal(5 + 25, Bazaar.SellWorn(Wearing(new[] { "hat.b" }, Array.Empty<string>()), Pack, "hat.b").Run.Gold);
        Assert.Equal(25, Bazaar.GearSellPrice(RunGear.Price(HatB)));
    }

    [Fact]
    public void SellWorn_RefusesAPieceThatIsNotWorn_AndSellGearStillOnlySellsTheBag()
    {
        var run = Wearing(new[] { "hat.a" }, new[] { "boots.a" });
        var inBag = Bazaar.SellWorn(run, Pack, "boots.a");                                                 // in the bag, not worn
        Assert.False(inBag.Ok);
        Assert.Same(run, inBag.Run);
        Assert.False(Bazaar.SellWorn(run, Pack, "hat.b").Ok);                                              // not owned at all
        Assert.False(Bazaar.SellWorn(run, Pack, "no.such.piece").Ok);                                      // the pack does not know it: refused, no throw

        // CONTROL: SellGear sells from the bag only. It refuses the worn piece (the stale comment said it took one off first) and sells the bag one.
        Assert.False(Bazaar.SellGear(run, Pack, "hat.a").Ok);
        var bagSold = Bazaar.SellGear(run, Pack, "boots.a");
        Assert.True(bagSold.Ok);
        Assert.Equal(5 + 14, bagSold.Run.Gold);
        Assert.Equal(new[] { "hat.a" }, bagSold.Run.GearWorn);                                             // the worn piece is untouched
    }

    // ---- the best piece of the bag for the slot takes its place (user, 2026-12-22) ----

    private static readonly Gear HatTen = new("hat.ten", "Tin Hat") { Slot = "hat", Level = 10, MaxHealth = 40, Tier = GearTier.Rare };
    private static readonly Gear HatTen2 = new("hat.ten2", "Tan Hat") { Slot = "hat", Level = 10, MaxHealth = 60, Tier = GearTier.Rare };
    private static readonly Gear HatHigh = new("hat.high", "High Hat") { Slot = "hat", Level = 60, MaxHealth = 90 };                              // the wizard is level 50
    private static readonly Gear HatIce = new("hat.ice", "Ice Hat") { Slot = "hat", Level = 40, MaxHealth = 80, School = "ice", SchoolOnly = true };      // the wizard is storm
    private static readonly ContentPack Hats = Pack with { Gear = Pack.Gear.Concat(new[] { HatTen, HatTen2, HatHigh, HatIce }).ToArray() };

    [Fact]
    public void SellWorn_WithEquipOn_WearsTheBestPieceOfTheBagForTheSlot()
    {
        Run Sold(bool equip, params string[] bag)
        {
            var deal = Bazaar.SellWorn(Wearing(new[] { "hat.b", "boots.a" }, bag), Hats, "hat.b", equip);
            Assert.True(deal.Ok);
            Assert.Equal(5 + 25, deal.Run.Gold);                                                           // paid for the sold one only
            return deal.Run;
        }
        // The highest level the wizard can wear: not level 60, not the ice one. Then the better kind, then the first in the bag.
        var run = Sold(true, "hat.low", "hat.high", "hat.a", "hat.ice", "hat.ten", "hat.ten2", "boots.a");
        Assert.Equal(new[] { "boots.a", "hat.ten" }, run.GearWorn);
        Assert.Equal(new[] { "hat.low", "hat.high", "hat.a", "hat.ice", "hat.ten2", "boots.a" }, run.GearBag);      // the sold one is not in it
        Assert.Equal((20 + 40, 100 - 50 + 40), (run.GearHealth, run.Health));
        Assert.Equal(new[] { "boots.a", "hat.a" }, Sold(true, "hat.low", "hat.a").GearWorn);
        Assert.Equal(new[] { "boots.a", "hat.b" }, Sold(true, "hat.b").GearWorn);                          // a second one of the same
        Assert.Empty(Sold(true, "hat.b").GearBag);

        // CONTROL: nothing that fits, or the setting off, and the slot stays empty.
        Assert.Equal(new[] { "boots.a" }, Sold(true, "hat.high", "hat.ice", "boots.a").GearWorn);
        Assert.Equal(new[] { "boots.a" }, Sold(false, "hat.a").GearWorn);
        Assert.Equal(new[] { "hat.a" }, Sold(false, "hat.a").GearBag);
    }

    [Fact]
    public void SellWorn_WithEquipOn_IsOneChangeOfGear_SoItHealsNobody()
    {
        // 20 health left, 50 off and 30 on: 1 at the least, not 1 + 30.
        var run = Wearing(new[] { "hat.b" }, new[] { "hat.a" }) with { Health = 20 };
        Assert.Equal(1, Bazaar.SellWorn(run, Pack, "hat.b", equip: true).Run.Health);
    }

    // ============================================================ BuyGearReplacing ============================================================

    private static BazaarStock Shelves() => new(Array.Empty<BazaarOffer>(), new[] { "hat.b", "hat.low", "boots.a" });

    [Fact]
    public void WouldReplace_NamesTheWornPieceTheBuyTakesOff_WithItsSellPrice_AndIsNullWhenNothingIsReplaced()
    {
        var run = Wearing(new[] { "hat.a" }, Array.Empty<string>(), gold: 200);
        var ask = Bazaar.WouldReplace(run, Shelves(), Pack, "hat.b", equip: true);
        Assert.NotNull(ask);
        Assert.Equal(("hat.a", "hat.b", 14), (ask!.Old.Id, ask.New.Id, ask.SellPrice));
        Assert.Equal("You wear Plain Hat. Sell it for 14 gold and wear Grand Hat?", ask.Question);

        // CONTROLS: each of these is a buy that replaces nothing, so there is nothing to ask.
        Assert.Null(Bazaar.WouldReplace(run, Shelves(), Pack, "hat.b", equip: false));                    // the Equip tick is off: the piece goes to the bag
        Assert.Null(Bazaar.WouldReplace(run, Shelves(), Pack, "hat.low", equip: true));                   // a LOWER level piece goes to the bag, the worn one stays
        Assert.Null(Bazaar.WouldReplace(run, Shelves(), Pack, "boots.a", equip: true));                   // an empty slot: just worn
        Assert.Null(Bazaar.WouldReplace(run with { Gold = 81 }, Shelves(), Pack, "hat.b", equip: true));  // gold short (82): the buy would be refused, so no question first
        Assert.NotNull(Bazaar.WouldReplace(run with { Gold = 82 }, Shelves(), Pack, "hat.b", equip: true));
        Assert.Null(Bazaar.WouldReplace(run, new BazaarStock(Array.Empty<BazaarOffer>(), Array.Empty<string>()), Pack, "hat.b", equip: true));   // not on the shelves
    }

    [Fact]
    public void BuyGearReplacing_BuysWearsAndSellsTheOldPiece_WhileTheNoPathIsTodaysBuyGear()
    {
        var run = Wearing(new[] { "hat.a" }, Array.Empty<string>(), gold: 200);                           // worn: hat.a (30 health). 200 gold. Health 100.
        var yes = Bazaar.BuyGearReplacing(run, Shelves(), Pack, "hat.b");
        Assert.True(yes.Ok);
        Assert.Equal(200 - 82 + 14, yes.Run.Gold);                                                         // price of hat.b (82) out, the old piece's 14 in: 132
        Assert.Equal(new[] { "hat.b" }, yes.Run.GearWorn);                                                 // the new piece is worn
        Assert.Empty(yes.Run.GearBag);                                                                     // the old one is SOLD, not left in the bag
        Assert.Equal(50, yes.Run.GearHealth);
        Assert.Equal(100 + 50 - 30, yes.Run.Health);                                                       // the same health move RunGear.Equip makes
        Assert.DoesNotContain("hat.b", yes.Stock!.Gear);                                                   // gone from the shelves
        Assert.Equal(new[] { "hat.low", "boots.a" }, yes.Stock.Gear);

        // The NO path is BuyGear, unchanged: the new piece is worn, the old piece goes to the bag, 82 gold out and nothing back.
        var no = Bazaar.BuyGear(run, Shelves(), Pack, "hat.b", equip: true);
        Assert.Equal(200 - 82, no.Run.Gold);
        Assert.Equal(new[] { "hat.b" }, no.Run.GearWorn);
        Assert.Equal(new[] { "hat.a" }, no.Run.GearBag);                                                   // CONTROL: this is what the Yes path sells

        // Yes - No differ by exactly the old piece: its 14 gold and its bag place.
        Assert.Equal((no.Run.Gold + 14, no.Run.GearWorn.Count), (yes.Run.Gold, yes.Run.GearWorn.Count));
    }

    [Fact]
    public void BuyGearReplacing_SellsOnlyThePieceItReplaced_AndRefusesLikeBuyGear()
    {
        // The bag holds a spare hat of the same id as the worn one: only ONE hat.a leaves (the swapped one), the spare stays.
        var run = Wearing(new[] { "hat.a" }, new[] { "hat.a", "boots.a" }, gold: 200);
        var yes = Bazaar.BuyGearReplacing(run, Shelves(), Pack, "hat.b");
        Assert.True(yes.Ok);
        Assert.Equal(new[] { "hat.a", "boots.a" }, yes.Run.GearBag.OrderByDescending(x => x == "hat.a").ThenBy(x => x, StringComparer.Ordinal));   // the spare hat and the boots are both still there
        Assert.Equal(2, yes.Run.GearBag.Count);
        Assert.Equal(200 - 82 + 14, yes.Run.Gold);

        // Refused as BuyGear refuses: gold short or not on the shelves. Nothing sold, nothing moved.
        var poor = Bazaar.BuyGearReplacing(run with { Gold = 81 }, Shelves(), Pack, "hat.b");
        Assert.False(poor.Ok);
        Assert.Equal(new[] { "hat.a" }, poor.Run.GearWorn);
        Assert.Equal(81, poor.Run.Gold);
        Assert.False(Bazaar.BuyGearReplacing(run, Shelves(), Pack, "hat.a").Ok);                          // not on these shelves

        // Nothing replaced (empty slot / lower level): nothing is sold, the result is BuyGear's with equip on.
        var empty = Bazaar.BuyGearReplacing(run, Shelves(), Pack, "boots.a");
        var wantEmpty = Bazaar.BuyGear(run, Shelves(), Pack, "boots.a", equip: true).Run;
        Assert.Equal((wantEmpty.Gold, string.Join(",", wantEmpty.GearWorn), string.Join(",", wantEmpty.GearBag)), (empty.Run.Gold, string.Join(",", empty.Run.GearWorn), string.Join(",", empty.Run.GearBag)));   // field by field: a Run holds lists, which compare by reference
        Assert.Equal(1, empty.Run.GearBag.Count(x => x == "hat.a"));                                       // the spare hat is still in the bag, the worn one still on
        var low = Bazaar.BuyGearReplacing(run, Shelves(), Pack, "hat.low");
        var wantLow = Bazaar.BuyGear(run, Shelves(), Pack, "hat.low", equip: true).Run;
        Assert.Equal((wantLow.Gold, string.Join(",", wantLow.GearWorn), string.Join(",", wantLow.GearBag)), (low.Run.Gold, string.Join(",", low.Run.GearWorn), string.Join(",", low.Run.GearBag)));
        Assert.Equal(new[] { "hat.a" }, low.Run.GearWorn);                                                 // the lower piece went to the bag, hat.a stays on
    }
}
