using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The ten-card swap of 2026-12-03 (<c>docs/borrowed-card-swap.md</c>): every stored value typed by hand from that table, the
/// retired ids gone, the decks on the new ids with the same copy counts, and one hand-worked scene per new effect shape.
/// Every number below has its arithmetic beside it; <c>rng.Remaining == 0</c> pins the exact roll count where rolls are scripted.
/// </summary>
public class BorrowedCardSwapTests
{
    // E7/U24: the website-lane overlay changes runtime Level/PvPLevel; this golden verifies the authored card file / card-levels research, so it loads the pre-overlay pack. The overlay is pinned by CardLaneTests.
    private static ContentPack Pack => SampleContent.StarterPackNoLanes;
    private static Spell S(string id) => Pack.Spell(id);

    private static Combatant Mage(string school, int pips = 7, IReadOnlyDictionary<string, double>? resist = null) =>
        new(school + " mage", school, maxHealth: 1000, startingPips: pips, resist: resist);

    private static readonly string[] Fire = ["fire"];

    // ---- the table ----

    /// <summary>(id, name, school, pips, accuracy, mode, allowedInPvP, pvpLevel, effects), one row per line of the swap table.</summary>
    public static IEnumerable<object?[]> Table()
    {
        static object?[] Row(string id, string name, string school, int pips, double acc, TargetMode mode, bool pvp, int? level, params SpellEffect[] fx)
            => [id, name, school, pips, acc, mode, pvp, level, fx];

        yield return Row("fire.spark", "Flint Flick", "fire", 1, 0.75, TargetMode.SingleEnemy, true, null, new DamageEffect(80, 120));
        yield return Row("fire.triple-tinder", "Triple Tinder", "fire", 2, 1.00, TargetMode.SingleEnemy, true, 40,
            new TrapEffect(0.40, Fire), new TrapEffect(0.40, Fire), new TrapEffect(0.40, Fire));
        yield return Row("fire.smolder", "Smolder", "fire", 5, 0.75, TargetMode.AllEnemies, false, null, new DotEffect(175, 3));
        yield return Row("fire.wildfire-sweep", "Wildfire Sweep", "fire", 4, 0.75, TargetMode.AllEnemies, false, null, new DamageEffect(305, 345));
        yield return Row("fire.ember-plume", "Ember Plume", "fire", 5, 0.75, TargetMode.SingleEnemy, true, 40, new DamageEffect(515, 595));
        yield return Row("ice.rimeball-lob", "Rimeball Lob", "ice", 3, 0.80, TargetMode.SingleEnemy, true, null, new DamageEffect(240, 300));
        yield return Row("ice.whiteout-squall", "Whiteout Squall", "ice", 4, 0.80, TargetMode.AllEnemies, false, null, new DamageEffect(250, 290));
        yield return Row("storm.loosened-grip", "Loosened Grip", "storm", 0, 1.00, TargetMode.SingleEnemy, true, null, new DispelEffect(DispelKind.Charm));   // house rule: PvpHouseRuleTests
        yield return Row("storm.thunderhead-verdict", "Thunderhead Verdict", "storm", 7, 0.70, TargetMode.AllEnemies, false, null,
            new DamageEffect(690), new StunEffect());
        yield return Row("storm.charged-front", "Charged Front", "storm", 1, 1.00, TargetMode.AllEnemies, true, 30, new TrapEffect(0.25, ["storm"]));
    }

    [Theory]
    [MemberData(nameof(Table))]
    public void Each_swapped_card_stores_exactly_the_values_of_the_swap_table(
        string id, string name, string school, int pips, double accuracy, TargetMode mode, bool pvp, int? level, SpellEffect[] effects)
    {
        var spell = S(id);
        Assert.Equal(name, spell.Name);
        Assert.Equal(school, spell.SchoolId);
        Assert.Equal(pips, spell.PipCost);
        Assert.Equal(accuracy, spell.Accuracy);
        Assert.Equal(mode, spell.Mode);
        Assert.True(spell.AllowedInPvE);
        Assert.Equal(pvp, spell.AllowedInPvP);
        Assert.Equal(level, spell.PvPLevel);
        Assert.Null(spell.MaxCopies);
        Assert.Empty(spell.CasterEffects);
        Assert.Equal(effects.Length, spell.Effects.Count);
        for (var i = 0; i < effects.Length; i++)
            ContentPackParityTests.AssertEffectEqual(effects[i], spell.Effects[i]);
    }

    [Fact]
    public void The_seven_retired_ids_are_gone_and_the_pack_still_holds_sixty_spells()
    {
        foreach (var old in new[] { "fire.ignite", "fire.war-fervor", "ice.mend", "ice.rejuvenate", "storm.shatter-ward", "storm.still-air", "storm.smothering-air" })
            Assert.DoesNotContain(Pack.Spells, s => s.Id == old);
        Assert.Equal(60 + 53 + 226 + 83 + 128 + 27 + 56 + 36 + 18 + 101 + 339 + ItemCardTests.ItemOnlySpells, Pack.Spells.Count);   // C7: + the item-only spells (only gear grants them), at the end; the 60 older cards stay; the cards50 spec (section 4) adds 53
    }

    [Fact]
    public void The_starter_decks_hold_the_new_ids_with_the_same_copy_counts()
    {
        static string Show(Deck d) => string.Join(" ", d.Cards.Select(c => $"{c.SpellId} x{c.Copies}"));
        Assert.Equal("fire.spark x3 fire.triple-tinder x2 fire.cinder-strike x2 fire.smolder x2 fire.scorch-lance x1 fire.ember-plume x1 " +
                     "fire.wildfire-sweep x1 balance.tally-reset x1", Show(Pack.DeckById("deck.fire-starter")));
        Assert.Equal("ice.tidewall x3 ice.rimeball-lob x2 ice.whiteout-squall x2 ice.restoring-veil x2 ice.sapping-mist x1 balance.tally-reset x1",
            Show(Pack.DeckById("deck.ice-starter")));
        Assert.Equal("storm.cutting-wind x3 storm.snare-gust x2 storm.sever-charm x2 storm.loosened-grip x2 storm.thunderhead-verdict x1 " +
                     "storm.charged-front x1 balance.tally-reset x1", Show(Pack.DeckById("deck.storm-starter")));
        Assert.Equal(new[] { ("fire.triple-tinder", 1), ("fire.flare-edge", 1), ("fire.scorch-lance", 1) },
            Pack.DeckById("deck.fire-starter").SideCards.Select(c => (c.SpellId, c.Copies)));
        // Every card of a deck is a card of the pack; a boss deck may also hold a spell only bosses have (0.8.3).
        Assert.All(Pack.Decks, d => Assert.DoesNotContain(d.Cards.Concat(d.SideCards), c => Pack.Spells.All(s => s.Id != c.SpellId)
            && !(d.Id.StartsWith("deck.boss-", StringComparison.Ordinal) && Pack.BossSpells.Any(s => s.Id == c.SpellId))));
    }

    // ---- Fuel: three identical traps do not multiply on one hit ----

    [Fact]
    public void Triple_tinder_puts_three_fire_traps_on_the_target_and_each_fire_hit_uses_only_one()
    {
        // Three identical +40% fire traps. A hit of 100 uses ONE of them: 100 x 1.40 = 140; three hits use all three; the fourth is plain.
        var fire = Mage("fire");
        var ice = Mage("ice");
        var duel = new DuelState(new[] { fire }, new[] { ice });
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        var hit = new Spell("test.hit", "Hit", "fire", 0, 1.0, new DamageEffect(100));

        resolver.Cast(duel, fire, S("fire.triple-tinder"), ice);
        Assert.Equal(5, fire.Pips.Count);                           // 7 - 2
        Assert.Equal(3, ice.ActiveWards.Count);
        Assert.Equal(140, resolver.Cast(duel, fire, hit, ice).DamageDealt);
        Assert.Equal(2, ice.ActiveWards.Count);
        Assert.Equal(140, resolver.Cast(duel, fire, hit, ice).DamageDealt);
        Assert.Equal(140, resolver.Cast(duel, fire, hit, ice).DamageDealt);
        Assert.Empty(ice.ActiveWards);
        Assert.Equal(100, resolver.Cast(duel, fire, hit, ice).DamageDealt);   // control: nothing left to use
        Assert.Equal(1000 - 140 * 3 - 100, ice.Health);              // 480

        // A hit of another school meets none of them.
        var (d, f, i) = OneVsOne();
        var r = new TurnResolver(ScriptedRandom.AlwaysHit);
        r.Cast(d, f, S("fire.triple-tinder"), i);
        Assert.Equal(70, r.Cast(d, f, S("myth.dusk-flutter"), i).DamageDealt);   // myth, t=0 -> 70: no trap meets it
        Assert.Equal(3, i.ActiveWards.Count);
    }

    [Fact]
    public void Each_tick_of_a_burn_uses_one_of_the_three_traps_too()
    {
        // Fire casts Triple Tinder (R1), then Scorch Lance (R2): direct 100 x 1.40 = 140 (second trap left: 2), then a burn of
        // 70 x 3 whose ticks land on Ice's turn: R2 70 x 1.40 = 98 (1 left), R3 98 (0 left), R4 70 (plain). Ice: 1000 - 140 - 98 - 98 - 70 = 594.
        var fire = Mage("fire");
        var ice = Mage("ice");
        var duel = new DuelState(new[] { fire }, new[] { ice });
        var outcome = new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [fire] = new Script(DuelAction.Cast(S("fire.triple-tinder"), ice), DuelAction.Cast(S("fire.scorch-lance"), ice)),
            [ice] = new Script(),
        }, maxRounds: 4);

        Assert.True(outcome.DrawByRoundLimit);
        Assert.Equal(594, ice.Health);
        Assert.Empty(ice.ActiveWards);
        Assert.Equal(0, ice.ActiveOverTimeCount);
    }

    // ---- Windstorm: one storm trap on every enemy ----

    [Fact]
    public void Charged_front_leaves_one_storm_trap_on_each_enemy_and_a_storm_hit_uses_only_that_ones()
    {
        var storm = Mage("storm");
        var e0 = Mage("ice");
        var e1 = Mage("ice");
        var duel = new DuelState(new[] { storm }, new[] { e0, e1 });
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        var cast = resolver.CastAt(duel, storm, S("storm.charged-front"), new[] { e0, e1 });
        Assert.Equal(CastOutcome.Resolved, cast.Outcome);
        Assert.Equal(6, storm.Pips.Count);                          // 7 - 1, paid once
        Assert.Single(e0.ActiveWards);
        Assert.Single(e1.ActiveWards);

        // A storm hit on e0 (cutting-wind t=0 -> 245): 245 x 1.25 = 306.25 -> 306. e1's trap is still there.
        Assert.Equal(306, resolver.Cast(duel, storm, S("storm.cutting-wind"), e0).DamageDealt);
        Assert.Empty(e0.ActiveWards);
        Assert.Single(e1.ActiveWards);

        // Control: a fire hit on e1 does not meet a storm trap: plain 100, trap kept.
        var fireHit = new Spell("test.fire-hit", "Fire Hit", "fire", 0, 1.0, new DamageEffect(100));
        Assert.Equal(100, resolver.Cast(duel, storm, fireHit, e1).DamageDealt);
        Assert.Single(e1.ActiveWards);
    }

    // ---- Disarm: strips the newest helpful charm ----

    [Fact]
    public void Loosened_grip_strips_the_newest_blade_and_leaves_the_older_one_and_the_wards()
    {
        // Ice holds Tidewall (ward), then Rime Edge (+35% ice), then Flare Edge (+35% fire, newest). The grip takes Flare Edge.
        // Ice then strikes with Cinder Strike (fire school, t=0 -> 295): no fire blade is left, so 295, and the ice blade waits.
        var (duel, fire, ice) = OneVsOne();
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver.Cast(duel, ice, S("ice.tidewall"), ice);
        resolver.Cast(duel, ice, S("ice.rime-edge"), ice);
        resolver.Cast(duel, ice, S("fire.flare-edge"), ice);
        Assert.Equal(2, ice.ActiveCharms.Count);

        resolver.Cast(duel, fire, S("storm.loosened-grip"), ice);
        Assert.Equal(7, fire.Pips.Count);                           // free
        Assert.Single(ice.ActiveCharms);
        Assert.Single(ice.ActiveWards);                             // a ward is not a charm
        Assert.Equal(295, resolver.Cast(duel, ice, S("fire.cinder-strike"), fire).DamageDealt);
        Assert.Single(ice.ActiveCharms);                            // the ice blade did not match a fire hit

        // Control: without the grip, the fire blade lands: 295 x 1.35 = 398.25 -> 398.
        var (duel2, fire2, ice2) = OneVsOne();
        var resolver2 = new TurnResolver(ScriptedRandom.AlwaysHit);
        resolver2.Cast(duel2, ice2, S("ice.rime-edge"), ice2);
        resolver2.Cast(duel2, ice2, S("fire.flare-edge"), ice2);
        Assert.Equal(398, resolver2.Cast(duel2, ice2, S("fire.cinder-strike"), fire2).DamageDealt);
    }

    // ---- Storm Lord: damage on every enemy, then a stun on each ----

    [Fact]
    public void Thunderhead_verdict_hits_every_enemy_for_690_with_its_resist_and_stuns_each()
    {
        // Seven storm pips, accuracy 0.70: roll 0.0 lands, fixed damage so no range roll. Enemy 0 resists storm 50%:
        // 690 x 0.5 = 345 -> 655. Enemy 1: 690 -> 310. Total 1035. Both are stunned; the cast cost all 7 pips, paid once.
        var rng = new ScriptedRandom(0.0);
        var caster = Mage("storm");
        var e0 = Mage("ice", resist: new Dictionary<string, double> { ["storm"] = 0.5 });
        var e1 = Mage("ice");
        var duel = new DuelState(new[] { caster }, new[] { e0, e1 });

        var result = new TurnResolver(rng).CastAt(duel, caster, S("storm.thunderhead-verdict"), new[] { e0, e1 });

        Assert.Equal(CastOutcome.Resolved, result.Outcome);
        Assert.Equal(655, e0.Health);
        Assert.Equal(310, e1.Health);
        Assert.Equal(1035, result.TotalDamage);
        Assert.True(e0.StunnedNextAction);
        Assert.True(e1.StunnedNextAction);
        Assert.Equal(0, caster.Pips.Count);
        Assert.Equal(0, rng.Remaining);

        // Control: a miss (roll 0.70 is not below 0.70) does nothing at all, and the pips stay.
        var rng2 = new ScriptedRandom(0.70);
        var (c2, a, b) = (Mage("storm"), Mage("ice"), Mage("ice"));
        var miss = new TurnResolver(rng2).CastAt(new DuelState(new[] { c2 }, new[] { a, b }), c2, S("storm.thunderhead-verdict"), new[] { a, b });
        Assert.Equal(CastOutcome.Fizzled, miss.Outcome);
        Assert.Equal((1000, 1000, false, false, 7), (a.Health, b.Health, a.StunnedNextAction, b.StunnedNextAction, c2.Pips.Count));
        Assert.Equal(0, rng2.Remaining);
    }

    // ---- the plain damage cards: one range roll shared by every target ----

    [Fact]
    public void Ember_plume_rolls_a_515_to_595_range_one_accuracy_roll_and_one_range_roll()
    {
        // Accuracy 0.75: roll 0.5 lands. Range roll t = 0.5: 515 + round(0.5 x 80) = 555. Fire pays 5 of 7.
        var rng = new ScriptedRandom(0.5, 0.5);
        var fire = Mage("fire");
        var ice = Mage("ice");
        var result = new TurnResolver(rng).Cast(new DuelState(new[] { fire }, new[] { ice }), fire, S("fire.ember-plume"), ice);
        Assert.Equal(555, result.DamageDealt);
        Assert.Equal(445, ice.Health);
        Assert.Equal(2, fire.Pips.Count);
        Assert.Equal(0, rng.Remaining);
    }

    [Fact]
    public void Rimeball_lob_tops_out_at_300_and_fizzles_on_a_roll_of_exactly_its_accuracy()
    {
        // Accuracy 0.80, range 240-300: roll 0.5 lands, t = 1.0 -> 240 + 60 = 300. Ice pays 3 of 7.
        var rng = new ScriptedRandom(0.5, 1.0);
        var ice = Mage("ice");
        var fire = Mage("fire");
        Assert.Equal(300, new TurnResolver(rng).Cast(new DuelState(new[] { ice }, new[] { fire }), ice, S("ice.rimeball-lob"), fire).DamageDealt);
        Assert.Equal(4, ice.Pips.Count);
        Assert.Equal(0, rng.Remaining);

        // Control: roll 0.80 is not below 0.80: fizzle, no range roll, pips kept.
        var rng2 = new ScriptedRandom(0.80);
        var (i2, f2) = (Mage("ice"), Mage("fire"));
        var miss = new TurnResolver(rng2).Cast(new DuelState(new[] { i2 }, new[] { f2 }), i2, S("ice.rimeball-lob"), f2);
        Assert.Equal(CastOutcome.Fizzled, miss.Outcome);
        Assert.Equal(1000, f2.Health);
        Assert.Equal(7, i2.Pips.Count);
        Assert.Equal(0, rng2.Remaining);
    }

    [Fact]
    public void Whiteout_squall_takes_one_shared_range_roll_for_both_enemies()
    {
        // Accuracy 0.80: roll 0.5 lands. ONE range roll t = 0.25: 250 + round(0.25 x 40) = 260 for BOTH. 1000 - 260 = 740 each, total 520,
        // pips 7 - 4 = 3. A per-target roll would need a third scripted value and fail the Remaining check.
        var rng = new ScriptedRandom(0.5, 0.25);
        var ice = Mage("ice");
        var e0 = Mage("fire");
        var e1 = Mage("fire");
        var result = new TurnResolver(rng).CastAt(new DuelState(new[] { ice }, new[] { e0, e1 }), ice, S("ice.whiteout-squall"), new[] { e0, e1 });
        Assert.Equal((740, 740, 520, 3), (e0.Health, e1.Health, result.TotalDamage, ice.Pips.Count));
        Assert.Equal(0, rng.Remaining);
    }

    [Fact]
    public void Smolder_puts_a_175_a_tick_burn_on_every_enemy_for_five_pips()
    {
        var fire = Mage("fire");
        var e0 = Mage("ice");
        var e1 = Mage("ice");
        var duel = new DuelState(new[] { fire }, new[] { e0, e1 });
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [fire] = new Script(DuelAction.Cast(S("fire.smolder"))),   // no target named: every enemy
            [e0] = new Script(),
            [e1] = new Script(),
        }, maxRounds: 3);

        // Three ticks of 175 each (the first lands in round 1): 1000 - 525 = 475, both burns spent.
        Assert.Equal((475, 475, 0, 0), (e0.Health, e1.Health, e0.ActiveOverTimeCount, e1.ActiveOverTimeCount));
    }

    // ---- helpers ----

    private static (DuelState, Combatant, Combatant) OneVsOne()
    {
        var f = Mage("fire");
        var i = Mage("ice");
        return (new DuelState(new[] { f }, new[] { i }), f, i);
    }

    private sealed class Script(params DuelAction[] actions) : IDuelController
    {
        private readonly Queue<DuelAction> _queue = new(actions);
        public DuelAction SelectAction(DuelState duel, Combatant actor) => _queue.Count > 0 ? _queue.Dequeue() : DuelAction.Pass;
    }
}
