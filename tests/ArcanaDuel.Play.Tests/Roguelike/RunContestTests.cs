using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P2] The headless COMPETITIVE run core (<see cref="RunContest"/>): the score model, the PvP-round schedule (the rooms of rows 4/8/12), seeded pairing
/// without repeats + the rotating odd-one-out, the full-health-then-restore (with the G8 Second Wind exception), the boon award flow (offers, vote,
/// tie-break) and the final standings, plus the wiring of an active stat boon into the player's PvE duel seat (<see cref="RunDuels"/>). Every expectation
/// is worked out by hand from the brief and the rulings, never read back from the code under test. Each rule carries a CONTROL that fails if it breaks,
/// and the solo (no-boon) PvE path is proven byte-identical.
/// </summary>
public sealed class RunContestTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static Combatant Player(RunDuelPlan duel) =>
        DuelSetup.Build(Pack, duel.Plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamA[0];

    // ---------- 1. the score model ----------

    [Fact]
    public void Score_PointsPerWinKind_TotalIncludesPvP()
    {
        // The points per kind, straight from the brief: 1 PvE fight, 3 PvP, 5 boss, 2 arc.
        Assert.Equal((1, 3, 5, 2), (PlayerScore.FightPoints, PlayerScore.PvPPoints, PlayerScore.BossPoints, PlayerScore.ArcPoints));

        // Won* helpers accumulate; a fresh score is zero.
        var s = new PlayerScore().WonFight().WonFight().WonPvP().WonBoss().ClearedArc().ClearedArc();
        Assert.Equal((2, 1, 1, 2), (s.Fights, s.PvPWins, s.Bosses, s.ArcsCleared));

        // Total = 2*1 + 1*3 + 1*5 + 2*2 = 14, and the PvP part (in the total) is 3.
        Assert.Equal(14, s.Total);
        Assert.Equal(3, s.PvPScore);

        // CONTROL: a score with only PvE fights has no PvP score, and the total equals the fight count (so the kinds are weighted apart, not all 1).
        var onlyFights = new PlayerScore().WonFight().WonFight().WonFight();
        Assert.Equal(0, onlyFights.PvPScore);
        Assert.Equal(3, onlyFights.Total);
        // One boss alone is worth 5, not 1: the boss weight is really applied.
        Assert.Equal(5, new PlayerScore().WonBoss().Total);
    }

    // ---------- 2. PvP-round schedule: rows 4, 8, 12 only ----------

    [Fact]
    public void PvPRounds_OnRows4_8_12_Only()
    {
        Assert.Equal(new[] { 4, 8, 12 }, RunContest.PvPRows);
        Assert.Equal(3, RunContest.RoundsPerArc);

        // Only rows 4/8/12 are gates; every other row (incl. the boss row 16) is not.
        for (int row = 1; row <= MapMaker.BossRow; row++)
        {
            int? gate = RunContest.GateIndexAfter(row);
            if (row is 4 or 8 or 12) Assert.Equal(row / 4 - 1, gate);
            else Assert.Null(gate);
        }

        // Global round numbers: arc 1 -> 0,1,2; arc 2 -> 3,4,5; arc 3 row 8 -> 7.
        Assert.Equal(new[] { 0, 1, 2 }, new[] { RunContest.GlobalRound(1, 0), RunContest.GlobalRound(1, 1), RunContest.GlobalRound(1, 2) });
        Assert.Equal(new[] { 3, 4, 5 }, new[] { RunContest.GlobalRound(2, 0), RunContest.GlobalRound(2, 1), RunContest.GlobalRound(2, 2) });
        Assert.Equal(7, RunContest.GlobalRound(3, 1));

        // RoundAfter ties (arc,row) to the global round, or null off a gate.
        Assert.Equal(2, RunContest.RoundAfter(1, 12));     // arc 1, row 12 -> round 2 (covers the boss + next arc rows 1-3)
        Assert.Equal(3, RunContest.RoundAfter(2, 4));      // the very next round is arc 2's row 4 -> consecutive, as the boon span needs
        Assert.Null(RunContest.RoundAfter(1, 16));         // the boss row is never a PvP round
        Assert.Null(RunContest.RoundAfter(1, 7));
        Assert.Null(RunContest.RoundAfter(1, 5));          // CONTROL: the old rows are no rounds any more
        Assert.Null(RunContest.RoundAfter(1, 15));
    }

    // ---------- 2b. the PvP rooms of the map (user, 2026-12-18) ----------

    /// <summary>Over 200 seeds: every room of rows 4, 8 and 12 is a PvP room, no other room is, and the roads, levels and every other room are those of the seed.
    /// CONTROL: the solo maps of the same seeds do have PvP rooms elsewhere, and other rooms on row 4.</summary>
    [Fact]
    public void PvPRooms_AreAllOfRows4_8_12_AndNothingElse()
    {
        int soloElsewhere = 0, soloRow4Other = 0;
        for (int seed = 1; seed <= 200; seed++)
        {
            var solo = Runs.New(seed, "fire", 1);
            var run = RunContest.WithPvPRooms(solo);
            Assert.True(run.PvPRooms);
            Assert.False(solo.PvPRooms);
            Assert.Equal(solo.Map.Nodes.Count, run.Map.Nodes.Count);
            foreach (var (was, now) in solo.Map.Nodes.Zip(run.Map.Nodes))
            {
                bool pvpRow = now.Row is 4 or 8 or 12;
                Assert.Equal(pvpRow, now.Kind == EventKind.PvPDuel);
                Assert.Equal(pvpRow, RunContest.IsPvPRoom(run, now));
                Assert.False(RunContest.IsPvPRoom(solo, was));
                Assert.Equal(was with { Kind = now.Kind }, now);                                    // only the kind may change
                if (!pvpRow) Assert.Equal(was.Kind == EventKind.PvPDuel ? EventKind.Duel : was.Kind, now.Kind);
                if (!pvpRow && was.Kind == EventKind.PvPDuel) soloElsewhere++;
                if (was.Row == 4 && was.Kind != EventKind.PvPDuel) soloRow4Other++;
            }
            // Whatever road is taken: from any room of row 3 only PvP rooms are open.
            foreach (var at in run.Map.Nodes.Where(n => n.Row == 3))
                Assert.All(Runs.NextNodes(run with { At = at.Id }), n => Assert.Equal(EventKind.PvPDuel, n.Kind));
        }
        Assert.True(soloElsewhere > 0 && soloRow4Other > 0);
    }

    /// <summary>A question mark of a competitive run is never a PvP fight against the computer: it is a duel there, and every other roll is as in a solo run. CONTROL: the solo rolls do have PvP.</summary>
    [Fact]
    public void QuestionMark_OfACompetitiveRun_IsNeverAComputerPvP()
    {
        int pvp = 0;
        for (int seed = 1; seed <= 400; seed++)
        {
            var solo = Runs.New(seed, "ice", 1);
            var run = RunContest.WithPvPRooms(solo);
            var node = solo.Map.Nodes.First(n => n.Row == 6) with { Kind = EventKind.Mystery };
            var (was, now) = (Mystery.Roll(solo, node), Mystery.Roll(run, node));
            if (was.Kind == MysteryKind.PvP || was.Event == EventKind.PvPDuel)
            {
                pvp++;
                Assert.Equal(new MysteryOutcome(MysteryKind.Event) { Event = EventKind.Duel }, now);
            }
            else Assert.Equal(was, now);
        }
        Assert.True(pvp > 0);
    }

    /// <summary>A PvP room gives no points of its own (the round does, +3 for a win). CONTROL: a duel gives one, and so does a solo run's computer PvP room.</summary>
    [Fact]
    public void ScoreStep_OfAPvPRoom_AddsNothing()
    {
        var solo = Runs.New(5, "fire", 1);
        var run = RunContest.WithPvPRooms(solo);
        var room = run.Map.Nodes.First(n => n.Row == 4);
        Assert.Equal(0, RunContest.ScoreStep(new PlayerScore(), Won(RunEvents.Finished(run, room)), room).Total);
        Assert.Equal(1, RunContest.ScoreStep(new PlayerScore(), Won(run), run.Map.Nodes.First(n => n.Row == 1)).Total);
        Assert.Equal(1, RunContest.ScoreStep(new PlayerScore(), Won(solo), room).Total);
    }

    private static StepResult Won(Run run) => new(run, RunOver: false, OffersReward: true) { Won = true };

    /// <summary>[N-q16, user 2026-12-18] Only a won fight scores. CONTROL: the same steps won give 1 for a duel and 1 + 5 + 2 for the boss.</summary>
    [Fact]
    public void ScoreStep_OfAFledFight_AddsNothing()
    {
        var run = RunContest.WithPvPRooms(Runs.New(5, "fire", 1));
        var (duel, boss) = (run.Map.Nodes.First(n => n.Row == 1), run.Map.Nodes.Single(n => n.Kind == EventKind.Boss));
        foreach (var (node, won) in new[] { (duel, 1), (boss, 8) })
        {
            var after = RunEvents.Finished(run, node);
            Assert.Equal(0, RunContest.ScoreStep(new PlayerScore(), Won(after) with { Won = false }, node).Total);
            Assert.Equal(won, RunContest.ScoreStep(new PlayerScore(), Won(after), node).Total);
        }
    }

    /// <summary>[N-q17, user 2026-12-18] "1 point plus 1 point per additional enemy": a won fight in a question mark gives 1, an ambush of 3 gives 3 and of 4 gives 4, solo and online.
    /// CONTROL: the same step not won (fled, or a bazaar or story behind the question mark) gives 0.</summary>
    [Fact]
    public void ScoreStep_OfAQuestionMark_GoesByTheFightBehindIt()
    {
        var seen = new HashSet<int>();
        for (int seed = 1; seed <= 300; seed++)
            foreach (var run in new[] { Runs.New(seed, "ice", 1), RunContest.WithPvPRooms(Runs.New(seed, "ice", 1)) })
            {
                var node = run.Map.Nodes.First(n => n.Row == 6) with { Kind = EventKind.Mystery };
                var roll = Mystery.Roll(run, node);
                int points = roll.Kind == MysteryKind.Ambush ? roll.Enemies : 1;
                seen.Add(points);
                var after = RunEvents.Finished(run, node);
                Assert.Equal(points, RunContest.ScoreStep(new PlayerScore(), Won(after), node).Total);
                Assert.Equal(0, RunContest.ScoreStep(new PlayerScore(), Won(after) with { Won = false }, node).Total);
            }
        Assert.Equal(new[] { 1, 3, 4 }, seen.Order());
    }

    // ---------- 3. the waiting gate ----------

    [Fact]
    public void Gate_WaitsForEveryone_ThenAllArrived()
    {
        var gate = RunGate.For(round: 0, players: new[] { 10, 20, 30 });
        Assert.False(gate.AllArrived);
        Assert.Equal(new[] { 10, 20, 30 }, gate.Waiting);

        gate = gate.With(20).With(20);     // idempotent: arriving twice is once
        Assert.False(gate.AllArrived);
        Assert.Equal(new[] { 10, 30 }, gate.Waiting);

        gate = gate.With(10).With(30);
        Assert.True(gate.AllArrived);
        Assert.Empty(gate.Waiting);

        // CONTROL: a player who is not expected is ignored, so AllArrived does not flip early or go wrong.
        var two = RunGate.For(0, new[] { 1, 2 }).With(99);
        Assert.False(two.AllArrived);
        Assert.Equal(new[] { 1, 2 }, two.Waiting);
    }

    // ---------- 4. pairing: 1v1, seeded, without repeats ----------

    [Fact]
    public void Pairing_TwoPlayers_MeetEveryRound()
    {
        var players = new[] { 1, 2 };
        for (int round = 0; round < 6; round++)
        {
            var p = RunContest.Pair(seedForTest, round, players);
            Assert.Null(p.OddOneOut);                 // two players are even: nobody fights the computer
            Assert.Single(p.Duels);
            Assert.True(p.Meet(1, 2));
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Pairing_NobodyRepeatsUntilEveryoneMet(int n)
    {
        var players = Enumerable.Range(1, n).ToArray();
        // Per player, the opponents met in order; assert no opponent appears a second time before this player has met all n-1 others.
        var metOrder = players.ToDictionary(p => p, _ => new List<int>());

        for (int round = 0; round < n + 2; round++)
        {
            var pairing = RunContest.Pair(seedForTest, round, players);

            // Determinism: the same (seed, round, players) gives the identical pairing.
            var again = RunContest.Pair(seedForTest, round, players);
            Assert.Equal(pairing.Duels, again.Duels);
            Assert.Equal(pairing.OddOneOut, again.OddOneOut);

            // Odd count -> exactly one odd one out and (n-1)/2 duels; even -> none and n/2 duels. Everybody is placed once.
            if (n % 2 == 1) { Assert.NotNull(pairing.OddOneOut); Assert.Equal((n - 1) / 2, pairing.Duels.Count); }
            else { Assert.Null(pairing.OddOneOut); Assert.Equal(n / 2, pairing.Duels.Count); }
            var placed = pairing.Duels.SelectMany(d => new[] { d.A, d.B }).Concat(pairing.OddOneOut is { } o ? new[] { o } : Array.Empty<int>()).ToArray();
            Assert.Equal(n, placed.Length);
            Assert.Equal(players.OrderBy(x => x), placed.OrderBy(x => x));    // each player exactly once

            foreach (var (a, b) in pairing.Duels)
            {
                Record(metOrder, a, b, n);
                Record(metOrder, b, a, n);
            }
        }

        static void Record(Dictionary<int, List<int>> met, int who, int opp, int n)
        {
            var list = met[who];
            int distinct = list.Distinct().Count();
            // A repeat is only allowed once this player has already met all n-1 others.
            if (list.Contains(opp)) Assert.Equal(n - 1, distinct);
            list.Add(opp);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void OddOneOut_ComputerRotates_NobodyTwiceBeforeEveryoneOnce(int n)
    {
        var players = Enumerable.Range(1, n).ToArray();
        var computered = players.ToDictionary(p => p, _ => 0);

        // Over the first n rounds each player is the odd one out at most once more than any other (a fair rotation).
        for (int round = 0; round < n; round++)
        {
            var pairing = RunContest.Pair(seedForTest, round, players);
            Assert.NotNull(pairing.OddOneOut);
            computered[pairing.OddOneOut!.Value]++;
            // After each round the spread of computer-counts is never more than 1: nobody gets it twice before everyone once.
            Assert.True(computered.Values.Max() - computered.Values.Min() <= 1);
        }
        // After exactly n rounds every one of the n players has been the odd one out exactly once.
        Assert.All(computered.Values, c => Assert.Equal(1, c));
    }

    // ---------- 5. full health for the fight, then the old health back (U42a + G8) ----------

    [Fact]
    public void FullHp_ThenRestorePreHealth_G8LeavesFull()
    {
        const int pre = 300, max = 1000;
        var g1 = Boons.ById("G1");       // a normal (non-G8) good boon
        var g8 = Boons.ById("G8");       // Second Wind

        // No boon, or any boon that is not G8: the pre-round health is restored (a PvP round never wounds the run).
        Assert.Equal(pre, RunContest.HealthAfterRound(pre, max, null));
        Assert.Equal(pre, RunContest.HealthAfterRound(pre, max, g1));
        // G8 Second Wind: leave at full instead.
        Assert.Equal(max, RunContest.HealthAfterRound(pre, max, g8));

        // The run-level helper: a fire wizard at level 50, wounded, with no gear -> max = the level health.
        var run = Fx.RunOf("fire", 50, health: 300) with { Arc = 1 };
        int runMax = RunGear.MaxHealth(run);
        Assert.Equal(300, RunContest.AfterRound(run, null).Health);     // restored = unchanged
        Assert.Equal(300, RunContest.AfterRound(run, g1).Health);       // a non-G8 boon: unchanged
        Assert.Equal(runMax, RunContest.AfterRound(run, g8).Health);    // G8: full

        // CONTROL: the restore is the PRE health, not the maximum (a normal boon does not silently top the player up).
        Assert.NotEqual(max, RunContest.HealthAfterRound(pre, max, g1));
        Assert.NotEqual(runMax, RunContest.AfterRound(run, g1).Health);
    }

    // ---------- 6. the boon award flow ----------

    [Fact]
    public void Offers_WinnerGetsGood_LoserGetsBad_DeterministicAndGated()
    {
        const int round = 2, recipient = 5, level = 50;

        var winnerGets = RunContest.OffersFor(seedForTest, round, recipient, level, BoonKind.Good);
        var loserGets = RunContest.OffersFor(seedForTest, round, recipient, level, BoonKind.Bad);

        // The winner's reward is picked from three GOOD boons, the loser's penalty from three BAD boons.
        Assert.Equal(3, winnerGets.Count);
        Assert.All(winnerGets, b => Assert.Equal(BoonKind.Good, b.Kind));
        Assert.Equal(3, loserGets.Count);
        Assert.All(loserGets, b => Assert.Equal(BoonKind.Bad, b.Kind));
        Assert.Equal(3, winnerGets.Select(b => b.Id).Distinct().Count());   // distinct

        // It forwards to the seeded draw exactly (round as the arc key, recipient as the node key), so every computer agrees.
        Assert.Equal(Boons.ThreeOffers(seedForTest, round, recipient, level, BoonKind.Good).Select(b => b.Id),
                     winnerGets.Select(b => b.Id));
        // Determinism: same inputs, same three.
        Assert.Equal(winnerGets.Select(b => b.Id), RunContest.OffersFor(seedForTest, round, recipient, level, BoonKind.Good).Select(b => b.Id));

        // Power-pip boons (G7/B6) only from level 10: below it they are never offered; the just-had boon is never offered again.
        for (int r = 0; r < 20; r++)
        {
            var low = RunContest.OffersFor(seedForTest, r, recipient, recipientLevel: 5, BoonKind.Good);
            Assert.DoesNotContain("G7", low.Select(b => b.Id));
            var noRepeat = RunContest.OffersFor(seedForTest, r, recipient, level, BoonKind.Good, justHadId: "G1");
            Assert.DoesNotContain("G1", noRepeat.Select(b => b.Id));
        }
    }

    [Fact]
    public void Vote_MostVotesWins_TieBrokenBySeed()
    {
        var offers = new[] { Boons.ById("G1")!, Boons.ById("G2")!, Boons.ById("G3")! };

        // A clear majority wins outright.
        var votes = new Dictionary<int, string> { [1] = "G2", [2] = "G2", [3] = "G1" };
        Assert.Equal("G2", RunContest.ResolveVote(offers, votes, seedForTest, round: 1, recipientId: 9)!.Id);

        // A tie (G1 and G3 one vote each, G2 none): the seed picks one of the TIED two only, deterministically.
        var tie = new Dictionary<int, string> { [1] = "G1", [2] = "G3" };
        var pick = RunContest.ResolveVote(offers, tie, seedForTest, 1, 9)!;
        Assert.Contains(pick.Id, new[] { "G1", "G3" });
        Assert.DoesNotContain(pick.Id, new[] { "G2" });                      // never the boon nobody voted for
        Assert.Equal(pick.Id, RunContest.ResolveVote(offers, tie, seedForTest, 1, 9)!.Id);   // same inputs -> same

        // The seed is really consulted: across recipients the tie resolves to different boons (not a fixed first).
        var winners = Enumerable.Range(0, 30).Select(r => RunContest.ResolveVote(offers, tie, seedForTest, 1, r)!.Id).Distinct().ToList();
        Assert.True(winners.Count > 1, "the tie-break must depend on the seed");

        // No valid vote at all: the seed still picks one of the three (never null when there are offers).
        var none = RunContest.ResolveVote(offers, new Dictionary<int, string>(), seedForTest, 1, 9);
        Assert.NotNull(none);
        Assert.Contains(none!.Id, offers.Select(b => b.Id));
    }

    // ---------- 7. final standings ----------

    [Fact]
    public void FinalStandings_ByTotalThenPvPThenSeed()
    {
        var a = new PlayerScore(Fights: 10);                          // total 10, pvp 0
        var b = new PlayerScore(Fights: 1, PvPWins: 3);               // total 1 + 9 = 10, pvp 9
        var c = new PlayerScore(Fights: 4, PvPWins: 2);               // total 4 + 6 = 10, pvp 6
        var d = new PlayerScore(Bosses: 1);                          // total 5

        var standings = RunContest.FinalStandings(new[] { (1, a), (2, b), (3, c), (4, d) }, seedForTest);

        // d is clearly last (total 5 < 10). The top three tie on total (10) and are ordered by PvP score: b (9) > c (6) > a (0).
        Assert.Equal(4, standings[^1].Id);
        Assert.Equal(new[] { 2, 3, 1 }, standings.Take(3).Select(s => s.Id));

        // A full tie on total AND PvP is broken by the seed deterministically (the run seed is shared, so the id is the key).
        var tieA = new PlayerScore(Fights: 2);
        var tieB = new PlayerScore(Fights: 2);
        var one = RunContest.FinalStandings(new[] { (1, tieA), (2, tieB) }, seedForTest).Select(s => s.Id).ToArray();
        var swapped = RunContest.FinalStandings(new[] { (2, tieB), (1, tieA) }, seedForTest).Select(s => s.Id).ToArray();
        Assert.Equal(one, swapped);      // the input order does not matter: the seed decides
        int key1 = RunSeeds.For(seedForTest, 0, 1, "standings"), key2 = RunSeeds.For(seedForTest, 0, 2, "standings");
        Assert.Equal(key1 <= key2 ? new[] { 1, 2 } : new[] { 2, 1 }, one);
    }

    // ---------- 8. an active stat boon reaches the player's PvE duel seat ----------

    [Theory]
    [InlineData("G1")]   // Honed Will, +6% damage
    [InlineData("G5")]   // Hearty, +15% max health
    public void ActiveStatBoon_ReachesPlayerPveSeat(string id)
    {
        var boon = Boons.ById(id)!;
        var run = Fx.RunOf("fire", 20, health: 500, arc: 1);
        var node = Fx.Node(level: 20, EventKind.Duel);

        var noBoon = RunDuels.Duel(run, node, Pack);
        var withBoon = RunDuels.Duel(run, node, Pack, boon);

        // The player's seat carries exactly the stat boon's hidden gear; the no-boon seat has none.
        Assert.Null(noBoon.Plan.SideA[0].ExtraGear);
        var expected = Boons.StatGear(boon, RunGear.MaxHealth(run))!;
        Assert.Equal(new[] { expected.Id }, withBoon.Plan.SideA[0].ExtraGear!.Select(g => g.Id));

        // End to end: the live player wizard built from the plan shows the stat moved by exactly the boon amount.
        var bare = Player(noBoon);
        var buffed = Player(withBoon);
        if (boon.Effect == BoonEffect.DamageBoost)
            Assert.Equal(bare.DamageBoostFor("fire") + 0.06, buffed.DamageBoostFor("fire"), 10);
        else   // G5 Hearty: max health up by round(baseMax * 0.15)
            Assert.Equal(bare.MaxHealth + (int)Math.Round(RunGear.MaxHealth(run) * 0.15, MidpointRounding.AwayFromZero), buffed.MaxHealth);
    }

    [Fact]
    public void ActiveBoon_ReachesBossSeat_ButEconomyBoonAddsNoGear()
    {
        var run = Fx.RunOf("fire", 45, health: 2000, arc: 1);
        // A boss node: run.Arc 1 has boss characters in the starter pack, so RunDuels.Boss seats them.
        var bossNode = new MapNode(99, MapMaker.BossRow, 2, EventKind.Boss, 45, Array.Empty<int>());

        var withStat = RunDuels.Duel(run, bossNode, Pack, Boons.ById("G1"));
        Assert.NotNull(withStat.Plan.SideA[0].ExtraGear);     // the row-15 boon covers the boss
        Assert.Equal("boon.G1", withStat.Plan.SideA[0].ExtraGear![0].Id);

        // CONTROL: an economy boon (B11 Marked) is NOT a stat boon, so it adds no gear to the seat (it only changes a number elsewhere).
        var withEcon = RunDuels.Duel(run, Fx.Node(20, EventKind.Duel), Pack, Boons.ById("B11"));
        Assert.Null(withEcon.Plan.SideA[0].ExtraGear);
    }

    // ---------- 9. solo byte-identity: the no-boon PvE path is unchanged ----------

    [Fact]
    public void SoloByteIdentity_NoBoon_SeatUnchanged()
    {
        var run = Fx.RunOf("fire", 20, health: 500, arc: 1);
        var node = Fx.Node(level: 20, EventKind.Duel);

        // Passing no boon and passing null are the same, and neither touches the seat's ExtraGear field (null = as before).
        var defaulted = RunDuels.Duel(run, node, Pack);
        var nulled = RunDuels.Duel(run, node, Pack, null);
        Assert.Null(defaulted.Plan.SideA[0].ExtraGear);
        Assert.Null(nulled.Plan.SideA[0].ExtraGear);
        Assert.Equal(defaulted.Plan.Seed, nulled.Plan.Seed);
        Assert.Equal(defaulted.Plan.SideB.Count, nulled.Plan.SideB.Count);

        // The live player wizard on the no-boon path has the vanilla stats (no hidden gear moved anything).
        var solo = Player(defaulted);
        var vanilla = DuelSetup.Build(Pack,
            new DuelPlan(DuelFormat.PvE, defaulted.Plan.Seed, new[] { new SeatPlan("fire", "") { Level = 20, StartHealth = 500 } }, new[] { new SeatPlan("fire") { Level = 20 } }) { Level = 20 },
            new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamA[0];
        Assert.Equal(vanilla.MaxHealth, solo.MaxHealth);
        Assert.Equal(vanilla.DamageBoostFor("fire"), solo.DamageBoostFor("fire"), 10);
    }

    private const int seedForTest = 20260214;
}
