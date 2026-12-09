using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One spell for sale and what it costs.</summary>
public sealed record BazaarOffer(Spell Spell, int Price);

/// <summary>What a bazaar sells: spells, and <see cref="Gear"/> (ids, <see cref="Bazaar.GearSlots"/> of them, none when the pack has no gear to offer; the price of a piece is <see cref="RunGear.Price"/>).
/// <see cref="Potion"/> (P1 note 8): the price of the full-restore potion on the shelves, or null when there is none (already bought this visit).</summary>
public sealed record BazaarStock(IReadOnlyList<BazaarOffer> Spells, IReadOnlyList<string> Gear)
{
    /// <summary>[P1 note 8] The price of the one full-health potion on the shelves (<see cref="Bazaar.PotionPrice"/>), or null when it is not offered (already bought this visit).</summary>
    public int? Potion { get; init; }
}

/// <summary>
/// The bazaar (spec 5.6): spells at or below the player's level (same rule as <see cref="Rewards"/>), prices mostly by the spell's level and a little by
/// its pips, a reroll that costs more each time, selling, and a heal on arrival. Gear (C7): <see cref="GearSlots"/> pieces at or below the level band
/// (<see cref="RunGear.Pool"/>), school gear dearer (<see cref="RunGear.Price"/>), sold back for <see cref="GearSellShare"/>. Every roll comes from <see cref="RunSeeds.For"/>.
/// </summary>
public static class Bazaar
{
    /// <summary>[ours] Spells in a bazaar's stock.</summary>
    public const int SpellSlots = 6;

    /// <summary>[user] Gear pieces in a bazaar's stock (spec 5.6).</summary>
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

    /// <summary>[ours, P1 note 8, user 2026-12-09] The full-restore potion costs this many times the bazaar base B (= 10 + 5 x level), so 2B = 20 + 10 x level.</summary>
    public const int PotionPriceFactor = 2;

    /// <summary>[P1 note 8] What the full-health potion costs at this run level: <see cref="PotionPriceFactor"/> x B = 20 + 10 x level.</summary>
    public static int PotionPrice(int level) => PotionPriceFactor * (PriceBase + PricePerLevel * level);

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
    /// The full-health potion (P1 note 8) is on the shelves once a visit: present unless <paramref name="potionBought"/> (the screen passes true after buying it, so a reroll
    /// does not restock it); its price is <see cref="PotionPrice"/> of the run's level.
    /// </summary>
    public static BazaarStock Stock(Run run, MapNode node, ContentPack pack, int rerollsHere = 0, bool potionBought = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        var rng = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"bazaar{rerollsHere}"));
        var spells = Rewards.Draw(Rewards.Eligible(pack, run.School, run.Level), SpellSlots, rng);
        return new BazaarStock(spells.Select(s => new BazaarOffer(s, SpellPrice(s))).ToArray(), RunGear.BazaarPieces(run, node, pack, rerollsHere))
            { Potion = potionBought ? null : PotionPrice(run.Level) };
    }

    // ---- the deals: the rules of buying, selling and rerolling. A screen listens; it asks here and shows what comes back. They use only the numbers above. ----

    /// <summary>
    /// What a deal gave back. <see cref="Run"/> is the run after it (the same run, untouched, when <see cref="Ok"/> is false); <see cref="Why"/> says in plain words
    /// why a deal was refused (null when it went through). <see cref="Stock"/> is set by <see cref="Buy"/> only: the shelves after the sale (or the same shelves when refused).
    /// </summary>
    public sealed record Deal(Run Run, bool Ok, string? Why)
    {
        public BazaarStock? Stock { get; init; }
    }

    /// <summary>
    /// Buy one copy of <paramref name="offer"/>'s spell. "Stock gone" is checked against <paramref name="stock"/>, the shelves the caller holds: the spell has to be on them
    /// (matched by id, and the price paid is the shelf's own, never the caller's), and a sale takes it off, so the same offer can not be bought twice from one stock.
    /// Refused: not on the shelves; gold less than the price. On success the price leaves <see cref="Run.Gold"/> and one copy joins <see cref="Run.Collection"/>
    /// (on top of any copies already owned), and <see cref="Deal.Stock"/> is the shelves without it. With a <paramref name="pack"/> and <paramref name="addToDeck"/> (the setting "Add won cards to my deck", P1 note 7) the copy also goes into the run's deck when its limits allow (<see cref="Runs.GainCards"/>). The caller saves the run.
    /// </summary>
    public static Deal Buy(Run run, BazaarStock stock, BazaarOffer offer, ContentPack? pack = null, bool addToDeck = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(offer);
        int at = -1;
        for (int i = 0; i < stock.Spells.Count && at < 0; i++)
            if (stock.Spells[i].Spell.Id == offer.Spell.Id) at = i;
        if (at < 0) return new Deal(run, false, $"'{offer.Spell.Id}' is not on sale (already bought, or not on these shelves).") { Stock = stock };
        int price = stock.Spells[at].Price;
        if (run.Gold < price) return new Deal(run, false, $"It costs {price} gold and you have {run.Gold}.") { Stock = stock };

        var paid = run with { Gold = run.Gold - price };
        // A won card (P1 note 7): into the collection, and into the deck too when the setting is on and the limits allow (Runs.GainCards). No pack = the collection only, as before.
        var bought = pack is null ? Runs.WithCards(paid, new[] { offer.Spell }) : Runs.GainCards(paid, new[] { offer.Spell }, pack, addToDeck);
        var left = new BazaarStock(stock.Spells.Where((_, i) => i != at).ToArray(), stock.Gear);
        return new Deal(bought, true, null) { Stock = left };
    }

    /// <summary>
    /// Buy a piece of gear of the shelves: its id has to be in <paramref name="stock"/>'s gear and the price (<see cref="RunGear.Price"/>) is the pack's, never the caller's.
    /// Refused: not on the shelves; gold less than the price. On success the price leaves <see cref="Run.Gold"/>, the piece joins <see cref="Run.GearBag"/> and
    /// <see cref="Deal.Stock"/> is the shelves without it.
    /// </summary>
    public static Deal BuyGear(Run run, BazaarStock stock, ContentPack pack, string gearId)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(pack);
        if (!stock.Gear.Contains(gearId)) return new Deal(run, false, $"'{gearId}' is not on sale (already bought, or not on these shelves).") { Stock = stock };
        int price = RunGear.Price(pack.GearById(gearId));
        if (run.Gold < price) return new Deal(run, false, $"It costs {price} gold and you have {run.Gold}.") { Stock = stock };
        var left = new BazaarStock(stock.Spells, stock.Gear.Where(id => id != gearId).ToArray());
        return new Deal(RunGear.Take(run, gearId) with { Gold = run.Gold - price }, true, null) { Stock = left };
    }

    /// <summary>
    /// [P1 note 8] Buy the full-health potion of the shelves: it has to be on them (<see cref="BazaarStock.Potion"/> not null) and the price (<see cref="PotionPrice"/> of the run's
    /// level) is the shelf's. Refused: no potion on these shelves (already bought this visit); gold less than the price. On success the price leaves <see cref="Run.Gold"/>, the health
    /// goes to the maximum (<see cref="RunGear.MaxHealth"/>), and <see cref="Deal.Stock"/> is the shelves without the potion (one per visit). The caller saves the run.
    /// </summary>
    public static Deal BuyPotion(Run run, BazaarStock stock)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(stock);
        if (stock.Potion is not int price) return new Deal(run, false, "There is no potion on these shelves.") { Stock = stock };
        if (run.Gold < price) return new Deal(run, false, $"The potion costs {price} gold and you have {run.Gold}.") { Stock = stock };
        var healed = run with { Gold = run.Gold - price, Health = RunGear.MaxHealth(run) };
        return new Deal(healed, true, null) { Stock = stock with { Potion = null } };
    }

    /// <summary>
    /// Sell a piece of gear of the bag (a worn piece is taken off first) for <see cref="GearSellPrice(int)"/> of its <see cref="RunGear.Price"/>. Refused: it is not in the bag.
    /// </summary>
    public static Deal SellGear(Run run, ContentPack pack, string gearId)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        int at = run.GearBag.ToList().IndexOf(gearId);
        if (at < 0) return new Deal(run, false, $"'{gearId}' is not in the bag.");
        var bag = run.GearBag.ToList();
        bag.RemoveAt(at);
        return new Deal(run with { Gold = run.Gold + GearSellPrice(RunGear.Price(pack.GearById(gearId))), GearBag = bag }, true, null);
    }

    /// <summary>
    /// Sell one copy of <paramref name="spell"/> from the collection for <see cref="SpellSellPrice"/>. Refused: no copy owned; a spell with no level (it has no price, so no
    /// sell price). On success one copy leaves <see cref="Run.Collection"/> (the entry goes when the last copy does) and the sell price joins <see cref="Run.Gold"/>.
    /// A deck that holds the copy is the caller's to check (gear is sold by <see cref="SellGear"/>).
    /// </summary>
    public static Deal Sell(Run run, Spell spell)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(spell);
        if (run.Collection.GetValueOrDefault(spell.Id) < 1) return new Deal(run, false, $"You have no copy of '{spell.Id}' to sell.");
        if (spell.Level is null) return new Deal(run, false, $"'{spell.Id}' has no level, so it has no price.");

        var collection = new Dictionary<string, int>(run.Collection);
        if (--collection[spell.Id] == 0) collection.Remove(spell.Id);
        return new Deal(run with { Gold = run.Gold + SpellSellPrice(spell), Collection = collection }, true, null);
    }

    /// <summary>
    /// Pay for a reroll: <see cref="RerollPrice"/>(<paramref name="rerollsHere"/>) leaves <see cref="Run.Gold"/>; refused when gold is short. Only gold moves here: the screen
    /// counts its own rerolls and asks <see cref="Stock"/> for the new shelves with <paramref name="rerollsHere"/> + 1.
    /// </summary>
    public static Deal Reroll(Run run, int rerollsHere)
    {
        ArgumentNullException.ThrowIfNull(run);
        int price = RerollPrice(rerollsHere);
        if (run.Gold < price) return new Deal(run, false, $"A reroll costs {price} gold and you have {run.Gold}.");
        return new Deal(run with { Gold = run.Gold - price }, true, null);
    }
}
