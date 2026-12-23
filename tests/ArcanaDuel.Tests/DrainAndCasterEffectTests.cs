using ArcanaDuel.Core;
using Kind = ArcanaDuel.Core.CombatantEffectKind;

namespace ArcanaDuel.Tests;

/// <summary>Drains, effects that land on the caster of an attack, and the read-only list of effects on a wizard.</summary>
public class DrainAndCasterEffectTests
{
    private static readonly string[] Death = ["death"];

    private static Spell Drain(int amount, TargetMode mode = TargetMode.SingleEnemy) =>
        new("drain", "drain", "death", 0, 1.0, mode, [new DamageEffect(amount) { DrainPercent = 0.5 }]);

    private static CastResult Cast(Combatant caster, Spell spell, Combatant[] targets, bool treasure = false, params double[] rolls)
    {
        var rng = new ScriptedRandom(rolls.Length == 0 ? [0.0] : rolls);
        var result = new TurnResolver(rng).CastAt(new DuelState([caster], targets), caster, spell, targets, treasure);
        Assert.Equal(0, rng.Remaining);
        return result;
    }

    /// <summary>A death wizard with 1000 health that has lost 500 of it.</summary>
    private static Combatant Hurt(double crit = 0.0)
    {
        var c = new Combatant("caster", "death", 1000, critChance: crit);
        Cast(new Combatant("other", "fire", 1), new Spell("hit", "hit", "fire", 0, 1.0, new DamageEffect(500)), [c]);
        Assert.Equal(500, c.Health);
        return c;
    }

    [Fact]
    public void A_drain_heals_the_caster_for_half_of_the_damage_after_blades_and_shields()
    {
        // Blade +40% and shield -50%: 160 x 1.4 x 0.5 = 112. The caster gets 56. Control: without DrainPercent it gets nothing.
        foreach (double percent in new[] { 0.5, 0.0 })
        {
            var caster = Hurt();
            var foe = new Combatant("foe", "life", 1000);
            Cast(caster, new Spell("b", "b", "death", 0, 1.0, new BladeEffect(0.4, Death)), [caster]);
            Cast(foe, new Spell("s", "s", "life", 0, 1.0, new ShieldEffect(0.5, Death)), [foe]);
            var spell = new Spell("d", "d", "death", 0, 1.0, new DamageEffect(160) { DrainPercent = percent });
            var result = Cast(caster, spell, [foe]);
            Assert.Equal(888, foe.Health);
            Assert.Equal(percent > 0 ? 556 : 500, caster.Health);
            Assert.Equal(percent > 0 ? 56 : 0, result.CasterHealing);
            Assert.Equal(0, result.TotalHealing);      // that is healing done to the target
        }
    }

    [Fact]
    public void A_drain_on_every_enemy_heals_for_each_hit_a_crit_counts_and_an_odd_half_rounds_up()
    {
        // 335 to each of two: 167.5 rounds to 168, twice = 336. With a crit on both (one roll for the cast, 0.0 < 0.5): 670 each, 335 each = 670, but
        // only 500 was missing.
        var caster = Hurt();
        var result = Cast(caster, Drain(335, TargetMode.AllEnemies), [new Combatant("a", "life", 1000), new Combatant("b", "life", 1000)]);
        Assert.Equal(new[] { 168, 168 }, result.Targets.Select(t => t.Drained));
        Assert.Equal(836, caster.Health);

        caster = Hurt(crit: 0.5);
        result = Cast(caster, Drain(335, TargetMode.AllEnemies), [new Combatant("a", "life", 1000), new Combatant("b", "life", 1000)], rolls: [0.0, 0.0]);
        Assert.Equal(new[] { 335, 165 }, result.Targets.Select(t => t.Drained));
        Assert.Equal(1000, caster.Health);
        Assert.Equal(500, result.CasterHealing);
    }

    [Fact]
    public void Effects_for_the_caster_land_on_the_caster_once_and_only_if_the_spell_lands()
    {
        // "Damage, then a shield on you": two enemies hit, one shield. A fizzle (roll 0.9 >= 0.8) gives nothing.
        var spell = new Spell("g", "g", "fire", 0, 0.8, TargetMode.AllEnemies, [new DamageEffect(100)])
        {
            CasterEffects = [new ShieldEffect(0.7, ["ice"]), new HealEffect(30)],
        };
        var caster = Hurt();
        Combatant[] foes = [new("a", "life", 1000), new("b", "life", 1000)];
        Assert.False(Cast(caster, spell, foes, rolls: 0.9).Landed);
        Assert.Empty(caster.Effects);

        var result = Cast(caster, spell, foes);
        var shield = Assert.Single(caster.Effects);
        Assert.Equal((Kind.Shield, -0.7, "g"), (shield.Kind, shield.Percent, shield.SpellId));
        Assert.Equal(new[] { "ice" }, shield.Schools);
        Assert.Equal(530, caster.Health);
        Assert.Equal(30, result.CasterHealing);
        Assert.All(foes, f => { Assert.Equal(900, f.Health); Assert.Empty(f.Effects); });
    }

    [Fact]
    public void A_big_trap_on_the_target_can_come_with_a_small_one_on_the_caster()
    {
        // +70% on the foe, +30% on the caster. Both are then hit for 100: 170 and 130.
        var spell = new Spell("f", "f", "death", 0, 1.0, TargetMode.SingleEnemy, [new TrapEffect(0.7)]) { CasterEffects = [new TrapEffect(0.3)] };
        var caster = new Combatant("caster", "death", 1000);
        var foe = new Combatant("foe", "life", 1000);
        Cast(caster, spell, [foe]);
        var hit = new Spell("hit", "hit", "fire", 0, 1.0, new DamageEffect(100));
        Cast(caster, hit, [foe]);
        Cast(foe, hit, [caster]);
        Assert.Equal((870, 830), (caster.Health, foe.Health));
    }

    [Fact]
    public void Damage_and_reshuffle_are_refused_as_effects_for_the_caster()
    {
        foreach (SpellEffect bad in new SpellEffect[] { new DamageEffect(1), new DotEffect(1, 1), new ReshuffleEffect() })
            Assert.Throws<ArgumentException>(() => new Spell("x", "x", "fire", 0, 1.0, new DamageEffect(1)) { CasterEffects = [bad] });
    }

    [Fact]
    public void Effects_lists_everything_on_a_wizard_as_a_copy()
    {
        var c = new Combatant("c", "fire", 1000);
        Assert.Empty(c.Effects);
        Cast(c, new Spell("all", "all", "fire", 0, 1.0, TargetMode.Self,
        [
            new DotEffect(70, 3), new BladeEffect(0.35, ["fire"]), new WeaknessEffect(0.25), new ShieldEffect(0.5, ["storm", "ice"]), new TrapEffect(0.3),
            new HotEffect(40, 4), new AuraEffect(0.15, -0.2, 4), new StunEffect(),
        ]), [c], treasure: true);
        var all = c.Effects;
        Assert.Equal(new[]
        {
            (Kind.Blade, 0.35, "fire", 0, 1), (Kind.Weakness, -0.25, "", 0, 1), (Kind.Shield, -0.5, "ice,storm", 0, 1), (Kind.Trap, 0.3, "", 0, 1),
            // The burn comes before the blade on this card, so it stays 70.
            (Kind.DamageOverTime, 0.0, "fire", 70, 3), (Kind.HealOverTime, 0.0, "", 40, 4), (Kind.Aura, 0.15, "", 0, 4),
            (Kind.Stun, 0.0, "", 0, 1), (Kind.StunBlock, 0.0, "", 0, 1),
        }, all.Select(e => (e.Kind, e.Percent, string.Join(",", e.Schools), e.Amount, e.Remaining)));
        Assert.Equal(-0.2, all.Single(e => e.Kind == Kind.Aura).IncomingPercent);
        Assert.All(all.Take(4), e => Assert.True(e is { SpellId: "all", FromTreasure: true }));

        // The list does not change when the duel goes on.
        Cast(c, new Spell("hit", "hit", "fire", 0, 1.0, new DamageEffect(5000)), [c]);
        Assert.Equal(9, all.Count);
        Assert.Empty(c.Effects);
    }

    [Fact]
    public void CharmsFor_and_WardsFor_name_exactly_what_the_next_hit_uses_and_use_up_nothing()
    {
        // Caster: fire blade twice (same card: one waits), an ice blade (other school), a universal weakness.
        // Foe: fire trap, universal shield, ice shield. The hit is Fire: 100 x 1.35 x 0.75 x 0.5 x 1.3 = 65.8 -> 66.
        var caster = new Combatant("caster", "fire", 1000);
        var foe = new Combatant("foe", "ice", 1000);
        Spell One(string id, SpellEffect e) => new(id, id, "fire", 0, 1.0, TargetMode.Self, [e]);
        foreach (var s in new[] { One("fb", new BladeEffect(0.35, ["fire"])), One("fb", new BladeEffect(0.35, ["fire"])), One("ib", new BladeEffect(0.4, ["ice"])), One("w", new WeaknessEffect(0.25)) })
            Cast(caster, s, [caster]);
        foreach (var s in new[] { One("ft", new TrapEffect(0.3, ["fire"])), One("us", new ShieldEffect(0.5)), One("is", new ShieldEffect(0.7, ["ice"])) })
            Cast(caster, s, [foe]);

        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(new[] { "w", "fb" }, caster.CharmsFor("fire").Select(e => e.SpellId));
            Assert.Equal(new[] { "us", "ft" }, foe.WardsFor("fire").Select(e => e.SpellId));
        }
        Cast(caster, new Spell("hit", "hit", "fire", 0, 1.0, new DamageEffect(100)), [foe]);
        Assert.Equal(934, foe.Health);
        Assert.Equal(new[] { "fb", "ib" }, caster.Effects.Select(e => e.SpellId));
        Assert.Equal(new[] { "is" }, foe.Effects.Select(e => e.SpellId));
    }

    [Fact]
    public void A_damage_tick_names_its_school_and_a_healing_tick_does_not()
    {
        var a = new Combatant("a", "fire", 1000);
        var b = new Combatant("b", "ice", 1000);
        var burn = new Spell("burn", "burn", "fire", 0, 1.0, TargetMode.SingleEnemy, [new DotEffect(50, 1), new HotEffect(10, 1)]);
        var events = W3Kit.Run(a, new W3Kit.Old(DuelAction.Cast(burn, b)), b, new W3Kit.Old(), 1, DuelFormat.PvE, 0.0);
        Assert.Equal(new[] { (50, false, "fire"), (10, true, "") },
            events.OfType<DuelEvent.OverTimeTicked>().Select(t => (t.Amount, t.IsHeal, t.SchoolId)));
    }

    [Fact]
    public void Healing_past_full_health_is_told_apart_and_changes_no_other_number()
    {
        // A drain of 335 from each of two is 168 + 168 = 336. The caster has all its health, then misses 100 of it.
        Combatant[] Foes() => [new("a", "life", 1000), new("b", "life", 1000)];
        var full = new Combatant("caster", "death", 1000);
        var result = Cast(full, Drain(335, TargetMode.AllEnemies), Foes());
        Assert.Equal((1000, 0, 336), (full.Health, result.CasterHealing, result.Overheal[full]));

        var short100 = new Combatant("caster", "death", 1000);
        Cast(new Combatant("other", "fire", 1), new Spell("hit", "hit", "fire", 0, 1.0, new DamageEffect(100)), [short100]);
        result = Cast(short100, Drain(335, TargetMode.AllEnemies), Foes());
        Assert.Equal((1000, 100, 236), (short100.Health, result.CasterHealing, result.Overheal[short100]));

        // A heal of 700 on somebody who misses 500, with 300 for its caster, who misses none.
        var (hurt, healer) = (Hurt(), new Combatant("healer", "life", 1000));
        var both = new Spell("both", "both", "life", 0, 1.0, TargetMode.SelfOrAlly, [new HealEffect(700)]) { CasterEffects = [new HealEffect(300)] };
        var rng = new ScriptedRandom(0.0);
        result = new TurnResolver(rng).CastAt(new DuelState([healer, hurt], [new Combatant("foe", "fire", 1)]), healer, both, [hurt]);
        Assert.Equal((1000, 500, 200), (hurt.Health, result.TotalHealing, result.Overheal[hurt]));
        Assert.Equal((1000, 0, 300), (healer.Health, result.CasterHealing, result.Overheal[healer]));

        // CONTROL: nothing over, nothing told.
        Assert.Empty(Cast(Hurt(), Drain(335), [new Combatant("a", "life", 1000)]).Overheal);
    }
}
