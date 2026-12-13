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
        var special = Special(run, pack, eligible, rng);
        var cards = Draw(eligible.Where(s => !ReferenceEquals(s, special)).ToArray(), PickSize - 1, rng).ToList();
        cards.Insert((int)(rng.NextDouble() * (cards.Count + 1)), special);
        return cards;
    }

    /// <summary>The special card of <see cref="CardPick"/> for this seed (what a test measures); null when nothing is eligible.</summary>
    internal static Spell? SpecialCard(Run run, ContentPack pack, int seed)
    {
        var eligible = Eligible(pack, run.School, run.Level);
        return eligible.Count == 0 ? null : Special(run, pack, eligible, new SeededRandom(seed));
    }

    /// <summary>Rolls the special card out of the eligible cards (not empty): three rolls, always, whatever the pools hold, so the rest of the pick never depends on which way it went.</summary>
    internal static Spell Special(Run run, ContentPack pack, IReadOnlyList<Spell> eligible, IRandom rng)
    {
        double kind = rng.NextDouble(), pool = rng.NextDouble(), at = rng.NextDouble();
        var enchants = eligible.Where(s => s.IsEnchant).ToArray();
        var support = eligible.Where(s => InPackKind(s, SupportKind)).ToArray();
        var own = support.Where(s => string.Equals(s.SchoolId, run.School, StringComparison.OrdinalIgnoreCase)).ToArray();
        // [GC, user 2026-12-11] WITH a pool file the "universal support" side = the SUPPORT cards of the file's Universal pool (any school), not the old schoolless/astral/shadow charm test.
        var charms = RunPools.Of(pack) is { } pools
            ? support.Where(s => pools.UniversalSpellLane(s.Id) is not null).ToArray()
            : support.Where(IsUniversalCharm).ToArray();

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

    /// <summary>[ours, user 2026-12-11, U25] The kind id of a Universal pack: every card of the Universal spell pool (with a file) or the build-time Universal-pool snapshot (without one).</summary>
    public const string UniversalKind = "universal";

    /// <summary>[ours] The kinds of pack a cleared dungeon lets the player choose one of, in this order: the seven schools (all of them, whatever the player's school), Enchantment, Support.</summary>
    public static IReadOnlyList<string> PackKinds { get; } = Spell.SevenSchools.Append(EnchantKind).Append(SupportKind).ToArray();

    /// <summary>What a pack kind is called on a screen: the school's name, "Enchantment", "Support".</summary>
    public static string PackKindName(string kind) => kind switch
    {
        EnchantKind => "Enchantment",
        SupportKind => "Support",
        UniversalKind => "Universal",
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
        return PackFrom(KindPool(run, pack, kind), run.Level, seed);
    }

    /// <summary>The cards a pack kind may give, re-levelled to their lane, at or below the run's level (no draw yet): with a file a school kind is that school's spell pool (lanes 1..N),
    /// Enchantment/Support is every card of that kind in ANY spell pool (the seven and universal) at its lowest lane, Universal is every card of the Universal spell pool at its universal
    /// lane; without a file Universal is the build-time Universal-pool snapshot at the card's own level, else the cards of the kind by school/enchant/support. Versions are never in it.</summary>
    internal static IReadOnlyList<Spell> KindPool(Run run, ContentPack pack, string kind)
    {
        if (RunPools.Of(pack) is { } pools)
        {
            Func<Spell, int?> lane = kind switch
            {
                UniversalKind => s => pools.UniversalSpellLane(s.Id),
                EnchantKind or SupportKind => s => InPackKind(s, kind) ? pools.AnySpellLane(s.Id) : null,
                _ => s => pools.SchoolPoolLane(kind, s.Id),
            };
            return FromPools(pack, lane, run.Level);
        }
        return kind == UniversalKind
            ? pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.VersionOf is null && s.Level is >= 1 && s.Level <= run.Level && SampleContent.UniversalPoolIds.Contains(s.Id)).ToArray()
            : pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.VersionOf is null && s.Level is >= 1 && s.Level <= run.Level && InPackKind(s, kind)).ToArray();
    }

    /// <summary>[ours, U21/E3b] The one Kind Word of a run: it comes from the start pack (<see cref="StartPack"/>) and nowhere else, so the start pack's other cards never hold it.</summary>
    public const string KindWordId = "life.kind-word";

    /// <summary>[ours, U21/E3b] Cards the start pack draws from each of its two pools (the Universal pool's lowest lane, the school's lane 0); with the guaranteed Kind Word the pack is 2 + 2 + 1 = 5.</summary>
    public const int StartPackDrawn = 2;

    /// <summary>
    /// [ours, U21/E3b] The start pack of a new run (5 cards, all kept; shown like a reward pack with the 3-way destination choice, but with NO kind choice): <see cref="StartPackDrawn"/> cards from the
    /// LOWEST lane of the Universal pool (with a file: the file's lowest universal lane, 1 in the live file; without one: the lowest level of the build-time Universal snapshot), then
    /// <see cref="StartPackDrawn"/> cards of the run's OWN school at its lowest lane (with a file: lane 0 of the school's pool; without one: the school's cards of the lowest level), then the one guaranteed
    /// Kind Word (<see cref="KindWordId"/>, last). Kind Word is never one of the four drawn. A lowest lane that holds too few free cards spills into the next lowest one; a card is not taken twice
    /// (a card in both pools goes to the Universal draw first, so the own-school draw takes another), and a pool with nothing left gives fewer than four — the pack is then shorter, never an error.
    /// A pack with no Kind Word card gives none. Rolls come from the one <paramref name="seed"/> (the caller makes it with purpose <c>start-pack</c>) in a fixed order — the Universal draws, then the
    /// own-school draws (one roll per card taken; the Kind Word rolls nothing) — so a reload gives the same cards. Versions are never in it (they are not in <see cref="KindPool"/>).
    /// </summary>
    public static IReadOnlyList<Spell> StartPack(Run run, ContentPack pack, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var rng = new SeededRandom(seed);
        var used = new HashSet<string>(StringComparer.Ordinal) { KindWordId };
        var cards = new List<Spell>();
        cards.AddRange(DrawLowest(KindPool(run, pack, UniversalKind), used, StartPackDrawn, rng));
        cards.AddRange(DrawLowest(KindPool(run, pack, run.School), used, StartPackDrawn, rng));
        if (pack.Spells.FirstOrDefault(s => s.Id == KindWordId) is { } kindWord) cards.Add(kindWord);
        return cards;
    }

    /// <summary>Up to <paramref name="count"/> different free cards (not in <paramref name="used"/>) from the lowest level of the pool, then the next lowest while it falls short; each one taken joins <paramref name="used"/>.</summary>
    private static IReadOnlyList<Spell> DrawLowest(IReadOnlyList<Spell> pool, HashSet<string> used, int count, IRandom rng)
    {
        var picked = new List<Spell>();
        foreach (var level in pool.Where(s => !used.Contains(s.Id)).GroupBy(s => s.Level!.Value).OrderBy(g => g.Key))
        {
            if (picked.Count >= count) break;
            foreach (var card in Draw(level.ToArray(), count - picked.Count, rng))
            {
                picked.Add(card);
                used.Add(card.Id);
            }
        }
        return picked;
    }

    /// <summary>[ours] Cards in a victory pack (U29): a 4-card, level-up-style layout, all kept.</summary>
    public const int VictoryPackSize = 4;

    /// <summary>
    /// [ours, U29/E3d] A victory/win pack as 4 cards laid out like a level-up, for the chosen kind <paramref name="kind"/> (any of <see cref="PackKinds"/> or <see cref="UniversalKind"/>):
    /// LEFT a card of the Universal pool; MIDDLE the highest-lane card of the kind's pool (<see cref="KindPool"/>, ties by the roll); RIGHT another random card of the kind's pool;
    /// 4th (far right) any of the seven schools' pool spells at lane &lt;= the run's level (GG). For <c>kind == </c><see cref="UniversalKind"/> the LEFT/MIDDLE/RIGHT pools are all the Universal
    /// pool; for Enchant/Support the MIDDLE/RIGHT pool is that kind's cards across all pools. No card is offered twice: a slot takes a card not already chosen; a slot whose source holds no
    /// free card is left out, so a pack may hold fewer than four. Rolls come from the one <paramref name="seed"/> in a fixed order (LEFT, MIDDLE, RIGHT, 4th); a slot with no free card consumes
    /// no roll, so a reload gives the same cards. Versions are never in it.
    /// </summary>
    public static IReadOnlyList<Spell> VictoryPack(Run run, ContentPack pack, string kind, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentException.ThrowIfNullOrEmpty(kind);
        var universal = KindPool(run, pack, UniversalKind);
        var ofKind = KindPool(run, pack, kind);
        var seven = SevenSchoolsPool(run, pack);
        var rng = new SeededRandom(seed);
        var used = new HashSet<string>(StringComparer.Ordinal);

        Spell? Pick(IReadOnlyList<Spell> pool)
        {
            var free = pool.Where(s => !used.Contains(s.Id)).ToArray();
            if (free.Length == 0) return null;
            var pick = free[(int)(rng.NextDouble() * free.Length)];
            used.Add(pick.Id);
            return pick;
        }
        Spell? PickTop(IReadOnlyList<Spell> pool)
        {
            var free = pool.Where(s => !used.Contains(s.Id)).ToArray();
            if (free.Length == 0) return null;
            int top = free.Max(s => s.Level!.Value);
            var best = free.Where(s => s.Level == top).ToArray();
            var pick = best[(int)(rng.NextDouble() * best.Length)];
            used.Add(pick.Id);
            return pick;
        }

        var cards = new List<Spell>();
        foreach (var slot in new[] { Pick(universal), PickTop(ofKind), Pick(ofKind), Pick(seven) })
            if (slot is not null) cards.Add(slot);
        return cards;
    }

    /// <summary>The cards of ANY of the seven schools' reward pools at or below the run's level, re-levelled to their lowest lane across those pools (the 4th slot of a <see cref="VictoryPack"/>).
    /// Without a file: the cards of a seven-school school at their own level. Versions are never in it.</summary>
    internal static IReadOnlyList<Spell> SevenSchoolsPool(Run run, ContentPack pack)
    {
        if (RunPools.Of(pack) is { } pools)
        {
            int? Lane(Spell s)
            {
                int? best = null;
                foreach (var school in Spell.SevenSchools)
                    if (pools.SchoolPoolLane(school, s.Id) is int l && (best is null || l < best)) best = l;
                return best;
            }
            return FromPools(pack, Lane, run.Level);
        }
        return pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.VersionOf is null && s.Level is >= 1 && s.Level <= run.Level
            && Spell.SevenSchools.Contains(s.SchoolId, StringComparer.OrdinalIgnoreCase)).ToArray();
    }

    /// <summary>[ours, U26/E3c, banked E3c] The seeded "other" pack kind a received pack offers beside Universal and a school of the player's choice: a pick from <see cref="PackKinds"/> (the
    /// seven schools, Enchantment, Support) that is not the run's own school — a genuine third flavour (Universal is not in <see cref="PackKinds"/>, so never the other). The caller makes
    /// <paramref name="seed"/> with a purpose of its own, so the other is stable across the whole choice and a reload rolls the same one.</summary>
    public static string OtherKind(Run run, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        var candidates = PackKinds.Where(k => !string.Equals(k, run.School, StringComparison.OrdinalIgnoreCase)).ToArray();
        return candidates[(int)(new SeededRandom(seed).NextDouble() * candidates.Length)];
    }

    /// <summary>[ours, U26/E3c] The kind ids a received pack (victory, dungeon or story; not the start pack) lets the player choose among, in screen order: Universal, the seven schools (a
    /// school of the player's choice), then the seeded <see cref="OtherKind"/> when it adds a kind not already shown (Enchantment or Support; when the other rolls a school it is already in
    /// the seven, so the set holds it once). Exactly these — this replaces the dungeon's old up-to-nine list. A caller offers only the kinds that actually give cards.</summary>
    public static IReadOnlyList<string> PackChoiceKinds(Run run, int seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        var kinds = new List<string> { UniversalKind };
        kinds.AddRange(Spell.SevenSchools);
        string other = OtherKind(run, seed);
        if (!kinds.Contains(other, StringComparer.OrdinalIgnoreCase)) kinds.Add(other);
        return kinds;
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
            : pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.VersionOf is null && s.Level is >= 1 && s.Level <= level && AllowedTo(s, school)).ToArray();

    /// <summary>The rewardable cards whose <paramref name="lane"/> is a level 0..<paramref name="level"/>, each re-levelled to its lane (so the pack band and <see cref="SchoolSpell"/> top go
    /// by the lane, not the card's own level). Card-file order (the pack is walked in order). Lane 0 IS given (user ruling 2026-12-10, rule 1): a card the file places at lane 0 —
    /// a blank-level card — is eligible alongside the rest.</summary>
    private static IReadOnlyList<Spell> FromPools(ContentPack pack, Func<Spell, int?> lane, int level) =>
        pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.VersionOf is null)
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
