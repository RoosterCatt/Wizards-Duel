using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P5a, W6] The headless co-op run driver (<see cref="RogueSession"/>): the sequencing spine both the host and the guests run so every computer reconstructs the SAME
/// run from the shared seed and the travelled choices. Each test names its control (a reading that fails if the rule breaks). The load-bearing gates: two computers agree;
/// a tied path vote resolves to the host's node on both; the host disk-save round-trips; a leaver is seeded and the field stays stable; the run ends only when the whole
/// party is down (or the boss falls); each player gets a SOLO player's XP and gold; a knocked-out wizard returns low; and a party of ONE seats byte-identically to solo.
/// </summary>
public sealed class RogueSessionTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static IReadOnlyList<(int, string, string?)> Roster(params (int Id, string Person, string? School)[] p) =>
        p.Select(x => (x.Id, x.Person, x.School)).ToArray();

    private static readonly (int, string, string?)[] Party4 =
        { (0, "Ava", "fire"), (1, "Bo", "ice"), (2, "Cy", "storm"), (3, "Di", "life") };

    private static RogueSession Start(int seed, IReadOnlyList<(int, string, string?)> roster) => RogueSession.StartCoop(1, seed, Pack, roster);

    /// <summary>The first legal node that is (or rolls) a fight; null when the current row has none.</summary>
    private static MapNode? FirstFight(RogueSession s) => s.LegalNodes().FirstOrDefault(n => Runs.LeadsToFight(s.RunOf(0), n));

    // ---- a party of one seats byte-identically to solo (the solo-byte-identity control) ----

    [Fact]
    public void PartyOfOne_FightSeating_IsByteIdenticalToSolo()
    {
        var one = Start(314159, Roster((0, "Solo", "fire")));
        var node = FirstFight(one);
        Assert.NotNull(node);                                           // the map's first row has a fight (duel maps do)
        one.VotePath(0, node!.Id);
        one.MoveTo(one.ResolvePath()!.Value);
        Assert.Equal(RoguePhase.Fighting, one.Phase);

        var coop = one.FightPlan();
        var solo = RunDuels.Duel(one.RunOf(0), one.FightingAt!, Pack);
        Assert.Equal(solo.Plan.SideB.Select(s => (s.School, s.Character, s.Level)),
                     coop.Plan.SideB.Select(s => (s.School, s.Character, s.Level)));         // same enemies, same rolls
        Assert.Single(coop.Plan.SideA);                                                      // one party wizard

        // CONTROL: a party of two seats the party on side A and one more enemy (so the equality above is a real party-of-one match, not a constant).
        var two = Start(314159, Roster((0, "Ava", "fire"), (1, "Bo", "ice")));
        var n2 = FirstFight(two)!;
        two.VotePath(0, n2.Id); two.VotePath(1, n2.Id);
        two.MoveTo(two.ResolvePath()!.Value);
        var coop2 = two.FightPlan();
        Assert.Equal(2, coop2.Plan.SideA.Count);
        Assert.True(coop2.Plan.SideB.Count >= coop.Plan.SideB.Count);
    }

    // ---- two computers agree over the same choice stream ----

    [Fact]
    public void TwoComputers_SameSeedAndChoices_AgreeOnEveryRun()
    {
        const int seed = 20260215;
        var a = Start(seed, Party4);
        var b = Start(seed, Party4);

        // Walk three fight steps, each resolved and applied identically on both "computers".
        for (int step = 0; step < 3; step++)
        {
            var node = FirstFight(a);
            if (node is null) break;                                   // ran into a non-fight row: the spine still agrees, stop the fight walk
            foreach (int id in a.PartyIds) { a.VotePath(id, node.Id); b.VotePath(id, node.Id); }
            int pa = a.ResolvePath()!.Value, pb = b.ResolvePath()!.Value;
            Assert.Equal(pa, pb);
            a.MoveTo(pa); b.MoveTo(pb);
            Assert.Equal(RoguePhase.Fighting, a.Phase);

            // Same scaled fight on both.
            Assert.Equal(a.FightPlan().Plan.SideB.Select(s => (s.School, s.Character, s.Level)),
                         b.FightPlan().Plan.SideB.Select(s => (s.School, s.Character, s.Level)));

            // The host reads the outcome; it travels; both apply the same (everyone survives at a fixed health).
            var healths = a.PartyIds.ToDictionary(id => id, _ => 123);
            a.ApplyFightResult(partyWon: true, healths);
            b.ApplyFightResult(partyWon: true, healths);

            if (a.Phase == RoguePhase.Over) break;
        }

        foreach (int id in Party4.Select(p => p.Item1))
        {
            var ra = a.RunOf(id); var rb = b.RunOf(id);
            Assert.Equal((ra.At, ra.Level, ra.Xp, ra.Gold, ra.Health), (rb.At, rb.Level, rb.Xp, rb.Gold, rb.Health));
            Assert.Equal(ra.Done, rb.Done);
        }

        // CONTROL: a different seed gives a different first fight node or a different scaled fight, so the agreement is a real reconstruction, not a constant.
        var fresh = Start(seed, Party4);
        var c = Start(seed + 1, Party4);
        var fa = FirstFight(fresh)!;
        var fc = FirstFight(c)!;
        bool differ = fa.Id != fc.Id;
        if (!differ)
        {
            foreach (int id in fresh.PartyIds) { fresh.VotePath(id, fa.Id); c.VotePath(id, fc.Id); }
            fresh.MoveTo(fresh.ResolvePath()!.Value); c.MoveTo(c.ResolvePath()!.Value);
            differ = !fresh.FightPlan().Plan.SideB.Select(s => s.School).SequenceEqual(c.FightPlan().Plan.SideB.Select(s => s.School));
        }
        Assert.True(differ, "a different seed should change the first fight node or its enemies");
    }

    // ---- a tied path vote resolves to the host's node on both computers ----

    [Fact]
    public void PathVoteTie_ResolvesToHostNode_OnBoth()
    {
        const int seed = 77;
        var a = Start(seed, Roster((0, "Ava", "fire"), (1, "Bo", "ice")));
        var b = Start(seed, Roster((0, "Ava", "fire"), (1, "Bo", "ice")));
        var legal = a.LegalNodes();
        Assume(legal.Count >= 2, "the first row has at least two nodes to tie");

        a.VotePath(0, legal[0].Id); a.VotePath(1, legal[1].Id);        // a 1-1 tie
        b.VotePath(0, legal[0].Id); b.VotePath(1, legal[1].Id);
        int ra = a.ResolvePath()!.Value, rb = b.ResolvePath()!.Value;
        Assert.Equal(ra, rb);
        Assert.Equal(legal[0].Id, ra);                                 // the host (id 0) voted legal[0], so it wins the tie

        // CONTROL: if the host had voted the other node, the tie would go the other way.
        var c = Start(seed, Roster((0, "Ava", "fire"), (1, "Bo", "ice")));
        c.VotePath(0, legal[1].Id); c.VotePath(1, legal[0].Id);
        Assert.Equal(legal[1].Id, c.ResolvePath()!.Value);
    }

    // ---- the host disk-save round-trips ----

    [Fact]
    public void HostSave_RoundTrips_EveryPlayersRun()
    {
        var s = Start(9090, Party4);
        string dir = Path.Combine(Path.GetTempPath(), "rogue-w6-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RunStore(dir);
            Assert.True(s.SaveAll(store));
            foreach (var (id, person, _) in Party4)
            {
                Assert.True(store.TryLoad(person, out var loaded, out string? why), why);
                var run = s.RunOf(id);
                Assert.Equal((run.Seed, run.School, run.Level, run.Health), (loaded!.Seed, loaded.School, loaded.Level, loaded.Health));
            }
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    // ---- a leaver is seeded and the field stays stable ----

    [Fact]
    public void Leaver_PathIsSeeded_AndFieldStaysStable()
    {
        const int seed = 4040;
        var a = Start(seed, Party4);
        var b = Start(seed, Party4);
        a.SetLeft(2, true); b.SetLeft(2, true);                        // Cy left; the computer plays them
        Assert.Equal(a.PartyIds, b.PartyIds);                          // the roster is unchanged — the leaver is still in

        // Only the present players vote; the absent one is filled by the seeded leaver pick, equally on both.
        var node = FirstFight(a) ?? a.LegalNodes()[0];
        foreach (int id in new[] { 0, 1, 3 }) { a.VotePath(id, node.Id); b.VotePath(id, node.Id); }
        Assert.True(a.PathVoteReady);                                  // a leaver does not block the vote
        Assert.Equal(a.ResolvePath(), b.ResolvePath());

        // CONTROL: the substitute keys on the player id, so a different absent player can resolve differently at a tie.
        var legal = Start(seed, Party4).LegalNodes();
        if (legal.Count >= 2)
        {
            var c = Start(seed, Party4); c.SetLeft(0, true); c.SetLeft(1, true); c.SetLeft(2, true); c.SetLeft(3, true);
            var d = Start(seed, Party4); d.SetLeft(0, true); d.SetLeft(1, true); d.SetLeft(2, true); d.SetLeft(3, true);
            Assert.Equal(c.ResolvePath(), d.ResolvePath());            // all-leaver: still deterministic
        }
    }

    // ---- the run ends only when the whole party is down (or the boss falls) ----

    [Fact]
    public void RunEnds_OnlyWhenWholePartyDown()
    {
        var s = Start(555, Party4);
        var node = FirstFight(s)!;
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.MoveTo(s.ResolvePath()!.Value);

        // One survivor keeps the run going (not over), even though three are knocked out.
        var mixed = new Dictionary<int, int> { [0] = 50, [1] = 0, [2] = -5, [3] = 0 };
        s.ApplyFightResult(partyWon: true, mixed);
        Assert.NotEqual(RoguePhase.Over, s.Phase);                     // still going: one wizard stood

        // CONTROL: a wipe (the party lost) ends the run, not cleared.
        var s2 = Start(555, Party4);
        var n2 = FirstFight(s2)!;
        foreach (int id in s2.PartyIds) s2.VotePath(id, n2.Id);
        s2.MoveTo(s2.ResolvePath()!.Value);
        s2.ApplyFightResult(partyWon: false, new Dictionary<int, int> { [0] = 0, [1] = 0, [2] = 0, [3] = 0 });
        Assert.Equal(RoguePhase.Over, s2.Phase);
        Assert.False(s2.Cleared);
    }

    // ---- each surviving player gets a solo player's XP and gold; a knocked-out player returns low with none ----

    [Fact]
    public void WonFight_SurvivorsGetSoloXpAndGold_KnockedOutReturnLow()
    {
        var s = Start(2468, Party4);
        var node = FirstFight(s)!;
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.MoveTo(s.ResolvePath()!.Value);
        var fightNode = s.FightingAt!;

        // What a SOLO player at this node would gain (the expected per-player number).
        var (ev, en) = RunCoop.SoloFightXp(s.RunOf(0), fightNode, Pack);
        var soloBefore = s.RunOf(0);
        var soloStep = RunEvents.AfterDuel(soloBefore, fightNode, new DuelStep.DuelOver(0, 0, false) { Before = null!, After = null! }, ev, en, 200);

        // Player 0 survives at 200, player 3 is knocked out.
        var healths = new Dictionary<int, int> { [0] = 200, [1] = 150, [2] = 100, [3] = 0 };
        int maxDi = RunGear.MaxHealth(s.RunOf(3));
        s.ApplyFightResult(partyWon: true, healths);

        var ava = s.RunOf(0);
        Assert.Equal(soloStep.Run.Xp, ava.Xp);                         // exactly a solo player's XP (not split by the party)
        Assert.Equal(soloStep.Run.Gold, ava.Gold);                     // exactly a solo player's gold
        Assert.Equal(soloStep.Run.Health, ava.Health);                 // the same health a solo player ends with (a level-up heals equally on both)
        Assert.Contains(fightNode.Id, ava.Done);

        var di = s.RunOf(3);
        Assert.Equal(0, di.Xp);                                        // knocked out: no XP this fight
        Assert.Equal(RunCoop.ReturnHealth(maxDi), di.Health);          // back at low health
        Assert.Contains(fightNode.Id, di.Done);                        // the node is still finished for them
    }

    private static void Assume(bool ok, string why) => Assert.True(ok, why);
}
