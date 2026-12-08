using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase 4 unit goldens for <see cref="GreedyAiController"/>: affordability gate, highest-pip-cost
/// preference (+ candidate-order tie-break), deck respect, target selection, Pass paths,
/// determinism, and one tiny end-to-end duel proving the AI drives the real engine seam legally.
///
/// Current-Health note: the lowest-current-Health cases are built with distinct <c>MaxHealth</c>
/// (a Combatant starts at full Health). The "defeated enemy is skipped" cases defeat a combatant
/// through the PUBLIC engine (a one-round duel with a one-shot caster) -- no new Combatant mutators.
/// </summary>
public class GreedyAiControllerTests
{
    private const string Fire = "fire";
    private const string Ice = "ice";

    private static Spell Dmg(string id, int cost, TargetMode mode = TargetMode.SingleEnemy, string school = Fire, int amount = 100) =>
        new(id, id, school, cost, 1.0, mode, new SpellEffect[] { new DamageEffect(amount) });

    private static Spell Heal(string id, int cost, string school = Fire) =>
        new(id, id, school, cost, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new HealEffect(50) });

    private static Combatant Actor(int pips = 5, int powerPips = 0, Deck? deck = null, string school = Fire) =>
        new("Actor", school, 1000, startingPips: pips, startingPowerPips: powerPips, deck: deck);

    private static Combatant Foe(string name, int maxHealth = 500) => new(name, Ice, maxHealth);

    private static DuelAction Pick(Combatant actor, IReadOnlyList<Combatant> enemies, params Spell[] candidates)
    {
        var duel = new DuelState(new[] { actor }, enemies);
        return new GreedyAiController(candidates).SelectAction(duel, actor);
    }

    // ---- 0. construction -------------------------------------------------------------------

    [Fact]
    public void Null_candidates_throws()
    {
        Assert.Throws<ArgumentNullException>(() => new GreedyAiController(null!));
    }

    // ---- 1. affordability gate -------------------------------------------------------------

    [Fact]
    public void Cannot_afford_any_candidate_is_pass()
    {
        var actor = Actor(pips: 1);
        var action = Pick(actor, new[] { Foe("F") }, Dmg("fire.two", 2), Dmg("fire.three", 3));
        Assert.True(action.IsPass);
        Assert.Null(action.Spell);
    }

    [Fact]
    public void Only_the_affordable_candidate_is_cast_even_if_a_pricier_one_is_listed_first()
    {
        var actor = Actor(pips: 2);
        var foe = Foe("F");
        var action = Pick(actor, new[] { foe }, Dmg("fire.big", 3), Dmg("fire.small", 1));
        Assert.Equal("fire.small", action.Spell!.Id);
        Assert.Same(foe, action.Target);
    }

    [Fact]
    public void Affordability_uses_school_match_power_pip_pays_two_same_school_one_off_school()
    {
        // 1 power pip: worth 2 for the Fire actor's own-school spell, only 1 for an Ice spell.
        // Both cost 2 and the Ice one is listed first -> only the Fire one is affordable.
        var actor = Actor(pips: 0, powerPips: 1);
        var action = Pick(actor, new[] { Foe("F") },
            Dmg("ice.cost2", 2, school: Ice), Dmg("fire.cost2", 2, school: Fire));
        Assert.Equal("fire.cost2", action.Spell!.Id);
    }

    // ---- 2. highest pip cost, tie-break ----------------------------------------------------

    [Fact]
    public void Highest_affordable_pip_cost_wins()
    {
        var actor = Actor(pips: 5);
        var action = Pick(actor, new[] { Foe("F") },
            Dmg("fire.c2", 2), Dmg("fire.c4", 4), Dmg("fire.c3", 3));
        Assert.Equal("fire.c4", action.Spell!.Id);
    }

    [Fact]
    public void Equal_pip_cost_tie_goes_to_the_earlier_candidate()
    {
        var actor = Actor(pips: 5);
        var foe = Foe("F");
        var ab = Pick(actor, new[] { foe }, Dmg("fire.A", 3), Dmg("fire.B", 3));
        var ba = Pick(actor, new[] { foe }, Dmg("fire.B", 3), Dmg("fire.A", 3));
        Assert.Equal("fire.A", ab.Spell!.Id);
        Assert.Equal("fire.B", ba.Spell!.Id);
    }

    // ---- 3. deck constraint ----------------------------------------------------------------

    [Fact]
    public void Off_deck_pricier_spell_is_never_chosen()
    {
        var deck = new Deck("d", "Deck", Fire, new[] { new DeckCard("fire.cheap", 1) });
        var actor = Actor(pips: 5, deck: deck);
        var action = Pick(actor, new[] { Foe("F") }, Dmg("fire.cheap", 1), Dmg("fire.big", 4));
        Assert.Equal("fire.cheap", action.Spell!.Id);
        Assert.True(deck.Allows(action.Spell.Id));
    }

    [Fact]
    public void No_candidate_in_the_deck_is_pass_not_an_off_deck_cast()
    {
        var deck = new Deck("d", "Deck", Fire, new[] { new DeckCard("fire.other", 1) });
        var actor = Actor(pips: 5, deck: deck);
        var action = Pick(actor, new[] { Foe("F") }, Dmg("fire.cheap", 1), Dmg("fire.big", 4));
        Assert.True(action.IsPass);
    }

    [Fact]
    public void Deckless_actor_may_cast_any_candidate_control_for_the_deck_tests()
    {
        var actor = Actor(pips: 5, deck: null);
        var action = Pick(actor, new[] { Foe("F") }, Dmg("fire.cheap", 1), Dmg("fire.big", 4));
        Assert.Equal("fire.big", action.Spell!.Id);
    }

    // ---- 4. target selection ---------------------------------------------------------------

    [Fact]
    public void Single_enemy_picks_the_lowest_current_health_enemy()
    {
        var healthy = Foe("Healthy", 300);
        var frail = Foe("Frail", 100);
        var action = Pick(Actor(), new[] { healthy, frail }, Dmg("fire.s", 1));
        Assert.Same(frail, action.Target);
    }

    [Fact]
    public void Equal_health_enemies_tie_goes_to_the_lowest_team_index()
    {
        var first = Foe("First", 200);
        var second = Foe("Second", 200);
        var ab = Pick(Actor(), new[] { first, second }, Dmg("fire.s", 1));
        var ba = Pick(Actor(), new[] { second, first }, Dmg("fire.s", 1));
        Assert.Same(first, ab.Target);   // index 0 of {first, second}
        Assert.Same(second, ba.Target);  // index 0 of {second, first}
    }

    [Fact]
    public void Three_enemy_team_lowest_health_tie_resolves_to_earliest_index()
    {
        var big = Foe("Big", 300);
        var lowA = Foe("LowA", 100);
        var lowB = Foe("LowB", 100);
        var action = Pick(Actor(), new[] { big, lowA, lowB }, Dmg("fire.s", 1));
        Assert.Same(lowA, action.Target);
    }

    [Fact]
    public void Defeated_enemy_is_never_targeted_even_though_its_health_is_lowest()
    {
        var actor = Actor();
        var killer = new Combatant("Killer", Fire, 1000, startingPips: 5);
        var doomed = Foe("Doomed", 50);
        var alive = Foe("Alive", 400);
        var duel = new DuelState(new[] { actor, killer }, new[] { doomed, alive });
        Defeat(duel, killer, doomed);
        Assert.True(doomed.IsDefeated);

        var action = new GreedyAiController(new[] { Dmg("fire.s", 1) }).SelectAction(duel, actor);
        Assert.Same(alive, action.Target);
    }

    [Fact]
    public void Enemy_team_is_resolved_relative_to_the_actor_when_actor_is_on_team_b()
    {
        var actor = Actor();
        var frail = Foe("Frail", 100);
        var healthy = Foe("Healthy", 300);
        var duel = new DuelState(new[] { healthy, frail }, new[] { actor }); // actor on B; enemies = A
        var action = new GreedyAiController(new[] { Dmg("fire.s", 1) }).SelectAction(duel, actor);
        Assert.Same(frail, action.Target);
    }

    // ---- 5. self / all-enemies targeting ---------------------------------------------------

    [Fact]
    public void Self_or_ally_spell_targets_the_actor_itself()
    {
        var actor = Actor();
        var action = Pick(actor, new[] { Foe("F") }, Heal("fire.mend", 2));
        Assert.Equal("fire.mend", action.Spell!.Id);
        Assert.Same(actor, action.Target);
    }

    [Fact]
    public void All_enemies_spell_is_cast_with_no_explicit_target()
    {
        var action = Pick(Actor(), new[] { Foe("A"), Foe("B") }, Dmg("fire.nova", 3, TargetMode.AllEnemies));
        Assert.Equal("fire.nova", action.Spell!.Id);
        Assert.Null(action.Target);
    }

    // ---- 6. pass paths ---------------------------------------------------------------------

    [Fact]
    public void Single_enemy_only_candidate_with_all_enemies_defeated_is_pass()
    {
        var actor = Actor();
        var foe = Foe("Foe", 50);
        var duel = new DuelState(new[] { actor, new Combatant("Killer", Fire, 1000, startingPips: 5) }, new[] { foe });
        Defeat(duel, duel.TeamA[1], foe);
        Assert.True(duel.IsOver);

        var action = new GreedyAiController(new[] { Dmg("fire.s", 1) }).SelectAction(duel, actor);
        Assert.True(action.IsPass);
    }

    [Fact]
    public void Untargetable_best_spell_falls_through_to_the_next_best_castable_one()
    {
        // Best by cost (4) is SingleEnemy but no enemy lives; the cost-2 self-heal is still castable.
        var actor = Actor();
        var foe = Foe("Foe", 50);
        var duel = new DuelState(new[] { actor, new Combatant("Killer", Fire, 1000, startingPips: 5) }, new[] { foe });
        Defeat(duel, duel.TeamA[1], foe);

        var action = new GreedyAiController(new[] { Dmg("fire.big", 4), Heal("fire.mend", 2) }).SelectAction(duel, actor);
        Assert.Equal("fire.mend", action.Spell!.Id);
        Assert.Same(actor, action.Target);
    }

    // ---- 7. determinism / purity -----------------------------------------------------------

    [Fact]
    public void Same_state_gives_identical_action_and_the_state_is_not_mutated()
    {
        var actor = Actor(pips: 5, powerPips: 1);
        var healthy = Foe("Healthy", 300);
        var frail = Foe("Frail", 100);
        var duel = new DuelState(new[] { actor }, new[] { healthy, frail });
        var ai = new GreedyAiController(new[] { Dmg("fire.a", 2), Dmg("fire.b", 4), Dmg("fire.c", 4), Heal("fire.h", 1) });

        int plain = actor.Pips.PlainPips, power = actor.Pips.PowerPips;
        var first = ai.SelectAction(duel, actor);
        var second = ai.SelectAction(duel, actor);

        Assert.Same(first.Spell, second.Spell);
        Assert.Same(first.Target, second.Target);
        Assert.Equal("fire.b", first.Spell!.Id);   // cost-4 tie -> earlier candidate
        Assert.Same(frail, first.Target);
        Assert.Equal(plain, actor.Pips.PlainPips);  // pure: no pips spent
        Assert.Equal(power, actor.Pips.PowerPips);
        Assert.Equal(300, healthy.Health);
        Assert.Equal(100, frail.Health);
    }

    // ---- 8. end-to-end through the real engine seam ----------------------------------------

    [Fact]
    public void Greedy_ai_drives_a_legal_duel_to_a_pinned_result_with_no_extra_rng_draws()
    {
        // Pyra starts with 1 pip (+1 per round, plain, no roll). Spells: strike (cost 1, 100 dmg),
        // bolt (cost 2, 250 dmg). Foe has 500 HP and passes.
        //   R1: 2 pips -> greedy picks bolt  (cost 2) -> 250 left, 0 pips
        //   R2: 1 pip  -> strike             -> 150 left
        //   R3: 1 pip  -> strike             ->  50 left
        //   R4: 1 pip  -> strike             -> defeated (-50 floored at 0)
        // 4 casts = exactly 4 accuracy rolls (no crit/block chance, no power-pip roll).
        var strike = Dmg("fire.strike", 1, amount: 100);
        var bolt = Dmg("fire.bolt", 2, amount: 250);
        var pyra = new Combatant("Pyra", Fire, 1000, startingPips: 1);
        var vexa = new Combatant("Vexa", Ice, 500);
        var duel = new DuelState(new[] { pyra }, new[] { vexa });

        var rng = new ScriptedRandom(0.0, 0.0, 0.0, 0.0);
        var outcome = new DuelEngine(rng).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [pyra] = new GreedyAiController(new[] { strike, bolt }),
            [vexa] = new PassOnly(),
        }, startingTeam: 0);

        Assert.True(outcome.HasWinner);
        Assert.Same(duel.TeamA, outcome.Winner);
        Assert.Equal(4, outcome.Rounds);
        Assert.True(vexa.IsDefeated);
        Assert.Equal(1000, pyra.Health);
        Assert.Equal(0, rng.Remaining);
    }

    // ---- helpers ---------------------------------------------------------------------------

    private sealed class PassOnly : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private sealed class OneShot(DuelAction action) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => action;
    }

    /// <summary>Defeats <paramref name="victim"/> through the public engine: one round in which
    /// <paramref name="killer"/> one-shots it; everyone else passes. Uses only a scripted hit roll.</summary>
    private static void Defeat(DuelState duel, Combatant killer, Combatant victim)
    {
        var smite = Dmg("test.smite", 1, amount: 100000);
        var controllers = new Dictionary<Combatant, IDuelController>();
        foreach (var c in duel.TeamA.Concat(duel.TeamB)) controllers[c] = new PassOnly();
        controllers[killer] = new OneShot(DuelAction.Cast(smite, victim));
        new DuelEngine(new ScriptedRandom(0.0)).Run(duel, controllers, maxRounds: 1, startingTeam: 0);
    }
}
