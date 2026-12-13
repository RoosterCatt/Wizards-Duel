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

    /// <summary>[user 2026-12-10, formula A] The price before pips: this plus <see cref="PricePerLevel"/> for each level of the spell (was 10 + 5 x level).</summary>
    public const int PriceBase = 4;

    /// <summary>[user 2026-12-10, formula A] What each level of a spell adds to its base price.</summary>
    public const int PricePerLevel = 2;

    /// <summary>[ours, P1 note 8] The base B of the potion price: this plus <see cref="PotionPerLevel"/> x level. Kept at the old bazaar base (10 + 5 x level) when spells got cheaper (2026-12-10).</summary>
    public const int PotionBase = 10;

    /// <summary>[ours, P1 note 8] What each level adds to the potion's base B.</summary>
    public const int PotionPerLevel = 5;

    /// <summary>[ours] The first reroll costs this; each one after it this much more.</summary>
    public const int RerollStep = 20;

    /// <summary>[ours] Selling gear pays this share of its value.</summary>
    public const decimal GearSellShare = 0.30m;

    /// <summary>[user 2026-12-10] Selling a spell pays this share of its price: a 10 gold spell sells for 2 (was 10%).</summary>
    public const decimal SpellSellShare = 0.20m;

    /// <summary>[ours] Arriving heals this share of the maximum health.</summary>
    public const decimal ArriveHeal = 0.20m;

    /// <summary>[ours, P1 note 8, user 2026-12-09] The full-restore potion costs this many times its base B (= <see cref="PotionBase"/> + <see cref="PotionPerLevel"/> x level = 10 + 5 x level), so 2B = 20 + 10 x level.</summary>
    public const int PotionPriceFactor = 2;

    /// <summary>[P1 note 8] What the full-health potion costs at this run level: <see cref="PotionPriceFactor"/> x B = 20 + 10 x level.</summary>
    public static int PotionPrice(int level) => PotionPriceFactor * (PotionBase + PotionPerLevel * level);

    /// <summary>[user 2026-12-10] On top of the base price: this for a spell that hits all enemies, this again for one with a trap or a blade, this again for a card in the Universal
    /// bazaar, and <see cref="UniversalAlsoSchoolSurcharge"/> more there when a school's bazaar holds it too. The AoE and trap/blade ones apply always (even with no file); the two
    /// Universal ones only come from a pool file.</summary>
    public const int AoeSurcharge = 10, TrapBladeSurcharge = 10, UniversalSurcharge = 10, UniversalAlsoSchoolSurcharge = 5;

    /// <summary>The pips a card shows on its face: plain pips, school pips and shadow pips, one each.</summary>
    internal static int Pips(Spell spell) => spell.PipCost + spell.SchoolPips.Count + spell.ShadowPips;

    /// <summary>[user 2026-12-10] The spell hits every enemy at once (its primary <see cref="Spell.Mode"/>): +<see cref="AoeSurcharge"/>.</summary>
    internal static bool IsAoe(Spell spell) => spell.Mode == TargetMode.AllEnemies;

    /// <summary>[user 2026-12-10] The spell leaves a trap or a blade anywhere in <see cref="Spell.AllEffects"/>: +<see cref="TrapBladeSurcharge"/>.</summary>
    internal static bool HasTrapOrBlade(Spell spell) => spell.AllEffects.Any(e => e is TrapEffect or BladeEffect);

    /// <summary>round(B x (0.9 + 0.1 x pips / 4)), B = 4 + 2 x <paramref name="level"/>, half away from zero: the website's lanePrice base. The surcharges are added on top by the caller.</summary>
    private static int Base(int level, int pips) => (int)Math.Round((PriceBase + PricePerLevel * level) * (0.9m + 0.1m * pips / 4m), MidpointRounding.AwayFromZero);

    /// <summary>
    /// [user 2026-12-10, formula A] round(B x (0.9 + 0.1 x pips / 4)), B = 4 + 2 x the spell's level, half away from zero, then +<see cref="AoeSurcharge"/> for an AoE and
    /// +<see cref="TrapBladeSurcharge"/> for a trap or a blade (both always, with or without a file). So the level sets the price and the pips move it about a tenth. A spell with no
    /// level has no price (it is never for sale). A pool file prices a card by the level of its bazaar lane instead, with the Universal surcharges too (<see cref="EntryPrice"/>).
    /// </summary>
    public static int SpellPrice(Spell spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        int level = spell.Level ?? throw new ArgumentException($"'{spell.Id}' has no level, so it has no price.", nameof(spell));
        return Base(level, Pips(spell)) + (IsAoe(spell) ? AoeSurcharge : 0) + (HasTrapOrBlade(spell) ? TrapBladeSurcharge : 0);
    }

    /// <summary>[file] The price of a bazaar entry at a given lane and pool ("universal" or a school id): the lane sets B, the AoE and trap/blade surcharges apply, the Universal pool adds
    /// its own (+5 more when a school bazaar holds the card too), and a hand-set price for that one lane replaces the whole computed price. Mirrors the website's <c>lanePrice</c>.</summary>
    internal static int EntryPrice(Spell spell, int lane, string pool, RunPools pools)
    {
        if (pools.Price(pool, lane, spell.Id) is int set) return set;
        int p = Base(lane, Pips(spell)) + (IsAoe(spell) ? AoeSurcharge : 0) + (HasTrapOrBlade(spell) ? TrapBladeSurcharge : 0);
        if (string.Equals(pool, "universal", StringComparison.OrdinalIgnoreCase))
            p += UniversalSurcharge + (pools.AnySchoolBazaarHolds(spell.Id) ? UniversalAlsoSchoolSurcharge : 0);
        return p;
    }

    /// <summary>[ours] What a reroll costs when the player has already rerolled <paramref name="rerollsHere"/> times in this bazaar: 20 x (n + 1).</summary>
    public static int RerollPrice(int rerollsHere)
    {
        if (rerollsHere < 0) throw new ArgumentOutOfRangeException(nameof(rerollsHere), rerollsHere, "A count of rerolls is not negative.");
        return RerollStep * (rerollsHere + 1);
    }

    /// <summary>What a spell sells for with no pool file in play: 20% of its price (<see cref="SpellSellShare"/>), half away from zero.</summary>
    public static int SpellSellPrice(Spell spell) => (int)Math.Round(SpellPrice(spell) * SpellSellShare, MidpointRounding.AwayFromZero);

    /// <summary>[rule 5] What a spell sells for in the player's bazaar: 20% of the price the card has in that school's bazaar (its school entry, else its universal entry, else the no-file
    /// price with the surcharges), half away from zero. Without a pool file this is <see cref="SpellSellPrice(Spell)"/>.</summary>
    public static int SpellSellPrice(Run run, ContentPack pack, Spell spell)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(spell);
        return (int)Math.Round(PriceInPlayerBazaar(run, pack, spell) * SpellSellShare, MidpointRounding.AwayFromZero);
    }

    /// <summary>The price the card carries in the player's bazaar for selling (rule 5): its school-bazaar lane if it has one, else its universal-bazaar lane, else the no-file price.</summary>
    private static int PriceInPlayerBazaar(Run run, ContentPack pack, Spell spell)
    {
        if (RunPools.Of(pack) is { } pools)
        {
            if (pools.BazaarSchoolLane(run.School, spell.Id) is int sl) return EntryPrice(spell, sl, run.School, pools);
            if (pools.BazaarUniversalLane(spell.Id) is int ul) return EntryPrice(spell, ul, "universal", pools);
        }
        return SpellPrice(spell);
    }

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
        IReadOnlyList<BazaarOffer> offers;
        if (RunPools.Of(pack) is { } pools)
        {
            // [file, rule 3/10] The entries are bazaar.pools[school] and bazaar.universal at lanes 0..N (lane 0 may be sold). A card the player's school bazaar AND the Universal bazaar both
            // hold is TWO entries: the school one and the dearer Universal one (rule 4's +10 +5) may both be on the shelves, and buying one (Buy matches by id, taking the first on the
            // shelf) leaves the other. The price is by the entry's lane and pool.
            offers = DrawOffers(BazaarEntries(pack, pools, run.School, run.Level), SpellSlots, rng);
        }
        else
        {
            var spells = Rewards.Draw(Rewards.Eligible(pack, run.School, run.Level), SpellSlots, rng);
            offers = spells.Select(s => new BazaarOffer(s, SpellPrice(s))).ToArray();
        }
        return new BazaarStock(offers, RunGear.BazaarPieces(run, node, pack, rerollsHere))
            { Potion = potionBought ? null : PotionPrice(run.Level) };
    }

    /// <summary>[file, rule 3/10] The spells a school's bazaar may sell at this level: for each card, its school-bazaar entry when that bazaar holds it at a lane 0..N (re-levelled to its lane,
    /// priced as a school entry) AND its Universal-bazaar entry when the Universal bazaar holds it at a lane 0..N (priced as a universal entry) — a card in both gives BOTH entries, the
    /// school one first. Card-file order.</summary>
    private static IReadOnlyList<BazaarOffer> BazaarEntries(ContentPack pack, RunPools pools, string school, int level)
    {
        var offers = new List<BazaarOffer>();
        foreach (var s in pack.Spells)
        {
            if (pools.BazaarSchoolLane(school, s.Id) is int sl && sl >= 0 && sl <= level)
                offers.Add(new BazaarOffer(s with { Level = sl }, EntryPrice(s, sl, school, pools)));
            if (pools.BazaarUniversalLane(s.Id) is int ul && ul >= 0 && ul <= level)
                offers.Add(new BazaarOffer(s with { Level = ul }, EntryPrice(s, ul, "universal", pools)));
        }
        return offers;
    }

    /// <summary>Up to <paramref name="count"/> different entries (by position, so two entries of one card may both be drawn), each draw taking one out — the same roll pattern as
    /// <see cref="Rewards.Draw"/>, over bazaar offers rather than spells (offers can share an id, which a by-id map could not).</summary>
    private static IReadOnlyList<BazaarOffer> DrawOffers(IReadOnlyList<BazaarOffer> pool, int count, IRandom rng)
    {
        var left = pool.ToList();
        var picked = new List<BazaarOffer>();
        while (picked.Count < count && left.Count > 0)
        {
            int i = (int)(rng.NextDouble() * left.Count);
            picked.Add(left[i]);
            left.RemoveAt(i);
        }
        return picked;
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
        var bought = pack is null ? Runs.WithCards(paid, new[] { offer.Spell }) : Runs.GainCards(paid, new[] { offer.Spell }, pack, Runs.DefaultDestination(addToDeck));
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
    /// A deck that holds the copy is the caller's to check (gear is sold by <see cref="SellGear"/>). With a <paramref name="pack"/> the sell price is the one in the player's bazaar
    /// (rule 5, <see cref="SpellSellPrice(Run, ContentPack, Spell)"/>); without it, the no-file price (<see cref="SpellSellPrice(Spell)"/>).
    /// </summary>
    public static Deal Sell(Run run, Spell spell, ContentPack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(spell);
        if (run.Collection.GetValueOrDefault(spell.Id) < 1) return new Deal(run, false, $"You have no copy of '{spell.Id}' to sell.");
        if (spell.Level is null) return new Deal(run, false, $"'{spell.Id}' has no level, so it has no price.");

        var collection = new Dictionary<string, int>(run.Collection);
        if (--collection[spell.Id] == 0) collection.Remove(spell.Id);
        int paid = pack is null ? SpellSellPrice(spell) : SpellSellPrice(run, pack, spell);
        return new Deal(run with { Gold = run.Gold + paid, Collection = collection }, true, null);
    }

    /// <summary>[user, 0.8.4.3 E3, U2/GF] One combine the player may make: three copies of <see cref="Base"/> (the A of a card) become one <see cref="Upgrade"/> (a version of it, B or C).</summary>
    public sealed record CombineOption(Spell Base, Spell Upgrade);

    /// <summary>[user, 0.8.4.3 E3, U2/GF] How many copies of a card's A a combine uses up (it gives one upgrade card).</summary>
    public const int CombineCopies = 3;

    /// <summary>
    /// [user, 0.8.4.3 E3, U2/GF] What the player may combine now, at a bazaar or a campfire: for each base card (<see cref="Spell.VersionOf"/> null, <see cref="Spell.HasVersions"/>) of
    /// which the run owns <see cref="CombineCopies"/> or more (<see cref="Run.Collection"/>), one option for each version the pack has of it (<see cref="Spell.VersionOf"/> = its id), so a
    /// card with a B and a C offers two upgrades and the player picks one. A version is never itself combinable. Pack order (the card file), never hash order. Rolls nothing.
    /// </summary>
    public static IReadOnlyList<CombineOption> CombineOptions(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var options = new List<CombineOption>();
        foreach (var a in pack.Spells)
        {
            if (a.VersionOf is not null || !a.HasVersions || run.Collection.GetValueOrDefault(a.Id) < CombineCopies) continue;
            foreach (var v in pack.Spells)
                if (v.VersionOf == a.Id) options.Add(new CombineOption(a, v));
        }
        return options;
    }

    /// <summary>
    /// [user, 0.8.4.3 E3, U2/GF] Combine: <see cref="CombineCopies"/> copies of <paramref name="upgrade"/>'s base card (its A) are used up and one copy of <paramref name="upgrade"/> is
    /// gained, FREE (<see cref="Run.Gold"/> never moves) and with no roll. Refused: not a version of a card in the pack; the run owns fewer than <see cref="CombineCopies"/> of the A.
    /// The three A copies come off <see cref="Run.Collection"/> and, in this order (E3f): the FREE copies (owned and not in the deck) first, then the treasure pile
    /// (<see cref="Deck.SideCards"/>), then the MAIN deck last, so the active main deck is kept as long as it can be. The upgrade joins by <see cref="Runs.GainCards"/> at
    /// <paramref name="dest"/> (Collection, MainDeck or Treasure; a pile that cannot take it leaves it in the collection, <see cref="Runs.WhyStays"/> says why), judged after the A's are
    /// gone, so the room they leave counts. The caller saves the run.
    /// </summary>
    public static Deal Combine(Run run, Spell upgrade, ContentPack pack, CardDestination dest)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(upgrade);
        ArgumentNullException.ThrowIfNull(pack);
        if (upgrade.VersionOf is not { } baseId || pack.AnySpell(baseId) is not { } a || a.VersionOf is not null || pack.AnySpell(upgrade.Id) is null)
            return new Deal(run, false, $"'{upgrade.Id}' is not a version of a card that can be combined.");
        if (run.Collection.GetValueOrDefault(baseId) < CombineCopies)
            return new Deal(run, false, $"Combining takes {CombineCopies} copies of {a.Name} and you have {run.Collection.GetValueOrDefault(baseId)}.");

        var collection = new Dictionary<string, int>(run.Collection);
        if ((collection[baseId] -= CombineCopies) == 0) collection.Remove(baseId);
        var used = run with { Collection = collection };

        if (run.Deck is { } deck)
        {
            int free = Runs.FreeCopies(run, baseId);
            int fromDeck = Math.Max(0, CombineCopies - free);                        // the free copies cover what they can
            int fromTreasure = Math.Min(fromDeck, DeckRules.Copies(deck, baseId, true));   // then the treasure pile
            for (int i = 0; i < fromTreasure; i++) deck = DeckRules.Remove(deck, baseId, true);
            for (int i = 0; i < fromDeck - fromTreasure; i++) deck = DeckRules.Remove(deck, baseId, false);   // the main deck last
            used = used with { Deck = deck };
        }
        return new Deal(Runs.GainCards(used, new[] { upgrade }, pack, dest), true, null);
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
