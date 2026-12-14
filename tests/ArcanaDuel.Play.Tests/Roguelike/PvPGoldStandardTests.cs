using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E4f, E3h-gold, user 2026-12-13: "pay whatever keeps gold at a good standard for the game"] Since U39 a roguelike PvP node seats ONE opponent, and gold is paid per enemy, so PvP gold
/// halved at level 31+ and for about half the seeds at 15-30. The Coordinator's ruling: the fight stays 1v1, but a PvP win pays the gold the OLD fight paid at that node: per-enemy gold x the
/// count <see cref="RunDuels.EnemyCount"/> gives the node (L1-14 one, L15-30 the seeded 50/50, L31+ two). XP is left alone. The "before" is the pre-U39 plan, rebuilt from
/// <see cref="RunDuels.Against"/> with the old seat count (the same rebuild <see cref="PvPEqualMatchTests"/> checks against the real code), and its gold is worked out here with the
/// literal numbers of the rule ((10 + level) x seats x 1.5 x 1.2, half away from zero), not read back from <see cref="RunEvents"/>.
/// </summary>
public class PvPGoldStandardTests
{
    private static ContentPack Plain => Fx.NoEnemyContent;

    private static readonly DuelStep.DuelOver Won = RunLevelsTests.Over(0, false);

    /// <summary>What the PvPDuel node seated BEFORE U39: the seed-variable count (the old <c>RunDuels.Duel</c> was <c>Against(run, node, pack, EnemyCount(run, node), ...)</c>).</summary>
    private static int OldSeats(Run run, MapNode node) =>
        RunDuels.Against(run, node, Plain, RunDuels.EnemyCount(run, node), 0.0, DuelFormat.PvPAlternating).Plan.SideB.Count;

    private static int OldPvPGold(int level, int seats) => (int)Math.Round((10 + level) * seats * 1.5m * 1.2m, MidpointRounding.AwayFromZero);

    /// <summary>The gold of a PvP win as the screens get it today: the real plan, the real enemy XP list, the real AfterDuel.</summary>
    private static int GoldNow(Run run, MapNode node)
    {
        var plan = RunDuels.Duel(run, node, Plain);
        return RunEvents.AfterDuel(run, node, Won, Runs.EventXp(node), Runs.EnemyXp(Plain, plan)).Run.Gold - run.Gold;
    }

    [Fact]
    public void PvPGold_IsExactlyThePreU39Gold_AcrossSeedsLevels1To60AndTwoFloors()
    {
        int twos = 0, ones = 0;
        foreach (int arc in new[] { 1, 2 })
            for (int level = 1; level <= 60; level++)
                for (int seed = 1; seed <= 40; seed++)
                {
                    var run = Fx.RunOf("fire", level, 400, seed, arc: arc);
                    var node = Fx.Node(level, EventKind.PvPDuel, id: 1 + seed % 9);
                    Assert.Single(RunDuels.Duel(run, node, Plain).Plan.SideB);                 // U39 stands: the fight is 1v1
                    int seats = OldSeats(run, node);
                    Assert.Equal(OldPvPGold(level, seats), GoldNow(run, node));
                    if (seats == 2) twos++; else ones++;
                }
        // CONTROL of the grid: both old counts are in it, so the test sees the two-opponent pay and not only the one.
        Assert.True(twos > 2 * 60 && ones > 2 * 14, $"{twos} two-seat and {ones} one-seat nodes");
    }

    [Theory]
    [InlineData(5, 27)]       // L1-14 one enemy:      (10 + 5)  x 1 x 1.5 x 1.2 = 27
    [InlineData(12, 40)]      //                       (10 + 12) x 1 x 1.8 = 39.6 -> 40
    [InlineData(31, 148)]     // L31+ two enemies:     (10 + 31) x 2 x 1.8 = 147.6 -> 148
    [InlineData(45, 198)]     //                       (10 + 45) x 2 x 1.8 = 198
    public void PvPGold_HandWorked_OneOpponentSeatedButTheOldCountPaid(int level, int gold)
    {
        var run = Fx.RunOf("fire", level, 400);
        var node = Fx.Node(level, EventKind.PvPDuel);
        Assert.Single(RunDuels.Duel(run, node, Plain).Plan.SideB);
        Assert.Equal(gold, GoldNow(run, node));
    }

    [Fact]
    public void PvPGold_AtLevels15To30_FollowsTheSeededCount_AndControl_FailsIfItRevertsToOneEnemyGold()
    {
        // At L15-30 the old count is the node's own seeded 50/50 ("enemycount"); a two-seat node pays twice the one-enemy gold, worked by hand at level 25: (10 + 25) x 1.8 = 63, x 2 = 126.
        bool sawTwo = false, sawOne = false;
        for (int seed = 1; seed <= 60; seed++)
        {
            var run = Fx.RunOf("fire", 25, 400, seed);
            var node = Fx.Node(25, EventKind.PvPDuel);
            int count = RunDuels.EnemyCount(run, node);
            Assert.Equal(count == 2 ? 126 : 63, GoldNow(run, node));
            sawTwo |= count == 2;
            sawOne |= count == 1;
        }
        Assert.True(sawTwo && sawOne);

        // CONTROL: the one-enemy gold (what a revert to "per seated enemy" would pay) is NOT what a level 31+ PvP win pays: it is half of it.
        for (int level = 31; level <= 60; level++)
        {
            var run = Fx.RunOf("fire", level, 400);
            var node = Fx.Node(level, EventKind.PvPDuel);
            int oneEnemy = OldPvPGold(level, 1);
            Assert.NotEqual(oneEnemy, GoldNow(run, node));
            Assert.Equal(OldPvPGold(level, 2), GoldNow(run, node));
        }
    }

    [Fact]
    public void PvPXp_IsUntouched_StillTheXp1ModelTotal()
    {
        // XP is left alone: the PvP win gains EventXp + the sum of the ONE seat's rescaled XP, as U39 made it.
        foreach (int level in new[] { 5, 25, 31, 50 })
            for (int seed = 1; seed <= 20; seed++)
            {
                var run = Fx.RunOf("fire", level, 400, seed);
                var node = Fx.Node(level, EventKind.PvPDuel);
                var plan = RunDuels.Duel(run, node, Plain);
                long xp = Runs.EventXp(node) + Runs.EnemyXp(Plain, plan).Sum();
                var after = RunEvents.AfterDuel(run, node, Won, Runs.EventXp(node), Runs.EnemyXp(Plain, plan));
                Assert.Equal(RunLevels.Gain(run, xp).Run.Xp, after.Run.Xp);
                Assert.Equal(RunLevels.Gain(run, xp).Run.Level, after.Run.Level);
            }
    }

    [Fact]
    public void OrdinaryDuelGold_IsUnchanged_PerSeatedEnemy()
    {
        // A PvE Duel node (and every other fight) still pays per SEATED enemy, x 1.2 only: (10 + level) x seats x 1.2.
        int twos = 0;
        foreach (int level in new[] { 1, 14, 15, 20, 25, 30, 31, 45, 60 })
            for (int seed = 1; seed <= 30; seed++)
            {
                var run = Fx.RunOf("fire", level, 400, seed);
                var node = Fx.Node(level, EventKind.Duel);
                var plan = RunDuels.Duel(run, node, Plain);
                int seats = plan.Plan.SideB.Count;
                Assert.Equal(RunDuels.EnemyCount(run, node), seats);
                int gold = RunEvents.AfterDuel(run, node, Won, Runs.EventXp(node), Runs.EnemyXp(Plain, plan)).Run.Gold - run.Gold;
                Assert.Equal((int)Math.Round((10 + level) * seats * 1.2m, MidpointRounding.AwayFromZero), gold);
                if (seats == 2) twos++;
            }
        Assert.True(twos > 0);
        // And a Duel node given an enemy list pays for exactly that list (the old pinned case): (10 + 12) x 2 x 1.2 = 52.8 -> 53.
        Assert.Equal(53, RunEvents.AfterDuel(Fx.RunOf("fire", 1), Fx.Node(12), Won, 0, new long[] { 1, 1 }).Run.Gold);
    }
}
