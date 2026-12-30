using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The three rules of Monster Lanes in the engine (user 2026-12-29): a wizard behind guards, damage that grows, and whoever is beaten stays out. All are off in every other duel.</summary>
public class GuardedWizardTests
{
    private static Spell Hit(int damage, TargetMode mode = TargetMode.SingleEnemy) => new("hit" + mode, "hit", "fire", 0, 1.0, mode, [new DamageEffect(damage)]);
    private static Combatant One(string name, int health = 1000, bool behind = false) => new(name, "fire", health) { BehindGuards = behind };

    private static void Go(DuelState duel, int rounds, params (Combatant Who, DuelAction[] Does)[] plays)
    {
        var all = duel.TeamA.Concat(duel.TeamB).ToDictionary(c => c, c => (IDuelController)new W3Kit.Old(plays.FirstOrDefault(p => p.Who == c).Does ?? []));
        new DuelEngine(new SeededRandom(1)).Run(duel, all, rounds, DuelFormat.PvE, 0);
    }

    [Theory, InlineData(true, 1000), InlineData(false, 900)]
    public void A_wizard_behind_guards_can_not_be_picked(bool behind, int left)
    {
        var (foe, wizard, guard) = (One("foe"), One("wizard", behind: behind), One("guard"));
        Go(new DuelState([foe], [wizard, guard]), 1, (foe, [DuelAction.Cast(Hit(100), wizard)]));
        Assert.Equal((left, 1000), (wizard.Health, guard.Health));
    }

    [Fact]
    public void A_spell_on_all_enemies_leaves_it_out()
    {
        var (foe, wizard, guard, other) = (One("foe"), One("wizard", behind: true), One("guard"), One("other"));
        Go(new DuelState([foe], [wizard, guard, other]), 1, (foe, [DuelAction.Cast(Hit(100, TargetMode.AllEnemies))]));
        Assert.Equal((1000, 900, 900), (wizard.Health, guard.Health, other.Health));
    }

    [Fact]
    public void When_the_last_guard_falls_it_can_be_hit()
    {
        var (foe, wizard, guard) = (One("foe"), One("wizard", behind: true), One("guard", 100));
        Go(new DuelState([foe], [wizard, guard]), 2, (foe, [DuelAction.Cast(Hit(100), guard), DuelAction.Cast(Hit(100), wizard)]));
        Assert.True(guard.IsDefeated);
        Assert.Equal(900, wizard.Health);
    }

    [Fact]
    public void It_casts_from_the_first_round_and_its_own_side_reaches_it()
    {
        var (foe, wizard, guard) = (One("foe"), One("wizard", behind: true), One("guard"));
        var duel = new DuelState([foe], [wizard, guard]);
        Assert.Contains(wizard, duel.AlliesOf(guard));
        Go(duel, 1, (wizard, [DuelAction.Cast(Hit(100), foe)]));
        Assert.Equal(900, foe.Health);
    }

    [Theory]
    [InlineData(null, 8, 800)]          // control
    [InlineData(7, 6, 600)]             // not yet
    [InlineData(7, 7, 725)]             // +25%
    [InlineData(7, 8, 875)]             // +50%
    public void Damage_grows_from_the_round_it_should(int? from, int rounds, int taken)
    {
        var (a, b) = (One("a"), One("b", 5000));
        Go(new DuelState([a], [b]) { GrowsFrom = from }, rounds, (a, Enumerable.Repeat(DuelAction.Cast(Hit(100), b), rounds).ToArray()));
        Assert.Equal(taken, 5000 - b.Health);
    }

    [Theory, InlineData(true, true), InlineData(false, false)]
    public void Whoever_is_beaten_stays_out(bool rule, bool down)
    {
        var (foe, friend, healer) = (One("foe"), One("friend", 100), One("healer"));
        var mend = new Spell("mend", "mend", "life", 0, 1.0, TargetMode.AllAllies, [new HealEffect(50)]);
        Go(new DuelState([foe], [friend, healer]) { DownIsOut = rule }, 2, (foe, [DuelAction.Cast(Hit(100), friend)]), (healer, [DuelAction.Pass, DuelAction.Cast(mend)]));
        Assert.Equal(down, friend.IsDefeated);
    }
}
