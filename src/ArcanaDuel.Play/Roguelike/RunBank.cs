using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>What a player takes into a new run, alone or with others: upgrades bought with points, and gold out of the stash.</summary>
public sealed record RunUpgrades(bool Gear = false, bool Cards = false, int Gold = 0)
{
    /// <summary>The points the upgrades cost. The gold is the player's own and costs none.</summary>
    public int Points => (Gear ? RunBank.GearPrice : 0) + (Cards ? RunBank.CardsPrice : 0);
    public bool IsNothing => !Gear && !Cards && Gold == 0;
}

/// <summary>
/// [user 2026-12-18, items 10 and 11] What carries over between runs. Points come from a run's score (<see cref="RunContest.ScoreStep(PlayerScore, EventKind, bool)"/>, the competitive
/// rule) and buy upgrades of the next run; the stash carries gold and nothing else. Both stay on the run (<see cref="Run.Score"/>, <see cref="Run.Stashed"/>) until it ends, and reach the player's
/// file in one write with the run's record (<see cref="PlayerStore.Add(Player, RunRecord, out bool)"/>), so a game closed half way neither loses nor copies anything.
/// [user 2026-12-21: "yes any type of roguelike solo or online should"] Runs with others pay in the same way (<see cref="Record(PlayerStore, Player, Net.RogueView)"/>). Since task 7.8
/// they start with the same upgrades (<see cref="Fresh"/>, <see cref="RunPurse"/>) and have the stash in their bazaars: one pool of points and one stash for all runs.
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

    /// <summary>The run of a finished step with the step's score added. Only a step that was WON scores.</summary>
    public static Run Scored(StepResult step, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(node);
        return step.Run with { Score = RunContest.ScoreStep(step.Run.Score, step, node) };
    }

    // ---- the record of a run with others, in the player's own file on their own computer ----

    /// <summary>[user 2026-12-21] CO-OP: writes what this player's floors have paid so far, each floor once: the floors before this one, and this one when it is cleared or the whole party fell on it. A run that only
    /// stopped (the host left, the line was lost, a fight broke off) writes nothing: it can be resumed. The screen calls it with every view the lobby tells.</summary>
    public static Player Record(PlayerStore players, Player me, Net.RogueView view)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(view);
        if (view.Mode != Net.RoguelikeMode.Coop) return me;
        foreach (var floor in view.Me.FloorsDone) me = players.AddOnce(me, floor with { WhenUtc = DateTime.UtcNow });
        bool cleared = view.Phase == Net.RoguePhase.FloorCleared || view is { Phase: Net.RoguePhase.Over, Cleared: true };
        return cleared || view is { Phase: Net.RoguePhase.Over, Fell: true } ? players.AddOnce(me, RunRecord.Of(view.Me, cleared, DateTime.UtcNow)) : me;
    }

    /// <summary>[user 2026-12-21] COMPETITIVE: this player's own floor is cleared, or their run ended on it (they fell, stopped or left): its record, once. A run that ends between two floors has none for the new
    /// one, as in solo.</summary>
    public static Player Record(PlayerStore players, Player me, Run run)
    {
        ArgumentNullException.ThrowIfNull(players);
        return Runs.IsBetweenFloors(run) ? me : players.AddOnce(me, RunRecord.Of(run, Runs.IsFloorCleared(run), DateTime.UtcNow));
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

    /// <summary>What is still to be picked at the start of a run with others (<see cref="Run.ToPick"/>), in this order: the bought piece, the bought pack, the pack every run has.</summary>
    public const string PickGear = "gear", PickCards = "cards", PickStart = "start";

    /// <summary>[task 7.8] The first state of a run with others, for one player: <see cref="Runs.New"/> on the floor of all, with what this player bought. Every computer makes it out of the same values. Without upgrades
    /// it is the plain new run.</summary>
    public static Run Fresh(int seed, string school, int floor, ContentPack pack, bool cheatsOff, bool manaOff, RunUpgrades? take)
    {
        var run = Runs.New(seed, school, floor, pack) with { CheatsOff = cheatsOff, ManaOff = manaOff };
        if (take is null || take.IsNothing) return run;
        run = run with { Gold = run.Gold + take.Gold };
        var picks = new List<string>();
        if (take.Gear && GearPieces(run, pack).Count > 0) picks.Add(PickGear);
        if (take.Cards && RunRewards.BoughtPackOffer(run, pack) is not null) picks.Add(PickCards);
        if (picks.Count == 0) return run;
        if (RunRewards.StartPackOffer(run, pack) is not null) picks.Add(PickStart);
        return run with { ToPick = picks };
    }

    /// <summary>What this player pays for that run: a piece or a pack the cards of the run do not have costs nothing.</summary>
    public static RunUpgrades ToPay(Run fresh, RunUpgrades? take) =>
        new((fresh ?? throw new ArgumentNullException(nameof(fresh))).ToPick?.Contains(PickGear) == true, fresh.ToPick?.Contains(PickCards) == true, take?.Gold ?? 0);

    /// <summary>The run without this pick; null again when nothing is left.</summary>
    public static Run Picked(Run run, string pick)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.ToPick is not { } open || !open.Contains(pick)) return run;
        var left = open.Where(p => p != pick).ToArray();
        return run with { ToPick = left.Length == 0 ? null : left };
    }

    /// <summary>The bought pieces this run may still pick one of; empty when none was bought or it is picked.</summary>
    public static IReadOnlyList<string> OpenGear(Run run, ContentPack pack) =>
        (run ?? throw new ArgumentNullException(nameof(run))).ToPick?.Contains(PickGear) == true ? GearPieces(run, pack) : Array.Empty<string>();

    /// <summary>The packs of the start that are still open: the bought one, then the one every run has.</summary>
    public static IReadOnlyList<RewardOffer> OpenPacks(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        var offers = new List<RewardOffer>();
        if (run.ToPick?.Contains(PickCards) == true && RunRewards.BoughtPackOffer(run, pack) is { } bought) offers.Add(bought);
        if (run.ToPick?.Contains(PickStart) != false && RunRewards.StartPackOffer(run, pack) is { } start) offers.Add(start);
        return offers;
    }

    /// <summary>What came over the line is something the page can ask for.</summary>
    internal static bool IsSane(RunUpgrades? take) => take is null or { Gold: >= 0 and <= GoldPerFloor * 5 };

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
    /// there is (level 5), so it offers that lowest level; the piece picked then counts as level 0 (<see cref="WearStartGear"/>). A piece the wizard has already (the start set of floors 2 to 5) is not
    /// offered: it would be points for nothing. Empty only when the pack has no other gear for this school.
    /// </summary>
    public static IReadOnlyList<string> GearPieces(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        bool Has(Gear g) => run.GearWorn.Contains(g.Id) || run.GearBag.Contains(g.Id);
        var own = pack.Gear.Where(g => RunGear.IsReal(g) && RunGear.FitsSchool(g, run.School) && !Has(g)).ToArray();
        if (own.Length == 0) return Array.Empty<string>();
        int level = Math.Max(run.Level, own.Min(g => g.Level));
        var pool = RunGear.Pool(pack, run.School, level).Where(g => g.Level <= level && !Has(g)).ToArray();
        // A pool file may place nothing this low: then the game's own gear of the level, as the bazaar does with no file.
        if (pool.Length == 0) pool = own.Where(g => g.Level <= level).GroupBy(g => g.Level).MaxBy(g => g.Key)!.ToArray();
        return RunGear.DrawByTier(pool, GearChoices, RunGear.CommonChance, new SeededRandom(RunSeeds.For(run.Seed, run.Arc, 0, "start-gear")), RunGear.SchoolChance).Select(g => g.Id).ToArray();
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
