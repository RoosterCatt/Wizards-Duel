using System.Net.Sockets;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Net;

/// <summary>The lobby at the computer of somebody who joined one.</summary>
public sealed class GuestLobby : Lobby
{
    private readonly Peer _line;
    private readonly TaskCompletionSource<string?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string _name;
    private int _id = -1;
    private string? _school;        // what this person picked last
    private bool _picked;
    private bool _joined;
    private bool _inDuel;           // from the start of a duel until the screen says it is done
    private string? _whyClosed;

    public override int MyId => _id;

    private GuestLobby(ContentPack pack, TcpClient client, string name)
        : base(pack, new LobbyState(DuelFormat.PvE, 1, false, Array.Empty<LobbyPerson>()))
    {
        _name = name;
        _line = new Peer(client, (_, m) => OnMessage(m), _ => OnClosed());
    }

    /// <summary>Splits "25.1.2.3", "25.1.2.3:5000" or a computer name. Null with a reason when it is none of these.</summary>
    public static (string Host, int Port)? ParseAddress(string? typed, out string? whyNot)
    {
        whyNot = "Type the address the host sees in their lobby, for example 25.12.34.56.";
        string text = (typed ?? "").Trim();
        int port = DefaultPort;
        int colon = text.LastIndexOf(':');
        if (colon >= 0)
        {
            if (!int.TryParse(text[(colon + 1)..], out port) || port is < 1 or > 65535) return null;
            text = text[..colon];
        }
        if (text.Length == 0 || Uri.CheckHostName(text) is not (UriHostNameType.IPv4 or UriHostNameType.Dns)) return null;
        whyNot = null;
        return (text, port);
    }

    /// <summary>Joins a lobby. Gives the lobby, or the reason in plain words. Throws only when <paramref name="cancel"/> says so.</summary>
    public static async Task<(GuestLobby? Lobby, string? WhyNot)> Join(ContentPack pack, string address, string playerName, string? school,
        CancellationToken cancel = default, TimeSpan? patience = null, string? badge = null, IReadOnlyDictionary<string, string>? looks = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        if (PlayerName.Clean(playerName, out string? why) is not { } name) return (null, why);
        if (ParseAddress(address, out why) is not { } at) return (null, why);

        var limit = patience ?? TimeSpan.FromSeconds(10);
        var client = new TcpClient(AddressFamily.InterNetwork);
        GuestLobby lobby;
        try
        {
            using var clock = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            clock.CancelAfter(limit);
            await client.ConnectAsync(at.Host, at.Port, clock.Token).ConfigureAwait(false);
            lobby = new GuestLobby(pack, client, name);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or InvalidOperationException)
        {
            client.Dispose();
            cancel.ThrowIfCancellationRequested();
            return (null, ex is SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData }
                ? $"There is no computer called {at.Host}."
                : $"Nobody answers at {at.Host}. Is the host's lobby open, are you both in the same Hamachi network, and did the host let WizardsDuel through the Windows firewall?");
        }

        lobby._line.Open();
        lobby._line.Send(new NetMessage.Hello(GameStamp.Value, name, school, badge, looks));
        try { why = await lobby._answer.Task.WaitAsync(limit, cancel).ConfigureAwait(false); }
        catch (TimeoutException) { why = "The other computer answers, but not as a WizardsDuel host."; }
        catch (OperationCanceledException) { lobby.Dispose(); throw; }
        if (why is null) return (lobby, null);
        lobby.Dispose();
        return (null, why);
    }

    private protected override void Want(LobbyPerson me)
    {
        lock (Gate)
        {
            if (IsClosed) return;
            // Shown at once; the host's answer follows and is what counts.
            Now = Apply(Now, me);
            Tell(new LobbyEvent.Changed());
            me = Now.People.First(p => p.Id == _id);
            (_school, _picked) = (me.School, true);
            _line.Send(new NetMessage.Pick(me.School, me.Place, me.Ready, MyDeck, MyWizards, me.DraftReady, me.Team));
        }
    }

    private protected override void Done(int? winner)
    {
        lock (Gate)
        {
            if (!_inDuel) return;
            _inDuel = false;
            if (IsClosed) return;
            Now = Now with { People = Now.People.Select(p => p.Id == _id ? p with { InDuel = false } : p).ToArray() };
            _line.Send(new NetMessage.Done(Duel!.Id, winner));
        }
    }

    public override void Dispose()
    {
        NetDuel? duel;
        lock (Gate)
        {
            if (IsClosed) return;
            IsClosed = true;
            duel = Duel;
        }
        if (duel is { Session.IsRunning: true }) duel.Session.Flee();
        _line.Send(new NetMessage.Bye());
        _line.Dispose();
    }

    private void OnMessage(NetMessage message)
    {
        switch (message)
        {
            case NetMessage.Welcome w when !_joined:
                if (!IsSane(w.Lobby) || w.Lobby.People.All(p => p.Id != w.You))
                {
                    _answer.TrySetResult("The host's answer makes no sense to this version.");
                    return;
                }
                lock (Gate) { _id = w.You; Now = w.Lobby; _joined = true; }
                _answer.TrySetResult(null);
                break;

            case NetMessage.Refused r:
                _answer.TrySetResult(string.IsNullOrWhiteSpace(r.Why) ? "The host said no." : r.Why.Length > 200 ? r.Why[..200] : r.Why);
                break;

            case NetMessage.LobbyIs l when _joined:
                if (!IsSane(l.Lobby) || l.Lobby.People.All(p => p.Id != _id)) return;
                lock (Gate)
                {
                    foreach (var p in l.Lobby.People.Where(p => Now.People.All(o => o.Id != p.Id))) Tell(new LobbyEvent.News($"{p.Name} joined."));
                    foreach (var p in Now.People.Where(p => l.Lobby.People.All(o => o.Id != p.Id))) Tell(new LobbyEvent.News($"{p.Name} left."));
                    // This may be older than the last pick here. The school is this person's own to say, so the old one never comes back.
                    Now = _picked ? l.Lobby with { People = l.Lobby.People.Select(p => p.Id == _id ? p with { School = _school } : p).ToArray() } : l.Lobby;
                    Tell(new LobbyEvent.Changed());
                }
                break;

            case NetMessage.Start s when _joined:
                lock (Gate)
                {
                    if (IsClosed) return;
                    if (_inDuel || !IsSane(s.Plan) || !s.Plan.People.Contains(s.You) || !PlayerName.Same(s.Plan.At(s.You).Person, _name))
                    {
                        _whyClosed = "The host started a duel that this version does not understand.";
                        ThreadPool.QueueUserWorkItem(_ => _line.Dispose());      // not here: this is the line's own thread
                        return;
                    }
                    _inDuel = true;
                    StopWatchingLocked(tellHost: false);        // the host stops sending it
                    Duel = new NetDuel(Pack, s.Duel, s.Plan, s.You, _line.Send);
                    Tell(new LobbyEvent.DuelStarted(Duel.Session, s.Plan, s.You));
                }
                break;

            case NetMessage.Watching w when _joined:
                DuelSession? session = null;
                string title = "";
                lock (Gate)
                {
                    if (IsClosed || _inDuel || _wantWatch != w.Duel || !IsSane(w.Plan)) return;
                    StopWatchingLocked(tellHost: false);
                    session = DuelSession.Watch(Pack, w.Plan);
                    foreach (var m in w.Past) FeedWatched(session, m);
                    _watching = (w.Duel, session);
                    title = Now.Live?.FirstOrDefault(l => l.Id == w.Duel)?.Title ?? "A duel";
                }
                Tell(new LobbyEvent.Watching(session, title));
                break;

            case NetMessage.Choice c: ForDuel(c.Duel, c); break;
            case NetMessage.Gone g: ForDuel(g.Duel, g); break;
            case NetMessage.Print p: ForDuel(p.Duel, p); break;
            case NetMessage.Disagree d: ForDuel(d.Duel, d); break;
            case NetMessage.Tentative t: ForDuel(t.Duel, t); break;        // item 12: a teammate's tentative pick (preview)
            case NetMessage.Retract r: ForDuel(r.Duel, r); break;
            case NetMessage.Locked l: ForDuel(l.Duel, l); break;           // the host's one authoritative set for a side
            case NetMessage.TakeBackRefused tr: ForDuel(tr.Duel, tr); break;
            case NetMessage.TakeBackTaken tt: ForDuel(tt.Duel, tt); break;

            case NetMessage.SpeedAsked a when _joined:      // item 9a: another person of my duel wants a speed; show the prompt
                if (Enum.IsDefined(a.Speed) && PlayerName.Clean(a.From, out _) is { } asker)
                {
                    bool mine;
                    lock (Gate) mine = _inDuel && Duel?.Id == a.Duel;
                    if (mine) Tell(new LobbyEvent.SpeedProposed(asker, a.Speed));
                }
                break;
            case NetMessage.SpeedSettled s when _joined:    // item 9a: the vote is settled for my duel
                if (s.Applied is null || Enum.IsDefined(s.Applied.Value))
                {
                    bool mine;
                    lock (Gate) mine = _inDuel && Duel?.Id == s.Duel;
                    if (mine) Tell(new LobbyEvent.SpeedSettled(s.Applied));
                }
                break;

            case NetMessage.Said said when _joined:
                if (said.Line is { } line && Enum.IsDefined(line.Channel) && CleanChat(line.Text) == line.Text && PlayerName.Clean(line.From, out _) == line.From
                    && line.Team is 0 or 1 && line.Duel >= 0)
                    Heard(line);
                break;

            case NetMessage.Bye:
                _whyClosed = "The host closed the lobby.";
                break;
        }
    }

    private void ForDuel(int id, NetMessage message)
    {
        NetDuel? duel;
        (int Id, DuelSession Session)? watching;
        lock (Gate) (duel, watching) = (Duel, _watching);
        if (duel?.Id == id) duel.Take(message);
        else if (watching is { } w && w.Id == id) FeedWatched(w.Session, message);
    }

    public override int? ChatDuel { get { lock (Gate) return _inDuel ? Duel?.Id : _watching?.Id; } }

    public override bool CanTeamChat { get { lock (Gate) return _inDuel && !IsClosed; } }

    /// <summary>Goes to the host, which sends it back to everybody who may read it, this person too.</summary>
    public override void Say(ChatChannel channel, string text)
    {
        if (CleanChat(text) is not { } clean) return;
        lock (Gate) if (IsClosed || !_joined) return;
        _line.Send(new NetMessage.Say(channel, clean));
    }

    private int? _wantWatch;
    private (int Id, DuelSession Session)? _watching;

    public override void Watch(int duel)
    {
        lock (Gate)
        {
            if (IsClosed || _inDuel) return;
            _wantWatch = duel;
        }
        _line.Send(new NetMessage.Watch(duel));
    }

    public override void StopWatching()
    {
        lock (Gate) StopWatchingLocked(tellHost: true);
    }

    public override void ProposeSpeed(PlaySpeed speed)
    {
        int id;
        lock (Gate) { if (IsClosed || !_inDuel || Duel is null) return; id = Duel.Id; }
        _line.Send(new NetMessage.SpeedWish(id, speed));
    }

    public override void VoteSpeed(bool yes)
    {
        int id;
        lock (Gate) { if (IsClosed || !_inDuel || Duel is null) return; id = Duel.Id; }
        _line.Send(new NetMessage.SpeedVote(id, yes));
    }

    private void StopWatchingLocked(bool tellHost)
    {
        _wantWatch = null;
        if (_watching is not { } w) return;
        w.Session.Dispose();
        _watching = null;
        if (tellHost) _line.Send(new NetMessage.Unwatch(w.Id));
    }

    private void OnClosed()
    {
        _answer.TrySetResult("The other computer hung up.");
        NetDuel? duel;
        lock (Gate)
        {
            duel = Duel;
            if (!IsClosed) Tell(new LobbyEvent.Closed(_whyClosed ?? "The connection to the host was lost."));
            IsClosed = true;
        }
        duel?.LineLost();       // a duel that needs nobody else any more is still shown to its end
    }

    private static bool IsSane(LobbyState? s) =>
        s is { SideSize: >= 1 and <= DuelChoices.MaxSide, People: { Count: >= 1 and <= MaxPeople } } && Enum.IsDefined(s.Format)
        && Enum.IsDefined(s.Step) && s.ModeId == GameModes.IdOf(s.Step)
        && s.TournamentSize is null or (>= 2 and <= Tournament.MaxEntrants)
        && s.People.All(p => p is not null && PlayerName.Clean(p.Name, out _) is not null && (s.IsPlace(p.Place) || p.Place == LobbyState.NoSeat)
                             && (p.School is null || DuelSetup.IsMainSchool(p.School)) && p.Team is null or (>= 0 and < Tournament.MaxEntrants))
        // Seated people each hold their own place; unseated people (E6a) all share NoSeat, so the distinctness rule is checked among the seated only.
        && s.People.Where(p => s.IsPlace(p.Place)).Select(p => p.Place).Distinct().Count() == s.People.Count(p => s.IsPlace(p.Place))
        && s.Tournament is null or { IsSane: true } && (s.Standing is null || IsSane(s.Standing));

    /// <summary>Internal (not private) so a test can check it directly (as with the host's seed seams). A team <see cref="TournamentState"/>
    /// (0.8.4.3, GI-GL) is accepted when every team entrant's members are sound; a solo state keeps today's shape.</summary>
    internal static bool IsSane(TournamentState t) =>
        t is { Rules.IsSane: true, Entrants: { Count: >= 2 and <= Tournament.MaxEntrants }, Matches.Count: <= 200 }
        && t.Entrants.All(e => e is not null && e.Name is { Length: > 0 and <= 40 } && IsSaneEntrant(e, t.Rules))
        && t.Entrants.Select(e => e.Id).Distinct().Count() == t.Entrants.Count
        && t.Matches.All(m => m is not null && t.Find(m.A) is not null && (m.B is null || t.Find(m.B) is not null));

    /// <summary>A solo entrant keeps today's shape (its own schools, null members). A team entrant (0.8.4.3, GI-GL) has no own schools and exactly
    /// <see cref="TournamentRules.TeamSize"/> members, each with a sound name, distinct id and a school per life (empty with random wizards).</summary>
    private static bool IsSaneEntrant(Entrant e, TournamentRules rules) =>
        e.Members is null
            ? e.Schools is not null && e.Schools.All(DuelSetup.IsMainSchool)
            : rules.TeamSize > 1 && e.Schools.Count == 0 && e.Members.Count == rules.TeamSize
              && e.Members.All(m => m is { Name: { Length: > 0 and <= 40 }, Schools: not null }
                                    && m.Schools.All(DuelSetup.IsMainSchool) && m.Schools.Count == (rules.RandomWizards ? 0 : rules.Lives))
              && e.Members.Select(m => m.Id).Distinct().Count() == e.Members.Count;

    private bool IsSane(DuelPlan? plan) =>
        plan is { SideA: { Count: >= 1 and <= DuelChoices.MaxSide }, SideB: { Count: >= 1 and <= DuelChoices.MaxSide } } && Enum.IsDefined(plan.Format)
        && plan.Stats is null or { IsSane: true } && plan.HasSaneTurns && DuelSetup.HasCharacters(Pack, plan)
        && plan.SideA.Concat(plan.SideB).All(s => s is not null && (s.School is null || DuelSetup.IsMainSchool(s.School))
                                                  && (s.Person is null || PlayerName.Clean(s.Person, out _) is not null) && s.Called is null or { Length: <= 40 }
                                                  && (s.Deck is null || (s.Deck.School == s.School && DeckRules.IsFine(Pack, s.Deck))));
}
