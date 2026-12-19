using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// Task 3 of C4: XP, levels and the end of a duel. Every number is worked out by hand from the level chart: XP to the next level 45, 115, 205, 340 at
/// levels 1 to 4 and 1,250,000 at 179 and 180 (docs/w101-reference/roguelike-levels.json `xp`, running totals 45, 160, 365, 705 ... 149,661,120 through
/// level 179 and 150,911,120 through 180); health at level 1 to 4 fire 415, 437, 459, 481 and storm 400, 417 (the level chart rows of C2). Nothing is
/// read back from <see cref="RunXpTable"/> to make an expected value.
/// </summary>
public class RunLevelsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-runlevels-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static Run RunAt(string school, int level, int health, long xp = 0, int gold = 0) =>
        new(5, school, 1, level, xp, health, gold, new Dictionary<string, int>(), null, Array.Empty<string>(), Array.Empty<string>(),
            MapMaker.Make(5, Arcs.For(1)), null, Array.Empty<int>(), Run.CurrentVersion);

    private static MapNode Node(int level, EventKind kind = EventKind.Duel, int id = 3) => new(id, 2, 1, kind, level, Array.Empty<int>());

    /// <summary>A DuelOver step with empty views (the run only reads who won, whether the player fled and how it ended).</summary>
    internal static DuelStep.DuelOver Over(int? winner, bool fled, int rounds = 6)
    {
        var view = new DuelView(1, 0, DuelFormat.PvE, Array.Empty<Seat>(), null, Array.Empty<WizardView>(), Array.Empty<CardView>(), 0, 0);
        return new DuelStep.DuelOver(winner, rounds, fled) { Before = view, After = view };
    }

    private static DuelStep.DuelOver Won => Over(0, false);
    private static DuelStep.DuelOver Lost => Over(1, false);
    private static DuelStep.DuelOver Fled => Over(1, true, 2);   // a flee is reported as the other side winning, with Fled set
    private static DuelStep.DuelOver Draw => Over(null, false, 50);

    // ---- the XP table ----

    [Fact]
    public void XpFor_IsTheChartsXpToNextLevel()
    {
        Assert.Equal(45, RunLevels.XpFor(1));
        Assert.Equal(115, RunLevels.XpFor(2));
        Assert.Equal(205, RunLevels.XpFor(3));
        Assert.Equal(340, RunLevels.XpFor(4));
        Assert.Equal(495, RunLevels.XpFor(5));
        Assert.Equal(44_600, RunLevels.XpFor(50));
        Assert.Equal(1_322_845, RunLevels.XpFor(100));
        Assert.Equal(1_250_000, RunLevels.XpFor(179));
        Assert.Equal(1_250_000, RunLevels.XpFor(180));

        // The chart's own running totals: 45 + 115 + 205 + 340 = 705 through level 4; 150,911,120 through level 180.
        Assert.Equal(705, Enumerable.Range(1, 4).Sum(RunLevels.XpFor));
        Assert.Equal(150_911_120L, Enumerable.Range(1, 180).Sum(RunLevels.XpFor));

        // Control: outside 1 to 180 there is no number.
        Assert.Throws<ArgumentOutOfRangeException>(() => RunLevels.XpFor(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunLevels.XpFor(181));
    }

    // ---- a win ----

    [Fact]
    public void Win_GivesEventPlusEnemyXp()
    {
        // 20 for the event + 10 + 5 for two enemies = 35: below the 45 of level 1, so only Xp moves. Gold: (10 + 1) for each of 2 enemies x 1.2 (P1 note 9) = 26.4 -> 26.
        var run = RunAt("fire", 1, 100);
        var win = RunEvents.AfterDuel(run, Node(1), Won, 20, new long[] { 10, 5 });
        Assert.Equal((1, 35L, 26), (win.Run.Level, win.Run.Xp, win.Run.Gold));
        Assert.True(win.OffersReward);
        Assert.False(win.RunOver);
        Assert.Empty(win.LevelsReached);
        Assert.Equal(3, win.Run.At);
        Assert.Equal(new[] { 3 }, win.Run.Done);
        Assert.Equal(100, win.Run.Health);   // no health given: the run's own stays

        // The same win with more: 30 + 10 + 10 = 50 = 45 for level 1 and 5 over.
        var up = RunEvents.AfterDuel(run, Node(1), Won, 30, new long[] { 10, 10 });
        Assert.Equal((2, 5L), (up.Run.Level, up.Run.Xp));
        Assert.Equal(new[] { 2 }, up.LevelsReached);

        // Control: a flee of the same duel gives none of it.
        var fled = RunEvents.AfterDuel(run, Node(1), Fled, 20, new long[] { 10, 5 });
        Assert.Equal((1, 0L, 0), (fled.Run.Level, fled.Run.Xp, fled.Run.Gold));
        Assert.False(fled.OffersReward);
        // Control: XP already held counts: 40 held + 5 from the event = 45 is exactly level 2 with nothing over.
        var held = RunEvents.AfterDuel(RunAt("fire", 1, 100, xp: 40), Node(1), Won, 5, Array.Empty<long>());
        Assert.Equal((2, 0L, 0), (held.Run.Level, held.Run.Xp, held.Run.Gold));   // no enemies, no gold
    }

    [Fact]
    public void Win_Health_IsWhatWasLeft()
    {
        var run = RunAt("fire", 1, 415);
        Assert.Equal(50, RunEvents.AfterDuel(run, Node(1), Won, 0, new long[] { 1 }, healthLeft: 50).Run.Health);
        Assert.Equal(1, RunEvents.AfterDuel(run, Node(1), Won, 0, new long[] { 1 }, healthLeft: -5).Run.Health);        // never below 1
        Assert.Equal(415, RunEvents.AfterDuel(run, Node(1), Won, 0, new long[] { 1 }, healthLeft: 9999).Run.Health);    // never above the level's maximum
    }

    [Fact]
    public void Gold_PerEnemy_PvPPaysMore_RoundsAwayFromZero()
    {
        // Every win's gold carries the x1.2 multiplier (P1 note 9), rounded half away from zero.
        long[] one = { 1 }, two = { 1, 1 };
        int Gold(EventKind kind, int level, long[] enemies) => RunEvents.AfterDuel(RunAt("fire", 1, 100), Node(level, kind), Won, 0, enemies).Run.Gold;
        Assert.Equal(18, Gold(EventKind.Duel, 5, one));        // (10 + 5) x 1.2 = 18
        Assert.Equal(53, Gold(EventKind.Duel, 12, two));       // (10 + 12) x 2 x 1.2 = 52.8 -> 53
        Assert.Equal(40, Gold(EventKind.PvPDuel, 12, two));    // [E4f] a PvP node pays its pre-U39 count (one at L12), not the list: (10 + 12) x 1 x 1.5 x 1.2 = 39.6 -> 40
        Assert.Equal(198, Gold(EventKind.PvPDuel, 45, one));   // and two at L31+: (10 + 45) x 2 x 1.5 x 1.2 = 198
        Assert.Equal(27, Gold(EventKind.PvPDuel, 5, one));     // 15 x 1.5 x 1.2 = 27
        Assert.Equal(0, Gold(EventKind.Duel, 5, Array.Empty<long>()));   // control: no enemy, no gold
        // Gold adds to what the run held.
        Assert.Equal(118, RunEvents.AfterDuel(RunAt("fire", 1, 100, gold: 100), Node(5), Won, 0, one).Run.Gold);   // 100 + 18
    }

    // ---- a flee ----

    [Fact]
    public void Flee_KeepsHealth_NoXpNoReward()
    {
        var run = RunAt("fire", 2, 300, xp: 10, gold: 7);   // fire level 2: maximum 437
        foreach (var outcome in new[] { Fled, Draw })   // a draw at the round limit is treated like a flee
        {
            // Fled when wounded to 123: the run carries 123, not the 300 it had when the duel began (fleeing is no free heal).
            var step = RunEvents.AfterDuel(run, Node(2), outcome, 999, new long[] { 999 }, healthLeft: 123);
            Assert.Equal((2, 10L, 123, 7), (step.Run.Level, step.Run.Xp, step.Run.Health, step.Run.Gold));
            Assert.NotEqual(run.Health, step.Run.Health);
            Assert.False(step.OffersReward);
            Assert.False(step.RunOver);
            Assert.Empty(step.LevelsReached);
            Assert.Equal(3, step.Run.At);            // the step is finished: the player is on the node, it is done
            Assert.Equal(new[] { 3 }, step.Run.Done);

            // No health given: the run's own stays. Out-of-range health is clamped to [1, maximum 437] like a win.
            Assert.Equal(300, RunEvents.AfterDuel(run, Node(2), outcome, 0, Array.Empty<long>()).Run.Health);
            Assert.Equal(1, RunEvents.AfterDuel(run, Node(2), outcome, 0, Array.Empty<long>(), healthLeft: 0).Run.Health);
            Assert.Equal(437, RunEvents.AfterDuel(run, Node(2), outcome, 0, Array.Empty<long>(), healthLeft: 9999).Run.Health);
        }
        // Control: the same duel won changes XP and gold too (flee gave none); 10 + 2 XP, no level-up, so the health left is the health.
        var win = RunEvents.AfterDuel(run, Node(2), Won, 1, new long[] { 1 }, healthLeft: 123);
        Assert.Equal((12L, 123, 21), (win.Run.Xp, win.Run.Health, win.Run.Gold));   // gold 7 held + round((10 + 2) x 1.2) = 7 + 14 = 21
        // A node that is already in Done is not listed twice.
        var again = RunEvents.AfterDuel(Stepped(run), Node(2), Fled, 0, Array.Empty<long>());
        Assert.Equal(new[] { 3 }, again.Run.Done);
        static Run Stepped(Run r) => r with { Done = new[] { 3 }, At = 3 };
    }

    /// <summary>[N-q16, user 2026-12-18] A boss that was fled (or not beaten at the round limit) is not beaten: it stays on the map as the next fight, and the wounds stay. CONTROL: a won one clears the floor.</summary>
    [Fact]
    public void Flee_OfTheBoss_LeavesItOnTheMap()
    {
        var run = Runs.New(11, "fire", 1) with { Level = 45, Health = 900 };
        while (Runs.NextNodes(run)[0].Kind != EventKind.Boss) run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
        var boss = Runs.NextNodes(run)[0];
        foreach (var outcome in new[] { Fled, Draw })
        {
            var step = RunEvents.AfterDuel(run, boss, outcome, 999, new long[] { 999 }, healthLeft: 123);
            Assert.Equal((false, false, false), (step.RunOver, step.OffersReward, step.Won));
            Assert.Equal((run.At, 123, run.Xp, run.Gold), (step.Run.At, step.Run.Health, step.Run.Xp, step.Run.Gold));
            Assert.Equal(run.Done, step.Run.Done);
            Assert.False(Runs.IsFloorCleared(step.Run));
            Assert.Equal(boss.Id, Assert.Single(Runs.NextNodes(step.Run)).Id);
        }
        Assert.True(Runs.IsFloorCleared(RunEvents.AfterDuel(run, boss, Won, 999, new long[] { 999 }, healthLeft: 123).Run));
        Assert.Contains("boss stays", RunEvents.FleeWords(boss));
        Assert.DoesNotContain("boss", RunEvents.FleeWords(Node(2)));
    }

    // ---- many levels ----

    [Fact]
    public void Win_ManyLevels_KeepsShare_CapsAt180()
    {
        // One level, a half that rounds away from zero: storm 200 of 400 at level 1 -> 200 x 417 / 400 = 208.5 -> 209 (rounding to even would say 208).
        var half = RunLevels.Gain(RunAt("storm", 1, 200), 45);
        Assert.Equal((2, 0L, 209), (half.Run.Level, half.Run.Xp, half.Run.Health));
        Assert.Equal(new[] { 2 }, half.LevelsReached);

        // Several levels, each keeping the share: 400 XP from level 1 = 45 (level 2, 355 left) + 115 (level 3, 240) + 205 (level 4, 35) and 340 is
        // more than 35. Fire health 208 of 415 -> 208 x 437 / 415 = 219.03 -> 219 -> 219 x 459 / 437 = 230.03 -> 230 -> 230 x 481 / 459 = 241.02 -> 241.
        var many = RunLevels.Gain(RunAt("fire", 1, 208), 400);
        Assert.Equal((4, 35L, 241), (many.Run.Level, many.Run.Xp, many.Run.Health));
        Assert.Equal(new[] { 2, 3, 4 }, many.LevelsReached);

        // Control: a win through AfterDuel does the same (400 = event 100 + enemies 150 + 150).
        var viaWin = RunEvents.AfterDuel(RunAt("fire", 1, 208), Node(1), Won, 100, new long[] { 150, 150 });
        Assert.Equal((4, 35L, 241), (viaWin.Run.Level, viaWin.Run.Xp, viaWin.Run.Health));
        Assert.Equal(new[] { 2, 3, 4 }, viaWin.LevelsReached);

        // Full health stays full all the way to 180; the cap keeps the extra XP: 200,000,000 - 149,661,120 (the XP to finish level 179) = 50,338,880.
        var all = RunLevels.Gain(RunAt("fire", 1, 415), 200_000_000);
        Assert.Equal(180, all.Run.Level);
        Assert.Equal(50_338_880L, all.Run.Xp);
        Assert.Equal(Enumerable.Range(2, 179), all.LevelsReached);
        Assert.Equal(WizardLevels.Exact("fire", 180).Health, all.Run.Health);

        // At 179 with 1,250,007 more than it takes: level 180 and the 1,250,007 are kept, no level 181.
        var top = RunLevels.Gain(RunAt("fire", 179, 100), 2_500_007);
        Assert.Equal((180, 1_250_007L), (top.Run.Level, top.Run.Xp));
        Assert.Equal(new[] { 180 }, top.LevelsReached);
        // Already at 180: nothing to reach, the XP still adds up.
        var more = RunLevels.Gain(top.Run, 10);
        Assert.Equal((180, 1_250_017L), (more.Run.Level, more.Run.Xp));
        Assert.Empty(more.LevelsReached);

        // Control: just short of a level does not go up.
        var short1 = RunLevels.Gain(RunAt("fire", 1, 415), 44);
        Assert.Equal((1, 44L, 415), (short1.Run.Level, short1.Run.Xp, short1.Run.Health));
        Assert.Empty(short1.LevelsReached);
    }

    // ---- a loss ----

    [Fact]
    public void Loss_EndsRun_DeletesSave()
    {
        var store = new RunStore(_folder);
        var run = RunAt("fire", 1, 100);
        Assert.True(store.Save("Tester", run));
        Assert.True(store.TryLoad("Tester", out _, out _));

        var step = RunEvents.AfterDuel(run, Node(1), Lost, 999, new long[] { 999 }, healthLeft: 5);
        Assert.True(step.RunOver);
        Assert.False(step.OffersReward);
        Assert.Same(run, step.Run);   // nothing gained, nothing changed
        Assert.True(store.Exists("Tester"));   // the step itself does not touch the file: the caller deletes it

        Assert.True(store.Delete("Tester"));
        Assert.False(store.Exists("Tester"));
        Assert.False(store.TryLoad("Tester", out var loaded, out var problem));
        Assert.Null(loaded);
        Assert.Null(problem);   // no save at all is not a problem
        Assert.True(store.Delete("Tester"));   // deleting what is not there is fine

        // Control: a win does not end the run.
        Assert.False(RunEvents.AfterDuel(run, Node(1), Won, 1, new long[] { 1 }).RunOver);
    }
}
