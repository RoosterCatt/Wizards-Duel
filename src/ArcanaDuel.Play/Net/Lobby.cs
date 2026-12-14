using System.Text.Json.Serialization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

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
}

/// <summary>How the lobby stands. A copy: it does not change.</summary>
/// <param name="Easy">The computer wizards play simply.</param>
public sealed record LobbyState(DuelFormat Format, int SideSize, bool Easy, IReadOnlyList<LobbyPerson> People)
{
    /// <summary>The level of every wizard.</summary>
    public int Level { get; init; } = WizardLevels.Default;

    /// <summary>The host's rules page: the time to choose and, later, more.</summary>
    public GameRules Rules { get; init; } = new();

    /// <summary>The page the lobby is on; a guest's screen shows the same one. Part of the serialized record, so it travels to guests. See <see cref="HostLobby.GoTo"/>.</summary>
    public LobbyStep Step { get; init; } = LobbyStep.Modes;

    /// <summary>The mode id of <see cref="Step"/> ("duel", "tournament", "bosses", see <see cref="GameModes"/>); null on <see cref="LobbyStep.Modes"/>.</summary>
    public string? ModeId { get; init; }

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
    /// without one is as before: random school, random deck, the lobby's Easy flag (a boss lobby: standard). Part of the serialized record, so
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
        if (plays && set.Easy is { } easy) seat = seat with { Easy = easy };
        return seat;
    }

    public LobbyPerson? At(Seat place) => People.FirstOrDefault(p => p.Place == place);

    /// <summary>The <see cref="LobbyPerson.Place"/> of somebody who is in the lobby but has no duel seat (0.8.4.3, E6a): a plain duel seats only
    /// the first 2×<see cref="SideSize"/> people, and the rest hold this and sit out (they may watch, as spectators do). <see cref="IsPlace"/> is
    /// false for it, so it is never a real duel place and never matched by <see cref="At"/> for a seat. Append-safe for the serialized
    /// <see cref="LobbyPerson"/>: it is only out-of-range Team/Position values, no new wire field.</summary>
    public static readonly Seat NoSeat = new(-1, -1);

    public bool IsPlace(Seat place) =>
        place.Team is 0 or 1 && place.Position >= 0 && place.Position < SideSize && (Boss is null || place.Team == 0);

    internal Seat? FirstFree(params int[] teams)
    {
        foreach (int team in teams)
            for (int i = 0; i < SideSize; i++)
                if (At(new Seat(team, i)) is null) return new Seat(team, i);
        return null;
    }

    /// <summary>Why the host cannot start the duel now, or null.</summary>
    public string? WhyNotStart()
    {
        if (Tournament is null && People.Count < 2) return "Nobody has joined yet.";
        if (People.FirstOrDefault(p => p.InDuel) is { } busy) return $"{busy.Name} is still in the last duel.";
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
                : Computer(new Seat(team, i), new SeatPlan(null, null, Easy && (both || !people)))).ToArray();
        }
        return new DuelPlan(Format, seed, Side(0), Side(1)) { Level = Level, TurnSeconds = Rules.SecondsFor(Format), Stats = Rules.Stats.IsDefault ? null : Rules.Stats.Fit(), FastPvP = Rules.FastFor(Format), PetPlaces = Rules.PetPlaces };
    }

    /// <summary>The 4-vs-8 boss duel (boss-4v8.md) this lobby makes: side A is the people on team 0 (their school and deck, like a normal
    /// seat), empty wizard seats are standard computer helpers (NOT the lobby's Easy flag — the same strength single-player boss uses,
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
            : Computer(new Seat(0, i), new SeatPlan(null), plays: false)).ToArray();      // standard (non-easy) computer helper, as single-player boss; the host sets its school and deck, never how it plays
        var bosses = BossFights.Schools.Select(s => new SeatPlan(null) { Character = BossFights.IdOf(s, mode) }).ToArray();
        return new DuelPlan(DuelFormat.PvE, seed, wizards, bosses)
        {
            Level = BossFights.Level, SplitTeam = 1, StartingTeam = 0, FastPvP = false, PetPlaces = Rules.PetPlaces,
            TurnSeconds = Rules.SecondsFor(DuelFormat.PvE), Stats = Rules.Stats.IsDefault ? null : Rules.Stats.Fit(),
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
    public sealed record Closed(string Why) : LobbyEvent;
    /// <summary>The duel asked for with <see cref="Lobby.Watch"/> can be watched now.</summary>
    public sealed record Watching(DuelSession Session, string Title) : LobbyEvent;
    /// <summary>Item 9a: another person of this duel wants a new speed; show the prompt and answer with <see cref="Lobby.VoteSpeed"/>.</summary>
    public sealed record SpeedProposed(string From, PlaySpeed Speed) : LobbyEvent;
    /// <summary>Item 9a: the speed vote is settled. <paramref name="Applied"/> set = show at that speed now; null = the old speed stands.</summary>
    public sealed record SpeedSettled(PlaySpeed? Applied) : LobbyEvent;
}

/// <summary>People who sit together to duel. The host's copy decides; a guest's copy shows what the host says. Everything here returns at
/// once (leaving takes a moment) and may be called from the screen's thread; the screen asks for news with <see cref="TryTake"/>.</summary>
public abstract class Lobby : IDisposable
{
    public const int DefaultPort = 47777;
    /// <summary>The most people in one lobby (0.8.4.3, U14): 32. It is DECOUPLED from the duel side size on purpose — a plain duel still seats
    /// only <see cref="LobbyState.SideSize"/> (≤ <see cref="DuelChoices.MaxSide"/>=8) a side, so at most 2×SideSize (≤16) are seated and the rest
    /// sit out (E6a, <see cref="LobbyState.NoSeat"/>). The larger cap is mainly for tournaments, where places do not matter.</summary>
    public const int MaxPeople = 32;

    private protected readonly object Gate = new();
    private protected readonly ContentPack Pack;
    /// <summary>The cards this lobby plays with.</summary>
    public ContentPack Cards => Pack;
    private protected LobbyState Now;
    private protected NetDuel? Duel;        // the last one started, also after it ended
    private protected bool IsClosed;
    private readonly Queue<LobbyEvent> _events = new();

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
        if (me.Place != place && State.At(place) is null) Want(me with { Place = place, Ready = false });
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

    /// <summary>Item 9a (BD): in the duel this person is in, proposes a speed to everybody. The host asks the other people; when they all agree
    /// within 15 s everybody is told the new speed (a <see cref="LobbyEvent.SpeedSettled"/>), otherwise the old speed stands. Only the screen
    /// decides to call this (a duel with other people); a single-player or vs-computers duel changes speed at once without a vote.</summary>
    public abstract void ProposeSpeed(PlaySpeed speed);

    /// <summary>Item 9a: this person's answer to a <see cref="LobbyEvent.SpeedProposed"/>.</summary>
    public abstract void VoteSpeed(bool yes);

    /// <summary>Feeds a choice or a leave of the past or the present to a duel that is watched here.</summary>
    private protected static void FeedWatched(DuelSession session, NetMessage message)
    {
        switch (message)
        {
            case NetMessage.Choice { What: { } what } c: session.Feed(c.Place, what); break;
            case NetMessage.Gone g: session.FeedGone(g.Place, g.Fled); break;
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
        bool free = state.IsPlace(want.Place) && (state.At(want.Place) is not { } there || there.Id == want.Id);
        // Team (0.8.4.3, GI-GL): only in a team tournament. A real index whose team is not yet full of people is taken; null clears; any other
        // pick keeps the old team. Only people hold a team in the lobby (computers fill at the start), so "full" counts people alone.
        int? team = null;
        if (state.Tournament is { TeamSize: > 1 and { } size })
        {
            int count = state.TeamCountFor(size);
            team = want.Team is { } ti && ti >= 0 && ti < count && state.People.Count(p => p.Id != want.Id && p.Team == ti) < size ? ti
                : want.Team is null ? null : was.Team;
        }
        var now = was with { School = school, Place = free ? want.Place : was.Place, Ready = want.Ready && !was.InDuel, DraftReady = want.DraftReady, Team = team };
        return state with { People = state.People.Select(p => p.Id == want.Id ? now : p).ToArray() };
    }
}
