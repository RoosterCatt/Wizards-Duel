using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[user 2026-12-18] After a floor's boss the run goes on to the next floor with the same wizard.</summary>
public class NextFloorTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private static Run Cleared(int floor)
    {
        var run = Runs.New(77, "ice", floor, Pack);
        return run with
        {
            Level = 60, Xp = 12, Health = 3, Gold = 90, Collection = new Dictionary<string, int> { ["fire.fire-cat"] = 2 }, Score = new PlayerScore(Fights: 9), Stashed = 25,
            StartGear = "gear.x", FightTries = new Dictionary<int, int> { [1] = 2 }, At = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss).Id, Done = run.Map.Nodes.Select(n => n.Id).ToArray(),
        };
    }

    [Fact]
    public void The_wizard_keeps_everything_and_stands_healed_at_the_start_of_the_next_map()
    {
        var before = Cleared(1);
        var next = Runs.NextFloor(before)!;
        Assert.Equal((2, 60, 12L, 90, "ice", 77), (next.Arc, next.Level, next.Xp, next.Gold, next.School, next.Seed));
        Assert.Same(before.Collection, next.Collection);
        Assert.Same(before.Deck, next.Deck);
        Assert.Same(before.GearWorn, next.GearWorn);
        Assert.Equal("gear.x", next.StartGear);
        Assert.Equal(WizardLevels.Exact("ice", 60).Health + before.GearHealth, next.Health);
        // The map is the one a run of this seed on floor 2 has, with nothing done on it.
        Assert.Equal(Runs.New(77, "ice", 2).Map.Nodes.Select(n => (n.Id, n.Row, n.Kind, n.Level)), next.Map.Nodes.Select(n => (n.Id, n.Row, n.Kind, n.Level)));
        Assert.Null(next.At);
        Assert.Empty(next.Done);
        Assert.Empty(next.FightTries);
        Assert.All(Runs.NextNodes(next), n => Assert.Equal(1, n.Row));
        // What floor 1 has paid is not paid again.
        Assert.Equal((0, 0, 1), (next.Score.Total, next.Stashed, next.FloorsBefore));
    }

    [Fact]
    public void There_is_no_next_floor_before_the_boss_falls_or_after_the_last()
    {
        Assert.Null(Runs.NextFloor(Runs.New(77, "ice", 1, Pack)));
        Assert.Null(Runs.NextFloor(Cleared(5)));
        Assert.All(new[] { 1, 2, 3, 4 }, floor => Assert.Equal(floor + 1, Runs.NextFloor(Cleared(floor))!.Arc));       // control
    }

    [Fact]
    public void A_run_is_between_floors_until_it_begins_the_next_one()
    {
        var next = Runs.NextFloor(Cleared(1))!;
        Assert.True(Runs.IsBetweenFloors(next));
        Assert.False(Runs.IsBetweenFloors(Runs.New(77, "ice", 2, Pack)));                     // a run started there is a run of its own
        var first = Runs.NextNodes(next)[0];
        Assert.False(Runs.IsBetweenFloors(Runs.CountFightTry(next, first)));                  // a fight was begun
        Assert.False(Runs.IsBetweenFloors(RunEvents.Finished(next, first)));
    }

    [Fact]
    public void It_is_saved_and_loaded_and_its_first_fights_can_be_played()
    {
        string folder = Path.Combine(Path.GetTempPath(), "next-floor-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RunStore(folder);
            var next = Runs.NextFloor(Cleared(1))!;
            Assert.True(store.Save("Ann", next));
            Assert.True(store.TryLoad("Ann", out var back, out _));
            Assert.Equal((2, 1, next.Health), (back!.Arc, back.FloorsBefore, back.Health));
            // Every room of the next floor can be planned for this wizard (a fight is built for each of the first rooms that has one).
            Assert.All(Runs.NextNodes(back).Where(n => n.Kind == EventKind.Duel), n => Assert.NotEmpty(RunDuels.Duel(back, n, Pack).Plan.SideB));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
