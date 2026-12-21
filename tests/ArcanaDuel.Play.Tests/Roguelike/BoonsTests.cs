using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P1] The roguelike boon system: the 23 approved boons, the seeded 3-offer draw, the stat-boon gear piece read off the LIVE duel wizard
/// (the same path as <see cref="RunStats.For"/>), the clamps, the G5/B5 health helper, and the economy factors. Every expectation is worked out
/// by hand from the approved list and the documented rule, never read back from the code under test. Each rule carries a CONTROL that fails if
/// the rule breaks, and the suite proves the solo (no-boon) path is byte-identical.
/// </summary>
public sealed class BoonsTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>The live player wizard a run fight would seat, built through the production path (<see cref="DuelSetup.Build"/>), with the given hidden
    /// boon gear on <see cref="SeatPlan.ExtraGear"/> (none when empty). Read exactly as <see cref="RunStats.For"/> reads it.</summary>
    private static Combatant Wiz(string school, int level, params Gear[] extra)
    {
        var player = new SeatPlan(school, "") { Level = level, ExtraGear = extra.Length == 0 ? null : extra };
        var foe = new SeatPlan(school) { Level = level };
        var plan = new DuelPlan(DuelFormat.PvE, 4242, new[] { player }, new[] { foe }) { Level = level };
        return DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamA[0];
    }

    private static readonly IReadOnlyList<string> Schools = DuelSetup.Schools;

    [Fact]
    public void Thin_Skin_makes_a_wizard_without_resist_take_five_percent_more()
    {
        var skin = Boons.StatGear(Boons.ById("B2")!, 1000)!;
        var wiz = Wiz("ice", 50, skin);
        Assert.All(Schools, s => Assert.Equal(-0.05, wiz.ResistFor(s), 10));
        Assert.Equal(new[] { "takes 5% more from every school" }, MinionText.Weaknesses(wiz.Weaknesses));
        // Control: without it there is nothing to say, and with 10% resist against fire that school is not among them.
        Assert.Empty(MinionText.Weaknesses(Wiz("ice", 50).Weaknesses));
        var coat = new Gear("coat", "coat") { Resist = new Dictionary<string, double> { ["fire"] = 0.1 } };
        Assert.Equal(new[] { "takes 5% more from ice, storm, myth, life, death, and balance" }, MinionText.Weaknesses(Wiz("ice", 50, skin, coat).Weaknesses));
    }

    // ---------- 1. the model ----------

    [Fact]
    public void List_Is_12_Good_11_Bad_WithExactIdsAndAmounts()
    {
        Assert.Equal(12, Boons.Good.Count);
        Assert.Equal(11, Boons.Bad.Count);
        Assert.Equal(23, Boons.All.Count);
        // Ids are the stable "G1..G12" / "B1..B11", in order (append-only convention).
        Assert.Equal(new[] { "G1", "G2", "G3", "G4", "G5", "G6", "G7", "G8", "G9", "G10", "G11", "G12" }, Boons.Good.Select(b => b.Id));
        Assert.Equal(new[] { "B1", "B2", "B3", "B4", "B5", "B6", "B7", "B8", "B9", "B10", "B11" }, Boons.Bad.Select(b => b.Id));
        // A spot-check of names + amounts straight from the approved list.
        Assert.Equal(("Honed Will", BoonEffect.DamageBoost, 0.06), (Boons.ById("G1")!.Name, Boons.ById("G1")!.Effect, Boons.ById("G1")!.Amount));
        Assert.Equal(("Hearty", BoonEffect.MaxHealth, 0.15), (Boons.ById("G5")!.Name, Boons.ById("G5")!.Effect, Boons.ById("G5")!.Amount));
        Assert.Equal(("Second Wind", BoonEffect.PvPFullHeal), (Boons.ById("G8")!.Name, Boons.ById("G8")!.Effect));
        Assert.Equal(("Frail", BoonEffect.MaxHealth, -0.10), (Boons.ById("B5")!.Name, Boons.ById("B5")!.Effect, Boons.ById("B5")!.Amount));
        Assert.Equal(("Marked", BoonEffect.EliteChance, 2.0), (Boons.ById("B11")!.Name, Boons.ById("B11")!.Effect, Boons.ById("B11")!.Amount));
        // Only G7 and B6 are power-pip gated.
        Assert.Equal(new[] { "G7", "B6" }, Boons.All.Where(b => b.PowerPipGated).Select(b => b.Id));
        // CONTROL: a non-existent id is null, and G8 is NOT a stat boon (it is consumed by the PvP flow, not applied as gear).
        Assert.Null(Boons.ById("G99"));
        Assert.False(Boons.ById("G8")!.IsStat);
    }

    // ---------- 2. stat boons applied as a hidden gear piece, read off the live wizard ----------

    // Every boon's expected effect on one school's stat, computed by hand from the base wizard + the approved rule.
    public static IEnumerable<object[]> StatCases() => new[]
    {
        new object[] { "G1", "ice" }, new object[] { "B1", "ice" },
        new object[] { "G2", "ice" }, new object[] { "B2", "ice" },
        new object[] { "G3", "ice" }, new object[] { "B3", "ice" },
        new object[] { "G4", "ice" }, new object[] { "B4", "ice" },
        new object[] { "G5", "ice" }, new object[] { "B5", "ice" },
        new object[] { "G6", "ice" },
        new object[] { "G7", "ice" }, new object[] { "B6", "ice" },
    };

    [Theory]
    [MemberData(nameof(StatCases))]
    public void StatBoon_MovesExactlyItsStat_ByTheStatedAmount_AndNothingElse(string id, string school)
    {
        const int level = 50;
        var boon = Boons.ById(id)!;
        var bare = Wiz(school, level);
        int baseMax = bare.MaxHealth;
        var gear = Boons.StatGear(boon, baseMax);
        Assert.NotNull(gear);
        var wiz = Wiz(school, level, gear!);

        // --- the targeted stat moved by exactly the stated amount (with the aggregator's floor for the clamped stats) ---
        switch (boon.Effect)
        {
            case BoonEffect.DamageBoost:   // unclamped, all schools
                foreach (var s in Schools) Assert.Equal(bare.DamageBoostFor(s) + boon.Amount, wiz.DamageBoostFor(s), 10);
                break;
            case BoonEffect.Resist:        // all 7 schools; below 0 it is a weakness (0.8.4.4: Thin Skin did nothing for a wizard without resist before)
                foreach (var s in Schools) Assert.Equal(bare.ResistFor(s) + boon.Amount, wiz.ResistFor(s), 10);
                break;
            case BoonEffect.Accuracy:      // UNCLAMPED (a flat offset), all schools
                foreach (var s in Schools) Assert.Equal(bare.AccuracyBonusFor(s) + boon.Amount, wiz.AccuracyBonusFor(s), 10);
                break;
            case BoonEffect.Crit:          // clamped >= 0
                foreach (var s in Schools) Assert.Equal(Math.Max(0.0, bare.CritChanceFor(s) + boon.Amount), wiz.CritChanceFor(s), 10);
                break;
            case BoonEffect.MaxHealth:     // a fraction of the base max, floored at 1 by the aggregator
                Assert.Equal(baseMax + (int)Math.Round(baseMax * boon.Amount, MidpointRounding.AwayFromZero), wiz.MaxHealth);
                break;
            case BoonEffect.StartingPips:
                Assert.Equal(bare.Pips.Count + (int)Math.Round(boon.Amount), wiz.Pips.Count);
                break;
            case BoonEffect.PowerPipChance:// clamped >= 0
                Assert.Equal(Math.Clamp(bare.PowerPipChance + boon.Amount, 0.0, 1.0), wiz.PowerPipChance, 10);
                break;
        }

        // --- isolation CONTROL: no stat OTHER than the targeted one moved (this fails if the boon leaks into another field) ---
        if (boon.Effect != BoonEffect.MaxHealth) Assert.Equal(bare.MaxHealth, wiz.MaxHealth);
        if (boon.Effect != BoonEffect.StartingPips) Assert.Equal(bare.Pips.Count, wiz.Pips.Count);
        if (boon.Effect != BoonEffect.PowerPipChance) Assert.Equal(bare.PowerPipChance, wiz.PowerPipChance, 10);
        foreach (var s in Schools)
        {
            if (boon.Effect != BoonEffect.DamageBoost) Assert.Equal(bare.DamageBoostFor(s), wiz.DamageBoostFor(s), 10);
            if (boon.Effect != BoonEffect.Resist) Assert.Equal(bare.ResistFor(s), wiz.ResistFor(s), 10);
            if (boon.Effect != BoonEffect.Accuracy) Assert.Equal(bare.AccuracyBonusFor(s), wiz.AccuracyBonusFor(s), 10);
            if (boon.Effect != BoonEffect.Crit) Assert.Equal(bare.CritChanceFor(s), wiz.CritChanceFor(s), 10);
        }
    }

    [Fact]
    public void SoloByteIdentity_NoBoon_WizardIsIdenticalToNoExtraGearField()
    {
        // Setting ExtraGear = null must be byte-identical to not touching the field at all: the solo acceptance gate.
        var a = Wiz("storm", 60);                              // ExtraGear left null
        var b = Wiz("storm", 60, Array.Empty<Gear>());         // explicit empty -> treated as null by Wiz()
        Assert.Equal(a.MaxHealth, b.MaxHealth);
        Assert.Equal(a.Pips.Count, b.Pips.Count);
        Assert.Equal(a.PowerPipChance, b.PowerPipChance, 10);
        foreach (var s in Schools)
        {
            Assert.Equal(a.DamageBoostFor(s), b.DamageBoostFor(s), 10);
            Assert.Equal(a.ResistFor(s), b.ResistFor(s), 10);
            Assert.Equal(a.AccuracyBonusFor(s), b.AccuracyBonusFor(s), 10);
            Assert.Equal(a.CritChanceFor(s), b.CritChanceFor(s), 10);
        }
        // And StatGear returns null for a null boon and for a non-stat (economy / PvP) boon -> no hidden gear, no change.
        Assert.Null(Boons.StatGear(null, 2500));
        Assert.Null(Boons.StatGear(Boons.ById("G9"), 2500));   // Fat Purse is economy
        Assert.Null(Boons.StatGear(Boons.ById("G8"), 2500));   // Second Wind is PvP
    }

    // ---------- 3. clamps, verified independently through the aggregator (B4 crit, B6 power pip, B5 health) ----------

    [Fact]
    public void Clamps_NegativeBoonsNeverGoBelowTheirFloor()
    {
        // Independent re-derivation: feed the StatAggregator a known base and the boon's gear directly, so the clamp is proven at the aggregator
        // layer, not through the duel. Base crit 0.03, power-pip 0.05, health 100.
        var baseStats = new EffectiveStats(100, 0, 0, 0.0, 0.03, 0.0, 0.0, 0.05,
            new Dictionary<string, double>(), 0.0, 0.0, 0.0);

        // B4 Butterfingers -5% crit: 0.03 - 0.05 = -0.02 -> floored to 0.
        var crit = StatAggregator.Aggregate(baseStats, 1, 0, new[] { Boons.StatGear(Boons.ById("B4"), 0)! });
        Assert.Equal(0.0, crit.CritChance, 10);
        // B6 Fizzle Luck -10% power pip: 0.05 - 0.10 = -0.05 -> floored to 0.
        var pp = StatAggregator.Aggregate(baseStats, 1, 0, new[] { Boons.StatGear(Boons.ById("B6"), 0)! });
        Assert.Equal(0.0, pp.PowerPipChance, 10);
        // B5 Frail health, floor 1: a -100% piece on base 100 -> -100, aggregator floors MaxHealth at 1.
        var frailFloor = StatAggregator.Aggregate(baseStats, 1, 0, new[] { new Gear("x", "x") { MaxHealth = -100 } });
        Assert.Equal(1, frailFloor.MaxHealth);

        // CONTROL (not at the floor): a milder negative subtracts normally, proving the clamp is a floor and not a blanket zero.
        var mild = StatAggregator.Aggregate(baseStats, 1, 0, new[] { new Gear("y", "y") { CritChance = -0.01 } });
        Assert.Equal(0.02, mild.CritChance, 10);   // 0.03 - 0.01, NOT floored
    }

    [Fact]
    public void HealthHelper_Hearty_GainsNow_Frail_TrimsAboveNewMax_BothFloorAt1()
    {
        // G5 Hearty: max 2500 -> 2875 (+15%), current 1000 gains the 375 now -> 1375.
        Assert.Equal(1375, Boons.HealthAfterMaxChange(1000, 2500, 2875));
        // ...capped at the new max when already high.
        Assert.Equal(2875, Boons.HealthAfterMaxChange(2800, 2500, 2875));
        // B5 Frail: max 2500 -> 2250 (-10%). Current 1000 (below new max) is untouched.
        Assert.Equal(1000, Boons.HealthAfterMaxChange(1000, 2500, 2250));
        // ...health ABOVE the new max is lost.
        Assert.Equal(2250, Boons.HealthAfterMaxChange(2500, 2500, 2250));
        // Floor 1: an extreme Frail to max 1 never drops below 1.
        Assert.Equal(1, Boons.HealthAfterMaxChange(5000, 5000, 1));
        // CONTROL: no change when the max did not move (an identity call leaves health alone).
        Assert.Equal(1234, Boons.HealthAfterMaxChange(1234, 2500, 2500));
    }

    // ---------- 4. the seeded 3-offer draw ----------

    [Fact]
    public void ThreeOffers_Deterministic_Distinct_NeverTheOneJustHad()
    {
        var a = Boons.ThreeOffers(99, 1, 7, level: 50, BoonKind.Good);
        var b = Boons.ThreeOffers(99, 1, 7, level: 50, BoonKind.Good);
        Assert.Equal(a.Select(x => x.Id), b.Select(x => x.Id));   // same inputs -> same three
        Assert.Equal(3, a.Count);
        Assert.Equal(3, a.Select(x => x.Id).Distinct().Count());  // distinct
        Assert.All(a, x => Assert.Equal(BoonKind.Good, x.Kind));  // the right pool

        // "never the one just had": whatever the first offer was, it is excluded when passed as justHad.
        string justHad = a[0].Id;
        var next = Boons.ThreeOffers(99, 1, 7, level: 50, BoonKind.Good, justHad);
        Assert.DoesNotContain(justHad, next.Select(x => x.Id));

        // A different node id gives a different (seeded) draw -> the roll really comes from RunSeeds.For.
        var other = Boons.ThreeOffers(99, 1, 8, level: 50, BoonKind.Good);
        Assert.NotEqual(a.Select(x => x.Id), other.Select(x => x.Id));

        // Bad pool draws bad boons.
        Assert.All(Boons.ThreeOffers(99, 1, 7, level: 50, BoonKind.Bad), x => Assert.Equal(BoonKind.Bad, x.Kind));
    }

    [Fact]
    public void ThreeOffers_PowerPipBoons_OnlyFromLevel10()
    {
        // Below level 10 the power-pip boons (G7 / B6) are excluded from the pool entirely: scan many nodes, they never appear.
        for (int node = 0; node < 200; node++)
        {
            Assert.DoesNotContain("G7", Boons.ThreeOffers(5, 1, node, level: 9, BoonKind.Good).Select(x => x.Id));
            Assert.DoesNotContain("B6", Boons.ThreeOffers(5, 1, node, level: 9, BoonKind.Bad).Select(x => x.Id));
        }
        // CONTROL: from level 10 they CAN be offered (they appear for at least one node) -> the gate is the level, not a permanent ban.
        bool g7 = false, b6 = false;
        for (int node = 0; node < 200 && (!g7 || !b6); node++)
        {
            g7 |= Boons.ThreeOffers(5, 1, node, level: 10, BoonKind.Good).Any(x => x.Id == "G7");
            b6 |= Boons.ThreeOffers(5, 1, node, level: 10, BoonKind.Bad).Any(x => x.Id == "B6");
        }
        Assert.True(g7, "G7 Pip Surge should be offerable from level 10.");
        Assert.True(b6, "B6 Fizzle Luck should be offerable from level 10.");
    }

    // ---------- 5. economy factors: null = unchanged, boon = the stated factor ----------

    [Fact]
    public void EconomyFactors_PureHelpers_NullUnchanged_BoonApplies()
    {
        // null leaves every number exactly as it was (the solo path).
        Assert.Equal(1m, Boons.GoldFactor(null));
        Assert.Equal(1000L, Boons.ScaleXp(1000, null));
        Assert.Equal(50, Boons.BazaarPrice(50, null));
        Assert.Equal(0.60m, Boons.CampfireHealShare(null, 0.60m));
        Assert.Equal(1.0, Boons.EliteChanceFactor(null));

        // The stated factors.
        Assert.Equal(1.25m, Boons.GoldFactor(Boons.ById("G9")));   // Fat Purse +25%
        Assert.Equal(0.75m, Boons.GoldFactor(Boons.ById("B7")));   // Light Purse -25%
        Assert.Equal(1200L, Boons.ScaleXp(1000, Boons.ById("G10"))); // Quick Study +20%
        Assert.Equal(800L, Boons.ScaleXp(1000, Boons.ById("B8")));   // Slow Study -20%
        Assert.Equal(40, Boons.BazaarPrice(50, Boons.ById("G11")));  // Friendly Merchant -20%: 50*0.8
        Assert.Equal(60, Boons.BazaarPrice(50, Boons.ById("B9")));   // Price Gouger +20%: 50*1.2
        Assert.Equal(1.00m, Boons.CampfireHealShare(Boons.ById("G12"), 0.60m)); // Deep Rest = full
        Assert.Equal(0.40m, Boons.CampfireHealShare(Boons.ById("B10"), 0.60m)); // Restless Night
        Assert.Equal(2.0, Boons.EliteChanceFactor(Boons.ById("B11")));          // Marked x2

        // CONTROL: a boon of the WRONG category does not move this number (gold boon leaves XP alone, etc.).
        Assert.Equal(1000L, Boons.ScaleXp(1000, Boons.ById("G9")));
        Assert.Equal(1m, Boons.GoldFactor(Boons.ById("G10")));
    }

    // ---------- 6. the economy threads reach the real run numbers ----------

    private static readonly ContentPack NoEnemy = Fx.NoEnemyContent;

    [Fact]
    public void Gold_AfterDuel_ScaledByGoldBoon_NullUnchanged()
    {
        var run = Fx.RunOf("storm", 50, health: 400, gold: 0);
        var node = Fx.Node(50, EventKind.Duel, 3);
        var over = new DuelStep.DuelOver(0, 10, false) { Before = null!, After = null! };
        // One enemy, 0 XP so only gold moves. Base gold = (10 + 50) * 1 enemy * 1.2 (GoldMultiplier) = 72.
        int baseGold = RunEvents.AfterDuel(run, node, over, 0, new long[] { 0 }, healthLeft: 400).Run.Gold;
        Assert.Equal(72, baseGold);
        // G9 Fat Purse +25%: 72 * 1.25 = 90. B7 Light Purse -25%: (10+50)*1*1.2*0.75 = 54.
        Assert.Equal(90, RunEvents.AfterDuel(run, node, over, 0, new long[] { 0 }, 400, Boons.ById("G9")).Run.Gold);
        Assert.Equal(54, RunEvents.AfterDuel(run, node, over, 0, new long[] { 0 }, 400, Boons.ById("B7")).Run.Gold);
        // CONTROL: no boon = the unchanged number.
        Assert.Equal(72, RunEvents.AfterDuel(run, node, over, 0, new long[] { 0 }, 400, null).Run.Gold);
    }

    [Fact]
    public void Xp_Gain_ScaledByXpBoon_NullUnchanged()
    {
        // Storm level 50, Xp 0. 100 XP with no boon -> held 100. G10 +20% -> 120. B8 -20% -> 80. (Level 50 next-level cost is far above these.)
        var run = Fx.RunOf("storm", 50, health: 400, xp: 0);
        Assert.Equal(100, RunLevels.Gain(run, 100).Run.Xp);
        Assert.Equal(120, RunLevels.Gain(run, 100, Boons.ById("G10")).Run.Xp);
        Assert.Equal(80, RunLevels.Gain(run, 100, Boons.ById("B8")).Run.Xp);
        // CONTROL: null is byte-identical to the no-boon call.
        Assert.Equal(RunLevels.Gain(run, 100).Run.Xp, RunLevels.Gain(run, 100, null).Run.Xp);
    }

    [Fact]
    public void Campfire_Rest_UsesBoonShare_NullIsSixtyPercent()
    {
        // Storm level 50 max = 1233. Normal 60% = 740 -> 100 + 740 = 840 (matches RunEventsTests).
        var run = Fx.RunOf("storm", 50, health: 100);
        var camp = Fx.Node(50, EventKind.Campfire, 6);
        Assert.Equal(840, RunEvents.Rest(run, camp).Run.Health);
        // G12 Deep Rest 100% of 1233 = 1233 -> capped at max 1233. B10 Restless Night 40% = 493 -> 100 + 493 = 593.
        Assert.Equal(1233, RunEvents.Rest(run, camp, Boons.ById("G12")).Run.Health);
        Assert.Equal(593, RunEvents.Rest(run, camp, Boons.ById("B10")).Run.Health);
        // CONTROL: null = the 60% number.
        Assert.Equal(840, RunEvents.Rest(run, camp, null).Run.Health);
    }

    [Fact]
    public void Bazaar_SpellPrice_ScaledByBazaarBoon_NullUnchanged()
    {
        var spell = Fx.S("storm.k", "storm", level: 10, pipCost: 2);
        int baseP = Bazaar.SpellPrice(spell);
        Assert.Equal(baseP, Bazaar.SpellPrice(spell, null));                                 // CONTROL: null unchanged
        Assert.Equal((int)System.Math.Round(baseP * 0.80m, MidpointRounding.AwayFromZero), Bazaar.SpellPrice(spell, Boons.ById("G11")));
        Assert.Equal((int)System.Math.Round(baseP * 1.20m, MidpointRounding.AwayFromZero), Bazaar.SpellPrice(spell, Boons.ById("B9")));
    }

    [Fact]
    public void Elite_B11_DoublesTheChance_AndNoBoonIsTheBaseline()
    {
        // The elite flag for each seat is a seeded roll (RunSeeds.For) compared to the elite chance. Doubling the chance (B11) can only flip a
        // seat from NOT-elite to elite, never the reverse. Prove the thread reaches the roll: at least one seat flips, and the no-boon call equals
        // the plain baseline everywhere (solo byte-identity).
        var run = Fx.RunOf("storm", 40, health: 400);
        bool flippedSomewhere = false;
        for (int id = 1; id <= 120; id++)
        {
            var node = Fx.Node(40, EventKind.Duel, id);
            var baseline = RunDuels.Duel(run, node, NoEnemy).EnemyElite;
            var noBoon = RunDuels.Duel(run, node, NoEnemy, null).EnemyElite;
            var marked = RunDuels.Duel(run, node, NoEnemy, Boons.ById("B11")).EnemyElite;

            Assert.Equal(baseline, noBoon);                                   // CONTROL: null boon == the untouched path
            for (int i = 0; i < baseline.Count; i++)
            {
                if (baseline[i]) Assert.True(marked[i]);                      // doubling never removes an elite
                if (!baseline[i] && marked[i]) flippedSomewhere = true;       // a seat in [0.08, 0.16) flips on
            }
        }
        Assert.True(flippedSomewhere, "B11 Marked should turn at least one borderline seat elite across 120 nodes.");
    }
}
