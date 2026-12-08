using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

public class AttackPreviewTests
{
    private static readonly Seat Me = new(0, 0), Foe = new(1, 0);
    private static readonly Spell FireHit = Attack("fire.flint-flick", "Flint Flick", "fire", 1, 65, 105);

    private static AttackPreviewResult Preview(Spell spell, CombatantEffect[]? mine = null, CombatantEffect[]? theirs = null,
        Seat? target = null) =>
        AttackPreview.For(OneVsOne(mine: mine, theirs: theirs), spell, target ?? Foe)!;

    [Fact]
    public void Base_numbers_and_the_matching_blades_traps_and_shields()
    {
        var blade = Blade(0.35, "fire.flare-edge", "fire");
        var trap = Trap(0.4, "fire.kindled-snare", "fire");
        var shield = Shield(-0.5, "ice.tidewall");   // universal
        var p = Preview(FireHit, mine: new[] { blade }, theirs: new[] { trap, shield });

        var hit = Assert.Single(p.Hits);
        Assert.Equal(65, hit.Min);
        Assert.Equal(105, hit.Max);
        Assert.Equal(new[] { blade }, p.Blades);
        Assert.Equal(new[] { trap }, p.TargetTraps);
        Assert.Equal(new[] { shield }, p.TargetShields);
        Assert.Equal(new[] { shield, trap }, hit.Wards);   // newest first: the shield was added after the trap
        Assert.Empty(p.Weaknesses);
        Assert.Equal(Me, p.Caster);
        Assert.Equal(Foe, p.Target);
        Assert.Equal(new[]
        {
            $"Base damage 65{Dash}105",
            "Your blades: +35% Fire dealt",
            "Their traps: +40% Fire taken",
            $"Their shields: {Minus}50% taken",
        }, p.Lines);
    }

    [Fact]
    public void Control_effects_of_another_school_are_not_listed()
    {
        var iceBlade = Blade(0.35, "ice.rime-edge", "ice");
        var stormShield = Shield(-0.8, "storm.bolt-buckler", "storm");
        var fireBlade = Blade(0.35, "fire.flare-edge", "fire");
        var p = Preview(FireHit, mine: new[] { iceBlade, fireBlade }, theirs: new[] { stormShield });

        Assert.Equal(new[] { fireBlade }, p.Blades);
        Assert.Empty(p.TargetShields);
        Assert.Empty(p.TargetTraps);
        Assert.Equal(new[] { "Base damage 65" + Dash + "105", "Your blades: +35% Fire dealt" }, p.Lines);
    }

    [Fact]
    public void Identical_blades_wait_and_only_the_newest_of_each_is_listed_newest_first()
    {
        var a1 = Blade(0.35, "fire.flare-edge", "fire");
        var a2 = a1 with { Schools = new[] { "fire" } };      // same spell, same school, same number: identical
        var other = Blade(0.25, "balance.even-edge");
        var treasure = a1 with { FromTreasure = true, Schools = new[] { "fire" } };   // a treasure copy is a different source
        var p = Preview(FireHit, mine: new[] { a1, other, a2, treasure });

        // Newest first: treasure copy, the second plain copy (the first one waits), the other spell's blade.
        Assert.Equal(new[] { treasure, a2, other }, p.Blades);
        Assert.Same(a2, p.Blades[1]);   // the newer of the two identical ones
    }

    [Fact]
    public void Weaknesses_and_auras()
    {
        var weak = Weakness(-0.2, "balance.audit", "fire");
        var casterAura = Fx(CombatantEffectKind.Aura, percent: 0.1, remaining: 2);
        var targetAura = Fx(CombatantEffectKind.Aura, remaining: 3, incoming: -0.2);
        var p = Preview(FireHit, mine: new[] { weak, casterAura }, theirs: new[] { targetAura });

        Assert.Equal(new[] { weak }, p.Weaknesses);
        Assert.Empty(p.Blades);
        Assert.Same(casterAura, p.CasterAura);
        Assert.Same(targetAura, p.TargetAura);
        Assert.Equal(new[]
        {
            $"Base damage 65{Dash}105",
            $"Your weaknesses: {Minus}20% Fire dealt",
            "Your aura: +10% out",
            $"Their aura: {Minus}20% in",
        }, p.Lines);
    }

    [Fact]
    public void Fixed_damage_over_time_and_two_hits()
    {
        var fixedOne = Make("a", "Cinder", "fire", 3, 0.75, TargetMode.SingleEnemy, new DamageEffect(100));
        Assert.Equal("Base damage 100", Preview(fixedOne).Lines[0]);

        var both = Make("b", "Scorch Lance", "fire", 2, 0.75, TargetMode.SingleEnemy, new DamageEffect(100), new DotEffect(70, 3));
        var p = Preview(both);
        Assert.Equal(new[] { "Base damage 100", "Then 70 damage a round for 3 rounds" }, p.Lines);
        Assert.Equal(new PreviewDot(70, 3), Assert.Single(p.OverTime));

        var dotOnly = Make("c", "Smolder", "fire", 1, 0.8, TargetMode.SingleEnemy, new DotEffect(35, 3));
        var d = Preview(dotOnly, mine: new[] { Blade(0.35, "x", "fire") }, theirs: new[] { Shield(-0.8, "y", "fire") });
        Assert.Empty(d.Hits);
        Assert.Single(d.Blades);                // a damage-over-time spell uses a blade at the cast
        Assert.Single(d.TargetShields);         // and each tick meets the shield later
    }

    [Fact]
    public void A_second_hit_meets_only_what_the_first_left()
    {
        var s1a = Shield(-0.8, "fire.hearthguard", "fire");
        var s1b = Shield(-0.8, "fire.hearthguard", "fire");   // identical: waits for the second hit
        var trap = Trap(0.4, "fire.kindled-snare", "fire");
        var twoHits = Make("t", "Twice-Told Knight", "fire", 5, 0.8, TargetMode.SingleEnemy, new DamageEffect(50), new DamageEffect(445));
        var p = Preview(twoHits, theirs: new[] { s1a, trap, s1b });

        Assert.Equal(2, p.Hits.Count);
        Assert.Equal(new[] { s1b, trap }, p.Hits[0].Wards);   // newest of each identity: the 2nd shield, the trap
        Assert.Same(s1b, p.Hits[0].Wards[0]);
        Assert.Equal(new[] { s1a }, p.Hits[1].Wards);          // the first shield was waiting
        Assert.Same(s1a, p.Hits[1].Wards[0]);
        Assert.Equal(50, p.Hits[0].Min);
        Assert.Equal(445, p.Hits[1].Min);
    }

    [Fact]
    public void Drain_percent_is_carried_and_no_final_number_is_produced()
    {
        var drain = Make("d", "Leech", "death", 2, 0.85, TargetMode.SingleEnemy, new DamageEffect(160) { DrainPercent = 0.5 });
        var p = Preview(drain);
        Assert.Equal(0.5, p.Hits[0].DrainPercent);
        // No dice and no final damage anywhere in the result: only base numbers and the effects.
        Assert.Equal(160, p.Hits[0].Min);
        Assert.Equal(160, p.Hits[0].Max);
        Assert.DoesNotContain(p.Lines, l => l.Contains("crit", StringComparison.OrdinalIgnoreCase) || l.Contains("roll", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_spell_that_does_no_damage_has_no_preview_and_a_missing_seat_has_none()
    {
        var heal = Make("h", "Mend", "life", 1, 0.9, TargetMode.SelfOrAlly, new HealEffect(100));
        Assert.Null(AttackPreview.For(OneVsOne(), heal, Foe));
        Assert.Null(AttackPreview.For(OneVsOne(), FireHit, new Seat(1, 3)));
    }

    [Fact]
    public void Output_is_the_same_every_time()
    {
        var mine = new[] { Blade(0.35, "x", "fire") };
        var a = Preview(FireHit, mine: mine);
        var b = Preview(FireHit, mine: mine);
        Assert.Equal(a.Lines, b.Lines);
    }

    // ---- the mirror check: the same picks as Core's own CharmsFor / WardsFor ----

    private static Spell Put(string id, string school, SpellEffect effect) =>
        new(id, id, school, 0, 1.0, TargetMode.SelfOrAlly, new[] { effect });

    private static (DuelState Duel, Combatant Caster, Combatant Target) RealDuel()
    {
        var caster = new Combatant("Caster", "fire", 1000);
        var target = new Combatant("Target", "ice", 1000);
        var duel = new DuelState(new[] { caster }, new[] { target });
        var r = new TurnResolver(new SeededRandom(3));

        // Blades and weaknesses on the caster, some twice (identical), one from a treasure card, some of other schools.
        foreach (var (spell, treasure) in new (Spell, bool)[]
        {
            (Put("fire.edge", "fire", new BladeEffect(0.35, new[] { "fire" })), false),
            (Put("ice.edge", "ice", new BladeEffect(0.35, new[] { "ice" })), false),
            (Put("fire.edge", "fire", new BladeEffect(0.35, new[] { "fire" })), false),        // identical: waits
            (Put("fire.edge", "fire", new BladeEffect(0.35, new[] { "fire" })), true),         // treasure: its own source
            (Put("bal.edge", "balance", new BladeEffect(0.25)), false),
            (Put("bal.weak", "balance", new WeaknessEffect(0.2)), false),
            (Put("tri.edge", "balance", new BladeEffect(0.3, new[] { "fire", "storm" })), false),
        })
            r.CastAt(duel, caster, spell, new[] { caster }, treasure);

        // Shields and traps on the target.
        foreach (var (spell, treasure) in new (Spell, bool)[]
        {
            (Put("fire.guard", "fire", new ShieldEffect(0.8, new[] { "fire" })), false),
            (Put("fire.guard", "fire", new ShieldEffect(0.8, new[] { "fire" })), false),       // identical: waits
            (Put("storm.guard", "storm", new ShieldEffect(0.8, new[] { "storm" })), false),
            (Put("fire.snare", "fire", new TrapEffect(0.4, new[] { "fire" })), false),
            (Put("ice.wall", "ice", new ShieldEffect(0.5)), false),
            (Put("bal.snare", "balance", new TrapEffect(0.3)), true),
        })
            r.CastAt(duel, target, spell, new[] { target }, treasure);

        return (duel, caster, target);
    }

    private static (CombatantEffectKind, double, string?, bool)[] Key(IEnumerable<CombatantEffect> list) =>
        list.Select(e => (e.Kind, e.Percent, e.SpellId, e.FromTreasure)).ToArray();

    [Fact]
    public void Picks_what_Core_picks_for_a_spell_of_each_school()
    {
        var (duel, caster, target) = RealDuel();
        var view = ViewOf(duel);

        foreach (var school in new[] { "fire", "ice", "storm", "myth" })
        {
            var spell = Attack($"{school}.hit", "Hit", school, 1, 10, 20);
            var p = AttackPreview.For(view, spell, Foe)!;

            var coreCharms = Key(caster.CharmsFor(school));
            var mineCharms = Key(p.Blades.Concat(p.Weaknesses).OrderByDescending(c => IndexOf(view[Me].Effects, c)));
            Assert.Equal(coreCharms, mineCharms);

            var coreWards = Key(target.WardsFor(school));
            Assert.Equal(coreWards, Key(p.Hits[0].Wards));
        }
    }

    [Fact]
    public void The_check_has_teeth_core_really_has_something_to_pick_and_to_skip()
    {
        var (_, caster, target) = RealDuel();
        // Fire: ordinary blade, treasure blade, universal blade, weakness, the two-school blade; the identical copy waits, ice blade skipped.
        Assert.Equal(5, caster.CharmsFor("fire").Count);
        Assert.Equal(7, caster.Effects.Count(e => e.Kind is CombatantEffectKind.Blade or CombatantEffectKind.Weakness));
        Assert.Equal(4, target.WardsFor("fire").Count);   // one fire guard (its twin waits), fire snare, ice wall, treasure snare
        Assert.Equal(2, target.WardsFor("myth").Count);   // only the two that work on any school
    }

    [Fact]
    public void A_real_two_hit_cast_uses_up_what_the_preview_said()
    {
        var target = new Combatant("Target", "ice", 100000);
        var caster = new Combatant("Caster", "fire", 1000);
        var duel = new DuelState(new[] { caster }, new[] { target });
        var r = new TurnResolver(new SeededRandom(3));
        var guard = Put("fire.guard", "fire", new ShieldEffect(0.8, new[] { "fire" }));
        r.CastAt(duel, target, guard, new[] { target });
        r.CastAt(duel, target, guard, new[] { target });                       // identical copy waits
        r.CastAt(duel, target, Put("fire.snare", "fire", new TrapEffect(0.4, new[] { "fire" })), new[] { target });

        var twoHits = Make("t", "Two Hits", "fire", 0, 1.0, TargetMode.SingleEnemy, new DamageEffect(50), new DamageEffect(60));
        var p = AttackPreview.For(ViewOf(duel), twoHits, Foe)!;
        Assert.Equal(2, p.Hits[0].Wards.Count);
        Assert.Single(p.Hits[1].Wards);

        r.CastAt(duel, caster, twoHits, new[] { target });
        Assert.Empty(target.WardsFor("fire"));   // everything the preview listed (2 on hit one, 1 on hit two) is gone
    }

    [Fact]
    public void Prisms_and_absorbs_are_met_as_in_the_engine()
    {
        var target = new Combatant("Target", "ice", 100000);
        var caster = new Combatant("Caster", "fire", 1000);
        var duel = new DuelState(new[] { caster }, new[] { target });
        var r = new TurnResolver(new SeededRandom(3));
        void On(Combatant who, string id, SpellEffect e) => r.CastAt(duel, caster, Put(id, "fire", e), new[] { who });
        On(caster, "a", new BladeEffect(0.1, new[] { "fire" }));
        On(caster, "b", new PrismEffect("fire", "myth", IsCharm: true));
        On(caster, "c", new BladeEffect(0.2, new[] { "myth" }));
        On(caster, "d", new BladeEffect(0.3, new[] { "fire" }));              // after the prism: waits
        On(target, "e", new TrapEffect(0.4, new[] { "storm" }));
        On(target, "f", new AbsorbEffect(50));
        On(target, "g", new PrismEffect("myth", "storm"));
        On(target, "h", new TrapEffect(0.5, new[] { "fire" }));              // the hit is myth by then

        var hit = Make("t", "Hit", "fire", 0, 1.0, TargetMode.SingleEnemy, new DamageEffect(100));
        var p = AttackPreview.For(ViewOf(duel), hit, Foe)!;
        Assert.Equal([0.2, 0.1], p.Blades.Select(b => b.Percent));
        Assert.Equal([CombatantEffectKind.Prism, CombatantEffectKind.Absorb, CombatantEffectKind.Trap], p.Hits[0].Wards.Select(w => w.Kind));
        Assert.Contains("Your prism: Fire to Myth dealt", p.Lines);
        Assert.Contains("Their prism: Myth to Storm taken", p.Lines);
        Assert.Contains("Their absorb: Absorbs 50", p.Lines);

        // 100 x 1.1 x 1.2 = 132, minus 50 = 82, x 1.4 = 114.8.
        Assert.Equal(115, r.CastAt(duel, caster, hit, new[] { target }).TotalDamage);
        Assert.Equal("h", Assert.Single(target.Effects).SpellId);
        Assert.Equal("d", Assert.Single(caster.Effects).SpellId);
    }

    [Fact]
    public void An_X_card_shows_what_it_does_with_the_pips_there_are()
    {
        var x = Make("t", "X", "fire", 1, 1.0, TargetMode.SingleEnemy, new DamageEffect(100)) with { IsX = true };
        var view = OneVsOne();
        view = view with { Wizards = view.Wizards.Select(w => w.IsPlayer ? w with { PlainPips = 1, PowerPips = 2 } : w).ToArray() };
        Assert.Equal(100 * 5, Assert.Single(AttackPreview.For(view, x, Foe)!.Hits).Min);
    }

    private static int IndexOf(IReadOnlyList<CombatantEffect> effects, CombatantEffect e)
    {
        for (int i = 0; i < effects.Count; i++)
            if (ReferenceEquals(effects[i], e)) return i;
        throw new InvalidOperationException("effect not from this view");
    }
}
