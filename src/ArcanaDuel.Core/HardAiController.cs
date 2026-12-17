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

    private readonly IReadOnlyDictionary<Combatant, HabitPrior>? _priors;
    private readonly Dictionary<Combatant, EnemyModel> _models = new();

    public HardAiController(IReadOnlyList<Spell> candidates, IReadOnlyDictionary<Combatant, HabitPrior>? priors = null)
        : base(candidates)
    {
        _priors = priors;
    }

    /// <summary>Search lines evaluated on the last choice (a bounded, machine-independent work count, never time).</summary>
    public long LastChoiceWork { get; private set; }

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

        var myTeam = duel.AlliesOf(actor).Where(c => c.AsMinion is null).ToArray();
        var enemies = EnemiesOf(duel, actor);
        var options = Options(actor).Where(o => duel.IsUsable(actor, o.Spell)).SelectMany(o => o.PerNumber(enemies.Count)).ToList();

        // Kill now if you can stays first. Then Medium's eager ally defend (ally <= 45% -> heal/shield), restored in
        // Hard (user ruling 2026-12-17 "team heals/shields back"): essential in team fights. Then minions, shaping,
        // and the no-waste look-ahead.
        return TryLethal(duel, actor, options, enemies)
            ?? TryDefend(actor, options, myTeam, enemies)
            ?? TryMinions(duel, actor, options)
            ?? TryShape(actor, options)
            ?? PlanHard(duel, actor, options, myTeam, enemies)
            ?? DuelAction.Pass;
    }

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
