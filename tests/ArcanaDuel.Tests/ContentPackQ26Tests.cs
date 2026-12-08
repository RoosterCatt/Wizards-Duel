using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Q26 (user-confirmed 2026-12-03), played through the SHIPPED pack's cards in PvE plan-then-resolve
/// (<see cref="DuelFormat.PvE"/>): a single-target cast whose chosen target died before the caster's turn is a PASS
/// that KEEPS the pips and never switches target; a card that does not depend on that target still casts and is paid
/// for, decided by its target mode (all-enemies, self aura, self blade). Every expected number is hand-derived in the
/// comments; <c>rng.Remaining == 0</c> pins the exact roll count (a pass rolls nothing).
///
/// Scene (all runs): A1 and A2 (both start with 3 pips; +1 pip-generation at round start = 4) face E1 (300 hp) and E2 (1000 hp).
/// Both A wizards PLAN at round start. A1 plans cinder-strike (3 pips, 295-355, accuracy 0.75) at E1 and resolves first:
/// rolls accuracy 0.0 (lands) and range t=1.0 -> 295 + round(1.0 * 60) = 355 >= 300 hp, so E1 DIES before A2 resolves.
/// A1 pays 3 pips: 4 - 3 = 1 left.
/// </summary>
public class ContentPackQ26Tests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Spell S(string id) => Pack.Spell(id);

    private sealed class Scene
    {
        public Combatant A1 = new("A1", "fire", 1000, startingPips: 3);
        public Combatant A2;
        public Combatant E1 = new("E1", "ice", 300);
        public Combatant E2 = new("E2", "ice", 1000);
        public DuelState Duel;

        public Scene(int a2StartPips = 3)
        {
            A2 = new Combatant("A2", "fire", 1000, startingPips: a2StartPips);
            Duel = new DuelState(new[] { A1, A2 }, new[] { E1, E2 });
        }
    }

    private sealed class Fixed(DuelAction action) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => action;
    }

    private static DuelOutcome RunRound(Scene s, DuelAction a1, DuelAction a2, ScriptedRandom rng) =>
        new DuelEngine(rng).Run(s.Duel, new Dictionary<Combatant, IDuelController>
        {
            [s.A1] = new Fixed(a1),
            [s.A2] = new Fixed(a2),
            [s.E1] = new Fixed(DuelAction.Pass),
            [s.E2] = new Fixed(DuelAction.Pass),
        }, maxRounds: 1, DuelFormat.PvE, startingTeam: 0);

    private static DuelAction A1KillsE1(Scene s) => DuelAction.Cast(S("fire.cinder-strike"), s.E1);

    [Fact]
    public void A_single_target_cast_at_a_victim_killed_earlier_in_the_round_passes_keeps_its_pips_and_the_duel_continues()
    {
        var s = new Scene();
        var rng = new ScriptedRandom(0.0, 1.0);                    // ONLY A1's cast rolls: accuracy 0.0, range t=1.0. A2's pass rolls nothing.

        var outcome = RunRound(s, A1KillsE1(s), DuelAction.Cast(S("fire.cinder-strike"), s.E1), rng);   // A2 ALSO aims at E1

        Assert.True(s.E1.IsDefeated);                              // 300 - 355 -> dead (355 = 295 + round(1.0 * 60))
        Assert.Equal(1, s.A1.Pips.Count);                          // 3 + 1 pip-gen - 3 cost
        Assert.Equal(1000, s.E2.Health);                           // A2 did NOT switch to the living enemy
        Assert.Equal(4, s.A2.Pips.Count);                          // 3 + 1 pip-gen, nothing spent: the pass KEPT the pips (a paid cast would leave 1)
        Assert.Equal(0, rng.Remaining);                            // A2 consumed no accuracy/range roll
        Assert.False(s.Duel.IsOver);                               // E2 and both As still stand: the duel continues
        Assert.Null(outcome.Winner);
        Assert.True(outcome.DrawByRoundLimit);                     // stopped only by maxRounds: 1

        // The duel really continues, and the kept pips are real: round 2, A2 (now 4 + 1 pip-gen = 5 pips) re-aims at E2 and CASTS:
        // accuracy 0.0 lands, range t=0.0 -> 295; E2 1000 - 295 = 705; A2 pays 3: 5 - 3 = 2. A1 passes.
        var rng2 = new ScriptedRandom(0.0, 0.0);
        RunRound(s, DuelAction.Pass, DuelAction.Cast(S("fire.cinder-strike"), s.E2), rng2);
        Assert.Equal(705, s.E2.Health);
        Assert.Equal(2, s.A2.Pips.Count);
        Assert.Equal(0, rng2.Remaining);
    }

    [Fact]
    public void An_all_enemies_card_in_the_same_situation_still_casts_on_the_remaining_enemy_and_is_paid_for()
    {
        // A2 plans epic-stampede (4 pips, accuracy 0.80, allEnemies 275-315). It starts with 5 pips (+1 = 6).
        // A2's cast: accuracy 0.5 < 0.80 lands; ONE shared range roll t=0.5 -> 275 + round(0.5 * 40) = 295.
        // It hits only the LIVING enemy: E2 1000 - 295 = 705. The dead E1 is not a target (stays at 0 hp).
        // A2 pays 4: 6 - 4 = 2.
        var s = new Scene(a2StartPips: 5);
        var rng = new ScriptedRandom(0.0, 1.0, 0.5, 0.5);          // A1: acc, range | A2: acc, range

        RunRound(s, A1KillsE1(s), DuelAction.Cast(S("myth.epic-stampede")), rng);

        Assert.True(s.E1.IsDefeated);
        Assert.Equal(0, s.E1.Health);
        Assert.Equal(705, s.E2.Health);
        Assert.Equal(2, s.A2.Pips.Count);
        Assert.Equal(0, rng.Remaining);
        Assert.False(s.Duel.IsOver);
    }

    [Fact]
    public void A_self_aura_in_the_same_situation_still_casts()
    {
        // A2 plans bulwark-gleam (a Star self aura, 0 pips, accuracy 1.0 -> one accuracy roll 0.0). Its target mode is `self`, so the dead
        // E1 (even if it were "named") is irrelevant: the aura lands on A2 and costs nothing (4 pips stay 4).
        var s = new Scene();
        var rng = new ScriptedRandom(0.0, 1.0, 0.0);               // A1: acc, range | A2: acc

        RunRound(s, A1KillsE1(s), DuelAction.Cast(S("star.bulwark-gleam"), s.E1), rng);

        Assert.True(s.E1.IsDefeated);
        Assert.Equal(1, s.A2.ActiveAuraCount);                     // the aura landed on A2...
        Assert.Equal(0, s.A1.ActiveAuraCount);                     // ...and only on A2
        Assert.Equal(4, s.A2.Pips.Count);                          // 3 + 1 pip-gen, cost 0
        Assert.Equal(1000, s.E2.Health);
        Assert.Equal(0, rng.Remaining);
    }

    [Fact]
    public void A_self_targeted_blade_in_the_same_situation_still_casts()
    {
        // A2 plans rime-edge (selfOrAlly blade, 0 pips, accuracy 1.0) aimed at ITSELF. The dead E1 does not matter:
        // the charm lands on A2, costs nothing, and nobody else gets one.
        var s = new Scene();
        var rng = new ScriptedRandom(0.0, 1.0, 0.0);               // A1: acc, range | A2: acc

        RunRound(s, A1KillsE1(s), DuelAction.Cast(S("ice.rime-edge"), s.A2), rng);

        Assert.True(s.E1.IsDefeated);
        Assert.Single(s.A2.ActiveCharms);
        Assert.Empty(s.A1.ActiveCharms);
        Assert.Empty(s.E2.ActiveCharms);
        Assert.Equal(4, s.A2.Pips.Count);
        Assert.Equal(0, rng.Remaining);
        Assert.False(s.Duel.IsOver);
    }
}
