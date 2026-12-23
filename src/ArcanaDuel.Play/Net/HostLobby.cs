using System.Net;
using System.Net.Sockets;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>The lobby at the computer that opened it. It takes guests in, keeps the one true <see cref="LobbyState"/>, starts duels and passes
/// each person's choices on to the others, also while its own person has already left the duel.</summary>
public sealed class HostLobby : Lobby
{
    private const int MaxLines = MaxPeople + 8;                // with a few that have not said who they are yet
    internal static TimeSpan HelloLimit { get; set; } = TimeSpan.FromSeconds(10);
    /// <summary>Item 9a: how long the other people have to all agree to a proposed speed before it is kept (user: 15 s). Settable for tests.</summary>
    internal static TimeSpan SpeedVoteTime { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>[playtest 0.8.4.4, item 3: up to a minute] How long a co-op fight waits for somebody whose line was lost, before the computer plays for them. Settable for tests.</summary>
    internal TimeSpan FightWaits { get; set; } = TimeSpan.FromSeconds(60);

    private sealed class Guest
    {
        public required int Id { get; init; }
        public bool SaidHello;
        public bool SaidBye;
        public Hosted? In;          // the duel that is going on
        public Seat At;             // the place there
        public Deck? Deck;
        public IReadOnlyList<WizardChoice> Wizards = Array.Empty<WizardChoice>();
        public readonly DateTime Since = DateTime.UtcNow;
        // [task 6.4]
        public readonly Dictionary<string, IReadOnlyList<GearSet>> Sets = new();       // by school
        public readonly HashSet<string> HasGear = new(), Asked = new(), SentGear = new();     // the gear files (HostGear.Hash) this computer has said it has / was asked about and has not settled / was sent
        public IReadOnlyList<string> LeftOut = Array.Empty<string>();
        public LeftOutKey? LeftOutFor;
        public int? WantsToWatch;                                                       // a duel whose gear file is on its way
        public bool WaitsForTheEnd;                                                     // [task 7.7] came back during the party's fight, so their computer has to be told how it ended
    }

    /// <summary>A duel that people of this lobby fight. A tournament has several at the same time, and the host need not be in one.</summary>
    private sealed class Hosted
    {
        public required int Id { get; init; }
        public required DuelPlan Plan { get; init; }
        public volatile Peer[] Peers = Array.Empty<Peer>();     // read without a lock on the engine thread
        public NetDuel? Here;                                   // at this computer
        public Tournament.Duel? Match;
        public int StillIn;                                     // people who have not come back
        public required string Title { get; init; }
        public readonly List<NetMessage> Past = new();          // every choice and leave so far, for those who come to watch later
        public readonly List<Peer> Watchers = new();
        public DuelSession? HereWatch;                          // the host watches it
        public required Dictionary<int, int> Teams { get; init; }             // the side of each person who fights it, also after they left
        public required ContentPack Pack { get; init; }         // what this duel is built with
        public HostGear? Gear { get; init; }                    // [task 6.4] where its gear comes from; null = nobody wears gear of a set
        // [task 7.9] a co-op fight: how it ended, how a guest who fought to the end saw it, and who fled it with the health and mana they had
        public NetMessage.RogueFight? End, Seen, LastFled;
        public readonly Dictionary<int, (int Health, int? Mana)> Fled = new();
        // [2026-12-22] A co-op fight: who lost their line can come back into it. It waits for a while for each of them (by lobby id).
        public bool Returns { get; init; }
        public readonly Dictionary<int, Awaited> Awaits = new();
        public readonly Dictionary<Seat, int> SatOut = new();   // the last round somebody could not choose in, as the duel here knows
        public DuelJudge? Judge;                                // item 12: the host-as-judge take-back for a multiplayer PvE duel (null otherwise)
    }

    private sealed class Awaited
    {
        public required Seat Place { get; init; }
        public Timer? Until;
        public DateTime Ends;
        public int SecondsLeft => Math.Max(1, (int)Math.Ceiling((Ends - DateTime.UtcNow).TotalSeconds));
    }

    private readonly Dictionary<int, Hosted> _live = new();     // the duels that can be watched
    private readonly Dictionary<int, SpeedPoll> _speedPolls = new();    // item 9a: one open speed vote per duel, by duel id

    private readonly TcpListener? _listener;                    // null = nobody can join
    private readonly Thread? _accept;
    private readonly Dictionary<Peer, Guest> _guests = new();
    private Hosted? _hosted;                                    // the duel the host's own person is in
    private bool _rogueFightWaits;                              // [bugfix 2026-12-17] a co-op fight is due but a party member is still on the last fight's end page

    /// <summary>[F1] A roguelike run that has been distributed to the seated guests and is waiting for them all to verify the host's pool pack before it begins (the 2-phase
    /// barrier). Null when no run is being set up.</summary>
    private sealed class PendingRun
    {
        public required int Run { get; init; }
        public required int Seed { get; init; }
        public required RoguelikeMode Mode { get; init; }
        public required IReadOnlyList<int> Roster { get; init; }   // host-authoritative roster ids (host first)
        public required ContentPack RunPack { get; init; }         // the host's pool-driven pack (or built-in)
        public required string? Hash { get; init; }                // the gate: hex SHA-256 of the host's pool bytes, null = built-in
        public byte[]? Pool { get; init; }                         // [task 7.7] those bytes, for somebody who comes back
        public IReadOnlyList<NetMessage.RogueSave>? Saves { get; init; }   // [F3/G20] a RESUME: each roster player's saved run, restored after the barrier commits
        public int Floor { get; init; } = 1;                       // [task 7.8] where all start, and what each bought
        public IReadOnlyList<NetMessage.RogueTake>? Takes { get; init; }
        public readonly HashSet<int> Awaiting = new();             // seated guest ids not yet matched
    }
    private PendingRun? _pending;

    // ---- [task 7.7] coming back into a run ----

    /// <summary>The place of a guest in the run that was started last. It is given back for the right <see cref="Secret"/> only, until another run starts or the lobby closes.</summary>
    private sealed class RunPlace
    {
        public required string Secret { get; init; }
        public required LobbyPerson Person { get; set; }        // as they were when their line went
    }
    private readonly Dictionary<int, RunPlace> _places = new();        // by lobby id
    private (byte[]? Bytes, string? Hash) _runPool;                     // the card pools of that run
    private readonly List<NetMessage> _past = new();                    // co-op: everything relayed since it started, in order

    /// <summary>To every guest, and kept for somebody who comes back into a co-op run. Call with the lock held.</summary>
    private void Relay(NetMessage message)
    {
        foreach (var (peer, guest) in _guests) if (guest.SaidHello) peer.Send(message);
        if (Rogue is not null) _past.Add(message);
    }

    private protected override void FightEnded(NetMessage.RogueFight end)
    {
        _past.Add(end);
        if (_fight is { } fight) fight.End = end;
        foreach (var (peer, guest) in _guests)
            if (guest.WaitsForTheEnd) { guest.WaitsForTheEnd = false; peer.Send(end); }
    }

    /// <summary>Somebody who says hello with the secret of a place in the run that is on: they get their id, name and seat back, and everything their computer needs to stand where the others stand. False for everybody
    /// else, who joins like anybody (a wrong secret is not even mentioned).</summary>
    private bool ComesBack(Peer from, NetMessage.Hello hello)
    {
        if (hello.Stamp != GameStamp.Value || hello.Place is null) return false;
        while (true)
        {
            Peer[] old = Array.Empty<Peer>();
            string name = "";
            bool? isBack = null;
            WithDuel(() => _fight is { Returns: true, End: null } fight ? fight : null, _ =>
            {
                if (IsClosed || !_guests.TryGetValue(from, out var asks) || asks.SaidHello) { isBack = false; return; }
                if (_places.FirstOrDefault(p => KeptPlace.IsRight(hello.Place, p.Value.Secret)) is not { Value: { } place, Key: var id } || !PlayerName.Same(place.Person.Name, hello.Name)) { isBack = false; return; }
                name = place.Person.Name;
                // Their old line may not be known to be dead yet, and somebody new may have come with their name: those go first.
                old = _guests.Where(g => g.Value.SaidHello && (g.Value.Id == id || Now.People.Any(p => p.Id == g.Value.Id && PlayerName.Same(p.Name, name)))).Select(g => g.Key).ToArray();
                if (old.Length == 0) { GiveBack(from, id, place.Person, hello); isBack = true; }
            });
            if (isBack is { } answer) return answer;
            foreach (var peer in old)
            {
                peer.Send(new NetMessage.Refused($"{name} came back into the run on another line."));
                OnClosed(peer);          // not with the lock held: a duel's lock comes before it
                ThreadPool.QueueUserWorkItem(_ => peer.Dispose());
            }
        }
    }

    /// <summary>[2026-12-22] Runs <paramref name="work"/> with the lobby's lock and, first, that of the duel <paramref name="which"/> names when the host is in it (the order of <see cref="UnderGate"/>).</summary>
    private void WithDuel(Func<Hosted?> which, Action<Hosted?> work)
    {
        while (true)
        {
            Hosted? duel;
            lock (Gate) duel = which();
            bool done = false;
            void Work()
            {
                if (which() != duel) return;            // it changed before both locks were held: once more
                done = true;
                work(duel);
            }
            if (duel is null) lock (Gate) Work();
            else UnderGate(duel, Work);
            if (done) return;
        }
    }

    // ---- [2026-12-22] somebody whose line is lost in a co-op fight ----

    /// <summary>To everybody in the duel, to the duel here, and to those who watch it or come into it later. Call through <see cref="UnderGate"/>.</summary>
    private void ToDuel(Hosted duel, NetMessage message, Peer? except = null)
    {
        foreach (var peer in duel.Peers) if (peer != except) peer.Send(message);
        duel.Here?.Take(message);
        ToWatchers(duel, message);
    }

    /// <summary>The computer plays for this person from now on. Call through <see cref="UnderGate"/>.</summary>
    private void GoneFrom(Hosted duel, Seat place, bool fled)
    {
        ToDuel(duel, new NetMessage.Gone(duel.Id, place, fled));
        JudgeLeft(duel, place);
    }

    /// <summary>The fight stands still for this person, as long as they could choose. Call through <see cref="UnderGate"/>.</summary>
    private void WaitFor(Hosted duel, int id, Awaited awaited)
    {
        var time = FightWaits;
        awaited.Until = new Timer(_ => UnderGate(duel, () =>
        {
            if (!duel.Awaits.TryGetValue(id, out var still) || still != awaited) return;      // they are back
            duel.Awaits.Remove(id);
            awaited.Until?.Dispose();
            if (IsClosed || duel.End is not null) return;
            GoneFrom(duel, awaited.Place, fled: false);
            SettleFight();
            if (duel.StillIn <= 0 && duel.Awaits.Count == 0 && _live.Remove(duel.Id)) Change(Now with { Live = LiveList() });
            SeatWaitingRogueFight();
        }), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        awaited.Ends = DateTime.UtcNow + time;
        awaited.Until.Change(time, Timeout.InfiniteTimeSpan);
        ToDuel(duel, new NetMessage.Away(duel.Id, awaited.Place, awaited.SecondsLeft));
        if (duel.SatOut.TryGetValue(awaited.Place, out int round)) SitOut(duel, awaited.Place, round);
    }

    /// <summary>Somebody who is away could not choose in this round anyway, so nobody waits for them in it. Call through <see cref="UnderGate"/>.</summary>
    private void SitOut(Hosted duel, Seat place, int round)
    {
        if (duel.Judge?.Tentative(place, round, null) is { Lock: { } team } verdict) SendLock(duel, team, verdict.Round, verdict.Picks);
    }

    /// <summary>What happened in a duel so far, and who it waits for now. Call with the lock held.</summary>
    private static NetMessage[] PastOf(Hosted duel) => duel.Past.Concat(duel.Awaits.Values.Select(a => new NetMessage.Away(duel.Id, a.Place, a.SecondsLeft))).ToArray();

    /// <summary>Gives somebody their place in the party's fight again, when it is still theirs: what their computer needs to play on. Null when there is no fight, or they fled it. Call through <see cref="UnderGate"/>.</summary>
    private FightSoFar? BackInFight(Peer from, Guest guest)
    {
        if (Rogue is not { Phase: RoguePhase.Fighting } r || _fight is not { Returns: true, End: null, Judge: { } judge } duel || duel.Fled.ContainsKey(guest.Id)) return null;
        var place = new Seat(0, r.PartyIds.ToList().IndexOf(guest.Id));
        if (duel.Awaits.Remove(guest.Id, out var awaited)) awaited.Until?.Dispose();
        if (judge.Returned(place) is { } round) ToDuel(duel, new NetMessage.BackIn(duel.Id, place, round));
        else
        {
            if (judge.Forget(place)) ToDuel(duel, new NetMessage.Retract(duel.Id, place, 0));      // the others see their pick no more
            ToDuel(duel, new NetMessage.Away(duel.Id, place, 0));
        }
        (guest.In, guest.At) = (duel, place);
        duel.Teams[guest.Id] = 0;
        duel.StillIn++;
        duel.Peers = duel.Peers.Append(from).ToArray();
        _live[duel.Id] = duel;
        return new FightSoFar(duel.Id, duel.Plan, place, PastOf(duel));
    }

    /// <summary>Call with the lock held: what is relayed from here on reaches them too, so they miss nothing and get nothing twice.</summary>
    private void GiveBack(Peer from, int id, LobbyPerson was, NetMessage.Hello hello)
    {
        Relay(new NetMessage.RogueBack(Rogue?.Run ?? Contest!.Run, id));
        ApplyRogueBack(id);

        // Their seat; whoever sat down there meanwhile moves to a free one, or has none.
        var others = Now;
        if (others.IsPlace(was.Place) && others.At(was.Place) is { } sits)
        {
            var without = others with { People = others.People.Append(was).Where(p => p.Id != sits.Id).ToArray() };
            others = others with { People = others.People.Select(p => p.Id == sits.Id ? p with { Place = without.FirstFree(1, 0) ?? LobbyState.NoSeat } : p).ToArray() };
        }
        var person = was with
        {
            Place = others.IsPlace(was.Place) ? was.Place : LobbyState.NoSeat, InDuel = false, Ready = false, DraftReady = false,
            Badge = hello.Badge is { Length: > 0 and <= 40 } badge ? badge : null, Looks = hello.Looks,
        };
        var guest = _guests[from] = new Guest { Id = id, SaidHello = true };
        from.Name = person.Name;
        NetLog.Shared.Write($"{person.Name} is back in the run.");
        var fight = BackInFight(from, guest);
        if (fight is not null) person = person with { InDuel = true };
        var next = others with { People = others.People.Append(person).ToArray(), Live = LiveList() };
        from.Send(new NetMessage.Welcome(id, next, Back: true));
        Change(next);
        Tell(new LobbyEvent.News($"{was.Name} is back."));

        var pool = _runPool.Bytes is { } bytes ? RoguePoolChunks.Make(Started!.Run, bytes) : Array.Empty<NetMessage.RoguePool>();
        var state = RoguePoolChunks.Make(Started!.Run, NetMessage.ToBytes(Started with { Past = Rogue is null ? null : _past, Contest = Contest?.SoFar(), Fight = fight }));
        foreach (var chunk in pool.Concat(state.Select(c => c with { Chunk = c.Chunk + pool.Count }))) from.Send(chunk);
        from.Send(new NetMessage.RogueReturn(Started.Run, _runPool.Hash, pool.Count, state.Count));
        guest.WaitsForTheEnd = fight is null && Rogue is { Phase: RoguePhase.Fighting };
        TryOpenContestRound();          // everybody else's run has ended, and they stood at a round
    }

    /// <summary>[F1] Test-only seam: mangles the pool bytes a guest RECEIVES (the chunks) WITHOUT changing the hash the host stamps, so a test can drive the guest-cannot-read
    /// abort path over real sockets. Null in the game.</summary>
    internal Func<byte[], byte[]>? ManglePoolBytesForTest;

    /// <summary>Test seams for the lock order (C5 hang #2), null in the game. <see cref="JudgingGuest"/>: on a guest's line, inside the lobby's
    /// lock, just before a guest's tentative pick or take-back is handed to the host's own duel. <see cref="HostSends"/>: on the engine thread of
    /// the host's own duel, with that duel's lock held, as it hands something out.</summary>
    internal Action? JudgingGuest, HostSends;
    private Tournament? _tournament;

    /// <summary>Where a fresh draft seed comes from when a tournament ends (U15): a host-chosen value that travels in the shared lobby state,
    /// never a clock. Null in the game → <see cref="Random.Shared"/>. Tests set it so the new packs are deterministic.</summary>
    internal Func<int>? NextDraftSeed;

    /// <summary>Where the seed for a team shuffle comes from (0.8.4.3, GI-GL): a host-drawn value, never a clock. Null in the game →
    /// <see cref="Random.Shared"/>. Tests set it so the shuffle is deterministic. The RESULT (each person's team) travels in the shared state.</summary>
    internal Func<int>? NextShuffleSeed;
    private int _lastId;
    private int _joined;            // D3: the join number the next guest gets (0.8.4.2); the host is 0
    private int _lastDuel;

    public override int MyId => 0;
    public int Port { get; }

    /// <summary>Nobody can join: a tournament against computers.</summary>
    public bool IsAlone => _listener is null;

    private HostLobby(ContentPack pack, TcpListener? listener, string name, DuelChoices rules)
        : base(pack, new LobbyState(rules.Format, Math.Clamp(rules.SideSize, 1, DuelChoices.MaxSide), rules.Difficulty,
            new[] { new LobbyPerson(0, name, DuelSetup.IsMainSchool(rules.PlayerSchool) ? rules.PlayerSchool : null, new Seat(0, 0), true, false) { Badge = rules.PlayerBadge, Looks = rules.PlayerLooks } }) { Level = WizardLevels.Fit(rules.Level), Rules = rules.Rules })
    {
        if (listener is null) return;
        _listener = listener;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _accept = new Thread(Accept) { IsBackground = true, Name = "WizardsDuel net door" };
    }

    /// <summary>Opens a lobby on every address of this computer. Null with a reason when that is not possible.</summary>
    /// <param name="rules">The rules to begin with, and the host's school.</param>
    /// <param name="port">0 = any free one, only for this computer (for tests: Windows asks nobody about the firewall then).</param>
    /// <param name="onlyHere">Only this computer can come in, whatever the port, for pictures and tests: Windows does not ask about the firewall.</param>
    public static HostLobby? Open(ContentPack pack, string playerName, DuelChoices rules, out string? whyNot, int port = DefaultPort, bool onlyHere = false)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(rules);
        if (PlayerName.Clean(playerName, out whyNot) is not { } name) return null;
        var listener = new TcpListener(onlyHere || port == 0 ? IPAddress.Loopback : IPAddress.Any, port) { ExclusiveAddressUse = true };
        try { listener.Start(); }
        catch (SocketException ex)
        {
            whyNot = ex.SocketErrorCode == SocketError.AddressAlreadyInUse
                ? $"Port {port} is in use. Is the game already hosting in another window?"
                : $"This computer does not allow hosting: {ex.Message}";
            return null;
        }
        var lobby = new HostLobby(pack, listener, name, rules);
        lobby._accept!.Start();
        return lobby;
    }

    /// <summary>A lobby that nobody can join. It uses no network. Null with a reason when the name cannot be used.</summary>
    public static HostLobby? Alone(ContentPack pack, string playerName, DuelChoices rules, out string? whyNot)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(rules);
        return PlayerName.Clean(playerName, out whyNot) is { } name ? new HostLobby(pack, null, name, rules) : null;
    }

    /// <summary>The host's own decks: the computer wizards, and the host with a random school, draw from these and the ready-made ones.</summary>
    public IReadOnlyList<Deck> HomeMade { get; set; } = Array.Empty<Deck>();

    /// <summary>Hard's memory of the people on THIS computer (Task 2.3), set by the screen. When a duel of this lobby has a Hard computer, the host puts what it knows of
    /// each person into the plan (<see cref="HabitStore.Seed"/>), so the numbers travel to every computer and nobody starts Hard from a file of their own. null = Hard starts from nothing.</summary>
    public HabitStore? Habits { get; set; }

    /// <summary>Where the host keeps the one shared CO-OP run (0.8.4.3, E9, W7): set by the screen to its run store, so <see cref="RogueSession.SaveAll"/> is called after each
    /// finished fight. Null = no disk save (tests that do not check saving, or a lobby with no run). Co-op is one shared run, so only the host saves.</summary>
    public Roguelike.RunStore? RunSaves { get; set; }

    // ---- [task 6.4] gear in duels and tournaments ----
    // The host's rules, the host's pool file and the sets of each person give every wizard's gear, as ids in the plan. A guest builds the duel with the same file: it is asked whether it has
    // it, gets it when not, and the duel begins once every guest who fights has said so (the start is then made once more from the beginning, so it uses the lobby as it is by then).

    private readonly Dictionary<string, HostGear> _gearFiles = new();       // by hash, those that were read
    private GearWait? _gearWait;

    /// <summary>A start that waits for guests who do not have the gear file yet.</summary>
    private sealed record GearWait(string Hash, HashSet<int> Awaiting, Func<string?> Again, (LobbyStep, BossMode?, TournamentRules?) Page);

    private (LobbyStep, BossMode?, TournamentRules?) Page => (Now.Step, Now.Boss, Now.Tournament);

    public override void WearGear(DuelGear gear)
    {
        ArgumentNullException.ThrowIfNull(gear);
        lock (Gate)
        {
            if (IsClosed) return;
            Mine = gear;
            _leftOutFor = null;
            TellLeftOut();
        }
    }

    private HostGear? _gearNow;

    /// <summary>The gear of this computer as it is now; the file is read again, at each start and not when the lobby is only shown (it takes a third of a second). Call with the lock held.</summary>
    private HostGear ReadGear()
    {
        if (IsAlone) return _gearNow = new HostGear(Mine?.RunPack ?? Pack, HostGear.BuiltIn, null);
        var bytes = GearFile?.Invoke();
        string hash = bytes is null ? HostGear.BuiltIn : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        if (_gearFiles.TryGetValue(hash, out var known)) return _gearNow = known;
        return _gearNow = _gearFiles[hash] = bytes is not null && RunPools.FromBytes(bytes) is { } made ? new HostGear(made.RunPack, hash, bytes) : new HostGear(Pack, HostGear.BuiltIn, null);
    }

    private IReadOnlyList<GearSet> SetsOf(int id) => id == 0 ? Mine?.Sets ?? Array.Empty<GearSet>()
        : _guests.Values.FirstOrDefault(g => g.Id == id)?.Sets.Values.SelectMany(s => s).ToArray() ?? Array.Empty<GearSet>();

    /// <summary>Whether a duel of this lobby can have gear at all; without any the file is not even read. Call with the lock held.</summary>
    private bool AnyGear => Now.Rules.Gear && (Now.People.Any(p => SetsOf(p.Id).Count > 0) || (Now.Rules.ComputerGear && Mine is { BestFound: > 0 }));

    /// <summary>Whether a start has to wait for a guest who does not have this file yet; then they are asked, and <paramref name="again"/> starts once more when all have it. Call with the lock held.</summary>
    private bool WaitForGear(HostGear gear, IEnumerable<int> people, Func<string?> again)
    {
        if (gear.Bytes is null) return false;
        var missing = _guests.Where(g => people.Contains(g.Value.Id) && !g.Value.HasGear.Contains(gear.Hash)).ToArray();
        if (missing.Length == 0) return false;
        _gearWait = new GearWait(gear.Hash, missing.Select(g => g.Value.Id).ToHashSet(), again, Page);
        foreach (var (peer, guest) in missing) AskForGear(peer, guest, gear);
        Tell(new LobbyEvent.News($"Sending the gear to {NamesOf(_gearWait.Awaiting)}."));
        return true;
    }

    /// <summary>Once is enough: a second question before the first is settled would get a second "no", which means that the file could not be read.</summary>
    private static void AskForGear(Peer peer, Guest guest, HostGear gear)
    {
        if (guest.Asked.Add(gear.Hash)) peer.Send(new NetMessage.GearFile(gear.Hash));
    }

    private string NamesOf(IEnumerable<int> ids) => string.Join(", ", Now.People.Where(p => ids.Contains(p.Id)).Select(p => p.Name));

    private string? WhyGearWaits => _gearWait is { } wait && wait.Page == Page ? $"The gear is still on its way to {NamesOf(wait.Awaiting)}." : null;

    /// <summary>A guest says whether they have the file. Call with the lock held.</summary>
    private void OnHaveGear(Peer from, Guest guest, NetMessage.HaveGear answer)
    {
        if (_gearFiles.GetValueOrDefault(answer.Hash ?? "") is not { Bytes: { } bytes } gear) return;
        if (answer.Has)
        {
            guest.HasGear.Add(gear.Hash);
            guest.Asked.Remove(gear.Hash);
            if (guest.WantsToWatch is { } duel) LetWatch(from, guest, duel);
            GearCame(guest.Id, gear.Hash);
        }
        else if (guest.SentGear.Add(gear.Hash))
        {
            int id = ++_lastDuel;
            bytes = ManglePoolBytesForTest?.Invoke(bytes) ?? bytes;
            foreach (var chunk in RoguePoolChunks.Make(id, bytes)) from.Send(chunk);
            from.Send(new NetMessage.GearFile(gear.Hash, id, RoguePoolChunks.Count(bytes)));
        }
        else
        {
            guest.SentGear.Remove(gear.Hash);       // another start asks and sends it once more
            guest.Asked.Remove(gear.Hash);
            guest.WantsToWatch = null;
            if (_gearWait is not { } wait || wait.Hash != gear.Hash || !wait.Awaiting.Contains(guest.Id)) return;
            _gearWait = null;
            Tell(new LobbyEvent.News($"{NamesOf(new[] { guest.Id })} could not read the gear of your game, so it did not start. You can turn Gear off in the Sandbox Options."));
        }
    }

    /// <summary>A guest has the file, or left: the start goes on when it was the last one. Call with the lock held.</summary>
    private void GearCame(int id, string? hash = null)
    {
        if (_gearWait is not { } wait || (hash ?? wait.Hash) != wait.Hash || !wait.Awaiting.Remove(id) || wait.Awaiting.Count > 0) return;
        _gearWait = null;
        if (IsClosed || wait.Page != Page) return;        // the host went to another page meanwhile
        if (wait.Again() is { } why) Tell(new LobbyEvent.News(why));
    }

    /// <summary>Lets a guest watch a duel, once they have the file of its gear. Call with the lock held.</summary>
    private void LetWatch(Peer from, Guest guest, int duel)
    {
        guest.WantsToWatch = null;
        if (guest.In is not null || !_live.TryGetValue(duel, out var seen) || IsOver(seen)) return;
        if (seen.Gear is { Bytes: not null } gear && !guest.HasGear.Contains(gear.Hash))
        {
            guest.WantsToWatch = duel;
            AskForGear(from, guest, gear);
            return;
        }
        foreach (var d in _live.Values) d.Watchers.Remove(from);
        seen.Watchers.Add(from);
        from.Send(new NetMessage.Watching(seen.Id, seen.Plan, PastOf(seen), seen.Gear?.Hash));
    }

    /// <summary>What the pieces somebody does not wear depend on; they are looked up again only when this changes.</summary>
    private sealed record LeftOutKey(bool On, int Level, string Schools, string? File);
    private LeftOutKey? _leftOutFor;

    /// <summary>Tells everybody which pieces of their sets the host's game does not have, for the schools they may play here. Call with the lock held.</summary>
    private void TellLeftOut()
    {
        if (!AnyGear && LeftOut.Count == 0 && _guests.Values.All(g => g.LeftOut.Count == 0)) return;
        bool on = AnyGear;
        ContentPack? pack = null;
        int level = Now.Boss is not null ? BossFights.Level : Now.Level;
        IReadOnlyList<string>? New(int id, LeftOutKey? last, out LeftOutKey key)
        {
            var person = Now.People.FirstOrDefault(p => p.Id == id);
            IEnumerable<string?> picked = Now.Tournament is not { } rules ? new[] { person?.School }
                : rules.RandomWizards || rules.Draft is not null || WizardsOf(id).Count == 0 ? new string?[] { null } : WizardsOf(id).Select(w => w.School);
            var schools = picked.Contains(null) ? DuelSetup.Schools : picked.Select(s => s!).Distinct().ToArray();
            if (on && _gearNow is null) ReadGear();
            key = new LeftOutKey(on, level, string.Join(",", schools), _gearNow?.Hash);
            if (key == last) return null;
            if (!on || person is null) return Array.Empty<string>();
            pack ??= GearSets.PackFor(Pack, _gearNow!.RunPack);
            return schools.SelectMany(s => GearSets.Worn(SetsOf(id), pack, s, level).LeftOut).Distinct().ToArray();
        }
        if (New(0, _leftOutFor, out _leftOutFor) is { } mine && !mine.SequenceEqual(LeftOut))
        {
            LeftOut = mine;
            Tell(new LobbyEvent.Changed());
        }
        foreach (var (peer, guest) in _guests)
            if (guest.SaidHello && New(guest.Id, guest.LeftOutFor, out guest.LeftOutFor) is { } theirs && !theirs.SequenceEqual(guest.LeftOut))
                peer.Send(new NetMessage.GearLeftOut(guest.LeftOut = theirs));
    }

    // ---- the host's person ----

    private protected override void Want(LobbyPerson me)
    {
        lock (Gate) Change(Apply(Now, me with { Ready = true }));     // the host is ready by starting
    }

    /// <summary>Changes the rules. Everybody has to say ready again. Nothing happens when there are more people than places.</summary>
    /// <param name="level">The level of every wizard; null = as it is.</param>
    public void SetRules(DuelFormat format, int sideSize, Difficulty difficulty, int? level = null)
    {
        lock (Gate)
        {
            if (Now.RulesLocked) return;                                 // locked once the draft opens, for the whole tournament (item 14/BG)
            if (Now.Boss is not null) return;                            // the rules of a boss lobby are fixed; leave it with SetBoss(null) first
            int size = Math.Clamp(sideSize, 1, DuelChoices.MaxSide);
            int fit = WizardLevels.Fit(level ?? Now.Level);
            if (Now.People.Count > 2 * size || (format, size, difficulty, fit) == (Now.Format, Now.SideSize, Now.Difficulty, Now.Level)) return;
            var next = Now with { Format = format, SideSize = size, Difficulty = difficulty, Level = fit, People = Now.People.Where(p => p.Place.Position < size).ToArray() };
            foreach (var p in Now.People.Where(p => p.Place.Position >= size))
                next = next with { People = next.People.Append(p with { Place = next.FirstFree(p.Place.Team, 1 - p.Place.Team)!.Value }).ToArray() };
            Change(next with { People = next.People.OrderBy(p => p.JoinedAt).Select(p => p with { Ready = p.IsHost }).ToArray() });      // join order (D3), never by Id
        }
    }

    /// <summary>Sets the host's Sandbox Options (time to choose, Fast PvP, wizard stats) for the duels and tournaments of this lobby (0.8.4.1,
    /// item 3). They travel to every guest in <see cref="LobbyState.Rules"/>, who may look at them but not change them. Not a change of places, so
    /// nobody has to say ready again.</summary>
    public void SetGameRules(GameRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        lock (Gate)
        {
            if (IsClosed || Now.RulesLocked || rules == Now.Rules) return;      // locked once the draft opens, for the whole tournament (item 14/BG)
            Change(Now with { Rules = rules });
        }
    }

    /// <summary>Sets one computer wizard of the places nobody took (0.8.4.1, item 11): its school (null = random), a deck of that school (null =
    /// a random one) and how it plays (null = as the lobby says). Ignored for a place that is not one of this lobby, or where a person sits;
    /// a school that is not one of the seven, or a deck that is not of the school or breaks the deck rules, is left out. A pick that sets nothing
    /// clears the place. Not a change of people, so nobody has to say ready again.</summary>
    public void SetComputer(Seat seat, ComputerPick pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        lock (Gate)
        {
            if (IsClosed || Now.RulesLocked || !Now.IsPlace(seat) || Now.At(seat) is not null) return;    // locked once the draft opens (item 14/BG)
            string? school = DuelSetup.IsMainSchool(pick.School) ? pick.School : null;
            var deck = school is not null && pick.Deck?.School == school && DeckRules.IsFine(Pack, pick.Deck) ? pick.Deck : null;
            var set = new ComputerPick(seat, school, deck, pick.Difficulty);
            var others = (Now.Computers ?? Array.Empty<ComputerPick>()).Where(c => c.Seat != seat);
            var all = (set is { School: null, Deck: null, Difficulty: null } ? others : others.Append(set))
                .OrderBy(c => c.Seat.Team).ThenBy(c => c.Seat.Position).ToArray();
            if (all.SequenceEqual(Now.Computers ?? Array.Empty<ComputerPick>())) return;
            Change(Now with { Computers = all.Length > 0 ? all : null });
        }
    }

    /// <summary>Turns this into a boss lobby (boss-4v8.md) that fights the eight bosses in <paramref name="mode"/>, or back to a normal
    /// lobby (null). A boss lobby is PvE, the people side is team 0 only with <see cref="BossFights.Wizards"/> (4) places, team 1 is the
    /// bosses (never joinable), and it is never a tournament (any tournament is cleared). Everybody has to say ready again. Does nothing
    /// while a tournament is on, while anyone is in a duel, when the mode is already set, or when there are more people than wizard places.</summary>
    public void SetBoss(BossMode? mode)
    {
        lock (Gate)
        {
            if (Now.RulesLocked || Now.People.Any(p => p.InDuel) || mode == Now.Boss) return;    // locked once the draft opens (item 14/BG)
            if (mode is { } m)
            {
                if (!Enum.IsDefined(m) || Now.People.Count > BossFights.Wizards) return;
                _tournament = null;
                // Everybody sits on team 0 (positions 0..3), in join order (D3); the boss side (team 1) is never joinable.
                var seated = Now.People.OrderBy(p => p.JoinedAt).Select((p, i) => p with { Place = new Seat(0, i), Ready = p.IsHost }).ToArray();
                Change(Now with { Boss = m, Format = DuelFormat.PvE, SideSize = BossFights.Wizards, Tournament = null, Standing = null, People = seated });
            }
            else
                Change(Now with { Boss = null, People = Now.People.Select(p => p with { Ready = p.IsHost }).ToArray() });
        }
    }

    /// <summary>Takes everybody to this page of the lobby (0.8.4.2, spec 5.3); guests follow through <see cref="LobbyState.Step"/>. The rules are
    /// those of the old mode buttons: <see cref="LobbyStep.Duel"/> is no boss fight and no tournament; <see cref="LobbyStep.Tournament"/> plays a
    /// tournament by the default rules (the one the Tournament button used to set); <see cref="LobbyStep.Bosses"/> only moves the page (the boss
    /// list still picks Standard or Challenge with <see cref="SetBoss"/>). <see cref="LobbyStep.Modes"/> is the host's Back from a sub-page: no
    /// boss fight and no tournament again, and every guest goes back with the host. Everybody has to say ready again. Does nothing while the rules
    /// are locked (a draft or tournament is on), while anybody is in a duel, when the lobby is closed or the page is the one it is on. The host's
    /// Back on <see cref="LobbyStep.Modes"/> closes the lobby: dispose it, and every guest hears "The host closed the lobby."</summary>
    public void GoTo(LobbyStep step)
    {
        lock (Gate)
        {
            if (IsClosed || !Enum.IsDefined(step) || step == Now.Step || Now.RulesLocked || Now.People.Any(p => p.InDuel)) return;
            if (step != LobbyStep.Bosses && Now.Boss is not null) SetBoss(null);
            if (step == LobbyStep.Tournament) { if (Now.Tournament is null) SetTournament(new TournamentRules()); }
            else if (step != LobbyStep.Bosses && Now.Tournament is not null) SetTournament(null);
            // E9: the roguelike page carries a sub-mode. Enter it at Competitive (page-scoped: the host picks Co-op with SetRoguelike), clear it on every other page.
            var rogue = step == LobbyStep.Roguelike ? Now.Roguelike ?? RoguelikeMode.Competitive : (RoguelikeMode?)null;
            var next = Now with { Step = step, ModeId = GameModes.IdOf(step), Roguelike = rogue, People = Now.People.Select(p => p with { Ready = p.IsHost }).ToArray() };
            if (step == LobbyStep.Roguelike) next = SeatForRun(next);
            Change(next);
        }
    }

    /// <summary>[P5b] A roguelike run seats up to <see cref="RunContest.MaxPlayers"/> wizards, but a lobby has only 2 x SideSize places (a duel's seats): entering the roguelike page opens enough places for
    /// a full competitive run (SideSize 4 = 8 places; the host's sizes for other pages are not touched while the lobby is elsewhere) and gives the places to anybody who joined with none (in join order).</summary>
    private static LobbyState SeatForRun(LobbyState state)
    {
        int size = Math.Max(state.SideSize, (RunContest.MaxPlayers + 1) / 2);
        if (state.Boss is not null) return state;
        var next = state with { SideSize = size };
        foreach (var p in state.People.Where(p => !next.IsPlace(p.Place)).OrderBy(p => p.JoinedAt))
            if (next.FirstFree(0, 1) is { } seat) next = next with { People = next.People.Select(q => q.Id == p.Id ? q with { Place = seat } : q).ToArray() };
        return next;
    }

    /// <summary>Picks the sub-mode of a roguelike lobby (0.8.4.3, E9): competitive or co-op. It travels to every guest in <see cref="LobbyState.Roguelike"/>, who
    /// may look at it but not change it. Ignored off the roguelike page, while the rules are locked, or when the mode is already set. Not a change of places, so
    /// nobody has to say ready again (a setting, like <see cref="SetGameRules"/>).</summary>
    public void SetRoguelike(RoguelikeMode mode)
    {
        lock (Gate)
        {
            if (IsClosed || Now.RulesLocked || Now.Step != LobbyStep.Roguelike || !Enum.IsDefined(mode) || Now.Roguelike == mode) return;
            Change(Now with { Roguelike = mode });
        }
    }

    /// <summary>[task 7.8] Picks the floor the next run starts on. Nothing happens when it is closed (<see cref="LobbyState.WhyNotFloor"/>).</summary>
    public void SetStartFloor(int floor)
    {
        lock (Gate)
        {
            if (IsClosed || Now.Step != LobbyStep.Roguelike || Now.Roguelike is not { } mode || floor < 1 || floor > Arcs.All.Count || floor == Now.StartFloor || Now.WhyNotFloor(mode, floor) is not null) return;
            Change(Now with { StartFloor = floor });
        }
    }

    /// <summary>
    /// Starts a CO-OP roguelike run for everybody (0.8.4.3, E9, W6), like <see cref="StartDuel"/>: validates it is a co-op roguelike page with seated people, draws the ONE
    /// shared run seed (host-authoritative, it travels in <c>RogueStart</c>), builds the party roster from the seated people, tells every guest to begin, and builds the host's
    /// own run session. Gives the reason when it cannot start now, otherwise null. (Competitive is a later worker.)
    /// </summary>
    public string? StartRoguelike(byte[]? poolBytes = null, int? seed = null) => StartOrResume(poolBytes, seed, null);

    /// <summary>[F3/G20] The start-or-resume core: <paramref name="saves"/> null is a fresh start (above), non-null a RESUME (<see cref="ResumeRoguelike"/>) whose saved runs travel in
    /// <c>RogueStart.Saves</c> and are restored once the pool barrier commits. Private because <see cref="NetMessage.RogueSave"/> is an internal wire type.</summary>
    private string? StartOrResume(byte[]? poolBytes, int? seed, IReadOnlyList<NetMessage.RogueSave>? saves)
    {
        lock (Gate)
        {
            if (IsClosed) return "The lobby is closed.";
            if (Now.Step != LobbyStep.Roguelike) return "This lobby is not on the roguelike page.";
            // A run that is OVER may be followed by another in the same lobby (P5b): the finished session is dropped here; a run still going refuses.
            if (Rogue is { Phase: not RoguePhase.Over } || Contest is { Phase: not ContestPhase.Over }) return "A run is already going.";
            if (_pending is not null) return "A run is already starting.";
            if (Now.Roguelike is { } wanted && LobbyState.WhoIsStillFighting(Now.RunRoster(wanted)) is { } busy) return busy;       // before anything is dropped: the button may be pressed again
            Rogue = null;
            Contest = null;
            _places.Clear();
            int draw = seed ?? Random.Shared.Next();
            int run = ++_lastDuel;

            // The mode and the host-authoritative roster (host first). Competitive needs >= 2 seated wizards, co-op >= 1.
            RoguelikeMode mode;
            IReadOnlyList<int> roster;
            if (Now.Roguelike == RoguelikeMode.Competitive)
            {
                roster = RogueContestRosterIds();
                if (roster.Count < RunContest.MinPlayers) return "Not enough wizards are seated for a competitive run.";
                mode = RoguelikeMode.Competitive;
            }
            else if (Now.Roguelike == RoguelikeMode.Coop)
            {
                roster = RogueRosterIds();
                if (roster.Count < RunCoop.MinPlayers) return "Nobody is seated for the run.";
                mode = RoguelikeMode.Coop;
            }
            else return "Only a co-op or competitive run can start here.";

            // [F1] The host's own bytes decide the pack (determinism): parse+hash them, or fall back to the built-in pack (no pool). The hash is the gate every computer compares.
            ContentPack runPack;
            string? hash;
            if (poolBytes is not null && RunPools.FromBytes(poolBytes) is { } made) { runPack = made.RunPack; hash = made.Hash; }
            else { runPack = Pack; hash = null; }

            // [task 7.8] A new run takes the floor and what everybody bought; a resumed one had its own.
            int floor = saves is null ? Now.WithOpenFloor().StartFloor : 1;
            var takes = saves is null ? Now.WithOpenFloor().People.Where(p => p.Take is not null && roster.Contains(p.Id)).Select(p => new NetMessage.RogueTake(p.Id, p.Take!)).ToArray() : null;
            if (takes is { Length: 0 }) takes = null;
            if (takes?.FirstOrDefault(t => t.Player == 0) is { } own && Purse?.WhyNot(own.Take, floor) is not null) return RunBankText.YouCanNotPay;

            var pending = new PendingRun
            {
                Run = run, Seed = draw, Mode = mode, Roster = roster, RunPack = runPack, Hash = hash, Pool = hash is null ? null : poolBytes, Saves = saves, Floor = floor, Takes = takes,
            };
            foreach (int id in roster) if (id != 0) pending.Awaiting.Add(id);

            // Distribute to the seated guests: the pool chunks (only if a pool is loaded), then RogueStart carrying the hash + chunk count. A guest the host mangles for a test
            // receives corrupt bytes but the host still stamps the real hash, so that guest fails to match and aborts the run.
            byte[]? wireBytes = hash is null ? null : (ManglePoolBytesForTest?.Invoke(poolBytes!) ?? poolBytes);
            int chunks = wireBytes is null ? 0 : RoguePoolChunks.Count(wireBytes);
            foreach (var (peer, guest) in _guests)
                if (guest.SaidHello && pending.Awaiting.Contains(guest.Id))
                {
                    if (wireBytes is not null) foreach (var c in RoguePoolChunks.Make(run, wireBytes)) peer.Send(c);
                    peer.Send(new NetMessage.RogueStart(run, draw, mode, roster) { PoolHash = hash, Chunks = chunks, Saves = saves, Floor = floor, Takes = takes });
                }

            if (pending.Awaiting.Count == 0) { BeginPending(pending); return null; }   // solo-host: no barrier, begin at once
            _pending = pending;
            return null;
        }
    }

    /// <summary>[F1] A guest reports it has (or has not) the run's pool pack. Matches it against the pending run's gate; a mismatch/null aborts the run for everyone, a match clears the
    /// guest from the barrier and begins the run once every seated guest has matched. Call with the lock held.</summary>
    private void OnRogueReady(int guestId, NetMessage.RogueReady ready)
    {
        if (_pending is not { } p || p.Run != ready.Run || !p.Awaiting.Contains(guestId)) return;
        if (ready.CanNotPay) { AbortPending(RunBankText.CanNotPay(Now.People.FirstOrDefault(x => x.Id == guestId)?.Name ?? "Somebody")); return; }
        bool ok = p.Hash is null ? ready.Hash == "builtin" : string.Equals(ready.Hash, p.Hash, StringComparison.OrdinalIgnoreCase);
        if (!ok) { AbortPending("The card pools could not be shared with everyone, so the run cannot start."); return; }
        p.Awaiting.Remove(guestId);
        if (p.Awaiting.Count == 0) CommitPending();
    }

    /// <summary>[F1] Every seated guest verified the host's pool pack: tell them to begin and build the host's own run session. Call with the lock held.</summary>
    private void CommitPending()
    {
        if (_pending is not { } p) return;
        foreach (var (peer, guest) in _guests)
            if (guest.SaidHello && p.Roster.Contains(guest.Id))
            {
                var place = _places[guest.Id] = new RunPlace { Secret = KeptPlace.NewSecret(), Person = Now.People.First(x => x.Id == guest.Id) };
                peer.Send(new NetMessage.RogueGo(p.Run) { Place = place.Secret });
            }
        _pending = null;
        BeginPending(p);
    }

    /// <summary>[F1] A computer could not match the host's pools (or the barrier could not complete): tell the seated guests, clear the pending run, and show the host why. Nobody begins.
    /// Call with the lock held.</summary>
    private void AbortPending(string why)
    {
        if (_pending is not { } p) return;
        foreach (var (peer, guest) in _guests)
            if (guest.SaidHello && p.Roster.Contains(guest.Id)) peer.Send(new NetMessage.RogueAbort(p.Run, why));
        _pending = null;
        Tell(new LobbyEvent.RogueAborted(why));
    }

    /// <summary>[F1] Builds the host's own run session for a verified run, with the host's pool-driven pack. Call with the lock held.</summary>
    private void BeginPending(PendingRun p)
    {
        _runPool = (p.Pool, p.Hash);
        _past.Clear();
        if (p.Takes is not null) Change(Now with { People = Now.People.Select(x => p.Roster.Contains(x.Id) ? x with { Take = null } : x).ToArray() });     // [task 7.8] bought for this run only
        if (p.Mode == RoguelikeMode.Competitive) BeginContestLocal(p.Run, p.Seed, p.Roster, p.RunPack, p.Saves, p.Floor, p.Takes);
        else BeginRogueLocal(p.Run, p.Seed, p.Roster, p.RunPack, p.Saves, p.Floor, p.Takes);
        if (p.Takes is not null) SaveRogueRun();          // [task 7.8] what was paid lies in the save before the first step
    }

    /// <summary>[F3/G20] Writes the co-op run's save after a finished step (base hook, called from a finished fight and a finished non-fight node): the host keeps the one shared save in its attached
    /// <see cref="RunSaves"/> store. Call with the lock held.</summary>
    private protected override void SaveRogueRun()
    {
        if (Rogue is not { InsideDungeon: false } r || RunSaves is not { } store) return;
        // [task 7.2] The last floor is cleared: the run is complete and there is nothing to go on with, as in a solo run. [user 2026-12-21] The whole party fell: the run has paid, so it can not be played on either.
        if (r.Phase == RoguePhase.Over && (r.Cleared || r.Fell))
            foreach (var m in r.ViewFor(r.PartyIds[0]).Party) store.Delete(m.Name);
        else r.SaveAll(store);
    }

    /// <summary>[F3/G20] True when the seated roguelike roster all have a saved run in <paramref name="store"/>, so the host can RESUME (and a screen may show "Saved." / offer Resume). Only meaningful on
    /// the roguelike page; false otherwise.</summary>
    public bool RogueSaveExists(Roguelike.RunStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        lock (Gate)
        {
            if (Now.Step != LobbyStep.Roguelike || Now.Roguelike is not { } mode) return false;
            var roster = Now.RunRoster(mode);
            return roster.Count > 0 && roster.All(p => store.Exists(p.Name) && !IsOtherKind(store, p.Name, mode));
        }
    }

    /// <summary>A saved competitive run (the host keeps one for each player, under the same name) is no co-op run to go on with.</summary>
    private static bool IsOtherKind(Roguelike.RunStore store, string name, RoguelikeMode mode) =>
        mode == RoguelikeMode.Coop && store.TryLoad(name, out var run, out _) && run is { PvPRooms: true };

    /// <summary>
    /// [F3/G20, F-q19] Resumes a saved roguelike run (HOST only): reads each SEATED roster player's saved run from <paramref name="store"/> (keyed by name), and restarts the run from the SAME inputs the
    /// original start used — the saved run's shared seed, the host's pool bytes and the seated roster — then restores each player's saved run, which TRAVELS to every guest in <c>RogueStart.Saves</c> so
    /// every computer reconstructs the identical resumed run and returns to Choosing at each player's saved node (saves are after finished steps only; there is no mid-fight resume). Gives the reason when it
    /// cannot resume now (not on the roguelike page, no mode, not enough seated, or a seated player has no usable save), otherwise null. A seated player not in the saved party, and a saved player not reseated,
    /// are the open edge (banked F-q20): this requires every currently-seated roster player to have a save.
    /// </summary>
    public string? ResumeRoguelike(Roguelike.RunStore store, byte[]? poolBytes = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        lock (Gate)
        {
            if (IsClosed) return "The lobby is closed.";
            if (Now.Step != LobbyStep.Roguelike || Now.Roguelike is not { } mode) return "This lobby is not on the roguelike page.";
            if (Now.WhyNotStartRun(mode) is { } why) return why;
            var roster = Now.RunRoster(mode);
            var saves = new List<NetMessage.RogueSave>();
            foreach (var p in roster)
            {
                if (!store.TryLoad(p.Name, out var run, out var problem) || run is null || IsOtherKind(store, p.Name, mode))
                    return problem ?? $"{p.Name} has no saved run to resume.";
                saves.Add(new NetMessage.RogueSave(p.Id, run));
            }
            if (saves.Count == 0) return "Nobody seated has a saved run to resume.";
            return StartOrResume(poolBytes, saves[0].Run.Seed, saves);   // restart from the saved seed + the saved runs (reentrant lock: same thread)
        }
    }

    public override void VotePath(int nodeId)
    {
        lock (Gate) { if (Rogue is { } r) AcceptRogueVote(r, 0, nodeId); TryResolveRogue(); }
    }

    /// <summary>The host takes a player's path vote and, when it counted, tells every guest (<c>RogueVoteSeen</c>) and this computer's screen so each draws the marker (P1). The relay goes
    /// out BEFORE the party's road is resolved, so on every computer the vote is seen and then the road is taken. A vote that did not count (not a legal room, not choosing) is told to no one.
    /// Call with the lock held; the caller then calls <see cref="TryResolveRogue"/>.</summary>
    private void AcceptRogueVote(RogueSession r, int player, int nodeId)
    {
        if (!r.VotePath(player, nodeId)) return;
        Relay(new NetMessage.RogueVoteSeen(r.Run, player, nodeId));
        if (!r.PathVoteReady) Tell(new LobbyEvent.RogueChanged(r.ViewFor(MyId)));      // the last vote settles the road: the screen moves on instead
    }

    /// <summary>The host resolves the party's path once every present player has voted, and the chosen node travels to every guest (a <c>RogueChoice</c> of kind Path), then is
    /// applied here. Host-as-judge: the result is sent so every computer moves the party to the same node. Call with the lock held.</summary>
    private void TryResolveRogue()
    {
        if (Rogue is not { } r || !r.PathVoteReady || r.ResolvePath() is not { } node) return;
        Relay(new NetMessage.RogueChoice(r.Run, node, RogueChoiceKind.Path, node.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        ApplyRoguePath(node);
    }

    /// <summary>HOST: seats the party's shared fight (0.8.4.3, E9, W7) as a networked PvE duel through the same <see cref="Begin"/> path every duel uses — the whole party on
    /// team 0 (seats 0..n in roster order), the scaled enemies on team 1 (the plan <see cref="RogueSession.FightPlan"/> built, which reuses <see cref="RunCoop"/>). Begin sends
    /// each seated guest their <c>Start</c> and emits a <see cref="LobbyEvent.RogueFightStarting"/> here. Call with the lock held. (A party member who left is not yet seated in
    /// a live fight — the connected party is seated; see the W7 report.)</summary>
    private protected override void SeatRogueFight()
    {
        if (Rogue is not { } r || r.FightingAt is null) return;
        var ids = r.PartyIds;
        // [bugfix 2026-12-17] A dungeon's next fight is due the moment the HOST's screen ends the last one, but a guest may still be on its "duel over" page: a Start then
        // reaches a guest that is still in the old duel, which refuses it and drops out. So the next fight waits until every party member is back (SeatWaitingRogueFight).
        if (_hosted is not null || Now.People.Any(p => p.InDuel && ids.Contains(p.Id))) { _rogueFightWaits = true; return; }
        _rogueFightWaits = false;
        var places = new Dictionary<int, Seat>();
        for (int i = 0; i < ids.Count; i++) if (!r.IsLeft(ids[i])) places[ids[i]] = new Seat(0, i);
        // [task 7.2] The wizard of somebody who left is in the plan and has nobody at a computer: everybody hears so at once, and the computer plays them (as when a person leaves mid-duel).
        Begin(r.FightPlan().Plan, places, rogue: true, nobodyAt: Enumerable.Range(0, ids.Count).Where(i => r.IsLeft(ids[i])).Select(i => new Seat(0, i)).ToArray());
        _fight = _live[_lastDuel];
    }

    public override void RogueDone(DuelStep.DuelOver? over)
    {
        if (Contest is not null)                                    // COMPETITIVE (W10): the host's own PvP duel ended
        {
            lock (Gate) if (BuildContestResult(over) is { } result) HostContestResult(result);   // record + relay to every computer
            DuelDone(over);                                         // tear the duel down exactly as an ordinary one
            return;
        }
        if (over is { Fled: true })                                 // [task 7.9] the others fight on, and somebody else sees the end
        {
            lock (Gate) if (Rogue is { Phase: RoguePhase.Fighting } r && _fight is { } fight) NoteFled(fight, 0, EndOf(r, over));
            DuelDone(over);
            lock (Gate) SettleFight();
            WatchThePartyFight();
            return;
        }
        lock (Gate)
        {
            ApplyRogueFight(over);                                   // apply the run step from the host's own finished duel, then tell the next step
            SaveRogueRun();                                         // [F3/G20] co-op = one shared run; the host keeps the save after each finished step (a fight here, a non-fight node in AfterNodeChoice)
        }
        DuelDone(over);                                             // tear the duel down exactly as an ordinary one (SetBack: clears InDuel, drops the live duel)
    }

    private Hosted? _fight;         // [task 7.9] the party's last fight

    private static void NoteFled(Hosted fight, int player, NetMessage.RogueFight as_)
    {
        fight.Fled[player] = (as_.Health.GetValueOrDefault(player), as_.Mana.TryGetValue(player, out int mana) ? mana : null);
        fight.LastFled = as_;
    }

    /// <summary>[task 7.9] A guest tells that the party's fight is over for them. Who fled hears how it ends, at once when it already has. What the others saw counts only when nobody fought it to the end at this computer.
    /// Call with the lock held.</summary>
    private void GuestFight(Peer from, Guest guest, NetMessage.RogueFight said)
    {
        if (guest.In is not { } fight || fight != _fight || Rogue is not { } r || r.Run != said.Run || !r.PartyIds.Contains(guest.Id)) return;
        // Numbers of this party only, and no more than their wizards can have.
        int Most(int id) => RunGear.MaxHealth(r.RunOf(id));
        var fled = said.Fled.Where(r.PartyIds.Contains).Distinct().ToArray();
        said = said with
        {
            Health = r.PartyIds.Where(said.Health.ContainsKey).ToDictionary(id => id, id => Math.Clamp(said.Health[id], 0, Most(id))),
            Mana = r.PartyIds.Where(said.Mana.ContainsKey).ToDictionary(id => id, id => Math.Clamp(said.Mana[id], 0, RunGear.MaxMana(r.RunOf(id), r.Pack))),
            Fled = fled,
        };
        if (!said.Won && !said.Fell && fled.Contains(guest.Id) && fled.Length < r.PartyIds.Count)
        {
            if (fight.End is { } end) { from.Send(end); return; }
            NoteFled(fight, guest.Id, said);
            guest.WaitsForTheEnd = true;
        }
        else fight.Seen ??= said;
        SettleFight();
    }

    /// <summary>[task 7.9] Ends the party's fight that the host fled: as a guest who stayed saw it, or, when nobody is in it any more, as fled by the whole party. Call with the lock held.</summary>
    private void SettleFight()
    {
        if (_fight is not { End: null } fight || Rogue is not { Phase: RoguePhase.Fighting } r || _hosted == fight || !fight.Fled.ContainsKey(0)) return;
        if (fight.Seen is null && (fight.Awaits.Count > 0 || _guests.Values.Any(g => g.In == fight && !fight.Fled.ContainsKey(g.Id)))) return;
        EndRogueFight(fight.Seen ?? fight.LastFled! with
        {
            Health = r.PartyIds.ToDictionary(id => id, id => fight.Fled.TryGetValue(id, out var f) ? f.Health : fight.LastFled!.Health.GetValueOrDefault(id, r.RunOf(id).Health)),
            Mana = r.PartyIds.Select(id => (id, Mana: fight.Fled.TryGetValue(id, out var f) ? f.Mana : fight.LastFled!.Mana.TryGetValue(id, out int left) ? left : (int?)null))
                .Where(m => m.Mana is not null).ToDictionary(m => m.id, m => m.Mana!.Value),
            Fled = r.PartyIds,
        });
        SaveRogueRun();
    }

    // ---- the competitive run, host-as-judge (0.8.4.3, E9, W10) ----

    public override void ReportProgress(int reachedRound, PlayerScore score, Run save, bool runOver = false)
    {
        lock (Gate) if (Contest is not null) RelayProgress(0, reachedRound, score, save, runOver);
    }

    public override void PickBoon(string boonId)
    {
        lock (Gate) if (Contest is not null) RelayBoonPick(0, boonId);
    }

    public override void VoteBoon(int recipient, string boonId)
    {
        lock (Gate) if (Contest is not null) RelayBoonVote(0, recipient, boonId);
    }

    /// <summary>Host-as-judge: relays a player's run-level progress to every computer (stamping the real player id), stores their save (E9-q17), applies it here, and opens the next PvP round once
    /// the gate is ready. Call with the lock held.</summary>
    private void RelayProgress(int player, int reachedRound, PlayerScore score, Run save, bool runOver)
    {
        if (Contest is not { } c || !c.PartyIds.Contains(player)) return;
        var msg = new NetMessage.RogueProgress(c.Run, reachedRound, score, save, runOver) { Player = player };
        foreach (var (peer, guest) in _guests) if (guest.SaidHello) peer.Send(msg);
        if (save.Health > 0 && RunSaves is { } store && Now.People.FirstOrDefault(p => p.Id == player) is { } who) store.Save(who.Name, save);
        ApplyContestProgress(player, reachedRound, score, save, runOver);
        TryOpenContestRound();
    }

    /// <summary>Host-as-judge: once every present player has arrived at the gate, opens the PvP round, broadcasts the authoritative pairing (so a late guest need not recompute it) and seats
    /// every duel of the round. Call with the lock held.</summary>
    private void TryOpenContestRound()
    {
        if (Contest is not { Phase: ContestPhase.Running } c || !c.GateReady || c.OpenRound() is not { } pairing) return;
        int round = c.Round;
        var wire = new NetMessage.RoguePairing(c.Run, round, pairing.Duels.Select(d => new RoguePair(d.A, d.B)).ToArray(), pairing.OddOneOut);
        foreach (var (peer, guest) in _guests) if (guest.SaidHello) peer.Send(wire);
        OfferContestStep();                                        // the round opened: tell the host screen (Dueling) before the fight-start events
        SeatContestRound();
    }

    /// <summary>Host-as-judge: seats every PvP duel of the open round (0.8.4.3, E9, W10) through the same <see cref="Begin"/> path tournaments use for concurrent duels — each human pair is a 1v1
    /// (lower id → team 0, higher → team 1), the odd one out faces one computer wizard. Everybody in the pairing is here: who left or whose run ended is not paired. Call with the lock held.</summary>
    private void SeatContestRound()
    {
        if (Contest is not { Pairing: { } pair } c) return;
        foreach (var (a, b) in pair.Duels)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            Begin(c.PvPPlanFor(lo), new Dictionary<int, Seat> { [lo] = new Seat(0, 0), [hi] = new Seat(1, 0) }, rogue: true);
        }
        if (pair.OddOneOut is { } odd) Begin(c.PvPPlanFor(odd), new Dictionary<int, Seat> { [odd] = new Seat(0, 0) }, rogue: true);
    }

    /// <summary>[task 7.2] A PvP duel nobody is left to report the end of (the odd one out left it, or both of a pair did) is settled as if they had left before it. [task 7.7] Whoever left it and came back is in the run
    /// but not in the duel, so what counts is who still fights. Call with the lock held.</summary>
    private void ResolveLeavers()
    {
        if (Contest is not { Phase: ContestPhase.Dueling, Pairing: { } pair } c) return;
        bool Fights(int id) => Now.People.Any(p => p.Id == id && p.InDuel);
        foreach (var (a, b) in pair.Duels) if ((c.IsLeft(a) || c.IsLeft(b)) && !Fights(a) && !Fights(b)) AutoResolveLeaverPair(c, a, b);
        if (pair.OddOneOut is { } odd && c.IsLeft(odd)) OddLeft(c, odd);
    }

    private void OddLeft(ContestSession c, int odd) =>
        HostContestResult(new NetMessage.RogueResult(c.Run, c.Round, odd, odd, Odd: true, OddWon: ((uint)RunSeeds.For(c.Seed, c.Round, odd, "pvp-leaver-odd") % 2) == 0));

    /// <summary>A PvP pair whose players have both left their duel (0.8.4.3, E9, W10): a seeded coin (NEW purpose <c>"pvp-leaver"</c>) decides. The host relays the result so every computer agrees. Call with the lock held.</summary>
    private void AutoResolveLeaverPair(ContestSession c, int a, int b)
    {
        bool aWins = ((uint)RunSeeds.For(c.Seed, c.Round, Math.Min(a, b), "pvp-leaver") % 2) == 0;
        var (winner, loser) = aWins ? (a, b) : (b, a);
        HostContestResult(new NetMessage.RogueResult(c.Run, c.Round, winner, loser, Odd: false, OddWon: false));
    }

    /// <summary>Host-as-judge (E9-q13/q37): records one PvP result here and relays its one authoritative copy to EVERY guest — the origin included, so the guest that reported it
    /// applies the host's copy rather than keeping its own (a guest no longer self-records; it defers to the host, so every computer converges on the host's result). The first
    /// result for a duel is recorded; a later duplicate (e.g. the other pair member's report) is an idempotent no-op. Call with the lock held.</summary>
    private void HostContestResult(NetMessage.RogueResult result)
    {
        foreach (var (peer, guest) in _guests) if (guest.SaidHello) peer.Send(result);
        ApplyContestResult(result.Winner, result.Loser, result.Odd, result.OddWon);
        TryOpenContestRound();          // [task 7.7] somebody who came back may be at the next round before this one ended
    }

    /// <summary>Host-as-judge: relays a boon pick to every computer (stamping the real chooser) and applies it here. Call with the lock held.</summary>
    private void RelayBoonPick(int chooser, string boonId)
    {
        if (Contest is not { } c) return;
        foreach (var (peer, guest) in _guests) if (guest.SaidHello) peer.Send(new NetMessage.RogueBoonPick(c.Run, c.Round, boonId) { Chooser = chooser });
        ApplyContestBoonPick(chooser, boonId);
        TryOpenContestRound();
    }

    /// <summary>Host-as-judge: relays a boon vote to every computer (stamping the real voter) and applies it here. Call with the lock held.</summary>
    private void RelayBoonVote(int voter, int recipient, string boonId)
    {
        if (Contest is not { } c) return;
        foreach (var (peer, guest) in _guests) if (guest.SaidHello) peer.Send(new NetMessage.RogueBoonVote(c.Run, c.Round, recipient, boonId) { Voter = voter });
        ApplyContestBoonVote(voter, recipient, boonId);
        TryOpenContestRound();
    }

    public override void PickReward(RogueChoiceKind kind, string pickedId)
    {
        lock (Gate) if (Rogue is { } r) RelayReward(0, kind, pickedId, r);    // the host's own pick is player 0
    }

    /// <summary>Relays a per-player reward/chest pick to everybody (host-as-judge) and applies it to that player's run here (0.8.4.3, E9, W7, ruling E9-q18). The host stamps
    /// the real player id so a guest cannot pick for someone else; every computer (the host here, each guest on receipt) applies it exactly once. A Path is not a per-player
    /// pick. Call with the lock held.</summary>
    private void RelayReward(int player, RogueChoiceKind kind, string picked, RogueSession r)
    {
        if (kind == RogueChoiceKind.Path || !r.PartyIds.Contains(player)) return;
        int node = r.RunOf(player).At ?? 0;
        Relay(new NetMessage.RogueChoice(r.Run, node, kind, picked) { Player = player });
        r.PickReward(player, kind, picked);
        Tell(new LobbyEvent.RogueChanged(r.ViewFor(MyId)));
        AfterNodeChoice();          // [W8] a Leave (or the last player's) advances the readiness gate to the next step
    }

    /// <summary>Starts the duel for everybody. Gives the reason when it cannot start now, otherwise null.</summary>
    public string? StartDuel(int? seed = null)
    {
        lock (Gate)
        {
            if (IsClosed) return "The lobby is closed.";
            if (Now.WhyNotStart() is { } why) return why;
            if (Now.IsTournamentOn) return "The tournament is still going on.";
            if (WhyGearWaits is { } waits) return waits;

            var plan = Now.Plan(seed ?? Random.Shared.Next(), id => id == 0 ? MyDeck : _guests.Values.FirstOrDefault(g => g.Id == id)?.Deck);
            var me = Now.People.First(p => p.IsHost);
            plan = DuelSetup.DealRandomDecks(Pack, plan, HomeMade, place => place == me.Place && me.School is null);
            HostGear? gear = null;
            if (AnyGear)
            {
                var file = ReadGear();
                plan = DuelSetup.Dress(Pack, plan, Now.Rules, file.RunPack, Mine?.BestFound ?? 0, place => Now.At(place) is { } p ? SetsOf(p.Id) : null);
                if (DuelSetup.WearsGear(plan)) gear = file;
                if (gear is not null && WaitForGear(gear, Now.People.Where(p => Now.IsPlace(p.Place)).Select(p => p.Id), () => StartDuel(seed))) return null;
            }
            Now = Now with { People = Now.People.Select(p => p with { Ready = p.IsHost }).ToArray() };
            // Only seated people are in the duel; unseated people (E6a) stay in the lobby and may watch the live duel.
            Begin(plan, Now.People.Where(p => Now.IsPlace(p.Place)).ToDictionary(p => p.Id, p => p.Place), gear: gear);
            return null;
        }
    }

    /// <summary>Starts a duel for these people (id and place). Call with the lock held: a guest's first choice waits for it, and goes to the
    /// others after their start. <paramref name="rogue"/> (0.8.4.3, E9, W7): this is a shared CO-OP run fight — everything is seated exactly as any networked
    /// PvE duel, only the local start event is a <see cref="LobbyEvent.RogueFightStarting"/> instead of a <see cref="LobbyEvent.DuelStarted"/>, so the screen seats it
    /// with its duel screen and ends it with <see cref="RogueDone"/>. The non-rogue path (every existing duel/tournament/boss) is byte-identical (rogue defaults false).</summary>
    private void Begin(DuelPlan plan, IReadOnlyDictionary<int, Seat> places, Tournament.Duel? match = null, bool rogue = false, HostGear? gear = null, IReadOnlyList<Seat>? nobodyAt = null)
    {
        if (Habits is { } habits) plan = habits.Seed(plan);       // Task 2.3: the host's record of each person rides in the plan; plans with no Hard seat come back unchanged
        var duel = new Hosted { Id = ++_lastDuel, Plan = plan, Match = match, StillIn = places.Count, Title = TitleOf(plan), Teams = places.ToDictionary(p => p.Key, p => p.Value.Team),
            Pack = rogue ? RunCards : gear is not null ? GearSets.PackFor(Pack, gear.RunPack) : Pack, Gear = gear, Returns = rogue && Rogue is not null };
        foreach (var seat in nobodyAt ?? Array.Empty<Seat>()) duel.Past.Add(new NetMessage.Gone(duel.Id, seat, Fled: false));
        // Item 12 (host-as-judge take-back): a PvE duel gets a judge. It is the only thing that decides when a side locks, so every computer
        // resolves the same picks. PvP and single duels keep their old immediate-pick path (the sessions never send a tentative there).
        if (plan.Format == DuelFormat.PvE) duel.Judge = new DuelJudge(places.Values.ToDictionary(s => s, s => s.Team));
        _live[duel.Id] = duel;
        var peers = new List<Peer>();
        foreach (var (peer, guest) in _guests)
        {
            if (!guest.SaidHello || !places.TryGetValue(guest.Id, out var at)) continue;
            (guest.In, guest.At, guest.WaitsForTheEnd) = (duel, at, false);
            foreach (var d in _live.Values) d.Watchers.Remove(peer);        // a duel of their own: no more watching
            peer.Send(new NetMessage.Start(duel.Id, plan, at, gear?.Hash));
            foreach (var gone in duel.Past) peer.Send(gone);
            peers.Add(peer);
        }
        duel.Peers = peers.ToArray();
        if (places.TryGetValue(0, out var mine))
        {
            StopWatchingLocked();
            _hosted = duel;
            Duel = duel.Here = new NetDuel(duel.Pack, duel.Id, plan, mine, m =>
            {
                HostSends?.Invoke();
                // The host's own tentative/take-back goes through the judge like a guest's (the host is a person too); everything else is
                // passed on to the guests and watchers as before.
                if (m is NetMessage.Tentative or NetMessage.Retract) { Judged(duel, mine, origin: null, m); return; }
                lock (Gate)         // both at once: somebody who comes back gets it with the past or as news, never twice and never not at all
                {
                    foreach (var peer in duel.Peers) peer.Send(m);
                    ToWatchers(duel, m);
                }
                if (m is NetMessage.Gone) UnderGate(duel, () => JudgeLeft(duel, mine));     // [task 7.9] the host fled: the judge stops waiting for them too
            }, inStep: duel.Returns, past: duel.Past.ToArray(), sitsOut: !duel.Returns ? null : (round, sitting) => UnderGate(duel, () =>
            {
                foreach (var seat in sitting) duel.SatOut[seat] = round;
                foreach (var away in duel.Awaits.Values.Where(a => sitting.Contains(a.Place)).ToArray()) SitOut(duel, away.Place, round);
            }));
        }
        Change(Now with { People = Now.People.Select(p => places.ContainsKey(p.Id) ? p with { InDuel = true } : p).ToArray(), Live = LiveList() });
        if (duel.Here is { } here)
            Tell(rogue ? new LobbyEvent.RogueFightStarting(here.Session, plan, here.Own) : new LobbyEvent.DuelStarted(here.Session, plan, here.Own));
    }

    private protected override void Done(int? winner)
    {
        lock (Gate)
        {
            var duel = _hosted;
            _hosted = null;
            SetBack(0, duel, winner);
            SeatWaitingRogueFight();
        }
    }

    /// <summary>[bugfix 2026-12-17] Seats the co-op fight that waited for the party to be back from the last one (<see cref="SeatRogueFight"/>), once nobody of the party is still in it.
    /// Call with the lock held, after somebody came back or left.</summary>
    private void SeatWaitingRogueFight()
    {
        if (_rogueFightWaits) SeatRogueFight();
    }

    /// <summary>Somebody is back from a duel. Call with the lock held.</summary>
    private void SetBack(int id, Hosted? duel, int? winner)
    {
        var next = Now with { People = Now.People.Select(p => p.Id == id ? p with { InDuel = false } : p).ToArray() };
        if (duel is null) { Change(next); return; }
        duel.StillIn--;
        if (duel.StillIn <= 0 && duel.Match is null && duel.Awaits.Count == 0) _live.Remove(duel.Id);      // a tournament keeps its duels to watch for the round
        next = next with { Live = LiveList() };
        if (duel.Match is not { } match || _tournament is null) { Change(next); return; }
        if (winner is 0 or 1) _tournament.Report(match.Match, winner.Value);
        Change(next with { Standing = _tournament.State });
        // Everybody is back and nobody had a result: the line broke, or the computers disagreed. They fight again.
        if (duel.StillIn <= 0 && _tournament.Again(match) is { } again) BeginMatch(again);
    }

    // ---- tournaments ----

    /// <summary>Plays a tournament by these rules from now on, or single duels (null). Everybody has to say ready again.</summary>
    public void SetTournament(TournamentRules? rules)
    {
        lock (Gate)
        {
            if (Now.RulesLocked || rules is { IsSane: false } || (rules == Now.Tournament && Now.Standing is null)) return;    // locked once the draft opens (item 14/BG)
            if (Now.Boss is not null && rules is not null) return;       // a boss lobby is not a tournament; leave it with SetBoss(null) first
            _tournament = null;
            // Reconfiguring the tournament drops any draft that was being set up: everybody picks and readies again (items 7, 14).
            Change(Now with { Tournament = rules, Standing = null, DraftStartUtc = null, People = Now.People.Select(p => p with { Ready = p.IsHost, DraftReady = false }).ToArray() });
        }
    }

    /// <summary>Sets how big the next tournament is (0.8.4.3, U14), DECOUPLED from the ≤8 duel side size: a solo tournament's entrant count or a
    /// team tournament's team count, 2 to 32. Travels to the guests in <see cref="LobbyState.TournamentSize"/>. Not a change of people, so nobody has
    /// to say ready again. Does nothing while the rules are locked or outside a tournament lobby.</summary>
    public void SetTournamentSize(int size)
    {
        lock (Gate)
        {
            if (IsClosed || Now.RulesLocked || Now.Tournament is null) return;    // locked once the draft opens (item 14/BG)
            int fit = Math.Clamp(size, 2, Tournament.MaxEntrants);
            if (fit == (Now.TournamentSize ?? fit) && Now.TournamentSize is not null) return;
            Change(Now with { TournamentSize = fit });
        }
    }

    /// <summary>Re-draws every person's team in a team tournament (0.8.4.3, GI-GL): a host-drawn seed (never a clock) spreads the people as evenly as
    /// the teams allow, and the RESULT travels to the guests in <see cref="LobbyState"/>. Not a change of people's readiness. Does nothing while the
    /// rules are locked or outside a team tournament.</summary>
    public void ShuffleTeams()
    {
        lock (Gate)
        {
            if (IsClosed || Now.RulesLocked || Now.Tournament is not { TeamSize: > 1 and { } size }) return;    // locked once the draft opens (item 14/BG)
            int seed = (NextShuffleSeed ?? Random.Shared.Next)();
            var dice = new Random(seed);
            int count = Now.TeamCountFor(size);
            int[] load = new int[count];
            // Deterministic: people in join order, then shuffled by the host's seed; each goes to a least-full team with room (ties → lowest index).
            var order = Now.People.OrderBy(p => p.JoinedAt).OrderBy(_ => dice.Next()).ToArray();
            var team = new Dictionary<int, int?>();
            foreach (var p in order)
            {
                int pick = -1;
                for (int t = 0; t < count; t++) if (load[t] < size && (pick < 0 || load[t] < load[pick])) pick = t;
                team[p.Id] = pick < 0 ? null : pick;
                if (pick >= 0) load[pick]++;
            }
            Change(Now with { People = Now.People.Select(p => p with { Team = team[p.Id] }).ToArray() });
        }
    }

    /// <summary>Draws the entrants of a new tournament. Gives the reason when it cannot start now, otherwise null.</summary>
    public string? StartTournament(int? seed = null)
    {
        lock (Gate)
        {
            if (IsClosed) return "The lobby is closed.";
            if (Now.Tournament is not { } rules) return "This lobby plays single duels.";
            if (Now.IsTournamentOn) return "The tournament is still going on.";
            if (Now.WhyNotStart() is { } why) return why;
            if (WhyGearWaits is { } waits) return waits;
            int draw = seed ?? Random.Shared.Next();
            // U14/E6b: a tournament's places do not matter, so EVERY person enters (seated AND unseated alike), not just the seated ones. The size is
            // the host-set one, DECOUPLED from the ≤8 duel side size (team mode: the team count; solo: the entrant count, falling back to 2×SideSize).
            Tournament tournament;
            if (rules.TeamSize > 1) tournament = StartTeams(rules, draw);
            else
            {
                var people = Now.People.Select(p => (p.Id, p.Name, WizardsOf(p.Id))).ToArray();
                int size = Math.Clamp(Now.TournamentSize ?? 2 * Now.SideSize, Math.Max(2, people.Length), Tournament.MaxEntrants);
                tournament = new Tournament(Pack, rules, Now.Format, Now.Level, Now.Difficulty, people, size, draw, HomeMade) { TurnSeconds = Now.Rules.SecondsFor(Now.Format), Stats = Now.Rules.Stats.IsDefault ? null : Now.Rules.Stats.Fit(), FastPvP = Now.Rules.FastFor(Now.Format), PetPlaces = Now.Rules.PetPlaces };
            }
            if (AnyGear)
            {
                var file = ReadGear();
                if (tournament.WearGear(Now.Rules, file.RunPack, Mine?.BestFound ?? 0, Now.People.ToDictionary(p => p.Id, p => SetsOf(p.Id))))
                {
                    tournament.GearFile = file;
                    if (WaitForGear(file, Now.People.Select(p => p.Id), () => StartTournament(seed))) return null;
                }
            }
            _tournament = tournament;
            // The draft phase is over: clear its start stamp (the lock now rides on the running tournament, item 14) and the draft-ready flags.
            Change(Now with { Standing = _tournament.State, DraftStartUtc = null, People = Now.People.Select(p => p with { Ready = p.IsHost, DraftReady = false }).ToArray() });
            return null;
        }
    }

    /// <summary>The wizards a lobby person enters a tournament with: the host's own, or the guest's picked ones.</summary>
    private IReadOnlyList<WizardChoice> WizardsOf(int id) => id == 0 ? MyWizards : _guests.Values.First(g => g.Id == id).Wizards;

    /// <summary>Builds a team tournament (0.8.4.3, GI-GL) from the lobby's people. Teams are the entrants: every person goes to the team they picked
    /// (<see cref="LobbyPerson.Team"/>), members in join order; whoever is unassigned or whose team is full fills the lowest-numbered team with room,
    /// deterministically; any overflow sits out. Empty slots and whole empty teams are filled with computers by the constructor, seeded from
    /// <paramref name="seed"/>. The team count is the host-set size, grown if more people are present than it would hold.</summary>
    private Tournament StartTeams(TournamentRules rules, int seed)
    {
        int size = rules.TeamSize;
        int need = (Now.People.Count + size - 1) / size;
        int count = Math.Clamp(Math.Max(Now.TeamCountFor(size), need), 2, Tournament.MaxEntrants / size);
        var slots = Enumerable.Range(0, count).Select(_ => new List<(int Id, string Name, IReadOnlyList<WizardChoice> Wizards)>()).ToArray();
        var ordered = Now.People.OrderBy(p => p.JoinedAt).ToArray();
        var placed = new HashSet<int>();
        foreach (var p in ordered)
            if (p.Team is { } ti && ti >= 0 && ti < count && slots[ti].Count < size) { slots[ti].Add((p.Id, p.Name, WizardsOf(p.Id))); placed.Add(p.Id); }
        foreach (var p in ordered)
        {
            if (placed.Contains(p.Id)) continue;
            int t = Array.FindIndex(slots, s => s.Count < size);
            if (t >= 0) { slots[t].Add((p.Id, p.Name, WizardsOf(p.Id))); placed.Add(p.Id); }
        }
        var teams = slots.Select(s => new Tournament.Team(null, s)).ToArray();
        return new Tournament(Pack, rules, Now.Format, Now.Level, Now.Difficulty, teams, count, seed, HomeMade)
            { TurnSeconds = Now.Rules.SecondsFor(Now.Format), Stats = Now.Rules.Stats.IsDefault ? null : Now.Rules.Stats.Fit(), FastPvP = Now.Rules.FastFor(Now.Format), PetPlaces = Now.Rules.PetPlaces };
    }

    /// <summary>Starts every duel of the next round. Gives the reason when it cannot start now, otherwise null.</summary>
    public string? NextRound()
    {
        lock (Gate)
        {
            if (IsClosed) return "The lobby is closed.";
            if (Now.WhyNotNextRound() is { } why) return why;
            var duels = _tournament!.NextRound();
            foreach (var old in _live.Values.Where(d => d.StillIn <= 0).ToArray()) _live.Remove(old.Id);
            Now = Now with { Standing = _tournament.State };
            foreach (var duel in duels) BeginMatch(duel);
            Change(Now with { Live = LiveList() });
            return null;
        }
    }

    /// <summary>Ends a tournament before its time, or clears one that is over. Not while somebody is in a duel.</summary>
    public void EndTournament()
    {
        lock (Gate)
        {
            if (Now.Standing is null || Now.People.Any(p => p.InDuel)) return;
            _tournament = null;
            foreach (var old in _live.Values.Where(d => d.StillIn <= 0).ToArray()) _live.Remove(old.Id);
            // U15: a new draft tournament after this one deals NEW packs. The packs are a pure function of DraftRules.Seed (+ name + pack index,
            // Draft.Open/Mix), so the next draft would reuse the same packs unless the seed changes. The host (authoritative) draws a fresh seed
            // here — a host-chosen value that travels in the shared state, never a clock — so when the next draft opens every computer re-opens
            // from the new seed (the _draft caches rebuild because DraftRules equality includes Seed).
            var rules = Now.Tournament?.Draft is { } draft
                ? Now.Tournament with { Draft = draft with { Seed = (NextDraftSeed ?? Random.Shared.Next)() } }
                : Now.Tournament;
            Change(Now with { Tournament = rules, Standing = null, Live = LiveList() });
        }
    }

    private void BeginMatch(Tournament.Duel duel)
    {
        var match = _tournament!.State.Matches.First(m => m.Id == duel.Match);
        var places = new Dictionary<int, Seat>();
        // Each person fighting this match goes to their seat. A solo entrant (id = person's lobby id) takes one seat a side; a TEAM entrant
        // (0.8.4.3, GI-GL) seats each of its person MEMBERS at their index (Seat(side, i)), so an N-vs-N team duel routes everybody by member id,
        // never by the team id. Computers (negative id) hold no seat here. Side A = match.A, side B = match.B, matching the plan W4 built.
        void AddSide(int entrant, int side)
        {
            if (_tournament!.State.Find(entrant) is not { } e) return;
            if (e.Members is { } ms) { for (int i = 0; i < ms.Count; i++) if (ms[i].IsPerson) places[ms[i].Id] = new Seat(side, i); }
            else if (e.IsPerson) places[e.Id] = new Seat(side, 0);
        }
        AddSide(match.A, 0);
        if (match.B is { } b) AddSide(b, 1);
        if (places.Count > 0) { Begin(duel.Plan, places, duel, gear: _tournament.GearFile); return; }
        _live[++_lastDuel] = new Hosted { Id = _lastDuel, Plan = duel.Plan, Match = duel, Title = TitleOf(duel.Plan), Teams = new Dictionary<int, int>(), Pack = _tournament.Pack, Gear = _tournament.GearFile };     // computers alone: watched from its plan

        var tournament = _tournament;
        Task.Run(() =>
        {
            int side;
            try { side = Tournament.Fight(tournament.Pack, duel.Plan); }
            catch (Exception) { side = new Random(duel.Plan.Seed).Next(2); }      // two computers must not stop everybody's tournament
            lock (Gate)
            {
                if (IsClosed || _tournament != tournament) return;
                tournament.Report(duel.Match, side);
                Change(Now with { Standing = tournament.State, Live = LiveList() });   // item 10: the duel now shows as finished
            }
        });
    }

    public override void Dispose()
    {
        Peer[] lines;
        NetDuel? duel;
        lock (Gate)
        {
            if (IsClosed) return;
            IsClosed = true;
            lines = _guests.Keys.ToArray();
            duel = Duel;
        }
        _listener?.Stop();
        if (duel is { Session.IsRunning: true }) duel.Session.Flee();       // tells the others
        foreach (var peer in lines) peer.Send(new NetMessage.Bye());
        Parallel.ForEach(lines, p => p.Dispose());
    }

    /// <summary>Everybody's new state. Call with the lock held.</summary>
    private void Change(LobbyState next)
    {
        // The draft-Ready gate (user, 0.8.4.1, item 7): the moment everybody has picked their packs and is draft-ready, the host opens the packs
        // for all at once by stamping the agreed start into the shared state. From here on the draft is open and the rules are locked (item 14).
        if (next.Tournament?.Draft is not null && next.Standing is null && next.DraftStartUtc is null
            && next.People.Count > 0 && next.People.All(p => p.DraftReady))
            next = next with { DraftStartUtc = DateTime.UtcNow };
        next = next.WithOpenFloor();
        Now = next;
        Tell(new LobbyEvent.Changed());
        foreach (var (peer, guest) in _guests)
            if (guest.SaidHello) peer.Send(new NetMessage.LobbyIs(next));
        TellLeftOut();
    }

    // ---- guests ----

    private void Accept()
    {
        while (true)
        {
            TcpClient client;
            try { client = _listener!.AcceptTcpClient(); }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                lock (Gate) if (IsClosed) return;
                if (ex is not SocketException) return;
                Thread.Sleep(50);       // somebody hung up while joining
                continue;
            }

            try
            {
                var peer = new Peer(client, OnMessage, OnClosed);
                lock (Gate)
                {
                    // Make room from callers that never said who they are.
                    foreach (var silent in _guests.Where(g => !g.Value.SaidHello && DateTime.UtcNow - g.Value.Since > HelloLimit).Select(g => g.Key).ToArray())
                        ThreadPool.QueueUserWorkItem(_ => silent.Dispose());
                    if (IsClosed || _guests.Count >= MaxLines) { client.Close(); continue; }
                    _guests[peer] = new Guest { Id = ++_lastId };
                }
                peer.Open();
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException) { client.Close(); }
        }
    }

    private void OnMessage(Peer from, NetMessage message)
    {
        switch (message)
        {
            case NetMessage.Hello hello:
                if (!ComesBack(from, hello)) Join(from, hello);
                break;

            case NetMessage.Pick pick:
                lock (Gate)
                    if (_guests.TryGetValue(from, out var g) && g.SaidHello)
                    {
                        g.Deck = DeckRules.IsFine(Pack, pick.Deck) ? pick.Deck : null;
                        g.Wizards = Fine(pick.Wizards);
                        Change(Apply(Now, Now.People.First(p => p.Id == g.Id) with { School = pick.School, Place = pick.Place, Ready = pick.Ready, DraftReady = pick.DraftReady, Team = pick.Team, Reached = pick.Reached, Take = pick.Take }));
                    }
                break;

            case NetMessage.Bye:
                lock (Gate)
                    if (_guests.TryGetValue(from, out var leaver)) leaver.SaidBye = true;
                break;

            case NetMessage.Done done:
                lock (Gate)
                    if (_guests.TryGetValue(from, out var back) && back.In is { } over && over.Id == done.Duel)
                    {
                        back.In = null;
                        over.Peers = over.Peers.Where(p => p != from).ToArray();
                        SetBack(back.Id, over, done.Winner);
                        SeatWaitingRogueFight();
                    }
                break;

            case NetMessage.Choice or NetMessage.Gone or NetMessage.Print or NetMessage.Disagree:
                PassOn(from, message);
                break;

            case NetMessage.Tentative or NetMessage.Retract:
                Hosted? jduel; Seat jplace;
                lock (Gate) (jduel, jplace) = _guests.TryGetValue(from, out var jg) && jg.In is not null ? (jg.In, jg.At) : (null, default);
                if (jduel is not null) Judged(jduel, jplace, from, message);
                break;

            case NetMessage.SpeedWish wish:        // item 9a: a guest wants a new speed for their duel
                lock (Gate)
                    if (_guests.TryGetValue(from, out var wg) && wg.In is { } wd && wd.Id == wish.Duel && Enum.IsDefined(wish.Speed))
                        WishSpeed(wd, wg.Id, wish.Speed);
                break;
            case NetMessage.SpeedVote vote:        // item 9a: a guest's Yes/No
                lock (Gate)
                    if (_guests.TryGetValue(from, out var vg) && vg.In is { } vd && vd.Id == vote.Duel)
                        SaySpeed(vd, vg.Id, vote.Yes);
                break;

            case NetMessage.Watch w:
                lock (Gate)
                    if (_guests.TryGetValue(from, out var watcher) && watcher.SaidHello) LetWatch(from, watcher, w.Duel);
                break;

            case NetMessage.MyGear mg:              // [task 6.4] a guest's sets; whether they may wear a piece is looked at when a duel starts
                lock (Gate)
                    if (_guests.TryGetValue(from, out var geared) && geared.SaidHello && (mg.School == GearSets.Every || DuelSetup.IsMainSchool(mg.School)))
                    {
                        geared.Sets[mg.School] = HostGear.Sane(mg.School, mg.Sets);
                        geared.LeftOutFor = null;
                        TellLeftOut();
                    }
                break;

            case NetMessage.HaveGear hg:
                lock (Gate)
                    if (_guests.TryGetValue(from, out var having) && having.SaidHello) OnHaveGear(from, having, hg);
                break;

            case NetMessage.RoguePathVote rpv:      // E9/W6: a guest's vote for the next co-op node
                lock (Gate)
                    if (_guests.TryGetValue(from, out var rg) && rg.SaidHello && Rogue is { } r && r.Run == rpv.Run)
                    { AcceptRogueVote(r, rg.Id, rpv.NodeId); TryResolveRogue(); }
                break;

            case NetMessage.RogueChoice rc when rc.Kind != RogueChoiceKind.Path:    // E9/W7: a guest's per-player reward/chest pick; stamp the real sender and relay
                lock (Gate)
                    if (_guests.TryGetValue(from, out var rcg) && rcg.SaidHello && Rogue is { } rr && rr.Run == rc.Run)
                        RelayReward(rcg.Id, rc.Kind, rc.Picked, rr);
                break;

            case NetMessage.RogueFight rf when rf is { Health: not null, Mana: not null, Fled: not null }:
                lock (Gate) if (_guests.TryGetValue(from, out var fg) && fg.SaidHello) GuestFight(from, fg, rf);
                break;
            case NetMessage.RogueProgress rp:      // E9/W10: a guest's run-level progress; stamp the real sender, store the save, relay, maybe open the round
                lock (Gate)
                    if (_guests.TryGetValue(from, out var rpg) && rpg.SaidHello && Contest is { } cp && cp.Run == rp.Run)
                        RelayProgress(rpg.Id, rp.ReachedRound, rp.Score, rp.Save, rp.RunOver);
                break;

            case NetMessage.RogueResult rres:      // E9/W10: a guest's PvP duel result; apply here and relay to the other computers
                lock (Gate)
                    if (_guests.TryGetValue(from, out var rrg) && rrg.SaidHello && Contest is { } cr && cr.Run == rres.Run)
                        HostContestResult(rres);
                break;

            case NetMessage.RogueBoonPick rbp:     // E9/W10: a guest's boon pick; stamp the real chooser and relay
                lock (Gate)
                    if (_guests.TryGetValue(from, out var bpg) && bpg.SaidHello && Contest is { } cb && cb.Run == rbp.Run)
                        RelayBoonPick(bpg.Id, rbp.BoonId);
                break;

            case NetMessage.RogueBoonVote rbv:     // E9/W10: a guest's boon vote; stamp the real voter and relay
                lock (Gate)
                    if (_guests.TryGetValue(from, out var bvg) && bvg.SaidHello && Contest is { } cv && cv.Run == rbv.Run)
                        RelayBoonVote(bvg.Id, rbv.Recipient, rbv.BoonId);
                break;

            case NetMessage.RogueReady rr:         // F1: a seated guest verified (or failed) the host's pool pack for a pending run
                lock (Gate)
                    if (_guests.TryGetValue(from, out var rdyg) && rdyg.SaidHello)
                        OnRogueReady(rdyg.Id, rr);
                break;

            case NetMessage.Say say:
                int? from_;
                lock (Gate) from_ = _guests.TryGetValue(from, out var speaker) && speaker.SaidHello ? speaker.Id : null;
                if (from_ is { } id) Deliver(id, say.Channel, say.Text);
                break;

            case NetMessage.Unwatch u:
                lock (Gate)
                    if (_live.TryGetValue(u.Duel, out var left)) left.Watchers.Remove(from);
                break;
        }
    }

    /// <summary>Something a guest did in the duel: to the others, and to the duel here. The place is the guest's own, whatever the message says.</summary>
    private void PassOn(Peer from, NetMessage message)
    {
        Hosted duel;
        Seat place;
        lock (Gate)
        {
            if (!_guests.TryGetValue(from, out var g) || g.In is null) return;
            (duel, place) = (g.In, g.At);
        }
        NetMessage? own = message switch
        {
            NetMessage.Choice c when c.Duel == duel.Id => c with { Place = place },
            NetMessage.Gone x when x.Duel == duel.Id => x with { Place = place, Fled = true },
            NetMessage.Print p when p.Duel == duel.Id => p with { Place = place },
            NetMessage.Disagree d when d.Duel == duel.Id => d,
            _ => null,                  // from a duel that is over
        };
        if (own is null) return;
        UnderGate(duel, () =>
        {
            ToDuel(duel, own, except: from);
            if (own is NetMessage.Gone) JudgeLeft(duel, place);     // item 12: the judge stops waiting for a person who fled
        });
    }

    /// <summary>Runs <paramref name="work"/> with the lobby's lock, for work that may call into the host's own duel (the judge's previews and
    /// locks). C5 hang #2: the engine of that duel holds the duel's lock when it hands something out, and handing out takes the lobby's lock;
    /// a guest's line that took the lobby's lock first and then waited for the duel's lock waited for ever. So the duel's lock comes first
    /// here too: one order everywhere.</summary>
    private void UnderGate(Hosted duel, Action work)
    {
        if (duel.Here is { } here) here.Session.Exclusive(() => { lock (Gate) work(); });
        else lock (Gate) work();
    }

    /// <summary>Item 12: a person's tentative pick or take-back reaches the judge. It is relayed to the other people for their live preview; the
    /// judge decides; when a side is now complete the one authoritative "locked" set goes to everybody and resolves here too; a take-back that
    /// came too late is refused. Call from a guest's line (<paramref name="origin"/> = their peer) or the host's own session (origin = null).</summary>
    private void Judged(Hosted duel, Seat place, Peer? origin, NetMessage message)
    {
        UnderGate(duel, () =>
        {
            if (duel.Judge is not { } judge) return;
            NetMessage? relay = message switch
            {
                NetMessage.Tentative t when t.Duel == duel.Id => t with { Place = place },
                NetMessage.Retract r when r.Duel == duel.Id => r with { Place = place },
                _ => null,
            };
            if (relay is null) return;
            foreach (var peer in duel.Peers) if (peer != origin) peer.Send(relay);
            if (duel.Here is { } here && place != here.Own)
            {
                if (origin is not null) JudgingGuest?.Invoke();
                if (relay is NetMessage.Tentative rt) here.Session.FeedTentative(rt.Place, rt.What);
                else here.Session.RetractTentative(place);
            }

            var verdict = message switch
            {
                NetMessage.Tentative t => judge.Tentative(place, t.Round, t.What),
                NetMessage.Retract r => judge.Retract(place, r.Round),
                _ => default,
            };
            if (verdict.Refused is { } refused)
            {
                if (origin is not null) origin.Send(new NetMessage.TakeBackRefused(duel.Id, refused));
                else duel.Here?.Session.NoteTakeBackRefused();
            }
            else if (message is NetMessage.Retract)          // taken: the person may go on choosing (their commands wait for this)
            {
                if (origin is not null) origin.Send(new NetMessage.TakeBackTaken(duel.Id, place));
                else duel.Here?.Session.TakeBackTaken();
            }
            if (verdict.Lock is { } team) SendLock(duel, team, verdict.Round, verdict.Picks);
        });
    }

    /// <summary>Sends one side's locked picks to everybody in the duel and resolves them here. Call through <see cref="UnderGate"/>.</summary>
    private void SendLock(Hosted duel, int team, int round, IReadOnlyList<LockedPick> picks)
    {
        foreach (var peer in duel.Peers) peer.Send(new NetMessage.Locked(duel.Id, team, round, picks));
        duel.Here?.Session.Lock(round, picks);
        ToWatchers(duel, new NetMessage.Locked(duel.Id, team, round, picks));       // the terminal picks never travelled as ordinary choices under the judge
    }

    /// <summary>Item 12: a person left a judged duel; the judge stops waiting for them, which may complete a side. Call through <see cref="UnderGate"/>.</summary>
    private void JudgeLeft(Hosted duel, Seat place)
    {
        if (duel.Judge is not { } judge) return;
        var verdict = judge.Left(place);
        if (verdict.Lock is { } team) SendLock(duel, team, verdict.Round, verdict.Picks);
    }

    /// <summary>A choice or a leave goes to everybody who watches, and is kept for those who come later. Call with the lock held.</summary>
    private void ToWatchers(Hosted duel, NetMessage message)
    {
        if (message is not (NetMessage.Choice or NetMessage.Gone or NetMessage.BackIn or NetMessage.Locked or NetMessage.Away)) return;
        lock (Gate)
        {
            if (message is not NetMessage.Away) duel.Past.Add(message);        // who it waits for: PastOf
            foreach (var w in duel.Watchers) w.Send(message);
            if (duel.HereWatch is { } here) FeedWatched(here, message);
        }
    }

    // ---- item 9a: speed vote, host-as-judge ----

    public override void ProposeSpeed(PlaySpeed speed)
    {
        lock (Gate) if (_hosted is { } duel && Enum.IsDefined(speed)) WishSpeed(duel, 0, speed);
    }

    public override void VoteSpeed(bool yes)
    {
        lock (Gate) if (_hosted is { } duel) SaySpeed(duel, 0, yes);
    }

    /// <summary>A person of a duel proposes a speed. The host asks every OTHER person in that duel (never a computer or a watcher) and starts the
    /// 15 s clock; if there is nobody else to ask, it applies at once. One vote runs per duel at a time; a wish while one is open is ignored.
    /// Call with the lock held.</summary>
    private void WishSpeed(Hosted duel, int fromId, PlaySpeed speed)
    {
        if (_speedPolls.ContainsKey(duel.Id)) return;
        var poll = new SpeedPoll(fromId, speed, PeopleIn(duel));
        _speedPolls[duel.Id] = poll;
        if (poll.Unanimous) { SettleSpeed(duel, apply: true); return; }
        string from = Now.People.FirstOrDefault(p => p.Id == fromId)?.Name ?? "Somebody";
        var asked = new NetMessage.SpeedAsked(duel.Id, from, speed);
        foreach (var (peer, g) in _guests) if (g.In == duel && g.Id != fromId) peer.Send(asked);
        if (_hosted == duel && fromId != 0) Tell(new LobbyEvent.SpeedProposed(from, speed));
        _ = Task.Delay(SpeedVoteTime).ContinueWith(_ => TimeoutSpeed(duel.Id, poll));
    }

    /// <summary>A person's Yes or No to the open vote of their duel. Call with the lock held.</summary>
    private void SaySpeed(Hosted duel, int fromId, bool yes)
    {
        if (!_speedPolls.TryGetValue(duel.Id, out var poll)) return;
        var result = poll.Reply(fromId, yes);
        if (result != SpeedResult.Pending) SettleSpeed(duel, result == SpeedResult.Yes);
    }

    /// <summary>Tells everybody in the duel the outcome and closes the vote. Call with the lock held.</summary>
    private void SettleSpeed(Hosted duel, bool apply)
    {
        if (!_speedPolls.Remove(duel.Id, out var poll)) return;
        var settled = new NetMessage.SpeedSettled(duel.Id, apply ? poll.Speed : (PlaySpeed?)null);
        foreach (var (peer, g) in _guests) if (g.In == duel) peer.Send(settled);
        if (_hosted == duel) Tell(new LobbyEvent.SpeedSettled(apply ? poll.Speed : null));
    }

    /// <summary>The 15 s ran out (or the duel is gone): a still-open vote keeps the old speed. Runs off a timer thread.</summary>
    private void TimeoutSpeed(int duelId, SpeedPoll poll)
    {
        lock (Gate)
        {
            if (!_speedPolls.TryGetValue(duelId, out var open) || open != poll || poll.Done) return;
            if (_live.TryGetValue(duelId, out var duel)) SettleSpeed(duel, apply: false);
            else _speedPolls.Remove(duelId);
        }
    }

    /// <summary>The people now in a duel: the host if it is in this one, and every guest whose current duel this is. Call with the lock held.</summary>
    private IEnumerable<int> PeopleIn(Hosted duel)
    {
        if (_hosted == duel) yield return 0;
        foreach (var g in _guests.Values) if (g.In == duel) yield return g.Id;
    }

    // ---- chat ----

    public override int? ChatDuel { get { lock (Gate) return (_hosted ?? _watched)?.Id; } }

    public override bool CanTeamChat { get { lock (Gate) return _hosted is not null; } }

    public override void Say(ChatChannel channel, string text) => Deliver(0, channel, text);

    private readonly Dictionary<int, Queue<DateTime>> _lastSaid = new();
    /// <summary>At most this many lines in <see cref="SayWindow"/> from one person; more are dropped.</summary>
    internal const int SayLimit = 6;
    internal static readonly TimeSpan SayWindow = TimeSpan.FromSeconds(5);

    /// <summary>A line of somebody: to everybody who may read it. The name is the one the lobby knows, whatever was sent.</summary>
    private void Deliver(int fromId, ChatChannel channel, string text)
    {
        if (CleanChat(text) is not { } clean || !Enum.IsDefined(channel)) return;
        lock (Gate)
        {
            if (IsClosed || Now.People.FirstOrDefault(p => p.Id == fromId) is not { } who) return;
            var times = _lastSaid.TryGetValue(fromId, out var q) ? q : _lastSaid[fromId] = new Queue<DateTime>();
            var now = DateTime.UtcNow;
            while (times.Count > 0 && now - times.Peek() > SayWindow) times.Dequeue();
            if (times.Count >= SayLimit) return;
            times.Enqueue(now);

            ChatLine line;
            if (channel == ChatChannel.Lobby) line = new ChatLine(ChatChannel.Lobby, who.Name, clean);
            else
            {
                var duel = fromId == 0 ? _hosted : _guests.Values.FirstOrDefault(g => g.Id == fromId)?.In;
                if (duel is null || !duel.Teams.TryGetValue(fromId, out int team)) return;      // somebody who watches writes only in the lobby
                line = new ChatLine(ChatChannel.Team, who.Name, clean, duel.Id, team);
            }
            var said = new NetMessage.Said(line);
            foreach (var (peer, guest) in _guests)
                if (guest.SaidHello && Reads(line, guest.Id, guest.In, duel => duel.Watchers.Contains(peer))) peer.Send(said);
            if (Reads(line, 0, _hosted, duel => _watched == duel)) Heard(line);
        }
    }

    /// <summary>Whether this person reads the line: the lobby's lines everybody, a team line the wizards of that side and those who
    /// watch the duel, but never a wizard of the other side. Call with the lock held.</summary>
    private bool Reads(ChatLine line, int id, Hosted? fights, Func<Hosted, bool> watches)
    {
        if (line.Channel == ChatChannel.Lobby) return true;
        var duel = _live.GetValueOrDefault(line.Duel) ?? (fights?.Id == line.Duel ? fights : null);
        if (duel is null) return false;
        bool fought = duel.Teams.TryGetValue(id, out int side);
        if (fought && side != line.Team) return false;
        return fights == duel || watches(duel);
    }

    private IReadOnlyList<LiveDuel> LiveList() => _live.Values.OrderBy(d => d.Id).Select(d => new LiveDuel(d.Id, d.Title, IsOver(d))).ToArray();

    /// <summary>A kept tournament duel whose result is in: its match has a winner (people duels: everybody is back and it was reported;
    /// computers alone: the background fight reported it). A single duel (no match) is removed on finish, so it is never "over" here.</summary>
    private bool IsOver(Hosted d) =>
        d.Match is { } m && _tournament?.State.Matches.FirstOrDefault(x => x.Id == m.Match)?.Winner is not null;

    /// <summary>"Ben against Aric": the people, or the names of the computers.</summary>
    private static string TitleOf(DuelPlan plan) => Replay.TitleOf(plan);

    private Hosted? _watched;

    public override void Watch(int duel)
    {
        DuelSession session;
        string title;
        lock (Gate)
        {
            if (IsClosed || _hosted is not null || !_live.TryGetValue(duel, out var seen) || IsOver(seen)) return;   // item 10: a finished duel is not watched
            StopWatchingLocked();
            session = WatchFrom(seen.Pack, seen.Plan, PastOf(seen), inStep: seen.Returns);
            seen.HereWatch = session;
            _watched = seen;
            title = seen.Title;
        }
        Tell(new LobbyEvent.Watching(session, title));
    }

    public override void StopWatching()
    {
        lock (Gate) StopWatchingLocked();
    }

    private void StopWatchingLocked()
    {
        if (_watched is not { } w) return;
        w.HereWatch?.Dispose();
        w.HereWatch = null;
        _watched = null;
    }

    private void Join(Peer from, NetMessage.Hello hello)
    {
        string? why;
        lock (Gate)
        {
            if (!_guests.TryGetValue(from, out var guest) || guest.SaidHello) return;
            if (hello.Stamp != GameStamp.Value)
                why = "The host has another version of WizardsDuel. Both of you need the same one.";
            else if (hello.Career is not null)
                why = $"{Now.People[0].Name} has a lobby open, not a career world. Join it with \"Play with others\".";
            else if (PlayerName.Clean(hello.Name, out why) is { } name)
            {
                if (Now.People.Count + _places.Keys.Count(id => Now.People.All(p => p.Id != id)) >= MaxPeople)          // [task 7.7] who may come back has room
                    why = $"This lobby is full: {MaxPeople} people are in it.";
                else if (Now.People.Any(p => PlayerName.Same(p.Name, name)))
                    why = $"Somebody called {name} is already in this lobby. Sign in with another username.";
                // A boss lobby seats everybody on team 0; otherwise two people mostly want to duel each other, so the other side first.
                else
                {
                    var place = SeatFor(out var room);
                    // E6a (0.8.4.3): in a plain lobby somebody past the 2×SideSize seats still joins, with no seat, and sits out the duel (they may
                    // watch). U14 (E6b): a TOURNAMENT lobby does the same — a tournament's places do not matter, so >16 people join (NoSeat) up to the
                    // 32 cap and all enter the tournament. The MaxPeople guard above keeps the count under the cap. Only a BOSS lobby keeps the refusal.
                    if (place is null && Now.Boss is null) (place, room) = (LobbyState.NoSeat, Now);
                    if (place is not { } seat) why = "All places in this lobby are taken.";
                    else
                    {
                        guest.SaidHello = true;
                        from.Name = name;
                        var person = new LobbyPerson(guest.Id, name, DuelSetup.IsMainSchool(hello.School) ? hello.School : null, seat, false, false)
                        {
                            Badge = hello.Badge is { Length: > 0 and <= 40 } badge ? badge : null, Looks = hello.Looks, JoinedAt = ++_joined, Reached = Math.Clamp(hello.Reached, 1, Roguelike.Arcs.All.Count),
                        };
                        var next = room with { People = room.People.Append(person).ToArray() };
                        from.Send(new NetMessage.Welcome(guest.Id, next));
                        Change(next);
                        Tell(new LobbyEvent.News($"{name} joined."));
                    }
                }
            }
        }
        if (why is null) return;
        from.Send(new NetMessage.Refused(why));
        ThreadPool.QueueUserWorkItem(_ => from.Dispose());      // not here: this is the line's own thread
    }

    /// <summary>The place for a new guest, and the lobby with room for them. D1 (0.8.4.2): on the mode selection page of an ordinary lobby no duel
    /// rules are shown, so a joiner who finds every place taken widens the sides by one (up to <see cref="DuelChoices.MaxSide"/>) instead of being
    /// refused; the sub-pages keep their places. Null when there is none. Call with the lock held.</summary>
    private Seat? SeatFor(out LobbyState room)
    {
        room = Now;
        if (Now.Boss is not null) return Now.FirstFree(0);
        if (Now.FirstFree(1, 0) is { } free) return free;
        if (Now.Step != LobbyStep.Modes || Now.SideSize >= DuelChoices.MaxSide) return null;
        room = Now with { SideSize = Now.SideSize + 1 };
        return room.FirstFree(1, 0);
    }

    private void OnClosed(Peer peer) => WithDuel(() => _guests.GetValueOrDefault(peer)?.In, duel =>
    {
        if (!_guests.Remove(peer, out var guest)) return;
        foreach (var d in _live.Values) d.Watchers.Remove(peer);
        var (place, fled) = (guest.At, guest.SaidBye);
        if (duel is not null)
        {
            duel.Peers = duel.Peers.Where(p => p != peer).ToArray();
            duel.StillIn--;
        }
        if (IsClosed || !guest.SaidHello) return;
        var was = Now.People.First(p => p.Id == guest.Id);
        string name = was.Name;
        if (_places.TryGetValue(guest.Id, out var place_)) place_.Person = was;
        // [2026-12-22] A line lost in a co-op fight: the fight waits for them. Not for who closed the game.
        var awaited = duel is { Returns: true, End: null } && duel == _fight && !fled && !duel.Fled.ContainsKey(guest.Id) && _places.ContainsKey(guest.Id) ? new Awaited { Place = place } : null;
        if (awaited is not null) duel!.Awaits[guest.Id] = awaited;
        // E6l: Withdraw is TEAM-granular (it takes a team id). In a SOLO tournament the entrant id IS the person's lobby id, so a leaver is
        // withdrawn as today. In a TEAM tournament a person is one MEMBER of a team (their lobby id is NOT the team id), so we do NOT withdraw:
        // the team plays on with its remaining/stored members, and the leaver's seat in any duel they were in counts as fled (the Gone path below).
        if (Now.Tournament is not { TeamSize: > 1 }) _tournament?.Withdraw(guest.Id);
        Change(Now with { People = Now.People.Where(p => p.Id != guest.Id).ToArray(), Standing = _tournament?.State });
        Tell(new LobbyEvent.News(guest.SaidBye ? $"{name} left." : $"The line to {name} was lost."));
        // E9/W10: a guest who drops during a competitive run is away: nobody waits for them, the PvP round that is on is settled for them, and the later ones go on without them; their run and score stay
        // known. The host opens the round if that completes the gate. [task 7.2] The other guests are told (RogueLeft), and a co-op party goes on without them in the same way.
        if ((Rogue?.PartyIds ?? Contest?.PartyIds)?.Contains(guest.Id) == true)
        {
            Relay(new NetMessage.RogueLeft(Rogue?.Run ?? Contest!.Run, guest.Id));
            ApplyRogueLeft(guest.Id);
            TryResolveRogue();
            ResolveLeavers();
            TryOpenContestRound();
        }
        // [F1] A guest that drops DURING the pool-transfer barrier (before the run begins) simply leaves — it was never in the run. Drop it from the barrier and, if the
        // remaining present seated guests have all matched, begin; the Peer's silence-cut is the backstop for a guest that neither replies nor drops (it is cut, then removed here).
        if (_pending is { } pend && pend.Awaiting.Remove(guest.Id) && pend.Awaiting.Count == 0) CommitPending();
        GearCame(guest.Id);
        SettleFight();
        SeatWaitingRogueFight();            // [bugfix 2026-12-17] the one the next co-op fight waited for has left: seat it for the rest
        if (duel is null) return;
        if (awaited is not null) WaitFor(duel, guest.Id, awaited);
        else GoneFrom(duel, place, fled);          // item 12: the judge stops waiting for a person whose line was lost
    });
}
