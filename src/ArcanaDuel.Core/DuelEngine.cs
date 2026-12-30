namespace ArcanaDuel.Core;

/// <summary>
/// A combatant's chosen action for its turn: a spell on a target, or a pass. For
/// <see cref="TargetMode.AllEnemies"/> the <see cref="Target"/> is ignored (the engine expands
/// to every living enemy); for <see cref="TargetMode.SelfOrAlly"/> it names the ally (or the
/// actor); for <see cref="TargetMode.SingleEnemy"/> it names the enemy.
/// <para>A wizard with a hand names the physical <see cref="Card"/>. If it names only a spell, the engine uses a card
/// in the hand with that spell id, an ordinary one before a treasure one.</para>
/// </summary>
public sealed record DuelAction
{
    public Spell? Spell { get; }
    public Card? Card { get; }
    /// <summary>Who it is aimed at; of several the first one picked.</summary>
    public Combatant? Target { get; }

    /// <summary>All it is aimed at: more than one only for <see cref="TargetMode.SelectedEnemies"/>.</summary>
    public IReadOnlyList<Combatant> Targets { get; private init; } = Array.Empty<Combatant>();

    public bool IsPass => Spell is null;

    private DuelAction(Spell? spell, Card? card, Combatant? target)
    {
        Spell = spell;
        Card = card;
        Target = target;
        if (target is not null) Targets = new[] { target };
    }

    /// <summary>A no-op turn.</summary>
    public static DuelAction Pass { get; } = new(null, null, null);

    public static DuelAction Cast(Spell spell, Combatant? target = null) =>
        new(spell ?? throw new ArgumentNullException(nameof(spell)), null, target);

    public static DuelAction Cast(Card card, Combatant? target = null) =>
        new((card ?? throw new ArgumentNullException(nameof(card))).Spell, card, target);

    /// <summary>A card on the enemies picked for it.</summary>
    public static DuelAction CastOn(Spell spell, IReadOnlyList<Combatant> targets) => Cast(spell, targets.FirstOrDefault()) with { Targets = targets };

    public static DuelAction CastOn(Card card, IReadOnlyList<Combatant> targets) => Cast(card, targets.FirstOrDefault()) with { Targets = targets };
}

/// <summary>
/// Chooses a combatant's action each turn. The engine's decision seam — scripted in tests,
/// AI/human-driven later (mirrors the Casino project's injected-controller pattern). Pure:
/// a controller reads state and returns an action; it must not mutate the duel, except through the
/// <see cref="CardSelection"/> it is given.
/// </summary>
public interface IDuelController
{
    DuelAction SelectAction(DuelState duel, Combatant actor);

    /// <summary>The call the engine makes. Implement it to discard or draw treasure cards before choosing.
    /// <paramref name="cards"/> is null for a combatant without a hand.</summary>
    DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards) => SelectAction(duel, actor);
}

/// <summary>The result of running a duel to completion.</summary>
public sealed record DuelOutcome(IReadOnlyList<Combatant>? Winner, int Rounds, bool DrawByRoundLimit)
{
    public bool HasWinner => Winner is not null;
}

/// <summary>How a duel's turns are ordered and resolved (W2 item 8).</summary>
public enum DuelFormat
{
    /// <summary>PvE: at round start every living combatant plans (reading pre-resolution state), then the
    /// whole STARTING side resolves in position order, then the whole other side. No second-side extra pip.</summary>
    PvE,

    /// <summary>PvP alternating: interleaved by position across the circle — start[0], other[0], start[1],
    /// other[1], … — each wizard selecting and resolving on its own turn. The side going second gets one
    /// extra starting pip (W2 item 10).</summary>
    PvPAlternating,
}

/// <summary>
/// Drives a duel over multiple rounds. Setup (once): pick the starting side (one roll only when not
/// given); in PvP only, each wizard on the side going SECOND gets one extra starting pip. Each round
/// (W2 PINNED order): R1 pip generation for every living combatant in turn order → R2 action phase
/// (over-times tick per-turn, just before each wizard casts — NOT a separate end-of-round phase) →
/// R3 end-of-round aura duration decrements → victory check. In PvP alternating, R1 happens only in
/// round 1; after that each wizard gains its next pip right after its own turn, so opponents can see it.
///
/// <para><b>Turn order (PINNED):</b> built from the starting side and format. PvP alternating
/// interleaves across the circle — start[0], other[0], start[1], other[1], … PvE runs the whole
/// starting side in position order, then the whole other side. Fixed for the duel; defeated
/// combatants are skipped. (Speed/pip-based ordering is a later refinement.)</para>
/// <para><b>Resolution (PINNED):</b> PvP alternating is sequential — each actor ticks its over-times,
/// selects and immediately resolves, so later actors react to earlier results. PvE is
/// plan-then-resolve: every living, un-stunned combatant plans against the pre-resolution state, then
/// each resolves in turn order (ticking its own over-times first).</para>
/// <para><b>Defeat:</b> a defeated wizard keeps its pips and cards, loses every effect on it and is skipped, but stays in the circle
/// and can be healed back while a teammate stands. One revived before its turn still makes the cast it had
/// planned if it can pay for it; one that had no plan passes.</para>
/// <para><b>Stun:</b> a stunned combatant still generates a pip and still ticks its over-times, but
/// skips its action and uses up one round of the stun (pips are kept).</para>
/// <para><b>Cards</b> (wizards with <see cref="Combatant.Cards"/> only): at setup, cards not allowed in this format are
/// left out, and after the extra pips each wizard draws an opening hand, in turn order. Refill to seven: PvE after
/// all round-start pips, in turn order; alternating right after the wizard's own turn and pip. A defeated wizard keeps
/// its cards and does not draw. Cast checks run in this order: card in hand, target, pips, accuracy. Landed: the card is
/// used up. Fizzled: back into its deck. Anything else: it stays in the hand.</para>
/// <para><b>Minions</b> (<see cref="Combatant.AsMinion"/>) come and go when a cast is over. One that came begins with the next round, has a
/// turn at its place in the order, gains pips like a wizard, needs no controller and casts its list (<see cref="MinionPart"/>). Its rolls:
/// which list, which spell, for whom (each only if there is a choice), then the cast. In PvE it chooses
/// with everybody else (user, 2026-12-22): the minions roll for their choice first, in turn order, before any wizard plans. If its target is gone by its turn it passes and keeps its
/// pips, as a wizard does. Alternating, everybody chooses on the own turn.</para>
/// </summary>
public sealed partial class DuelEngine
{
    private readonly IRandom _rng;
    private readonly TurnResolver _resolver;

    public DuelEngine(IRandom rng)
    {
        _rng = rng ?? throw new ArgumentNullException(nameof(rng));
        _resolver = new TurnResolver(_rng);
    }

    /// <summary>PvE: who of a side plans first, the lowest first; the same ones in turn order. Null = turn order. The people at this computer
    /// plan first, so nobody waits for the picks of the others (user, 2026-12-05). It changes no roll as long as <see cref="TreasureDice"/>
    /// gives every wizard dice of its own: then the order in which wizards choose leaves the duel the same.</summary>
    public Func<Combatant, int>? PlanFirst { get; init; }

    /// <summary>The dice a wizard draws treasure cards with while it chooses. Null = the duel's own dice (the pinned order, rule C6 of the
    /// roll contract in PROJECT_DECISIONS.md).</summary>
    public Func<Combatant, IRandom>? TreasureDice { get; init; }

    /// <summary>PvE only: called once per round with the combatants that are about to plan this round, after the start-of-round pips and
    /// cheats and before any pick, in plan order. A client listens so it can tell the host which of its people will choose this round
    /// (item 12, the host-as-judge take-back): a person not in this list sits the round out. Read only — it changes nothing in the duel.
    /// Null = nobody listens.</summary>
    public Action<IReadOnlyList<Combatant>>? OnPlanning { get; init; }

    /// <summary>Somebody who comes into a running duel: on this side (0 or 1) and this place. Their controller must be in the controllers of <see cref="Run"/> by then.</summary>
    public readonly record struct Arrival(Combatant Who, int Team, int Place);

    /// <summary>Asked before every round from the second on: who comes into the duel now (career mode, user 2026-12-23: friends join a running fight). They start as everybody does in round 1.
    /// Null = nobody ever does, and nothing differs. It must give the same on every computer.</summary>
    public Func<int, IReadOnlyList<Arrival>>? Arrivals { get; init; }

    /// <summary>A spell that lands on somebody without anybody of the duel casting it. <paramref name="From"/> stands for whoever sent it and is not in the duel.</summary>
    public readonly record struct Outside(Combatant From, Spell Spell, IReadOnlyList<Combatant> On);

    /// <summary>Asked when a round begins, before its pips: what comes from outside, one after the other, each asked for when the one before has landed (Monster Lanes, user 2026-12-29: side spells). It lands at once for
    /// nothing, as a cheat does. Null = nothing ever does, and nothing differs. It must give the same on every computer.</summary>
    public Func<int, IEnumerable<Outside>>? FromOutside { get; init; }

    /// <summary>
    /// Runs the duel until a team is wiped or <paramref name="maxRounds"/> is reached.
    /// <para><b>Format (W2):</b> <see cref="DuelFormat.PvE"/> (plan-then-resolve side-by-side) or
    /// <see cref="DuelFormat.PvPAlternating"/> (interleaved; second side gets one extra starting pip).</para>
    /// <para><b>Starting side (W2):</b> <paramref name="startingTeam"/> 0 (Team A) or 1 (Team B) is
    /// explicit and consumes NO roll; <c>null</c> rolls exactly one <see cref="IRandom.NextDouble"/> at
    /// setup (&lt; 0.5 ⇒ Team A starts).</para>
    /// <para><paramref name="onEvent"/> is called with everything that happens, as it happens (see <see cref="DuelEvent"/>).</para>
    /// </summary>
    public DuelOutcome Run(DuelState duel, IReadOnlyDictionary<Combatant, IDuelController> controllers,
        int maxRounds = 100, DuelFormat format = DuelFormat.PvE, int? startingTeam = null,
        Action<DuelEvent>? onEvent = null)
    {
        ArgumentNullException.ThrowIfNull(duel);
        ArgumentNullException.ThrowIfNull(controllers);
        if (maxRounds <= 0) throw new ArgumentOutOfRangeException(nameof(maxRounds));
        if (startingTeam is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(startingTeam), "Starting team must be 0 (A) or 1 (B).");

        _cheats = new CheatBook(duel);

        // SETUP S1: starting side (one roll only when not explicitly provided).
        duel.Format = format;
        int startSide = startingTeam ?? (_rng.NextDouble() < 0.5 ? 0 : 1);
        duel.StartingTeam = startSide;
        duel.TurnOrder = BuildTurnOrder(duel, format, startSide);
        var order = duel.TurnOrder;
        foreach (var c in order) c.Cards?.RemoveNotAllowed(format);

        // Watcher seam: every DISTINCT controller that watches the duel (IDuelWatcher) is told each event
        // before the caller's listener, in the combatants' turn order (deterministic — never dictionary hash
        // order). Watching only reads, so this adds no roll and leaves Easy/Medium byte-identical: with no
        // watcher the caller's delegate is left exactly as it was.
        var watchers = new List<IDuelWatcher>();
        foreach (var c in order)
            if (controllers.TryGetValue(c, out var ctrl) && ctrl is IDuelWatcher w && !watchers.Contains(w))
                watchers.Add(w);
        if (watchers.Count > 0 || Arrivals is not null)
        {
            var caller = onEvent;
            onEvent = e => { foreach (var w in watchers) w.Saw(e); caller?.Invoke(e); };
        }

        onEvent?.Invoke(new DuelEvent.DuelStarted(startSide, order.ToArray()));

        // SETUP S2 (PvP only): each wizard on the side going SECOND gets one extra starting pip.
        if (format == DuelFormat.PvPAlternating)
            foreach (var c in startSide == 0 ? duel.TeamB : duel.TeamA)
                GeneratePip(duel, c, onEvent);

        // SETUP S2b (E1/U30): a combatant granted extra starting pips (an ambush gives the player enemies-1) gains them now, in turn order, each a GeneratePip that rolls
        // for power like a gained pip. ExtraStartingPips == 0 => no GeneratePip call => no roll, so a non-ambush duel consumes byte-identically to before.
        foreach (var c in order)
            for (int i = 0; i < c.ExtraStartingPips; i++)
                GeneratePip(duel, c, onEvent);

        // SETUP S3: opening hands, in turn order.
        foreach (var c in order) Refill(c, onEvent);

        int round = 0;

        while (!duel.IsOver && round < maxRounds)
        {
            round++;
            duel.Round = round;
            if (round > 1 && Arrivals?.Invoke(round) is { Count: > 0 } arriving)
                foreach (var (who, team, place) in arriving)
                {
                    if (duel.Join(who, team, place) is { } out_)
                    {
                        duel.TurnOrder = BuildTurnOrder(duel, format, startSide);
                        onEvent?.Invoke(new DuelEvent.MinionLeft(out_, MinionExit.Replaced, duel.TurnOrder));
                    }
                    duel.TurnOrder = BuildTurnOrder(duel, format, startSide);
                    _cheats.Came(who);
                    if (controllers.TryGetValue(who, out var theirs) && theirs is IDuelWatcher watcher && !watchers.Contains(watcher)) watchers.Add(watcher);
                    who.Cards?.RemoveNotAllowed(format);
                    onEvent?.Invoke(new DuelEvent.Arrived(who, duel.TurnOrder));
                    for (int i = 0; i < who.ExtraStartingPips; i++) GeneratePip(duel, who, onEvent);
                }
            order = duel.TurnOrder;
            foreach (var c in order)
                if (c.AsMinion is { } minion) minion.Arriving = false;
            onEvent?.Invoke(new DuelEvent.RoundStarted(round));
            if (FromOutside is not null)
            {
                foreach (var (from, spell, on) in FromOutside(round))
                {
                    if (on.Count == 0) continue;
                    var landed = _resolver.Land(duel, from, spell, on, isTreasure: false);
                    onEvent?.Invoke(new DuelEvent.SpellCast(null, landed));
                    TellTargets(duel, landed, onEvent);
                    SettleMinions(duel, onEvent);
                    if (duel.IsOver) break;
                }
                if (duel.IsOver) break;
            }

            // R1. Pip generation (all living combatants, in turn order). Alternating play does this once, then
            // each wizard gains its next pip after its own turn (see ResolveAlternating).
            // A minion that begins now gets its first one like everybody in round 1. SlowPips (an enemy of a lone player's ambush) sits out the even rounds of a PvE duel: no pip, no roll.
            foreach (var c in order)
                if (!c.IsDefeated && !(c.SlowPips && format == DuelFormat.PvE && round % 2 == 0) && (format == DuelFormat.PvE || round == 1 || c.AsMinion is { IsNew: true }) && (duel.IsPipRound || c.AsMinion is { IsNew: true }))
                    NextPip(duel, c, onEvent);
            foreach (var c in order)
                if (c.AsMinion is { } begun) begun.IsNew = false;
            if (format == DuelFormat.PvE)
                foreach (var c in order) Refill(c, onEvent);

            // Cheats at the start of the round (boss-4v8.md part C): after the pips, before anybody casts.
            RoundCheats(duel, CheatWhen.RoundStart, onEvent);
            if (duel.IsOver) break;

            // R2. Action phase. Over-times tick per-turn (just before each wizard casts); no end-of-round phase.
            if (format == DuelFormat.PvE) ResolvePvE(duel, order, controllers, onEvent);
            else ResolveAlternating(duel, order, controllers, onEvent);
            if (duel.IsOver) break;

            // Cheats at the end of the round: after everybody cast, before auras count down.
            RoundCheats(duel, CheatWhen.RoundEnd, onEvent);
            _cheats.HurtThisRound.Clear();
            if (duel.IsOver) break;

            // R3. Duration decrements (auras) — unchanged, still end of round.
            foreach (var c in duel.TurnOrder)
            {
                var (aura, form, was) = c.EndRound();
                if (aura) onEvent?.Invoke(new DuelEvent.AuraEnded(c));
                if (form) onEvent?.Invoke(new DuelEvent.AuraEnded(c) { IsForm = true });
                if (was is null) continue;
                onEvent?.Invoke(new DuelEvent.ShapeEnded(c, was));
                if (format == DuelFormat.PvPAlternating) Refill(c, onEvent);       // it drew after its turn, for the shape
            }
        }

        var outcome = new DuelOutcome(duel.Winner, round, DrawByRoundLimit: !duel.IsOver && round >= maxRounds);
        onEvent?.Invoke(new DuelEvent.DuelOver(outcome));
        return outcome;
    }

    /// <summary>PvP alternating: each wizard, on its own turn, ticks its over-times, selects+resolves, then
    /// gains the pip and the cards for its next turn.</summary>
    private void ResolveAlternating(DuelState duel, IReadOnlyList<Combatant> order,
        IReadOnlyDictionary<Combatant, IDuelController> controllers, Action<DuelEvent>? onEvent)
    {
        foreach (var actor in order)
        {
            if (duel.IsOver) break;
            if (actor.IsDefeated || !CanAct(duel, actor)) continue;
            if (duel.IsResting(actor)) { TickOverTimes(duel, actor, onEvent); HurtCheats(duel, onEvent); continue; }
            if (KnockOutIfOutOfCards(actor, onEvent)) continue;
            AskPact(duel, actor, onEvent);
            if (!actor.IsDefeated) TickOverTimes(duel, actor, onEvent);
            HurtCheats(duel, onEvent);
            if (duel.IsOver) break;
            if (actor.IsDefeated) continue;              // fell to its own DoT tick
            TakeTurn(duel, actor, onEvent, () =>
            {
                if (actor.StunnedNextAction) SkipStunnedTurn(actor, onEvent);
                else if (actor.AsMinion is not null) MinionTurn(duel, actor, onEvent);
                else ResolveAction(duel, actor, Select(duel, actor, controllers, onEvent), onEvent);
            });

            if (duel.IsOver || actor.IsDefeated || !duel.IsThere(actor)) continue;
            if (duel.IsPipRound) NextPip(duel, actor, onEvent);
            Refill(actor, onEvent);
        }
    }

    /// <summary>PvE: every living, un-stunned combatant plans against the pre-resolution state; then the
    /// whole starting side resolves in position order, then the other side (<paramref name="order"/> is
    /// already start-side-first). Each resolution ticks that wizard's over-times, then casts.</summary>
    private void ResolvePvE(DuelState duel, IReadOnlyList<Combatant> order,
        IReadOnlyDictionary<Combatant, IDuelController> controllers, Action<DuelEvent>? onEvent)
    {
        var planned = new Dictionary<Combatant, DuelAction>();
        // The minions first and in turn order, never in the order of PlanFirst: that one differs from computer to computer, and these are the duel's own dice.
        foreach (var c in order)
            c.AsMinion?.Plan(duel, c, !c.IsDefeated && !c.StunnedNextAction && CanAct(duel, c) && !duel.IsResting(c), _rng);
        var inOrder = PlanFirst is { } first ? order.OrderBy(first).ToArray() : order;
        var toPlan = inOrder.Where(c => !c.IsDefeated && !c.StunnedNextAction && c.AsMinion is null && !duel.IsResting(c) && !IsOutOfCards(c)).ToArray();
        OnPlanning?.Invoke(toPlan);
        foreach (var c in toPlan)
            planned[c] = Select(duel, c, controllers, onEvent);

        int resumeAt = order.Count;
        for (int i = 0; i < order.Count; i++)
        {
            var actor = order[i];
            if (duel.IsOver) { resumeAt = i; break; }
            if (actor.IsDefeated || !CanAct(duel, actor)) continue;
            // 4 against 8: a team that rests does not cast, but what it carries still ticks: every round counts (ruling V).
            if (duel.IsResting(actor)) { TickOverTimes(duel, actor, onEvent); HurtCheats(duel, onEvent); continue; }
            if (KnockOutIfOutOfCards(actor, onEvent)) continue;
            AskPact(duel, actor, onEvent);
            if (!actor.IsDefeated) TickOverTimes(duel, actor, onEvent);
            HurtCheats(duel, onEvent);
            if (duel.IsOver) { resumeAt = i; break; }
            if (actor.IsDefeated) continue;
            TakeTurn(duel, actor, onEvent, () =>
            {
                if (actor.StunnedNextAction) SkipStunnedTurn(actor, onEvent);
                else if (actor.AsMinion is not null) MinionTurn(duel, actor, onEvent);
                else if (planned.TryGetValue(actor, out var action)) ResolveAction(duel, actor, action, onEvent);
                else onEvent?.Invoke(new DuelEvent.Passed(actor, PassReason.NothingPlanned));
            });
        }

        // Item 12 (user ruling 2026-12-18, N-q4): when a side is wiped mid-round the winning side's
        // not-yet-resolved planned HEALS on its own side still land (a ward or an aura would do nothing any more),
        // in order position order, each via the normal cast path (its accuracy roll and effect). Nothing
        // else runs after the end: no over-time ticks, out-of-cards checks, pacts, cheats or minion turns.
        if (duel.IsOver && duel.Winner is { } winners)
            for (int j = resumeAt; j < order.Count; j++)
            {
                var actor = order[j];
                if (actor.IsDefeated || actor.StunnedNextAction || actor.AsMinion is not null) continue;
                if (!winners.Contains(actor)) continue;
                if (planned.TryGetValue(actor, out var action) && action.Spell is { } spell && OwnSideOnly(spell) && Heals(spell))
                    ResolveAction(duel, actor, action, onEvent);
            }
    }

    /// <summary>A target mode that reaches only the caster's own side (never an enemy): the modes a mid-round
    /// wipe still lets the winning side resolve (item 12). Any mode that can hit an enemy is excluded.</summary>
    private static bool IsOwnSideMode(TargetMode mode) => mode is
        TargetMode.Self or TargetMode.SelfOrAlly or TargetMode.AllAllies
        or TargetMode.OwnMinion or TargetMode.OtherAlly or TargetMode.SelectedAllies;

    /// <summary>True when every part of the spell (its main mode, its further parts and a Better's further parts)
    /// targets only the caster's own side, so it can never hit an enemy.</summary>
    private static bool OwnSideOnly(Spell spell) =>
        IsOwnSideMode(spell.Mode)
        && spell.Also.All(p => IsOwnSideMode(p.Mode))
        && (spell.Better is not { } better || better.Also.All(p => IsOwnSideMode(p.Mode)));

    /// <summary>True when some part of the spell gives health at once (also one it only may give: one of several, or for a trade). Healing over time does not count:
    /// nothing ticks after the end, so such a cast would do nothing.</summary>
    private static bool Heals(Spell spell) =>
        Heals(spell.Effects) || Heals(spell.CasterEffects) || spell.Also.Any(p => Heals(p.Effects)) || spell.Shares.Any(s => Heals(s.Effects))
        || (spell.Better is { } better && (Heals(better.Effects) || better.Also.Any(p => Heals(p.Effects))));

    private static bool Heals(IEnumerable<SpellEffect> effects) =>
        effects.Any(e => e is HealEffect || (e is OneOfEffect one && Heals(one.Of)) || (e is TradeEffect trade && Heals(trade.Then)));

    /// <summary>Out of cards (user 2026-12-09): a wizard with no card in its hand, its main deck or its side deck. Creatures and minions have no hand
    /// and never count. A wizard in a polymorphed shape is left alone: the shape's own piles are not the cards it brought, and it goes back to its own
    /// at the end of the shape. Reads the piles only: no roll, so a duel that never gets here rolls as before.</summary>
    private static bool IsOutOfCards(Combatant c) => c.AsMinion is null && c.Shape is null && c.Cards is { OutOfCards: true };

    /// <summary>The start of a wizard's turn, once it is known to be its turn: out of cards means out of the duel. Both resolution loops call it, before
    /// the pact, the over-times and the cast. It is no hit, so nobody is credited with it, its guardian does not bring it back
    /// (<see cref="Combatant.KnockOut"/>), and its side plays on while another of them stands (<see cref="DuelState.IsOver"/>).
    /// Sends <see cref="DuelEvent.OutOfCards"/> then <see cref="DuelEvent.Defeated"/>. True = the wizard is out and has no turn.</summary>
    private static bool KnockOutIfOutOfCards(Combatant actor, Action<DuelEvent>? onEvent)
    {
        if (!IsOutOfCards(actor)) return false;
        actor.KnockOut();
        onEvent?.Invoke(new DuelEvent.OutOfCards(actor));
        onEvent?.Invoke(new DuelEvent.Defeated(actor));
        return true;
    }

    /// <summary>False for a minion that came this round or is gone.</summary>
    private static bool CanAct(DuelState duel, Combatant c) => c.AsMinion is null || (duel.IsThere(c) && !c.AsMinion.Arriving);

    private void MinionTurn(DuelState duel, Combatant minion, Action<DuelEvent>? onEvent)
    {
        var part = minion.AsMinion!;
        if (part.Leaves) { Remove(duel, minion, MinionExit.Done, onEvent); return; }
        var plan = part.TakePlan(duel, minion, _rng);
        if (plan.Spell is not { } spell) onEvent?.Invoke(new DuelEvent.Passed(minion, PassReason.ChoseTo));
        else if (duel.TargetsOf(minion, spell.Mode, plan.Target) is { Count: 0 }) onEvent?.Invoke(new DuelEvent.Passed(minion, PassReason.TargetUnavailable));
        else
        {
            var result = _resolver.CastAt(duel, minion, spell, Confused(duel, minion, spell, duel.TargetsOf(minion, spell.Mode, plan.Target)));
            if (result.Outcome is not (CastOutcome.Fizzled or CastOutcome.Rejected)) part.HasCast(spell);
            onEvent?.Invoke(new DuelEvent.SpellCast(null, result));
            TellTargets(duel, result, onEvent);
            SettleMinions(duel, onEvent);
            CastCheats(duel, minion, result, onEvent);
            HurtCheats(duel, onEvent);
        }
        part.TurnOver();
    }

    /// <summary>After a cast or a tick: defeated and sacrificed minions leave, called ones come.</summary>
    private static void SettleMinions(DuelState duel, Action<DuelEvent>? onEvent)
    {
        foreach (var c in duel.TeamA.Concat(duel.TeamB).Where(c => c.AsMinion is not null).ToArray())
            if (c.AsMinion!.Sacrificed) Remove(duel, c, MinionExit.Sacrificed, onEvent);
            else if (c.IsDefeated) Remove(duel, c, MinionExit.Defeated, onEvent);

        foreach (var (owner, kind, upgrading) in duel.Called.ToArray())
        {
            if (duel.RoomFor(owner, upgrading) is not var (place, replaces)) continue;
            if (replaces is not null) Remove(duel, replaces, MinionExit.Replaced, onEvent);
            var minion = duel.Enter(owner, kind, place);
            duel.TurnOrder = BuildTurnOrder(duel, duel.Format, duel.StartingTeam);
            onEvent?.Invoke(new DuelEvent.MinionCame(owner, minion, duel.TurnOrder));
        }
        duel.Called.Clear();
    }

    private static void Remove(DuelState duel, Combatant minion, MinionExit reason, Action<DuelEvent>? onEvent)
    {
        duel.Leave(minion);
        duel.TurnOrder = BuildTurnOrder(duel, duel.Format, duel.StartingTeam);
        onEvent?.Invoke(new DuelEvent.MinionLeft(minion, reason, duel.TurnOrder));
    }

    /// <summary>The own turn, with the spells from the turn before that come at its start and at its end. A stun does not stop those.</summary>
    private void TakeTurn(DuelState duel, Combatant actor, Action<DuelEvent>? onEvent, Action turn)
    {
        var waiting = actor.Waiting;
        foreach (var spell in actor.TakeWaiting(Delay.Before, waiting)) Arrive(duel, actor, spell, onEvent);
        if (duel.IsOver || actor.IsDefeated) return;
        turn();
        (actor.Beguiler, actor.Confused) = (null, 0.0);       // one turn, whatever it did with it
        foreach (var spell in actor.TakeWaiting(Delay.After, waiting)) Arrive(duel, actor, spell, onEvent);
    }

    private void Arrive(DuelState duel, Combatant actor, DelayedSpell late, Action<DuelEvent>? onEvent)
    {
        if (duel.IsOver || actor.IsDefeated) return;
        var targets = duel.TargetsOf(actor, late.Spell.Mode, late.Targets[0], late.Targets);
        if (targets.Count == 0) { onEvent?.Invoke(new DuelEvent.Passed(actor, PassReason.TargetUnavailable)); return; }
        var result = _resolver.Land(duel, actor, late.Spell, targets, late.IsTreasure);
        onEvent?.Invoke(new DuelEvent.SpellCast(null, result));
        TellTargets(duel, result, onEvent);
        SettleMinions(duel, onEvent);
        CastCheats(duel, actor, result, onEvent);
        HurtCheats(duel, onEvent);
    }

    private static void SkipStunnedTurn(Combatant actor, Action<DuelEvent>? onEvent)
    {
        actor.LoseStunnedRound();
        actor.AsMinion?.Forget();
        onEvent?.Invoke(new DuelEvent.Passed(actor, PassReason.Stunned));
    }

    /// <summary>Asks the controller for an action. A wizard with a hand can discard and draw treasure until it answers.</summary>
    private DuelAction Select(DuelState duel, Combatant actor,
        IReadOnlyDictionary<Combatant, IDuelController> controllers, Action<DuelEvent>? onEvent)
    {
        var controller = Controller(controllers, actor);
        if (actor.Cards is null) return controller.SelectAction(duel, actor, null);

        var selection = new CardSelection(actor, actor.Cards, TreasureDice?.Invoke(actor) ?? _rng, onEvent);
        try { return controller.SelectAction(duel, actor, selection); }
        finally { selection.End(); }
    }

    private static IDuelController Controller(IReadOnlyDictionary<Combatant, IDuelController> controllers, Combatant actor) =>
        controllers.TryGetValue(actor, out var controller)
            ? controller
            : throw new ArgumentException($"No controller supplied for combatant '{actor.Name}'.", nameof(controllers));

    private void ResolveAction(DuelState duel, Combatant actor, DuelAction action, Action<DuelEvent>? onEvent)
    {
        void Pass(PassReason reason) => onEvent?.Invoke(new DuelEvent.Passed(actor, reason));

        var cards = actor.Cards;
        if (action.Spell is not { } spell)
        {
            Pass(cards is { Hand.Count: 0 } ? PassReason.NoCards : PassReason.ChoseTo);
            return;
        }

        // A cast of something the actor does not have is a pass: no pips, no roll.
        var card = cards is null ? null : FindInHand(cards, action);
        bool has = !spell.IsEnchant && (cards is not null ? card is not null
            : action.Card is null && (actor.Deck is null || actor.Deck.Allows(spell.Id)));
        if (!has) { Pass(PassReason.NotInHand); return; }
        if (card is { OnlyForFusing: true }) { Pass(PassReason.OnlyForFusing); return; }
        if (card is not null) spell = card.Spell;

        duel.Turncoat = actor.Beguiler is not null ? actor : null;
        try { Resolve(duel, actor, spell, card, action, onEvent); }
        finally { duel.Turncoat = null; }
    }

    private void Resolve(DuelState duel, Combatant actor, Spell spell, Card? card, DuelAction action, Action<DuelEvent>? onEvent)
    {
        void Pass(PassReason reason) => onEvent?.Invoke(new DuelEvent.Passed(actor, reason));

        var cards = actor.Cards;
        var targets = Confused(duel, actor, spell, actor.Beguiler is { } beguiler ? Beguiled(duel, actor, spell, action, beguiler)
            : duel.TargetsOf(actor, spell.Mode, action.Target, action.Targets));
        if (targets.Count == 0) { Pass(spell.Mode == TargetMode.OwnMinion ? PassReason.NoMinion : PassReason.TargetUnavailable); return; }
        if (spell.OnlySummons && duel.PlaceFor(actor) is null) { Pass(PassReason.NoPlace); return; }
        (spell, targets) = ChangeCheats(duel, actor, spell, targets, onEvent);

        var discarded = cards?.DiscardPile;   // what a Reshuffle that lands will return
        var result = _resolver.CastAt(duel, actor, spell, targets, card is { IsTreasure: true });
        if (card is not null && result.Outcome is CastOutcome.Resolved or CastOutcome.Countered or CastOutcome.Delayed) cards!.Landed(card);
        if (card is not null && result.Outcome == CastOutcome.Fizzled) cards!.Fizzled(card);

        onEvent?.Invoke(new DuelEvent.SpellCast(card, result));
        if (result.Landed && spell.IsReshuffle && discarded is { Count: > 0 })
            onEvent?.Invoke(new DuelEvent.Reshuffled(actor, discarded));
        TellTargets(duel, result, onEvent);
        SettleMinions(duel, onEvent);
        CastCheats(duel, actor, result, onEvent);
        HurtCheats(duel, onEvent);
    }

    /// <summary>Who a beguiled wizard's spell finds: its own side, starting with the next one after it, and the one who beguiled it where the
    /// spell does good. It is never aimed at itself.</summary>
    private static IReadOnlyList<Combatant> Beguiled(DuelState duel, Combatant actor, Spell spell, DuelAction action, Combatant beguiler)
    {
        var foes = duel.EnemiesOf(actor).OrderBy(c => DuelState.OrderOf(c) > DuelState.OrderOf(actor) ? 0 : 1).ThenBy(DuelState.OrderOf).Take(Math.Max(1, action.Targets.Count)).ToArray();
        return spell.Mode switch
        {
            TargetMode.SingleEnemy or TargetMode.SelectedEnemies => duel.TargetsOf(actor, spell.Mode, foes.FirstOrDefault(), foes),
            TargetMode.SelfOrAlly or TargetMode.OtherAlly or TargetMode.SelectedAllies => duel.TargetsOf(actor, spell.Mode, beguiler),
            _ => duel.TargetsOf(actor, spell.Mode, action.Target, action.Targets),
        };
    }

    /// <summary>A confused wizard's spell on one target may find anybody in the circle: one roll whether, one roll whom.</summary>
    private IReadOnlyList<Combatant> Confused(DuelState duel, Combatant actor, Spell spell, IReadOnlyList<Combatant> targets)
    {
        if (actor.Confused <= 0.0 || targets.Count != 1) return targets;
        if (spell.Mode is not (TargetMode.SingleEnemy or TargetMode.SelfOrAlly or TargetMode.OtherAlly) && !spell.PicksSeveral) return targets;
        if (!(_rng.NextDouble() < actor.Confused)) return targets;
        var anybody = duel.TeamA.Concat(duel.TeamB).Where(c => !c.IsDefeated && c.AsMinion is not { Arriving: true }).ToArray();
        return new[] { anybody[Math.Min((int)(_rng.NextDouble() * anybody.Length), anybody.Length - 1)] };
    }

    /// <summary>At the start of its turn a wizard's pact asks for its due. After its last turn the creature takes what it grew by.</summary>
    private static void AskPact(DuelState duel, Combatant actor, Action<DuelEvent>? onEvent)
    {
        if (actor.Pact is not { } pact) return;
        bool fed = pact.Ask();
        onEvent?.Invoke(new DuelEvent.PactTurned(actor, pact.Holder, pact.What, fed ? PactTurn.Fed : PactTurn.Grew, pact.Level, 0));
        if (pact.TurnsLeft > 0) return;
        int damage = pact.Damage;
        actor.EndPact();
        actor.TakeDamage(damage);
        onEvent?.Invoke(new DuelEvent.PactTurned(actor, pact.Holder, pact.What, PactTurn.Ended, pact.Level, damage));
        if (actor.IsDefeated) onEvent?.Invoke(new DuelEvent.Defeated(actor));
        BringBack(duel, onEvent);
    }

    /// <summary>Whoever has a guardian does not stay down.</summary>
    private static void BringBack(DuelState duel, Action<DuelEvent>? onEvent)
    {
        foreach (var c in duel.TeamA.Concat(duel.TeamB).Where(c => c.IsDefeated && c.Guardian > 0.0 && c.AsMinion is null).ToArray())
        {
            int health = (int)Math.Round(c.MaxHealth * c.Guardian, MidpointRounding.AwayFromZero);
            c.Guardian = 0.0;
            c.Heal(Math.Max(1, health));
            onEvent?.Invoke(new DuelEvent.Revived(c));
        }
    }

    /// <summary>What the cast did to its targets besides the numbers.</summary>
    private static void TellTargets(DuelState duel, CastResult result, Action<DuelEvent>? onEvent)
    {
        foreach (var news in duel.News) onEvent?.Invoke(news);
        duel.News.Clear();
        foreach (var t in result.Targets)
        {
            if (t.StunWasBlocked) onEvent?.Invoke(new DuelEvent.StunBlocked(t.Target));
            if (t.Target.AsMinion is not null) continue;       // a minion leaves instead
            // One cast can do both (a hit and a heal). The state it ended in says which came last.
            bool isDown = t.Target.IsDefeated;
            if (t.WasRevived && isDown) onEvent?.Invoke(new DuelEvent.Revived(t.Target));
            if (t.WasDefeated) onEvent?.Invoke(new DuelEvent.Defeated(t.Target));
            if (t.WasRevived && !isDown) onEvent?.Invoke(new DuelEvent.Revived(t.Target));
        }
        BringBack(duel, onEvent);
    }

    /// <summary>The card in the hand this action names, or null. A plain spell takes the first ordinary copy, then the
    /// first treasure copy.</summary>
    private static Card? FindInHand(CardPiles cards, DuelAction action)
    {
        var hand = cards.Hand;
        if (action.Card is { } named) return hand.Contains(named) ? named : null;
        return hand.Where(c => c.Spell.Id == action.Spell!.Id).OrderBy(c => c.IsTreasure).FirstOrDefault();
    }

    /// <summary>Builds the turn order from the starting side and format.</summary>
    private static IReadOnlyList<Combatant> BuildTurnOrder(DuelState duel, DuelFormat format, int startSide)
    {
        var start = startSide == 0 ? duel.TeamA : duel.TeamB;
        var other = startSide == 0 ? duel.TeamB : duel.TeamA;
        var order = new List<Combatant>(start.Count + other.Count);

        if (format == DuelFormat.PvPAlternating)
        {
            // A pet place goes with the place of its wizard, right after it (DuelState.OrderOf).
            int places = start.Concat(other).Max(c => DuelState.SlotOf(c.Place)) + 1;
            for (int i = 0; i < places; i++)
            {
                order.AddRange(start.Where(c => DuelState.SlotOf(c.Place) == i));
                order.AddRange(other.Where(c => DuelState.SlotOf(c.Place) == i));
            }
        }
        else // PvE: whole starting side in position order, then the whole other side.
        {
            order.AddRange(start);
            order.AddRange(other);
        }
        return order;
    }

    private void GeneratePip(DuelState duel, Combatant c, Action<DuelEvent>? onEvent)
    {
        bool power = RollPowerPip(c.PowerPipChance + c.AuraSum(Stat.PowerPip, c.SchoolId) + duel.GlobalSum(Stat.PowerPip, c.SchoolId));
        if (c.Pips.AddPip(power)) onEvent?.Invoke(new DuelEvent.PipGained(c, power));
    }

    /// <summary>The pip of a round, then the power stored with it: a point turns a power pip into one of the chosen school, as often as
    /// there are both, then three points turn a plain pip into a power pip. Then the pip conversion. Last the second pip of an aura that makes this one come double.</summary>
    private void NextPip(DuelState duel, Combatant c, Action<DuelEvent>? onEvent)
    {
        GeneratePip(duel, c, onEvent);
        NextShadow(duel, c, onEvent);
        StorePower(duel, c, onEvent);
        ConvertPip(c, onEvent);
        for (int more = c.MorePipsNow(); more > 0; more--) GeneratePip(duel, c, onEvent);
    }

    private static void StorePower(DuelState duel, Combatant c, Action<DuelEvent>? onEvent)
    {
        double more = duel.PowerPerRound(c);
        if (more <= 0.0) return;
        c.StoredPower = Math.Min(Combatant.MaxStoredPower, Math.Round(c.StoredPower + more, 6));
        for (; c.StoredPower >= 1.0 && c.Pips.PowerToSchool(c.PipSchool); c.StoredPower = Math.Round(c.StoredPower - 1.0, 6))
            onEvent?.Invoke(new DuelEvent.PipTurned(c, c.PipSchool));
        for (; c.StoredPower >= 3.0 && c.Pips.PlainToPower(); c.StoredPower = Math.Round(c.StoredPower - 3.0, 6))
            onEvent?.Invoke(new DuelEvent.PipTurned(c, null));
    }

    /// <summary>With seven pips and a plain one among them the pip conversion of its best school may turn a plain one into a power pip: one roll, none without a rating.</summary>
    private void ConvertPip(Combatant c, Action<DuelEvent>? onEvent)
    {
        if (c.Pips.Count < PipPool.MaxPips || c.Pips.PlainPips == 0 || PipPool.ConversionChance(c.BestPipConversion) is not (> 0.0 and var chance)) return;
        if (_rng.NextDouble() < chance && c.Pips.PlainToPower()) onEvent?.Invoke(new DuelEvent.PipTurned(c, null));
    }

    /// <summary>What a round adds to the shadow gauge, and a shadow pip for each 100. The official timing: in PvE the first one comes between
    /// turn 3 (about half the time) and turn 5, in PvP one turn later. It only runs for cards that need one, and not while there are two.
    /// The shadow ratings make it faster or slower (<see cref="DuelState.ShadowSpeed"/>).</summary>
    private void NextShadow(DuelState duel, Combatant c, Action<DuelEvent>? onEvent)
    {
        if (c.Cards is not { NeedsShadow: true } || c.Pips.ShadowPips >= PipPool.MaxShadowPips) return;
        var (least, most) = duel.Format == DuelFormat.PvPAlternating ? (4.0, 46.0) : (10.0, 57.0);
        double roll = _rng.NextDouble(), speed = duel.ShadowSpeed(c);
        c.ShadowGauge = Math.Round(speed == 1.0 ? c.ShadowGauge + least + roll * (most - least)        // to the last digit as without ratings
            : c.ShadowGauge + (least + roll * (most - least)) * speed, 6);
        if (c.ShadowGauge < 100.0) return;
        c.ShadowGauge = Math.Round(c.ShadowGauge - 100.0, 6);
        c.Pips.AddShadow();
        onEvent?.Invoke(new DuelEvent.ShadowPipGained(c));
    }

    /// <summary>Draws the hand back up to seven. Does nothing for a defeated wizard or one without cards.</summary>
    private void Refill(Combatant c, Action<DuelEvent>? onEvent)
    {
        if (c.IsDefeated || c.Cards is null) return;
        var drawn = c.Cards.Refill(_rng);
        if (drawn.Count > 0) onEvent?.Invoke(new DuelEvent.CardsDrawn(c, drawn));
    }

    /// <summary>Rolls whether a generated pip is a power pip: 0 ⇒ plain, ≥1 ⇒ power (neither rolls);
    /// a fractional chance consumes exactly one roll.</summary>
    private bool RollPowerPip(double chance)
    {
        if (chance <= 0.0) return false;
        if (chance >= 1.0) return true;
        return _rng.NextDouble() < chance;
    }

    /// <summary>Ticks one combatant's over-times on its own turn (W2): a DoT tick is an ORDINARY incoming
    /// hit of its school — it consumes EVERY different matching ward on the holder (identical ones wait),
    /// newest-first, and meets the holder's incoming aura and resist through the same pierce-ordered
    /// pipeline as a direct hit (aura → shields → resist), but takes no crit. A HoT tick is a flat heal.
    /// The per-tick BASE was baked at cast (range roll + outgoing charm + caster aura). The holder's
    /// incoming aura applying to each tick is INFERENCE (no source); wards/resist per tick is Fair [S9]/[S16].</summary>
    private static void TickOverTimes(DuelState duel, Combatant c, Action<DuelEvent>? onEvent)
    {
        foreach (var ot in c.OverTimes.ToArray())
        {
            if (ot.TicksRemaining <= 0) continue;
            if (ot.AtEnd && ot.TicksRemaining > 1) { ot.TicksRemaining--; continue; }
            if (ot.IsHeal)
            {
                int before = c.Health;
                double healing = ot.PerTick * TurnResolver.IncomingHealing(duel, c, ot.SchoolId) * c.MeetHeal();
                c.Heal((int)Math.Round(Math.Max(0.0, healing), MidpointRounding.AwayFromZero));
                onEvent?.Invoke(new DuelEvent.OverTimeTicked(c, c.Health - before, IsHeal: true) { Source = ot.Caster });
            }
            else
            {
                // Same path as a direct hit: all different matching wards (newest-first) + the holder's
                // current incoming aura + school resist, with the caster's pierce spent aura→shields→resist.
                double raw = c.Meet(ot.PerTick, ot.CasterPierce, ot.SchoolId, overTime: true);
                int damage = (int)Math.Round(Math.Max(0.0, raw), MidpointRounding.AwayFromZero);
                if (damage > 0 && duel.InTheWayOf(c) is var (guard, share))
                {
                    int other = (int)Math.Round(damage * share, MidpointRounding.AwayFromZero);
                    damage -= other;
                    guard.TakeDamage(other);
                    onEvent?.Invoke(new DuelEvent.OverTimeTicked(guard, other, IsHeal: false) { SchoolId = ot.SchoolId, Source = ot.Caster });
                    if (guard is { IsDefeated: true, AsMinion: null }) onEvent?.Invoke(new DuelEvent.Defeated(guard));
                }
                c.TakeDamage(damage);
                onEvent?.Invoke(new DuelEvent.OverTimeTicked(c, damage, IsHeal: false) { SchoolId = ot.SchoolId, Source = ot.Caster });
            }
            ot.TicksRemaining--;
            if (c.IsDefeated)   // stop ticking a combatant once it falls
            {
                if (c.AsMinion is null) onEvent?.Invoke(new DuelEvent.Defeated(c));
                else SettleMinions(duel, onEvent);
                break;
            }
        }
        c.PruneFinishedOverTimes();
        BringBack(duel, onEvent);
    }
}
