using System.Net;
using System.Net.Sockets;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Net;

/// <summary>The lobby at the computer that opened it. It takes guests in, keeps the one true <see cref="LobbyState"/>, starts duels and passes
/// each person's choices on to the others, also while its own person has already left the duel.</summary>
public sealed class HostLobby : Lobby
{
    private const int MaxLines = MaxPeople + 8;                // with a few that have not said who they are yet
    internal static TimeSpan HelloLimit { get; set; } = TimeSpan.FromSeconds(10);
    /// <summary>Item 9a: how long the other people have to all agree to a proposed speed before it is kept (user: 15 s). Settable for tests.</summary>
    internal static TimeSpan SpeedVoteTime { get; set; } = TimeSpan.FromSeconds(15);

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
        public required IReadOnlyDictionary<int, int> Teams { get; init; }    // the side of each person who fights it, also after they left
        public DuelJudge? Judge;                                // item 12: the host-as-judge take-back for a multiplayer PvE duel (null otherwise)
    }

    private readonly Dictionary<int, Hosted> _live = new();     // the duels that can be watched
    private readonly Dictionary<int, SpeedPoll> _speedPolls = new();    // item 9a: one open speed vote per duel, by duel id

    private readonly TcpListener? _listener;                    // null = nobody can join
    private readonly Thread? _accept;
    private readonly Dictionary<Peer, Guest> _guests = new();
    private Hosted? _hosted;                                    // the duel the host's own person is in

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
        : base(pack, new LobbyState(rules.Format, Math.Clamp(rules.SideSize, 1, DuelChoices.MaxSide), rules.EasyOpponent,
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
    public static HostLobby? Open(ContentPack pack, string playerName, DuelChoices rules, out string? whyNot, int port = DefaultPort)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(rules);
        if (PlayerName.Clean(playerName, out whyNot) is not { } name) return null;
        var listener = new TcpListener(port == 0 ? IPAddress.Loopback : IPAddress.Any, port) { ExclusiveAddressUse = true };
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

    // ---- the host's person ----

    private protected override void Want(LobbyPerson me)
    {
        lock (Gate) Change(Apply(Now, me with { Ready = true }));     // the host is ready by starting
    }

    /// <summary>Changes the rules. Everybody has to say ready again. Nothing happens when there are more people than places.</summary>
    /// <param name="level">The level of every wizard; null = as it is.</param>
    public void SetRules(DuelFormat format, int sideSize, bool easy, int? level = null)
    {
        lock (Gate)
        {
            if (Now.RulesLocked) return;                                 // locked once the draft opens, for the whole tournament (item 14/BG)
            if (Now.Boss is not null) return;                            // the rules of a boss lobby are fixed; leave it with SetBoss(null) first
            int size = Math.Clamp(sideSize, 1, DuelChoices.MaxSide);
            int fit = WizardLevels.Fit(level ?? Now.Level);
            if (Now.People.Count > 2 * size || (format, size, easy, fit) == (Now.Format, Now.SideSize, Now.Easy, Now.Level)) return;
            var next = Now with { Format = format, SideSize = size, Easy = easy, Level = fit, People = Now.People.Where(p => p.Place.Position < size).ToArray() };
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
            var set = new ComputerPick(seat, school, deck, pick.Easy);
            var others = (Now.Computers ?? Array.Empty<ComputerPick>()).Where(c => c.Seat != seat);
            var all = (set is { School: null, Deck: null, Easy: null } ? others : others.Append(set))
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
            Change(Now with { Step = step, ModeId = GameModes.IdOf(step), People = Now.People.Select(p => p with { Ready = p.IsHost }).ToArray() });
        }
    }

    /// <summary>Starts the duel for everybody. Gives the reason when it cannot start now, otherwise null.</summary>
    public string? StartDuel(int? seed = null)
    {
        lock (Gate)
        {
            if (IsClosed) return "The lobby is closed.";
            if (Now.WhyNotStart() is { } why) return why;
            if (Now.IsTournamentOn) return "The tournament is still going on.";

            var plan = Now.Plan(seed ?? Random.Shared.Next(), id => id == 0 ? MyDeck : _guests.Values.FirstOrDefault(g => g.Id == id)?.Deck);
            var me = Now.People.First(p => p.IsHost);
            plan = DuelSetup.DealRandomDecks(Pack, plan, HomeMade, place => place == me.Place && me.School is null);
            Now = Now with { People = Now.People.Select(p => p with { Ready = p.IsHost }).ToArray() };
            // Only seated people are in the duel; unseated people (E6a) stay in the lobby and may watch the live duel.
            Begin(plan, Now.People.Where(p => Now.IsPlace(p.Place)).ToDictionary(p => p.Id, p => p.Place));
            return null;
        }
    }

    /// <summary>Starts a duel for these people (id and place). Call with the lock held: a guest's first choice waits for it, and goes to the
    /// others after their start.</summary>
    private void Begin(DuelPlan plan, IReadOnlyDictionary<int, Seat> places, Tournament.Duel? match = null)
    {
        var duel = new Hosted { Id = ++_lastDuel, Plan = plan, Match = match, StillIn = places.Count, Title = TitleOf(plan), Teams = places.ToDictionary(p => p.Key, p => p.Value.Team) };
        // Item 12 (host-as-judge take-back): a PvE duel gets a judge. It is the only thing that decides when a side locks, so every computer
        // resolves the same picks. PvP and single duels keep their old immediate-pick path (the sessions never send a tentative there).
        if (plan.Format == DuelFormat.PvE) duel.Judge = new DuelJudge(places.Values.ToDictionary(s => s, s => s.Team));
        _live[duel.Id] = duel;
        var peers = new List<Peer>();
        foreach (var (peer, guest) in _guests)
        {
            if (!guest.SaidHello || !places.TryGetValue(guest.Id, out var at)) continue;
            (guest.In, guest.At) = (duel, at);
            foreach (var d in _live.Values) d.Watchers.Remove(peer);        // a duel of their own: no more watching
            peer.Send(new NetMessage.Start(duel.Id, plan, at));
            peers.Add(peer);
        }
        duel.Peers = peers.ToArray();
        if (places.TryGetValue(0, out var mine))
        {
            StopWatchingLocked();
            _hosted = duel;
            Duel = duel.Here = new NetDuel(Pack, duel.Id, plan, mine, m =>
            {
                HostSends?.Invoke();
                // The host's own tentative/take-back goes through the judge like a guest's (the host is a person too); everything else is
                // passed on to the guests and watchers as before.
                if (m is NetMessage.Tentative or NetMessage.Retract) { Judged(duel, mine, origin: null, m); return; }
                foreach (var peer in duel.Peers) peer.Send(m);
                ToWatchers(duel, m);
            });
        }
        Change(Now with { People = Now.People.Select(p => places.ContainsKey(p.Id) ? p with { InDuel = true } : p).ToArray(), Live = LiveList() });
        if (duel.Here is { } here) Tell(new LobbyEvent.DuelStarted(here.Session, plan, here.Own));
    }

    private protected override void Done(int? winner)
    {
        lock (Gate)
        {
            var duel = _hosted;
            _hosted = null;
            SetBack(0, duel, winner);
        }
    }

    /// <summary>Somebody is back from a duel. Call with the lock held.</summary>
    private void SetBack(int id, Hosted? duel, int? winner)
    {
        var next = Now with { People = Now.People.Select(p => p.Id == id ? p with { InDuel = false } : p).ToArray() };
        if (duel is null) { Change(next); return; }
        duel.StillIn--;
        if (duel.StillIn <= 0 && duel.Match is null) _live.Remove(duel.Id);      // a tournament keeps its duels to watch for the round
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
            int draw = seed ?? Random.Shared.Next();
            // U14/E6b: a tournament's places do not matter, so EVERY person enters (seated AND unseated alike), not just the seated ones. The size is
            // the host-set one, DECOUPLED from the ≤8 duel side size (team mode: the team count; solo: the entrant count, falling back to 2×SideSize).
            if (rules.TeamSize > 1) _tournament = StartTeams(rules, draw);
            else
            {
                var people = Now.People.Select(p => (p.Id, p.Name, WizardsOf(p.Id))).ToArray();
                int size = Math.Clamp(Now.TournamentSize ?? 2 * Now.SideSize, Math.Max(2, people.Length), Tournament.MaxEntrants);
                _tournament = new Tournament(Pack, rules, Now.Format, Now.Level, Now.Easy, people, size, draw, HomeMade) { TurnSeconds = Now.Rules.SecondsFor(Now.Format), Stats = Now.Rules.Stats.IsDefault ? null : Now.Rules.Stats.Fit(), FastPvP = Now.Rules.FastFor(Now.Format), PetPlaces = Now.Rules.PetPlaces };
            }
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
        return new Tournament(Pack, rules, Now.Format, Now.Level, Now.Easy, teams, count, seed, HomeMade)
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
        if (places.Count > 0) { Begin(duel.Plan, places, duel); return; }
        _live[++_lastDuel] = new Hosted { Id = _lastDuel, Plan = duel.Plan, Match = duel, Title = TitleOf(duel.Plan), Teams = new Dictionary<int, int>() };     // computers alone: watched from its plan

        var tournament = _tournament;
        Task.Run(() =>
        {
            int side;
            try { side = Tournament.Fight(Pack, duel.Plan); }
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
        Now = next;
        Tell(new LobbyEvent.Changed());
        foreach (var (peer, guest) in _guests)
            if (guest.SaidHello) peer.Send(new NetMessage.LobbyIs(next));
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
                Join(from, hello);
                break;

            case NetMessage.Pick pick:
                lock (Gate)
                    if (_guests.TryGetValue(from, out var g) && g.SaidHello)
                    {
                        g.Deck = DeckRules.IsFine(Pack, pick.Deck) ? pick.Deck : null;
                        g.Wizards = Fine(pick.Wizards);
                        Change(Apply(Now, Now.People.First(p => p.Id == g.Id) with { School = pick.School, Place = pick.Place, Ready = pick.Ready, DraftReady = pick.DraftReady, Team = pick.Team }));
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
                    if (_guests.TryGetValue(from, out var watcher) && watcher.SaidHello && watcher.In is null && _live.TryGetValue(w.Duel, out var seen) && !IsOver(seen))
                    {
                        foreach (var d in _live.Values) d.Watchers.Remove(from);
                        seen.Watchers.Add(from);
                        from.Send(new NetMessage.Watching(seen.Id, seen.Plan, seen.Past.ToArray()));
                    }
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
        foreach (var peer in duel.Peers)
            if (peer != from) peer.Send(own);
        duel.Here?.Take(own);
        UnderGate(duel, () =>
        {
            ToWatchers(duel, own);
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
        // The terminal picks never travelled as ordinary choices under the judge, so record each for the watchers and late-comers now.
        foreach (var p in picks) ToWatchers(duel, new NetMessage.Choice(duel.Id, p.Place, p.What));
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
        if (message is not (NetMessage.Choice or NetMessage.Gone)) return;
        lock (Gate)
        {
            duel.Past.Add(message);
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
            session = DuelSession.Watch(Pack, seen.Plan);
            foreach (var m in seen.Past) FeedWatched(session, m);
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
            else if (PlayerName.Clean(hello.Name, out why) is { } name)
            {
                if (Now.People.Count >= MaxPeople)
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
                        var person = new LobbyPerson(guest.Id, name, DuelSetup.IsMainSchool(hello.School) ? hello.School : null, seat, false, false)
                        {
                            Badge = hello.Badge is { Length: > 0 and <= 40 } badge ? badge : null, Looks = hello.Looks, JoinedAt = ++_joined,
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

    private void OnClosed(Peer peer)
    {
        Hosted? duel;
        Seat place;
        bool fled;
        lock (Gate)
        {
            if (!_guests.Remove(peer, out var guest)) return;
            (duel, place, fled) = (guest.In, guest.At, guest.SaidBye);
            if (duel is not null)
            {
                duel.Peers = duel.Peers.Where(p => p != peer).ToArray();
                duel.StillIn--;
            }
            if (IsClosed || !guest.SaidHello) return;
            string name = Now.People.First(p => p.Id == guest.Id).Name;
            // E6l: Withdraw is TEAM-granular (it takes a team id). In a SOLO tournament the entrant id IS the person's lobby id, so a leaver is
            // withdrawn as today. In a TEAM tournament a person is one MEMBER of a team (their lobby id is NOT the team id), so we do NOT withdraw:
            // the team plays on with its remaining/stored members, and the leaver's seat in any duel they were in counts as fled (the Gone path below).
            if (Now.Tournament is not { TeamSize: > 1 }) _tournament?.Withdraw(guest.Id);
            Change(Now with { People = Now.People.Where(p => p.Id != guest.Id).ToArray(), Standing = _tournament?.State });
            Tell(new LobbyEvent.News(guest.SaidBye ? $"{name} left." : $"The line to {name} was lost."));
        }
        lock (Gate) foreach (var d in _live.Values) d.Watchers.Remove(peer);
        if (duel is null) return;
        var gone = new NetMessage.Gone(duel.Id, place, fled);
        foreach (var other in duel.Peers) other.Send(gone);
        duel.Here?.Take(gone);
        ToWatchers(duel, gone);
        UnderGate(duel, () => JudgeLeft(duel, place));        // item 12: the judge stops waiting for a person whose line was lost
    }
}
