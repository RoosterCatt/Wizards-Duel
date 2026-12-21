namespace ArcanaDuel.Play.Roguelike;

/// <summary>[user 2026-12-18: "add that to the website so I can edit it first hand"] The settings of an ambush one player faces alone, from the website's pool file (<c>ambush</c> in
/// <c>roguelike-pools.json</c>). Only <see cref="RunDuels.Eased"/> uses them. Online every computer has the host's file, so all agree.</summary>
/// <param name="ThreeHealth">The health of the enemies when there are three, in percent (1 to 100).</param>
/// <param name="FourHealth">The same with four.</param>
/// <param name="SlowPips">They gain a pip only every other round.</param>
public sealed record AmbushEase(int ThreeHealth, int FourHealth, bool SlowPips)
{
    /// <summary>[user 2026-12-18, measured]</summary>
    public static readonly AmbushEase BuiltIn = new(60, 40, true);
}
