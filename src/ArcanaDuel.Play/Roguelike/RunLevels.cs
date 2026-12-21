namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// XP and levels of a run. <b>Convention:</b> <see cref="Run.Xp"/> is the XP held <i>inside the current level</i> (0 right after a level-up, less than
/// <see cref="XpFor"/> of the level while below 180). It is not a running total from level 1, so a run that starts on a later floor at level 50 simply
/// starts with Xp 0. At level 180 there is no next level: further XP is kept in <see cref="Run.Xp"/> and nothing else happens.
/// The XP values of the chart are the generated <see cref="RunXpTable"/> (tools/make-run-xp-table.py, source: roguelike-levels.json `xp`).
/// </summary>
public static class RunLevels
{
    /// <summary>[user] The highest level.</summary>
    public const int MaxLevel = 180;

    /// <summary>The XP it takes to go from <paramref name="level"/> to the next level (the chart's `xpToNextLevel`; 1 to 180).</summary>
    public static long XpFor(int level)
    {
        if (level < 1 || level > MaxLevel) throw new ArgumentOutOfRangeException(nameof(level), level, "A wizard has a level from 1 to 180.");
        return RunXpTable.ToNextLevel[level - 1];
    }

    /// <summary>
    /// Adds <paramref name="xp"/> and goes up as many levels as it pays for (never past 180). Every level-up keeps the health <i>share</i>:
    /// the new health is old health / old maximum x new maximum (the maximums are <see cref="WizardLevels.Exact"/> of the school), rounded away
    /// from zero, at least 1 and at most the new maximum. Gives the new run and the levels newly reached, in order, so a screen can offer the
    /// cards of every level passed. [E10] <paramref name="levelUps"/> (null = <see cref="LevelUps.BuiltIn"/>, today's rules) adds its <see cref="LevelUps.HealPercent"/> of the new maximum health
    /// after each level-up (<see cref="HealOnLevel"/>), never above the maximum; <see cref="LevelUps.RewardEvery"/> is not used here (<see cref="RunRewards"/> reads it).
    /// The mana grows by what the level chart adds (a full wizard stays full); no percent gives any.
    /// </summary>
    public static (Run Run, IReadOnlyList<int> LevelsReached) Gain(Run run, long xp, Boon? boon = null, LevelUps? levelUps = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (xp < 0) throw new ArgumentOutOfRangeException(nameof(xp), xp, "XP gained is not negative.");

        // [E9] An XP boon (G10 Quick Study +20%, B8 Slow Study -20%) scales the XP; null = unchanged, so the solo path is byte-identical.
        xp = Boons.ScaleXp(xp, boon);

        int healPercent = (levelUps ?? LevelUps.BuiltIn).HealPercent;
        int level = run.Level;
        int health = run.Health;
        long held = run.Xp + xp;
        var reached = new List<int>();
        while (level < MaxLevel && held >= XpFor(level))
        {
            held -= XpFor(level);
            health = KeepShare(run.School, health, level, level + 1, run.GearHealth);
            level++;
            // [E10] Health back on a level-up: healPercent of the new maximum, on top of the kept share, never above that maximum. 0% (and null) add nothing, so the path is byte-identical.
            if (healPercent > 0) health = HealOnLevel(run.School, health, level, healPercent, run.GearHealth);
            reached.Add(level);
        }
        return (run with { Level = level, Xp = held, Health = health, Mana = run.Mana + WizardLevels.Mana(level) - WizardLevels.Mana(run.Level) }, reached);
    }

    /// <summary>[E10] <paramref name="health"/> plus <paramref name="percent"/> of the maximum at <paramref name="level"/> (the school's <see cref="WizardLevels.Exact"/> health + gear), the share rounded half
    /// away from zero like <see cref="RunEvents.Heal"/>, never above that maximum.</summary>
    internal static int HealOnLevel(string school, int health, int level, int percent, int gearHealth = 0)
    {
        int max = WizardLevels.Exact(school, level).Health + gearHealth;
        int back = (int)Math.Round(max * percent / 100m, MidpointRounding.AwayFromZero);
        return Math.Min(max, health + back);
    }

    /// <summary>The health at <paramref name="to"/> that is the same share of the maximum as <paramref name="health"/> is at <paramref name="from"/>.
    /// Whole-number arithmetic, half rounds up (away from zero, the numbers are positive).</summary>
    internal static int KeepShare(string school, int health, int from, int to, int gearHealth = 0)
    {
        int oldMax = WizardLevels.Exact(school, from).Health + gearHealth;
        int newMax = WizardLevels.Exact(school, to).Health + gearHealth;
        long scaled = (2L * health * newMax + oldMax) / (2L * oldMax);
        return (int)Math.Clamp(scaled, 1, newMax);
    }
}
