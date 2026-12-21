namespace ArcanaDuel.Play.Roguelike;

/// <summary>[task 7.8] The points and the stash of the player at this computer, for the upgrades of a run with others. The lobby looks into it before the run begins and pays out of it when the run
/// really begins; nobody else's computer knows what is in it.</summary>
public sealed class RunPurse(PlayerStore players, string name)
{
    /// <summary>Why the file does not hold enough for this now, or null.</summary>
    public string? WhyNot(RunUpgrades take, int floor) =>
        players.Find(name) is { } me ? RunBank.WhyNot(me.RunPoints, me.StashGold, take, floor) : "There is no player file.";

    /// <summary>The points and the stash gold in the file now.</summary>
    public (int Points, int StashGold) Holds => players.Find(name) is { } me ? (me.RunPoints, me.StashGold) : (0, 0);

    public bool Pay(RunUpgrades take, int floor)
    {
        if (players.Find(name) is not { } me) return false;
        players.Spend(me, take, floor, out bool paid);
        return paid;
    }
}
