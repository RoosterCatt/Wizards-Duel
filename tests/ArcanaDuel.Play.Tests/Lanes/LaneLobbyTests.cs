using System.Diagnostics;
using System.Net.Sockets;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Net;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

/// <summary>Monster Lanes in a lobby: real lobbies on real lines inside this computer.</summary>
[Collection(Alone.Name)]
public sealed class LaneLobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "lanes-" + Guid.NewGuid().ToString("N"));
    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private HostLobby Host()
    {
        var lobby = HostLobby.Open(Pack, "Ann", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, KeptPlace? back = null)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, "ice", back: back, places: new PlaceStore(_folder));
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 15)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    /// <summary>The next event of this kind; those before it are thrown away.</summary>
    private static async Task<E> Next<E>(Lobby lobby) where E : LobbyEvent
    {
        E? found = null;
        await Until(() =>
        {
            while (found is null && lobby.TryTake() is { } e) found = e as E;
            return found is not null;
        }, $"{typeof(E).Name} at {lobby.Me.Name}");
        return found!;
    }

    private static void Catch(LaneFollow f) { while (f.Step()) { } }

    private async Task<(HostLobby Host, GuestLobby Ben, LobbyEvent.LanesBegan AtHost, LobbyEvent.LanesBegan AtBen)> Match(LaneDeck? bens = null)
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        host.GoTo(LobbyStep.Lanes);
        await Until(() => ben.State.Step == LobbyStep.Lanes, "Ben follows");
        ben.SetLaneDeck(bens ?? LaneDeck.Starter("storm"));
        ben.SetReady(true);
        await Until(() => host.State.People.All(p => p.Ready), "Ben is ready");
        Assert.Null(host.StartLanes("ice", 5));
        return (host, ben, await Next<LobbyEvent.LanesBegan>(host), await Next<LobbyEvent.LanesBegan>(ben));
    }

    private static bool PlayAny(Lobby lobby, LaneFollow f, int side)
    {
        var hand = f.Match.Side(side).Hand;
        for (int h = 0; h < hand.Length; h++)
            if (f.Match.WhyNot(side, h, 1) is null) { lobby.PlayLane(hand[h].Id, h, 1); return true; }
        return false;
    }

    /// <summary>User, 2026-12-29: the lobby "should show a preview of the enemy's and teammates decks". What is seen there is what is played, the computers' too.</summary>
    [Fact]
    public async Task Everybody_sees_the_decks_before_and_they_are_the_ones_that_are_played()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        host.GoTo(LobbyStep.Lanes);
        host.SetLaneTeams(true);
        host.SetLaneDeck(LaneDeck.Starter("ice"));
        await Until(() => ben.State.LaneTeams && ben.State.LaneDice != 0, "Ben follows");
        ben.SetLaneDeck(LaneDeck.Starter("storm") with { TeamGuard = "minion.fairy" });
        await Until(() => host.State.People.Single(p => p.Name == "Ben").Lanes is not null, "Ben's deck is here");
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStartLanes() is null && ben.State.People.All(p => p.Ready), "ready");
        static string Said(LaneDeck? d) => d is null ? "" : string.Join(" ", [d.School, .. d.Guards, .. d.Monsters, .. d.Spells]);
        string[] seen = Enumerable.Range(0, 4).Select(p => Said(host.LaneDeckOf(p))).ToArray();
        Assert.Equal(seen, Enumerable.Range(0, 4).Select(p => Said(ben.LaneDeckOf(p))));
        Assert.Equal(4, seen.Distinct().Count());
        Assert.Contains(seen, s => s.StartsWith("storm minion.fairy rogue.", StringComparison.Ordinal));
        Assert.Null(host.StartLanes("ice"));
        var began = await Next<LobbyEvent.LanesBegan>(ben);
        Assert.Equal(seen, began.Start.Seats.Select(s => Said(s.Deck)));
        // The next match has other computers.
        Assert.NotEqual(seen, Enumerable.Range(0, 4).Select(p => Said(host.LaneDeckOf(p))));
    }

    [Fact]
    public async Task The_page_seats_the_first_two_against_each_other_and_the_third_watches()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        var cid = await Guest(host, "Cid");
        host.GoTo(LobbyStep.Lanes);
        await Until(() => cid.State.Step == LobbyStep.Lanes, "Cid follows");
        Assert.Equal("lanes", cid.State.ModeId);
        Assert.Equal(["Ann", "Ben"], host.State.LanePlayers.Select(p => p?.Name));
        Assert.Equal("Ben is not ready yet.", host.StartLanes("ice"));
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStartLanes() is null, "Cid does not hold it up");

        // Ben gets up and Cid sits down.
        ben.PickPlace(LobbyState.NoSeat);
        await Until(() => cid.State.LanePlayers[1] is null, "Cid sees that Ben got up");
        cid.PickPlace(new Seat(1, 0));
        await Until(() => host.State.LanePlayers[1]?.Name == "Cid", "Cid sat down");

        // On the other pages everybody has a place again.
        host.GoTo(LobbyStep.Modes);
        Assert.All(host.State.People, p => Assert.True(host.State.IsPlace(p.Place)));
        Assert.Null(host.State.ModeId);
    }

    [Fact]
    public async Task Two_people_play_on_the_same_board_and_a_third_sees_it()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        var cid = await Guest(host, "Cid");
        host.GoTo(LobbyStep.Lanes);
        await Until(() => ben.State.Step == LobbyStep.Lanes, "Ben follows");
        host.SetLaneDeck(LaneDeck.Starter("ice"));
        ben.SetLaneDeck(LaneDeck.Starter("storm"));
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStartLanes() is null, "ready");
        Assert.Null(host.StartLanes("ice", 5));
        var (a, b, c) = (await Next<LobbyEvent.LanesBegan>(host), await Next<LobbyEvent.LanesBegan>(ben), await Next<LobbyEvent.LanesBegan>(cid));
        Assert.Equal((0, 1, null), (a.Side, b.Side, c.Side));
        Assert.Equal(("ice", "storm", "ice"), (b.Start.Seats[0].Deck.School, b.Start.Seats[1].Deck.School, b.Start.Place));
        Assert.Equal(("Ann", "Ben"), (c.Start.Seats[0].Name, c.Start.Seats[1].Name));
        Assert.NotNull(cid.State.LanesOn);

        cid.PlayLane(c.Follow.Match.Side(0).Hand[0].Id, 0, 0);                  // who watches plays nothing
        await Until(() => { Catch(b.Follow); return PlayAny(ben, b.Follow, 1); }, "Ben can pay for a card");
        await Until(() => { Catch(a.Follow); return PlayAny(host, a.Follow, 0); }, "Ann can pay for a card");
        await Until(() => { Catch(c.Follow); return c.Follow.Match.Monsters.Select(m => m.Side).Distinct().Count() == 2; }, "Cid sees a monster of both");
        await Until(() => { Catch(a.Follow); Catch(b.Follow); return a.Follow.Match.Now >= 60 && b.Follow.Match.Now >= 60; }, "it goes on");
        for (int i = 0; i < 200 && a.Follow.Match.Now != b.Follow.Match.Now; i++) { var late = a.Follow.Match.Now < b.Follow.Match.Now ? a : b; if (!late.Follow.Step()) await Task.Delay(10); }
        Assert.Equal(a.Follow.Match.Now, b.Follow.Match.Now);
        Assert.Equal(a.Follow.Match.Text(), b.Follow.Match.Text());

        // Nobody goes away from the page while it is on.
        host.GoTo(LobbyStep.Duel);
        Assert.Equal(LobbyStep.Lanes, host.State.Step);

        ben.GiveUpLanes();
        foreach (var x in new[] { a, b, c }) await Until(() => { Catch(x.Follow); return x.Follow.Match.Result == 0; }, "Ann has won everywhere");
        await Until(() => ben.State.LanesOn is null && cid.State.LanesOn is null, "it is over in the lobby too");
        ben.LeaveLanes();
        host.LeaveLanes();
        await Until(() => host.State.People.All(p => !p.InDuel), "both are back");
        Assert.All(host.State.People, p => Assert.Equal(p.IsHost, p.Ready));
        host.GoTo(LobbyStep.Duel);
        Assert.Equal(LobbyStep.Duel, host.State.Step);
    }

    [Fact]
    public async Task Whoever_joins_on_the_page_of_the_mode_does_not_lose_the_lobby_when_the_host_leaves_it()
    {
        var host = Host();
        host.GoTo(LobbyStep.Lanes);
        var ben = await Guest(host, "Ben");
        var cid = await Guest(host, "Cid");
        Assert.Equal(["Ann", "Ben"], host.State.LanePlayers.Select(p => p?.Name));
        host.GoTo(LobbyStep.Modes);
        Assert.All(host.State.People, p => Assert.True(host.State.IsPlace(p.Place) || p.Place == LobbyState.NoSeat, $"{p.Name}: {p.Place}"));
        foreach (var guest in new[] { ben, cid }) await Until(() => guest.State.Step == LobbyStep.Modes, "they follow");
        host.GoTo(LobbyStep.Lanes);
        foreach (var guest in new[] { ben, cid }) await Until(() => guest.State.Step == LobbyStep.Lanes, "and back");
    }

    [Fact]
    public async Task A_friend_who_joins_sits_down_against_the_host_on_either_side()
    {
        var host = Host();
        host.GoTo(LobbyStep.Lanes);
        host.PickPlace(new Seat(1, 0));
        Assert.Equal("Ann", host.State.LanePlayers[1]?.Name);
        await Guest(host, "Ben");
        Assert.Equal(["Ben", "Ann"], host.State.LanePlayers.Select(p => p?.Name));
    }

    [Fact]
    public async Task The_computer_takes_the_empty_place()
    {
        var host = Host();
        host.GoTo(LobbyStep.Lanes);
        Assert.Null(host.StartLanes("ice", 3));
        var a = await Next<LobbyEvent.LanesBegan>(host);
        Assert.Null(a.Start.Seats[1].Person);
        await Until(() => { Catch(a.Follow); return a.Follow.Match.Monsters.Any(m => m.Side == 1); }, "the computer plays", 30);
    }

    [Fact]
    public async Task A_deck_that_breaks_the_rules_is_not_taken()
    {
        var bad = LaneDeck.Starter("storm") with { Monsters = [.. LaneDeck.Starter().Monsters.Take(7), "rogue.nobody"] };
        var (_, _, _, b) = await Match(bad);
        Assert.Equal(LaneDeck.Starter().Monsters, b.Start.Seats[1].Deck.Monsters);
        Assert.Null(b.Start.Seats[1].Deck.WhyNot(LaneKit.Pack));
    }

    [Fact]
    public async Task Whoever_loses_the_line_comes_back_into_the_match()
    {
        var (host, ben, a, b) = await Match();
        await Until(() => { Catch(b.Follow); return PlayAny(ben, b.Follow, 1); }, "Ben plays a card");
        await Until(() => { Catch(b.Follow); return b.Follow.Match.Monsters.Count == 1; }, "it is on the board");
        var place = ben.Kept!;
        Assert.True(place.Lanes);
        ben.CutForTest();
        var wait = await Next<LobbyEvent.LanesWait>(host);
        Assert.Equal((1, "Ben", LaneTable.Patience, false), (wait.Away.Player, wait.Away.Name, wait.Away.Seconds, wait.Away.Computer));

        // Somebody else with the name, and a wrong secret, is only a new guest: no, the name is free but the place is not theirs.
        var again = await Guest(host, "Ben", place);
        Assert.True(again.IsBack);
        var back = await Next<LobbyEvent.LanesBegan>(again);
        Assert.Equal(1, back.Side);
        Assert.Equal(0, (await Next<LobbyEvent.LanesWait>(host)).Away.Seconds);
        await Until(() => { Catch(a.Follow); Catch(back.Follow); return back.Follow.Match.Monsters.Count == 1 && back.Follow.Match.Now > a.Start.UpTo + 20; }, "Ben sees his monster again");
        await Until(() => { Catch(back.Follow); return PlayAny(again, back.Follow, 1); }, "Ben plays on");
        await Until(() => { Catch(a.Follow); return a.Follow.Match.Monsters.Count(m => m.Side == 1) == 2; }, "Ann sees it");
        Assert.True(host.State.People.Single(p => p.Name == "Ben").InDuel);
    }

    [Fact]
    public async Task Whoever_goes_away_on_purpose_has_given_up()
    {
        var (host, ben, a, _) = await Match();
        ben.Dispose();
        await Until(() => { Catch(a.Follow); return a.Follow.Match.Result == 0; }, "Ann has won");
        Assert.Null(host.State.LanesOn);
        Assert.Null(new PlaceStore(_folder).Find("Ben"));                   // there is nothing to come back to
    }

    [Fact]
    public async Task The_host_ends_a_match_that_nobody_is_at_by_going_to_another_page()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        host.GoTo(LobbyStep.Lanes);
        host.PickPlace(LobbyState.NoSeat);
        await Until(() => ben.State.Step == LobbyStep.Lanes, "Ben follows");
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStartLanes() is null, "Ben is ready");
        Assert.Null(host.StartLanes("ice", 5));
        await Next<LobbyEvent.LanesBegan>(ben);
        var place = ben.Kept!;
        ben.CutForTest();
        await Until(() => host.State.People.Count == 1, "Ben is away");
        host.GoTo(LobbyStep.Duel);
        Assert.Equal(LobbyStep.Duel, host.State.Step);
        Assert.Null(host.State.LanesOn);
        var again = await Guest(host, "Ben", place);
        Assert.False(again.IsBack);
        Assert.All(host.State.People, p => Assert.False(p.InDuel));
    }

    [Fact]
    public async Task Whoever_begins_to_watch_hears_who_is_waited_for()
    {
        var (host, ben, _, _) = await Match();
        var cid = await Guest(host, "Cid");
        ben.CutForTest();
        await Next<LobbyEvent.LanesWait>(host);
        cid.WatchLanes();
        await Next<LobbyEvent.LanesBegan>(cid);
        var wait = (await Next<LobbyEvent.LanesWait>(cid)).Away;
        Assert.Equal("Ben", wait.Name);
        Assert.InRange(wait.Seconds, 1, LaneTable.Patience);
    }

    [Fact]
    public async Task A_guest_who_is_not_heard_is_waited_for_while_the_line_still_stands()
    {
        var (host, ben, _, b) = await Match();
        host.LanesQuietAfter = .4;                                          // Ben sends nothing before his next ping
        Assert.Equal(("Ben", LaneTable.Patience), ((await Next<LobbyEvent.LanesWait>(host)).Away is var w ? (w.Name, w.Seconds) : default));
        Assert.Contains(host.State.People, p => p.Name == "Ben");
        host.LanesQuietAfter = 60;
        ben.PlayLane(b.Follow.Match.Side(1).Hand[0].Id, 0, 0);
        Assert.Equal(0, (await Next<LobbyEvent.LanesWait>(host)).Away.Seconds);
    }

    [Fact]
    public async Task A_place_is_forgotten_when_the_match_is_over()
    {
        var (host, ben, _, _) = await Match();
        Assert.NotNull(new PlaceStore(_folder).Find("Ben"));
        host.GiveUpLanes();
        await Until(() => ben.Kept is null, "nothing to come back to");
        Assert.Null(new PlaceStore(_folder).Find("Ben"));
    }

    [Fact]
    public async Task A_board_that_differs_is_sent_again_and_the_second_time_it_ends()
    {
        var (host, ben, a, b) = await Match();
        ben.PrintForTest = v => v + 1;
        await Until(() => { Catch(b.Follow); return b.Follow.Match.Now >= 50; }, "the first print");
        var again = await Next<LobbyEvent.LanesBegan>(ben);
        Assert.Equal(1, again.Side);
        await Until(() => { Catch(again.Follow); return again.Follow.Match.Now >= 50; }, "the same step of the second copy");
        Assert.Contains("do not agree", (await Next<LobbyEvent.LanesOver>(ben)).Why);
        Assert.Contains("do not agree", (await Next<LobbyEvent.LanesOver>(host)).Why);
        Assert.Null(host.State.LanesOn);

        // The next match begins with a clean slate: a board that differs is sent again once more.
        ben.LeaveLanes();
        host.LeaveLanes();
        await Until(() => ben.State.People.All(p => !p.InDuel) && ben.State.LanesOn is null, "Ben sees that both are back");
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStartLanes() is null, "Ben is ready again");
        Assert.Null(host.StartLanes("ice", 6));
        var second = await Next<LobbyEvent.LanesBegan>(ben);
        await Until(() => { Catch(second.Follow); return second.Follow.Match.Now >= 50; }, "the first print of the second match");
        await Next<LobbyEvent.LanesBegan>(ben);
        Assert.NotNull(host.State.LanesOn);
    }

    [Fact]
    public async Task Who_joins_during_a_match_can_watch_it()
    {
        var (host, _, a, _) = await Match();
        await Until(() => { Catch(a.Follow); return a.Follow.Match.Now > 15; }, "it goes on");
        var cid = await Guest(host, "Cid");
        Assert.NotNull(cid.State.LanesOn);
        cid.WatchLanes();
        var c = await Next<LobbyEvent.LanesBegan>(cid);
        Assert.Null(c.Side);
        await Until(() => { Catch(c.Follow); return c.Follow.Match.Now > 20; }, "Cid sees it");
    }

    /// <summary>"2 wizards ... And if there aren't 4 players, computer will fill in" (user, 2026-12-29).</summary>
    [Fact]
    public async Task Two_against_two_with_a_computer_in_the_empty_place_and_who_leaves_does_not_lose_it_for_their_friend()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        var cid = await Guest(host, "Cid");
        host.GoTo(LobbyStep.Lanes);
        await Until(() => cid.State.Step == LobbyStep.Lanes, "Cid follows");
        Assert.Equal(2, host.State.LanePlayers.Count);
        host.SetLaneTeams(true);
        await Until(() => cid.State.LaneTeams && ben.State.LaneTeams, "the guests see it");
        Assert.Equal(4, host.State.LanePlayers.Count);
        Assert.Equal(3, host.State.LanePlayers.Count(p => p is not null));
        Assert.Equal("Ann", host.State.LanePlayers[0]!.Name);

        // Cid is Ann's partner, Ben plays against them.
        if (host.State.LanePlayers[2]?.Name == "Ben") { ben.PickPlace(new Seat(1, 1)); await Until(() => host.State.LanePlayers[3]?.Name == "Ben", "Ben changes sides"); }
        if (host.State.LanePlayers[2] is null) { cid.PickPlace(new Seat(0, 1)); await Until(() => host.State.LanePlayers[2]?.Name == "Cid", "Cid changes sides"); }
        ben.SetLaneDeck(LaneDeck.Starter("storm") with { TeamGuard = "" });
        cid.SetLaneDeck(LaneDeck.Starter("ice"));
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStartLanes() == "Cid is not ready yet.", "Ben is ready");
        cid.SetReady(true);
        await Until(() => host.State.WhyNotStartLanes() is null, "all are ready");
        Assert.Null(host.StartLanes("ice", 5));
        var (a, b, c) = (await Next<LobbyEvent.LanesBegan>(host), await Next<LobbyEvent.LanesBegan>(ben), await Next<LobbyEvent.LanesBegan>(cid));
        Assert.Equal((0, 2), (a.Side, c.Side));
        int bens = b.Side!.Value;
        Assert.True(bens is 1 or 3);
        Assert.Single(a.Start.Seats, x => x.Person is null);
        Assert.Equal(LaneRules.MostPips, a.Follow.Match.Side(bens).Pips);                                      // no guard: all ten points
        Assert.Equal("minion.guard-3", Assert.Single(a.Follow.Match.Side(2).Guards).Minion);
        Assert.All(host.State.People, p => Assert.True(p.InDuel));

        await Until(() => { Catch(c.Follow); return PlayAny(cid, c.Follow, 2); }, "Cid plays a card");
        await Until(() => { Catch(a.Follow); return a.Follow.Match.Monsters.Any(m => m.Player == 2); }, "Ann sees Cid's monster");

        cid.GiveUpLanes();
        cid.LeaveLanes();
        var left = await Next<LobbyEvent.LanesWait>(host);
        Assert.Equal((2, "Cid", true, true), (left.Away.Player, left.Away.Name, left.Away.Computer, left.Away.Left));
        await Until(() => { Catch(a.Follow); return a.Follow.Match.Now > 120; }, "it goes on", 30);
        Assert.Null(a.Follow.Match.Result);
        Assert.NotNull(host.State.LanesOn);
        await Until(() => host.State.People.Single(p => p.Name == "Cid").InDuel == false, "Cid is in the lobby");
        Assert.Null(cid.Kept);
        cid.WatchLanes();
        Assert.Null((await Next<LobbyEvent.LanesBegan>(cid)).Side);                                            // now they watch

        // Ben's partner is a computer: when Ben gives up, that team has lost.
        ben.GiveUpLanes();
        await Until(() => { Catch(a.Follow); return a.Follow.Match.Result == 0; }, "Ann has won");
    }

    [Fact]
    public async Task The_match_goes_at_the_slower_of_two_picks()
    {
        var (host, ben, a, b) = await Match();
        Assert.Equal(PlaySpeed.Normal, a.Follow.Pace.Counts);
        host.PickLaneSpeed(PlaySpeed.Instant);
        await Until(() => b.Follow.Pace.Picks.Count == 2 && b.Follow.Pace.Picks[0] == PlaySpeed.Instant, "Ben sees what Ann would like");
        Assert.Equal(PlaySpeed.Normal, b.Follow.Pace.Counts);
        ben.PickLaneSpeed(PlaySpeed.Fast);
        await Until(() => a.Follow.Pace.Counts == PlaySpeed.Fast && b.Follow.Pace.Counts == PlaySpeed.Fast, "both agree on fast");
        int from = a.Start.UpTo;
        Catch(a.Follow);
        from = a.Follow.Match.Now;
        await Task.Delay(1500);
        Catch(a.Follow);
        Assert.InRange(a.Follow.Match.Now - from, 16, 45);                                                     // about 30, never the 15 of the normal speed on a free computer
    }

    [Fact]
    public async Task The_host_says_whether_guard_points_are_pips()
    {
        var host = Host();
        host.GoTo(LobbyStep.Lanes);
        Assert.True(host.State.LaneSaved);
        host.SetLaneDeck(LaneDeck.Starter() with { Guards = [] });
        Assert.Null(host.StartLanes("ice", 3));
        Assert.Equal(LaneRules.MostPips, (await Next<LobbyEvent.LanesBegan>(host)).Follow.Match.Side(0).Pips);
        host.GiveUpLanes();
        host.LeaveLanes();
        host.SetLaneSaved(false);
        Assert.Null(host.StartLanes("ice", 3));
        Assert.Equal(LaneRules.FirstPips, (await Next<LobbyEvent.LanesBegan>(host)).Follow.Match.Side(0).Pips);
    }

    [Fact]
    public void What_the_host_sends_is_looked_at_first()
    {
        var fine = new LaneStart(1, 5, "ice", [new LaneSeat(0, "Ann", LaneDeck.Starter()), new LaneSeat(null, "Computer", LaneDeck.Starter("ice"))], [new LanePut(3, 0, 1, 2), new LanePut(9, 1, -1, 0)], 9);
        Assert.True(GuestLobby.IsSane(fine, LaneKit.Pack));
        Assert.True(GuestLobby.IsSane(fine with { Past = [new LanePut(3, 0, 5, 14, 9)] }, LaneKit.Pack));     // a side spell at duel 14
        foreach (var bad in new LaneStart?[]
        {
            null, fine with { Seats = null! }, fine with { Seats = [null!, fine.Seats[1]] }, fine with { Seats = [fine.Seats[0]] }, fine with { Seats = [.. fine.Seats, .. fine.Seats] }, fine with { Place = null! }, fine with { Past = null! }, fine with { Past = [null!] }, fine with { UpTo = -1 }, fine with { UpTo = 1_000_000 },
            fine with { Past = [new LanePut(3, 2, 1, 2)] }, fine with { Past = [new LanePut(3, 0, 6, 2)] }, fine with { Past = [new LanePut(3, 0, 5, -1)] }, fine with { Past = [new LanePut(3, 0, 1, 3)] }, fine with { Past = [new LanePut(9, 0, 1, 1), new LanePut(3, 0, 1, 1)] },
            fine with { Seats = [new LaneSeat(0, "", LaneDeck.Starter()), fine.Seats[1]] }, fine with { Seats = [new LaneSeat(0, "Ann", null!), fine.Seats[1]] }, fine with { Seats = [new LaneSeat(0, "Ann", new LaneDeck(null!, null!, null!)), fine.Seats[1]] },
            fine with { Seats = [new LaneSeat(0, "Ann", LaneDeck.Starter() with { Monsters = [] }), fine.Seats[1]] }, fine with { Seats = [new LaneSeat(0, "Ann", LaneDeck.Starter() with { Spells = null! }), fine.Seats[1]] },
        })
            Assert.False(GuestLobby.IsSane(bad, LaneKit.Pack));
    }
}
