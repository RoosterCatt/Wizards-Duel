using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>P1 note 2 (user 2026-12-09): the plain wizards of a PvP event of a run (a PvPDuel node's opponent, a question mark's PvP wizard) hold only cards whose
/// <c>Spell.Level</c> is at or below the EVENT level. The player's seat, the PvE enemies (row 1 included) and the characters of the card file are not touched. The
/// expected values are worked out here (the card file's levels, the seat roll replayed by hand), not read back from the code under test.</summary>
public class PvPCardLevelTests
{
    private static ContentPack Pack => Fx.NoEnemyContent;   // plain wizards in every fight

    private static Run Hero(int seed, int level, string school = "fire") => Fx.RunOf(school, level, seed: seed);

    private static IEnumerable<Spell> CardsOf(ContentPack pack, Deck deck) => deck.Cards.Concat(deck.SideCards).Select(c => pack.Spell(c.SpellId));

    private static bool Above(Spell s, int level) => s.Level > level;   // null (no level box number) is never above

    private static DuelPlan WithoutDecks(DuelPlan plan) => plan with { SideB = plan.SideB.Select(s => s with { Deck = null }).ToArray() };

    // ---- the PvPDuel node ----

    [Theory]
    [InlineData(1)] [InlineData(4)] [InlineData(9)] [InlineData(10)] [InlineData(25)] [InlineData(50)] [InlineData(120)]
    public void PvPDuelNode_EnemyDecks_HoldNoCardAboveTheEventLevel_AndTheyAreRealDecks(int level)
    {
        int enemies = 0, uncappedAbove = 0;
        for (int seed = 1; seed <= 150; seed++)
        {
            string school = DuelSetup.Schools[seed % DuelSetup.Schools.Count];
            var plan = RunDuels.Duel(Hero(seed, level, school), Fx.Node(level, EventKind.PvPDuel, 5), Pack).Plan;
            Assert.Equal(DuelFormat.PvPAlternating, plan.Format);
            foreach (var enemy in plan.SideB)
            {
                enemies++;
                Assert.NotNull(enemy.Deck);
                Assert.True(DeckRules.Count(enemy.Deck!, false) >= 1);
                Assert.DoesNotContain(CardsOf(Pack, enemy.Deck!), s => Above(s, level));
            }
            // The built wizards (the deck as the duel uses it, after the PvP rules and the refill) hold none either.
            var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));
            foreach (var wizard in built.State.TeamB)
                Assert.DoesNotContain(wizard.Deck!.Cards.Concat(wizard.Deck.SideCards).Select(c => Pack.Spell(c.SpellId)), s => Above(s, level));
            // CONTROL: the same plan dealt WITHOUT the cap (the old way) does hold a card above the level, so the check can see the difference.
            var old = DuelSetup.DealRandomDecks(Pack, WithoutDecks(plan), Array.Empty<Deck>(), _ => false);
            if (level < 50) uncappedAbove += old.SideB.Count(e => CardsOf(Pack, e.Deck!).Any(s => Above(s, level)));
        }
        Assert.InRange(enemies, 150, 300);  // 1 to 2 enemies a seed over 150 seeds (E1/U12: 1 below 15, seeded 50/50 15-30, 2 above 30)
        if (level < 50) Assert.Equal(enemies, uncappedAbove);                   // CONTROL: without the cap EVERY enemy deck had one (measured 100%)
    }

    // ---- the Mystery PvP wizard: the event level is the wizard's own ----

    [Theory]
    [InlineData(1, 90)] [InlineData(5, 90)] [InlineData(12, 30)] [InlineData(33, 90)]
    public void MysteryPvPWizard_DeckIsCappedToTheWizardsLevel_NotTheNodes(int wizardLevel, int nodeLevel)
    {
        int aboveWizardButBelowNode = 0;
        for (int seed = 1; seed <= 150; seed++)
        {
            var node = Fx.Node(nodeLevel, EventKind.Mystery, 7);
            var duel = RunDuels.ForMystery(Hero(seed, 60), node, Pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = wizardLevel });
            var enemy = Assert.Single(duel.Plan.SideB);
            Assert.Equal(wizardLevel, duel.Plan.Level);
            Assert.DoesNotContain(CardsOf(Pack, enemy.Deck!), s => Above(s, wizardLevel));
            // CONTROL: the node's level (a PvP duel node there) would let a card of the wizard's own level + 1 .. node level through, so the cap IS the wizard's level.
            var viaNode = DuelSetup.DealRandomDecks(Pack, WithoutDecks(duel.Plan), Array.Empty<Deck>(), _ => false);
            if (CardsOf(Pack, viaNode.SideB[0].Deck!).Any(s => Above(s, wizardLevel) && s.Level <= nodeLevel)) aboveWizardButBelowNode++;
        }
        Assert.True(aboveWizardButBelowNode > 0, "without the cap the wizard holds cards above its level");
    }

    // ---- what does NOT change ----

    [Fact]
    public void ThePlayersSeat_IsKept_WholeAndUncapped()
    {
        var high = Pack.Spells.First(s => s.Level >= 100 && s.GoesInDecks && s.SchoolId == "fire");
        var deck = DeckRules.Add(DeckRules.New("deck.mine", "Mine", "fire"), high, false);
        for (int seed = 1; seed <= 20; seed++)
        {
            var run = Hero(seed, 5) with { Deck = deck };
            var plan = RunDuels.Duel(run, Fx.Node(5, EventKind.PvPDuel, 5), Pack).Plan;
            Assert.Same(deck, plan.SideA[0].Deck);                                // the run's own deck, a card of level 100 and all
        }
    }

    [Fact]
    public void PvEDuels_IncludingRowOne_AreDealtAsBefore_NoCap()
    {
        // The expected deck is replayed by hand: one roll of the plan's own row per seat, from the school's random pool, as DealRandomDecks always did.
        int checkedSeats = 0, rowOneHoldAbove = 0, holdAbove = 0;
        foreach (int level in new[] { 1, 6, 25 })        // 25 is the mid band (E1/U12): one or two enemies, seeded; levels 1 and 6 are one
            for (int seed = 1; seed <= 60; seed++)
            {
                var plan = RunDuels.Duel(Hero(seed, level), Fx.Node(level, EventKind.Duel, 3), Pack).Plan;
                Assert.Equal(DuelFormat.PvE, plan.Format);
                var pick = new Random(unchecked(plan.Seed * 31 + 17));
                for (int i = 0; i < plan.SideB.Count; i++)
                {
                    var pool = DeckRules.RandomPool(Pack, plan.SideB[i].School!, plan.Format, plan.Level, plan.SideB.Count, plan.SideA.Count, Array.Empty<Deck>());
                    Assert.Same(pool[pick.Next(pool.Count)], plan.SideB[i].Deck);   // the very deck of the card file, nothing cut
                    checkedSeats++;
                    if (CardsOf(Pack, plan.SideB[i].Deck!).Any(s => Above(s, level)))
                    {
                        holdAbove++;
                        if (level == 1) rowOneHoldAbove++;
                    }
                }
            }
        Assert.InRange(checkedSeats, 60 + 60 + 60, 60 + 60 + 120);   // one enemy at levels 1 and 6; one or two at 25 (mid band, seeded)
        // CONTROL: nothing was cut: PvE decks (a level 1 row-one duel too) still hold cards above the level, so the cap is PvP's alone.
        Assert.True(rowOneHoldAbove > 0 && holdAbove > rowOneHoldAbove);
    }

    [Fact]
    public void ASeatTakesExactlyOneRoll_TheCapOnlyShrinksThePool()
    {
        // Level 25 is the mid band (E1/U12: one or two, seeded): a two-seat fight's second seat deck depends on the first having taken ONE roll, as before.
        int seen = 0;
        for (int seed = 1; seed <= 80; seed++)
        {
            var plan = RunDuels.Duel(Hero(seed, 25), Fx.Node(25, EventKind.PvPDuel, 5), Pack).Plan;
            var pick = new Random(unchecked(plan.Seed * 31 + 17));
            foreach (var seat in plan.SideB)
            {
                var pool = DeckRules.RandomPool(Pack, seat.School!, plan.Format, plan.Level, plan.SideB.Count, plan.SideA.Count, Array.Empty<Deck>());
                var capped = DeckRules.CappedPool(Pack, pool, seat.School!, plan.Format, plan.Level, 25);
                Assert.Equal(capped[pick.Next(capped.Count)].Cards, seat.Deck!.Cards);
                seen++;
            }
        }
        Assert.InRange(seen, 80, 160);   // 80 seeds x 1-or-2 seats; the per-seat cap check ran on every seat it saw
    }

    // ---- the fallbacks: a small capped pool never crashes and never goes above the cap ----

    [Fact]
    public void EverySchoolAtEveryLowLevel_HasPlayableCappedDecks_NoneAboveTheCap()
    {
        foreach (string school in DuelSetup.Schools)
            for (int level = 1; level <= 60; level++)
            {
                var pool = DeckRules.RandomPool(Pack, school, DuelFormat.PvPAlternating, level, 1, 1, Array.Empty<Deck>());
                var capped = DeckRules.CappedPool(Pack, pool, school, DuelFormat.PvPAlternating, level, level);
                Assert.NotEmpty(capped);
                foreach (var d in capped)
                {
                    Assert.DoesNotContain(CardsOf(Pack, d), s => Above(s, level));
                    Assert.True(DeckRules.CanBePlayed(Pack, d, DuelFormat.PvPAlternating, level), $"{school} {level} {d.Id}");
                }
            }
    }

    private static ContentPack Small(Spell[] spells, params Deck[] decks) =>
        new("test", "test", ContentPack.OriginalAuthored, Array.Empty<School>(), spells) { Decks = decks };

    /// <summary>A storm deck with two copies of each of the spells.</summary>
    private static Deck TwoOfEach(string id, params Spell[] spells) =>
        spells.Aggregate(DeckRules.New(id, id, "storm"), (d, s) => DeckRules.Add(DeckRules.Add(d, s, false), s, false));

    [Fact]
    public void WhenNoDeckOfThePoolSurvives_TheStarterDeckOfTheSchoolUpToTheCapIsDealt()
    {
        var spells = new[]
        {
            Fx.S("storm.low1", "storm", 1), Fx.S("storm.low2", "storm", 1), Fx.S("storm.low3", "storm", 2),
            Fx.S("storm.big1", "storm", 50), Fx.S("storm.big2", "storm", 60),
        };
        var strong = TwoOfEach("deck.wizard-storm-big", spells[3], spells[4]);
        var pack = Small(spells, strong);
        var pool = DeckRules.RandomPool(pack, "storm", DuelFormat.PvPAlternating, 5, 1, 1, Array.Empty<Deck>());
        Assert.Single(pool);
        // CONTROL: the whole pool is above the cap, so only the fallback can answer.
        Assert.All(CardsOf(pack, strong), s => Assert.True(s.Level > 5));
        var capped = DeckRules.CappedPool(pack, pool, "storm", DuelFormat.PvPAlternating, 5, 5);
        var deck = Assert.Single(capped);
        Assert.Equal("deck.wizard-storm-starter", deck.Id);
        Assert.Equal(new[] { "storm.low1", "storm.low2", "storm.low3" }, deck.Cards.Select(c => c.SpellId));
        Assert.All(deck.Cards, c => Assert.Equal(3, c.Copies));              // up to 3 of each attack
        Assert.True(DeckRules.CanBePlayed(pack, deck, DuelFormat.PvPAlternating, 5));
    }

    [Fact]
    public void WhenEvenTheStarterIsTooSmall_TheBiggestCappedDeckIsDealt_AndNothingAtAllLeavesTheSeatToTheOldDeal()
    {
        var spells = new[] { Fx.S("storm.low1", "storm", 1), Fx.S("storm.big1", "storm", 50) };
        var pack = Small(spells, TwoOfEach("deck.wizard-storm-big", spells[1]));
        var pool = DeckRules.RandomPool(pack, "storm", DuelFormat.PvPAlternating, 5, 1, 1, Array.Empty<Deck>());
        var small = Assert.Single(DeckRules.CappedPool(pack, pool, "storm", DuelFormat.PvPAlternating, 5, 5));
        Assert.Equal(new[] { new DeckCard("storm.low1", 3) }, small.Cards);        // 3 cards: less than a hand, but nothing above the cap and no crash
        Assert.False(DeckRules.CanBePlayed(pack, small, DuelFormat.PvPAlternating, 5));

        // Nothing at or below the cap (level 0 cap, every card is level 1 or more): an empty pool; the seat is dealt as it always was and nothing throws.
        Assert.Empty(DeckRules.CappedPool(pack, pool, "storm", DuelFormat.PvPAlternating, 5, 0));
        var plan = new DuelPlan(DuelFormat.PvPAlternating, 3, new[] { new SeatPlan("storm", "") }, new[] { new SeatPlan("storm") }) { Level = 5 };
        var dealt = DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false, enemyCardLevelCap: 0);
        Assert.Null(dealt.SideB[0].Deck);
        // And with no cap the same seat gets the deck of the pool, as before.
        Assert.Same(pool[0], DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false).SideB[0].Deck);
    }

    [Fact]
    public void ACardWithNoLevel_IsKept_AsItWasInThePool()
    {
        var spells = new[] { Fx.S("storm.low1", "storm", 1), Fx.S("storm.none", "storm", null), Fx.S("storm.big1", "storm", 50) };
        var deck = TwoOfEach("deck.wizard-storm-mixed", spells);
        var pack = Small(spells, deck);
        var capped = DeckRules.CapToLevel(pack, deck, DuelFormat.PvPAlternating, 5, 5)!;
        Assert.Contains(capped.Cards, c => c.SpellId == "storm.none");
        Assert.Contains(capped.Cards, c => c.SpellId == "storm.low1");
        Assert.DoesNotContain(capped.Cards, c => c.SpellId == "storm.big1");
        // CONTROL: the level-50 card is what the cap removes.
        Assert.Contains(deck.Cards, c => c.SpellId == "storm.big1");
    }
}
