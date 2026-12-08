namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// One floor of a run. <see cref="BossMinLevel"/> is the level the map's rows rise to; the boss node sits exactly there.
/// <see cref="BossEncounter"/> is a stable placeholder id (<c>arc1-boss</c> ...): content (C6) resolves it to a boss character,
/// the run core never loads one.
/// </summary>
public sealed record Arc(int Number, int StartLevel, int EndLevel, int BossMinLevel, string BossEncounter);

/// <summary>The five floors (campaign plan, Global Constraints; boss minimum levels: roguelike-enemies.md R3, Arc 1 at least 45 by the user).</summary>
public static class Arcs
{
    public static IReadOnlyList<Arc> All { get; } = new[]
    {
        new Arc(1, 1, 50, 45, "arc1-boss"),
        new Arc(2, 50, 100, 97, "arc2-boss"),
        new Arc(3, 100, 130, 125, "arc3-boss"),
        new Arc(4, 130, 170, 165, "arc4-boss"),
        new Arc(5, 170, 180, 178, "arc5-boss"),
    };

    /// <summary>The arc with this number, 1 to 5.</summary>
    public static Arc For(int number)
    {
        if (number < 1 || number > All.Count) throw new ArgumentOutOfRangeException(nameof(number), number, "An arc is numbered 1 to 5.");
        return All[number - 1];
    }
}
