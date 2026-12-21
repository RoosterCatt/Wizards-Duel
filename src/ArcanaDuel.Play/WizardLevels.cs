namespace ArcanaDuel.Play;

/// <summary>The levels a duel can be fought at, and what a wizard without gear has there. Every wizard in a duel has the same level.
/// Health and power pip chance are the base values of https://wiki.wizard101central.com/wiki/Basic:Level_Chart (read 2026-12-03 from a search
/// extract; the page says some of its health values are from before the Summer 2021 update).</summary>
public static class WizardLevels
{
    public const int Lowest = 10;
    public const int Highest = 180;
    public const int Step = 10;
    /// <summary>What a new player starts with, and the level of every duel before there was a choice.</summary>
    public const int Default = 50;

    // One row for each level from Lowest up, in this order of schools; the last number is the power pip chance in percent.
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private static readonly int[][] Rows =
    {
        new[] { 613, 779, 553, 631, 738, 692, 731, 10 },
        new[] { 833, 1089, 723, 862, 1049, 963, 1012, 18 },
        new[] { 1057, 1403, 893, 1092, 1359, 1233, 1292, 25 },
        new[] { 1279, 1714, 1063, 1281, 1670, 1504, 1531, 33 },
        new[] { 1493, 2019, 1200, 1500, 1980, 1774, 1853, 40 },
        new[] { 1738, 2329, 1363, 1720, 2280, 2044, 2123, 40 },
        new[] { 1983, 2639, 1527, 1939, 2580, 2314, 2393, 40 },
        new[] { 2164, 2959, 1773, 2213, 2620, 2584, 2663, 40 },
        new[] { 2386, 3270, 1953, 2433, 2894, 2854, 2933, 40 },
        new[] { 2720, 3581, 2133, 2597, 3167, 3124, 3203, 40 },
        new[] { 2816, 3879, 2180, 2816, 3441, 3394, 3416, 40 },
        new[] { 3026, 4204, 2493, 3036, 3714, 3664, 3686, 40 },
        new[] { 3245, 4499, 2673, 3255, 3988, 3934, 3955, 40 },
        new[] { 3623, 4809, 2853, 3474, 4630, 4204, 4224, 40 },
        new[] { 3843, 5119, 3033, 3753, 4980, 4474, 4593, 40 },
        new[] { 4063, 5429, 3213, 3973, 5280, 4744, 4873, 40 },
        new[] { 4303, 5699, 3413, 4183, 5580, 4994, 5133, 40 },
        new[] { 4557, 5982, 3625, 4404, 5697, 5257, 5407, 40 },
    };

    /// <summary>The nearest level there is.</summary>
    public static int Fit(int level) => (Math.Clamp(level, Lowest, Highest) + Step / 2) / Step * Step;

    /// <param name="school">One of the seven main schools.</param>
    public static int Health(string school, int level)
    {
        int column = Array.FindIndex(Schools, s => string.Equals(s, school, StringComparison.OrdinalIgnoreCase));
        return column >= 0 ? Row(level)[column] : throw new ArgumentException($"No wizard has the school '{school}'.", nameof(school));
    }

    /// <summary>0 to 1.</summary>
    public static double PowerPipChance(int level) => Row(level)[^1] / 100.0;

    /// <summary>The rating that school pips come from: 0.8 for each level from level 50 up, as in the level chart (40 at 50, 80 at 100). Below that
    /// the 1 of the jewel a wizard of any level can have, which is all it takes among wizards of one level. Sources: docs/w101-reference/mechanics.md, section 15.</summary>
    public static double Archmastery(int level) => Fit(level) < 50 ? 1.0 : 0.8 * Fit(level);

    /// <summary>What a wizard without gear has at one exact level.</summary>
    /// <param name="PowerPipChance">0 to 1.</param>
    /// <param name="Archmastery">As the level chart gives it: 0 below level 50, 0.8 for each level from 50 up. <see cref="WizardLevels.Archmastery"/> is not this number below level 50 (it gives 1.0) and rounds the level to a tenth.</param>
    public sealed record LevelStats(int Health, double PowerPipChance, double Archmastery, int Mana, int ShadowRating);

    /// <summary>The numbers of the level chart at any level from 1 to 180 (table made by tools/make-level-table.py: <c>WizardLevelsTable</c>). Unlike
    /// <see cref="Health"/> and <see cref="PowerPipChance"/> it does not round the level to a tenth, and it has the chart's own health where the old table differs.</summary>
    /// <param name="school">One of the seven main schools.</param>
    public static LevelStats Exact(string school, int level)
    {
        int column = Array.FindIndex(Schools, s => string.Equals(s, school, StringComparison.OrdinalIgnoreCase));
        if (column < 0) throw new ArgumentException($"No wizard has the school '{school}'.", nameof(school));
        if (level < 1 || level > WizardLevelsTable.Mana.Length) throw new ArgumentOutOfRangeException(nameof(level), level, "A wizard has a level from 1 to 180.");
        int i = level - 1;
        return new LevelStats(WizardLevelsTable.Health[i][column], WizardLevelsTable.PowerPipChance[i], WizardLevelsTable.Archmastery[i], WizardLevelsTable.Mana[i], WizardLevelsTable.ShadowRating[i]);
    }

    /// <summary>The shadow rating of the level chart (<see cref="Exact"/>; no school has another): 0 below level 90, 45 at 90, 90 at 180.</summary>
    public static double ShadowRating(int level) => Exact(Schools[0], Math.Clamp(level, 1, WizardLevelsTable.ShadowRating.Length)).ShadowRating;

    /// <summary>The mana of the level chart (<see cref="Exact"/>; no school has another): 34 at level 10, 120 at 50, 148 at 100. A wizard's most is this and its gear.</summary>
    public static int Mana(int level) => Exact(Schools[0], Math.Clamp(level, 1, WizardLevelsTable.Mana.Length)).Mana;

    private static int[] Row(int level) => Rows[(Fit(level) - Lowest) / Step];
}
