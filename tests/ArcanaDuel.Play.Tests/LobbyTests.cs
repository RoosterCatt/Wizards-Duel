using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>Real lobbies on real sockets, all on this computer: joining, picking, whole duels, leaving, and people who send nonsense.</summary>
public sealed class LobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(40);
    private readonly List<IDisposable> _open = new();

    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host(DuelFormat format = DuelFormat.PvPAlternating, int size = 1, bool easy = false, string name = "Hosty", string? school = "fire")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = format, SideSize = size, Difficulty = easy ? Difficulty.Easy : Difficulty.Medium, PlayerSchool = school }, out string? why, port: 0);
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

    private static async Task<string?> Refused(HostLobby host, string name)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, null);
        Assert.Null(lobby);
        return why;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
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

    private static async Task<LobbyEvent.DuelStarted> Started(Lobby lobby)
    {
        LobbyEvent.DuelStarted? found = null;
        await Until(() => (found = Drain(lobby).OfType<LobbyEvent.DuelStarted>().FirstOrDefault() ?? found) is not null, "the duel starts");
        return found!;
    }

    private static async Task Begin(HostLobby host, int seed, params GuestLobby[] guests)
    {
        // A guest is ready only once their own computer knows that the last duel is over.
        await Until(() => guests.All(g => !g.Me.InDuel), "the guests are back");
        foreach (var g in guests) g.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");
        Assert.Null(host.StartDuel(seed));
    }

    private static Task<List<DuelStep>> Play(LobbyEvent.DuelStarted duel, int seed, AutoPlayer.Policy policy = AutoPlayer.Policy.Random, Action<DuelStep>? onStep = null) =>
        Task.Factory.StartNew(() =>
        {
            var steps = new List<DuelStep>();
            new AutoPlayer(duel.Session, policy, seed).Run(Long, s => { steps.Add(s); onStep?.Invoke(s); });
            return steps;
        }, TaskCreationOptions.LongRunning);

    private static DuelStep.DuelOver Over(List<DuelStep> steps) => Assert.IsType<DuelStep.DuelOver>(steps[^1]);

    // ---- joining ----

    [Fact]
    public async Task A_guest_joins_on_the_other_side_and_both_see_the_same_lobby()
    {
        var host = Host(size: 2);
        var guest = await Guest(host, "Ben", "storm");
        await Until(() => host.State.People.Count == 2, "Ben is there");
        Assert.Contains(Drain(host), e => e is LobbyEvent.News { Text: "Ben joined." });
        var ben = host.State.People[1];
        Assert.Equal(("Ben", "storm", new Seat(1, 0), false, false), (ben.Name, ben.School, ben.Place, ben.Ready, ben.IsHost));
        Assert.Equal(host.State.People, guest.State.People);
        Assert.True(host.IsHost);
        Assert.False(guest.IsHost);
        Assert.Equal("Ben", guest.Me.Name);
    }

    [Fact]
    public async Task The_same_username_in_any_case_is_refused_and_extra_people_sit_out()
    {
        var host = Host(size: 1, name: "RoosterCat");
        Assert.Contains("already in this lobby", await Refused(host, "roostercat"));
        await Guest(host, "Ben");
        Assert.Contains("already in this lobby", await Refused(host, "BEN"));
        host.GoTo(LobbyStep.Duel);                     // 0.8.4.2 (D1): on the mode selection page a full lobby widens; on a sub-page the two seats stay two
        // E6a (0.8.4.3): past the two seats a person still joins a plain lobby, but sits out with NoSeat rather than being refused.
        await Guest(host, "Third");
        var s = host.State;
        Assert.Equal(3, s.People.Count);
        Assert.Equal(1, s.SideSize);                                                   // the sub-page did not widen
        Assert.Equal(LobbyState.NoSeat, s.People.Single(p => p.Name == "Third").Place); // the third sits out
    }

    [Fact]
    public async Task Nobody_there_or_a_wrong_address_gives_a_plain_reason()
    {
        int free;
        using (var probe = new TcpListenerScope()) free = probe.Port;
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{free}", "Ben", null, patience: TimeSpan.FromSeconds(4));
        Assert.Null(lobby);
        Assert.Contains("Nobody answers", why);
        Assert.Contains("Hamachi", why);
        foreach (string bad in new[] { "", "  ", "a b", "1.2.3.4:x", "1.2.3.4:99999", "::1" })
            Assert.True(GuestLobby.ParseAddress(bad, out string? reason) is null && reason is not null, bad);
        Assert.Equal(("25.1.2.3", Lobby.DefaultPort), GuestLobby.ParseAddress(" 25.1.2.3 ", out _));
        Assert.Equal(("my-pc", 5000), GuestLobby.ParseAddress("my-pc:5000", out _));
    }

    private sealed class TcpListenerScope : IDisposable
    {
        private readonly TcpListener _l = new(IPAddress.Loopback, 0);
        public TcpListenerScope() { _l.ExclusiveAddressUse = true; _l.Start(); }
        public int Port => ((IPEndPoint)_l.LocalEndpoint).Port;
        public void Dispose() => _l.Stop();
    }

    [Fact]
    public void A_port_in_use_gives_a_plain_reason()
    {
        using var taken = new TcpListenerScope();
        Assert.Null(HostLobby.Open(Pack, "Other", new DuelChoices(), out string? why, taken.Port));
        Assert.Contains("in use", why);
    }

    /// <summary>[2026-12-22] Pictures are taken of a lobby on the game's own port. Windows asked about the firewall for each new test program, because that lobby listened to the whole network.</summary>
    [Fact]
    public void A_lobby_only_for_this_computer_listens_only_here_on_any_port()
    {
        int port;
        using (var free = new TcpListenerScope()) port = free.Port;
        using var host = HostLobby.Open(Pack, "Hosty", new DuelChoices(), out string? why, port, onlyHere: true);
        Assert.True(host is not null, why);
        var heard = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(l => l.Port == port).ToArray();
        Assert.Equal(new[] { new IPEndPoint(IPAddress.Loopback, port) }, heard);
    }

    // ---- in the lobby ----

    [Fact]
    public async Task Places_schools_and_ready()
    {
        var host = Host(size: 2);
        var ben = await Guest(host, "Ben");
        Assert.Equal("Ben is not ready yet.", host.StartDuel());
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "Ben is ready");

        ben.PickPlace(new Seat(0, 0));                        // the host sits there: nothing happens
        await Task.Delay(50);
        Assert.Equal(new Seat(1, 0), host.State.People[1].Place);
        Assert.True(host.State.People[1].Ready);

        ben.PickPlace(new Seat(0, 1));                        // beside the host; that takes ready away
        await Until(() => host.State.People[1].Place == new Seat(0, 1), "Ben moved");
        Assert.False(host.State.People[1].Ready);
        ben.PickSchool("life");
        await Until(() => host.State.People[1].School == "life", "Ben is Life");
        ben.PickSchool("nonsense");
        ben.PickSchool(null);
        await Until(() => host.State.People[1].School is null, "Ben is random");

        ben.SetReady(true);
        await Until(() => host.State.People[1].Ready, "Ben is ready");
        host.SetRules(DuelFormat.PvE, 1, Difficulty.Easy);               // one a side: Ben has to go to the other one, and to say ready again
        await Until(() => ben.State is { SideSize: 1, Difficulty: Difficulty.Easy, Format: DuelFormat.PvE }, "Ben sees the rules");
        Assert.Equal((new Seat(1, 0), false), (ben.Me.Place, ben.Me.Ready));
        Assert.Equal("Nobody has joined yet.", Host().StartDuel());
    }

    [Fact]
    public async Task The_host_picks_the_level_and_everybody_duels_at_it()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        Assert.Equal(WizardLevels.Default, ben.State.Level);
        ben.SetReady(true);
        await Until(() => host.State.People[1].Ready, "Ben is ready");
        host.SetRules(DuelFormat.PvPAlternating, 1, Difficulty.Medium, 120);
        await Until(() => ben.State.Level == 120 && !ben.Me.Ready, "Ben sees the level and has to say ready again");
        host.SetRules(DuelFormat.PvPAlternating, 1, Difficulty.Easy);                // the other rules leave the level as it is
        await Until(() => ben.State.Difficulty == Difficulty.Easy, "Ben sees the rules");
        Assert.Equal(120, ben.State.Level);

        ben.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "ready");
        Assert.Null(host.StartDuel(5));
        foreach (Lobby lobby in new Lobby[] { host, ben })
        {
            LobbyEvent.DuelStarted? started = null;
            await Until(() => (started = lobby.TryTake() as LobbyEvent.DuelStarted ?? started) is not null, "the duel started");
            Assert.Equal(120, started!.Plan.Level);
            await Until(() => started.Session.View is not null, "the first view");
            Assert.All(started.Session.View!.Wizards, w => Assert.Equal((120, WizardLevels.Health(w.SchoolId, 120)), (w.Level, w.MaxHealth)));
        }
    }

    [Fact]
    public void The_plan_of_a_lobby()
    {
        LobbyPerson P(int id, int team, int pos) => new(id, $"P{id}", "fire", new Seat(team, pos), true, false);
        var apart = new LobbyState(DuelFormat.PvE, 2, Difficulty: Difficulty.Easy, new[] { P(0, 0, 0), P(1, 1, 1) }).Plan(7);
        Assert.Equal(new[] { new SeatPlan("fire", "P0"), new SeatPlan(null, null, Difficulty.Easy) }, apart.SideA);
        Assert.Equal(new[] { new SeatPlan(null, null, Difficulty.Easy), new SeatPlan("fire", "P1") }, apart.SideB);
        var together = new LobbyState(DuelFormat.PvE, 3, Difficulty: Difficulty.Easy, new[] { P(0, 0, 0), P(1, 0, 1) }).Plan(7);
        Assert.Equal(Difficulty.Medium, together.SideA[2].Difficulty);                 // your own side plays well
        Assert.All(together.SideB, s => Assert.Equal(Difficulty.Easy, s.Difficulty));
        Assert.Equal(7, together.Seed);
    }

    // ---- duels ----

    private static string Totals(DuelStep step, int ownTeam) => string.Join(' ', step.After.Wizards
        .Select(w => (Team: ownTeam == 0 ? w.Seat.Team : 1 - w.Seat.Team, w)).OrderBy(p => p.Team).ThenBy(p => p.w.Seat.Position)
        .Select(p => $"{p.Team}.{p.w.Seat.Position}:{p.w.Name}:{p.w.Health}"));

    [Theory]
    [InlineData(DuelFormat.PvPAlternating, 1)]
    [InlineData(DuelFormat.PvE, 2)]
    [InlineData(DuelFormat.PvPAlternating, 4)]
    public async Task Two_people_play_several_duels_in_one_lobby_and_agree_on_everything(DuelFormat format, int size)
    {
        var host = Host(format, size);
        var ben = await Guest(host, "Ben");
        for (int duel = 1; duel <= 5; duel++)
        {
            await Begin(host, duel * 17, ben);
            var (a, b) = (await Started(host), await Started(ben));
            Assert.True(host.State.People.All(p => p.InDuel));
            Assert.Equal("Hosty", a.Session.View.Player.Name);
            Assert.Equal("Ben", b.Session.View.Player.Name);
            var (seenA, seenB) = (Play(a, duel), Play(b, duel + 100));
            await Task.WhenAll(seenA, seenB);
            string[] Of(List<DuelStep> steps, int team) => steps.Where(s => s is not DuelStep.ChoosePrompt).Select(s => s.GetType().Name + " " + Totals(s, team)).ToArray();
            Assert.Equal(PickOrder.Agreed(Of(await seenA, a.Own.Team)), PickOrder.Agreed(Of(await seenB, b.Own.Team)));
            Assert.Equal(DuelEnding.Fought, Over(await seenA).Ending);

            host.DuelDone();
            Assert.Contains("still in the last duel", host.StartDuel());
            ben.DuelDone();
            await Until(() => host.State.People.All(p => !p.InDuel), "both are back");
        }
    }

    /// <summary>Finishes every step of a duel as a screen would, and chooses nothing, until told to stop.</summary>
    private static Task Pump(DuelSession session, CancellationToken stop) =>
        Task.Factory.StartNew(() =>
        {
            while (!stop.IsCancellationRequested)
                if (session.TryTake() is { } s) session.Finished(s); else Thread.Sleep(1);
        }, TaskCreationOptions.LongRunning);

    [Fact]
    public async Task The_host_does_not_lock_up_when_its_own_pick_and_a_guests_pick_cross()
    {
        // C5 hang #2 (2026-12-07). The engine of the host's own duel holds that duel's lock and hands the host's pick to the lobby, which wants
        // the lobby's lock; a guest's line holds the lobby's lock and hands the guest's pick to the host's duel, which wants the duel's lock.
        // Before the fix both waited for ever. The seams put the two exactly there: the guest's line waits inside the lobby's lock (two seconds
        // at most) until the host's engine is handing its own pick out.
        var host = Host(DuelFormat.PvE, 1);
        var ben = await Guest(host, "Ben");
        await Begin(host, 9, ben);
        var (a, b) = (await Started(host), await Started(ben));
        using var stop = new CancellationTokenSource();
        var pumps = new[] { Pump(a.Session, stop.Token), Pump(b.Session, stop.Token) };
        await Until(() => a.Session.IsChoosing && b.Session.IsChoosing, "both choose");

        using var guestInLock = new ManualResetEventSlim();
        using var hostSending = new ManualResetEventSlim();
        host.HostSends = () => hostSending.Set();
        host.JudgingGuest = () => { host.JudgingGuest = null; guestInLock.Set(); hostSending.Wait(TimeSpan.FromSeconds(2)); };
        Assert.True(b.Session.Pass().Accepted);
        Assert.True(guestInLock.Wait(TimeSpan.FromSeconds(10)), "Ben's pick did not reach the judge");
        var hostPick = Task.Run(() => a.Session.Pass());
        if (await Task.WhenAny(hostPick, Task.Delay(TimeSpan.FromSeconds(10))) != hostPick)
        {
            _open.Remove(host);         // locked up: disposing it would wait for ever too
            stop.Cancel();
            Assert.Fail("The host locked up: its own pick and Ben's crossed in the lobby.");
        }
        Assert.True((await hostPick).Accepted);
        await Until(() => a.Session.View.Round >= 2 && b.Session.View.Round >= 2, "the round was played on both computers");
        stop.Cancel();
        await Task.WhenAll(pumps);
    }

    [Fact]
    public async Task After_a_take_back_the_host_answers_and_a_discard_goes_on_for_the_host_and_a_guest()
    {
        // Checked after C5: after a take-back a command waits for the host's answer (TakeBackTaken over the line for a guest, at once for the
        // host itself). If the answer did not arrive, the discard below would wait for ever.
        var host = Host(DuelFormat.PvE, 2);
        var ben = await Guest(host, "Ben");
        ben.PickPlace(new Seat(0, 1));                                    // beside the host: one side, so neither pick locks it alone
        await Until(() => host.State.People.Any(p => p.Name == "Ben" && p.Place == new Seat(0, 1)), "Ben stands with the host");
        await Begin(host, 4, ben);
        var (a, b) = (await Started(host), await Started(ben));
        using var stop = new CancellationTokenSource();
        var pumps = new[] { Pump(a.Session, stop.Token), Pump(b.Session, stop.Token) };
        await Until(() => a.Session.IsChoosing && b.Session.IsChoosing, "both choose");

        foreach (var s in new[] { b.Session, a.Session })
        {
            Assert.True(s.Pass().Accepted);                               // held
            Assert.True(s.TakeBack().Accepted);
            var discard = Task.Run(() => s.Discard(s.View.Hand[0].Id));
            Assert.True(await Task.WhenAny(discard, Task.Delay(TimeSpan.FromSeconds(10))) == discard, "the discard waited for an answer that never came");
            Assert.True((await discard).Accepted);
        }
        Assert.True(b.Session.Pass().Accepted);
        Assert.True(a.Session.Pass().Accepted);                           // the side is complete: the host locks it
        await Until(() => a.Session.View.Round >= 2 && b.Session.View.Round >= 2, "the round was played on both computers");
        stop.Cancel();
        await Task.WhenAll(pumps);
    }

    /// <summary>Shows a watched duel to its end, as a screen would.</summary>
    private static Task<List<DuelStep>> SeeAll(DuelSession session) =>
        Task.Factory.StartNew(() =>
        {
            var steps = new List<DuelStep>();
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < Long)
            {
                if (session.TryTake() is not { } s) { Thread.Sleep(1); continue; }
                Assert.IsNotType<DuelStep.ChoosePrompt>(s);       // nobody here chooses
                steps.Add(s);
                session.Finished(s);
                if (s is DuelStep.DuelOver) break;
            }
            return steps;
        }, TaskCreationOptions.LongRunning);

    [Fact]
    public async Task Somebody_who_joins_later_watches_the_duel_and_sees_it_as_it_went()
    {
        // User, 2026-12-05, item 12. Cleo comes when the duel of Hosty and Ben is going on, gets everything so far and the rest as it comes.
        var host = Host(DuelFormat.PvPAlternating, 2);
        var ben = await Guest(host, "Ben");
        await Begin(host, 23, ben);
        var (a, b) = (await Started(host), await Started(ben));
        var seenA = Play(a, 1);
        var seenB = Play(b, 2);
        var cleo = await Guest(host, "Cleo");
        await Until(() => cleo.State.Live is { Count: 1 }, "Cleo sees the duel to watch");
        Assert.Matches("^Hosty and .+ against Ben and .+$", cleo.State.Live![0].Title);
        cleo.Watch(cleo.State.Live[0].Id);
        LobbyEvent.Watching? watching = null;
        await Until(() => (watching = Drain(cleo).OfType<LobbyEvent.Watching>().FirstOrDefault() ?? watching) is not null, "Cleo watches");
        Assert.True(watching!.Session.IsWatching);
        Assert.Empty(watching.Session.View.Hand);
        var seenC = SeeAll(watching.Session);
        await Task.WhenAll(seenA, seenB, seenC);
        Assert.Equal(Totals(Over(await seenA), 0), Totals(Over(await seenC), 0));
        Assert.Equal(Over(await seenA).Winner, Over(await seenC).Winner);
        cleo.StopWatching();
        host.DuelDone();
        ben.DuelDone();
        await Until(() => cleo.State.Live is not { Count: > 0 }, "the duel is no more to watch");
    }

    [Fact]
    public async Task A_duel_with_others_plays_back_as_each_of_them_saw_it()
    {
        // User, 2026-12-05: replays. Every computer has every choice, so each of them can save the duel and see it again.
        var host = Host(DuelFormat.PvPAlternating, 2);
        var ben = await Guest(host, "Ben");
        await Begin(host, 61, ben);
        var (a, b) = (await Started(host), await Started(ben));
        var (playA, playB) = (Play(a, 1, AutoPlayer.Policy.Sensible), Play(b, 2, AutoPlayer.Policy.Sensible));
        var (seenA, seenB) = (await playA, await playB);
        foreach (var (duel, seen) in new[] { (a, seenA), (b, seenB) })
        {
            var replay = duel.Session.Record("Hosty against Ben", "0.8.3");
            Assert.Equal(duel.Own, replay.ViewFrom);
            using var again = replay.Play(Pack);
            var shown = await SeeAll(again);
            Assert.Equal(Totals(Over(seen), 0), Totals(Over(shown), 0));
            Assert.Equal(Over(seen).Winner, Over(shown).Winner);
        }
    }

    // ---- chat (user, 2026-12-05) ----

    private static string Heard(Lobby lobby) => string.Join(" | ", lobby.Chat.Select(l => l.Channel == ChatChannel.Lobby ? $"{l.From}: {l.Text}" : $"[{l.Team}] {l.From}: {l.Text}"));

    /// <summary>Waits for a lobby line that comes after everything said before it, so what has not come by then never comes.</summary>
    private static async Task Mark(Lobby speaker, string mark, params Lobby[] all)
    {
        speaker.Say(ChatChannel.Lobby, mark);
        foreach (var l in all) await Until(() => l.Chat.Any(c => c.Text == mark), $"{mark} reaches everybody");
    }

    [Fact]
    public async Task Team_chat_is_read_by_the_side_and_by_watchers_but_never_by_the_other_side()
    {
        var host = Host(DuelFormat.PvPAlternating, 2);
        var (ben, cleo) = (await Guest(host, "Ben"), await Guest(host, "Cleo"));
        cleo.PickPlace(new Seat(0, 1));                                   // with Hosty
        await Until(() => host.State.People.Any(p => p.Name == "Cleo" && p.Place == new Seat(0, 1)), "Cleo stands with Hosty");
        ben.Say(ChatChannel.Lobby, "  hello\tall  ");
        await Until(() => cleo.Chat.Count == 1 && host.Chat.Count == 1 && ben.Chat.Count == 1, "everybody reads the lobby");
        Assert.Equal("Ben: hello all", Heard(cleo));
        ben.Say(ChatChannel.Team, "no duel yet");                         // no team without a duel
        Assert.False(ben.CanTeamChat);

        await Begin(host, 41, ben, cleo);
        var (a, b, c) = (await Started(host), await Started(ben), await Started(cleo));
        Assert.True(cleo.CanTeamChat);
        Assert.Equal(cleo.ChatDuel, host.ChatDuel);
        cleo.Say(ChatChannel.Team, "I heal you");
        ben.Say(ChatChannel.Team, "they heal");
        await Until(() => host.Chat.Any(l => l.Text == "I heal you"), "Cleo's line is at the host");
        host.Say(ChatChannel.Team, "thanks");
        await Until(() => ben.Chat.Any(l => l.Text == "they heal"), "Ben's line is back at Ben");
        await Mark(host, "one", host, ben, cleo);
        Assert.Equal("Ben: hello all | [0] Cleo: I heal you | [0] Hosty: thanks | Hosty: one", Heard(cleo));
        Assert.Equal("Ben: hello all | [1] Ben: they heal | Hosty: one", Heard(ben));

        // Dan comes later and watches: he reads both sides from now on and writes only in the lobby.
        var dan = await Guest(host, "Dan");
        await Until(() => dan.State.Live is { Count: 1 }, "Dan sees the duel");
        dan.Watch(dan.State.Live![0].Id);
        await Until(() => Drain(dan).OfType<LobbyEvent.Watching>().Any(), "Dan watches");
        Assert.False(dan.CanTeamChat);
        ben.Say(ChatChannel.Team, "fire next");
        cleo.Say(ChatChannel.Team, "shield up");
        await Until(() => dan.Chat.Count == 2, "Dan reads both sides");
        Assert.Equal(new[] { "[0] Cleo: shield up", "[1] Ben: fire next" }, Heard(dan).Split(" | ").Order());
        dan.Say(ChatChannel.Team, "psst");                                // after it on the same line: what Dan writes later comes later
        await Mark(dan, "two", host, ben, cleo, dan);
        Assert.DoesNotContain(host.Chat.Concat(ben.Chat).Concat(cleo.Chat), l => l.Text == "psst");

        // Ben flees, comes back and watches his own duel: still never the other side's team chat.
        b.Session.Flee();
        await Until(() => !b.Session.IsRunning, "Ben is out");
        ben.DuelDone();
        await Until(() => !host.State.People.First(p => p.Name == "Ben").InDuel, "Ben is back");
        ben.Watch(ben.State.Live![0].Id);
        await Until(() => Drain(ben).OfType<LobbyEvent.Watching>().Any(), "Ben watches");
        cleo.Say(ChatChannel.Team, "he ran");
        await Mark(cleo, "three", ben, dan);
        Assert.DoesNotContain(ben.Chat, l => l.Text == "he ran");
        Assert.Contains(dan.Chat, l => l.Text == "he ran");
        _ = (a, c);
    }

    [Fact]
    public async Task Chat_lines_are_cleaned_and_a_flood_is_cut()
    {
        Assert.Null(Lobby.CleanChat(" \r\n\t "));
        Assert.Equal("a b", Lobby.CleanChat("a\r\n  b"));
        Assert.Equal(Lobby.ChatLength, Lobby.CleanChat(new string('x', 500))!.Length);
        Assert.Equal(Lobby.ChatLength - 1, Lobby.CleanChat(new string('x', Lobby.ChatLength - 1) + "\U0001F600")!.Length);     // a pair is not cut in two
        var host = Host();
        var ben = await Guest(host, "Ben");
        for (int i = 0; i < 20; i++) ben.Say(ChatChannel.Lobby, $"spam {i}");
        await Until(() => host.Chat.Count >= HostLobby.SayLimit, "the first lines come");
        await Task.Delay(300);
        Assert.Equal(HostLobby.SayLimit, host.Chat.Count);
        Assert.Equal(HostLobby.SayLimit, ben.Chat.Count);
    }

    [Fact]
    public void A_chat_line_travels_as_it_was()
    {
        var line = new ChatLine(ChatChannel.Team, "Ben", "hi there", 3, 1);
        var back = Assert.IsType<NetMessage.Said>(NetMessage.Parse(new NetMessage.Said(line).ToLine()));
        Assert.Equal(line, back.Line);
        Assert.Equal(new NetMessage.Say(ChatChannel.Lobby, "yo"), NetMessage.Parse(new NetMessage.Say(ChatChannel.Lobby, "yo").ToLine()));
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(11, 2)]
    public async Task Watching_a_duel_of_computers_shows_the_duel_the_tournament_fought(int seed, int side)
    {
        // User, 2026-12-05, item 12: a match of computers in a tournament is fought at once; whoever watches it must see that same duel.
        var plan = DuelSetup.PlanFor(SampleContent.StarterPack, new DuelChoices { Seed = seed, SideSize = side });
        plan = plan with { SideA = plan.SideA.Select(s => s with { Person = null }).ToArray() };        // the player's place too: computers only
        Assert.All(plan.SideA.Concat(plan.SideB), s => Assert.Null(s.Person));
        int won = Tournament.Fight(SampleContent.StarterPack, plan);
        using var session = DuelSession.Watch(SampleContent.StarterPack, plan);
        var seen = await SeeAll(session);
        Assert.Equal(won, Over(seen).Winner);
    }

    [Fact]
    public async Task Four_people_two_against_two()
    {
        var host = Host(DuelFormat.PvPAlternating, 2);
        var guests = new[] { await Guest(host, "Ben"), await Guest(host, "Cleo"), await Guest(host, "Dan") };
        await Begin(host, 3, guests);
        var duels = new[] { await Started(host) }.Concat(await Task.WhenAll(guests.Select(Started))).ToArray();
        Assert.Equal(4, duels.Select(d => d.Own).Distinct().Count());
        var seen = await Task.WhenAll(duels.Select((d, i) => Play(d, i)));
        var ends = seen.Select((s, i) => Totals(s[^1], duels[i].Own.Team)).ToArray();
        Assert.Single(ends.Distinct());
        Assert.All(seen, s => Assert.Equal(DuelEnding.Fought, Over(s).Ending));
        for (int i = 0; i < 4; i++)
            Assert.Equal(duels[i].Own.Team == duels[0].Own.Team ? Over(seen[0]).Winner : 1 - Over(seen[0]).Winner, Over(seen[i]).Winner);
    }

    private static Deck Only(string school, string spell, int copies = 5) =>
        DeckRules.New("own.1", "Mine", school) with { Cards = new[] { new DeckCard(spell, copies) } };

    [Fact]
    public async Task Everybody_plays_with_the_deck_they_picked()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        host.PickSchool("fire", Only("fire", "fire.ember-plume"));
        ben.PickSchool("storm", Only("storm", "storm.squall-ray"));
        await Until(() => host.State.People[1].School == "storm", "Ben is Storm");
        await Begin(host, 12, ben);
        var (a, b) = (await Started(host), await Started(ben));
        var (seenA, seenB) = (Play(a, 1), Play(b, 2));
        await Task.WhenAll(seenA, seenB);
        Assert.Equal(Totals((await seenA)[^1], a.Own.Team), Totals((await seenB)[^1], b.Own.Team));
        foreach (var steps in new[] { await seenA, await seenB })
        {
            var cast = steps.OfType<DuelStep.Cast>().Select(c => c.Spell.Id).Distinct().ToArray();
            Assert.NotEmpty(cast);
            Assert.All(cast, id => Assert.Contains(id, new[] { "fire.ember-plume", "storm.squall-ray" }));
        }
        // The plan carries a deck only for the one who picked it; another school later takes the old one away.
        host.DuelDone();
        ben.DuelDone();
        ben.PickSchool("life");
        Assert.Null(ben.MyDeck);
    }

    [Fact]
    public async Task A_school_picked_while_the_host_changes_something_is_kept_when_the_guest_says_ready()
    {
        var host = Host(size: 2);
        var ben = await Guest(host, "Ben");
        for (int i = 0; i < 100; i++)
        {
            string school = DuelSetup.Schools[i % 7];
            host.PickSchool(DuelSetup.Schools[(i + 3) % 7]);      // this news is still on its way when Ben picks
            ben.PickSchool(school);
            Thread.SpinWait(i * 600);
            ben.SetReady(true);
            await Until(() => host.State.People[1].Ready, "Ben is ready");
            Assert.Equal(school, host.State.People[1].School);
            ben.SetReady(false);
            await Until(() => !host.State.People[1].Ready, "Ben is not ready");
        }
    }

    [Fact]
    public async Task A_deck_that_breaks_the_rules_is_not_taken()
    {
        var host = Host();
        host.PickSchool("fire", Only("fire", "fire.ember-plume", copies: 7));
        Assert.Null(host.MyDeck);
        host.PickSchool("fire", Only("ice", "ice.rimeball-lob"));
        Assert.Null(host.MyDeck);
        host.PickSchool("fire", Only("fire", "fire.ember-plume", copies: 6));
        Assert.NotNull(host.MyDeck);

        // A changed program sends 40 of one card: it plays with a ready-made deck, and the honest host goes on.
        using var raw = new Raw(host.Port);
        raw.Send(new NetMessage.Hello(GameStamp.Value, "Raw", "ice"));
        raw.Send(new NetMessage.Pick("ice", new Seat(1, 0), true, Only("ice", "ice.rimeball-lob", copies: 40)));
        await Until(() => host.State.WhyNotStart() is null, "Raw is ready");
        Assert.Null(host.StartDuel(3));
        NetMessage.Start? start = null;
        while (start is null && await raw.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)) is { } line)
            start = NetMessage.Parse(Encoding.UTF8.GetBytes(line)) as NetMessage.Start;
        Assert.Null(start!.Plan.SideB[0].Deck);
        Assert.Equal(6, start.Plan.SideA[0].Deck!.Cards.Single().Copies);
    }

    [Fact]
    public async Task Computer_wizards_and_a_random_host_draw_the_hosts_own_decks_and_everybody_sees_the_same_duel()
    {
        var host = Host(size: 4);
        var ben = await Guest(host, "Ben");
        host.PickSchool(null);
        host.HomeMade = DuelSetup.Schools.Select(s => DeckRules.New($"own.{s}", "Home", s) with
        {
            Cards = Pack.Spells.Where(c => c.SchoolId == s && c is { IsDamaging: true, MaxCopies: null, AllowedInPvE: true }).Take(2).Select(c => new DeckCard(c.Id, 5)).ToArray(),
        }).ToArray();
        await Begin(host, 6, ben);
        var (a, b) = (await Started(host), await Started(ben));
        var seats = a.Plan.SideA.Concat(a.Plan.SideB).ToArray();
        Assert.Contains(seats, s => s.Deck?.Name == "Home");
        Assert.All(seats.Where(s => s.Person != "Ben"), s => Assert.NotNull(s.Deck));
        Assert.Equal(seats.Select(s => s.Deck?.Id), b.Plan.SideA.Concat(b.Plan.SideB).Select(s => s.Deck?.Id));
        var (seenA, seenB) = (Play(a, 1), Play(b, 2));
        await Task.WhenAll(seenA, seenB);
        Assert.Equal(Totals((await seenA)[^1], a.Own.Team), Totals((await seenB)[^1], b.Own.Team));
    }

    [Fact]
    public async Task The_biggest_deck_fits_in_a_message()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        Deck Big(string school)
        {
            var deck = DeckRules.New("own.1", new string('W', DeckRules.MaxNameLength), school);
            foreach (var s in Pack.Spells.OrderByDescending(s => s.Id.Length))
            {
                deck = DeckRules.Add(deck, s, false);
                deck = DeckRules.Add(deck, s, true);
            }
            Assert.Equal((60, 25), (DeckRules.Count(deck, false), DeckRules.Count(deck, true)));
            return deck;
        }
        ben.PickSchool("ice", Big("ice"));
        host.PickSchool("fire", Big("fire"));
        await Begin(host, 1, ben);
        await Started(host);
        await Started(ben);
        var seat = new SeatPlan("fire", "0123456789abcdef") { Deck = Big("fire") };
        var full = new DuelPlan(DuelFormat.PvE, 1, new[] { seat, seat, seat, seat }, new[] { seat, seat, seat, seat });
        Assert.True(new NetMessage.Start(1, full, new Seat(0, 0)).ToLine().Length < Peer.MaxLine / 2);
    }

    [Fact]
    public async Task Fleeing_leaves_the_duel_but_not_the_lobby()
    {
        foreach (bool hostFlees in new[] { true, false })
        {
            var host = Host();
            var ben = await Guest(host, "Ben");
            await Begin(host, 5, ben);
            var (a, b) = (await Started(host), await Started(ben));
            int prompts = 0;
            void Maybe(DuelSession s, DuelStep step) { if (step is DuelStep.ChoosePrompt && ++prompts == 2) s.Flee(); }
            var (seenA, seenB) = (Play(a, 1, AutoPlayer.Policy.Sensible, s => { if (hostFlees) Maybe(a.Session, s); }),
                                  Play(b, 1, AutoPlayer.Policy.Sensible, s => { if (!hostFlees) Maybe(b.Session, s); }));
            await Task.WhenAll(seenA, seenB);
            var (fled, stayed) = hostFlees ? (Over(await seenA), Over(await seenB)) : (Over(await seenB), Over(await seenA));
            Assert.Equal(DuelEnding.YouFled, fled.Ending);
            Assert.Equal((DuelEnding.OtherSideLeft, 0), (stayed.Ending, stayed.Winner));
            host.DuelDone();
            ben.DuelDone();
            await Begin(host, 6, ben);                        // and again
            await Started(ben);
        }
    }

    [Fact]
    public async Task With_three_people_the_duel_goes_on_for_the_others_when_the_host_flees()
    {
        var host = Host(DuelFormat.PvPAlternating, 2);
        var (ben, cleo) = (await Guest(host, "Ben"), await Guest(host, "Cleo"));   // both on the other side
        cleo.PickPlace(new Seat(0, 1));                                            // Cleo beside the host
        await Until(() => host.State.At(new Seat(0, 1))?.Name == "Cleo", "Cleo moved");
        // Cleo's own view must settle at (0,1) too: SetReady re-sends her whole seat, so readying her while her local view is still the
        // pre-move (1,1) (the host's move broadcast not yet arrived) would bounce her back off side 0 and the plan would lose the 3rd person.
        await Until(() => cleo.Me.Place == new Seat(0, 1), "Cleo sees herself beside the host");
        await Begin(host, 8, ben, cleo);
        var (a, b, c) = (await Started(host), await Started(ben), await Started(cleo));
        int prompts = 0;
        var (sa, sb, sc) = (Play(a, 1, AutoPlayer.Policy.Sensible, s => { if (s is DuelStep.ChoosePrompt && ++prompts == 2) { a.Session.Flee(); host.DuelDone(); } }),
            Play(b, 2), Play(c, 3));
        await Task.WhenAll(sa, sb, sc);
        Assert.Contains(await sb, s => s is DuelStep.PersonLeft);
        Assert.Equal(DuelEnding.Fought, Over(await sb).Ending);
        Assert.Equal(Totals((await sb)[^1], b.Own.Team), Totals((await sc)[^1], c.Own.Team));
    }

    [Fact]
    public async Task Leaving_the_lobby_in_a_duel_is_a_flight_and_the_lobby_stays_open()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        await Begin(host, 5, ben);
        var (a, b) = (await Started(host), await Started(ben));
        var seenA = Play(a, 1, AutoPlayer.Policy.Sensible);
        await Until(() => a.Session.View.Round >= 1, "the duel runs");
        ben.Dispose();
        Assert.Equal((DuelEnding.OtherSideLeft, 0), (Over(await seenA).Ending, Over(await seenA).Winner));
        await Until(() => host.State.People.Count == 1, "Ben is gone");
        Assert.Contains(Drain(host), e => e is LobbyEvent.News { Text: "Ben left." });
        await Guest(host, "Ben");                             // can come back
    }

    [Fact]
    public async Task When_the_host_closes_the_guest_is_told_and_wins()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        await Begin(host, 5, ben);
        await Started(host);
        var b = await Started(ben);
        var seen = Play(b, 1, AutoPlayer.Policy.Sensible);
        await Until(() => b.Session.View.Round >= 1, "the duel runs");
        host.Dispose();
        Assert.Equal(DuelEnding.OtherSideLeft, Over(await seen).Ending);
        LobbyEvent.Closed? closed = null;
        await Until(() => (closed = Drain(ben).OfType<LobbyEvent.Closed>().FirstOrDefault() ?? closed) is not null, "Ben hears of it");
        Assert.Equal("The host closed the lobby.", closed!.Why);
        ben.SetReady(true);                                   // nothing breaks on a closed lobby
        ben.DuelDone();
    }

    // ---- a line that breaks, and one that talks nonsense ----

    /// <summary>A hand-made guest: raw lines over a socket.</summary>
    private sealed class Raw : IDisposable
    {
        private readonly TcpClient _c = new();
        public readonly StreamReader In;
        public Raw(int port) { _c.Connect(IPAddress.Loopback, port); In = new StreamReader(_c.GetStream()); }
        public void Send(string text) => _c.GetStream().Write(Encoding.UTF8.GetBytes(text));
        public void Send(NetMessage m) => _c.GetStream().Write(m.ToLine());
        /// <summary>Drops the line as a pulled cable or a crash does: no goodbye.</summary>
        public void Cut() { _c.LingerState = new LingerOption(true, 0); _c.Close(); }
        public void Dispose() => _c.Dispose();
    }

    [Fact]
    public async Task A_line_that_breaks_in_a_duel_gives_no_result()
    {
        var host = Host();
        using var raw = new Raw(host.Port);
        raw.Send(new NetMessage.Hello(GameStamp.Value, "Raw", "ice"));
        await Until(() => host.State.People.Count == 2, "Raw is there");
        raw.Send(new NetMessage.Pick("ice", new Seat(1, 0), true));
        await Until(() => host.State.WhyNotStart() is null, "Raw is ready");
        Assert.Null(host.StartDuel(1));
        var a = await Started(host);
        var seen = Play(a, 1);
        await Until(() => a.Session.WaitingFor == new Seat(1, 0), "the host waits for Raw");
        raw.Cut();
        Assert.Equal((DuelEnding.ConnectionLost, false), (Over(await seen).Ending, Over(await seen).Counts));
        Assert.Contains(Drain(host), e => e is LobbyEvent.News { Text: "The line to Raw was lost." });
    }

    [Fact]
    public async Task A_guest_that_does_not_agree_about_the_duel_ends_it_without_a_result()
    {
        var host = Host();
        using var raw = new Raw(host.Port);
        raw.Send(new NetMessage.Hello(GameStamp.Value, "Raw", "ice"));
        raw.Send(new NetMessage.Pick("ice", new Seat(1, 0), true));
        await Until(() => host.State.WhyNotStart() is null, "Raw is ready");
        Assert.Null(host.StartDuel(1));
        var a = await Started(host);
        raw.Send(new NetMessage.Print(1, new Seat(0, 0), 1, 12345));
        Assert.Equal((DuelEnding.OutOfStep, false), (Over(await Play(a, 1)).Ending, false));
    }

    [Fact]
    public async Task A_guest_cannot_choose_for_somebody_else()
    {
        var host = Host(DuelFormat.PvPAlternating, 2);
        var ben = await Guest(host, "Ben");
        using var raw = new Raw(host.Port);
        raw.Send(new NetMessage.Hello(GameStamp.Value, "Raw", "ice"));
        raw.Send(new NetMessage.Pick("ice", new Seat(1, 1), true));
        await Begin(host, 4, ben);
        var (a, b) = (await Started(host), await Started(ben));
        _ = Play(a, 1);
        // Raw says "Ben passes", again and again. It counts as Raw passing, and Ben's computer still waits for Ben.
        for (int i = 0; i < 5; i++) raw.Send(new NetMessage.Choice(1, b.Own, new SeatChoice(ChoiceKind.Pass)));
        var steps = new List<DuelStep>();
        var sw = Stopwatch.StartNew();
        while (!b.Session.IsChoosing && sw.Elapsed < Long)
            if (b.Session.TryTake() is { } s) { b.Session.Finished(s); steps.Add(s); } else await Task.Delay(2);
        Assert.True(b.Session.IsChoosing);
        Assert.DoesNotContain(steps, s => s is DuelStep.Passed p && p.Seat == b.Session.View.Player.Seat);
    }

    [Theory]
    [InlineData("GET / HTTP/1.1\r\nHost: x\r\n\r\n")]
    [InlineData("{\"t\":\"nothing\"}\n")]
    [InlineData("{\"t\":\"hello\",\"stamp\":5}\n")]
    [InlineData("null\n")]
    [InlineData("{\"t\":\"pick\",\"school\":\"fire\",\"place\":{\"team\":9,\"position\":-4},\"ready\":true}\n")]
    [InlineData("{\"t\":\"choice\",\"duel\":1,\"place\":{\"team\":0,\"position\":0},\"what\":null}\n")]
    public async Task Nonsense_changes_nothing_and_others_can_still_join(string text)
    {
        var host = Host();
        using (var raw = new Raw(host.Port)) { raw.Send(text); await Task.Delay(60); }
        Assert.Single(host.State.People);
        await Guest(host, "Ben");
        Assert.Equal(2, host.State.People.Count);
    }

    [Fact]
    public async Task An_endless_line_is_hung_up_on()
    {
        var host = Host();
        using var raw = new Raw(host.Port);
        raw.Send(new string('x', Peer.MaxLine + 10));
        string? answer = "not yet";
        try { answer = await raw.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)); } catch (IOException) { answer = null; }
        Assert.Null(answer);
        await Guest(host, "Ben");
    }

    [Fact]
    public async Task Another_version_is_refused()
    {
        var host = Host();
        using var raw = new Raw(host.Port);
        raw.Send(new NetMessage.Hello("OLD", "Raw", "ice"));
        string? line = await raw.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("another version", ((NetMessage.Refused)NetMessage.Parse(Encoding.UTF8.GetBytes(line!))!).Why);
        Assert.Single(host.State.People);
    }

    // ---- small parts ----

    [Fact]
    public void Messages_come_back_as_they_were()
    {
        var plan = new DuelPlan(DuelFormat.PvPAlternating, 5, new[] { new SeatPlan("fire", "Ann") }, new[] { new SeatPlan(null, null, Difficulty.Easy) });
        var back = (NetMessage.Start)NetMessage.Parse(new NetMessage.Start(3, plan, new Seat(1, 2)).ToLine())!;
        Assert.Equal((3, 5, DuelFormat.PvPAlternating, new Seat(1, 2)), (back.Duel, back.Plan.Seed, back.Plan.Format, back.You));
        Assert.Equal(plan.SideA, back.Plan.SideA);
        Assert.Equal(plan.SideB, back.Plan.SideB);
        var choice = new NetMessage.Choice(1, new Seat(0, 3), new SeatChoice(ChoiceKind.Cast, 12, new Seat(1, 1)));
        Assert.Equal(choice, NetMessage.Parse(choice.ToLine()));
        var print = new NetMessage.Print(1, new Seat(0, 0), 9, ulong.MaxValue);
        Assert.Equal(print, NetMessage.Parse(print.ToLine()));
    }

    [Fact]
    public void Hamachi_is_known_by_its_name_or_its_number()
    {
        Assert.True(LocalAddresses.Describe(IPAddress.Parse("25.40.1.2"), "Ethernet 5", "Ethernet 5").IsHamachi);
        Assert.True(LocalAddresses.Describe(IPAddress.Parse("10.0.0.2"), "LogMeIn Hamachi Virtual Ethernet Adapter", "x").IsHamachi);
        Assert.False(LocalAddresses.Describe(IPAddress.Parse("192.168.1.25"), "Ethernet", "Ethernet").IsHamachi);
        Assert.All(LocalAddresses.All(), a => Assert.True(IPAddress.TryParse(a.Address, out _)));
    }
}
