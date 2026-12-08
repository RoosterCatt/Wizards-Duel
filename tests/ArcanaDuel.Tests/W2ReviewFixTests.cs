using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Rules corrected in the W2 review (2026-12-03), played with the shipped cards: defeated wizards can be healed
/// back, stun blocks, removal takes helpful effects only, and alternating play gains pips after your own turn.
/// Sources are in docs/foundation-campaign-plan.md ("W2 review"). Expected numbers are worked out by hand.
/// </summary>
public class W2ReviewFixTests
{
    private static Spell S(string id) => SampleContent.StarterPack.Spell(id);
    private static Combatant Mage(string school, int hp = 1000, int pips = 0) => new(school + " mage", school, hp, startingPips: pips);
    private static readonly Spell Smite = new("test.smite", "Smite", "fire", 0, 1.0, new DamageEffect(5000));
    private static readonly Spell Poke = new("test.poke", "Poke", "fire", 0, 1.0, new DamageEffect(100));

    private static readonly Spell DearBlade = new("test.dear-blade", "Dear Blade", "ice", 6, 1.0, new BladeEffect(0.30));

    // The ten Fire/Ice/Storm cards swapped on 2026-12-03 (docs/borrowed-card-swap.md) no longer heal, strip wards, stun, or put an
    // aura on the caster. These rules are still pinned here, with cards built in the test that carry the numbers the old cards had.
    private static readonly Spell Mend = new("test.mend", "Test Mend", "ice", 3, 0.85, new HealEffect(700));
    private static readonly Spell Rejuvenate = new("test.rejuvenate", "Test Rejuvenate", "ice", 3, 0.9, TargetMode.AllAllies,
        new SpellEffect[] { new HealEffect(55), new HotEffect(175, 3) });
    private static readonly Spell Stun = new("test.stun", "Test Stun", "storm", 0, 0.7, new StunEffect());
    private static readonly Spell SelfAura = new("test.self-aura", "Test Self Aura", "fire", 0, 1.0, TargetMode.Self,
        new SpellEffect[] { new AuraEffect(0.0, -0.20, 4) });
    private static readonly Spell TriuneBlade = new("test.triune-blade", "Test Triune Blade", "fire", 1, 1.0, TargetMode.SelfOrAlly,
        new SpellEffect[] { new BladeEffect(0.35, new[] { "fire" }), new BladeEffect(0.35, new[] { "ice" }), new BladeEffect(0.35, new[] { "storm" }) });

    private sealed class Script(params DuelAction[] actions) : IDuelController
    {
        private int _next;
        public List<int> OpponentPipsSeen { get; } = new();
        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            var foes = ReferenceEquals(duel.TeamOf(actor), duel.TeamA) ? duel.TeamB : duel.TeamA;
            OpponentPipsSeen.Add(foes[0].Pips.Count);
            return _next < actions.Length ? actions[_next++] : DuelAction.Pass;
        }
    }

    private static void Run(DuelState duel, int rounds, int start, DuelFormat format, params (Combatant Who, IDuelController How)[] players) =>
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, players.ToDictionary(p => p.Who, p => p.How), rounds, format, start);

    // ---- defeat and revival ----

    [Fact]
    public void A_defeated_wizard_keeps_its_pips_loses_every_effect_and_a_heal_brings_it_back()
    {
        var healer = Mage("life", pips: 7);
        var ally = Mage("ice", pips: 4);
        var foe = Mage("fire");
        var duel = new DuelState(new[] { healer, ally }, new[] { foe });
        var r = new TurnResolver(ScriptedRandom.AlwaysHit);
        r.Cast(duel, ally, S("ice.rime-edge"), ally);
        r.Cast(duel, foe, S("fire.kindled-snare"), ally);
        r.Cast(duel, foe, S("star.bulwark-gleam"), ally);
        r.Cast(duel, healer, S("life.morning-dew"), ally);
        r.Cast(duel, foe, Smite, ally);

        Assert.True(ally.IsDefeated);
        Assert.Equal(4, ally.Pips.Count);   // the rime-edge it cast cost 0
        Assert.Empty(ally.ActiveCharms);
        Assert.Empty(ally.ActiveWards);
        Assert.Equal(0, ally.ActiveAuraCount + ally.ActiveOverTimeCount);

        r.Cast(duel, healer, Mend, ally);
        Assert.Equal(700, ally.Health);
        Assert.Equal(4, ally.Pips.Count);
        Assert.Empty(ally.ActiveCharms);
        Assert.Empty(ally.ActiveWards);
    }

    [Theory]
    // It starts with 4 pips, gains 1 at round start and keeps all 5 through the defeat.
    [InlineData("ice.rime-edge", 1, 5)]          // costs 0
    [InlineData("balance.warband-edge", 1, 4)]   // costs 1: paid from the kept pips
    [InlineData("test.dear-blade", 0, 5)]        // costs 6: it cannot pay, so nothing happens and the pips stay
    public void Revived_before_its_turn_a_wizard_still_makes_its_planned_cast_if_it_can_pay(string planned, int charms, int pipsLeft)
    {
        var spell = planned == DearBlade.Id ? DearBlade : S(planned);
        var healer = Mage("life", pips: 7);
        var ally = Mage("ice", pips: 4);
        var foe = Mage("fire");
        var duel = new DuelState(new[] { healer, ally }, new[] { foe });

        Run(duel, 1, start: 1, DuelFormat.PvE,
            (foe, new Script(DuelAction.Cast(Smite, ally))),
            (healer, new Script(DuelAction.Cast(Mend, ally))),
            (ally, new Script(DuelAction.Cast(spell, ally))));

        Assert.Equal(700, ally.Health);
        Assert.Equal(charms, ally.ActiveCharms.Count);
        Assert.Equal(pipsLeft, ally.Pips.Count);
    }

    [Fact]
    public void A_wizard_already_down_when_the_round_starts_gains_no_pip_and_passes_the_round_it_is_revived()
    {
        var healer = Mage("life", pips: 3);
        var ally = Mage("ice", pips: 2);
        var foe = Mage("fire");
        var duel = new DuelState(new[] { healer, ally }, new[] { foe });
        new TurnResolver(ScriptedRandom.AlwaysHit).Cast(duel, foe, Smite, ally);
        var allyPlan = new Script(DuelAction.Cast(S("ice.rime-edge"), ally));
        var heal = new Script(DuelAction.Cast(S("life.morning-dew"), ally));

        // Round 1: healed for 30, then on its own turn (a pass) the first 70 tick lands: 100. No pip, no cast.
        Run(duel, 1, start: 0, DuelFormat.PvE, (healer, heal), (ally, allyPlan), (foe, new Script()));
        Assert.Equal(100, ally.Health);
        Assert.Equal(2, ally.Pips.Count);   // the 2 it fell with
        Assert.Empty(ally.ActiveCharms);

        // Round 2: it is back to normal: +1 pip, another 70 tick, and its cast happens.
        Run(duel, 1, start: 0, DuelFormat.PvE, (healer, new Script()), (ally, allyPlan), (foe, new Script()));
        Assert.Equal(170, ally.Health);
        Assert.Equal(3, ally.Pips.Count);
        Assert.Single(ally.ActiveCharms);
    }

    [Fact]
    public void A_heal_over_time_alone_does_not_revive()
    {
        var healer = Mage("life");
        var ally = Mage("ice");
        var foe = Mage("fire");
        var duel = new DuelState(new[] { healer, ally }, new[] { foe });
        new TurnResolver(ScriptedRandom.AlwaysHit).Cast(duel, foe, Smite, ally);
        var slowHeal = new Spell("test.slow-heal", "Slow Heal", "life", 0, 1.0, new HotEffect(100, 3));

        Run(duel, 3, start: 0, DuelFormat.PvE,
            (healer, new Script(DuelAction.Cast(slowHeal, ally))), (ally, new Script()), (foe, new Script()));

        Assert.True(ally.IsDefeated);
        Assert.Equal(1, ally.ActiveOverTimeCount);   // it waits on the defeated wizard
        Assert.Equal(1000, healer.Health);
    }

    [Fact]
    public void A_team_heal_revives_and_a_heal_aimed_at_a_defeated_ally_is_never_moved_to_the_caster()
    {
        foreach (var (card, healerAfter, allyAfter) in new[] { (Rejuvenate, 555, 55), (Mend, 500, 700) })
        {
            var healer = Mage("life", pips: 3);
            var ally = Mage("ice");
            var foe = Mage("fire");
            var duel = new DuelState(new[] { healer, ally }, new[] { foe });
            var r = new TurnResolver(ScriptedRandom.AlwaysHit);
            r.Cast(duel, foe, new Spell("test.half", "Half", "fire", 0, 1.0, new DamageEffect(500)), healer);
            r.Cast(duel, foe, Smite, ally);

            Run(duel, 1, start: 0, DuelFormat.PvPAlternating,
                (healer, new Script(DuelAction.Cast(card, ally))), (ally, new Script()), (foe, new Script()));

            Assert.Equal(healerAfter, healer.Health);
            // Rejuvenate's first 175 tick also lands on the ally's own turn later that round.
            Assert.Equal(card == Rejuvenate ? allyAfter + 175 : allyAfter, ally.Health);
        }
    }

    [Fact]
    public void The_rest_of_a_killing_spell_does_not_stick_to_the_defeated_target()
    {
        var foe = Mage("fire", pips: 7);
        var victim = Mage("ice", hp: 100);
        var duel = new DuelState(new[] { victim, Mage("life") }, new[] { foe });
        new TurnResolver(ScriptedRandom.AlwaysHit).Cast(duel, foe, S("fire.scorch-lance"), victim);   // 100 damage, then a 70 x 3 burn
        Assert.True(victim.IsDefeated);
        Assert.Equal(0, victim.ActiveOverTimeCount);
    }

    // ---- stun block ----

    [Fact]
    public void A_stun_leaves_one_stun_block_which_absorbs_the_next_stun_only()
    {
        var a = Mage("storm");
        var b = Mage("ice");
        var duel = new DuelState(new[] { a }, new[] { b });
        var stun = DuelAction.Cast(Stun, b);
        var blade = DuelAction.Cast(S("ice.rime-edge"), b);

        // Stunned in rounds 1 and 3; the block takes round 2's stun, so b casts once in three rounds.
        Run(duel, 3, start: 0, DuelFormat.PvPAlternating, (a, new Script(stun, stun, stun)), (b, new Script(blade, blade, blade)));
        Assert.Single(b.ActiveCharms);
        Assert.Equal(1, b.StunBlocks);
    }

    // ---- removal ----

    [Fact]
    public void Charm_removal_takes_a_blade_and_leaves_a_newer_weakness()
    {
        var a = Mage("fire");
        var b = Mage("ice");
        var duel = new DuelState(new[] { a }, new[] { b });
        var r = new TurnResolver(ScriptedRandom.AlwaysHit);
        r.Cast(duel, b, S("balance.even-edge"), b);          // +25%
        r.Cast(duel, a, S("balance.muted-resolve"), b);      // -25%, newer
        var strip = new Spell("test.strip", "Strip", "fire", 0, 1.0, new DispelEffect(DispelKind.Charm));
        r.Cast(duel, a, strip, b);
        r.Cast(duel, a, strip, b);                           // only the weakness is left, so this does nothing
        Assert.Equal(75, r.Cast(duel, b, Poke, a).DamageDealt);
    }

    // ---- pips in alternating play ----

    [Fact]
    public void In_alternating_play_the_opponent_sees_your_next_pip_and_every_cast_still_has_the_same_pips()
    {
        var a = Mage("fire");
        var b = Mage("ice");
        var duel = new DuelState(new[] { a }, new[] { b });
        var seenByA = new Script();
        var seenByB = new Script();
        Run(duel, 3, start: 0, DuelFormat.PvPAlternating, (a, seenByA), (b, seenByB));

        // a casts with 1, 2, 3 pips. b goes second, so it casts with 2, 3, 4.
        Assert.Equal(new[] { 2, 3, 4 }, seenByA.OpponentPipsSeen);
        Assert.Equal(new[] { 2, 3, 4 }, seenByB.OpponentPipsSeen);   // a's 1, 2, 3 plus the pip a gained after acting
    }

    // ---- the whole damage sum at once ----

    [Fact]
    public void Blades_trap_aura_shield_resist_and_pierce_combine_as_worked_out_by_hand()
    {
        // 100 storm x 1.35 (storm blade) x 1.25 (universal blade) = 168.75. The fire blade from the same card waits.
        // Pierce 25%: the 20% aura is cancelled and 5% is left; trap +40% is never pierced; shield 45% becomes 40%;
        // resist 30% stays. 168.75 x 1.40 x 0.60 x 0.70 = 99.225 -> 99.
        var a = new Combatant("a", "storm", 1000, startingPips: 1, pierce: 0.25);
        var b = new Combatant("b", "ice", 1000, startingPips: 1, resist: new Dictionary<string, double> { ["storm"] = 0.30 });
        var duel = new DuelState(new[] { a }, new[] { b });
        var r = new TurnResolver(ScriptedRandom.AlwaysHit);
        r.Cast(duel, a, TriuneBlade, a);
        r.Cast(duel, a, S("balance.even-edge"), a);
        r.Cast(duel, b, SelfAura, b);
        r.Cast(duel, b, S("ice.tidewall"), b);
        r.Cast(duel, a, S("storm.snare-gust"), b);
        Assert.Equal(99, r.Cast(duel, a, new Spell("test.bolt", "Bolt", "storm", 0, 1.0, new DamageEffect(100)), b).DamageDealt);
        Assert.Equal(2, a.ActiveCharms.Count);   // the fire and ice blades
        Assert.Empty(b.ActiveWards);
    }
}
