using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>[user 2026-12-22] The purple potion of a run. A run starts with one full bottle (<see cref="Run.Bottles"/>, <see cref="Run.FullBottles"/>) and gets one more after each floor, <see cref="MostBottles"/> at
/// most. A click between fights empties one and fills health and mana. An empty one is filled at a bazaar for gold or at a campfire instead of a rest. It took the place of the two potions of the bazaar.</summary>
public static class RunPotion
{
    public const int MostBottles = 4, FillBase = 60, FillPerLevel = 3;

    /// <summary>What a bazaar takes for filling one bottle at this run level.</summary>
    public static int FillPrice(int level) => FillBase + FillPerLevel * level;

    /// <summary>Why the player can not drink now, or null. A full wizard does not waste a bottle.</summary>
    public static string? WhyNot(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.FullBottles < 1) return run.Bottles == 1 ? "Your bottle is empty. Fill it at a bazaar or a campfire." : "Your bottles are empty. Fill them at a bazaar or a campfire.";
        return run.Health < RunGear.MaxHealth(run) || RunGear.ManaOf(run, pack) < RunGear.MaxMana(run, pack) ? null : run.ManaOff ? "Your health is full." : "Your health and mana are full.";
    }

    /// <summary>One bottle drunk: all the health and all the mana. The same run when <see cref="WhyNot"/> says so.</summary>
    public static Run Drink(Run run, ContentPack pack) =>
        WhyNot(run, pack) is not null ? run : run with { Health = RunGear.MaxHealth(run), Mana = null, FullBottles = run.FullBottles - 1 };

    /// <summary>Why no bottle can be filled, or null.</summary>
    public static string? WhyNotFill(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.FullBottles < run.Bottles ? null : "No bottle is empty.";
    }

    /// <summary>A bazaar fills one bottle, as often in a visit as there are empty ones.</summary>
    public static Bazaar.Deal Buy(Run run)
    {
        if (WhyNotFill(run) is { } why) return new Bazaar.Deal(run, false, why);
        int price = FillPrice(run.Level);
        return run.Gold < price ? new Bazaar.Deal(run, false, $"Filling a bottle costs {price} gold and you have {run.Gold}.") : new Bazaar.Deal(run with { Gold = run.Gold - price, FullBottles = run.FullBottles + 1 }, true, null);
    }

    /// <summary>A campfire's third choice: one bottle filled for nothing, the node finished.</summary>
    public static StepResult FillAtFire(Run run, MapNode node) =>
        new(RunEvents.Finished(WhyNotFill(run) is null ? run with { FullBottles = run.FullBottles + 1 } : run, node), RunOver: false, OffersReward: false);

    /// <summary>A cleared floor's gift: one more full bottle, up to <see cref="MostBottles"/>.</summary>
    internal static Run WithOneMore(Run run) => run.Bottles >= MostBottles ? run : run with { Bottles = run.Bottles + 1, FullBottles = run.FullBottles + 1 };
}
