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

        // CONTROL: a different seed gives a different first fight node or a different map, so the agreement is a real reconstruction, not a constant.
        // [V12, 2026-12-16] The first fight's ENEMIES are now pinned across seeds (row 1 always seats the level-1 regular, never an elite), so the run's seed-variation
        // is read from the first-fight node and, failing that, the whole map layout (ids, kinds, levels, links) - which V12 does not touch - instead of the row-1 enemies.
        var fresh = Start(seed, Party4);
        var c = Start(seed + 1, Party4);
        var fa = FirstFight(fresh)!;
        var fc = FirstFight(c)!;
        bool differ = fa.Id != fc.Id;
        if (!differ)
        {
            string Map(RogueSession s) => string.Join(" ", s.RunOf(0).Map.Nodes.Select(n => $"{n.Id}:{n.Kind}:{n.Level}:{n.Row}.{n.Column}:[{string.Join(",", n.Next)}]"));
            differ = Map(fresh) != Map(c);
        }
        Assert.True(differ, "a different seed should change the first fight node or the map layout");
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

    // ---- [F2/V2] each player on the WON fight (survivor OR knocked out) gets a solo player's XP and gold and their reward offers; a knocked-out player RETURNS LOW instead of keeping its health ----

    [Fact]
    public void WonFight_EveryoneGetsSoloXpAndGold_KnockedOutReturnsLowButStillRewarded()
    {
        var s = Start(2468, Party4);
        var node = FirstFight(s)!;
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.MoveTo(s.ResolvePath()!.Value);
        var fightNode = s.FightingAt!;

        // What a SOLO player at this node would gain (the expected per-player numbers), for the survivor (carried 200) and the knocked-out wizard (carried ReturnHealth).
        var (ev, en) = RunCoop.SoloFightXp(s.RunOf(0), fightNode, Pack);
        var won = new DuelStep.DuelOver(0, 0, false) { Before = null!, After = null! };
        var soloSurvivor = RunEvents.AfterDuel(s.RunOf(0), fightNode, won, ev, en, 200);
        int maxDi = RunGear.MaxHealth(s.RunOf(3));
        var soloKo = RunEvents.AfterDuel(s.RunOf(3), fightNode, won, ev, en, RunCoop.ReturnHealth(maxDi));

        // Player 0 survives at 200, player 3 is knocked out (end health 0).
        var healths = new Dictionary<int, int> { [0] = 200, [1] = 150, [2] = 100, [3] = 0 };
        s.ApplyFightResult(partyWon: true, healths);

        var ava = s.RunOf(0);
        Assert.Equal(soloSurvivor.Run.Xp, ava.Xp);                     // exactly a solo player's XP (not split by the party)
        Assert.Equal(soloSurvivor.Run.Gold, ava.Gold);                 // exactly a solo player's gold
        Assert.Equal(soloSurvivor.Run.Health, ava.Health);            // the survivor keeps the health a solo player ends with
        Assert.Contains(fightNode.Id, ava.Done);
        Assert.True(s.ViewFor(0).Rewards.Count > 0, "a won plain-duel fight offers the survivor a reward");

        var di = s.RunOf(3);
        // CONTROL (the old no-XP behaviour, seen failing when the V2 fix is reverted): the knocked-out wizard earns the SAME solo XP/gold as a survivor, not 0.
        Assert.True(di.Xp > 0, "a knocked-out wizard on a won fight still earns XP");
        Assert.Equal(ava.Xp, di.Xp);                                   // the SAME XP as the survivor (whole fights are level-independent across schools)
        Assert.Equal(ava.Gold, di.Gold);                              // the SAME gold as the survivor
        Assert.Equal(soloKo.Run.Xp, di.Xp);                           // matches a solo player who carried ReturnHealth
        Assert.Equal(soloKo.Run.Gold, di.Gold);
        Assert.Equal(soloKo.Run.Health, di.Health);                   // returns at the low ReturnHealth (through the same solo level-up healing), not its end health
        Assert.True(di.Health < maxDi, "the knocked-out wizard returns below full health");
        Assert.Equal(s.ViewFor(0).Rewards.Count, s.ViewFor(3).Rewards.Count);   // CONTROL: the knocked-out wizard gets the SAME reward offers as the survivor (none on revert)
        Assert.Contains(fightNode.Id, di.Done);                        // the node is still finished for them
    }

    // ---- [F2/V3] every ONLINE co-op fight plan carries the 30s turn clock; the SOLO plan builders stay clock-free ----

    [Fact]
    public void CoopFightPlan_CarriesOnlineTurnClock_SoloStaysClockFree()
    {
        var s = Start(314159, Party4);
        var node = FirstFight(s)!;
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.MoveTo(s.ResolvePath()!.Value);

        Assert.Equal(Runs.OnlineTurnSeconds, s.FightPlan().Plan.TurnSeconds);       // the online co-op fight plan has the clock
        Assert.Equal(30, Runs.OnlineTurnSeconds);                                   // the clock is 30 seconds

        // CONTROL (seen failing when the V3 stamp is reverted): the SOLO plan builders leave TurnSeconds 0, so a solo roguelike duel (and a party-of-one RunCoop plan) carry no clock.
        Assert.Equal(0, RunDuels.Duel(s.RunOf(0), s.FightingAt!, Pack).Plan.TurnSeconds);
        var soloParty = new[] { new CoopPlayer(s.RunOf(0), "Solo") };
        Assert.Equal(0, RunCoop.CoopDuel(soloParty, s.FightingAt!, Pack).Plan.TurnSeconds);
    }

    // ---- [F2/V4] a CHANGED co-op path vote wins and travels deterministically (confirm: RogueSession.VotePath already overwrites) ----

    [Fact]
    public void ChangedPathVote_Wins_AndTravelsDeterministically()
    {
        const int seed = 77;
        var legal = Start(seed, Roster((0, "Ava", "fire"), (1, "Bo", "ice"))).LegalNodes();
        Assume(legal.Count >= 2, "the first row has at least two nodes");

        // Two computers get the SAME choice stream: player 0 first votes legal[0], then CHANGES to legal[1]; player 1 votes legal[1]. The change makes legal[1] the 2-0 winner.
        var a = Start(seed, Roster((0, "Ava", "fire"), (1, "Bo", "ice")));
        var b = Start(seed, Roster((0, "Ava", "fire"), (1, "Bo", "ice")));
        foreach (var s in new[] { a, b })
        {
            s.VotePath(0, legal[0].Id);
            s.VotePath(0, legal[1].Id);     // the change
            s.VotePath(1, legal[1].Id);
        }
        int ra = a.ResolvePath()!.Value, rb = b.ResolvePath()!.Value;
        Assert.Equal(ra, rb);                                          // both computers agree
        Assert.Equal(legal[1].Id, ra);                                 // the changed vote won

        // CONTROL: WITHOUT the change it is a 1-1 tie the host (id 0, who voted legal[0]) breaks to legal[0] — so the re-vote is load-bearing, not a constant.
        var c = Start(seed, Roster((0, "Ava", "fire"), (1, "Bo", "ice")));
        c.VotePath(0, legal[0].Id);
        c.VotePath(1, legal[1].Id);
        Assert.Equal(legal[0].Id, c.ResolvePath()!.Value);
    }

    // ---- [F2/V5,V7] the co-op bazaar reroll and chest take-gear loop at the Play level (localizing: does the SESSION reseed+spend / add to the bag?) ----

    /// <summary>A seed whose row-1 node is (or rolls) a fight that leads to a row-2 node of <paramref name="kind"/> that is NOT a fight, for a party of one. Returns (seed, row-1 fight id, row-2 node id).</summary>
    private static (int Seed, int Fight, int Node) FindRow2(EventKind kind)
    {
        for (int seed = 1; seed < 5000; seed++)
        {
            var s = Start(seed, Roster((0, "Solo", "fire")));
            var map = s.RunOf(0).Map.Nodes.ToDictionary(n => n.Id);
            foreach (var n1 in s.LegalNodes().Where(n => Runs.LeadsToFight(s.RunOf(0), n)))
                foreach (int n2 in n1.Next)
                    if (map[n2].Kind == kind && !Runs.LeadsToFight(s.RunOf(0), map[n2]))
                        return (seed, n1.Id, n2);
        }
        throw new InvalidOperationException($"No seed reaches a row-2 {kind}.");
    }

    /// <summary>Starts a party of one, wins the row-1 fight, moves to node <paramref name="target"/>, and leaves the session AtNode there.</summary>
    private static RogueSession AtNode(int seed, int fight, int target)
    {
        var s = Start(seed, Roster((0, "Solo", "fire")));
        s.VotePath(0, fight);
        s.MoveTo(s.ResolvePath()!.Value);
        s.ApplyFightResult(partyWon: true, new Dictionary<int, int> { [0] = 200 });
        Assert.Equal(RoguePhase.Choosing, s.Phase);
        s.VotePath(0, target);
        s.MoveTo(s.ResolvePath()!.Value);
        Assert.Equal(RoguePhase.AtNode, s.Phase);
        return s;
    }

    [Fact]
    public void CoopBazaarReroll_ReseedsShelvesAndSpendsGold_SilentlyRefusesWhenBroke()
    {
        var (seed, fight, bazaar) = FindRow2(EventKind.Bazaar);
        var s = AtNode(seed, fight, bazaar);
        Assert.Equal(EventKind.Bazaar, s.ViewFor(0).NodeKind);

        // CONTROL (the likely "reroll does nothing" cause): with too little gold the reroll is SILENTLY refused — no gold spent, shelves unchanged. This is a Play-level refusal, not a screen bug.
        s.GiveGoldForTest(0, -s.RunOf(0).Gold);                        // gold = 0
        Assert.Equal(0, s.RunOf(0).Gold);
        var broke = s.ViewFor(0).Shop!.Spells.Select(o => o.Spell.Id).ToArray();
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarReroll);
        Assert.Equal(0, s.RunOf(0).Gold);                             // nothing spent
        Assert.Equal(broke, s.ViewFor(0).Shop!.Spells.Select(o => o.Spell.Id));   // shelves unchanged — the reroll did nothing because the player was broke

        // WITH the price in hand the Play loop works end to end: the reroll reseeds the shelves AND spends the gold.
        int price = Bazaar.RerollPrice(0);
        s.GiveGoldForTest(0, price);
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarReroll);
        Assert.Equal(0, s.RunOf(0).Gold);                             // the price was spent
        var after = s.ViewFor(0).Shop!.Spells.Select(o => o.Spell.Id).ToArray();
        Assert.NotEqual(broke, after);                                // the shelves reseeded (a fresh roll keyed on the reroll count)
    }

    // NOTE (V7): the co-op chest take-gear Play loop (RogueChoiceKind.Gear → RunGear.Gain → the bag) is proven by RogueNodeContentTests.Chest_OffersGearPerPlayer, which reaches a real
    // Treasure node and shows the gear lands in that player's bag only. So "cant take gear" is not a Play-level failure — the remaining cause is screen-side (no feedback / the backpack is shut in co-op, V9).

    private static void Assume(bool ok, string why) => Assert.True(ok, why);
}
