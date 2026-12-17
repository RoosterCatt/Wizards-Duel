using System.Globalization;

namespace ArcanaDuel.Play;

/// <summary>The plain words of the player's page about what Hard has learned of them (Task 2.3): one set of words for both screens.</summary>
public static class HabitWords
{
    public const string Heading = "What Hard knows about you";
    public const string ForgetLabel = "Forget me";
    public const string ForgetTip = "Hard forgets everything it learned about how you play. It starts learning again from your next fight against it.";

    /// <summary>The lines of the view. A record of nothing (or none) says that Hard knows nothing yet.</summary>
    public static IReadOnlyList<string> Lines(HabitRecord? record)
    {
        if (record is not { Fights: > 0 })
            return new[] { "Hard has not learned anything about you yet. It starts after your first fight against a Hard computer wizard." };
        var prior = record.Prior;
        var lines = new List<string> { $"Learned from {record.Fights} {(record.Fights == 1 ? "fight" : "fights")} against Hard." };
        lines.Add(prior.FavouriteSchools.Count == 0
            ? "It has not seen you attack yet."
            : "You attack most with: " + string.Join(", ", prior.FavouriteSchools.Take(3).Select(Name)) + ".");
        if (prior.AvgPipsBeforeBigHit > 0)
            lines.Add($"You usually hit with about {prior.AvgPipsBeforeBigHit.ToString("0.0", CultureInfo.InvariantCulture)} pips.");
        lines.Add($"Of your casts, {Percent(prior.ShieldFrequency)} are shields, {Percent(prior.HealFrequency)} heals and {Percent(prior.BladeFrequency)} blades.");
        return lines;
    }

    private static string Name(string school) => school.Length == 0 ? school : char.ToUpperInvariant(school[0]) + school[1..];
    private static string Percent(double share) => $"{Math.Round(share * 100).ToString("0", CultureInfo.InvariantCulture)}%";
}
