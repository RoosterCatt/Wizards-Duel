using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// W2 engine-rule goldens: one dedicated scenario per PINNED rule, every expected number worked out
/// BY HAND in a comment, driven by <see cref="ScriptedRandom"/> and (where it owns the RNG) asserting
/// <c>rng.Remaining == 0</c>. Includes NEGATIVE CONTROLS that fail if a rule breaks (charm stacking,
/// school filtering, pierce order, wards-per-hit, DoT-tick-as-ordinary-hit) plus the pip-payment
/// brute force and the extended per-cast roll-order trace with a zero-regression witness.
/// </summary>
public class W2EngineRuleTests
{
    private const string Fire = "fire";
    private const string Ice = "ice";

    private static int _uid;
    private static string Uid() => $"setup.{++_uid}";

    private static Combatant Mk(string name, string school, int hp, int pips = 0, int power = 0,
        double pierce = 0.0, IReadOnlyDictionary<string, double>? resist = null) =>
        new(name, school, hp, startingPips: pips, startingPowerPips: power, pierce: pierce, resist: resist);

    /// <summary>Applies one effect to <paramref name="target"/> through the real resolver (always-hit,
    /// 0-pip), so charms/wards/auras/over-times are set up exactly as a cast would place them.</summary>
    private static void Apply(DuelState d, Combatant target, SpellEffect eff, string school = Fire, string? id = null)
    {
        var setup = new TurnResolver(ScriptedRandom.AlwaysHit);
        var spell = new Spell(id ?? Uid(), "Setup", school, 0, 1.0, eff);
        setup.Cast(d, target, spell, target);
    }

    private static Spell Damage(int amount, string school = Fire, int pip = 0) =>
        new($"{school}.hit", "Hit", school, pip, 1.0, new DamageEffect(amount));

    // ---- STACKING (negative controls) -----------------------------------------------------

    [Fact]
    public void Two_different_charms_both_apply_on_one_hit_and_are_both_consumed()
    {
        // Attacker holds two DIFFERENT blades (+30% and +25%, distinct identities) -> both multiply the
        // same hit, then both are consumed. base 100 x 1.30 x 1.25 = 162.5 -> 163 (round away from zero).
        var a = Mk("Att", Fire, 1000);
        var t = Mk("Tgt", Fire, 1000);
        var d = new DuelState(new[] { a }, new[] { t });
        Apply(d, a, new BladeEffect(0.30));
        Apply(d, a, new BladeEffect(0.25));
        Assert.Equal(2, a.ActiveCharms.Count);

        var rng = new ScriptedRandom(0.0);                 // one accuracy roll only
        new TurnResolver(rng).Cast(d, a, Damage(100), t);

        Assert.Equal(1000 - 163, t.Health);                // 163 dealt
        Assert.Empty(a.ActiveCharms);                      // BOTH blades consumed on the one hit
        Assert.Equal(0, rng.Remaining);
    }

    [Fact]
    public void Two_identical_charms_do_not_stack_only_one_is_used_per_hit()
    {
        // Negative control: the SAME blade spell (same identity) applied twice does NOT stack. One hit
        // uses ONE of them: base 100 x 1.30 = 130, and exactly one identical charm is left for a later hit.
        var a = Mk("Att", Fire, 1000);
        var t = Mk("Tgt", Fire, 1000);
        var d = new DuelState(new[] { a }, new[] { t });
        Apply(d, a, new BladeEffect(0.30), id: "fire.blade30");
        Apply(d, a, new BladeEffect(0.30), id: "fire.blade30");   // identical identity
        Assert.Equal(2, a.ActiveCharms.Count);

        new TurnResolver(ScriptedRandom.AlwaysHit).Cast(d, a, Damage(100), t);

        Assert.Equal(1000 - 130, t.Health);                // only +30% applied
        Assert.Single(a.ActiveCharms);                     // the other identical blade waits
    }

    // ---- SCHOOL FILTERING (negative control) -----------------------------------------------

    [Fact]
    public void A_non_matching_blade_is_neither_applied_nor_consumed()
    {
        // Attacker holds an ICE-only blade but casts a FIRE hit. The blade does not match -> damage is
        // the plain base (100, no boost) AND the blade is left untouched (not consumed).
        var a = Mk("Att", Fire, 1000);
        var t = Mk("Tgt", Fire, 1000);
        var d = new DuelState(new[] { a }, new[] { t });
        Apply(d, a, new BladeEffect(0.50, new[] { Ice }));
        Apply(d, t, new ShieldEffect(0.50, new[] { Ice }));   // an ICE-only shield on the target, too

        new TurnResolver(ScriptedRandom.AlwaysHit).Cast(d, a, Damage(100, Fire), t);

        Assert.Equal(1000 - 100, t.Health);                // no blade boost, no shield mitigation
        Assert.Single(a.ActiveCharms);                     // ice blade not consumed by a fire hit
        Assert.Single(t.ActiveWards);                      // ice shield not consumed by a fire hit
    }

    // ---- PIERCE ORDER (negative control) ---------------------------------------------------

    [Fact]
    public void Pierce_is_spent_aura_then_shield_then_resist_in_that_order()
    {
        // Target: incoming aura -20%, shield -30%, fire resist 25%. Attacker pierce 25%, base 100.
        // Pinned order aura -> shields -> resist:
        //   aura:   magnitude .20, pierced in full -> factor 1.00 ; pierce left .05
        //   shield: magnitude .30, pierce .05 -> effective .25 -> factor .75 ; pierce left 0
        //   resist: .25 - 0 = .25 -> factor .75
        //   100 x 1.00 x 0.75 x 0.75 = 56.25 -> 56.
        // Breaking the order (e.g. shield before aura) would spend the .05 elsewhere and change the result.
        var a = Mk("Att", Fire, 1000, pierce: 0.25);
        var t = Mk("Tgt", Fire, 1000, resist: new Dictionary<string, double> { [Fire] = 0.25 });
        var d = new DuelState(new[] { a }, new[] { t });
        Apply(d, t, new AuraEffect(0.0, -0.20, 5));
        Apply(d, t, new ShieldEffect(0.30));

        new TurnResolver(ScriptedRandom.AlwaysHit).Cast(d, a, Damage(100), t);

        Assert.Equal(1000 - 56, t.Health);
    }

    // ---- WARDS ARE PER HIT (correction 2) --------------------------------------------------

    [Fact]
    public void A_two_hit_spell_takes_the_wards_on_the_first_hit_and_the_second_meets_whats_left()
    {
        // Target holds two DIFFERENT shields (-50%, -20%). A single cast with TWO direct hits (100 each):
        //   hit 1 consumes BOTH shields: 100 x 0.50 x 0.80 = 40
        //   hit 2 meets NO shields left: 100
        //   total 140, target ends with no wards.
        // Negative control: the old per-CAST rule shared one consumed set across both hits -> 40 + 40 = 80.
        var a = Mk("Att", Fire, 1000);
        var t = Mk("Tgt", Fire, 1000);
        var d = new DuelState(new[] { a }, new[] { t });
        Apply(d, t, new ShieldEffect(0.50), id: "s50");
        Apply(d, t, new ShieldEffect(0.20), id: "s20");
        Assert.Equal(2, t.ActiveWards.Count);

        var twoHit = new Spell("fire.double", "Double", Fire, 0, 1.0, TargetMode.SingleEnemy,
            new SpellEffect[] { new DamageEffect(100), new DamageEffect(100) });
        var rng = new ScriptedRandom(0.0);                 // one accuracy roll for the whole cast
        new TurnResolver(rng).Cast(d, a, twoHit, t);

        Assert.Equal(1000 - 140, t.Health);
        Assert.Empty(t.ActiveWards);
        Assert.Equal(0, rng.Remaining);
    }

    // ---- DoT TICK IS AN ORDINARY INCOMING HIT (correction 1) -------------------------------

    [Fact]
    public void A_dot_tick_consumes_every_matching_ward_and_meets_the_targets_incoming_aura()
    {
        // Target holds two DIFFERENT shields (-50%, -20%) and an incoming aura -10%; a 100/tick DoT (2 ticks,
        // fire) placed by a charm/aura-free caster so its baked base is a flat 100.
        //   Round 1 tick (ordinary hit): BOTH shields + aura, pierce 0 -> 100 x 0.90 x 0.50 x 0.80 = 36.
        //     -> target 300 - 36 = 264, and NO wards remain (both consumed in the ONE tick).
        //   Round 2 tick: no shields, aura -10% -> 100 x 0.90 = 90 -> 264 - 90 = 174.
        // Negative control: the old "one ward per tick, no aura" rule would leave a ward after round 1 and
        // deal 80 (single shield, no aura), not 36.
        var caster = Mk("Caster", Fire, 1000);
        var t = Mk("Tgt", Fire, 300);
        var d = new DuelState(new[] { caster }, new[] { t });
        Apply(d, t, new ShieldEffect(0.50), id: "s50");
        Apply(d, t, new ShieldEffect(0.20), id: "s20");
        Apply(d, t, new AuraEffect(0.0, -0.10, 5));
        Apply(d, t, new DotEffect(100, 2), Fire);          // baked base 100 (no caster charm/aura)
        Assert.Equal(2, t.ActiveWards.Count);

        var controllers = new Dictionary<Combatant, IDuelController>
        {
            [caster] = PassCtl.Instance,
            [t] = PassCtl.Instance,
        };

        // Round 1 only: the tick consumes BOTH wards at once and applies the aura.
        var rng1 = new ScriptedRandom();                   // no rolls: chance 0 pip-gen, both pass, tick rolls nothing
        new DuelEngine(rng1).Run(d, controllers, maxRounds: 1, DuelFormat.PvE, startingTeam: 0);
        Assert.Equal(264, t.Health);
        Assert.Empty(t.ActiveWards);                       // the control: both gone in ONE tick
        Assert.Equal(0, rng1.Remaining);

        // Round 2: second tick, no wards, aura still applies.
        var rng2 = new ScriptedRandom();
        new DuelEngine(rng2).Run(d, controllers, maxRounds: 1, DuelFormat.PvE, startingTeam: 0);
        Assert.Equal(174, t.Health);
        Assert.Equal(0, t.ActiveOverTimeCount);            // 2 ticks spent
        Assert.Equal(0, rng2.Remaining);
    }

    // ---- PvE DEFEATED CHOSEN TARGET NEVER SWITCHES (correction 3) --------------------------

    [Fact]
    public void PvE_a_target_that_dies_before_resolve_turns_the_cast_into_a_pass_that_keeps_pips()
    {
        // Case (a): both A1 and A2 plan (PvE plan-then-resolve) a 100-damage single-target cast at E1 (100hp,
        // the lower-health enemy). A1 resolves first and kills E1; A2's chosen target is now gone, so its cast
        // resolves to NO targets -> PASS. It must NOT switch to the living E2, and it KEEPS its pips.
        var a1 = Mk("A1", Fire, 1000, pips: 3);
        var a2 = Mk("A2", Fire, 1000, pips: 3);
        var e1 = Mk("E1", Ice, 100);
        var e2 = Mk("E2", Ice, 500);
        var d = new DuelState(new[] { a1, a2 }, new[] { e1, e2 });

        var hit = new Spell("fire.strike", "Strike", Fire, 2, 1.0, new DamageEffect(100));
        var controllers = new Dictionary<Combatant, IDuelController>
        {
            [a1] = new AtTarget(hit, e1),
            [a2] = new AtTarget(hit, e1),                  // both aim at E1
            [e1] = PassCtl.Instance,
            [e2] = PassCtl.Instance,
        };

        var rng = new ScriptedRandom(0.0);                 // ONLY A1's cast rolls (A2 passes before any roll)
        new DuelEngine(rng).Run(d, controllers, maxRounds: 1, DuelFormat.PvE, startingTeam: 0);

        Assert.True(e1.IsDefeated);
        Assert.Equal(500, e2.Health);                      // never switched to the living enemy
        Assert.Equal(0, rng.Remaining);                    // A2 consumed NO accuracy roll (it passed)
        Assert.Equal(4, a2.Pips.Count);                    // 3 start + 1 pip-gen, nothing spent (pips kept)
    }

    [Fact]
    public void A_controller_that_picks_an_invalid_target_passes_and_keeps_pips()
    {
        // Case (b): the controller names a target that is not a living enemy. Each such cast resolves to NO
        // targets (a PASS) and never auto-picks the living enemy; pips are kept, the living enemy untouched.
        foreach (var pick in new[] { "null", "self", "dead" })
        {
            var a = Mk("A", Fire, 1000, pips: 3);
            var live = Mk("Live", Ice, 500);
            var dead = Mk("Dead", Ice, 100);
            var d = new DuelState(new[] { a }, new[] { live, dead });
            new TurnResolver(ScriptedRandom.AlwaysHit).Cast(d, a, Damage(100, Fire), dead); // Dead -> 0

            var hit = new Spell("fire.strike", "Strike", Fire, 2, 1.0, new DamageEffect(100));
            Combatant? target = pick switch { "null" => null, "self" => a, _ => dead };
            var controllers = new Dictionary<Combatant, IDuelController>
            {
                [a] = new AtTarget(hit, target),
                [live] = PassCtl.Instance,
                [dead] = PassCtl.Instance,
            };

            var rng = new ScriptedRandom();                // no rolls: the cast is a pass (A also already spent nothing here)
            new DuelEngine(rng).Run(d, controllers, maxRounds: 1, DuelFormat.PvE, startingTeam: 0);

            Assert.Equal(500, live.Health);                // untouched; never auto-switched
            Assert.Equal(4, a.Pips.Count);                 // 3 + 1 pip-gen, kept
            Assert.Equal(0, rng.Remaining);
        }
    }

    // ---- EXTENDED PER-CAST ROLL ORDER (C2 acc -> C3 range -> C4 crit -> C5 block) -----------

    [Fact]
    public void A_single_cast_rolls_accuracy_then_range_then_crit_then_block_in_that_order()
    {
        // Caster crit 100%, target block 100%, a 100..200 ranged hit, accuracy 1.0. The pinned per-cast
        // order consumes FOUR rolls: C2 accuracy, C3 range t, C4 crit, C5 block.
        //   acc 0.0 lands ; range t=0.5 -> 100 + round(0.5 x 100) = 150 ; crit 0.0 < 1.0 crits ;
        //   block 0.0 < 1.0 blocks -> crit cancelled -> factor 1.0 -> damage 150.
        // Order is load-bearing: if range were read AFTER crit, t would be 0.0 -> 100, not 150.
        var a = Mk("Att", Fire, 1000);
        var crit = new Combatant("Crit", Fire, 1000, critChance: 1.0);
        var t = new Combatant("Tgt", Fire, 1000, blockChance: 1.0);
        var d = new DuelState(new[] { crit }, new[] { t });

        var ranged = new Spell("fire.range", "Range", Fire, 0, 1.0, new DamageEffect(100, 200));
        var rng = new ScriptedRandom(0.0, 0.5, 0.0, 0.0);  // acc, range, crit, block
        var r = new TurnResolver(rng).Cast(d, crit, ranged, t);

        Assert.Equal(150, r.DamageDealt);
        Assert.True(r.WasBlocked);
        Assert.Equal(0, rng.Remaining);
    }

    [Fact]
    public void Zero_regression_witness_a_deckless_fixed_cast_consumes_exactly_one_accuracy_roll()
    {
        // A fixed-damage, deckless, aura/charm/crit/block/powerpip-free cast with an explicit startingTeam
        // consumes EXACTLY one roll (the accuracy roll) — byte-identical to the Phase-1 baseline. Any new
        // W2 roll would make the single-value script throw "ran out".
        var a = Mk("A", Fire, 1000, pips: 3);
        var e = Mk("E", Ice, 1000);
        var d = new DuelState(new[] { a }, new[] { e });

        var hit = new Spell("fire.strike", "Strike", Fire, 2, 1.0, new DamageEffect(50));
        var controllers = new Dictionary<Combatant, IDuelController>
        {
            [a] = new AtTarget(hit, e),
            [e] = PassCtl.Instance,
        };

        var rng = new ScriptedRandom(0.0);                 // exactly one roll (C2 accuracy); nothing else
        new DuelEngine(rng).Run(d, controllers, maxRounds: 1, DuelFormat.PvE, startingTeam: 0);

        Assert.Equal(1000 - 50, e.Health);
        Assert.Equal(0, rng.Remaining);
    }

    // ---- PIP PAYMENT: brute force the optimum over every pool <= 7 and cost 0..7 ------------

    [Fact]
    public void Pip_spend_matches_the_brute_forced_optimum_fewest_pips_then_least_value()
    {
        int cases = 0, mismatches = 0;
        for (int plain = 0; plain <= 7; plain++)
            for (int power = 0; power + plain <= 7; power++)
                for (int cost = 0; cost <= 7; cost++)
                    foreach (var same in new[] { true, false })
                    {
                        int payable = plain + power * (same ? 2 : 1);
                        if (payable < cost) continue;      // only affordable cases have a defined spend

                        // Brute force: minimise pip COUNT, then total VALUE (power=2, plain=1).
                        int bestCount = int.MaxValue, bestValue = int.MaxValue, bpw = 0, bpl = 0;
                        for (int uw = 0; uw <= plain; uw++)
                            for (int up = 0; up <= power; up++)
                            {
                                if (uw * 1 + up * (same ? 2 : 1) < cost) continue;
                                int count = uw + up, value = uw + up * 2;
                                if (count < bestCount || (count == bestCount && value < bestValue))
                                { bestCount = count; bestValue = value; bpl = uw; bpw = up; }
                            }

                        var pool = new PipPool(startingPips: plain, startingPowerPips: power);
                        Assert.True(pool.TrySpend(cost, same));
                        cases++;
                        if (pool.PlainPips != plain - bpl || pool.PowerPips != power - bpw) mismatches++;
                    }

        Assert.True(cases >= 300, $"expected a broad sweep, checked only {cases}");
        Assert.Equal(0, mismatches);
    }

    // ---- helpers ---------------------------------------------------------------------------

    private sealed class PassCtl : IDuelController
    {
        public static readonly PassCtl Instance = new();
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private sealed class AtTarget(Spell spell, Combatant? target) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Cast(spell, target);
    }
}
