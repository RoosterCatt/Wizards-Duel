namespace ArcanaDuel.Content;

// JSON-facing shapes for a content pack. These are plain System.Text.Json-deserializable records:
// every field is nullable so that a MISSING field is detectable by the validator (and reported by
// name) instead of silently becoming 0 / "". Core types carry no serialization concerns; the
// mapper turns a validated DTO tree into Core records.

/// <summary>Top-level pack: <c>{ id, name, provenance, schools[], spells[], gear[]?, decks[]?, characters[]?, encounters[]?, minions[]?, minionSpells[]?, shapes[]?, bossSpells[]? }</c>. The last eight are optional (absent or null = none).</summary>
public sealed record ContentPackDto(
    string? Id,
    string? Name,
    string? Provenance,
    IReadOnlyList<SchoolDto?>? Schools,
    IReadOnlyList<SpellDto?>? Spells,
    IReadOnlyList<GearDto?>? Gear = null,
    IReadOnlyList<DeckDto?>? Decks = null,
    IReadOnlyList<CharacterDto?>? Characters = null,
    IReadOnlyList<EncounterDto?>? Encounters = null,
    IReadOnlyList<MinionDto?>? Minions = null,
    IReadOnlyList<SpellDto?>? MinionSpells = null,
    IReadOnlyList<ShapeDto?>? Shapes = null,
    IReadOnlyList<SpellDto?>? BossSpells = null);

/// <summary><c>{ id, name, school, maxHealth, cards, resist?, modifiers?, critChance?, blockChance?, powerPipChance? }</c>: what a <c>polymorph</c>
/// turns a wizard into. Its cards may be spells that only minions and shapes have.</summary>
public sealed record ShapeDto(string? Id, string? Name, string? School, int? MaxHealth, IReadOnlyList<DeckCardDto?>? Cards,
    IReadOnlyDictionary<string, double>? Resist = null, IReadOnlyList<ModifierDto?>? Modifiers = null,
    double? CritChance = null, double? BlockChance = null, double? PowerPipChance = null);

/// <summary><c>{ id, name, school, rank, ways }</c>: what a <c>summon</c> brings. Each way is a list of steps, one for each turn.</summary>
public sealed record MinionDto(string? Id, string? Name, string? School, int? Rank, IReadOnlyList<IReadOnlyList<MinionStepDto?>?>? Ways);

/// <summary><c>{ spells?, pick?, aim? }</c>. Absent <c>spells</c> = a rest. <c>pick</c>: <c>any</c> (absent), <c>new</c> or <c>first</c>.
/// <c>aim</c> of good spells: <c>wizard</c> (absent), <c>either</c> or <c>self</c>.</summary>
public sealed record MinionStepDto(IReadOnlyList<string?>? Spells = null, string? Pick = null, string? Aim = null);

/// <summary>
/// <c>{ id, name, opposes?, kind?, identity? }</c>. The last three are optional (absent = no opposition, kind
/// <c>primary</c>, no identity text).
/// </summary>
public sealed record SchoolDto(string? Id, string? Name, string? Opposes = null, string? Kind = null, string? Identity = null);

/// <summary>
/// <c>{ id, name, school, pipCost, accuracy, targetMode, effects[], pve?, pvp?, pvpLevel?, casterEffects?[], maxCopies?, also?[],
/// selfHits?[], x?, schoolPips?[], better?, fusion?, shares?[], shadowPips?, versionOf?, version?, usedUp?, itemOnly?, looksLike?, protects? }</c>. The rest after <c>effects</c> is optional (absent = allowed in PvE, allowed in PvP, no PvP level, nothing lands on the caster, no card
/// limit on copies in a main deck, no further parts, no damage to the caster, not an X card, no school pips needed,
/// nothing it does instead, not made out of two other cards, no version of another card, comes back with a reshuffle). <c>itemOnly</c> (C7): only gear grants the card
/// (never in a deck, treasure, shop, reward or draft); <c>looksLike</c> (a spell id): it wears that spell's drawing, which is not a version of it. Absent = a normal card with its own drawing.
/// <c>protects</c> (<c>helpful</c> or <c>harmful</c>): the first removal takes only the protection of the charms and wards it leaves.
/// </summary>
public sealed record SpellDto(
    string? Id,
    string? Name,
    string? School,
    int? PipCost,
    double? Accuracy,
    string? TargetMode,
    IReadOnlyList<EffectDto?>? Effects,
    bool? Pve = null,
    bool? Pvp = null,
    int? PvpLevel = null,
    IReadOnlyList<EffectDto?>? CasterEffects = null,
    int? MaxCopies = null,
    IReadOnlyList<SpellPartDto?>? Also = null,
    IReadOnlyList<EffectDto?>? SelfHits = null,
    bool? X = null,
    IReadOnlyList<string>? SchoolPips = null,
    BetterDto? Better = null,
    FusionDto? Fusion = null,
    IReadOnlyList<ShareDto?>? Shares = null,
    int? ShadowPips = null,
    string? VersionOf = null,
    string? Version = null,
    bool? UsedUp = null,
    int? MostPips = null,
    bool? ItemOnly = null,
    string? LooksLike = null,
    string? Protects = null);

/// <summary><c>{ effects, casterEffects?, better? }</c>: what a card on <c>selectedEnemies</c> or <c>selectedAllies</c> does when it lands on two, three or four. Absent <c>casterEffects</c> =
/// those of the card; absent <c>better</c> = none.</summary>
public sealed record ShareDto(IReadOnlyList<EffectDto?>? Effects, IReadOnlyList<EffectDto?>? CasterEffects = null, BetterDto? Better = null);

/// <summary><c>{ of: [spell, spell], school, inDecks? }</c>: a wizard of this school makes the card out of these two in a duel. Absent <c>inDecks</c> =
/// that is the only way to get it.</summary>
public sealed record FusionDto(IReadOnlyList<string?>? Of, string? School, bool? InDecks = null);

/// <summary><c>{ needs, effects, one?, also? }</c>: what the spell does instead when the needs are met.</summary>
public sealed record BetterDto(IReadOnlyList<NeedDto?>? Needs, IReadOnlyList<EffectDto?>? Effects, bool? One = null, IReadOnlyList<SpellPartDto?>? Also = null);

/// <summary><c>{ what, count?, on?, take?, atMost? }</c>: so many of something on the target (or <c>on: caster</c>, or both together, the caster's first: <c>on: either</c>). Absent = one, and it is
/// taken (<c>take</c>: <c>nothing</c> or <c>all</c>).</summary>
public sealed record NeedDto(string? What, int? Count = null, string? On = null, string? Take = null, bool? AtMost = null);

/// <summary><c>{ targetMode, effects, first? }</c>: a further part of a spell, on all enemies or all allies.</summary>
public sealed record SpellPartDto(string? TargetMode, IReadOnlyList<EffectDto?>? Effects, bool? First = null);

/// <summary>
/// A tagged effect: <c>{ "type": "...", ...fields }</c>. One flat shape carries the union of every
/// effect's fields; which ones are required for a given <see cref="Type"/> (and which are not
/// allowed) is decided by the validator, mirroring the <c>SpellEffect</c> record hierarchy.
/// W2 additions: <c>min</c>+<c>max</c> (a ranged <c>damage</c>, instead of <c>amount</c>) and <c>schools</c>
/// (an optional school-id list on <c>blade</c>/<c>weakness</c>/<c>shield</c>/<c>trap</c>; absent = universal).
/// <c>drain</c> (optional, only on <c>damage</c>): the share of the damage dealt that heals the caster.
/// <c>school</c> (optional, on <c>damage</c> and <c>dot</c>): the school of the hit when it is not the spell's. <c>total</c>: instead of
/// <c>perTick</c>, when it does not divide evenly. <c>modifiers</c>: what an aura (instead of the two percents) or a global changes.
/// <c>needs</c>, <c>times</c>, <c>then</c>, <c>toCaster</c>: a trade. <c>of</c>: the effects of which one is rolled. <c>power</c>: the pips are power pips.
/// <c>splitsAt</c>: what a trade gives lands together, as two equal ones from so many times on. <c>upgrade</c>: the second minion comes when there is one already.
/// <c>rounds</c> on a <c>steal</c>: what it stole lasts so many rounds longer. <c>what</c> on a <c>swap</c>: what the two change.
/// <c>backfires</c>: the chance that a hit strikes the caster. <c>perTargetPip</c>: the amount is for each pip the target has. <c>shadow</c>: the pips are shadow
/// pips. <c>form</c>: the aura is a shadow form. <c>pipFromRank</c>: the aura gives a pip for a spell of the other side that costs at least so much.
/// <c>what</c> and <c>on</c> (<c>caster</c>): what a <c>pact</c> asks, and of whom. <c>shape</c>: what a <c>polymorph</c> turns into.
/// <c>minions</c>: what a <c>summon</c> brings, on an x card one for each number of pips. <c>onBalance</c>: the percent of a weakness or shield for the target's school when that is Balance. <c>from</c>, <c>to</c>, <c>charm</c>: a prism. <c>atEnd</c>: damage over time that comes all at once. <c>or</c>: other hits a <c>damage</c> may be.
/// 0.8.4.4 (boss cheats): <c>hitCap</c> on a <c>global</c> (every direct hit at most so much; then <c>modifiers</c> may be <c>[]</c>), <c>giveCard</c> with <c>spell</c> (a card or boss spell id),
/// <c>losePips</c>, <c>randomShape</c> with <c>shapes</c> (shape ids) and <c>rounds</c>.
/// </summary>
public sealed record EffectDto(
    string? Type,
    int? Amount,
    double? Percent,
    int? PerTick,
    int? Ticks,
    double? OutgoingPercent,
    double? IncomingPercent,
    int? Rounds,
    string? Kind,
    int? Min = null,
    int? Max = null,
    IReadOnlyList<string>? Schools = null,
    double? Drain = null,
    string? School = null,
    int? Total = null,
    bool? OverTimeOnly = null,
    string? Stat = null,
    string? Reach = null,
    int? Count = null,
    IReadOnlyList<ModifierDto?>? Modifiers = null,
    string? From = null,
    string? To = null,
    bool? Charm = null,
    bool? AtEnd = null,
    IReadOnlyList<EffectDto?>? Or = null,
    IReadOnlyList<NeedDto?>? Needs = null,
    int? Times = null,
    IReadOnlyList<EffectDto?>? Then = null,
    bool? ToCaster = null,
    IReadOnlyList<EffectDto?>? Of = null,
    bool? Power = null,
    EnchantDto? Enchant = null,
    double? OnBalance = null,
    IReadOnlyList<string?>? Minions = null,
    double? Backfires = null,
    bool? PerTargetPip = null,
    bool? Shadow = null,
    bool? Form = null,
    int? PipFromRank = null,
    string? What = null,
    string? On = null,
    string? Shape = null,
    int? SplitsAt = null,
    bool? Upgrade = null,
    double? Strength = null,
    bool? OtherSchool = null,
    IReadOnlyDictionary<string, IReadOnlyList<EffectDto?>?>? BySchool = null,
    double? PerCharm = null,
    int? MostCharms = null,
    int? Step = null,
    int? DoublePipEvery = null,
    IReadOnlyList<EffectDto?>? Steps = null,
    int? HitCap = null,
    IReadOnlyList<string?>? Shapes = null,
    string? Spell = null);

/// <summary>What an enchant does to the card it is put on, one thing: <c>damage</c>, <c>healing</c>, <c>accuracy</c> with or without <c>pierce</c>,
/// <c>blade</c>, <c>trap</c>, <c>protects</c> (<c>helpful</c> or <c>harmful</c>), <c>cloaks</c>, <c>delay</c> (<c>before</c> or <c>after</c>) with
/// <c>morePips</c>, <c>from</c> (a spell id) and <c>into</c> (a whole card that is in no deck), or <c>shield</c>.</summary>
public sealed record EnchantDto(
    int? Damage = null,
    int? Healing = null,
    double? Accuracy = null,
    double? Pierce = null,
    double? Blade = null,
    double? Trap = null,
    string? Protects = null,
    bool? Cloaks = null,
    string? Delay = null,
    int? MorePips = null,
    string? From = null,
    SpellDto? Into = null,
    double? Shield = null);

/// <summary><c>{ stat, percent, school?, incoming?, to? }</c>: one change an aura or a global makes. <c>to</c> goes with the stat <c>turn</c>.</summary>
public sealed record ModifierDto(string? Stat, double? Percent, string? School = null, bool? Incoming = null, string? To = null);

/// <summary>
/// <c>{ id, name, modifiers?, slot?, school?, schoolOnly?, level?, look?, tier? }</c>. Absent <c>modifiers</c> = a neutral (all-zero) piece. The others say where
/// it is worn and found: <c>slot</c> (hat, robe, boots, wand, athame, ring, amulet, deck), <c>school</c> ("universal" or a declared school), <c>schoolOnly</c> (only
/// that school may wear it), <c>level</c> (the step it belongs to) and <c>look</c> (the key of its drawing). All optional (absent = the piece says nothing).
/// <c>tier</c>: common, uncommon, rare or legendary (absent = by the id, <c>ContentPackMapper.TierById</c>).
/// </summary>
public sealed record GearDto(
    string? Id,
    string? Name,
    GearModifiersDto? Modifiers,
    string? Slot = null,
    string? School = null,
    bool? SchoolOnly = null,
    int? Level = null,
    string? Look = null,
    string? Tier = null);

/// <summary>
/// Gear stat bonuses; every field optional (absent = neutral 0 / empty). Percent stats are FRACTIONS (0.12 = 12%). <c>resist</c> and the five <c>...BySchool</c>
/// maps give a school id an additive amount (met only by a spell of that school; the flat fields count for every school). <c>critRating</c>,
/// <c>blockRating</c> and their two maps are ratings, whole numbers from 0 up (<c>CriticalCurve</c>). So are <c>archmastery</c>,
/// <c>shadowRating</c>, <c>pipConversion</c> and <c>pipConversionBySchool</c>; <c>stunResist</c> is a fraction. A <c>resist</c> below 0 takes resist away. Note
/// <c>UnmappedMemberHandling.Disallow</c> does not reach into dictionary contents, so those keys are checked against declared schools by the validator.
/// <c>maxMana</c> is mana on top of that of the wearer's level (a character of the card file needs none); <c>deckSize</c>, <c>maxCopies</c>, <c>maxSchoolCopies</c> and <c>sideboard</c> are what a deck piece sets for the
/// deck editor; <c>itemCards</c> are the extra cards the piece brings (<c>{ spell, copies }</c>).
/// </summary>
public sealed record GearModifiersDto(
    int? MaxHealth,
    double? AccuracyBonus,
    double? CritChance,
    double? BlockChance,
    double? Pierce,
    double? PowerPipChance,
    IReadOnlyDictionary<string, double>? Resist,
    double? DamageBoost = null,
    double? HealingOut = null,
    double? HealingIn = null,
    int? StartingPips = null,
    int? StartingPowerPips = null,
    int? MaxMana = null,
    int? DeckSize = null,
    int? MaxCopies = null,
    int? MaxSchoolCopies = null,
    int? Sideboard = null,
    IReadOnlyList<DeckCardDto?>? ItemCards = null,
    IReadOnlyDictionary<string, double>? DamageBySchool = null,
    IReadOnlyDictionary<string, double>? AccuracyBySchool = null,
    IReadOnlyDictionary<string, double>? CritBySchool = null,
    IReadOnlyDictionary<string, double>? BlockBySchool = null,
    IReadOnlyDictionary<string, double>? PierceBySchool = null,
    double? CritRating = null,
    double? BlockRating = null,
    IReadOnlyDictionary<string, double>? CritRatingBySchool = null,
    IReadOnlyDictionary<string, double>? BlockRatingBySchool = null,
    double? StunResist = null,
    double? Archmastery = null,
    double? ShadowRating = null,
    double? PipConversion = null,
    IReadOnlyDictionary<string, double>? PipConversionBySchool = null);

/// <summary>
/// <c>{ id, name, school, cards[], sideDeck?[], maxCards?, maxCopies?, maxTreasure?, maxSchoolCopies?, about? }</c>. Everything
/// after <c>cards</c> is optional (absent = no side deck, limits 14 / 3 / 5, own school as any other, no words).
/// </summary>
public sealed record DeckDto(
    string? Id,
    string? Name,
    string? School,
    IReadOnlyList<DeckCardDto?>? Cards,
    IReadOnlyList<DeckCardDto?>? SideDeck = null,
    int? MaxCards = null,
    int? MaxCopies = null,
    int? MaxTreasure = null,
    int? MaxSchoolCopies = null,
    string? About = null);

/// <summary><c>{ spell, copies }</c>.</summary>
public sealed record DeckCardDto(string? Spell, int? Copies);

/// <summary>
/// <c>{ id, name, school, level?, healthPerLevel?, base, gear?[], deck?, overrides? }</c>: the data face of
/// <c>CharacterBuild</c>. <c>gear</c> lists gear ids and <c>deck</c> a deck id (both resolved against the pack).
/// <c>overrides</c> is the pillar-4 escape hatch: it replaces the aggregated value verbatim.
/// </summary>
public sealed record CharacterDto(
    string? Id,
    string? Name,
    string? School,
    int? Level,
    int? HealthPerLevel,
    CharacterStatsDto? Base,
    IReadOnlyList<string?>? Gear,
    string? Deck,
    CharacterStatsDto? Overrides,
    bool? StunImmune = null,
    bool? Unbeguilable = null,
    IReadOnlyList<CheatDto?>? Cheats = null,
    RoguelikeDto? Roguelike = null);

/// <summary>
/// <c>{ kind, arc, xp, bandFrom?, bandTo?, looks? }</c> on a character that is an enemy of a roguelike run. <c>kind</c>: regular, elite, miniboss, boss. <c>arc</c> 1 to 5, <c>xp</c> the XP
/// a win over it gives. <c>bandFrom</c> / <c>bandTo</c> (both or neither; neither = the character's own level) are the map levels it is met at. <c>looks</c>: the id of the enemy
/// whose drawing a variant wears (an enemy of the card file).
/// </summary>
public sealed record RoguelikeDto(string? Kind, int? Arc, long? Xp, int? BandFrom = null, int? BandTo = null, string? Looks = null, bool? LastRows = null);

/// <summary>
/// A boss's cheat (0.8.3, boss-4v8.md part C): <c>{ when, round?, every?, by?, kind?, spell?, onMe?, onOthers?, casterHas?, below?, chance?,
/// unlessHurt?, casts?[], on?, change?, says?, once?, amount?, countPerWizard?, minEnemies?, spells?[], oneOf?, fromCounted?, standIn? }</c>. <c>when</c>: roundStart, roundEnd, casts, hurt,
/// low, lost (with <c>amount</c>), counted (with <c>countPerWizard</c>, default 1). <c>minEnemies</c>: only with at least so many wizards against the boss. <c>spells</c> (casts, counted):
/// one of these cards. <c>oneOf</c>: one of the casts, rolled. <c>fromCounted</c> (roundStart, roundEnd): rounds counted from the first counted cheat. <c>standIn</c>: only while no standing
/// teammate has a cheat with the same first spell and a lower number. <c>casts</c> are spell ids
/// (bossSpells or spells), the first time the first, then the next, the last again after the last. <c>change</c> is instead of casting.
/// </summary>
public sealed record CheatDto(
    string? When,
    int? Round = null,
    int? Every = null,
    string? By = null,
    string? Kind = null,
    string? Spell = null,
    bool? OnMe = null,
    bool? OnOthers = null,
    string? CasterHas = null,
    double? Below = null,
    double? Chance = null,
    bool? UnlessHurt = null,
    IReadOnlyList<string?>? Casts = null,
    string? On = null,
    CheatChangeDto? Change = null,
    string? Says = null,
    bool? Once = null,
    int? Amount = null,
    int? CountPerWizard = null,
    int? MinEnemies = null,
    IReadOnlyList<string?>? Spells = null,
    bool? OneOf = null,
    bool? FromCounted = null,
    int? StandIn = null);

/// <summary><c>{ factor?, schools?[], toMe? }</c>: blades, shields and traps of the answered spell times the factor, of these schools (<c>[]</c> =
/// every school, absent = they keep theirs); <c>toMe</c> takes the spell onto the boss.</summary>
public sealed record CheatChangeDto(double? Factor = null, IReadOnlyList<string?>? Schools = null, bool? ToMe = null);

/// <summary>
/// The stat block shared by a character's <c>base</c> and <c>overrides</c> objects; every field is optional at
/// the shape level (<c>base.maxHealth</c> is additionally required by the validator). <c>resist</c> maps a school
/// id to an amount, below 0 for a weakness (-0.45 = it takes 45% more); its keys are checked against declared schools by the validator. <c>critRating</c> and <c>blockRating</c> are ratings, numbers
/// from 0 up, and like the boosts only count in <c>base</c>.
/// </summary>
public sealed record CharacterStatsDto(
    int? MaxHealth,
    int? StartingPips,
    int? StartingPowerPips,
    double? AccuracyBonus,
    double? CritChance,
    double? BlockChance,
    double? Pierce,
    double? PowerPipChance,
    IReadOnlyDictionary<string, double>? Resist,
    double? DamageBoost = null,
    double? HealingOut = null,
    double? HealingIn = null,
    double? CritRating = null,
    double? BlockRating = null);

/// <summary><c>{ id, name, teamA[], teamB[], format? }</c>. <c>format</c> is <c>"pve"</c> (default) or <c>"pvpAlternating"</c>.</summary>
public sealed record EncounterDto(
    string? Id,
    string? Name,
    IReadOnlyList<EncounterSlotDto?>? TeamA,
    IReadOnlyList<EncounterSlotDto?>? TeamB,
    string? Format = null);

/// <summary>
/// <c>{ character, controller, wizard? }</c>: a character id and who drives it (<c>"ai"</c> or <c>"player"</c>).
/// <c>wizard</c> (only on an <c>ai</c> slot) means the AI draws cards from its character's deck.
/// </summary>
public sealed record EncounterSlotDto(string? Character, string? Controller, bool? Wizard = null);
