using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// Gear in a run (C7): which pieces may appear, what a floor-2 wizard starts with, what a piece costs, the picks of a chest and a dungeon, what the worn
/// deck piece lets the deck editor hold, and the small rules of wearing. A screen asks here and shows what comes back.
/// <para><b>The level band</b> (one helper, <see cref="Pool"/>): only a piece whose level is at or below the event's level (<see cref="EventLevel"/>) ever shows up,
/// and, like a pack (<see cref="Rewards.Pack"/>), one in the band, the level rounded down to <see cref="Rewards.PackBand"/>; a band with nothing in it gives the pieces of
/// the nearest level below it (the default pool file goes up to level 180; one from before 0.8.4.4 stops at 50, so every higher floor offers level 50 pieces then). Only pieces the run's school may wear are in it: universal
/// pieces and the school's own. The five hand-written pieces of the card file have no slot and no level, so they are never offered.</para>
/// <para>Every roll comes from <see cref="RunSeeds.For"/> with a purpose of its own, so no earlier seed moves.</para>
/// </summary>
public static class RunGear
{
    /// <summary>[ours] The chance that a chest or dungeon piece is school gear: 40% against 60% universal, so a school piece is a little rarer than a universal one
    /// (a category with nothing in it gives way to the other). Rolled after the kind (<see cref="CommonChance"/>), within it. Listed for C8.</summary>
    public const double SchoolChance = 0.40;

    /// <summary>[user 2026-12-18, N-q21] The chance that a piece of a chest or a bazaar is common, and of a dungeon's prize. Rolled before the piece; all else is uncommon. [ours] The bought
    /// starting piece is drawn as in a chest, the discount pieces as the other shelves; rare and legendary have no chance of their own yet, so they would come with the uncommon ones.</summary>
    public const double CommonChance = 0.70, DungeonCommonChance = 0.55;

    /// <summary>[E4c] The bazaar's discount pieces are drawn at a seeded percent off in this inclusive range (integer percent, independent per piece).</summary>
    public const int DiscountMinPercent = 25, DiscountMaxPercent = 67;

    /// <summary>[user 2026-12-10, formula A] A piece's base price: this plus <see cref="PricePerLevel"/> x its level.</summary>
    public const int PriceBase = 8;

    /// <summary>[user 2026-12-10, formula A] What each level of a piece adds to its base price.</summary>
    public const int PricePerLevel = 3;

    /// <summary>[user 2026-12-10] Every piece costs this much more than formula A's line, so the first bazaar (row 3) leaves about half a piece after selling cards at 20%.</summary>
    public const decimal PriceFactor = 1.2m;

    /// <summary>[ours] The first floor whose start gets a set, and the level of the card file's set, which is the one for a run without a pool file.</summary>
    public const int StartSetFloor = 2, StartSetLevel = 50;

    /// <summary>The slots, in the order a set is listed.</summary>
    public static readonly IReadOnlyList<string> Slots = new[] { "hat", "robe", "boots", "wand", "athame", "amulet", "ring", "deck" };

    // ---- the level band: ONE helper for the bazaar, chests, dungeons and the start set ----

    /// <summary>The level an event's gear is cut by: the node's level, and never above the wizard's own (a piece the wizard could not wear is no prize).</summary>
    public static int EventLevel(Run run, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        return Math.Min(run.Level, node.Level);
    }

    /// <summary>True for a piece of the gear data: it has a slot and a level (the hand-written pieces of the card file do not).</summary>
    public static bool IsReal(Gear gear) => gear.Slot.Length > 0 && gear.Level >= 1;

    /// <summary>True when a wizard of this school may wear the piece: a universal one, or one of its own school.</summary>
    public static bool FitsSchool(Gear gear, string school) =>
        !gear.SchoolOnly || string.Equals(gear.School, school, StringComparison.OrdinalIgnoreCase);

    /// <summary>The pieces an event of this level may show a wizard of this school, in the card file's order (see the class text). With a pool file that carries gear rows
    /// (<see cref="RunPools.HasGearPools"/>): the pieces of the school's rows and the universal rows whose ROW level is in the band (N rounded down to 10 .. N; none in the band: the
    /// nearest row level below), still filtered by <see cref="FitsSchool"/> and <see cref="IsReal"/>, no duplicates, card-file order then custom.</summary>
    public static IReadOnlyList<Gear> Pool(ContentPack pack, string school, int level)
    {
        ArgumentNullException.ThrowIfNull(pack);
        if (RunPools.Of(pack) is { HasGearPools: true } pools && pools.GearRows(school) is { Count: > 0 } rows)
            return PoolFromRows(pack, rows, school, level);
        // [rule 8] No file, or the file places no gear for the player's school + universal: the game uses its own gear (today's piece-level band).
        var eligible = pack.Gear.Where(g => IsReal(g) && g.Level <= level && FitsSchool(g, school)).ToArray();
        int band = level / Rewards.PackBand * Rewards.PackBand;
        var pool = eligible.Where(g => g.Level >= band).ToArray();
        if (pool.Length == 0 && eligible.Length > 0)
        {
            int nearest = eligible.Max(g => g.Level);
            pool = eligible.Where(g => g.Level == nearest).ToArray();
        }
        return pool;
    }

    /// <summary>[file, rule 6] The pool from the file's gear rows (rowLevel -> piece ids): the rows in the band, else the nearest row level below; the pieces they list that are real and fit
    /// the school, each once, in card-file order (custom pieces, appended to the pack, come last).</summary>
    private static IReadOnlyList<Gear> PoolFromRows(ContentPack pack, IReadOnlyDictionary<int, IReadOnlyList<string>> rows, string school, int level)
    {
        var atOrBelow = rows.Where(r => r.Key <= level).ToArray();
        if (atOrBelow.Length == 0) return Array.Empty<Gear>();
        int band = level / Rewards.PackBand * Rewards.PackBand;
        var inBand = atOrBelow.Where(r => r.Key >= band).ToArray();
        if (inBand.Length == 0)
        {
            int nearest = atOrBelow.Max(r => r.Key);
            inBand = atOrBelow.Where(r => r.Key == nearest).ToArray();
        }
        var want = inBand.SelectMany(r => r.Value).ToHashSet(StringComparer.Ordinal);
        return pack.Gear.Where(g => want.Contains(g.Id) && IsReal(g) && FitsSchool(g, school)).ToArray();
    }

    // ---- what a piece costs ----

    /// <summary>[user 2026-12-18, N-q21] What the kind of a piece does to its price. It took the place of the 1.3 for school gear.</summary>
    public static decimal TierFactor(GearTier tier) => tier switch { GearTier.Common => 1m, GearTier.Uncommon => 1.3m, GearTier.Rare => 1.6m, _ => 2m };

    /// <summary>[user 2026-12-10, formula A] What a piece is worth: round((<see cref="PriceBase"/> + <see cref="PricePerLevel"/> x its level) x <see cref="PriceFactor"/> x
    /// <see cref="TierFactor"/>), half away from zero, rounded once: (8 + 3L) x 1.2 for a common piece. A piece is sold for
    /// <see cref="Bazaar.GearSellShare"/> of this (<see cref="Bazaar.GearSellPrice(int)"/>).</summary>
    public static int Price(Gear gear)
    {
        ArgumentNullException.ThrowIfNull(gear);
        return (int)Math.Round((PriceBase + PricePerLevel * gear.Level) * PriceFactor * TierFactor(gear.Tier), MidpointRounding.AwayFromZero);
    }

    // ---- the rolls ----

    /// <summary>Up to <paramref name="count"/> different pieces of the pool. Each takes its rolls in this order: common (<paramref name="commonChance"/>) or better; with a
    /// <paramref name="schoolChance"/> (chests, dungeons, the starting piece) school gear or universal; then the piece, every one that is left equally likely. A bazaar has no
    /// <paramref name="schoolChance"/>. What is empty gives way to the other, and its roll is made all the same.</summary>
    internal static IReadOnlyList<Gear> DrawByTier(IReadOnlyList<Gear> pool, int count, double commonChance, IRandom rng, double? schoolChance = null)
    {
        var left = pool.ToList();
        var picked = new List<Gear>();
        while (picked.Count < count && left.Count > 0) picked.Add(TakeOne(left, commonChance, rng, schoolChance));
        return picked;
    }

    /// <summary>One piece of <see cref="DrawByTier"/>, taken out of <paramref name="left"/>.</summary>
    private static Gear TakeOne(List<Gear> left, double commonChance, IRandom rng, double? schoolChance = null)
    {
        static List<Gear> OrAll(List<Gear> from, Func<Gear, bool> kind) => from.Where(kind).ToList() is { Count: > 0 } some ? some : from;

        bool common = rng.NextDouble() < commonChance;
        var from = OrAll(left, g => g.Tier == GearTier.Common == common);
        if (schoolChance is { } chance)
        {
            bool school = rng.NextDouble() < chance;
            from = OrAll(from, g => g.SchoolOnly == school);
        }
        var piece = from[(int)(rng.NextDouble() * from.Count)];
        left.Remove(piece);
        return piece;
    }

    /// <summary>[E4b/E4c] The gear a bazaar at this node sells: two rows and a discount list.
    /// <see cref="Row1"/> is the gear row at the event level rounded DOWN to a present row level; <see cref="Row2"/> is the next present row level up (empty when there is none).
    /// <see cref="Discount"/> is the row one step BELOW Row1 (empty when there is none), each piece at its discounted price.</summary>
    public sealed record GearShelf(IReadOnlyList<string> Row1, IReadOnlyList<string> Row2, IReadOnlyList<GearSale> Discount);

    /// <summary>[E4b/E4c] The bazaar's gear after <paramref name="rerollsHere"/> rerolls. With a pool file that carries gear rows the rows come from the file's row levels (purposes
    /// <c>bazaar-gear-row1{n}</c> / <c>bazaar-gear-row2{n}</c>) and the discount from the row one step below (purpose <c>bazaar-discount{n}</c>: for each of the
    /// <see cref="Bazaar.GearDiscountSlots"/> slots, first the piece (<see cref="DrawByTier"/>) then the percent off, in [<see cref="DiscountMinPercent"/>, <see cref="DiscountMaxPercent"/>]). Without those rows the
    /// game's own banded <see cref="Pool"/> fills two rows of <see cref="Bazaar.GearRowSlots"/> and the discount is empty.</summary>
    public static GearShelf BazaarGear(Run run, MapNode node, ContentPack pack, int rerollsHere)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        int level = EventLevel(run, node);
        SeededRandom Rng(string purpose) => new(RunSeeds.For(run.Seed, run.Arc, node.Id, $"{purpose}{rerollsHere}"));

        if (RunPools.Of(pack) is { HasGearPools: true } pools && pools.GearRows(run.School) is { Count: > 0 } rows)
        {
            var levels = rows.Keys.OrderBy(l => l).ToArray();
            var atOrBelow = levels.Where(l => l <= level).ToArray();
            if (atOrBelow.Length == 0) return new GearShelf(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<GearSale>());
            int row1Level = atOrBelow[^1];
            int[] above = levels.Where(l => l > row1Level).ToArray();
            int[] below = levels.Where(l => l < row1Level).ToArray();
            var row1 = DrawByTier(PiecesOfRow(pack, rows[row1Level], run.School), Bazaar.GearRowSlots, CommonChance, Rng("bazaar-gear-row1")).Select(g => g.Id).ToArray();
            var row2 = above.Length > 0
                ? DrawByTier(PiecesOfRow(pack, rows[above[0]], run.School), Bazaar.GearRowSlots, CommonChance, Rng("bazaar-gear-row2")).Select(g => g.Id).ToArray()
                : Array.Empty<string>();
            var discount = below.Length > 0
                ? DrawDiscount(PiecesOfRow(pack, rows[below[^1]], run.School), Bazaar.GearDiscountSlots, Rng("bazaar-discount"))
                : Array.Empty<GearSale>();
            return new GearShelf(row1, row2, discount);
        }

        // [E4b fallback] No file rows for the player's school + universal: today's banded pool fills two rows. Row2 draws from the band with row1's pieces REMOVED, so a piece never lands in
        // both rows (two identical BazaarBuyGear tiles, of which BuyGear would remove only one). Same two seeds/purposes and same order as before — only row2's pool shrinks by row1's picks.
        var band = Pool(pack, run.School, level);
        var r1 = DrawByTier(band, Bazaar.GearRowSlots, CommonChance, Rng("bazaar-gear-row1")).Select(g => g.Id).ToArray();
        var r1Ids = r1.ToHashSet(StringComparer.Ordinal);
        var r2 = DrawByTier(band.Where(g => !r1Ids.Contains(g.Id)).ToArray(), Bazaar.GearRowSlots, CommonChance, Rng("bazaar-gear-row2")).Select(g => g.Id).ToArray();
        return new GearShelf(r1, r2, Array.Empty<GearSale>());
    }

    /// <summary>[E4b] The real, school-fitting pieces named by one gear row, each once, in card-file order (custom pieces last). Same filter as <see cref="PoolFromRows"/>.</summary>
    private static IReadOnlyList<Gear> PiecesOfRow(ContentPack pack, IReadOnlyList<string> ids, string school)
    {
        var want = ids.ToHashSet(StringComparer.Ordinal);
        return pack.Gear.Where(g => want.Contains(g.Id) && IsReal(g) && FitsSchool(g, school)).ToArray();
    }

    /// <summary>[E4c] Up to <paramref name="count"/> different pieces of the pool, each at a seeded percent off: per slot, first the piece (as on the other shelves) then the percent (uniform integer in
    /// [<see cref="DiscountMinPercent"/>, <see cref="DiscountMaxPercent"/>]); discounted price = round(<see cref="Price"/> x (1 - pct/100), away from zero).</summary>
    private static IReadOnlyList<GearSale> DrawDiscount(IReadOnlyList<Gear> pool, int count, IRandom rng)
    {
        var left = pool.ToList();
        var picked = new List<GearSale>();
        while (picked.Count < count && left.Count > 0)
        {
            var g = TakeOne(left, CommonChance, rng);
            int pct = DiscountMinPercent + (int)(rng.NextDouble() * (DiscountMaxPercent - DiscountMinPercent + 1));
            int price = (int)Math.Round(Price(g) * (1 - pct / 100m), MidpointRounding.AwayFromZero);
            picked.Add(new GearSale(g.Id, price));
        }
        return picked;
    }

    /// <summary>The pieces of a chest, one of which may be taken (<see cref="RunEvents.ChestGearChoices"/>). Purpose <c>chest-gear</c>.</summary>
    public static IReadOnlyList<string> ChestPieces(Run run, MapNode node, ContentPack pack)
    {
        var rng = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, "chest-gear"));
        return DrawByTier(Pool(pack, run.School, EventLevel(run, node)), RunEvents.ChestGearChoices, CommonChance, rng, SchoolChance).Select(g => g.Id).ToArray();
    }

    /// <summary>The picks of a dungeon: <see cref="RunEvents.DungeonGearPicks"/> lists of <see cref="RunEvents.DungeonGearChoices"/> pieces, one to take from each. A list has no piece
    /// of the list before it, unless too few are left to fill it (in co-op a take goes by the piece, so a piece in both lists cost the player the second pick). Purpose
    /// <c>dungeon-gear{pick}</c>. A dungeon is paid after its third fight, so the wizard's level may have risen by then: <paramref name="run"/> is as it is then.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> DungeonPieces(Run run, MapNode node, ContentPack pack)
    {
        var pool = Pool(pack, run.School, EventLevel(run, node));
        var left = pool;
        var lists = new List<IReadOnlyList<string>>();
        for (int k = 0; k < RunEvents.DungeonGearPicks; k++)
        {
            var list = DrawByTier(left, RunEvents.DungeonGearChoices, DungeonCommonChance, new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"dungeon-gear{k}")), SchoolChance);
            lists.Add(list.Select(g => g.Id).ToArray());
            left = left.Except(list).ToArray();
            if (left.Count < RunEvents.DungeonGearChoices) left = pool;
        }
        return lists;
    }

    // ---- the start set ----

    /// <summary>[user 2026-12-17, F-q23] The set a start on floor 2 to 5 wears: for each slot one common piece of the pool file's universal row of the floor's start level (50, 100, 130, 170),
    /// the same for every school. [ours] The first common one of the row (the damage piece), and for a slot the row has none for, that of the nearest lower row that has one; a slot
    /// no row has one for is left out. Without universal rows: floor <see cref="StartSetFloor"/> gets the first universal piece of level <see cref="StartSetLevel"/> of the card file
    /// for each slot (the "plain" ones), the other floors nothing. Floor 1 starts with nothing.</summary>
    public static IReadOnlyList<string> StartSet(ContentPack pack, int floor)
    {
        ArgumentNullException.ThrowIfNull(pack);
        if (floor < StartSetFloor) return Array.Empty<string>();
        int level = Arcs.For(floor).StartLevel;
        if (RunPools.Of(pack)?.GearRows("universal") is { Count: > 0 } rows)
        {
            var common = rows.Where(r => r.Key <= level)        // [ours] lower rows fill the slots this row has nothing for; "==" leaves them empty
                .OrderByDescending(r => r.Key).SelectMany(r => r.Value).Select(id => pack.Gear.FirstOrDefault(g => g.Id == id))
                .Where(g => g is not null && IsReal(g) && !g.SchoolOnly && g.Tier == GearTier.Common && g.Level <= level).ToArray();
            return Slots.Select(slot => common.FirstOrDefault(g => g!.Slot == slot)).Where(g => g is not null).Select(g => g!.Id).ToArray();
        }
        if (floor != StartSetFloor) return Array.Empty<string>();
        return Slots.Select(slot => pack.Gear.FirstOrDefault(g => IsReal(g) && !g.SchoolOnly && g.Level == StartSetLevel && g.Slot == slot))
            .Where(g => g is not null).Select(g => g!.Id).ToArray();
    }

    // ---- worn gear ----

    /// <summary>The run's worn gear as the pack has it, in the order worn. [rule 7] An id the pack no longer has (a run holding a piece a newer pool file dropped) is skipped, so the run
    /// stays playable rather than crashing.</summary>
    public static IReadOnlyList<Gear> Worn(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        return Pieces(pack, run.GearWorn);
    }

    /// <summary>The worn piece <paramref name="piece"/> is compared with: the one in its slot. None when the slot is empty or it is that piece itself.</summary>
    public static Gear? WornFor(Run run, ContentPack pack, Gear piece) => Worn(run, pack).FirstOrDefault(g => g.Slot == piece.Slot && g.Id != piece.Id);

    /// <summary>The pieces in the bag that the pack knows, in order. One of the player's own pieces that they took off the website stays in the save, but is nowhere shown or sold.</summary>
    public static IReadOnlyList<Gear> Bag(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        return Pieces(pack, run.GearBag);
    }

    /// <summary>[rule 7] The gear of these ids the pack knows, in order; an id the pack does not have is skipped (kept playable, never a throw).</summary>
    private static IReadOnlyList<Gear> Pieces(ContentPack pack, IReadOnlyList<string> ids) =>
        ids.Select(id => pack.Gear.FirstOrDefault(g => g.Id == id)).Where(g => g is not null).Select(g => g!).ToArray();

    /// <summary>The item cards the worn gear brings into the deck (C7), spell by spell with the copies each piece gives. They are extra
    /// cards: never in the <see cref="Run.Deck"/>, never counted against its limits, never enchanted (<see cref="DuelSetup.ItemCardsOf"/> puts them in the main deck of a duel).
    /// [U11] A card the player switched off (<see cref="Run.ItemCardsOff"/>) is NOT listed: it is not in the deck of the next duel, though the piece that brings it is still worn.</summary>
    public static IReadOnlyList<(Spell Spell, int Copies)> ItemCards(Run run, ContentPack pack) =>
        ItemCardSources(run, pack).Where(s => !IsItemCardOff(run, s.Piece.Id, s.Spell.Id)).Select(s => (s.Spell, s.Copies)).ToArray();

    /// <summary>[W4, read-only] Every item card of the worn gear WITH the piece that brings it, switched off or not, so the deck editor can say where a card comes from and show the ones that are
    /// off (<see cref="IsItemCardOff"/>). No rule: the same pieces and copies as the gear lists, in the order of the gear.</summary>
    public static IReadOnlyList<(Spell Spell, int Copies, Gear Piece)> ItemCardSources(Run run, ContentPack pack) =>
        Worn(run, pack).SelectMany(g => g.ItemCards.Select(ic => (pack.Spell(ic.SpellId), ic.Copies, g))).ToArray();

    /// <summary>[U11, ours] The key of a switched-off item card: the piece that brings it and the card. PER PIECE AND CARD, because that is one tile of the deck editor's bottom row (all the copies
    /// the piece gives of that card): one click switches one tile. Two worn pieces that bring the same card are two tiles and switch apart. A gear id and a spell id never hold a bar.</summary>
    public static string ItemKey(string pieceId, string spellId) => $"{pieceId}|{spellId}";

    private static string PieceOfKey(string key) => key.IndexOf('|') is var bar and >= 0 ? key[..bar] : key;

    /// <summary>True when the player switched this piece's item card off (<see cref="Run.ItemCardsOff"/>).</summary>
    public static bool IsItemCardOff(Run run, string pieceId, string spellId) => run.ItemCardsOff.Contains(ItemKey(pieceId, spellId));

    /// <summary>[U11, ours] Switches one item card of a WORN piece off (it was on) or back on (it was off), and nothing else: the piece stays worn, its stats and health stay, the deck is not touched.
    /// A piece that is not worn, or that does not bring that card, changes nothing (the run comes back as it was).</summary>
    public static Run SwitchItemCard(Run run, ContentPack pack, string pieceId, string spellId)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        if (!ItemCardSources(run, pack).Any(s => s.Piece.Id == pieceId && s.Spell.Id == spellId)) return run;
        string key = ItemKey(pieceId, spellId);
        return run with { ItemCardsOff = run.ItemCardsOff.Contains(key) ? run.ItemCardsOff.Where(k => k != key).ToArray() : run.ItemCardsOff.Append(key).ToArray() };
    }

    // ---- a full set of school gear (0.8.4.2, C9b) ----

    /// <summary>[ours, EX] What a SET is. A "level-L set of school S" is wearing, in EVERY standard slot (<see cref="Slots"/>) for which the gear data has a school-only piece
    /// of school S at level L, a school-only piece of school S at level L. The slots come from the data, not from a list: every school has a school-only piece
    /// for all eight slots (hat, robe, boots, wand, athame, amulet, ring, deck), with more than one to choose from in the athame and ring slots, and any of them counts
    /// (a school has up to 3 athames and 3 rings at level 50, and a wizard wears one of each). A universal piece, a piece of another level or a piece of another
    /// school breaks the set, and so does an empty slot. Only the levels of <see cref="Badges.GearSetLevels"/> are asked about (50, 100, 150, 180); the card file has
    /// gear for level 50 only, the default pool file for all four.</summary>
    public static string? FullSchoolSetWorn(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        // An id the pack does not know is a piece that is not a school piece: it breaks the set, it does not throw.
        var worn = run.GearWorn.Select(id => pack.Gear.FirstOrDefault(g => g.Id == id)).Where(g => g is not null && IsReal(g)).Select(g => g!).ToArray();
        foreach (var piece in worn.Where(g => g.SchoolOnly && g.School.Length > 0 && Array.IndexOf(Badges.GearSetLevels, g.Level) >= 0))
        {
            var slots = Slots.Where(slot => pack.Gear.Any(g => IsReal(g) && g.SchoolOnly && g.Level == piece.Level && g.Slot == slot
                && string.Equals(g.School, piece.School, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (slots.All(slot => worn.Any(w => w.SchoolOnly && w.Slot == slot && w.Level == piece.Level
                    && string.Equals(w.School, piece.School, StringComparison.OrdinalIgnoreCase))))
                return Badges.GearSetKey(piece.School, piece.Level);
        }
        return null;
    }

    /// <summary>Records the full set the run wears, if it wears one, with the player (<see cref="PlayerStore.RecordGearSet"/>): gives the player as they are now, and
    /// <paramref name="saved"/> says the player's file was written (false when there is no full set, it was recorded already, or the file could not be written).
    /// <see cref="RunStore.Save"/> calls it for both games after every save of a run; a screen may call it itself when gear is put on.</summary>
    public static Player RecordSetWorn(PlayerStore players, Player player, Run run, ContentPack pack, out bool saved)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(player);
        saved = false;
        if (!run.EarnsBadges || !Unlocks.Counts(player, run)) return player;          // a run with "Boss cheats" off or without mana
        if (FullSchoolSetWorn(run, pack) is not { } key || (player.GearSetsWorn ?? Array.Empty<string>()).Contains(key, StringComparer.OrdinalIgnoreCase)) return player;
        return players.RecordGearSet(player, key, out saved);
    }

    /// <summary>[task 6.1] Puts every piece the run ever had on the player's list (<see cref="PlayerStore.Found"/>): <see cref="Run.GearFound"/>, and what it wears and carries, for a run from before
    /// that field. Gives the player as they are now; <paramref name="saved"/> false when nothing was new or the file could not be written. Called where <see cref="RecordSetWorn"/> is:
    /// <see cref="RunStore.Save"/> for solo runs, <see cref="ArcanaDuel.Play.Net.Lobby.RecordLocalRunBadges"/> for runs with others. Boss cheats off makes no difference here: a found piece is no badge.</summary>
    public static Player RecordFound(PlayerStore players, Player player, Run run, out bool saved)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(run);
        if (!Unlocks.Counts(player, run)) { saved = false; return player; }
        return players.Found(player, run.GearFound.Concat(run.GearWorn).Concat(run.GearBag), out saved);
    }

    /// <summary>The worn gear's ids for a seat of a plan: null when nothing is worn (a plan with no gear is the plan it always was). [rule 7] An id the pack no longer has is left out, so
    /// the duel's gear step (<see cref="DuelSetup.GearOf"/>, which is loud on an unknown id in a general plan) never sees it and never throws for a run.</summary>
    internal static IReadOnlyList<string>? WornIds(Run run, ContentPack pack)
    {
        var known = run.GearWorn.Where(id => pack.Gear.Any(g => g.Id == id)).ToArray();
        return known.Length > 0 ? known : null;
    }

    /// <summary>[U11] The switched-off item cards for a seat of a plan: null when none (a plan with nothing switched off is the plan it always was).</summary>
    internal static IReadOnlyList<string>? ItemsOff(Run run) => run.ItemCardsOff.Count > 0 ? run.ItemCardsOff : null;

    /// <summary>The wizard's maximum health, in a duel and between duels: the level's own and <see cref="Run.GearHealth"/>, the health of the worn gear.</summary>
    public static int MaxHealth(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return WizardLevels.Exact(run.School, run.Level).Health + run.GearHealth;
    }

    /// <summary>The most mana the wizard can have, in a duel and between duels: the level's own (<see cref="WizardLevels.Mana"/>) and that of the worn pieces the pack knows.</summary>
    public static int MaxMana(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        if (run.ManaOff) return 0;
        return WizardLevels.Mana(run.Level) + Pieces(pack, run.GearWorn).Sum(g => g.MaxMana);
    }

    /// <summary>The mana to show: <see cref="Run.Mana"/>, all of it for null, and never above the most.</summary>
    public static int ManaOf(Run run, ContentPack pack)
    {
        int most = MaxMana(run, pack);
        return run.Mana is { } left ? Math.Min(left, most) : most;
    }

    /// <summary>[ours] The run wearing exactly these pieces: <see cref="Run.GearHealth"/> follows them, and the health moves with it, as much as the gear's health changed
    /// (put a +260 piece on and the wizard has 260 more, take it off and 260 less, never under 1 or over the new maximum), so a wounded wizard stays as wounded.
    /// The mana keeps its percent (user 2026-12-22: 30 of 60 becomes 50 of 100), rounded down and counted from what it was before the first swap (<see cref="Run.ManaShare"/>), so taking a piece off and on again
    /// neither gives nor loses any; a full wizard stays full (null).</summary>
    private static Run Wearing(Run run, ContentPack pack, IReadOnlyList<string> worn, IReadOnlyList<string> bag)
    {
        int gear = Pieces(pack, worn).Sum(g => g.MaxHealth);
        var moved = run with { GearWorn = worn, GearBag = bag, GearHealth = gear };
        // [U11] A piece that is no longer worn takes its switches with it: put on again it brings all its cards.
        if (moved.ItemCardsOff.Any(k => !worn.Contains(PieceOfKey(k)))) moved = moved with { ItemCardsOff = moved.ItemCardsOff.Where(k => worn.Contains(PieceOfKey(k))).ToArray() };
        moved = moved with { Health = Math.Clamp(run.Health + gear - run.GearHealth, 1, MaxHealth(moved)) };
        if (run.ManaOff || run.Mana is null) return moved with { ManaShare = null };
        int now = ManaOf(run, pack), most = MaxMana(run, pack);
        var share = run.ManaShare is { Most: > 0 } kept && Of(kept, most) == now ? kept : new ManaShare(now, most);
        return moved with { Mana = Of(share, MaxMana(moved, pack)), ManaShare = share };

        static int Of(ManaShare share, int most) => share.Most <= 0 ? 0 : (int)((long)share.Mana * most / share.Most);
    }

    /// <summary>[user 2026-12-22, "lets do 5% for now"] The percent of the most mana that comes back after a fight, without a number from the website.</summary>
    public const int ManaBack = 5;

    /// <summary>[user 2026-12-22] The run after a fight it survived, won or fled: a share of its most mana is back (<see cref="RunPools.ManaBack"/>, else <see cref="ManaBack"/> percent; rounded half up), never above the
    /// most. Full is null, as everywhere.</summary>
    internal static Run WithManaBack(Run run, ContentPack pack)
    {
        if (run.ManaOff || run.Mana is null) return run;
        int most = MaxMana(run, pack), percent = RunPools.Of(pack)?.ManaBack ?? ManaBack;
        int then = ManaOf(run, pack) + (most * percent + 50) / 100;
        return run with { Mana = then >= most ? null : then };
    }

    /// <summary>[user 2026-12-22, plan "Decks"] The room for cards and treasure cards a deck piece of a level gives; level 0 is no piece at all. The levels between two steps lie on the line between them (OURS), and
    /// from the last step on it stays. More than the 60 and 25 of a duel deck from level 51 on (user 2026-12-22: 100 and 50 at level 180).</summary>
    private static readonly (int Level, int Cards, int Treasure)[] RoomSteps = { (0, 30, 10), (5, 32, 11), (15, 36, 13), (25, 42, 16), (35, 50, 20), (45, DeckRules.MaxCards, DeckRules.MaxTreasure),
        (50, DeckRules.MaxCards, DeckRules.MaxTreasure), (180, 100, 50) };

    internal static (int Cards, int Treasure) RoomAt(int level)
    {
        var from = RoomSteps.Last(s => s.Level <= Math.Max(level, 0));
        if (RoomSteps.FirstOrDefault(s => s.Level > level) is not { Level: > 0 } to) return (from.Cards, from.Treasure);
        return (Between(from.Cards, to.Cards), Between(from.Treasure, to.Treasure));

        int Between(int a, int b) => a + (2 * (b - a) * (level - from.Level) + (to.Level - from.Level)) / (2 * (to.Level - from.Level));          // half up
    }

    /// <summary>What a deck piece holds: its own numbers (the card file, or set on the website), else those of its level.</summary>
    internal static (int Cards, int Treasure) RoomOf(Gear deck) => RoomAt(deck.Level) is var room ? (deck.DeckSize ?? room.Cards, deck.Sideboard ?? room.Treasure) : default;

    /// <summary>The limits of the run's deck editor (<see cref="DeckLimitsOf"/>). A run from before <see cref="Run.GrowingDeck"/> keeps room for 60 cards and 25 treasure cards.</summary>
    public static DeckLimits Limits(Run run, ContentPack pack)
    {
        var limits = DeckLimitsOf(Worn(run, pack));
        if (run.Career) limits = Careers.CareerGear.With(limits, Worn(run, pack));
        return run.GrowingDeck ? limits : limits with { Cards = Math.Max(limits.Cards, DeckLimits.Standard.Cards), Treasure = Math.Max(limits.Treasure, DeckLimits.Standard.Treasure) };
    }

    /// <summary>[ours, DR] What the worn DECK-slot gear sets: for each of the four limits the highest number any worn deck piece gives. The cards and treasure cards are those of the piece
    /// (<see cref="RoomOf"/>), without one those a run starts with; copies no piece says anything about stay today's (<see cref="DeckLimits.Standard"/>). A piece that gives copies
    /// but no school copies never leaves the school limit below the copies.</summary>
    public static DeckLimits DeckLimitsOf(IEnumerable<Gear> worn)
    {
        var decks = worn.Where(g => g.Slot == "deck").ToArray();
        int Best(Func<Gear, int?> read, int fallback) => decks.Select(read).Where(v => v.HasValue).Select(v => v!.Value).DefaultIfEmpty(fallback).Max();
        var (std, start) = (DeckLimits.Standard, RoomAt(0));
        int copies = Best(g => g.MaxCopies, std.Copies);
        return new DeckLimits(Best(g => RoomOf(g).Cards, start.Cards), copies, Math.Max(Best(g => g.MaxSchoolCopies, std.SchoolCopies), copies), Best(g => RoomOf(g).Treasure, start.Treasure));
    }

    // ---- the small rules of having gear: the bag, wearing, selling ----

    /// <summary>True when the wizard may wear the piece: its level is at or below the wizard's (the bought starting piece of floor 1 counts as level 0, <see cref="Run.StartGear"/>) and, for
    /// school gear, the school is the wizard's.</summary>
    public static bool CanWear(Run run, Gear gear) => IsReal(gear) && (gear.Level <= run.Level || gear.Id == run.StartGear) && FitsSchool(gear, run.School);

    /// <summary>The run with the piece in its bag (a pick of a chest or a dungeon). It is the caller's to save. Every piece a run gains comes through here, so here it is listed as found
    /// (<see cref="Run.GearFound"/>).</summary>
    public static Run Take(Run run, string gearId)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrEmpty(gearId);
        return run with { GearBag = run.GearBag.Append(gearId).ToArray(), GearFound = run.GearFound.Contains(gearId) ? run.GearFound : run.GearFound.Append(gearId).ToArray() };
    }

    /// <summary>[U38, ours] A gained piece (a chest or dungeon pick, a bazaar buy): the run with the piece in the bag (<see cref="Take"/>) and, when <paramref name="equip"/> is on and
    /// <see cref="WearsOnGain"/> says so, worn at once through <see cref="Equip"/> (the one wearing path: gear health follows, the piece worn in that slot goes to the bag). With <paramref name="equip"/>
    /// off, or a piece that stays in the bag, the run is exactly <see cref="Take"/>'s. Changes where the piece sits, never a stat. It is the caller's to save.</summary>
    public static Run Gain(Run run, ContentPack pack, string gearId, bool equip)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var bagged = Take(run, gearId);
        if (!equip || !WearsOnGain(run, pack, gearId)) return bagged;
        var worn = Equip(bagged, pack, gearId);
        return worn.Ok ? worn.Run : bagged;
    }

    /// <summary>[U38, ours] True when a gained piece is worn at once (with the "Equip" choice on): the wizard may wear it (<see cref="CanWear"/>: level and school) and its slot is empty or the piece
    /// is the same level or higher than the one worn there (the highest, if the data ever has more than one worn in a slot). A lower-level piece, or one that cannot be worn, goes to the bag.</summary>
    public static bool WearsOnGain(Run run, ContentPack pack, string gearId)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var gear = pack.Gear.FirstOrDefault(g => g.Id == gearId);
        if (gear is null || !CanWear(run, gear)) return false;
        var inSlot = Worn(run, pack).Where(w => w.Slot == gear.Slot).ToArray();
        return inSlot.Length == 0 || gear.Level >= inSlot.Max(w => w.Level);
    }

    /// <summary>The best piece of the bag for a slot that the wizard can wear (<see cref="CanWear"/>), or null: the highest level, as <see cref="WearsOnGain"/> compares, then the better kind
    /// (<see cref="Gear.Tier"/>), then the first in the bag.</summary>
    public static Gear? BestInBag(Run run, ContentPack pack, string slot) =>
        Bag(run, pack).Where(g => g.Slot == slot && CanWear(run, g)).OrderByDescending(g => g.Level).ThenByDescending(g => g.Tier).FirstOrDefault();

    /// <summary>Wear a piece of the bag: the piece worn in the same slot goes back into the bag. Refused: it is not in the bag; the wizard may not wear it.</summary>
    public static Bazaar.Deal Equip(Run run, ContentPack pack, string gearId)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        int at = run.GearBag.ToList().IndexOf(gearId);
        if (at < 0) return new Bazaar.Deal(run, false, $"'{gearId}' is not in the bag.");
        var gear = pack.GearById(gearId);
        if (!CanWear(run, gear)) return new Bazaar.Deal(run, false, $"A level {run.Level} {run.School} wizard can not wear '{gear.Name}'.");
        var bag = run.GearBag.ToList();
        bag.RemoveAt(at);
        var worn = new List<string>();
        foreach (var id in run.GearWorn)
        {
            // [rule 7] An id the pack no longer has is carried forward untouched rather than throwing on GearById.
            var piece = pack.Gear.FirstOrDefault(g => g.Id == id);
            if (piece is not null && piece.Slot == gear.Slot) bag.Add(id); else worn.Add(id);
        }
        worn.Add(gearId);
        return new Bazaar.Deal(Wearing(run, pack, worn, bag), true, null);
    }

    /// <summary>Take a worn piece off into the bag. Refused when it is not worn.</summary>
    public static Bazaar.Deal Unequip(Run run, ContentPack pack, string gearId)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        int at = run.GearWorn.ToList().IndexOf(gearId);
        if (at < 0) return new Bazaar.Deal(run, false, $"'{gearId}' is not worn.");
        var worn = run.GearWorn.ToList();
        worn.RemoveAt(at);
        return new Bazaar.Deal(Wearing(run, pack, worn, run.GearBag.Append(gearId).ToArray()), true, null);
    }
}
