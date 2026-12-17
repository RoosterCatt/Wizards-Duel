using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// 0.8.4.2, campaign C3, the lobby half (spec 5.3, decisions D1 to D3): the page of the lobby (<see cref="LobbyStep"/>) that the host moves and
/// every guest follows, host Back, people in join order, and room for sixteen. Real lobbies on real loopback sockets. Every test names its
/// control in its comment: a second reading that would fail (or differ) if the rule broke.
/// </summary>
public sealed class ModesLobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();

    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host(string name = "Hosty", int size = 1)
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = size, PlayerSchool = "fire" }, out string? why, port: 0);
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

    /// <summary>A hand-made guest that can connect first and say hello last. It reads the host's lines to find its own id.</summary>
    private sealed class Raw : IDisposable
    {
        private readonly TcpClient _c = new();
        private readonly StreamReader _in;
        public Raw(int port) { _c.Connect(IPAddress.Loopback, port); _in = new StreamReader(_c.GetStream()); }
        public void Send(NetMessage m) => _c.GetStream().Write(m.ToLine());

        /// <summary>The id the host gave in its Welcome.</summary>
        public int IdFromWelcome()
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 10)
            {
                string? line = _in.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
                Assert.NotNull(line);
                if (NetMessage.Parse(Encoding.UTF8.GetBytes(line)) is NetMessage.Welcome w) return w.You;
            }
            throw new TimeoutException("no Welcome");
        }
        public void Dispose() => _c.Dispose();
    }

    // ---- the page follows the host ----

    /// <summary>The host moves the page and the guest's own copy shows the same page and mode id, also for somebody who joins afterwards (the
    /// Welcome carries it). The tournament page plays a tournament by the default rules (what the old Tournament button set); the boss page
    /// only moves the page; the mode selection page is neutral again. CONTROL: the guest starts on Modes with no mode id (so a guest that never
    /// heard the host would fail every later assertion), and a guest can not move the page (it has no GoTo, and its own pick changes nothing).</summary>
    [Fact]
    public async Task Step_FollowsHost()
    {
        var host = Host(size: 2);
        var ben = await Guest(host, "Ben");
        Assert.Equal((LobbyStep.Modes, (string?)null), (ben.State.Step, ben.State.ModeId));           // control: where everybody starts
        Assert.Equal(LobbyStep.Modes, host.State.Step);

        host.GoTo(LobbyStep.Duel);
        await Until(() => ben.State.Step == LobbyStep.Duel, "Ben follows to Duel");
        Assert.Equal("duel", ben.State.ModeId);
        Assert.Null(host.State.Tournament);
        Assert.Null(host.State.Boss);

        host.GoTo(LobbyStep.Tournament);
        await Until(() => ben.State.Step == LobbyStep.Tournament, "Ben follows to Tournament");
        Assert.Equal("tournament", ben.State.ModeId);
        Assert.Equal(new TournamentRules(), ben.State.Tournament);                                    // the old Tournament button's effect
        Assert.Equal(new TournamentRules(), host.State.Tournament);

        host.GoTo(LobbyStep.Bosses);
        await Until(() => ben.State.Step == LobbyStep.Bosses, "Ben follows to Bosses");
        Assert.Equal("bosses", ben.State.ModeId);
        Assert.Null(host.State.Boss);                                                                  // only the page moved; the boss list still chooses
        host.SetBoss(BossMode.Challenge);
        await Until(() => ben.State.Boss == BossMode.Challenge, "the boss popup still chooses");
        Assert.Equal(LobbyStep.Bosses, ben.State.Step);
        Assert.Null(ben.State.Tournament);                                                             // SetBoss clears the tournament, as before

        host.GoTo(LobbyStep.Duel);                                                                     // a boss lobby goes back to a plain duel page
        await Until(() => ben.State.Step == LobbyStep.Duel && ben.State.Boss is null, "Ben follows back to Duel");

        // somebody who comes later stands on the page the host is on
        host.GoTo(LobbyStep.Tournament);
        var cy = await Guest(host, "Cy");
        Assert.Equal((LobbyStep.Tournament, "tournament"), (cy.State.Step, cy.State.ModeId));

        // control: a guest's own pick (the only thing a guest sends about itself) does not move the page
        ben.SetReady(true);
        await Task.Delay(100);
        Assert.Equal(LobbyStep.Tournament, host.State.Step);
        Assert.Equal(LobbyStep.Tournament, ben.State.Step);

        // control: the same page is a no-op for the host (nobody has to say ready again)
        var before = host.State;
        host.GoTo(LobbyStep.Tournament);
        Assert.Same(before, host.State);
    }

    /// <summary>The host's GoTo is refused while somebody is in a duel. CONTROL: the same call is taken before the duel starts.</summary>
    [Fact]
    public async Task GoTo_Refused_WhileSomebodyIsInADuel()
    {
        var host = Host();
        using var raw = new Raw(host.Port);
        raw.Send(new NetMessage.Hello(GameStamp.Value, "Raw", "ice"));
        raw.Send(new NetMessage.Pick("ice", new Seat(1, 0), true));
        await Until(() => host.State.WhyNotStart() is null, "Raw is ready");

        host.GoTo(LobbyStep.Duel);
        Assert.Equal(LobbyStep.Duel, host.State.Step);                  // control: allowed before the duel
        Assert.False(host.State.People.First(p => !p.IsHost).Ready);    // a new page: everybody says ready again
        raw.Send(new NetMessage.Pick("ice", new Seat(1, 0), true));
        await Until(() => host.State.WhyNotStart() is null, "Raw is ready again");
        Assert.Null(host.StartDuel(1));
        Assert.Contains(host.State.People, p => p.InDuel);

        host.GoTo(LobbyStep.Tournament);                                // refused: somebody is in a duel
        Assert.Equal(LobbyStep.Duel, host.State.Step);
        Assert.Null(host.State.Tournament);
    }

    // ---- people: host first, then join order ----

    /// <summary>The list is the host, then by the number the host gave when it accepted each hello, never by connection id, name or clock.
    /// Amy connects first (id 1) but says hello last; Zed connects second (id 2) and says hello first; so the join order is Hosty, Zed, Amy, Cy,
    /// which is neither the id order nor the name order. It stays so after the host changes the rules (SetRules re-ordered by Id before) and
    /// after a boss lobby seats everybody, and a real guest sees the same list with the same numbers. CONTROL: the id order and the name order
    /// are computed from the same people and DIFFER from the join order (so the test would fail on the old by-Id ordering).</summary>
    [Fact]
    public async Task People_HostFirst_ThenJoinOrder()
    {
        var host = Host(size: 2);
        using var amy = new Raw(host.Port);
        await Task.Delay(150);                                          // Amy's line is open first, so she gets the lower id
        using var zed = new Raw(host.Port);
        await Task.Delay(150);
        zed.Send(new NetMessage.Hello(GameStamp.Value, "Zed", "storm"));
        Assert.Equal(2, zed.IdFromWelcome());
        amy.Send(new NetMessage.Hello(GameStamp.Value, "Amy", "life"));
        Assert.Equal(1, amy.IdFromWelcome());
        var cy = await Guest(host, "Cy");

        var people = host.State.People;
        Assert.Equal(new[] { "Hosty", "Zed", "Amy", "Cy" }, people.Select(p => p.Name));
        Assert.Equal(new[] { 0, 1, 2, 3 }, people.Select(p => p.JoinedAt));
        Assert.Equal(new[] { 0, 2, 1, 3 }, people.Select(p => p.Id));

        // control: the other orders really are other orders for these same people
        Assert.NotEqual(people.Select(p => p.Name), people.OrderBy(p => p.Id).Select(p => p.Name));
        Assert.NotEqual(people.Select(p => p.Name), people.OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Name));

        // a real guest's copy has the same order and the same numbers
        await Until(() => cy.State.People.Count == 4, "Cy sees all four");
        Assert.Equal(people.Select(p => (p.Name, p.JoinedAt)), cy.State.People.Select(p => (p.Name, p.JoinedAt)));

        // the rules change (it used to re-order by Id) and the boss lobby (it used to seat by Id) keep the join order
        host.SetRules(DuelFormat.PvPAlternating, 4, Difficulty.Medium);
        Assert.Equal(4, host.State.SideSize);
        Assert.Equal(new[] { "Hosty", "Zed", "Amy", "Cy" }, host.State.People.Select(p => p.Name));
        host.SetBoss(BossMode.Standard);
        Assert.Equal(new[] { "Hosty", "Zed", "Amy", "Cy" }, host.State.People.Select(p => p.Name));
        Assert.Equal(new[] { 0, 1, 2, 3 }, host.State.People.Select(p => p.Place.Position));        // seated in join order, not id order
        Assert.All(host.State.People, p => Assert.Equal(0, p.Place.Team));
        await Until(() => cy.State.Boss == BossMode.Standard && cy.State.People.Select(p => p.Name).SequenceEqual(new[] { "Hosty", "Zed", "Amy", "Cy" }), "Cy sees the boss lobby");
    }

    // ---- Back ----

    /// <summary>The host's Back from a sub-page takes every guest back to the mode selection page, with no boss fight and no tournament, and the
    /// lobby stays open. CONTROL: just before, the guests really stood on the sub-page with its boss fight or tournament (so a guest that never
    /// followed would fail), and nobody got a Closed event (Back from a sub-page is not closing).</summary>
    [Fact]
    public async Task BackAll_GuestInSubPage_Follows()
    {
        var host = Host(size: 2);
        var ben = await Guest(host, "Ben");
        var cy = await Guest(host, "Cy");

        host.GoTo(LobbyStep.Bosses);
        host.SetBoss(BossMode.Challenge);
        await Until(() => new[] { ben, cy }.All(g => g.State is { Step: LobbyStep.Bosses, Boss: BossMode.Challenge }), "both guests are on the boss page");   // control: in the sub-page
        host.GoTo(LobbyStep.Modes);
        await Until(() => new[] { ben, cy }.All(g => g.State is { Step: LobbyStep.Modes, Boss: null }), "both guests are back");
        Assert.All(new[] { ben, cy }, g => Assert.Null(g.State.ModeId));

        host.GoTo(LobbyStep.Tournament);
        await Until(() => new[] { ben, cy }.All(g => g.State is { Step: LobbyStep.Tournament, Tournament: not null }), "both guests are on the tournament page");   // control
        host.GoTo(LobbyStep.Modes);
        await Until(() => new[] { ben, cy }.All(g => g.State is { Step: LobbyStep.Modes, Tournament: null }), "both guests are back again");

        foreach (var g in new Lobby[] { host, ben, cy }) Assert.DoesNotContain(Drain(g), e => e is LobbyEvent.Closed);
        Assert.Equal(3, host.State.People.Count);

        // a joiner that comes right after the Back stands on the selection page too
        var dee = await Guest(host, "Dee");
        Assert.Equal((LobbyStep.Modes, (string?)null), (dee.State.Step, dee.State.ModeId));
    }

    /// <summary>The host's Back on the mode selection page closes the lobby: every guest is told "The host closed the lobby." (the screen sends
    /// them to Play with others). CONTROL: Back from a sub-page (above) sends no Closed event, and a guest hears exactly one.</summary>
    [Fact]
    public async Task HostClosed_GuestsToOthers()
    {
        var host = Host(size: 2);
        var ben = await Guest(host, "Ben");
        var cy = await Guest(host, "Cy");

        host.GoTo(LobbyStep.Duel);
        host.GoTo(LobbyStep.Modes);                                                  // control: Back from a sub-page keeps the lobby open
        await Until(() => ben.State.Step == LobbyStep.Modes && cy.State.Step == LobbyStep.Modes, "everybody is on the selection page");
        await Task.Delay(100);
        Assert.DoesNotContain(Drain(ben), e => e is LobbyEvent.Closed);
        Assert.DoesNotContain(Drain(cy), e => e is LobbyEvent.Closed);

        host.Dispose();                                                              // Back on the selection page
        foreach (var guest in new[] { ben, cy })
        {
            LobbyEvent.Closed? closed = null;
            var seen = new List<LobbyEvent>();
            await Until(() => { seen.AddRange(Drain(guest)); closed = seen.OfType<LobbyEvent.Closed>().FirstOrDefault(); return closed is not null; }, "the guest hears of it");
            Assert.Equal("The host closed the lobby.", closed!.Why);
            await Task.Delay(50);
            seen.AddRange(Drain(guest));
            Assert.Single(seen.OfType<LobbyEvent.Closed>());
        }
    }

    // ---- room for thirty-two ----

    /// <summary>Host and 15 guests fill the sixteen seats from a side size of 1 (D1: on the selection page a joiner with no free place widens the
    /// sides by one, up to eight a side). People past the seats still join and SIT OUT (E6a, 0.8.4.3): they hold <see cref="LobbyState.NoSeat"/>,
    /// which is not a real place, and the sides do not widen past eight. The lobby holds 32 in all; the 33rd is refused "This lobby is full: 32
    /// people are in it." CONTROL: exactly sixteen have a real, distinct place and the other sixteen do not — so the widening really made sixteen
    /// seats, and if the cap had stayed sixteen the 17th would have been refused here instead of seated out.</summary>
    [Fact]
    public async Task Join_Fills_Seats_Then_Sits_Out_To_ThirtyTwo()
    {
        var host = Host(size: 1);
        Assert.Equal(1, host.State.SideSize);
        var guests = new List<GuestLobby>();
        for (int i = 1; i <= 15; i++) guests.Add(await Guest(host, $"Guest{i:00}"));

        var seated = host.State;
        Assert.Equal(16, seated.People.Count);
        Assert.Equal(DuelChoices.MaxSide, seated.SideSize);                                   // widened to eight a side
        Assert.All(seated.People, p => Assert.True(seated.IsPlace(p.Place)));                 // all sixteen seated
        Assert.Equal(16, seated.People.Select(p => p.Place).Distinct().Count());              // each a place of its own
        Assert.Equal("Hosty", seated.People[0].Name);

        // Past the sixteen seats people still join and sit out (E6a): they hold NoSeat and the sides do not widen past eight.
        for (int i = 16; i <= 31; i++) guests.Add(await Guest(host, $"Guest{i:00}"));
        var full = host.State;
        Assert.Equal(32, full.People.Count);
        Assert.Equal(DuelChoices.MaxSide, full.SideSize);                                     // still eight: no widening past the seats
        Assert.Equal(16, full.People.Count(p => full.IsPlace(p.Place)));                      // still only sixteen seated
        Assert.Equal(16, full.People.Count(p => p.Place == LobbyState.NoSeat));               // the other sixteen sit out
        Assert.Equal(Enumerable.Range(0, 32), full.People.Select(p => p.JoinedAt));
        await Until(() => guests[^1].State.People.Count == 32, "the last guest sees all 32");

        // The lobby is full at 32 (not sixteen): the 33rd is refused.
        Assert.Equal("This lobby is full: 32 people are in it.", await Refused(host, "ThirtyThird"));
        Assert.Equal(32, host.State.People.Count);
    }

    /// <summary>CONTROL for the widening: a sub-page (the Duel page) does NOT widen the sides (D1), so a 1-a-side lobby keeps just two seats. A
    /// third person still joins (E6a) but SITS OUT with <see cref="LobbyState.NoSeat"/> rather than taking a seat — proving the first two got in
    /// by their own seats, not by sitting out.</summary>
    [Fact]
    public async Task Sub_Page_Does_Not_Widen_Extra_Sits_Out()
    {
        var duel = Host("Duelist", size: 1);
        duel.GoTo(LobbyStep.Duel);
        await Guest(duel, "Second");
        Assert.Equal(2, duel.State.People.Count);
        Assert.All(duel.State.People, p => Assert.True(duel.State.IsPlace(p.Place)));         // both seated

        await Guest(duel, "Third");
        var s = duel.State;
        Assert.Equal(3, s.People.Count);
        Assert.Equal(1, s.SideSize);                                                         // not widened
        Assert.Equal(2, s.People.Count(p => s.IsPlace(p.Place)));                            // still only two seated
        Assert.Equal(LobbyState.NoSeat, s.People.Single(p => p.Name == "Third").Place);      // the third sits out
    }

    /// <summary>An unseated person (E6a) is not required to be ready and does not block the host's start. CONTROL: a SEATED guest who is not
    /// ready still blocks it (and is named, never the one sitting out), so the gate is not simply switched off.</summary>
    [Fact]
    public async Task Unseated_Person_Does_Not_Block_Start()
    {
        var host = Host(size: 1);
        host.GoTo(LobbyStep.Duel);                                                           // 1 a side: two seats, no widening
        var seatedGuest = await Guest(host, "Seated");
        await Guest(host, "SitOut");                                                          // the third sits out
        await Until(() => host.State.People.Count == 3, "both guests joined");

        var before = host.State;
        Assert.Equal(LobbyState.NoSeat, before.People.Single(p => p.Name == "SitOut").Place);
        Assert.True(before.IsPlace(before.People.Single(p => p.Name == "Seated").Place));

        // control: the SEATED guest is not ready yet, so the start is blocked and names that guest.
        Assert.Equal("Seated is not ready yet.", before.WhyNotStart());

        seatedGuest.SetReady(true);
        await Until(() => host.State.People.Single(p => p.Name == "Seated").Ready, "host sees the seated guest ready");
        // the one sitting out never readies, yet the start is now clear.
        Assert.Null(host.State.WhyNotStart());
    }
}
