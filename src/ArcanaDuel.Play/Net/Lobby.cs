using System.Text.Json.Serialization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>Somebody in the lobby. <paramref name="Id"/> 0 is the host.</summary>
public sealed record LobbyPerson(int Id, string Name, string? School, Seat Place, bool Ready, bool InDuel)
{
    /// <summary>The name of the badge they wear, and their plate trims by school.</summary>
    public string? Badge { get; init; }
    public IReadOnlyDictionary<string, string>? Looks { get; init; }

    /// <summary>In a draft tournament: this person has picked all their packs and is ready for the draft to begin (user, 0.8.4.1, item 7). It is
    /// SEPARATE from <see cref="Ready"/> (which is "ready to start the tournament"): when everybody is draft-ready the host opens the packs for all
    /// at once. Changing your packs clears it.</summary>
    public bool DraftReady { get; init; }

    /// <summary>The number the host gave this person at the moment it accepted their hello (0.8.4.2, D3): the host is 0, the first to join 1, and so
    /// on. People are listed host first, then by this number, never by the clock and never by <see cref="Id"/> (a connection that opened first may
    /// say hello last).</summary>
    public int JoinedAt { get; init; }

    /// <summary>In a team tournament (0.8.4.3, U14/GI-GL): the team this person picked, 0-based, or null = not on a team yet. People pick it in the
    /// lobby with <see cref="Lobby.PickTeam"/>; the host may re-draw everyone's with <see cref="HostLobby.ShuffleTeams"/>. Computers fill the empty
    /// slots when the tournament starts (never a lobby person). Ignored by a solo tournament and a plain/boss lobby. Append-only: an init property, so
    /// an old <see cref="LobbyPerson"/> on the wire or a save defaults it to null.</summary>
    public int? Team { get; init; }

    /// <summary>[task 7.8] The highest floor this person may start a run on (<see cref="RunStore.StartableFloors"/> of their own file).</summary>
    public int Reached { get; init; } = 1;
    /// <summary>[task 7.8] What they want to buy for the next run (null = nothing). They pay when it begins.</summary>
    public RunUpgrades? Take { get; init; }
    /// <summary>The last <see cref="NetMessage.Pick.Number"/> the host has heard of this person: an older one means there are clicks still on the way.</summary>
    public int Heard { get; init; }

    /// <summary>Monster Lanes: the school of the wizard they bring.</summary>
    public string? LaneSchool { get; init; }
    /// <summary>And the whole deck: everybody sees it in the lobby (user, 2026-12-29: "should show a preview of the enemy's and teammates decks").</summary>
    public Lanes.LaneDeck? Lanes { get; init; }

    [JsonIgnore] public bool IsHost => Id == 0;
}

/// <summary>Which page of the lobby everybody stands on (0.8.4.2, spec 5.3). The host moves it with <see cref="HostLobby.GoTo"/>; guests follow.
/// New ones only at the end: the value travels.</summary>
public enum LobbyStep
{
    /// <summary>The mode selection screen.</summary>
    Modes,
    /// <summary>The duel page.</summary>
    Duel,
    /// <summary>The tournament page.</summary>
    Tournament,
    /// <summary>The boss fights page.</summary>
    Bosses,
    /// <summary>The roguelike page (0.8.4.3, E9). The host picks competitive or co-op there (<see cref="LobbyState.Roguelike"/>). New ones only at the end.</summary>
    Roguelike,
    /// <summary>Monster Lanes: two play, the others watch.</summary>
    Lanes,
}

/// <summary>Which kind of roguelike run a lobby plays (0.8.4.3, E9): everybody on their own map racing for score, or one party sharing the run. The host picks it
/// on the roguelike page (<see cref="HostLobby.SetRoguelike"/>); it travels to guests in <see cref="LobbyState.Roguelike"/>. New ones only at the end: the value travels.</summary>
public enum RoguelikeMode
{
    /// <summary>Everybody plays their own run on the SAME map and meets at PvP rounds; most score wins (U42, <see cref="Roguelike.RunContest"/>).</summary>
    Competitive,
    /// <summary>Up to four wizards share ONE run as a party (<see cref="Roguelike.RunCoop"/>).</summary>
    Coop,
}

/// <summary>How the lobby stands. A copy: it does not change.</summary>
/// <param name="Difficulty">How the computer wizards play. Serialized as a string; every default is Medium, never default(Difficulty) = Easy.</param>
public sealed record LobbyState(DuelFormat Format, int SideSize, Difficulty Difficulty, IReadOnlyList<LobbyPerson> People)
{
    /// <summary>The level of every wizard.</summary>
    public int Level { get; init; } = WizardLevels.Default;

    /// <summary>The host's rules page: the time to choose and, later, more.</summary>
    public GameRules Rules { get; init; } = new();

    /// <summary>The page the lobby is on; a guest's screen shows the same one. Part of the serialized record, so it travels to guests. See <see cref="HostLobby.GoTo"/>.</summary>
    public LobbyStep Step { get; init; } = LobbyStep.Modes;

    /// <summary>The mode id of <see cref="Step"/> ("duel", "tournament", "bosses", "roguelike", see <see cref="GameModes"/>); null on <see cref="LobbyStep.Modes"/>.</summary>
    public string? ModeId { get; init; }

    /// <summary>The sub-mode of a roguelike lobby (0.8.4.3, E9): competitive or co-op, the host's pick (<see cref="HostLobby.SetRoguelike"/>). Set only while
    /// <see cref="Step"/> is <see cref="LobbyStep.Roguelike"/> (the host's <see cref="HostLobby.GoTo"/> sets it to <see cref="RoguelikeMode.Competitive"/> on
    /// entry and clears it on leaving); null for every other page. Part of the serialized record, so it travels to guests. Append-only: an init property, so
    /// an old state on the wire or a save defaults it to null.</summary>
    public RoguelikeMode? Roguelike { get; init; }

    /// <summary>[task 7.8] The floor the next run starts on (<see cref="HostLobby.SetStartFloor"/>): never above what everybody seated for the run has reached.</summary>
    public int StartFloor { get; init; } = 1;

    /// <summary>[user 2026-12-21: "everyone"] The highest floor that everybody seated for this kind of run has reached.</summary>
    public int FloorsOpen(RoguelikeMode mode) => RunRoster(mode).Select(p => p.Reached).DefaultIfEmpty(1).Min();

    /// <summary>Why a run can not start on this floor, with the names of who has not reached it, or null.</summary>
    public string? WhyNotFloor(RoguelikeMode mode, int floor) =>
        RunRoster(mode).Where(p => p.Reached < floor).Select(p => p.Name).ToArray() is { Length: > 0 } names ? RunBankText.FloorClosed(floor, names) : null;

    /// <summary>The state with a start floor open to everybody seated, and with no more stash gold than that floor allows.</summary>
    internal LobbyState WithOpenFloor()
    {
        if (Step != LobbyStep.Roguelike || Roguelike is not { } mode) return this;
        int floor = Math.Clamp(StartFloor, 1, FloorsOpen(mode));
        return this with
        {
            StartFloor = floor,
            People = People.Select(p => p.Take is { } take && take.Gold > RunBank.GoldPerFloor * floor ? p with { Take = take with { Gold = RunBank.GoldPerFloor * floor } } : p).ToArray(),
        };
    }

    /// <summary>This lobby fights the eight bosses (boss-4v8.md) in this mode; null = an ordinary lobby. When set, the people side is
    /// team 0 only with <see cref="BossFights.Wizards"/> (4) places, team 1 is the eight bosses (never joinable), the format is PvE and
    /// there is no tournament. Part of the serialized record, so it travels to guests. See <see cref="HostLobby.SetBoss"/>.</summary>
    public BossMode? Boss { get; init; }

    /// <summary>The lobby plays a tournament by these rules; null = single duels. It has two entrants for each wizard a side, and the places do
    /// not matter.</summary>
    public TournamentRules? Tournament { get; init; }

    /// <summary>The size the host set for a tournament (0.8.4.3, U14), DECOUPLED from the ≤8 duel side size: for a solo tournament the number of
    /// entrants (2..32), for a team tournament the number of teams (2..32/TeamSize). Null = the host has not set one: a solo tournament then falls
    /// back to 2×<see cref="SideSize"/> (today's coupling), a team tournament to 2 teams. Set with <see cref="HostLobby.SetTournamentSize"/>.
    /// Append-only: an init property, so an old state on the wire or a save defaults it to null.</summary>
    public int? TournamentSize { get; init; }

    /// <summary>How many teams a team tournament of this lobby has (0.8.4.3, GI-GL): the host-set <see cref="TournamentSize"/> if any, else 2,
    /// clamped to 2..32/<paramref name="teamSize"/>. The entrants the team constructor builds.</summary>
    internal int TeamCountFor(int teamSize) =>
        Math.Clamp(TournamentSize ?? 2, 2, ArcanaDuel.Play.Tournament.MaxEntrants / Math.Clamp(teamSize, 2, 4));
    /// <summary>The tournament that goes on or has just ended.</summary>
    public TournamentState? Standing { get; init; }
    [JsonIgnore] public bool IsTournamentOn => Standing is { IsOver: false };

    /// <summary>In a draft tournament, the moment the host opened the packs for everybody (user, 0.8.4.1, item 7): set once every person is
    /// <see cref="LobbyPerson.DraftReady"/>, null before that. It is the host's own clock, the agreed start signal carried in the shared state;
    /// each client anchors its own build countdown to when it first sees this set (duration from <c>DraftRules.Minutes</c>). While it is set the
    /// draft is open and nobody may change their packs. Cleared when the tournament actually starts or the draft is reconfigured.</summary>
    public DateTime? DraftStartUtc { get; init; }

    /// <summary>The rules of the draft and the later modes are locked (user, 0.8.4.1, item 14/BG): from the moment the draft is opened
    /// (<see cref="DraftStartUtc"/>) and for the whole tournament, until it is over. The host mutators refuse while this is true.</summary>
    [JsonIgnore] public bool RulesLocked => DraftStartUtc is not null || IsTournamentOn;

    /// <summary>The duels that can be watched now (user, 2026-12-05, item 12).</summary>
    public IReadOnlyList<LiveDuel>? Live { get; init; }

    /// <summary>What the host set for single computer wizards of the places nobody took (0.8.4.1, item 11): school, deck, play style. A place
    /// without one is as before: random school, random deck, the lobby's difficulty (a boss lobby: standard = Medium). Part of the serialized record, so
    /// every computer sees it; the plan derives only from this and the seed. See <see cref="HostLobby.SetComputer"/>.</summary>
    public IReadOnlyList<ComputerPick>? Computers { get; init; }

    /// <summary>What the host set for this place, or null.</summary>
    public ComputerPick? ComputerAt(Seat place) => Computers?.FirstOrDefault(c => c.Seat == place);

    /// <summary>The computer wizard of an empty place with what the host set for it on top (as <c>DuelSetup.PlanFor</c> does for the start
    /// screen): its school, a deck of that school, and how it plays; whatever is not set stays as <paramref name="seat"/> has it.
    /// <paramref name="plays"/> false leaves how it plays alone (the helpers of a boss fight always play well).</summary>
    private SeatPlan Computer(Seat place, SeatPlan seat, bool plays = true)
    {
        if (ComputerAt(place) is not { } set) return seat;
        if (DuelSetup.IsMainSchool(set.School)) seat = seat with { School = set.School };
        if (set.Deck is { } deck && deck.School == seat.School) seat = seat with { Deck = deck };
        if (plays && set.Difficulty is { } difficulty) seat = seat with { Difficulty = difficulty };
        return seat;
    }

    /// <summary>The match of Monster Lanes that is on, or null.</summary>
    public int? LanesOn { get; init; }

    /// <summary>Monster Lanes: two against two; and, one against one, whether guard points that are not spent are pips at the start (the host's picks, user 2026-12-29).</summary>
    public bool LaneTeams { get; init; }
    public bool LaneSaved { get; init; } = true;
    /// <summary>The computers' decks of the next match come from this number, so that they can be seen before.</summary>
    public int LaneDice { get; init; }
    /// <summary>The deck the computer brings into this place.</summary>
    public Lanes.LaneDeck ComputerLanes(ArcanaDuel.Content.ContentPack lanePack, int player)
    {
        var deck = Lanes.LaneDeck.Random(lanePack, unchecked(LaneDice * 31 + 5 + player));
        return LaneTeams ? deck with { Guards = [Lanes.LaneDeck.RandomGuard(lanePack, unchecked(LaneDice * 37 + player))] } : deck;
    }

    /// <summary>Monster Lanes: the players as a match numbers them (<see cref="Lanes.LaneMatch.SideOf"/>), null = the computer. Everybody else watches.</summary>
    [JsonIgnore] public IReadOnlyList<LobbyPerson?> LanePlayers => Enumerable.Range(0, LaneTeams ? 4 : 2).Select(p => At(LaneSeat(p))).ToArray();
    public static Seat LaneSeat(int player) => new(Lanes.LaneMatch.SideOf(player), player / 2);

    /// <summary>The places a side has on this page: a match of Monster Lanes can have two.</summary>
    private int PlacesASide => Step == LobbyStep.Lanes ? Math.Max(2, SideSize) : SideSize;

    /// <summary>Why the host can not start a match of Monster Lanes now, or null.</summary>
    public string? WhyNotStartLanes()
    {
        if (LanesOn is not null) return "The match is still going on.";
        if (LanePlayers.All(p => p is null)) return "Nobody has a place.";
        if (People.FirstOrDefault(p => p.InDuel) is { } busy) return $"{busy.Name} is still in the last match.";
        return LanePlayers.FirstOrDefault(p => p is { IsHost: false, Ready: false }) is { } slow ? $"{slow.Name} is not ready yet." : null;
    }

    public LobbyPerson? At(Seat place) => People.FirstOrDefault(p => p.Place == place);

    /// <summary>The people a roguelike run of this <paramref name="mode"/> seats (0.8.4.3, E9, P5b): those with a place in the lobby, host first (join order), up to the most the mode takes
    /// (<see cref="RunContest.MaxPlayers"/> competitive, <see cref="RunCoop.MaxPlayers"/> co-op). The one rule behind both the run's roster (<see cref="HostLobby.StartRoguelike"/>) and what a
    /// screen lists as playing; whoever is past the cap, or has no place, sits the run out.</summary>
    public IReadOnlyList<LobbyPerson> RunRoster(RoguelikeMode mode) =>
        People.Where(p => IsPlace(p.Place)).OrderBy(p => p.JoinedAt).Take(mode == RoguelikeMode.Competitive ? RunContest.MaxPlayers : RunCoop.MaxPlayers).ToArray();

    /// <summary>Why the host cannot start a roguelike run of this <paramref name="mode"/> now, or null: a competitive run needs <see cref="RunContest.MinPlayers"/> wizards, a co-op run one,
    /// and nobody of them may still be in the last fight of the run before (their game takes no new run until they have left it).</summary>
    public string? WhyNotStartRun(RoguelikeMode mode)
    {
        var roster = RunRoster(mode);
        if (mode == RoguelikeMode.Competitive && roster.Count < RunContest.MinPlayers) return $"A competitive run needs at least {RunContest.MinPlayers} wizards.";
        if (roster.Count < RunCoop.MinPlayers) return "Nobody is seated for the run.";
        return WhoIsStillFighting(roster);
    }

    /// <summary>"Ben is still in the last duel.", or null when nobody of these people is.</summary>
    internal static string? WhoIsStillFighting(IEnumerable<LobbyPerson> people) => people.FirstOrDefault(p => p.InDuel) is { } busy ? $"{busy.Name} is still in the last duel." : null;

    /// <summary>The <see cref="LobbyPerson.Place"/> of somebody who is in the lobby but has no duel seat (0.8.4.3, E6a): a plain duel seats only
    /// the first 2×<see cref="SideSize"/> people, and the rest hold this and sit out (they may watch, as spectators do). <see cref="IsPlace"/> is
    /// false for it, so it is never a real duel place and never matched by <see cref="At"/> for a seat. Append-safe for the serialized
    /// <see cref="LobbyPerson"/>: it is only out-of-range Team/Position values, no new wire field.</summary>
    public static readonly Seat NoSeat = new(-1, -1);

    public bool IsPlace(Seat place) =>
        place.Team is 0 or 1 && place.Position >= 0 && place.Position < PlacesASide && (Boss is null || place.Team == 0);

    internal Seat? FirstFree(params int[] teams)
    {
        // Monster Duels: against each other first, the places beside them only then.
        if (Step == LobbyStep.Lanes)
        {
            for (int i = 0; i < PlacesASide; i++)
                foreach (int team in teams)
                    if (At(new Seat(team, i)) is null) return new Seat(team, i);
            return null;
        }
        foreach (int team in teams)
            for (int i = 0; i < PlacesASide; i++)
                if (At(new Seat(team, i)) is null) return new Seat(team, i);
        return null;
    }

    /// <summary>Why the host cannot start the duel now, or null.</summary>
    public string? WhyNotStart()
    {
        if (Tournament is null && People.Count < 2) return "Nobody has joined yet.";
        if (WhoIsStillFighting(People) is { } busy) return busy;
        if (People.FirstOrDefault(p => !p.IsHost && IsPlace(p.Place) && !p.Ready) is { } slow) return $"{slow.Name} is not ready yet.";   // unseated people (E6a) sit out and do not block the start
        return null;
    }

    /// <summary>Why the host cannot start the next round of the tournament now, or null.</summary>
    public string? WhyNotNextRound()
    {
        if (Standing is null) return "No tournament has started.";
        if (Standing.IsOver) return "The tournament is over.";
        if (People.FirstOrDefault(p => p.InDuel) is { } busy) return $"{busy.Name} is still in a duel.";
        return Standing.RoundIsOver ? null : "The computers are still fighting.";
    }

    /// <summary>The duel these people and settings make. A side with people has computer wizards that play well, unless there are
    /// people on both sides: then all computer wizards play the same way.</summary>
    /// <param name="deckOf">The deck of a person, by id; null = a ready-made one.</param>
    internal DuelPlan Plan(int seed, Func<int, Deck?>? deckOf = null)
    {
        if (Boss is { } mode) return BossPlan(seed, mode, deckOf);
        bool both = People.Any(p => p.Place.Team == 0) && People.Any(p => p.Place.Team == 1);
        SeatPlan[] Side(int team)
        {
            bool people = People.Any(p => p.Place.Team == team);
            return Enumerable.Range(0, SideSize).Select(i => At(new Seat(team, i)) is { } p
                ? new SeatPlan(p.School, p.Name)
                {
                    Deck = deckOf?.Invoke(p.Id) is { } deck && deck.School == p.School ? deck : null,
                    Badge = p.Badge, Look = p.School is null ? null : p.Looks?.GetValueOrDefault(p.School),
                }
                : Computer(new Seat(team, i), new SeatPlan(null, null, both || !people ? Difficulty : Difficulty.Medium))).ToArray();
        }
        return new DuelPlan(Format, seed, Side(0), Side(1)) { Level = Level, TurnSeconds = Rules.SecondsFor(Format), Stats = Rules.Stats.IsDefault ? null : Rules.Stats.Fit(), FastPvP = Rules.FastFor(Format), PetPlaces = Rules.PetPlaces };
    }

    /// <summary>The 4-vs-8 boss duel (boss-4v8.md) this lobby makes: side A is the people on team 0 (their school and deck, like a normal
    /// seat), empty wizard seats are standard computer helpers (NOT the lobby's difficulty — the same strength single-player boss uses,
    /// <see cref="BossFights.PlanFor"/>); side B is the eight bosses by <see cref="BossFights.IdOf"/> in <see cref="BossFights.Schools"/> order.
    /// Level 150, PvE, split side 1, team 0 casts first, no Fast PvP. Everything derives from <paramref name="seed"/>; the host fills random
    /// schools and decks of the computer seats afterwards with <see cref="DuelSetup.DealRandomDecks"/>, exactly as a normal lobby duel.</summary>
    private DuelPlan BossPlan(int seed, BossMode mode, Func<int, Deck?>? deckOf)
    {
        var wizards = Enumerable.Range(0, BossFights.Wizards).Select(i => At(new Seat(0, i)) is { } p
            ? new SeatPlan(p.School, p.Name)
            {
                Deck = deckOf?.Invoke(p.Id) is { } deck && deck.School == p.School ? deck : null,
                Badge = p.Badge, Look = p.School is null ? null : p.Looks?.GetValueOrDefault(p.School),
            }
            : Computer(new Seat(0, i), new SeatPlan(null), plays: false)).ToArray();      // standard (Medium) computer helper, as single-player boss; the host sets its school and deck, never how it plays
        var bosses = BossFights.Schools.Select(s => new SeatPlan(null) { Character = BossFights.IdOf(s, mode) }).ToArray();
        return new DuelPlan(DuelFormat.PvE, seed, wizards, bosses)
        {
            Level = BossFights.Level, SplitTeam = 1, StartingTeam = 0, FastPvP = false, PetPlaces = Rules.PetPlaces,
            TurnSeconds = Rules.SecondsFor(DuelFormat.PvE), Stats = Rules.Stats.IsDefault ? null : Rules.Stats.Fit(), BossCheats = Rules.BossCheats,
        };
    }
}

/// <summary>Where a chat line is said. New ones only at the end: the value travels.</summary>
public enum ChatChannel
{
    /// <summary>Everybody in the lobby, also those who watch or fight.</summary>
    Lobby,
    /// <summary>One side of one duel. Its wizards read it, also when knocked out, and so does everybody who watches that duel, except
    /// a wizard of the other side (rulings of the user, 2026-12-05).</summary>
    Team,
}

/// <summary>One line of chat.</summary>
/// <param name="Duel">The duel of a team line; 0 for the lobby.</param>
/// <param name="Team">The side of a team line (0 or 1).</param>
public sealed record ChatLine(ChatChannel Channel, string From, string Text, int Duel = 0, int Team = 0);

/// <summary>A duel of the lobby that can be watched: "Ben against Aric". <paramref name="Over"/> is true for a finished
/// tournament duel that is kept for the round (user, 0.8.4.1, item 10): it shows as finished and cannot be watched.</summary>
public sealed record LiveDuel(int Id, string Title, bool Over = false);

/// <summary>What a lobby tells its screen. Taken one at a time with <see cref="Lobby.TryTake"/>.</summary>
public abstract record LobbyEvent
{
    public sealed record Changed : LobbyEvent;
    /// <summary>A line for the lobby's list of news: "Ben joined."</summary>
    public sealed record News(string Text) : LobbyEvent;
    /// <summary>The duel begins now.</summary>
    public sealed record DuelStarted(DuelSession Session, DuelPlan Plan, Seat Own) : LobbyEvent;
    /// <summary>The lobby is gone. Nothing more comes.</summary>
    public sealed record Closed(string Why) : LobbyEvent
    {
        /// <summary>The host closed it; false = the line was lost.</summary>
        public bool ByHost { get; init; }
    }
    /// <summary>The duel asked for with <see cref="Lobby.Watch"/> can be watched now.</summary>
    public sealed record Watching(DuelSession Session, string Title) : LobbyEvent;
    /// <summary>Item 9a: another person of this duel wants a new speed; show the prompt and answer with <see cref="Lobby.VoteSpeed"/>.</summary>
    public sealed record SpeedProposed(string From, PlaySpeed Speed) : LobbyEvent;
    /// <summary>Item 9a: the speed vote is settled. <paramref name="Applied"/> set = show at that speed now; null = the old speed stands.</summary>
    public sealed record SpeedSettled(PlaySpeed? Applied) : LobbyEvent;
    /// <summary>The people of the duel here show it at different speeds: the duel waits while everybody picks one for all (<see cref="ISpeedVotes.PickSpeed"/>). Comes again after every pick; a <see cref="SpeedSettled"/> ends it.</summary>
    public sealed record SpeedsDiffer(IReadOnlyList<SpeedOf> People, int Seconds) : LobbyEvent;

    // ---- a roguelike run in a lobby (0.8.4.3, E9, W6): the co-op subset. Each carries a locally-built RogueView snapshot (never sent — only choices travel, every
    // computer reconstructs the run and builds its own view). Append-only at the END: a screen switches on the type and ignores an unknown one, so a later worker (W7,
    // competitive) appends its own events (a gate/scoreboard, a boon offer) WITHOUT touching these. ----

    /// <summary>A co-op run begins now; show the map/backpack for <paramref name="View"/> (the local player's own run). The analogue of <see cref="DuelStarted"/> for a run.</summary>
    public sealed record RogueRunStarted(RogueView View) : LobbyEvent;
    /// <summary>Any run-state change to re-render from the fresh snapshot: a path resolved, a step applied, a player's health/gold/collection moved, a leaver toggled. The analogue of <see cref="Changed"/>, carrying the snapshot.</summary>
    public sealed record RogueChanged(RogueView View) : LobbyEvent;
    /// <summary>A shared co-op fight begins now; drive it exactly like <see cref="DuelStarted"/> (the same <see cref="DuelSession"/>/<see cref="DuelPlan"/>/<see cref="Seat"/> the screens already render), so the screen reuses its duel screen.</summary>
    public sealed record RogueFightStarting(DuelSession Session, DuelPlan Plan, Seat Own) : LobbyEvent;
    /// <summary>Co-op: the party votes the next node; the screen shows <paramref name="Options"/> (the legal nodes) over the map of <paramref name="View"/> and calls <see cref="Lobby.VotePath"/>.</summary>
    public sealed record RoguePathVote(IReadOnlyList<MapNode> Options, RogueView View) : LobbyEvent;
    /// <summary>The run is over (the whole party is down, or the floor's boss fell — <see cref="RogueView.Cleared"/> says which); show the end screen for <paramref name="View"/>.
    /// For a COMPETITIVE run (0.8.4.3, E9, W10) this fires when every present player's local run has ended; <paramref name="View"/> carries the final scoreboard (<see cref="RogueView.Scores"/>),
    /// which the screen orders with <see cref="Roguelike.RunContest.FinalStandings"/> (or reads <see cref="ContestSession.Standings"/>).</summary>
    public sealed record RogueRunOver(RogueView View) : LobbyEvent;

    // ---- the COMPETITIVE subset (0.8.4.3, E9, W10): appended at the END after the co-op events, so a co-op screen that ignores them is untouched. Each carries a locally-built
    // competitive RogueView (its Contest/Scores/PvP/Waiting/MyBoon fields set). ----

    /// <summary>A competitive player is waiting at a PvP-round GATE (E9-q5): show the live scoreboard (<see cref="RogueView.Scores"/>) and who the round is still waiting on
    /// (<see cref="RogueView.Waiting"/>) over the player's own run. Fires on every progress report while a gate is pending and not all have arrived.</summary>
    public sealed record RogueGate(RogueView View) : LobbyEvent;
    /// <summary>A competitive PvP round's duels are all done and the boons are being awarded: show the pick-from-three / vote prompt for <paramref name="View"/>. The chooser
    /// (<see cref="ContestSession.ChooserFor"/>) calls <see cref="Lobby.PickBoon"/>; everyone votes the odd one out with <see cref="Lobby.VoteBoon"/>. The offers come from
    /// <see cref="ContestSession.OffersFor"/>.</summary>
    public sealed record RogueBoonOffer(RogueView View) : LobbyEvent;

    // ---- [F1] the pool-transfer barrier (v0844): appended at the END, so a screen that ignores it is untouched. ----

    /// <summary>The run could not start because the host's card pools could not be shared and verified on every computer (this computer failed to read them, or the host aborted after a
    /// mismatch/timeout). <paramref name="Why"/> is plain player-facing text to show; no run session begins.</summary>
    public sealed record RogueAborted(string Why) : LobbyEvent;

    /// <summary>[task 7.7] This player is back in the run they were in when their line was lost; <paramref name="View"/> is how it stands now for everybody. What is to be done comes right after it, as an event of its own.</summary>
    public sealed record RogueReturned(RogueView View) : LobbyEvent;

    /// <summary>A match of Monster Lanes to show from now on, in place of any other. <paramref name="Side"/>: which player I am, null = I watch.</summary>
    public sealed record LanesBegan(Lanes.LaneFollow Follow, Lanes.LaneStart Start, int? Side) : LobbyEvent;
    /// <summary>Somebody of the match is waited for, replaced by the computer or back.</summary>
    public sealed record LanesWait(Lanes.LaneAway Away) : LobbyEvent;
    /// <summary>The match ended before its time.</summary>
    public sealed record LanesOver(string Why) : LobbyEvent;
}

/// <summary>People who sit together to duel. The host's copy decides; a guest's copy shows what the host says. Everything here returns at
/// once (leaving takes a moment) and may be called from the screen's thread; the screen asks for news with <see cref="TryTake"/>.</summary>
public abstract partial class Lobby : IDisposable, ISpeedVotes
{
    public const int DefaultPort = 47777;
    /// <summary>The most people in one lobby (0.8.4.3, U14): 32. It is DECOUPLED from the duel side size on purpose — a plain duel still seats
    /// only <see cref="LobbyState.SideSize"/> (≤ <see cref="DuelChoices.MaxSide"/>=8) a side, so at most 2×SideSize (≤16) are seated and the rest
    /// sit out (E6a, <see cref="LobbyState.NoSeat"/>). The larger cap is mainly for tournaments, where places do not matter.</summary>
    public const int MaxPeople = 32;

    private protected readonly object Gate = new();
    private protected readonly ContentPack Pack;
    /// <summary>The cards this lobby plays with. LOBBY/PvP/draft/tournament pages use this (the built-in pack); a roguelike RUN uses <see cref="RunCards"/> instead.</summary>
    public ContentPack Cards => Pack;

    /// <summary>[F1] The cards the active roguelike RUN plays with: the run session's pool-driven pack while a run is live, else the built-in <see cref="Pack"/>. The run screens read
    /// this (not <see cref="Cards"/>), so the host's pool file drives the online run while every other page keeps the built-in pack. Before a run is live it equals <see cref="Pack"/>,
    /// so start-pack and early reads are safe.</summary>
    public ContentPack RunCards { get { lock (Gate) return Rogue?.Pack ?? Contest?.Pack ?? Pack; } }
    private protected LobbyState Now;
    private protected NetDuel? Duel;        // the last one started, also after it ended
    private protected bool IsClosed;
    private readonly Queue<LobbyEvent> _events = new();

    // ---- [task 6.4] the gear people wear in duels and tournaments ----
    private protected DuelGear? Mine;                                               // this computer's own
    private protected IReadOnlyList<string> LeftOut = Array.Empty<string>();        // pieces of it that the host's game does not have

    /// <summary>Gives this computer's pool file as bytes, set by the screen before <see cref="WearGear"/>. The host's is the one that counts; a guest looks whether it has the same.</summary>
    public Func<byte[]?>? GearFile { get; set; }

    /// <summary>What this person wears in the duels of this lobby. The screen calls it whenever the player comes back to the lobby: the sets may be others by then.</summary>
    public abstract void WearGear(DuelGear gear);

    /// <summary>What the pages of the lobby say about gear: that the host turned it off, or which pieces of this person the host's game does not have. Null when there is nothing to say.</summary>
    public string? GearWords
    {
        get
        {
            lock (Gate)
            {
                if (Now.Rules.GearOffWords is { } off) return off;
                if (Mine is not { } gear || LeftOut.Count == 0) return null;
                const int most = 4;
                var names = LeftOut.Select(id => gear.RunPack.Gear.FirstOrDefault(g => g.Id == id)?.Name ?? "a piece your game does not have now").Distinct().ToArray();
                return $"The host's game does not have this gear, so you do not wear it: {string.Join(", ", names.Take(most))}{(names.Length > most ? $" and {names.Length - most} more" : "")}.";
            }
        }
    }

    // ---- a co-op roguelike run (0.8.4.3, E9, W6) ----
    // Both the host and every guest hold ONE RogueSession and feed it the same travelled choices (the shared seed + roster from RogueStart, then each resolved path), so
    // every computer reconstructs the same run — "only choices travel". The host is the judge: it resolves a path vote and the chosen node travels to all. The live seating
    // of a shared FIGHT over the duel path, and the per-player reward relay, are the documented remaining work (W6 report); the run-choice loop below is complete.
    private protected RogueSession? Rogue;

    // ---- a competitive roguelike run (0.8.4.3, E9, W10) ----
    // The competitive analogue of the co-op block above, under Model A (E9-q13): both host and every guest hold ONE ContestSession and feed it the same travelled facts (the shared
    // seed + roster from RogueStart, each RogueProgress, the RogueResult the host relays, the RogueBoonPick/RogueBoonVote choices), so every computer reconstructs the same contest.
    // Each player drives its OWN PvE run locally (the screen, P5b/P5c) and reports run-level progress up; the PvP rounds are seated by the host (SeatContestRound) and each is a real
    // networked PvP duel. A co-op lobby never sets Contest and a competitive lobby never sets Rogue, so the two modes never collide.
    private protected ContestSession? Contest;

    /// <summary>The seated people of a roguelike lobby, host first (join order), up to a full party — the co-op roster ids. Call with the lock held.</summary>
    private protected IReadOnlyList<int> RogueRosterIds() => Now.RunRoster(RoguelikeMode.Coop).Select(p => p.Id).ToArray();

    /// <summary>The seated people of a COMPETITIVE roguelike lobby, host first (join order), up to 8 (<see cref="RunContest.MaxPlayers"/>, E9-q3). Call with the lock held.</summary>
    private protected IReadOnlyList<int> RogueContestRosterIds() => Now.RunRoster(RoguelikeMode.Competitive).Select(p => p.Id).ToArray();

    /// <summary>Builds the local run session for a starting co-op run and tells the screen (the run began, then the first choice). Both host and guest call it (the host after
    /// drawing the seed, a guest on <c>RogueStart</c>), with the same run/seed and the SAME roster ids (host-authoritative, from <c>RogueStart</c>), each mapped to that
    /// computer's own copy of the people, so both build an identical party. Call with the lock held.</summary>
    private protected void BeginRogueLocal(int run, int seed, IReadOnlyList<int> ids, ContentPack runPack, IReadOnlyList<NetMessage.RogueSave>? saves = null,
        int floor = 1, IReadOnlyList<NetMessage.RogueTake>? takes = null)
    {
        var start = StartOf(run, seed, RoguelikeMode.Coop, ids, saves, floor, takes);
        if (start.Players.Count is < RunCoop.MinPlayers or > RunCoop.MaxPlayers) return;    // the roster must be sane on this computer too
        (Started, Rogue) = (start, start.Coop(runPack));
        PayForRun(start, Rogue.PartyIds.Contains(MyId) ? Rogue.RunOf(MyId) : null);
        Tell(new LobbyEvent.RogueRunStarted(Rogue.ViewFor(MyId)));
        OfferRogueStep();
    }

    /// <summary>[task 7.7] What the run at this computer was made of. The host makes it again out of this for somebody who comes back, when those who left are not in the lobby any more. Null before a run.</summary>
    private protected RunSoFar? Started;

    /// <summary>The run to start, with the rules of the host, which every guest has ([task 5.5]), and [F3/G20] the saved runs of a resume (they travelled, so every computer has the same). Call with the lock held.</summary>
    private RunSoFar StartOf(int run, int seed, RoguelikeMode mode, IReadOnlyList<int> ids, IReadOnlyList<NetMessage.RogueSave>? saves,
        int floor, IReadOnlyList<NetMessage.RogueTake>? takes) =>
        new(run, seed, mode, CheatsOff: !Now.Rules.BossCheats, ids.Select(id => Now.People.FirstOrDefault(p => p.Id == id)).OfType<LobbyPerson>().Select(p => new RunPlayer(p.Id, p.Name, p.School) { Take = takes?.FirstOrDefault(t => t.Player == p.Id)?.Take, Badge = p.Badge, Looks = p.Looks }).ToArray())
        { Saves = saves, Floor = floor, ManaOff = !Now.Rules.RunMana };

    /// <summary>[task 7.8] The points and the stash of the player at this computer (the window sets it). Null: nothing is looked up or paid.</summary>
    public RunPurse? Purse { get; set; }

    /// <summary>The run has really begun: this player pays what they start with, once. That their file holds it was looked up right before (<see cref="RunPurse.WhyNot"/>).</summary>
    private void PayForRun(RunSoFar start, Run? mine)
    {
        if (mine is null || start.Saves is not null || start.Players.FirstOrDefault(p => p.Id == MyId)?.Take is not { } take) return;
        if (RunBank.ToPay(mine, take) is { IsNothing: false } pay) Purse?.Pay(pay, start.Floor);
    }

    /// <summary>Tells the lobby the highest floor this player may start on.</summary>
    public void SetReached(int floor) { if (Me.Reached != floor) Want(Me with { Reached = floor }); }

    /// <summary>What this player wants to buy for the next run. The page asks <see cref="RunBank.WhyNot"/> first.</summary>
    public void SetUpgrades(RunUpgrades? take) => Want(Me with { Take = take is { IsNothing: false } ? take : null });

    /// <summary>Moves the whole party to the resolved node on this computer, then tells the screen what is next. Call with the lock held.</summary>
    private protected void ApplyRoguePath(int nodeId)
    {
        Rogue?.MoveTo(nodeId);
        if (Rogue is { Phase: RoguePhase.Fighting or RoguePhase.BeforeFight }) SaveRogueRun();      // [N-duel item 1] a fight starts: the host saves its try count now, so a resume after a quit mid-fight rolls fresh dice
        OfferRogueStep();
    }

    /// <summary>Tells the screen the current run step: the end, a fight (the host seats the shared duel; a guest waits for the host's start), or the next path vote. Call with the lock held.</summary>
    private protected void OfferRogueStep()
    {
        if (Rogue is not { } r) return;
        switch (r.Phase)
        {
            case RoguePhase.Over: RunEnded(); Tell(new LobbyEvent.RogueRunOver(r.ViewFor(MyId))); break;
            case RoguePhase.Fighting: SeatRogueFight(); break;
            case RoguePhase.AtNode or RoguePhase.FloorCleared or RoguePhase.BeforeFight: Tell(new LobbyEvent.RogueChanged(r.ViewFor(MyId))); break;      // [W8] show the non-fight node's offers; each player interacts and leaves (the readiness gate)
            default: Tell(new LobbyEvent.RoguePathVote(r.LegalNodes(), r.ViewFor(MyId))); break;
        }
    }

    /// <summary>[W8] After a per-player node choice (a buy/pick/story choice or a Leave) is applied here: if every present player has now finished the node (the readiness gate), finish it
    /// for the whole party and tell the next step (the path vote). Every computer reaches this from the SAME travelled signals, so all advance together. Call with the lock held.</summary>
    private protected void AfterNodeChoice()
    {
        if (Rogue is not { } r) return;
        if (r.PassGates()) { SaveRogueRun(); OfferRogueStep(); }
        else if (r.Phase == RoguePhase.FloorCleared) SaveRogueRun();          // [task 7.2] the boss's cards are in the save when somebody stops here
    }

    /// <summary>[task 7.2] Somebody of the run with others left: the computer decides for them from now on, and nobody waits for them. Host and guests alike (<c>RogueLeft</c>). Call with the lock held.</summary>
    private protected void ApplyRogueLeft(int player)
    {
        if (Rogue is { } r && r.PartyIds.Contains(player))
        {
            r.SetLeft(player, true);
            if (r.Phase is not (RoguePhase.Fighting or RoguePhase.Over)) Tell(new LobbyEvent.RogueChanged(r.ViewFor(MyId)));
            AfterNodeChoice();
        }
        else if (Contest is { } c && c.PartyIds.Contains(player)) { c.SetLeft(player, true); OfferContestStep(); }
    }

    /// <summary>[task 7.7] Somebody who had left the run is back in their place (<c>RogueBack</c>): everybody waits for them again. Host and guests alike. Call with the lock held.</summary>
    private protected void ApplyRogueBack(int player)
    {
        if (Rogue is { } r && r.PartyIds.Contains(player))
        {
            r.SetLeft(player, false);
            if (r.Phase is not (RoguePhase.Fighting or RoguePhase.Over)) Tell(new LobbyEvent.RogueChanged(r.ViewFor(MyId)));
        }
        else if (Contest is { } c && c.PartyIds.Contains(player)) { c.SetLeft(player, false); OfferContestStep(); }
    }

    /// <summary>[task 7.7] The run is over at this computer: a guest needs no way back into it any more. Call with the lock held.</summary>
    private protected virtual void RunEnded() { }

    /// <summary>[task 7.7] How the party's fight ended, before it is applied here. The host keeps it, and tells those who came back during the fight. Call with the lock held.</summary>
    private protected virtual void FightEnded(NetMessage.RogueFight end) { }

    /// <summary>[F3/G20] Writes the co-op run's save after a FINISHED step (a non-fight node just finished, or a fight just ended). The host overrides it to call <see cref="RogueSession.SaveAll"/>
    /// into its attached <c>RunStore</c>; a guest keeps no save (co-op is one shared run the host holds). Base = the guest's no-op. Called only when a step has finished, so a resumed run returns to
    /// the last finished step (saves never carry a mid-event state).</summary>
    private protected virtual void SaveRogueRun() { }

    /// <summary>[W8] Screen seams for the per-player content of a non-fight node (<see cref="RoguePhase.AtNode"/>). Each sends a <c>RogueChoice</c> that the host attributes to this player and
    /// relays, so it applies to that player's run on every computer (ruling E9-q19/q24). Re-render on the next <see cref="LobbyEvent.RogueChanged"/>.</summary>
    public void BuySpell(string spellId) => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarBuy + spellId);
    /// <summary>[F3/G4] PRIMARY bazaar buy: buy the EXACT offer at position <paramref name="index"/> of shelf tab <paramref name="tab"/> (school/universal/other, or "flat" for a no-file shelf's single
    /// list). Identifying the exact offer makes a card that sits on two tabs at two prices charge the one the player clicked. Wave 2 screens call this form.</summary>
    public void BuySpell(string tab, int index) => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarBuy + tab + ":" + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
    /// <summary>[F3/G2] Buy a gear piece off the local player's bazaar shelf (a gear id); it goes to the bag.</summary>
    /// <summary>[task 7.8] The same, and the card goes where this player's setting says.</summary>
    public void BuySpell(string tab, int index, CardDestination dest) => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarBuy + tab + ":" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + dest);
    /// <summary>[task 7.8] Buys a piece with the Equip tick on; <paramref name="sellOld"/>: the piece it replaces is sold, not put in the bag (<see cref="Bazaar.WouldReplace"/> asks).</summary>
    public void BuyGearEquipped(string gearId, bool sellOld) => PickReward(RogueChoiceKind.Bazaar, (sellOld ? RogueSession.BazaarSwapGear : RogueSession.BazaarWearGear) + gearId);
    /// <summary>[task 7.8] Puts gold into this player's stash at a bazaar, or takes back what they put in there.</summary>
    public void PutInStash(int gold) => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarStash + gold.ToString(System.Globalization.CultureInfo.InvariantCulture));
    public void TakeBackStash() => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarStashBack);
    public void BuyGear(string gearId) => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarBuyGear + gearId);
    /// <summary>[user 2026-12-22] The purple potion (<see cref="RunPotion"/>): drink a bottle between fights, have one filled at a bazaar, fill one at a campfire.</summary>
    public void DrinkPotion() => PickReward(RogueChoiceKind.Bazaar, RogueSession.PotionDrink);
    public void FillBottle() => PickReward(RogueChoiceKind.Bazaar, RogueSession.PotionBuy);
    public void CampfireFill() => PickReward(RogueChoiceKind.Bazaar, RogueSession.CampfireFill);
    /// <summary>[F3/G6, task 7.1] Sell one copy of a spell of the local player out of the pile of the open tab (<see cref="SellTab.Collection"/>, Treasure or MainDeck; the screen asks first for the deck); at a bazaar only.</summary>
    public void SellSpell(string spellId, SellTab from) => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarSellSpell + from + ":" + spellId);
    /// <summary>[Task 7.1] Sell a gear piece the local player wears: it comes off and is gone (the screen asks first); at a bazaar only. <paramref name="equip"/>: the best piece of the bag takes its place.</summary>
    public void SellWorn(string gearId, bool equip = false) => PickReward(RogueChoiceKind.Bazaar, (equip ? RogueSession.BazaarSellWear : RogueSession.BazaarSellWorn) + gearId);
    /// <summary>[F3/G6] Sell a gear piece from the local player's bag, at a bazaar or from the backpack.</summary>
    public void SellGear(string gearId) => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + gearId);
    /// <summary>[F3/G8] Combine three copies of a card's base into one version <paramref name="upgradeId"/>, placed at <paramref name="dest"/> (free, no roll); allowed at a bazaar or a campfire.</summary>
    public void Combine(string upgradeId, CardDestination dest) => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarCombine + upgradeId + ":" + dest);
    /// <summary>[F3/G7] Replace the local player's run deck with <paramref name="deck"/>; it applies only when legal for the run (its school, within the run's limits), else it is ignored.</summary>
    public void EditDeck(Deck deck) { if (deck is not null) PickReward(RogueChoiceKind.Deck, RogueSession.EncodeDeck(deck)); }
    /// <summary>[task 7.9] What the player changed in their deck: the cards, the item cards that are out of it, and the stars they have seen. Only what is different travels.</summary>
    public void EditRun(Run was, Run now)
    {
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(now);
        if (now.Deck is { } deck && !ReferenceEquals(deck, was.Deck)) EditDeck(deck);
        if (!was.ItemCardsOff.SequenceEqual(now.ItemCardsOff)) PickReward(RogueChoiceKind.ItemCards, string.Join('\n', now.ItemCardsOff));
        if (was.NewCardIds.Count > 0 && now.NewCardIds.Count == 0) PickReward(RogueChoiceKind.SeenCards, "");
    }
    /// <summary>[W8] Reroll the local player's bazaar shelves (spends gold).</summary>
    public void RerollShop() => PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarReroll);
    /// <summary>[W8] Take a treasure-chest level-up card pick (a card id).</summary>
    public void PickChestCard(string cardId) => PickReward(RogueChoiceKind.Chest, cardId);
    /// <summary>[W8] Take a gear piece from a chest or a dungeon prize (a gear id); it goes to the bag.</summary>
    public void TakeGear(string gearId) => PickReward(RogueChoiceKind.Gear, gearId);
    /// <summary>[F3/G19] Take an OFFERED chest/dungeon gear piece AND equip it in one travelling choice (solo's equip-on-take tick): it is worn when the slot/level allows, else bagged. Passes the G17 one-take guard.</summary>
    public void TakeGearEquipped(string gearId) => PickReward(RogueChoiceKind.Gear, RogueSession.GearTakeEquip + gearId);
    /// <summary>[F3/G9] Campfire: the local player chooses Rest (heal) or, when <paramref name="strengthen"/>, Strengthen (two elites' XP, which may offer level-up card picks). Travels per-player on the bazaar action channel; one choice each.</summary>
    public void Campfire(bool strengthen) => PickReward(RogueChoiceKind.Bazaar, strengthen ? RogueSession.CampfireStrengthen : RogueSession.CampfireRest);
    /// <summary>[F2/V9] Backpack write-back: wear a gear piece from the local player's bag (a gear id). It travels per-player and applies on every computer; re-render on the next <see cref="LobbyEvent.RogueChanged"/>.</summary>
    public void EquipGear(string gearId) => PickReward(RogueChoiceKind.Gear, RogueSession.GearEquip + gearId);
    /// <summary>[F2/V9] Backpack write-back: take a worn gear piece off into the local player's bag (a gear id). Travels per-player like <see cref="EquipGear"/>.</summary>
    public void UnequipGear(string gearId) => PickReward(RogueChoiceKind.Gear, RogueSession.GearUnequip + gearId);
    /// <summary>[W8] Take a cleared dungeon's pack of the chosen kind (the school spell and that pack's cards).</summary>
    public void TakeDungeonPack(string packKind) => PickReward(RogueChoiceKind.Reward, packKind);
    /// <summary>[F3/G13] Take a won/level-up card pick to the chosen destination (Collection / the run's main deck / treasure, under the run's limits). The bare-id <c>PickReward</c> keeps Collection.</summary>
    public void TakeReward(string cardId, CardDestination dest) => PickReward(RogueChoiceKind.Reward, cardId + ":" + dest);
    /// <summary>[F3/G13] Take a treasure-chest level-up card pick to the chosen destination.</summary>
    public void TakeChestCard(string cardId, CardDestination dest) => PickReward(RogueChoiceKind.Chest, cardId + ":" + dest);
    /// <summary>[F3/G1] Take the run's flat start pack (all cards kept) to the chosen destination.</summary>
    public void TakeStartPack(CardDestination dest) => PickReward(RogueChoiceKind.Reward, RogueSession.RewardPackAll + ":" + dest);
    /// <summary>[F3/G12/G15] Take a kind-choice reward pack (a boss/victory pack, or a story pack) of the chosen kind to the chosen destination.</summary>
    public void TakePack(string packKind, CardDestination dest) => PickReward(RogueChoiceKind.Reward, packKind + ":" + dest);
    /// <summary>[W8] Pick a question-mark story's branch (0..2).</summary>
    public void ChooseStory(int choice) => PickReward(RogueChoiceKind.Story, choice.ToString(System.Globalization.CultureInfo.InvariantCulture));
    /// <summary>[W8] The readiness-gate "done" signal: this player has finished the current non-fight node. The party moves on when every present player has sent one.</summary>
    public void LeaveNode() => PickReward(RogueChoiceKind.Leave, "");
    /// <summary>[task 7.2] "Continue to floor N": this player goes on after a floor's boss. The party stands on the next floor when every present player has.</summary>
    public void NextFloor() => PickReward(RogueChoiceKind.NextFloor, "");

    /// <summary>[F3/G21] Records the LOCAL player's roguelike badges for their OWN run on THIS computer (each computer records for its own player, co-op and competitive alike): the gear SET worn
    /// (<see cref="RunGear.RecordSetWorn"/>, idempotent — nothing happens when no full set is worn or it is already recorded) and, when the local run has cleared its floor
    /// (<see cref="Runs.IsFloorCleared"/>), the floors cleared (<see cref="PlayerStore.SetRogueFloors"/>). Reads only the run, so it is deterministic; the gear set matches the solo
    /// <see cref="RunStore.Save"/> hook. Does nothing when the local player is not in a run. The screen calls it with its own <see cref="PlayerStore"/> + the local <see cref="Player"/> after each
    /// finished step (gear set) and at run-over (floors). Returns the player as updated (write-through), so the caller may keep the fresh copy.</summary>
    public Player RecordLocalRunBadges(PlayerStore players, Player me, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(me);
        ArgumentNullException.ThrowIfNull(pack);
        lock (Gate)
        {
            Run? run = Rogue is { } r && r.PartyIds.Contains(MyId) ? r.RunOf(MyId)
                     : Contest is { } c && c.PartyIds.Contains(MyId) ? c.RunOf(MyId) : null;
            if (run is null) return me;
            me = Unlocks.Began(players, me, run, together: true);
            me = RunGear.RecordSetWorn(players, me, run, pack, out _);
            me = RunGear.RecordFound(players, me, run, out _);          // [task 6.1] the gear this player found in it, also what they sold again
            int cleared = Runs.IsFloorCleared(run) ? run.Arc : run.FloorsBefore > 0 ? run.Arc - 1 : 0;      // [task 7.2] on a later floor the one before counts, also when the party went on before this was read
            if (cleared > 0) me = Unlocks.Cleared(players, me, run, cleared);
            return me;
        }
    }

    /// <summary>The party reached a fight node (<see cref="RoguePhase.Fighting"/>): the HOST seats it as a shared networked PvE duel (the party on team 0 against the scaled
    /// enemies) and emits <see cref="LobbyEvent.RogueFightStarting"/>; a GUEST does nothing here and seats its own side when the host's <c>Start</c> arrives. Call with the
    /// lock held. Base = the guest's no-op.</summary>
    private protected virtual void SeatRogueFight() { }

    /// <summary>
    /// Applies the outcome of the shared co-op fight to the run on THIS computer (0.8.4.3, E9, W7): every computer fought and synced the same deterministic duel, so each
    /// reads its OWN finished duel's per-seat end health and mana — the party sits on team 0 seats 0..n in roster order — and feeds the SAME <paramref name="over"/>-derived result
    /// to <see cref="RogueSession.ApplyFightResult"/> (no new wire message). The party won iff team 0 won and the duel counts (a broke-off or lost duel ends the run). Then the
    /// next step is told (the path vote, a new step, or the run over). Call with the lock held.
    /// </summary>
    private protected void ApplyRogueFight(DuelStep.DuelOver? over)
    {
        if (Rogue is not { } r || r.Phase != RoguePhase.Fighting) return;
        EndRogueFight(EndOf(r, over));
    }

    /// <summary>The fight of the party ended like this, for the run on this computer. Call with the lock held.</summary>
    private protected void EndRogueFight(NetMessage.RogueFight end)
    {
        FightEnded(end);
        Rogue!.Redo(end);
        OfferRogueStep();
    }

    /// <summary>What this computer saw of the party's fight. Of a fight fled HERE it is no end, only how the party stood when this player went.</summary>
    private protected NetMessage.RogueFight EndOf(RogueSession r, DuelStep.DuelOver? over)
    {
        Dictionary<int, int> ends = new(), mana = new();
        var ids = r.PartyIds;
        void Note(int id, WizardView w)
        {
            ends[id] = w.HealthLeft;
            if (w.ManaLeft is { } left) mana[id] = left; else mana.Remove(id);
        }
        if (over?.After is { } after)
            for (int i = 0; i < ids.Count; i++)
                if (after.Wizards.FirstOrDefault(w => w.Seat == new Seat(0, i)) is { } w) Note(ids[i], w);
        var fled = new List<int>();
        foreach (var w in over?.Fleers ?? Array.Empty<WizardView>())       // [task 7.9] they left with what they had then, whatever became of their wizard
            if (w.Seat is { Team: 0 } seat && seat.Position < ids.Count) { Note(ids[seat.Position], w); fled.Add(ids[seat.Position]); }
        bool drawn = over is { Counts: true, Fled: false, Winner: null };
        return new NetMessage.RogueFight(r.Run, over is { Counts: true, Winner: 0 }, ends, mana, Fell: over is { Counts: true, Fled: false } && !drawn)
        {
            Fled = over is { Fled: true } ? fled.Append(MyId).ToArray() : drawn ? ids : fled.ToArray(),
        };
    }

    /// <summary>[task 7.9] This player fled and the others fight on: they watch the rest, as somebody who came back does. Not with the lock held.</summary>
    private protected void WatchThePartyFight()
    {
        int? duel;
        lock (Gate) duel = Rogue is { Phase: RoguePhase.Fighting } && Now.Live is { Count: > 0 } live ? live[^1].Id : null;
        if (duel is { } id) Watch(id);
    }

    // ---- the competitive run (0.8.4.3, E9, W10): the base plumbing shared by host and guest. Each method runs on EVERY computer (the host from its own action, a guest from the
    // host's relay) and ends by telling the screen the current step (OfferContestStep), so both computers' ContestSessions and their screens stay in step. ----

    /// <summary>Builds the local competitive run session (both host and guest call it, with the host-authoritative run/seed/roster from <c>RogueStart</c>), each roster id mapped to that
    /// computer's own copy of the people, so every computer builds an identical contest. Tells the screen the run began. Call with the lock held.</summary>
    private protected void BeginContestLocal(int run, int seed, IReadOnlyList<int> ids, ContentPack runPack, IReadOnlyList<NetMessage.RogueSave>? saves = null,
        int floor = 1, IReadOnlyList<NetMessage.RogueTake>? takes = null)
    {
        var start = StartOf(run, seed, RoguelikeMode.Competitive, ids, saves, floor, takes);
        if (start.Players.Count is < RunContest.MinPlayers or > RunContest.MaxPlayers) return;    // the roster must be sane on this computer too
        (Started, Contest) = (start, start.Competitive(runPack));          // a resume has no scores: the save does not keep them (banked F-q20)
        PayForRun(start, Contest.PartyIds.Contains(MyId) ? Contest.RunOf(MyId) : null);
        Tell(new LobbyEvent.RogueRunStarted(Contest.ViewFor(MyId)));
    }

    /// <summary>Applies a run-level progress report for a player on THIS computer (Model A): stores their score + save (so the scoreboard and the PvP seat agree) and, when
    /// <paramref name="reachedRound"/> ≥ 0, marks them arrived at the gate. Call with the lock held.</summary>
    private protected void ApplyContestProgress(int player, int reachedRound, PlayerScore score, Run save, bool runOver)
    {
        if (Contest is not { } c) return;
        c.ReportProgress(player, reachedRound, score, save, runOver);
        OfferContestStep();
    }

    /// <summary>GUEST: takes the host's relayed PvP pairing for a round as it is and enters the dueling phase. Call with the lock held.</summary>
    private protected void ApplyContestPairing(int round, RunPvPPairing pairing)
    {
        Contest?.ApplyPairing(round, pairing);
        OfferContestStep();
    }

    /// <summary>Records one PvP duel's result on THIS computer (idempotent: an already-recorded duel is ignored, so the player who fought it and recorded from its own synced outcome is
    /// unaffected by the host's relayed copy). Call with the lock held.</summary>
    private protected void ApplyContestResult(int winner, int loser, bool odd, bool oddWon)
    {
        if (Contest is not { } c) return;
        if (odd) c.RecordOdd(oddWon); else c.RecordDuel(winner, loser);
        OfferContestStep();
    }

    /// <summary>Applies a boon pick on THIS computer: the chooser picks for their pair opponent (<see cref="ContestSession.OpponentOf"/>), derived here so no recipient field travels.
    /// Call with the lock held.</summary>
    private protected void ApplyContestBoonPick(int chooser, string boonId)
    {
        if (Contest is not { } c || c.OpponentOf(chooser) is not { } recipient) return;
        c.PickBoon(chooser, recipient, boonId);
        OfferContestStep();
    }

    /// <summary>Applies a boon vote for the odd one out on THIS computer. Call with the lock held.</summary>
    private protected void ApplyContestBoonVote(int voter, int recipient, string boonId)
    {
        if (Contest is not { } c) return;
        c.VoteBoon(voter, boonId);
        OfferContestStep();
    }

    /// <summary>Builds the result message for the finished PvP duel the player at THIS computer drove, from its own synced outcome (team 0 is the lower-id player of a pair, or the odd
    /// one out). Reads only; the caller records + relays it. Null when no round is open or this player is not in one. Call with the lock held.</summary>
    private protected NetMessage.RogueResult? BuildContestResult(DuelStep.DuelOver? over)
    {
        if (Contest is not { Phase: ContestPhase.Dueling } c) return null;
        // over.Winner is VIEW-RELATIVE (DuelSession.WinnerTeam via ViewTeam: 0 = THIS computer's own seat won), so a pair's two ends read opposite numbers for the same duel.
        // ContestSession.ResultFor turns that own-side view into the round's absolute (winner, loser) by the pairing, so both ends build the SAME result.
        // [0.8.4.4] A duel that broke off because the OTHER one's line was lost is won by who stayed, as when they had fled (OURS). A computer whose own line was lost tells nobody.
        bool iWon = over is { Counts: true, Winner: 0 } || (over is { Ending: DuelEnding.ConnectionLost } && c.OpponentOf(MyId) is not null);
        return c.ResultFor(MyId, iWon) is { } r ? new NetMessage.RogueResult(c.Run, c.Round, r.Winner, r.Loser, r.Odd, r.OddWon) : null;
    }

    /// <summary>Tells the screen the current competitive step on THIS computer. The PvP duel itself is seated through <see cref="LobbyEvent.RogueFightStarting"/> (the host's
    /// <c>Begin</c> / a guest's <c>Start</c>), not here. Call with the lock held.</summary>
    private protected void OfferContestStep()
    {
        if (Contest is not { } c) return;
        var view = c.ViewFor(MyId);
        switch (c.Phase)
        {
            case ContestPhase.Over: RunEnded(); Tell(new LobbyEvent.RogueRunOver(view)); break;
            case ContestPhase.Awarding: Tell(new LobbyEvent.RogueBoonOffer(view)); break;
            case ContestPhase.Running when c.Gate is not null: Tell(new LobbyEvent.RogueGate(view)); break;
            default: Tell(new LobbyEvent.RogueChanged(view)); break;
        }
    }

    /// <summary>The player at this computer reports run-level progress for a competitive run (0.8.4.3, E9, W10): <paramref name="reachedRound"/> ≥ 0 means they have ARRIVED at that PvP
    /// round's gate (from <see cref="RunContest.RoundAfter"/>), &lt; 0 is a plain score/save update; <paramref name="runOver"/> marks their local run ended. A guest sends it to the host,
    /// which stores the save, relays it, and (when the gate is ready) opens the round; the host reports its own directly.</summary>
    public abstract void ReportProgress(int reachedRound, PlayerScore score, Run save, bool runOver = false);

    /// <summary>The player at this computer picks the boon for the opponent they are the chooser of at a PvP round (<see cref="ContestSession.ChooserFor"/>): the loser picks the winner's
    /// Good, the winner picks the loser's Bad. <paramref name="boonId"/> is one of <see cref="ContestSession.OffersFor"/>(recipient). It is attributed to this player and applied on every computer.</summary>
    public abstract void PickBoon(string boonId);

    /// <summary>The player at this computer votes for the odd one out's boon at a PvP round (one of <see cref="ContestSession.OffersFor"/>(<paramref name="recipient"/>)). It is attributed to
    /// this player and tallied identically on every computer.</summary>
    public abstract void VoteBoon(int recipient, string boonId);

    /// <summary>The competitive run session at this computer, or null when no competitive run is going (0.8.4.3, E9, W10). Internal so a test can check that two computers reconstruct the same contest.</summary>
    internal ContestSession? ContestState { get { lock (Gate) return Contest; } }

    /// <summary>The player at this computer votes for the next co-op node (<see cref="LobbyEvent.RoguePathVote"/> options). The host resolves the party vote with the host
    /// tie-break and the chosen node travels to everybody; a guest sends its vote to the host.</summary>
    public abstract void VotePath(int nodeId);

    /// <summary>
    /// The shared co-op fight (<see cref="LobbyEvent.RogueFightStarting"/>) ended on this computer's duel screen; <paramref name="over"/> is its result (null = it broke off with
    /// no result). Each computer applies the run step from its own finished duel (<see cref="ApplyRogueFight"/>) and the duel is torn down as a normal one; the HOST also keeps
    /// the run save. The screen calls this exactly as it calls <see cref="DuelDone"/> for an ordinary duel.
    /// </summary>
    public abstract void RogueDone(DuelStep.DuelOver? over);

    /// <summary>
    /// The player at this computer picked a per-player co-op reward (0.8.4.3, E9, W7, ruling E9-q18): a card from the post-fight offers (<see cref="RogueChoiceKind.Reward"/>) or a
    /// treasure-chest pick (<see cref="RogueChoiceKind.Chest"/>), by id. A guest sends it to the host; the host STAMPS the sender's id, relays it to everybody and applies it to THAT
    /// player's run — so the pick is attributed to the right player and applied identically on every computer. A <see cref="RogueChoiceKind.Path"/> is ignored (the path is the vote).
    /// </summary>
    public abstract void PickReward(RogueChoiceKind kind, string pickedId);

    /// <summary>[2026-12-22] What to say while the host does not answer what the player here did in a co-op run; null = all is answered. Meanwhile nothing more is taken, so a screen locks its buttons.</summary>
    public virtual string? NotSentYet => null;

    private protected Lobby(ContentPack pack, LobbyState now) { Pack = pack; Now = now; }

    // ---- chat ----

    /// <summary>The longest line of chat.</summary>
    public const int ChatLength = 200;
    /// <summary>The lines kept here; older ones drop off.</summary>
    public const int ChatKept = 300;
    private readonly List<ChatLine> _chat = new();
    private int _chatHeard;

    /// <summary>The lines this person may read, oldest first.</summary>
    public IReadOnlyList<ChatLine> Chat { get { lock (Gate) return _chat.ToArray(); } }

    /// <summary>How many lines came so far (it only grows, also when old ones drop off).</summary>
    public int ChatHeard { get { lock (Gate) return _chatHeard; } }

    /// <summary>The duel whose team chat this person sees now: the one they fight or watch. Null when there is none.</summary>
    public abstract int? ChatDuel { get; }

    /// <summary>This person can write in the team chat now: only a wizard of a duel, never somebody who watches.</summary>
    public abstract bool CanTeamChat { get; }

    /// <summary>Says a line. Nothing happens when it is empty or not allowed.</summary>
    public abstract void Say(ChatChannel channel, string text);

    private protected void Heard(ChatLine line)
    {
        lock (Gate)
        {
            _chat.Add(line);
            _chatHeard++;
            if (_chat.Count > ChatKept) _chat.RemoveRange(0, _chat.Count - ChatKept);
        }
    }

    /// <summary>The line as it may be said: one line, no control signs, at most <see cref="ChatLength"/> long; null when nothing is left.</summary>
    public static string? CleanChat(string? text)
    {
        if (text is null) return null;
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (char c in text) sb.Append(char.IsControl(c) ? ' ' : c);
        string clean = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > ChatLength) clean = clean[..(char.IsHighSurrogate(clean[ChatLength - 1]) ? ChatLength - 1 : ChatLength)].TrimEnd();
        return clean.Length == 0 ? null : clean;
    }

    public LobbyState State { get { lock (Gate) return Now; } }

    /// <summary>The co-op run session at this computer, or null when no run is going (0.8.4.3, E9, W6). Internal so a test can check that two computers reconstruct the same run.</summary>
    internal RogueSession? RogueState { get { lock (Gate) return Rogue; } }
    public abstract int MyId { get; }
    public bool IsHost => MyId == 0;
    public LobbyPerson Me { get { lock (Gate) return Now.People.First(p => p.Id == MyId); } }

    public LobbyEvent? TryTake() { lock (Gate) return _events.Count > 0 ? _events.Dequeue() : null; }

    private protected void Tell(LobbyEvent e) { lock (Gate) _events.Enqueue(e); }

    /// <summary>The deck of the person at this computer. Nobody sees the others' decks before the duel.</summary>
    public Deck? MyDeck { get; private set; }

    /// <summary>Takes another school (null = random) and the deck to play it with (null = a ready-made one, also for a random school).
    /// Not ready any more.</summary>
    public void PickSchool(string? school, Deck? deck = null)
    {
        if (school is not null && !DuelSetup.IsMainSchool(school)) return;
        lock (Gate) MyDeck = school is not null && deck?.School == school && DeckRules.IsFine(Pack, deck) ? deck : null;
        Want(Me with { School = school, Ready = false });
    }

    /// <summary>Goes to a free place. Not ready any more.</summary>
    public void PickPlace(Seat place)
    {
        var me = Me;
        if (me.Place != place && (place == LobbyState.NoSeat || State.At(place) is null)) Want(me with { Place = place, Ready = false });
    }

    /// <summary>In a team tournament (0.8.4.3, GI-GL): picks the team to fight on, or clears it (null). The host validates the choice
    /// (<see cref="Apply"/>): the index must be a real team and a team already full of people cannot be joined — computers yield to people. Does
    /// nothing meaningful outside a team tournament.</summary>
    public void PickTeam(int? team) => Want(Me with { Team = team });

    public void SetReady(bool ready) => Want(Me with { Ready = ready });

    /// <summary>In a draft tournament: says this person has picked all their packs and is ready for the draft to begin (user, 0.8.4.1, item 7).
    /// When everybody is draft-ready the host opens the packs for all at once.</summary>
    public void SetDraftReady(bool ready) => Want(Me with { DraftReady = ready });

    /// <summary>Asks to watch a duel of <see cref="LobbyState.Live"/>. A <see cref="LobbyEvent.Watching"/> follows when it can be seen.</summary>
    public abstract void Watch(int duel);

    /// <summary>Stops watching; the session of the duel is closed.</summary>
    public abstract void StopWatching();

    public abstract void ShowsAt(PlaySpeed speed);

    public abstract void PickSpeed(PlaySpeed speed);

    /// <summary>Item 9a (BD): in the duel this person is in, proposes a speed to everybody. The host asks the other people; when they all agree
    /// within 15 s everybody is told the new speed (a <see cref="LobbyEvent.SpeedSettled"/>), otherwise the old speed stands. Only the screen
    /// decides to call this (a duel with other people); a single-player or vs-computers duel changes speed at once without a vote.</summary>
    public abstract void ProposeSpeed(PlaySpeed speed);

    /// <summary>Item 9a: this person's answer to a <see cref="LobbyEvent.SpeedProposed"/>.</summary>
    public abstract void VoteSpeed(bool yes);

    /// <summary>A duel to watch from now on, with everything that happened in it so far.</summary>
    private protected static DuelSession WatchFrom(ContentPack pack, DuelPlan plan, IEnumerable<NetMessage> past, bool inStep)
    {
        var session = DuelSession.Watch(pack, plan, inStep: inStep);
        session.Exclusive(() => { foreach (var m in past) FeedWatched(session, m); });       // all at once: it must know that somebody comes back before it plays on without them
        return session;
    }

    /// <summary>Feeds a choice or a leave of the past or the present to a duel that is watched here, or that somebody here comes back into.</summary>
    internal static void FeedWatched(DuelSession session, NetMessage message)
    {
        switch (message)
        {
            case NetMessage.Choice { What: { } what } c: session.Feed(c.Place, what); break;
            case NetMessage.Gone g: session.FeedGone(g.Place, g.Fled); break;
            case NetMessage.BackIn b: session.FeedBack(b.Place, b.Round); break;
            case NetMessage.Away a: session.NoteAway(a.Place, a.Seconds); break;
            case NetMessage.CareerJoin { Join: { } join }: session.FeedJoin(join); break;
            case NetMessage.Locked { Picks: not null } l: session.Lock(l.Round, l.Picks); break;
        }
    }

    /// <summary>The wizards the person at this computer enters a tournament with, in the order they fight.</summary>
    public IReadOnlyList<WizardChoice> MyWizards { get; private set; } = Array.Empty<WizardChoice>();

    /// <summary>Takes other wizards for the tournament. Not ready any more — in a draft, changing the packs also clears the draft-ready flag.</summary>
    public void PickWizards(IReadOnlyList<WizardChoice> wizards)
    {
        lock (Gate) MyWizards = Fine(wizards);
        Want(Me with { Ready = false, DraftReady = false });
    }

    /// <summary>The wizards as far as they are allowed: no more than there can be lives, real schools, decks that keep to the rules.</summary>
    private protected IReadOnlyList<WizardChoice> Fine(IReadOnlyList<WizardChoice?>? wizards) =>
        (wizards ?? Array.Empty<WizardChoice?>()).Take(TournamentRules.ManyLives).Select(w =>
        {
            string? school = DuelSetup.IsMainSchool(w?.School) ? w!.School : null;
            return new WizardChoice(school, school is not null && w!.Deck?.School == school && DeckRules.IsFine(Pack, w.Deck) ? w.Deck : null)
            {
                Packs = w?.Packs is { Count: > 0 and <= Draft.MaxPacks } packs && packs.All(k => k is not null) ? packs.ToArray() : null,
            };
        }).ToArray();

    private protected abstract void Want(LobbyPerson me);

    /// <summary>This person's duel is over and the screen has shown the end.</summary>
    /// <param name="over">How it ended. A tournament needs to know.</param>
    public void DuelDone(DuelStep.DuelOver? over = null)
    {
        NetDuel? duel;
        lock (Gate) duel = Duel;
        Done(over is null || duel is null ? null : ArcanaDuel.Play.Tournament.WinnerOf(over, duel.Plan, duel.Own));
    }

    private protected abstract void Done(int? winner);

    /// <summary>Leaves. A duel that is still going on counts as fled.</summary>
    public abstract void Dispose();

    /// <summary>What a person asks for, as far as it is allowed: one of the main schools or random, and a free place.</summary>
    private protected static LobbyState Apply(LobbyState state, LobbyPerson want)
    {
        if (state.People.FirstOrDefault(p => p.Id == want.Id) is not { } was) return state;
        string? school = want.School is null || DuelSetup.IsMainSchool(want.School) ? want.School : was.School;
        bool free = state.Step == LobbyStep.Lanes && want.Place == LobbyState.NoSeat || state.IsPlace(want.Place) && (state.At(want.Place) is not { } there || there.Id == want.Id);
        // Team (0.8.4.3, GI-GL): only in a team tournament. A real index whose team is not yet full of people is taken; null clears; any other
        // pick keeps the old team. Only people hold a team in the lobby (computers fill at the start), so "full" counts people alone.
        int? team = null;
        if (state.Tournament is { TeamSize: > 1 and { } size })
        {
            int count = state.TeamCountFor(size);
            team = want.Team is { } ti && ti >= 0 && ti < count && state.People.Count(p => p.Id != want.Id && p.Team == ti) < size ? ti
                : want.Team is null ? null : was.Team;
        }
        var now = was with { School = school, Place = free ? want.Place : was.Place, Ready = want.Ready && !was.InDuel, DraftReady = want.DraftReady, Team = team,
            Reached = Math.Clamp(want.Reached, 1, Arcs.All.Count), Take = RunBank.IsSane(want.Take) ? want.Take : was.Take, Heard = want.Heard };
        return state with { People = state.People.Select(p => p.Id == want.Id ? now : p).ToArray() };
    }
}
