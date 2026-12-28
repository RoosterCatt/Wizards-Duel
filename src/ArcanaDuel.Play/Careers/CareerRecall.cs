using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>A place a wizard has marked to come back to.</summary>
public sealed record CareerMark(string Place, double X, double Z);

/// <summary>What marking a place and going back to it cost (user, 2026-12-27: "it uses mana"; how much is OURS). A run without mana pays nothing.</summary>
public static class CareerRecall
{
    /// <summary>In percent of all the wizard's mana.</summary>
    public const int MarkPercent = 5, RecallPercent = 10;

    public static int Cost(Career mine, int percent, ContentPack pack) => mine.Wizard.ManaOff ? 0 : Math.Max(1, (RunGear.MaxMana(mine.Wizard, pack) * percent + 99) / 100);

    public static string? WhyNotPay(Career mine, int percent, ContentPack pack) =>
        Cost(mine, percent, pack) is var cost && cost > 0 && RunGear.ManaOf(mine.Wizard, pack) is var now && now < cost ? $"This spell costs {cost} mana. You have {now}." : null;

    public static Career Pay(Career mine, int percent, ContentPack pack) => mine.Wizard.ManaOff ? mine
        : mine with { Wizard = mine.Wizard with { Mana = Math.Max(0, RunGear.ManaOf(mine.Wizard, pack) - Cost(mine, percent, pack)) } };
}
