using System.Security.Cryptography;
using System.Text;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Goldens for <see cref="HardAiController"/> after P2-tune (user ruling 2026-12-17 "keep improving Hard").
/// Hard keeps the duelist's (Medium, <see cref="DuelistAiController"/>) lethal/minion/shape play and, tuned for win
/// rate, ALSO: eager-defends a low ally (restored, change (a)); finishes the weakest enemy (change (b)); and lays the
/// blades/shields Medium lays instead of over-passing (softened no-waste, change (c)). On top of Medium it adds an
/// enemy model so it shields the school it has SEEN the enemy cast (not a guess), heals before a predicted charged hit,
/// and runs a bounded reply check so it will not swing into a hit that would kill it.
///
/// Each behaviour test states, in its assertion comment, the move that would be picked WITHOUT the change (so the test
/// fails if the change is reverted); where Hard now matches Medium the Medium control shows the agreement.
/// </summary>
public class HardAiTests
{
    private const string Fire = "fire";
    private const string Ice = "ice";
    private const string Storm = "storm";

    // ---- builders (same shapes as the duelist tests) ---------------------------------------------

    private static Spell Atk(string id, int cost, int avg, TargetMode mode = TargetMode.SingleEnemy,
        string school = Fire, double acc = 1.0) =>
        new(id, id, school, cost, acc, mode, new SpellEffect[] { new DamageEffect(avg) });

    private static Spell Shield(string id, int cost, double pct, IReadOnlyList<string>? schools = null, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new ShieldEffect(pct, schools) });

    private static Spell HealSp(string id, int cost, int amount, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new HealEffect(amount) });

    private static Combatant Actor(int pips = 7, int powerPips = 0, string school = Fire, int maxHealth = 1000) =>
        new("Actor", school, maxHealth, startingPips: pips, startingPowerPips: powerPips);

    private static Combatant Foe(string name, int health = 1000, string school = Ice, int powerPips = 0) =>
        new(name, school, health, startingPowerPips: powerPips);

    // ---- drive the controllers -------------------------------------------------------------------

    private static DuelAction Medium(Combatant actor, Combatant[] enemies, params Spell[] cands)
    {
        var duel = new DuelState(new[] { actor }, enemies);
        return new DuelistAiController(cands).SelectAction(duel, actor);
    }

    private static DuelAction Hard(Combatant actor, Combatant[] enemies, Action<HardAiController>? teach, params Spell[] cands)
    {
        var duel = new DuelState(new[] { actor }, enemies);
        var ai = new HardAiController(cands);
        teach?.Invoke(ai);
        return ai.SelectAction(duel, actor);
    }

    /// <summary>Drives Hard seeded with a MEMORY (prior) of each enemy, no in-fight casts — the host's between-fight memory.</summary>
    private static DuelAction HardSeeded(Combatant actor, Combatant[] enemies, HabitPrior prior, params Spell[] cands)
    {
        var duel = new DuelState(new[] { actor }, enemies);
        var ai = new HardAiController(cands, enemies.ToDictionary(e => e, _ => prior));
        return ai.SelectAction(duel, actor);
    }

    /// <summary>Feeds the controller one cast it "saw": <paramref name="caster"/> landing <paramref name="spell"/> on
    /// <paramref name="target"/> for <paramref name="damage"/>.</summary>
    private static void Observe(HardAiController ai, Spell spell, Combatant caster, Combatant target, int damage) =>
        ai.Saw(new DuelEvent.SpellCast(null, new CastResult(CastOutcome.Resolved, spell, caster,
            new[] { new TurnResult(CastOutcome.Resolved, spell, caster, target, damage, 0, "") }, "")));

    private sealed class PassOnly : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private static void Hurt(Combatant victim, int amount)
    {
        var hitter = new Combatant("Hitter", "death", 100, startingPips: 7);
        var duel = new DuelState(new[] { victim }, new[] { hitter });
        var smite = new Spell("test.hurt", "hurt", "death", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DamageEffect(amount) });
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        { [victim] = new PassOnly(), [hitter] = new OneShot(DuelAction.Cast(smite, victim)) }, maxRounds: 1, startingTeam: 1);
    }

    private sealed class OneShot(DuelAction action) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => action;
    }

    // ---- 0. construction -------------------------------------------------------------------------

    [Fact]
    public void Null_candidates_throws() => Assert.Throws<ArgumentNullException>(() => new HardAiController(null!));

    [Fact]
    public void Hard_watches_but_the_duelist_and_greedy_do_not()
    {
        // The watcher seam only ever engages for Hard, so a Medium/Easy duel can never enter a Hard-only path.
        Assert.True(typeof(IDuelWatcher).IsAssignableFrom(typeof(HardAiController)));
        Assert.False(typeof(IDuelWatcher).IsAssignableFrom(typeof(DuelistAiController)));
        Assert.False(typeof(IDuelWatcher).IsAssignableFrom(typeof(GreedyAiController)));
    }

    // ---- (a) eager ally defend, restored (user ruling 2026-12-17 "team heals/shields back") ------

    [Fact]
    public void A_eager_defends_a_low_ally_like_Medium_even_vs_an_enemy_that_has_not_hit()
    {
        // Actor at 0.35 of its health (Medium's "in danger"), an empty enemy that has thrown nothing.
        var shield = Shield("fire.ice-ward", 1, 0.50, new[] { Ice });
        var bolt = Atk("fire.bolt", 4, 300);

        var hardActor = Actor(maxHealth: 1000);
        Hurt(hardActor, 650);
        var hard = Hard(hardActor, new[] { Foe("Empty", 1000, Ice, powerPips: 0) }, null, shield, bolt);
        // (a) restored: TryDefend shields the endangered ally. WITHOUT (a) Hard would press the attack ("fire.bolt"),
        // because against an empty enemy the look-ahead sees no hit to shield.
        Assert.Equal("fire.ice-ward", hard.Spell!.Id);

        var medActor = Actor(maxHealth: 1000);
        Hurt(medActor, 650);
        var medium = Medium(medActor, new[] { Foe("Empty", 1000, Ice, powerPips: 0) }, shield, bolt);
        Assert.Equal("fire.ice-ward", medium.Spell!.Id);        // the Medium defence Hard regained
    }

    // ---- (b) finish the weakest, not the most dangerous ------------------------------------------

    [Fact]
    public void B_finishes_the_weakest_enemy_like_Medium_not_the_most_dangerous()
    {
        var bolt = Atk("fire.bolt", 4, 300);
        Combatant Weak() => Foe("Weak", 400, Ice, powerPips: 0);        // low health
        Combatant Danger() => Foe("Danger", 1000, Storm, powerPips: 5); // the big threat

        var hard = Hard(Actor(pips: 5), new[] { Weak(), Danger() }, null, bolt);
        // (b): aim at the weakest to secure the kill. WITHOUT (b) Hard aimed at the most dangerous ("Danger").
        Assert.Equal("Weak", hard.Target!.Name);

        var medium = Medium(Actor(pips: 5), new[] { Weak(), Danger() }, bolt);
        Assert.Equal("Weak", medium.Target!.Name);                     // Medium agrees: lowest health
    }

    // ---- (c) softened no-waste: play a support card worth a turn rather than bank it --------------

    [Fact]
    public void C_plays_a_support_card_that_merely_ties_waiting_rather_than_passing()
    {
        // Only 1 pip: the bolt is unaffordable, so the single real option is a 1-pip shield whose value just ties
        // waiting. Softened no-waste plays it (Hard no longer banks a turn it could use); strict no-waste would Pass.
        var shield = Shield("fire.ice-ward", 1, 0.50, new[] { Ice });
        var bolt = Atk("fire.bolt", 4, 300);

        var hard = Hard(Actor(pips: 1, maxHealth: 1000), new[] { Foe("Foe", 1000, Ice, powerPips: 1) }, null, shield, bolt);
        // (c) softened: the shield ties waiting and is played. WITHOUT (c) a non-damaging card had to STRICTLY beat
        // waiting, so Hard would bank the pip and Pass (Spell == null).
        Assert.Equal("fire.ice-ward", hard.Spell!.Id);
    }

    // ---- (model) shields the school it SAW the enemy cast, not the enemy's own school ------------

    [Fact]
    public void Model_shields_the_school_it_saw_the_enemy_cast_while_Medium_guesses_the_own_school()
    {
        // Actor at FULL health (TryDefend does not fire), facing a loaded Fire wizard that has been throwing Ice.
        // A big hit is coming, so a shield is worth a turn; Hard shields what it SAW (Ice), Medium the own school (Fire).
        Spell IceShield() => Shield("fire.ice-ward", 2, 0.70, new[] { Ice });
        Spell FireShield() => Shield("fire.fire-ward", 2, 0.70, new[] { Fire });
        var bolt = Atk("fire.bolt", 4, 300);

        var hardActor = Actor(maxHealth: 500);
        var loaded = Foe("Pyro", 1000, Fire, powerPips: 7);
        var hard = Hard(hardActor, new[] { loaded },
            ai => Observe(ai, Atk("x.ice", 4, 400, school: Ice), loaded, hardActor, 400),
            IceShield(), FireShield(), bolt);
        Assert.Equal("fire.ice-ward", hard.Spell!.Id);          // shields the SEEN school: Ice

        var medium = Medium(Actor(maxHealth: 500), new[] { Foe("Pyro", 1000, Fire, powerPips: 7) }, IceShield(), FireShield(), bolt);
        Assert.Equal("fire.fire-ward", medium.Spell!.Id);       // (control) Medium guesses the enemy's OWN school: Fire
    }

    // ---- (model) heals BEFORE a predicted charged hit, not after ---------------------------------

    [Fact]
    public void Model_heals_before_a_loaded_enemys_charged_hit_while_Medium_attacks_until_it_is_hurt()
    {
        var heal = HealSp("fire.mend", 2, 400);
        var bolt = Atk("fire.bolt", 4, 300);

        var hardActor = Actor(maxHealth: 1000);
        Hurt(hardActor, 400);                                   // 600/1000 = 0.6: NOT "in danger" by Medium's rule
        var hard = Hard(hardActor, new[] { Foe("Loaded", 2000, Ice, powerPips: 5) }, null, heal, bolt);
        Assert.Equal("fire.mend", hard.Spell!.Id);              // foresees the charged hit and heals first

        var medActor = Actor(maxHealth: 1000);
        Hurt(medActor, 400);
        var medium = Medium(medActor, new[] { Foe("Loaded", 2000, Ice, powerPips: 5) }, heal, bolt);
        Assert.Equal("fire.bolt", medium.Spell!.Id);            // (control) not "in danger" yet, so Medium trades blows
    }

    // ---- (model) the reply check switches an attack to a shield once it has seen a huge hit ------

    [Fact]
    public void Model_reply_check_switches_an_attack_to_a_shield_once_it_has_seen_the_enemy_hit_huge()
    {
        var bolt = Atk("fire.bolt", 4, 400);
        var iceShield = Shield("fire.ice-ward", 2, 0.80, new[] { Ice });

        var naiveActor = SetTo(Actor(maxHealth: 1000), 500);
        var naiveEnemy = Foe("Bruiser", 600, Ice, powerPips: 2);
        var naive = Hard(naiveActor, new[] { naiveEnemy }, null, bolt, iceShield);
        Assert.Equal("fire.bolt", naive.Spell!.Id);             // nothing seen yet: a winnable race, it presses the attack

        var warnedActor = SetTo(Actor(maxHealth: 1000), 500);
        var warnedEnemy = Foe("Bruiser", 600, Ice, powerPips: 2);
        var warned = Hard(warnedActor, new[] { warnedEnemy },
            ai => Observe(ai, Atk("x.ice", 4, 900, school: Ice), warnedEnemy, warnedActor, 900),
            bolt, iceShield);
        Assert.Equal("fire.ice-ward", warned.Spell!.Id);        // reply check: the bolt is suicide, the shield survives
    }

    // ---- (memory, change d) a REMEMBERED hard-hitter makes Hard defend from turn one -------------

    [Fact]
    public void Memory_of_a_hard_hitter_makes_Hard_shield_from_turn_one_while_without_memory_it_attacks()
    {
        // Same scripted state as the reply-check test, but the "warning" comes from Hard's MEMORY of this foe (a prior),
        // not an in-fight cast: no casts have been seen this duel. The prior remembers the foe hitting ~225 per pip.
        var bolt = Atk("fire.bolt", 4, 400);
        var iceShield = Shield("fire.ice-ward", 2, 0.80, new[] { Ice });
        var bigHitter = new HabitPrior(new[] { Ice }, AvgPipsBeforeBigHit: 4.0, AvgDamagePerPip: 225.0);

        var naiveActor = SetTo(Actor(maxHealth: 1000), 500);
        var naive = Hard(naiveActor, new[] { Foe("Bruiser", 600, Ice, powerPips: 2) }, null, bolt, iceShield);
        Assert.Equal("fire.bolt", naive.Spell!.Id);             // no memory, nothing seen: a winnable race, it presses the attack

        var warnedActor = SetTo(Actor(maxHealth: 1000), 500);
        var warned = HardSeeded(warnedActor, new[] { Foe("Bruiser", 600, Ice, powerPips: 2) }, bigHitter, bolt, iceShield);
        // Change (d): the remembered per-pip raises the perceived threat from turn one, so the bolt reads as suicide and
        // Hard shields instead. WITHOUT the memory (control above) the identical state presses the attack.
        Assert.Equal("fire.ice-ward", warned.Spell!.Id);
    }

    private static Combatant SetTo(Combatant c, int health) { Hurt(c, c.Health - health); return c; }

    // ---- budget: every choice finishes inside a fixed line budget --------------------------------

    [Fact]
    public void Budget_every_choice_stays_within_a_fixed_line_count_in_a_wide_circle()
    {
        var spells = new List<Spell> { Atk("fire.bolt", 4, 300), Atk("fire.nova", 5, 200, TargetMode.AllEnemies),
            Shield("fire.ward", 2, 0.50, new[] { Ice }), HealSp("fire.mend", 2, 400) };

        // 4 allies vs 8 enemies, and the actor among them.
        var allies = Enumerable.Range(0, 4).Select(i => new Combatant($"A{i}", Fire, 1000, startingPips: 7)).ToArray();
        var enemies = Enumerable.Range(0, 8).Select(i => new Combatant($"E{i}", Ice, 1000, startingPowerPips: i % 4)).ToArray();
        var duel = new DuelState(allies, enemies);
        var ai = new HardAiController(spells);
        ai.SelectAction(duel, allies[0]);
        Assert.InRange(ai.LastChoiceWork, 1, 100_000);          // bounded node count, never a clock
    }

    [Fact]
    public void Budget_holds_while_driving_a_hard_wizard_in_a_real_4v8_split_duel()
    {
        Spell[] Kit() => new[] { Atk("fire.bolt", 4, 300), Atk("fire.nova", 5, 200, TargetMode.AllEnemies),
            Shield("fire.ward", 2, 0.50, new[] { Ice }), HealSp("fire.mend", 2, 400) };

        var hardAi = new HardAiController(Kit());
        var sideA = Enumerable.Range(0, 4)
            .Select(i => new Combatant($"a{i}", Fire, 5000, startingPips: 7, cards: new CardPiles(Kit(), Array.Empty<Spell>(), 50))).ToArray();
        var sideB = Enumerable.Range(0, 8)
            .Select(i => new Combatant($"b{i}", Ice, 5000, startingPowerPips: i % 4, cards: new CardPiles(Kit(), Array.Empty<Spell>(), 50))).ToArray();
        var duel = new DuelState(sideA, sideB) { SplitTeam = 1 };       // side B is two teams of four = an 8-place split

        var controllers = new Dictionary<Combatant, IDuelController> { [sideA[0]] = hardAi };
        foreach (var c in sideA.Skip(1).Concat(sideB)) controllers[c] = new PassOnly();
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, controllers, maxRounds: 3, format: DuelFormat.PvE, startingTeam: 0);

        Assert.InRange(hardAi.LastChoiceWork, 1, 100_000);             // the same fixed line budget holds in 4v8 (MEASURED)
    }

    // ---- determinism -----------------------------------------------------------------------------

    [Fact]
    public void Determinism_same_state_gives_the_same_choice_on_two_runs_and_two_watchers_agree()
    {
        Spell[] Kit() => new[] { Atk("fire.bolt", 4, 300), Shield("fire.ward", 2, 0.60, new[] { Ice }), HealSp("fire.mend", 2, 400) };

        DuelAction Once()
        {
            var actor = Actor(maxHealth: 1000);
            Hurt(actor, 500);
            return Hard(actor, new[] { Foe("F", 1500, Ice, powerPips: 4) }, null, Kit());
        }
        var a = Once();
        var b = Once();
        Assert.Equal(a.Spell!.Id, b.Spell!.Id);

        // Two Hard controllers in one duel reproduce identically across two runs (log hash).
        string Run()
        {
            var x = new Combatant("X", Fire, 1500, startingPips: 1, cards: new CardPiles(Kit(), Array.Empty<Spell>(), 50));
            var y = new Combatant("Y", Fire, 1500, startingPips: 1, cards: new CardPiles(Kit(), Array.Empty<Spell>(), 50));
            var duel = new DuelState(new[] { x }, new[] { y });
            var log = new StringBuilder();
            new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
            { [x] = new HardAiController(Kit()), [y] = new HardAiController(Kit()) },
                maxRounds: 40, format: DuelFormat.PvPAlternating, startingTeam: 0, onEvent: e => log.Append(e).Append('|'));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(log.ToString())));
        }
        Assert.Equal(Run(), Run());
    }
}
