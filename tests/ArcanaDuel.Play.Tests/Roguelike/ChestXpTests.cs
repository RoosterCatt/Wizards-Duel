using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E2 U8/U18, user 2026-12-12] A treasure chest gives XP: 30% of a regular single-enemy duel's XP at its node (the model fight total 3.8 x XpFor(node level), rounded to 5, WITHOUT the flat
/// event XP), rounded half away from zero, gained exactly as a campfire's strengthen does, so a chest can level the wizard up and the level-up pick follows the gear pick.
/// Every number is worked by hand from the XP chart (<see cref="RunXpTable"/>: level 1 = 45, 4 = 340, 7 = 875, 8 = 1160, 10 = 1665, 17 = 4350, 25 = 8640), not read back from the code.
/// </summary>
public class ChestXpTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static MapNode Chest(int level, int id = 6) => Fx.Node(level, EventKind.Treasure, id);

    [Fact]
    public void ChestXp_Is30PercentOfTheModelFightTotalAtTheNodesLevel()
    {
        // Fight total = round-to-5(3.8 x XpFor(L)); chest = round-half-away(30% of it).
        //  L1:  3.8 x   45 =   171 -> 170    -> 51
        //  L4:  3.8 x  340 =  1292 -> 1290   -> 387
        //  L7:  3.8 x  875 =  3325 -> 3325   -> 997.5 -> 998   (a half: rounds away from zero)
        //  L10: 3.8 x 1665 =  6327 -> 6325   -> 1897.5 -> 1898 (a half)
        //  L17: 3.8 x 4350 = 16530 -> 16530  -> 4959
        //  L25: 3.8 x 8640 = 32832 -> 32830  -> 9849
        foreach (var (level, fight, chest) in new[] { (1, 170L, 51L), (4, 1290L, 387L), (7, 3325L, 998L), (10, 6325L, 1898L), (17, 16530L, 4959L), (25, 32830L, 9849L) })
        {
            Assert.Equal(fight, Runs.FightXp(level));
            Assert.Equal(chest, RunEvents.ChestXp(level));
        }
        Assert.Equal(0.30m, RunEvents.ChestXpShare);
    }

    [Fact]
    public void AChestAtTheLevelOfTheWizard_CrossingALevel_GrantsExactlyTheXp_AndTheLevelUpPickFollowsTheGear()
    {
        // Level 7 wizard, 0 XP held, chest at a level 7 node: 998 XP. Level 7 needs 875, so 998 - 875 = 123 are left in level 8 (which needs 1160): one level, exactly.
        var run = Fx.RunOf("fire", 7, health: 400);
        var node = Chest(7);
        var chest = RunEvents.Chest(run, node, Pack);
        var step = chest.Step;
        Assert.Equal((8, 123L), (step.Run.Level, step.Run.Xp));
        Assert.Equal(new[] { 8 }, step.LevelsReached);
        Assert.Contains(6, step.Run.Done);
        Assert.False(step.RunOver);
        // The gear is still a pick of 2 (the level-7 wizard's band, cut BEFORE the XP is gained), and the step offers a reward for it.
        Assert.Equal(RunEvents.ChestGearChoices, chest.GearPicks.Count);
        Assert.True(step.OffersReward);
        // The same as gaining 998 any other way (what a campfire's strengthen does): level, XP held and the health share kept.
        var viaGain = RunLevels.Gain(run, 998).Run;
        Assert.Equal((viaGain.Level, viaGain.Xp, viaGain.Health), (step.Run.Level, step.Run.Xp, step.Run.Health));

        // The screen takes a piece: its step offers no card of its own but carries the levels, so the reward pages are ONE level-up pick, for level 8, after the gear.
        var taken = new StepResult(RunGear.Take(step.Run, chest.GearPicks[0]), RunOver: false, OffersReward: false) { LevelsReached = step.LevelsReached };
        var offers = RunRewards.For(node, taken, Pack);
        var pick = Assert.Single(offers);
        Assert.Equal(8, pick.ForLevel);
        Assert.False(pick.IsPack);
        Assert.NotEmpty(pick.Cards);
        // CONTROL: a step that forgot the levels (the old behaviour of the gear screens) offers nothing, so the level-up would be lost.
        Assert.Empty(RunRewards.For(node, new StepResult(taken.Run, false, false), Pack));
    }

    [Fact]
    public void AChestBelowALevelUp_StillGrantsTheXp_AndOffersNoPick()
    {
        // Level 8 wizard (needs 1160), 0 held: 998 XP stay held, no level reached, no pick.
        var run = Fx.RunOf("fire", 8, health: 400);
        var node = Chest(7);
        var chest = RunEvents.Chest(run, node, Pack);
        Assert.Equal((8, 998L), (chest.Step.Run.Level, chest.Step.Run.Xp));
        Assert.Empty(chest.Step.LevelsReached);
        var taken = new StepResult(RunGear.Take(chest.Step.Run, chest.GearPicks[0]), RunOver: false, OffersReward: false) { LevelsReached = chest.Step.LevelsReached };
        Assert.Empty(RunRewards.For(node, taken, Pack));

        // The edge: 161 held + 998 = 1159, one short of 1160, stays level 8; 162 held + 998 = 1160 is exactly level 9 with nothing held.
        var short1 = RunEvents.Chest(Fx.RunOf("fire", 8, health: 400, xp: 161), node, Pack).Step;
        Assert.Equal((8, 1159L), (short1.Run.Level, short1.Run.Xp));
        Assert.Empty(short1.LevelsReached);
        var exact = RunEvents.Chest(Fx.RunOf("fire", 8, health: 400, xp: 162), node, Pack).Step;
        Assert.Equal((9, 0L), (exact.Run.Level, exact.Run.Xp));
        Assert.Equal(new[] { 9 }, exact.LevelsReached);
    }

    [Fact]
    public void AnEmptyChest_StillGivesItsXp_AndItsStepCarriesTheLevels()
    {
        // No pack: no gear to pick, but the node is finished and the XP is gained (the empty chest's Continue hands this very step on).
        var empty = RunEvents.Chest(Fx.RunOf("fire", 7, health: 400), Chest(7));
        Assert.Empty(empty.GearPicks);
        Assert.False(empty.Step.OffersReward);
        Assert.Equal((8, 123L), (empty.Step.Run.Level, empty.Step.Run.Xp));
        var offers = RunRewards.For(Chest(7), empty.Step, Pack);
        Assert.Equal(8, Assert.Single(offers).ForLevel);
    }

    [Fact]
    public void ChestXp_IsLessThanTheDuelAtTheSameNode()
    {
        // The plain-wizard pack: each seat is the formula. A regular single-enemy duel pays the model fight total plus the flat event XP; the chest pays 30% of the total alone.
        var plain = Fx.NoEnemyContent;
        foreach (int level in new[] { 7, 17, 25 })
        {
            var run = Fx.RunOf("fire", level, health: 400);
            var duelNode = Fx.Node(level);
            long duel = Runs.EnemyXp(plain, RunDuels.Duel(run, duelNode, plain, 0.0)).Sum() + Runs.EventXp(duelNode);
            Assert.Equal(Runs.FightXp(level) + 10, duel);   // the model total (whatever the seat count) + the 10 of a Duel node
            Assert.True(RunEvents.ChestXp(level) < duel, $"level {level}: chest {RunEvents.ChestXp(level)} should be less than duel {duel}");
        }
        // Worked: level 25 duel 32830 + 10 = 32840 against a chest of 9849; level 7 duel 3325 + 10 = 3335 against 998.
        Assert.Equal(3335L, Runs.FightXp(7) + Runs.EventXp(Fx.Node(7)));
        Assert.Equal(32840L, Runs.FightXp(25) + Runs.EventXp(Fx.Node(25)));
    }
}
