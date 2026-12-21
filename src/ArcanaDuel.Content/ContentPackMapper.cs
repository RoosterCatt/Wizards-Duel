using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>
/// Maps a VALIDATED <see cref="ContentPackDto"/> to Core records. Precondition: the validator
/// returned no errors, so required fields are present and in range (the <c>!</c>/<c>.Value</c>
/// accesses below rely on that). Spells are always built with the full <see cref="Spell"/>
/// constructor and the pack's explicit <c>targetMode</c> — never Core's mode-inference ctor.
/// Adding a content kind or effect = add a DTO / switch arm here.
/// </summary>
internal static class ContentPackMapper
{
    /// <param name="cardLevels">The level of each card that has no <c>pvpLevel</c> (id to level), or null for none: <see cref="Spell.Level"/>.</param>
    /// <param name="cardLanes">The website pool lane of each pooled card (id to lane), or null for none: a pooled card takes its lane as
    /// <see cref="Spell.Level"/> (and <see cref="Spell.PvPLevel"/> when that stays a valid flag — see <see cref="WithLevels"/>), overriding
    /// <paramref name="cardLevels"/> for that card (U24).</param>
    public static ContentPack Map(ContentPackDto dto, IReadOnlyDictionary<string, int>? cardLevels = null, IReadOnlyDictionary<string, int>? cardLanes = null)
    {
        // Absent/null gear, decks, characters or encounters => empty lists (all optional in the format).
        // Gear and decks are mapped first: characters resolve their gear/deck ids against these lists.
        var gear = (dto.Gear ?? Array.Empty<GearDto?>()).Select(MapGear).ToList();
        var decks = (dto.Decks ?? Array.Empty<DeckDto?>()).Select(MapDeck).ToList();
        var spells = WithLevels(Named(dto.Spells!.Select(MapSpell).ToList()), cardLevels, cardLanes);
        var minionSpells = (dto.MinionSpells ?? Array.Empty<SpellDto?>()).Select(MapSpell).ToList();
        var minions = (dto.Minions ?? Array.Empty<MinionDto?>()).Select(m => MapMinion(m!, id => minionSpells.Find(s => s.Id == id) ?? spells.First(s => s.Id == id))).ToList();
        var shapes = (dto.Shapes ?? Array.Empty<ShapeDto?>()).Select(s => MapShape(s!, id => minionSpells.Find(x => x.Id == id) ?? spells.First(x => x.Id == id))).ToList();
        var bossSpells = (dto.BossSpells ?? Array.Empty<SpellDto?>()).Select(MapSpell).ToList();
        var given = spells.Concat(bossSpells).ToList();
        Spell Given(string id) => given.First(s => s.Id == id);
        spells = spells.Select(s => WithGiven(s, Given, shapes)).ToList();
        bossSpells = bossSpells.Select(s => WithGiven(s, Given, shapes)).ToList();
        Spell CheatSpell(string id) => bossSpells.Find(s => s.Id == id) ?? spells.First(s => s.Id == id);
        return new ContentPack(
            dto.Id!,
            dto.Name!,
            dto.Provenance!,
            dto.Schools!.Select(MapSchool).ToList(),
            WithMinions(spells, minions, shapes))
        {
            Minions = minions,
            MinionSpells = minionSpells,
            BossSpells = bossSpells,
            Shapes = shapes,
            Gear = gear,
            Decks = decks,
            Characters = (dto.Characters ?? Array.Empty<CharacterDto?>()).Select(c => MapCharacter(c, gear, decks, CheatSpell)).ToList(),
            Encounters = (dto.Encounters ?? Array.Empty<EncounterDto?>()).Select(MapEncounter).ToList(),
        };
    }

    /// <summary>The level of the card's level box: its own <c>pvpLevel</c>, else the card-levels map. A version without a <c>pvpLevel</c> of its own
    /// takes its card's level (so a version never says another level than the card it is a version of); one with its own keeps it.
    /// <para>[U24] The website pool lane wins over all of that: a card in <paramref name="cardLanes"/> takes its lane as <see cref="Spell.Level"/> (0 included),
    /// and as <see cref="Spell.PvPLevel"/> too when it is 1+ and the card is PvP-allowed; a lane-0 PvP card means "any level" (null), and a pvp:false card keeps its
    /// own PvP level (the PvP flag is left as the file set it). An unpooled version of a pooled card follows the card's lane. A card in no pool keeps the behaviour above.</para></summary>
    internal static List<Spell> WithLevels(List<Spell> spells, IReadOnlyDictionary<string, int>? cardLevels, IReadOnlyDictionary<string, int>? cardLanes = null)
    {
        int? Own(Spell s) => s.PvPLevel ?? (cardLevels is not null && cardLevels.TryGetValue(s.Id, out int n) ? (int?)n : null);
        int? Lane(Spell s) => cardLanes is not null && cardLanes.TryGetValue(s.Id, out int l) ? l
            : (s.VersionOf is not null && cardLanes is not null && cardLanes.TryGetValue(s.VersionOf, out int lb) ? lb : (int?)null);
        var byId = spells.ToDictionary(s => s.Id);
        for (int i = 0; i < spells.Count; i++)
        {
            var s = spells[i];
            if (Lane(s) is int L)
            {
                // [U24, E7-q3] The box always shows the lane (0 included). The PvP level stays a valid flag: a pvp:false card keeps its own
                // (no PvP flag is invented for it), a lane-0 card means "any level" which is null (the validator forbids pvpLevel 0), else the lane.
                int? pvp = !s.AllowedInPvP ? s.PvPLevel : (L >= 1 ? (int?)L : null);
                spells[i] = s with { Level = L, PvPLevel = pvp };
                continue;
            }
            int? level = s.PvPLevel is null && s.VersionOf is not null && byId.TryGetValue(s.VersionOf, out var card) ? Own(card) : Own(s);
            if (level != s.Level) spells[i] = s with { Level = level };
        }
        return spells;
    }

    private static MinionKind MapMinion(MinionDto m, Func<string, Spell> spell) => new(m.Id!, m.Name!, m.School!, m.Rank!.Value,
        m.Ways!.Select(way => (IReadOnlyList<MinionStep>)way!.Select(s => new MinionStep((s!.Spells ?? Array.Empty<string?>()).Select(id => spell(id!)).ToArray())
        {
            Pick = s.Pick is null ? MinionPick.Any : Enum.Parse<MinionPick>(s.Pick, ignoreCase: true),
            Aim = s.Aim is null ? MinionAim.Wizard : Enum.Parse<MinionAim>(s.Aim, ignoreCase: true),
        }).ToArray()).ToArray());

    private static ShapeKind MapShape(ShapeDto s, Func<string, Spell> spell) => new(s.Id!, s.Name!, s.School!, s.MaxHealth!.Value,
        s.Cards!.SelectMany(c => Enumerable.Repeat(spell(c!.Spell!), c.Copies!.Value)).ToArray())
    {
        Resist = s.Resist is null ? new Dictionary<string, double>() : new Dictionary<string, double>(s.Resist),
        Modifiers = (s.Modifiers ?? Array.Empty<ModifierDto?>()).Select(MapModifier).ToArray(),
        CritChance = s.CritChance ?? 0.0, BlockChance = s.BlockChance ?? 0.0, PowerPipChance = s.PowerPipChance ?? 0.0,
    };

    /// <summary>Puts the minions and shapes into the cards that bring them. They cast cards and cards bring them, so this comes last.</summary>
    private static List<Spell> WithMinions(List<Spell> spells, IReadOnlyList<MinionKind> minions, IReadOnlyList<ShapeKind> shapes)
    {
        SpellEffect Filled(SpellEffect e) => e switch
        {
            SummonEffect s => s with { Kinds = s.Kinds.Select(k => minions.First(m => m.Id == k.Id)).ToArray() },
            OneOfEffect o => new OneOfEffect(o.Of.Select(Filled).ToArray()),
            TradeEffect t => t with { Then = t.Then.Select(Filled).ToArray() },
            ShapeEffect s => s with { Kind = shapes.First(k => k.Id == s.Kind.Id) },
            _ => e,
        };
        return spells.Select(s => s.Effects[0] is ShapeEffect ? s with { Effects = s.Effects.Select(Filled).ToArray() } : !s.Summons.Any() ? s : s with
        {
            Effects = s.Effects.Select(Filled).ToArray(), CasterEffects = s.CasterEffects.Select(Filled).ToArray(),
            MostPips = s.IsX ? s.AllEffects.OfType<SummonEffect>().Max(e => e.Kinds.Count) : null,
        }).ToList();
    }

    /// <summary>Puts the cards a <see cref="GiveCardEffect"/> gives and the shapes of a <see cref="RandomShapeEffect"/> into a spell (boss cheats, 0.8.4.4).</summary>
    private static Spell WithGiven(Spell spell, Func<string, Spell> card, IReadOnlyList<ShapeKind> shapes)
    {
        SpellEffect Filled(SpellEffect e) => e switch
        {
            GiveCardEffect g => g with { Card = card(g.SpellId) },
            RandomShapeEffect r => r with { Of = r.Of.Select(k => shapes.First(x => x.Id == k.Id)).ToArray() },
            OneOfEffect o => new OneOfEffect(o.Of.Select(Filled).ToArray()),
            TradeEffect t => t with { Then = t.Then.Select(Filled).ToArray() },
            _ => e,
        };
        static bool Has(SpellEffect e) => e is GiveCardEffect or RandomShapeEffect || e is OneOfEffect o && o.Of.Any(Has) || e is TradeEffect t && t.Then.Any(Has);
        if (!spell.Effects.Concat(spell.CasterEffects).Concat(spell.Also.SelectMany(p => p.Effects)).Concat(spell.Better?.Effects ?? Array.Empty<SpellEffect>()).Any(Has)) return spell;
        return spell with
        {
            Effects = spell.Effects.Select(Filled).ToArray(),
            CasterEffects = spell.CasterEffects.Select(Filled).ToArray(),
            Also = spell.Also.Select(p => p with { Effects = p.Effects.Select(Filled).ToArray() }).ToArray(),
            Better = spell.Better is { } b ? b with { Effects = b.Effects.Select(Filled).ToArray() } : null,
        };
    }

    private static School MapSchool(SchoolDto? s) =>
        new(s!.Id!, s.Name!, s.Opposes, s.Kind is null ? SchoolKind.Primary : MapKind(s.Kind), s.Identity);

    private static SchoolKind MapKind(string kind) => kind switch
    {
        "primary" => SchoolKind.Primary,
        "astral" => SchoolKind.Astral,
        "shadow" => SchoolKind.Shadow,
        _ => throw new InvalidOperationException($"Unvalidated school kind '{kind}'."),
    };

    private static CharacterDef MapCharacter(CharacterDto? c, IReadOnlyList<Gear> gear, IReadOnlyList<Deck> decks, Func<string, Spell> spell)
    {
        var b = c!.Base!;            // validator: base is required
        var o = c.Overrides;         // null => every override stays null (no override)
        var build = new CharacterBuild(c.Name!, c.School!)
        {
            Level = c.Level ?? 1,
            HealthPerLevel = c.HealthPerLevel ?? 0,
            BaseMaxHealth = b.MaxHealth!.Value,
            BaseStartingPips = b.StartingPips ?? 0,
            BaseStartingPowerPips = b.StartingPowerPips ?? 0,
            BaseAccuracyBonus = b.AccuracyBonus ?? 0.0,
            BaseCritChance = b.CritChance ?? 0.0,
            BaseBlockChance = b.BlockChance ?? 0.0,
            BasePierce = b.Pierce ?? 0.0,
            BasePowerPipChance = b.PowerPipChance ?? 0.0,
            BaseResist = b.Resist is { } br ? new Dictionary<string, double>(br) : new Dictionary<string, double>(),
            BaseDamageBoost = b.DamageBoost ?? 0.0,
            BaseHealingOut = b.HealingOut ?? 0.0,
            BaseHealingIn = b.HealingIn ?? 0.0,
            BaseCritRating = b.CritRating ?? 0.0,
            BaseBlockRating = b.BlockRating ?? 0.0,
            StunImmune = c.StunImmune ?? false,
            Unbeguilable = c.Unbeguilable ?? false,
            Cheats = (c.Cheats ?? Array.Empty<CheatDto?>()).Select(x => MapCheat(x!, spell)).ToList(),
            Gear = (c.Gear ?? Array.Empty<string?>()).Select(id => gear.First(g => g.Id == id!)).ToList(),
            Deck = c.Deck is null ? null : decks.First(d => d.Id == c.Deck),
            MaxHealthOverride = o?.MaxHealth,
            StartingPipsOverride = o?.StartingPips,
            StartingPowerPipsOverride = o?.StartingPowerPips,
            AccuracyBonusOverride = o?.AccuracyBonus,
            CritChanceOverride = o?.CritChance,
            BlockChanceOverride = o?.BlockChance,
            PierceOverride = o?.Pierce,
            PowerPipChanceOverride = o?.PowerPipChance,
            ResistOverride = o?.Resist is { } ro ? new Dictionary<string, double>(ro) : null,
        };
        return new CharacterDef(c.Id!, build, c.Roguelike is { } r
            ? new RoguelikeInfo(Enum.Parse<RoguelikeKind>(r.Kind!, ignoreCase: true), r.Arc!.Value, r.Xp!.Value, r.BandFrom ?? build.Level, r.BandTo ?? build.Level, r.Looks, r.LastRows ?? false)
            : null);
    }

    private static Cheat MapCheat(CheatDto c, Func<string, Spell> spell) => new()
    {
        When = Enum.Parse<CheatWhen>(c.When!, ignoreCase: true),
        Round = c.Round ?? 1,
        Every = c.Every ?? 0,
        By = c.By is null ? CheatBy.Enemy : Enum.Parse<CheatBy>(c.By, ignoreCase: true),
        Kind = c.Kind is null ? CheatKind.Any : Enum.Parse<CheatKind>(c.Kind, ignoreCase: true),
        SpellId = c.Spell,
        OnMe = c.OnMe ?? false,
        OnOthers = c.OnOthers ?? false,
        CasterHas = c.CasterHas is null ? null : Enum.Parse<CombatantEffectKind>(c.CasterHas, ignoreCase: true),
        Below = c.Below ?? 0.0,
        Chance = c.Chance ?? 1.0,
        UnlessHurt = c.UnlessHurt ?? false,
        Spells = (c.Casts ?? Array.Empty<string?>()).Select(id => spell(id!)).ToArray(),
        On = c.On is null ? CheatOn.Self : Enum.Parse<CheatOn>(c.On, ignoreCase: true),
        Change = c.Change is { } ch ? new CheatChange(ch.Factor ?? 1.0, ch.Schools?.Select(s => s!).ToArray()) { ToMe = ch.ToMe ?? false } : null,
        Says = c.Says,
        Once = c.Once ?? false,
        Amount = c.Amount ?? 0,
        CountPerWizard = c.CountPerWizard ?? 1,
        MinEnemies = c.MinEnemies ?? 0,
        SpellIds = c.Spells?.Select(s => s!).ToArray(),
        OneOf = c.OneOf ?? false,
        FromCounted = c.FromCounted ?? false,
        StandIn = c.StandIn ?? 0,
    };

    private static EncounterDef MapEncounter(EncounterDto? e) => new(
        e!.Id!,
        e.Name!,
        e.TeamA!.Select(MapSlot).ToList(),
        e.TeamB!.Select(MapSlot).ToList())
    {
        Format = e.Format == "pvpAlternating" ? DuelFormat.PvPAlternating : DuelFormat.PvE,
    };

    private static EncounterSlot MapSlot(EncounterSlotDto? s) =>
        new(s!.Character!, MapController(s.Controller!)) { Wizard = s.Wizard ?? false };

    private static ControllerKind MapController(string kind) =>
        string.Equals(kind, "ai", StringComparison.OrdinalIgnoreCase) ? ControllerKind.Ai
        : string.Equals(kind, "player", StringComparison.OrdinalIgnoreCase) ? ControllerKind.Player
        : throw new InvalidOperationException($"Unvalidated controller kind '{kind}'.");

    /// <summary>[ours] The kind of a piece whose file says none: our crowns pieces of the pool (<c>custom.gear.&lt;pool&gt;-&lt;slot&gt;-c-l&lt;level&gt;</c>) are uncommon, all others common.
    /// A pool file pushed from the website before 0.8.4.4 has no <c>tier</c>. The one place that reads a kind from an id; a <c>tier</c> in the file wins.</summary>
    internal static GearTier TierById(string id) =>
        System.Text.RegularExpressions.Regex.IsMatch(id, @"^custom\.gear\.[a-z]+-[a-z]+-c-l[0-9]+$") ? GearTier.Uncommon : GearTier.Common;

    internal static Gear MapGear(GearDto? g)
    {
        var m = g!.Modifiers;   // null => all neutral (Core Gear defaults)
        string slot = g.Slot ?? "";
        int level = g.Level ?? 0;
        var itemCards = (m?.ItemCards ?? Array.Empty<DeckCardDto?>()).Select(c => (c!.Spell!, c.Copies!.Value)).ToList();
        // [U22, E5b] A wand's STRIKE card gives Gear.WandHits(level) copies (4, or 5 at level >= 30), whatever the file stored. Only the strike scales:
        // it is the item-card entry with the GREATEST stored copies (ties -> the first). Any OTHER entry (a bundled gift card, e.g. the grand school
        // wands' Death Shield) keeps its stored copies — scaling it would be an unordered balance change (no school lookup is available here, so
        // copies-magnitude is the strike distinguisher for the current data). This is the ONE normalization site: every Gear is built here — the
        // card-file gear array (ContentPackMapper.Map) and the pool file's edited/custom gear (via GearPoolReader.Read) — so the card file and the
        // pool's custom wands agree without us writing the pool file.
        if (slot == "wand" && itemCards.Count > 0)
        {
            int strike = 0;
            for (int i = 1; i < itemCards.Count; i++) if (itemCards[i].Item2 > itemCards[strike].Item2) strike = i;
            itemCards[strike] = (itemCards[strike].Item1, Gear.WandHits(level));
        }
        return new Gear(g.Id!, g.Name!)
        {
            MaxHealth = m?.MaxHealth ?? 0,
            AccuracyBonus = m?.AccuracyBonus ?? 0.0,
            CritChance = m?.CritChance ?? 0.0,
            BlockChance = m?.BlockChance ?? 0.0,
            Pierce = m?.Pierce ?? 0.0,
            PowerPipChance = m?.PowerPipChance ?? 0.0,
            Resist = Copy(m?.Resist),
            DamageBoost = m?.DamageBoost ?? 0.0,
            HealingOut = m?.HealingOut ?? 0.0,
            HealingIn = m?.HealingIn ?? 0.0,
            StartingPips = m?.StartingPips ?? 0,
            StartingPowerPips = m?.StartingPowerPips ?? 0,
            DamageBySchool = Copy(m?.DamageBySchool),
            AccuracyBySchool = Copy(m?.AccuracyBySchool),
            CritBySchool = Copy(m?.CritBySchool),
            BlockBySchool = Copy(m?.BlockBySchool),
            PierceBySchool = Copy(m?.PierceBySchool),
            CritRating = m?.CritRating ?? 0.0,
            BlockRating = m?.BlockRating ?? 0.0,
            CritRatingBySchool = Copy(m?.CritRatingBySchool),
            BlockRatingBySchool = Copy(m?.BlockRatingBySchool),
            StunResist = m?.StunResist ?? 0.0,
            Archmastery = m?.Archmastery ?? 0.0,
            ShadowRating = m?.ShadowRating ?? 0.0,
            PipConversion = m?.PipConversion ?? 0.0,
            PipConversionBySchool = Copy(m?.PipConversionBySchool),
            MaxMana = m?.MaxMana ?? 0,
            DeckSize = m?.DeckSize,
            MaxCopies = m?.MaxCopies,
            MaxSchoolCopies = m?.MaxSchoolCopies,
            Sideboard = m?.Sideboard,
            ItemCards = itemCards,
            Slot = slot,
            School = g.School ?? "",
            SchoolOnly = g.SchoolOnly ?? false,
            Level = level,
            Look = g.Look ?? "",
            Tier = ContentPackValidator.GearTiers.IndexOf(g.Tier ?? "") is var tier && tier >= 0 ? (GearTier)tier : TierById(g.Id!),
        };
    }

    private static Dictionary<string, double> Copy(IReadOnlyDictionary<string, double>? d) => d is null ? new Dictionary<string, double>() : new Dictionary<string, double>(d);

    private static Deck MapDeck(DeckDto? d) => new(
        d!.Id!,
        d.Name!,
        d.School!,
        d.Cards!.Select(MapDeckCard).ToList())
    {
        SideCards = (d.SideDeck ?? Array.Empty<DeckCardDto?>()).Select(MapDeckCard).ToList(),
        MaxCards = d.MaxCards ?? Deck.DefaultMaxCards,
        MaxCopies = d.MaxCopies ?? Deck.DefaultMaxCopies,
        MaxTreasure = d.MaxTreasure ?? Deck.DefaultMaxTreasure,
        MaxSchoolCopies = d.MaxSchoolCopies,
        About = d.About,
    };

    private static DeckCard MapDeckCard(DeckCardDto? c) => new(c!.Spell!, c.Copies!.Value);

    /// <summary>An enchant that changes one certain card knows its name, and a fusion the names of its two.</summary>
    private static List<Spell> Named(List<Spell> spells)
    {
        string Name(string id) => spells.First(s => s.Id == id).Name;
        var versioned = spells.Where(s => s.VersionOf is not null).Select(s => s.VersionOf!).ToHashSet();
        for (int i = 0; i < spells.Count; i++)
        {
            if (versioned.Contains(spells[i].Id)) spells[i] = spells[i] with { HasVersions = true };
            if (spells[i].Fusion is { } f) spells[i] = spells[i] with { Fusion = f with { NameA = Name(f.A), NameB = Name(f.B) } };
            if (spells[i].Effects is [EnchantEffect { From: { } from } e])
                spells[i] = spells[i] with { Effects = new[] { e with { FromName = Name(from) } } };
        }
        return spells;
    }

    internal static Spell MapSpell(SpellDto? s) => new(
        s!.Id!,
        s.Name!,
        s.School!,
        s.PipCost!.Value,
        s.Accuracy!.Value,
        MapMode(s.TargetMode!),
        s.Effects!.Select(e => MapEffect(e!)).ToList())
    {
        AllowedInPvE = s.Pve ?? true,
        AllowedInPvP = s.Pvp ?? true,
        PvPLevel = s.PvpLevel,
        MaxCopies = s.MaxCopies,
        CasterEffects = (s.CasterEffects ?? Array.Empty<EffectDto?>()).Select(e => MapEffect(e!)).ToList(),
        Also = MapParts(s.Also),
        SelfHits = MapHits(s.SelfHits),
        IsX = s.X ?? false,
        MostPips = s.MostPips,
        Fusion = s.Fusion is { } f ? new Fusion(f.Of![0]!, f.Of[1]!, f.School!) { InDecks = f.InDecks ?? false } : null,
        SchoolPips = s.SchoolPips?.ToArray() ?? Array.Empty<string>(),
        ShadowPips = s.ShadowPips ?? 0,
        VersionOf = s.VersionOf, Version = s.Version, UsedUp = s.UsedUp ?? false,
        ItemOnly = s.ItemOnly ?? false, LooksLike = s.LooksLike, Protects = MapProtection(s.Protects),
        Better = MapBetter(s.Better),
        Shares = s.Shares?.Select(x => new Share(x!.Effects!.Select(e => MapEffect(e!)).ToList())
            { CasterEffects = x.CasterEffects?.Select(e => MapEffect(e!)).ToList(), Better = MapBetter(x.Better) }).ToArray() ?? Array.Empty<Share>(),
    };

    private static Better? MapBetter(BetterDto? b) => b is null ? null
        : new Better(b.Needs!.Select(MapNeed).ToList(), b.Effects!.Select(e => MapEffect(e!)).ToList()) { One = b.One ?? false, Also = MapParts(b.Also) };

    private static IReadOnlyList<SpellPart> MapParts(IReadOnlyList<SpellPartDto?>? parts) =>
        (parts ?? Array.Empty<SpellPartDto?>()).Select(p => new SpellPart(MapMode(p!.TargetMode!), p.Effects!.Select(e => MapEffect(e!)).ToList()) { First = p.First ?? false }).ToList();

    /// <summary>Of <c>hanging:&lt;school&gt;</c> in a need's <c>what</c>.</summary>
    internal const string HangingPrefix = "hanging:";

    private static Need MapNeed(NeedDto? n) => new(n!.What!.StartsWith(HangingPrefix, StringComparison.Ordinal) ? Thing.Hanging : Enum.Parse<Thing>(n.What, ignoreCase: true),
        n.Count ?? 1, n.On == "caster")
    {
        School = n.What.StartsWith(HangingPrefix, StringComparison.Ordinal) ? n.What[HangingPrefix.Length..] : null,
        OnEither = n.On == "either",
        Taking = n.Take is { } take ? Enum.Parse<Taking>(take, ignoreCase: true) : Taking.Them,
        AtMost = n.AtMost ?? false,
    };

    private static TargetMode MapMode(string mode) => mode switch
    {
        "singleEnemy" => TargetMode.SingleEnemy,
        "allEnemies" => TargetMode.AllEnemies,
        "selfOrAlly" => TargetMode.SelfOrAlly,
        "self" => TargetMode.Self,
        "allAllies" => TargetMode.AllAllies,
        "ownMinion" => TargetMode.OwnMinion,
        "enemyMinion" => TargetMode.EnemyMinion,
        "selectedEnemies" => TargetMode.SelectedEnemies,
        "otherAlly" => TargetMode.OtherAlly,
        "selectedAllies" => TargetMode.SelectedAllies,
        _ => throw new InvalidOperationException($"Unvalidated targetMode '{mode}'."),
    };

    /// <summary>Absent <c>schools</c> = universal (null); an empty list is also universal (Core treats empty as universal).</summary>
    private static IReadOnlyList<string>? MapSchools(IReadOnlyList<string>? schools) =>
        schools is null or { Count: 0 } ? null : schools.ToList();

    private static IReadOnlyList<DamageEffect> MapHits(IReadOnlyList<EffectDto?>? hits) =>
        hits is null ? Array.Empty<DamageEffect>() : hits.Select(e => (DamageEffect)MapEffect(e!)).ToArray();

    private static Protection MapProtection(string? protects) => protects switch { "helpful" => Protection.Helpful, "harmful" => Protection.Harmful, _ => Protection.None };

    private static Hanging MapHanging(string kind) => Enum.Parse<Hanging>(kind, ignoreCase: true);

    private static Stat MapStat(string name) => Enum.Parse<Stat>(name, ignoreCase: true);

    private static Modifier MapModifier(ModifierDto? m) => new(MapStat(m!.Stat!), m.Percent!.Value, m.School, m.Incoming ?? false) { To = m.To };

    private static AuraEffect MapAura(EffectDto e) => (e.Modifiers is not null || e.PipFromRank is not null
        ? new AuraEffect((e.Modifiers ?? Array.Empty<ModifierDto?>()).Select(MapModifier).ToList(), e.Rounds!.Value)
            { IsForm = e.Form ?? false, PipFromRank = e.PipFromRank ?? 0, PowerFromRank = e.Power ?? false }
        : new AuraEffect(e.OutgoingPercent!.Value, e.IncomingPercent!.Value, e.Rounds!.Value)) with { Step = e.Step ?? 0, DoublePipEvery = e.DoublePipEvery ?? 0 };

    private static SpellEffect MapEffect(EffectDto e) => e.Type switch
    {
        "damage" => (e.Min is { } lo ? new DamageEffect(lo, e.Max!.Value) : new DamageEffect(e.Amount!.Value))
            with { DrainPercent = e.Drain ?? 0.0, School = e.School, Or = MapHits(e.Or), Backfires = e.Backfires ?? 0.0, PerTargetPip = e.PerTargetPip ?? false },
        "heal" => new HealEffect(e.Amount!.Value),
        "blade" => new BladeEffect(e.Percent!.Value, MapSchools(e.Schools)) { PerCharm = e.PerCharm ?? 0.0, MostCharms = e.MostCharms ?? 0 },
        "weakness" => new WeaknessEffect(e.Percent!.Value, MapSchools(e.Schools)) { OnBalance = e.OnBalance },
        "shield" => new ShieldEffect(e.Percent!.Value, MapSchools(e.Schools)) { OnBalance = e.OnBalance },
        "trap" => new TrapEffect(e.Percent!.Value, MapSchools(e.Schools)) { OverTimeOnly = e.OverTimeOnly ?? false },
        "charm" => new CharmEffect(MapStat(e.Stat!), e.Percent!.Value, MapSchools(e.Schools)),
        "dot" => (e.Total is { } all ? DotEffect.Over(all, e.Ticks!.Value) : new DotEffect(e.PerTick!.Value, e.Ticks!.Value))
            with { School = e.School, AtEnd = e.AtEnd ?? false },
        "hot" => e.Total is { } sum ? HotEffect.Over(sum, e.Ticks!.Value) : new HotEffect(e.PerTick!.Value, e.Ticks!.Value),
        "aura" => MapAura(e),
        "auraStep" => new AuraStepEffect(e.Steps!.Select(s => MapAura(s!)).ToList()),
        "casterSchool" => new CasterSchoolEffect(e.BySchool!.ToDictionary(s => s.Key, s => (IReadOnlyList<SpellEffect>)s.Value!.Select(x => MapEffect(x!)).ToList())),
        "global" => new GlobalEffect(e.Modifiers!.Select(MapModifier).ToList()) { HitCap = e.HitCap ?? 0 },
        "dispel" => new DispelEffect(e.Kind switch
        {
            "charm" => DispelKind.Charm,
            "ward" => DispelKind.Ward,
            _ => throw new InvalidOperationException($"Unvalidated dispel kind '{e.Kind}'."),
        }, e.Reach is null ? DispelReach.Newest : Enum.Parse<DispelReach>(e.Reach, ignoreCase: true)),
        "stun" => new StunEffect(e.Rounds ?? 1),
        "stunBlock" => new StunBlockEffect(e.Count ?? 1),
        "prism" => new PrismEffect(e.From!, e.To!, e.Charm ?? false),
        "absorb" => new AbsorbEffect(e.Amount!.Value),
        "counter" => new CounterEffect(e.School!),
        "detonate" => new DetonateEffect(e.Count ?? 1, e.Percent ?? 1.0),
        "activate" => new ActivateEffect(e.Count ?? 1, e.Percent ?? 1.0),
        "swap" => new SwapEffect(Enum.Parse<Thing>(e.What!, ignoreCase: true), e.Count ?? 1),
        "steal" => new StealEffect(MapHanging(e.Kind!), e.Count ?? 1) { Longer = e.Rounds ?? 0 },
        "push" => new PushEffect(MapHanging(e.Kind!), e.Count ?? 1) { School = e.School },
        "cleanse" => new CleanseEffect(MapHanging(e.Kind!), e.Count ?? 1),
        "shorten" => new ShortenEffect(e.Rounds ?? 1),
        "pips" => new PipsEffect(e.Count!.Value) { Power = e.Power ?? false, School = e.School, Shadow = e.Shadow ?? false },
        "healWard" => new HealWardEffect(e.Percent!.Value),
        "lengthen" => new LengthenEffect(e.Kind == "heal", e.Count ?? 1, e.Rounds ?? 1),
        "enchant" when e.Enchant is { } n => new EnchantEffect
        {
            Damage = n.Damage ?? 0, Healing = n.Healing ?? 0, Accuracy = n.Accuracy ?? 0.0, Pierce = n.Pierce ?? 0.0, Blade = n.Blade ?? 0.0, Trap = n.Trap ?? 0.0, Shield = n.Shield ?? 0.0,
            Protects = MapProtection(n.Protects), Cloaks = n.Cloaks ?? false,
            Delay = n.Delay switch { "before" => Delay.Before, "after" => Delay.After, _ => Delay.None }, MorePips = n.MorePips ?? 0,
            From = n.From, Into = n.Into is null ? null : MapSpell(n.Into),
        },
        "openBlades" => new OpenBladesEffect(e.Count ?? 1) { Strength = e.Strength ?? 1.0, OtherSchoolOnly = e.OtherSchool ?? false },
        "loseHealth" => new LoseHealthEffect(e.Percent!.Value),
        "oneOf" => new OneOfEffect(e.Of!.Select(o => MapEffect(o!)).ToList()),
        "trade" => new TradeEffect(e.Needs!.Select(MapNeed).ToList(), e.Times ?? 1, e.Then!.Select(t => MapEffect(t!)).ToList()) { ToCaster = e.ToCaster ?? false, SplitsAt = e.SplitsAt ?? 0 },
        "reshuffle" => new ReshuffleEffect(),
        "summon" => new SummonEffect(e.Minions!.Select(id => new MinionKind(id!, "", "", 1, Array.Empty<IReadOnlyList<MinionStep>>())).ToArray()) { Upgrades = e.Upgrade ?? false },     // filled in at the end
        "sacrifice" => new SacrificeEffect(),
        "restartMinion" => new RestartMinionEffect(),
        "borrow" => new BorrowEffect(e.Count!.Value),
        "swapAll" => new SwapAllEffect(),
        "spike" => new SpikeEffect(e.Percent!.Value, MapSchools(e.Schools)),
        "pact" => new PactEffect(Enum.Parse<Thing>(e.What!, ignoreCase: true), e.Percent!.Value, e.On == "caster"),
        "taunt" => new ThreatEffect(e.Rounds!.Value),
        "pacify" => new ThreatEffect(-e.Rounds!.Value),
        "beguile" => new BeguileEffect(),
        "confuse" => new ConfuseEffect(e.Percent!.Value),
        "guardian" => new GuardianEffect(e.Percent!.Value),
        "absorbToBlade" => new AbsorbToBladeEffect(e.Percent!.Value, e.School!),
        "polymorph" => new ShapeEffect(new ShapeKind(e.Shape!, "", "", 1, Array.Empty<Spell>()), e.Rounds!.Value),      // filled in at the end
        "giveCard" => new GiveCardEffect(e.Spell!),                                                                       // the card is filled in at the end
        "losePips" => new LosePipsEffect(),
        "breakShape" => new BreakShapeEffect(),
        "randomShape" => new RandomShapeEffect(e.Shapes!.Select(id => new ShapeKind(id!, "", "", 1, Array.Empty<Spell>())).ToArray(), e.Rounds!.Value),   // filled in at the end
        _ => throw new InvalidOperationException($"Unvalidated effect type '{e.Type}'."),
    };
}
