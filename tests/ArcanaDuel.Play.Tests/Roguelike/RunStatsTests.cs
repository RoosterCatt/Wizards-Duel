using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[U34] The backpack Stats tab's numbers (<see cref="RunStats"/>) are the duel's own numbers: for the same run and worn gear,
/// every value <see cref="RunStats.For"/> exposes equals what the live <see cref="Combatant"/> a real run fight builds reports. The
/// "real" wizard is built through the production path (<see cref="RunDuels.Against"/> -> <see cref="DuelSetup.Build"/>), an entry point
/// independent of <see cref="RunStats"/>, so the two agreeing proves RunStats reproduces the fight rather than a parallel formula.</summary>
public sealed class RunStatsTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static Combatant Build(DuelPlan plan) =>
        DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamA[0];

    /// <summary>The wizard a real run fight seats for the player (the production seat <see cref="RunDuels.Against"/> builds), read the
    /// same way the duel reads it. A one-enemy, no-elite PvE fight at the run's level; the opponent never touches seat 0's stats.</summary>
    private static Combatant RealWizard(Run run)
    {
        var node = new MapNode(0, 0, 0, EventKind.Duel, run.Level, Array.Empty<int>());
        return Build(RunDuels.Against(run, node, Pack, enemies: 1, eliteChance: 0.0, format: DuelFormat.PvE).Plan);
    }

    private static Run Wearing(string school, int level, params string[] gearIds) =>
        Runs.New(7, school, 1, Pack) with { Level = level, Health = 100, GearWorn = gearIds };

    /// <summary>Every number RunStats exposes equals the live duel wizard's.</summary>
    private static void AssertMatchesDuel(Run run)
    {
        var stats = RunStats.For(run, Pack);
        var wiz = RealWizard(run);

        Assert.Equal(wiz.Level, stats.Level);
        Assert.Equal(wiz.MaxHealth, stats.MaxHealth);
        Assert.Equal(wiz.PowerPipChance, stats.PowerPipChance, 10);
        Assert.Equal(wiz.Pips.Count, stats.StartingPips);

        Assert.Equal((wiz.StunResist, wiz.Archmastery, wiz.ShadowRating, wiz.PipConversion), (stats.StunResist, stats.Archmastery, stats.ShadowRating, stats.PipConversion));

        Assert.Equal(DuelSetup.Schools.Count, stats.Schools.Count);
        foreach (var row in stats.Schools)
        {
            Assert.Equal(wiz.DamageBoostFor(row.School), row.Damage, 10);
            Assert.Equal(wiz.ResistFor(row.School), row.Resist, 10);
            Assert.Equal(wiz.AccuracyBonusFor(row.School), row.Accuracy, 10);
            Assert.Equal(CriticalCurve.Chance(wiz.CritRatingFor(row.School), 0, wiz.Level, wiz.Level) + wiz.CritChanceFor(row.School), row.Critical, 10);
            Assert.Equal((wiz.CritRatingFor(row.School), wiz.BlockRatingFor(row.School)), (row.CritRating, row.BlockRating));
            Assert.Equal(wiz.BlockChanceFor(row.School), row.Block, 10);
            Assert.Equal(wiz.PierceFor(row.School), row.Pierce, 10);
            Assert.Equal(wiz.PipConversionFor(row.School), row.PipConversion);
        }
    }

    private static RunSchoolStat Row(RunStats stats, string school) =>
        stats.Schools.First(r => r.School == school);

    [Fact]
    public void BaseWizard_NoGear_MatchesDuel()
    {
        AssertMatchesDuel(Wearing("ice", 50));
    }

    [Fact]
    public void SchoolGear_MatchesDuel_AndBonusShowsForThatSchoolOnly()
    {
        // gear.grand-frost-helm: ice school-only, +0.09 ice damage.
        var bare = RunStats.For(Wearing("ice", 50), Pack);
        var run = Wearing("ice", 50, "gear.grand-frost-helm");
        AssertMatchesDuel(run);

        var stats = RunStats.For(run, Pack);
        // The ice per-school damage rose by the piece's bonus; a different school did not move.
        Assert.Equal(Row(bare, "ice").Damage + 0.09, Row(stats, "ice").Damage, 10);
        Assert.Equal(Row(bare, "fire").Damage, Row(stats, "fire").Damage, 10);
    }

    [Fact]
    public void Ratings_MatchTheDuel_AndTheChanceIsTheOneAgainstAnEnemyOfTheSameLevelWithoutBlock()
    {
        // gear.grand-cinder-duster: robe, fire only: fire critical rating 25, fire block rating 20. At level 50: 75 / (75 + 50) x 0.5 = 0.30.
        var run = Wearing("fire", 50, "gear.grand-cinder-duster");
        AssertMatchesDuel(run);
        var stats = RunStats.For(run, Pack);
        Assert.Equal((25.0, 20.0), (Row(stats, "fire").CritRating, Row(stats, "fire").BlockRating));
        Assert.Equal(0.30, Row(stats, "fire").Critical, 10);
        Assert.Equal(("25 (30%)", "20"), (Row(stats, "fire").CriticalText, Row(stats, "fire").BlockText));
        Assert.Equal(("0%", "0%"), (Row(stats, "ice").CriticalText, Row(stats, "ice").BlockText));       // control: another school has neither
        Assert.Equal(0.0, Row(stats, "fire").Block);                                                     // what a block rating is worth goes by the attacker
    }

    [Fact]
    public void UniversalGear_MatchesDuel_AndBonusShowsForEverySchool()
    {
        // gear.grand-wayfarer-band: universal, +0.03 flat damage boost (every school).
        var bare = RunStats.For(Wearing("ice", 50), Pack);
        var run = Wearing("ice", 50, "gear.grand-wayfarer-band");
        AssertMatchesDuel(run);

        var stats = RunStats.For(run, Pack);
        foreach (var s in DuelSetup.Schools)
            Assert.Equal(Row(bare, s).Damage + 0.03, Row(stats, s).Damage, 10);
    }

    [Fact]
    public void Wand_MatchesDuel_AndRaisesStartingPips()
    {
        // gear.gilded-plain-rod: wand, +1 starting pip.
        var bare = RunStats.For(Wearing("ice", 50), Pack);
        var run = Wearing("ice", 50, "gear.gilded-plain-rod");
        AssertMatchesDuel(run);

        var stats = RunStats.For(run, Pack);
        Assert.Equal(bare.StartingPips + 1, stats.StartingPips);
    }
}
