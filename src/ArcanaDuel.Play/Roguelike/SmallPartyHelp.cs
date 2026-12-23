namespace ArcanaDuel.Play.Roguelike;

/// <summary>[user 2026-12-22: "make it an adjustable setting on the website"] How much less health the enemies of a run have when fewer than four wizards face them, from the website's pool file
/// (<c>smallParty</c> in <c>roguelike-pools.json</c>). Only <see cref="RunDuels.Helped"/> uses it. Online every computer has the host's file, so all agree.</summary>
/// <param name="One">Floors 1 and 2: the percent taken off for one wizard at level 1 (0 to 99). It fades evenly with the level.</param>
/// <param name="Two">The same for two.</param>
/// <param name="Three">The same for three.</param>
/// <param name="GoneAtLevel">The level from which floors 1 and 2 give no help any more (2 and up).</param>
/// <param name="LaterOne">Floors 3 to 5: the percent taken off for one wizard, at every level.</param>
/// <param name="LaterTwo">The same for two.</param>
/// <param name="LaterThree">The same for three.</param>
/// <param name="FullHealthUpTo">[user 2026-12-22] Enemies with this base health or less keep all of it (55 and 150: the enemies of the first fights).</param>
public sealed record SmallPartyHelp(int One, int Two, int Three, int GoneAtLevel, int LaterOne, int LaterTwo, int LaterThree, int FullHealthUpTo)
{
    /// <summary>[user 2026-12-22, measured] Gone at level 200, so half of it is still there at the end of floor 2: one player wins about 60% of the fights there ("closer to 60%").</summary>
    public static readonly SmallPartyHelp BuiltIn = new(60, 30, 10, 200, 60, 30, 10, 150);

    /// <summary>The share of its health an enemy keeps, in percent, against <paramref name="wizards"/> of which the highest has this <paramref name="level"/>. Whole numbers only, so every computer agrees.</summary>
    public int Share(int wizards, int level, int floor)
    {
        bool later = floor >= 3;
        int off = wizards switch { 1 => later ? LaterOne : One, 2 => later ? LaterTwo : Two, 3 => later ? LaterThree : Three, _ => 0 };
        if (!later) off = level >= GoneAtLevel ? 0 : (2 * off * (GoneAtLevel - level) + (GoneAtLevel - 1)) / (2 * (GoneAtLevel - 1));      // rounded half up
        return 100 - off;
    }
}
