using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>What goes round a wizard, the health ball, and that nobody looks different before a spell has landed.</summary>
public class ArenaTests
{
    private static CombatantEffect Fx(CombatantEffectKind kind, double percent = 0, params string[] schools) => new(kind, percent, schools, 0, 1);

    [Fact]
    public void Charms_float_over_the_head_and_wards_round_the_feet()
    {
        SignRing Ring(CombatantEffect e) => ArenaSigns.Of(e)!.Ring;
        foreach (var kind in new[] { CombatantEffectKind.Blade, CombatantEffectKind.Weakness, CombatantEffectKind.Charm, CombatantEffectKind.Counter })
            Assert.Equal(SignRing.Head, Ring(Fx(kind, 0.3, "fire")));
        foreach (var kind in new[] { CombatantEffectKind.Shield, CombatantEffectKind.Trap, CombatantEffectKind.Absorb, CombatantEffectKind.HealWard, CombatantEffectKind.Spike, CombatantEffectKind.StunBlock })
            Assert.Equal(SignRing.Feet, Ring(Fx(kind, 0.3, "fire")));
        Assert.Equal(SignRing.Head, Ring(Fx(CombatantEffectKind.Prism, 0, "fire") with { To = "ice", IsCharm = true }));
        Assert.Equal(SignRing.Feet, Ring(Fx(CombatantEffectKind.Prism, 0, "fire") with { To = "ice" }));
        Assert.Equal(new[] { "fire", "ice" }, ArenaSigns.Of(Fx(CombatantEffectKind.Prism, 0, "fire") with { To = "ice" })!.Schools);
    }

    /// <summary>Every kind is either a sign or shows on the whole wizard, so none can be forgotten.</summary>
    [Fact]
    public void Everything_that_can_sit_on_a_wizard_shows_in_the_ring()
    {
        foreach (var kind in Enum.GetValues<CombatantEffectKind>())
        {
            var look = ArenaSigns.Of(Views.Wizard(0, 0, "fire", Fx(kind, 0.3, "fire") with { To = "ice" }));
            bool whole = look.IsStunned || look.HasGoodAura || look.HasBadAura || look.HasForm;
            Assert.True(whole != (look.Signs.Count == 1), kind.ToString());
            Assert.Equal(kind is CombatantEffectKind.Stun or CombatantEffectKind.Aura or CombatantEffectKind.Form, whole);
        }
        Assert.Same(ArenaLook.Nothing, ArenaSigns.Of(Views.Wizard(0, 0, "fire", Fx(CombatantEffectKind.Blade, 0.3)) with { IsDefeated = true }));
    }

    [Fact]
    public void A_blade_a_weakness_a_shield_and_a_trap_have_shapes_of_their_own_and_protection_shows()
    {
        var signs = new[] { CombatantEffectKind.Blade, CombatantEffectKind.Weakness, CombatantEffectKind.Shield, CombatantEffectKind.Trap }.Select(k => ArenaSigns.Of(Fx(k, 0.3, "fire"))!).ToArray();
        Assert.Equal(4, signs.Select(s => s.Frame).Distinct().Count());
        var plain = ArenaSigns.Of(Fx(CombatantEffectKind.Blade, 0.3, "fire"))!;
        var safe = ArenaSigns.Of(Fx(CombatantEffectKind.Blade, 0.3, "fire") with { Protected = true })!;
        Assert.True(safe.IsProtected);
        Assert.NotEqual(plain.Look, safe.Look);
        Assert.NotEqual(plain.Look, ArenaSigns.Of(Fx(CombatantEffectKind.Blade, 0.3, "ice"))!.Look);
    }

    // ---- going round ----

    private static ArenaSign Blade(double percent, string school = "fire") => ArenaSigns.Of(Fx(CombatantEffectKind.Blade, percent, school))!;

    [Fact]
    public void Signs_go_round_at_equal_distance_and_the_first_look_has_no_motion()
    {
        var orbit = new SignOrbit(0);
        orbit.Set(new[] { Blade(0.3), Blade(0.35), Blade(0.4), Blade(0.45) });
        Assert.False(orbit.IsBusy);
        var angles = orbit.Places().Select(p => p.Angle).Order().ToArray();
        Assert.All(angles.Zip(angles.Skip(1)), p => Assert.Equal(Math.PI / 2, p.Second - p.First, 6));
        orbit.Tick(100);
        Assert.True(orbit.Places().Min(p => p.Angle) is > 0 and < 0.1);
        Assert.Equal(orbit.Places().Select(p => Math.Sin(p.Angle)).Order(), orbit.Places().Select(p => Math.Sin(p.Angle)));      // far to near
    }

    [Fact]
    public void A_new_sign_pops_in_a_used_one_bursts_and_the_others_close_the_gap()
    {
        var orbit = new SignOrbit(0);
        orbit.Set(new[] { Blade(0.3), Blade(0.35) });
        orbit.Set(new[] { Blade(0.3), Blade(0.35), Blade(0.4) });
        Assert.Equal(0, orbit.Places().Single(p => p.Sign.Key == Blade(0.4).Key).Coming);
        Assert.Equal(2, orbit.Places().Count(p => p.Coming == 1));
        for (int i = 0; i < 100; i++) orbit.Tick(16);
        Assert.False(orbit.IsBusy);

        orbit.Set(new[] { Blade(0.35), Blade(0.4) });
        Assert.Equal((2, 3), (orbit.Count, orbit.Places().Count));
        orbit.Tick(100);
        Assert.InRange(orbit.Places().Single(p => p.Sign.Key == Blade(0.3).Key).Going, 0.2, 0.3);
        for (int i = 0; i < 100; i++) orbit.Tick(16);
        var left = orbit.Places();
        Assert.Equal(2, left.Count);
        Assert.Equal(Math.PI, Math.Abs(left[0].Angle - left[1].Angle), 2);
    }

    [Fact]
    public void Of_two_that_are_the_same_only_one_goes_and_at_once_nothing_moves()
    {
        var orbit = new SignOrbit();
        orbit.Set(new[] { Blade(0.3), Blade(0.3) });
        orbit.Set(new[] { Blade(0.3) });
        Assert.Equal((1, 2), (orbit.Count, orbit.Places().Count));
        orbit.Set(new[] { Blade(0.3), Blade(0.4) }, atOnce: true);
        Assert.False(orbit.IsBusy);
        Assert.Equal(2, orbit.Places().Count);
    }

    // ---- the ball ----

    [Fact]
    public void The_ball_runs_to_the_new_health_shakes_at_a_blow_and_shines_at_a_heal()
    {
        var ball = new BallMotion();
        Assert.False(ball.Set(2000, 2000));
        Assert.Equal((2000, 1.0, 0.0), (ball.Health, ball.Level, ball.Shake));
        ball.Set(1200, 2000);
        Assert.Equal(2000, ball.Health);
        Assert.True(ball.Shake > 0.5);
        ball.Tick(100);
        Assert.InRange(ball.Health, 1201, 1999);
        for (int i = 0; i < 100; i++) ball.Tick(16);
        Assert.Equal((1200, 0.6, 0.0), (ball.Health, ball.Level, ball.Shake));
        ball.Set(1500, 2000);
        Assert.Equal((1.0, 0.0), (ball.Shine, ball.Shake));
    }

    [Fact]
    public void It_cracks_once_below_a_quarter()
    {
        var ball = new BallMotion();
        ball.Set(2000, 2000);
        Assert.False(ball.Set(500, 2000));
        Assert.False(ball.IsCracked);
        Assert.True(ball.Set(499, 2000));
        Assert.True(ball.IsCracked);
        Assert.False(ball.Set(300, 2000));
        Assert.False(ball.Set(1000, 2000));
        Assert.False(ball.IsCracked);
        Assert.True(ball.Set(100, 2000));
        Assert.False(ball.Set(0, 2000));
        Assert.True(ball.IsEmpty && !ball.IsCracked);
        Assert.False(new BallMotion().Set(10, 2000));      // it was like that before anybody looked
    }

    // ---- a spell on its way ----

    [Fact]
    public void Until_a_spell_lands_everybody_looks_as_before_only_the_pips_are_paid()
    {
        var me = Views.Wizard(0, 0, "fire", Fx(CombatantEffectKind.Blade, 0.35, "fire"));
        var foe = Views.Wizard(1, 0, "ice", Fx(CombatantEffectKind.Shield, -0.5, "fire"));
        var before = Views.Duel(me, foe);
        var after = Views.Duel(me with { PlainPips = 0, PowerPips = 0, Effects = Array.Empty<CombatantEffect>() }, foe with { Health = 400, Effects = Array.Empty<CombatantEffect>() });
        var shown = CastViews.UntilContact(new DuelStep.Cast(me.Seat, Views.Spell("fire"), false, CastOutcome.Resolved, Array.Empty<CastHit>(), 0) { Before = before, After = after });
        Assert.Equal((1000, 1), (shown[foe.Seat].Health, shown[foe.Seat].Effects.Count));
        Assert.Equal((0, 0, 1), (shown.Player.PlainPips, shown.Player.PowerPips, shown.Player.Effects.Count));

        // A card that gives pips: they come when it lands.
        var richer = Views.Duel(me with { PlainPips = 5 }, foe);
        shown = CastViews.UntilContact(new DuelStep.Cast(me.Seat, Views.Spell("fire"), false, CastOutcome.Resolved, Array.Empty<CastHit>(), 0) { Before = before, After = richer });
        Assert.Equal(2, shown.Player.PlainPips);
    }
}
