using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>What a player takes into a new solo run: upgrades bought with points, and gold out of the stash.</summary>
public sealed record RunUpgrades(bool Gear = false, bool Cards = false, int Gold = 0)
{
    /// <summary>The points the upgrades cost. The gold is the player's own and costs none.</summary>
    public int Points => (Gear ? RunBank.GearPrice : 0) + (Cards ? RunBank.CardsPrice : 0);
    public bool IsNothing => !Gear && !Cards && Gold == 0;
}

/// <summary>
/// [user 2026-12-18, items 10 and 11] What carries over between SOLO runs. Points come from a run's score (<see cref="RunContest.ScoreStep(PlayerScore, EventKind, bool)"/>, the competitive
/// rule) and buy upgrades of the next run; the stash carries gold and nothing else. Both stay on the run (<see cref="Run.Score"/>, <see cref="Run.Stashed"/>) until it ends, and reach the player's
/// file in one write with the run's record (<see cref="PlayerStore.Add(Player, RunRecord, out bool)"/>), so a game closed half way neither loses nor copies anything. Online runs use none of it.
/// </summary>
public static class RunBank
{
    /// <summary>[user] Points paid for each point of a run's score.</summary>
    public const int PointsPerScore = 5;
    /// <summary>[user] What the upgrades cost, in points; each at most once a run.</summary>
    public const int GearPrice = 100, CardsPrice = 100;
    /// <summary>[user] The most stash gold a run may start with, for each floor number (floor 1: 100, floor 2: 200).</summary>
    public const int GoldPerFloor = 100;
    /// <summary>The pieces to pick the starting one of.</summary>
    public const int GearChoices = 3;

    /// <summary>The run of a finished step with the step's score added. Only a step that was WON scores: a fight that was fled finishes its node too.</summary>
    public static Run Scored(StepResult step, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(node);
        return step.Won ? step.Run with { Score = RunContest.ScoreStep(step.Run.Score, step.Run, node) } : step.Run;
    }

    // ---- the stash of a bazaar ----

    /// <summary>The run with this much gold moved from the purse into the stash: at most what the purse holds, and nothing for a number below 1.</summary>
    public static Run PutIn(Run run, int gold)
    {
        ArgumentNullException.ThrowIfNull(run);
        int moved = Math.Clamp(gold, 0, run.Gold);
        return run with { Gold = run.Gold - moved, Stashed = run.Stashed + moved };
    }

    /// <summary>The run with the gold put in at this bazaar back in the purse. <paramref name="stashedBefore"/> is what the run had stashed when it arrived: that stays.</summary>
    public static Run TakeBack(Run run, int stashedBefore)
    {
        ArgumentNullException.ThrowIfNull(run);
        int back = Math.Max(0, run.Stashed - stashedBefore);
        return run with { Gold = run.Gold + back, Stashed = run.Stashed - back };
    }

    // ---- the start of a run ----

    /// <summary>The most gold this stash gives a run on this floor.</summary>
    public static int MaxGold(int stashGold, int floor) => Math.Clamp(stashGold, 0, GoldPerFloor * Math.Max(floor, 0));

    /// <summary>Why this can not be taken into a run on this floor (null = it can).</summary>
    public static string? WhyNot(int points, int stashGold, RunUpgrades upgrades, int floor)
    {
        ArgumentNullException.ThrowIfNull(upgrades);
        if (upgrades.Points > points) return $"It costs {upgrades.Points} points and you have {Math.Max(points, 0)}.";
        if (upgrades.Gold < 0 || upgrades.Gold > MaxGold(stashGold, floor)) return $"You can take up to {MaxGold(stashGold, floor)} gold from your stash on floor {floor}.";
        return null;
    }

    /// <summary>
    /// The pieces the starting gear is picked from (ids; purpose <c>start-gear</c>, so no other roll moves). They are of the level the run starts at. Floor 1 starts below the lowest gear
    /// there is (level 5), so it offers that lowest level; the piece picked then counts as level 0 (<see cref="WearStartGear"/>). Empty only when the pack has no gear for this school.
    /// </summary>
    public static IReadOnlyList<string> GearPieces(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var own = pack.Gear.Where(g => RunGear.IsReal(g) && RunGear.FitsSchool(g, run.School)).ToArray();
        if (own.Length == 0) return Array.Empty<string>();
        int level = Math.Max(run.Level, own.Min(g => g.Level));
        var pool = RunGear.Pool(pack, run.School, level).Where(g => g.Level <= level).ToArray();
        // A pool file may place nothing this low: then the game's own gear of the level, as the bazaar does with no file.
        if (pool.Length == 0) pool = own.Where(g => g.Level <= level).GroupBy(g => g.Level).MaxBy(g => g.Key)!.ToArray();
        return RunGear.DrawWeighted(pool, GearChoices, new SeededRandom(RunSeeds.For(run.Seed, run.Arc, 0, "start-gear"))).Select(g => g.Id).ToArray();
    }

    /// <summary>The run wearing the starting piece. [user 2026-12-18: "it basically turns a lvl 5 gear to lvl 0"] A piece above the wizard's level is <see cref="Run.StartGear"/>: it alone may be
    /// worn at any level in this run. That only happens on floor 1; every other floor offers gear the wizard may wear anyway. A piece worn in the same slot goes to the bag.</summary>
    public static Run WearStartGear(Run run, ContentPack pack, string id)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        if (pack.GearById(id).Level > run.Level) run = run with { StartGear = id };
        return RunGear.Gain(run, pack, id, equip: true);
    }
}
