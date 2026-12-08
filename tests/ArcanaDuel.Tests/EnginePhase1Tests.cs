using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Load-bearing engine guarantees not covered by the content goldens: the power-pip economy,
/// crit/block/pierce rolls, the accuracy bonus, and seed reproducibility. Every expected number
/// is hand-computed from the pinned pipeline and RNG contract; chances are 0 unless a test is
/// specifically exercising that roll, so no stray rolls are consumed.
/// </summary>
public class EnginePhase1Tests
{
    private const string Fire = "fire";

    private static Spell Strike(int amount = 100, int pipCost = 3, double accuracy = 1.0, string school = Fire) =>
        new($"{school}.strike", "Strike", school, pipCost, accuracy, new DamageEffect(amount));

    // ---- Power-pip economy (PipPool, pure) -------------------------------------------------

    [Fact]
    public void Power_pip_pays_two_toward_same_school_and_one_off_school()
    {
        var pool = new PipPool(startingPips: 0, startingPowerPips: 2);
        Assert.Equal(4, pool.PayableValue(sameSchool: true));   // 2 power x2
        Assert.Equal(2, pool.PayableValue(sameSchool: false));  // 2 power x1
        Assert.True(pool.CanAfford(3, sameSchool: true));
        Assert.False(pool.CanAfford(3, sameSchool: false));
    }

    [Fact]
    public void Spending_same_school_pays_the_odd_remainder_with_a_plain_pip()
    {
        // W2 "fewest pips, then least valuable" (MOVED from the old power-pips-first golden):
        // 1 plain + 2 power, same-school cost 3. Both {2 power} and {1 power + 1 plain} are 2 pips,
        // so count ties; the tiebreak is value — {2 power} spends value 4 (overshoot), {1 power + 1
        // plain} spends value 3. The rule picks the pair-of-2 (one power) plus the plain for the odd 1,
        // leaving 1 power. Hand-check: power=3/2=1, plain=3-2=1 -> PowerPips 2-1=1, PlainPips 1-1=0.
        var pool = new PipPool(startingPips: 1, startingPowerPips: 2);
        Assert.True(pool.TrySpend(3, sameSchool: true));
        Assert.Equal(1, pool.PowerPips);
        Assert.Equal(0, pool.PlainPips);
    }

    [Fact]
    public void Spending_same_school_overshoots_a_power_pip_only_when_no_plain_is_left()
    {
        // No plain pip to pay the odd 1, so a power pip is overshot: 2 power, cost 3 same-school ->
        // power=3/2=1 covers 2, plain remainder 1 but PlainPips==0 -> take one more power (value 4).
        // PowerPips 2-2=0, PlainPips 0.
        var pool = new PipPool(startingPips: 0, startingPowerPips: 2);
        Assert.True(pool.TrySpend(3, sameSchool: true));
        Assert.Equal(0, pool.PowerPips);
        Assert.Equal(0, pool.PlainPips);
    }

    [Fact]
    public void Spending_off_school_spends_plain_before_power()
    {
        // Off-school every pip is worth 1, so fewest pips = exactly `cost` pips; least value spends
        // the plain (value 1) before the power (value 2). 2 plain + 2 power, off-school cost 3:
        // plain=min(2,3)=2, power=3-2=1 -> PlainPips 0, PowerPips 1.
        var pool = new PipPool(startingPips: 2, startingPowerPips: 2);
        Assert.True(pool.TrySpend(3, sameSchool: false));
        Assert.Equal(0, pool.PlainPips);
        Assert.Equal(1, pool.PowerPips);
    }

    [Fact]
    public void Unaffordable_spend_changes_nothing()
    {
        var pool = new PipPool(startingPips: 0, startingPowerPips: 1);
        Assert.False(pool.TrySpend(3, sameSchool: false)); // value 1 < 3
        Assert.Equal(1, pool.PowerPips);
        Assert.Equal(0, pool.PlainPips);
    }

    // ---- Power-pip generation through the engine (RNG contract) ----------------------------

    [Fact]
    public void Engine_rolls_one_power_pip_roll_only_for_a_fractional_chance()
    {
        // Pyra has a 0.5 power-pip chance (one roll/round); Vexa has 0 (plain, no roll). Both pass,
        // so the ONLY roll consumed in one round is Pyra's power-pip roll. Scripting exactly one
        // value proves the contract — an extra consumed roll would throw "ran out".
        var pyra = new Combatant("Pyra", Fire, 500, startingPips: 0, powerPipChance: 0.5);
        var vexa = new Combatant("Vexa", "ice", 500, startingPips: 0, powerPipChance: 0.0);
        var duel = new DuelState(new[] { pyra }, new[] { vexa });

        var engine = new DuelEngine(new ScriptedRandom(0.40)); // 0.40 < 0.50 -> power
        var outcome = engine.Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [pyra] = PassController.Instance,
            [vexa] = PassController.Instance,
        }, maxRounds: 1, startingTeam: 0);

        Assert.True(outcome.DrawByRoundLimit);
        Assert.Equal(1, pyra.Pips.PowerPips);
        Assert.Equal(0, pyra.Pips.PlainPips);
        Assert.Equal(1, vexa.Pips.PlainPips);   // plain, no roll
        Assert.Equal(0, vexa.Pips.PowerPips);
    }

    // ---- Crit / block ----------------------------------------------------------------------

    [Fact]
    public void Crit_doubles_damage_when_the_target_cannot_block()
    {
        // Rolls consumed: accuracy (0.0 hit) + crit (0.0 < 1.0 crit). Block chance 0 => NO block roll.
        var caster = new Combatant("C", Fire, 1000, startingPips: 7, critChance: 1.0);
        var target = new Combatant("T", "ice", 1000, startingPips: 7, blockChance: 0.0);
        var duel = new DuelState(new[] { caster }, new[] { target });
        var resolver = new TurnResolver(new ScriptedRandom(0.0, 0.0));

        var r = resolver.Cast(duel, caster, Strike(100, pipCost: 3), target);

        Assert.Equal(200, r.DamageDealt);       // 100 x CritMultiplier(2.0)
        Assert.True(r.WasCrit);
        Assert.Equal(800, target.Health);
    }

    [Fact]
    public void Block_cancels_the_crit_bonus_back_to_a_normal_hit()
    {
        // Rolls: accuracy (0.0) + crit (0.0 crit) + block (0.0 < 1.0 blocked).
        var caster = new Combatant("C", Fire, 1000, startingPips: 7, critChance: 1.0);
        var target = new Combatant("T", "ice", 1000, startingPips: 7, blockChance: 1.0);
        var duel = new DuelState(new[] { caster }, new[] { target });
        var resolver = new TurnResolver(new ScriptedRandom(0.0, 0.0, 0.0));

        var r = resolver.Cast(duel, caster, Strike(100, pipCost: 3), target);

        Assert.Equal(100, r.DamageDealt);       // crit cancelled
        Assert.True(r.WasBlocked);
        Assert.False(r.WasCrit);
        Assert.Equal(900, target.Health);
    }

    // ---- Pierce ----------------------------------------------------------------------------

    [Fact]
    public void Pierce_eats_a_shield_first_leaving_resist_untouched_when_the_shield_absorbs_it()
    {
        // Pierce 0.30 vs shield 0.50: effective shield 0.20, no pierce left; resist 0.20 stays.
        // 100 x (1 - 0.20) x (1 - 0.20) = 64.
        var caster = new Combatant("C", Fire, 1000, startingPips: 7, pierce: 0.30);
        var target = new Combatant("T", "ice", 1000, startingPips: 7,
            resist: new Dictionary<string, double> { [Fire] = 0.20 });
        var duel = new DuelState(new[] { caster }, new[] { target });
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        resolver.Cast(duel, target, new Spell("ice.wall", "Wall", "ice", 1, 1.0, new ShieldEffect(0.50)), target);
        var r = resolver.Cast(duel, caster, Strike(100, pipCost: 3), target);

        Assert.Equal(64, r.DamageDealt);
    }

    [Fact]
    public void Pierce_beyond_the_shield_spills_onto_resist()
    {
        // Pierce 0.60 vs shield 0.50: shield reduced to 0, 0.10 pierce left; resist 0.20 -> 0.10.
        // 100 x (1 - 0.0) x (1 - 0.10) = 90.
        var caster = new Combatant("C", Fire, 1000, startingPips: 7, pierce: 0.60);
        var target = new Combatant("T", "ice", 1000, startingPips: 7,
            resist: new Dictionary<string, double> { [Fire] = 0.20 });
        var duel = new DuelState(new[] { caster }, new[] { target });
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        resolver.Cast(duel, target, new Spell("ice.wall", "Wall", "ice", 1, 1.0, new ShieldEffect(0.50)), target);
        var r = resolver.Cast(duel, caster, Strike(100, pipCost: 3), target);

        Assert.Equal(90, r.DamageDealt);
    }

    // ---- Accuracy bonus --------------------------------------------------------------------

    [Fact]
    public void Accuracy_bonus_raises_the_effective_hit_chance()
    {
        // Spell acc 0.70 + bonus 0.20 = 0.90. roll 0.85 hits; roll 0.95 fizzles.
        var caster = new Combatant("C", Fire, 1000, startingPips: 7, accuracyBonus: 0.20);
        var target = new Combatant("T", "ice", 1000, startingPips: 7);
        var duel = new DuelState(new[] { caster }, new[] { target });
        var resolver = new TurnResolver(new ScriptedRandom(0.85, 0.95));

        var hit = resolver.Cast(duel, caster, Strike(100, pipCost: 2, accuracy: 0.70), target);
        var fizzle = resolver.Cast(duel, caster, Strike(100, pipCost: 2, accuracy: 0.70), target);

        Assert.Equal(CastOutcome.Resolved, hit.Outcome);
        Assert.Equal(CastOutcome.Fizzled, fizzle.Outcome);
        Assert.Equal(900, target.Health); // only the first landed
    }

    // ---- Determinism (seed reproducibility) ------------------------------------------------

    [Fact]
    public void Same_seed_and_script_produce_an_identical_duel()
    {
        static (int a, int b, bool teamAWon, int rounds) RunOnce()
        {
            var a = new Combatant("A", Fire, 400, startingPips: 7, critChance: 0.35, powerPipChance: 0.5);
            var b = new Combatant("B", "ice", 400, startingPips: 7, blockChance: 0.35, powerPipChance: 0.5);
            var duel = new DuelState(new[] { a }, new[] { b });
            var strikeA = DuelAction.Cast(new Spell("fire.s", "S", Fire, 2, 0.90, new DamageEffect(80)), b);
            var strikeB = DuelAction.Cast(new Spell("ice.s", "S", "ice", 2, 0.90, new DamageEffect(80)), a);
            var engine = new DuelEngine(new SeededRandom(777));
            var outcome = engine.Run(duel, new Dictionary<Combatant, IDuelController>
            {
                [a] = new RepeatController(strikeA),
                [b] = new RepeatController(strikeB),
            }, maxRounds: 50);
            return (a.Health, b.Health, ReferenceEquals(outcome.Winner, duel.TeamA), outcome.Rounds);
        }

        var first = RunOnce();
        var second = RunOnce();
        Assert.Equal(first, second);
    }

    // ---- test controllers ------------------------------------------------------------------

    private sealed class PassController : IDuelController
    {
        public static readonly PassController Instance = new();
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private sealed class RepeatController(DuelAction action) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => action;
    }
}
