using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Fast PvP (mechanics.md section 22, Wizard101's Quick Match tournaments): every attack 20% more pierce, damage 10% more each round,
/// at most 200%. Healing as it is.</summary>
public class FastPvPTests
{
    private static Combatant Target(double resist = 0) =>
        new("b", "fire", 100_000, resist: resist > 0 ? new Dictionary<string, double> { ["fire"] = resist } : null);

    private static void Hits(bool fast, Combatant a, Combatant b, int rounds) =>
        W3Kit.Go(new DuelState([a], [b]) { FastPvP = fast },
            new Dictionary<Combatant, IDuelController> { [a] = new W3Kit.Old(Enumerable.Repeat(DuelAction.Cast(W3Kit.Hit, b), rounds).ToArray()), [b] = new W3Kit.Old() },
            rounds, DuelFormat.PvE, 0, Enumerable.Repeat(0.0, rounds).ToArray());

    [Theory]
    [InlineData(false, 3, 300)]       // control: 100 a round
    [InlineData(true, 1, 110)]        // round 1: +10%
    [InlineData(true, 3, 360)]        // 110 + 120 + 130
    [InlineData(true, 22, 4700)]      // 100 a round, +10% to +200% by round 20, then +200%: 2200 + 2100 + 200 + 200
    public void Damage_grows_ten_percent_a_round_up_to_two_hundred(bool fast, int rounds, int taken)
    {
        var a = new Combatant("a", "fire", 1000);
        var b = Target();
        Hits(fast, a, b, rounds);
        Assert.Equal(taken, b.MaxHealth - b.Health);
    }

    [Fact]
    public void The_boost_of_a_round()
    {
        Assert.Equal(0.1, DuelState.FastBoostAt(1), 9);
        Assert.Equal(1.9, DuelState.FastBoostAt(19), 9);
        Assert.Equal(2.0, DuelState.FastBoostAt(20), 9);
        Assert.Equal(2.0, DuelState.FastBoostAt(60), 9);
        Assert.Equal(0.0, DuelState.FastBoostAt(0), 9);
        Assert.Equal(0.0, new DuelState([new Combatant("a", "fire", 10)], [new Combatant("b", "fire", 10)]).FastBoost);   // control: off
    }

    [Theory]
    [InlineData(false, 70)]           // control: 100 x (1 - 0.30)
    [InlineData(true, 99)]            // 100 x 1.1 x (1 - (0.30 - 0.20))
    public void Every_attack_has_twenty_percent_more_pierce(bool fast, int taken)
    {
        var a = new Combatant("a", "fire", 1000);
        var b = Target(0.30);
        Hits(fast, a, b, 1);
        Assert.Equal(taken, b.MaxHealth - b.Health);
    }

    [Fact]
    public void Healing_stays_as_it_is()
    {
        var hurt = new Combatant("a", "life", 3000);
        var b = new Combatant("b", "fire", 1000);
        var kick = new Spell("kick", "kick", "fire", 0, 1.0, new DamageEffect(2000));
        W3Kit.Go(new DuelState([hurt], [b]) { FastPvP = true },
            new Dictionary<Combatant, IDuelController> { [hurt] = new W3Kit.Old(DuelAction.Pass, DuelAction.Cast(W3Kit.Mend)), [b] = new W3Kit.Old(DuelAction.Cast(kick, hurt)) },
            2, DuelFormat.PvE, 0, new[] { 0.0, 0.0 });
        Assert.Equal(3000 - 2200 + 500, hurt.Health);       // the kick in round 1: 2000 x 1.1; the mend in round 2: 500, no boost
    }
}
