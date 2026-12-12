using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// The spell cards a win gives (spec 5.5). Below level 10 the player picks 1 of 3; from level 10 a pack may drop instead (<see cref="PackChance"/>),
/// and when none drops the pick is the same. A card is offered only if it is <b>rewardable</b> (it goes in decks and has a level box number, the rule of
/// C1's <c>CardLevelTests</c>), is at or below the level, and is allowed to the school: the player's own school or a <i>universal</i> one (an astral or
/// shadow card, which any wizard may use; the seven main schools are not). No card above the level is ever given, and a pool that holds fewer
/// cards than asked gives what there is (an empty pool gives an empty list, never an error).
/// The callers make the <c>seed</c> with <see cref="RunSeeds.For"/> (<c>RunSeeds.For(run.Seed, run.Arc, node.Id, "reward")</c>), so a reload gives the same cards.
/// </summary>
public static class Rewards
{
    /// <summary>[user] Cards in a pick.</summary>
    public const int PickSize = 3;

    /// <summary>[ours] Cards in a pack (you keep all of them).</summary>
    public const int PackSize = 5;

    /// <summary>[user] Packs can drop from this level up; below it the chance is 0.</summary>
    public const int PackFromLevel = 10;

    /// <summary>[ours] The pack chance at <see cref="PackFromLevel"/>, in percent. The curve rises linearly from here.</summary>
    public const int PackPercentAtTen = 10;

    /// <summary>[user] The pack chance at level 180, in percent.</summary>
    public const int PackPercentAtMax = 80;

    /// <summary>[ours] A pack's level band is this wide: the level rounded down to a multiple of it.</summary>
    public const int PackBand = 10;

    /// <summary>The chance that a win drops a pack: 0 below level 10, 0.10 at 10, rising in a straight line to 0.80 at 180 (and 0.80 above).</summary>
    public static double PackChance(int level)
    {
        if (level < PackFromLevel) return 0;
        int at = Math.Min(level, RunLevels.MaxLevel);
        return (PackPercentAtTen + (double)(PackPercentAtMax - PackPercentAtTen) * (at - PackFromLevel) / (RunLevels.MaxLevel - PackFromLevel)) / 100;
    }

    /// <summary>True when this win drops a pack instead of a pick: the level allows one and the roll of <paramref name="seed"/> is under <see cref="PackChance"/>.</summary>
    public static bool PackDrops(Run run, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        double chance = PackChance(run.Level);
        return chance > 0 && new SeededRandom(RunSeeds.For(seed, run.Arc, 0, "packdrops")).NextDouble() < chance;
    }

    /// <summary>[ours, P1 note 12, banked] With an enchantment card to be had, the special slot of a pick is one: this share of the time, a support card the rest.</summary>
    public const double SpecialEnchantChance = 0.50;

    /// <summary>[ours, P1 note 12, banked] The special support card is one of the player's own school this share of the time, a <see cref="IsUniversalCharm"/> the rest.</summary>
    public const double SpecialOwnSchoolChance = 0.80;

    /// <summary>
    /// Up to 3 different cards the player may take one of: rewardable, <c>Level</c> at or below the run's level, of the run's school or universal (<see cref="Eligible"/>).
    /// One of them is the SPECIAL slot, a support or enchantment card (P1 note 12, user 2026-12-09): when an enchantment card is eligible, an enchantment
    /// <see cref="SpecialEnchantChance"/> of the time and a support card the rest; else always a support card. The support card is <see cref="SpecialOwnSchoolChance"/> of the time
    /// one of the player's own school, the rest a <see cref="IsUniversalCharm"/>; an empty one gives way to the other, and when there is no support card at all the slot is an
    /// ordinary eligible card. The other two are drawn from the rest of the eligible cards as before. Fewer than three eligible cards give what there is.
    /// Every roll comes from the one <paramref name="seed"/>, in a fixed order (what kind of special card, which pool, which card, then the other cards, then the place of the special
    /// one in the row), so a reload gives the same cards. Packs and the dungeon's school spell do not use this.
    /// </summary>
    public static IReadOnlyList<Spell> CardPick(Run run, ContentPack pack, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var eligible = Eligible(pack, run.School, run.Level);
        if (eligible.Count == 0) return Array.Empty<Spell>();
        var rng = new SeededRandom(seed);
        var special = Special(run, eligible, rng);
        var cards = Draw(eligible.Where(s => !ReferenceEquals(s, special)).ToArray(), PickSize - 1, rng).ToList();
        cards.Insert((int)(rng.NextDouble() * (cards.Count + 1)), special);
        return cards;
    }

    /// <summary>The special card of <see cref="CardPick"/> for this seed (what a test measures); null when nothing is eligible.</summary>
    internal static Spell? SpecialCard(Run run, ContentPack pack, int seed)
    {
        var eligible = Eligible(pack, run.School, run.Level);
        return eligible.Count == 0 ? null : Special(run, eligible, new SeededRandom(seed));
    }

    /// <summary>Rolls the special card out of the eligible cards (not empty): three rolls, always, whatever the pools hold, so the rest of the pick never depends on which way it went.</summary>
    private static Spell Special(Run run, IReadOnlyList<Spell> eligible, IRandom rng)
    {
        double kind = rng.NextDouble(), pool = rng.NextDouble(), at = rng.NextDouble();
        var enchants = eligible.Where(s => s.IsEnchant).ToArray();
        var support = eligible.Where(s => InPackKind(s, SupportKind)).ToArray();
        var own = support.Where(s => string.Equals(s.SchoolId, run.School, StringComparison.OrdinalIgnoreCase)).ToArray();
        var charms = support.Where(IsUniversalCharm).ToArray();

        Spell[] from;
        if (enchants.Length > 0 && kind < SpecialEnchantChance) from = enchants;
        else
        {
            var (first, second) = pool < SpecialOwnSchoolChance ? (own, charms) : (charms, own);
            from = first.Length > 0 ? first : second;
        }
        if (from.Length == 0) from = eligible.ToArray();      // no support or enchantment card to be had: an ordinary card
        return from[(int)(at * from.Length)];
    }

    /// <summary>
    /// [rule 9, user 2026-12-10, level-ups ONLY] The up-to-three cards a LEVEL-UP offers the player one of, in order: LEFT a random Universal card (with a pool file: a card of the file's
    /// Universal pool, of any school, that the school pool does not also hold — user 2026-12-11; without one: a card of a school that is not one of the seven), eligible at its lane 0..N;
    /// MIDDLE the highest-lane own-school spell (with a file: of the school's pool; ties broken by the roll); RIGHT a random own-school spell that is not the middle one. A slot with no card of its own to fill it is filled by another random own-school spell not already taken; a slot that still has
    /// nothing is left out, so a pick may hold fewer than three. Rolls come from the one <paramref name="seed"/> (the caller makes it with purpose <c>levelreward{level}</c>) in a
    /// fixed order — LEFT's universal roll, MIDDLE's tie roll, RIGHT's roll, then the fills in slot order (left, middle, right) for the empty ones; a slot whose source pool is empty
    /// consumes no roll — so a reload gives the same cards. A win's own reward is unchanged (<see cref="CardPick"/>). Works with and without a pool file: without one, Universal is the
    /// non-seven-school set, own-school is the card's school, and the lane is the card's own level.
    /// </summary>
    public static IReadOnlyList<Spell> LevelUpPick(Run run, ContentPack pack, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var eligible = Eligible(pack, run.School, run.Level);
        Spell[] universal, own;
        if (RunPools.Of(pack) is { } pools)
        {
            // [user 2026-12-11] With a file: Universal = the cards the file's Universal pool gives (any school), own = the school pool's cards. A card in both is the school's (rule 1).
            universal = eligible.Where(s => pools.SchoolPoolLane(run.School, s.Id) is null).ToArray();
            own = eligible.Where(s => pools.SchoolPoolLane(run.School, s.Id) is not null).ToArray();
        }
        else
        {
            universal = eligible.Where(s => !Spell.SevenSchools.Contains(s.SchoolId, StringComparer.OrdinalIgnoreCase)).ToArray();
            own = eligible.Where(s => string.Equals(s.SchoolId, run.School, StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        var rng = new SeededRandom(seed);

        Spell? left = universal.Length > 0 ? universal[(int)(rng.NextDouble() * universal.Length)] : null;
        Spell? middle = null;
        if (own.Length > 0)
        {
            int top = own.Max(s => s.Level!.Value);
            var best = own.Where(s => s.Level == top).ToArray();
            middle = best[(int)(rng.NextDouble() * best.Length)];
        }
        var rest = own.Where(s => !ReferenceEquals(s, middle)).ToArray();
        Spell? right = rest.Length > 0 ? rest[(int)(rng.NextDouble() * rest.Length)] : null;

        // Assemble left, middle, right in order; an empty slot takes another random own-school spell not already chosen or reserved by the other slots (so no card is offered twice).
        var reserved = new[] { left, middle, right }.Where(s => s is not null).Select(s => s!).ToList();
        var cards = new List<Spell>();
        foreach (var slot in new[] { left, middle, right })
        {
            var pick = slot;
            if (pick is null)
            {
                var free = own.Where(s => !reserved.Any(r => ReferenceEquals(r, s))).ToArray();
                pick = free.Length > 0 ? free[(int)(rng.NextDouble() * free.Length)] : null;
                if (pick is not null) reserved.Add(pick);
            }
            if (pick is not null) cards.Add(pick);
        }
        return cards;
    }

    /// <summary>[ours, P1 note 12] A "universal" trap, blade, weakness or shield: a card that costs at most one pip (<see cref="Spell.PipCost"/>) and holds nothing but those four, each either
    /// not tied to a school (<c>Schools</c> empty: it works against, or boosts, every school) or on a card of a school that is not one of the seven (astral and shadow cards, which any wizard may have).</summary>
    public static bool IsUniversalCharm(Spell spell)
    {
        if (spell.PipCost > 1) return false;
        var effects = spell.AllEffects.ToArray();
        if (effects.Length == 0) return false;
        bool universalSchool = !Spell.SevenSchools.Contains(spell.SchoolId, StringComparer.OrdinalIgnoreCase);
        return effects.All(e => e switch
        {
            TrapEffect t => universalSchool || NoSchool(t.Schools),
            BladeEffect b => universalSchool || NoSchool(b.Schools),
            WeaknessEffect w => universalSchool || NoSchool(w.Schools),
            ShieldEffect s => universalSchool || NoSchool(s.Schools),
            _ => false,
        });
    }

    private static bool NoSchool(IReadOnlyList<string>? schools) => schools is null || schools.Count == 0;

    /// <summary>
    /// A pack of 5 cards, all kept. The band is the level rounded down to 10 (level 47: band 40): the pack holds cards whose level is in the band, up to the
    /// run's level, so a level 47 wizard never gets a card of 48. Different cards while the band has enough of them, then repeats. A band with no card
    /// gives the cards of the nearest level below it instead. Nothing eligible at all gives an empty pack.
    /// </summary>
    public static IReadOnlyList<Spell> Pack(Run run, ContentPack pack, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        return PackFrom(Eligible(pack, run.School, run.Level), run.Level, seed);
    }

    /// <summary>The five cards of a pack out of the cards that may be given (already at or below <paramref name="level"/>): the band of the level, else the nearest level below, different cards first, then repeats.</summary>
    private static IReadOnlyList<Spell> PackFrom(IReadOnlyList<Spell> eligible, int level, int seed)
    {
        var rng = new SeededRandom(seed);
        int band = level / PackBand * PackBand;
        var pool = eligible.Where(s => s.Level >= band).ToArray();
        if (pool.Length == 0 && eligible.Count > 0)
        {
            int nearest = eligible.Max(s => s.Level!.Value);
            pool = eligible.Where(s => s.Level == nearest).ToArray();
        }
        var cards = Draw(pool, PackSize, rng).ToList();
        while (cards.Count < PackSize && pool.Length > 0)
            cards.Add(pool[(int)(rng.NextDouble() * pool.Length)]);
        return cards;
    }

    /// <summary>[ours, user 2026-12-09, banked EU] The kind id of the enchantment pack and of the support pack of a dungeon; the other seven kinds are the seven schools by id.</summary>
    public const string EnchantKind = "enchant", SupportKind = "support";

    /// <summary>[ours] The kinds of pack a cleared dungeon lets the player choose one of, in this order: the seven schools (all of them, whatever the player's school), Enchantment, Support.</summary>
    public static IReadOnlyList<string> PackKinds { get; } = Spell.SevenSchools.Append(EnchantKind).Append(SupportKind).ToArray();

    /// <summary>What a pack kind is called on a screen: the school's name, "Enchantment", "Support".</summary>
    public static string PackKindName(string kind) => kind switch
    {
        EnchantKind => "Enchantment",
        SupportKind => "Support",
        _ => char.ToUpperInvariant(kind[0]) + kind[1..],
    };

    /// <summary>True when the card belongs in a pack of this kind: a school pack holds the cards of that school, Enchantment the cards that enchant (any school), Support the cards without a damage
    /// or damage-over-time effect that are not enchants (any school; wards, charms, heals, globals, traps).</summary>
    public static bool InPackKind(Spell spell, string kind) => kind switch
    {
        EnchantKind => spell.IsEnchant,
        SupportKind => !spell.IsEnchant && !spell.AllEffects.Any(e => e is DamageEffect or DotEffect),
        _ => string.Equals(spell.SchoolId, kind, StringComparison.OrdinalIgnoreCase),
    };

    /// <summary>
    /// A pack of 5 cards of one kind (<see cref="PackKinds"/>) for the dungeon prize: like <see cref="Pack"/> (the band of the level, up to the run's level, the nearest level below when the band
    /// has none, different cards first) but the pool is every rewardable card of the kind, <i>not</i> only the player's school: a card the school cannot deck still enters the collection.
    /// A kind with no card at or below the level gives an empty pack (the dungeon then does not offer it).
    /// </summary>
    public static IReadOnlyList<Spell> PackOfKind(Run run, ContentPack pack, string kind, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentException.ThrowIfNullOrEmpty(kind);
        if (RunPools.Of(pack) is { } pools)
        {
            // [file] A school kind = that school's spell pool (lanes 1..N); Enchantment/Support = every card of that kind in ANY spell pool (the seven and universal), at its lowest lane.
            Func<Spell, int?> lane = kind is EnchantKind or SupportKind
                ? s => InPackKind(s, kind) ? pools.AnySpellLane(s.Id) : null
                : s => pools.SchoolPoolLane(kind, s.Id);
            return PackFrom(FromPools(pack, lane, run.Level), run.Level, seed);
        }
        var eligible = pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 && s.Level <= run.Level && InPackKind(s, kind)).ToArray();
        return PackFrom(eligible, run.Level, seed);
    }

    /// <summary>The spell of the player's own school (not a universal one) at the run's level, or the nearest level below it; ties by the roll. Null when the school has none.</summary>
    public static Spell? SchoolSpell(Run run, ContentPack pack, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var own = Eligible(pack, run.School, run.Level).Where(s => string.Equals(s.SchoolId, run.School, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (own.Length == 0) return null;
        int top = own.Max(s => s.Level!.Value);
        var best = own.Where(s => s.Level == top).ToArray();
        return best[(int)(new SeededRandom(seed).NextDouble() * best.Length)];
    }

    /// <summary>Every card that may be given to this school at this level, in the card file's order. An item card (<see cref="Spell.ItemOnly"/>, only gear grants it) is never one.
    /// With a pool file (<see cref="RunPools"/>): the cards in <c>spells.pools[school]</c> and <c>spells.universal</c> at lanes 1..N, each re-levelled to its lane (the school pool wins
    /// when a card sits in both). Without it: today's rule (the card's own level, the school's own cards and universal ones).</summary>
    internal static IReadOnlyList<Spell> Eligible(ContentPack pack, string school, int level) =>
        RunPools.Of(pack) is { } pools
            ? FromPools(pack, s => pools.SpellLane(school, s.Id), level)
            : pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 && s.Level <= level && AllowedTo(s, school)).ToArray();

    /// <summary>The rewardable cards whose <paramref name="lane"/> is a level 0..<paramref name="level"/>, each re-levelled to its lane (so the pack band and <see cref="SchoolSpell"/> top go
    /// by the lane, not the card's own level). Card-file order (the pack is walked in order). Lane 0 IS given (user ruling 2026-12-10, rule 1): a card the file places at lane 0 —
    /// a blank-level card — is eligible alongside the rest.</summary>
    private static IReadOnlyList<Spell> FromPools(ContentPack pack, Func<Spell, int?> lane, int level) =>
        pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly)
            .Select(s => (Spell: s, Lane: lane(s)))
            .Where(t => t.Lane is int l && l >= 0 && l <= level)
            .Select(t => t.Spell with { Level = t.Lane })
            .ToArray();

    /// <summary>The school's own cards, and universal ones: those of a school that is not one of the seven.</summary>
    private static bool AllowedTo(Spell spell, string school) =>
        string.Equals(spell.SchoolId, school, StringComparison.OrdinalIgnoreCase)
        || !Spell.SevenSchools.Contains(spell.SchoolId, StringComparer.OrdinalIgnoreCase);

    /// <summary>Up to <paramref name="count"/> different cards from the pool, each draw taking one out.</summary>
    internal static IReadOnlyList<Spell> Draw(IReadOnlyList<Spell> pool, int count, IRandom rng)
    {
        var left = pool.ToList();
        var picked = new List<Spell>();
        while (picked.Count < count && left.Count > 0)
        {
            int i = (int)(rng.NextDouble() * left.Count);
            picked.Add(left[i]);
            left.RemoveAt(i);
        }
        return picked;
    }
}
