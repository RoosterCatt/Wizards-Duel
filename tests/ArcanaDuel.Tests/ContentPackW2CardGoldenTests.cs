using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// W2 Phase C content-driven goldens, played through the shipped starter pack. Every expected number is derived by
/// hand (arithmetic in the comments; also logged in docs/w2-golden-changes.md). A ranged damage card takes ONE
/// shared range roll per cast, right after the accuracy roll, mapped to <c>min + round(t * (max - min))</c>;
/// a fixed-damage card takes none. <c>rng.Remaining == 0</c> pins the exact roll count.
/// </summary>
public class ContentPackW2CardGoldenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Spell S(string id) => Pack.Spell(id);

    private static Combatant Mage(string school, int pips = 7, IReadOnlyDictionary<string, double>? resist = null) =>
        new("Mage", school, maxHealth: 1000, startingPips: pips, resist: resist);

    [Fact]
    public void Cinder_strike_rolls_a_range_t_0_5_gives_295_plus_30_equals_325_and_one_roll_each_for_accuracy_and_range()
    {
        // 295-355: t = 0.5 -> 295 + round(0.5 * 60) = 295 + 30 = 325. Accuracy 0.75: roll 0.5 < 0.75 lands.
        var rng = new ScriptedRandom(0.5, 0.5);
        var fire = Mage("fire");
        var ice = Mage("ice");
        var duel = new DuelState(new[] { fire }, new[] { ice });

        var hit = new TurnResolver(rng).Cast(duel, fire, S("fire.cinder-strike"), ice);

        Assert.Equal(325, hit.DamageDealt);
        Assert.Equal(675, ice.Health);
        Assert.Equal(4, fire.Pips.Count);                           // 7 - 3
        Assert.Equal(0, rng.Remaining);

        // Control 1: the top of the range. t = 1.0 -> 295 + 60 = 355.
        var rng2 = new ScriptedRandom(0.0, 1.0);
        var (f2, i2) = (Mage("fire"), Mage("ice"));
        var d2 = new DuelState(new[] { f2 }, new[] { i2 });
        Assert.Equal(355, new TurnResolver(rng2).Cast(d2, f2, S("fire.cinder-strike"), i2).DamageDealt);
        Assert.Equal(0, rng2.Remaining);

        // Control 2: a FIZZLE (roll 0.80 >= 0.75) consumes only the accuracy roll: no range roll, pips kept.
        var rng3 = new ScriptedRandom(0.80);
        var (f3, i3) = (Mage("fire"), Mage("ice"));
        var d3 = new DuelState(new[] { f3 }, new[] { i3 });
        var miss = new TurnResolver(rng3).Cast(d3, f3, S("fire.cinder-strike"), i3);
        Assert.Equal(CastOutcome.Fizzled, miss.Outcome);
        Assert.Equal(1000, i3.Health);
        Assert.Equal(7, f3.Pips.Count);
        Assert.Equal(0, rng3.Remaining);
    }

    [Fact]
    public void Wildfire_sweep_takes_one_shared_range_roll_for_both_targets_plus_a_blade_and_resist()
    {
        // flare-edge (accuracy 1.0, roll 0.0); sweep 305-345 accuracy 0.75: roll 0.5 lands; ONE range roll t = 0.25:
        // 305 + round(0.25 * 40) = 315 for BOTH targets. Blade +35%: 315 * 1.35 = 425.25. Enemy 0 has 50% Fire resist:
        // 425.25 * 0.5 = 212.625 -> 213 -> 787. Enemy 1: 425.25 -> 425 -> 575. A per-target roll would need a 4th scripted value and fail.
        var rng = new ScriptedRandom(0.0, 0.5, 0.25);
        var caster = Mage("fire");
        var e0 = Mage("ice", resist: new Dictionary<string, double> { ["fire"] = 0.5 });
        var e1 = Mage("ice");
        var duel = new DuelState(new[] { caster }, new[] { e0, e1 });
        var resolver = new TurnResolver(rng);

        resolver.Cast(duel, caster, S("fire.flare-edge"), caster);
        var result = resolver.CastAt(duel, caster, S("fire.wildfire-sweep"), new[] { e0, e1 });

        Assert.Equal(787, e0.Health);
        Assert.Equal(575, e1.Health);
        Assert.Equal(638, result.TotalDamage);                      // 213 + 425
        Assert.Equal(0, rng.Remaining);
    }

    [Fact]
    public void A_fixed_damage_card_consumes_no_range_roll_scorch_lance_one_accuracy_roll_only()
    {
        // scorch-lance: damage 100 (fixed) + dot 70 x 3, accuracy 0.75. One accuracy roll (0.5 lands), NO range roll.
        var rng = new ScriptedRandom(0.5);
        var fire = Mage("fire");
        var ice = Mage("ice");
        var duel = new DuelState(new[] { fire }, new[] { ice });

        var result = new TurnResolver(rng).Cast(duel, fire, S("fire.scorch-lance"), ice);

        Assert.Equal(100, result.DamageDealt);
        Assert.Equal(900, ice.Health);
        Assert.Equal(1, ice.ActiveOverTimeCount);
        Assert.Equal(0, rng.Remaining);
    }

    [Fact]
    public void A_universal_blade_boosts_any_school_a_school_blade_waits_for_its_own_school()
    {
        // warband-edge (universal): +20% on EVERY ally. cinder-strike t=0 -> 295; 295 * 1.20 = 354 (exact).
        // The ally's Ice hit also gets it: cutting-wind is Storm, t=0 -> 245; 245 * 1.20 = 294. Both charms are consumed.
        var fire = Mage("fire");
        var ally = Mage("storm");
        var ice = Mage("ice");
        var duel = new DuelState(new[] { fire, ally }, new[] { ice });
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.CastAt(duel, fire, S("balance.warband-edge"), new[] { fire, ally });
        Assert.Single(fire.ActiveCharms);
        Assert.Single(ally.ActiveCharms);
        Assert.Equal(354, resolver.Cast(duel, fire, S("fire.cinder-strike"), ice).DamageDealt);
        Assert.Equal(294, resolver.Cast(duel, ally, S("storm.cutting-wind"), ice).DamageDealt);
        Assert.Empty(fire.ActiveCharms);
        Assert.Empty(ally.ActiveCharms);

        // rime-edge: +35% [ice]. A Fire hit is untouched (295) and the charm stays; an Ice hit gets 100 * 1.35 = 135.
        var (duel2, fire2, ice2) = OneVsOne();
        var resolver2 = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver2.Cast(duel2, fire2, S("ice.rime-edge"), fire2);
        Assert.Equal(295, resolver2.Cast(duel2, fire2, S("fire.cinder-strike"), ice2).DamageDealt);
        Assert.Single(fire2.ActiveCharms);
        var iceBolt = new Spell("test.ice-bolt", "Ice Bolt", "ice", 1, 1.0, new DamageEffect(100));
        Assert.Equal(135, resolver2.Cast(duel2, fire2, iceBolt, ice2).DamageDealt);
        Assert.Empty(fire2.ActiveCharms);

        // even-edge is Balance's own blade and works for EVERY school: Fire 295 * 1.25 = 368.75 -> 369;
        // a second one on lopsided-ledger (Balance, t=0 -> 160) gives 160 * 1.25 = 200 (exact).
        var (duel3, fire3, ice3) = OneVsOne();
        var resolver3 = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver3.Cast(duel3, fire3, S("balance.even-edge"), fire3);
        Assert.Equal(369, resolver3.Cast(duel3, fire3, S("fire.cinder-strike"), ice3).DamageDealt);
        Assert.Empty(fire3.ActiveCharms);
        resolver3.Cast(duel3, fire3, S("balance.even-edge"), fire3);
        Assert.Equal(200, resolver3.Cast(duel3, fire3, S("balance.lopsided-ledger"), ice3).DamageDealt);
        Assert.Empty(fire3.ActiveCharms);
    }

    [Fact]
    public void Warband_edge_cast_through_the_engine_puts_one_charm_on_every_living_ally_and_none_on_the_enemy()
    {
        var a1 = Mage("balance", pips: 1);
        var a2 = Mage("fire");
        var foe = Mage("ice");
        var duel = new DuelState(new[] { a1, a2 }, new[] { foe });
        var rng = new ScriptedRandom(0.0);                           // exactly one roll: the 1.0-accuracy check of a1's cast

        new DuelEngine(rng).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [a1] = new OneShot(DuelAction.Cast(S("balance.warband-edge"))),   // no target named: allAllies expands to the team
            [a2] = new OneShot(DuelAction.Pass),
            [foe] = new OneShot(DuelAction.Pass),
        }, maxRounds: 1, DuelFormat.PvE, startingTeam: 0);

        Assert.Single(a1.ActiveCharms);
        Assert.Single(a2.ActiveCharms);
        Assert.Empty(foe.ActiveCharms);
        Assert.Equal(1, a1.Pips.Count);                              // 1 start + 1 pip-gen - 1 cost
        Assert.Equal(0, rng.Remaining);
    }

    // (blade id, matching spell id, its base hit, boosted hit, non-matching spell id, its base hit)
    // All hits use AlwaysHit (roll 0.0), so a ranged card deals its MINIMUM. Boosted values are hand-derived:
    //   flare-edge  [fire]  +35%: cinder-strike 295 * 1.35 = 398.25 -> 398
    //   arc-edge    [storm] +35%: cutting-wind 245 * 1.35 = 330.75 -> 331
    //   grave-edge  [death] +35%: gloom-prick 65 * 1.35 = 87.75 -> 88
    // The non-matching hit is a Myth dusk-flutter (70): it is untouched and the charm stays until the matching hit.
    public static IEnumerable<object[]> NewBlades()
    {
        yield return new object[] { "fire.flare-edge", "fire.cinder-strike", 295, 398 };
        yield return new object[] { "storm.arc-edge", "storm.cutting-wind", 245, 331 };
        yield return new object[] { "death.grave-edge", "death.gloom-prick", 65, 88 };
    }

    [Theory]
    [MemberData(nameof(NewBlades))]
    public void A_new_school_blade_boosts_only_its_own_school_the_charm_waits_through_other_hits(
        string bladeId, string matchingId, int baseHit, int boosted)
    {
        var (duel, caster, foe) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, caster, S(bladeId), caster);

        Assert.Equal(70, resolver.Cast(duel, caster, S("myth.dusk-flutter"), foe).DamageDealt);   // other school: untouched
        Assert.Single(caster.ActiveCharms);                                                          // ...and not consumed
        Assert.Equal(boosted, resolver.Cast(duel, caster, S(matchingId), foe).DamageDealt);
        Assert.Empty(caster.ActiveCharms);
        Assert.NotEqual(baseHit, boosted);                                                            // control: the boost moved the number
        var (d2, c2, f2) = OneVsOne();                                                                // control: the same hit with no blade
        Assert.Equal(baseHit, new TurnResolver(ScriptedRandom.AlwaysHit).Cast(d2, c2, S(matchingId), f2).DamageDealt);
    }

    // (shield id, holder-hit spell id, base hit, mitigated hit, non-matching spell id, its base hit)
    //   hearthguard   [fire]            -80%: cinder-strike 295 * 0.20 = 59
    //   bolt-buckler  [storm]           -80%: cutting-wind 245 * 0.20 = 49
    //   triad-ward    one ward each for fire/ice/storm, -50%; the storm one is used: cutting-wind 245 * 0.50 = 122.5 -> 123 (half away from zero)
    // hailcloak [ice] -80% is covered separately with an Ice test bolt (the pack has no Ice damage card): 100 * 0.20 = 20.
    public static IEnumerable<object[]> NewShields()
    {
        yield return new object[] { "fire.hearthguard", "fire.cinder-strike", 295, 59 };
        yield return new object[] { "storm.bolt-buckler", "storm.cutting-wind", 245, 49 };
        yield return new object[] { "balance.triad-ward", "storm.cutting-wind", 245, 123 };
    }

    [Theory]
    [MemberData(nameof(NewShields))]
    public void A_new_school_shield_mitigates_only_its_own_schools_and_waits_through_other_hits(
        string shieldId, string matchingId, int baseHit, int mitigated)
    {
        var (duel, attacker, holder) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, holder, S(shieldId), holder);
        int placed = S(shieldId).Effects.Count;
        Assert.Equal(placed, holder.ActiveWards.Count);

        Assert.Equal(70, resolver.Cast(duel, attacker, S("myth.dusk-flutter"), holder).DamageDealt);   // Myth is in none of these wards
        Assert.Equal(placed, holder.ActiveWards.Count);
        Assert.Equal(mitigated, resolver.Cast(duel, attacker, S(matchingId), holder).DamageDealt);
        Assert.Equal(placed - 1, holder.ActiveWards.Count);       // only the matching school's ward is used
        Assert.True(mitigated < baseHit);
    }

    [Fact]
    public void Hailcloak_mitigates_an_ice_hit_by_80_percent_and_ignores_a_fire_hit()
    {
        var (duel, attacker, holder) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, holder, S("ice.hailcloak"), holder);

        // Fire hit (cinder-strike t=0 -> 295): not Ice, untouched; the ward stays.
        Assert.Equal(295, resolver.Cast(duel, attacker, S("fire.cinder-strike"), holder).DamageDealt);
        Assert.Single(holder.ActiveWards);
        // Ice hit 100 * (1 - 0.80) = 20 (the pack has no Ice damage card, so a test bolt stands in).
        var iceBolt = new Spell("test.ice-bolt", "Ice Bolt", "ice", 1, 1.0, new DamageEffect(100));
        Assert.Equal(20, resolver.Cast(duel, attacker, iceBolt, holder).DamageDealt);
        Assert.Empty(holder.ActiveWards);
    }

    [Fact]
    public void A_multi_school_trap_leaves_one_trap_per_school_and_each_is_used_by_its_own_school()
    {
        // triad-snare: three separate +30% traps (fire, ice, storm). Storm hit: cutting-wind t=0 -> 245 * 1.30 = 318.5 -> 319,
        // which uses the storm trap only. A second storm hit is plain 245. The fire trap is still there: spark 80 * 1.30 = 104.
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, fire, S("balance.triad-snare"), ice);
        Assert.Equal(319, resolver.Cast(duel, fire, S("storm.cutting-wind"), ice).DamageDealt);
        Assert.Equal(2, ice.ActiveWards.Count);
        Assert.Equal(245, resolver.Cast(duel, fire, S("storm.cutting-wind"), ice).DamageDealt);
        Assert.Equal(104, resolver.Cast(duel, fire, S("fire.spark"), ice).DamageDealt);
        Assert.Single(ice.ActiveWards);

        // A MYTH hit (dusk-flutter t=0 -> 70) does not match: full 70, all three wards remain.
        var (duel2, fire2, ice2) = OneVsOne();
        var resolver2 = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver2.Cast(duel2, fire2, S("balance.triad-snare"), ice2);
        Assert.Equal(70, resolver2.Cast(duel2, fire2, S("myth.dusk-flutter"), ice2).DamageDealt);
        Assert.Equal(3, ice2.ActiveWards.Count);
    }

    [Fact]
    public void Tidewall_is_an_all_allies_ward_the_engine_applies_it_to_every_ally_and_not_to_the_enemy()
    {
        var a1 = Mage("ice");
        var a2 = Mage("ice");
        var foe = Mage("fire");
        var duel = new DuelState(new[] { a1, a2 }, new[] { foe });

        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [a1] = new OneShot(DuelAction.Cast(S("ice.tidewall"))),   // no target named: allAllies expands to the team
            [a2] = new OneShot(DuelAction.Pass),
            [foe] = new OneShot(DuelAction.Pass),
        }, maxRounds: 1);

        Assert.Single(a1.ActiveWards);
        Assert.Single(a2.ActiveWards);
        Assert.Empty(foe.ActiveWards);
    }

    [Fact]
    public void A_self_mode_card_lands_on_the_caster_even_if_an_ally_is_named()
    {
        var caster = Mage("fire");
        var ally = Mage("fire");
        var foe = Mage("ice");
        var duel = new DuelState(new[] { caster, ally }, new[] { foe });
        // No starter card is a self aura any more (the swap gave Fire none), so the card is built here: the old War Fervor numbers.
        var selfAura = new Spell("test.self-aura", "Test Self Aura", "fire", 0, 1.0, TargetMode.Self,
            new SpellEffect[] { new AuraEffect(0.0, -0.20, 4) });

        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [caster] = new OneShot(DuelAction.Cast(selfAura, ally)),   // names the ally; `self` ignores it
            [ally] = new OneShot(DuelAction.Pass),
            [foe] = new OneShot(DuelAction.Pass),
        }, maxRounds: 1);

        Assert.Equal(1, caster.ActiveAuraCount);
        Assert.Equal(0, ally.ActiveAuraCount);
    }

    private static (DuelState, Combatant, Combatant) OneVsOne()
    {
        var f = Mage("fire");
        var i = Mage("ice");
        return (new DuelState(new[] { f }, new[] { i }), f, i);
    }

    private sealed class OneShot(DuelAction first) : IDuelController
    {
        private bool _used;
        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            if (_used) return DuelAction.Pass;
            _used = true;
            return first;
        }
    }
}
