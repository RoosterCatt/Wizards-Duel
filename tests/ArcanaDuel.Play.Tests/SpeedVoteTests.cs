using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Item 9a (BD): the speed vote. Speed is OUTSIDE the duel (<see cref="Settings.Speed"/>), so this changes no duel; it is a social vote among the
/// PEOPLE of one duel, judged by the host. A person proposes a speed; every other person must agree within 15 s; one No or the timeout keeps the
/// old speed; computers and watchers never vote. The pure tally is <see cref="SpeedPoll"/>; the rest is a real host + real guests on real sockets.
/// </summary>
public sealed class SpeedVoteTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    // ---- the pure tally ----

    [Fact]
    public void The_proposer_counts_as_agreeing_and_everybody_else_must_say_yes()
    {
        var poll = new SpeedPoll(proposer: 0, PlaySpeed.Fast, new[] { 0, 1, 2 });
        Assert.False(poll.Unanimous);                                  // two others still to agree
        Assert.Equal(SpeedResult.Pending, poll.Reply(0, yes: true));   // the proposer is not a required voter; a stray reply changes nothing
        Assert.Equal(SpeedResult.Pending, poll.Reply(1, yes: true));
        Assert.Equal(SpeedResult.Yes, poll.Reply(2, yes: true));       // the last other person tips it to apply
        Assert.True(poll.Done);
        Assert.Equal(SpeedResult.Pending, poll.Reply(1, yes: false));  // nothing changes once settled
    }

    [Fact]
    public void One_no_settles_it_no_at_once()
    {
        var poll = new SpeedPoll(0, PlaySpeed.Instant, new[] { 0, 1, 2 });
        Assert.Equal(SpeedResult.Yes, new SpeedPoll(0, PlaySpeed.Instant, new[] { 0, 1 }).Reply(1, true));   // sanity: one other, one yes
        Assert.Equal(SpeedResult.No, poll.Reply(1, yes: false));
        Assert.Equal(SpeedResult.Pending, poll.Reply(2, yes: true));   // the other yes no longer matters
    }

    [Fact]
    public void A_proposer_with_nobody_else_applies_at_once_and_a_timeout_otherwise_keeps_the_old_speed()
    {
        Assert.True(new SpeedPoll(0, PlaySpeed.Fast, new[] { 0 }).Unanimous);         // only the proposer is in the duel
        var waiting = new SpeedPoll(0, PlaySpeed.Fast, new[] { 0, 1 });
        Assert.Equal(SpeedResult.No, waiting.Timeout());                               // 15 s with no answer keeps the old speed
        var settled = new SpeedPoll(0, PlaySpeed.Fast, new[] { 0, 1 });
        Assert.Equal(SpeedResult.Yes, settled.Reply(1, yes: true));
        Assert.Equal(SpeedResult.Pending, settled.Timeout());                          // a settled poll's timeout is a no-op
    }

    // ---- real lobbies ----

    private HostLobby Host(DuelFormat format = DuelFormat.PvPAlternating, int size = 2, string name = "Hosty", string? school = "fire")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = format, SideSize = size, PlayerSchool = school }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string? school = "ice")
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(5); }
    }

    private static List<LobbyEvent> Drain(Lobby lobby)
    {
        var list = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) list.Add(e);
        return list;
    }

    private static async Task Started(Lobby lobby) =>
        await Until(() => Drain(lobby).OfType<LobbyEvent.DuelStarted>().Any(), "the duel starts");

    /// <summary>Everybody ready, the duel started; the sessions sit at the first prompt (nobody plays — the vote is apart from the duel).</summary>
    private async Task StartDuel(HostLobby host, int seed, params GuestLobby[] guests)
    {
        foreach (var g in guests) g.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");
        Assert.Null(host.StartDuel(seed));
        await Started(host);
        foreach (var g in guests) await Started(g);
    }

    /// <summary>Drains until this lobby's next <see cref="LobbyEvent.SpeedSettled"/>, returning the speed it applied (null = the old speed stands).</summary>
    private static async Task<PlaySpeed?> Settled(Lobby lobby)
    {
        LobbyEvent.SpeedSettled? got = null;
        await Until(() => (got = Drain(lobby).OfType<LobbyEvent.SpeedSettled>().FirstOrDefault() ?? got) is not null, "the vote settles", 20);
        return got!.Applied;
    }

    [Fact]
    public async Task Everybody_agrees_and_the_speed_changes_for_all()
    {
        var host = Host(DuelFormat.PvPAlternating, 2);
        var (ben, cleo) = (await Guest(host, "Ben"), await Guest(host, "Cleo"));
        cleo.PickPlace(new Seat(0, 1));                                 // Ben vs Hosty+Cleo: all three in one duel, one computer seat on Ben's side
        await Until(() => host.State.At(new Seat(0, 1))?.Name == "Cleo", "Cleo moved");
        await StartDuel(host, 7, ben, cleo);

        host.ProposeSpeed(PlaySpeed.Fast);
        foreach (var g in new[] { ben, cleo })
        {
            LobbyEvent.SpeedProposed? asked = null;
            await Until(() => (asked = Drain(g).OfType<LobbyEvent.SpeedProposed>().FirstOrDefault() ?? asked) is not null, $"{g.Me.Name} is asked");
            Assert.Equal(("Hosty", PlaySpeed.Fast), (asked!.From, asked.Speed));
            g.VoteSpeed(yes: true);
        }
        // The two people agreed; the one computer on Ben's side is not asked and not waited for, yet the vote applies.
        Assert.Equal(PlaySpeed.Fast, await Settled(host));
        Assert.Equal(PlaySpeed.Fast, await Settled(ben));
        Assert.Equal(PlaySpeed.Fast, await Settled(cleo));
    }

    [Fact]
    public async Task One_no_keeps_the_old_speed()
    {
        // The control for the yes-path: the same setup, one vote flipped to No, gives the opposite outcome (null = kept).
        var host = Host(DuelFormat.PvPAlternating, 2);
        var (ben, cleo) = (await Guest(host, "Ben"), await Guest(host, "Cleo"));
        cleo.PickPlace(new Seat(0, 1));
        await Until(() => host.State.At(new Seat(0, 1))?.Name == "Cleo", "Cleo moved");
        await StartDuel(host, 7, ben, cleo);

        host.ProposeSpeed(PlaySpeed.Instant);
        await Until(() => Drain(ben).OfType<LobbyEvent.SpeedProposed>().Any(), "Ben is asked");
        ben.VoteSpeed(yes: true);
        await Until(() => Drain(cleo).OfType<LobbyEvent.SpeedProposed>().Any(), "Cleo is asked");
        cleo.VoteSpeed(yes: false);                                    // one No
        Assert.Null(await Settled(host));
        Assert.Null(await Settled(ben));
        Assert.Null(await Settled(cleo));
    }

    [Fact]
    public async Task Fifteen_seconds_of_silence_keeps_the_old_speed()
    {
        var was = SpeedTable.VoteTime;
        SpeedTable.VoteTime = TimeSpan.FromMilliseconds(400);       // the 15 s, shortened for the test
        try
        {
            var host = Host(DuelFormat.PvPAlternating, 2);
            var ben = await Guest(host, "Ben");
            await StartDuel(host, 5, ben);
            host.ProposeSpeed(PlaySpeed.Fast);
            await Until(() => Drain(ben).OfType<LobbyEvent.SpeedProposed>().Any(), "Ben is asked");
            // Ben never answers: after the timeout both sides hear the old speed stands.
            Assert.Null(await Settled(host));
            Assert.Null(await Settled(ben));
        }
        finally { SpeedTable.VoteTime = was; }
    }

    [Fact]
    public async Task A_watcher_is_not_asked_and_cannot_vote()
    {
        var host = Host(DuelFormat.PvPAlternating, 2);
        var ben = await Guest(host, "Ben");
        await StartDuel(host, 9, ben);
        var dan = await Guest(host, "Dan");                             // Dan is in the lobby, not the duel
        await Until(() => dan.State.Live is { Count: 1 }, "Dan sees the duel to watch");
        dan.Watch(dan.State.Live![0].Id);
        await Until(() => Drain(dan).OfType<LobbyEvent.Watching>().Any(), "Dan watches");

        host.ProposeSpeed(PlaySpeed.Fast);
        await Until(() => Drain(ben).OfType<LobbyEvent.SpeedProposed>().Any(), "Ben the duellist is asked");
        ben.VoteSpeed(yes: true);
        Assert.Equal(PlaySpeed.Fast, await Settled(host));
        dan.ProposeSpeed(PlaySpeed.Instant);                           // a watcher proposing does nothing
        await Task.Delay(100);
        Assert.DoesNotContain(Drain(dan), e => e is LobbyEvent.SpeedProposed);   // and a watcher was never asked
    }

    // ---- the vote at the start (user 2026-12-23) ----

    [Fact]
    public async Task Different_speeds_at_the_start_ask_every_person_and_a_tie_goes_to_the_host()
    {
        var host = Host(DuelFormat.PvPAlternating, 2);                  // with two computers, who are not asked
        var ben = await Guest(host, "Ben");
        await StartDuel(host, 7, ben);
        host.ShowsAt(PlaySpeed.Fast);
        ben.ShowsAt(PlaySpeed.Instant);
        foreach (var l in new Lobby[] { host, ben })
        {
            LobbyEvent.SpeedsDiffer? asked = null;
            await Until(() => (asked = Drain(l).OfType<LobbyEvent.SpeedsDiffer>().FirstOrDefault() ?? asked) is not null, $"{l.Me.Name} is asked");
            Assert.Equal(new[] { ("Hosty", PlaySpeed.Fast), ("Ben", PlaySpeed.Instant) }, asked!.People.Select(p => (p.Name, p.Shows)));
        }
        ben.PickSpeed(PlaySpeed.Normal);
        host.PickSpeed(PlaySpeed.Fast);
        Assert.Equal(PlaySpeed.Fast, await Settled(host));
        Assert.Equal(PlaySpeed.Fast, await Settled(ben));
    }

    [Fact]
    public async Task Nobody_waits_for_the_pick_of_who_goes()
    {
        var host = Host(DuelFormat.PvPAlternating, 2);
        var (ben, cleo) = (await Guest(host, "Ben"), await Guest(host, "Cleo"));
        cleo.PickPlace(new Seat(0, 1));
        await Until(() => host.State.At(new Seat(0, 1))?.Name == "Cleo", "Cleo moved");
        await StartDuel(host, 7, ben, cleo);
        host.ShowsAt(PlaySpeed.Fast);
        ben.ShowsAt(PlaySpeed.Fast);
        cleo.ShowsAt(PlaySpeed.Instant);
        await Until(() => Drain(ben).OfType<LobbyEvent.SpeedsDiffer>().Any(), "Ben is asked");
        ben.PickSpeed(PlaySpeed.Normal);
        host.PickSpeed(PlaySpeed.Normal);
        var clock = Stopwatch.StartNew();
        cleo.Dispose();                                                 // gone without a pick
        Assert.Equal(PlaySpeed.Normal, await Settled(ben));
        Assert.Equal(PlaySpeed.Normal, await Settled(host));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "it did not wait for the 20 seconds");
    }

    [Fact]
    public async Task The_same_speed_at_the_start_asks_nobody()
    {
        var host = Host(DuelFormat.PvPAlternating, 1);
        var ben = await Guest(host, "Ben");
        await StartDuel(host, 7, ben);
        host.ShowsAt(PlaySpeed.Fast);
        ben.ShowsAt(PlaySpeed.Fast);
        await Task.Delay(300);
        Assert.DoesNotContain(Drain(host).Concat(Drain(ben)), e => e is LobbyEvent.SpeedsDiffer or LobbyEvent.SpeedSettled);
    }

    [Fact]
    public void The_messages_travel_as_they_were()
    {
        foreach (NetMessage m in new NetMessage[]
                 {
                     new NetMessage.SpeedWish(3, PlaySpeed.Fast), new NetMessage.SpeedAsked(3, "Ben", PlaySpeed.Instant),
                     new NetMessage.SpeedVote(3, true), new NetMessage.SpeedSettled(3, PlaySpeed.Normal), new NetMessage.SpeedSettled(3, null),
                     new NetMessage.SpeedShown(3, PlaySpeed.Fast), new NetMessage.SpeedPick(3, PlaySpeed.Instant),
                 })
            Assert.Equal(m, NetMessage.Parse(m.ToLine()));
        var differ = new NetMessage.SpeedsDiffer(3, new[] { new SpeedOf("Ben", PlaySpeed.Fast, PlaySpeed.Normal), new SpeedOf("Cleo", PlaySpeed.Instant, null) }, 17);
        Assert.Equal(differ.People, Assert.IsType<NetMessage.SpeedsDiffer>(NetMessage.Parse(differ.ToLine())).People);
    }
}
