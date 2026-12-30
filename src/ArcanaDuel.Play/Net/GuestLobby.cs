using System.Net.Sockets;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>The lobby at the computer of somebody who joined one.</summary>
public sealed partial class GuestLobby : Lobby
{
    private readonly Peer _line;
    private readonly TaskCompletionSource<string?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string _name;
    private int _id = -1;
    private string? _school;        // what this person picked last
    private bool _picked;
    private int _picks;             // how many clicks went to the host
    private bool _joined;
    private bool _inDuel;           // from the start of a duel until the screen says it is done
    private string? _whyClosed;
    private bool _byHost;                       // the host said goodbye: no lost line
    private string _address = "";
    private KeptPlace? _back;                   // the place this person asked for when they joined
    private PlaceStore? _places;

    // ---- [F1] the pool-transfer barrier: the incoming run waits here until RogueGo, so a guest that cannot read the host's pools never begins ----
    /// <summary>A run that has been received and verified, waiting for the host's <see cref="NetMessage.RogueGo"/> to begin. Null when none is pending.</summary>
    private sealed class PendingRun
    {
        public required int Run { get; init; }
        public required int Seed { get; init; }
        public required RoguelikeMode Mode { get; init; }
        public required IReadOnlyList<int> Roster { get; init; }
        public required ContentPack RunPack { get; init; }
        public IReadOnlyList<NetMessage.RogueSave>? Saves { get; init; }   // [F3/G20] a RESUME: the travelled saved runs, restored when the run begins on RogueGo
        public int Floor { get; init; } = 1;                               // [task 7.8] where all start, and what each bought
        public IReadOnlyList<NetMessage.RogueTake>? Takes { get; init; }
    }
    private PendingRun? _pending;
    private readonly List<RunUpgrades> _asked = new();                      // [task 7.8] what this player chose since the last run: the host can not make them pay for more
    private readonly Dictionary<int, string> _poolParts = new();   // chunk index -> data, for the run the chunks belong to
    private int _poolRun = -1;                                      // which run _poolParts are for

    // ---- [task 6.4] gear in duels ----
    private readonly Dictionary<string, ContentPack> _gearFiles;     // the run packs of the host's gear files this computer has, by hash
    private readonly Dictionary<string, string> _sentGear = new();                      // by school, as text

    /// <summary>[task 7.7] This player's place in the run that is on, to come back with after a lost line. Null before a run, and when it is over.</summary>
    public KeptPlace? Kept { get; private set; }

    private bool _fled;         // [task 7.9] this player fled the party's fight that is on
    /// <summary>[task 7.7] The host gave the place of a run back: a <see cref="LobbyEvent.RogueReturned"/> follows. False for everybody who joined as new.</summary>
    public bool IsBack { get; private set; }

    public override int MyId => _id;

    /// <summary>Sends the host this person's sets, those of a school (or of every school) only when they are others than the last ones sent.</summary>
    public override void WearGear(DuelGear gear)
    {
        ArgumentNullException.ThrowIfNull(gear);
        lock (Gate)
        {
            if (IsClosed) return;
            Mine = gear;
            foreach (string school in DuelSetup.Schools.Append(GearSets.Every))
            {
                var sets = gear.Sets.Where(s => s.School == school && !s.IsEmpty).OrderBy(s => s.Level).Select(s => new GearSet(school, s.Level, s.BySlot)).ToArray();
                string text = string.Join(";", sets.Select(s => $"{s.Level}:{string.Join(",", s.BySlot.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value))}"));
                if (text == _sentGear.GetValueOrDefault(school, "")) continue;
                _sentGear[school] = text;
                _line.Send(new NetMessage.MyGear(school, sets));
            }
        }
    }

    /// <summary>The host's duel needs the gear of this file: says whether this computer has it. That may be the file it got last time, its own or the one inside the game; else the host sends it.</summary>
    private void OnGearFile(NetMessage.GearFile file)
    {
        if (file.Hash is not { Length: > 0 and <= 100 }) return;
        IReadOnlyDictionary<int, string>? parts = null;
        lock (Gate)
        {
            if (file.Chunks > 0 && _poolRun == file.Id) { parts = new Dictionary<int, string>(_poolParts); _poolParts.Clear(); _poolRun = -1; }
            if (_gearFiles.ContainsKey(file.Hash)) { _line.Send(new NetMessage.HaveGear(file.Hash, true)); return; }
        }
        // Reading a file takes a moment: not with the lock held.
        bool Is(byte[]? bytes) => bytes is not null && string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), file.Hash, StringComparison.OrdinalIgnoreCase);
        byte[]? bytes = file.Chunks > 0 ? parts is null ? null : RoguePoolChunks.Reassemble(parts, file.Chunks) : GearFile?.Invoke();
        if (file.Chunks == 0 && !Is(bytes)) bytes = SampleContent.DefaultRoguePoolBytes;
        var made = Is(bytes) ? RunPools.FromBytes(bytes!) : null;
        lock (Gate)
        {
            if (IsClosed) return;
            if (made is { } pack) _gearFiles[file.Hash] = pack.RunPack;
            else if (file.Chunks > 0) Tell(new LobbyEvent.News("The gear of the host's game could not be read."));
            _line.Send(new NetMessage.HaveGear(file.Hash, made is not null));
        }
    }

    /// <summary>The pack to build a duel of the host with, or null when this computer lacks something its wizards wear. Call with the lock held.</summary>
    private ContentPack? PackOf(DuelPlan plan, string? gear, ContentPack without)
    {
        var pack = gear is null ? without : _gearFiles.TryGetValue(gear, out var runPack) ? GearSets.PackFor(Pack, runPack) : null;
        return pack is not null && DuelSetup.HasGear(pack, plan) ? pack : null;
    }

    private GuestLobby(ContentPack pack, TcpClient client, string name)
        : base(pack, new LobbyState(DuelFormat.PvE, 1, Difficulty.Medium, Array.Empty<LobbyPerson>()))
    {
        _name = name;
        _gearFiles = new() { [HostGear.BuiltIn] = pack };
        _line = new Peer(client, (_, m) => OnMessage(m), _ => OnClosed()) { Name = "The host" };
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
        CancellationToken cancel = default, TimeSpan? patience = null, string? badge = null, IReadOnlyDictionary<string, string>? looks = null, KeptPlace? back = null, PlaceStore? places = null, int reached = 1)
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
            lobby = new GuestLobby(pack, client, name) { _address = address.Trim(), _back = back, _places = places };
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or InvalidOperationException)
        {
            client.Dispose();
            cancel.ThrowIfCancellationRequested();
            if (back is not null && ex is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
            {
                places?.Forget(back);          // the computer is there and the lobby is not
                return (null, $"{back.Host}'s game is not open any more, so the {(back.Lanes ? "match" : "run")} is over.");
            }
            return (null, ex is SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData }
                ? $"There is no computer called {at.Host}."
                : $"Nobody answers at {at.Host}. Is the host's lobby open, are you both in the same Hamachi network, and did the host let WizardsDuel through the Windows firewall?");
        }

        lobby._line.Open();
        lobby._line.Send(new NetMessage.Hello(GameStamp.Value, name, school, badge, looks) { Place = back?.Secret, Reached = reached });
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
            _line.Send(new NetMessage.Pick(me.School, me.Place, me.Ready, MyDeck, MyWizards, me.DraftReady, me.Team) { Reached = me.Reached, Take = me.Take, Number = ++_picks });
            if (me.Take is { } take && !_asked.Contains(take)) _asked.Add(take);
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
            if (Kept is { Lanes: true }) RunEnded();               // whoever goes on purpose has given the match up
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
                lock (Gate)
                {
                    (_id, Now, _joined) = (w.You, w.Lobby, true);
                    IsBack = w.Back && _back is not null;
                    if (IsBack) Kept = _back;
                    else if (_back is not null) _places?.Forget(_back);          // the host has no such place (any more)
                }
                _answer.TrySetResult(null);
                break;

            case NetMessage.Refused r:
                string no = string.IsNullOrWhiteSpace(r.Why) ? "The host said no." : r.Why.Length > 200 ? r.Why[..200] : r.Why;
                if (_joined) (_whyClosed, _byHost) = (no, true);          // [task 7.7] this player is back from somewhere else, or somebody else has the place of that name
                _answer.TrySetResult(no);
                break;

            case NetMessage.LobbyIs l when _joined:
                if (!IsSane(l.Lobby) || l.Lobby.People.All(p => p.Id != _id)) return;
                lock (Gate)
                {
                    foreach (var p in l.Lobby.People.Where(p => Now.People.All(o => o.Id != p.Id))) Tell(new LobbyEvent.News((Rogue?.PartyIds ?? Contest?.PartyIds)?.Contains(p.Id) == true ? $"{p.Name} is back." : $"{p.Name} joined."));
                    foreach (var p in Now.People.Where(p => l.Lobby.People.All(o => o.Id != p.Id))) Tell(new LobbyEvent.News($"{p.Name} left."));
                    // This may be older than the last pick here. The school is this person's own to say, so the old one never comes back.
                    // The rest stays as it was clicked until the host has heard of the last click; then what the host says counts.
                    var own = Now.People.FirstOrDefault(p => p.Id == _id);
                    var told = _picked ? l.Lobby with { People = l.Lobby.People.Select(p => p.Id == _id ? p with { School = _school } : p).ToArray() } : l.Lobby;
                    var mine = told.People.First(p => p.Id == _id);
                    Now = _picked && own is not null && mine.Heard != _picks
                        ? Apply(told, mine with { Place = own.Place, Ready = own.Ready, DraftReady = own.DraftReady, Team = own.Team, Reached = own.Reached, Take = own.Take })
                        : told;
                    LanesMayBeOver(Now);
                    Tell(new LobbyEvent.Changed());
                }
                break;

            case NetMessage.GearFile gf when _joined: OnGearFile(gf); break;

            case NetMessage.GearLeftOut gl when _joined:
                lock (Gate)
                {
                    LeftOut = (gl.Ids ?? Array.Empty<string>()).OfType<string>().Take(100).ToArray();
                    Tell(new LobbyEvent.Changed());
                }
                break;

            case NetMessage.Start s when _joined:
                lock (Gate)
                {
                    if (IsClosed) return;
                    bool rogueFight = Rogue is { Phase: RoguePhase.Fighting } || Contest is { Phase: ContestPhase.Dueling };
                    ContentPack? pack = null;
                    if (_inDuel || !IsSane(s.Plan, rogueFight) || !s.Plan.People.Contains(s.You) || !PlayerName.Same(s.Plan.At(s.You).Person, _name)
                        || (pack = PackOf(s.Plan, s.Gear, rogueFight ? RunCards : Pack)) is null)
                    {
                        _whyClosed = "The host started a duel that this version does not understand.";
                        ThreadPool.QueueUserWorkItem(_ => _line.Dispose());      // not here: this is the line's own thread
                        return;
                    }
                    _inDuel = true;
                    StopWatchingLocked(tellHost: false);        // the host stops sending it
                    // E9/W7: if this computer's run has reached a fight (the host sent the resolved path first, then this Start), it is the party's shared co-op fight.
                    // E9/W10: likewise a competitive PvP round seats a duel after the host sent its RoguePairing (so Contest is already Dueling when this Start arrives).
                    // [bugfix] A rogue/contest fight is built on the RUN's pack (RunCards), not the built-in Pack: a seat may wear pool-only gear that only the run pack holds, so the
                    // built-in pack would throw resolving it. Lobby PvP/drafts/tournaments keep the built-in Pack. Computed before the NetDuel so both the pack and the event agree.
                    Duel = new NetDuel(pack, s.Duel, s.Plan, s.You, _line.Send, inStep: rogueFight && Rogue is not null);
                    Tell(rogueFight
                        ? new LobbyEvent.RogueFightStarting(Duel.Session, s.Plan, s.You)
                        : new LobbyEvent.DuelStarted(Duel.Session, s.Plan, s.You));
                }
                break;

            case NetMessage.Watching w when _joined:
                DuelSession? session = null;
                string title = "";
                lock (Gate)
                {
                    if (IsClosed || _inDuel || _wantWatch != w.Duel || !IsSane(w.Plan, Rogue is not null || Contest is not null)) return;
                    bool runOn = Rogue is { Phase: not RoguePhase.Over } || Contest is { Phase: not ContestPhase.Over };       // a PvP duel of a run is on the run's cards, as for the wizards who fight it
                    if ((PackOf(w.Plan, w.Gear, runOn ? RunCards : Pack) ?? PackOf(w.Plan, w.Gear, RunCards)) is not { } seen) return;
                    StopWatchingLocked(tellHost: false);
                    session = WatchFrom(seen, w.Plan, w.Past, inStep: Rogue is { Phase: RoguePhase.Fighting });
                    _watching = (w.Duel, session);
                    title = Now.Live?.FirstOrDefault(l => l.Id == w.Duel)?.Title ?? "A duel";
                }
                Tell(new LobbyEvent.Watching(session, title));
                break;

            case NetMessage.Choice c: ForDuel(c.Duel, c); break;
            case NetMessage.Gone g: ForDuel(g.Duel, g); break;
            case NetMessage.Away a: ForDuel(a.Duel, a); break;
            case NetMessage.BackIn b: ForDuel(b.Duel, b); break;
            case NetMessage.Print p: ForDuel(p.Duel, p); break;
            case NetMessage.Disagree d: ForDuel(d.Duel, d); break;
            case NetMessage.Tentative t: ForDuel(t.Duel, t); break;        // item 12: a teammate's tentative pick (preview)
            case NetMessage.Retract r: ForDuel(r.Duel, r); break;
            case NetMessage.Locked l: ForDuel(l.Duel, l); break;           // the host's one authoritative set for a side
            case NetMessage.TakeBackRefused tr: ForDuel(tr.Duel, tr); break;
            case NetMessage.TakeBackTaken tt: ForDuel(tt.Duel, tt); break;

            case NetMessage.SpeedAsked a when _joined: SpeedSaid(a.Duel, a); break;
            case NetMessage.SpeedSettled s when _joined: SpeedSaid(s.Duel, s); break;
            case NetMessage.SpeedsDiffer d when _joined: SpeedSaid(d.Duel, d); break;

            case NetMessage.Said said when _joined:
                if (said.Line is { } line && Enum.IsDefined(line.Channel) && CleanChat(line.Text) == line.Text && PlayerName.Clean(line.From, out _) == line.From
                    && line.Team is 0 or 1 && line.Duel >= 0)
                    Heard(line);
                break;

            case NetMessage.RoguePool rpl when _joined:     // F1: a chunk of the host's pool bytes; buffer it until RogueStart reassembles them
                lock (Gate)
                {
                    if (_poolRun != rpl.Run) { _poolRun = rpl.Run; _poolParts.Clear(); }
                    if (rpl.Chunk >= 0 && rpl.Data is not null) _poolParts[rpl.Chunk] = rpl.Data;
                }
                break;

            case NetMessage.RogueStart rs when _joined:     // F1: distribute+verify phase — rebuild the host's run pack from the chunks, store the run as pending, and reply RogueReady (never begin yet)
                HandleRogueStart(rs);
                break;

            case NetMessage.RogueGo rgo when _joined:       // F1: commit phase — every computer verified; begin the pending run with its stored run pack
                lock (Gate)
                    if (!IsClosed && _pending is { } p && p.Run == rgo.Run && Rogue is null or { Phase: RoguePhase.Over } && Contest is null or { Phase: ContestPhase.Over })
                    {
                        Rogue = null;                       // P5b: a finished run makes room for the next one in the same lobby
                        Contest = null;
                        if (p.Mode == RoguelikeMode.Coop) BeginRogueLocal(p.Run, p.Seed, p.Roster, p.RunPack, p.Saves, p.Floor, p.Takes);
                        else BeginContestLocal(p.Run, p.Seed, p.Roster, p.RunPack, p.Saves, p.Floor, p.Takes);
                        _asked.Clear();
                        _pending = null;
                        if (rgo.Place is { Length: > 0 and <= 200 } secret)
                        {
                            Kept = new KeptPlace { Address = _address, Run = p.Run, Secret = secret, Player = _name, Host = Now.People.First(x => x.IsHost).Name, SinceUtc = DateTime.UtcNow };
                            _places?.Save(Kept);
                        }
                    }
                break;

            case NetMessage.RogueReturn rrt when _joined && IsBack:      // [task 7.7] everything is here: this computer stands where the others stand
                TakeReturn(rrt);
                break;

            case NetMessage.RogueBack rb when _joined:
                lock (Gate)
                    if (Rogue?.Run == rb.Run || Contest?.Run == rb.Run) ApplyRogueBack(rb.Player);
                break;

            case NetMessage.RogueFight rf when _joined && rf is { Health: not null, Mana: not null, Fled: not null }:      // this player fled the fight, or came back during it, and only watched it
                lock (Gate)
                    if (Rogue is { Phase: RoguePhase.Fighting } fought && fought.Run == rf.Run && (_fled || !_inDuel))
                    {
                        _fled = false;
                        fought.Redo(rf);
                        OfferRogueStep();
                    }
                break;

            case NetMessage.RogueAbort rab when _joined:    // F1: a computer could not match the host's pools; drop the pending run and show why
                bool hadPending;
                lock (Gate) { hadPending = _pending is { } p && p.Run == rab.Run; if (hadPending) _pending = null; _poolParts.Clear(); _poolRun = -1; }
                // Only a guest that was WAITING (had the run pending) shows the host's relayed reason: the guest that itself failed to read the pools already surfaced its own
                // precise message in HandleRogueStart and never stored a pending run, so suppressing here keeps it from showing a second, vaguer abort dialog.
                if (hadPending) Tell(new LobbyEvent.RogueAborted(CleanChat(rab.Why) ?? "The run could not start."));
                break;

            case NetMessage.RogueChoice rc when _joined:    // the host's resolved party path (move the whole party), or a host-stamped per-player reward/chest pick (apply to that player)
                lock (Gate)
                    if (Rogue is { } r && r.Run == rc.Run)
                    {
                        if (rc.Kind == RogueChoiceKind.Path
                            && int.TryParse(rc.Picked, System.Globalization.CultureInfo.InvariantCulture, out int node))
                            ApplyRoguePath(node);
                        else if (rc.Kind != RogueChoiceKind.Path)
                        {
                            if (rc.Player == MyId) _open.Take(new OpenChoice(rc.Kind, rc.Picked));
                            r.PickReward(rc.Player, rc.Kind, rc.Picked);
                            Tell(new LobbyEvent.RogueChanged(r.ViewFor(MyId)));
                            AfterNodeChoice();          // [W8] the host-stamped Leave (or the last player's) advances the readiness gate here too
                        }
                    }
                break;

            case NetMessage.RogueVoteSeen rvs when _joined:  // P1: the host accepted a player's path vote; note it and tell the screen so it draws the marker
                lock (Gate)
                    if (Rogue is { } rv && rv.Run == rvs.Run)
                    {
                        rv.NoteSeenVote(rvs.Player, rvs.NodeId);
                        if (rv.Phase == RoguePhase.Choosing) Tell(new LobbyEvent.RogueChanged(rv.ViewFor(MyId)));   // a guest still finishing the last fight tells nothing: the vote page will carry it
                    }
                break;

            case NetMessage.RogueLeft rl when _joined:       // task 7.2: somebody left the run; nobody waits for them any more
                lock (Gate)
                    if (Rogue?.Run == rl.Run || Contest?.Run == rl.Run) ApplyRogueLeft(rl.Player);
                break;

            case NetMessage.RoguePairing rpa when _joined:  // E9/W10: the host's authoritative PvP pairing; enter the dueling phase (the duels' Start messages follow)
                lock (Gate)
                    if (Contest is { } c && c.Run == rpa.Run)
                        ApplyContestPairing(rpa.Round, new RunPvPPairing(rpa.Duels.Select(d => ((int)d.A, (int)d.B)).ToArray(), rpa.OddOneOut));
                break;

            case NetMessage.RogueProgress rpr when _joined: // E9/W10: a host-stamped progress report; apply to that player on this computer (scoreboard + gate + seat)
                lock (Gate)
                    if (Contest is { } c && c.Run == rpr.Run)
                        ApplyContestProgress(rpr.Player, rpr.ReachedRound, rpr.Score, rpr.Save, rpr.RunOver);
                break;

            case NetMessage.RogueResult rre when _joined:   // E9/W10: a host-relayed PvP result; record it here (idempotent for the duel this computer fought itself)
                lock (Gate)
                    if (Contest is { } c && c.Run == rre.Run)
                        ApplyContestResult(rre.Winner, rre.Loser, rre.Odd, rre.OddWon);
                break;

            case NetMessage.RogueBoonPick rbp when _joined: // E9/W10: a host-stamped boon pick; apply to the chooser's pair opponent on this computer
                lock (Gate)
                    if (Contest is { } c && c.Run == rbp.Run)
                        ApplyContestBoonPick(rbp.Chooser, rbp.BoonId);
                break;

            case NetMessage.RogueBoonVote rbv when _joined: // E9/W10: a host-stamped boon vote for the odd one out; tally it here
                lock (Gate)
                    if (Contest is { } c && c.Run == rbv.Run)
                        ApplyContestBoonVote(rbv.Voter, rbv.Recipient, rbv.BoonId);
                break;

            case NetMessage.LaneBegins or NetMessage.LanePuts or NetMessage.LaneWaits or NetMessage.LaneOver or NetMessage.LanePaces when _joined: OnLanes(message); break;

            case NetMessage.Bye:
                (_whyClosed, _byHost) = ("The host closed the lobby.", true);
                lock (Gate) RunEnded();
                break;
        }
    }

    private protected override void RunEnded()
    {
        if (Kept is { } kept) _places?.Forget(kept);
        Kept = null;
    }

    /// <summary>[task 7.7] The host gave the place back: the run is made here as it stands now. On the line's own thread, so whatever the host relays next waits until it is there. A computer that can not make it is in no
    /// run with the others, so it hangs up.</summary>
    private void TakeReturn(NetMessage.RogueReturn back)
    {
        Dictionary<int, string> parts;
        lock (Gate)
        {
            if (IsClosed || Rogue is not null || Contest is not null) return;
            parts = _poolRun == back.Run ? new(_poolParts) : new();
            _poolParts.Clear();
            _poolRun = -1;
        }
        RunSoFar? start = null;
        RogueSession? coop = null;
        ContestSession? contest = null;
        RogueView? view = null;
        FightSoFar? fight = null;
        int answered = 0;
        try
        {
            var runPack = Pack;
            if (back.PoolHash is { } hash)
                runPack = RoguePoolChunks.Reassemble(parts, back.PoolChunks) is { } pool && RunPools.FromBytes(pool) is { } made && string.Equals(made.Hash, hash, StringComparison.OrdinalIgnoreCase) ? made.RunPack : null;
            var state = back.PoolChunks < 0 ? null : RoguePoolChunks.Reassemble(parts.Where(p => p.Key >= back.PoolChunks).ToDictionary(p => p.Key - back.PoolChunks, p => p.Value), back.StateChunks);
            if (runPack is not null && state is not null && NetMessage.FromBytes<RunSoFar>(state) is { } sent && sent.IsSane(back.Run, MyId))
            {
                start = sent with { Past = null, Contest = null, Fight = null };
                fight = sent.Fight;
                answered = sent.Past?.Count(m => m is NetMessage.RogueChoice { Kind: not RogueChoiceKind.Path } c && c.Player == MyId) ?? 0;
                if (sent.Mode == RoguelikeMode.Coop) view = (coop = sent.Coop(runPack)).ViewFor(MyId);
                else view = (contest = sent.Competitive(runPack)).ViewFor(MyId);
            }
        }
        catch (Exception) { view = null; }          // whatever is wrong with it: it came over the line
        lock (Gate)
        {
            if (IsClosed) return;
            if (view is null)
            {
                (_whyClosed, _byHost) = ("The run could not be read, so you can not go back into it.", true);
                RunEnded();
                ThreadPool.QueueUserWorkItem(_ => _line.Dispose());      // not here: this is the line's own thread
                return;
            }
            (Started, Rogue, Contest) = (start, coop, contest);
            _open.Begin(answered);
            Tell(new LobbyEvent.RogueReturned(view));
            if (coop is not null) OfferRogueStep(); else OfferContestStep();
            // [2026-12-22] Their place in the fight is still theirs: the duel is made here, catches up, and they play on.
            if (fight is { Past: not null, Plan: { } plan, You: var seat } && view.Phase == RoguePhase.Fighting && IsSane(plan, ofRun: true) && plan.People.Contains(seat) && PlayerName.Same(plan.At(seat).Person, _name) && DuelSetup.HasGear(RunCards, plan))
            {
                _inDuel = true;
                Duel = new NetDuel(RunCards, fight.Duel, plan, seat, _line.Send, inStep: true, past: fight.Past, isReturn: true);
                Tell(new LobbyEvent.RogueFightStarting(Duel.Session, plan, seat));
                return;
            }
        }
        // The party fights and this player fled it: they watch until it is over.
        if (view.Phase == RoguePhase.Fighting && coop is not null && State.Live is { Count: > 0 } live) Watch(live[^1].Id);
    }

    /// <summary>[F1] Distribute+verify phase for an incoming run: rebuild the host's run pack from the chunks (or the built-in pack when no pool), store the run as PENDING (do not begin
    /// yet — the run begins only on the host's <see cref="NetMessage.RogueGo"/>), and reply <see cref="NetMessage.RogueReady"/> with the hash it rebuilt (null = could not read → the run
    /// aborts for everyone). The gate is the HOST's hash: nothing here reads a local file or the clock.</summary>
    private void HandleRogueStart(NetMessage.RogueStart rs)
    {
        lock (Gate)
        {
            if (IsClosed) return;
            if (!(Rogue is null or { Phase: RoguePhase.Over }) || !(Contest is null or { Phase: ContestPhase.Over }) || !Enum.IsDefined(rs.Mode))
            {
                _line.Send(new NetMessage.RogueReady(rs.Run, null));               // never silent: the host waits for an answer
                return;
            }
            _open.Begin(0);
            Rogue = null; Contest = null; _pending = null;    // P5b: a finished run makes room for the next

            ContentPack runPack;
            string? replyHash;
            if (rs.PoolHash is { } wantHash)
            {
                var bytes = RoguePoolChunks.Reassemble(_poolParts, rs.Chunks);
                if (bytes is not null && RunPools.FromBytes(bytes) is { } made && string.Equals(made.Hash, wantHash, StringComparison.OrdinalIgnoreCase))
                    (runPack, replyHash) = (made.RunPack, made.Hash);
                else
                {
                    _poolParts.Clear(); _poolRun = -1;
                    _line.Send(new NetMessage.RogueReady(rs.Run, null));           // could not read the host's pools
                    Tell(new LobbyEvent.RogueAborted("The host's card pools could not be read, so the run cannot start."));
                    return;
                }
            }
            else (runPack, replyHash) = (Pack, "builtin");                          // no pool: today's built-in pack

            // [task 7.8] What the host says about the start: a floor, and for each player once what they chose. This player's own must be something they asked for, and their file must still hold it.
            bool sane = rs.Floor is >= 1 and <= 5 && (rs.Takes is null || (rs.Takes.All(t => t is { Take: not null } && RunBank.IsSane(t.Take) && rs.Players.Contains(t.Player)) && rs.Takes.Select(t => t.Player).Distinct().Count() == rs.Takes.Count));
            if (!sane || (rs.Saves is null && rs.Takes?.FirstOrDefault(t => t.Player == _id)?.Take is { } mine
                          && (!_asked.Any(a => (a.Gear || !mine.Gear) && (a.Cards || !mine.Cards) && a.Gold >= mine.Gold) || Purse?.WhyNot(mine, rs.Floor) is not null)))
            {
                _poolParts.Clear(); _poolRun = -1;
                _line.Send(new NetMessage.RogueReady(rs.Run, null) { CanNotPay = sane });
                Tell(new LobbyEvent.RogueAborted(sane ? RunBankText.YouCanNotPay : "The host's start of the run makes no sense to this version."));
                return;
            }

            _poolParts.Clear(); _poolRun = -1;
            _pending = new PendingRun { Run = rs.Run, Seed = rs.Seed, Mode = rs.Mode, Roster = rs.Players, RunPack = runPack, Saves = rs.Saves, Floor = rs.Floor, Takes = rs.Takes };
            _line.Send(new NetMessage.RogueReady(rs.Run, replyHash));
        }
    }

    public override void VotePath(int nodeId)
    {
        int run;
        lock (Gate) { if (IsClosed || Rogue is null) return; run = Rogue.Run; }
        _line.Send(new NetMessage.RoguePathVote(run, nodeId));
    }

    public override void RogueDone(DuelStep.DuelOver? over)
    {
        if (Contest is not null)                // COMPETITIVE (W10): this computer's own PvP duel ended
        {
            NetMessage.RogueResult? result;
            lock (Gate) result = BuildContestResult(over);
            // Host-as-judge (E9-q13/q37): a guest does NOT record its own duel; it reports the result up and the HOST is the single source of truth. The host records + relays its
            // one authoritative copy to EVERY computer (this guest included), which applies it on receipt below. So every computer converges on the host's result even if an
            // underlying read differed — no guest keeps a divergent self-record (the full-suite flake W11 fixed).
            if (result is not null) _line.Send(result);
            DuelDone(over);
            return;
        }
        lock (Gate)
            if (Rogue is { Phase: RoguePhase.Fighting } r)
            {
                var end = EndOf(r, over);
                _fled = over is { Fled: true };                 // [task 7.9] the others fight on: how it ends comes from the host
                _line.Send(end);
                if (!_fled) EndRogueFight(end);                 // the run step from this computer's own finished duel, then the next step is told
            }
        DuelDone(over);                         // tell the host the duel is over (clears InDuel, exactly as an ordinary duel)
        if (over is { Fled: true }) WatchThePartyFight();
    }

    public override void ReportProgress(int reachedRound, PlayerScore score, Run save, bool runOver = false)
    {
        int run;
        lock (Gate) { if (IsClosed || Contest is not { } c) return; run = c.Run; }
        // Send to the host; it stamps this player's id, stores the save, relays to all and applies — this guest applies when the host's copy comes back (never on send), so it applies once.
        _line.Send(new NetMessage.RogueProgress(run, reachedRound, score, save, runOver) { Player = _id });
    }

    public override void PickBoon(string boonId)
    {
        int run, round;
        lock (Gate) { if (IsClosed || Contest is not { } c) return; (run, round) = (c.Run, c.Round); }
        _line.Send(new NetMessage.RogueBoonPick(run, round, boonId) { Chooser = _id });
    }

    public override void VoteBoon(int recipient, string boonId)
    {
        int run, round;
        lock (Gate) { if (IsClosed || Contest is not { } c) return; (run, round) = (c.Run, c.Round); }
        _line.Send(new NetMessage.RogueBoonVote(run, round, recipient, boonId) { Voter = _id });
    }

    public override void PickReward(RogueChoiceKind kind, string pickedId)
    {
        int run;
        lock (Gate)
        {
            if (IsClosed || Rogue is not { } r || kind == RogueChoiceKind.Path || !_open.Add(new OpenChoice(kind, pickedId))) return;
            run = r.Run;
        }
        // Send to the host; it stamps this player's id, relays to all and applies — this guest applies when the host's copy comes back (never on send), so it applies once.
        _line.Send(new NetMessage.RogueChoice(run, 0, kind, pickedId) { Player = _id });
    }

    private readonly OpenChoices _open = new();         // guarded by Gate

    public override string? NotSentYet { get { lock (Gate) return !IsClosed && _open.IsLate ? "Not sent yet: the host does not answer. Wait a moment." : null; } }

    /// <summary>[2026-12-22] What the player did that the host has not answered, also after the line is lost; null when this is no co-op run.</summary>
    public LostChoices? Lost { get { lock (Gate) return Rogue is { } r ? new(r.Run, _open.Answered, _open.Open) : null; } }

    /// <summary>[2026-12-22] Back in the run: sends what was still open when the line was lost and does no harm twice (the last change of the deck). Gives back what the host never heard of and the player has to do again,
    /// if they still want it.</summary>
    public IReadOnlyList<OpenChoice> TakeUp(LostChoices before)
    {
        ArgumentNullException.ThrowIfNull(before);
        OpenChoice[] unheard;
        lock (Gate)
        {
            if (IsClosed || Rogue is not { } r || r.Run != before.Run) return Array.Empty<OpenChoice>();
            unheard = before.Open.Skip(Math.Max(0, _open.Answered - before.Answered)).ToArray();         // the host answers in order, so the first ones are those it did hear
        }
        foreach (var last in unheard.Where(c => c.CanGoAgain).GroupBy(c => c.Kind).Select(g => g.Last())) PickReward(last.Kind, last.Picked);
        return unheard.Where(c => !c.CanGoAgain).ToArray();
    }

    private void ForDuel(int id, NetMessage message)
    {
        NetDuel? duel;
        (int Id, DuelSession Session)? watching;
        lock (Gate) (duel, watching) = (Duel, _watching);
        // Watching comes first: who fled a fight of the party watches the SAME duel, and their own part in it is over.
        if (watching is { } w && w.Id == id) FeedWatched(w.Session, message);
        else if (duel?.Id == id) duel.Take(message);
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

    public override void ShowsAt(PlaySpeed speed) => AboutSpeed(id => new NetMessage.SpeedShown(id, speed));
    public override void PickSpeed(PlaySpeed speed) => AboutSpeed(id => new NetMessage.SpeedPick(id, speed));
    public override void ProposeSpeed(PlaySpeed speed) => AboutSpeed(id => new NetMessage.SpeedWish(id, speed));
    public override void VoteSpeed(bool yes) => AboutSpeed(id => new NetMessage.SpeedVote(id, yes));

    private void AboutSpeed(Func<int, NetMessage> says)
    {
        int id;
        lock (Gate) { if (IsClosed || !_inDuel || Duel is null) return; id = Duel.Id; }
        _line.Send(says(id));
    }

    /// <summary>The host about the speed of my duel, never of one I have left.</summary>
    private void SpeedSaid(int duel, NetMessage message)
    {
        bool mine;
        lock (Gate) mine = _inDuel && Duel?.Id == duel;
        if (mine && SpeedTable.Heard(message) is { } said) Tell(said);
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
            if (!IsClosed) Tell(new LobbyEvent.Closed(_whyClosed ?? "The connection to the host was lost.") { ByHost = _byHost });
            IsClosed = true;
        }
        duel?.LineLost();       // a duel that needs nobody else any more is still shown to its end
    }

    private static bool IsSane(LobbyState? s) =>
        s is { SideSize: >= 1 and <= DuelChoices.MaxSide, People: { Count: >= 1 and <= MaxPeople } } && Enum.IsDefined(s.Format)
        && Enum.IsDefined(s.Step) && s.ModeId == GameModes.IdOf(s.Step)
        // E9: the roguelike sub-mode is a defined value, and it is set only on the roguelike page (null everywhere else).
        && (s.Roguelike is null ? s.Step != LobbyStep.Roguelike : Enum.IsDefined(s.Roguelike.Value) && s.Step == LobbyStep.Roguelike)
        && s.TournamentSize is null or (>= 2 and <= Tournament.MaxEntrants)
        && s.StartFloor is >= 1 and <= 5 && s.People.All(p => p is { Reached: >= 1 and <= 5 } && RunBank.IsSane(p.Take))
        && s.People.All(p => p is not null && PlayerName.Clean(p.Name, out _) is not null && (s.IsPlace(p.Place) || p.Place == LobbyState.NoSeat)
                             && (p.School is null || DuelSetup.IsMainSchool(p.School)) && (p.LaneSchool is null || DuelSetup.IsMainSchool(p.LaneSchool)) && p.Team is null or (>= 0 and < Tournament.MaxEntrants))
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

    /// <param name="ofRun">A duel of a run with others: its wizards play the cards of the run, and a worn deck piece allows more of them. See <see cref="Runs.MostInDeck"/> (task 7.8).</param>
    private bool IsSane(DuelPlan? plan, bool ofRun = false) =>
        plan is { SideA: { Count: >= 1 and <= DuelChoices.MaxSide }, SideB: { Count: >= 1 and <= DuelChoices.MaxSide } } && Enum.IsDefined(plan.Format)
        && plan.Stats is null or { IsSane: true } && plan.HasSaneTurns && DuelSetup.HasCharacters(Pack, plan) && DuelSetup.HasSaneSchools(plan)
        && plan.SideA.Concat(plan.SideB).All(s => s is not null
                                                  && (s.Person is null || PlayerName.Clean(s.Person, out _) is not null) && s.Called is null or { Length: <= 40 }
                                                  && (s.Deck is null || (s.Deck.School == s.School && (ofRun ? DeckRules.IsFine(RunCards, s.Deck, Runs.MostInDeck(RunCards)) : DeckRules.IsFine(Pack, s.Deck)))))
        && plan.HasSaneStart;
}
