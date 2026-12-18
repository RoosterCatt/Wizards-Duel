using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Item 12 (user ruling 2026-12-18, N-q4): in a PvE duel, if a winning-side wizard's cast wipes the
/// last enemy mid-round, that side's not-yet-resolved planned heals on its own side
/// still land before the duel ends. Casts that could hit an enemy do not. Hand-worked rolls,
/// with controls for both failure directions.</summary>
public class HealBeforeDeathTests
{
    private static Combatant Wizard(string name) => new(name, "fire", 1000);

    [Fact]
    public void A_queued_self_heal_still_lands_when_the_killing_cast_wipes_the_last_enemy()
    {
        // Team A (goes first): w0 kills the lone enemy; wHeal, later in order, has a self-heal queued;
        // wAttack, later still, has an enemy hit queued. Order = w0(0), wHeal(1), wAttack(2), enemy(3).
        var w0 = Wizard("w0");
        var wHeal = Wizard("wHeal");
        var wAttack = Wizard("wAttack");
        var enemy = Wizard("enemy");
        wHeal.StartAt(400);                                   // hurt, so a 500 heal is visible (-> 900)

        var controllers = new Dictionary<Combatant, IDuelController>
        {
            [w0] = new W3Kit.Old(DuelAction.Cast(W3Kit.Kill, enemy)),      // SingleEnemy: 5000 dmg wipes the enemy
            [wHeal] = new W3Kit.Old(DuelAction.Cast(W3Kit.Mend, wHeal)),   // SelfOrAlly heal: own-side only
            [wAttack] = new W3Kit.Old(DuelAction.Cast(W3Kit.Hit, enemy)),  // SingleEnemy: must NOT resolve post-wipe
            [enemy] = new W3Kit.Old(),
        };

        // Exactly two landing casts roll accuracy: Kill (w0) then the queued Mend (wHeal). The enemy hit is
        // gated out and rolls nothing. ScriptedRandom.Remaining must be 0 -> proves the heal rolled once and
        // nothing else did. (If the heal failed to land, only one roll is consumed and W3Kit.Go's
        // Assert.Equal(0, Remaining) fails -> a built-in control against the heal being skipped.)
        var events = W3Kit.Go(new DuelState([w0, wHeal, wAttack], [enemy]), controllers, rounds: 1,
            DuelFormat.PvE, start: 0, rolls: new[] { 0.0, 0.0 });

        Assert.True(enemy.IsDefeated);
        Assert.Equal(900, wHeal.Health);                      // the queued self-heal landed

        // The heal was cast after the enemy fell and before the duel ended.
        int enemyDown = events.FindIndex(e => e is DuelEvent.Defeated d && d.Combatant == enemy);
        int healCast = events.FindIndex(e => e is DuelEvent.SpellCast s && s.Result.Caster == wHeal && s.Result.Spell.Id == "mend");
        int over = events.FindIndex(e => e is DuelEvent.DuelOver);
        Assert.True(enemyDown >= 0 && healCast > enemyDown && over > healCast);

        // Tight gate: the enemy-targeting queued hit never reached the cast path -> no event for it at all.
        Assert.DoesNotContain(events, e => e is DuelEvent.SpellCast s && s.Result.Caster == wAttack);
        Assert.DoesNotContain(events, e => e is DuelEvent.Passed p && p.Combatant == wAttack);
    }

    [Fact]
    public void Control_a_queued_enemy_hit_does_not_resolve_after_the_wipe()
    {
        // Same shape, but the later wizard's queued cast is an enemy hit, not a heal. At the wipe there is no
        // own-side-only cast left, so nothing new resolves: health is untouched and only the killing cast rolls.
        var w0 = Wizard("w0");
        var wLate = Wizard("wLate");
        var enemy = Wizard("enemy");
        wLate.StartAt(400);

        var controllers = new Dictionary<Combatant, IDuelController>
        {
            [w0] = new W3Kit.Old(DuelAction.Cast(W3Kit.Kill, enemy)),
            [wLate] = new W3Kit.Old(DuelAction.Cast(W3Kit.Hit, enemy)),
            [enemy] = new W3Kit.Old(),
        };

        var events = W3Kit.Go(new DuelState([w0, wLate], [enemy]), controllers, rounds: 1,
            DuelFormat.PvE, start: 0, rolls: new[] { 0.0 });    // only Kill rolls; a stray cast would need a 2nd roll

        Assert.True(enemy.IsDefeated);
        Assert.Equal(400, wLate.Health);                        // untouched: no heal, no own-side cast queued
        Assert.DoesNotContain(events, e => e is DuelEvent.SpellCast s && s.Result.Caster == wLate);
        Assert.DoesNotContain(events, e => e is DuelEvent.Passed p && p.Combatant == wLate);
    }

    [Fact]
    public void Control_a_queued_spell_on_the_own_side_that_heals_nobody_does_not_resolve_after_the_wipe()
    {
        // Only heals still land (they carry health into the next fight). A card on the own side without a heal would do nothing any more.
        var w0 = Wizard("w0");
        var wLate = Wizard("wLate");
        var enemy = Wizard("enemy");
        var noHeal = new Spell("no-heal", "no-heal", "fire", 0, 1.0, TargetMode.Self, new SpellEffect[] { new ReshuffleEffect() });

        var controllers = new Dictionary<Combatant, IDuelController>
        {
            [w0] = new W3Kit.Old(DuelAction.Cast(W3Kit.Kill, enemy)),
            [wLate] = new W3Kit.Old(DuelAction.Cast(noHeal, wLate)),
            [enemy] = new W3Kit.Old(),
        };

        var events = W3Kit.Go(new DuelState([w0, wLate], [enemy]), controllers, rounds: 1,
            DuelFormat.PvE, start: 0, rolls: new[] { 0.0 });    // only Kill rolls

        Assert.True(enemy.IsDefeated);
        Assert.DoesNotContain(events, e => e is DuelEvent.SpellCast s && s.Result.Caster == wLate);
    }
}
