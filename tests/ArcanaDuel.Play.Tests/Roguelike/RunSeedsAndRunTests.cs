using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

public class RunSeedsAndRunTests
{
    // Pinned values computed OUTSIDE the C# code (an independent FNV-1a in Python over the little-endian bytes of
    // runSeed, arc, nodeId and then the UTF-8 bytes of the purpose). Because they are fixed numbers, a version that used
    // string.GetHashCode() (different every process) could not pass them, on this run or the next.
    [Theory]
    [InlineData(0, 0, 0, "", -499359051)]
    [InlineData(12345, 2, 7, "reward", -1102394106)]
    [InlineData(-1, 1, 0, "map", -1793221466)]
    public void RunSeeds_AreFixedNumbers(int runSeed, int arc, int node, string purpose, int expected) =>
        Assert.Equal(expected, RunSeeds.For(runSeed, arc, node, purpose));

    [Fact]
    public void RunSeeds_SameInputsSameSeed_AndEveryInputMatters()
    {
        Assert.Equal(RunSeeds.For(12345, 2, 7, "reward"), RunSeeds.For(12345, 2, 7, "reward"));
        // Control: change each input by one step and the seed changes (pinned: -1102394106 is the base).
        Assert.Equal(-1639277914, RunSeeds.For(12345, 2, 7, "rewarD"));
        Assert.Equal(-1237151447, RunSeeds.For(12345, 2, 8, "reward"));
        Assert.Equal(-1950039057, RunSeeds.For(12345, 3, 7, "reward"));
        Assert.Equal(-1532188619, RunSeeds.For(12346, 2, 7, "reward"));
    }

    [Fact]
    public void Run_CanBeBuilt_WithNoMana_AndGearEmpty()
    {
        var map = MapMaker.Make(5, Arcs.For(1));
        var run = new Run(
            Seed: 5, School: "fire", Arc: 1, Level: 1, Xp: 0, Health: 100, Gold: 0,
            Collection: new Dictionary<string, int> { ["fire.ember"] = 2 },
            Deck: null, GearWorn: Array.Empty<string>(), GearBag: Array.Empty<string>(),
            Map: map, At: null, Done: Array.Empty<int>(), Version: Run.CurrentVersion);

        Assert.Equal(1, Run.CurrentVersion);
        Assert.Equal(Run.CurrentVersion, run.Version);
        Assert.Equal("fire", run.School);
        Assert.Equal(2, run.Collection["fire.ember"]);
        Assert.Null(run.Deck);
        Assert.Null(run.At);
        Assert.Empty(run.GearWorn);
        Assert.Empty(run.GearBag);
        Assert.Same(map, run.Map);

        // Control: a run is a value; changing a copy leaves the first as it was.
        var moved = run with { At = 3, Done = new[] { 0 } };
        Assert.Equal(3, moved.At);
        Assert.Null(run.At);
        Assert.Empty(run.Done);

        // No mana anywhere on the run (a ruling): the record has no member with that name.
        Assert.DoesNotContain(typeof(Run).GetProperties(), p => p.Name.Contains("Mana", StringComparison.OrdinalIgnoreCase));
    }
}
