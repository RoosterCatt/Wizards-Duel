namespace ArcanaDuel.Core;

/// <summary>
/// What a critical rating and a block rating are worth against each other (mechanics.md section 1). Ratings are numbers from 0 up, no percents.
/// The shape fits the three examples of the source: equal ratings 75% critical, 25% block, x1.25; twice the critical 86%, 14%, x1.40; twice the
/// block 60%, 40%, x1.14. The target's level under the line of <see cref="Chance"/> is OURS: without it a rating of 1 would be worth as much as
/// 1000 against somebody who has no block rating.
/// </summary>
public static class CriticalCurve
{
    /// <summary>The chance of a critical, 0 to 1: 3c / (3c + b + the target's level), times the caster's level / 100 below level 100. 0 without a rating.</summary>
    public static double Chance(double c, double b, int casterLevel, int targetLevel) =>
        c <= 0.0 ? 0.0 : 3.0 * c / (3.0 * c + b + targetLevel) * Math.Min(1.0, casterLevel / 100.0);

    /// <summary>The chance to block that critical: b / (3c + b). 0 without a rating.</summary>
    public static double BlockChance(double c, double b) => b <= 0.0 ? 0.0 : b / (3.0 * c + b);

    /// <summary>What a critical that is not blocked multiplies the damage by: <see cref="TurnResolver.CritMultiplier"/> against no block rating,
    /// less the better the target could have blocked it, never below 1.</summary>
    public static double Factor(double c, double b) =>
        b <= 0.0 ? TurnResolver.CritMultiplier : TurnResolver.CritMultiplier - 3.0 * b / (c + 3.0 * b);
}
