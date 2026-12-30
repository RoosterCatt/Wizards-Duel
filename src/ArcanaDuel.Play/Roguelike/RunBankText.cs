namespace ArcanaDuel.Play.Roguelike;

/// <summary>[task 7.2] What the page of a cleared floor says in a run with others: its words, who is waited for (null = nobody yet), whether this player went on already (then the page has
/// no "Continue" any more), and the name of the board that stops.</summary>
public sealed record FloorWithOthers(string Lead, string? Wait, bool Ready, string Stop)
{
    /// <summary>What <see cref="Stop"/> does and where the saved run is found afterwards; null where stopping saves nothing.</summary>
    public string? SaveHint { get; init; }
}

/// <summary>The words of the points, the upgrades and the stash, the same in both games.</summary>
public static class RunBankText
{
    public const string UpgradesTitle = "Upgrades for this run";
    public const string HowEarned = "Points come from the score of your runs, alone or with others, won or lost. An upgrade lasts for one run.";
    public const string GearName = "Starting gear", CardsName = "Extra cards", StashTitle = "Stash", StashSafe = "Safe for your next runs, whatever happens in this one.";

    public static string Points(int points) => points == 1 ? "1 point" : $"{points} points";
    public static string YouHave(int points) => $"You have {Points(points)}.";

    public static string GearDoes(int floor) => $"{Points(RunBank.GearPrice)}. Pick 1 of {RunBank.GearChoices} pieces" + (floor == 1 ? ", worn from level 1." : ".");
    public static string CardsDo => $"{Points(RunBank.CardsPrice)}. One more pack of cards, of the kind you choose.";

    /// <summary>The line of the gold taken along: what the stash holds and what this floor allows.</summary>
    public static string GoldLine(int stashGold, int floor) => stashGold <= 0
        ? "Your stash is empty. Put gold in it at a bazaar."
        : $"Your stash holds {stashGold} gold. You can take up to {RunBank.MaxGold(stashGold, floor)} on floor {floor}.";

    public static string StashedLine(int stashed) => $"Stashed this run: {stashed} gold";

    /// <summary>What a run that ended has brought: its points, and its gold when it stashed any. <paramref name="points"/> and <paramref name="stashGold"/> are what the player has now.</summary>
    public static IReadOnlyList<string> Ended(Run run, Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return Unlocks.Counts(player, run) ? Ended(run, player.RunPoints, player.StashGold) : new[] { "This run was played with everything unlocked. It brings no points, no gold and no badges." };
    }

    public static IReadOnlyList<string> Ended(Run run, int points, int stashGold)
    {
        ArgumentNullException.ThrowIfNull(run);
        int score = run.Score.Total;
        var lines = new List<string> { $"You earned {Points(score * RunBank.PointsPerScore)} (score {score} x {RunBank.PointsPerScore}). You now have {points}." };
        if (run.Stashed > 0) lines.Add($"{run.Stashed} gold went into your stash. It now holds {stashGold}.");
        return lines;
    }

    /// <summary>What the page of a cleared floor says. <paramref name="next"/> is the run on the next floor (<see cref="Runs.NextFloor"/>), null after the last one.</summary>
    public static string Cleared(Run run, Run? next)
    {
        ArgumentNullException.ThrowIfNull(run);
        return next is null
            ? $"The boss of floor {run.Arc} is down. That was the last floor: your run is complete."
            : $"The boss of floor {run.Arc} is down and your run is saved. Go on to floor {next.Arc} now, or stop here and continue later. {YouKeep(next)}";
    }

    public static string GoOn(Run next) => $"Continue to floor {(next ?? throw new ArgumentNullException(nameof(next))).Arc}";
    public const string StopHere = "Stop and save";

    // ---- [task 7.2] the page of a cleared floor in a run with others ----

    private static string YouKeep(Run next) => $"You keep your level, cards, gear and gold, and begin floor {next.Arc} with full health{(next.ManaOff ? "" : " and mana")}.";

    /// <summary>The page of a cleared floor in a co-op run, for the player at this computer.</summary>
    public static FloorWithOthers Together(Net.RogueView view, int myId, Run next) =>
        new(ClearedTogether(view.Me, next), FloorWait(view, myId), view.Done.Contains(myId), StopHere)
        {
            SaveHint = myId == 0        // the host is place 0 of the lobby
                ? $"\"{StopHere}\" stops the run for everybody. You can continue it later: only you see the saved run, under Co-op."
                : $"\"{StopHere}\" takes only you out of the run. The host can continue the saved run later: only the host sees it, under Co-op.",
        };

    /// <summary>The page of a cleared floor in a competitive run.</summary>
    public static FloorWithOthers Alone(Run run, Run next) => new(ClearedAlone(run, next), null, false, StopAlone);

    private static string ClearedTogether(Run run, Run next) =>
        $"The boss of floor {run.Arc} is down and the run is saved on the host's computer. The party goes on to floor {next.Arc} when everybody has pressed Continue. {YouKeep(next)}";

    /// <summary>The line of that page: everybody has to press Continue, and who has not; null when all have.</summary>
    public static string? FloorWait(Net.RogueView view, int myId) => StillMissing(view, myId, "Continue");

    /// <summary>The same under a room of a co-op run, for its "Move on".</summary>
    public static string? MoveOnWait(Net.RogueView view, int myId) => StillMissing(view, myId, "Move on");

    private static string? StillMissing(Net.RogueView view, int myId, string button)
    {
        ArgumentNullException.ThrowIfNull(view);
        var missing = view.Party.Where(m => !m.Left && !view.Done.Contains(m.Id)).Select(m => m.Id == myId ? "you" : m.Name).ToArray();
        return missing.Length == 0 ? null : $"Everybody has to press {button}. Still missing: {Names(missing)}.";
    }

    private static string Names(IReadOnlyList<string> names) => names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

    /// <summary>The question of "Stop and save" in a co-op run: the host's lobby closes with the host, a guest leaves alone.</summary>
    public static string StopTogether(bool host) => host
        ? "Stop here? You are the host, so the lobby closes and the run stops for everybody. It is saved on this computer, and only you see it, under Co-op: open a lobby with the same players later and press \"Resume the saved run\"."
        : "Stop here? You leave the run and the lobby. The others can go on without you, and the computer then plays your wizard. The run is saved on the host's computer, and only the host sees it, under Co-op: join the host again and it can be resumed.";

    /// <summary>On the page where the host picks how the run is played, seen by everybody.</summary>
    public const string SavedRunIs = "A saved run is shown only to the host, under Co-op.";

    // Everybody goes on when they like: the next PvP round waits for all.
    private static string ClearedAlone(Run run, Run next) =>
        $"The boss of floor {run.Arc} is down. Go on to floor {next.Arc} now; your points stay and more can come. The next PvP round waits for everybody still in the run. {YouKeep(next)}";

    public const string StopAlone = "Stop here";
    public const string StopAloneQuestion = "Stop here? Your run ends now with the points you have. A competitive run can not be continued later. You can watch the PvP duels of the others.";
    public const string StoppedAlone = "You stopped with the points you have. The standings come when every wizard is done.";
    public const string FellAlone = "Your wizard fell. Your points stay on the board; the standings come when every wizard is done.";
    public const string NoDuels = "No PvP duel is being fought now. When the others meet in a round, you can watch their duels here.";
    public const string BoardOnly = "The points of PvP duels count on this scoreboard only.";

    /// <summary>[user 2026-12-21] The question before leaving a run with others (the menu, Escape). A competitive run ends for who leaves it; a co-op run can be resumed with them.</summary>
    public static string LeaveQuestion(Net.RogueView view, int myId)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Mode == Net.RoguelikeMode.Coop ? "Leave this run and the lobby? The others go on without you; the computer plays your wizard."
            : view.Ended.Contains(myId) ? "Leave the lobby? You will not see the standings."
            : "Leave this run and the lobby? Your run ends now with the points you have, and the others go on without you.";
    }

    /// <summary>What the end page of a co-op run says.</summary>
    public static string EndTogether(Net.RogueView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Cleared ? Cleared(view.Me, null)
            : view.Fell ? "The whole party fell. The run is over."
            : "The fight was left or broke off, so the run stops here. It pays nothing yet: it is saved on the host's computer as it was before the fight and can be resumed.";
    }
    public const string NextNotSaved = "Your run could not be saved. You can go on to the next floor, but if you stop now the saved run is the one from before the boss.";

    // ---- [task 7.8] the start of a run with others ----

    public const string FloorTitle = "Start on floor";
    public const string SitsOut = "You sit this run out, so you pay for nothing.";
    public const string YouCanNotPay = "Your points or your stash have changed, so your upgrades can not be paid. The run was not started and nothing was spent.";
    public static string CanNotPay(string name) => $"{name} can not pay the upgrades they chose any more. The run was not started and nobody paid anything.";

    /// <summary>The line under the floors of a lobby: where the wizards start, and which floors are closed because of whom.</summary>
    public static string FloorLine(Net.LobbyState state, Net.RoguelikeMode mode)
    {
        ArgumentNullException.ThrowIfNull(state);
        var arc = Arcs.For(state.StartFloor);
        string line = $"Floor {arc.Number}: every wizard starts at level {arc.StartLevel}.";
        return state.FloorsOpen(mode) < Arcs.All.Count && state.WhyNotFloor(mode, state.FloorsOpen(mode) + 1) is { } why ? $"{line} {why}" : line;
    }

    /// <summary>Why this floor is closed.</summary>
    public static string FloorClosed(int floor, IReadOnlyList<string> names) => $"Floor {floor} is closed: {Names(names)} {(names.Count == 1 ? "has" : "have")} not reached it.";

    public const string Restart = "Restart run";
    /// <summary>The question of "Restart run". <paramref name="saved"/> is null when the saved run cannot be read.</summary>
    public static string RestartQuestion(Run? saved) => saved is null
        ? "Start a new run? Your saved run cannot be read. It is deleted for good."
        : $"Start a new run? Your saved run (floor {saved.Arc}, level {saved.Level}) is deleted for good. You keep the points it earned and the gold it stashed.";

    public const string NotPaid = "Your points or your stash have changed since this page opened, or your player file could not be saved. The run was not started and nothing was spent.";
}
