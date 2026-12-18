using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Tests.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>Item 14, the Roguelike stats: what a finished run writes down (<see cref="RunRecord.Of"/>) and what the Stats page adds up (<see cref="RunHistoryStats"/>).
/// Pure, no files.</summary>
public sealed class RunHistoryTests
{
    private static RunRecord R(string school, int arc, int level, bool cleared) => new() { School = school, Arc = arc, Level = level, Cleared = cleared };

    [Fact]
    public void No_runs_is_all_zero_and_null_is_the_same()
    {
        foreach (var s in new[] { RunHistoryStats.Of(Array.Empty<RunRecord>()), RunHistoryStats.Of(null) })
        {
            Assert.Equal((0, 0, 0, 0), (s.Runs, s.Cleared, s.BestFloor, s.BestLevel));
            Assert.Empty(s.Schools);
        }
    }

    [Fact]
    public void Runs_cleared_best_floor_best_level_and_each_school_are_counted()
    {
        var s = RunHistoryStats.Of(new[]
        {
            R("fire", 1, 30, true), R("ice", 2, 61, false), R("fire", 1, 12, false), R("storm", 3, 40, true), R("ice", 1, 55, true), R("fire", 2, 70, true),
        });
        Assert.Equal((6, 4, 3, 70), (s.Runs, s.Cleared, s.BestFloor, s.BestLevel));
        // Most played first, then by name; each line: runs, cleared.
        Assert.Equal(new[] { ("fire", 3, 2), ("ice", 2, 1), ("storm", 1, 1) }, s.Schools.Select(x => (x.School, x.Runs, x.Cleared)));

        // CONTROLS: a lost run counts as a run but not as a clear; a best level does not come from the order; two schools with the same count go by name.
        var lost = RunHistoryStats.Of(new[] { R("life", 4, 90, false) });
        Assert.Equal((1, 0, 4, 90), (lost.Runs, lost.Cleared, lost.BestFloor, lost.BestLevel));
        var reversed = RunHistoryStats.Of(new[] { R("fire", 2, 70, true), R("ice", 1, 55, true), R("fire", 1, 30, true) });
        Assert.Equal(70, reversed.BestLevel);
        Assert.Equal(new[] { "ice", "storm" }, RunHistoryStats.Of(new[] { R("storm", 1, 1, false), R("ice", 1, 1, false) }).Schools.Select(x => x.School));
        Assert.Single(RunHistoryStats.Of(new[] { R("Fire", 1, 1, false), R("fire", 1, 1, false) }).Schools);      // a school's case makes no difference
    }

    [Fact]
    public void A_record_of_a_run_that_ends_keeps_where_it_got_to()
    {
        var fresh = Fx.RunOf("storm", 33, seed: 5, gold: 410, arc: 2);
        var none = RunRecord.Of(fresh, cleared: false, new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc));
        Assert.Equal(("storm", 2, 0, 0, 33, 410, false), (none.School, none.Arc, none.RowsDone, none.NodesDone, none.Level, none.Gold, none.Cleared));
        Assert.Equal(new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc), none.WhenUtc);                    // control: nothing finished is row 0, no nodes

        var three = fresh with { Done = fresh.Map.Nodes.Where(n => n.Row <= 3).Select(n => n.Id).ToArray() };
        var mid = RunRecord.Of(three, cleared: false, DateTime.UtcNow);
        Assert.Equal((3, three.Done.Count), (mid.RowsDone, mid.NodesDone));
        Assert.True(mid.NodesDone >= 3);

        var boss = fresh.Map.Nodes.Single(n => n.Row == 16);
        var won = RunRecord.Of(fresh with { Done = fresh.Map.Nodes.Select(n => n.Id).ToArray() }, cleared: true, DateTime.UtcNow);
        Assert.Equal((16, fresh.Map.Nodes.Count, true), (won.RowsDone, won.NodesDone, won.Cleared));
        Assert.Equal(16, boss.Row);
    }
}
