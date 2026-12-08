using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One spell for sale and what it costs.</summary>
public sealed record BazaarOffer(Spell Spell, int Price);

/// <summary>What a bazaar sells: spells now, <see cref="Gear"/> (ids) when gear exists (C7), so it is empty until then.</summary>
public sealed record BazaarStock(IReadOnlyList<BazaarOffer> Spells, IReadOnlyList<string> Gear);

/// <summary>
/// The bazaar (spec 5.6): spells at or below the player's level (same rule as <see cref="Rewards"/>), prices mostly by the spell's level and a little by
/// its pips, a reroll that costs more each time, selling, and a heal on arrival. Gear is not here yet: <see cref="BazaarStock.Gear"/> is empty and a
/// gear's value is given by the caller when C7 has it. Every roll comes from <see cref="RunSeeds.For"/>.
/// </summary>
public static class Bazaar
{
    /// <summary>[ours] Spells in a bazaar's stock.</summary>
    public const int SpellSlots = 6;

    /// <summary>[user] Gear pieces in a bazaar's stock (spec 5.6; none until C7).</summary>
    public const int GearSlots = 6;

    /// <summary>[ours] The price before pips: this plus <see cref="PricePerLevel"/> for each level of the spell.</summary>
    public const int PriceBase = 10;

    public const int PricePerLevel = 5;

    /// <summary>[ours] The first reroll costs this; each one after it this much more.</summary>
    public const int RerollStep = 20;

    /// <summary>[ours] Selling gear pays this share of its value.</summary>
    public const decimal GearSellShare = 0.30m;

    /// <summary>[ours] Selling a spell pays this share of its price.</summary>
    public const decimal SpellSellShare = 0.10m;

    /// <summary>[ours] Arriving heals this share of the maximum health.</summary>
    public const decimal ArriveHeal = 0.20m;

    /// <summary>The pips a card shows on its face: plain pips, school pips and shadow pips, one each.</summary>
    internal static int Pips(Spell spell) => spell.PipCost + spell.SchoolPips.Count + spell.ShadowPips;

    /// <summary>
    /// [ours] round(B x (0.9 + 0.1 x pips / 4)), B = 10 + 5 x the spell's level, half away from zero. So a spell is 90% of B with no pips and B at 4 pips: the
    /// level sets the price and the pips move it about a tenth. A spell with no level has no price (it is never for sale).
    /// </summary>
    public static int SpellPrice(Spell spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        int level = spell.Level ?? throw new ArgumentException($"'{spell.Id}' has no level, so it has no price.", nameof(spell));
        decimal b = PriceBase + PricePerLevel * level;
        return (int)Math.Round(b * (0.9m + 0.1m * Pips(spell) / 4m), MidpointRounding.AwayFromZero);
    }

    /// <summary>[ours] What a reroll costs when the player has already rerolled <paramref name="rerollsHere"/> times in this bazaar: 20 x (n + 1).</summary>
    public static int RerollPrice(int rerollsHere)
    {
        if (rerollsHere < 0) throw new ArgumentOutOfRangeException(nameof(rerollsHere), rerollsHere, "A count of rerolls is not negative.");
        return RerollStep * (rerollsHere + 1);
    }

    /// <summary>What a spell sells for: 10% of its price, half away from zero.</summary>
    public static int SpellSellPrice(Spell spell) => (int)Math.Round(SpellPrice(spell) * SpellSellShare, MidpointRounding.AwayFromZero);

    /// <summary>What a piece of gear sells for: 30% of its <paramref name="value"/> (the content's number), half away from zero.</summary>
    public static int GearSellPrice(int value)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value), value, "A value is not negative.");
        return (int)Math.Round(value * GearSellShare, MidpointRounding.AwayFromZero);
    }

    /// <summary>The run on arrival: <see cref="ArriveHeal"/> of the maximum health back, never above the maximum. Marking the node finished is the caller's, when the player leaves
    /// (<see cref="RunEvents.Finished"/>).</summary>
    public static Run Arrive(Run run) => RunEvents.Heal(run, ArriveHeal);

    /// <summary>
    /// What the bazaar at this node sells after <paramref name="rerollsHere"/> rerolls (0 = the first stock). The roll is of the node and the reroll
    /// count, so a reload shows the same shelves and each reroll shows new ones. Up to <see cref="SpellSlots"/> different spells; fewer if there are fewer to sell.
    /// </summary>
    public static BazaarStock Stock(Run run, MapNode node, ContentPack pack, int rerollsHere = 0)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        var rng = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"bazaar{rerollsHere}"));
        var spells = Rewards.Draw(Rewards.Eligible(pack, run.School, run.Level), SpellSlots, rng);
        return new BazaarStock(spells.Select(s => new BazaarOffer(s, SpellPrice(s))).ToArray(), Array.Empty<string>());
    }
}
