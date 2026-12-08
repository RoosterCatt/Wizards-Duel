using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Golden scenarios for the Phase 0 exchange: inputs -> expected end-state. Clean
/// numbers are chosen so the damage math is unambiguous; a green run here is real.
/// </summary>
public class TurnResolverTests
{
    private const string Fire = "fire";

    private static (DuelState duel, Combatant caster, Combatant target) Setup(
        int targetHealth = 1000,
        int casterPips = 7,
        double targetResist = 0.0)
    {
        var caster = new Combatant("Caster", Fire, maxHealth: 1000, startingPips: casterPips);
        var target = new Combatant("Target", "ice", maxHealth: targetHealth, startingPips: 7,
            resist: targetResist > 0 ? new Dictionary<string, double> { [Fire] = targetResist } : null);
        var duel = new DuelState(new[] { caster }, new[] { target });
        return (duel, caster, target);
    }

    private static Spell Strike(int amount = 100, int pipCost = 3, double accuracy = 1.0) =>
        new("fire.strike", "Strike", Fire, pipCost, accuracy, new DamageEffect(amount));

    [Fact]
    public void Hit_deals_base_damage_and_spends_pips()
    {
        var (duel, caster, target) = Setup(casterPips: 5);
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        var result = resolver.Cast(duel, caster, Strike(amount: 100, pipCost: 3), target);

        Assert.Equal(CastOutcome.Resolved, result.Outcome);
        Assert.Equal(100, result.DamageDealt);
        Assert.Equal(900, target.Health);
        Assert.Equal(2, caster.Pips.Count); // 5 - 3
    }

    [Fact]
    public void Fizzle_keeps_pips_and_deals_no_damage()
    {
        var (duel, caster, target) = Setup(casterPips: 5);
        // Accuracy 0.80, roll 0.90 >= 0.80 -> fizzle.
        var resolver = new TurnResolver(new ScriptedRandom(0.90));

        var result = resolver.Cast(duel, caster, Strike(amount: 100, pipCost: 3, accuracy: 0.80), target);

        Assert.Equal(CastOutcome.Fizzled, result.Outcome);
        Assert.Equal(0, result.DamageDealt);
        Assert.Equal(1000, target.Health);
        Assert.Equal(5, caster.Pips.Count); // pips retained on a fizzle
    }

    [Fact]
    public void Insufficient_pips_is_rejected_and_changes_nothing()
    {
        var (duel, caster, target) = Setup(casterPips: 1);
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        var result = resolver.Cast(duel, caster, Strike(amount: 100, pipCost: 4), target);

        Assert.Equal(CastOutcome.Rejected, result.Outcome);
        Assert.Equal(1000, target.Health);
        Assert.Equal(1, caster.Pips.Count);
    }

    [Fact]
    public void Blade_boosts_next_strike_then_is_consumed()
    {
        var (duel, caster, target) = Setup(casterPips: 7);
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        var blade = new Spell("fire.blade", "Blade", Fire, 1, 1.0, new BladeEffect(0.30));

        resolver.Cast(duel, caster, blade, caster);           // self-blade +30%
        Assert.Single(caster.ActiveCharms);

        var first = resolver.Cast(duel, caster, Strike(100, pipCost: 1), target);
        Assert.Equal(130, first.DamageDealt);                 // 100 * 1.30
        Assert.Empty(caster.ActiveCharms);                    // blade consumed

        var second = resolver.Cast(duel, caster, Strike(100, pipCost: 1), target);
        Assert.Equal(100, second.DamageDealt);                // no blade left
    }

    [Fact]
    public void Shield_reduces_next_incoming_strike_then_is_consumed()
    {
        var (duel, caster, target) = Setup(casterPips: 7);
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        var shield = new Spell("ice.shield", "Shield", "ice", 1, 1.0, new ShieldEffect(0.50));

        resolver.Cast(duel, target, shield, target);          // target shields itself -50%
        Assert.Single(target.ActiveWards);

        var first = resolver.Cast(duel, caster, Strike(100, pipCost: 1), target);
        Assert.Equal(50, first.DamageDealt);                  // 100 * 0.50
        Assert.Empty(target.ActiveWards);                     // shield consumed

        var second = resolver.Cast(duel, caster, Strike(100, pipCost: 1), target);
        Assert.Equal(100, second.DamageDealt);                // no shield left
    }

    [Fact]
    public void Resist_reduces_damage()
    {
        var (duel, caster, target) = Setup(casterPips: 5, targetResist: 0.25);
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        var result = resolver.Cast(duel, caster, Strike(100, pipCost: 3), target);

        Assert.Equal(75, result.DamageDealt);                 // 100 * (1 - 0.25)
    }

    [Fact]
    public void Blade_then_shield_then_resist_stack_in_order()
    {
        var (duel, caster, target) = Setup(casterPips: 7, targetResist: 0.10);
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        var blade = new Spell("fire.blade", "Blade", Fire, 1, 1.0, new BladeEffect(0.40));
        var shield = new Spell("ice.shield", "Shield", "ice", 1, 1.0, new ShieldEffect(0.20));

        resolver.Cast(duel, caster, blade, caster);
        resolver.Cast(duel, target, shield, target);

        var result = resolver.Cast(duel, caster, Strike(100, pipCost: 1), target);

        // 100 * 1.40 = 140; * (1 - 0.20) = 112; * (1 - 0.10) = 100.8 -> 101 (away-from-zero).
        Assert.Equal(101, result.DamageDealt);
    }

    [Fact]
    public void Lethal_strike_defeats_target_and_ends_duel_with_a_winner()
    {
        var (duel, caster, target) = Setup(targetHealth: 50, casterPips: 5);
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        Assert.False(duel.IsOver);

        resolver.Cast(duel, caster, Strike(100, pipCost: 3), target);

        Assert.True(target.IsDefeated);
        Assert.Equal(0, target.Health);                       // clamped, not negative
        Assert.True(duel.IsOver);
        Assert.Same(duel.TeamA, duel.Winner);
    }

    [Fact]
    public void Heal_restores_health_but_not_above_max()
    {
        var (duel, caster, _) = Setup();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        var hit = new TurnResolver(ScriptedRandom.AlwaysHit);

        // Knock the caster down first, then over-heal.
        caster.Pips.GenerateTurn();
        var strike = new Spell("x.big", "Big", "x", 0, 1.0, new DamageEffect(300));
        hit.Cast(duel, caster, strike, caster);               // caster hits itself for 300 -> 700
        Assert.Equal(700, caster.Health);

        var heal = new Spell("ice.mend", "Mend", "ice", 0, 1.0, new HealEffect(1000));
        var result = resolver.Cast(duel, caster, heal, caster);

        Assert.Equal(300, result.HealingDone);                // only up to max
        Assert.Equal(1000, caster.Health);
    }
}
