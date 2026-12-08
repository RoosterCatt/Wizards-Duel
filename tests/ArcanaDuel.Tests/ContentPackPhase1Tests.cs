using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase-1 golden scenarios driven through the 18 ORIGINAL-id starter-pack spells. W2 Phase C: those spells now carry
/// W101-sourced numbers (see docs/card-sources.md), so every expected number below was RE-DERIVED BY HAND (logged in
/// docs/w2-golden-changes.md "Phase C"). Pipeline: base x charm x outAura x crit x ward x inAura x resist, rounded
/// away from zero, with crit/block/power-pip chances all 0 so no stray RNG rolls are consumed. The accuracy source is
/// <see cref="ScriptedRandom.AlwaysHit"/> (every roll 0.0): every accuracy check lands AND a ranged damage card's
/// shared range roll is t = 0, i.e. damage = its MIN (min + round(0*(max-min))).
///
/// Over-time and aura scenarios go through <see cref="DuelEngine.Run"/> with scripted
/// controllers (ticks are end-of-round, flat, no resist; auras decrement after the ticks).
/// Fire is the "caster" school and Ice the "target" school throughout; off-school casts
/// simply cost plain pips 1:1 (no power pips are used here).
/// </summary>
public class ContentPackPhase1Tests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Spell S(string id) => Pack.Spell(id);

    // ---- helpers ---------------------------------------------------------------------------

    private static Combatant Fire(int pips = 7, IReadOnlyDictionary<string, double>? resist = null) =>
        new("Fire Adept", SampleContent.Fire, maxHealth: 1000, startingPips: pips, resist: resist);

    private static Combatant Ice(int pips = 7, IReadOnlyDictionary<string, double>? resist = null) =>
        new("Ice Adept", SampleContent.Ice, maxHealth: 1000, startingPips: pips, resist: resist);

    private static (DuelState duel, Combatant fire, Combatant ice) OneVsOne(int firePips = 7, int icePips = 7)
    {
        var e = Fire(firePips);
        var t = Ice(icePips);
        return (new DuelState(new[] { e }, new[] { t }), e, t);
    }

    /// <summary>Plays back a fixed list of actions (one per ACTUAL action opportunity); passes when exhausted.</summary>
    private sealed class Script(params DuelAction[] actions) : IDuelController
    {
        private readonly Queue<DuelAction> _queue = new(actions);
        public DuelAction SelectAction(DuelState duel, Combatant actor) =>
            _queue.Count > 0 ? _queue.Dequeue() : DuelAction.Pass;
    }

    // Effects the ten swapped cards no longer have (docs/borrowed-card-swap.md): built here with the numbers the old cards used,
    // so the engine rules they pinned (ward dispel, stun, heal over time, self and enemy auras) stay covered.
    private static readonly Spell WardBreach = new("test.ward-breach", "Test Ward Breach", "storm", 0, 1.0, TargetMode.SingleEnemy,
        new SpellEffect[] { new DispelEffect(DispelKind.Ward) });
    private static readonly Spell StunBolt = new("test.stun", "Test Stun", "storm", 0, 0.7, TargetMode.SingleEnemy,
        new SpellEffect[] { new StunEffect() });
    private static readonly Spell Rejuvenate = new("test.rejuvenate", "Test Rejuvenate", "ice", 3, 0.9, TargetMode.AllAllies,
        new SpellEffect[] { new HealEffect(55), new HotEffect(175, 3) });
    private static readonly Spell SelfAura = new("test.self-aura", "Test Self Aura", "fire", 0, 1.0, TargetMode.Self,
        new SpellEffect[] { new AuraEffect(0.0, -0.20, 4) });
    private static readonly Spell EnemyAura = new("test.enemy-aura", "Test Enemy Aura", "storm", 0, 1.0, TargetMode.SingleEnemy,
        new SpellEffect[] { new AuraEffect(0.0, 0.20, 4) });

    private static Dictionary<Combatant, IDuelController> Controllers(params (Combatant who, IDuelController how)[] map) =>
        map.ToDictionary(m => m.who, m => m.how);

    private static DuelOutcome Run(DuelState duel, Dictionary<Combatant, IDuelController> controllers, int rounds) =>
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, controllers, maxRounds: rounds);

    // ---- content shape ---------------------------------------------------------------------

    [Theory]
    [InlineData("fire.smolder", TargetMode.AllEnemies)]
    [InlineData("fire.wildfire-sweep", TargetMode.AllEnemies)]
    [InlineData("fire.scorch-lance", TargetMode.SingleEnemy)]
    [InlineData("fire.ember-plume", TargetMode.SingleEnemy)]
    [InlineData("ice.whiteout-squall", TargetMode.AllEnemies)]
    [InlineData("ice.tidewall", TargetMode.AllAllies)]
    [InlineData("ice.restoring-veil", TargetMode.SelfOrAlly)]
    [InlineData("ice.sapping-mist", TargetMode.SingleEnemy)]
    [InlineData("storm.snare-gust", TargetMode.SingleEnemy)]
    [InlineData("storm.sever-charm", TargetMode.SingleEnemy)]
    [InlineData("storm.loosened-grip", TargetMode.SingleEnemy)]
    [InlineData("storm.thunderhead-verdict", TargetMode.AllEnemies)]
    [InlineData("storm.charged-front", TargetMode.AllEnemies)]
    public void New_spells_exist_with_the_intended_target_mode(string id, TargetMode expected)
    {
        Assert.Equal(expected, S(id).Mode);
    }

    [Fact]
    public void Pack_keeps_a_card_for_each_of_the_six_phase0_slots_and_has_unique_ids()
    {
        // Two of the six slots changed id in the borrowed-number swap (fire.ignite -> fire.triple-tinder, ice.mend -> ice.rimeball-lob).
        foreach (var id in new[] { "fire.cinder-strike", "fire.triple-tinder", "fire.spark",
                                   "ice.tidewall", "ice.rimeball-lob", "storm.cutting-wind" })
            Assert.Contains(Pack.Spells, s => s.Id == id);

        Assert.Equal(Pack.Spells.Count, Pack.Spells.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void Multi_effect_spells_carry_two_effects_in_the_same_direction()
    {
        var lance = S("fire.scorch-lance");
        Assert.Equal(2, lance.Effects.Count);
        Assert.IsType<DamageEffect>(lance.Effects[0]);
        Assert.IsType<DotEffect>(lance.Effects[1]);

        // Thunderhead Verdict is damage then stun on every enemy; the heal + over-time pair is built in this class (Rejuvenate).
        var verdict = S("storm.thunderhead-verdict");
        Assert.Equal(2, verdict.Effects.Count);
        Assert.Equal(new DamageEffect(690), verdict.Effects[0]);
        Assert.IsType<StunEffect>(verdict.Effects[1]);
        Assert.IsType<HealEffect>(Rejuvenate.Effects[0]);
        Assert.IsType<HotEffect>(Rejuvenate.Effects[1]);
    }

    // ---- weakness / trap -------------------------------------------------------------------

    [Fact]
    public void A_universal_weakness_cuts_the_next_outgoing_hit_by_25_percent_then_is_consumed()
    {
        // balance.muted-resolve (universal -25%). cinder-strike: range roll t=0 -> 295.
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        resolver.Cast(duel, ice, S("balance.muted-resolve"), fire);   // charm -0.25 on Fire
        Assert.Single(fire.ActiveCharms);

        var weakened = resolver.Cast(duel, fire, S("fire.cinder-strike"), ice);
        Assert.Equal(221, weakened.DamageDealt);                    // 295 * 0.75 = 221.25 -> 221
        Assert.Equal(779, ice.Health);
        Assert.Empty(fire.ActiveCharms);                           // consumed

        var normal = resolver.Cast(duel, fire, S("fire.cinder-strike"), ice);
        Assert.Equal(295, normal.DamageDealt);
        Assert.Equal(484, ice.Health);                             // 1000 - 221 - 295
    }

    [Fact]
    public void Sapping_mist_is_an_ice_only_weakness_it_ignores_a_fire_hit_and_is_not_consumed_by_it()
    {
        // ice.sapping-mist = -35% ICE charm. Fire's cinder-strike is Fire school: no match, no consumption.
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, ice, S("ice.sapping-mist"), fire);
        Assert.Single(fire.ActiveCharms);

        var fireHit = resolver.Cast(duel, fire, S("fire.cinder-strike"), ice);
        Assert.Equal(295, fireHit.DamageDealt);                     // untouched
        Assert.Single(fire.ActiveCharms);                          // still waiting

        // Positive control: an ICE-school hit by the same holder meets the charm: 100 * (1 - 0.35) = 65 (floating-point 65.0).
        var iceBolt = new Spell("test.ice-bolt", "Ice Bolt", "ice", 1, 1.0, new DamageEffect(100));
        var iceHit = resolver.Cast(duel, fire, iceBolt, ice);
        Assert.Equal(65, iceHit.DamageDealt);
        Assert.Empty(fire.ActiveCharms);
    }

    [Fact]
    public void Snare_gust_is_a_storm_only_trap_the_next_storm_hit_deals_40_percent_more_then_it_is_consumed()
    {
        // storm.snare-gust = +40% STORM ward. cutting-wind (Storm, 245-285): t=0 -> 245.
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        resolver.Cast(duel, fire, S("storm.snare-gust"), ice);     // ward +0.40 [storm] on Ice
        Assert.Single(ice.ActiveWards);

        var trapped = resolver.Cast(duel, fire, S("storm.cutting-wind"), ice);
        Assert.Equal(343, trapped.DamageDealt);                     // 245 * 1.40 = 343
        Assert.Equal(657, ice.Health);
        Assert.Empty(ice.ActiveWards);

        var normal = resolver.Cast(duel, fire, S("storm.cutting-wind"), ice);
        Assert.Equal(245, normal.DamageDealt);
        Assert.Equal(412, ice.Health);                             // 1000 - 343 - 245

        // Negative control: a FIRE hit does not meet (or consume) a storm-only trap.
        var (duel2, fire2, ice2) = OneVsOne();
        var resolver2 = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver2.Cast(duel2, fire2, S("storm.snare-gust"), ice2);
        var fireHit = resolver2.Cast(duel2, fire2, S("fire.cinder-strike"), ice2);
        Assert.Equal(295, fireHit.DamageDealt);
        Assert.Single(ice2.ActiveWards);
    }

    // ---- dispel ----------------------------------------------------------------------------

    [Fact]
    public void Sever_charm_strips_two_charms_so_the_targets_next_hit_is_unboosted()
    {
        // sever-charm = 8 pips (more than the 7-pip cap, so only payable with POWER pips of its own school: 4 storm power
        // pips = value 8), 975 damage, then TWO dispel-charm effects (it removes the newest two blades).
        // Dispel run: Ice holds two DIFFERENT blades (flare-edge +35% fire, rime-edge +35% ice); a Storm caster severs them.
        var fire = Fire();
        var ice = Ice();
        var stormCaster = new Combatant("Storm Adept", SampleContent.Storm, maxHealth: 1000, startingPips: 0, startingPowerPips: 4);
        var duel = new DuelState(new[] { stormCaster, fire }, new[] { ice });
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, ice, S("fire.flare-edge"), ice);
        resolver.Cast(duel, ice, S("ice.rime-edge"), ice);
        Assert.Equal(2, ice.ActiveCharms.Count);
        var sever = resolver.Cast(duel, stormCaster, S("storm.sever-charm"), ice);
        Assert.Equal(0, stormCaster.Pips.Count);                   // 4 power pips (value 8) paid
        Assert.Equal(975, sever.DamageDealt);
        Assert.Equal(25, ice.Health);                              // 1000 - 975
        Assert.Empty(ice.ActiveCharms);                            // both removed, not consumed by a hit
        var dispelled = resolver.Cast(duel, ice, S("fire.cinder-strike"), fire);
        Assert.Equal(295, dispelled.DamageDealt);
        Assert.Equal(705, fire.Health);

        // Control run: identical but no sever -> the flare-edge blade lands (295 * 1.35 = 398.25 -> 398).
        var (duel2, fire2, ice2) = OneVsOne();
        var resolver2 = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver2.Cast(duel2, ice2, S("fire.flare-edge"), ice2);
        resolver2.Cast(duel2, ice2, S("ice.rime-edge"), ice2);
        var control = resolver2.Cast(duel2, ice2, S("fire.cinder-strike"), fire2);
        Assert.Equal(398, control.DamageDealt);
        Assert.Equal(602, fire2.Health);
    }

    [Fact]
    public void A_ward_dispel_strips_the_targets_shield_so_the_next_hit_is_full()
    {
        // Dispel run: Ice shields (tidewall -45% universal), Fire breaches it, Fire strikes.
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, ice, S("ice.tidewall"), ice);
        Assert.Single(ice.ActiveWards);
        resolver.Cast(duel, fire, WardBreach, ice);
        Assert.Empty(ice.ActiveWards);
        var dispelled = resolver.Cast(duel, fire, S("fire.cinder-strike"), ice);
        Assert.Equal(295, dispelled.DamageDealt);
        Assert.Equal(705, ice.Health);

        // Control run: no dispel -> shield cuts it (295 * 0.55 = 162.25 -> 162).
        var (duel2, fire2, ice2) = OneVsOne();
        var resolver2 = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver2.Cast(duel2, ice2, S("ice.tidewall"), ice2);
        var control = resolver2.Cast(duel2, fire2, S("fire.cinder-strike"), ice2);
        Assert.Equal(162, control.DamageDealt);
        Assert.Equal(838, ice2.Health);
    }

    [Fact]
    public void A_ward_dispel_removes_a_shield_and_leaves_a_newer_trap()
    {
        // Wards on Ice, oldest -> newest: tidewall (-0.45, universal), then snare-gust (+0.40 [storm]).
        // W101's card "removes a helpful Ward", so the breach takes the shield and leaves the trap: 245 * 1.40 = 343.
        // (Had it taken the newest of any kind, the shield would remain: 245 * 0.55 = 134.75 -> 135.)
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, ice, S("ice.tidewall"), ice);
        resolver.Cast(duel, fire, S("storm.snare-gust"), ice);
        Assert.Equal(2, ice.ActiveWards.Count);

        resolver.Cast(duel, fire, WardBreach, ice);
        Assert.Single(ice.ActiveWards);

        var hit = resolver.Cast(duel, fire, S("storm.cutting-wind"), ice);
        Assert.Equal(343, hit.DamageDealt);
        Assert.Equal(657, ice.Health);
        Assert.Empty(ice.ActiveWards);
    }

    // ---- stun ------------------------------------------------------------------------------

    [Fact]
    public void A_stun_makes_the_target_skip_exactly_one_action_but_it_still_gains_its_pip()
    {
        // Run PvP-alternating (interleaved) so the stun cleanly skips Ice's own turn (a stun landing
        // mid-round in PvE plan-then-resolve would instead discard Ice's already-planned action). As
        // the side going SECOND, Ice gets one extra starting pip (W2 item 10): PowerPipChance 0 -> plain.
        // Round 1: Fire stuns Ice; Ice (acts second) is skipped (NOT asked) and un-stunned, keeping pips.
        // Round 2: Fire passes; Ice strikes once -> cinder-strike t=0 -> 295 -> Fire 1000 - 295 = 705.
        // Ice pips: start 4 +1 (second-side extra) = 5, +1 (R1) = 6, +1 after its stunned turn = 7, strike -3 = 4,
        // +1 after that turn (alternating play gains the next pip right after your own turn) = 5.
        var (duel, fire, ice) = OneVsOne(firePips: 4, icePips: 4);
        var strike = DuelAction.Cast(S("fire.cinder-strike"), fire);
        var outcome = new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, Controllers(
            (fire, new Script(DuelAction.Cast(StunBolt, ice), DuelAction.Pass)),
            (ice, new Script(strike))), maxRounds: 2, format: DuelFormat.PvPAlternating, startingTeam: 0);

        Assert.True(outcome.DrawByRoundLimit);
        Assert.Equal(705, fire.Health);
        Assert.Equal(1000, ice.Health);
        Assert.Equal(5, ice.Pips.Count);
        Assert.False(ice.StunnedNextAction);

        // Control run: no stun -> Ice strikes in BOTH rounds: 1000 - 590 = 410; pips 4 +1 extra +1 -3 +1 -3 +1 = 2.
        var (duel2, fire2, ice2) = OneVsOne(firePips: 4, icePips: 4);
        var strike2 = DuelAction.Cast(S("fire.cinder-strike"), fire2);
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel2, Controllers(
            (fire2, new Script()),
            (ice2, new Script(strike2, strike2))), maxRounds: 2, format: DuelFormat.PvPAlternating, startingTeam: 0);
        Assert.Equal(410, fire2.Health);
        Assert.Equal(2, ice2.Pips.Count);
    }

    // ---- DoT / HoT -------------------------------------------------------------------------

    [Theory]
    [InlineData(1, 825, 1)]   // one tick of 175 in R1 (1000 - 175), two ticks left
    [InlineData(2, 650, 1)]   // 1000 - 350
    [InlineData(3, 475, 0)]   // third and final tick (1000 - 525); effect pruned
    [InlineData(5, 475, 0)]   // nothing further after it expires
    public void Smolder_ticks_175_on_the_targets_turn_for_three_rounds(int rounds, int expectedHealth, int expectedActive)
    {
        var (duel, fire, ice) = OneVsOne();
        Run(duel, Controllers(
            (fire, new Script(DuelAction.Cast(S("fire.smolder"), ice))),
            (ice, new Script())), rounds);

        Assert.Equal(expectedHealth, ice.Health);
        Assert.Equal(expectedActive, ice.ActiveOverTimeCount);
    }

    [Fact]
    public void Smolder_ticks_meet_the_targets_resist()
    {
        // W2: each DoT tick re-meets the target's resist. Ice has 50% Fire resist, so a 175-base tick lands
        // 175 x (1 - 0.5) = 87.5 -> 88 (rounded away from zero, per tick); 3 ticks = 264 -> 736.
        var fire = Fire();
        var ice = Ice(resist: new Dictionary<string, double> { [SampleContent.Fire] = 0.5 });
        var duel = new DuelState(new[] { fire }, new[] { ice });

        Run(duel, Controllers(
            (fire, new Script(DuelAction.Cast(S("fire.smolder"), ice))),
            (ice, new Script())), rounds: 4);

        Assert.Equal(736, ice.Health);
    }

    [Theory]
    // W2: a HoT ticks on the HOLDER's own turn, just before it casts. Ice places the HoT on its own turn, so the
    // first tick is next round. rejuvenate (built in this class) = heal 55 on cast + hot 175 x 3. Fire first strikes twice (295 + 295):
    // Ice 1000 - 590 = 410. R1: cast heals 55 -> 465, no tick yet. R2..R4 tick +175: 640, 815, 990 (all under max 1000).
    [InlineData(1, 465, 1)]
    [InlineData(2, 640, 1)]
    [InlineData(3, 815, 1)]
    [InlineData(4, 990, 0)]   // third and final tick; pruned
    public void A_heal_plus_hot_card_heals_55_then_175_a_turn_on_the_holders_turn_for_three_rounds(int rounds, int expectedHealth, int expectedActive)
    {
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, fire, S("fire.cinder-strike"), ice);
        resolver.Cast(duel, fire, S("fire.cinder-strike"), ice);
        Assert.Equal(410, ice.Health);                             // 1000 - 295 - 295

        Run(duel, Controllers(
            (fire, new Script()),
            (ice, new Script(DuelAction.Cast(Rejuvenate, ice)))), rounds);

        Assert.Equal(expectedHealth, ice.Health);
        Assert.Equal(expectedActive, ice.ActiveOverTimeCount);
    }

    // ---- auras -----------------------------------------------------------------------------

    [Theory]
    // SelfAura (built in this class) = self aura, incoming -20% for 4 rounds, 0 pips. Fire casts it R1 (acts first), then Ice
    // sparks Fire every round: spark (80-120) t=0 -> 80 base; with the aura 80 * 0.80 = 64; without it 80.
    [InlineData(1, 936, 1)]   // 1000 - 64; aura has 3 rounds left
    [InlineData(4, 744, 0)]   // 4 x 64 = 256 -> 744; aura expires at end of R4
    [InlineData(5, 664, 0)]   // R5: aura gone -> plain 80 -> 664
    public void A_self_aura_cuts_incoming_damage_20_percent_for_exactly_four_rounds(int rounds, int expectedFireHealth, int expectedAuras)
    {
        var (duel, fire, ice) = OneVsOne();
        var spark = DuelAction.Cast(S("fire.spark"), fire);   // Ice casts the 80-120 damage card on Fire
        Run(duel, Controllers(
            (fire, new Script(DuelAction.Cast(SelfAura, fire))),
            (ice, new Script(spark, spark, spark, spark, spark))), rounds);

        Assert.Equal(expectedFireHealth, fire.Health);
        Assert.Equal(expectedAuras, fire.ActiveAuraCount);
    }

    [Fact]
    public void An_enemy_aura_raises_the_targets_incoming_damage_20_percent_for_four_rounds()
    {
        // EnemyAura (built in this class) = enemy aura, incoming +20% for 4 rounds, 0 pips. R1: Fire applies it to Ice.
        // R2: Fire sparks Ice: spark t=0 -> 80; 80 * 1.20 = 96 -> 904. The aura (4 rounds) has 2 rounds left after R2.
        var (duel, fire, ice) = OneVsOne();
        var spark = DuelAction.Cast(S("fire.spark"), ice);
        Run(duel, Controllers(
            (fire, new Script(DuelAction.Cast(EnemyAura, ice), spark)),
            (ice, new Script())), rounds: 2);

        Assert.Equal(904, ice.Health);
        Assert.Equal(1, ice.ActiveAuraCount);

        // Control run: no aura (Fire passes R1) -> 80 -> 920.
        var (duel2, fire2, ice2) = OneVsOne();
        var spark2 = DuelAction.Cast(S("fire.spark"), ice2);
        Run(duel2, Controllers(
            (fire2, new Script(DuelAction.Pass, spark2)),
            (ice2, new Script())), rounds: 2);
        Assert.Equal(920, ice2.Health);
    }

    // ---- all-enemies AoE -------------------------------------------------------------------

    [Fact]
    public void Wildfire_sweep_hits_every_enemy_with_per_target_resist()
    {
        // sweep 305-345 AoE, t=0 -> 305. Enemy 0 has 50% Fire resist: 305 * 0.5 = 152.5 -> 153 (away from zero) -> 847. Enemy 1: 305 -> 695. Total 458.
        var caster = Fire();
        var e0 = Ice(resist: new Dictionary<string, double> { [SampleContent.Fire] = 0.5 });
        var e1 = Ice();
        var duel = new DuelState(new[] { caster }, new[] { e0, e1 });
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        var result = resolver.CastAt(duel, caster, S("fire.wildfire-sweep"), new[] { e0, e1 });

        Assert.Equal(CastOutcome.Resolved, result.Outcome);
        Assert.Equal(847, e0.Health);
        Assert.Equal(695, e1.Health);
        Assert.Equal(458, result.TotalDamage);
        Assert.Equal(3, caster.Pips.Count);                         // 7 - 4 (paid once, not per target)
    }

    [Fact]
    public void Wildfire_sweep_shares_one_blade_across_all_targets_and_consumes_it_once()
    {
        // Flare Edge (+35%, fire) and Rime Edge (+35%, ice, which a fire hit does not match), then sweep: 305 * 1.35 = 411.75.
        // Enemy 0 (50% resist) -> 205.875 -> 206 -> 794; enemy 1 -> 411.75 -> 412 -> 588. Total 618. The fire blade is
        // consumed once, not per target; the ice blade waits.
        var caster = Fire();
        var e0 = Ice(resist: new Dictionary<string, double> { [SampleContent.Fire] = 0.5 });
        var e1 = Ice();
        var duel = new DuelState(new[] { caster }, new[] { e0, e1 });
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        resolver.Cast(duel, caster, S("fire.flare-edge"), caster);
        resolver.Cast(duel, caster, S("ice.rime-edge"), caster);
        var result = resolver.CastAt(duel, caster, S("fire.wildfire-sweep"), new[] { e0, e1 });

        Assert.Equal(794, e0.Health);
        Assert.Equal(588, e1.Health);
        Assert.Equal(618, result.TotalDamage);
        Assert.Single(caster.ActiveCharms);                        // the fire blade is used once; the ice one waits
    }

    [Fact]
    public void Engine_expands_wildfire_sweep_to_every_living_enemy_ignoring_the_named_target()
    {
        var caster = Fire();
        var e0 = Ice(resist: new Dictionary<string, double> { [SampleContent.Fire] = 0.5 });
        var e1 = Ice();
        var duel = new DuelState(new[] { caster }, new[] { e0, e1 });

        Run(duel, Controllers(
            (caster, new Script(DuelAction.Cast(S("fire.wildfire-sweep")))),   // no target named
            (e0, new Script()),
            (e1, new Script())), rounds: 1);

        Assert.Equal(847, e0.Health);                               // 305 * 0.5 = 152.5 -> 153
        Assert.Equal(695, e1.Health);                               // 305
    }

    // ---- multi-effect ----------------------------------------------------------------------

    [Fact]
    public void Scorch_lance_deals_direct_damage_and_places_a_dot_in_one_cast()
    {
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        var result = resolver.Cast(duel, fire, S("fire.scorch-lance"), ice);

        Assert.Equal(CastOutcome.Resolved, result.Outcome);
        Assert.Equal(100, result.DamageDealt);                      // fixed 100; DoT ticks are not part of the cast's damage
        Assert.Equal(900, ice.Health);
        Assert.Equal(1, ice.ActiveOverTimeCount);
        Assert.Equal(5, fire.Pips.Count);                          // 7 - 2
    }

    [Fact]
    public void Scorch_lance_blade_boosts_both_the_direct_hit_and_the_dot_baked_at_cast()
    {
        // The consumed outgoing charm is baked into the DoT's per-tick base at cast. R1: Fire casts Flare Edge (+35% fire).
        // R2: lance's direct 100 * 1.35 = 135 -> 865, and the DoT bakes 70 * 1.35 = 94.5 per tick, each tick
        // rounded away from zero on landing = 95. Ticks land on Ice's turn: R2 -95 -> 770, R3 -95 -> 675, R4 -95 -> 580.
        var (duel, fire, ice) = OneVsOne();
        Run(duel, Controllers(
            (fire, new Script(DuelAction.Cast(S("fire.flare-edge"), fire), DuelAction.Cast(S("fire.scorch-lance"), ice))),
            (ice, new Script())), rounds: 4);

        Assert.Equal(580, ice.Health);                             // 1000 - 135 - 95 - 95 - 95
        Assert.Equal(0, ice.ActiveOverTimeCount);
    }

    [Fact]
    public void Restoring_veil_is_a_fire_and_storm_ward_it_cuts_a_fire_hit_but_not_a_balance_hit()
    {
        // restoring-veil = one -70% fire ward and one -70% storm ward, 0 pips. Fire's spark (80 at t=0): 80 * 0.30 = 24 -> 976.
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, ice, S("ice.restoring-veil"), ice);
        Assert.Equal(2, ice.ActiveWards.Count);
        Assert.Equal(7, ice.Pips.Count);                            // 0-pip card

        var spark = resolver.Cast(duel, fire, S("fire.spark"), ice);
        Assert.Equal(24, spark.DamageDealt);
        Assert.Equal(976, ice.Health);
        Assert.Single(ice.ActiveWards);                             // the storm ward is still there

        // Control: a BALANCE-school hit matches neither ward: both stay, damage is the full
        // lopsided-ledger min 160.
        var (duel2, fire2, ice2) = OneVsOne();
        var resolver2 = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver2.Cast(duel2, ice2, S("ice.restoring-veil"), ice2);
        var ledger = resolver2.Cast(duel2, fire2, S("balance.lopsided-ledger"), ice2);
        Assert.Equal(160, ledger.DamageDealt);
        Assert.Equal(2, ice2.ActiveWards.Count);
    }
}
