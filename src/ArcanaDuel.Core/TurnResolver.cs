namespace ArcanaDuel.Core;

/// <summary>Why a cast resolved the way it did.</summary>
public enum CastOutcome
{
    /// <summary>The cast never happened — the caster could not pay the pip cost.</summary>
    Rejected,

    /// <summary>The spell fizzled on its accuracy check. The turn is spent but pips are kept and no effect applies.</summary>
    Fizzled,

    /// <summary>The spell landed and its effects were applied.</summary>
    Resolved,

    /// <summary>The spell was cast and paid for, and a charm on the caster stopped it. No effect applies.</summary>
    Countered,

    /// <summary>The spell was paid for and comes with the caster's next turn.</summary>
    Delayed,
}

/// <summary>The outcome of a single cast against one target.</summary>
public sealed record TurnResult(
    CastOutcome Outcome,
    Spell Spell,
    Combatant Caster,
    Combatant Target,
    int DamageDealt,
    int HealingDone,
    string Log)
{
    public bool Landed => Outcome == CastOutcome.Resolved;
    public bool WasCrit { get; init; }
    public bool WasBlocked { get; init; }

    /// <summary>What each direct hit of the cast did, in order. A card that hits twice meets a shield of its own with each hit.</summary>
    public IReadOnlyList<int> Strikes { get; init; } = Array.Empty<int>();

    /// <summary>The target used up a stun block against this cast.</summary>
    public bool StunWasBlocked { get; init; }

    /// <summary>This cast defeated the target (a later heal in the same cast may have revived it).</summary>
    public bool WasDefeated { get; init; }

    /// <summary>This cast brought the target back from defeat.</summary>
    public bool WasRevived { get; init; }

    /// <summary>Health the caster got back from the damage done to this target (a drain).</summary>
    public int Drained { get; init; }
}

/// <summary>The outcome of a cast across its full target set (single-target or AoE).</summary>
public sealed record CastResult(
    CastOutcome Outcome,
    Spell Spell,
    Combatant Caster,
    IReadOnlyList<TurnResult> Targets,
    string Log)
{
    public bool Landed => Outcome == CastOutcome.Resolved;
    public int TotalDamage => Targets.Sum(t => t.DamageDealt);
    public int TotalHealing => Targets.Sum(t => t.HealingDone);

    /// <summary>Health the caster got from the spell itself: drains plus heals in <see cref="Spell.CasterEffects"/>.</summary>
    public int CasterHealing { get; init; }

    /// <summary>What the heals and drains of the cast gave past full health, by who got it: it changed nobody's health and is in none of the numbers above.</summary>
    public IReadOnlyDictionary<Combatant, int> Overheal { get; init; } = new Dictionary<Combatant, int>();

    /// <summary>The caster's pip conversion gave one plain pip back.</summary>
    public bool PipReturned { get; init; }
}

/// <summary>
/// Resolves spell casts. Pure and deterministic given its <see cref="IRandom"/>: no I/O, no UI,
/// no hidden global state.
///
/// <para><b>Damage pipeline (PINNED, multiplicative, per damaging hit on a target):</b><br/>
/// base × outgoing-charm × outgoing-aura × crit × (pierce-adjusted) incoming-ward ×
/// incoming-aura × (pierce-adjusted) school-resist → round away-from-zero, floor 0.</para>
///
/// <para><b>Charm/ward rule (W2, PINNED):</b> on a damaging cast the caster's outgoing charms are
/// consumed ONCE and shared across the whole cast — EVERY different matching charm applies (their
/// factors multiplied; identical charms do not stack, only the newest of each identity is consumed).
/// A hit of another school than the spell's own uses the charms, wards and resist of ITS school.
/// Wards are per HIT, not per cast: each direct damage hit on a target consumes a FRESH set of every
/// different matching ward on that target (newest-first), so a two-hit spell takes the wards on the
/// first hit and the second meets whatever is left.</para>
///
/// <para><b>Auras and the global</b> add to accuracy, pierce and the critical chance, and multiply damage and healing: the
/// caster's outgoing part when the spell is cast, over time included; the target's incoming part when it lands or ticks.</para>
///
/// <para><b>RNG contract (W2, PINNED — the exact roll order for scripting/goldens):</b> per cast,
/// (C1) the pip and mana gate consumes no roll; (C2) one accuracy roll, always; (C2b) once the pips are paid, one roll for a pip back
/// if they were worth more than the cost and the caster's pip conversion for the spell's school &gt; 0; (C3) if landed and the cast
/// carries a ranged (min&lt;max) damage effect, ONE range roll shared across all targets, parts and ranged
/// effects (fixed damage rolls nothing); (C4) for each target, in the order the hits meet them, as its
/// first part with direct damage begins: if the caster's crit chance against it &gt; 0 and the cast has no crit roll yet, ONE crit roll
/// for the whole cast (N-q46: every later target is held against the same roll, with its own chance), then
/// at once (C5) if that crit landed on this target and its block chance &gt; 0, one block roll. A target met again
/// keeps its result. The caster struck by its own spell is a target like any other, asked when it is struck.
/// A chance of exactly 0 consumes no roll.</para>
/// </summary>
public sealed class TurnResolver
{
    /// <summary>The most an unblocked crit multiplies damage by: against a target without a block rating
    /// (<see cref="CriticalCurve.Factor"/>).</summary>
    public const double CritMultiplier = 2.0;

    /// <summary>The cards of a shape have numbers of their own, so that they are never taken for the wizard's.</summary>
    private const int ShapeCardIds = 1000;

    private readonly IRandom _rng;

    public TurnResolver(IRandom rng) => _rng = rng ?? throw new ArgumentNullException(nameof(rng));

    /// <summary>
    /// Low-level single-target cast (the Phase-0 seam). Applies the spell's effects to exactly
    /// the given target regardless of the spell's <see cref="TargetMode"/>.
    /// </summary>
    public TurnResult Cast(DuelState duel, Combatant caster, Spell spell, Combatant target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var result = CastAt(duel, caster, spell, new[] { target });
        return result.Outcome switch
        {
            CastOutcome.Resolved => result.Targets[0],
            _ => new TurnResult(result.Outcome, spell, caster, target, 0, 0, result.Log),
        };
    }

    /// <summary>
    /// Resolves a cast against a target set (one target, or every enemy for an AoE). The outgoing
    /// charm, the range roll and the crit roll are shared across the whole cast; whether it crits (its own chance) and block are per target
    /// and wards are consumed fresh per damage hit (W2). Charms and wards from a treasure card
    /// (<paramref name="isTreasure"/>) count as a different source, so they stack with the ordinary card's.
    /// </summary>
    public CastResult CastAt(DuelState duel, Combatant caster, Spell spell, IReadOnlyList<Combatant> targets,
        bool isTreasure = false)
    {
        ArgumentNullException.ThrowIfNull(duel);
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentNullException.ThrowIfNull(spell);
        ArgumentNullException.ThrowIfNull(targets);

        // 1. Pip and mana gate (pips value-based, see PipPool). No roll consumed.
        if (!caster.Pips.CanAfford(spell))
        {
            return Cast0(CastOutcome.Rejected, spell, caster,
                $"{caster.Name} cannot cast {spell.Name}: needs {string.Join(" + ", spell.SchoolPips.Prepend($"{spell.PipCost} pip(s)").Concat(Enumerable.Repeat("shadow", spell.ShadowPips)))}, has value {caster.Pips.PayableValue(spell)}.");
        }

        if (!caster.CanPay(spell))
            return Cast0(CastOutcome.Rejected, spell, caster, $"{caster.Name} cannot cast {spell.Name}: needs {caster.ManaFor(spell)} mana, has {caster.Mana}.");

        // The mana is paid whatever becomes of the spell.
        caster.SpendMana(caster.ManaFor(spell));

        // 2. Accuracy check (fizzle keeps pips). Exactly one roll per committed cast. The attempt uses up accuracy charms.
        double roll = _rng.NextDouble();
        double effAccuracy = spell.Accuracy + caster.AccuracyBonusFor(spell.SchoolId) + Sum(Stat.Accuracy, duel, caster, spell.SchoolId)
            + caster.ConsumeCharms(Stat.Accuracy, spell.SchoolId).Sum();
        if (!(roll < effAccuracy))
        {
            return Cast0(CastOutcome.Fizzled, spell, caster,
                $"{caster.Name}'s {spell.Name} fizzled (roll {roll:F3} >= acc {effAccuracy:F3}); pips retained.");
        }

        // 3. Pay the pip cost; the spell is now committed. An X card takes everything there is.
        bool takesAll = spell.IsX;
        if (takesAll) spell = spell.ForPips(caster.Pips.PayableValue(spell));
        caster.Pips.TrySpend(spell, out int overpaid);
        bool returned = overpaid > 0 && !takesAll && PipPool.ConversionChance(caster.PipConversionFor(spell.SchoolId)) is > 0.0 and var chance && _rng.NextDouble() < chance;
        if (returned && caster.Pips.AddPip(power: false)) duel.News.Add(new DuelEvent.PipReturned(caster));
        if (caster.ConsumeCounter(spell.SchoolId))
            return Cast0(CastOutcome.Countered, spell, caster, $"{caster.Name}'s {spell.Name} is stopped; pips spent.") with { PipReturned = returned };
        if (spell.Delay != Delay.None)
        {
            caster.Wait(new DelayedSpell(spell, targets, isTreasure));
            return Cast0(CastOutcome.Delayed, spell, caster, $"{caster.Name}'s {spell.Name} will come next turn; pips spent.") with { PipReturned = returned };
        }
        return Land(duel, caster, spell, targets, isTreasure) with { PipReturned = returned };
    }

    /// <summary>A spell that is paid for and not stopped does what it does.</summary>
    internal CastResult Land(DuelState duel, Combatant caster, Spell spell, IReadOnlyList<Combatant> targets, bool isTreasure)
    {
        spell = spell.ForEnemies(targets.Count).CastBy(caster.SchoolId);
        (IReadOnlyList<Combatant> On, IReadOnlyList<SpellEffect> Effects)? stronger = null;
        if (spell.Better is { } better)
        {
            var mine = OnBoard(duel, caster.Standing, better.Needs);
            var met = targets.Where(t => better.IsMet(mine, t.Standing)).ToArray();
            for (int i = 0; i < met.Length; i++)      // what the caster gives up goes once
                Take(i == 0 ? better.Needs : better.Needs.Where(n => !n.OnCaster).ToArray(), 1, caster, met[i]);
            if (met.Length > 0 && met.Length < targets.Count) stronger = (met, better.Effects);
            spell = spell.Settled(met.Length == targets.Count);
        }
        spell = RollSchools(spell);

        // 4. Apply effects to each target, then the further parts.
        string sourceId = isTreasure ? spell.Id + Combatant.TreasureSuffix : spell.Id;
        bool heals = spell.AllEffects.Concat(spell.CasterEffects.SelectMany(Spell.Unfold)).Any(e => e is HealEffect or HotEffect);
        var cast = new Casting(duel, caster, spell, sourceId, heals ? OutgoingHealing(duel, caster, spell) : 1.0) { Stronger = stronger };
        var perTarget = ResolveLanded(cast, targets);

        // 5. Then what the spell does to its caster, once.
        cast.On = targets[0];
        cast.Owes = targets.FirstOrDefault(t => !t.IsDefeated) ?? targets[0];
        int casterHealing = perTarget.Sum(t => t.Drained) + cast.CasterHealing;
        foreach (var effect in spell.CasterEffects) casterHealing += ApplyPlain(effect, caster, cast).Healing;

        // 6. Auras that give their holder a pip for what the other side casts on it.
        foreach (var t in perTarget.Select(t => t.Target).Where(t => !t.IsDefeated))
        {
            var (pips, power) = t.PipsFrom(spell);
            if (pips == 0 || ReferenceEquals(duel.TeamOf(t), duel.TeamOf(caster))) continue;
            for (; pips > 0; pips--)
                if (t.Pips.AddPip(power)) duel.News.Add(new DuelEvent.PipGained(t, power));
        }

        return new CastResult(CastOutcome.Resolved, spell, caster, perTarget,
            $"{caster.Name} casts {spell.Name} on {perTarget.Count} target(s).") { CasterHealing = casterHealing, Overheal = cast.Overheal };
    }

    /// <summary>One cast that landed. <paramref name="Healing"/>: what its heals are multiplied by.</summary>
    private sealed record Casting(DuelState Duel, Combatant Caster, Spell Spell, string SourceId, double Healing)
    {
        /// <summary>Whether the counters of this cast stick to a target; a cover takes the whole cast.</summary>
        public Dictionary<Combatant, bool> CountersStick { get; } = new();

        /// <summary>The target in hand, for <see cref="Spell.TargetSchool"/>.</summary>
        public Combatant? On { get; set; }

        /// <summary>Who owes what a pact asks of the target: the first one still standing. Null = the one it lands on.</summary>
        public Combatant? Owes { get; set; }

        /// <summary>How often a trade that only asks the caster is paid: worked out once, whoever it lands on.</summary>
        public Dictionary<TradeEffect, int> PaidByCaster { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Trades that went into a hit on this target (<see cref="TradeEffect.IntoHit"/>): they land nothing more.</summary>
        public HashSet<(TradeEffect, Combatant)> Folded { get; } = new();

        /// <summary>What a trade that only counts found before the hit it goes with took the things away.</summary>
        public Dictionary<(TradeEffect, Combatant), int> Counted { get; } = new();

        /// <summary>The targets that get something else than the rest, and what.</summary>
        public (IReadOnlyList<Combatant> On, IReadOnlyList<SpellEffect> Effects)? Stronger { get; init; }

        /// <summary>Health that trades gave the caster.</summary>
        public int CasterHealing { get; set; }

        /// <summary>Healing past full health, by who got it.</summary>
        public Dictionary<Combatant, int> Overheal { get; } = new();
    }

    /// <summary>Settles what the card leaves to chance, one roll for each such effect in card order: which of several hits it is, and
    /// random schools.</summary>
    private Spell RollSchools(Spell spell)
    {
        static bool IsOpen(SpellEffect e) => e is DamageEffect { Or.Count: > 0 } or DamageEffect { School: Spell.RandomSchool } or PrismEffect { To: Spell.RandomSchool } or OneOfEffect;
        if (!spell.AllEffects.Concat(spell.CasterEffects.SelectMany(Spell.Unfold)).Any(IsOpen)) return spell;
        T One<T>(IReadOnlyList<T> of) => of[Math.Min((int)(_rng.NextDouble() * of.Count), of.Count - 1)];
        string School() => One(Spell.SevenSchools.Where(s => s != spell.SchoolId).ToArray());
        return spell.Changed(e => e switch
        {
            DamageEffect { Or.Count: > 0 } d => One(d.Or.Prepend(d with { Or = Array.Empty<DamageEffect>() }).ToArray()),
            DamageEffect { School: Spell.RandomSchool } d => d with { School = School() },
            PrismEffect { To: Spell.RandomSchool } p => p with { To = School() },
            OneOfEffect o => One(o.Of),
            _ => e,
        });
    }

    /// <summary>What the caster's aura and the global add to one of its numbers for this spell.</summary>
    private static double Sum(Stat stat, DuelState duel, Combatant caster, string school) =>
        caster.AuraSum(stat, school) + duel.GlobalSum(stat, school);

    /// <summary>What the caster's aura and the global multiply its damage or healing by for this spell.</summary>
    private static double Factor(Stat stat, DuelState duel, Combatant caster, string school) =>
        (1.0 + caster.AuraSum(stat, school)) * (1.0 + duel.GlobalSum(stat, school));

    private static double OutgoingHealing(DuelState duel, Combatant caster, Spell spell)
    {
        double factor = Factor(Stat.Healing, duel, caster, spell.SchoolId) * (1.0 + caster.HealingOut);
        foreach (double percent in caster.ConsumeCharms(Stat.Healing, spell.SchoolId)) factor *= 1.0 + percent;
        return Math.Max(0.0, factor);
    }

    /// <summary>What healing on this wizard is multiplied by: its aura and a global on healing received.</summary>
    internal static double IncomingHealing(DuelState duel, Combatant target, string school) =>
        Math.Max(0.0, (1.0 + target.AuraSum(Stat.Healing, school, incoming: true)) * (1.0 + duel.GlobalSum(Stat.Healing, school, incoming: true)) * (1.0 + target.HealingIn));

    /// <summary>N-q48: against the computer the pip of a round comes at its start (<see cref="DuelEngine"/> R1), so an aura put on in that round has
    /// had its pip already: it counts as the first one under it, and of four pips two come double, as between wizards.</summary>
    private static bool PipOfTheRoundCame(DuelState duel, Combatant holder) =>
        duel.Format == DuelFormat.PvE && duel.IsPipRound && !(holder.SlowPips && duel.Round % 2 == 0);

    private static CastResult Cast0(CastOutcome outcome, Spell spell, Combatant caster, string log) =>
        new(outcome, spell, caster, Array.Empty<TurnResult>(), log);

    /// <summary>What a cast did to one target so far.</summary>
    private sealed class Tally
    {
        public int Damage, Healing, Drained;
        public bool StunBlocked, Defeated, Revived;
        public readonly List<int> Strikes = new();
        public bool Asked;        // whether a critical on this target was asked for yet; it keeps its result
        public bool Crit, Blocked;
        public double CritFactor = 1.0;
    }

    private IReadOnlyList<TurnResult> ResolveLanded(Casting cast, IReadOnlyList<Combatant> targets)
    {
        var (duel, caster, spell, _, _) = cast;

        // Shared across the whole cast (W2): for each school it hits with, every DIFFERENT matching outgoing charm
        // (identical charms do not stack), consumed once, at the first hit; one range roll; the caster's aura and the global.
        IReadOnlyDictionary<string, (double Factor, double Pierce, string School)>? used = null;
        (double Factor, double Pierce, string School) Charms(string school) =>
            (used ??= caster.ConsumeDamageCharms(spell.SelfHits.Concat(spell.AllEffects).Concat(cast.Stronger?.Effects ?? Array.Empty<SpellEffect>()).Select(spell.DamageSchool).OfType<string>()))[school];
        string castAs = caster.TurnedByAura(spell.SchoolId, incoming: false);       // an aura that turns the school turns it before it adds to it
        double outgoing = Factor(Stat.Damage, duel, caster, castAs) * (1.0 + caster.DamageBoostFor(castAs)) * (1.0 + (duel.GrowsFrom is not null && !duel.IsThere(caster) ? 0.0 : duel.FastBoost));    // a side spell from outside has its own number in every round
        double pierce = caster.PierceFor(castAs) + spell.Pierce + Sum(Stat.Pierce, duel, caster, castAs) + (duel.FastPvP ? DuelState.FastPierce : 0.0);

        // C3: one shared range roll iff the cast carries a ranged (min<max) damage effect. Fixed damage rolls nothing.
        bool hasRange = spell.SelfHits.Concat(spell.AllEffects).Any(e => e is DamageEffect { IsRange: true });
        double rangeT = hasRange ? _rng.NextDouble() : 0.0;

        // What its critical starts from on every target: its rating, and its plain chances. Only a spell with direct damage can be critical.
        bool damaging = spell.IsDamaging;
        double critRating = caster.CritRatingFor(spell.SchoolId);
        double critPercent = caster.CritChanceFor(spell.SchoolId) + Sum(Stat.Critical, duel, caster, spell.SchoolId);
        if (damaging) critPercent += caster.ConsumeCharms(Stat.Critical, spell.SchoolId).Sum();

        string Turned(string school) => caster.TurnedByAura(school, incoming: false);
        var tallies = new List<(Combatant Target, Tally Tally)>(targets.Count);

        Tally Of(Combatant who)
        {
            var so = tallies.Find(x => ReferenceEquals(x.Target, who)).Tally;
            if (so is null) tallies.Add((who, so = new Tally()));
            return so;
        }

        // C4 and C5: whether the cast is critical on this target and whether that is blocked, asked when direct damage first comes its way.
        // One critical roll for the whole cast (N-q46), held against each target's own chance; each target that takes it rolls its own block.
        // The ratings are met on the curve, the plain chances are added; the size of the critical goes by the ratings alone.
        double? critRoll = null;
        Tally Critical(Combatant on)
        {
            var so = Of(on);
            if (so.Asked) return so;
            so.Asked = true;
            if (!damaging) return so;
            double blockRating = on.BlockRatingFor(spell.SchoolId);
            double chance = CriticalCurve.Chance(critRating, blockRating, caster.Level, on.Level) + critPercent;
            so.Crit = chance > 0.0 && (critRoll ??= _rng.NextDouble()) < chance;
            if (!so.Crit) return so;
            double block = CriticalCurve.BlockChance(critRating, blockRating) + on.BlockChanceFor(spell.SchoolId) + on.AuraSum(Stat.Block, spell.SchoolId);
            so.Blocked = block > 0.0 && _rng.NextDouble() < block;
            if (!so.Blocked) so.CritFactor = CriticalCurve.Factor(critRating, blockRating);
            return so;
        }

        // One hit that came through: rounded, taken and written down. A teammate in the way takes its part of it.
        int Strike(Combatant on, double raw)
        {
            int dealt = (int)Math.Round(Math.Max(0.0, raw), MidpointRounding.AwayFromZero);
            if (duel.Global is { HitCap: > 0 } cap) dealt = Math.Min(dealt, cap.HitCap);     // a boss's cap on every hit, before a teammate in the way takes its part
            int other = 0;
            if (dealt > 0 && !ReferenceEquals(on, caster) && duel.InTheWayOf(on) is var (guard, share)) Take(guard, other = (int)Math.Round(dealt * share, MidpointRounding.AwayFromZero));
            Take(on, dealt - other);
            return dealt;
        }

        void Take(Combatant who, int amount)
        {
            var so = Of(who);
            bool wasDown = who.IsDefeated;
            who.TakeDamage(amount);
            so.Damage += amount;
            so.Strikes.Add(amount);
            if (!wasDown && who.IsDefeated) so.Defeated = true;
        }

        void Land(IReadOnlyList<Combatant> on, IReadOnlyList<SpellEffect> effects, bool aimed = false)
        {
            bool hits = effects.SelectMany(Spell.Unfold).Any(e => e is DamageEffect);
            foreach (var target in on)
            {
                var so = Of(target);
                cast.On = target;

                if (hits) Critical(target);

                var list = aimed && cast.Stronger is { } s && s.On.Contains(target) ? s.Effects : effects;
                for (int at = 0; at < list.Count; at++) One(list[at], list, at);

                // A gambit that adds to this hit is paid first and is no hit of its own (TradeEffect.IntoHit).
                double Plus(IReadOnlyList<SpellEffect>? from, int at)
                {
                    if (from is null) return 0.0;
                    double plus = 0.0;
                    foreach (var t in TradeEffect.IntoHit(from, at))
                    {
                        if (!t.AddsToHit) { cast.Counted[(t, target)] = Paid(t, target, cast); continue; }
                        int times = Paid(t, target, cast);
                        cast.Folded.Add((t, target));
                        plus += times * t.Then.Sum(e => RollAmount((DamageEffect)e, rangeT));
                    }
                    return plus;
                }

                void One(SpellEffect effect, IReadOnlyList<SpellEffect>? from = null, int at = -1)
                {
                    // Nothing harmful sticks to a defeated wizard; helpful effects still do, and a heal revives it.
                    if (target.IsDefeated && !SticksToDefeated(effect, duel, caster, target)) return;

                    bool wasDown = target.IsDefeated;
                    string school = spell.DamageSchool(effect) ?? "";
                    switch (effect)
                    {
                        case DamageEffect de:
                        {
                            // Wards are per HIT (W2): each direct damage hit consumes its own fresh set of every
                            // DIFFERENT matching ward (newest-first; identical do not stack). A two-hit spell takes
                            // the wards on the first hit; the second meets whatever is left. Charms are shared.
                            // A drain goes past absorbs. A hit that goes back strikes the caster as if aimed at it.
                            var struck = de.Backfires > 0.0 && _rng.NextDouble() < de.Backfires ? caster : target;
                            if (struck.IsDefeated) break;
                            double drains = de.DrainPercent > 0.0 ? (1.0 + caster.AuraSum(Stat.Drain, castAs)) * (1.0 + struck.AuraSum(Stat.Drain, school, incoming: true)) : 1.0;
                            double amount = (RollAmount(de, rangeT) + Plus(from, at)) * (de.PerTargetPip ? target.Pips.Count : 1) * drains;
                            int dealt = Strike(struck, struck.Meet(amount * Charms(school).Factor * outgoing * Critical(struck).CritFactor,
                                pierce + Charms(school).Pierce, Turned(Charms(school).School), pastAbsorbs: de.DrainPercent > 0.0));
                            if (de.DrainPercent > 0.0)
                                so.Drained += Healed(caster, (int)Math.Round(dealt * de.DrainPercent, MidpointRounding.AwayFromZero), cast);
                            break;
                        }
                        // DoT per-tick base baked at cast (matching charms x caster aura x global), carried
                        // unrounded; each tick re-meets the target's wards + resist (spending caster pierce).
                        case DotEffect dot:
                            target.AddOverTime(dot.Each * Charms(school).Factor * outgoing, dot.Ticks,
                                isHeal: false, schoolId: Turned(Charms(school).School), casterPierce: pierce + Charms(school).Pierce, caster: caster, atEnd: dot.AtEnd);
                            break;
                        // What is left of it was worked out when it was cast; it arrives as one hit.
                        case DetonateEffect bang:
                            for (int n = 0; n < bang.Count && !target.IsDefeated && target.TakeOverTime(heal: false) is { } burn; n++)
                                Strike(target, target.Meet(burn.Left * bang.Percent, burn.CasterPierce, burn.SchoolId, overTime: true));
                            break;
                        case TradeEffect { ToCaster: false } trade:
                            if (cast.Folded.Contains((trade, target))) break;
                            foreach (var then in trade.For(Paid(trade, target, cast))) One(then);
                            break;
                        default:
                            var done = ApplyPlain(effect, target, cast);
                            so.Healing += done.Healing;
                            so.StunBlocked |= done.StunBlocked;
                            break;
                    }
                    if (!wasDown && target.IsDefeated) so.Defeated = true;
                    if (wasDown && !target.IsDefeated) so.Revived = true;
                }
            }
        }

        if (spell.SelfHits.Count > 0) Land(new[] { caster }, spell.SelfHits);
        if (spell.Also.Any(p => p.First)) tallies.AddRange(targets.Select(t => (t, new Tally())));      // the aimed one stays the first of the result
        foreach (var part in spell.Also.Where(p => p.First)) Land(duel.TargetsOf(caster, part.Mode, null), part.Effects);
        Land(targets, spell.Effects, aimed: true);
        foreach (var part in spell.Also.Where(p => !p.First)) Land(duel.TargetsOf(caster, part.Mode, null), part.Effects);

        if (spell.IsReshuffle) caster.Cards?.Reshuffle();

        return tallies.Select(x =>
        {
            var (target, so) = x;
            string log = BuildTargetLog(caster, spell, target, so.Damage, so.Healing, so.Crit, so.Blocked);
            return new TurnResult(CastOutcome.Resolved, spell, caster, target, so.Damage, so.Healing, log)
            {
                WasCrit = so.Crit && !so.Blocked && so.Damage > 0,
                WasBlocked = so.Blocked,
                StunWasBlocked = so.StunBlocked,
                WasDefeated = so.Defeated,
                WasRevived = so.Revived,
                Drained = so.Drained,
                Strikes = so.Strikes,
            };
        }).ToList();
    }

    /// <summary>How often a trade pays for this target. What it takes is gone then.</summary>
    private static int Paid(TradeEffect trade, Combatant target, Casting cast)
    {
        if (cast.Counted.Remove((trade, target), out int counted)) return counted;
        bool once = trade.Needs.All(n => n.OnCaster);
        if (once && cast.PaidByCaster.TryGetValue(trade, out int known)) return trade.ToCaster ? 0 : known;      // what it gives the caster it gives once
        Standing caster = OnBoard(cast.Duel, cast.Caster.Standing, trade.Needs), other = target.Standing;
        int times = trade.Times;
        foreach (var n in trade.Needs) times = Math.Min(times, n.TimesMet(caster, other, trade.Times));
        if (times > 0) Take(trade.Needs, times, cast.Caster, target);
        if (once) cast.PaidByCaster[trade] = times;
        return times;
    }

    /// <summary>The caster's standing with what hangs on everybody in the duel, when a need counts it (<see cref="Thing.Hanging"/>).</summary>
    private static Standing OnBoard(DuelState duel, Standing caster, IReadOnlyList<Need> needs) =>
        needs.Any(n => n.What == Thing.Hanging) ? caster with { Board = duel.TeamA.Concat(duel.TeamB).Where(duel.IsThere).SelectMany(c => c.Effects).ToArray() } : caster;

    private static void Take(IReadOnlyList<Need> needs, int times, Combatant caster, Combatant target)
    {
        foreach (var n in needs)
        {
            int goes = n.Goes(times), first = n.OnEither ? Math.Min(goes, (int)caster.Standing.Count(n.What)) : 0;
            if (first > 0) caster.Take(n.What, first);
            (n.OnCaster ? caster : target).Take(n.What, goes - first);
        }
    }

    private static bool SticksToDefeated(SpellEffect effect, DuelState duel, Combatant caster, Combatant target) => effect switch
    {
        TradeEffect t => t.ToCaster || t.Then.All(e => SticksToDefeated(e, duel, caster, target)),
        HealWardEffect h => h.Percent > 0,
        OpenBladesEffect => true,
        HealEffect or HotEffect or ActivateEffect or BladeEffect or ShieldEffect or StunBlockEffect or GlobalEffect or AbsorbEffect or PrismEffect { IsCharm: true } => true,
        CharmEffect c => c.Percent > 0,
        AuraEffect => ReferenceEquals(duel.TeamOf(caster), duel.TeamOf(target)),
        _ => false,
    };

    /// <summary>Applies an effect that is not damage.</summary>
    private (int Healing, bool StunBlocked) ApplyPlain(SpellEffect effect, Combatant target, Casting cast)
    {
        if (cast.Spell is { Protects: Protection.None, Cloaks: false, EnchantSchool: null }) return Put(effect, target, cast);
        var before = target.Counts;
        var done = Put(effect, target, cast);
        // A trade that pays in charms has marked its own already. What a steal brings is not this spell's.
        if (effect is not (TradeEffect or StealEffect or PushEffect or SwapEffect or OpenBladesEffect)) target.GuardNew(before, cast.Spell);
        return done;
    }

    private (int Healing, bool StunBlocked) Put(SpellEffect effect, Combatant target, Casting cast)
    {
        var (duel, caster, _, sourceId, healing) = cast;
        IReadOnlyList<string>? Schools(IReadOnlyList<string>? named) =>
            named is not null && (named.Contains(Spell.CasterSchool) || named.Contains(Spell.TargetSchool))
                ? named.Select(s => s == Spell.CasterSchool ? caster.SchoolId : s == Spell.TargetSchool ? (cast.On ?? target).SchoolId : s).ToArray() : named;

        switch (effect)
        {
            case HealEffect he:
                double amount = he.Amount * healing * IncomingHealing(duel, target, "") * target.MeetHeal();
                return (Healed(target, (int)Math.Round(amount, MidpointRounding.AwayFromZero), cast), false);
            case BladeEffect be: target.AddCharm(+be.With((int)target.Standing.Count(Thing.HelpfulCharm)), Schools(be.Schools), sourceId); break;
            case WeaknessEffect we: target.AddCharm(-we.For(cast.On ?? target), Schools(we.SchoolsFor(cast.On ?? target)), sourceId); break;
            case CharmEffect ce: target.AddCharm(ce.Percent, Schools(ce.Schools), sourceId, ce.Stat); break;
            case ShieldEffect se: target.AddWard(-se.For(cast.On ?? target), Schools(se.SchoolsFor(cast.On ?? target)), sourceId); break;
            case TrapEffect te: target.AddWard(+te.Percent, Schools(te.Schools), sourceId, te.OverTimeOnly); break;
            case HotEffect hot: target.AddOverTime(hot.Each * healing, hot.Ticks, isHeal: true, caster: caster); break;
            case AuraEffect ae: target.AddAura(ae with { Modifiers = ae.Modifiers.Select(m => m.For(caster, cast.On ?? target)).ToArray() }, PipOfTheRoundCame(duel, target) ? 1 : 0); break;
            case AuraStepEffect up: return up.After(target.AuraStep) is { } next ? Put(next, target, cast) : (0, false);
            case GlobalEffect ge: duel.Global = new GlobalInForce(cast.Spell.Id, ge.Modifiers.Select(m => m.For(caster)).ToArray()) { HitCap = ge.HitCap }; break;
            case DispelEffect dispel:
                if (dispel.Kind == DispelKind.Charm) target.RemoveCharms(dispel.Reach);
                else target.RemoveWards(dispel.Reach);
                break;
            case StunEffect when target.StunImmune: return (0, true);
            case StunEffect when target.StunResist + target.AuraSum(Stat.StunResist, "") is > 0.0 and var resists && _rng.NextDouble() < resists: return (0, true);
            case StunEffect stun: return (0, !target.ApplyStun(stun.Rounds, duel.BlocksPerStun(target)));
            case StunBlockEffect block: target.AddStunBlocks(block.Count); break;
            case AbsorbEffect ab: target.AddWard(Combatant.AbsorbWard(ab.Amount, sourceId)); break;
            case PrismEffect { IsCharm: true } pc: target.AddCharm(Combatant.PrismCharm(pc.From, pc.To, sourceId)); break;
            case PrismEffect pw: target.AddWard(Combatant.PrismWard(pw.From, pw.To, sourceId)); break;
            case CounterEffect counter:
                if (!cast.CountersStick.TryGetValue(target, out bool sticks))
                {
                    cast.CountersStick[target] = sticks = target.CounterCovers == 0;
                    if (!sticks) target.CounterCovers--;
                    else if (duel.Format == DuelFormat.PvPAlternating) target.CounterCovers++;
                }
                if (sticks) target.AddCharm(Combatant.CounterCharm(counter.School, sourceId));
                break;
            case StealEffect steal: Hand(steal.What, steal.Count, from: target, to: caster, helpful: true, steal.Longer); break;
            case SwapEffect swap: Combatant.Swap(swap.What, swap.Count, caster, target); break;
            case ActivateEffect now:
                int got = 0;
                for (int n = 0; n < now.Count && target.TakeOverTime(heal: true) is { } rest; n++)
                    got += Healed(target, (int)Math.Round(rest.Left * now.Percent * IncomingHealing(duel, target, "") * target.MeetHeal(), MidpointRounding.AwayFromZero), cast);
                return (got, false);
            case PushEffect { School: { } turned } push:
                foreach (var ward in caster.TakeWards(helpful: false, push.Count)) target.AddWard(Combatant.For(ward, turned, sourceId));
                break;
            case PushEffect push: Hand(push.What, push.Count, from: caster, to: target, helpful: false); break;
            case CleanseEffect clean: Hand(clean.What, clean.Count, from: target, to: null, helpful: false); break;
            case ShortenEffect shorter: target.ShortenOverTimes(shorter.Rounds); break;
            case PipsEffect pips:
                if (pips.Count < 0) target.Pips.Lose(-pips.Count);
                string? kind = pips.School switch { Spell.TargetSchool => target.SchoolId, PipsEffect.ChosenSchool => target.PipSchool, var named => named };
                for (int i = 0; i < pips.Count; i++)
                    if (pips.Shadow) target.Pips.AddShadow();
                    else if (kind is not null) target.Pips.AddSchool(kind);
                    else target.Pips.AddPip(pips.Power);
                break;
            case HealWardEffect hw: target.AddWard(Combatant.HealWard(hw.Percent, sourceId)); break;
            case LengthenEffect longer: target.Lengthen(longer.Heal, longer.Count, longer.Rounds); break;
            case OpenBladesEffect open: target.OpenBlades(open.Count, sourceId, open.Strength, open.OtherSchoolOnly ? cast.Spell.SchoolId : null); break;
            case LoseHealthEffect lose: target.TakeDamage((int)Math.Round(target.MaxHealth * lose.Percent, MidpointRounding.AwayFromZero)); break;
            case SpikeEffect spike: target.AddWard(Combatant.SpikeWard(spike.Percent, Schools(spike.Schools), sourceId)); break;
            case SummonEffect summon: duel.Called.Add((caster, summon.For(caster), summon.Upgrades ? DuelState.MinionOf(caster) : null)); break;
            case SacrificeEffect: if (target.AsMinion is { } offered) offered.Sacrificed = true; break;
            case RestartMinionEffect: target.AsMinion?.Restart(); break;
            case BorrowEffect borrow: target.AsMinion?.Lend(caster, borrow.Turns, ReferenceEquals(duel.TeamOf(caster), duel.TeamOf(target.AsMinion.Owner))); break;
            case SwapAllEffect: Combatant.SwapHanging(caster, target); break;
            case TradeEffect trade:      // one on the caster, or one that gives to the caster
                foreach (var then in trade.For(Paid(trade, target, cast)))
                    if (trade.ToCaster) cast.CasterHealing += ApplyPlain(then, caster, cast).Healing;
                    else ApplyPlain(then, target, cast);
                break;
            case ThreatEffect threat: target.SetThreat(threat.Rounds); break;
            case BeguileEffect when target.Unbeguilable: break;
            case BeguileEffect:
                if (target.AsMinion is { } minion) minion.Lend(caster, 1, ReferenceEquals(duel.TeamOf(caster), duel.TeamOf(minion.Owner)));
                else target.Beguiler = caster;
                break;
            case ConfuseEffect confuse: target.Confused = confuse.Chance; break;
            case GuardianEffect guardian: target.Guardian = guardian.Percent; break;
            case AbsorbToBladeEffect turn: target.AbsorbToBlade(turn.Share, turn.School, sourceId); break;
            case ShapeEffect shape:
                var cards = new CardPiles(shape.Kind.Cards, Array.Empty<Spell>(), int.MaxValue, firstId: ShapeCardIds);
                cards.RemoveNotAllowed(duel.Format);
                target.TakeShape(new ShapePart(shape.Kind, shape.Rounds, cards));
                break;
            case GiveCardEffect give: if (give.Card is { } given && target.Cards?.Give(given) is { } card) duel.News.Add(new DuelEvent.CardsDrawn(target, new[] { card })); break;
            case LosePipsEffect: target.Pips.Lose(target.Pips.Count); break;
            case BreakShapeEffect when target.Shape is { } ended:
                target.EndShape();
                duel.News.Add(new DuelEvent.ShapeEnded(target, ended.Kind));
                break;
            case BreakShapeEffect: break;
            case RandomShapeEffect rolled:
            {
                var of = rolled.Of.Where(k => target.Shape is not { } now || now.Kind != k).ToArray();      // one of them already: another one
                if (of.Length == 0) of = rolled.Of.ToArray();
                var rolledKind = of.Length == 1 ? of[0] : of[Math.Min((int)(_rng.NextDouble() * of.Length), of.Length - 1)];
                Put(new ShapeEffect(rolledKind, rolled.Rounds), target, cast);
                break;
            }
            case PactEffect pact:
                if (caster.Pact is { } old)
                {
                    int price = old.Damage;
                    caster.EndPact();
                    caster.TakeDamage(price);
                    duel.News.Add(new DuelEvent.PactTurned(old.Caster, old.Holder, old.What, PactTurn.Replaced, old.Level, price));
                    if (caster.IsDefeated) { duel.News.Add(new DuelEvent.Defeated(caster)); break; }
                }
                caster.Make(new PactPart(caster, pact.OnCaster ? caster : cast.Owes ?? target, pact.What, pact.Percent));
                break;
            case EnchantEffect: break;     // never cast
            case ReshuffleEffect: break;   // acts on the caster, once per cast (ResolveLanded)
            default:
                throw new NotSupportedException($"Unhandled effect type: {effect.GetType().Name}");
        }
        return (0, false);
    }

    /// <summary>Takes the newest of something from one wizard and gives it to another, or to nobody. A stolen pip arrives as a plain one,
    /// whatever it was.</summary>
    private static void Hand(Hanging what, int count, Combatant from, Combatant? to, bool helpful, int longer = 0)
    {
        if (what == Hanging.Charm) foreach (var charm in from.TakeCharms(helpful, count)) to?.AddCharm(charm);
        else if (what == Hanging.Ward) foreach (var ward in from.TakeWards(helpful, count)) to?.AddWard(ward);
        else for (int i = 0; i < count; i++)
            switch (what)
            {
                case Hanging.OverTime:
                    if (from.TakeOverTime(heal: helpful) is not { } effect) break;
                    effect.TicksRemaining += longer;
                    to?.AddOverTime(effect);
                    break;
                case Hanging.Pip: if (from.Pips.Lose(1) == 1) to?.Pips.AddPip(power: false); break;
            }
    }

    /// <summary>Heals and returns how much health that really gave. What went past full health is written down with the cast.</summary>
    private static int Healed(Combatant target, int amount, Casting cast)
    {
        int before = target.Health;
        target.Heal(amount);
        int gave = target.Health - before;
        if (amount > gave) cast.Overheal[target] = cast.Overheal.GetValueOrDefault(target) + amount - gave;
        return gave;
    }

    /// <summary>Resolves a damage effect's amount: fixed (no roll) or the shared range roll mapped
    /// to <c>Min + round(t*(Max-Min))</c>.</summary>
    private static int RollAmount(DamageEffect de, double t) =>
        de.IsRange ? de.Min + (int)Math.Round(t * (de.Max - de.Min), MidpointRounding.AwayFromZero) : de.Min;

    /// <summary>
    /// Applies the mitigating pipeline to a raw damage value: the target's incoming AURA, then its
    /// WARDS (newest-first), then school RESIST. Pierce (<paramref name="pierce"/>) is a budget spent
    /// in exactly that order (W2 item 6) against mitigating pieces only; traps and harmful auras are
    /// not pierced. A resist below 0 is a weakness: the hit grows by it, and pierce neither makes nor deepens one. Used by both a direct hit and a DoT tick, with the same inputs. An absorb takes what it can in its turn;
    /// <paramref name="absorbLeft"/> gets what is left of it, at its place in <paramref name="wards"/>.
    /// </summary>
    internal static double Mitigate(double raw, double pierce, double incomingAuraPercent,
        IReadOnlyList<Ward> wards, double schoolResist, int[]? absorbLeft = null)
    {
        double pierceLeft = pierce;
        for (int k = 0; k < wards.Count; k++)
            if (wards[k].Pierces) pierceLeft += wards[k].Percent;

        if (incomingAuraPercent < 0.0)   // mitigating incoming aura: pierced first
        {
            double magnitude = -incomingAuraPercent;
            double effective = Math.Max(0.0, magnitude - pierceLeft);
            pierceLeft = Math.Max(0.0, pierceLeft - magnitude);
            raw *= 1.0 - effective;
        }
        else raw *= 1.0 + incomingAuraPercent;   // harmful incoming aura (or none): not pierced

        for (int k = 0; k < wards.Count; k++)   // newest first, so pierce eats the newest shield first
        {
            var ward = wards[k];
            if (ward.Pierces) continue;
            if (ward.Absorb > 0)
            {
                double taken = Math.Min(raw, ward.AbsorbLeft);
                raw -= taken;
                if (absorbLeft is not null) absorbLeft[k] = (int)Math.Round(ward.AbsorbLeft - taken, MidpointRounding.AwayFromZero);
            }
            else if (ward.IsMitigating)
            {
                double magnitude = -ward.Percent;
                double effective = Math.Max(0.0, magnitude - pierceLeft);
                pierceLeft = Math.Max(0.0, pierceLeft - magnitude);
                raw *= 1.0 - effective;
            }
            else raw *= 1.0 + ward.Percent;   // trap: pierce does not apply
        }

        double resist = schoolResist < 0.0 ? schoolResist : Math.Max(0.0, schoolResist - pierceLeft);
        return raw * (1.0 - resist);
    }

    private static string BuildTargetLog(Combatant caster, Spell spell, Combatant target,
        int damage, int healing, bool crit, bool blocked)
    {
        if (damage > 0)
        {
            string tag = blocked ? " (crit BLOCKED)" : (crit ? " (CRIT)" : "");
            return $"{caster.Name} hits {target.Name} with {spell.Name} for {damage}{tag} ({target.Name} -> {target.Health}/{target.MaxHealth}).";
        }
        if (healing > 0)
            return $"{caster.Name} heals {target.Name} with {spell.Name} for {healing} ({target.Name} -> {target.Health}/{target.MaxHealth}).";
        return $"{caster.Name} applies {spell.Name} to {target.Name}.";
    }
}
