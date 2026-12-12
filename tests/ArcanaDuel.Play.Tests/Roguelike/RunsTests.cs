using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>The new-run factory and the small rules the run screens ask for (C5). Expected numbers are worked by hand from the level chart
/// (WizardLevelsTable: fire 415 at level 1, 1493 at 50, 2720 at 100, 3245 at 130, 4303 at 170; ice 500 at 1, 3569 at 100) and from Arcs.</summary>
public class RunsTests
{
    [Fact]
    public void NewRun_Floor1_IsLevel1_FullHealth_EmptyHanded_WithAFifteenRowMapAndBoss()
    {
        var run = Runs.New(42, "fire", 1);
        Assert.Equal((1, 1, 415, 0L), (run.Arc, run.Level, run.Health, run.Xp));
        Assert.Equal(Runs.StartGold, run.Gold);
        Assert.Equal(0, Runs.StartGold);                        // [ours] ruling CW
        Assert.Equal("fire", run.School);
        Assert.Equal(42, run.Seed);
        Assert.Empty(run.Collection);
        Assert.Null(run.Deck);
        Assert.Empty(run.GearWorn);
        Assert.Empty(run.GearBag);
        Assert.Null(run.At);
        Assert.Empty(run.Done);
        Assert.Equal(Run.CurrentVersion, run.Version);
        Assert.Equal(1, run.Map.Arc);
        for (int row = 1; row <= 15; row++) Assert.Contains(run.Map.Nodes, n => n.Row == row);
        Assert.Single(run.Map.Nodes, n => n.Row == 16);
        Assert.Equal(EventKind.Boss, run.Map.Nodes.Single(n => n.Row == 16).Kind);
        Assert.Equal(16, run.Map.Nodes.Max(n => n.Row));
    }

    [Theory]
    [InlineData("fire", 2, 50, 1493)]
    [InlineData("fire", 3, 100, 2720)]
    [InlineData("ice", 3, 100, 3569)]
    [InlineData("fire", 4, 130, 3245)]
    [InlineData("fire", 5, 170, 4303)]
    public void NewRun_LaterFloors_StartAtTheFloorsLevel_WithFullHealth(string school, int floor, int level, int health)
    {
        var run = Runs.New(7, school, floor);
        Assert.Equal((floor, level, health), (run.Arc, run.Level, run.Health));
        Assert.Equal(floor, run.Map.Arc);
        // The map is the one the same seed gives for that floor.
        var same = MapMaker.Make(7, Arcs.All[floor - 1]);
        Assert.Equal(same.Nodes.Select(n => (n.Id, n.Row, n.Column, n.Kind, n.Level)), run.Map.Nodes.Select(n => (n.Id, n.Row, n.Column, n.Kind, n.Level)));
    }

    [Fact]
    public void NewRun_RejectsAFloorOutOfRange_AndAnUnknownSchool()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Runs.New(1, "fire", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Runs.New(1, "fire", 6));
        Assert.Throws<ArgumentException>(() => Runs.New(1, "sun", 1));
        Assert.Equal(1, Runs.New(1, "fire", 1).Level);          // control: the same call with good values builds
    }

    [Fact]
    public void NextNodes_AtTheStart_AreTheFirstRow_ThenWhatTheNodeLeadsTo_AndNothingAfterTheBoss()
    {
        var run = Runs.New(5, "storm", 1);
        var first = Runs.NextNodes(run);
        Assert.Equal(4, first.Count);                               // four paths start in four different columns
        Assert.All(first, n => Assert.Equal(1, n.Row));
        Assert.Equal(run.Map.Nodes.Where(n => n.Row == 1).Select(n => n.Id), first.Select(n => n.Id));

        var on = first[0];
        var after = Runs.NextNodes(run with { At = on.Id, Done = new[] { on.Id } });
        Assert.Equal(on.Next.OrderBy(i => i), after.Select(n => n.Id).OrderBy(i => i));
        Assert.All(after, n => Assert.Equal(2, n.Row));
        // CONTROL: a row 2 node the first one does not lead to is NOT next.
        var other = run.Map.Nodes.Where(n => n.Row == 2 && !on.Next.Contains(n.Id)).ToArray();
        if (other.Length > 0) Assert.DoesNotContain(after, n => n.Id == other[0].Id);
        // And a first row node is not next once the player is past it.
        Assert.DoesNotContain(after, n => n.Row == 1);

        var boss = run.Map.Nodes.Single(n => n.Row == 16);
        Assert.Empty(Runs.NextNodes(run with { At = boss.Id, Done = new[] { boss.Id } }));
    }

    [Fact]
    public void IsFloorCleared_OnlyWhenTheBossIsDone()
    {
        var run = Runs.New(5, "storm", 1);
        var boss = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        Assert.False(Runs.IsFloorCleared(run));
        Assert.False(Runs.IsFloorCleared(run with { Done = run.Map.Nodes.Where(n => n.Row < 16).Select(n => n.Id).ToArray() }));    // control
        Assert.True(Runs.IsFloorCleared(run with { At = boss.Id, Done = new[] { boss.Id } }));
    }

    [Fact]
    public void WithCards_AddsOneCopyEach_OnTopOfWhatIsOwned()
    {
        var run = Fx.RunOf("storm", 5) with { Collection = new Dictionary<string, int> { ["storm.a"] = 1 } };
        var more = Runs.WithCards(run, new[] { Fx.Pack.Spell("storm.a"), Fx.Pack.Spell("storm.b"), Fx.Pack.Spell("storm.b") });
        Assert.Equal(2, more.Collection["storm.a"]);
        Assert.Equal(2, more.Collection["storm.b"]);
        Assert.Equal(1, run.Collection["storm.a"]);               // the old run is as it was
        Assert.Single(Runs.WithCards(run, Array.Empty<Spell>()).Collection);   // none given: nothing changes
    }

    [Fact]
    public void WithDeck_OnlyOfTheRunsSchool_AndFreeCopiesExcludeTheDeck()
    {
        var run = Fx.RunOf("storm", 5) with { Collection = new Dictionary<string, int> { ["storm.a"] = 3, ["storm.b"] = 1 } };
        var deck = new Deck("d", "Mine", "storm", new[] { new DeckCard("storm.a", 2) });
        var withDeck = Runs.WithDeck(run, deck);
        Assert.Same(deck, withDeck.Deck);
        Assert.Throws<ArgumentException>(() => Runs.WithDeck(run, deck with { School = "fire" }));
        Assert.Equal(1, Runs.FreeCopies(withDeck, "storm.a"));      // 3 owned, 2 in the deck
        Assert.Equal(3, Runs.FreeCopies(run, "storm.a"));           // control: no deck, all three are free
        Assert.Equal(1, Runs.FreeCopies(withDeck, "storm.b"));
        Assert.Equal(0, Runs.FreeCopies(withDeck, "storm.zzz"));
    }

    [Fact]
    public void Rewards_AWinOffersOnePickOrPack_AndEachLevelReachedOnePick()
    {
        var run = Fx.RunOf("storm", 12);
        var node = Fx.Node(12);
        var win = new StepResult(run, RunOver: false, OffersReward: true) { LevelsReached = new[] { 11, 12 } };
        var offers = RunRewards.For(node, win, Fx.Pack);
        Assert.Equal(3, offers.Count);
        Assert.Null(offers[0].ForLevel);
        Assert.Equal(new int?[] { 11, 12 }, offers.Skip(1).Select(o => o.ForLevel));
        Assert.All(offers.Skip(1), o => Assert.False(o.IsPack));
        Assert.All(offers, o => Assert.All(o.Cards, c => Assert.True(c.Level <= 12)));
        Assert.Equal(offers.Select(o => o.Cards.Select(c => c.Id).ToArray()), RunRewards.For(node, win, Fx.Pack).Select(o => o.Cards.Select(c => c.Id).ToArray()));   // a reload offers the same
        // CONTROL: no win and no level: nothing to show; a flee gives nothing.
        Assert.Empty(RunRewards.For(node, new StepResult(run, false, false), Fx.Pack));
        // Below level 10 there is no pack, so a win is a pick of up to 3.
        var low = RunRewards.For(Fx.Node(3), new StepResult(Fx.RunOf("storm", 3), false, true), Fx.Pack);
        Assert.False(low[0].IsPack);
        Assert.Equal(3, low[0].Cards.Count);
    }

    [Fact]
    public void XpSeams_GiveOneNumberPerEnemy_SoGoldIsPaidForEach()
    {
        var duel = RunDuels.Duel(Fx.RunOf("storm", 20), Fx.Node(20), Fx.Pack);
        int n = duel.Plan.SideB.Count;                              // level 20 is the mid band (E1/U12): one OR two, seeded
        Assert.Equal(n, Runs.EnemyXp(Fx.Pack, duel).Count);         // one XP number per enemy, whatever the count
        var step = RunEvents.AfterDuel(Fx.RunOf("storm", 20), Fx.Node(20), RunLevelsTests.Over(0, false), Runs.EventXp(Fx.Node(20)), Runs.EnemyXp(Fx.Pack, duel));
        Assert.Equal((int)Math.Round((10 + 20) * n * RunEvents.GoldMultiplier, MidpointRounding.AwayFromZero), step.Run.Gold);   // (10+20) x enemies x 1.2, paid for each
    }
}
