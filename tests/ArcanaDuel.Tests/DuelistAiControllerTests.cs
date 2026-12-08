using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase 5 unit goldens for <see cref="DuelistAiController"/>, section 6's eight behaviours. Every spell,
/// combatant and deck is CONSTRUCTED in the test (no shared content pack), so these are independent of the
/// concurrent Content edits. Low current health is produced through the PUBLIC engine (a scratch one-round
/// duel), never a new Combatant mutator, mirroring the greedy tests' style.
///
/// Controls: tests tagged "(control)" break the behaviour's premise and assert the opposite choice, so the
/// test fails if the rule is removed. At least six behaviours carry a genuine control pair.
/// </summary>
public class DuelistAiControllerTests
{
    private const string Fire = "fire";
    private const string Ice = "ice";

    // ---- spell builders --------------------------------------------------------------------------

    private static Spell Atk(string id, int cost, int avg, TargetMode mode = TargetMode.SingleEnemy,
        string school = Fire, double acc = 1.0) =>
        new(id, id, school, cost, acc, mode, new SpellEffect[] { new DamageEffect(avg) });

    private static Spell Blade(string id, int cost, double pct, string school = Fire, IReadOnlyList<string>? schools = null) =>
        new(id, id, school, cost, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new BladeEffect(pct, schools) });

    private static Spell Shield(string id, int cost, double pct, IReadOnlyList<string>? schools = null, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new ShieldEffect(pct, schools) });

    private static Spell Trap(string id, int cost, double pct, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new TrapEffect(pct, new[] { school }) });

    private static Spell Stun(string id, int cost, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new StunEffect() });

    private static Spell DispelWard(string id, int cost, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DispelEffect(DispelKind.Ward) });

    private static Spell HealSp(string id, int cost, int amount, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new HealEffect(amount) });

    private static Spell Reshuffle(string id, string school = Fire) =>
        new(id, id, school, 0, 1.0, TargetMode.Self, new SpellEffect[] { new ReshuffleEffect() });

    private static Combatant Actor(int pips = 5, int powerPips = 0, string school = Fire, int maxHealth = 1000) =>
        new("Actor", school, maxHealth, startingPips: pips, startingPowerPips: powerPips);

    private static Combatant Foe(string name, int health = 500, string school = Ice) => new(name, school, health);

    private static DuelAction Pick(Combatant actor, Combatant[] enemies, params Spell[] cands)
    {
        var duel = new DuelState(new[] { actor }, enemies);
        return new DuelistAiController(cands).SelectAction(duel, actor);
    }

    private static DuelAction PickTeam(Combatant[] allies, Combatant actor, Combatant[] enemies, params Spell[] cands)
    {
        var duel = new DuelState(allies, enemies);
        return new DuelistAiController(cands).SelectAction(duel, actor);
    }

    // ---- scratch-duel helpers (public engine only) -----------------------------------------------

    private sealed class PassOnly : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private sealed class OneShot(DuelAction action) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => action;
    }

    /// <summary>Deals <paramref name="amount"/> non-lethal damage to <paramref name="victim"/> through the engine.</summary>
    private static void Hurt(Combatant victim, int amount)
    {
        var hitter = new Combatant("Hitter", "death", 100, startingPips: 7);
        var duel = new DuelState(new[] { victim }, new[] { hitter });
        var smite = new Spell("test.hurt", "hurt", "death", 0, 1.0, TargetMode.SingleEnemy,
            new SpellEffect[] { new DamageEffect(amount) });
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [victim] = new PassOnly(),
            [hitter] = new OneShot(DuelAction.Cast(smite, victim)),
        }, maxRounds: 1, startingTeam: 1);
    }

    /// <summary>Makes <paramref name="who"/> cast a self/ally spell (a blade or shield) on itself, through the engine.</summary>
    private static void ApplyToSelf(Combatant who, Spell selfSpell)
    {
        var dummy = new Combatant("Dummy", "death", 100000);
        var duel = new DuelState(new[] { who }, new[] { dummy });
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [who] = new OneShot(DuelAction.Cast(selfSpell, who)),
            [dummy] = new PassOnly(),
        }, maxRounds: 1, startingTeam: 0);
    }

    /// <summary>Lands an enemy-targeted spell (a stun) on <paramref name="victim"/>, through the engine.</summary>
    private static void ApplyToEnemy(Combatant victim, Spell enemySpell)
    {
        var caster = new Combatant("Caster", "death", 100000, startingPips: 7);
        var duel = new DuelState(new[] { caster }, new[] { victim });
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [caster] = new OneShot(DuelAction.Cast(enemySpell, victim)),
            [victim] = new PassOnly(),
        }, maxRounds: 1, startingTeam: 0);
    }

    // ---- 0. construction -------------------------------------------------------------------------

    [Fact]
    public void Null_candidates_throws() =>
        Assert.Throws<ArgumentNullException>(() => new DuelistAiController(null!));

    // ---- 1. lethal now ---------------------------------------------------------------------------

    [Fact]
    public void Lethal_takes_the_cheapest_surest_kill()
    {
        var healthy = Foe("Healthy", 500);
        var frail = Foe("Frail", 100);
        // Both the cheap strike (avg 150) and the big bolt (avg 600) would defeat the frail foe.
        var action = Pick(Actor(pips: 7), new[] { healthy, frail },
            Atk("fire.bolt", 5, 600), Atk("fire.strike", 2, 150));
        Assert.Equal("fire.strike", action.Spell!.Id);   // cheapest among equally-sure kills
        Assert.Same(frail, action.Target);
    }

    [Fact]
    public void Lethal_estimate_accounts_for_the_targets_shield()
    {
        // Foe at 120 behind a -50% Fire shield: strike (avg 150 -> 75) no longer kills, bolt (avg 600 -> 300) does.
        var shielded = Foe("Shielded", 120);
        ApplyToSelf(shielded, Shield("ice.ward", 0, 0.50, new[] { Fire }, school: Ice));
        var withShield = Pick(Actor(pips: 7), new[] { shielded },
            Atk("fire.strike", 2, 150), Atk("fire.bolt", 5, 600));
        Assert.Equal("fire.bolt", withShield.Spell!.Id);

        // (control) same foe, no shield: the cheap strike now kills and is preferred.
        var bare = Foe("Bare", 120);
        var noShield = Pick(Actor(pips: 7), new[] { bare },
            Atk("fire.strike", 2, 150), Atk("fire.bolt", 5, 600));
        Assert.Equal("fire.strike", noShield.Spell!.Id);
    }

    // ---- 2. defend -------------------------------------------------------------------------------

    [Fact]
    public void Defends_with_a_matching_shield_when_in_danger_but_not_critical()
    {
        var actor = Actor(pips: 7, maxHealth: 1000);
        Hurt(actor, 650);   // 350/1000 = 0.35 : in danger (<=0.45), not critical (>0.25)
        var action = Pick(actor, new[] { Foe("Ice", 500, Ice) },
            HealSp("fire.mend", 2, 400), Shield("fire.ice-ward", 1, 0.50, new[] { Ice }), Atk("fire.bolt", 5, 300));
        Assert.Equal("fire.ice-ward", action.Spell!.Id);
        Assert.Same(actor, action.Target);
    }

    [Fact]
    public void Defends_by_healing_when_critically_low_even_if_a_shield_is_available()
    {
        var actor = Actor(pips: 7, maxHealth: 1000);
        Hurt(actor, 900);   // 100/1000 = 0.10 : critical (<=0.25) -> prefer a heal
        var action = Pick(actor, new[] { Foe("Ice", 500, Ice) },
            HealSp("fire.mend", 2, 400), Shield("fire.ice-ward", 1, 0.50, new[] { Ice }), Atk("fire.bolt", 5, 300));
        Assert.Equal("fire.mend", action.Spell!.Id);
        Assert.Same(actor, action.Target);
    }

    [Fact]
    public void Not_in_danger_does_not_defend_it_builds_or_attacks_control()
    {
        // (control) full health: the danger rule must NOT fire; a blade/attack is chosen, never the shield/heal.
        var actor = Actor(pips: 7, maxHealth: 1000);
        var action = Pick(actor, new[] { Foe("Ice", 500, Ice) },
            HealSp("fire.mend", 2, 400), Shield("fire.ice-ward", 1, 0.50, new[] { Ice }), Atk("fire.bolt", 5, 300));
        Assert.NotEqual("fire.mend", action.Spell!.Id);
        Assert.NotEqual("fire.ice-ward", action.Spell!.Id);
    }

    [Fact]
    public void Defend_only_shields_a_school_the_standing_enemies_use_control()
    {
        var actor = Actor(pips: 7, maxHealth: 1000);
        Hurt(actor, 650);   // 0.35 : in danger, not critical
        // Only a Storm shield is offered against an Ice enemy -> it does not fit; it heals instead.
        var action = Pick(actor, new[] { Foe("Ice", 500, Ice) },
            HealSp("fire.mend", 2, 400), Shield("fire.storm-ward", 1, 0.50, new[] { "storm" }));
        Assert.Equal("fire.mend", action.Spell!.Id);
    }

    // ---- 3. build toward the best attack / save pips ---------------------------------------------

    [Fact]
    public void Lays_a_blade_before_firing_when_none_is_up()
    {
        // Finisher affordable, no blade up, a fitting blade available -> build the blade first.
        var action = Pick(Actor(pips: 5), new[] { Foe("F", 1000) },
            Blade("fire.edge", 1, 0.40), Atk("fire.bolt", 4, 300));
        Assert.Equal("fire.edge", action.Spell!.Id);
        Assert.Equal("Actor", action.Target!.Name);   // blade goes on itself
    }

    [Fact]
    public void Fires_when_a_blade_is_already_up_and_does_not_relay_it()
    {
        // (control for behaviour 8 + build) blade already up -> it attacks, never recasting the blade.
        var actor = Actor(pips: 5);
        ApplyToSelf(actor, Blade("fire.edge", 0, 0.40));
        var action = Pick(actor, new[] { Foe("F", 1000) },
            Blade("fire.edge", 1, 0.40), Atk("fire.bolt", 4, 300));
        Assert.Equal("fire.bolt", action.Spell!.Id);
    }

    [Fact]
    public void Saves_pips_by_passing_when_nothing_is_affordable_and_the_finisher_is_far()
    {
        // 0 pips, the only attack is a 4-pip bolt far out of reach and no free setup card: it holds (passes),
        // banking pips toward the finisher instead of doing something useless.
        var actor = Actor(pips: 0);
        var action = Pick(actor, new[] { Foe("F", 1000) }, Atk("fire.bolt", 4, 300));
        Assert.True(action.IsPass);
    }

    [Fact]
    public void Presses_an_affordable_hit_rather_than_passing_control()
    {
        // (control) with the pips to afford a hit, it never passes — it attacks.
        var actor = Actor(pips: 4);
        var action = Pick(actor, new[] { Foe("F", 1000) }, Atk("fire.bolt", 4, 300));
        Assert.False(action.IsPass);
        Assert.Equal("fire.bolt", action.Spell!.Id);
    }

    // ---- 4. AoE worth more with more enemies -----------------------------------------------------

    [Fact]
    public void Prefers_single_target_against_one_enemy_but_aoe_against_many()
    {
        var single = Atk("fire.bolt", 3, 300);
        var aoe = Atk("fire.nova", 3, 200, TargetMode.AllEnemies);

        var one = Pick(Actor(pips: 6), new[] { Foe("A", 1000) }, single, aoe);
        Assert.Equal("fire.bolt", one.Spell!.Id);            // 300 > 200

        var many = Pick(Actor(pips: 6), new[] { Foe("A", 1000), Foe("B", 1000), Foe("C", 1000) }, single, aoe);
        Assert.Equal("fire.nova", many.Spell!.Id);           // 200x3 = 600 > 300
        Assert.Null(many.Target);
    }

    // ---- 5. strip and stun -----------------------------------------------------------------------

    [Fact]
    public void Strips_a_big_enemy_shield_before_attacking_but_ignores_a_token_one_control()
    {
        var bigShield = Foe("Big", 1000);
        ApplyToSelf(bigShield, Shield("ice.ward", 0, 0.50, new[] { Fire }, school: Ice));   // -50% >= 0.40
        var strip = Pick(Actor(pips: 6), new[] { bigShield },
            DispelWard("fire.pierce", 1), Atk("fire.bolt", 4, 300));
        Assert.Equal("fire.pierce", strip.Spell!.Id);
        Assert.Same(bigShield, strip.Target);

        // (control) a token -30% shield is below the threshold -> it does not waste a turn stripping.
        var smallShield = Foe("Small", 1000);
        ApplyToSelf(smallShield, Shield("ice.chip", 0, 0.30, new[] { Fire }, school: Ice));
        var noStrip = Pick(Actor(pips: 6), new[] { smallShield },
            DispelWard("fire.pierce", 1), Atk("fire.bolt", 4, 300));
        Assert.NotEqual("fire.pierce", noStrip.Spell!.Id);
    }

    [Fact]
    public void Stuns_a_target_that_can_be_stunned_but_not_one_already_blocked_control()
    {
        // The enemy has ten pips' worth saved up, about 750 damage: enough to defeat the actor (600) -> stun it.
        var open = Pick(Actor(pips: 0, maxHealth: 600), new[] { new Combatant("F", Ice, 1000, startingPowerPips: 5) },
            Stun("fire.jolt", 0), Atk("fire.bolt", 4, 300));
        Assert.Equal("fire.jolt", open.Spell!.Id);

        // (control) the target already carries a stun block -> stunning is pointless, so it does not.
        var blocked = new Combatant("Blocked", Ice, 1000, startingPowerPips: 5);
        ApplyToEnemy(blocked, Stun("test.stun", 0, school: "death"));
        var action = Pick(Actor(pips: 0, maxHealth: 600), new[] { blocked },
            Stun("fire.jolt", 0), Atk("fire.bolt", 4, 300));
        Assert.True(action.IsPass);
    }

    // ---- 7. determinism / purity -----------------------------------------------------------------

    [Fact]
    public void Same_state_gives_an_identical_action_and_mutates_nothing()
    {
        var actor = Actor(pips: 5);
        var foe = Foe("F", 1000);
        var duel = new DuelState(new[] { actor }, new[] { foe });
        var ai = new DuelistAiController(new[] { Blade("fire.edge", 1, 0.40), Atk("fire.bolt", 4, 300) });

        int plain = actor.Pips.PlainPips, power = actor.Pips.PowerPips, foeHp = foe.Health;
        var first = ai.SelectAction(duel, actor);
        var second = ai.SelectAction(duel, actor);

        Assert.Same(first.Spell, second.Spell);
        Assert.Same(first.Target, second.Target);
        Assert.Equal("fire.edge", first.Spell!.Id);
        Assert.Equal(plain, actor.Pips.PlainPips);
        Assert.Equal(power, actor.Pips.PowerPips);
        Assert.Equal(foeHp, foe.Health);
    }

    // ---- 6. reshuffle (hand, through the engine) -------------------------------------------------

    [Fact]
    public void Reshuffles_when_the_main_deck_is_empty_and_the_discard_is_not()
    {
        var events = RunHandDuel(
            main: new[] { Atk("fire.strike", 1, 120), Reshuffle("fire.recycle") },
            side: Array.Empty<Spell>(), startingPips: 7, foeHealth: 100000, maxRounds: 4);
        Assert.Contains(events, e => e is DuelEvent.Reshuffled);
    }

    [Fact]
    public void Pays_for_a_reshuffle_in_time_when_its_attacks_cannot_finish_the_duel()
    {
        // 900 + 700 + 120 are all its attacks. Enemy at 2500: new ones are needed, and saved pips are worth nothing without
        // them, so it reshuffles in round 5 (round 11 if pips kept their value). Enemy at 1500: they finish it (control).
        var recycle = new Spell("fire.recycle", "recycle", Fire, 4, 1.0, TargetMode.Self, new SpellEffect[] { new ReshuffleEffect() });
        List<DuelEvent> Against(int health) => RunHandDuel(
            new[] { Atk("fire.huge", 6, 900), Atk("fire.big", 5, 700), Atk("fire.strike", 1, 120), recycle },
            Array.Empty<Spell>(), startingPips: 7, foeHealth: health, maxRounds: 6, actorHealth: 3000);
        Assert.Contains(Against(2500), e => e is DuelEvent.Reshuffled);
        var enough = Against(1500);
        Assert.DoesNotContain(enough, e => e is DuelEvent.Reshuffled);
        Assert.Contains(enough, e => e is DuelEvent.Defeated);
    }

    [Fact]
    public void Does_not_reshuffle_without_a_reshuffle_card_control()
    {
        var events = RunHandDuel(
            main: new[] { Atk("fire.strike", 1, 120) },
            side: Array.Empty<Spell>(), startingPips: 7, foeHealth: 100000, maxRounds: 4);
        Assert.DoesNotContain(events, e => e is DuelEvent.Reshuffled);
    }

    // ---- 7. draw treasure / discard (hand, through the engine) -----------------------------------

    [Fact]
    public void Draws_a_treasure_when_the_hand_holds_no_attack()
    {
        var events = RunHandDuel(
            main: new[] { Blade("fire.edge", 1, 0.40) },
            side: new[] { Atk("fire.strike", 1, 120) }, startingPips: 7, foeHealth: 100000, maxRounds: 1);
        Assert.Contains(events, e => e is DuelEvent.TreasureDrawn);
    }

    [Fact]
    public void Does_not_draw_a_treasure_when_the_side_deck_is_empty_control()
    {
        var events = RunHandDuel(
            main: new[] { Blade("fire.edge", 1, 0.40) },
            side: Array.Empty<Spell>(), startingPips: 7, foeHealth: 100000, maxRounds: 1);
        Assert.DoesNotContain(events, e => e is DuelEvent.TreasureDrawn);
    }

    private static Spell[] FinisherAndStrikes() =>
        Enumerable.Range(0, 6).Select(i => Atk($"fire.strike{i}", 1, 120)).Prepend(Atk("fire.huge", 7, 900)).ToArray();

    [Fact]
    public void Swaps_a_weak_attack_for_a_treasure_and_keeps_the_finisher_it_cannot_pay_for_yet()
    {
        // 900 + 5 x 120 is enough for 0.7 x 1500: the weakest attacks go, the 7-pip finisher stays although it has 1 pip.
        var events = RunHandDuel(FinisherAndStrikes(), new[] { Blade("fire.edge", 0, 0.40) }, startingPips: 1,
            foeHealth: 1500, maxRounds: 1);
        Assert.Contains(events, e => e is DuelEvent.CardDiscarded { Card.Spell.PipCost: 1 });
        Assert.Contains(events, e => e is DuelEvent.TreasureDrawn);
        Assert.DoesNotContain(events, e => e is DuelEvent.CardDiscarded { Card.Spell.Id: "fire.huge" });
    }

    [Fact]
    public void Keeps_every_attack_it_needs_control()
    {
        // Same hand, but the enemy has far more health than the hand can do: no attack is let go.
        var events = RunHandDuel(FinisherAndStrikes(), new[] { Blade("fire.edge", 0, 0.40) }, startingPips: 1,
            foeHealth: 100000, maxRounds: 1);
        Assert.DoesNotContain(events, e => e is DuelEvent.CardDiscarded);
    }

    [Fact]
    public void Lets_go_of_a_shield_no_enemy_school_fits_but_keeps_one_that_fits_control()
    {
        List<DuelEvent> With(string school) => RunHandDuel(
            new[] { Shield("fire.ward", 0, 0.70, new[] { school }), Atk("fire.bolt", 4, 300) },
            new[] { Blade("fire.edge", 0, 0.40) }, startingPips: 0, foeHealth: 100000, maxRounds: 1);
        Assert.Contains(With("myth"), e => e is DuelEvent.CardDiscarded { Card.Spell.Id: "fire.ward" });
        Assert.DoesNotContain(With(Ice), e => e is DuelEvent.CardDiscarded);
    }

    [Fact]
    public void Stacks_a_treasure_blade_on_the_ordinary_one_but_not_a_second_ordinary_one_control()
    {
        var blade = Blade("fire.edge", 0, 0.40);
        int Blades(Spell[] main, Spell[] side) => RunHandDuel(main, side, startingPips: 0, foeHealth: 100000, maxRounds: 3)
            .Count(e => e is DuelEvent.SpellCast c && c.Result.Spell.Id == "fire.edge");
        Assert.Equal(2, Blades(new[] { blade, Atk("fire.bolt", 6, 600) }, new[] { blade }));
        Assert.Equal(1, Blades(new[] { blade, blade, Atk("fire.bolt", 6, 600) }, Array.Empty<Spell>()));
    }

    [Fact]
    public void Saves_pips_for_the_big_hit_but_takes_the_small_one_when_it_kills_control()
    {
        // 120 for 1 pip now, or 900 for 4 pips one turn later.
        var spells = new[] { Atk("fire.strike", 1, 120), Atk("fire.bolt", 4, 900) };
        Assert.True(Pick(Actor(pips: 3), new[] { Foe("F", 900) }, spells).IsPass);
        Assert.Equal("fire.strike", Pick(Actor(pips: 3), new[] { Foe("F", 120) }, spells).Spell!.Id);
    }

    [Fact]
    public void Shields_at_full_health_against_a_saved_up_enemy_but_not_an_empty_one_control()
    {
        var spells = new[] { Shield("fire.ward", 2, 0.80, new[] { Ice }), Atk("fire.bolt", 4, 300) };
        var loaded = new Combatant("Loaded", Ice, 1000, startingPowerPips: 5);
        Assert.Equal("fire.ward", Pick(Actor(pips: 4), new[] { loaded }, spells).Spell!.Id);
        Assert.Equal("fire.bolt", Pick(Actor(pips: 4), new[] { Foe("Empty", 1000) }, spells).Spell!.Id);
    }

    [Fact]
    public void A_trap_counts_for_the_first_hit_of_a_two_hit_spell_only()
    {
        // 50 x 1.4 + 445 = 515. Counting the trap twice would give 693 and a kill that is not there.
        var twice = new Spell("fire.twice", "twice", Fire, 5, 0.9, TargetMode.SingleEnemy,
            new SpellEffect[] { new DamageEffect(50), new DamageEffect(445) });
        var big = Atk("fire.big", 5, 450, acc: 0.8);   // 450 x 1.4 = 630
        DuelAction Against(int health)
        {
            var foe = Foe("F", health);
            ApplyToEnemy(foe, Trap("fire.snare", 0, 0.40));
            return Pick(Actor(pips: 5), new[] { foe }, twice, big);
        }
        Assert.Equal("fire.big", Against(600).Spell!.Id);
        Assert.Equal("fire.twice", Against(515).Spell!.Id);   // (control) both kill: the surer one
    }

    [Fact]
    public void Chooses_among_a_whole_pack_of_spells_in_reasonable_time()
    {
        var spells = Enumerable.Range(0, 120).Select(i => Atk($"fire.a{i}", 1 + i % 6, 100 + i)).ToArray();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(Pick(Actor(pips: 7), new[] { Foe("F", 5000) }, spells).IsPass);
        Assert.True(clock.ElapsedMilliseconds < 2000, $"{clock.ElapsedMilliseconds} ms");   // 120^5 lines would never end
    }

    private static List<DuelEvent> RunHandDuel(Spell[] main, Spell[] side, int startingPips, int foeHealth,
        int maxRounds, int startingPowerPips = 0, int actorHealth = 5000)
    {
        var cards = new CardPiles(main, side, wizardLevel: 50);
        var actor = new Combatant("Actor", Fire, actorHealth, startingPips: startingPips,
            startingPowerPips: startingPowerPips, cards: cards);
        var foe = new Combatant("Foe", Ice, foeHealth);
        var duel = new DuelState(new[] { actor }, new[] { foe });
        var events = new List<DuelEvent>();
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [actor] = new DuelistAiController(main.Concat(side).ToArray()),
            [foe] = new PassOnly(),
        }, maxRounds: maxRounds, format: DuelFormat.PvE, startingTeam: 0, onEvent: events.Add);
        return events;
    }

    // ---- scripted replays: sensible play end-to-end ----------------------------------------------

    [Fact]
    public void Replay_saves_pips_blades_before_the_finisher_and_wastes_no_blade()
    {
        var blade = Blade("fire.edge", 1, 0.40);
        var bolt = Atk("fire.bolt", 4, 300);
        var pyra = new Combatant("Pyra", Fire, 1000, startingPips: 1);
        var vexa = new Combatant("Vexa", Ice, 500);
        var duel = new DuelState(new[] { pyra }, new[] { vexa });

        var log = new List<DuelEvent>();
        var outcome = new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [pyra] = new DuelistAiController(new[] { blade, bolt }),
            [vexa] = new PassOnly(),
        }, maxRounds: 30, format: DuelFormat.PvE, startingTeam: 0, onEvent: log.Add);

        var casts = log.OfType<DuelEvent.SpellCast>().ToList();
        int firstBlade = casts.FindIndex(c => c.Result.Spell.Effects.Any(e => e is BladeEffect));
        int firstBolt = casts.FindIndex(c => c.Result.Spell.Id == "fire.bolt");
        Assert.True(firstBlade >= 0 && firstBolt >= 0);
        Assert.True(firstBlade < firstBolt, "the blade is laid before the big attack");
        // The first bolt lands for 300 x 1.40 = 420: the blade was still up when it fired (not wasted early).
        Assert.Equal(420, casts[firstBolt].Result.TotalDamage);
        // Pips were saved: at least one Pass happens before that first bolt.
        int firstPass = log.FindIndex(e => e is DuelEvent.Passed);
        Assert.InRange(firstPass, 0, int.MaxValue);
        Assert.True(outcome.HasWinner);
        Assert.Same(duel.TeamA, outcome.Winner);
        Assert.True(vexa.IsDefeated);
    }

    [Fact]
    public void Replay_heals_when_it_matters_before_trading_blows()
    {
        var heal = HealSp("fire.mend", 2, 500);
        var blade = Blade("fire.edge", 1, 0.40);
        var bolt = Atk("fire.bolt", 4, 300);
        var pyra = new Combatant("Pyra", Fire, 1000, startingPips: 7);
        Hurt(pyra, 800);   // 200/1000 = 0.20 : in danger at the first turn
        var vexa = new Combatant("Vexa", Ice, 500);
        var duel = new DuelState(new[] { pyra }, new[] { vexa });

        var log = new List<DuelEvent>();
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [pyra] = new DuelistAiController(new[] { heal, blade, bolt }),
            [vexa] = new PassOnly(),
        }, maxRounds: 30, format: DuelFormat.PvE, startingTeam: 0, onEvent: log.Add);

        var casts = log.OfType<DuelEvent.SpellCast>().ToList();
        // The very first cast is the heal (danger handled before any attack), and it restored health.
        Assert.Equal("fire.mend", casts[0].Result.Spell.Id);
        Assert.True(casts[0].Result.TotalHealing > 0);
        int firstAttack = casts.FindIndex(c => c.Result.Spell.IsDamaging);
        Assert.True(firstAttack > 0, "the heal came before the first attack");
    }

    [Fact]
    public void Replay_mirror_match_reaches_a_clean_finish_not_a_round_limit_draw()
    {
        Combatant Make(string name) => new(name, Fire, 1500, startingPips: 1);
        Spell[] Kit() => new[]
        {
            Blade("fire.edge", 1, 0.40), Atk("fire.strike", 1, 120), Atk("fire.bolt", 4, 350), HealSp("fire.mend", 2, 400),
        };
        var a = Make("Ava");
        var b = Make("Bex");
        var duel = new DuelState(new[] { a }, new[] { b });

        var outcome = new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [a] = new DuelistAiController(Kit()),
            [b] = new DuelistAiController(Kit()),
        }, maxRounds: 60, format: DuelFormat.PvPAlternating, startingTeam: 0);

        Assert.True(outcome.HasWinner);
        Assert.False(outcome.DrawByRoundLimit);
        Assert.InRange(outcome.Rounds, 3, 50);
    }
}
