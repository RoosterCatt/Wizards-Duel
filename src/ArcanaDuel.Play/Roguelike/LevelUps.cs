namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// [E10] The level-up settings of the website's pool file (<c>levelUps</c> in <c>roguelike-pools.json</c>): how often a level gives a card pick, and how much health comes back with a level.
/// One rule in one place: <see cref="RunLevels.Gain"/> (health) and <see cref="RunRewards.For"/> / <see cref="RunRewards.LevelUpPickCount"/> (card picks) read it, both games call them. SOLO play reads the
/// pushed file; ONLINE play never passes one, so every computer uses <see cref="BuiltIn"/> and agrees.
/// </summary>
/// <param name="RewardEvery">A level gives its card pick only when the level divides by this (at least 1; 1 = every level, today's rule).</param>
/// <param name="HealPercent">Health that comes back after each level-up, as a percent of the new maximum health (0 to 100; 0 = none, today's rule).</param>
public sealed record LevelUps(int RewardEvery, int HealPercent)
{
    /// <summary>Today's rules: a card pick for every level, no health back.</summary>
    public static readonly LevelUps BuiltIn = new(1, 0);

    /// <summary>The settings with <paramref name="rewardEvery"/> raised to at least 1 and <paramref name="healPercent"/> kept between 0 and 100.</summary>
    public static LevelUps Normalized(int rewardEvery, int healPercent) => new(Math.Max(1, rewardEvery), Math.Clamp(healPercent, 0, 100));
}
