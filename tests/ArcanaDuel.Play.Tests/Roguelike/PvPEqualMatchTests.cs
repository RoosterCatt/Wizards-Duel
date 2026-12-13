using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E2b/U39, user ruling] A roguelike PvP node (<see cref="EventKind.PvPDuel"/>) is always an equal match: it seats exactly as many opponents as the player's side holds (the player alone,
/// so ONE), never the seed-variable <see cref="RunDuels.EnemyCount"/>. The PvE Duel node is untouched. The fight's XP TOTAL is still what XP1 gives (the node keeps
/// <see cref="RunDuelPlan.ScalesXpToHistoricSeats"/>). The "before" of every comparison is rebuilt from <see cref="RunDuels.Against"/> with the old seat count, the way the old
/// <see cref="RunDuels.Duel(Run, MapNode, ContentPack)"/> did, and that rebuild is itself checked against the real PvE Duel (which did not change).
/// </summary>
public class PvPEqualMatchTests
{
    private static ContentPack Plain => Fx.NoEnemyContent;

    private static long R5(double x) => Math.Max(5, (long)Math.Floor(x / 5 + 0.5) * 5);

    /// <summary>What <see cref="RunDuels.Duel(Run, MapNode, ContentPack, double)"/> built for a PvPDuel node BEFORE U39: the seed-variable count, XP scaled to the historic seats.</summary>
    private static RunDuelPlan Before(Run run, MapNode node, ContentPack pack, double elite = 0.0) =>
        RunDuels.Against(run, node, pack, RunDuels.EnemyCount(run, node), elite, node.Kind == EventKind.PvPDuel ? DuelFormat.PvPAlternating : DuelFormat.PvE)
            with { ScalesXpToHistoricSeats = true };

    private static readonly int[] Levels = { 1, 15, 25, 31, 50 };

    [Fact]
    public void ReferenceRebuild_IsTheOldCode_ForThePvEDuelNodeWhichDidNotChange()
    {
        // CONTROL of the harness: the "before" rebuild equals the real Duel for a PvE node (same seats, same XP), so using it as "before" for the PvP node is faithful.
        foreach (int level in Levels)
            for (int seed = 1; seed <= 40; seed++)
            {
                var run = Fx.RunOf("fire", level, 400, seed);
                var node = Fx.Node(level);
                var real = RunDuels.Duel(run, node, Plain, 0.0);
                var rebuilt = Before(run, node, Plain);
                Assert.Equal(rebuilt.Plan.SideB.Count, real.Plan.SideB.Count);
                Assert.Equal(Runs.EnemyXp(Plain, rebuilt), Runs.EnemyXp(Plain, real));
                Assert.True(real.ScalesXpToHistoricSeats);
            }
    }

    [Fact]
    public void APvPNode_SeatsExactlyOneOpponent_AtEveryLevelAndAcrossSeeds()
    {
        int checkedFights = 0;
        foreach (int level in new[] { 1, 14, 15, 25, 30, 31, 50, 90, 150 })
            for (int seed = 1; seed <= 300; seed++)
            {
                var plan = RunDuels.Duel(Fx.RunOf("fire", level, 400, seed), Fx.Node(level, EventKind.PvPDuel), Plain).Plan;
                Assert.Equal(DuelFormat.PvPAlternating, plan.Format);       // still a PvP duel
                Assert.Single(plan.SideA);                                   // the player alone ...
                Assert.Equal(plan.SideA.Count, plan.SideB.Count);            // ... so an equal match: N-vs-N
                Assert.Single(plan.SideB);
                checkedFights++;
            }
        Assert.Equal(9 * 300, checkedFights);

        // The five levels the ruling names, with the real card file too (its characters are never seated in a PvP fight: a PvP opponent is a plain wizard).
        foreach (int level in Levels)
            for (int seed = 1; seed <= 60; seed++)
            {
                var plan = RunDuels.Duel(Fx.RunOf("fire", level, 400, seed), Fx.Node(level, EventKind.PvPDuel), SampleContent.StarterPack).Plan;
                Assert.Single(plan.SideB);
                Assert.Null(plan.SideB[0].Character);
            }
    }

    [Fact]
    public void Control_TheOldCountWasTwoForSomePvPNodes_AndAPvEDuelNodeStillSeatsTwo()
    {
        // CONTROL 1: the change is real, not a coincidence of the seeds: the OLD count for the very same PvP nodes was 2 at level 31+ always and at level 25 for about half the seeds.
        Assert.All(Enumerable.Range(1, 60), seed => Assert.Equal(2, RunDuels.EnemyCount(Fx.RunOf("fire", 31, 400, seed), Fx.Node(31, EventKind.PvPDuel))));
        Assert.Contains(Enumerable.Range(1, 300), seed => RunDuels.EnemyCount(Fx.RunOf("fire", 25, 400, seed), Fx.Node(25, EventKind.PvPDuel)) == 2);
        Assert.Contains(Enumerable.Range(1, 300), seed => Before(Fx.RunOf("fire", 25, 400, seed), Fx.Node(25, EventKind.PvPDuel), Plain).Plan.SideB.Count == 2);

        // CONTROL 2 (scoped to PvP): a PvE Duel node still seats EnemyCount: always 2 at 31+, and at level 25 BOTH one and two turn up across seeds, each equal to EnemyCount.
        foreach (int level in new[] { 31, 50 })
            for (int seed = 1; seed <= 60; seed++)
                Assert.Equal(2, RunDuels.Duel(Fx.RunOf("fire", level, 400, seed), Fx.Node(level), Plain).Plan.SideB.Count);
        var seated = new List<int>();
        for (int seed = 1; seed <= 300; seed++)
        {
            var run = Fx.RunOf("fire", 25, 400, seed);
            int n = RunDuels.Duel(run, Fx.Node(25), Plain).Plan.SideB.Count;
            Assert.Equal(RunDuels.EnemyCount(run, Fx.Node(25)), n);
            seated.Add(n);
        }
        Assert.Contains(1, seated);
        Assert.Contains(2, seated);
    }

    /// <summary>The XP total now against the old code's for the same node. EXACTLY equal wherever the old fight went through the XP1 rescale (its seat count differed from the historic divisor): that
    /// is the rule, and the lone seat pays the same model total. Where the old count EQUALLED the historic divisor (a pair at level 20+), XP1 left the two seats unscaled, each rounded to 5 on its own
    /// (2 x R5(x/2)), so the old total drifted from the model by one rounding step; the lone seat pays the model total R5(x) itself, which is within 5 XP of that (MEASURED: 5 XP at most).</summary>
    private static void AssertSameAsBefore(Run run, MapNode node, double elite, long now)
    {
        var old = Before(run, node, Plain, elite);
        long before = Runs.EnemyXp(Plain, old).Sum();
        if (old.Plan.SideB.Count != RunDuels.EnemyCountByLevel(node.Level)) Assert.Equal(before, now);
        else Assert.InRange(Math.Abs(now - before), 0, 5);
    }

    [Fact]
    public void ThePvPFightsXpTotal_IsUnchanged_AtLevels20And31_AndEveryOtherLevel()
    {
        // The XP TOTAL of a win is what XP1 gave before, although the seats dropped. Expected values are worked by hand from the XP chart: 3.8 x XpFor(level), rounded to 5 (the XP1 model total).
        foreach (var (level, expected) in new[] { (20, R5(Runs.FightFactor * RunLevels.XpFor(20))), (31, R5(Runs.FightFactor * RunLevels.XpFor(31))) })
        {
            for (int seed = 1; seed <= 60; seed++)
            {
                var run = Fx.RunOf("fire", level, 400, seed);
                var node = Fx.Node(level, EventKind.PvPDuel);
                var now = RunDuels.Duel(run, node, Plain, 0.0);
                Assert.Single(now.Plan.SideB);
                Assert.Equal(expected, Runs.EnemyXp(Plain, now).Sum());                                              // the XP1 model total
                AssertSameAsBefore(run, node, 0.0, Runs.EnemyXp(Plain, now).Sum());
            }
            // CONTROL: a naive one-seat fight WITHOUT ScalesXpToHistoricSeats (the flag dropped) pays a different total (the lone seat's formula is divided by the historic two seats).
            var naive = RunDuels.Duel(Fx.RunOf("fire", level, 400, 1), Fx.Node(level, EventKind.PvPDuel), Plain, 0.0) with { ScalesXpToHistoricSeats = false };
            Assert.Single(naive.Plan.SideB);
            Assert.NotEqual(expected, Runs.EnemyXp(Plain, naive).Sum());
            Assert.Equal(Runs.FormulaXp(RoguelikeKind.Regular, level), Runs.EnemyXp(Plain, naive).Sum());
        }
        // One more look at level 20 straight from the model total (3.8 x XpFor(20)), seed 5.
        Assert.Equal(R5(3.8 * RunLevels.XpFor(20)), Runs.EnemyXp(Plain, RunDuels.Duel(Fx.RunOf("fire", 20, 400, 5), Fx.Node(20, EventKind.PvPDuel), Plain, 0.0)).Sum());

        // Whole range: with the real chance of an elite too (an elite-flagged slot), the total never moves from the old code's.
        for (int level = 1; level <= RunLevels.MaxLevel; level++)
            foreach (double elite in new[] { 0.0, 1.0 })
            {
                var run = Fx.RunOf("fire", level, 400, 11);
                var node = Fx.Node(level, EventKind.PvPDuel);
                AssertSameAsBefore(run, node, elite, Runs.EnemyXp(Plain, RunDuels.Duel(run, node, Plain, elite)).Sum());
            }
    }

    [Fact]
    public void OnlyTheDroppedEnemyCountRollGoesAway_EveryOtherRollOfThePvPNodeIsTheSame()
    {
        // The "enemycount" seed purpose is no longer drawn for a PvP node. Every other roll is its own RunSeeds.For purpose (a pure function of run seed, arc, node id and purpose), so the
        // surviving seat is built exactly as the first seat of the OLD plan was: the same school, level, elite flag and dealt deck, and the same duel seed.
        int compared = 0;
        foreach (int level in new[] { 1, 15, 25, 31, 50 })
            for (int seed = 1; seed <= 80; seed++)
            {
                var run = Fx.RunOf("storm", level, 400, seed);
                var node = Fx.Node(level, EventKind.PvPDuel, 7);
                var old = Before(run, node, Plain, 0.5);
                var now = RunDuels.Duel(run, node, Plain, 0.5);
                Assert.Equal(old.Plan.Seed, now.Plan.Seed);
                Assert.Equal(old.Plan.SideB[0].School, now.Plan.SideB[0].School);
                Assert.Equal(old.Plan.SideB[0].Level, now.Plan.SideB[0].Level);
                Assert.Equal(old.EnemyElite[0], now.EnemyElite[0]);
                Assert.Equal(old.Plan.SideB[0].Deck!.Cards, now.Plan.SideB[0].Deck!.Cards);
                Assert.Equal(old.Plan.SideB[0].Deck!.SideCards, now.Plan.SideB[0].Deck!.SideCards);
                compared++;
            }
        Assert.Equal(5 * 80, compared);
        // The roll purposes are independent seeds: dropping one does not move another.
        Assert.NotEqual(RunSeeds.For(9, 1, 7, "enemycount"), RunSeeds.For(9, 1, 7, "enemyschool0"));
        Assert.Equal(RunSeeds.For(9, 1, 7, "enemyschool0"), RunSeeds.For(9, 1, 7, "enemyschool0"));
    }
}
