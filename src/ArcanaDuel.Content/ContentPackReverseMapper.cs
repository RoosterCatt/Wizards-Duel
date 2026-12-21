using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>
/// The inverse of <see cref="ContentPackMapper"/>: turns a resolved <see cref="ContentPack"/> back into a
/// <see cref="ContentPackDto"/> tree so it can be serialized and re-loaded. It covers EVERY kind (the
/// loader rejects unmapped members and requires a full pack), and emits every field explicitly (except the
/// optional spell, deck, encounter and slot fields that sit at their default, which are left out) so a
/// round-trip is lossless. Adding a content kind or effect = add an arm here next to the mapper's.
/// </summary>
internal static class ContentPackReverseMapper
{
    public static ContentPackDto ToDto(ContentPack pack) => new(
        pack.Id,
        pack.Name,
        pack.Provenance,
        pack.Schools.Select(s => (SchoolDto?)new SchoolDto(s.Id, s.Name, s.Opposes, KindName(s.Kind), s.Identity)).ToList(),
        pack.Spells.Select(s => (SpellDto?)ToDto(s)).ToList(),
        pack.Gear.Select(g => (GearDto?)ToDto(g)).ToList(),
        pack.Decks.Select(d => (DeckDto?)ToDto(d)).ToList(),
        pack.Characters.Select(c => (CharacterDto?)ToDto(c)).ToList(),
        pack.Encounters.Select(e => (EncounterDto?)ToDto(e)).ToList(),
        pack.Minions.Count == 0 ? null : pack.Minions.Select(m => (MinionDto?)ToDto(m)).ToList(),
        pack.MinionSpells.Count == 0 ? null : pack.MinionSpells.Select(s => (SpellDto?)ToDto(s)).ToList(),
        pack.Shapes.Count == 0 ? null : pack.Shapes.Select(s => (ShapeDto?)ToDto(s)).ToList(),
        pack.BossSpells.Count == 0 ? null : pack.BossSpells.Select(s => (SpellDto?)ToDto(s)).ToList());

    private static ShapeDto ToDto(ShapeKind s) => new(s.Id, s.Name, s.SchoolId, s.MaxHealth,
        s.Cards.GroupBy(c => c.Id).Select(g => (DeckCardDto?)new DeckCardDto(g.Key, g.Count())).ToList(),
        s.Resist.Count == 0 ? null : new Dictionary<string, double>(s.Resist), s.Modifiers.Count == 0 ? null : ToDto(s.Modifiers),
        Some(s.CritChance), Some(s.BlockChance), Some(s.PowerPipChance));

    private static MinionDto ToDto(MinionKind m) => new(m.Id, m.Name, m.SchoolId, m.Rank,
        m.Ways.Select(way => (IReadOnlyList<MinionStepDto?>?)way.Select(s => (MinionStepDto?)new MinionStepDto(
            s.Spells.Count == 0 ? null : s.Spells.Select(x => (string?)x.Id).ToList(),
            s.Pick == MinionPick.Any ? null : Camel(s.Pick), s.Aim == MinionAim.Wizard ? null : Camel(s.Aim))).ToList()).ToList());

    private static string KindName(SchoolKind kind) => kind switch
    {
        SchoolKind.Primary => "primary",
        SchoolKind.Astral => "astral",
        SchoolKind.Shadow => "shadow",
        _ => throw new NotSupportedException($"No JSON name for school kind '{kind}'."),
    };

    private static SpellDto ToDto(Spell s) => new(
        s.Id,
        s.Name,
        s.SchoolId,
        s.PipCost,
        s.Accuracy,
        ModeName(s.Mode),
        s.Effects.Select(e => (EffectDto?)ToDto(e)).ToList(),
        s.AllowedInPvE ? null : false,
        s.AllowedInPvP ? null : false,
        s.PvPLevel,
        s.CasterEffects.Count > 0 ? s.CasterEffects.Select(e => (EffectDto?)ToDto(e)).ToList() : null,
        s.MaxCopies,
        Parts(s.Also),
        s.SelfHits.Count > 0 ? s.SelfHits.Select(e => (EffectDto?)ToDto(e)).ToList() : null,
        s.IsX ? true : null,
        s.SchoolPips.Count > 0 ? s.SchoolPips.ToList() : null,
        ToDto(s.Better),
        s.Fusion is { } f ? new FusionDto(new[] { f.A, f.B }, f.School, f.InDecks ? true : null) : null,
        s.Shares.Count == 0 ? null : s.Shares.Select(x => (ShareDto?)new ShareDto(x.Effects.Select(e => (EffectDto?)ToDto(e)).ToList(),
            x.CasterEffects?.Select(e => (EffectDto?)ToDto(e)).ToList(), ToDto(x.Better))).ToList(),
        s.ShadowPips > 0 ? s.ShadowPips : null,
        s.VersionOf, s.Version, s.UsedUp ? true : null,
        s.IsX && !s.Summons.Any() ? s.MostPips : null,
        s.ItemOnly ? true : null, s.LooksLike, s.Protects == Protection.None ? null : Camel(s.Protects));

    private static BetterDto? ToDto(Better? b) => b is null ? null
        : new BetterDto(b.Needs.Select(ToDto).ToList(), b.Effects.Select(e => (EffectDto?)ToDto(e)).ToList(), b.One ? true : null, Parts(b.Also));

    private static IReadOnlyList<SpellPartDto?>? Parts(IReadOnlyList<SpellPart> parts) => parts.Count == 0 ? null
        : parts.Select(p => (SpellPartDto?)new SpellPartDto(ModeName(p.Mode), p.Effects.Select(e => (EffectDto?)ToDto(e)).ToList(), p.First ? true : null)).ToList();

    private static NeedDto? ToDto(Need n) => new(n.What == Thing.Hanging ? ContentPackMapper.HangingPrefix + n.School : Camel(n.What), n.Count == 1 ? null : n.Count, n.OnCaster ? "caster" : n.OnEither ? "either" : null,
        n.Taking == Taking.Them ? null : Camel(n.Taking), n.AtMost ? true : null);

    private static double? Some(double value) => value == 0.0 ? null : value;

    private static string Camel(Enum value)
    {
        string name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static IReadOnlyList<ModifierDto?> ToDto(IReadOnlyList<Modifier> modifiers) =>
        modifiers.Select(m => (ModifierDto?)new ModifierDto(Camel(m.Stat), m.Percent, m.School, m.Incoming ? true : null, m.To)).ToList();

    private static string ModeName(TargetMode mode) => mode switch
    {
        TargetMode.SingleEnemy => "singleEnemy",
        TargetMode.AllEnemies => "allEnemies",
        TargetMode.SelfOrAlly => "selfOrAlly",
        TargetMode.Self => "self",
        TargetMode.AllAllies => "allAllies",
        TargetMode.OwnMinion => "ownMinion",
        TargetMode.EnemyMinion => "enemyMinion",
        TargetMode.SelectedEnemies => "selectedEnemies",
        TargetMode.OtherAlly => "otherAlly",
        TargetMode.SelectedAllies => "selectedAllies",
        _ => throw new NotSupportedException($"No JSON name for target mode '{mode}'."),
    };

    private static EffectDto ToDto(SpellEffect e) => e switch
    {
        DamageEffect d => (d.IsRange
            ? Effect("damage", min: d.Min, max: d.Max, drain: d.DrainPercent > 0.0 ? d.DrainPercent : null)
            : Effect("damage", amount: d.Amount, drain: d.DrainPercent > 0.0 ? d.DrainPercent : null))
            with { School = d.School, Or = d.Or.Count > 0 ? d.Or.Select(o => (EffectDto?)ToDto(o)).ToList() : null, Backfires = Some(d.Backfires), PerTargetPip = d.PerTargetPip ? true : null },
        HealEffect h => Effect("heal", amount: h.Amount),
        BladeEffect b => Effect("blade", percent: b.Percent, schools: b.Schools) with { PerCharm = Some(b.PerCharm), MostCharms = b.MostCharms == 0 ? null : b.MostCharms },
        WeaknessEffect w => Effect("weakness", percent: w.Percent, schools: w.Schools) with { OnBalance = w.OnBalance },
        ShieldEffect s => Effect("shield", percent: s.Percent, schools: s.Schools) with { OnBalance = s.OnBalance },
        TrapEffect t => Effect("trap", percent: t.Percent, schools: t.Schools) with { OverTimeOnly = t.OverTimeOnly ? true : null },
        CharmEffect c => Effect("charm", percent: c.Percent, schools: c.Schools) with { Stat = Camel(c.Stat) },
        DotEffect d => (d.Total == d.PerTick * d.Ticks ? Effect("dot", perTick: d.PerTick, ticks: d.Ticks)
            : Effect("dot", ticks: d.Ticks) with { Total = d.Total }) with { School = d.School, AtEnd = d.AtEnd ? true : null },
        HotEffect h => h.Total == h.PerTick * h.Ticks ? Effect("hot", perTick: h.PerTick, ticks: h.Ticks)
            : Effect("hot", ticks: h.Ticks) with { Total = h.Total },
        AuraEffect a => (a.Equals(new AuraEffect(a.OutgoingPercent, a.IncomingPercent, a.Rounds) { Step = a.Step, DoublePipEvery = a.DoublePipEvery })
            ? Effect("aura", outgoingPercent: a.OutgoingPercent, incomingPercent: a.IncomingPercent, rounds: a.Rounds)
            : Effect("aura", rounds: a.Rounds) with
            {
                Modifiers = a.Modifiers.Count == 0 ? null : ToDto(a.Modifiers), Form = a.IsForm ? true : null,
                PipFromRank = a.PipFromRank > 0 ? a.PipFromRank : null, Power = a.PowerFromRank ? true : null,
            }) with { Step = a.Step == 0 ? null : a.Step, DoublePipEvery = a.DoublePipEvery == 0 ? null : a.DoublePipEvery },
        AuraStepEffect a => Effect("auraStep") with { Steps = a.Steps.Select(s => (EffectDto?)ToDto(s)).ToList() },
        CasterSchoolEffect c => Effect("casterSchool") with
        {
            BySchool = c.BySchool.ToDictionary(s => s.Key, s => (IReadOnlyList<EffectDto?>?)s.Value.Select(e => (EffectDto?)ToDto(e)).ToList()),
        },
        GlobalEffect g => Effect("global") with { Modifiers = ToDto(g.Modifiers), HitCap = g.HitCap == 0 ? null : g.HitCap },
        DispelEffect d => Effect("dispel", kind: d.Kind switch
        {
            DispelKind.Charm => "charm",
            DispelKind.Ward => "ward",
            _ => throw new NotSupportedException($"No JSON name for dispel kind '{d.Kind}'."),
        }) with { Reach = d.Reach == DispelReach.Newest ? null : Camel(d.Reach) },
        StunEffect s => Effect("stun", rounds: s.Rounds == 1 ? null : s.Rounds),
        StunBlockEffect b => Effect("stunBlock") with { Count = b.Count == 1 ? null : b.Count },
        PrismEffect p => Effect("prism") with { From = p.From, To = p.To, Charm = p.IsCharm ? true : null },
        AbsorbEffect a => Effect("absorb", amount: a.Amount),
        CounterEffect c => Effect("counter") with { School = c.School },
        DetonateEffect d => Effect("detonate", percent: d.Percent == 1.0 ? null : d.Percent) with { Count = d.Count == 1 ? null : d.Count },
        ActivateEffect a => Effect("activate", percent: a.Percent == 1.0 ? null : a.Percent) with { Count = a.Count == 1 ? null : a.Count },
        SwapEffect s => Effect("swap") with { What = Camel(s.What), Count = s.Count == 1 ? null : s.Count },
        StealEffect s => Effect("steal", kind: Camel(s.What), rounds: s.Longer == 0 ? null : s.Longer) with { Count = s.Count == 1 ? null : s.Count },
        PushEffect p => Effect("push", kind: Camel(p.What)) with { Count = p.Count == 1 ? null : p.Count, School = p.School },
        CleanseEffect c => Effect("cleanse", kind: Camel(c.What)) with { Count = c.Count == 1 ? null : c.Count },
        ShortenEffect s => Effect("shorten", rounds: s.Rounds == 1 ? null : s.Rounds),
        PipsEffect p => Effect("pips") with { Count = p.Count, Power = p.Power ? true : null, School = p.School, Shadow = p.Shadow ? true : null },
        HealWardEffect h => Effect("healWard", percent: h.Percent),
        LengthenEffect l => Effect("lengthen", kind: l.Heal ? "heal" : "damage", rounds: l.Rounds == 1 ? null : l.Rounds) with { Count = l.Count == 1 ? null : l.Count },
        EnchantEffect n => Effect("enchant") with
        {
            Enchant = new EnchantDto(n.Damage > 0 ? n.Damage : null, n.Healing > 0 ? n.Healing : null, Some(n.Accuracy), Some(n.Pierce), Some(n.Blade), Some(n.Trap),
                n.Protects == Protection.None ? null : Camel(n.Protects), n.Cloaks ? true : null, n.Delay == Delay.None ? null : Camel(n.Delay),
                n.MorePips > 0 ? n.MorePips : null, n.From, n.Into is null ? null : ToDto(n.Into), Some(n.Shield)),
        },
        OpenBladesEffect o => Effect("openBlades") with { Count = o.Count == 1 ? null : o.Count, Strength = o.Strength == 1.0 ? null : o.Strength, OtherSchool = o.OtherSchoolOnly ? true : null },
        LoseHealthEffect l => Effect("loseHealth", percent: l.Percent),
        OneOfEffect o => Effect("oneOf") with { Of = o.Of.Select(e => (EffectDto?)ToDto(e)).ToList() },
        TradeEffect t => Effect("trade") with
        {
            Needs = t.Needs.Select(ToDto).ToList(), Times = t.Times == 1 ? null : t.Times, Then = t.Then.Select(e => (EffectDto?)ToDto(e)).ToList(), ToCaster = t.ToCaster ? true : null,
            SplitsAt = t.SplitsAt == 0 ? null : t.SplitsAt,
        },
        ReshuffleEffect => Effect("reshuffle"),
        SummonEffect s => Effect("summon") with { Minions = s.Kinds.Select(k => (string?)k.Id).ToList(), Upgrade = s.Upgrades ? true : null },
        SacrificeEffect => Effect("sacrifice"),
        RestartMinionEffect => Effect("restartMinion"),
        BorrowEffect b => Effect("borrow") with { Count = b.Turns },
        SwapAllEffect => Effect("swapAll"),
        SpikeEffect s => Effect("spike", percent: s.Percent, schools: s.Schools),
        PactEffect p => Effect("pact", percent: p.Percent) with { What = Camel(p.What), On = p.OnCaster ? "caster" : null },
        ThreatEffect t => Effect(t.Rounds > 0 ? "taunt" : "pacify", rounds: Math.Abs(t.Rounds)),
        BeguileEffect => Effect("beguile"),
        ConfuseEffect c => Effect("confuse", percent: c.Chance),
        GuardianEffect g => Effect("guardian", percent: g.Percent),
        AbsorbToBladeEffect a => Effect("absorbToBlade", percent: a.Share) with { School = a.School },
        ShapeEffect s => Effect("polymorph", rounds: s.Rounds) with { Shape = s.Kind.Id },
        GiveCardEffect g => Effect("giveCard") with { Spell = g.SpellId },
        LosePipsEffect => Effect("losePips"),
        BreakShapeEffect => Effect("breakShape"),
        RandomShapeEffect r => Effect("randomShape", rounds: r.Rounds) with { Shapes = r.Of.Select(k => (string?)k.Id).ToList() },
        _ => throw new NotSupportedException($"No JSON form for effect type '{e.GetType().Name}'."),
    };

    private static EffectDto Effect(string type, int? amount = null, double? percent = null, int? perTick = null,
        int? ticks = null, double? outgoingPercent = null, double? incomingPercent = null, int? rounds = null,
        string? kind = null, int? min = null, int? max = null, IReadOnlyList<string>? schools = null, double? drain = null) =>
        new(type, amount, percent, perTick, ticks, outgoingPercent, incomingPercent, rounds, kind, min, max,
            schools is { Count: > 0 } ? schools.ToList() : null, drain);

    // The C7 gear fields are written only when the piece sets them (a neutral value is left out), so an older piece writes exactly as before.
    private static GearDto ToDto(Gear g) => new(
        g.Id,
        g.Name,
        new GearModifiersDto(g.MaxHealth, g.AccuracyBonus, g.CritChance, g.BlockChance, g.Pierce, g.PowerPipChance,
            new Dictionary<string, double>(g.Resist),
            g.DamageBoost != 0 ? g.DamageBoost : null,
            g.HealingOut != 0 ? g.HealingOut : null,
            g.HealingIn != 0 ? g.HealingIn : null,
            g.StartingPips != 0 ? g.StartingPips : null,
            g.StartingPowerPips != 0 ? g.StartingPowerPips : null,
            g.MaxMana != 0 ? g.MaxMana : null,
            g.DeckSize, g.MaxCopies, g.MaxSchoolCopies, g.Sideboard,
            g.ItemCards.Count > 0 ? g.ItemCards.Select(c => (DeckCardDto?)new DeckCardDto(c.SpellId, c.Copies)).ToList() : null,
            Some(g.DamageBySchool), Some(g.AccuracyBySchool), Some(g.CritBySchool), Some(g.BlockBySchool), Some(g.PierceBySchool),
            g.CritRating != 0 ? g.CritRating : null,
            g.BlockRating != 0 ? g.BlockRating : null,
            Some(g.CritRatingBySchool), Some(g.BlockRatingBySchool),
            Some(g.StunResist), Some(g.Archmastery), Some(g.ShadowRating), Some(g.PipConversion), Some(g.PipConversionBySchool)),
        g.Slot.Length > 0 ? g.Slot : null,
        g.School.Length > 0 ? g.School : null,
        g.SchoolOnly ? true : null,
        g.Level != 0 ? g.Level : null,
        g.Look.Length > 0 ? g.Look : null,
        g.Tier != ContentPackMapper.TierById(g.Id) ? ContentPackValidator.GearTiers[(int)g.Tier] : null);

    private static Dictionary<string, double>? Some(IReadOnlyDictionary<string, double> d) => d.Count > 0 ? new Dictionary<string, double>(d) : null;

    private static DeckDto ToDto(Deck d) => new(
        d.Id,
        d.Name,
        d.School,
        d.Cards.Select(c => (DeckCardDto?)new DeckCardDto(c.SpellId, c.Copies)).ToList(),
        d.SideCards.Count > 0 ? d.SideCards.Select(c => (DeckCardDto?)new DeckCardDto(c.SpellId, c.Copies)).ToList() : null,
        d.MaxCards != Deck.DefaultMaxCards ? d.MaxCards : null,
        d.MaxCopies != Deck.DefaultMaxCopies ? d.MaxCopies : null,
        d.MaxTreasure != Deck.DefaultMaxTreasure ? d.MaxTreasure : null,
        d.MaxSchoolCopies,
        d.About);

    private static CharacterDto ToDto(CharacterDef def)
    {
        var b = def.Build;
        return new CharacterDto(
            def.Id,
            b.Name,
            b.SchoolId,
            b.Level,
            b.HealthPerLevel,
            new CharacterStatsDto(
                b.BaseMaxHealth, b.BaseStartingPips, b.BaseStartingPowerPips, b.BaseAccuracyBonus, b.BaseCritChance,
                b.BaseBlockChance, b.BasePierce, b.BasePowerPipChance, new Dictionary<string, double>(b.BaseResist),
                Some(b.BaseDamageBoost), Some(b.BaseHealingOut), Some(b.BaseHealingIn), Some(b.BaseCritRating), Some(b.BaseBlockRating)),
            b.Gear.Select(g => (string?)g.Id).ToList(),
            b.Deck?.Id,
            HasAnyOverride(b)
                ? new CharacterStatsDto(
                    b.MaxHealthOverride, b.StartingPipsOverride, b.StartingPowerPipsOverride, b.AccuracyBonusOverride,
                    b.CritChanceOverride, b.BlockChanceOverride, b.PierceOverride, b.PowerPipChanceOverride,
                    b.ResistOverride is { } r ? new Dictionary<string, double>(r) : null)
                : null,
            b.StunImmune ? true : null,
            b.Unbeguilable ? true : null,
            b.Cheats.Count == 0 ? null : b.Cheats.Select(c => (CheatDto?)ToDto(c)).ToList(),
            def.Roguelike is { } rg
                ? new RoguelikeDto(Camel(rg.Kind), rg.Arc, rg.Xp, rg.BandFrom == b.Level && rg.BandTo == b.Level ? null : rg.BandFrom, rg.BandFrom == b.Level && rg.BandTo == b.Level ? null : rg.BandTo, rg.Looks, rg.LastRows ? true : null)
                : null);
    }

    private static CheatDto ToDto(Cheat c) => new(
        Camel(c.When),
        c.Round == 1 ? null : c.Round,
        c.Every == 0 ? null : c.Every,
        c.By == CheatBy.Enemy ? null : Camel(c.By),
        c.Kind == CheatKind.Any ? null : Camel(c.Kind),
        c.SpellId,
        c.OnMe ? true : null,
        c.OnOthers ? true : null,
        c.CasterHas is { } has ? Camel(has) : null,
        c.Below == 0.0 ? null : c.Below,
        c.Chance == 1.0 ? null : c.Chance,
        c.UnlessHurt ? true : null,
        c.Spells.Count == 0 ? null : c.Spells.Select(s => (string?)s.Id).ToList(),
        c.On == CheatOn.Self ? null : Camel(c.On),
        c.Change is { } ch ? new CheatChangeDto(ch.Factor == 1.0 ? null : ch.Factor, ch.Schools?.Select(s => (string?)s).ToList(), ch.ToMe ? true : null) : null,
        c.Says,
        c.Once ? true : null,
        c.Amount == 0 ? null : c.Amount,
        c.CountPerWizard == 1 ? null : c.CountPerWizard,
        c.MinEnemies == 0 ? null : c.MinEnemies,
        c.SpellIds?.Select(s => (string?)s).ToList(),
        c.OneOf ? true : null,
        c.FromCounted ? true : null,
        c.StandIn == 0 ? null : c.StandIn);

    private static bool HasAnyOverride(CharacterBuild b) =>
        b.MaxHealthOverride is not null || b.StartingPipsOverride is not null || b.StartingPowerPipsOverride is not null
        || b.AccuracyBonusOverride is not null || b.CritChanceOverride is not null || b.BlockChanceOverride is not null
        || b.PierceOverride is not null || b.PowerPipChanceOverride is not null || b.ResistOverride is not null;

    private static EncounterDto ToDto(EncounterDef e) => new(
        e.Id,
        e.Name,
        e.TeamA.Select(ToDto).ToList(),
        e.TeamB.Select(ToDto).ToList(),
        e.Format == DuelFormat.PvPAlternating ? "pvpAlternating" : null);

    private static EncounterSlotDto? ToDto(EncounterSlot s) => new(
        s.CharacterId,
        s.Controller switch
        {
            ControllerKind.Ai => "ai",
            ControllerKind.Player => "player",
            _ => throw new NotSupportedException($"No JSON name for controller kind '{s.Controller}'."),
        },
        s.Wizard ? true : null);
}
