namespace ArcanaDuel.Core;

/// <summary>
/// A stronger, deterministic opponent. It keeps the duelist's (<see cref="DuelistAiController"/>, Medium) lethal,
/// defend, minion and shape play, and adds:
///
/// <para><b>1. An enemy model.</b> It watches the duel (<see cref="IDuelWatcher"/>) and builds an
/// <see cref="EnemyModel"/> of each foe from what it has SEEN — the schools they cast, how big their hits are. The
/// planner then fears and shields the school the enemy ACTUALLY uses, not a guess from the enemy's own school.</para>
///
/// <para><b>2. The look-ahead considers heals, and plays the support cards Medium plays.</b> Hard's planner also
/// weighs a heal before a predicted hit (<c>noWaste</c> opens heals to the search), and — tuned for win rate (P2-tune,
/// user ruling 2026-12-17) — lays the same blades and shields Medium does rather than over-passing. It finishes the
/// weakest enemy, as Medium does.</para>
///
/// <para><b>3. A reply check.</b> For the best few first moves it plays out the enemy's PREDICTED reply (from the
/// model) and keeps the move that still stands — so it will not swing into a hit that kills it when a shield or heal
/// would survive. Fixed work: <see cref="ReplyK"/> candidates, never a clock.</para>
///
/// <para>It reads only what a player could see (section 6 visibility, as the duelist), rolls nothing and holds no
/// <see cref="IRandom"/>, so a duel is byte-identical whoever watches, and identical state gives an identical choice.</para>
/// </summary>
public sealed class HardAiController : DuelistAiController, IDuelWatcher
{
    /// <summary>How many top first-moves the reply check plays the enemy's predicted reply against.</summary>
    private const int ReplyK = 4;

    /// <summary>[P2-counters STEP 2] A predicted incoming hit counts as a big imminent one when it would knock out, or take at
    /// least this part of the max health of, the most endangered ally — a weakness is worth a turn only then.</summary>
    private const double BigHitFraction = 0.35;

    /// <summary>A standing enemy whose offensive charm (blade) stack is this deep is loading up: stripping it before it swings matters.</summary>
    private const int StackedBlades = 2;

    /// <summary>A standing shield mitigating at least this much is worth piercing or prisming past rather than hitting straight into.</summary>
    private const double MeaningfulShield = 0.40;

    private readonly IReadOnlyDictionary<Combatant, HabitPrior>? _priors;
    private readonly Dictionary<Combatant, EnemyModel> _models = new();

    public HardAiController(IReadOnlyList<Spell> candidates, IReadOnlyDictionary<Combatant, HabitPrior>? priors = null)
        : base(candidates)
    {
        _priors = priors;
    }

    /// <summary>Search lines evaluated on the last choice (a bounded, machine-independent work count, never time).</summary>
    public long LastChoiceWork { get; private set; }

    /// <summary>[P2-counters STEP 2] True when the last choice fired a gated counter override (<see cref="TryCounters"/>). Test-visible
    /// only; it decides nothing. A Hard with no counter card in its usable options can never set this, so such a Hard chooses exactly as
    /// before this step (parity).</summary>
    public bool LastCounterUsed { get; private set; }

    /// <summary>What this fight has shown of each enemy that cast at least once: its raw counts (priors aside), for the caller to add into
    /// a saved record after the duel. Read it once the duel is over (the engine has stopped feeding <see cref="Saw"/>). Pure read.</summary>
    public IReadOnlyDictionary<Combatant, HabitCounts> Learned() =>
        _models.Where(m => m.Value.CastsSeen > 0).ToDictionary(m => m.Key, m => m.Value.Counts());

    /// <summary>The next hit Hard expects from this enemy right now (its prior and what it has seen). Damage 0 = too little to say. For the
    /// player's "what Hard knows" view and for tests; it decides nothing.</summary>
    public PredictedHit Expects(Combatant enemy) => ModelOf(enemy).Predict(enemy);

    // --- watching ----------------------------------------------------------------------------------

    public void Saw(DuelEvent e)
    {
        if (e is DuelEvent.SpellCast { Result: { } result } && result.Caster is { } caster)
            ModelOf(caster).Observe(result);
    }

    private EnemyModel ModelOf(Combatant c)
    {
        if (!_models.TryGetValue(c, out var model))
            _models[c] = model = new EnemyModel(c.SchoolId, _priors?.GetValueOrDefault(c));
        return model;
    }

    // --- the decision ------------------------------------------------------------------------------

    private protected override DuelAction Choose(DuelState duel, Combatant actor)
    {
        ArgumentNullException.ThrowIfNull(duel);
        ArgumentNullException.ThrowIfNull(actor);
        LastChoiceWork = 0;
        LastCounterUsed = false;

        var myTeam = duel.AlliesOf(actor).Where(c => c.AsMinion is null).ToArray();
        var enemies = EnemiesOf(duel, actor);
        var options = Options(actor).Where(o => duel.IsUsable(actor, o.Spell)).SelectMany(o => o.PerNumber(enemies.Count)).ToList();

        // Kill now if you can stays first. Then Medium's eager ally defend (ally <= 45% -> heal/shield), restored in
        // Hard (user ruling 2026-12-17 "team heals/shields back"): essential in team fights. Then minions, shaping.
        // Then the Hard-only counter overrides (P2-counters STEP 2): each fires ONLY when a cheap gate says it changes the
        // outcome; otherwise it returns null and the generic no-waste look-ahead runs exactly as before.
        return TryLethal(duel, actor, options, enemies)
            ?? TryDefend(actor, options, myTeam, enemies)
            ?? TryMinions(duel, actor, options)
            ?? TryShape(actor, options)
            ?? TryCounters(duel, actor, options, myTeam, enemies)
            ?? PlanHard(duel, actor, options, myTeam, enemies)
            ?? DuelAction.Pass;
    }

    // --- P2-counters STEP 2: gated, Hard-only counter overrides ------------------------------------

    /// <summary>
    /// Three situational overrides that cast a COUNTER card only when a cheap, explicit gate says it changes the outcome; else null, so the
    /// generic plan runs unchanged (the user's "wastes a spell" bar). Reads only player-visible state (standing <see cref="Combatant.Effects"/> and
    /// the <see cref="EnemyModel"/> built from seen casts), rolls nothing, and adds no search nodes. When the usable options hold no counter card at
    /// all every branch is a no-op, so a no-kit Hard behaves exactly as before this step.
    /// <list type="number">
    /// <item><b>Weaken</b> the enemy whose predicted hit is a big imminent one (next turn, would knock out or take &gt;= <see cref="BigHitFraction"/> of the most endangered ally's bar).</item>
    /// <item><b>Strip</b> (steal, else dispel) a heeded enemy that has stacked &gt;= <see cref="StackedBlades"/> offensive charms, before it unloads.</item>
    /// <item><b>Bypass</b> a standing shield (&gt;= <see cref="MeaningfulShield"/>) on the attack target: prism it onto an unshielded school, else pierce it with a skewer.</item>
    /// </list>
    /// </summary>
    private DuelAction? TryCounters(DuelState duel, Combatant actor, IReadOnlyList<DuelistOption> options,
        IReadOnlyList<Combatant> myTeam, IReadOnlyList<Combatant> enemies)
    {
        if (enemies.Count == 0) return null;
        var usable = options.Where(o => actor.Pips.CanAfford(o.Spell)).ToList();
        return TryWeakenImminent(actor, usable, myTeam, enemies)
            ?? TryStripSetup(usable, enemies)
            ?? TryBypassShield(actor, usable, enemies);
    }

    /// <summary>Behaviour 1: cast a matching weakness on the enemy whose PREDICTED next hit would knock out or heavily hurt the most endangered
    /// ally. Gate: a model-backed hit (<see cref="PredictedHit.Damage"/> &gt; 0) due next turn, big against that ally, a weakness whose schools match
    /// the hit, and not already on that enemy. Otherwise null (no dangerous hit, or no matching/novel weakness = no waste).</summary>
    private DuelAction? TryWeakenImminent(Combatant actor, IReadOnlyList<DuelistOption> usable, IReadOnlyList<Combatant> myTeam, IReadOnlyList<Combatant> enemies)
    {
        var weaknesses = usable.Where(o => o.Spell.Mode == TargetMode.SingleEnemy && o.Spell.AllEffects.OfType<WeaknessEffect>().Any()).ToList();
        if (weaknesses.Count == 0) return null;
        var ally = myTeam.Where(c => !c.IsDefeated).OrderBy(c => c.Health).FirstOrDefault();
        if (ally is null) return null;

        foreach (var enemy in DuelState.Heeding(enemies)
                     .Where(e => _models.ContainsKey(e))
                     .Select(e => (Enemy: e, Hit: _models[e].Predict(e)))
                     .Where(x => x.Hit.Damage > 0 && x.Hit.Turn <= 1 && (x.Hit.Damage >= ally.Health || x.Hit.Damage >= BigHitFraction * ally.MaxHealth))
                     .OrderByDescending(x => x.Hit.Damage))
        {
            var weak = weaknesses
                .Where(o => Hits(o.Spell.AllEffects.OfType<WeaknessEffect>().SelectMany(w => w.Schools ?? Array.Empty<string>()).ToArray(),
                                 o.Spell.AllEffects.OfType<WeaknessEffect>().Any(w => w.Schools is null or { Count: 0 }), enemy.Hit.School)
                            && !Has(enemy.Enemy, o.Spell.Id, CombatantEffectKind.Weakness))
                .Cast<DuelistOption?>().FirstOrDefault();
            if (weak is { } w) { LastCounterUsed = true; return Cast(w, enemy.Enemy); }
        }
        return null;
    }

    /// <summary>Behaviour 2: steal (else dispel) the newest buff of a heeded enemy that has stacked up offensive charms. Gate: it holds at least
    /// <see cref="StackedBlades"/> blades (a removable, worth-taking setup) AND a steal or charm-dispel is in hand. No stacked buff = null (no waste).</summary>
    private DuelAction? TryStripSetup(IReadOnlyList<DuelistOption> usable, IReadOnlyList<Combatant> enemies)
    {
        var steal = usable.Where(o => o.Spell.AllEffects.OfType<StealEffect>().Any(s => s.What == Hanging.Charm)).Cast<DuelistOption?>().FirstOrDefault();
        var dispel = usable.Where(o => o.Spell.AllEffects.OfType<DispelEffect>().Any(d => d.Kind == DispelKind.Charm)).Cast<DuelistOption?>().FirstOrDefault();
        if (steal is null && dispel is null) return null;

        var target = DuelState.Heeding(enemies)
            .Where(e => e.Effects.Count(x => x.Kind == CombatantEffectKind.Blade) >= StackedBlades)
            .OrderByDescending(e => e.Effects.Count(x => x.Kind == CombatantEffectKind.Blade))     // stable: equal stacks keep turn order
            .FirstOrDefault();
        if (target is null) return null;

        LastCounterUsed = true;
        return Cast((steal ?? dispel)!.Value, target);
    }

    /// <summary>Behaviour 3: rather than hit straight into a standing shield on the attack target, set up to go past it. Gate: the target holds a
    /// shield of Hard's best-attack school mitigating at least <see cref="MeaningfulShield"/>. Prefer a prism that turns that school into one the
    /// target does NOT shield (a clean bypass); else a pierce "skewer" on self. No relevant shield, or no such counter, or it is already up = null.</summary>
    private DuelAction? TryBypassShield(Combatant actor, IReadOnlyList<DuelistOption> usable, IReadOnlyList<Combatant> enemies)
    {
        var target = Weakest(enemies);
        var attack = usable.Where(o => DuelistPlanner.RawDamage(o.Spell) > 0)
            .OrderByDescending(o => DuelistPlanner.RawDamage(o.Spell)).ThenBy(o => o.Spell.PipValue).ThenBy(o => o.Spell.Id, StringComparer.Ordinal)
            .Cast<DuelistOption?>().FirstOrDefault();
        if (attack is not { } atk) return null;
        string school = atk.Spell.AllEffects.OfType<DamageEffect>().Select(d => d.School ?? atk.Spell.SchoolId).FirstOrDefault() ?? atk.Spell.SchoolId;
        if (ShieldPct(target, school) < MeaningfulShield) return null;              // no meaningful shield in the way: nothing to bypass

        // Prism the shielded school onto one the target does not shield (full bypass next turn).
        var prism = usable
            .Where(o => o.Spell.Mode == TargetMode.SingleEnemy)
            .Where(o => o.Spell.AllEffects.OfType<PrismEffect>().Any(p => !p.IsCharm && Same(p.From, school) && ShieldPct(target, p.To) < MeaningfulShield))
            .Where(o => !Has(target, o.Spell.Id, CombatantEffectKind.Prism))
            .Cast<DuelistOption?>().FirstOrDefault();
        if (prism is { } pr) { LastCounterUsed = true; return Cast(pr, target); }

        // Else a pierce skewer on self, if the actor is not already holding one of that card.
        var skewer = usable
            .Where(o => o.Spell.Mode is TargetMode.SelfOrAlly or TargetMode.Self)
            .Where(o => o.Spell.AllEffects.OfType<CharmEffect>().Any(c => c.Stat == Stat.Pierce && Hits(c.Schools ?? Array.Empty<string>(), c.Schools is null or { Count: 0 }, school)))
            .Where(o => !Has(actor, o.Spell.Id, CombatantEffectKind.Charm))
            .Cast<DuelistOption?>().FirstOrDefault();
        if (skewer is { } sk) { LastCounterUsed = true; return Cast(sk, actor); }
        return null;
    }

    /// <summary>The mitigation (as a positive fraction) the next hit of this school on <paramref name="who"/> would meet from standing shields;
    /// 0 when none. Shields store a negative percent (<c>Ward.IsMitigating</c>), so the magnitude is negated back to positive here.</summary>
    private static double ShieldPct(Combatant who, string school) =>
        who.WardsFor(school).Where(w => w.Kind == CombatantEffectKind.Shield).Select(w => -w.Percent).DefaultIfEmpty(0.0).Max();

    /// <summary>Whether a charm/ward's school set (empty/<paramref name="universal"/> = any) covers <paramref name="school"/>.</summary>
    private static bool Hits(IReadOnlyList<string> schools, bool universal, string school) =>
        universal || schools.Count == 0 || schools.Any(s => Same(s, school));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether this exact card already sits on the wizard as this kind of effect (no restack / no re-cast).</summary>
    private static bool Has(Combatant c, string spellId, CombatantEffectKind kind) =>
        c.Effects.Any(e => e.SpellId == spellId && e.Kind == kind);

    /// <summary>The look-ahead, aimed at the weakest enemy (finish it first, as Medium does), fearing the schools the
    /// enemies have actually cast, with a reply check over the best few first moves.</summary>
    private DuelAction? PlanHard(DuelState duel, Combatant actor, IReadOnlyList<DuelistOption> options,
        IReadOnlyList<Combatant> myTeam, IReadOnlyList<Combatant> enemies)
    {
        if (enemies.Count == 0) return null;
        var target = Weakest(enemies);   // finish the weakest (P2-tune, user ruling 2026-12-17): beats spreading damage in teams
        var seen = SchoolsSeenAgainst(enemies);
        double enemyThreatPerPip = PriorThreatPerPip(enemies);

        options = options.Where(o => o.Enemies < 2 || o.Enemies == enemies.Count)
            .Select(o => o.Seen(actor.Standing, o.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies ? target.Standing : actor.Standing))
            .OfType<DuelistOption>().ToList();

        var planner = new DuelistPlanner(actor, options, myTeam, enemies, target, duel.Global, duel.PowerPerRound(actor),
            noWaste: true, enemySchoolsSeen: seen, enemyThreatPerPip: enemyThreatPerPip);
        var few = planner.BestFew(ReplyK);
        LastChoiceWork = planner.Nodes;
        if (few.Count == 0) return null;

        var best = ReplyChecked(actor, target, few);
        if (best.Enemies > 1) return Cast(best, enemies);
        return Cast(best, best.Spell.Mode switch
        {
            TargetMode.SingleEnemy => target,
            TargetMode.SelfOrAlly or TargetMode.Self => actor,
            _ => null,
        });
    }

    /// <summary>The planner's favourite, unless it would let the enemy's PREDICTED reply defeat the actor while a
    /// safer top candidate would survive it; then the surviving candidate, highest planner value first.</summary>
    private DuelistOption ReplyChecked(Combatant actor, Combatant target, IReadOnlyList<(DuelistOption Option, double Value)> few)
    {
        var best = few[0].Option;
        if (!_models.TryGetValue(target, out var model)) return best;
        var hit = model.Predict(target);
        if (hit.Damage <= 0) return best;                                   // too little seen: trust the planner
        if (SurvivesReply(actor, best, hit)) return best;                   // its pick already stands

        foreach (var (option, _) in few)                                    // in planner-value order
            if (SurvivesReply(actor, option, hit)) return option;
        return best;                                                        // nothing survives: keep the planner's pick
    }

    /// <summary>Whether the actor is still standing after this move and the enemy's one predicted hit: its own heal
    /// adds, its own shield of the predicted school softens the hit.</summary>
    private static bool SurvivesReply(Combatant actor, DuelistOption option, PredictedHit hit)
    {
        double hp = actor.Health;
        hp += option.Spell.AllEffects.Sum(e => e switch { HealEffect h => h.Amount, HotEffect o => o.Total, _ => 0 });
        double softens = option.Spell.AllEffects.OfType<ShieldEffect>()
            .Where(s => s.Schools is null || s.Schools.Count == 0 || s.Schools.Contains(hit.School))
            .Select(s => s.Percent).DefaultIfEmpty(0.0).Max();
        hp -= hit.Damage * (1.0 - softens);
        return hp > 0;
    }

    /// <summary>The schools the heeded enemies have actually been seen to hit with, in enemy order then each model's
    /// most-used-first order (deterministic). Empty = nothing seen, so the planner falls back to the enemies' own schools.</summary>
    private IReadOnlyList<string> SchoolsSeenAgainst(IReadOnlyList<Combatant> enemies)
    {
        var seen = new List<string>();
        foreach (var e in DuelState.Heeding(enemies))
            if (_models.TryGetValue(e, out var model) && model.CastsSeen > 0)
                foreach (string s in model.SchoolsSeen())
                    if (!seen.Contains(s)) seen.Add(s);
        return seen;
    }

    /// <summary>The biggest damage-per-pip Hard REMEMBERS any heeded enemy hitting for, from the seeded priors only (never
    /// in-fight learning, so a no-prior fight is unchanged). Lets the planner fear a known hard-hitter from turn one. 0 when
    /// Hard has no memory of any of them.</summary>
    private double PriorThreatPerPip(IReadOnlyList<Combatant> enemies)
    {
        if (_priors is null) return 0.0;
        double worst = 0.0;
        foreach (var e in DuelState.Heeding(enemies))
            if (_priors.TryGetValue(e, out var prior) && prior.AvgDamagePerPip > worst) worst = prior.AvgDamagePerPip;
        return worst;
    }
}
