namespace ArcanaDuel.Core;

/// <summary>
/// Base type for everything a spell can do. The resolver pattern-matches on the concrete
/// record; adding a mechanic = add a record here + a resolver arm. Phase 1 completes the set:
/// damage/heal, the four charm/ward kinds (blade/weakness/shield/trap), over-time (DoT/HoT),
/// auras, dispel, and stun.
/// </summary>
public abstract record SpellEffect;

/// <summary>Direct damage to the target, before charms/wards/crit/pierce/resist are applied.
/// Uses the parent spell's school for resist/power-pip purposes.
///
/// <para><b>Range (W2):</b> damage may be a <see cref="Min"/>..<see cref="Max"/> range rolled through
/// <see cref="IRandom"/>. A fixed amount (<c>Min == Max</c>) consumes NO roll and is byte-identical to
/// the Phase-1 fixed form. One roll per cast is shared across all targets and all ranged damage
/// effects (same normalized <c>t</c>, mapped per effect to <c>Min + round(t*(Max-Min))</c>).</para></summary>
public sealed record DamageEffect : SpellEffect
{
    public int Min { get; }
    public int Max { get; }

    /// <summary>Back-compat accessor: the fixed amount (equals <see cref="Min"/>; for a range, the low end).</summary>
    public int Amount => Min;

    /// <summary>True when this is a rolled range (<c>Max &gt; Min</c>) and therefore consumes one shared roll.</summary>
    public bool IsRange => Max > Min;

    /// <summary>The share of the damage dealt that heals the caster ("drain"). 0.5 for a W101 drain, 0 for an ordinary hit.</summary>
    public double DrainPercent { get; init; }

    /// <summary>The school of this hit when it is not the spell's own (a Balance spell with a Fire head). It decides which blades,
    /// traps, shields and resist count. Pips, accuracy, auras and globals go by the spell's school.</summary>
    public string? School { get; init; }

    /// <summary>Other hits this one may be instead: one of them all, each as likely, is rolled when the spell lands.</summary>
    public IReadOnlyList<DamageEffect> Or { get; init; } = Array.Empty<DamageEffect>();

    /// <summary>The chance that this hit strikes the caster instead. Rolled for each hit.</summary>
    public double Backfires { get; init; }

    /// <summary>The amount is for each pip the target has.</summary>
    public bool PerTargetPip { get; init; }

    /// <summary>The same hit with other numbers.</summary>
    internal DamageEffect With(int min, int max, IReadOnlyList<DamageEffect>? or = null) => new(min, max)
    {
        DrainPercent = DrainPercent, School = School, Backfires = Backfires, PerTargetPip = PerTargetPip, Or = or ?? Array.Empty<DamageEffect>(),
    };

    /// <summary>A fixed-damage effect (no roll). Byte-identical to the Phase-1 form.</summary>
    public DamageEffect(int amount) : this(amount, amount) { }

    /// <summary>A damage range rolled through <see cref="IRandom"/>. <paramref name="max"/> must be &gt;= <paramref name="min"/>.</summary>
    public DamageEffect(int min, int max)
    {
        if (max < min) throw new ArgumentException($"Max ({max}) must be >= Min ({min}).", nameof(max));
        Min = min;
        Max = max;
    }
}

/// <summary>Restores health to the target (capped at max). Ignores charms/wards/crit/resist.</summary>
public sealed record HealEffect(int Amount) : SpellEffect;

/// <summary>
/// Outgoing charm — a "blade": a matching damaging cast by the holder is multiplied by
/// (1 + <see cref="Percent"/>), then one charm of that identity is consumed. 0.30 == +30%.
///
/// <para><b>Schools (W2):</b> the school ids this charm matches. Empty/null = universal (boosts
/// any school). A non-universal charm matches only a hit whose spell-school is in the set; a
/// non-matching charm is neither applied nor consumed.</para>
/// </summary>
public sealed record BladeEffect(double Percent, IReadOnlyList<string>? Schools = null) : SpellEffect
{
    /// <summary>It is this much stronger for each helpful charm its target has before it lands, for at most <see cref="MostCharms"/> of them. 0 = it does not grow.</summary>
    public double PerCharm { get; init; }
    public int MostCharms { get; init; }

    /// <summary>The percent on a target with so many helpful charms.</summary>
    public double With(int charms) => PerCharm == 0.0 ? Percent : Math.Round(Percent + PerCharm * Math.Min(charms, MostCharms), 6);
}

/// <summary>
/// Outgoing charm — a "weakness": a matching damaging cast by the holder is multiplied by
/// (1 − <see cref="Percent"/>), then one charm of that identity is consumed. 0.25 == −25% outgoing.
/// <see cref="Schools"/> works as on <see cref="BladeEffect"/> (empty/null = universal).
/// </summary>
public sealed record WeaknessEffect(double Percent, IReadOnlyList<string>? Schools = null) : SpellEffect
{
    /// <summary>The percent when it goes by the school of the target (<see cref="Spell.TargetSchool"/>) and that is Balance. Null = the same.</summary>
    public double? OnBalance { get; init; }

    internal double For(Combatant target) => OnBalance is { } other && string.Equals(target.SchoolId, "balance", StringComparison.OrdinalIgnoreCase) ? other : Percent;

    /// <summary>N-q49 (e): against a Balance wizard one with its own number for Balance counts for every hit (null = any school).</summary>
    internal IReadOnlyList<string>? SchoolsFor(Combatant target) => OnBalance is not null && Schools is not null && Schools.Contains(Spell.TargetSchool)
        && string.Equals(target.SchoolId, "balance", StringComparison.OrdinalIgnoreCase) ? null : Schools;
}

/// <summary>
/// Incoming ward — a "shield": a matching damaging hit on the holder is multiplied by
/// (1 − <see cref="Percent"/>), then one ward of that identity is consumed. 0.50 == −50% incoming.
/// Mitigating wards are reduced by the attacker's pierce. <see cref="Schools"/> works as on
/// <see cref="BladeEffect"/> (empty/null = universal).
/// </summary>
public sealed record ShieldEffect(double Percent, IReadOnlyList<string>? Schools = null) : SpellEffect
{
    /// <summary>The percent when it goes by the school of the target (<see cref="Spell.TargetSchool"/>) and that is Balance. Null = the same.</summary>
    public double? OnBalance { get; init; }

    internal double For(Combatant target) => OnBalance is { } other && string.Equals(target.SchoolId, "balance", StringComparison.OrdinalIgnoreCase) ? other : Percent;

    /// <summary>N-q49 (e): against a Balance wizard one with its own number for Balance counts for every hit (null = any school).</summary>
    internal IReadOnlyList<string>? SchoolsFor(Combatant target) => OnBalance is not null && Schools is not null && Schools.Contains(Spell.TargetSchool)
        && string.Equals(target.SchoolId, "balance", StringComparison.OrdinalIgnoreCase) ? null : Schools;
}

/// <summary>
/// Incoming ward — a "trap": a matching damaging hit on the holder is multiplied by
/// (1 + <see cref="Percent"/>), then one ward of that identity is consumed. 0.25 == +25% incoming.
/// Not affected by pierce (it is not a mitigating ward). <see cref="Schools"/> works as on
/// <see cref="BladeEffect"/> (empty/null = universal).
/// </summary>
public sealed record TrapEffect(double Percent, IReadOnlyList<string>? Schools = null) : SpellEffect
{
    /// <summary>Only damage over time sets it off.</summary>
    public bool OverTimeOnly { get; init; }
}

/// <summary>
/// A charm for something other than damage: healing, accuracy, armor pierce or critical chance of the next matching spell the holder casts.
/// Signed percent. Accuracy charms are used up by the attempt, whether it fizzles or not; healing charms by a spell that heals,
/// over time included; pierce charms by a hit of their school; critical charms by a spell of their school that lands and has a direct hit. Like blades, different ones count together and identical ones wait.
/// </summary>
public sealed record CharmEffect(Stat Stat, double Percent, IReadOnlyList<string>? Schools = null) : SpellEffect;

/// <summary>
/// A damage-over-time: deals <see cref="PerTick"/> damage on the affected wizard's own turn (just
/// before it casts) for <see cref="Ticks"/> rounds. W2: the per-tick BASE is baked at cast (range
/// roll × outgoing charm × caster aura), but each tick is then an ordinary incoming hit — it meets
/// the target's wards (every different matching one, per tick), incoming aura and school resist
/// (caster pierce spent aura→shields→resist). No crit is rolled per tick.
/// </summary>
public sealed record DotEffect(int PerTick, int Ticks) : SpellEffect
{
    /// <summary>The damage of all ticks together. Set it when it does not divide evenly; each tick is then rounded at the very end,
    /// like any other hit.</summary>
    public int Total { get; init; } = PerTick * Ticks;

    /// <summary>See <see cref="DamageEffect.School"/>.</summary>
    public string? School { get; init; }

    /// <summary>It waits: all of its damage comes at once with the last tick ("300 after 5 rounds").</summary>
    public bool AtEnd { get; init; }

    /// <summary>One tick before any modifier, not rounded.</summary>
    public double Each => AtEnd ? Total : (double)Total / Ticks;

    /// <summary>"300 after 5 rounds".</summary>
    public static DotEffect After(int total, int ticks) => Over(total, ticks) with { AtEnd = true };

    /// <summary>"375 over 4 rounds".</summary>
    public static DotEffect Over(int total, int ticks) => new(Rounded(total, ticks), ticks) { Total = total };

    internal static int Rounded(int total, int ticks) => (int)Math.Round((double)total / ticks, MidpointRounding.AwayFromZero);
}

/// <summary>
/// A heal-over-time: restores <see cref="PerTick"/> flat health on the affected wizard's own turn (just
/// before it casts) for <see cref="Ticks"/> rounds (capped at max health per tick). It does not tick on a
/// defeated wizard, so it cannot revive one by itself.
/// </summary>
public sealed record HotEffect(int PerTick, int Ticks) : SpellEffect
{
    /// <inheritdoc cref="DotEffect.Total"/>
    public int Total { get; init; } = PerTick * Ticks;

    /// <inheritdoc cref="DotEffect.Each"/>
    public double Each => (double)Total / Ticks;

    public static HotEffect Over(int total, int ticks) => new(DotEffect.Rounded(total, ticks), ticks) { Total = total };
}

/// <summary>
/// A timed aura on the target: its <see cref="Modifiers"/> change what the holder does and takes for <see cref="Rounds"/> rounds.
/// Not used up by a hit. One aura at a time: a new one, helpful or harmful, replaces the old.
/// </summary>
public sealed record AuraEffect(IReadOnlyList<Modifier> Modifiers, int Rounds) : SpellEffect
{
    /// <summary>An aura on damage of any school, dealt and taken.</summary>
    public AuraEffect(double outgoingPercent, double incomingPercent, int rounds)
        : this(Plain(outgoingPercent, incomingPercent), rounds) { }

    /// <summary>The change to all damage dealt, 0 when there is none.</summary>
    public double OutgoingPercent => All(incoming: false);

    /// <summary>The change to all damage taken, 0 when there is none.</summary>
    public double IncomingPercent => All(incoming: true);

    private double All(bool incoming) =>
        Modifiers.Where(m => m.Stat == Stat.Damage && m.School is null && m.Incoming == incoming).Sum(m => m.Percent);

    private static Modifier[] Plain(double outgoing, double incoming)
    {
        var both = new[] { new Modifier(Stat.Damage, outgoing), new Modifier(Stat.Damage, incoming, Incoming: true) };
        return both.Where(m => m.Percent != 0.0).ToArray();
    }

    /// <summary>A shadow form. It stands beside an aura, and another form replaces it.</summary>
    public bool IsForm { get; init; }

    /// <summary>The holder gets a pip from each spell of the other side that lands on it and costs at least so many pips. X cards do not
    /// count. 0 = it does not.</summary>
    public int PipFromRank { get; init; }

    /// <summary>That pip is a power pip.</summary>
    public bool PowerFromRank { get; init; }

    /// <summary>Which of several auras that follow each other this is, from 1 up (<see cref="AuraStepEffect"/>). 0 = it is none of them.</summary>
    public int Step { get; init; }

    /// <summary>Of the pips of a round that its holder gains under it, every so manieth comes double, 2 = the second, the fourth, and so on. Each of the two is
    /// rolled for power by itself. 0 = none.</summary>
    public int DoublePipEvery { get; init; }

    public bool Equals(AuraEffect? other) => other is not null && Rounds == other.Rounds && Modifiers.SequenceEqual(other.Modifiers)
        && (IsForm, PipFromRank, PowerFromRank, Step, DoublePipEvery) == (other.IsForm, other.PipFromRank, other.PowerFromRank, other.Step, other.DoublePipEvery);

    public override int GetHashCode() => HashCode.Combine(Rounds, Modifiers.Count);
}

/// <summary>The aura of the target goes up to the next step (<see cref="AuraEffect.Step"/>): the one of <paramref name="Steps"/> that follows it takes its place as a new
/// aura. Nothing happens, to its rounds either, without an aura, with one that has no step, or when there is no next one.</summary>
public sealed record AuraStepEffect(IReadOnlyList<AuraEffect> Steps) : SpellEffect
{
    /// <summary>The aura that follows this step. Null = none does.</summary>
    internal AuraEffect? After(int step) => step == 0 ? null : Steps.FirstOrDefault(s => s.Step == step + 1);

    public bool Equals(AuraStepEffect? other) => other is not null && Steps.SequenceEqual(other.Steps);

    public override int GetHashCode() => Steps.Count;
}

/// <summary>A global spell: its <see cref="Modifiers"/> change what EVERY wizard in the duel does, until another global
/// replaces it. One at a time. It belongs in <see cref="Spell.CasterEffects"/> when the spell also does something to a target.</summary>
public sealed record GlobalEffect(IReadOnlyList<Modifier> Modifiers) : SpellEffect
{
    /// <summary>While it is in force every direct hit takes at most this much (a boss's cap); 0 = no cap.</summary>
    public int HitCap { get; init; }

    public bool Equals(GlobalEffect? other) => other is not null && HitCap == other.HitCap && Modifiers.SequenceEqual(other.Modifiers);

    public override int GetHashCode() => Modifiers.Count;
}

/// <summary>Which category of effect a <see cref="DispelEffect"/> strips.</summary>
public enum DispelKind
{
    /// <summary>Remove the target's newest helpful charm (a blade).</summary>
    Charm,

    /// <summary>Remove the target's newest helpful ward (a shield).</summary>
    Ward,
}

/// <summary>How much a <see cref="DispelEffect"/> takes.</summary>
public enum DispelReach
{
    /// <summary>The newest helpful one.</summary>
    Newest,

    /// <summary>Every helpful one.</summary>
    AllHelpful,

    /// <summary>Every one, harmful ones too.</summary>
    All,
}

/// <summary>
/// Removes charms or wards from the target (no-op if none present — the cast still counts as resolved). Stun blocks stay.
/// </summary>
public sealed record DispelEffect(DispelKind Kind, DispelReach Reach = DispelReach.Newest) : SpellEffect;

/// <summary>Stuns the target: it skips its next <paramref name="Rounds"/> actions and gains stun blocks, each of which absorbs a
/// stun: one in PvE, as many as it has opponents in PvP. A stun of two rounds is one stun.</summary>
public sealed record StunEffect(int Rounds = 1) : SpellEffect;

/// <summary>Gives the target stun blocks without a stun.</summary>
public sealed record StunBlockEffect(int Count = 1) : SpellEffect;

/// <summary>Puts every card in the CASTER's discard pile back into its main deck, whoever the spell targets. Does
/// nothing for a caster without cards. A used Reshuffle card is out of the duel.</summary>
public sealed record ReshuffleEffect : SpellEffect;

/// <summary>A prism: the next hit of one school counts as another school from there on. As a ward it waits on whoever is hit and is met
/// in its turn, newest first, so wards laid before it meet the new school. As a charm it waits on the caster, where the oldest charm
/// comes first, so charms laid after it count for the new school.</summary>
/// <param name="To">A school, or <see cref="Spell.RandomSchool"/>.</param>
public sealed record PrismEffect(string From, string To, bool IsCharm = false) : SpellEffect;

/// <summary>A ward that takes up to this much damage for its holder, whatever the school. Met in its turn like any other ward; what is
/// left of it stays. Pierce does not weaken it, and a drain goes past it.</summary>
public sealed record AbsorbEffect(int Amount) : SpellEffect;

/// <summary>A charm that stops the holder's next spell of this school. The stopped spell is cast, so its pips and its card are gone.
/// In PvP it leaves a cover that takes the next cast of such charms.</summary>
public sealed record CounterEffect(string School) : SpellEffect;

/// <summary>Ends damage over time on the target, the newest first, and deals what was left of it at once.</summary>
/// <param name="Percent">1 = exactly what was left.</param>
public sealed record DetonateEffect(int Count = 1, double Percent = 1.0) : SpellEffect;

/// <summary>Ends heals over time on the target, the newest first, and gives what was left of it at once.</summary>
/// <param name="Percent">1 = exactly what was left.</param>
public sealed record ActivateEffect(int Count = 1, double Percent = 1.0) : SpellEffect;

/// <summary>The caster and the target change the newest so many of something: each gives what it has of it and gets what the other had.</summary>
public sealed record SwapEffect(Thing What, int Count = 1) : SpellEffect;

/// <summary>What an effect takes away or hands on.</summary>
public enum Hanging
{
    Charm,
    Ward,
    OverTime,
    Pip,
}

/// <summary>Takes the newest helpful charms, wards or heals over time, or pips, from the target and gives them to the caster.</summary>
public sealed record StealEffect(Hanging What, int Count = 1) : SpellEffect
{
    /// <summary>Over time only: each stolen one lasts so many rounds longer.</summary>
    public int Longer { get; init; }
}

/// <summary>Puts the caster's newest harmful charms, wards or damage over time on the target.</summary>
public sealed record PushEffect(Hanging What, int Count = 1) : SpellEffect
{
    /// <summary>What is pushed is turned on the way: it counts for this school and comes from this spell. Wards only.</summary>
    public string? School { get; init; }
}

/// <summary>Removes the newest harmful charms, wards or damage over time from the target.</summary>
public sealed record CleanseEffect(Hanging What, int Count = 1) : SpellEffect;

/// <summary>Takes a round off every damage over time on the target that ticks.</summary>
public sealed record ShortenEffect(int Rounds = 1) : SpellEffect;

/// <summary>Gives the target pips, or destroys some of its pips, plain ones first.</summary>
public sealed record PipsEffect(int Count) : SpellEffect
{
    /// <summary>The pips it gives are power pips.</summary>
    public bool Power { get; init; }

    /// <summary>The pips it gives are of this school, or of <see cref="Spell.TargetSchool"/> (the school of who gets them) or
    /// <see cref="ChosenSchool"/>.</summary>
    public string? School { get; init; }

    /// <summary>Stands for the school of pips that whoever gets them has chosen.</summary>
    public const string ChosenSchool = "chosen";

    /// <summary>The pips it gives are shadow pips.</summary>
    public bool Shadow { get; init; }
}

/// <summary>A ward for heals: the next heal the holder gets, or the next tick of one over time, is changed by this signed percent.</summary>
public sealed record HealWardEffect(double Percent) : SpellEffect;

/// <summary>Adds rounds to the newest heals over time of the target, or to the newest damage over time.</summary>
public sealed record LengthenEffect(bool Heal, int Count = 1, int Rounds = 1) : SpellEffect;

/// <summary>Turns the target's newest blades for some schools into blades for any school, with the percent they have. They count as this
/// spell's and as new.</summary>
public sealed record OpenBladesEffect(int Count) : SpellEffect
{
    /// <summary>The share of its percent each of them keeps: 0.5 = a 40% blade becomes one of 20%.</summary>
    public double Strength { get; init; } = 1.0;

    /// <summary>Only blades that do not count for the school of this spell.</summary>
    public bool OtherSchoolOnly { get; init; }
}

/// <summary>The target loses this share of its whole health. Nothing changes it: no blade, shield or resist.</summary>
public sealed record LoseHealthEffect(double Percent) : SpellEffect;

/// <summary>One of these, each as likely, rolled when the spell lands. For direct hits see <see cref="DamageEffect.Or"/>.</summary>
public sealed record OneOfEffect(IReadOnlyList<SpellEffect> Of) : SpellEffect
{
    public bool Equals(OneOfEffect? other) => other is not null && Of.SequenceEqual(other.Of);

    public override int GetHashCode() => Of.Count;
}

/// <summary>What this does depends on the school of the caster: the effects of that school, and nothing for a school that is not listed. <see cref="Spell.CastBy"/> puts them
/// in its place, so it never lands itself. It stands in the lists of a spell, not inside another effect. A card that gives some schools something for friends and others something for enemies has
/// one of these in <see cref="Spell.Effects"/> and one in <see cref="Spell.Also"/>.</summary>
public sealed record CasterSchoolEffect(IReadOnlyDictionary<string, IReadOnlyList<SpellEffect>> BySchool) : SpellEffect
{
    public bool Equals(CasterSchoolEffect? other) => other is not null && BySchool.Count == other.BySchool.Count
        && BySchool.All(s => other.BySchool.TryGetValue(s.Key, out var same) && s.Value.SequenceEqual(same));

    public override int GetHashCode() => BySchool.Count;
}

/// <summary>Removes or counts what <paramref name="Needs"/> says and lands <paramref name="Then"/> as many times as all of it is there,
/// at most <paramref name="Times"/> times. Everything is removed before anything lands. It happens in the order of the card: before a hit
/// it can clear a weakness out of the way, after it the hit has used the traps. With nothing in <paramref name="Then"/> it only removes.</summary>
public sealed record TradeEffect(IReadOnlyList<Need> Needs, int Times, IReadOnlyList<SpellEffect> Then) : SpellEffect
{
    /// <summary><see cref="Then"/> lands on the caster, not on the target.</summary>
    public bool ToCaster { get; init; }

    /// <summary>What it gives lands together, once: damage and healing over time as one with the sum of all, and as two equal ones when it
    /// was paid so many times or more; the rounds of an aura add up; of several minions comes the one that goes with the number. 0 = each
    /// lands by itself.</summary>
    public int SplitsAt { get; init; }

    /// <summary>For <see cref="SplitsAt"/>: always as one.</summary>
    public const int NeverSplits = 99;

    /// <summary>What it gives is plain damage on the target: "395 and 3x Gambit → +140". After a hit of the same school and drain it
    /// is no hit of its own: it is paid before that hit, and the hit is that much stronger for each time (user, 2026-12-05, from the
    /// card pictures; mechanics.md section 21). See <see cref="IntoHit"/>.</summary>
    public bool AddsToHit => !ToCaster && Then.Count > 0
        && Then.All(e => e is DamageEffect { Or.Count: 0, Backfires: 0.0, PerTargetPip: false });

    /// <summary>The trades that go with the hit at <paramref name="hit"/> in <paramref name="effects"/>, in card order: those after it, up to
    /// the next hit or damage over time, that add to it, and those that only count what the first ones take (a card that gives pips and
    /// damage for each is two trades, the first takes nothing). Empty when nothing adds to this hit.</summary>
    public static IReadOnlyList<TradeEffect> IntoHit(IReadOnlyList<SpellEffect> effects, int hit)
    {
        if (effects[hit] is not DamageEffect d) return Array.Empty<TradeEffect>();
        var range = new List<TradeEffect>();
        for (int k = hit + 1; k < effects.Count && effects[k] is not (DamageEffect or DotEffect); k++)
            if (effects[k] is TradeEffect t) range.Add(t);
        bool Adds(TradeEffect t) => t.AddsToHit && t.Then.All(e => e is DamageEffect b && b.School == d.School && b.DrainPercent == d.DrainPercent);
        var adding = range.Where(Adds).ToArray();
        if (adding.Length == 0) return Array.Empty<TradeEffect>();
        static Need Plain(Need n) => n with { Taking = Taking.Them };
        bool Counts(TradeEffect t) => t.Needs.All(n => n.Taking == Taking.Nothing)
            && adding.Any(a => a.Needs.Select(Plain).SequenceEqual(t.Needs.Select(Plain)));
        return range.Where(t => Adds(t) || Counts(t)).ToArray();
    }

    /// <summary>All that lands when it was paid so many times.</summary>
    public IEnumerable<SpellEffect> For(int times)
    {
        if (times <= 0) return Array.Empty<SpellEffect>();
        if (SplitsAt == 0) return Enumerable.Repeat(Then, times).SelectMany(t => t);
        int parts = times >= SplitsAt ? 2 : 1;
        return Then.SelectMany(e => e switch
        {
            DotEffect d => Enumerable.Repeat<SpellEffect>(DotEffect.Over(Half(d.Total), d.Ticks) with { School = d.School, AtEnd = d.AtEnd }, parts),
            HotEffect h => Enumerable.Repeat<SpellEffect>(HotEffect.Over(Half(h.Total), h.Ticks), parts),
            AuraEffect a => new SpellEffect[] { a with { Rounds = a.Rounds * times } },
            SummonEffect { Kinds.Count: > 1 } s => new SpellEffect[] { new SummonEffect(new[] { s.Kinds[Math.Min(times, s.Kinds.Count) - 1] }) },
            _ => Enumerable.Repeat(e, times),
        });
        int Half(int one) => (int)Math.Round((double)one * times / parts, MidpointRounding.AwayFromZero);
    }

    public bool Equals(TradeEffect? other) => other is not null && Times == other.Times && ToCaster == other.ToCaster && SplitsAt == other.SplitsAt
        && Needs.SequenceEqual(other.Needs) && Then.SequenceEqual(other.Then);

    public override int GetHashCode() => HashCode.Combine(Times, ToCaster, Needs.Count, Then.Count);
}

/// <summary>Brings a minion that fights for the caster. <paramref name="Kinds"/> has one, or for an X card one for each number of pips, or
/// for a trade one for each time it is paid.</summary>
public sealed record SummonEffect(IReadOnlyList<MinionKind> Kinds) : SpellEffect
{
    /// <summary>The second kind is the one that comes when the caster has a minion already. It comes instead of that one (the newest it can use).</summary>
    public bool Upgrades { get; init; }

    /// <summary>What comes now for this wizard.</summary>
    internal MinionKind For(Combatant caster) => Kinds[Upgrades && DuelState.MinionOf(caster) is not null ? 1 : 0];

    public bool Equals(SummonEffect? other) => other is not null && Upgrades == other.Upgrades && Kinds.SequenceEqual(other.Kinds);

    public override int GetHashCode() => Kinds.Count;
}

/// <summary>The minion it is cast on leaves the duel. What its wizard gets for it is in <see cref="Spell.CasterEffects"/>.</summary>
public sealed record SacrificeEffect : SpellEffect;

/// <summary>The minion starts again with its first spell and stays for all of them.</summary>
public sealed record RestartMinionEffect : SpellEffect;

/// <summary>The minion helps the caster for so many of its turns.</summary>
public sealed record BorrowEffect(int Turns) : SpellEffect;

/// <summary>The caster and the target swap all charms, wards, damage over time and heals over time.</summary>
public sealed record SwapAllEffect : SpellEffect;

/// <summary>A ward that gives the next hit of its schools on the holder this much more armor pierce.</summary>
public sealed record SpikeEffect(double Percent, IReadOnlyList<string>? Schools = null) : SpellEffect;

/// <summary>
/// The price of a shadow spell: a pact for <see cref="PactPart.Turns"/> of the caster's turns. At the start of each one of these goes from
/// whoever owes it, or the shadow creature grows. What it has grown by then hits the caster: <paramref name="Percent"/> of its whole
/// health for each time. Rules: docs/w101-reference/mechanics.md, section 20.
/// </summary>
/// <param name="OnCaster">The caster owes it. Else the target does: the first one, when there are several.</param>
public sealed record PactEffect(Thing What, double Percent = 0.05, bool OnCaster = false) : SpellEffect;

/// <summary>Creatures go for the target first (taunt) for so many rounds, or leave it alone (pacify) when it is below 0. People choose for themselves.</summary>
public sealed record ThreatEffect(int Rounds) : SpellEffect;

/// <summary>The next spell of the target works for the side of the caster.</summary>
public sealed record BeguileEffect : SpellEffect;

/// <summary>On the next turn of the target there is this chance that its spell finds another target, whoever that is.</summary>
public sealed record ConfuseEffect(double Chance) : SpellEffect;

/// <summary>The next time the target is defeated it comes back at once with this share of its whole health. It waits as long as it takes.</summary>
public sealed record GuardianEffect(double Percent) : SpellEffect;

/// <summary>The newest absorb of the target becomes a blade for <paramref name="School"/>: this share of the damage it could still take, in percent.</summary>
public sealed record AbsorbToBladeEffect(double Share, string School) : SpellEffect;

/// <summary>The caster is something else for so many rounds, with its health, school, resist and cards.</summary>
public sealed record ShapeEffect(ShapeKind Kind, int Rounds) : SpellEffect;

/// <summary>Puts a card of this spell into the target's hand (of its shape while it has one), as a treasure card: gone once it is cast or discarded.
/// Nothing comes when the hand is full or the target has no cards.</summary>
public sealed record GiveCardEffect(string SpellId) : SpellEffect
{
    /// <summary>The spell itself, filled in when the card file is read.</summary>
    public Spell? Card { get; init; }

    public bool Equals(GiveCardEffect? other) => other is not null && SpellId == other.SpellId;

    public override int GetHashCode() => SpellId.GetHashCode(StringComparison.Ordinal);
}

/// <summary>The target loses all its pips: plain, power and school pips. Shadow pips stay.</summary>
public sealed record LosePipsEffect : SpellEffect;

/// <summary>The target becomes one of these for so many rounds, rolled for each target (one roll when there are two or more to choose from). One that is
/// one of them already becomes another one.</summary>
public sealed record RandomShapeEffect(IReadOnlyList<ShapeKind> Of, int Rounds) : SpellEffect
{
    public bool Equals(RandomShapeEffect? other) => other is not null && Rounds == other.Rounds && Of.SequenceEqual(other.Of);

    public override int GetHashCode() => HashCode.Combine(Rounds, Of.Count);
}

/// <summary>The target's shape ends now: it is itself again, with the same part of its health (0.8.4.4, the Moon Hamster's gift card). Nothing without a shape.</summary>
public sealed record BreakShapeEffect : SpellEffect;
