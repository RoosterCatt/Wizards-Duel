using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [F3 PART 2] The co-op save/resume (G20) and the online badge hook (G21), at the session and host-lobby level without sockets (a solo-host co-op party of one, <see cref="HostLobby.Alone"/>, which begins
/// a run synchronously with no pool barrier). G20: a finished-step save round-trips and <see cref="RogueSession.RestoreRuns"/> reconstructs an IDENTICAL run that travels, so two computers converge; and the
/// host's <see cref="HostLobby.ResumeRoguelike"/> rebuilds the saved run and returns to Choosing at the saved node. G21: <see cref="Lobby.RecordLocalRunBadges"/> credits the LOCAL player's cleared floor, exactly
/// as the solo RunOver page does. Each test names its control. Temp folders only — nothing reads the user's Documents.
/// </summary>
[Collection(Alone.Name)]
public sealed class RogueF3Part2HostTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<string> _dirs = new();
    private readonly List<IDisposable> _open = new();

    private string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "w101-f3p2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _dirs.Add(dir);
        return dir;
    }

    public void Dispose()
    {
        foreach (var o in _open) try { o.Dispose(); } catch { /* best effort */ }
        foreach (var d in _dirs) try { Directory.Delete(d, recursive: true); } catch { /* best effort */ }
    }

    private static string Dump(Run run) => JsonSerializer.Serialize(run);

    private static RogueSession Named(string name, int seed) => RogueSession.StartCoop(1, seed, Pack, new[] { (0, name, (string?)"fire") });

    private static int WinRow1(RogueSession s)
    {
        int node = s.LegalNodes()[0].Id;
        s.GoInto(node);
        s.EndFight(true, new Dictionary<int, int>());
        return node;
    }

    private HostLobby AloneHost(string name)
    {
        var host = HostLobby.Alone(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why);
        Assert.True(host is not null, why);
        _open.Add(host!);
        return host!;
    }

    // ---- G20 (session): a finished-step save restores identically on every computer, and the runs converge when fed the same continuation ----

    /// <summary>A saved run (written after a finished step) is restored by <see cref="RogueSession.RestoreRuns"/> onto two fresh sessions of the same seed; both reconstruct the IDENTICAL run (the save
    /// travels), return to Choosing at the saved node, and stay identical when fed the same next choice. CONTROL: a FRESH session of the same seed with NO restore does NOT match the saved progress — resume
    /// is what reconstructs it, not the seed alone.</summary>
    [Fact]
    public void G20_SaveThenRestore_ReconstructsIdenticalRun_TwoComputersConverge()
    {
        var store = new RunStore(TempDir());
        var orig = Named("Solo", 7);
        WinRow1(orig);
        if (orig.ViewFor(0).Rewards.FirstOrDefault(o => !o.IsPack && o.Cards.Count > 0) is { } off)
            orig.PickReward(0, RogueChoiceKind.Reward, off.Cards[0].Id);     // a distinctive saved collection
        Assert.True(orig.SaveAll(store));
        Assert.True(store.TryLoad("Solo", out var saved, out _));
        Assert.NotNull(saved);

        var a = Named("Solo", 7); a.RestoreRuns(new Dictionary<int, Run> { { 0, saved! } });
        var b = Named("Solo", 7); b.RestoreRuns(new Dictionary<int, Run> { { 0, saved! } });
        Assert.Equal(RoguePhase.Choosing, a.Phase);                          // resume returns to Choosing at the saved node
        Assert.Equal(Dump(saved!), Dump(a.RunOf(0)));                        // restored == saved
        Assert.Equal(Dump(a.RunOf(0)), Dump(b.RunOf(0)));                    // both computers reconstruct identically

        // CONTROL: a fresh session of the SAME seed, without resume, is at the start — it does NOT match the saved progress.
        var fresh = Named("Solo", 7);
        Assert.NotEqual(Dump(saved!), Dump(fresh.RunOf(0)));

        // Fed the SAME continuation, the two resumed computers stay identical (deterministic from the restored state).
        int node = a.LegalNodes()[0].Id;
        a.GoInto(node); b.GoInto(node);
        if (a.Phase == RoguePhase.Fighting) { a.ApplyFightResult(true, new Dictionary<int, int>()); b.ApplyFightResult(true, new Dictionary<int, int>()); }
        Assert.Equal(Dump(a.RunOf(0)), Dump(b.RunOf(0)));
    }

    // ---- G20 (host): ResumeRoguelike rebuilds the saved run from the store and returns the party to Choosing at the saved node ----

    /// <summary>The host resumes a saved co-op run: <see cref="HostLobby.ResumeRoguelike"/> reads the seated player's saved run from the store and rebuilds the session at the saved node (Choosing), with the
    /// saved collection. CONTROL: a plain <see cref="HostLobby.StartRoguelike"/> of the same seed begins at the START (no node chosen yet) — resume is what lands on the saved node, the fresh start does not.</summary>
    [Fact]
    public void G20_Host_ResumeRoguelike_RebuildsSavedRun_AtSavedNode()
    {
        var store = new RunStore(TempDir());
        // Make a genuine saved run for "Hosty": win row 1 and sit at that node, then save.
        var seeded = Named("Hosty", 7);
        int savedNode = WinRow1(seeded);
        Assert.True(store.Save("Hosty", seeded.RunOf(0)));
        int savedAt = seeded.RunOf(0).At!.Value;
        int savedColl = seeded.RunOf(0).Collection.Values.Sum();

        var host = AloneHost("Hosty");
        host.RunSaves = store;
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        Assert.Null(host.ResumeRoguelike(store));
        Assert.NotNull(host.RogueState);
        Assert.Equal(RoguePhase.Choosing, host.RogueState!.Phase);
        Assert.Equal(savedAt, host.RogueState!.RunOf(0).At);                 // rebuilt at the saved node
        Assert.Equal(savedColl, host.RogueState!.RunOf(0).Collection.Values.Sum());
        Assert.Equal(savedNode, savedAt);

        // CONTROL: a fresh start of the same seed is at the beginning (no node entered), NOT the saved node.
        var host2 = AloneHost("Hosty");
        host2.GoTo(LobbyStep.Roguelike);
        host2.SetRoguelike(RoguelikeMode.Coop);
        Assert.Null(host2.StartRoguelike(null, seed: 7));
        Assert.NotNull(host2.RogueState);
        Assert.NotEqual(savedAt, host2.RogueState!.RunOf(0).At ?? -1);
    }

    // ---- [N-duel item 1] a fight left unfinished is entered again as a new try: the host saves the try count as the fight starts ----

    /// <summary>The party picks a fight: <see cref="Lobby"/> moves everyone there and the HOST saves right away, so a quit mid-fight leaves the count on disk (<see cref="Run.FightTries"/> = 1, the node not
    /// done); a resume then enters it as try 1 with other dice. CONTROL: before the pick nothing is saved, and the resumed run's seed differs from the first try's.</summary>
    [Fact]
    public void N_duel_Host_SavesTheFightTryAsTheFightStarts_AndAResumeRollsOtherDice()
    {
        var store = new RunStore(TempDir());
        var host = AloneHost("Hosty");
        host.RunSaves = store;
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        Assert.Null(host.StartRoguelike(null, seed: 7));
        Assert.False(store.Exists("Hosty"));                                                 // CONTROL: nothing is saved before the party picks a fight

        var node = host.RogueState!.LegalNodes().First(n => n.Kind == EventKind.Duel);
        int firstSeed = RunSeeds.For(7, 1, node.Id, "duel");
        host.VotePath(node.Id);                                                              // the party (of one) picks the fight
        Assert.Equal(RoguePhase.Fighting, host.RogueState!.Phase);
        Assert.True(store.TryLoad("Hosty", out var saved, out string? why), why);
        Assert.Equal(1, saved!.FightTries[node.Id]);                                         // saved as the fight starts
        Assert.DoesNotContain(node.Id, saved.Done);                                          // before it is over
        Assert.Equal(firstSeed, host.RogueState.FightPlan().Plan.Seed);                      // the first try rolled as always

        var again = Named("Hosty", 7);                                                       // the resume: the saved run goes back into a session, the party picks the same node
        again.RestoreRuns(new Dictionary<int, Run> { [0] = saved });
        again.VotePath(0, node.Id);
        again.GoInto(again.ResolvePath()!.Value);
        Assert.Equal(RunSeeds.For(7, 1, node.Id, "duel#1"), again.FightPlan().Plan.Seed);
        Assert.NotEqual(firstSeed, again.FightPlan().Plan.Seed);
    }

    // ---- G21: RecordLocalRunBadges credits the LOCAL player's cleared floor (parity with the solo RunOver page: SetRogueFloors(run.Arc)) ----

    /// <summary>When the local run has cleared its floor, <see cref="Lobby.RecordLocalRunBadges"/> credits the floor to the LOCAL player (<see cref="PlayerStore.SetRogueFloors"/> with <c>run.Arc</c>, exactly
    /// as the solo RunOver page), and persists it. CONTROL: before recording, the player has 0 floors cleared; a NOT-cleared run would credit nothing — here the resumed run IS cleared, so the count rises to
    /// the floor's arc.</summary>
    [Fact]
    public void G21_RecordLocalRunBadges_CreditsClearedFloor_ToLocalPlayer()
    {
        // A floor-cleared run (seed-searched), saved under "Hosty".
        var cleared = FloorClearedRun();
        Assert.True(Runs.IsFloorCleared(cleared));
        int arc = cleared.Arc;
        Assert.True(arc >= 1, "the cleared floor's arc is at least 1");

        var store = new RunStore(TempDir());
        Assert.True(store.Save("Hosty", cleared));
        var host = AloneHost("Hosty");
        host.RunSaves = store;
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        Assert.Null(host.ResumeRoguelike(store));                           // load the cleared run into the lobby's live session

        var players = new PlayerStore(TempDir());
        var me = players.SignIn("Hosty", out string? why);
        Assert.True(me is not null, why);
        Assert.Equal(0, me!.RogueFloorsCleared);                            // CONTROL: no floors credited before recording
        var updated = host.RecordLocalRunBadges(players, me, Pack);
        Assert.Equal(arc, updated.RogueFloorsCleared);                      // the cleared floor was credited to the local player
        Assert.Equal(arc, players.Find("Hosty")!.RogueFloorsCleared);      // and persisted to the player store
    }

    /// <summary>A floor-cleared run of a party of one (seed-searched, deterministic): walk toward the boss, winning every fight, until the floor is cleared.</summary>
    private static Run FloorClearedRun()
    {
        for (int seed = 1; seed < 600; seed++)
        {
            var s = Named("Hosty", seed);
            for (int row = 0; row < 40 && s.Phase is not (RoguePhase.Over or RoguePhase.FloorCleared); row++)
            {
                if (s.Phase == RoguePhase.Fighting) { s.EndFight(true, new Dictionary<int, int>()); continue; }
                if (s.Phase == RoguePhase.AtNode) { s.LeaveNode(0); if (s.NodeGateReady) s.FinishNode(); continue; }
                var nodes = s.LegalNodes();
                var pick = nodes.FirstOrDefault(n => n.Kind == EventKind.Boss)
                        ?? nodes.FirstOrDefault(n => Runs.LeadsToFight(s.RunOf(0), n)) ?? nodes[0];
                s.GoInto(pick.Id);
            }
            if (s.Phase == RoguePhase.FloorCleared) return s.RunOf(0);
        }
        throw new InvalidOperationException("No run cleared a floor within the walk.");
    }
}
