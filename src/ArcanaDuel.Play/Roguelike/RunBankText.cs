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

    public const string NotPaid = "Your points or your stash have changed since this page opened, or your player file could not be saved. The run was not started and nothing was spent.";
}
