using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E1/U12 XP1, user ruling 2026-12-11] A regular/elite roguelike duel must pay the same TOTAL enemy XP as the node paid before GD/U12, whatever the actual enemy count,
/// and that total must match the XP model (FightFactor 3.8 x KindFactor x XpFor(level), shared over the seats). GD/U12 split the seat count (<see cref="RunDuels.EnemyCount"/>)
/// from the historic XP divisor (<see cref="RunDuels.EnemyCountByLevel"/>): at levels 15-30 a lone enemy (historic 2) used to pay half a fight and a pair (historic 1) double.
/// Every number here is worked out by hand from the XP chart (<see cref="RunXpTable"/>), not read back from the code. The plain-wizard pack is used so each seat is the
/// formula (no authored character numbers in the way).
/// </summary>
public class XpSeatScaleTests
{
    private static ContentPack Plain => Fx.NoEnemyContent;

    private static long R5(double x) => Math.Max(5, (long)Math.Floor(x / 5 + 0.5) * 5);

    // The first run seed (1..600) whose Duel node at this level seats exactly the wanted count (the 15-30 band is a seeded 50/50).
    private static Run RunSeatingAtLevel(int level, int wantCount)
    {
        for (int seed = 1; seed <= 600; seed++)
        {
            var run = Fx.RunOf("fire", level, health: 400, seed: seed);
            if (RunDuels.EnemyCount(run, Fx.Node(level)) == wantCount) return run;
        }
        throw new Xunit.Sdk.XunitException($"No seed in 1..600 seats {wantCount} enemies at level {level}.");
    }

    [Fact]
    public void FightTotal_MatchesTheModelWhateverTheActualCount()
    {
        // L17 (historic divisor 1) with TWO enemies: the pair must pay the pre-GD single-seat total, 3.8 x XpFor(17) 4350 = 16530.
        var l17 = RunSeatingAtLevel(17, 2);
        var pair = RunDuels.Duel(l17, Fx.Node(17), Plain, 0.0);
        Assert.Equal(2, pair.Plan.SideB.Count);
        Assert.All(pair.Plan.SideB, s => Assert.Null(s.Character));      // plain wizards, not authored characters
        var pairXp = Runs.EnemyXp(Plain, pair);
        // CONTROL: before the fix each seat paid FormulaXp at the historic divisor 1 (16530), so the pair paid 33060 — DOUBLE. This assert is RED on today's code.
        Assert.Equal(16530L, pairXp.Sum());
        Assert.Equal(R5(Runs.FightFactor * 2 * RunLevels.XpFor(17) / 2), pairXp.Sum());    // 3.8 x (1.0 + 1.0) x 4350 / 2
        Assert.Equal(pair.Plan.SideB.Count, pairXp.Count);              // still one number per enemy (gold is paid by the count)

        // L25 (historic divisor 2) with ONE enemy: the lone enemy must pay the pre-GD two-seat total, 3.8 x XpFor(25) 8640 = 32830.
        var l25 = RunSeatingAtLevel(25, 1);
        var lone = RunDuels.Duel(l25, Fx.Node(25), Plain, 0.0);
        Assert.Single(lone.Plan.SideB);
        var loneXp = Runs.EnemyXp(Plain, lone);
        // CONTROL: before the fix the lone enemy paid FormulaXp at the historic divisor 2 (16415) — HALF. This assert is RED on today's code.
        Assert.Equal(32830L, loneXp.Sum());
        Assert.Equal(R5(Runs.FightFactor * 1 * RunLevels.XpFor(25) / 1), loneXp.Sum());
    }

    [Fact]
    public void AnEliteSeatCountsOneAndAHalfTimesARegular()
    {
        // Same L17 pair of seats, once all regular and once all elite: the elite fight pays 1.5x the regular fight, and matches the model (3.8 x 3.0 x 4350 / 2 = 24795).
        var l17 = RunSeatingAtLevel(17, 2);
        long regular = Runs.EnemyXp(Plain, RunDuels.Duel(l17, Fx.Node(17), Plain, 0.0)).Sum();
        long elite = Runs.EnemyXp(Plain, RunDuels.Duel(l17, Fx.Node(17), Plain, 1.0)).Sum();
        Assert.Equal(16530L, regular);
        Assert.Equal(24795L, elite);
        Assert.Equal(R5(regular * 1.5), elite);                        // an elite seat is worth 1.5x a regular seat
        Assert.Equal(R5(Runs.FightFactor * (1.5 + 1.5) * RunLevels.XpFor(17) / 2), elite);   // two elite seats: KindFactor 1.5 each, shared over 2
    }

    [Fact]
    public void NoChangeWhenTheActualCountEqualsTheHistoricOne()
    {
        // L10 (<= 14): always one enemy, historic divisor one — the scale is a no-op, the lone seat pays the unchanged formula (3.8 x XpFor(10) 1665 = 6325).
        var l10 = RunDuels.Duel(Fx.RunOf("fire", 10, health: 400, seed: 3), Fx.Node(10), Plain, 0.0);
        Assert.Single(l10.Plan.SideB);
        Assert.Equal(new[] { 6325L }, Runs.EnemyXp(Plain, l10));
        Assert.Equal(new[] { Runs.FormulaXp(RoguelikeKind.Regular, 10) }, Runs.EnemyXp(Plain, l10));

        // L35 (> 30): always two enemies, historic divisor two — again a no-op, each seat pays the unchanged formula (3.8 x XpFor(35) 18220 / 2 = 34620).
        var l35 = RunDuels.Duel(Fx.RunOf("fire", 35, health: 400, seed: 3), Fx.Node(35), Plain, 0.0);
        Assert.Equal(2, l35.Plan.SideB.Count);
        Assert.All(Runs.EnemyXp(Plain, l35), xp => Assert.Equal(34620L, xp));
        Assert.All(Runs.EnemyXp(Plain, l35), xp => Assert.Equal(Runs.FormulaXp(RoguelikeKind.Regular, 35), xp));
    }

    [Fact]
    public void APvPDuelNode_KeepsTheXpTotal_NowThatItSeatsOneOpponent()
    {
        // [E2b/U39] A PvPDuel node no longer draws RunDuels.EnemyCount: it seats the player's side (ONE opponent) at every level. Its XP TOTAL must still be the pre-GD total (a L17 fight 16530, a L25 fight
        // 32830, the numbers of the PvE case), so it keeps ScalesXpToHistoricSeats. The seeds that seat 2 at level 17 / 1 at level 25 as a PvE Duel are used so the same runs are compared with the old counts.
        var l17 = RunSeatingAtLevel(17, 2);
        var pair = RunDuels.Duel(l17, Fx.Node(17, EventKind.PvPDuel), Plain, 0.0);
        Assert.Equal(DuelFormat.PvPAlternating, pair.Plan.Format);     // still a PvP duel: only XP is rescaled, not the format or the seat count
        Assert.Single(pair.Plan.SideB);       // U39: ONE opponent although EnemyCount is 2 for this seed
        Assert.Equal(2, RunDuels.EnemyCount(l17, Fx.Node(17, EventKind.PvPDuel)));
        // CONTROL: were the PvPDuel NOT flagged, the lone seat would pay FormulaXp at the historic divisor 1 = the full 16530 here, so level 17 is the same either way; the level-25 case below is the one
        // that is RED without the flag (lone seat, historic divisor 2: 16415, HALF).
        Assert.Equal(16530L, Runs.EnemyXp(Plain, pair).Sum());
        Assert.Equal(R5(Runs.FightFactor * 2 * RunLevels.XpFor(17) / 2), Runs.EnemyXp(Plain, pair).Sum());

        var l25 = RunSeatingAtLevel(25, 1);
        var lone = RunDuels.Duel(l25, Fx.Node(25, EventKind.PvPDuel), Plain, 0.0);
        Assert.Single(lone.Plan.SideB);
        // CONTROL: before this extension the lone PvP opponent paid FormulaXp at the historic divisor 2 (16415) — HALF. This assert is RED pre-extension.
        Assert.Equal(32830L, Runs.EnemyXp(Plain, lone).Sum());
        Assert.Equal(R5(Runs.FightFactor * 1 * RunLevels.XpFor(25) / 1), Runs.EnemyXp(Plain, lone).Sum());
    }
}
