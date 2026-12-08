using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>Task 6 of C4, the question mark (spec 5.6). Counts over thousands of rolls are of fixed seeds, so they never change from run to run.</summary>
public class MysteryTests
{
    /// <summary>Outcomes of many question marks: the node ids and run seeds both vary.</summary>
    private static IEnumerable<MysteryOutcome> Rolls(int level = 50, int count = 20000) =>
        Enumerable.Range(0, count).Select(i => Mystery.Roll(Fx.RunOf("storm", level, seed: i / 40), Fx.Node(level, EventKind.Mystery, i % 40)));

    [Fact]
    public void Mystery_NeverBossOrDungeon()
    {
        var rolls = Rolls().ToArray();
        var events = rolls.Where(r => r.Kind == MysteryKind.Event).Select(r => r.Event).ToArray();
        Assert.All(events, e => Assert.NotNull(e));
        Assert.DoesNotContain(EventKind.Boss, events);
        Assert.DoesNotContain(EventKind.Dungeon, events);
        Assert.DoesNotContain(EventKind.Mystery, events);   // "any OTHER event"
        // Not vacuous: every event that is allowed does come up, and so does every kind of outcome.
        Assert.Equal(new[] { EventKind.Duel, EventKind.PvPDuel, EventKind.Bazaar, EventKind.Campfire, EventKind.Treasure }.Order(), events.Select(e => e!.Value).Distinct().Order());
        Assert.Equal(Enum.GetValues<MysteryKind>().Length, rolls.Select(r => r.Kind).Distinct().Count());
        // Only an Event outcome has an event; the other outcomes carry theirs and nothing of the others.
        Assert.All(rolls.Where(r => r.Kind != MysteryKind.Event), r => Assert.Null(r.Event));
        // CONTROL: the map does hold dungeons (a node of this kind is real), so the draw leaving them out is the rule at work.
        Assert.Contains(Enumerable.Range(1, 200).SelectMany(seed => MapMaker.Make(seed, Arcs.For(1)).Nodes), n => n.Kind == EventKind.Dungeon);
    }

    [Fact]
    public void Mystery_TeamSizes_2v2CommonestAnd4v4Rarest()
    {
        var teams = Rolls().Where(r => r.Kind == MysteryKind.Team).Select(r => r.TeamSize).ToArray();
        Assert.True(teams.Length > 2000);   // 15% of 20000 = 3000
        Assert.All(teams, n => Assert.InRange(n, 2, 4));
        int two = teams.Count(n => n == 2), three = teams.Count(n => n == 3), four = teams.Count(n => n == 4);
        Assert.True(two > three && three > four && four > 0, $"2v2 {two}, 3v3 {three}, 4v4 {four}");
        // The weights are 60 : 30 : 10 of about 3000 teams, so about 1800, 900 and 300.
        Assert.InRange(two, 1500, 2100);
        Assert.InRange(four, 200, 420);
        // The other outcomes carry no team.
        Assert.All(Rolls(count: 3000).Where(r => r.Kind != MysteryKind.Team), r => Assert.Equal(0, r.TeamSize));
    }

    [Fact]
    public void Mystery_PvPWizard_LevelWithinFive()
    {
        foreach (int level in new[] { 1, 3, 50, 178, 180 })
        {
            var wizards = Rolls(level, 8000).Where(r => r.Kind == MysteryKind.PvP).Select(r => r.WizardLevel).ToArray();
            Assert.True(wizards.Length > 500);
            Assert.All(wizards, w => Assert.InRange(w, Math.Max(1, level - 5), Math.Min(180, level + 5)));
            Assert.All(wizards, w => Assert.InRange(w, 1, 180));
        }
        // All eleven levels from 45 to 55 turn up for a level 50 wizard, and so the level is not always the player's own.
        var fifty = Rolls(50, 8000).Where(r => r.Kind == MysteryKind.PvP).Select(r => r.WizardLevel).Distinct().Order().ToArray();
        Assert.Equal(Enumerable.Range(45, 11), fifty);
        // At the bottom the spread stays above level 1: 1 to 6 for a level 1 wizard (CONTROL: not 1 to 11, and not -4 to 6).
        var one = Rolls(1, 8000).Where(r => r.Kind == MysteryKind.PvP).Select(r => r.WizardLevel).Distinct().Order().ToArray();
        Assert.Equal(1, one.Min());
        Assert.Equal(6, one.Max());
    }

    [Fact]
    public void Mystery_OtherOutcomes_HaveTheirFields()
    {
        var rolls = Rolls().ToArray();
        var ambush = rolls.Where(r => r.Kind == MysteryKind.Ambush).Select(r => r.Enemies).ToArray();
        Assert.Equal(new[] { 3, 4 }, ambush.Distinct().Order());   // 1v3 and 1v4
        Assert.True(ambush.Count(n => n == 3) > ambush.Count(n => n == 4));
        Assert.True(rolls.Where(r => r.Kind == MysteryKind.Story).Select(r => r.StorySeed).Distinct().Count() > 1000);   // each story roll has its own seed
        Assert.All(rolls.Where(r => r.Kind == MysteryKind.Miniboss), r => Assert.Equal((0, 0, 0, 0), (r.TeamSize, r.Enemies, r.WizardLevel, r.StorySeed)));
    }

    [Fact]
    public void Mystery_SameRunAndNode_SameOutcome()
    {
        var node = Fx.Node(40, EventKind.Mystery, 12);
        var a = Mystery.Roll(Fx.RunOf("storm", 40), node);
        Assert.Equal(a, Mystery.Roll(Fx.RunOf("storm", 40), node));
        // CONTROL: another node or another run seed is another roll (over 40 of them there is more than one outcome).
        Assert.True(Enumerable.Range(0, 40).Select(id => Mystery.Roll(Fx.RunOf("storm", 40), Fx.Node(40, EventKind.Mystery, id))).Distinct().Count() > 1);
        Assert.True(Enumerable.Range(0, 40).Select(seed => Mystery.Roll(Fx.RunOf("storm", 40, seed: seed), node)).Distinct().Count() > 1);
    }
}
