using ArcanaDuel.Core;
using Kind = ArcanaDuel.Core.CombatantEffectKind;

namespace ArcanaDuel.Tests;

/// <summary>Hits of several schools, parts on other targets, auras and globals on any number, charms for healing, accuracy and
/// pierce, wards for damage over time, removals of everything, long stuns and stun blocks. Every number is worked out by hand.</summary>
public class SchoolsGlobalsCharmsTests
{
    private static Spell Hit(int amount, string school = "fire") => new("hit", "hit", school, 0, 1.0, new DamageEffect(amount));

    private static Spell On(TargetMode mode, params SpellEffect[] effects) => new("s", "s", "fire", 0, 1.0, mode, effects);

    /// <summary>The same spell under another id, so that its charms are not identical to another's.</summary>
    private static Spell Named(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SelfOrAlly, effects);

    private static Combatant Fire(double crit = 0, double pierce = 0) => new("caster", "fire", 1000, critChance: crit, pierce: pierce);

    private static Combatant Foe(string name = "foe", double block = 0, IReadOnlyDictionary<string, double>? resist = null) =>
        new(name, "life", 1000, blockChance: block, resist: resist);

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, Combatant[] targets, params double[] rolls)
    {
        var rng = new ScriptedRandom(rolls.Length == 0 ? [0.0] : rolls);
        var result = new TurnResolver(rng).CastAt(duel, caster, spell, targets);
        Assert.Equal(0, rng.Remaining);
        return result;
    }

    // ---- several schools in one spell ----

    [Fact]
    public void Each_hit_of_a_spell_with_several_schools_has_its_own_traps_and_resist_and_shares_the_blade_for_any_school()
    {
        // A balance spell: 230 fire, 230 ice, 230 storm. Blade +20% for any school on all three; blade +50% fire on the first;
        // a storm trap +25% on the third; the target resists ice by half.
        // 230 x 1.2 x 1.5 = 414. 230 x 1.2 x 0.5 = 138. 230 x 1.2 x 1.25 = 345. Together 897.
        var caster = Fire();
        var foe = Foe(resist: new Dictionary<string, double> { ["ice"] = 0.5 });
        var duel = new DuelState([caster], [foe]);
        Cast(duel, caster, Named("any", new BladeEffect(0.2)), [caster]);
        Cast(duel, caster, Named("fire", new BladeEffect(0.5, ["fire"])), [caster]);
        Cast(duel, caster, Named("life", new BladeEffect(0.5, ["life"])), [caster]);
        Cast(duel, caster, On(TargetMode.SingleEnemy, new TrapEffect(0.25, ["storm"])), [foe]);

        var heads = new Spell("heads", "heads", "balance", 0, 1.0, TargetMode.SingleEnemy,
            [new DamageEffect(230) { School = "fire" }, new DamageEffect(230) { School = "ice" }, new DamageEffect(230) { School = "storm" }]);
        Assert.Equal(897, Cast(duel, caster, heads, [foe]).Targets[0].DamageDealt);
        Assert.Equal(["life"], Assert.Single(caster.Effects).Schools);     // the control: the life blade stays
        Assert.Empty(foe.Effects);
    }

    [Fact]
    public void A_balance_aura_counts_for_a_balance_spell_with_a_fire_hit_and_a_fire_aura_does_not()
    {
        foreach (var (school, expected) in new[] { ("balance", 125), ("fire", 100) })
        {
            var caster = Fire();
            var foe = Foe();
            var duel = new DuelState([caster], [foe]);
            Cast(duel, caster, On(TargetMode.Self, new AuraEffect([new Modifier(Stat.Damage, 0.25, school)], 4)), [caster]);
            var spell = new Spell("b", "b", "balance", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100) { School = "fire" }]);
            Assert.Equal(expected, Cast(duel, caster, spell, [foe]).Targets[0].DamageDealt);
        }
    }

    [Fact]
    public void An_aura_on_damage_taken_goes_by_the_school_of_the_hit()
    {
        // Takes 35% more fire: 100 fire -> 135, 100 ice -> 100.
        var caster = Fire();
        var foe = Foe();
        var duel = new DuelState([caster], [foe]);
        Cast(duel, caster, On(TargetMode.SingleEnemy, new AuraEffect([new Modifier(Stat.Damage, 0.35, "fire", Incoming: true)], 4)), [foe]);
        Assert.Equal(135, Cast(duel, caster, Hit(100), [foe]).Targets[0].DamageDealt);
        Assert.Equal(100, Cast(duel, caster, Hit(100, "ice"), [foe]).Targets[0].DamageDealt);
    }

    // ---- a further part on others ----

    [Fact]
    public void A_further_part_hits_every_enemy_with_the_same_blade_and_rolls_a_critical_once_and_a_block_once_on_each()
    {
        // 800 to one and 330 to all, blade +10%, critical x2: one critical roll for the cast (N-q46). The first target blocks (roll 0.0), the second does not (0.9).
        // First: 880 + 363 = 1243, capped by nothing in the number, so it falls. Second: 330 x 1.1 x 2 = 726.
        var caster = Fire(crit: 0.5);
        var a = new Combatant("a", "life", 2000, blockChance: 0.5);
        var b = Foe("b", block: 0.5);
        var duel = new DuelState([caster], [a, b]);
        Cast(duel, caster, Named("blade", new BladeEffect(0.1)), [caster]);
        var serpent = new Spell("x", "x", "fire", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(800)])
        { Also = [new SpellPart(TargetMode.AllEnemies, [new DamageEffect(330)])] };
        var result = Cast(duel, caster, serpent, [a], 0.0, 0.0, 0.0, 0.9);      // accuracy, the critical, block a, block b
        Assert.Equal([(1243, true, false), (726, false, true)], result.Targets.Select(t => (t.DamageDealt, t.WasBlocked, t.WasCrit)));
        Assert.Empty(caster.Effects);
    }

    [Fact]
    public void A_further_part_can_come_first_so_that_the_hit_already_meets_what_it_left()
    {
        var (caster, a, b) = (Fire(), Foe("a"), Foe("b"));
        var duel = new DuelState([caster], [b, a]);
        Spell Sea(bool first) => Hit(400) with { Also = [new SpellPart(TargetMode.AllEnemies, [new TrapEffect(0.3, ["fire"])]) { First = first }] };
        var result = Cast(duel, caster, Sea(true), [a], 0.0);
        Assert.Equal([("a", 520), ("b", 0)], result.Targets.Select(t => (t.Target.Name, t.DamageDealt)));     // 400 x 1.3, and the aimed one is still told first
        Assert.Empty(a.Effects);
        Assert.Equal(0.3, Assert.Single(b.Effects).Percent);
        Assert.Equal(400, Cast(duel, caster, Sea(false), [a], 0.0).Targets[0].DamageDealt);                   // control: afterwards it is too late
        Assert.Single(a.Effects);
    }

    [Fact]
    public void A_further_part_cannot_be_aimed_at_one_target()
    {
        Assert.Throws<ArgumentException>(() => Hit(1) with { Also = [new SpellPart(TargetMode.SingleEnemy, [new DamageEffect(1)])] });
    }

    // ---- globals ----

    [Fact]
    public void A_global_counts_for_both_sides_until_another_takes_its_place()
    {
        var caster = Fire();
        var foe = Foe();
        var duel = new DuelState([caster], [foe]);
        Spell Global(string id, string school) => new(id, id, school, 0, 1.0, new GlobalEffect([new Modifier(Stat.Damage, 0.25, school)]));

        Cast(duel, caster, Global("hot", "fire"), [caster]);
        Assert.Equal("hot", duel.Global!.SpellId);
        Assert.Equal(125, Cast(duel, caster, Hit(100), [foe]).Targets[0].DamageDealt);
        Assert.Equal(125, Cast(duel, foe, Hit(100), [caster]).Targets[0].DamageDealt);
        Assert.Equal(100, Cast(duel, foe, Hit(100, "ice"), [caster]).Targets[0].DamageDealt);

        Cast(duel, foe, Global("cold", "ice"), [foe]);
        Assert.Equal(100, Cast(duel, caster, Hit(100), [foe]).Targets[0].DamageDealt);
        Assert.Equal(125, Cast(duel, caster, Hit(100, "ice"), [foe]).Targets[0].DamageDealt);
    }

    [Fact]
    public void A_global_on_healing_changes_heals_and_heals_over_time_but_not_drains()
    {
        // Healing -50%: a heal of 200 gives 100; a drain of 200 still gives 100.
        var caster = new Combatant("caster", "death", 1000);
        var foe = Foe();
        var duel = new DuelState([caster], [foe]);
        Cast(duel, foe, Hit(500), [caster]);
        Cast(duel, caster, new Spell("gloom", "gloom", "death", 0, 1.0, new GlobalEffect([new Modifier(Stat.Healing, -0.5)])), [caster]);
        Assert.Equal(100, Cast(duel, caster, Named("heal", new HealEffect(200)), [caster]).Targets[0].HealingDone);
        Cast(duel, caster, new Spell("drain", "drain", "death", 0, 1.0, new DamageEffect(200) { DrainPercent = 0.5 }), [foe]);
        Assert.Equal(700, caster.Health);
        Cast(duel, caster, Named("hot", new HotEffect(60, 3)), [caster]);
        Assert.Equal(30, caster.Effects.Single(e => e.Kind == Kind.HealOverTime).Amount);
    }

    [Fact]
    public void Auras_and_globals_add_to_accuracy_critical_and_pierce()
    {
        // Accuracy 70% + 10% aura + 5% global = 85%: a roll of 0.84 lands, 0.86 fizzles. Critical 0 + 20% = 20%: 0.19 is one.
        // Pierce 10% of a 50% shield: 100 x 2 x 0.6 = 120.
        foreach (double roll in new[] { 0.84, 0.86 })
        {
            var caster = Fire();
            var foe = Foe();
            var duel = new DuelState([caster], [foe]);
            Cast(duel, caster, On(TargetMode.Self, new AuraEffect([new Modifier(Stat.Accuracy, 0.10), new Modifier(Stat.Pierce, 0.10)], 4)), [caster]);
            Cast(duel, caster, On(TargetMode.Self, new GlobalEffect([new Modifier(Stat.Accuracy, 0.05), new Modifier(Stat.Critical, 0.20)])), [caster]);
            Cast(duel, foe, Named("shield", new ShieldEffect(0.5)), [foe]);
            var spell = new Spell("h", "h", "fire", 0, 0.70, new DamageEffect(100));
            if (roll < 0.85) Assert.Equal(120, Cast(duel, caster, spell, [foe], roll, 0.19).Targets[0].DamageDealt);
            else Assert.Equal(CastOutcome.Fizzled, Cast(duel, caster, spell, [foe], roll).Outcome);
        }
    }

    [Fact]
    public void A_change_for_the_casters_school_is_fixed_when_it_is_cast()
    {
        // A fire wizard's curse: the target takes 70% more from the next fire hit, whatever school the card is.
        var caster = Fire();
        var foe = Foe();
        var duel = new DuelState([caster], [foe]);
        Cast(duel, caster, new Spell("m", "m", "myth", 0, 1.0, new TrapEffect(0.7, [Spell.CasterSchool])), [foe]);
        Assert.Equal(["fire"], Assert.Single(foe.Effects).Schools);
        Assert.Equal(170, Cast(duel, caster, Hit(100), [foe]).Targets[0].DamageDealt);

        Cast(duel, caster, new Spell("j", "j", "storm", 0, 1.0, TargetMode.SingleEnemy,
            [new AuraEffect([new Modifier(Stat.Damage, 0.35, Spell.CasterSchool, Incoming: true)], 4)]), [foe]);
        Assert.Equal(135, Cast(duel, caster, Hit(100), [foe]).Targets[0].DamageDealt);
        Assert.Equal(100, Cast(duel, caster, Hit(100, "storm"), [foe]).Targets[0].DamageDealt);
    }

    // ---- charms for other numbers ----

    [Fact]
    public void An_accuracy_charm_is_used_up_by_the_attempt_even_when_it_fizzles()
    {
        // 100% - 35% = 65%: 0.64 lands, 0.66 fizzles, and the charm is gone either way.
        foreach (double roll in new[] { 0.64, 0.66 })
        {
            var caster = Fire();
            var foe = Foe();
            var duel = new DuelState([caster], [foe]);
            Cast(duel, foe, On(TargetMode.SingleEnemy, new CharmEffect(Stat.Accuracy, -0.35)), [caster]);
            Assert.Equal(roll < 0.65 ? CastOutcome.Resolved : CastOutcome.Fizzled, Cast(duel, caster, Hit(100), [foe], roll).Outcome);
            Assert.Empty(caster.Effects);
            Assert.Equal(CastOutcome.Resolved, Cast(duel, caster, Hit(100), [foe], 0.99).Outcome);
        }
    }

    [Fact]
    public void A_healing_charm_waits_for_a_heal_and_counts_for_all_of_it()
    {
        // +40%: an attack leaves it. A heal of 100 and 60 a round for 3 rounds: 140 and 84 a round.
        var caster = Fire();
        var foe = Foe();
        var duel = new DuelState([caster], [foe]);
        Cast(duel, foe, Hit(500), [caster]);
        Cast(duel, caster, Named("guide", new CharmEffect(Stat.Healing, 0.4)), [caster]);
        Cast(duel, caster, Hit(10), [foe]);
        Assert.Single(caster.Effects);
        Assert.Equal(140, Cast(duel, caster, Named("heal", new HealEffect(100), new HotEffect(60, 3)), [caster]).Targets[0].HealingDone);
        Assert.Equal((Kind.HealOverTime, 84), (Assert.Single(caster.Effects).Kind, caster.Effects[0].Amount));
    }

    [Fact]
    public void A_pierce_charm_goes_through_a_shield_once_and_only_for_its_school()
    {
        // Spear 30% fire, caster pierce 5%, shield 50%: 100 x (1 - 0.15) = 85. The ice hit before it leaves the spear alone.
        var caster = Fire(pierce: 0.05);
        var foe = Foe();
        var duel = new DuelState([caster], [foe]);
        Cast(duel, caster, Named("spear", new CharmEffect(Stat.Pierce, 0.3, ["fire"])), [caster]);
        Cast(duel, foe, Named("shield", new ShieldEffect(0.5, ["fire"])), [foe]);
        Assert.Equal(100, Cast(duel, caster, Hit(100, "ice"), [foe]).Targets[0].DamageDealt);
        Assert.Equal(85, Cast(duel, caster, Hit(100), [foe]).Targets[0].DamageDealt);
        Assert.Empty(caster.Effects);
    }

    // ---- damage over time ----

    [Fact]
    public void A_total_that_does_not_divide_is_rounded_only_at_the_very_end()
    {
        // 375 over 4 rounds = 93.75 a round. Ticks of 94, 94, 94, 94 against no ward (each rounded up from 93.75);
        // with a trap of +20% the first tick is 112.5, rounded to 113.
        var caster = Fire();
        var foe = Foe();
        var duel = new DuelState([caster], [foe]);
        Cast(duel, caster, On(TargetMode.SingleEnemy, new TrapEffect(0.2)), [foe]);
        var dot = DotEffect.Over(375, 4);
        Assert.Equal((94, 375, 93.75), (dot.PerTick, dot.Total, dot.Each));
        var ticks = Run(duel, DuelFormat.PvE, 4, (caster, [DuelAction.Cast(On(TargetMode.SingleEnemy, dot), foe)]), (foe, []))
            .OfType<DuelEvent.OverTimeTicked>().Select(t => t.Amount).ToArray();
        Assert.Equal([113, 94, 94, 94], ticks);
    }

    [Fact]
    public void A_trap_for_damage_over_time_lets_a_direct_hit_pass()
    {
        // Trap +40% for damage over time. A hit of 100 does 100 and leaves it; the tick of 50 does 70.
        var caster = Fire();
        var foe = Foe();
        var duel = new DuelState([caster], [foe]);
        Cast(duel, caster, On(TargetMode.SingleEnemy, new TrapEffect(0.4, ["fire"]) { OverTimeOnly = true }), [foe]);
        Assert.Equal(100, Cast(duel, caster, Hit(100), [foe]).Targets[0].DamageDealt);
        var ticks = Run(duel, DuelFormat.PvE, 2, (caster, [DuelAction.Cast(On(TargetMode.SingleEnemy, new DotEffect(50, 2)), foe)]), (foe, []))
            .OfType<DuelEvent.OverTimeTicked>().Select(t => t.Amount).ToArray();
        Assert.Equal([70, 50], ticks);
    }

    // ---- removals ----

    [Fact]
    public void Removals_take_the_newest_all_helpful_or_everything()
    {
        Combatant Loaded()
        {
            var c = Foe();
            var duel = new DuelState([Fire()], [c]);
            foreach (var e in new SpellEffect[] { new BladeEffect(0.3), new CharmEffect(Stat.Healing, 0.2), new WeaknessEffect(0.25), new ShieldEffect(0.5), new ShieldEffect(0.6), new TrapEffect(0.2) })
                Cast(duel, c, Named(e.ToString()!, e), [c]);
            return c;
        }
        string Left(Combatant c) => string.Join(" ", c.Effects.Select(e => e.Kind));
        var caster = Fire();
        (DispelKind, DispelReach, string)[] cases =
        [
            (DispelKind.Charm, DispelReach.Newest, "Blade Weakness Shield Shield Trap"),
            (DispelKind.Charm, DispelReach.AllHelpful, "Weakness Shield Shield Trap"),
            (DispelKind.Charm, DispelReach.All, "Shield Shield Trap"),
            (DispelKind.Ward, DispelReach.Newest, "Blade Charm Weakness Shield Trap"),
            (DispelKind.Ward, DispelReach.AllHelpful, "Blade Charm Weakness Trap"),
            (DispelKind.Ward, DispelReach.All, "Blade Charm Weakness"),
        ];
        foreach (var (kind, reach, expected) in cases)
        {
            var foe = Loaded();
            Cast(new DuelState([caster], [foe]), caster, On(TargetMode.SingleEnemy, new DispelEffect(kind, reach)), [foe]);
            Assert.Equal(expected, Left(foe));
        }
    }

    // ---- stuns ----

    [Fact]
    public void A_stun_of_two_rounds_costs_two_turns_and_leaves_one_block_against_the_computer()
    {
        var caster = Fire();
        var foe = Foe();
        var events = Run(new DuelState([caster], [foe]), DuelFormat.PvE, 3,
            (caster, [DuelAction.Cast(On(TargetMode.SingleEnemy, new StunEffect(2)), foe)]), (foe, []));
        Assert.Equal([PassReason.Stunned, PassReason.Stunned, PassReason.ChoseTo],
            events.OfType<DuelEvent.Passed>().Where(p => p.Combatant == foe).Select(p => p.Reason));
        Assert.Equal(1, foe.StunBlocks);
    }

    [Fact]
    public void In_pvp_a_stun_leaves_as_many_blocks_as_there_are_opponents_and_a_stun_block_card_gives_its_own()
    {
        Combatant a = Fire(), b = new("b", "ice", 1000), c = new("c", "ice", 1000), foe = Foe();
        var stun = On(TargetMode.SingleEnemy, new StunEffect());
        Run(new DuelState([a, b, c], [foe]), DuelFormat.PvPAlternating, 1, (a, [DuelAction.Cast(stun, foe)]), (b, []), (c, []), (foe, []));
        Assert.Equal(3, foe.StunBlocks);

        var friend = Fire();
        Cast(new DuelState([friend], [foe]), friend, Named("block", new StunBlockEffect(2)), [friend]);
        Assert.Equal(2, friend.StunBlocks);
        Assert.False(friend.StunnedNextAction);
    }

    private static List<DuelEvent> Run(DuelState duel, DuelFormat format, int rounds, params (Combatant Who, DuelAction[] Does)[] plans)
    {
        var events = new List<DuelEvent>();
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, plans.ToDictionary(p => p.Who, p => (IDuelController)new Script(p.Does)),
            maxRounds: rounds, format: format, startingTeam: 0, onEvent: events.Add);
        return events;
    }

    /// <summary>One action a turn, then passes.</summary>
    private sealed class Script(DuelAction[] actions) : IDuelController
    {
        private int _next;

        public DuelAction SelectAction(DuelState duel, Combatant actor) => _next < actions.Length ? actions[_next++] : DuelAction.Pass;
    }
}
