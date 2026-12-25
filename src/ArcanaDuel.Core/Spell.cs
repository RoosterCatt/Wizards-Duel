namespace ArcanaDuel.Core;

/// <summary>Who a spell's effects apply to.</summary>
public enum TargetMode
{
    /// <summary>One chosen enemy of the caster.</summary>
    SingleEnemy,

    /// <summary>Every living enemy of the caster (N-vs-M AoE).</summary>
    AllEnemies,

    /// <summary>The caster or one chosen ally, defeated ones included: a heal revives them.</summary>
    SelfOrAlly,

    /// <summary>The caster only (W101 helpful auras are self-only). Target is ignored.</summary>
    Self,

    /// <summary>The caster's whole team, defeated allies included: a heal revives them (e.g. a team blade or heal).
    /// Target is ignored (the engine expands it).</summary>
    AllAllies,

    /// <summary>The caster's own minion. Target is ignored.</summary>
    OwnMinion,

    /// <summary>One chosen minion of the other side.</summary>
    EnemyMinion,

    /// <summary>One or more chosen enemies. What each of them gets goes by how many they are: <see cref="Spell.Shares"/>.</summary>
    SelectedEnemies,

    /// <summary>One chosen ally, but not the caster.</summary>
    OtherAlly,

    /// <summary>One or more chosen of the own side, the caster and defeated ones included. See <see cref="SelectedEnemies"/>.</summary>
    SelectedAllies,
}

/// <summary>What a card does in place of <see cref="Spell.Effects"/> when it lands on more than one that was picked.</summary>
public sealed record Share(IReadOnlyList<SpellEffect> Effects)
{
    /// <summary>What it does to its caster. Null = the same as for one enemy.</summary>
    public IReadOnlyList<SpellEffect>? CasterEffects { get; init; }

    /// <summary>What an enemy gets instead when the needs are met for it.</summary>
    public Better? Better { get; init; }
}

/// <summary>A further part of a spell that lands on others than its main target ("then 330 to all enemies").</summary>
public sealed record SpellPart(TargetMode Mode, IReadOnlyList<SpellEffect> Effects)
{
    /// <summary>It lands before the main part, so that one already meets what it left.</summary>
    public bool First { get; init; }
}

/// <summary>
/// A castable spell: school, pip cost, base accuracy, target mode, and one or more effects.
/// All of <see cref="Effects"/> apply to the same target set (per <see cref="Mode"/>). What a spell does to its
/// caster while it hits someone else is in <see cref="CasterEffects"/>.
/// </summary>
public sealed record Spell
{
    public string Id { get; }
    public string Name { get; }
    public string SchoolId { get; }
    /// <summary>The pips it costs, besides <see cref="SchoolPips"/>.</summary>
    public int PipCost { get; init; }
    public double Accuracy { get; init; }
    public TargetMode Mode { get; init; }
    public IReadOnlyList<SpellEffect> Effects { get; init; }

    /// <summary>Applied to the caster once, after every target, when the spell lands ("then a shield on you"). No damage,
    /// damage over time or reshuffle.</summary>
    public IReadOnlyList<SpellEffect> CasterEffects
    {
        get => _casterEffects;
        init => _casterEffects = value.SelectMany(Unfold).Any(e => e is DamageEffect or DotEffect or ReshuffleEffect)
            ? throw new ArgumentException("A spell cannot damage its caster, and a reshuffle belongs in Effects.", nameof(value))
            : value;
    }

    private readonly IReadOnlyList<SpellEffect> _casterEffects = Array.Empty<SpellEffect>();

    /// <summary>What the spell does to others after its main target (or before it: <see cref="SpellPart.First"/>), in order and before <see cref="CasterEffects"/>: on every enemy
    /// or the whole own team. Blades, the damage roll and a critical are shared with the main part.</summary>
    public IReadOnlyList<SpellPart> Also
    {
        get => _also;
        init => _also = value.Any(p => p.Mode is not (TargetMode.AllEnemies or TargetMode.AllAllies))
            ? throw new ArgumentException("A further part lands on all enemies or all allies.", nameof(value))
            : value;
    }

    private readonly IReadOnlyList<SpellPart> _also = Array.Empty<SpellPart>();

    /// <summary>What the spell costs its caster in health: hits on the caster before anything else, with its blades and critical and
    /// against its own wards and resist, like any hit.</summary>
    public IReadOnlyList<DamageEffect> SelfHits { get; init; } = Array.Empty<DamageEffect>();

    /// <summary>What the spell does in place of <see cref="Effects"/> and <see cref="Also"/> when something is there as it lands. With
    /// several picked enemies it is met for each of them alone, and <see cref="Also"/> does not count.</summary>
    public Better? Better { get; init; }

    /// <summary>For a card that <see cref="PicksSeveral"/>: what it does to each of two, of three, of four. <see cref="Effects"/> is for one.</summary>
    public IReadOnlyList<Share> Shares { get; init; } = Array.Empty<Share>();

    /// <summary>It is cast on as many as its caster picks.</summary>
    public bool PicksSeveral => Mode is TargetMode.SelectedEnemies or TargetMode.SelectedAllies;

    /// <summary>The spell as it is for so many picked ones. More than it knows count as the most it knows.</summary>
    public Spell ForEnemies(int count)
    {
        if (Shares.Count == 0) return this;
        if (count <= 1) return this with { Shares = Array.Empty<Share>() };
        var share = Shares[Math.Min(count - 2, Shares.Count - 1)];
        return this with { Effects = share.Effects, CasterEffects = share.CasterEffects ?? CasterEffects, Better = share.Better, Shares = Array.Empty<Share>() };
    }

    /// <summary>An X card: it takes all the pips the caster has and works once for each. Its numbers are for one pip, and
    /// <see cref="PipCost"/> is 1, the least it can be cast with.</summary>
    public bool IsX { get; init; }

    /// <summary>It was an X card before its pips were counted.</summary>
    public bool WasX { get; private init; }

    /// <summary>The most pips an X card takes. Null = all there are.</summary>
    public int? MostPips { get; init; }

    /// <summary>All it does is bring a minion, so it needs a free place.</summary>
    public bool OnlySummons => Mode == TargetMode.Self && AllEffects.Concat(CasterEffects).All(e => e is SummonEffect or OneOfEffect)
        && AllEffects.Any(e => e is SummonEffect);

    /// <summary>The minions it can bring.</summary>
    /// <summary>True when <paramref name="trade"/> goes into a hit of this spell (<see cref="TradeEffect.IntoHit"/>): "+140" on the card.</summary>
    public bool AddsToHit(TradeEffect trade)
    {
        var lists = new[] { Effects, CasterEffects }.Concat(Also.Select(p => p.Effects)).Concat(Shares.Select(x => x.Effects))
            .Concat(Better is { } b ? new[] { b.Effects }.Concat(b.Also.Select(p => p.Effects)) : Array.Empty<IReadOnlyList<SpellEffect>>());
        foreach (var list in lists)
            for (int i = 0; i < list.Count; i++)
                if (TradeEffect.IntoHit(list, i).Any(t => ReferenceEquals(t, trade) && t.AddsToHit)) return true;
        return false;
    }

    public IEnumerable<MinionKind> Summons => AllEffects.Concat(CasterEffects.SelectMany(Unfold)).OfType<SummonEffect>().SelectMany(s => s.Kinds);

    /// <summary>The school pips it asks for on top of <see cref="PipCost"/>, one entry for each. They have to be exactly these.</summary>
    public IReadOnlyList<string> SchoolPips { get; init; } = Array.Empty<string>();

    /// <summary>The shadow pips it asks for on top of all the others.</summary>
    public int ShadowPips { get; init; }

    /// <summary>The spell this one is another version of. Null = it is that spell, or there are no versions.</summary>
    public string? VersionOf { get; init; }

    /// <summary>The letter of a version: B or C. The card it is a version of is A. Null = it is no version.</summary>
    public string? Version { get; init; }

    /// <summary>There are other versions of this card.</summary>
    public bool HasVersions { get; init; }

    /// <summary>The letter on the card: A, B or C. Null = there is only one version.</summary>
    public string? Letter => Version ?? (HasVersions ? "A" : null);

    /// <summary>The name, and behind it the letter when it is another version than the base card.</summary>
    public string FullName => Version is null ? Name : $"{Name} {Version}";

    /// <summary>The same for a spell and all its versions: they share the copies a deck may hold, and each of them can be fused as that spell.</summary>
    public string Family => VersionOf ?? Id;

    /// <summary>An item card (C7, user 2026-12-08: it keeps its own numbers, beside the regular and the treasure card of the same spell): only gear grants it. It is in no
    /// deck, no treasure, no shop, no reward, no draft and no enemy's fallback deck, it is not listed beside the cards one can own, and it is never enchanted (in a duel its
    /// <see cref="Card.IsItem"/> says so). A card that is not item-only is a normal card.</summary>
    public bool ItemOnly { get; init; }

    /// <summary>The id of the spell whose drawing this one wears, so a card with numbers of its own needs no new drawing. Not a version: copy limits, fusing and the letter are
    /// not shared (use <see cref="VersionOf"/> for that). Null = it has its own drawing, that of <see cref="Family"/>.</summary>
    public string? LooksLike { get; init; }

    /// <summary>The id of the drawing of this card (<c>doodles.txt</c>): <see cref="LooksLike"/> when it has one, else <see cref="Family"/>.</summary>
    public string PictureKey => LooksLike ?? Family;

    /// <summary>A used copy is out for this duel: a reshuffle does not bring it back.</summary>
    public bool UsedUp { get; init; }

    /// <summary>The two cards that become this one. Null = none do.</summary>
    public Fusion? Fusion { get; init; }

    /// <summary>It may stand in a deck. False for a card that is only made in a duel.</summary>
    public bool GoesInDecks => Fusion is null or { InDecks: true };

    /// <summary>The enchant on this card. Null = none.</summary>
    public EnchantEffect? Enchant { get; init; }

    /// <summary>The school of the enchant card that is on it, for the screens. Null without one.</summary>
    public string? EnchantSchool { get; init; }

    /// <summary>This card is put on another one and never cast.</summary>
    public bool IsEnchant => Effects[0] is EnchantEffect;

    // What an enchant can give a spell besides other numbers.

    /// <summary>Armor pierce of this spell alone.</summary>
    public double Pierce { get; init; }
    /// <summary>The charms and wards it leaves that outlive one removal.</summary>
    public Protection Protects { get; init; }
    /// <summary>The other side cannot see what the charms and wards are that it leaves.</summary>
    public bool Cloaks { get; init; }
    public Delay Delay { get; init; }

    /// <summary>What its whole cost is worth in plain pips, to compare cards.</summary>
    public int PipValue => Rank + 2 * ShadowPips;

    /// <summary>The cost without the shadow pips.</summary>
    public int Rank => PipCost + 2 * SchoolPips.Count;

    /// <summary>The mana it costs, landed or not: its pip cost (user, 2026-12-19). A school pip counts as two, as in the rank (OURS); shadow pips cost none.
    /// Everything that asks for mana asks here. For an X card: of what it is cast as (<see cref="Combatant.ManaFor"/>).</summary>
    public static int ManaCost(Spell spell) => spell.Rank;

    /// <summary>Stands for "the school of whoever casts this" in a school list.</summary>
    public const string CasterSchool = "caster";

    /// <summary>Stands for "the school of the wizard this spell is cast on" in a school list.</summary>
    public const string TargetSchool = "target";

    /// <summary>The schools a wizard can have, and the kinds of school pips.</summary>
    public static IReadOnlyList<string> SevenSchools { get; } = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    /// <summary>Stands for a school that is rolled when the spell lands: any of the seven but the spell's own.</summary>
    public const string RandomSchool = "random";

    /// <summary>Everything the spell does to its targets, the further parts and what a trade gives included, without the caster's own
    /// effects and without <see cref="Better"/>.</summary>
    public IEnumerable<SpellEffect> AllEffects => Effects.Concat(_also.SelectMany(p => p.Effects)).SelectMany(Unfold);

    /// <summary>An effect and everything in it.</summary>
    public static IEnumerable<SpellEffect> Unfold(SpellEffect effect) => effect switch
    {
        TradeEffect t => t.Then.SelectMany(Unfold).Prepend(t),
        OneOfEffect o => o.Of.Prepend<SpellEffect>(o),
        CasterSchoolEffect by => by.BySchool.Values.SelectMany(e => e).Prepend<SpellEffect>(by),
        _ => new[] { effect },
    };

    /// <summary>The school a hit or a damage over time of this spell counts as, once it is known who casts it (<see cref="CastBy"/>). Null for any other effect.</summary>
    public string? DamageSchool(SpellEffect effect) => effect switch
    {
        DamageEffect { School: RandomSchool } => SchoolId,      // until it is rolled
        DamageEffect d => d.School ?? SchoolId,
        DotEffect d => d.School ?? SchoolId,
        _ => null,
    };

    /// <summary>The spell as a wizard of this school casts it: hits and damage over time of <see cref="CasterSchool"/> are of that school, and of a
    /// <see cref="CasterSchoolEffect"/> comes what it has for that school.</summary>
    public Spell CastBy(string school)
    {
        if (AllEffects.Concat(CasterEffects).Any(e => e is CasterSchoolEffect))
        {
            IReadOnlyList<SpellEffect> Mine(IReadOnlyList<SpellEffect> effects) => effects.SelectMany(e => e is not CasterSchoolEffect by ? new[] { e }
                : by.BySchool.TryGetValue(school, out var mine) ? mine : Array.Empty<SpellEffect>()).ToArray();
            var main = Mine(Effects);
            return (this with
            {
                Effects = main.Count > 0 ? main : new[] { new PipsEffect(0) },      // a spell has to have an effect; this one does nothing
                CasterEffects = Mine(CasterEffects), Also = _also.Select(p => p with { Effects = Mine(p.Effects) }).Where(p => p.Effects.Count > 0).ToArray(),
            }).CastBy(school);
        }
        static bool Open(SpellEffect e) => e is DamageEffect { School: CasterSchool } or DotEffect { School: CasterSchool };
        return !AllEffects.Any(Open) ? this : Changed(e => e switch
        {
            DamageEffect { School: CasterSchool } d => d with { School = school },
            DotEffect { School: CasterSchool } d => d with { School = school },
            _ => e,
        });
    }

    // Who may use the card. A card that is not allowed is left out of the piles when the duel starts.
    public bool AllowedInPvE { get; init; } = true;
    public bool AllowedInPvP { get; init; } = true;

    /// <summary>The wizard level needed to use the card in PvP. Null = any. PvE has no level check.</summary>
    public int? PvPLevel { get; init; }

    /// <summary>The wizard level shown in the card's level box. From <see cref="PvPLevel"/>, else the R7 card-levels map; null = no level (empty hexagon). Not a copy of <see cref="PvPLevel"/>.
    /// [U24] A card that sits in a website pool takes that pool lane as this (and, when it stays a valid PvP flag, as <see cref="PvPLevel"/>); the pool-lane overlay, see <c>ContentPackMapper.WithLevels</c>.</summary>
    public int? Level { get; init; }

    /// <summary>The most copies of this card, with all versions of it, a main deck may hold, whatever the deck's own limit is. Null = no card limit.
    /// A content rule (checked when a pack is loaded), used by the card text ("one per deck"); the duel does not read it.</summary>
    public int? MaxCopies { get; init; }

    /// <summary>Full constructor: a spell carrying any number of effects.</summary>
    public Spell(string id, string name, string schoolId, int pipCost, double accuracy,
                 TargetMode mode, IReadOnlyList<SpellEffect> effects)
    {
        if (effects is null || effects.Count == 0)
            throw new ArgumentException("A spell must carry at least one effect.", nameof(effects));
        Id = id;
        Name = name;
        SchoolId = schoolId;
        PipCost = pipCost;
        Accuracy = accuracy;
        Mode = mode;
        Effects = effects;
    }

    /// <summary>
    /// Phase-0 compatibility constructor: a single-effect spell. The target mode is inferred —
    /// damage ⇒ <see cref="TargetMode.SingleEnemy"/>, everything else ⇒
    /// <see cref="TargetMode.SelfOrAlly"/> — but the low-level <c>TurnResolver.Cast</c> applies
    /// the effect to whatever explicit target it is given regardless of mode.
    /// </summary>
    public Spell(string id, string name, string schoolId, int pipCost, double accuracy, SpellEffect effect)
        : this(id, name, schoolId, pipCost, accuracy, InferMode(effect), new[] { effect })
    {
    }

    private static TargetMode InferMode(SpellEffect effect) => effect switch
    {
        SummonEffect => TargetMode.Self,
        SacrificeEffect or RestartMinionEffect or SwapAllEffect => TargetMode.OwnMinion,
        BorrowEffect => TargetMode.EnemyMinion,
        SpikeEffect or BeguileEffect or ConfuseEffect => TargetMode.SingleEnemy,
        ShapeEffect or ThreatEffect => TargetMode.Self,
        DamageEffect => TargetMode.SingleEnemy,
        DotEffect => TargetMode.SingleEnemy,
        WeaknessEffect => TargetMode.SingleEnemy,
        TrapEffect => TargetMode.SingleEnemy,
        DispelEffect or CounterEffect or DetonateEffect or StealEffect or PushEffect or SwapEffect or PrismEffect { IsCharm: false } => TargetMode.SingleEnemy,
        StunEffect => TargetMode.SingleEnemy,
        ReshuffleEffect or GlobalEffect or EnchantEffect => TargetMode.Self,
        _ => TargetMode.SelfOrAlly, // heal, blade, shield, hot, aura
    };

    /// <summary>This spell with other effects, in the order they are in.</summary>
    internal Spell Changed(Func<SpellEffect, SpellEffect> change, int? pips = null)
    {
        SpellEffect One(SpellEffect e) => change(e is TradeEffect t ? t with { Then = t.Then.Select(One).ToArray() }
            : e is CasterSchoolEffect by ? new CasterSchoolEffect(by.BySchool.ToDictionary(s => s.Key, s => (IReadOnlyList<SpellEffect>)s.Value.Select(One).ToArray())) : e);
        return this with
        {
            PipCost = pips ?? PipCost, IsX = false, WasX = IsX || WasX, Effects = Effects.Select(One).ToArray(),
            CasterEffects = CasterEffects.Count == 0 ? CasterEffects : CasterEffects.Select(One).ToArray(),
            Also = _also.Count == 0 ? _also : _also.Select(p => p with { Effects = p.Effects.Select(One).ToArray() }).ToArray(),
            Shares = Shares.Count == 0 ? Shares : Shares.Select(s => s with { Effects = s.Effects.Select(One).ToArray(), CasterEffects = s.CasterEffects?.Select(One).ToArray() }).ToArray(),
        };
    }

    /// <summary>It hits or burns somebody: a hit or a damage over time anywhere in it.</summary>
    public bool HurtsAnybody
    {
        get
        {
            static bool Hurts(SpellEffect e) => e is DamageEffect or DotEffect || e is OneOfEffect o && o.Of.Any(Hurts) || e is TradeEffect t && t.Then.Any(Hurts);
            return AllEffects.Concat(Better?.Effects ?? Array.Empty<SpellEffect>()).Concat(Shares.SelectMany(x => x.Effects)).Any(Hurts);
        }
    }

    /// <summary>The card as a Fast PvP round shows it (user, 2026-12-05 night): every hit and damage over time times 1 + <paramref name="boost"/>,
    /// rounded as damage is, as an enchant adds to it. Only for showing: the engine adds it when the card is cast (<see cref="DuelState.FastPvP"/>).
    /// A card that hurts nobody comes back as it was. Fast PvP's pierce is shown apart from the card, not in it.</summary>
    public Spell Boosted(double boost)
    {
        if (!HurtsAnybody) return this;
        double k = 1.0 + boost;
        int Up(int amount) => (int)Math.Round(amount * k, MidpointRounding.AwayFromZero);
        DamageEffect Hit(DamageEffect d) => d.With(Up(d.Min), Up(d.Max), d.Or.Select(Hit).ToArray());
        SpellEffect One(SpellEffect e) => e switch
        {
            DamageEffect d => Hit(d),
            DotEffect d => DotEffect.Over(Up(d.Total), d.Ticks) with { School = d.School, AtEnd = d.AtEnd },
            OneOfEffect o => new OneOfEffect(o.Of.Select(One).ToArray()),
            TradeEffect t => t with { Then = t.Then.Select(One).ToArray() },
            _ => e,
        };
        IReadOnlyList<SpellEffect> All(IReadOnlyList<SpellEffect> effects) => effects.Select(One).ToArray();
        return this with
        {
            Effects = All(Effects),
            Also = _also.Count == 0 ? _also : _also.Select(p => p with { Effects = All(p.Effects) }).ToArray(),
            Shares = Shares.Count == 0 ? Shares : Shares.Select(x => x with { Effects = All(x.Effects), Better = x.Better is { } sb ? sb with { Effects = All(sb.Effects) } : null }).ToArray(),
            Better = Better is { } b ? b with { Effects = All(b.Effects), Also = b.Also.Count == 0 ? b.Also : b.Also.Select(p => p with { Effects = All(p.Effects) }).ToArray() } : null,
        };
    }

    private Spell With(IReadOnlyList<SpellEffect> effects, IReadOnlyList<SpellPart> also, IReadOnlyList<SpellEffect> onCaster) =>
        this with { Effects = effects, Also = also, CasterEffects = onCaster, Better = null, IsX = false };

    /// <summary>The spell as it is when <see cref="Better"/> is settled, one way or the other.</summary>
    internal Spell Settled(bool better) => Better is null ? this : better ? With(Better.Effects, Better.Also, CasterEffects) : With(Effects, Also, CasterEffects);

    /// <summary>What this spell would do if it landed now: for a preview and for computer players. Uses up nothing and rolls nothing.</summary>
    public Foreseen Foreseen(Standing caster, Standing target)
    {
        var spell = this;
        if (Better is { } better)
        {
            bool met = better.IsMet(caster, target);
            spell = Settled(met);
            if (met)
                foreach (var n in better.Needs) (caster, target) = n.After(1, caster, target);
        }
        if (!spell.Effects.Concat(spell.CasterEffects).Any(e => e is TradeEffect)) return new(spell, caster.Effects, target.Effects);

        // Each trade in card order, with what the ones before it left.
        (Standing Caster, Standing Target)? atHit = null;
        var onTarget = new List<SpellEffect>();
        var onCaster = new List<SpellEffect>();
        var counted = new Dictionary<TradeEffect, int>(ReferenceEqualityComparer.Instance);
        var folded = new HashSet<TradeEffect>(ReferenceEqualityComparer.Instance);
        int Times(TradeEffect trade)
        {
            if (counted.Remove(trade, out int known)) return known;
            int times = trade.Times;
            foreach (var n in trade.Needs) times = Math.Min(times, n.TimesMet(caster, target, trade.Times));
            return times;
        }
        void Look(IReadOnlyList<SpellEffect> effects, List<SpellEffect> into)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                var e = effects[i];
                if (e is DamageEffect hit && TradeEffect.IntoHit(effects, i) is { Count: > 0 } gambits)
                {
                    int min = 0, max = 0;
                    foreach (var g in gambits)
                    {
                        int paid = Times(g);
                        if (!g.AddsToHit) { counted[g] = paid; continue; }
                        folded.Add(g);
                        if (paid == 0) continue;
                        foreach (var n in g.Needs) (caster, target) = n.After(paid, caster, target);
                        foreach (var d in g.Then.Cast<DamageEffect>()) { min += d.Min * paid; max += d.Max * paid; }
                    }
                    e = hit.With(hit.Min + min, hit.Max + max, hit.Or);
                }
                if (e is DamageEffect or DotEffect) atHit ??= (caster, target);
                if (e is not TradeEffect trade) { into.Add(e); continue; }
                if (folded.Contains(trade)) continue;
                int times = Times(trade);
                if (times == 0) continue;
                foreach (var n in trade.Needs) (caster, target) = n.After(times, caster, target);
                Look(trade.For(times).ToArray(), trade.ToCaster ? onCaster : into);
            }
        }
        Look(spell.Effects, onTarget);
        Look(spell.CasterEffects, onCaster);
        var (c, t) = atHit ?? (caster, target);
        if (onTarget.Count == 0 && onCaster.Count == 0 && spell.Also.Count == 0) return new(null, c.Effects, t.Effects);
        if (onTarget.Count == 0) onTarget.Add(new PipsEffect(0));      // a spell has to have an effect; this one does nothing
        return new(spell.With(onTarget, spell.Also, onCaster), c.Effects, t.Effects);
    }

    /// <summary>What an X card is with this many pips. Any other card stays as it is. Pips that an enchant adds to the cost do not count.</summary>
    public Spell ForPips(int pips)
    {
        if (!IsX) return this;
        if (pips > MostPips) pips = MostPips.Value;
        int times = Math.Max(1, pips - (Enchant?.MorePips ?? 0));
        var cast = Changed(e => e switch
        {
            DamageEffect d => d.With(d.Min * times, d.Max * times),
            DotEffect d => DotEffect.Over(d.Total * times, d.Ticks) with { School = d.School, AtEnd = d.AtEnd },
            HealEffect h => new HealEffect(h.Amount * times),
            HotEffect h => HotEffect.Over(h.Total * times, h.Ticks),
            BladeEffect b => b with { Percent = Math.Round(b.Percent * times, 6) },
            TrapEffect t => t with { Percent = Math.Round(t.Percent * times, 6) },
            CharmEffect c => c with { Percent = Math.Round(c.Percent * times, 6) },
            AbsorbEffect a => new AbsorbEffect(a.Amount * times),
            SummonEffect { Kinds.Count: > 1 } s => new SummonEffect(new[] { s.Kinds[Math.Min(times, s.Kinds.Count) - 1] }),
            _ => e,
        }, pips);
        return Enchant is null ? cast : Enchant.AfterPips(cast);
    }

    /// <summary>It does damage to every enemy, at once or over time.</summary>
    public bool HurtsAllEnemies => (Mode == TargetMode.AllEnemies && Hurts(Effects)) || _also.Any(p => p.Mode == TargetMode.AllEnemies && Hurts(p.Effects));

    private static bool Hurts(IEnumerable<SpellEffect> effects) => effects.SelectMany(Unfold).Any(e => e is DamageEffect or DotEffect);

    /// <summary>True if any effect deals direct damage (drives the crit roll and charm consumption).</summary>
    public bool IsDamaging => AllEffects.Any(e => e is DamageEffect);

    /// <summary>True if any effect returns the caster's discard pile to its deck.</summary>
    public bool IsReshuffle => Effects.Any(e => e is ReshuffleEffect);
}
