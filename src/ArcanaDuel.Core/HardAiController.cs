namespace ArcanaDuel.Core;

/// <summary>
/// A stronger, deterministic opponent. It keeps the duelist's (<see cref="DuelistAiController"/>, Medium) lethal,
/// minion and shape play, but replaces Medium's eager, reactive defence with three things:
///
/// <para><b>1. No waste.</b> Every non-lethal card — shield, heal, blade, minion, shape — goes through the
/// look-ahead, and a card that does no damage must STRICTLY beat waiting (the planner's <c>noWaste</c>): Hard never
/// puts up a shield or a blade only to cycle a card. There is no eager "ally below 45% → shield/heal" rule.</para>
///
/// <para><b>2. An enemy model.</b> It watches the duel (<see cref="IDuelWatcher"/>) and builds an
/// <see cref="EnemyModel"/> of each foe from what it has SEEN — the schools they cast, how big their hits are. The
/// planner then fears and shields the school the enemy ACTUALLY uses, not a guess from the enemy's own school.</para>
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

        // Kill now if you can stays first. Then minions and shaping, exactly as Medium. There is no eager TryDefend:
        // every shield and heal goes through the no-waste look-ahead below instead.
        return TryLethal(duel, actor, options, enemies)
            ?? TryMinions(duel, actor, options)
            ?? TryShape(actor, options)
            ?? PlanHard(duel, actor, options, myTeam, enemies)
            ?? DuelAction.Pass;
    }

    /// <summary>The no-waste look-ahead, aimed at the MOST DANGEROUS enemy (Medium aims at the weakest), fearing the
    /// schools the enemies have actually cast, with a reply check over the best few first moves.</summary>
    private DuelAction? PlanHard(DuelState duel, Combatant actor, IReadOnlyList<DuelistOption> options,
        IReadOnlyList<Combatant> myTeam, IReadOnlyList<Combatant> enemies)
    {
        if (enemies.Count == 0) return null;
        var target = MostDangerous(enemies);
        var seen = SchoolsSeenAgainst(enemies);

        options = options.Where(o => o.Enemies < 2 || o.Enemies == enemies.Count)
            .Select(o => o.Seen(actor.Standing, o.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies ? target.Standing : actor.Standing))
            .OfType<DuelistOption>().ToList();

        var planner = new DuelistPlanner(actor, options, myTeam, enemies, target, duel.Global, duel.PowerPerRound(actor),
            noWaste: true, enemySchoolsSeen: seen);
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

    /// <summary>The enemy that threatens the actor most when nobody can be finished: the one with the most pips saved
    /// up (the biggest imminent hit). Strict '&gt;' keeps the lowest index on ties, so it is deterministic.</summary>
    private static Combatant MostDangerous(IReadOnlyList<Combatant> enemies)
    {
        var heeding = DuelState.Heeding(enemies);
        var worst = heeding[0];
        for (int i = 1; i < heeding.Count; i++)
            if (heeding[i].Pips.PayableValue(true) > worst.Pips.PayableValue(true)) worst = heeding[i];
        return worst;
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
}
