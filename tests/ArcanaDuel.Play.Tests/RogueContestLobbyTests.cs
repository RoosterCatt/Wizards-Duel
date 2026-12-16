using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [E9 P5a, W10] The live COMPETITIVE run TRANSPORT over REAL loopback sockets: the host starts a competitive run, every player drives their own PvE locally and REPORTS up (Model A),
/// the host gates them, opens the PvP round, broadcasts the authoritative pairing and seats the duels; the players fight their 1v1 (or the odd one out a computer) to a scored finish;
/// and the boon award resolves IDENTICALLY on every computer. Mirrors RogueCoopFightTests, substituting ContestSession for RogueSession. Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class RogueContestLobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host()
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby!;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string school)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 60)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    private static List<LobbyEvent> Drain(Lobby lobby)
    {
        var list = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) list.Add(e);
        return list;
    }

    private static async Task<LobbyEvent.RogueFightStarting> FightStart(Lobby lobby)
    {
        LobbyEvent.RogueFightStarting? found = null;
        await Until(() => (found = Drain(lobby).OfType<LobbyEvent.RogueFightStarting>().FirstOrDefault() ?? found) is not null, "the PvP fight starts");
        return found!;
    }

    private static Task<DuelStep.DuelOver> Play(LobbyEvent.RogueFightStarting fight, int seed) =>
        Task.Factory.StartNew(() => new AutoPlayer(fight.Session, AutoPlayer.Policy.Random, seed).Run(Long), TaskCreationOptions.LongRunning);

    /// <summary>The scoreboard of a contest as one string, so two computers compare directly: each player's total + PvP score, in roster order.</summary>
    private static string ScoreSig(ContestSession s) =>
        string.Join("|", s.PartyIds.Select(id => $"{id}:t={s.ScoreOf(id).Total},p={s.ScoreOf(id).PvPScore},boon={s.BoonOf(id)?.Id ?? "-"}"));

    /// <summary>Starts a competitive run of the host + the given guests and waits for every computer to build its ContestSession. Returns the lobbies in roster (join) order.</summary>
    private async Task<Lobby[]> StartContest(int seed, params (string Name, string School)[] guests)
    {
        var host = Host();
        var all = new List<Lobby> { host };
        foreach (var (name, school) in guests) all.Add(await Guest(host, name, school));
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Competitive);
        await Until(() => all.OfType<GuestLobby>().All(g => g.State.Roguelike == RoguelikeMode.Competitive), "every guest sees competitive");
        Assert.Null(host.StartRoguelike(null, seed: seed));
        await Until(() => all.All(l => l.ContestState is not null), "every computer builds a contest");
        return all.ToArray();
    }

    /// <summary>Every player reports arrival at the gate for a round (from their own ContestSession's current score + run). The host opens the round once all have.</summary>
    private static void ReportAll(Lobby[] all, int round)
    {
        foreach (var l in all) l.ReportProgress(round, l.ContestState!.ScoreOf(l.MyId), l.ContestState!.RunOf(l.MyId));
    }

    // ---- the wire round-trip (step 1): the new RogueProgress carries a full Run; RogueResult carries a pair/odd result ----

    /// <summary>The new RogueProgress (carrying a full Run save) and RogueResult round-trip through the wire JSON unchanged. CONTROL: the round-tripped save's seed/school/level/health
    /// equal the original (a lost or truncated Run would differ), proving a full Run fits the message serializer (depth included).</summary>
    [Fact]
    public void RogueProgress_And_RogueResult_RoundTripOnTheWire()
    {
        var run = Runs.New(20260215, "fire", 1, Pack);
        var score = new PlayerScore(Fights: 2, PvPWins: 1);
        var progress = new NetMessage.RogueProgress(7, 3, score, run, RunOver: true) { Player = 5 };
        var back = Assert.IsType<NetMessage.RogueProgress>(NetMessage.Parse(progress.ToLine()));
        Assert.Equal(7, back.Run);
        Assert.Equal(3, back.ReachedRound);
        Assert.Equal(5, back.Player);
        Assert.True(back.RunOver);
        Assert.Equal(score.Total, back.Score.Total);
        Assert.Equal(run.Seed, back.Save.Seed);                 // CONTROL: the full Run survived the wire
        Assert.Equal(run.School, back.Save.School);
        Assert.Equal(run.Level, back.Save.Level);
        Assert.Equal(run.Health, back.Save.Health);

        var result = new NetMessage.RogueResult(7, 2, 3, 4, Odd: false, OddWon: false);
        var rback = Assert.IsType<NetMessage.RogueResult>(NetMessage.Parse(result.ToLine()));
        Assert.Equal((7, 2, 3, 4, false, false), (rback.Run, rback.Round, rback.Winner, rback.Loser, rback.Odd, rback.OddWon));
    }

    // ---- the gate (step 3) ----

    /// <summary>The host opens a PvP round only once EVERY player has arrived at the gate; the authoritative pairing and the scoreboard then agree on both computers. CONTROL: with only
    /// the host reported, the gate is not ready and no pairing is set on either computer.</summary>
    [Fact]
    public async Task Gate_WaitsForAll_ThenPairingAndScoreboardAgree()
    {
        var all = await StartContest(31337, ("Ben", "ice"));
        var (host, ben) = (all[0], all[1]);

        host.ReportProgress(0, host.ContestState!.ScoreOf(0), host.ContestState!.RunOf(0));
        await Until(() => host.ContestState!.Gate is not null, "the host's gate opened");
        Assert.False(host.ContestState!.GateReady);                 // CONTROL: not everyone arrived
        Assert.Null(host.ContestState!.Pairing);                    // no round yet
        Assert.Null(ben.ContestState!.Pairing);

        ben.ReportProgress(0, ben.ContestState!.ScoreOf(ben.MyId), ben.ContestState!.RunOf(ben.MyId));
        await Until(() => host.ContestState!.Pairing is not null && ben.ContestState!.Pairing is not null, "both computers have the pairing");
        Assert.Equal(host.ContestState!.Pairing!.Duels, ben.ContestState!.Pairing!.Duels);
        Assert.Equal(host.ContestState!.Pairing!.OddOneOut, ben.ContestState!.Pairing!.OddOneOut);
        Assert.Equal(ScoreSig(host.ContestState!), ScoreSig(ben.ContestState!));
    }

    // ---- a full PvP round over sockets + the boon award (steps 4 + 5), two players ----

    /// <summary>A 2-player competitive run reaches a PvP round; the host seats the 1v1; both computers FIGHT the same duel to a scored finish; the winner scores +3 (PvP) on BOTH computers;
    /// the boon award resolves identically (the winner gets a Good, the loser a Bad); and the won boons are ATTACHED on both. CONTROL: the two scoreboards (scores + awarded boons) are equal.</summary>
    [Fact]
    public async Task PvPRound_FoughtOverSockets_ScoresAndBoonAward_AgreeOnBoth()
    {
        var all = await StartContest(5150, ("Ben", "ice"));
        var (host, ben) = (all[0], all[1]);
        var byId = all.ToDictionary(l => l.MyId);

        ReportAll(all, 0);
        var (fa, fb) = (await FightStart(host), await FightStart(ben));
        Assert.Equal(DuelFormat.PvPAlternating, fa.Plan.Format);
        Assert.NotNull(fa.Plan.SideA[0].Person);
        Assert.NotNull(fa.Plan.SideB[0].Person);                    // a human pair: both seats are people

        var (sa, sb) = (Play(fa, 1), Play(fb, 2));
        await Task.WhenAll(sa, sb);
        var (overA, overB) = (await sa, await sb);
        Assert.True(overA.Counts, "the PvP duel produced a real result");

        host.RogueDone(overA);
        ben.RogueDone(overB);

        await Until(() => host.ContestState!.Phase == ContestPhase.Awarding && ben.ContestState!.Phase == ContestPhase.Awarding, "both reach the boon award");
        Assert.Equal(ScoreSig(host.ContestState!), ScoreSig(ben.ContestState!));     // the win scored the same on both

        var pair = host.ContestState!.Pairing!.Duels[0];
        int winner = host.ContestState!.ScoreOf(pair.A).PvPWins >= host.ContestState!.ScoreOf(pair.B).PvPWins ? pair.A : pair.B;
        int loser = winner == pair.A ? pair.B : pair.A;
        Assert.Equal(PlayerScore.PvPPoints, host.ContestState!.ScoreOf(winner).Total);
        Assert.Equal(0, host.ContestState!.ScoreOf(loser).Total);

        // The loser picks the winner's Good boon; the winner picks the loser's Bad boon (each sends its own pick; the host relays; every computer applies).
        byId[loser].PickBoon(byId[loser].ContestState!.OffersFor(winner)[0].Id);
        byId[winner].PickBoon(byId[winner].ContestState!.OffersFor(loser)[0].Id);

        await Until(() => host.ContestState!.Phase == ContestPhase.Running && ben.ContestState!.Phase == ContestPhase.Running, "the round finished on both");
        Assert.NotNull(host.ContestState!.BoonOf(winner));
        Assert.Equal(BoonKind.Good, host.ContestState!.BoonOf(winner)!.Kind);
        Assert.Equal(BoonKind.Bad, host.ContestState!.BoonOf(loser)!.Kind);
        Assert.Equal(ScoreSig(host.ContestState!), ScoreSig(ben.ContestState!));     // CONTROL: both computers agree on scores AND the attached boons
    }

    /// <summary>[W11 host-as-judge convergence control] When the two ends of a PvP round report DISAGREEING own outcomes (each end claims its own side won — a genuine desync), every
    /// computer still converges on the HOST's one authoritative relayed result rather than keeping its own. The host wins on its own copy and relays that; the guest wrongly claims it
    /// won but DEFERS to the host's relay — so both scoreboards agree and show the host (id 0) as the PvP winner. CONTROL: if a guest went back to recording its own duel (the pre-fix
    /// behaviour), the two scoreboards would disagree, which is exactly the full-suite flake.</summary>
    [Fact]
    public async Task DisagreeingEnds_StillConvergeOnTheHostAuthoritativeResult()
    {
        var all = await StartContest(99, ("Ben", "ice"));
        var (host, ben) = (all[0], all[1]);

        ReportAll(all, 0);
        var (fa, fb) = (await FightStart(host), await FightStart(ben));
        var (sa, sb) = (Play(fa, 1), Play(fb, 2));
        await Task.WhenAll(sa, sb);
        var (overA, overB) = (await sa, await sb);

        // Force a disagreement by reusing the real (snapshot-carrying) results but overriding each end's own-side outcome to "I won": view-relative Winner=0 on BOTH ends is a
        // contradiction (they cannot both have won the same duel). The host is the judge and must reconcile it to one result everywhere.
        host.RogueDone(overA with { Winner = 0 });                  // host: my own side (team 0) won
        ben.RogueDone(overB with { Winner = 0 });                   // ben: my own side (team 1) won — contradicts the host

        await Until(() => host.ContestState!.Phase == ContestPhase.Awarding && ben.ContestState!.Phase == ContestPhase.Awarding, "both reach the boon award");
        Assert.Equal(ScoreSig(host.ContestState!), ScoreSig(ben.ContestState!));         // both converged on the host's one result
        Assert.Equal(PlayerScore.PvPPoints, host.ContestState!.ScoreOf(0).Total);        // the host (judge's own copy) is the PvP winner everywhere
        Assert.Equal(0, host.ContestState!.ScoreOf(1).Total);
    }

    // ---- the odd one out fights a computer (step 4), three players ----

    /// <summary>A 3-player round has one human pair and one odd one out who fights a COMPUTER; every player's duel runs to a scored finish and the whole round's boon award resolves on all
    /// three computers. CONTROL: the odd one out's seated plan is a person (team 0) vs a computer (team 1), and all three scoreboards agree at the end.</summary>
    [Fact]
    public async Task OddOneOut_FightsComputer_AndTheRoundResolvesOnAll()
    {
        var all = await StartContest(777, ("Ben", "ice"), ("Cara", "life"));
        var byId = all.ToDictionary(l => l.MyId);

        ReportAll(all, 0);
        await Until(() => all.All(l => l.ContestState!.Pairing is not null), "all three have the pairing");
        var pairing = all[0].ContestState!.Pairing!;
        Assert.NotNull(pairing.OddOneOut);
        int odd = pairing.OddOneOut!.Value;

        // The odd one out's seated plan is person-vs-computer.
        var oddFight = await FightStart(byId[odd]);
        Assert.NotNull(oddFight.Plan.SideA[0].Person);
        Assert.Null(oddFight.Plan.SideB[0].Person);

        // Every player drives its own duel (the pair each other, the odd one a computer) to the end and reports done.
        var plays = new List<(Lobby L, Task<DuelStep.DuelOver> T)>();
        foreach (var l in all)
        {
            var f = l.MyId == odd ? oddFight : await FightStart(l);
            plays.Add((l, Play(f, l.MyId + 1)));
        }
        await Task.WhenAll(plays.Select(p => p.T));
        foreach (var (l, t) in plays) l.RogueDone(await t);

        await Until(() => all.All(l => l.ContestState!.Phase == ContestPhase.Awarding), "all three reach the award");

        // The pair: loser picks winner's Good, winner picks loser's Bad. The odd one out's boon is voted by the other two.
        var pd = pairing.Duels[0];
        int w = all[0].ContestState!.ScoreOf(pd.A).PvPWins >= all[0].ContestState!.ScoreOf(pd.B).PvPWins ? pd.A : pd.B;
        int l2 = w == pd.A ? pd.B : pd.A;
        byId[l2].PickBoon(byId[l2].ContestState!.OffersFor(w)[0].Id);
        byId[w].PickBoon(byId[w].ContestState!.OffersFor(l2)[0].Id);
        foreach (var l in all.Where(x => x.MyId != odd)) l.VoteBoon(odd, l.ContestState!.OffersFor(odd)[0].Id);

        await Until(() => all.All(x => x.ContestState!.Phase == ContestPhase.Running), "the round finished on all three");
        Assert.NotNull(all[0].ContestState!.BoonOf(odd));
        Assert.Equal(ScoreSig(all[0].ContestState!), ScoreSig(all[1].ContestState!));   // CONTROL: all three agree
        Assert.Equal(ScoreSig(all[1].ContestState!), ScoreSig(all[2].ContestState!));
    }

    // ---- the leaver (step 7) ----

    /// <summary>When a guest drops during a competitive run, the host marks them Left and the STABLE field never shrinks, so a pending PvP round still opens (the leaver auto-arrives) rather
    /// than stalling. CONTROL: the roster count is unchanged after the drop, and the host reaches a pairing with only the remaining player's report.</summary>
    [Fact]
    public async Task Leaver_FieldStaysStable_AndTheGateDoesNotStall()
    {
        var all = await StartContest(2024, ("Ben", "ice"));
        var (host, ben) = (all[0], all[1]);
        int before = host.ContestState!.PartyIds.Count;

        host.ReportProgress(0, host.ContestState!.ScoreOf(0), host.ContestState!.RunOf(0));   // the host arrives
        await Until(() => host.ContestState!.Gate is not null, "the gate opened");
        Assert.False(host.ContestState!.GateReady);                 // waiting on Ben

        ben.Dispose();                                              // Ben drops mid-run
        await Until(() => host.ContestState!.IsLeft(ben.MyId), "the host marks Ben left");
        Assert.Equal(before, host.ContestState!.PartyIds.Count);    // CONTROL: the field is NOT shrunk
        // The leaver auto-arrives, so the host's gate completes and the round opens (a pending round does not stall on the dropped player).
        await Until(() => host.ContestState!.Pairing is not null, "the round opens despite the leaver");
    }
}
