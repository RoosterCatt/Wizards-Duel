using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play;

/// <summary>
/// One finished roguelike run of one player (user item 14, the Roguelike panel of the Stats page): written when the run ends, won, lost or ended from the
/// backpack (<see cref="Of"/>). A run is one floor (<see cref="Run.Arc"/>), so the floor it started on is also the floor it reached. Runs with others write the same record (user 2026-12-21).
/// Only counted by <see cref="RunHistoryStats"/>: no duel, badge or duel statistic looks at it.
/// </summary>
public sealed record RunRecord
{
    public DateTime WhenUtc { get; init; }
    public string School { get; init; } = "";
    /// <summary>The floor (1 to 5) the run was played on: where it started and the floor it reached.</summary>
    public int Arc { get; init; }
    /// <summary>The furthest map row with a finished node (0 = none yet; the boss is row 16).</summary>
    public int RowsDone { get; init; }
    /// <summary>How many nodes were finished.</summary>
    public int NodesDone { get; init; }
    /// <summary>The wizard's level at the end.</summary>
    public int Level { get; init; }
    /// <summary>The gold in the purse at the end.</summary>
    public int Gold { get; init; }
    /// <summary>The floor's boss was beaten. False for a lost run and for one ended from the backpack.</summary>
    public bool Cleared { get; init; }
    /// <summary>[items 10 and 11] The points this run paid: its score x <see cref="RunBank.PointsPerScore"/>.</summary>
    public int Points { get; init; }
    /// <summary>[items 10 and 11] The gold this run put in the stash.</summary>
    public int Stashed { get; init; }
    /// <summary>The run's seed: says whether a run has been paid already. null = a run from before the points.</summary>
    public int? Seed { get; init; }
    /// <summary>[task 5.5] The run was played with "Boss cheats" off (<see cref="Run.CheatsOff"/>): it earns no badge. false = a run of before.</summary>
    public bool CheatsOff { get; init; }
    /// <summary>[user 2026-12-29] Played with everything unlocked (<see cref="Unlocks"/>): it paid nothing and is not in the stats.</summary>
    public bool AllOpen { get; init; }

    /// <summary>What a later version of the game saved here.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? FromLater { get; init; }

    /// <summary>The record of a run that ends now, as it stands.</summary>
    public static RunRecord Of(Run run, bool cleared, DateTime whenUtc)
    {
        ArgumentNullException.ThrowIfNull(run);
        var done = run.Map.Nodes.Where(n => run.Done.Contains(n.Id)).ToArray();
        return new RunRecord
        {
            WhenUtc = whenUtc,
            School = run.School,
            Arc = run.Arc,
            RowsDone = done.Length == 0 ? 0 : done.Max(n => n.Row),
            NodesDone = run.Done.Count,
            Level = run.Level,
            Gold = run.Gold,
            Cleared = cleared,
            Points = run.Score.Total * RunBank.PointsPerScore,
            Stashed = run.Stashed,
            Seed = run.Seed,
            CheatsOff = run.CheatsOff,
        };
    }
}

/// <summary>One school's line of <see cref="RunHistoryStats"/>.</summary>
public sealed record SchoolRuns(string School, int Runs, int Cleared);

/// <summary>What the Roguelike panel of the Stats page says, counted from <see cref="Player.Runs"/>. Pure: the same runs always give the same numbers.
/// A run writes one record a floor and counts as ONE run (user 2026-12-25), cleared when the last floor it played was.</summary>
public sealed record RunHistoryStats(int Runs, int Cleared, int BestFloor, int BestLevel, IReadOnlyList<SchoolRuns> Schools)
{
    /// <summary>The numbers of these runs (null = none). Schools are listed most played first, then by name.</summary>
    public static RunHistoryStats Of(IEnumerable<RunRecord>? runs)
    {
        var all = (runs ?? Array.Empty<RunRecord>()).Where(r => r is { AllOpen: false }).ToArray();
        var whole = Whole(all);
        return new RunHistoryStats(
            whole.Count,
            whole.Count(r => r.Cleared),
            all.Length == 0 ? 0 : all.Max(r => r.Arc),
            all.Length == 0 ? 0 : all.Max(r => r.Level),
            whole.GroupBy(r => r.School, StringComparer.OrdinalIgnoreCase)
                .Select(g => new SchoolRuns(g.Key, g.Count(), g.Count(r => r.Cleared)))
                .OrderByDescending(s => s.Runs).ThenBy(s => s.School, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    /// <summary>The last floor's record of every run, oldest first. A record goes on from an earlier one of the same seed and school that cleared the floor before it (<see cref="Runs.NextFloor"/>);
    /// one from before the seed was kept is a run of its own.</summary>
    private static List<RunRecord> Whole(IEnumerable<RunRecord> floors)
    {
        var runs = new List<RunRecord>();
        foreach (var floor in floors)
        {
            int before = floor.Seed is null ? -1 : runs.FindLastIndex(r => r.Cleared && r.Seed == floor.Seed && r.Arc == floor.Arc - 1 && string.Equals(r.School, floor.School, StringComparison.OrdinalIgnoreCase));
            if (before < 0) runs.Add(floor);
            else runs[before] = floor;
        }
        return runs;
    }
}
