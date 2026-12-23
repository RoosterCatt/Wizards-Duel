using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One spell for sale and what it costs.</summary>
public sealed record BazaarOffer(Spell Spell, int Price);

/// <summary>[E4b/E4c] One piece of gear for sale and what it costs: a row piece at <see cref="RunGear.Price"/>, or a discount piece at its (lower) discounted price.</summary>
public sealed record GearSale(string Id, int Price);

/// <summary>
/// What a bazaar sells. <see cref="Spells"/> and <see cref="Gear"/> are the FLAT view kept for back-compat (today's single mixed list of up to <see cref="Bazaar.SpellSlots"/> spells; the gear
/// ids, which is <see cref="GearRow1"/> then <see cref="GearRow2"/> then <see cref="GearDiscount"/>). The price of a gear id is in <see cref="GearOffers"/> (a discount piece costs less).
/// <see cref="Potion"/> (P1 note 8) and <see cref="ManaPotion"/>: the prices of the two potions on the shelves, or null when there is none (already bought this visit).
/// <para>[E4a-tabs] WITH a pool file the spells are split into three tabs — <see cref="SchoolSpells"/>, <see cref="UniversalSpells"/>, <see cref="OtherSpells"/> — and <see cref="Spells"/> is
/// their concatenation (school, then universal, then other). WITHOUT a file the three tab lists are empty and only <see cref="Spells"/> is filled (no tab split).</para>
/// </summary>
public sealed record BazaarStock(IReadOnlyList<BazaarOffer> Spells, IReadOnlyList<string> Gear)
{
    /// <summary>[P1 note 8] The price of the one full-health potion on the shelves (<see cref="Bazaar.PotionPrice"/>), or null when it is not offered (already bought this visit).</summary>
    public int? Potion { get; init; }

    /// <summary>[user 2026-12-22] The same for the mana potion (<see cref="Bazaar.ManaPotionPrice"/>); null too in a run without mana (<see cref="Run.ManaOff"/>).</summary>
    public int? ManaPotion { get; init; }

    /// <summary>[E4a-tabs] The player's own school bazaar tab (empty with no file).</summary>
    public IReadOnlyList<BazaarOffer> SchoolSpells { get; init; } = Array.Empty<BazaarOffer>();

    /// <summary>[E4a-tabs] The Universal bazaar tab (empty with no file).</summary>
    public IReadOnlyList<BazaarOffer> UniversalSpells { get; init; } = Array.Empty<BazaarOffer>();

    /// <summary>[E4a-tabs] The other-schools bazaar tab — the union of the six other school bazaars, each card at its lowest other-school lane (empty with no file).</summary>
    public IReadOnlyList<BazaarOffer> OtherSpells { get; init; } = Array.Empty<BazaarOffer>();

    /// <summary>[E4b] The first gear row (up to <see cref="Bazaar.GearRowSlots"/> pieces).</summary>
    public IReadOnlyList<string> GearRow1 { get; init; } = Array.Empty<string>();

    /// <summary>[E4b] The second gear row, one row step above the first (up to <see cref="Bazaar.GearRowSlots"/> pieces).</summary>
    public IReadOnlyList<string> GearRow2 { get; init; } = Array.Empty<string>();

    /// <summary>[E4c] The discount pieces (up to <see cref="Bazaar.GearDiscountSlots"/>), one row step BELOW the first row, each at its seeded discounted price. Empty when there is no row below.</summary>
    public IReadOnlyList<GearSale> GearDiscount { get; init; } = Array.Empty<GearSale>();

    /// <summary>[E4b/E4c] Every gear piece on the shelves with the price to charge for it: the two rows at full <see cref="RunGear.Price"/> then the discount pieces at their discounted price,
    /// in the same order as <see cref="Gear"/>. <see cref="BuyGear"/> charges the first match by id.</summary>
    public IReadOnlyList<GearSale> GearOffers { get; init; } = Array.Empty<GearSale>();
}

/// <summary>
/// The bazaar (spec 5.6): spells at or below the player's level (same rule as <see cref="Rewards"/>), prices mostly by the spell's level and a little by
/// its pips, a reroll that costs more each time, selling, and a heal on arrival. Gear (C7): <see cref="GearSlots"/> pieces at or below the level band
/// (<see cref="RunGear.Pool"/>), dearer by its kind (<see cref="RunGear.Price"/>), sold back for <see cref="GearSellShare"/>. Every roll comes from <see cref="RunSeeds.For"/>.
/// </summary>
public static class Bazaar
{
    /// <summary>[ours] Spells in a bazaar's stock.</summary>
    public const int SpellSlots = 6;

    /// <summary>[user] Gear pieces in a bazaar's stock (spec 5.6). Legacy: since E4b the bazaar shows two rows of <see cref="GearRowSlots"/> plus up to <see cref="GearDiscountSlots"/> discount
    /// pieces; this is kept for the screens that still ask for a flat count.</summary>
    public const int GearSlots = 6;

    /// <summary>[E4b] Pieces in each of the bazaar's two gear rows.</summary>
    public const int GearRowSlots = 4;

    /// <summary>[E4c] Discount pieces drawn from the row one step below the first row.</summary>
    public const int GearDiscountSlots = 2;

    /// <summary>[user 2026-12-10, formula A] The price before pips: this plus <see cref="PricePerLevel"/> for each level of the spell (was 10 + 5 x level).</summary>
    public const int PriceBase = 4;

    /// <summary>[user 2026-12-10, formula A] What each level of a spell adds to its base price.</summary>
    public const int PricePerLevel = 2;

    /// <summary>[ours] The first reroll costs this; each one after it this much more.</summary>
    public const int RerollStep = 20;

    /// <summary>[ours] Selling gear pays this share of its value.</summary>
    public const decimal GearSellShare = 0.30m;

    /// <summary>[user 2026-12-10] Selling a spell pays this share of its price: a 10 gold spell sells for 2 (was 10%).</summary>
    public const decimal SpellSellShare = 0.20m;

    /// <summary>[ours] Arriving heals this share of the maximum health.</summary>
    public const decimal ArriveHeal = 0.20m;

    /// <summary>[ours, user 2026-12-22] The health potion costs 40 + 2 x level, the mana potion half of that.</summary>
    public const int PotionBase = 40, PotionPerLevel = 2, ManaPotionBase = 20, ManaPotionPerLevel = 1;

    /// <summary>What the potion for all the health costs at this run level.</summary>
    public static int PotionPrice(int level) => PotionBase + PotionPerLevel * level;

    /// <summary>What the potion for all the mana costs at this run level.</summary>
    public static int ManaPotionPrice(int level) => ManaPotionBase + ManaPotionPerLevel * level;

    /// <summary>[user 2026-12-10] On top of the base price: this for a spell that hits all enemies, this again for one with a trap or a blade. Both apply always (even with no file).
    /// [E4a] The old Universal +10 / +5 surcharges are GONE: the per-tab factor (<see cref="RunPools.TabFactor"/>) now does that differentiation (school x1.0, universal x1.25, other x1.5).</summary>
    public const int AoeSurcharge = 10, TrapBladeSurcharge = 10;

    /// <summary>[E4d] A bazaar spell slot is a version (B/C) at a probability rising evenly by run level from this at the start of Arc 2 (level 50) to <see cref="VersionChanceEnd"/> at the end
    /// of the final arc (level 180); Arc 1 is always 0. Forward-looking: only Arc 1 has content today.</summary>
    public const double VersionChanceStart = 0.10, VersionChanceEnd = 0.40;

    /// <summary>[E4d] The run level at which <see cref="VersionChanceStart"/> begins (the start of Arc 2) and the level at which <see cref="VersionChanceEnd"/> is reached (the end of Arc 5).</summary>
    public const int VersionChanceStartLevel = 50, VersionChanceEndLevel = 180;

    /// <summary>The pips a card shows on its face: plain pips, school pips and shadow pips, one each.</summary>
    internal static int Pips(Spell spell) => spell.PipCost + spell.SchoolPips.Count + spell.ShadowPips;

    /// <summary>[user 2026-12-10] The spell hits every enemy at once (its primary <see cref="Spell.Mode"/>): +<see cref="AoeSurcharge"/>.</summary>
    internal static bool IsAoe(Spell spell) => spell.Mode == TargetMode.AllEnemies;

    /// <summary>[user 2026-12-10] The spell leaves a trap or a blade anywhere in <see cref="Spell.AllEffects"/>: +<see cref="TrapBladeSurcharge"/>.</summary>
    internal static bool HasTrapOrBlade(Spell spell) => spell.AllEffects.Any(e => e is TrapEffect or BladeEffect);

    /// <summary>[E4d, OURS] The chance a bazaar spell slot is a version (B/C). Arc 1 (the only arc with content today): 0. From Arc 2: a line in the run LEVEL, clamped to
    /// [<see cref="VersionChanceStart"/>, <see cref="VersionChanceEnd"/>] — <c>0.10 + 0.30 x (level - 50) / 130</c>, so level 50 gives 0.10 and level 180 gives 0.40. Gated on the arc (never the
    /// level), because Arc 1 ends at level 50 where Arc 2 starts.</summary>
    internal static double VersionChance(int arc, int level)
    {
        if (arc < 2) return 0.0;
        double p = VersionChanceStart + (VersionChanceEnd - VersionChanceStart) * (level - VersionChanceStartLevel) / (double)(VersionChanceEndLevel - VersionChanceStartLevel);
        return Math.Clamp(p, VersionChanceStart, VersionChanceEnd);
    }

    /// <summary>round(B x (0.9 + 0.1 x pips / 4)), B = 4 + 2 x <paramref name="level"/>, half away from zero: the website's lanePrice base. The surcharges are added on top by the caller.</summary>
    private static int Base(int level, int pips) => (int)Math.Round((PriceBase + PricePerLevel * level) * (0.9m + 0.1m * pips / 4m), MidpointRounding.AwayFromZero);

    /// <summary>
    /// [user 2026-12-10, formula A] round(B x (0.9 + 0.1 x pips / 4)), B = 4 + 2 x the spell's level, half away from zero, then +<see cref="AoeSurcharge"/> for an AoE and
    /// +<see cref="TrapBladeSurcharge"/> for a trap or a blade (both always, with or without a file). So the level sets the price and the pips move it about a tenth. A spell with no
    /// level has no price (it is never for sale). A pool file prices a card by the level of its bazaar lane and the per-tab factor instead (<see cref="EntryPrice"/>); this no-file
    /// price carries no factor.
    /// </summary>
    public static int SpellPrice(Spell spell, Boon? boon = null)
    {
        ArgumentNullException.ThrowIfNull(spell);
        int level = spell.Level ?? throw new ArgumentException($"'{spell.Id}' has no level, so it has no price.", nameof(spell));
        int price = Base(level, Pips(spell)) + (IsAoe(spell) ? AoeSurcharge : 0) + (HasTrapOrBlade(spell) ? TrapBladeSurcharge : 0);
        // [E9] A bazaar boon (G11 Friendly Merchant -20%, B9 Price Gouger +20%) scales the final price; null = unchanged.
        return Boons.BazaarPrice(price, boon);
    }

    /// <summary>[file, E4a] The price of a bazaar entry at a given lane: <c>round(formula x factor, away from zero)</c> where <c>formula = Base(lane, pips) + AoE + trap/blade</c> and the
    /// factor is <paramref name="tab"/>'s (<see cref="RunPools.TabFactor"/>: school x1.0, universal x1.25, other x1.5). A hand-set price <c>bazaar.prices[poolId][lane][id]</c> (keyed on the
    /// source <paramref name="poolId"/> — a school id or "universal") replaces the WHOLE price, factor and all.</summary>
    internal static int EntryPrice(Spell spell, int lane, string poolId, string tab, RunPools pools, Boon? boon = null)
    {
        if (pools.Price(poolId, lane, spell.Id) is int set) return Boons.BazaarPrice(set, boon);
        int formula = Base(lane, Pips(spell)) + (IsAoe(spell) ? AoeSurcharge : 0) + (HasTrapOrBlade(spell) ? TrapBladeSurcharge : 0);
        // [E9] A bazaar boon (G11/B9) scales the lane price; null = unchanged.
        return Boons.BazaarPrice((int)Math.Round(formula * (decimal)pools.TabFactor(tab), MidpointRounding.AwayFromZero), boon);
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
            if (pools.BazaarSchoolLane(run.School, spell.Id) is int sl) return EntryPrice(spell, sl, run.School, "school", pools);
            if (pools.BazaarUniversalLane(spell.Id) is int ul) return EntryPrice(spell, ul, "universal", "universal", pools);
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
    /// does not restock it); its price is <see cref="PotionPrice"/> of the run's level. The mana potion is the same with <paramref name="manaPotionBought"/>.
    /// </summary>
    public static BazaarStock Stock(Run run, MapNode node, ContentPack pack, int rerollsHere = 0, bool potionBought = false, Boon? boon = null, bool manaPotionBought = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        // [E4b/E4c] Gear: two rows plus the discount pieces. GearOffers carries the price to charge each id (rows at full RunGear.Price, discount pieces at their discounted price);
        // the flat Gear list is their ids in the same order (row1, row2, discount), kept for the screens that still read a flat list.
        var shelf = RunGear.BazaarGear(run, node, pack, rerollsHere);
        var gearOffers = shelf.Row1.Concat(shelf.Row2).Select(id => new GearSale(id, RunGear.Price(pack.GearById(id))))
            .Concat(shelf.Discount).ToArray();
        var gearIds = gearOffers.Select(o => o.Id).ToArray();

        BazaarStock stock;
        if (RunPools.Of(pack) is { } pools)
        {
            // [E4a-tabs] Three independent tabs, each drawn from its own category pool with its own seed purpose. [E4d] Each slot may be a version (B/C) at VersionChance(arc, level):
            // Arc 1 excludes every version; from Arc 2 the chance rises by level. A card in both the school and the Universal bazaar is two entries (one per tab, the dearer Universal one),
            // and a card in another school's bazaar is an other-schools entry — buying one (Buy matches the exact offer clicked) leaves the others.
            double p = VersionChance(run.Arc, run.Level);
            var school = DrawTab(SchoolEntries(pack, pools, run), SpellSlots, Rng(run, node, "bazaar-school", rerollsHere), p);
            var universal = DrawTab(UniversalEntries(pack, pools, run), SpellSlots, Rng(run, node, "bazaar-universal", rerollsHere), p);
            var other = DrawTab(OtherEntries(pack, pools, run), SpellSlots, Rng(run, node, "bazaar-other", rerollsHere), p);
            var all = school.Concat(universal).Concat(other).ToArray();
            stock = new BazaarStock(all, gearIds) { SchoolSpells = school, UniversalSpells = universal, OtherSpells = other };
        }
        else
        {
            // No file: today's single mixed list, purpose bazaar{n} (unchanged), no tabs and no version gate (Rewards.Eligible already excludes versions).
            var spells = Rewards.Draw(Rewards.Eligible(pack, run.School, run.Level), SpellSlots, Rng(run, node, "bazaar", rerollsHere));
            stock = new BazaarStock(spells.Select(s => new BazaarOffer(s, SpellPrice(s))).ToArray(), gearIds);
        }
        stock = stock with
        {
            Potion = potionBought ? null : PotionPrice(run.Level), ManaPotion = manaPotionBought || run.ManaOff ? null : ManaPotionPrice(run.Level),
            GearRow1 = shelf.Row1, GearRow2 = shelf.Row2, GearDiscount = shelf.Discount, GearOffers = gearOffers,
        };
        // [E9, P5b] A bazaar boon (G11 Friendly Merchant -20%, B9 Price Gouger +20%) scales the SPELL prices of the shelves (the rule W1 put on SpellPrice/EntryPrice, applied where the shelves
        // are made so a screen only passes the boon in). null, or any boon of another effect, returns the stock untouched, so a solo run's shelves are byte-identical.
        return boon?.Effect == BoonEffect.BazaarPrice ? WithBoonPrices(stock, boon) : stock;
    }

    /// <summary>The shelves with every spell price scaled by the bazaar boon. The tab lists and the flat <see cref="BazaarStock.Spells"/> keep sharing the SAME offer objects (a buy matches the
    /// offer by reference), so a stock with tabs rebuilds the flat list from the scaled tabs, school then universal then other, as <see cref="Stock"/> does.</summary>
    private static BazaarStock WithBoonPrices(BazaarStock stock, Boon boon)
    {
        BazaarOffer Scale(BazaarOffer o) => o with { Price = Boons.BazaarPrice(o.Price, boon) };
        var school = stock.SchoolSpells.Select(Scale).ToArray();
        var universal = stock.UniversalSpells.Select(Scale).ToArray();
        var other = stock.OtherSpells.Select(Scale).ToArray();
        var all = school.Length + universal.Length + other.Length > 0 ? school.Concat(universal).Concat(other).ToArray() : stock.Spells.Select(Scale).ToArray();
        return stock with { Spells = all, SchoolSpells = school, UniversalSpells = universal, OtherSpells = other };
    }

    private static SeededRandom Rng(Run run, MapNode node, string purpose, int rerollsHere) =>
        new(RunSeeds.For(run.Seed, run.Arc, node.Id, $"{purpose}{rerollsHere}"));

    /// <summary>[E4a-tabs] The player's own-school bazaar entries at lanes 0..N (re-levelled to the lane, priced on the school tab, x1.0), card-file order.</summary>
    private static IReadOnlyList<BazaarOffer> SchoolEntries(ContentPack pack, RunPools pools, Run run)
    {
        var offers = new List<BazaarOffer>();
        foreach (var s in pack.Spells)
            if (pools.BazaarSchoolLane(run.School, s.Id) is int sl && sl >= 0 && sl <= run.Level)
                offers.Add(new BazaarOffer(s with { Level = sl }, EntryPrice(s, sl, run.School, "school", pools)));
        return offers;
    }

    /// <summary>[E4a-tabs] The Universal bazaar entries at lanes 0..N (priced on the universal tab, x1.25), card-file order.</summary>
    private static IReadOnlyList<BazaarOffer> UniversalEntries(ContentPack pack, RunPools pools, Run run)
    {
        var offers = new List<BazaarOffer>();
        foreach (var s in pack.Spells)
            if (pools.BazaarUniversalLane(s.Id) is int ul && ul >= 0 && ul <= run.Level)
                offers.Add(new BazaarOffer(s with { Level = ul }, EntryPrice(s, ul, "universal", "universal", pools)));
        return offers;
    }

    /// <summary>[E4a-tabs] The other-schools bazaar entries: the union of the six OTHER school bazaars, each card at its lowest other-school lane (0..N), priced on the other tab (x1.5), and the
    /// hand-set price keyed on the school that holds it. Card-file order.</summary>
    private static IReadOnlyList<BazaarOffer> OtherEntries(ContentPack pack, RunPools pools, Run run)
    {
        var offers = new List<BazaarOffer>();
        foreach (var s in pack.Spells)
            if (pools.OtherSchoolsBazaarLowest(run.School, s.Id) is { } o && o.Lane >= 0 && o.Lane <= run.Level)
                offers.Add(new BazaarOffer(s with { Level = o.Lane }, EntryPrice(s, o.Lane, o.School, "other", pools)));
        return offers;
    }

    /// <summary>[E4a-tabs/E4d] Up to <paramref name="count"/> different entries of one tab (by position, so two entries of one card may both be drawn). Each slot first rolls (when
    /// <paramref name="versionChance"/> &gt; 0 and the pool still has a version) whether it is a version (B/C); then one pick roll from that side. When <paramref name="versionChance"/> is 0 the
    /// versions are left out of the pool entirely (Arc 1), so no gate roll is consumed and no version can appear. Same pick pattern as <see cref="Rewards.Draw"/>.</summary>
    private static IReadOnlyList<BazaarOffer> DrawTab(IReadOnlyList<BazaarOffer> pool, int count, IRandom rng, double versionChance)
    {
        var baseCards = pool.Where(o => o.Spell.VersionOf is null).ToList();
        var versions = versionChance > 0 ? pool.Where(o => o.Spell.VersionOf is not null).ToList() : new List<BazaarOffer>();
        var picked = new List<BazaarOffer>();
        while (picked.Count < count && (baseCards.Count > 0 || versions.Count > 0))
        {
            bool wantVersion = versionChance > 0 && versions.Count > 0 && rng.NextDouble() < versionChance;
            var from = wantVersion ? versions : (baseCards.Count > 0 ? baseCards : versions);
            int i = (int)(rng.NextDouble() * from.Count);
            picked.Add(from[i]);
            from.RemoveAt(i);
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
    /// Buy one copy of <paramref name="offer"/>'s spell. "Stock gone" is checked against <paramref name="stock"/>, the shelves the caller holds: the offer has to be on them
    /// (matched to the exact offer object the caller clicked, else by id for a rebuilt offer, and the price paid is the shelf's own, never the caller's), and a sale takes it off, so the
    /// same offer can not be bought twice from one stock.
    /// Refused: not on the shelves; gold less than the price. On success the price leaves <see cref="Run.Gold"/> and one copy joins <see cref="Run.Collection"/>
    /// (on top of any copies already owned), and <see cref="Deal.Stock"/> is the shelves without it. With a <paramref name="pack"/> and <paramref name="addToDeck"/> (the setting "Add won cards to my deck", P1 note 7) the copy also goes into the run's deck when its limits allow (<see cref="Runs.GainCards"/>). The caller saves the run.
    /// </summary>
    public static Deal Buy(Run run, BazaarStock stock, BazaarOffer offer, ContentPack? pack = null, bool addToDeck = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(offer);
        // [E4a-tabs] Match the EXACT offer the caller clicked, by reference: a card in two tabs (its school entry AND its dearer Universal entry) is two offers that share an id, so matching by id
        // would always take the first (school) one and buy the wrong entry at the wrong price. Both screens pass the stock's own offer object, so the reference match is the normal path. Fall back
        // to the first id match only defensively, for a caller that rebuilt the offer (not one of the stock's own objects).
        int at = -1;
        for (int i = 0; i < stock.Spells.Count && at < 0; i++)
            if (ReferenceEquals(stock.Spells[i], offer)) at = i;
        for (int i = 0; i < stock.Spells.Count && at < 0; i++)
            if (stock.Spells[i].Spell.Id == offer.Spell.Id) at = i;
        if (at < 0) return new Deal(run, false, $"'{offer.Spell.Id}' is not on sale (already bought, or not on these shelves).") { Stock = stock };
        int price = stock.Spells[at].Price;
        if (run.Gold < price) return new Deal(run, false, $"It costs {price} gold and you have {run.Gold}.") { Stock = stock };

        var paid = run with { Gold = run.Gold - price };
        // A won card (P1 note 7): into the collection, and into the deck too when the setting is on and the limits allow (Runs.GainCards). No pack = the collection only, as before.
        var bought = pack is null ? Runs.WithCards(paid, new[] { offer.Spell }) : Runs.GainCards(paid, new[] { offer.Spell }, pack, Runs.DefaultDestination(addToDeck));
        // [E4a-tabs] Remove the sold entry from the flat list and from whichever tab holds that same reference (a no-op on the tabs for a no-file / hand-built stock, whose tabs are empty).
        var removed = stock.Spells[at];
        var left = stock with
        {
            Spells = stock.Spells.Where((_, i) => i != at).ToArray(),
            SchoolSpells = stock.SchoolSpells.Where(o => !ReferenceEquals(o, removed)).ToArray(),
            UniversalSpells = stock.UniversalSpells.Where(o => !ReferenceEquals(o, removed)).ToArray(),
            OtherSpells = stock.OtherSpells.Where(o => !ReferenceEquals(o, removed)).ToArray(),
        };
        return new Deal(bought, true, null) { Stock = left };
    }

    /// <summary>The list without its first element that matches, or the same list when none does.</summary>
    private static IReadOnlyList<T> WithoutFirst<T>(IReadOnlyList<T> list, Func<T, bool> match)
    {
        int at = -1;
        for (int i = 0; i < list.Count && at < 0; i++) if (match(list[i])) at = i;
        return at < 0 ? list : list.Where((_, i) => i != at).ToArray();
    }

    /// <summary>
    /// Buy a piece of gear of the shelves: its id has to be in <paramref name="stock"/>'s gear and the price is the shelf's own (<see cref="BazaarStock.GearOffers"/>, matched by id, first match —
    /// so a discount piece [E4c] costs its discounted price), never the caller's. A piece with no offer falls back to full <see cref="RunGear.Price"/>. Refused: not on the shelves; gold less than
    /// the price. On success the price leaves <see cref="Run.Gold"/>, the piece joins <see cref="Run.GearBag"/> and <see cref="Deal.Stock"/> is the shelves without it (its row or the discount list).
    /// [U38] With <paramref name="equip"/> on (the screen's "Equip" tick) the piece is worn at once when <see cref="RunGear.WearsOnGain"/> says so, else it goes to the bag as before (default off: today's buy).
    /// </summary>
    public static Deal BuyGear(Run run, BazaarStock stock, ContentPack pack, string gearId, bool equip = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(pack);
        if (!stock.Gear.Contains(gearId)) return new Deal(run, false, $"'{gearId}' is not on sale (already bought, or not on these shelves).") { Stock = stock };
        int price = ShelfGearPrice(stock, pack, gearId);
        if (run.Gold < price) return new Deal(run, false, $"It costs {price} gold and you have {run.Gold}.") { Stock = stock };
        bool inRow1 = stock.GearRow1.Contains(gearId);
        var left = stock with
        {
            Gear = WithoutFirst(stock.Gear, id => id == gearId),
            GearOffers = WithoutFirst(stock.GearOffers, o => o.Id == gearId),
            GearRow1 = inRow1 ? WithoutFirst(stock.GearRow1, id => id == gearId) : stock.GearRow1,
            GearRow2 = inRow1 ? stock.GearRow2 : WithoutFirst(stock.GearRow2, id => id == gearId),
            GearDiscount = WithoutFirst(stock.GearDiscount, o => o.Id == gearId),
        };
        return new Deal(RunGear.Gain(run, pack, gearId, equip) with { Gold = run.Gold - price }, true, null) { Stock = left };       // U38: with equip on, worn at once when it fits (else the bag, as before)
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

    /// <summary>[user 2026-12-22] The same for the mana potion: all the mana, and no health.</summary>
    public static Deal BuyManaPotion(Run run, BazaarStock stock)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(stock);
        if (stock.ManaPotion is not int price) return new Deal(run, false, "There is no mana potion on these shelves.") { Stock = stock };
        if (run.Gold < price) return new Deal(run, false, $"The mana potion costs {price} gold and you have {run.Gold}.") { Stock = stock };
        return new Deal(run with { Gold = run.Gold - price, Mana = null }, true, null) { Stock = stock with { ManaPotion = null } };
    }

    /// <summary>The price the shelves ask for a piece of gear: its offer's own (a discount piece [E4c] is cheaper), else the full <see cref="RunGear.Price"/>.</summary>
    private static int ShelfGearPrice(BazaarStock stock, ContentPack pack, string gearId) =>
        stock.GearOffers.FirstOrDefault(o => o.Id == gearId)?.Price ?? RunGear.Price(pack.GearById(gearId));

    /// <summary>
    /// What buying a piece of gear WOULD take off: the piece worn in the new piece's slot that <see cref="RunGear.Gain"/> with <paramref name="equip"/> on swaps into the bag
    /// (<see cref="RunGear.WearsOnGain"/> says the new piece is worn at once and the slot is taken: the highest level worn there, the first on a tie), or null when nothing is worn there, the
    /// new piece stays in the bag (equip off, a lower level, or a piece the wizard cannot wear). <see cref="WouldReplace"/> and <see cref="BuyGearReplacing"/> both use it.
    /// </summary>
    private static Gear? ReplacedBy(Run run, ContentPack pack, string gearId, bool equip)
    {
        if (!equip || !RunGear.WearsOnGain(run, pack, gearId)) return null;
        var slot = pack.GearById(gearId).Slot;
        var inSlot = RunGear.Worn(run, pack).Where(w => w.Slot == slot).ToArray();
        return inSlot.Length == 0 ? null : inSlot.Aggregate((best, next) => next.Level > best.Level ? next : best);
    }

    /// <summary>[N-bazaar item 4b] What buying a shelf piece would sell for the player's choice: the worn <see cref="Old"/> piece it would replace, the <see cref="New"/> piece and the gold the old one
    /// sells for (<see cref="GearSellPrice(int)"/> of its <see cref="RunGear.Price"/>). <see cref="Question"/> is the words the screen asks, the same on both screens.</summary>
    public sealed record GearReplacement(Gear Old, Gear New, int SellPrice)
    {
        public string Question => $"You wear {Old.Name}. Sell it for {SellPrice} gold and wear {New.Name}?";
    }

    /// <summary>
    /// [N-bazaar item 4b] Whether buying <paramref name="gearId"/> of the shelves is a replacement the player should be asked about: the buy would go through (the piece is on the
    /// shelves and the gold covers its price) AND it would take a worn piece off (<see cref="ReplacedBy"/>, with the screen's "Equip" tick as <paramref name="equip"/>). Null otherwise: with the tick off,
    /// a lower-level piece or an empty slot nothing worn is replaced, so there is nothing to ask and the screen buys as always (<see cref="BuyGear"/>, whose refusal also says why a short purse fails).
    /// </summary>
    public static GearReplacement? WouldReplace(Run run, BazaarStock stock, ContentPack pack, string gearId, bool equip)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(pack);
        if (!stock.Gear.Contains(gearId) || run.Gold < ShelfGearPrice(stock, pack, gearId)) return null;
        return ReplacedBy(run, pack, gearId, equip) is { } old ? new GearReplacement(old, pack.GearById(gearId), GearSellPrice(RunGear.Price(old))) : null;
    }

    /// <summary>
    /// [N-bazaar item 4b] The "Yes" of "You wear X. Sell it for N gold and wear Y?": buy the shelf piece as <see cref="BuyGear"/> does with the equip tick on (its own price, the shelves without it,
    /// the new piece worn through <see cref="RunGear.Equip"/>), AND the piece it replaced (<see cref="ReplacedBy"/>, found on the run BEFORE the buy) is sold: it leaves the bag, where the swap
    /// put it, and <see cref="GearSellPrice(int)"/> of its <see cref="RunGear.Price"/> joins <see cref="Run.Gold"/>. Net gold = - shelf price + the old piece's sell price. Only that one piece is sold
    /// (a second piece the data ever had worn in the slot stays in the bag, as <see cref="BuyGear"/> leaves it). Refused as <see cref="BuyGear"/> refuses (not on the shelves; gold short). When nothing is
    /// replaced (empty slot, a lower level, a piece that cannot be worn) nothing is sold and the result is exactly <see cref="BuyGear"/>'s with equip on. The "No" is <see cref="BuyGear"/> itself, unchanged.
    /// </summary>
    public static Deal BuyGearReplacing(Run run, BazaarStock stock, ContentPack pack, string gearId)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(pack);
        var bought = BuyGear(run, stock, pack, gearId, equip: true);
        if (!bought.Ok || ReplacedBy(run, pack, gearId, equip: true) is not { } old || !bought.Run.GearWorn.Contains(gearId)) return bought;
        var bag = bought.Run.GearBag.ToList();
        int at = bag.LastIndexOf(old.Id);                                       // the swap put the old piece at the END of the bag
        if (at < 0) return bought;
        bag.RemoveAt(at);
        return bought with { Run = bought.Run with { GearBag = bag, Gold = bought.Run.Gold + GearSellPrice(RunGear.Price(old)) } };
    }

    /// <summary>
    /// [N-bazaar item 4a] Sell a WORN piece for <see cref="GearSellPrice(int)"/> of its <see cref="RunGear.Price"/>: it comes off through <see cref="RunGear.Unequip"/> (the one wearing path, so the
    /// gear's health leaves with it and the health follows, never under 1; its item-card switches go too) and is NOT left in the bag: the bag is exactly what it was. Refused: it is not worn (or the pack does
    /// not know it). Gold + the sell price; nothing else moves. With <paramref name="equip"/> (the screen's "Equip" tick, which starts as the "Equip new gear" setting says; online it travels with
    /// the sale) the best piece of the bag for the slot is put on instead (<see cref="RunGear.BestInBag"/>, user 2026-12-22), as one change of gear, so the health goes only by the difference.
    /// </summary>
    public static Deal SellWorn(Run run, ContentPack pack, string gearId, bool equip = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        if (!run.GearWorn.Contains(gearId) || pack.Gear.FirstOrDefault(g => g.Id == gearId) is not { } piece) return new Deal(run, false, $"'{gearId}' is not worn.");
        if (equip && RunGear.BestInBag(run, pack, piece.Slot) is { } next)
        {
            var on = RunGear.Equip(run, pack, next.Id);
            if (!on.Ok) return on;
            var bag = on.Run.GearBag.ToList();
            bag.RemoveAt(bag.LastIndexOf(gearId));                              // the swap put the old piece at the END of the bag
            return new Deal(on.Run with { GearBag = bag, Gold = run.Gold + GearSellPrice(RunGear.Price(piece)) }, true, null);
        }
        var off = RunGear.Unequip(run, pack, gearId);
        if (!off.Ok) return off;
        return new Deal(off.Run with { GearBag = run.GearBag, Gold = run.Gold + GearSellPrice(RunGear.Price(piece)) }, true, null);
    }

    /// <summary>
    /// Sell a piece of gear of the BAG for <see cref="GearSellPrice(int)"/> of its <see cref="RunGear.Price"/>. Refused: it is not in the bag. A WORN piece is not in the bag, so this
    /// refuses it: worn pieces are sold by <see cref="SellWorn"/>.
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

    /// <summary>[N-bazaar item 3] The deck (main + treasure) is never sold below this many cards: <see cref="SellFromDeck"/> refuses the last one. There is no formal deck minimum (<see cref="DeckRules.FullEnough"/> is a fill target, not a floor);
    /// the one hard rule is that an empty deck loses the fight on turn one (<see cref="Runs.DeckIsEmpty"/>), so a sale never makes it empty.</summary>
    public const int DeckFloor = 1;

    /// <summary>[Task 7.1] One line of a card tab of the sell list: a card and how many copies of it lie in the pile of that tab.</summary>
    public sealed record SellRow(Spell Spell, int Copies)
    {
        /// <summary>"Name xN", as both screens show it.</summary>
        public string Label => $"{Spell.Name} x{Copies}";
    }

    /// <summary>
    /// [Task 7.1] The cards of one tab of the sell list, by card name then id (never hash order), each with the copies of THAT pile: Collection the copies that are not in the deck (<see cref="Runs.FreeCopies"/>),
    /// Treasure and MainDeck the copies of that pile of the deck. The last card of the deck (main + treasure, <see cref="DeckFloor"/>) is never offered. A spell with no level has no price and is not listed. The
    /// Gear tab holds no cards (<see cref="SellList.Gear"/>); the cards a worn piece brings are not in the run's deck, so they are in no tab.
    /// </summary>
    public static IReadOnlyList<SellRow> SellRows(Run run, ContentPack pack, SellTab tab)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var copies = tab switch
        {
            SellTab.Collection => run.Collection.Keys.Select(id => (Id: id, Copies: Runs.FreeCopies(run, id))),
            SellTab.Treasure or SellTab.MainDeck when run.Deck is { } deck && DeckRules.Count(deck, false) + DeckRules.Count(deck, true) > DeckFloor =>
                DeckRules.Pile(deck, tab == SellTab.Treasure).GroupBy(c => c.SpellId).Select(g => (Id: g.Key, Copies: g.Sum(c => c.Copies))),
            _ => Array.Empty<(string Id, int Copies)>(),
        };
        return copies.Where(c => c.Copies > 0 && pack.AnySpell(c.Id) is { Level: not null }).Select(c => new SellRow(pack.AnySpell(c.Id)!, c.Copies))
            .OrderBy(r => r.Spell.Name).ThenBy(r => r.Spell.Id, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// [N-bazaar item 3, task 7.1] Sell one copy that sits IN THE DECK (the screen asks first: <see cref="SellList.AsksFirst"/>), out of the treasure cards when <paramref name="treasure"/>, else out of the main
    /// deck. Exactly: ONE copy leaves that pile, and the run owns one copy fewer: <see cref="Runs.DeckPool"/>'s count of the card falls by exactly one. Where the collection holds as many copies as the deck
    /// (main + treasure) or more it loses one (a copy sold is not left owned, the entry goes at zero); where it holds fewer (a start-deck card not in the collection yet) it is left alone, the copy sold being
    /// the deck's own. <see cref="Runs.FreeCopies"/> is therefore unchanged. The price is <see cref="SpellSellPrice(Run, ContentPack, Spell)"/> (rule 5, today's number), paid to <see cref="Run.Gold"/>. Refused:
    /// a spell with no level; no copy in that pile; and the sale that would leave the deck (main + treasure) with fewer than <see cref="DeckFloor"/> cards. The caller saves the run.
    /// </summary>
    public static Deal SellFromDeck(Run run, ContentPack pack, Spell spell, bool treasure)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(spell);
        if (spell.Level is null) return new Deal(run, false, $"'{spell.Id}' has no level, so it has no price.");
        if (run.Deck is not { } deck || DeckRules.Copies(deck, spell.Id, treasure) < 1)
            return new Deal(run, false, $"You have no copy of '{spell.Id}' in your {(treasure ? "treasure cards" : "main deck")}.");
        if (DeckRules.Count(deck, false) + DeckRules.Count(deck, true) <= DeckFloor)
            return new Deal(run, false, "That is the last card in your deck. Keep at least one card in it.");

        int inDeck = DeckRules.Copies(deck, spell.Id, false) + DeckRules.Copies(deck, spell.Id, true);
        var collection = new Dictionary<string, int>(run.Collection);
        if (collection.GetValueOrDefault(spell.Id) >= inDeck && --collection[spell.Id] == 0) collection.Remove(spell.Id);       // the collection backs the copy: it is no longer owned
        return new Deal(run with { Gold = run.Gold + SpellSellPrice(run, pack, spell), Collection = collection, Deck = DeckRules.Remove(deck, spell.Id, treasure) }, true, null);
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
