using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

public class TargetingTests
{
    private static readonly Spell Hit = Attack("a", "Hit", "fire", 0, 1, 1, 1.0);
    private static readonly Spell Heal = Make("h", "Heal", "life", 0, 1.0, TargetMode.SelfOrAlly, new HealEffect(100));
    private static readonly Spell Sweep = Attack("s", "Sweep", "fire", 0, 1, 1, 1.0, TargetMode.AllEnemies);
    private static readonly Spell Wall = Make("w", "Wall", "ice", 0, 1.0, TargetMode.AllAllies, new ShieldEffect(0.5));
    private static readonly Spell Aura = Make("u", "Aura", "ice", 0, 1.0, TargetMode.Self, new AuraEffect(0, -0.1, 3));

    private static readonly Seat Me = new(0, 0), Friend = new(0, 1), Foe0 = new(1, 0), Foe1 = new(1, 1);

    [Fact]
    public void Single_enemy_lists_living_enemies_only()
    {
        var view = TwoVsTwo(enemy1Down: true);
        var o = Targeting.For(view, Hit);
        Assert.True(o.NeedsChoice);
        Assert.Equal(new[] { Foe0 }, o.Choices);       // the defeated enemy at 1:1 is not a target
        Assert.Empty(o.Affected);
    }

    [Fact]
    public void Control_a_defeated_enemy_is_never_a_single_target_but_it_is_when_alive()
    {
        Assert.DoesNotContain(Foe1, Targeting.For(TwoVsTwo(enemy1Down: true), Hit).Choices);
        Assert.Contains(Foe1, Targeting.For(TwoVsTwo(enemy1Down: false), Hit).Choices);
        Assert.False(Targeting.IsLegal(TwoVsTwo(enemy1Down: true), Hit, Foe1));
        Assert.True(Targeting.IsLegal(TwoVsTwo(enemy1Down: false), Hit, Foe1));
    }

    [Fact]
    public void Single_enemy_never_includes_the_caster_or_a_teammate()
    {
        var o = Targeting.For(TwoVsTwo(), Hit);
        Assert.Equal(new[] { Foe0, Foe1 }, o.Choices);
        Assert.False(Targeting.IsLegal(TwoVsTwo(), Hit, Me));
        Assert.False(Targeting.IsLegal(TwoVsTwo(), Hit, Friend));
        Assert.False(Targeting.IsLegal(TwoVsTwo(), Hit, null));
    }

    [Fact]
    public void Self_or_ally_includes_the_caster_and_a_defeated_ally()
    {
        var o = Targeting.For(TwoVsTwo(allyDown: true), Heal);
        Assert.True(o.NeedsChoice);
        Assert.Equal(new[] { Me, Friend }, o.Choices);   // a heal revives, so the downed friend is a target
        Assert.True(Targeting.IsLegal(TwoVsTwo(allyDown: true), Heal, Friend));
        Assert.False(Targeting.IsLegal(TwoVsTwo(allyDown: true), Heal, Foe0));
        Assert.True(Targeting.IsLegal(TwoVsTwo(), Heal, null));   // no target named means the caster, as in Core
    }

    [Fact]
    public void Control_a_defeated_ally_is_in_self_or_ally_but_a_defeated_enemy_is_not_in_single_enemy()
    {
        var view = TwoVsTwo(allyDown: true, enemy1Down: true);
        Assert.Contains(Friend, Targeting.For(view, Heal).Choices);
        Assert.DoesNotContain(Foe1, Targeting.For(view, Hit).Choices);
    }

    [Fact]
    public void All_enemies_needs_no_choice_and_reaches_only_the_living()
    {
        var o = Targeting.For(TwoVsTwo(enemy1Down: true), Sweep);
        Assert.False(o.NeedsChoice);
        Assert.Empty(o.Choices);
        Assert.Equal(new[] { Foe0 }, o.Affected);

        Assert.Equal(new[] { Foe0, Foe1 }, Targeting.For(TwoVsTwo(), Sweep).Affected);
    }

    [Fact]
    public void Whole_team_includes_defeated_allies()
    {
        var o = Targeting.For(TwoVsTwo(allyDown: true), Wall);
        Assert.False(o.NeedsChoice);
        Assert.Equal(new[] { Me, Friend }, o.Affected);
    }

    [Fact]
    public void Self_needs_no_choice()
    {
        var o = Targeting.For(TwoVsTwo(), Aura);
        Assert.False(o.NeedsChoice);
        Assert.Equal(new[] { Me }, o.Affected);
        Assert.True(Targeting.IsLegal(TwoVsTwo(), Aura, null));
    }

    [Fact]
    public void One_against_one_and_a_card_view()
    {
        var view = OneVsOne();
        var card = Card(3, Hit);
        Assert.Equal(new[] { Foe0 }, Targeting.For(view, card).Choices);
        Assert.Equal(new[] { Me }, Targeting.For(view, Heal).Choices);
    }

    [Fact]
    public void A_single_enemy_card_with_nobody_left_has_no_choices()
    {
        var view = View(new[]
        {
            Wiz(0, 0, "You", player: true),
            Wiz(1, 0, "Rival", down: true),
        });
        var o = Targeting.For(view, Hit);
        Assert.True(o.NeedsChoice);
        Assert.Empty(o.Choices);
    }

    // ---- the mirror check: ask the real engine, it must agree with the snapshot rule ----

    private sealed class Script : IDuelController
    {
        private readonly Func<DuelAction> _action;
        public Script(Func<DuelAction> action) => _action = action;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => _action();
    }

    private static DuelState NewDuel(bool allyDown, bool enemy1Down)
    {
        var me = new Combatant("Me", "fire", 1000);
        var friend = new Combatant("Friend", "storm", 1000);
        var foe0 = new Combatant("Foe0", "ice", 1000);
        var foe1 = new Combatant("Foe1", "death", 1000);
        var duel = new DuelState(new[] { me, friend }, new[] { foe0, foe1 });
        var killer = new Spell("k", "Kill", "fire", 0, 1.0, new DamageEffect(5000));
        var resolver = new TurnResolver(new SeededRandom(1));
        if (allyDown) resolver.Cast(duel, foe0, killer, friend);
        if (enemy1Down) resolver.Cast(duel, me, killer, foe1);
        Assert.Equal(allyDown, friend.IsDefeated);
        Assert.Equal(enemy1Down, foe1.IsDefeated);
        return duel;
    }

    /// <summary>True if the real engine let "Me" cast the spell on that seat (false = it turned the cast into a pass).</summary>
    private static bool EngineAllows(Spell spell, Seat? target, bool allyDown, bool enemy1Down)
    {
        var duel = NewDuel(allyDown, enemy1Down);
        var all = duel.TeamA.Concat(duel.TeamB).ToArray();
        Combatant? chosen = target is { } t ? (t.Team == 0 ? duel.TeamA : duel.TeamB)[t.Position] : null;
        var me = duel.TeamA[0];
        var controllers = all.ToDictionary(c => c, c => (IDuelController)new Script(
            () => c == me ? DuelAction.Cast(spell, chosen) : DuelAction.Pass));

        DuelEvent.SpellCast? cast = null;
        PassReason? myPass = null;
        new DuelEngine(new SeededRandom(7)).Run(duel, controllers, maxRounds: 1, format: DuelFormat.PvE, startingTeam: 0, onEvent: e =>
        {
            if (e is DuelEvent.SpellCast sc && sc.Result.Caster == me) cast = sc;
            if (e is DuelEvent.Passed p && p.Combatant == me) myPass = p.Reason;
        });
        Assert.True(cast is not null ^ myPass is not null, "the caster either cast or passed");
        return cast is not null;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void The_snapshot_rule_agrees_with_the_real_engine_for_every_seat_and_mode(bool allyDown, bool enemy1Down)
    {
        var view = ViewOf(NewDuel(allyDown, enemy1Down));
        Assert.Equal(allyDown, view[Friend].IsDefeated);   // the snapshot saw the same defeats

        var seats = new Seat?[] { Me, Friend, Foe0, Foe1, null };
        foreach (var spell in new[] { Hit, Heal })
            foreach (var seat in seats)
            {
                bool mine = Targeting.IsLegal(view, spell, seat);
                bool real = EngineAllows(spell, seat, allyDown, enemy1Down);
                Assert.True(mine == real, $"{spell.Mode} on {seat}: snapshot says {mine}, engine says {real} (allyDown={allyDown}, enemy1Down={enemy1Down})");
            }
    }

    [Fact]
    public void Engine_control_the_check_can_fail_a_defeated_enemy_really_is_refused()
    {
        // If EngineAllows always said true, the theory above would prove nothing about the defeated-enemy rule.
        Assert.False(EngineAllows(Hit, Foe1, allyDown: false, enemy1Down: true));
        Assert.True(EngineAllows(Hit, Foe1, allyDown: false, enemy1Down: false));
        Assert.True(EngineAllows(Heal, Friend, allyDown: true, enemy1Down: false));
    }
}
