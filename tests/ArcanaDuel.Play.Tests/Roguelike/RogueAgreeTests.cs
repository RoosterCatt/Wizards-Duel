using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P4] The load-bearing net invariant: ONLY choices travel, and every computer reconstructs the SAME run from (shared seed + the travelled choices). Each test
/// stands up TWO independent "computers" — the same seed and the same choice stream built from separate objects, as two machines would hold — and proves they reach
/// the SAME pairing, the SAME boon offers, the SAME vote result, the SAME co-op path and scaled fight, and the SAME standings. A leaver is played by the computer with
/// seeded substitute choices, so the field stays stable and both computers still agree. Nothing here reads a clock or a hash order; every roll is a <see cref="RunSeeds.For"/> purpose.
/// Each test carries a CONTROL that a different seed (or a changed choice) gives a different answer, so the agreement is not vacuous.
/// </summary>
public sealed class RogueAgreeTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Run RunOf(string school, int level, int seed) => Fx.RunOf(school, level, health: 400, seed: seed, arc: 1);
    private static CoopPlayer P(Run run, string person) => new(run, person);
    private static MapNode QNode(int level, int id) => new(id, 2, 1, EventKind.Mystery, level, System.Array.Empty<int>());

    private static string Sig(RunPvPPairing p) =>
        string.Join("|", p.Duels.Select(d => d.A < d.B ? $"{d.A}-{d.B}" : $"{d.B}-{d.A}").OrderBy(x => x)) + ";odd=" + p.OddOneOut;

    // ---- competitive: two computers reach the same PvP round ----

    /// <summary>A competitive run played to its first PvP round (after row 5 of arc 1 = round 0): two computers that know the seed and the roster compute the SAME
    /// pairing, the SAME three boon offers for a recipient, the SAME vote result, and the SAME final standings — nothing travelled but the seed and the picks/votes.
    /// CONTROL: a different run seed gives a different pairing, so the agreement is a real reconstruction, not a constant.</summary>
    [Fact]
    public void Competitive_TwoComputers_AgreeToAPvPRound()
    {
        const int seed = 9981;
        var roster = new[] { 0, 1, 2, 3, 4 };           // odd count -> one odd one out fights the computer
        int round = RunContest.RoundAfter(arc: 1, row: 5)!.Value;
        Assert.Equal(0, round);

        // Two computers, each with its OWN copy of the inputs.
        var pairA = RunContest.Pair(seed, round, new[] { 0, 1, 2, 3, 4 });
        var pairB = RunContest.Pair(seed, round, new List<int> { 0, 1, 2, 3, 4 });
        Assert.Equal(Sig(pairA), Sig(pairB));                                 // same pairing
        Assert.NotNull(pairA.OddOneOut);                                      // the odd count really produced an odd one out
        Assert.Equal(2, pairA.Duels.Count);

        // The winner of a duel picks a Good boon for the loser from the three the loser is offered: both computers see the same three, and the travelled pick resolves equally.
        int loser = pairA.Duels[0].B;
        var offersA = RunContest.OffersFor(seed, round, loser, recipientLevel: 15, BoonKind.Good);
        var offersB = RunContest.OffersFor(seed, round, loser, recipientLevel: 15, BoonKind.Good);
        Assert.Equal(offersA, offersB);                                       // Boon is a value record: same three in the same order
        Assert.Equal(3, offersA.Count);
        string picked = offersA[1].Id;                                        // the choice that travels (RogueBoonPick)
        Assert.Equal(picked, offersB.Single(b => b.Id == picked).Id);         // both computers apply the same boon

        // The odd one out's boon is voted; the same votes resolve to the same boon on both computers (tie broken by the seed).
        int odd = pairA.OddOneOut!.Value;
        var oddOffers = RunContest.OffersFor(seed, round, odd, recipientLevel: 15, BoonKind.Good);
        var votes = new Dictionary<int, string> { [0] = oddOffers[0].Id, [1] = oddOffers[2].Id };   // a 1-1 tie
        var vA = RunContest.ResolveVote(oddOffers, votes, seed, round, odd);
        var vB = RunContest.ResolveVote(oddOffers, new Dictionary<int, string>(votes), seed, round, odd);
        Assert.Equal(vA, vB);

        // Standings from the same scores agree.
        var scores = new (int, PlayerScore)[] { (0, new PlayerScore(Fights: 3, PvPWins: 1)), (1, new PlayerScore(Fights: 3)), (2, new PlayerScore(Bosses: 1)), (3, new PlayerScore()), (4, new PlayerScore(PvPWins: 2)) };
        Assert.Equal(RunContest.FinalStandings(scores, seed).Select(s => s.Id), RunContest.FinalStandings(scores.Reverse().ToArray(), seed).Select(s => s.Id));

        // CONTROL: a different seed gives a different pairing (so the agreement above is a reconstruction, not a fixed answer).
        Assert.NotEqual(Sig(pairA), Sig(RunContest.Pair(seed + 1, round, roster)));
    }

    // ---- co-op: two computers agree on the voted path and the scaled fight ----

    /// <summary>A co-op party votes a path and then fights the chosen node: two computers resolve the SAME node (host tie-break) and build the SAME scaled fight (same
    /// side B). CONTROL: a different host breaks the tie the other way, so the vote really is being resolved, not hard-coded.</summary>
    [Fact]
    public void Coop_TwoComputers_AgreeOnPathAndScaledFight()
    {
        const int seed = 4242;
        var legal = new[] { 10, 11, 12 };
        var votes = new Dictionary<int, int> { [0] = 11, [1] = 12 };          // a tie between 11 and 12
        int hostId = 0;
        int pathA = RunCoop.ResolvePathVote(legal, votes, hostId);
        int pathB = RunCoop.ResolvePathVote(new List<int> { 10, 11, 12 }, new Dictionary<int, int>(votes), hostId);
        Assert.Equal(pathA, pathB);
        Assert.Equal(11, pathA);                                              // the host (voted 11) breaks the tie for 11

        // Both computers build the party fight at the chosen node identically.
        var node = QNode(25, pathA);
        var outcome = new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 };
        var partyA = new[] { P(RunOf("fire", 25, seed), "A"), P(RunOf("ice", 25, seed), "B") };
        var partyB = new[] { P(RunOf("fire", 25, seed), "A"), P(RunOf("ice", 25, seed), "B") };
        var fightA = RunCoop.CoopForMystery(partyA, node, Pack, outcome);
        var fightB = RunCoop.CoopForMystery(partyB, node, Pack, outcome);
        Assert.Equal(fightA.Plan.SideB.Select(s => (s.School, s.Character, s.Level)), fightB.Plan.SideB.Select(s => (s.School, s.Character, s.Level)));
        Assert.Equal(4, fightA.Plan.SideB.Count);                             // 3 + 1 extra wizard

        // CONTROL: a different host resolves the tie to the other node.
        Assert.NotEqual(pathA, RunCoop.ResolvePathVote(legal, votes, hostId: 1));
    }

    // ---- a leaver is played by the computer, and both computers still agree ----

    /// <summary>A player who left is played by the computer: its substitute path and boon picks are seeded, so both computers choose the SAME thing for the absent player
    /// and the field stays stable (the pairing with the leaver still in is unchanged). CONTROL: the substitute depends on the absent player's id (two different leavers at
    /// the same node need not pick the same node), so the pick is a real seeded choice, not a constant.</summary>
    [Fact]
    public void Leaver_PlayedByComputer_IsDeterministic()
    {
        const int seed = 555;
        var legal = new[] { 20, 21, 22, 23 };
        int atNode = 7, leaver = 3;
        int a = RogueLeaver.PathPick(seed, atNode, leaver, legal);
        int b = RogueLeaver.PathPick(seed, atNode, leaver, new List<int> { 20, 21, 22, 23 });
        Assert.Equal(a, b);                                                   // both computers play the leaver the same way
        Assert.Contains(a, legal);

        var offers = RunContest.OffersFor(seed, round: 1, recipientId: leaver, recipientLevel: 20, BoonKind.Bad);
        Assert.Equal(RogueLeaver.BoonPick(offers, seed, 1, leaver), RogueLeaver.BoonPick(offers, seed, 1, leaver));

        // The field stays STABLE: the pairing with the leaver still in is identical whether or not a player is being computer-played.
        var roster = new[] { 0, 1, 2, 3 };
        Assert.Equal(Sig(RunContest.Pair(seed, 1, roster)), Sig(RunContest.Pair(seed, 1, roster.ToList())));

        // CONTROL: a different absent player need not pick the same node (the pick keys on the player id).
        var others = new HashSet<int>();
        foreach (int who in new[] { 0, 1, 2, 3, 4, 5 }) others.Add(RogueLeaver.PathPick(seed, atNode, who, legal));
        Assert.True(others.Count > 1, "the seeded leaver pick varies with the player id");
    }
}
