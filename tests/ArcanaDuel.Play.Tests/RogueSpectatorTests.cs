using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.6, user 2026-12-21: "they can just spectate"] A competitive run over real loopback sockets when some of the wizards have ended their run or are gone: the PvP rounds are fought by the others alone.</summary>
[Collection(Alone.Name)]
public sealed class RogueSpectatorTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly (string Name, string School)[] People = { ("Hosty", "fire"), ("Ben", "ice"), ("Cara", "life"), ("Dee", "storm"), ("Eli", "myth") };
    private static readonly PlayerScore Some = new(Fights: 4);
    private readonly List<IDisposable> _open = new();
    private readonly Dictionary<Lobby, List<LobbyEvent>> _seen = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private static async Task Until(Func<bool> done, string what, double seconds = 60)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(3); }
    }

    private IReadOnlyList<T> Events<T>(Lobby lobby)
    {
        if (!_seen.TryGetValue(lobby, out var l)) _seen[lobby] = l = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) l.Add(e);
        return l.OfType<T>().ToArray();
    }

    private async Task<Lobby[]> Start(int players, int seed = 4242)
    {
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        var all = new List<Lobby> { host! };
        foreach (var (name, school) in People.Take(players).Skip(1))
        {
            var (guest, no) = await GuestLobby.Join(Pack, $"127.0.0.1:{host!.Port}", name, school);
            Assert.True(guest is not null, no);
            _open.Add(guest!);
            all.Add(guest!);
        }
        host!.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Competitive);
        await Until(() => all.All(l => l.State.Roguelike == RoguelikeMode.Competitive), "everybody sees the page");
        Assert.Null(host.StartRoguelike(null, seed: seed));
        await Until(() => all.All(l => l.ContestState is not null), "every computer has the contest");
        return all.ToArray();
    }

    private static void Report(Lobby l, int round, PlayerScore? score = null, bool over = false) =>
        l.ReportProgress(round, score ?? l.ContestState!.ScoreOf(l.MyId), l.ContestState!.RunOf(l.MyId), over);

    private static string Sig(RunPvPPairing? p) => p is null ? "none" : string.Join(" ", p.Duels.Select(d => $"{Math.Min(d.A, d.B)}-{Math.Max(d.A, d.B)}").Order()) + $" odd {p.OddOneOut}";
    private static string Board(Lobby l) => string.Join("|", l.ContestState!.PartyIds.Select(id => $"{id}:{l.ContestState.ScoreOf(id).Total},{l.ContestState.ScoreOf(id).PvPWins},{l.ContestState.BoonOf(id)?.Id}"));

    /// <summary>Everybody of <paramref name="playing"/> arrives, fights (the tests' own means: ended at once) and gives the boons they owe. The others do nothing at all.</summary>
    private async Task<RunPvPPairing> Round(Lobby[] all, Lobby[] playing, int round)
    {
        int had = playing.Length == 0 ? 0 : Events<LobbyEvent.RogueFightStarting>(playing[0]).Count;
        foreach (var l in playing) Report(l, round);
        await Until(() => all.All(l => l.ContestState!.Phase == ContestPhase.Dueling && l.ContestState.Round == round), $"round {round} opens on every computer");
        var pairing = all[0].ContestState!.Pairing!;
        Assert.Single(all.Select(l => Sig(l.ContestState!.Pairing)).Distinct());
        foreach (var l in playing)
        {
            await Until(() => Events<LobbyEvent.RogueFightStarting>(l).Count > had, $"{l.Me.Name} fights");
            Events<LobbyEvent.RogueFightStarting>(l)[^1].Session.Dispose();
        }
        foreach (var l in playing) l.RogueDone(new DuelStep.DuelOver(0, 1, false) { Before = null!, After = null! });
        await Until(() => all.All(l => l.ContestState!.Phase != ContestPhase.Dueling), "the duels are over");
        await Until(() =>
        {
            foreach (var l in playing)
                foreach (var d in l.ContestState!.ViewFor(l.MyId).Decisions.Where(d => !d.Made))
                    if (d.Voting) l.VoteBoon(d.Recipient, d.Offers[0].Id); else l.PickBoon(d.Offers[0].Id);
            return all.All(l => l.ContestState!.Phase == ContestPhase.Running);
        }, "the boons are given");
        Assert.Single(all.Select(Board).Distinct());
        return pairing;
    }

    /// <summary>3, 4 and 5 players with one, two and all but one ended: only the others are paired, on every computer the same; the ended ones fight nothing, get nothing and owe nothing; nobody waits for them; and the
    /// standings come when the last one is done.</summary>
    [Theory]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 1)]
    [InlineData(4, 2)]
    [InlineData(4, 3)]
    [InlineData(5, 2)]
    public async Task Whose_run_has_ended_is_out_of_the_later_rounds(int players, int ended)
    {
        var all = await Start(players);
        var done = all.Skip(1).Take(ended).ToArray();
        var playing = all.Except(done).ToArray();
        foreach (var l in done) Report(l, -1, Some, over: true);
        await Until(() => all.All(l => done.All(d => l.ContestState!.ScoreOf(d.MyId).Total == 4)), "the ends are known everywhere");

        for (int round = 0; round < 2; round++)
        {
            var pairing = await Round(all, playing, round);
            Assert.Equal(playing.Select(l => l.MyId), pairing.Duels.SelectMany(d => new[] { d.A, d.B }).Concat(pairing.OddOneOut is { } o ? new[] { o } : Array.Empty<int>()).Order());
            Assert.Equal(playing.Length % 2 == 1, pairing.OddOneOut is not null);
        }
        foreach (var l in done)
        {
            Assert.Empty(Events<LobbyEvent.RogueFightStarting>(l));
            Assert.All(Events<LobbyEvent.RogueBoonOffer>(l), b => Assert.Empty(b.View.Decisions));
            Assert.Equal((4, 0, (Boon?)null), (all[0].ContestState!.ScoreOf(l.MyId).Total, all[0].ContestState!.ScoreOf(l.MyId).PvPWins, all[0].ContestState!.BoonOf(l.MyId)));
        }
        foreach (var l in playing) Report(l, -1, over: true);
        await Until(() => all.All(l => Events<LobbyEvent.RogueRunOver>(l).Count == 1), "the standings");
        Assert.Single(all.Select(l => string.Join(",", l.ContestState!.Standings().Select(s => (s.Id, s.Score.Total)))).Distinct());
    }

    /// <summary>A player whose line is lost is out of the later rounds too, with their score and last run kept on every computer; and the standings come without them.</summary>
    [Fact]
    public async Task Somebody_who_is_gone_is_out_of_the_later_rounds_and_keeps_their_score()
    {
        var all = await Start(4);
        var cara = all[2];
        int id = cara.MyId;
        var run = cara.ContestState!.RunOf(id) with { Gold = 777 };
        cara.ReportProgress(-1, Some, run);
        await Until(() => all.All(l => l.ContestState!.RunOf(id).Gold == 777), "the last report is everywhere");
        cara.Dispose();
        var rest = all.Where(l => l != cara).ToArray();
        await Until(() => rest.All(l => l.ContestState!.IsLeft(id)), "everybody knows");
        for (int round = 0; round < 2; round++)
        {
            var pairing = await Round(rest, rest, round);
            Assert.False(pairing.OddOneOut == id || pairing.OpponentOf(id) is not null);
        }
        Assert.All(rest, l => Assert.Equal((4, 777, 0), (l.ContestState!.ScoreOf(id).Total, l.ContestState!.RunOf(id).Gold, l.ContestState!.ScoreOf(id).PvPWins)));
        foreach (var l in rest) Report(l, -1, over: true);
        await Until(() => rest.All(l => l.ContestState!.Phase == ContestPhase.Over), "the standings do not wait for them");
        Assert.Contains(id, rest[0].ContestState!.Standings().Select(s => s.Id));
    }

    /// <summary>The one still playing comes to a round alone while another leaves at the gate: it opens for them against a computer.</summary>
    [Fact]
    public async Task The_last_one_playing_meets_a_computer_and_waits_for_nobody()
    {
        var all = await Start(3);
        Report(all[1], -1, Some, over: true);
        Report(all[0], 0);
        await Until(() => all[0].ContestState!.Gate is not null, "the host waits at the gate");
        Assert.Null(all[0].ContestState!.Pairing);                                      // CONTROL: Cara is still expected
        all[2].Dispose();
        await Until(() => Events<LobbyEvent.RogueFightStarting>(all[0]).Count == 1, "the round opens");
        Assert.Equal(" odd 0", Sig(all[1].ContestState!.Pairing));
        Events<LobbyEvent.RogueFightStarting>(all[0])[^1].Session.Dispose();
        all[0].RogueDone(new DuelStep.DuelOver(0, 1, false) { Before = null!, After = null! });
        await Until(() => all.Take(2).All(l => l.ContestState!.Phase == ContestPhase.Running && l.ContestState.ScoreOf(0).PvPWins == 1), "the round is over without a vote");
        Assert.NotNull(all[1].ContestState!.BoonOf(0));                                 // nobody votes: the seed picked it, the same everywhere
        Assert.Equal(Board(all[0]), Board(all[1]));
    }

    /// <summary>Two spectators, a guest and the host, watch the live duel of the two still playing to its end; one stops and watches again. The duel, its result and the round are the same for everybody.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_spectator_watches_the_live_duel_and_comes_back(bool hostWatches)
    {
        var all = await Start(3);
        var watcher = hostWatches ? all[0] : all[1];
        var playing = all.Where(l => l != watcher).ToArray();
        Report(watcher, -1, Some, over: true);
        await Until(() => all.All(l => l.ContestState!.ScoreOf(watcher.MyId).Total == 4), "the end is known");
        foreach (var l in playing) Report(l, 0);
        foreach (var l in playing) await Until(() => Events<LobbyEvent.RogueFightStarting>(l).Count == 1, "the fight starts");
        await Until(() => watcher.State.Live is { Count: 1 }, "the duel is on the list");
        int duel = watcher.State.Live![0].Id;

        watcher.Watch(duel);
        await Until(() => Events<LobbyEvent.Watching>(watcher).Count == 1, "watching");
        watcher.StopWatching();
        watcher.Watch(duel);
        await Until(() => Events<LobbyEvent.Watching>(watcher).Count == 2, "watching again");
        var seen = Events<LobbyEvent.Watching>(watcher)[^1].Session;
        DuelStep.DuelOver? end = null;
        var look = Task.Run(async () => { while (end is null) { if (seen.TryTake() is { } step) { seen.Finished(step); end = step as DuelStep.DuelOver; } else await Task.Delay(2); } });
        var ends = await Task.WhenAll(playing.Select((l, i) => Task.Factory.StartNew(
            () => new AutoPlayer(Events<LobbyEvent.RogueFightStarting>(l)[^1].Session, AutoPlayer.Policy.Random, i + 1).Run(TimeSpan.FromSeconds(60)), TaskCreationOptions.LongRunning)));
        await Task.WhenAny(look, Task.Delay(20000));
        Assert.True(end is { Counts: true }, "the spectator saw the end");
        Assert.Equal(ends[0].Rounds, end!.Rounds);
        watcher.StopWatching();
        foreach (var (l, over) in playing.Zip(ends)) l.RogueDone(over);
        await Until(() => all.All(l => l.ContestState!.Phase == ContestPhase.Awarding), "the round goes on");
        Assert.Empty(watcher.ContestState!.ViewFor(watcher.MyId).Decisions);
        Assert.Single(all.Select(Board).Distinct());
    }
}
