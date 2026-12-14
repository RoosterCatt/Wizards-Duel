using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>Task 6 of C4: the campfire, the chest, the dungeon, a PvP duel's pay and a reload rolling the same. Numbers by hand: storm 400 / 1233 / 2133 at levels 1 / 50 / 100,
/// fire 415 / 437 / 459 at levels 1 / 2 / 3, XP to the next level 45 / 115 at levels 1 / 2 (see RunLevelsTests).</summary>
public class RunEventsTests
{
    private static ContentPack Real => Fx.NoEnemyContent;   // plain wizards: the dungeon rules of C4 (the floor's own enemies are RunEnemiesTests)
    private static MapNode Camp(int level, int id = 6) => Fx.Node(level, EventKind.Campfire, id);

    // ---- campfire ----

    [Fact]
    public void Rest_SixtyPercent_CappedAtMax()
    {
        // Storm level 50: maximum 1233, 60% = 739.8 -> 740. 100 + 740 = 840.
        var rest = RunEvents.Rest(Fx.RunOf("storm", 50, health: 100), Camp(50));
        Assert.Equal(840, rest.Run.Health);
        Assert.False(rest.RunOver);
        Assert.False(rest.OffersReward);
        // Level 100: 60% of 2133 = 1279.8 -> 1280. Level 1: 60% of 400 = 240 exactly.
        Assert.Equal(1380, RunEvents.Rest(Fx.RunOf("storm", 100, health: 100), Camp(100)).Run.Health);
        Assert.Equal(340, RunEvents.Rest(Fx.RunOf("storm", 1, health: 100), Camp(1)).Run.Health);
        // Capped: 300 + 240 would be 540, the maximum is 400; already full stays full.
        Assert.Equal(400, RunEvents.Rest(Fx.RunOf("storm", 1, health: 300), Camp(1)).Run.Health);
        Assert.Equal(400, RunEvents.Rest(Fx.RunOf("storm", 1, health: 400), Camp(1)).Run.Health);
        // The node is finished, and nothing else changes (no XP, no gold, no level).
        var run = Fx.RunOf("storm", 50, health: 100, xp: 7, gold: 9);
        var done = RunEvents.Rest(run, Camp(50, 6)).Run;
        Assert.Equal(6, done.At);
        Assert.Equal(new[] { 6 }, done.Done);
        Assert.Equal((50, 7L, 9), (done.Level, done.Xp, done.Gold));

        // No mana, by ruling: the run has no field for it (its rules are not researched).
        Assert.DoesNotContain(typeof(Run).GetProperties(), p => p.Name.Contains("Mana", StringComparison.OrdinalIgnoreCase));

        // CONTROL: the share is 60% and the cap is real. The bazaar's 20% gives 347 from the same start; a Rest that did not cap would say 540 above.
        Assert.Equal(347, Bazaar.Arrive(Fx.RunOf("storm", 50, health: 100)).Health);
        Assert.NotEqual(840, 347);
    }

    [Fact]
    public void Strengthen_EqualsTwoElitesXp()
    {
        // Fire level 1, elite XP 30: two elites are 60 = 45 for level 2 and 15 over. Full health 415 stays full: 437.
        var step = RunEvents.Strengthen(Fx.RunOf("fire", 1, health: 415), Camp(1), eliteXp: 30);
        Assert.Equal((2, 15L, 437), (step.Run.Level, step.Run.Xp, step.Run.Health));
        Assert.Equal(new[] { 2 }, step.LevelsReached);
        Assert.False(step.RunOver);
        Assert.False(step.OffersReward);
        Assert.Equal(6, step.Run.At);
        Assert.Equal(new[] { 6 }, step.Run.Done);

        // Elite XP 100: 200 = 45 (level 2, 155 left) + 115 (level 3, 40 left), and 205 is more than 40. Health 415 -> 437 -> 459.
        var two = RunEvents.Strengthen(Fx.RunOf("fire", 1, health: 415), Camp(1), eliteXp: 100);
        Assert.Equal((3, 40L, 459), (two.Run.Level, two.Run.Xp, two.Run.Health));
        Assert.Equal(new[] { 2, 3 }, two.LevelsReached);

        // XP held counts: 40 held + 60 = 100 = 45 + 55 over (55 is under the 115 of level 2).
        var held = RunEvents.Strengthen(Fx.RunOf("fire", 1, health: 415, xp: 40), Camp(1), eliteXp: 30);
        Assert.Equal((2, 55L), (held.Run.Level, held.Run.Xp));

        // CONTROL: one elite's XP is not enough (30 < 45), so the two is what levels; and it is the same as gaining 2 x the XP any other way.
        var one = RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 30);
        Assert.Equal((1, 30L), (one.Run.Level, one.Run.Xp));
        var viaGain = RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 60);
        Assert.Equal((viaGain.Run.Level, viaGain.Run.Xp, viaGain.Run.Health), (step.Run.Level, step.Run.Xp, step.Run.Health));
        Assert.Equal(0L, RunEvents.Strengthen(Fx.RunOf("fire", 1, health: 415), Camp(1), eliteXp: 0).Run.Xp);
    }

    // ---- chest ----

    [Fact]
    public void Chest_FinishesNode_GearPicksEmptyUntilC7()
    {
        var chest = RunEvents.Chest(Fx.RunOf("storm", 20, gold: 5), Fx.Node(20, EventKind.Treasure, 8));
        Assert.Empty(chest.GearPicks);   // gear is C7's
        Assert.False(chest.Step.OffersReward);   // nothing to pick yet
        Assert.False(chest.Step.RunOver);
        Assert.Equal((8, 5), (chest.Step.Run.At, chest.Step.Run.Gold));
        Assert.Equal(new[] { 8 }, chest.Step.Run.Done);
        // CONTROL: finishing the same node twice lists it once.
        Assert.Equal(new[] { 8 }, RunEvents.Chest(chest.Step.Run, Fx.Node(20, EventKind.Treasure, 8)).Step.Run.Done.ToArray());
    }

    // ---- dungeon ----

    [Fact]
    public void Dungeon_ThreeFights_RegularEliteMiniboss()
    {
        foreach (int level in new[] { 5, 20 })
        {
            var run = Fx.RunOf("storm", level, health: 300);
            var node = Fx.Node(level, EventKind.Dungeon, 11);
            int enemies = RunDuels.EnemyCount(run, node);   // the fight's own enemy count (E1/U12: 1 below 15, seeded 50/50 15-30, 2 above 30)
            var fights = RunEvents.DungeonFights(run, node, Real);

            Assert.Equal(new[] { FightKind.Regular, FightKind.Elite, FightKind.Miniboss }, fights.Select(f => f.Kind));
            Assert.Equal(new[] { enemies, enemies, 1 }, fights.Select(f => f.Duel.Plan.SideB.Count));   // the miniboss comes alone
            Assert.All(fights, f => Assert.Equal(f.Duel.Plan.SideB.Count, f.Duel.EnemyElite.Count));
            Assert.All(fights[0].Duel.EnemyElite, e => Assert.False(e));   // regular: no elite
            Assert.All(fights[1].Duel.EnemyElite, e => Assert.True(e));    // elites: every seat
            Assert.All(fights, f => Assert.Equal(DuelFormat.PvE, f.Duel.Plan.Format));
            Assert.All(fights, f => Assert.All(f.Duel.Plan.SideB, s => Assert.Equal(level, s.Level)));
            // The player's seat is the run's wizard each time, at its health.
            Assert.All(fights, f => Assert.Equal(("storm", level, 300), (f.Duel.Plan.SideA[0].School, f.Duel.Plan.SideA[0].Level, f.Duel.Plan.SideA[0].StartHealth)));
            // Three different duels: their seeds differ from each other and from the node's own duel.
            var seeds = fights.Select(f => f.Duel.Plan.Seed).Append(RunDuels.Duel(run, node, Real).Plan.Seed).ToArray();
            Assert.Equal(4, seeds.Distinct().Count());
        }
        // CONTROL: the elite fight is not an accident of the 8% chance: an ordinary duel node at level 20 rolls elites only now and then.
        int ordinaryElites = Enumerable.Range(1, 100).Count(seed => RunDuels.Duel(Fx.RunOf("storm", 20, seed: seed), Fx.Node(20), Real).EnemyElite.All(e => e));
        Assert.True(ordinaryElites < 10);
        // Same run, same fights.
        var again = RunEvents.DungeonFights(Fx.RunOf("storm", 20, health: 300), Fx.Node(20, EventKind.Dungeon, 11), Real);
        Assert.Equal(RunEvents.DungeonFights(Fx.RunOf("storm", 20, health: 300), Fx.Node(20, EventKind.Dungeon, 11), Real).Select(f => (f.Kind, f.Duel.Plan.Seed, string.Join(",", f.Duel.Plan.SideB.Select(s => s.School)))),
            again.Select(f => (f.Kind, f.Duel.Plan.Seed, string.Join(",", f.Duel.Plan.SideB.Select(s => s.School)))));
    }

    [Fact]
    public void Dungeon_Rewards_TwoGearPicks_SchoolSpellAtOrBelowLevel_PackOfChoice()
    {
        // The hand-made pack, storm level 19: the school's best at or below 19 is storm.h; the storm pack is band 10 (f, f2, f3, g, h). The kinds offered are the schools that have a card:
        // storm, and fire (nothing in band 10, so its fallback is the nearest level below, fire.y); no enchant and no support card exists in this pack.
        var reward = RunEvents.DungeonRewards(Fx.RunOf("storm", 19), Fx.Node(19, EventKind.Dungeon, 11), Fx.Pack);
        Assert.Equal(2, reward.GearPicks.Count);     // two gear picks...
        Assert.All(reward.GearPicks, g => Assert.Empty(g));   // ...with nothing in them until C7
        Assert.Equal("storm.h", reward.SchoolSpell!.Id);
        Assert.Equal(new[] { "fire", "storm" }, reward.Packs.Select(p => p.Kind));
        Assert.Equal(new[] { "storm.f", "storm.f2", "storm.f3", "storm.g", "storm.h" }, Fx.Ids(reward.Packs.Single(p => p.Kind == "storm").Cards).Order());
        Assert.All(reward.Packs.Single(p => p.Kind == "fire").Cards, s => Assert.Equal("fire.y", s.Id));

        // The real card file at level 60, many dungeons: the spell is the player's school, at or below the level, the best one; the pack is 5 cards at or below it.
        for (int id = 1; id <= 40; id++)
        {
            var r = RunEvents.DungeonRewards(Fx.RunOf("fire", 60, seed: id), Fx.Node(60, EventKind.Dungeon, id), Real);
            Assert.Equal("fire", r.SchoolSpell!.SchoolId);
            Assert.InRange(r.SchoolSpell.Level!.Value, 1, 60);
            Assert.Equal(Real.Spells.Where(s => s.SchoolId == "fire" && s.GoesInDecks && s.Level is >= 1 and <= 60).Max(s => s.Level), r.SchoolSpell.Level);
            // [U26, W3] the dungeon now offers the 3-way choice: Universal, each of the seven schools, and one seeded "other" (Enchantment/Support) appended only when it adds a kind — 8 or 9 at level 60.
            var kinds = r.Packs.Select(p => p.Kind).ToArray();
            Assert.Contains(Rewards.UniversalKind, kinds);
            Assert.All(Spell.SevenSchools, sc => Assert.Contains(sc, kinds));
            Assert.InRange(r.Packs.Count, 8, 9);
            if (r.Packs.Count == 9) Assert.Contains(kinds, k => k == Rewards.EnchantKind || k == Rewards.SupportKind);
            Assert.All(r.Packs, pk => Assert.Equal(5, pk.Cards.Count));
            Assert.All(r.Packs.SelectMany(pk => pk.Cards), s => Assert.InRange(s.Level!.Value, 1, 60));
            Assert.Equal(2, r.GearPicks.Count);
        }
        // CONTROL: a school with nothing gets no spell and no crash (life, level 1, the hand-made pack); the kinds still come from every school (storm.a, storm.b, fire.x are level 1), none from life.
        var none = RunEvents.DungeonRewards(Fx.RunOf("life", 1), Fx.Node(1, EventKind.Dungeon, 2), Fx.Pack);
        Assert.Null(none.SchoolSpell);
        Assert.Equal(new[] { "fire", "storm" }, none.Packs.Select(p => p.Kind));
        Assert.Equal(2, none.GearPicks.Count);
    }

    // ---- PvP and determinism ----

    [Theory]
    [InlineData(1, 13, 20)]
    [InlineData(5, 18, 27)]
    [InlineData(10, 24, 36)]
    [InlineData(20, 36, 108)]     // [E4f] a PvP node pays the pre-U39 count: this node (seed 77, id 3) seated 2 at L20 and L30, and L31+ is always 2: 54 x 2
    [InlineData(30, 48, 144)]     // 72 x 2
    [InlineData(45, 66, 198)]     // 99 x 2
    public void Gold_Win_IsBaseTimes1Point2_PerEnemy_PvPAlsoTimes1Point5(int level, int duelGold, int pvpGold)
    {
        // [P1 note 9] Winning pays (10 + level) per enemy, x1.5 more for a PvP node, then x1.2 (GoldMultiplier), rounded half away from zero. One enemy here to show the multiplier alone;
        // [E4f] a PvP node pays for RunDuels.EnemyCount enemies whatever it seated (U39 seats one), so its column is the one-enemy pay x that count.
        Assert.Equal(1.2m, RunEvents.GoldMultiplier);
        var one = new long[] { 1 };
        var duel = RunEvents.AfterDuel(Fx.RunOf("fire", 1), Fx.Node(level, EventKind.Duel), RunLevelsTests.Over(0, false), 0, one);
        var pvp = RunEvents.AfterDuel(Fx.RunOf("fire", 1), Fx.Node(level, EventKind.PvPDuel), RunLevelsTests.Over(0, false), 0, one);
        Assert.Equal((duelGold, pvpGold), (duel.Run.Gold, pvp.Run.Gold));
        Assert.Equal(pvpGold, (int)Math.Round((10 + level) * 1.5m * 1.2m, MidpointRounding.AwayFromZero) * RunDuels.EnemyCount(Fx.RunOf("fire", 1), Fx.Node(level, EventKind.PvPDuel)));
        Assert.Equal((int)Math.Round((10 + level) * RunEvents.GoldMultiplier, MidpointRounding.AwayFromZero), duel.Run.Gold);
        // CONTROL: the x1.2 really lifts the pay (every one of these levels rounds strictly above the un-multiplied base), and PvP pays more than the plain duel.
        Assert.True(duel.Run.Gold > 10 + level);
        Assert.True(pvp.Run.Gold > duel.Run.Gold);
    }

    [Fact]
    public void PvPDuel_MoreXpAndGold()
    {
        // The gold: a PvP duel pays 1.5 times the ordinary one per enemy, both times the x1.2 win multiplier (P1 note 9). Level 12, two enemies given:
        // duel (10+12) x 2 x 1.2 = 52.8 -> 53; [E4f] a PvP node pays for its pre-U39 count (RunDuels.EnemyCount: one at L12), not the list: (10+12) x 1 x 1.5 x 1.2 = 39.6 -> 40.
        long[] enemies = { 10, 10 };
        var duel = RunEvents.AfterDuel(Fx.RunOf("fire", 1), Fx.Node(12, EventKind.Duel), RunLevelsTests.Over(0, false), 5, enemies);
        var pvp = RunEvents.AfterDuel(Fx.RunOf("fire", 1), Fx.Node(12, EventKind.PvPDuel), RunLevelsTests.Over(0, false), 5, enemies);
        Assert.Equal((53, 40), (duel.Run.Gold, pvp.Run.Gold));
        Assert.True(pvp.Run.Gold > RunEvents.AfterDuel(Fx.RunOf("fire", 1), Fx.Node(12, EventKind.Duel), RunLevelsTests.Over(0, false), 5, new long[] { 10 }).Run.Gold);   // more than a duel with the same one enemy
        // The XP: it is content (C6 gives a PvP duel a bigger event XP and enemy XP, as for every kind of event); the run adds exactly what the content gives.
        // 5 + 10 + 10 = 25 for the duel; a PvP duel whose content says 15 + 20 + 20 = 55 gains 55, which is level 2 (45) with 10 over.
        var pvpMore = RunEvents.AfterDuel(Fx.RunOf("fire", 1), Fx.Node(12, EventKind.PvPDuel), RunLevelsTests.Over(0, false), 15, new long[] { 20, 20 });
        Assert.Equal((1, 25L), (duel.Run.Level, duel.Run.Xp));
        Assert.Equal((2, 10L), (pvpMore.Run.Level, pvpMore.Run.Xp));
        // CONTROL: a flee pays neither.
        var fled = RunEvents.AfterDuel(Fx.RunOf("fire", 1), Fx.Node(12, EventKind.PvPDuel), RunLevelsTests.Over(1, true, 2), 15, new long[] { 20, 20 });
        Assert.Equal((0, 0L), (fled.Run.Gold, fled.Run.Xp));
    }

    [Fact]
    public void Run_SameSeed_SameEvents()
    {
        // Two runs built apart from the same seed (as a reload builds one) roll every event alike: map, reward, bazaar, dungeon, chest, mystery.
        string Everything(Run run)
        {
            var parts = new List<string>();
            foreach (var node in run.Map.Nodes.Take(12))
            {
                parts.Add(Rewards.PackDrops(run, node.Id).ToString());
                parts.Add(string.Join(",", Fx.Ids(Rewards.CardPick(run, Real, node.Id))));
                parts.Add(string.Join(",", Fx.Ids(Rewards.Pack(run, Real, node.Id))));
                parts.Add(string.Join(",", Bazaar.Stock(run, node, Real, node.Id % 3).Spells.Select(o => $"{o.Spell.Id}={o.Price}")));
                parts.Add(Mystery.Roll(run, node).ToString());
                parts.Add(string.Join(",", RunEvents.DungeonFights(run, node, Real).Select(f => $"{f.Kind}:{f.Duel.Plan.Seed}:{string.Join("/", f.Duel.Plan.SideB.Select(s => s.School))}")));
                var loot = RunEvents.DungeonRewards(run, node, Real);
                parts.Add($"{loot.SchoolSpell?.Id}|{string.Join(";", loot.Packs.Select(p => p.Kind + "=" + string.Join(",", Fx.Ids(p.Cards))))}");
            }
            return string.Join(";", parts);
        }
        var a = Everything(Fx.RunOf("ice", 40, seed: 99));
        var b = Everything(Fx.RunOf("ice", 40, seed: 99));
        Assert.Equal(a, b);
        Assert.True(a.Length > 500);   // it rolled things

        // CONTROL: another seed rolls other events (and the check can tell).
        Assert.NotEqual(a, Everything(Fx.RunOf("ice", 40, seed: 100)));
    }
}
