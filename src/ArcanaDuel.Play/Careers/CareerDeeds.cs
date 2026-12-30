namespace ArcanaDuel.Play.Careers;

/// <summary>What a wizard of career mode did that badges ask for, as words in the player's file (<see cref="Player.CareerDeeds"/>): there it stays when the career is deleted.</summary>
public static class CareerDeeds
{
    /// <summary>A fight won that the wizard joined by walking into its circle.</summary>
    public const string Late = "late";
    public static string Cleared(string place) => $"cleared.{place}";
    public static string Found(int arc) => $"found.{arc}";

    /// <summary>What this career has done so far. One without "Boss cheats" or mana earns no badge, like such a run (<see cref="Roguelike.Run.EarnsBadges"/>).</summary>
    public static IEnumerable<string> Of(Career career)
    {
        ArgumentNullException.ThrowIfNull(career);
        if (!career.Wizard.EarnsBadges) return Array.Empty<string>();
        var deeds = CareerMap.All.Where(p => career.IsCleared(p.Id) && !career.ClearedEasy.Contains(p.Id)).Select(p => Cleared(p.Id)).Concat(career.Found.Select(Found));
        return career.WonLate ? deeds.Append(Late) : deeds;
    }
}
