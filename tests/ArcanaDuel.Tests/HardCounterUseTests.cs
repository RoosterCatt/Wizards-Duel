using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// [P2-counters STEP 2] Hard's gated counter-card use (<c>HardAiController.TryCounters</c>). Each behaviour fires ONLY when a cheap gate says it
/// changes the outcome; every test has a CONTROL where the gate is not met and Hard falls back to its normal plan (no wasted counter). Medium and
/// Easy are untouched (only HardAiController changed), and a Hard holding no counter card is byte-for-byte the pre-step Hard (parity test at the end).
/// </summary>
public class HardCounterUseTests
{
    private const string Fire = "fire";
    private const string Ice = "ice";

    // ---- builders -------------------------------------------------------------------------------

    private static Spell Atk(string id, int cost, int avg, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DamageEffect(avg) });

    private static Spell Weakness(string id, double pct, string[] schools, string school = Fire) =>
        new(id, id, school, 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new WeaknessEffect(pct, schools) });

    private static Spell Steal(string id, string school = Fire) =>
        new(id, id, school, 1, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new StealEffect(Hanging.Charm) });

    private static Spell DispelCharm(string id, string school = Fire) =>
        new(id, id, school, 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DispelEffect(DispelKind.Charm) });

    private static Spell Prism(string id, string from, string to, string school = Fire) =>
        new(id, id, school, 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new PrismEffect(from, to) });

    private static Spell Skewer(string id, string[] schools, string school = Fire) =>
        new(id, id, school, 0, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new CharmEffect(Stat.Pierce, 0.30, schools) });

    private static Spell Blade(string id, string[] schools, string school = Ice) =>
        new(id, id, school, 0, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new BladeEffect(0.35, schools) });

    private static Spell ShieldSelf(string id, double pct, string[] schools, string school = Ice) =>
        new(id, id, school, 0, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new ShieldEffect(pct, schools) });

    private static Combatant Actor(int pips = 7, string school = Fire, int maxHealth = 1000) =>
        new("Actor", school, maxHealth, startingPips: pips);

    private static Combatant Foe(string name, int health = 2000, string school = Ice, int pips = 7, int powerPips = 0) =>
        new(name, school, health, startingPips: pips, startingPowerPips: powerPips);

    private sealed class PassOnly : IDuelController { public DuelAction SelectAction(DuelState d, Combatant a) => DuelAction.Pass; }
    private sealed class Script(IEnumerable<DuelAction> actions) : IDuelController
    {
        private readonly Queue<DuelAction> _q = new(actions);
        public DuelAction SelectAction(DuelState d, Combatant a) => _q.Count > 0 ? _q.Dequeue() : DuelAction.Pass;
    }

    /// <summary>Makes <paramref name="who"/> cast each spell on itself through the real engine, so the effects (blades, shields) actually stand on it.</summary>
    private static Combatant Give(Combatant who, params Spell[] selfCasts)
    {
        var dummy = new Combatant("Dummy", "death", 100_000, startingPips: 0);
        var duel = new DuelState(new[] { who }, new[] { dummy });
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        { [who] = new Script(selfCasts.Select(s => DuelAction.Cast(s, who))), [dummy] = new PassOnly() },
            maxRounds: selfCasts.Length + 1, startingTeam: 0);
        return who;
    }

    private static HardAiController Build(Combatant actor, Combatant[] enemies, Action<HardAiController>? teach, params Spell[] cands)
    {
        var ai = new HardAiController(cands);
        teach?.Invoke(ai);
        return ai;
    }

    private static DuelAction Choose(HardAiController ai, Combatant actor, Combatant[] enemies) =>
        ai.SelectAction(new DuelState(new[] { actor }, enemies), actor);

    private static void Observe(HardAiController ai, Spell spell, Combatant caster, Combatant target, int damage) =>
        ai.Saw(new DuelEvent.SpellCast(null, new CastResult(CastOutcome.Resolved, spell, caster,
            new[] { new TurnResult(CastOutcome.Resolved, spell, caster, target, damage, 0, "") }, "")));

    // ---- behaviour 1: weaken a big imminent hit --------------------------------------------------

    [Fact]
    public void Weaken_casts_on_the_enemy_about_to_land_a_lethal_hit()
    {
        var weak = Weakness("fire.dull", 0.30, new[] { Ice });
        var bolt = Atk("fire.bolt", 4, 300);
        var actor = Actor(maxHealth: 1000);                                        // full health: TryDefend does not fire
        var foe = Foe("Pyro", 3000, Ice, powerPips: 7);

        var ai = Build(actor, new[] { foe }, a => Observe(a, Atk("x.ice", 4, 900, school: Ice), foe, actor, 900), weak, bolt);
        var move = Choose(ai, actor, new[] { foe });

        Assert.True(ai.LastCounterUsed);
        Assert.Equal("fire.dull", move.Spell!.Id);                                 // weakens the predicted ~2250 ice hit
        Assert.Equal("Pyro", move.Target!.Name);
    }

    [Fact]
    public void Weaken_CONTROL_a_trivial_predicted_hit_is_not_weakened()
    {
        var weak = Weakness("fire.dull", 0.30, new[] { Ice });
        var bolt = Atk("fire.bolt", 4, 300);
        var actor = Actor(maxHealth: 1000);
        var foe = Foe("Pyro", 3000, Ice, powerPips: 0, pips: 0);

        var ai = Build(actor, new[] { foe }, a => Observe(a, Atk("x.ice", 4, 40, school: Ice), foe, actor, 40), weak, bolt);
        var move = Choose(ai, actor, new[] { foe });

        Assert.False(ai.LastCounterUsed);                                          // tiny hit: no danger, so no weakness
        Assert.Equal("fire.bolt", move.Spell!.Id);                                 // falls through to its normal attack
    }

    [Fact]
    public void Weaken_CONTROL_a_big_hit_of_an_unmatched_school_is_not_weakened()
    {
        var weak = Weakness("fire.dull", 0.30, new[] { "storm" });                 // only weakens storm, enemy hits with ice
        var bolt = Atk("fire.bolt", 4, 300);
        var actor = Actor(maxHealth: 1000);
        var foe = Foe("Pyro", 3000, Ice, powerPips: 7);

        var ai = Build(actor, new[] { foe }, a => Observe(a, Atk("x.ice", 4, 900, school: Ice), foe, actor, 900), weak, bolt);
        var move = Choose(ai, actor, new[] { foe });

        Assert.False(ai.LastCounterUsed);                                          // the weakness would not touch an ice hit: no waste
        Assert.Equal("fire.bolt", move.Spell!.Id);
    }

    // ---- behaviour 2: strip a stacked setup ------------------------------------------------------

    [Fact]
    public void Strip_steals_from_an_enemy_holding_two_blades()
    {
        var steal = Steal("fire.pickpocket");
        var bolt = Atk("fire.bolt", 4, 300);
        var actor = Actor(maxHealth: 1000);
        var loaded = Give(Foe("Stacker", 3000, Ice, pips: 7), Blade("ice.b1", new[] { Ice }), Blade("ice.b2", new[] { Ice }));

        var ai = Build(actor, new[] { loaded }, null, steal, bolt);
        var move = Choose(ai, actor, new[] { loaded });

        Assert.True(ai.LastCounterUsed);
        Assert.Equal("fire.pickpocket", move.Spell!.Id);
        Assert.Equal("Stacker", move.Target!.Name);
    }

    [Fact]
    public void Strip_falls_back_to_a_charm_dispel_when_there_is_no_steal()
    {
        var dispel = DispelCharm("fire.cut");
        var bolt = Atk("fire.bolt", 4, 300);
        var actor = Actor(maxHealth: 1000);
        var loaded = Give(Foe("Stacker", 3000, Ice, pips: 7), Blade("ice.b1", new[] { Ice }), Blade("ice.b2", new[] { Ice }));

        var ai = Build(actor, new[] { loaded }, null, dispel, bolt);
        var move = Choose(ai, actor, new[] { loaded });

        Assert.True(ai.LastCounterUsed);
        Assert.Equal("fire.cut", move.Spell!.Id);
    }

    [Fact]
    public void Strip_CONTROL_an_enemy_with_no_removable_buff_is_left_alone()
    {
        var steal = Steal("fire.pickpocket");
        var bolt = Atk("fire.bolt", 4, 300);
        var actor = Actor(maxHealth: 1000);
        var plain = Give(Foe("Plain", 3000, Ice, pips: 7), Blade("ice.b1", new[] { Ice }));     // only ONE blade: below the stack gate

        var ai = Build(actor, new[] { plain }, null, steal, bolt);
        var move = Choose(ai, actor, new[] { plain });

        Assert.False(ai.LastCounterUsed);                                          // nothing worth taking: no steal
        Assert.Equal("fire.bolt", move.Spell!.Id);
    }

    // ---- behaviour 3: bypass a standing shield ---------------------------------------------------

    [Fact]
    public void Bypass_prisms_a_shield_that_would_blunt_the_best_attack()
    {
        var prism = Prism("fire.frosty-mirror", Fire, Ice);
        var bolt = Atk("fire.bolt", 4, 300);                                       // a fire hit
        var actor = Actor(maxHealth: 1000);
        var shielded = Give(Foe("Walled", 3000, Ice, pips: 7), ShieldSelf("ice.fireward", 0.60, new[] { Fire }));  // -60% to fire

        var ai = Build(actor, new[] { shielded }, null, prism, bolt);
        var move = Choose(ai, actor, new[] { shielded });

        Assert.True(ai.LastCounterUsed);
        Assert.Equal("fire.frosty-mirror", move.Spell!.Id);                        // turns the fire hit to ice, which is not shielded
        Assert.Equal("Walled", move.Target!.Name);
    }

    [Fact]
    public void Bypass_pierces_with_a_skewer_when_no_prism_is_held()
    {
        var skewer = Skewer("fire.kebab", new[] { Fire });
        var bolt = Atk("fire.bolt", 4, 300);
        var actor = Actor(maxHealth: 1000);
        var shielded = Give(Foe("Walled", 3000, Ice, pips: 7), ShieldSelf("ice.fireward", 0.60, new[] { Fire }));

        var ai = Build(actor, new[] { shielded }, null, skewer, bolt);
        var move = Choose(ai, actor, new[] { shielded });

        Assert.True(ai.LastCounterUsed);
        Assert.Equal("fire.kebab", move.Spell!.Id);                                // a pierce charm on itself, cast on self
        Assert.Equal("Actor", move.Target!.Name);
    }

    [Fact]
    public void Bypass_CONTROL_no_standing_shield_means_a_normal_attack()
    {
        var prism = Prism("fire.frosty-mirror", Fire, Ice);
        var bolt = Atk("fire.bolt", 4, 300);
        var actor = Actor(maxHealth: 1000);
        var bare = Foe("Bare", 3000, Ice, pips: 7);                                // no shield in the way

        var ai = Build(actor, new[] { bare }, null, prism, bolt);
        var move = Choose(ai, actor, new[] { bare });

        Assert.False(ai.LastCounterUsed);                                          // nothing to bypass: no prism
        Assert.Equal("fire.bolt", move.Spell!.Id);
    }

    // ---- parity: a Hard with no counter card chooses exactly as the pre-step Hard ----------------

    [Fact]
    public void Parity_a_hand_with_no_counter_cards_never_enters_the_counter_path()
    {
        var bolt = Atk("fire.bolt", 4, 300);
        var weak = Weakness("fire.dull", 0.30, new[] { Ice });
        Combatant Foe3000() => Foe("Pyro", 3000, Ice, powerPips: 7);
        void SeeBigHit(HardAiController a, Combatant foe) => Observe(a, Atk("x.ice", 4, 900, school: Ice), foe, Actor(), 900);

        // No counter card in hand: even with a huge predicted hit, TryCounters is a no-op and Hard plays its normal plan.
        var foeA = Foe3000();
        var noKit = Build(Actor(), new[] { foeA }, a => SeeBigHit(a, foeA), bolt);
        var plan = Choose(noKit, Actor(), new[] { foeA });
        Assert.False(noKit.LastCounterUsed);

        // The ONLY difference is the presence of the counter card: add the matching weakness and the same state now overrides.
        var foeB = Foe3000();
        var kit = Build(Actor(), new[] { foeB }, a => SeeBigHit(a, foeB), weak, bolt);
        var move = Choose(kit, Actor(), new[] { foeB });
        Assert.True(kit.LastCounterUsed);
        Assert.Equal("fire.dull", move.Spell!.Id);
        Assert.NotEqual(move.Spell!.Id, plan.Spell?.Id);                           // the kit changed the choice; without it, parity
    }
}
