using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// Task 6 of C4, the bazaar. Price = round(B x (0.9 + 0.1 x pips / 4)), B = 4 + 2 x level (formula A, user 2026-12-10), half away from zero, with pips = plain + school + shadow pips on the
/// card's face. Health numbers from the level chart (storm 400 at level 1, 1233 at 50, 2133 at 100; as in RunDuelsTests).
/// </summary>
public class BazaarTests
{
    private static Spell Card(int level, int pipCost, int schoolPips = 0, int shadowPips = 0) => Fx.S("storm.t", "storm", level, pipCost, schoolPips, shadowPips);

    [Fact]
    public void Bazaar_HealsTwentyPercent()
    {
        // Storm at level 50: maximum 1233, 20% = 246.6 -> 247. 500 + 247 = 747.
        Assert.Equal(747, Bazaar.Arrive(Fx.RunOf("storm", 50, health: 500)).Health);
        // Level 100: maximum 2133, 20% = 426.6 -> 427. Level 1: maximum 400, 20% = 80 exactly.
        Assert.Equal(527, Bazaar.Arrive(Fx.RunOf("storm", 100, health: 100)).Health);
        Assert.Equal(180, Bazaar.Arrive(Fx.RunOf("storm", 1, health: 100)).Health);
        // Never above the maximum: 1200 + 247 would be 1447, the maximum is 1233.
        Assert.Equal(1233, Bazaar.Arrive(Fx.RunOf("storm", 50, health: 1200)).Health);
        Assert.Equal(1233, Bazaar.Arrive(Fx.RunOf("storm", 50, health: 1233)).Health);
        // Only health changes.
        var before = Fx.RunOf("storm", 50, health: 500, gold: 9, xp: 4);
        var after = Bazaar.Arrive(before);
        Assert.Equal(before with { Health = 747 }, after);

        // CONTROL: the share is 20%, not the 60% of a rest (500 + 740 = 1240, capped 1233 would hide it, so use a lower start).
        Assert.NotEqual(Bazaar.Arrive(Fx.RunOf("storm", 50, health: 100)).Health, RunEvents.Rest(Fx.RunOf("storm", 50, health: 100), Fx.Node(50, EventKind.Campfire)).Run.Health);
        Assert.Equal(347, Bazaar.Arrive(Fx.RunOf("storm", 50, health: 100)).Health);
    }

    [Fact]
    public void Bazaar_PriceMostlyLevel()
    {
        // By hand (formula A). Level 10: B = 24. 4 pips: 24 x 1.00 = 24. 2 pips (1 + a school pip): 24 x 0.95 = 22.8 -> 23. 1 pip: 24 x 0.925 = 22.2 -> 22. 0 pips: 21.6 -> 22.
        Assert.Equal(24, Bazaar.SpellPrice(Card(10, 4)));
        Assert.Equal(23, Bazaar.SpellPrice(Card(10, 1, schoolPips: 1)));
        Assert.Equal(22, Bazaar.SpellPrice(Card(10, 1)));
        Assert.Equal(22, Bazaar.SpellPrice(Card(10, 0)));
        // Level 8: B = 20, 1 pip: 20 x 0.925 = 18.5 -> 19 (half goes away from zero; rounding to even would say 18). Level 2, 1 pip: 8 x 0.925 = 7.4 -> 7.
        Assert.Equal(19, Bazaar.SpellPrice(Card(8, 1)));
        Assert.Equal(7, Bazaar.SpellPrice(Card(2, 1)));
        // Level 1, 4 pips: B = 6, price 6. Level 20, 3 pips: B = 44 x 0.975 = 42.9 -> 43; a shadow pip counts like any other (2 + 1 = 3).
        Assert.Equal(6, Bazaar.SpellPrice(Card(1, 4)));
        Assert.Equal(43, Bazaar.SpellPrice(Card(20, 3)));
        Assert.Equal(43, Bazaar.SpellPrice(Card(20, 2, shadowPips: 1)));
        // Level 10, 8 pips: 24 x 1.1 = 26.4 -> 26.
        Assert.Equal(26, Bazaar.SpellPrice(Card(10, 8)));

        // Mostly by level: twenty levels more is worth more than every pip the card can have. A level 11 card of 0 pips: B = 26, 26 x 0.9 = 23.4 -> 23.
        Assert.Equal(23, Bazaar.SpellPrice(Card(11, 0)));
        for (int level = 1; level < 170; level++)
        {
            Assert.True(Bazaar.SpellPrice(Card(level + 1, 0)) > Bazaar.SpellPrice(Card(level, 0)));       // price rises with level
            Assert.True(Bazaar.SpellPrice(Card(level + 20, 0)) > Bazaar.SpellPrice(Card(level, 4)));       // 20 levels beat all the pips of 4
        }
        // ...and the pips are about a tenth: 0 to 4 pips moves the price by 10% of B (rounded), no more.
        foreach (int level in new[] { 1, 10, 50, 100, 180 })
        {
            decimal b = 4 + 2 * level;
            Assert.InRange(Bazaar.SpellPrice(Card(level, 4)) - Bazaar.SpellPrice(Card(level, 0)), (int)Math.Floor(b * 0.1m), (int)Math.Ceiling(b * 0.1m));
        }
        // CONTROL: pips do matter (otherwise the formula would be the level alone).
        Assert.True(Bazaar.SpellPrice(Card(50, 4)) > Bazaar.SpellPrice(Card(50, 0)));
        // A card with no level has no price.
        Assert.Throws<ArgumentException>(() => Bazaar.SpellPrice(Fx.S("storm.n", "storm", null)));
    }

    [Fact]
    public void Reroll_GetsDearer()
    {
        Assert.Equal(20, Bazaar.RerollPrice(0));
        Assert.Equal(40, Bazaar.RerollPrice(1));
        Assert.Equal(60, Bazaar.RerollPrice(2));
        Assert.Equal(200, Bazaar.RerollPrice(9));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bazaar.RerollPrice(-1));
        for (int n = 0; n < 20; n++) Assert.True(Bazaar.RerollPrice(n + 1) > Bazaar.RerollPrice(n));   // CONTROL: every one dearer than the last

        // A reroll shows other shelves; the same count shows the same shelves (the real card file, level 50 storm, node 5).
        var pack = SampleContent.StarterPack;
        var run = Fx.RunOf("storm", 50);
        var node = Fx.Node(50, EventKind.Bazaar, 5);
        string Shelf(int rerolls) => string.Join(",", Bazaar.Stock(run, node, pack, rerolls).Spells.Select(o => o.Spell.Id));
        Assert.Equal(Shelf(0), Shelf(0));
        Assert.Equal(Shelf(2), Shelf(2));
        Assert.Equal(4, new[] { Shelf(0), Shelf(1), Shelf(2), Shelf(3) }.Distinct().Count());
    }

    [Fact]
    public void Stock_SpellsAtOrBelowLevel_PricedBySpellPrice_NoGearYet()
    {
        var node = Fx.Node(9, EventKind.Bazaar, 5);
        // Hand-made pack, level 4 storm: a, b, c and sun.u are the only cards there (see RewardsTests): four spells, all different, each priced by SpellPrice.
        var stock = Bazaar.Stock(Fx.RunOf("storm", 4), node, Fx.Pack);
        Assert.Equal(new[] { "storm.a", "storm.b", "storm.c", "sun.u" }, stock.Spells.Select(o => o.Spell.Id).Order());
        Assert.All(stock.Spells, o => Assert.Equal(Bazaar.SpellPrice(o.Spell), o.Price));
        // The prices by hand (formula A): pip cost 1, no school pips: level 1 -> 6 x 0.925 = 5.55 -> 6; level 3 -> 10 x 0.925 = 9.25 -> 9; level 4 -> 12 x 0.925 = 11.1 -> 11.
        Assert.Equal(new[] { ("storm.a", 6), ("storm.b", 6), ("storm.c", 9), ("sun.u", 11) }, stock.Spells.Select(o => (o.Spell.Id, o.Price)).Order());
        Assert.Empty(stock.Gear);   // gear is C7's

        // At most 6 spells; level 50 of the real file has more than that.
        Assert.Equal(Bazaar.SpellSlots, Bazaar.Stock(Fx.RunOf("storm", 50), node, SampleContent.StarterPack).Spells.Count);
        Assert.Equal(6, Bazaar.SpellSlots);
        // CONTROL: a level 1 wizard sees only the two level 1 cards, none above.
        Assert.Equal(2, Bazaar.Stock(Fx.RunOf("storm", 1), node, Fx.Pack).Spells.Count);
    }

    [Fact]
    public void Potion_HealsToFull_OnePerVisit_NeedsGold()
    {
        // [user 2026-12-22] The health potion costs 40 + 2 x level. Level 50 -> 140, level 1 -> 42, level 10 -> 60. The mana potion: ManaRulesTests.
        Assert.Equal(140, Bazaar.PotionPrice(50));
        Assert.Equal(42, Bazaar.PotionPrice(1));
        Assert.Equal(60, Bazaar.PotionPrice(10));

        var node = Fx.Node(50, EventKind.Bazaar, 5);
        var pack = SampleContent.StarterPack;
        var wounded = Fx.RunOf("storm", 50, health: 300, gold: 1000);
        Assert.Equal(1233, RunGear.MaxHealth(wounded));             // storm 50 maximum
        var stock = Bazaar.Stock(wounded, node, pack);
        Assert.Equal(140, stock.Potion);                           // on the shelves

        // Buying it: health to the maximum, gold down by the price, the potion gone from the shelves.
        var deal = Bazaar.BuyPotion(wounded, stock);
        Assert.True(deal.Ok);
        Assert.Equal(1233, deal.Run.Health);
        Assert.Equal(860, deal.Run.Gold);                          // 1000 - 140
        Assert.Null(deal.Stock!.Potion);
        Assert.Equal(wounded with { Health = 1233, Gold = 860 }, deal.Run);   // only health and gold moved

        // One per visit: a reroll does not restock it once bought (the screen passes potionBought). CONTROL: without the flag it would be there.
        Assert.Null(Bazaar.Stock(deal.Run, node, pack, 1, potionBought: true).Potion);
        Assert.Equal(Bazaar.PotionPrice(50), Bazaar.Stock(deal.Run, node, pack, 1, potionBought: false).Potion);
        // Buying again off shelves with no potion is refused and changes nothing.
        var twice = Bazaar.BuyPotion(deal.Run, deal.Stock!);
        Assert.False(twice.Ok);
        Assert.Equal(deal.Run, twice.Run);

        // Can't buy without the gold: refused, nothing changes (139 < 140).
        var broke = Fx.RunOf("storm", 50, health: 300, gold: 139);
        var poor = Bazaar.BuyPotion(broke, Bazaar.Stock(broke, node, pack));
        Assert.False(poor.Ok);
        Assert.Equal(broke, poor.Run);
        Assert.Equal(300, poor.Run.Health);
    }

    [Fact]
    public void Sell_ThirtyAndTwentyPercent()
    {
        // Gear: 30% of its value. 100 -> 30; 15 -> 4.5 -> 5 (half away from zero; rounding to even would say 4); 0 -> 0.
        Assert.Equal(30, Bazaar.GearSellPrice(100));
        Assert.Equal(5, Bazaar.GearSellPrice(15));
        Assert.Equal(0, Bazaar.GearSellPrice(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bazaar.GearSellPrice(-1));
        // Spells: 20% of the price (user 2026-12-10: a 10 gold spell sells for 2). Level 3, 4 pips costs 10 -> 2. Level 10, 4 pips costs 24 -> 4.8 -> 5. Level 20, 3 pips costs 43 -> 8.6 -> 9.
        Assert.Equal(2, Bazaar.SpellSellPrice(Fx.S("storm.t", "storm", 3, 4)));
        Assert.Equal(5, Bazaar.SpellSellPrice(Fx.S("storm.t", "storm", 10, 4)));
        Assert.Equal(9, Bazaar.SpellSellPrice(Fx.S("storm.t", "storm", 20, 3)));
        // CONTROL: the same value pays more as gear than as a spell (gear value 60 -> 18; a spell priced 60, level 28 with 4 pips, -> 12).
        Assert.Equal(60, Bazaar.SpellPrice(Fx.S("storm.t", "storm", 28, 4)));
        Assert.Equal(18, Bazaar.GearSellPrice(60));
        Assert.Equal(12, Bazaar.SpellSellPrice(Fx.S("storm.t", "storm", 28, 4)));
        Assert.True(Bazaar.GearSellPrice(60) > Bazaar.SpellSellPrice(Fx.S("storm.t", "storm", 28, 4)));
    }
}
