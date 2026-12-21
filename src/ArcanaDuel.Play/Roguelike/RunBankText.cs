namespace ArcanaDuel.Play.Roguelike;

/// <summary>The words of the points, the upgrades and the stash, the same in both games.</summary>
public static class RunBankText
{
    public const string UpgradesTitle = "Upgrades for this run";
    public const string HowEarned = "Points come from the score of your solo runs, won or lost. An upgrade lasts for one run.";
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
            : $"The boss of floor {run.Arc} is down and your run is saved. Go on to floor {next.Arc} now, or stop here and continue later. You keep your level, cards, gear and gold, and begin floor {next.Arc} with full health and mana.";
    }

    public static string GoOn(Run next) => $"Continue to floor {(next ?? throw new ArgumentNullException(nameof(next))).Arc}";
    public const string StopHere = "Stop and save";
    public const string NextNotSaved = "Your run could not be saved. You can go on to the next floor, but if you stop now the saved run is the one from before the boss.";

    public const string Restart = "Restart run";
    /// <summary>The question of "Restart run". <paramref name="saved"/> is null when the saved run cannot be read.</summary>
    public static string RestartQuestion(Run? saved) => saved is null
        ? "Start a new run? Your saved run cannot be read. It is deleted for good."
        : $"Start a new run? Your saved run (floor {saved.Arc}, level {saved.Level}) is deleted for good. You keep the points it earned and the gold it stashed.";

    public const string NotPaid = "Your points or your stash have changed since this page opened, or your player file could not be saved. The run was not started and nothing was spent.";
}
