using ArcanaDuel.Core;
using ArcanaDuel.Play.Lanes;

namespace ArcanaDuel.Play.Net;

public sealed partial class HostLobby
{
    private LaneTable? _lanes;              // the match that is on
    private LaneDeck? _myLanes;
    private int _lastLanes;
    /// <summary>For tests: after how many seconds of silence a player is waited for.</summary>
    internal double LanesQuietAfter { get; set; } = LaneTable.QuietAfter;

    public override void SetLaneDeck(LaneDeck deck)
    {
        lock (Gate)
        {
            if (IsClosed || !IsFine(deck, LaneCardsPack)) return;
            _myLanes = deck;
            if (Now.LaneDice == 0) Now = Now with { LaneDice = Random.Shared.Next(1, int.MaxValue) };
            Show(0, deck, ready: true);
        }
    }

    private void Show(int id, LaneDeck deck, bool ready) =>
        Change(Now with { People = Now.People.Select(p => p.Id == id ? p with { LaneSchool = deck.School, Lanes = deck, Ready = ready && !p.InDuel } : p).ToArray() });

    /// <summary>How well the computer plays an empty place. Nobody has to say ready again.</summary>
    public void SetLaneDifficulty(Difficulty difficulty)
    {
        lock (Gate) if (!IsClosed && Enum.IsDefined(difficulty) && difficulty != Now.Difficulty && Now.LanesOn is null) Change(Now with { Difficulty = difficulty });
    }

    /// <summary>One against one, or two against two: then whoever watches gets a free place. The guests look again and say ready.</summary>
    public void SetLaneTeams(bool teams)
    {
        lock (Gate)
        {
            if (IsClosed || teams == Now.LaneTeams || Now.LanesOn is not null) return;
            var next = Now with { LaneTeams = teams, People = Now.People.Select(p => p with { Ready = p.IsHost }).ToArray() };
            if (next.Step == LobbyStep.Lanes) next = SeatForLanes(next);
            Change(next);
        }
    }

    /// <summary>One against one: whether guard points that are not spent are pips at the start.</summary>
    public void SetLaneSaved(bool saved)
    {
        lock (Gate) if (!IsClosed && saved != Now.LaneSaved && Now.LanesOn is null) Change(Now with { LaneSaved = saved });
    }

    public override void PickLaneSpeed(PlaySpeed speed)
    {
        lock (Gate) if (_lanes?.PlayerOf(0) is { } player) _lanes.Pick(player, speed);
    }

    /// <summary>Starts a match of Monster Lanes on this island. The computer plays an empty place, as well as the lobby says. Gives the reason when it can not start now, otherwise null.</summary>
    public string? StartLanes(string place, int? seed = null)
    {
        ArgumentNullException.ThrowIfNull(place);
        lock (Gate)
        {
            if (IsClosed) return "The lobby is closed.";
            if (Now.WhyNotStartLanes() is { } why) return why;
            int dice = seed ?? Random.Shared.Next();
            if (seed is not null) Now = Now with { LaneDice = dice };
            bool teams = Now.LaneTeams;
            LaneSeat Seat(int player)
            {
                if (Now.LanePlayers[player] is not { } p)
                    return new LaneSeat(null, "Computer", Now.ComputerLanes(LaneCardsPack, player));
                var deck = (p.IsHost ? _myLanes : _guests.Values.First(g => g.Id == p.Id).Lanes) ?? LaneDeck.Starter();
                return new LaneSeat(p.Id, p.Name, teams ? deck.ForTeam() : deck) { Badge = p.Badge };
            }
            var start = new LaneStart(++_lastLanes, dice, place, Enumerable.Range(0, teams ? 4 : 2).Select(Seat).ToArray(), [], 0) { Saved = !teams && Now.LaneSaved };
            var table = _lanes = new LaneTable(LaneCardsPack, start, Now.Difficulty, Gate, ToldLanes, SaidLanes) { Quiet = QuietAt, Paced = PacedLanes };
            _places.Clear();
            Change(Now with { LanesOn = table.Id, LaneDice = Random.Shared.Next(), People = Now.People.Select(p => table.PlayerOf(p.Id) is null ? p with { Ready = p.IsHost } : p with { Ready = p.IsHost, InDuel = true }).ToArray() });
            foreach (var (peer, guest) in _guests)
            {
                if (!guest.SaidHello) continue;
                (guest.LanesSent, guest.LanesDiffer) = (0, false);
                if (table.PlayerOf(guest.Id) is not null) _places[guest.Id] = new RunPlace { Secret = KeptPlace.NewSecret(), Person = Now.People.First(p => p.Id == guest.Id) };
                SendLanes(peer, guest);
            }
            FollowLanes(table.Start(), null);
            LanesHere!.Pace = table.Pace;
            table.Run();
            return null;
        }
    }

    /// <summary>For how long nothing came from this player, in the seconds of <see cref="LaneTable.QuietAfter"/>. With the lock held.</summary>
    private double? QuietAt(int player)
    {
        if (_lanes?.Seat(player).Person is not { } id) return null;
        foreach (var (peer, guest) in _guests) if (guest.Id == id) return peer.Quiet.TotalSeconds * LaneTable.QuietAfter / LanesQuietAfter;
        return null;
    }

    /// <summary>The whole match as it stands. Call with the lock held.</summary>
    private void SendLanes(Peer peer, Guest guest)
    {
        if (_lanes is null) return;
        guest.LanesSent++;
        peer.Send(new NetMessage.LaneBegins(_lanes.Start(), guest.LanesSent, _places.GetValueOrDefault(guest.Id)?.Secret));
        peer.Send(new NetMessage.LanePaces(_lanes.Id, _lanes.Pace));
        if (_lanes.Waiting is { } wait) peer.Send(new NetMessage.LaneWaits(_lanes.Id, wait));
    }

    /// <summary>The clock went on, or somebody played. With the lock held.</summary>
    private void ToldLanes(int upTo, IReadOnlyList<LanePut> news)
    {
        if (_lanes is not { } table) return;
        foreach (var (peer, guest) in _guests) if (guest.LanesSent > 0) peer.Send(new NetMessage.LanePuts(table.Id, upTo, news));
        LanesHere?.Hear(upTo, news);
        if (table.Match.Result is not null) EndLanes();
    }

    /// <summary>It goes at another speed, or somebody has picked another one. With the lock held.</summary>
    private void PacedLanes(LanePace pace)
    {
        if (_lanes is not { } table) return;
        foreach (var (peer, guest) in _guests) if (guest.LanesSent > 0) peer.Send(new NetMessage.LanePaces(table.Id, pace));
        if (LanesHere is { } here) here.Pace = pace;
    }

    /// <summary>Somebody is waited for, replaced or back. With the lock held.</summary>
    private void SaidLanes(LaneAway away)
    {
        if (_lanes is not { } table) return;
        foreach (var (peer, guest) in _guests) if (guest.LanesSent > 0) peer.Send(new NetMessage.LaneWaits(table.Id, away));
        Tell(new LobbyEvent.LanesWait(away));
    }

    /// <summary>The match is over; with <paramref name="why"/> before its time. Call with the lock held.</summary>
    private void EndLanes(string? why = null)
    {
        if (_lanes is not { } table) return;
        _lanes = null;
        table.Dispose();
        _places.Clear();
        if (why is not null)
        {
            foreach (var (peer, guest) in _guests) if (guest.LanesSent > 0) peer.Send(new NetMessage.LaneOver(table.Id, why));
            Tell(new LobbyEvent.LanesOver(why));
        }
        Change(Now with { LanesOn = null });
    }

    public override void PlayLane(string card, int hand, int lane, int who = 0)
    {
        lock (Gate) if (_lanes?.PlayerOf(0) is { } side) _lanes.Play(side, card, hand, lane, who);
    }

    public override void GiveUpLanes() => GiveUpLanes(0);

    private void GiveUpLanes(int id)
    {
        lock (Gate)
        {
            if (_lanes?.PlayerOf(id) is not { } player) return;
            _places.Remove(id);
            _lanes.GiveUp(player);
        }
    }

    public override void LeaveLanes()
    {
        lock (Gate)
        {
            LanesHere = null;
            BackFromLanes(0);
        }
    }

    private void BackFromLanes(int id)
    {
        GiveUpLanes(id);
        if (Now.Step == LobbyStep.Lanes && Now.People.Any(p => p.Id == id && p.InDuel)) Change(Now with { People = Now.People.Select(p => p.Id == id ? p with { InDuel = false } : p).ToArray() });
    }

    public override void WatchLanes()
    {
        lock (Gate)
        {
            if (_lanes is not { } table) return;
            FollowLanes(table.Start(), null);
            LanesHere!.Pace = table.Pace;
            if (table.Waiting is { } wait) Tell(new LobbyEvent.LanesWait(wait));
        }
    }

    /// <summary>What a guest says about the match. Call with the lock held.</summary>
    private void OnLanes(Peer from, Guest guest, NetMessage message)
    {
        if (message is NetMessage.LaneMine mine)
        {
            if (!IsFine(mine.Deck, LaneCardsPack)) return;
            guest.Lanes = mine.Deck;
            Show(guest.Id, mine.Deck, ready: false);
            return;
        }
        if (message is NetMessage.LaneBack) { BackFromLanes(guest.Id); return; }
        if (_lanes is not { } table) return;
        switch (message)
        {
            case NetMessage.LanePlays p when p.Match == table.Id && p.Card is not null:
                if (table.PlayerOf(guest.Id) is { } side) table.Play(side, p.Card, p.Hand, p.Lane, p.Who);
                break;
            case NetMessage.LaneSpeed v when v.Match == table.Id: if (table.PlayerOf(guest.Id) is { } picks) table.Pick(picks, v.Speed); break;
            case NetMessage.LaneGivesUp g when g.Match == table.Id: GiveUpLanes(guest.Id); break;
            case NetMessage.LaneAsk: SendLanes(from, guest); break;
            case NetMessage.LanePrint p when p.Match == table.Id && p.Copy == guest.LanesSent && !table.Agrees(p.At, p.Value):
                if (guest.LanesDiffer) { if (table.PlayerOf(guest.Id) is not null) EndLanes("The computers do not agree about this match, so it ends without a winner."); break; }
                guest.LanesDiffer = true;
                NetLog.Shared.Write($"Monster Lanes: the board of {Now.People.First(p => p.Id == guest.Id).Name} differs at step {p.At}, so it is sent again.");
                SendLanes(from, guest);
                break;
        }
    }

    /// <summary>Somebody's line is gone. Call with the lock held.</summary>
    private void LanesLost(Guest guest)
    {
        if (_lanes?.PlayerOf(guest.Id) is not { } side) return;
        if (guest.SaidBye) { _places.Remove(guest.Id); _lanes.GiveUp(side); }
        else _lanes.Lost(side);
    }

    /// <summary>Two sit against each other, or four, the others watch. Call with the lock held.</summary>
    private static LobbyState SeatForLanes(LobbyState state)
    {
        LobbyState Move(LobbyState s, LobbyPerson who, Seat to) => s with
        {
            People = s.People.Select(p => p.Id == who.Id ? p with { Place = to } : p.Place == to ? p with { Place = who.Place } : p).ToArray(),
        };
        var host = state.People.First(p => p.IsHost);
        if (host.Place.Position != 0) state = Move(state, host, new Seat(0, 0));
        if (state.LaneTeams)
        {
            // Everybody has a place as long as there is one.
            foreach (var p in state.People.OrderBy(p => p.JoinedAt).ToArray())
            {
                if (state.LanePlayers.Any(q => q?.Id == p.Id)) continue;
                foreach (int player in new[] { 1, 0, 3, 2 })
                    if (state.LanePlayers[player] is null) { state = Move(state, p, LobbyState.LaneSeat(player)); break; }
            }
            return state;
        }
        int other = 1 - state.People.First(p => p.IsHost).Place.Team;
        if (state.At(new Seat(other, 0)) is null && state.People.Where(p => !p.IsHost).OrderBy(p => p.JoinedAt).FirstOrDefault() is { } first) state = Move(state, first, new Seat(other, 0));
        return state;
    }

    /// <summary>Whoever got up from their place gets one again, for the other pages, as long as there is one. Call with the lock held.</summary>
    private static LobbyState SeatAfterLanes(LobbyState state)
    {
        foreach (var p in state.People.Where(p => !state.IsPlace(p.Place)).OrderBy(p => p.JoinedAt).ToArray())
        {
            var seat = state.FirstFree(1, 0) ?? LobbyState.NoSeat;
            state = state with { People = state.People.Select(q => q.Id == p.Id ? q with { Place = seat } : q).ToArray() };
        }
        return state;
    }

    /// <summary>Gives somebody their place in the match again. Call with the lock held.</summary>
    private void GiveBackLanes(Peer from, int id, LobbyPerson was, NetMessage.Hello hello)
    {
        var table = _lanes!;
        var others = Now;
        // Nobody sits down at a place that is played, except while its owner is away.
        if (others.At(was.Place) is { } sits) others = others with { People = others.People.Select(p => p.Id == sits.Id ? p with { Place = LobbyState.NoSeat } : p).ToArray() };
        var person = was with { InDuel = true, Ready = false, Badge = hello.Badge is { Length: > 0 and <= 40 } badge ? badge : null, Looks = hello.Looks };
        var guest = _guests[from] = new Guest { Id = id, SaidHello = true };
        from.Name = person.Name;
        NetLog.Shared.Write($"{person.Name} is back in the match.");
        var next = others with { People = others.People.Append(person).OrderBy(p => p.JoinedAt).ToArray() };
        from.Send(new NetMessage.Welcome(id, next, Back: true));
        Change(next);
        Tell(new LobbyEvent.News($"{was.Name} is back."));
        table.Back(table.PlayerOf(id)!.Value);
        SendLanes(from, guest);
    }
}
