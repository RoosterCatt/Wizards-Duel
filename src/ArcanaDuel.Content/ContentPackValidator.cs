using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>
/// Validates a deserialized <see cref="ContentPackDto"/> and returns every problem found, each
/// naming the offending record. An empty list means the DTO is safe to hand to the mapper (which
/// then relies on required fields being present and in range).
/// </summary>
internal static class ContentPackValidator
{
    /// <summary>The exact (case-sensitive) <c>targetMode</c> vocabulary.</summary>
    internal static readonly IReadOnlyList<string> TargetModes = new[] { "singleEnemy", "allEnemies", "selfOrAlly", "self", "allAllies", "ownMinion", "enemyMinion", "selectedEnemies", "otherAlly", "selectedAllies" };

    /// <summary>The exact (case-sensitive) school <c>kind</c> vocabulary.</summary>
    internal static readonly IReadOnlyList<string> SchoolKinds = new[] { "primary", "astral", "shadow" };

    /// <summary>The exact (case-sensitive) dispel <c>kind</c> vocabulary.</summary>
    internal static readonly IReadOnlyList<string> DispelKinds = new[] { "charm", "ward" };

    /// <summary>The exact (case-sensitive) <c>kind</c> vocabulary of <c>steal</c>, <c>push</c> and <c>cleanse</c>. Only a steal takes pips.</summary>
    internal static readonly IReadOnlyList<string> HangingKinds = new[] { "charm", "ward", "overTime", "pip" };

    /// <summary>The exact vocabulary of <c>what</c> in a <c>swap</c>.</summary>
    internal static readonly IReadOnlyList<string> Swapped = new[] { "helpfulCharm", "harmfulCharm", "helpfulWard", "harmfulWard", "healOverTime", "damageOverTime" };

    /// <summary>Effect <c>type</c> discriminator -> the fields that effect requires (and the only fields it allows).</summary>
    private static readonly Dictionary<string, string[]> EffectFields = new()
    {
        ["damage"] = Array.Empty<string>(),   // fixed `amount` XOR ranged `min`+`max`: checked specially below
        ["heal"] = new[] { "amount" },
        ["blade"] = new[] { "percent" },
        ["weakness"] = new[] { "percent" },
        ["shield"] = new[] { "percent" },
        ["trap"] = new[] { "percent" },
        ["charm"] = new[] { "stat", "percent" },
        ["dot"] = new[] { "perTick", "ticks" },                                // or `total` in place of `perTick`
        ["hot"] = new[] { "perTick", "ticks" },                                // the same
        ["aura"] = new[] { "outgoingPercent", "incomingPercent", "rounds" },   // or `modifiers` in place of the two percents
        ["global"] = new[] { "modifiers" },
        ["dispel"] = new[] { "kind" },
        ["stun"] = Array.Empty<string>(),
        ["stunBlock"] = Array.Empty<string>(),
        ["prism"] = new[] { "from", "to" },
        ["absorb"] = new[] { "amount" },
        ["counter"] = new[] { "school" },
        ["detonate"] = Array.Empty<string>(),
        ["activate"] = Array.Empty<string>(),
        ["swap"] = new[] { "what" },
        ["steal"] = new[] { "kind" },
        ["push"] = new[] { "kind" },
        ["cleanse"] = new[] { "kind" },
        ["shorten"] = Array.Empty<string>(),
        ["pips"] = new[] { "count" },
        ["reshuffle"] = Array.Empty<string>(),
        ["healWard"] = new[] { "percent" },
        ["lengthen"] = new[] { "kind" },
        ["openBlades"] = Array.Empty<string>(),
        ["enchant"] = new[] { "enchant" },
        ["loseHealth"] = new[] { "percent" },
        ["oneOf"] = new[] { "of" },
        ["trade"] = new[] { "needs", "then" },
        ["summon"] = new[] { "minions" },
        ["sacrifice"] = Array.Empty<string>(),
        ["restartMinion"] = Array.Empty<string>(),
        ["borrow"] = new[] { "count" },
        ["swapAll"] = Array.Empty<string>(),
        ["spike"] = new[] { "percent" },
        ["pact"] = new[] { "what", "percent" },
        ["taunt"] = new[] { "rounds" },
        ["pacify"] = new[] { "rounds" },
        ["beguile"] = Array.Empty<string>(),
        ["confuse"] = new[] { "percent" },
        ["guardian"] = new[] { "percent" },
        ["absorbToBlade"] = new[] { "percent", "school" },
        ["polymorph"] = new[] { "shape", "rounds" },
        ["casterSchool"] = new[] { "bySchool" },
        ["auraStep"] = new[] { "steps" },
        ["giveCard"] = new[] { "spell" },
        ["losePips"] = Array.Empty<string>(),
        ["breakShape"] = Array.Empty<string>(),
        ["randomShape"] = new[] { "shapes", "rounds" },
    };

    /// <summary>Optional fields an effect type may carry in addition to its required ones (W2).</summary>
    private static readonly Dictionary<string, string[]> OptionalEffectFields = new()
    {
        ["damage"] = new[] { "amount", "min", "max", "drain", "school", "or", "backfires", "perTargetPip" },
        ["aura"] = new[] { "form", "pipFromRank", "power", "modifiers", "step", "doublePipEvery" },
        ["pact"] = new[] { "on" },
        ["blade"] = new[] { "schools", "perCharm", "mostCharms" },
        ["weakness"] = new[] { "schools", "onBalance" },
        ["shield"] = new[] { "schools", "onBalance" },
        ["trap"] = new[] { "schools", "overTimeOnly" },
        ["charm"] = new[] { "schools" },
        ["dot"] = new[] { "school", "atEnd" },
        ["prism"] = new[] { "charm" },
        ["detonate"] = new[] { "count", "percent" },
        ["activate"] = new[] { "count", "percent" },
        ["swap"] = new[] { "count" },
        ["summon"] = new[] { "upgrade" },
        ["steal"] = new[] { "count", "rounds" },
        ["push"] = new[] { "count", "school" },
        ["pips"] = new[] { "power", "school", "shadow" },
        ["lengthen"] = new[] { "count", "rounds" },
        ["openBlades"] = new[] { "count", "strength", "otherSchool" },
        ["trade"] = new[] { "times", "toCaster", "splitsAt" },
        ["cleanse"] = new[] { "count" },
        ["shorten"] = new[] { "rounds" },
        ["dispel"] = new[] { "reach" },
        ["stun"] = new[] { "rounds" },
        ["stunBlock"] = new[] { "count" },
        ["spike"] = new[] { "schools" },
        ["global"] = new[] { "hitCap" },
    };

    /// <summary>The exact vocabulary of <c>stat</c> in an aura or a global.</summary>
    internal static readonly IReadOnlyList<string> Stats = new[] { "damage", "healing", "accuracy", "pierce", "critical", "powerPip", "drain", "intercept", "stunResist", "block", "turn" };

    /// <summary>The exact vocabulary of <c>stat</c> in a <c>charm</c> (damage charms are <c>blade</c> and <c>weakness</c>).</summary>
    internal static readonly IReadOnlyList<string> CharmStats = new[] { "healing", "accuracy", "pierce", "critical" };

    /// <summary>The effects that cannot be in a <c>casterSchool</c>: what a card hits with, what has to be known before it is cast, and what holds effects itself.</summary>
    private static readonly IReadOnlyList<string> NotBySchool = new[] { "damage", "dot", "reshuffle", "trade", "oneOf", "summon", "polymorph", "enchant", "casterSchool" };

    /// <summary>The exact vocabulary of <c>reach</c>. Absent = the newest helpful one.</summary>
    internal static readonly IReadOnlyList<string> DispelReaches = new[] { "allHelpful", "all" };

    /// <summary>The exact vocabulary of <c>what</c> in a need.</summary>
    internal static readonly IReadOnlyList<string> Things = Enum.GetNames<Thing>().Select(n => char.ToLowerInvariant(n[0]) + n[1..]).ToArray();

    /// <summary>The exact (case-insensitive) encounter-slot <c>controller</c> vocabulary.</summary>
    internal static readonly IReadOnlyList<string> ControllerKinds = new[] { "ai", "player" };

    /// <summary>The exact (case-sensitive) encounter <c>format</c> vocabulary.</summary>
    internal static readonly IReadOnlyList<string> EncounterFormats = new[] { "pve", "pvpAlternating" };

    /// <summary>The game's real school ids (the seven schools plus the astral/shadow ones), from the embedded base pack. Used to cross-check a single spell's school references when no pack is
    /// supplied. LAZY on purpose: a static field initializer here would read <see cref="SampleContent.StarterPack"/> during this type's static constructor, but loading that pack runs the
    /// whole-pack validator (this class), a static-init cycle. The lazy factory runs only when <see cref="ValidateSpell(SpellDto)"/> is first called at runtime, by when the pack is loaded.</summary>
    private static readonly Lazy<HashSet<string>> KnownSchoolIdsLazy =
        new(() => SampleContent.StarterPack.Schools.Select(s => s.Id).ToHashSet(StringComparer.Ordinal));

    /// <summary>[E7b/U41] Validates ONE spell on its own (the roguelike pool editor's <c>spells.edited</c> / <c>spells.custom</c> entries, read by <see cref="SpellPoolReader"/>): the same
    /// per-spell checks the whole-pack validator runs, with no pack context. The school references (<c>school</c>, <c>schools</c>, <c>schoolPips</c>, prism <c>from</c>/<c>to</c>, and the effect-level
    /// ones) are cross-checked against the game's real school ids (<see cref="KnownSchoolIds"/>), because a legitimate spell carries them and the unguarded membership checks would otherwise
    /// reject it. An empty list = safe to map (<see cref="ContentPackMapper.MapSpell"/> cannot throw).</summary>
    public static List<string> ValidateSpell(SpellDto spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        var errors = new List<string>();
        ValidateSpell(spell, Blank(spell.Id) ? "spell" : $"spell '{spell.Id}'", hasSchools: true, KnownSchoolIdsLazy.Value, new HashSet<string>(), errors);
        return errors;
    }

    public static List<string> Validate(ContentPackDto pack)
    {
        var errors = new List<string>();
        var packLabel = Blank(pack.Id) ? "pack" : $"pack '{pack.Id}'";

        if (Blank(pack.Id)) errors.Add("pack: missing required field 'id'");
        if (Blank(pack.Name)) errors.Add($"{packLabel}: missing required field 'name'");

        if (pack.Provenance is null)
            errors.Add($"{packLabel}: missing required field 'provenance' (must be '{ContentPack.OriginalAuthored}')");
        else if (pack.Provenance != ContentPack.OriginalAuthored)
            errors.Add($"{packLabel}: provenance must be '{ContentPack.OriginalAuthored}' but was '{pack.Provenance}'");

        var schoolIds = ValidateSchools(pack, errors);
        var spellIds = ValidateSpells(pack, schoolIds, errors);
        ValidateMinions(pack, schoolIds, spellIds, errors);
        ValidateShapes(pack, schoolIds, spellIds, errors);
        var gearIds = ValidateGear(pack, schoolIds, spellIds, errors);
        var bossSpellIds = ValidateBossSpells(pack, schoolIds, spellIds, errors);
        ValidateGiven(pack, spellIds.Concat(bossSpellIds).ToHashSet(), errors);
        var deckIds = ValidateDecks(pack, schoolIds, spellIds.Concat(bossSpellIds).ToHashSet(), errors);
        var characterIds = ValidateCharacters(pack, schoolIds, gearIds, deckIds, spellIds.Concat(bossSpellIds).ToHashSet(), errors);
        ValidateEncounters(pack, characterIds, errors);
        return errors;
    }

    private static HashSet<string> ValidateSchools(ContentPackDto pack, List<string> errors)
    {
        var ids = new HashSet<string>();
        if (pack.Schools is null)
        {
            errors.Add("pack: missing required field 'schools'");
            return ids;
        }

        for (var i = 0; i < pack.Schools.Count; i++)
        {
            var school = pack.Schools[i];
            if (school is null)
            {
                errors.Add($"schools[{i}]: entry is null");
                continue;
            }

            var label = Blank(school.Id) ? $"schools[{i}]" : $"school '{school.Id}'";
            if (Blank(school.Id)) errors.Add($"{label}: missing required field 'id'");
            else if (!ids.Add(school.Id)) errors.Add($"{label}: duplicate school id '{school.Id}'");
            if (Blank(school.Name)) errors.Add($"{label}: missing required field 'name'");

            if (school.Kind is not null && !SchoolKinds.Contains(school.Kind))
                errors.Add($"{label}: unknown kind '{school.Kind}' (expected one of: {string.Join(", ", SchoolKinds)})");
        }

        ValidateOpposition(pack.Schools, ids, errors);
        return ids;
    }

    /// <summary>
    /// <c>opposes</c> is data only, but it must be coherent: it names a school in the pack, never the school
    /// itself, and is two-way (A opposes B only if B opposes A). Each error names the school that declared it.
    /// </summary>
    private static void ValidateOpposition(IReadOnlyList<SchoolDto?> schools, HashSet<string> ids, List<string> errors)
    {
        var opposes = new Dictionary<string, string?>();
        foreach (var s in schools)
            if (s is not null && !Blank(s.Id)) opposes.TryAdd(s.Id, s.Opposes);

        foreach (var s in schools)
        {
            if (s is null || Blank(s.Id) || s.Opposes is null) continue;
            var label = $"school '{s.Id}'";
            if (s.Opposes == s.Id)
                errors.Add($"{label}: a school cannot oppose itself");
            else if (!ids.Contains(s.Opposes))
                errors.Add($"{label}: opposes unknown school '{s.Opposes}'");
            else if (opposes[s.Opposes] != s.Id)
                errors.Add($"{label}: opposes '{s.Opposes}' but school '{s.Opposes}' does not oppose '{s.Id}' (opposition must be two-way)");
        }
    }

    private static HashSet<string> ValidateSpells(ContentPackDto pack, HashSet<string> schoolIds, List<string> errors)
    {
        var spellIds = new HashSet<string>();
        if (pack.Spells is null)
        {
            errors.Add("pack: missing required field 'spells'");
            return spellIds;
        }

        for (var i = 0; i < pack.Spells.Count; i++)
        {
            var spell = pack.Spells[i];
            if (spell is null)
            {
                errors.Add($"spells[{i}]: entry is null");
                continue;
            }

            ValidateSpell(spell, Blank(spell.Id) ? $"spells[{i}]" : $"spell '{spell.Id}'", pack.Schools is not null, schoolIds, spellIds, errors);
        }

        // A card that another becomes is in no deck, but its id may not be taken, and it has to come from a card there is.
        foreach (var spell in pack.Spells.OfType<SpellDto>())
            foreach (var enchant in (spell.Effects ?? Array.Empty<EffectDto?>()).Select(e => e?.Enchant).OfType<EnchantDto>())
            {
                string label = $"spell '{spell.Id}' enchant";
                if (enchant.From is not null && !spellIds.Contains(enchant.From)) errors.Add($"{label}: unknown spell '{enchant.From}' in from");
                if (enchant.Into?.Fusion is not null) errors.Add($"{label}: into cannot have a fusion");
                if (enchant.Into is not null) ValidateSpell(enchant.Into, $"{label} into", pack.Schools is not null, schoolIds, spellIds.ToHashSet(), errors);
            }

        ValidateVersions(pack.Spells, errors);
        ValidateLooksLike(pack.Spells, errors);
        ValidateFusions(pack.Spells, schoolIds, spellIds, errors);
        return spellIds;
    }

    /// <summary>What a <c>giveCard</c> gives is a card or a boss spell; what a <c>randomShape</c> rolls are shapes (boss cheats, 0.8.4.4).</summary>
    private static void ValidateGiven(ContentPackDto pack, HashSet<string> castable, List<string> errors)
    {
        var shapes = (pack.Shapes ?? Array.Empty<ShapeDto?>()).Select(s => s?.Id).OfType<string>().ToHashSet();
        foreach (var spell in (pack.Spells ?? Array.Empty<SpellDto?>()).Concat(pack.BossSpells ?? Array.Empty<SpellDto?>()).OfType<SpellDto>())
            foreach (var effect in Unfolded(spell).Concat((spell.Better?.Effects ?? Array.Empty<EffectDto?>()).OfType<EffectDto>()))
            {
                if (effect.Type == "giveCard" && !castable.Contains(effect.Spell ?? "")) errors.Add($"spell '{spell.Id}': giveCard names the unknown spell '{effect.Spell}'");
                if (effect.Type == "randomShape")
                    foreach (var id in effect.Shapes ?? Array.Empty<string?>())
                        if (!shapes.Contains(id ?? "")) errors.Add($"spell '{spell.Id}': unknown shape '{id}'");
            }
    }

    /// <summary>The spells only bosses have: each a whole spell, with an id that no card has. A deck may hold them.</summary>
    private static HashSet<string> ValidateBossSpells(ContentPackDto pack, HashSet<string> schoolIds, HashSet<string> spellIds, List<string> errors)
    {
        var ids = new HashSet<string>();
        foreach (var spell in pack.BossSpells ?? Array.Empty<SpellDto?>())
        {
            if (spell is null) { errors.Add("bossSpells: entry is null"); continue; }
            string label = $"boss spell '{spell.Id}'";
            if (!Blank(spell.Id) && (spellIds.Contains(spell.Id) || (pack.MinionSpells ?? Array.Empty<SpellDto?>()).Any(m => m?.Id == spell.Id) || !ids.Add(spell.Id)))
                errors.Add($"{label}: duplicate spell id '{spell.Id}'");
            ValidateSpell(spell, label, pack.Schools is not null, schoolIds, spellIds.ToHashSet(), errors);
        }
        return ids;
    }

    /// <summary>The spells only minions cast, the minions, and the cards that bring them.</summary>
    private static void ValidateMinions(ContentPackDto pack, HashSet<string> schoolIds, HashSet<string> spellIds, List<string> errors)
    {
        var known = spellIds.ToHashSet();
        foreach (var spell in pack.MinionSpells ?? Array.Empty<SpellDto?>())
            if (spell is null) errors.Add("minionSpells: entry is null");
            else ValidateSpell(spell, $"minion spell '{spell.Id}'", pack.Schools is not null, schoolIds, known, errors);

        var ids = new HashSet<string>();
        foreach (var m in pack.Minions ?? Array.Empty<MinionDto?>())
        {
            if (m is null) { errors.Add("minions: entry is null"); continue; }
            string label = $"minion '{m.Id}'";
            if (Blank(m.Id)) errors.Add($"{label}: missing required field 'id'");
            else if (!ids.Add(m.Id)) errors.Add($"{label}: duplicate minion id '{m.Id}'");
            if (Blank(m.Name)) errors.Add($"{label}: missing required field 'name'");
            if (!schoolIds.Contains(m.School ?? "")) errors.Add($"{label}: unknown school '{m.School}'");
            if (m.Rank is not >= 1) errors.Add($"{label}: rank must be >= 1 (was {m.Rank})");
            if (m.Ways is null or { Count: 0 } || m.Ways.Any(w => w is null || !w.Any(s => s?.Spells is { Count: > 0 }))) { errors.Add($"{label}: ways must have at least one list, each with a spell"); continue; }
            if (m.Ways.Select(w => w!.Count(s => s?.Spells is { Count: > 0 })).Distinct().Count() > 1) errors.Add($"{label}: all its ways must have the same number of spells");
            foreach (var step in m.Ways.SelectMany(w => w!))
            {
                if (step is null) { errors.Add($"{label}: a step is null"); continue; }
                foreach (var id in step.Spells ?? Array.Empty<string?>())
                    if (!known.Contains(id ?? "")) errors.Add($"{label}: unknown spell '{id}'");
                    else if (pack.Spells?.FirstOrDefault(s => s?.Id == id) is { } card && SummonedBy(card).Any()) errors.Add($"{label}: it cannot cast '{id}', which brings a minion");
                if (step.Pick is not (null or "any" or "new" or "first")) errors.Add($"{label}: unknown pick '{step.Pick}'");
                if (step.Aim is not (null or "wizard" or "either" or "self")) errors.Add($"{label}: unknown aim '{step.Aim}'");
            }
        }

        foreach (var spell in pack.Spells ?? Array.Empty<SpellDto?>())
            foreach (var brought in spell is null ? Array.Empty<IReadOnlyList<string?>>() : SummonedBy(spell))
            {
                if (brought.Count == 0) errors.Add($"spell '{spell!.Id}': summon must name a minion");
                if (brought.Count > 1 && spell!.X != true && !Unfolded(spell).Any(e => e.Upgrade == true || e.SplitsAt is not null))
                    errors.Add($"spell '{spell.Id}': only an x card brings one of several by its pips, and a trade with splitsAt by how often it is paid");
                foreach (var id in brought)
                    if (!ids.Contains(id ?? "")) errors.Add($"spell '{spell!.Id}': unknown minion '{id}'");
            }
    }

    /// <summary>What polymorph cards turn into, and the cards that do it.</summary>
    private static void ValidateShapes(ContentPackDto pack, HashSet<string> schoolIds, HashSet<string> spellIds, List<string> errors)
    {
        var known = spellIds.Concat((pack.MinionSpells ?? Array.Empty<SpellDto?>()).Select(s => s?.Id).OfType<string>()).ToHashSet();
        var ids = new HashSet<string>();
        foreach (var s in pack.Shapes ?? Array.Empty<ShapeDto?>())
        {
            if (s is null) { errors.Add("shapes: entry is null"); continue; }
            string label = $"shape '{s.Id}'";
            if (Blank(s.Id)) errors.Add($"{label}: missing required field 'id'");
            else if (!ids.Add(s.Id)) errors.Add($"{label}: duplicate shape id '{s.Id}'");
            if (Blank(s.Name)) errors.Add($"{label}: missing required field 'name'");
            if (!schoolIds.Contains(s.School ?? "")) errors.Add($"{label}: unknown school '{s.School}'");
            if (s.MaxHealth is not >= 1) errors.Add($"{label}: maxHealth must be >= 1 (was {s.MaxHealth})");
            if (s.Cards is null or { Count: 0 }) errors.Add($"{label}: needs cards");
            foreach (var card in s.Cards ?? Array.Empty<DeckCardDto?>())
            {
                if (card?.Copies is not >= 1) errors.Add($"{label}: '{card?.Spell}' needs copies >= 1");
                if (!known.Contains(card?.Spell ?? "")) errors.Add($"{label}: unknown spell '{card?.Spell}'");
                else if (pack.Spells?.FirstOrDefault(x => x?.Id == card!.Spell) is { } spell && (SummonedBy(spell).Any() || spell.Effects?.Any(e => e?.Type == "polymorph") == true))
                    errors.Add($"{label}: '{card!.Spell}' brings a minion or another shape");
            }
            CheckUnit(label, "critChance", s.CritChance, errors);
            CheckUnit(label, "blockChance", s.BlockChance, errors);
            CheckUnit(label, "powerPipChance", s.PowerPipChance, errors);
            foreach (var (school, amount) in s.Resist ?? new Dictionary<string, double>())
            {
                if (!schoolIds.Contains(school)) errors.Add($"{label}: unknown resist school '{school}'");
                CheckUnit(label, $"resist '{school}'", amount, errors);
            }
            ValidateModifiers(label, s.Modifiers, schoolIds, errors);
        }

        foreach (var spell in pack.Spells ?? Array.Empty<SpellDto?>())
            foreach (var effect in spell?.Effects ?? Array.Empty<EffectDto?>())
                if (effect is { Type: "polymorph" } && !ids.Contains(effect.Shape ?? "")) errors.Add($"spell '{spell!.Id}': unknown shape '{effect.Shape}'");
    }

    private static void ValidateModifiers(string label, IReadOnlyList<ModifierDto?>? modifiers, HashSet<string> schoolIds, List<string> errors)
    {
        for (var i = 0; i < (modifiers?.Count ?? 0); i++)
        {
            var m = modifiers![i];
            if (m?.Stat is null || m.Percent is null) errors.Add($"{label}: modifiers[{i}] needs 'stat' and 'percent'");
            else if (!Stats.Contains(m.Stat)) errors.Add($"{label}: modifiers[{i}] has the unknown stat '{m.Stat}' (expected one of: {string.Join(", ", Stats)})");
            else if (m.Incoming == true && m.Stat is not ("damage" or "healing" or "turn" or "pierce" or "drain"))
                errors.Add($"{label}: modifiers[{i}]: only damage, healing, pierce and drain can be incoming");
            if (m is not null && (m.Stat == "turn" ? m.School is null || !schoolIds.Contains(m.To ?? "") : m.To is not null))
                errors.Add($"{label}: modifiers[{i}]: 'turn' needs a 'school' and the school 'to', and nothing else has a 'to'");
            if (m?.School is { } on && !schoolIds.Contains(on) && on is not (Core.Spell.CasterSchool or Core.Spell.TargetSchool))
                errors.Add($"{label}: modifiers[{i}] has the unknown school '{on}'");
        }
    }

    private static IEnumerable<IReadOnlyList<string?>> SummonedBy(SpellDto spell) =>
        Unfolded(spell).Where(e => e is { Type: "summon", Minions: not null }).Select(e => e.Minions!);

    private static IEnumerable<EffectDto> Unfolded(SpellDto spell)
    {
        static IEnumerable<EffectDto> Unfold(EffectDto? e) => e is null ? Array.Empty<EffectDto>()
            : (e.Then ?? Array.Empty<EffectDto?>()).Concat(e.Of ?? Array.Empty<EffectDto?>()).SelectMany(Unfold).Prepend(e);
        return (spell.Effects ?? Array.Empty<EffectDto?>()).Concat(spell.CasterEffects ?? Array.Empty<EffectDto?>()).SelectMany(Unfold);
    }

    /// <summary>A version belongs to a card that is none itself, has its name, school and fusion, and a letter of its own.</summary>
    private static void ValidateVersions(IReadOnlyList<SpellDto?> spells, List<string> errors)
    {
        var byId = spells.Where(s => s is { Id: not null }).GroupBy(s => s!.Id!).ToDictionary(g => g.Key, g => g.First()!);
        var letters = new HashSet<string>();
        foreach (var spell in spells.OfType<SpellDto>().Where(s => s.VersionOf is not null || s.Version is not null))
        {
            string label = $"spell '{spell.Id}'";
            if (spell.Version is not ("B" or "C")) errors.Add($"{label}: version must be 'B' or 'C' (was '{spell.Version}')");
            if (spell.VersionOf is null || !byId.TryGetValue(spell.VersionOf, out var card)) { errors.Add($"{label}: unknown spell '{spell.VersionOf}' in versionOf"); continue; }
            if (spell.Id != $"{spell.VersionOf}.{spell.Version?.ToLowerInvariant()}") errors.Add($"{label}: the id of a version is that of its card with '.b' or '.c' after it");
            if (card.VersionOf is not null) errors.Add($"{label}: '{spell.VersionOf}' is a version itself");
            if (!letters.Add(spell.VersionOf + spell.Version)) errors.Add($"{label}: '{spell.VersionOf}' has the version '{spell.Version}' already");
            if (spell.Name != card.Name || spell.School != card.School) errors.Add($"{label}: a version has the name and the school of its card");
            if (spell.Fusion?.School != card.Fusion?.School || spell.Fusion?.InDecks != card.Fusion?.InDecks || !(spell.Fusion?.Of ?? Array.Empty<string?>()).SequenceEqual(card.Fusion?.Of ?? Array.Empty<string?>()))
                errors.Add($"{label}: a version has the fusion of its card");
        }
    }

    /// <summary>A card that wears another's drawing (<c>looksLike</c>, C7 item cards) names a spell that is there, is not itself, and has a drawing of its own (no <c>looksLike</c>, no version).</summary>
    private static void ValidateLooksLike(IReadOnlyList<SpellDto?> spells, List<string> errors)
    {
        var byId = spells.Where(s => s is { Id: not null }).GroupBy(s => s!.Id!).ToDictionary(g => g.Key, g => g.First()!);
        foreach (var spell in spells.OfType<SpellDto>().Where(s => s.LooksLike is not null))
        {
            string label = $"spell '{spell.Id}'";
            if (!byId.TryGetValue(spell.LooksLike!, out var other)) { errors.Add($"{label}: unknown spell '{spell.LooksLike}' in looksLike"); continue; }
            if (other.Id == spell.Id) errors.Add($"{label}: a card cannot look like itself");
            else if (other.LooksLike is not null || other.VersionOf is not null) errors.Add($"{label}: '{spell.LooksLike}' has no drawing of its own (it looks like another card or is a version)");
        }
    }

    /// <summary>Two cards there are, one school there is, and only one thing that the two become for it, or versions of one.</summary>
    private static void ValidateFusions(IReadOnlyList<SpellDto?> spells, HashSet<string> schoolIds, HashSet<string> spellIds, List<string> errors)
    {
        var made = new Dictionary<string, string?>();
        foreach (var spell in spells)
        {
            if (spell?.Fusion is not { } f) continue;
            string label = $"spell '{spell.Id}' fusion";
            if (!schoolIds.Contains(f.School ?? "")) errors.Add($"{label}: unknown school '{f.School}'");
            if (f.Of is not [{ } a, { } b] || a == b) { errors.Add($"{label}: of must be two different spell ids"); continue; }
            foreach (var id in new[] { a, b })
                if (!spellIds.Contains(id)) errors.Add($"{label}: unknown spell '{id}'");
            if (a == spell.Id || b == spell.Id) errors.Add($"{label}: a card cannot be made out of itself");
            string pair = string.Join('+', new[] { a, b }.Order(StringComparer.Ordinal)) + "/" + f.School;
            if (!made.TryAdd(pair, spell.VersionOf ?? spell.Id) && made[pair] != (spell.VersionOf ?? spell.Id)) errors.Add($"{label}: '{a}' and '{b}' already become '{made[pair]}' for {f.School}");
        }
    }

    private static void ValidateSpell(SpellDto spell, string label, bool hasSchools, HashSet<string> schoolIds, HashSet<string> spellIds, List<string> errors)
    {
        if (spell.MostPips is { } most && (spell.X != true || most < 1))
            errors.Add($"{label}: mostPips is for an X card and at least 1 (was {most})");
        if (Blank(spell.Id)) errors.Add($"{label}: missing required field 'id'");
        else if (!spellIds.Add(spell.Id)) errors.Add($"{label}: duplicate spell id '{spell.Id}'");

        if (Blank(spell.Name)) errors.Add($"{label}: missing required field 'name'");

        if (Blank(spell.School)) errors.Add($"{label}: missing required field 'school'");
        else if (hasSchools && !schoolIds.Contains(spell.School))
            errors.Add($"{label}: unknown school '{spell.School}'");

        if (spell.PipCost is null) errors.Add($"{label}: missing required field 'pipCost'");
        else if (spell.PipCost < 0) errors.Add($"{label}: pipCost must be >= 0 (was {spell.PipCost})");
        if (spell.ShadowPips is not (null or 1 or Core.PipPool.MaxShadowPips)) errors.Add($"{label}: shadowPips must be 1 or {Core.PipPool.MaxShadowPips} (was {spell.ShadowPips})");

        if (spell.Accuracy is null) errors.Add($"{label}: missing required field 'accuracy'");
        else if (spell.Accuracy is < 0 or > 1)
            errors.Add($"{label}: accuracy must be between 0 and 1 inclusive (was {Fmt(spell.Accuracy.Value)})");

        if (Blank(spell.TargetMode)) errors.Add($"{label}: missing required field 'targetMode'");
        else if (!TargetModes.Contains(spell.TargetMode))
            errors.Add($"{label}: unknown targetMode '{spell.TargetMode}' (expected one of: {string.Join(", ", TargetModes)})");

        if (spell.PvpLevel is < 1)
            errors.Add($"{label}: pvpLevel must be >= 1 (was {spell.PvpLevel})");
        if (spell.PvpLevel is not null && spell.Pvp == false)
            errors.Add($"{label}: pvpLevel is given but pvp is false");

        if (spell.MaxCopies < 1)
            errors.Add($"{label}: maxCopies must be >= 1 (was {spell.MaxCopies})");

        if (spell.Protects is not (null or "helpful" or "harmful")) errors.Add($"{label}: unknown protects '{spell.Protects}'");
        ValidateEffects(spell, label, schoolIds, errors);
        ValidateCasterEffects(spell, label, schoolIds, errors);
        if (spell.SelfHits is { Count: 0 }) errors.Add($"{label}: selfHits must have at least one effect when present (leave it out for none)");
        if (spell.SelfHits is { } selfHits)
        {
            ValidateEffectList(spell, label, "selfHits", selfHits, schoolIds, errors);
            if (selfHits.Any(e => e?.Type is not null and not "damage")) errors.Add($"{label}: selfHits can only be of the type 'damage'");
        }
        if (spell.X == true && spell.PipCost is not null and not 1) errors.Add($"{label}: an x card has the pipCost 1 (was {spell.PipCost})");
        if (spell.SchoolPips is { Count: 0 }) errors.Add($"{label}: schoolPips must have at least one entry when present (leave it out for none)");
        if (spell.SchoolPips is { Count: > 0 } && spell.X == true) errors.Add($"{label}: an x card has no schoolPips");
        foreach (var pip in spell.SchoolPips ?? Array.Empty<string>())
            if (pip is null || !schoolIds.Contains(pip)) errors.Add($"{label}: unknown school '{pip}' in schoolPips");

        ValidateParts(spell, label, "also", spell.Also, schoolIds, errors);
        ValidateBetter(spell, label, spell.Better, schoolIds, errors);
        ValidateShares(spell, label, schoolIds, errors);
    }

    private static void ValidateBetter(SpellDto spell, string label, BetterDto? better, HashSet<string> schoolIds, List<string> errors)
    {
        if (better is null) return;
        ValidateNeeds($"{label} better", better.Needs, schoolIds, errors);
        if (better.Effects is null or { Count: 0 }) errors.Add($"{label}: better must have at least one effect");
        else ValidateEffectList(spell, label, "better.effects", better.Effects, schoolIds, errors);
        ValidateParts(spell, label, "better.also", better.Also, schoolIds, errors);
        if (spell.TargetMode is not ("singleEnemy" or "selfOrAlly" or "self" or "selectedEnemies")) errors.Add($"{label}: better needs a card on one target or on selected ones (targetMode was '{spell.TargetMode}')");
        if (spell.TargetMode == "selectedEnemies" && better.Also is not null) errors.Add($"{label}: better.also does not go with selected enemies");
    }

    /// <summary>A card on selected enemies or allies says what it does to two, to three and to four of them; no other card does.</summary>
    private static void ValidateShares(SpellDto spell, string label, HashSet<string> schoolIds, List<string> errors)
    {
        if (spell.TargetMode is not ("selectedEnemies" or "selectedAllies"))
        {
            if (spell.Shares is not null) errors.Add($"{label}: shares are for the targetMode 'selectedEnemies' or 'selectedAllies' (was '{spell.TargetMode}')");
            return;
        }
        if (spell.SelfHits is not null || spell.X == true || (spell.Also is not null && (spell.Better is not null || spell.Shares?.Any(s => s?.Better is not null) == true)))
            errors.Add($"{label}: a card on selected ones has no selfHits or x, and no also beside better");
        if (spell.Shares is not { Count: 3 } shares) { errors.Add($"{label}: needs shares for two, three and four of them"); return; }
        for (var k = 0; k < shares.Count; k++)
        {
            string at = $"{label} shares[{k}]";
            if (shares[k] is not { } share) { errors.Add($"{at}: entry is null"); continue; }
            if (share.Effects is null or { Count: 0 }) errors.Add($"{at}: must have at least one effect");
            else ValidateEffectList(spell, at, "effects", share.Effects, schoolIds, errors);
            if (share.CasterEffects is { Count: 0 }) errors.Add($"{at}: casterEffects must have at least one effect when present (leave it out for none)");
            else if (share.CasterEffects is { } mine) ValidateEffectList(spell, at, "casterEffects", mine, schoolIds, errors);
            ValidateBetter(spell, at, share.Better, schoolIds, errors);
        }
    }

    private static void ValidateParts(SpellDto spell, string label, string list, IReadOnlyList<SpellPartDto?>? parts, HashSet<string> schoolIds, List<string> errors)
    {
        for (var k = 0; k < (parts?.Count ?? 0); k++)
        {
            var part = parts![k];
            if (part is null) errors.Add($"{label} {list}[{k}]: entry is null");
            else if (part.TargetMode is not ("allEnemies" or "allAllies"))
                errors.Add($"{label} {list}[{k}]: targetMode must be 'allEnemies' or 'allAllies' (was '{part.TargetMode}')");
            else if (part.Effects is null or { Count: 0 }) errors.Add($"{label} {list}[{k}]: must have at least one effect");
            else ValidateEffectList(spell, label, $"{list}[{k}].effects", part.Effects, schoolIds, errors);
        }
    }

    private static void ValidateNeeds(string label, IReadOnlyList<NeedDto?>? needs, HashSet<string> schoolIds, List<string> errors)
    {
        if (needs is null or { Count: 0 }) { errors.Add($"{label}: needs must have at least one entry"); return; }
        for (var i = 0; i < needs.Count; i++)
        {
            var n = needs[i];
            if (n?.What is null) { errors.Add($"{label}: needs[{i}] is missing 'what'"); continue; }
            if (n.What.StartsWith(ContentPackMapper.HangingPrefix, StringComparison.Ordinal))
            {
                string school = n.What[ContentPackMapper.HangingPrefix.Length..];
                if (!schoolIds.Contains(school)) errors.Add($"{label}: needs[{i}] counts the hanging effects of the unknown school '{school}'");
                if (n.Take != "nothing") errors.Add($"{label}: needs[{i}]: hanging effects are only counted (say take 'nothing')");
                if (n.On is not null) errors.Add($"{label}: needs[{i}]: hanging effects are counted on everybody (leave 'on' out)");
            }
            else if (!Things.Contains(n.What) || n.What == "hanging")
                errors.Add($"{label}: needs[{i}] has the unknown what '{n.What}' (expected one of: {string.Join(", ", Things.Where(t => t != "hanging"))}, hanging:<school>)");
            if (n.Count < 0) errors.Add($"{label}: needs[{i}]: count must be >= 0 (was {n.Count})");
            if (n.On is not (null or "caster" or "either")) errors.Add($"{label}: needs[{i}] has the unknown on '{n.On}' (only 'caster' or 'either', or leave it out for the target)");
            if (n.On == "either" && (n.What == "health" || n.AtMost == true)) errors.Add($"{label}: needs[{i}]: 'either' is for things that are counted");
            if (n.Take is not (null or "nothing" or "all")) errors.Add($"{label}: needs[{i}] has the unknown take '{n.Take}' (only 'nothing' or 'all')");
            if (n.What is "health" or "stun" && n.Take != "nothing") errors.Add($"{label}: needs[{i}]: '{n.What}' cannot be taken (say take 'nothing')");
        }
    }

    /// <summary>The slots a piece of gear can be worn in (the <c>slot</c> of a gear entry).</summary>
    internal static readonly IReadOnlyList<string> GearSlots = new[] { "hat", "robe", "boots", "wand", "athame", "ring", "amulet", "deck" };

    /// <summary>The words of <see cref="Core.GearTier"/>, in its order (the <c>tier</c> of a gear entry).</summary>
    internal static readonly List<string> GearTiers = new() { "common", "uncommon", "rare", "legendary" };

    /// <summary>
    /// Gear (optional list; absent/null = none). Each chance/pierce/resist modifier must be within
    /// [-1, 1]. <c>maxHealth</c> and <c>accuracyBonus</c> are deliberately NOT range-checked:
    /// maxHealth can be large and accuracyBonus is unclamped by the stat-aggregator pin. The C7 fields: a slot is one of <see cref="GearSlots"/>,
    /// a school "universal" or declared, the per-school maps name declared schools (crit, block and pierce within [-1, 1] like the flat ones),
    /// the pips, mana and deck numbers are not below 0, and an item card names a pack spell with copies >= 1.
    /// </summary>
    private static HashSet<string> ValidateGear(ContentPackDto pack, HashSet<string> schoolIds, HashSet<string> spellIds, List<string> errors)
    {
        var gearIds = new HashSet<string>();
        if (pack.Gear is null) return gearIds;

        for (var i = 0; i < pack.Gear.Count; i++)
        {
            var gear = pack.Gear[i];
            if (gear is null)
            {
                errors.Add($"gear[{i}]: entry is null");
                continue;
            }

            var label = Blank(gear.Id) ? $"gear[{i}]" : $"gear '{gear.Id}'";
            if (Blank(gear.Id)) errors.Add($"{label}: missing required field 'id'");
            else if (!gearIds.Add(gear.Id)) errors.Add($"{label}: duplicate gear id '{gear.Id}'");
            if (Blank(gear.Name)) errors.Add($"{label}: missing required field 'name'");

            if (gear.Slot is not null && !GearSlots.Contains(gear.Slot))
                errors.Add($"{label}: unknown slot '{gear.Slot}' (only {string.Join(", ", GearSlots)})");
            if (gear.School is not null && gear.School != "universal" && pack.Schools is not null && !schoolIds.Contains(gear.School))
                errors.Add($"{label}: unknown school '{gear.School}' (a declared school, or 'universal')");
            if (gear.Level is < 0) errors.Add($"{label}: level must be >= 0 (was {gear.Level})");
            if (gear.Tier is not null && !GearTiers.Contains(gear.Tier))
                errors.Add($"{label}: unknown tier '{gear.Tier}' (only {string.Join(", ", GearTiers)})");
            if (gear.Look is not null && Blank(gear.Look)) errors.Add($"{label}: look must not be blank");

            var m = gear.Modifiers;
            if (m is null) continue;   // absent modifiers = a neutral piece

            CheckUnit(label, "critChance", m.CritChance, errors);
            CheckUnit(label, "blockChance", m.BlockChance, errors);
            CheckUnit(label, "pierce", m.Pierce, errors);
            CheckUnit(label, "powerPipChance", m.PowerPipChance, errors);

            CheckRating(label, "critRating", m.CritRating, errors);
            CheckRating(label, "blockRating", m.BlockRating, errors);
            CheckUnit(label, "stunResist", m.StunResist, errors);
            CheckRating(label, "archmastery", m.Archmastery, errors);
            CheckRating(label, "shadowRating", m.ShadowRating, errors);
            CheckRating(label, "pipConversion", m.PipConversion, errors);

            CheckNotBelowZero(label, "startingPips", m.StartingPips, errors);
            CheckNotBelowZero(label, "startingPowerPips", m.StartingPowerPips, errors);
            CheckNotBelowZero(label, "maxMana", m.MaxMana, errors);
            CheckNotBelowZero(label, "deckSize", m.DeckSize, errors);
            CheckNotBelowZero(label, "maxCopies", m.MaxCopies, errors);
            CheckNotBelowZero(label, "maxSchoolCopies", m.MaxSchoolCopies, errors);
            CheckNotBelowZero(label, "sideboard", m.Sideboard, errors);

            if (m.ItemCards is not null)
            {
                for (var k = 0; k < m.ItemCards.Count; k++)
                {
                    var card = m.ItemCards[k];
                    var cardLabel = $"{label} itemCards[{k}]";
                    if (card is null) { errors.Add($"{cardLabel}: entry is null"); continue; }
                    if (Blank(card.Spell)) errors.Add($"{cardLabel}: missing required field 'spell'");
                    else if (!spellIds.Contains(card.Spell)) errors.Add($"{cardLabel}: unknown spell '{card.Spell}'");
                    if (card.Copies is null) errors.Add($"{cardLabel}: missing required field 'copies'");
                    else if (card.Copies < 1) errors.Add($"{cardLabel}: copies must be >= 1 (was {card.Copies}) for spell '{card.Spell}'");
                }
            }

            CheckSchoolMap(label, "resist", m.Resist, schoolIds, true, errors);
            CheckSchoolMap(label, "damageBySchool", m.DamageBySchool, schoolIds, false, errors);
            CheckSchoolMap(label, "accuracyBySchool", m.AccuracyBySchool, schoolIds, false, errors);
            CheckSchoolMap(label, "critBySchool", m.CritBySchool, schoolIds, true, errors);
            CheckSchoolMap(label, "blockBySchool", m.BlockBySchool, schoolIds, true, errors);
            CheckSchoolMap(label, "pierceBySchool", m.PierceBySchool, schoolIds, true, errors);
            foreach (var (field, map) in new[] { ("critRatingBySchool", m.CritRatingBySchool), ("blockRatingBySchool", m.BlockRatingBySchool), ("pipConversionBySchool", m.PipConversionBySchool) })
            {
                CheckSchoolMap(label, field, map, schoolIds, false, errors);
                foreach (var (school, rating) in map ?? new Dictionary<string, double>()) CheckRating(label, $"{field} '{school}'", rating, errors);
            }
        }

        return gearIds;
    }

    /// <summary>A per-school gear map: every key a declared school; when <paramref name="unit"/>, every amount within [-1, 1] (resist keeps its older wording).</summary>
    private static void CheckSchoolMap(string label, string field, IReadOnlyDictionary<string, double>? map, HashSet<string> schoolIds, bool unit, List<string> errors)
    {
        if (map is null) return;
        var what = field == "resist" ? "resist school" : $"{field} school";
        foreach (var (school, amount) in map)
        {
            if (!schoolIds.Contains(school))
                errors.Add($"{label}: unknown {what} '{school}'");
            if (unit) CheckUnit(label, $"{field} '{school}'", amount, errors);
        }
    }

    private static void CheckNotBelowZero(string label, string field, int? value, List<string> errors)
    {
        if (value is < 0) errors.Add($"{label}: {field} must be >= 0 (was {value})");
    }

    /// <summary>A rating: a number from 0 up, no top.</summary>
    private static void CheckRating(string label, string field, double? value, List<string> errors)
    {
        if (value is { } v && !(v >= 0 && double.IsFinite(v)))
            errors.Add($"{label}: {field} must be a number of at least 0 (was {Fmt(v)})");
    }

    private static void CheckUnit(string label, string field, double? value, List<string> errors)
    {
        if (value is { } v && !(v >= -1 && v <= 1))
            errors.Add($"{label}: {field} must be between -1 and 1 inclusive (was {Fmt(v)})");
    }

    /// <summary>
    /// Decks (optional list; absent/null = none). A deck must name a declared school and every card
    /// (in <c>cards</c> and <c>sideDeck</c>) must reference a pack spell with copies >= 1; the deck must fit its limits.
    /// Deck school is NOT cross-checked against the spells' schools (mixed-school decks are allowed; see README).
    /// </summary>
    private static HashSet<string> ValidateDecks(ContentPackDto pack, HashSet<string> schoolIds, HashSet<string> spellIds, List<string> errors)
    {
        var deckIds = new HashSet<string>();
        if (pack.Decks is null) return deckIds;

        // A card's own maxCopies (a content rule) binds the main deck whatever the deck's limit is.
        var cardLimits = (pack.Spells ?? Array.Empty<SpellDto?>())
            .Where(s => s is { Id: not null, MaxCopies: >= 1 }).GroupBy(s => s!.Id!).ToDictionary(g => g.Key, g => g.First()!.MaxCopies!.Value);
        var onlyMade = (pack.Spells ?? Array.Empty<SpellDto?>()).Where(s => s is { Id: not null, Fusion: { InDecks: not true } }).Select(s => s!.Id!).ToHashSet();
        var spellSchools = (pack.Spells ?? Array.Empty<SpellDto?>()).Concat(pack.BossSpells ?? Array.Empty<SpellDto?>())
            .Where(s => s is { Id: not null }).GroupBy(s => s!.Id!).ToDictionary(g => g.Key, g => g.First()!.School);
        var versions = (pack.Spells ?? Array.Empty<SpellDto?>())
            .Where(s => s is { Id: not null, VersionOf: not null }).GroupBy(s => s!.Id!).ToDictionary(g => g.Key, g => g.First()!.VersionOf!);

        for (var i = 0; i < pack.Decks.Count; i++)
        {
            var deck = pack.Decks[i];
            if (deck is null)
            {
                errors.Add($"decks[{i}]: entry is null");
                continue;
            }

            var label = Blank(deck.Id) ? $"decks[{i}]" : $"deck '{deck.Id}'";
            if (Blank(deck.Id)) errors.Add($"{label}: missing required field 'id'");
            else if (!deckIds.Add(deck.Id)) errors.Add($"{label}: duplicate deck id '{deck.Id}'");
            if (Blank(deck.Name)) errors.Add($"{label}: missing required field 'name'");

            if (Blank(deck.School)) errors.Add($"{label}: missing required field 'school'");
            else if (pack.Schools is not null && !schoolIds.Contains(deck.School))
                errors.Add($"{label}: unknown school '{deck.School}'");

            if (deck.Cards is null)
                errors.Add($"{label}: missing required field 'cards'");
            else
                ValidateDeckCards(label, "cards", deck.Cards, spellIds, onlyMade, pack.Spells is not null, errors);

            if (deck.SideDeck is not null)
                ValidateDeckCards(label, "sideDeck", deck.SideDeck, spellIds, onlyMade, pack.Spells is not null, errors);

            ValidateDeckLimits(label, deck, cardLimits, spellSchools, versions, errors);
        }

        return deckIds;
    }

    /// <summary>Each entry of a deck's <c>cards</c> or <c>sideDeck</c> must name a pack spell and have copies >= 1.</summary>
    private static void ValidateDeckCards(string label, string list, IReadOnlyList<DeckCardDto?> cards,
        HashSet<string> spellIds, HashSet<string> onlyMade, bool spellsPresent, List<string> errors)
    {
        for (var k = 0; k < cards.Count; k++)
        {
            var card = cards[k];
            var cardLabel = $"{label} {list}[{k}]";
            if (card is null)
            {
                errors.Add($"{cardLabel}: entry is null");
                continue;
            }

            if (Blank(card.Spell)) errors.Add($"{cardLabel}: missing required field 'spell'");
            else if (spellsPresent && !spellIds.Contains(card.Spell))
                errors.Add($"{cardLabel}: unknown spell '{card.Spell}'");
            else if (onlyMade.Contains(card.Spell)) errors.Add($"{cardLabel}: '{card.Spell}' is only made in a duel and goes in no deck");

            if (card.Copies is null) errors.Add($"{cardLabel}: missing required field 'copies'");
            else if (card.Copies < 1)
                errors.Add($"{cardLabel}: copies must be >= 1 (was {card.Copies}) for spell '{card.Spell}'");
        }
    }

    /// <summary>
    /// A deck's limits (absent = 14 / 3 / 5) must be sane, and the deck must fit them: main cards in total, copies of
    /// one spell with all its versions in the main deck (summed over entries), and side cards in total. The copy limit does not apply to
    /// the side deck. A limit that is not sane is reported and not checked against. A card with its own <c>maxCopies</c>
    /// may not exceed it in the main deck, whatever the deck's own limit is.
    /// </summary>
    private static void ValidateDeckLimits(string label, DeckDto deck, IReadOnlyDictionary<string, int> cardLimits,
        IReadOnlyDictionary<string, string?> spellSchools, IReadOnlyDictionary<string, string> versions, List<string> errors)
    {
        if (deck.MaxCards < 1) errors.Add($"{label}: maxCards must be >= 1 (was {deck.MaxCards})");
        if (deck.MaxCopies < 1) errors.Add($"{label}: maxCopies must be >= 1 (was {deck.MaxCopies})");
        if (deck.MaxSchoolCopies < 1) errors.Add($"{label}: maxSchoolCopies must be >= 1 (was {deck.MaxSchoolCopies})");
        if (deck.MaxTreasure < 0) errors.Add($"{label}: maxTreasure must be >= 0 (was {deck.MaxTreasure})");

        var maxCards = deck.MaxCards ?? Deck.DefaultMaxCards;
        var maxCopies = deck.MaxCopies ?? Deck.DefaultMaxCopies;
        var maxTreasure = deck.MaxTreasure ?? Deck.DefaultMaxTreasure;

        // Entries that are null, unnamed or below one copy are reported by ValidateDeckCards and left out here.
        static IEnumerable<DeckCardDto> Counted(IReadOnlyList<DeckCardDto?>? cards) =>
            (cards ?? Array.Empty<DeckCardDto?>()).Where(c => c is { Spell: not null, Copies: >= 1 }).Select(c => c!);

        var main = Counted(deck.Cards).ToList();
        var total = main.Sum(c => (long)c.Copies!.Value);
        if (maxCards >= 1 && total > maxCards)
            errors.Add($"{label}: main deck has {total} cards but maxCards is {maxCards}");

        foreach (var g in main.GroupBy(c => versions.GetValueOrDefault(c.Spell!, c.Spell!)))
        {
            var copies = g.Sum(c => (long)c.Copies!.Value);
            bool own = deck.MaxSchoolCopies is not null && spellSchools.TryGetValue(g.Key, out var school) && school == deck.School;
            var most = own ? deck.MaxSchoolCopies!.Value : maxCopies;
            if (most >= 1 && copies > most)
                errors.Add($"{label}: spell '{g.Key}' has {copies} copies in the main deck but {(own ? "maxSchoolCopies" : "maxCopies")} is {most}");
            if (cardLimits.TryGetValue(g.Key, out var cardLimit) && copies > cardLimit)
                errors.Add($"{label}: spell '{g.Key}' has {copies} copies in the main deck but the card's maxCopies is {cardLimit}");
        }

        var side = Counted(deck.SideDeck).Sum(c => (long)c.Copies!.Value);
        if (maxTreasure >= 0 && side > maxTreasure)
            errors.Add($"{label}: side deck has {side} cards but maxTreasure is {maxTreasure}");
    }

    /// <summary>
    /// Characters (optional list; absent/null = none). School, gear ids and deck id must resolve
    /// against the pack; <c>base</c> is required and <c>base.maxHealth</c> must be >= 1 so the built
    /// combatant never throws. BASE chance/pierce/resist values are range-checked to [-1, 1]
    /// (<c>maxHealth</c>/<c>accuracyBonus</c> are not, consistent with gear). <c>overrides</c> is the
    /// pillar-4 escape hatch: its numeric values are DELIBERATELY not range-checked (it replaces the
    /// aggregated value verbatim), but an override <c>resist</c> key must still be a declared school.
    /// Only IMPOSSIBLE values are rejected at load (rulings Q10/Q14): <c>level</c> >= 1 when present, and in
    /// both <c>base</c> and <c>overrides</c> <c>maxHealth</c> >= 1 (where present) and <c>startingPips</c> /
    /// <c>startingPowerPips</c> >= 0. Every other override tuning value stays unchecked on purpose.
    /// A deck's school is not cross-checked against the character's school (mixed loadouts allowed).
    /// </summary>
    private static HashSet<string> ValidateCharacters(ContentPackDto pack, HashSet<string> schoolIds,
        HashSet<string> gearIds, HashSet<string> deckIds, HashSet<string> castable, List<string> errors)
    {
        var ids = new HashSet<string>();
        if (pack.Characters is null) return ids;

        for (var i = 0; i < pack.Characters.Count; i++)
        {
            var c = pack.Characters[i];
            if (c is null)
            {
                errors.Add($"characters[{i}]: entry is null");
                continue;
            }

            var label = Blank(c.Id) ? $"characters[{i}]" : $"character '{c.Id}'";
            if (Blank(c.Id)) errors.Add($"{label}: missing required field 'id'");
            else if (!ids.Add(c.Id)) errors.Add($"{label}: duplicate character id '{c.Id}'");
            if (Blank(c.Name)) errors.Add($"{label}: missing required field 'name'");

            if (Blank(c.School)) errors.Add($"{label}: missing required field 'school'");
            else if (!schoolIds.Contains(c.School))
                errors.Add($"{label}: unknown school '{c.School}'");

            if (c.Level is < 1)
                errors.Add($"{label}: level must be >= 1 (was {c.Level})");

            if (c.Base is null)
            {
                errors.Add($"{label}: missing required field 'base'");
            }
            else
            {
                if (c.Base.MaxHealth is null) errors.Add($"{label}: missing required field 'base.maxHealth'");
                else if (c.Base.MaxHealth < 1)
                    errors.Add($"{label}: base.maxHealth must be >= 1 (was {c.Base.MaxHealth})");
                ValidateStats(label, "base", c.Base, schoolIds, rangeCheck: true, errors);
            }

            if (c.Overrides is not null)
                ValidateStats(label, "overrides", c.Overrides, schoolIds, rangeCheck: false, errors);

            if (c.Gear is not null)
            {
                for (var k = 0; k < c.Gear.Count; k++)
                {
                    var gearId = c.Gear[k];
                    if (Blank(gearId)) errors.Add($"{label} gear[{k}]: entry is null or blank");
                    else if (!gearIds.Contains(gearId)) errors.Add($"{label} gear[{k}]: unknown gear '{gearId}'");
                }
            }

            if (c.Deck is not null && !deckIds.Contains(c.Deck))
                errors.Add($"{label}: unknown deck '{c.Deck}'");

            for (var k = 0; k < (c.Cheats?.Count ?? 0); k++)
                ValidateCheat($"{label} cheats[{k}]", c.Cheats![k], schoolIds, castable, errors);

            if (c.Roguelike is { } rl) ValidateRoguelike(label, rl, errors);
        }

        // A variant wears the drawing of an enemy of the card file (0.8.4.4 task 5.1).
        var enemies = pack.Characters.Where(c => c?.Roguelike is not null && !Blank(c.Id)).Select(c => c!.Id!).ToHashSet();
        foreach (var c in pack.Characters)
            if (c?.Roguelike?.Looks is { } looks && !enemies.Contains(looks))
                errors.Add($"character '{c.Id}': roguelike.looks '{looks}' is no enemy of the card file");

        return ids;
    }

    /// <summary>The roguelike block of an enemy character: a known kind, a floor 1 to 5, XP of at least 1, and a band of map levels (both ends or none) that is in order.</summary>
    private static void ValidateRoguelike(string label, RoguelikeDto r, List<string> errors)
    {
        if (Blank(r.Kind)) errors.Add($"{label}: missing required field 'roguelike.kind'");
        else if (!Enum.TryParse<RoguelikeKind>(r.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind) || int.TryParse(r.Kind, out _))
            errors.Add($"{label}: unknown roguelike kind '{r.Kind}' (regular, elite, miniboss or boss)");
        if (r.Arc is null) errors.Add($"{label}: missing required field 'roguelike.arc'");
        else if (r.Arc is < 1 or > 5) errors.Add($"{label}: roguelike.arc must be 1 to 5 (was {r.Arc})");
        if (r.Xp is null) errors.Add($"{label}: missing required field 'roguelike.xp'");
        else if (r.Xp < 1) errors.Add($"{label}: roguelike.xp must be >= 1 (was {r.Xp})");
        if ((r.BandFrom is null) != (r.BandTo is null)) errors.Add($"{label}: roguelike.bandFrom and roguelike.bandTo come together or not at all");
        else if (r.BandFrom is { } from && r.BandTo is { } to)
        {
            if (from < 1) errors.Add($"{label}: roguelike.bandFrom must be >= 1 (was {from})");
            if (to < from) errors.Add($"{label}: roguelike.bandTo must not be below bandFrom (was {from} to {to})");
        }
        if (r.LastRows == true && !string.Equals(r.Kind, "regular", StringComparison.OrdinalIgnoreCase) && !string.Equals(r.Kind, "elite", StringComparison.OrdinalIgnoreCase))
            errors.Add($"{label}: roguelike.lastRows goes with a regular or an elite");
    }

    /// <summary>One cheat of a boss: its words name known values, its spells and schools exist, and it either casts or changes.</summary>
    private static void ValidateCheat(string label, CheatDto? c, HashSet<string> schoolIds, HashSet<string> castable, List<string> errors)
    {
        if (c is null) { errors.Add($"{label}: entry is null"); return; }
        static bool Known<T>(string? word) where T : struct, Enum =>
            word is null || (Enum.TryParse<T>(word, ignoreCase: true, out var v) && Enum.IsDefined(v) && !int.TryParse(word, out _));
        CheatWhen? when = null;
        if (Blank(c.When)) errors.Add($"{label}: missing required field 'when'");
        else if (!Known<CheatWhen>(c.When)) errors.Add($"{label}: unknown when '{c.When}'");
        else when = Enum.Parse<CheatWhen>(c.When!, ignoreCase: true);
        if (!Known<CheatBy>(c.By)) errors.Add($"{label}: unknown by '{c.By}'");
        if (!Known<CheatKind>(c.Kind)) errors.Add($"{label}: unknown kind '{c.Kind}'");
        if (!Known<CheatOn>(c.On)) errors.Add($"{label}: unknown on '{c.On}'");
        if (!Known<CombatantEffectKind>(c.CasterHas)) errors.Add($"{label}: unknown casterHas '{c.CasterHas}'");
        if (c.Round is < 1) errors.Add($"{label}: round must be >= 1 (was {c.Round})");
        if (c.Every is < 0) errors.Add($"{label}: every must be >= 0 (was {c.Every})");
        if (c.Chance is <= 0 or > 1) errors.Add($"{label}: chance must be above 0 and at most 1 (was {c.Chance})");
        if (when == CheatWhen.Low && c.Below is not (> 0 and < 1)) errors.Add($"{label}: a low cheat needs below between 0 and 1");
        if (when == CheatWhen.Lost && c.Amount is not >= 1) errors.Add($"{label}: a lost cheat needs an amount of 1 or more");
        if (when != CheatWhen.Lost && c.Amount is not null) errors.Add($"{label}: amount goes with a lost cheat");
        if (c.CountPerWizard is < 1) errors.Add($"{label}: countPerWizard must be >= 1 (was {c.CountPerWizard})");
        if (when != CheatWhen.Counted && c.CountPerWizard is not null) errors.Add($"{label}: countPerWizard goes with a counted cheat");
        if (c.MinEnemies is < 1) errors.Add($"{label}: minEnemies must be >= 1 (was {c.MinEnemies})");
        if (c.Spells is { } counted)
        {
            if (when is not (CheatWhen.Casts or CheatWhen.Counted)) errors.Add($"{label}: spells goes with a casts or counted cheat");
            if (counted.Count == 0 || counted.Any(Blank)) errors.Add($"{label}: spells must list spell ids");
        }
        if (c.FromCounted == true && when is not (CheatWhen.RoundStart or CheatWhen.RoundEnd)) errors.Add($"{label}: fromCounted goes with a roundStart or roundEnd cheat");
        if (c.OneOf == true && c.Casts is not { Count: >= 2 }) errors.Add($"{label}: oneOf needs two spells or more in casts");
        if (c.StandIn is < 1) errors.Add($"{label}: standIn must be >= 1 (was {c.StandIn})");
        foreach (var id in c.Casts ?? Array.Empty<string?>())
            if (Blank(id) || !castable.Contains(id!)) errors.Add($"{label}: unknown spell '{id}' in casts");
        if (c.Change is { } change)
        {
            if (when != CheatWhen.Casts) errors.Add($"{label}: only a casts cheat can change a spell");
            if (c.Casts is { Count: > 0 }) errors.Add($"{label}: a cheat either casts or changes, not both");
            if (change.Factor is < 0) errors.Add($"{label}: change.factor must be >= 0");
            foreach (var s in change.Schools ?? Array.Empty<string?>())
                if (Blank(s) || !schoolIds.Contains(s!)) errors.Add($"{label}: unknown school '{s}' in change");
        }
        else if (c.Casts is not { Count: > 0 } && c.Says is null) errors.Add($"{label}: casts nothing, changes nothing and says nothing");
        if (Enum.TryParse<CheatOn>(c.On, true, out var on) && on is CheatOn.Caster or CheatOn.Targets && when != CheatWhen.Casts && when != CheatWhen.Counted)
            errors.Add($"{label}: only a casts cheat can land on the caster or the targets");
    }

    /// <summary>A character stat block (<c>base</c> or <c>overrides</c>): resist keys always checked against schools; values range-checked only when <paramref name="rangeCheck"/>.</summary>
    private static void ValidateStats(string label, string block, CharacterStatsDto s, HashSet<string> schoolIds,
        bool rangeCheck, List<string> errors)
    {
        // Hard invariants (rulings Q10/Q14), checked in BOTH blocks: values the engine cannot build a combatant from.
        // base.maxHealth is reported by the caller (required + >= 1); an override maxHealth only when present.
        if (block == "overrides" && s.MaxHealth < 1)
            errors.Add($"{label}: {block}.maxHealth must be >= 1 (was {s.MaxHealth})");
        if (s.StartingPips < 0)
            errors.Add($"{label}: {block}.startingPips must be >= 0 (was {s.StartingPips})");
        if (s.StartingPowerPips < 0)
            errors.Add($"{label}: {block}.startingPowerPips must be >= 0 (was {s.StartingPowerPips})");

        if (rangeCheck)
        {
            CheckUnit(label, $"{block}.critChance", s.CritChance, errors);
            CheckUnit(label, $"{block}.blockChance", s.BlockChance, errors);
            CheckUnit(label, $"{block}.pierce", s.Pierce, errors);
            CheckUnit(label, $"{block}.powerPipChance", s.PowerPipChance, errors);
            CheckRating(label, $"{block}.critRating", s.CritRating, errors);
            CheckRating(label, $"{block}.blockRating", s.BlockRating, errors);
            // Boosts may pass 100% (a boss has 137%), but a cut of more than all of it can not be.
            foreach (var (name, value) in new[] { ("damageBoost", s.DamageBoost), ("healingOut", s.HealingOut), ("healingIn", s.HealingIn) })
                if (value is < -1.0 || value is { } v && (double.IsNaN(v) || double.IsInfinity(v)))
                    errors.Add($"{label}: {block}.{name} must be a number of at least -1 (was {value})");
        }

        if (s.Resist is null) return;
        foreach (var (school, amount) in s.Resist)
        {
            if (!schoolIds.Contains(school))
                errors.Add($"{label}: unknown {block} resist school '{school}'");
            if (rangeCheck)
                CheckUnit(label, $"{block} resist '{school}'", amount, errors);
        }
    }

    /// <summary>
    /// Encounters (optional list; absent/null = none). Each team is required and non-empty
    /// (DuelState rejects an empty team); each slot needs a known character and a controller of
    /// <c>ai</c>|<c>player</c> (case-insensitive). The ai/player MIX is deliberately NOT constrained
    /// (PvP/PvE is descriptive), and a character id may repeat across slots and sides.
    /// </summary>
    private static void ValidateEncounters(ContentPackDto pack, HashSet<string> characterIds, List<string> errors)
    {
        if (pack.Encounters is null) return;

        var charactersWithDeck = (pack.Characters ?? Array.Empty<CharacterDto?>())
            .Where(c => c is { Id: not null, Deck: not null }).Select(c => c!.Id!).ToHashSet();
        var ids = new HashSet<string>();
        for (var i = 0; i < pack.Encounters.Count; i++)
        {
            var enc = pack.Encounters[i];
            if (enc is null)
            {
                errors.Add($"encounters[{i}]: entry is null");
                continue;
            }

            var label = Blank(enc.Id) ? $"encounters[{i}]" : $"encounter '{enc.Id}'";
            if (Blank(enc.Id)) errors.Add($"{label}: missing required field 'id'");
            else if (!ids.Add(enc.Id)) errors.Add($"{label}: duplicate encounter id '{enc.Id}'");
            if (Blank(enc.Name)) errors.Add($"{label}: missing required field 'name'");

            if (enc.Format is not null && !EncounterFormats.Contains(enc.Format))
                errors.Add($"{label}: unknown format '{enc.Format}' (expected one of: {string.Join(", ", EncounterFormats)})");

            ValidateTeam(label, "teamA", enc.TeamA, characterIds, charactersWithDeck, errors);
            ValidateTeam(label, "teamB", enc.TeamB, characterIds, charactersWithDeck, errors);
        }
    }

    private static void ValidateTeam(string label, string team, IReadOnlyList<EncounterSlotDto?>? slots,
        HashSet<string> characterIds, HashSet<string> charactersWithDeck, List<string> errors)
    {
        if (slots is null)
        {
            errors.Add($"{label}: missing required field '{team}'");
            return;
        }

        if (slots.Count == 0)
        {
            errors.Add($"{label}: {team} must have at least one slot");
            return;
        }

        for (var k = 0; k < slots.Count; k++)
        {
            var slot = slots[k];
            var slotLabel = $"{label} {team}[{k}]";
            if (slot is null)
            {
                errors.Add($"{slotLabel}: entry is null");
                continue;
            }

            if (Blank(slot.Character)) errors.Add($"{slotLabel}: missing required field 'character'");
            else if (!characterIds.Contains(slot.Character))
                errors.Add($"{slotLabel}: unknown character '{slot.Character}'");

            if (Blank(slot.Controller)) errors.Add($"{slotLabel}: missing required field 'controller'");
            else if (!ControllerKinds.Contains(slot.Controller, StringComparer.OrdinalIgnoreCase))
                errors.Add($"{slotLabel}: unknown controller '{slot.Controller}' (expected one of: {string.Join(", ", ControllerKinds)})");

            if (slot.Wizard is not null)
            {
                if (!string.Equals(slot.Controller, "ai", StringComparison.OrdinalIgnoreCase))
                    errors.Add($"{slotLabel}: 'wizard' is only allowed on an ai slot");
                else if (slot.Wizard == true && !Blank(slot.Character) && characterIds.Contains(slot.Character)
                         && !charactersWithDeck.Contains(slot.Character))
                    errors.Add($"{slotLabel}: wizard slot needs character '{slot.Character}' to have a deck");
            }
        }
    }

    private static void ValidateEnchant(string label, EnchantDto e, List<string> errors)
    {
        bool[] does =
        {
            e.Damage is not null, e.Healing is not null, e.Accuracy is not null || e.Pierce is not null, e.Blade is not null, e.Trap is not null,
            e.Protects is not null, e.Cloaks is not null, e.Delay is not null, e.From is not null || e.Into is not null, e.Shield is not null,
        };
        int things = does.Count(d => d);
        if (things == 0) errors.Add($"{label}: this enchant does nothing");
        if (things > 1) errors.Add($"{label}: an enchant does one thing");
        foreach (var (name, value) in new (string, double?)[] { ("damage", e.Damage), ("healing", e.Healing), ("accuracy", e.Accuracy), ("pierce", e.Pierce), ("blade", e.Blade), ("trap", e.Trap), ("shield", e.Shield), ("morePips", e.MorePips) })
            if (value <= 0) errors.Add($"{label}: {name} must be above 0 (was {Fmt(value.Value)})");
        if (e.Protects is not (null or "helpful" or "harmful")) errors.Add($"{label}: unknown protects '{e.Protects}'");
        if (e.Delay is not (null or "before" or "after")) errors.Add($"{label}: unknown delay '{e.Delay}'");
        if (e.MorePips is not null && e.Delay is null) errors.Add($"{label}: morePips goes with a delay");
        if (e.From is null != e.Into is null) errors.Add($"{label}: 'from' and 'into' go together");
    }

    private static void ValidateEffects(SpellDto spell, string spellLabel, HashSet<string> schoolIds, List<string> errors)
    {
        if (spell.Effects is null)
        {
            errors.Add($"{spellLabel}: missing required field 'effects'");
            return;
        }

        if (spell.Effects.Count == 0)
        {
            errors.Add($"{spellLabel}: must have at least one effect");
            return;
        }

        ValidateEffectList(spell, spellLabel, "effects", spell.Effects, schoolIds, errors);
    }

    /// <summary>
    /// <c>casterEffects</c> (optional; what lands on the caster after the hit). When present it is not empty, and every
    /// effect is checked exactly like one of <c>effects</c>, except that damage, damage over time and reshuffle are refused
    /// (Core's <c>Spell.CasterEffects</c> would throw).
    /// </summary>
    private static void ValidateCasterEffects(SpellDto spell, string spellLabel, HashSet<string> schoolIds, List<string> errors)
    {
        if (spell.CasterEffects is null) return;
        if (spell.CasterEffects.Count == 0)
        {
            errors.Add($"{spellLabel}: casterEffects must have at least one effect when present (leave it out for none)");
            return;
        }

        ValidateEffectList(spell, spellLabel, "casterEffects", spell.CasterEffects, schoolIds, errors);
    }

    private static void ValidateEffectList(SpellDto spell, string spellLabel, string listName,
        IReadOnlyList<EffectDto?> effects, HashSet<string> schoolIds, List<string> errors)
    {
        var onCaster = listName.StartsWith("casterEffects", StringComparison.Ordinal);
        for (var k = 0; k < effects.Count; k++)
        {
            var effect = effects[k];
            var label = $"{spellLabel} {listName}[{k}]";
            if (effect is null)
            {
                errors.Add($"{label}: effect is null");
                continue;
            }

            if (Blank(effect.Type))
            {
                errors.Add($"{label}: missing required field 'type'");
                continue;
            }

            if (!EffectFields.TryGetValue(effect.Type, out var fields))
            {
                errors.Add($"{label}: unknown effect type '{effect.Type}' (expected one of: {string.Join(", ", EffectFields.Keys)})");
                continue;
            }

            var present = new (string Name, bool Has)[]
            {
                ("amount", effect.Amount is not null),
                ("percent", effect.Percent is not null),
                ("perTick", effect.PerTick is not null),
                ("ticks", effect.Ticks is not null),
                ("outgoingPercent", effect.OutgoingPercent is not null),
                ("incomingPercent", effect.IncomingPercent is not null),
                ("rounds", effect.Rounds is not null),
                ("kind", effect.Kind is not null),
                ("min", effect.Min is not null),
                ("max", effect.Max is not null),
                ("schools", effect.Schools is not null),
                ("drain", effect.Drain is not null),
                ("school", effect.School is not null),
                ("total", effect.Total is not null),
                ("overTimeOnly", effect.OverTimeOnly is not null),
                ("stat", effect.Stat is not null),
                ("reach", effect.Reach is not null),
                ("count", effect.Count is not null),
                ("modifiers", effect.Modifiers is not null),
                ("from", effect.From is not null),
                ("to", effect.To is not null),
                ("charm", effect.Charm is not null),
                ("atEnd", effect.AtEnd is not null),
                ("or", effect.Or is not null),
                ("needs", effect.Needs is not null),
                ("times", effect.Times is not null),
                ("then", effect.Then is not null),
                ("toCaster", effect.ToCaster is not null),
                ("of", effect.Of is not null),
                ("power", effect.Power is not null),
                ("enchant", effect.Enchant is not null),
                ("onBalance", effect.OnBalance is not null),
                ("minions", effect.Minions is not null),
                ("backfires", effect.Backfires is not null),
                ("perTargetPip", effect.PerTargetPip is not null),
                ("shadow", effect.Shadow is not null),
                ("form", effect.Form is not null),
                ("pipFromRank", effect.PipFromRank is not null),
                ("what", effect.What is not null),
                ("on", effect.On is not null),
                ("shape", effect.Shape is not null),
                ("splitsAt", effect.SplitsAt is not null),
                ("upgrade", effect.Upgrade is not null),
                ("strength", effect.Strength is not null),
                ("otherSchool", effect.OtherSchool is not null),
                ("bySchool", effect.BySchool is not null),
                ("perCharm", effect.PerCharm is not null),
                ("mostCharms", effect.MostCharms is not null),
                ("step", effect.Step is not null),
                ("doublePipEvery", effect.DoublePipEvery is not null),
                ("steps", effect.Steps is not null),
                ("hitCap", effect.HitCap is not null),
                ("shapes", effect.Shapes is not null),
                ("spell", effect.Spell is not null),
            };
            if (effect.Type is "dot" or "hot" && effect.Total is not null && effect.PerTick is null) fields = new[] { "total", "ticks" };
            if (effect.Type == "aura" && (effect.Modifiers is not null || effect.PipFromRank is not null)) fields = new[] { "rounds" };

            var optional = OptionalEffectFields.TryGetValue(effect.Type, out var opt) ? opt : Array.Empty<string>();
            foreach (var (name, has) in present)
            {
                if (has && !fields.Contains(name) && !optional.Contains(name))
                    errors.Add($"{label}: field '{name}' is not valid for effect type '{effect.Type}'");
                else if (!has && fields.Contains(name))
                    errors.Add($"{label}: missing required field '{name}' for effect type '{effect.Type}'");
            }

            if (effect.Type == "damage")
            {
                var hasAmount = effect.Amount is not null;
                var hasMin = effect.Min is not null;
                var hasMax = effect.Max is not null;
                if (hasMin != hasMax)
                    errors.Add($"{label}: 'min' and 'max' must both be present or both absent (damage range)");
                else if (hasAmount && hasMin)
                    errors.Add($"{label}: damage takes 'amount' OR 'min'+'max', not both");
                else if (!hasAmount && !hasMin)
                    errors.Add($"{label}: missing required field 'amount' (or 'min'+'max') for effect type 'damage'");
                else if (hasMin && effect.Max < effect.Min)
                    errors.Add($"{label}: max must be >= min (was min {effect.Min}, max {effect.Max})");
                if (effect.Min < 0) errors.Add($"{label}: min must be >= 0 (was {effect.Min})");
                if (effect.Drain is { } drain && !(drain > 0 && drain <= 1))
                    errors.Add($"{label}: drain must be above 0 and at most 1 (was {Fmt(drain)})");
            }

            if (effect.Or is { } others)
            {
                ValidateEffectList(spell, spellLabel, $"{listName}[{k}].or", others, schoolIds, errors);
                if (others.Count == 0 || others.Any(o => o?.Type is not null and not "damage" || o?.Or is not null))
                    errors.Add($"{label}: or must list further effects of the type 'damage'");
            }

            if (effect.Type == "trade")
            {
                bool choice = listName.EndsWith(".of", StringComparison.Ordinal) && effect.Needs is { Count: 0 };       // one of several: something for the caster, or several things together
                if (effect.Needs is not null && !choice) ValidateNeeds(label, effect.Needs, schoolIds, errors);
                if (effect.Times < 1) errors.Add($"{label}: times must be >= 1 (was {effect.Times})");
                if (effect.SplitsAt < 2) errors.Add($"{label}: splitsAt must be >= 2 (was {effect.SplitsAt})");
                if (effect.SplitsAt is not null && effect.Then?.Any(t => t?.Type is "dot" or "hot" or "aura" or "summon") != true) errors.Add($"{label}: splitsAt is for effects over time, auras and minions");
                if (effect.Then is { Count: 0 } && effect.Needs?.Any(n => n?.Take != "nothing") != true) errors.Add($"{label}: then must have at least one effect when nothing is removed");
                if (effect.Then is { Count: > 0 } then) ValidateEffectList(spell, spellLabel, $"{listName}[{k}].then", then, schoolIds, errors);
                if (effect.ToCaster == true && effect.Then?.Any(t => t?.Type is "damage" or "dot" or "reshuffle") == true)
                    errors.Add($"{label}: a trade cannot damage the caster or reshuffle");
            }

            if (effect.Of is { } choices)
            {
                ValidateEffectList(spell, spellLabel, $"{listName}[{k}].of", choices, schoolIds, errors);
                if (choices.Count < 2) errors.Add($"{label}: of must have at least two effects");
                if (choices.Any(o => o?.Type == "oneOf" || o is { Type: "trade", Needs.Count: not 0 })) errors.Add($"{label}: of cannot hold trades");
                if (choices.Any(o => o?.Type == "damage") && !choices.Any(o => o is { Type: "trade", ToCaster: true }))
                    errors.Add($"{label}: direct hits belong in 'or' of a damage effect, unless another choice is for the caster");
            }

            if (effect.BySchool is { } bySchool)
            {
                if (listName.Contains(".then", StringComparison.Ordinal) || listName.Contains(".of", StringComparison.Ordinal) || listName.Contains(".bySchool", StringComparison.Ordinal)
                    || listName.StartsWith("better", StringComparison.Ordinal) || spell.Shares is not null) errors.Add($"{label}: 'casterSchool' stands by itself in effects, also or casterEffects");
                if (bySchool.Count == 0) errors.Add($"{label}: bySchool must have at least one school");
                foreach (var (school, mine) in bySchool)
                {
                    if (!schoolIds.Contains(school)) errors.Add($"{label}: unknown school '{school}' in bySchool");
                    if (mine is not { Count: > 0 }) { errors.Add($"{label}: school '{school}' in bySchool needs at least one effect"); continue; }
                    foreach (var no in mine.Where(e => e?.Type is not null && NotBySchool.Contains(e.Type))) errors.Add($"{label}: '{no!.Type}' cannot go by the school of the caster");
                    ValidateEffectList(spell, spellLabel, $"{listName}[{k}].bySchool.{school}", mine, schoolIds, errors);
                }
            }

            if (effect.Steps is { } steps)
            {
                ValidateEffectList(spell, spellLabel, $"{listName}[{k}].steps", steps, schoolIds, errors);
                if (steps.Count == 0 || steps.Any(s => s is not { Type: "aura", Step: >= 2, Form: null })) errors.Add($"{label}: steps must list auras with a step from 2 up");
            }

            if (effect.Type == "enchant" && effect.Enchant is { } enchant)
            {
                if (spell.TargetMode != "self") errors.Add($"{label}: effect type 'enchant' needs targetMode 'self' (was '{spell.TargetMode}')");
                if (listName != "effects" || effects.Count > 1 || spell.CasterEffects is not null || spell.Also is not null) errors.Add($"{label}: an enchant stands alone on its card");
                ValidateEnchant(label, enchant, errors);
            }

            if (effect.OnBalance is < 0 or > 1) errors.Add($"{label}: onBalance must be between 0 and 1 (was {Fmt(effect.OnBalance.Value)})");
            if (effect is { OnBalance: not null, Schools: not [Core.Spell.TargetSchool] }) errors.Add($"{label}: onBalance needs the schools ['target']");
            if (effect.Strength is { } kept && !(kept > 0 && kept <= 1)) errors.Add($"{label}: strength must be above 0 and at most 1 (was {Fmt(kept)})");
            if (effect.PerCharm is null != effect.MostCharms is null) errors.Add($"{label}: perCharm and mostCharms go together");
            if (effect.PerCharm <= 0) errors.Add($"{label}: perCharm must be above 0 (was {Fmt(effect.PerCharm.Value)})");
            if (effect.MostCharms < 1) errors.Add($"{label}: mostCharms must be >= 1 (was {effect.MostCharms})");
            if (effect.Step < 1) errors.Add($"{label}: step must be >= 1 (was {effect.Step})");
            if (effect is { Step: not null, Form: true }) errors.Add($"{label}: a form has no step");
            if (effect.DoublePipEvery < 2) errors.Add($"{label}: doublePipEvery must be >= 2 (was {effect.DoublePipEvery})");
            if (effect.Type == "lengthen" && effect.Kind is not (null or "heal" or "damage")) errors.Add($"{label}: unknown kind '{effect.Kind}' for effect type 'lengthen'");
            if (effect.Type == "push" && effect.School is not null && effect.Kind != "ward") errors.Add($"{label}: only a pushed ward can change its school");
            if (effect.Type is "loseHealth" or "spike" or "pact" or "confuse" or "guardian" or "absorbToBlade" && effect.Percent is { } share && !(share > 0 && share <= 1)) errors.Add($"{label}: percent must be above 0 and at most 1 (was {Fmt(share)})");

            if (onCaster && effect.Type is "damage" or "dot" or "reshuffle")
            {
                errors.Add($"{label}: effect type '{effect.Type}' is not allowed in casterEffects (it cannot damage the caster or reshuffle; put it in effects)");
                continue;
            }

            if (effect.Type == "reshuffle" && spell.TargetMode != "self")
                errors.Add($"{label}: effect type 'reshuffle' needs targetMode 'self' (was '{spell.TargetMode}')");

            if (effect.Schools is not null)
            {
                for (var i = 0; i < effect.Schools.Count; i++)
                {
                    var sid = effect.Schools[i];
                    if (Blank(sid)) errors.Add($"{label}: schools[{i}] is null or blank");
                    else if (!schoolIds.Contains(sid) && sid is not (Core.Spell.CasterSchool or Core.Spell.TargetSchool))
                        errors.Add($"{label}: unknown school '{sid}' in schools");
                }
            }

            if (effect.School is not null && !schoolIds.Contains(effect.School) && !(effect.Type == "damage" && effect.School == Core.Spell.RandomSchool) && !(effect.Type is "damage" or "dot" && effect.School == Core.Spell.CasterSchool)
                && !(effect.Type == "pips" && effect.School is Core.Spell.TargetSchool or PipsEffect.ChosenSchool))
                errors.Add($"{label}: unknown school '{effect.School}'");
            if (effect.Type == "charm" && effect.Stat is not null && !CharmStats.Contains(effect.Stat))
                errors.Add($"{label}: unknown stat '{effect.Stat}' (expected one of: {string.Join(", ", CharmStats)})");
            if (effect.Reach is not null && !DispelReaches.Contains(effect.Reach))
                errors.Add($"{label}: unknown reach '{effect.Reach}' (expected one of: {string.Join(", ", DispelReaches)})");
            if (effect.From is not null && !schoolIds.Contains(effect.From)) errors.Add($"{label}: unknown school '{effect.From}' in from");
            if (effect.To is not null && !schoolIds.Contains(effect.To) && effect.To != Core.Spell.RandomSchool) errors.Add($"{label}: unknown school '{effect.To}' in to");
            if (effect.Type is "steal" or "push" or "cleanse" && effect.Kind is not null
                && (!HangingKinds.Contains(effect.Kind) || (effect.Kind == "pip" && effect.Type != "steal")))
                errors.Add($"{label}: unknown kind '{effect.Kind}' for effect type '{effect.Type}'");
            if (effect.Type == "pips" && effect.Count == 0) errors.Add($"{label}: count must not be 0");
            if (effect.Count < 1 && effect.Type != "pips") errors.Add($"{label}: count must be >= 1 (was {effect.Count})");
            if (effect.Total < 0) errors.Add($"{label}: total must be >= 0 (was {effect.Total})");
            if (effect.Modifiers is { Count: 0 } && !(effect.Type == "global" && effect.HitCap is not null)) errors.Add($"{label}: modifiers must have at least one entry");
            if (effect.HitCap < 1) errors.Add($"{label}: hitCap must be >= 1 (was {effect.HitCap})");
            if (effect.Shapes is { Count: 0 }) errors.Add($"{label}: shapes must name at least one shape");
            ValidateModifiers(label, effect.Modifiers, schoolIds, errors);
            if (effect.Type == "global" && effect.Modifiers is { } all && all.Any(m => m?.School == Core.Spell.TargetSchool || m is { Incoming: true, Stat: "pierce" or "drain" }))
                errors.Add($"{label}: a global has no target, and only damage, healing and turn can be incoming there");
            if (effect.Form == true && effect.Modifiers is null) errors.Add($"{label}: a form needs modifiers");
            if (effect.PipFromRank < 1) errors.Add($"{label}: pipFromRank must be >= 1 (was {effect.PipFromRank})");
            if (effect is { Type: "aura", Power: not null, PipFromRank: null }) errors.Add($"{label}: power goes with pipFromRank");
            if (effect.Backfires is { } back && !(back > 0 && back < 1)) errors.Add($"{label}: backfires must be between 0 and 1 (was {Fmt(back)})");
            if (effect.Type == "pips" && new[] { effect.Power == true, effect.School is not null, effect.Shadow == true }.Count(x => x) > (effect.Count < 0 ? 0 : 1))
                errors.Add($"{label}: pips are power pips, of a school or shadow pips, and only when it gives them");
            if (effect.Type == "pact" && effect.What is not null && (!Things.Contains(effect.What) || effect.What is "health" or "stun" or "minionRank" or "hanging"))
                errors.Add($"{label}: a pact cannot ask for '{effect.What}'");
            if (effect.On is not (null or "caster")) errors.Add($"{label}: unknown on '{effect.On}' (only 'caster', or leave it out for the target)");
            if (effect.Type == "pact" && listName == "effects" && spell.TargetMode is not ("singleEnemy" or "self")) errors.Add($"{label}: on more than one target a pact belongs in casterEffects");
            if (effect.Type == "swap" && effect.What is not null && !Swapped.Contains(effect.What)) errors.Add($"{label}: '{effect.What}' cannot be swapped (expected one of: {string.Join(", ", Swapped)})");
            if (effect.Type == "steal" && effect is { Rounds: not null, Kind: not "overTime" }) errors.Add($"{label}: rounds on a steal go with the kind 'overTime'");
            if (effect.Upgrade == true && effect.Minions is not { Count: 2 }) errors.Add($"{label}: an upgrade has two minions");
            if (effect.Type == "polymorph" && (spell.TargetMode != "self" || effects.Count > 1)) errors.Add($"{label}: a polymorph stands alone on a card for 'self'");

            if (effect.Amount < 0) errors.Add($"{label}: amount must be >= 0 (was {effect.Amount})");
            if (effect.PerTick < 0) errors.Add($"{label}: perTick must be >= 0 (was {effect.PerTick})");
            if (effect.Ticks < 1) errors.Add($"{label}: ticks must be >= 1 (was {effect.Ticks})");
            if (effect.Rounds < 1) errors.Add($"{label}: rounds must be >= 1 (was {effect.Rounds})");
            if (effect.Kind is not null && !DispelKinds.Contains(effect.Kind) && effect.Type == "dispel")
                errors.Add($"{label}: unknown dispel kind '{effect.Kind}' (expected one of: {string.Join(", ", DispelKinds)})");
        }
    }

    private static bool Blank([NotNullWhen(false)] string? s) => string.IsNullOrWhiteSpace(s);

    private static string Fmt(double d) => d.ToString(CultureInfo.InvariantCulture);
}
