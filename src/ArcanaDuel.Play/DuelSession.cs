using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>
/// What a person did when it was their turn, in a form that can go to the other computers. <paramref name="Target"/> is a
/// place in the <see cref="DuelPlan"/>, not a seat as one of them sees it.
/// </summary>
/// <param name="OnId">The card an enchant is put on, or the second one of a fusion.</param>
/// <param name="Targets">All of them, for a card whose targets are picked. Null = the one in <paramref name="Target"/>, if any.</param>
/// <param name="Version">For a fusion: the id of the version of the new card that was chosen. Null = the first there is.</param>
public sealed record SeatChoice(ChoiceKind Kind, int CardId = 0, Seat? Target = null, int OnId = 0, IReadOnlyList<Seat>? Targets = null, string? Version = null);

/// <summary>One person's locked pick (item 12, host-as-judge take-back): the place and the choice that side resolves with. The host sends a set
/// of these in one "side locked" message and every computer resolves only those.</summary>
public sealed record LockedPick(Seat Place, SeatChoice What);

/// <remarks><see cref="PipSchool"/>: the card id is the place of the school in <see cref="Spell.SevenSchools"/>.</remarks>
// U32 (update 0.8.4.3): a team battle has no Confirm step. The trailing <c>Confirm</c> member is retained but UNUSED — it never travelled on the
// wire (Confirm was a local command only), and this is a serialized/append-only enum, so it is left in place rather than removed to keep every
// saved/wire ordinal unchanged. Never insert or reorder members; never move <c>TakeBack</c>.
public enum ChoiceKind { Discard, DrawTreasure, Cast, Pass, PipSchool, Enchant, Fuse, TakeBack, Confirm }

/// <summary>How a session tells the other computers what happens at this one. Called on the engine thread with the session's
/// lock held (<see cref="Left"/>: on the caller's thread, without it), so it must only hand the message on and return.</summary>
internal interface IDuelLink
{
    /// <summary>The person here did this, and it was accepted.</summary>
    void Chose(SeatChoice choice);
    /// <summary>A round begins; the fingerprint of the whole duel at that moment must be the same everywhere.</summary>
    void Round(int round, ulong fingerprint);
    /// <summary>The person here fled.</summary>
    void Left();

    /// <summary>True when the link runs the host-as-judge take-back for PvE (item 12): the person's terminal pick is held and travels as a
    /// tentative, the host decides the lock. False keeps the old behaviour (a pick commits and travels at once). The test harness that wires
    /// sessions straight together returns false; the networked link returns true for PvE.</summary>
    bool HostJudges { get; }
    /// <summary>The person here tentatively picks this (or sits the round out when <paramref name="choice"/> is null). Only the host-judge path
    /// calls it. Same contract as <see cref="Chose"/>: hand it on and return.</summary>
    void Tentative(int round, SeatChoice? choice);
    /// <summary>The person here takes their tentative pick of this round back.</summary>
    void Retract(int round);
    /// <summary>[tasks 7.7 and 7.9] The one who makes the locks can still be heard, so they come also when everybody else is gone: the person here goes on choosing. True at the host, and at a guest until the line is lost.</summary>
    bool LocksCome => false;
    /// <summary>[2026-12-22] These people elsewhere do not choose in this round (knocked out, stunned or resting), as the duel here knows for certain: nobody has to wait for them, also when their line is gone. Same contract as <see cref="Tentative"/>.</summary>
    void SitsOut(int round, IReadOnlyList<Seat> places) { }
}

/// <summary>
/// A duel playing on its own background thread, read and driven from the UI thread through immutable snapshots.
/// </summary>
/// <remarks>
/// <para><b>Threads.</b> One background thread runs <see cref="DuelEngine.Run"/>. The engine's event callback
/// runs on that thread: it translates each <see cref="DuelEvent"/> plus the live state into an immutable
/// <see cref="DuelStep"/> (before/after <see cref="DuelView"/> snapshots copied off the live combatants), enqueues
/// it, then blocks until the UI calls <see cref="Finished"/>. The player seat is driven by an internal
/// <see cref="IDuelController"/> that emits a <see cref="DuelStep.ChoosePrompt"/>, waits for it to be finished,
/// then blocks for a UI command.</para>
/// <para><b>Several people.</b> Each computer runs the whole duel from the same <see cref="DuelPlan"/>. The places other people play take their
/// choices from <see cref="Feed"/>, in the order those were made; what the person here does goes out through <see cref="IDuelLink"/>.</para>
/// <para><b>Shutdown.</b> <see cref="Flee"/> and <see cref="Dispose"/> unblock every gate and end the thread within
/// a second with no <c>Thread.Abort</c>: the engine thread, wherever it is parked, throws an internal abort and
/// unwinds out of <see cref="DuelEngine.Run"/>.</para>
/// </remarks>
public sealed class DuelSession : IDisposable
{
    private sealed class DuelAbortedException : Exception { }

    private sealed class DuelBrokenOffException(int? winner, DuelEnding ending) : Exception
    {
        public int? Winner { get; } = winner;
        public DuelEnding Ending { get; } = ending;
    }

    /// <summary>Somebody at another computer: what they did that the engine has not asked for yet. Guarded by _gate.</summary>
    private sealed class Remote
    {
        public readonly Queue<Said> Said = new();
        public bool IsGone;            // nothing more will come, unless they come back
        public IDuelController? TakenOver;
    }

    /// <summary>One thing a person did, in the order they did it: a choice, going away, or (<paramref name="BackFrom"/>) being back and choosing again from this round on.</summary>
    private readonly record struct Said(SeatChoice? Choice, bool Gone = false, bool Fled = false, int? BackFrom = null);

    private readonly List<WizardView> _fleers = new();       // engine thread only (DuelOver.Fleers)

    // --- immutable config ---
    private readonly DuelEngine _engine;
    private readonly DuelState _state;
    private readonly Dictionary<Combatant, IDuelController> _controllers;
    private readonly DuelFormat _format;
    private readonly int? _startingTeam;
    private readonly SeatMap _seats;
    private readonly Combatant _player;
    private readonly Thread _thread;
    private readonly ContentPack _pack;
    private volatile DuelPlan _plan;            // grows when somebody comes into the duel; engine thread
    private readonly DuelPlan _firstPlan;
    private readonly Seat _own;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Seat, Remote> _remotes = new();   // by place; who comes into the duel later is added when the news comes
    private readonly bool _open;                // others may come into this duel, so it is played with the host as judge from the start, also by one alone
    private readonly List<DuelJoin> _joins = new(), _waitingJoins = new();        // all, and those who have not come yet; guarded by _gate
    private readonly (DuelJoin Join, Combatant Who, Combatant? Enemy, IDuelController? EnemyPlays)? _entering;   // the person here comes into the duel later
    private readonly IDuelLink? _link;
    private readonly Remote? _ownPast;          // [2026-12-22] who comes back into a duel: what they did in it before; the duel here catches up with it, and then they choose
    private bool _isPast;                       // that past is being told; only before the thread starts
    private readonly bool _inStep;              // no round is planned before the host locked the one before it: only so everybody can agree from which round on somebody who is back chooses again
    private int _lockedThrough;                 // the last round the host locked; guarded by _gate
    private bool _waitsForLock;                 // guarded by _gate
    private readonly HabitWatch _habits;                            // Hard's memory (Task 2.3): who Hard fought
    private bool _habitsKept;                                      // the fight has been added to a HabitStore once; guarded by _gate
    private readonly List<ReplayMove> _moves = new();               // every choice and leave of a person, for a replay; guarded by _gate

    // --- shared state (all guarded by _gate) ---
    private readonly object _gate = new();
    private readonly Queue<DuelStep> _steps = new();
    private DuelView _view;
    private DuelView _lastSnapshot;
    private DuelStep? _lastFinished;
    private bool _isChoosing;
    private bool _awaitingCommand;
    private bool _inCommand;          // a discard/treasure is being applied: its step must not block the engine
    private SeatChoice? _pendingCommand;
    private CommandResult? _commandResult;
    private bool _commandDone;
    private bool _disposed;
    private DuelEnding? _stop;        // set from outside: the engine thread gives up where it stands
    private Seat? _waitingFor;
    private Exception? _error;

    // --- scalars updated as events flow (engine thread) ---
    private int _round;
    private int _startingSide;
    private IReadOnlyList<Seat> _turnOrder;
    private long _enqueued;
    private readonly Dictionary<Seat, PlanView> _plans = new();                                       // engine thread only
    private readonly Dictionary<Seat, PlanView> _livePreviews = new();                                // item 12a(a): a remote teammate's arrived-but-not-yet-planned pick; guarded by _gate
    private readonly Dictionary<Seat, SeatChoice> _tentatives = new();                                // item 12 (host-judge): a remote teammate's tentative pick, for the preview; guarded by _gate
    private SeatChoice? _lockOwn;             // item 12 (host-judge): the host locked this pick for the person here; RunPlayerTurn commits it
    private SeatChoice? _heldChoice;          // item 12: the pick held for confirm/take-back right now, or null; guarded by _gate
    private int _takeBackRefused;             // item 12: how many take-backs the host refused (the screen tells the person); guarded by _gate
    private bool _takenBack;                  // host-judge: the host took the take-back of the turn being chosen; guarded by _gate
    private readonly Dictionary<Combatant, IRandom> _treasureDice = new(ReferenceEqualityComparer.Instance);   // engine thread only

    /// <summary>Total steps the engine has enqueued (new member; the no-lost-step test reconciles against it).</summary>
    /// <summary>A duel that takes longer is a draw.</summary>
    internal const int MaxRounds = 100;

    internal long EnqueuedStepCount { get { lock (_gate) return _enqueued; } }

    /// <summary>The seed the duel was built from, so it can be repeated.</summary>
    public int Seed { get; }

    /// <summary>The duel as it was agreed, and the player's own place in it (a place in the plan, not a seat of the view).</summary>
    public DuelPlan Plan => _plan;
    public Seat Own => _own;

    /// <summary>Schools whose placeholder deck could not meet the minimum (empty when all are fine).</summary>
    public IReadOnlyList<string> SetupWarnings { get; }

    /// <summary>Which controller drives the opponent seats ("greedy" or "duelist").</summary>
    public string OpponentKind { get; }

    /// <summary>What Hard saw of each person it fought in this duel (their raw counts, by username); empty when no Hard computer fought a person.
    /// Read it once the duel is over. <see cref="RememberHabits"/> adds it to a <see cref="HabitStore"/>.</summary>
    public IReadOnlyDictionary<string, HabitCounts> HabitsLearned() => _habits.Learned();

    /// <summary>Adds this fight's observations of every person Hard fought to THIS computer's own <paramref name="store"/> (Task 2.3): every computer
    /// that was in the fight does this for its own file, host or guest. Only once per duel (a second call changes nothing), never for somebody who
    /// only watched. Call it when the duel is over.</summary>
    public void RememberHabits(HabitStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (IsWatching || !_habits.Any) return;
        lock (_gate)
        {
            if (_habitsKept) return;
            _habitsKept = true;
        }
        foreach (var (person, counts) in _habits.Learned()) store.Merge(person, counts);
    }

    /// <summary>Every spell in the decks of all who stand here at the start, the player's own first: a screen paints them before they are cast. It says nothing of who has which.</summary>
    public IReadOnlyList<Spell> SpellsInDuel { get; }

    /// <summary>True while the engine thread is still alive (new member; used by leak tests and the UI).</summary>
    public bool IsRunning => _thread.IsAlive;

    private DuelSession(ContentPack pack, DuelSetup.Built built, Seat own, IDuelLink? link, bool watching = false, bool inStep = false, bool isReturn = false, bool open = false, DuelJoin? enters = null)
    {
        _inStep = inStep;
        _open = open;
        if (isReturn) _ownPast = new Remote();
        _pack = pack;
        _plan = _firstPlan = built.Plan;
        _own = own;
        _link = link;
        IsWatching = watching;
        foreach (var place in _plan.People)
            if (place != own || watching) _remotes[place] = new Remote();
        _state = built.State;
        _controllers = built.Controllers.ToDictionary<KeyValuePair<Combatant, IDuelController>, Combatant, IDuelController>(kv => kv.Key, kv => Wrapped(kv.Value), ReferenceEqualityComparer.Instance);
        _format = built.Plan.Format;
        _startingTeam = built.StartingTeam;
        _seats = built.Seats;
        Seed = built.Plan.Seed;
        SetupWarnings = built.Warnings;
        OpponentKind = built.OpponentKind;
        _habits = built.Habits;
        // In PvE the computer wizards plan first, then the person here, then the people elsewhere: everybody chooses at the same time
        // (user, 2026-12-05, item 8), and planning the computer allies before the local person means their picks already show on their
        // plates while the person chooses (item 12a). Treasure cards come from dice of each wizard's own, so this order changes nothing in
        // the duel (proven by PlanOrderTests); the person is still planned before any remote person, so their turn never waits on the net.
        _engine = new DuelEngine(new SeededRandom(built.Plan.Seed))
        {
            PlanFirst = c => ReferenceEquals(c, _player) ? 1 : _remotes.ContainsKey(_seats.Turn(_seats.SeatOf(c))) ? 2 : 0,
            TreasureDice = TreasureDiceOf,
            OnPlanning = PlanningThisRound,
            Arrivals = open || watching || enters is not null ? ArrivalsOf : null,
        };
        if (enters is not null)
        {
            var (who, enemy, plays, level) = Make(enters);
            _entering = (enters, who, enemy, plays);
            _seats.Came(who, own, level, isPlayer: true, enters.Wizard);
            _player = who;
        }
        else _player = _seats.At(_seats.Turn(own));

        _startingSide = ViewTeam(_startingTeam ?? 0);
        _turnOrder = _state.TeamA.Concat(_state.TeamB).Select(_seats.SeatOf).ToArray();
        _view = _lastSnapshot = Snapshot(null);
        // Read before the engine starts: afterwards only its own thread may look at a wizard.
        _stats = new(Standing().Where(c => c.AsMinion is null && _seats.SeatOf(c).Team == 0).ToDictionary(_seats.SeatOf, Roguelike.RunStats.Read));

        SpellsInDuel = Standing().OrderBy(c => ReferenceEquals(c, _player) ? 0 : 1).SelectMany(c => c.Cards?.DeckSpells ?? []).DistinctBy(s => s.Id).ToArray();

        _thread = new Thread(EngineLoop) { IsBackground = true, Name = "ArcanaDuel engine" };
    }

    /// <summary>Builds the duel and starts the engine thread.</summary>
    public static DuelSession Start(ContentPack pack, DuelChoices choices)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(choices);

        return Start(WithGear(pack, choices.Gear), DuelSetup.PlanFor(pack, choices), new Seat(0, 0), link: null);
    }

    /// <summary>Builds the 4 against 8 boss fight (boss-4v8.md) for the player in place (0, 0) and starts the engine thread.</summary>
    public static DuelSession Start(ContentPack pack, BossChoices choices)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(choices);

        return Start(WithGear(pack, choices.Gear), BossFights.PlanFor(pack, choices), new Seat(0, 0), link: null);
    }

    private static ContentPack WithGear(ContentPack pack, DuelGear? gear) => gear is null ? pack : GearSets.PackFor(pack, gear.RunPack);

    /// <summary>Builds the duel of a roguelike run (<c>RunDuels</c>: the player is place (0, 0), everybody else a computer) and starts the engine thread.</summary>
    public static DuelSession Start(ContentPack pack, Roguelike.RunDuelPlan run)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(run);
        return Start(pack, run.Plan, new Seat(0, 0), link: null);
    }

    /// <summary>Builds the duel of a plan for the person in the place <paramref name="own"/> and starts the engine thread.</summary>
    /// <param name="inStep">A fight that somebody can come back into (<see cref="FeedBack"/>).</param>
    /// <param name="past">Tells the session what happened in the duel before it began here (with <see cref="Feed"/> and the like).</param>
    /// <param name="isReturn">The person here was in this duel before: what they did is in the past too. The duel goes through it, and then they choose.</param>
    /// <param name="open">Others may come into it while it runs (<see cref="FeedJoin"/>).</param>
    /// <param name="enters">The person here comes into it like that; <paramref name="plan"/> is the duel as it began.</param>
    internal static DuelSession Start(ContentPack pack, DuelPlan plan, Seat own, IDuelLink? link, bool inStep = false, Action<DuelSession>? past = null, bool isReturn = false, bool open = false,
        DuelJoin? enters = null)
    {
        if (enters is null ? !plan.People.Contains(own) : enters.Place != own) throw new ArgumentException("Nobody plays that place.", nameof(own));
        DuelSession? session = null;
        var built = DuelSetup.Build(pack, plan, own, place => new PersonSeat(() => session!, place));
        session = new DuelSession(pack, built, own, link, inStep: inStep, isReturn: isReturn, open: open, enters: enters);
        session._isPast = true;
        past?.Invoke(session);
        session._isPast = false;
        session._thread.Start();
        return session;
    }

    /// <summary>True for somebody who came back into this duel: it has to catch up first, as for somebody who watches.</summary>
    public bool IsReturn => _ownPast is not null;

    /// <summary>The duel here has caught up: somebody has to choose now, here or elsewhere, or the others have to come to the end of a round.</summary>
    public bool IsLive { get { lock (_gate) return _isChoosing || _waitingFor is not null || _waitsForLock; } }

    /// <summary>Somebody here only watches (user, 2026-12-05, item 12): every person's choices come from <see cref="Feed"/>, the duel is seen from
    /// side A, and no hand is shown. A duel of computers alone needs nothing fed and goes as it went for the host.</summary>
    /// <param name="viewFrom">The place it is seen from (a replay is seen as its player saw it).</param>
    /// <param name="inStep">As in <see cref="Start(ContentPack, DuelPlan, Seat, IDuelLink?, bool, Action{DuelSession}?, bool)"/>. Not for a replay: nobody locks its rounds.</param>
    internal static DuelSession Watch(ContentPack pack, DuelPlan plan, Seat? viewFrom = null, bool inStep = false, DuelJoin? enters = null)
    {
        DuelSession? session = null;
        var from = viewFrom ?? new Seat(0, 0);
        var built = DuelSetup.Build(pack, plan, from, place => new PersonSeat(() => session!, place));
        session = new DuelSession(pack, built, from, link: null, watching: true, inStep: inStep, enters: enters);
        session._thread.Start();
        return session;
    }

    /// <summary>The seat plan of whoever sits here, also while they are still on their way into the duel.</summary>
    public SeatPlan OwnPlan => _entering?.Join.Wizard ?? _plan.At(_own);

    /// <summary>The duel so far as a replay (user, 2026-12-05). <paramref name="version"/>: the game's version, written into it.</summary>
    public Replay Record(string title, string version)
    {
        lock (_gate)
            return new Replay(version, Replay.StampNow, title, DateTime.UtcNow, _firstPlan, _own, _moves.ToArray()) { Gear = Replay.WornIn(_pack, _joins.Aggregate(_firstPlan, (p, j) => p.With(j))), Joins = _joins.Count > 0 ? _joins.ToArray() : null };
    }

    /// <summary>True for a duel somebody here only watches.</summary>
    public bool IsWatching { get; }

    /// <summary>True when nobody but the person here plays (against computers, or a tournament on one computer): only such a duel may be
    /// paused (user, 2026-12-05). A pause is the screen's alone, it stops showing steps and the clock; nothing in the duel depends on it.</summary>
    public bool CanPause => !IsWatching && !_open && _remotes.IsEmpty;

    /// <summary>Who plays there: also somebody who has not come into the duel yet.</summary>
    private string? PersonAt(Seat place)
    {
        lock (_gate) return _waitingJoins.FirstOrDefault(j => j.Place == place)?.Wizard.Person ?? _plan.At(place).Person;
    }

    /// <summary>The places of the others, also of those who are still on their way into the duel.</summary>
    internal IReadOnlyList<Seat> Others => _remotes.Keys.ToArray();

    /// <summary>True when the person here plays a duel that has at least one other person in it (item 9a): a change of speed is then a proposal the
    /// others must agree to, not an instant change. A single-player or vs-computers duel (<see cref="CanPause"/>) and watching leave it false.</summary>
    public bool OthersHere => !IsWatching && _remotes.Count > 0;

    /// <summary>True for a multiplayer PvE duel judged by the host (item 12, Coordinator 2026-12-07): the person's terminal pick is HELD and
    /// travels as a tentative, a take-back as a retraction, and the host's one "side locked" message is what resolves — so no race between two
    /// computers. PvP and duels with no other person are left exactly as they were.</summary>
    private bool HostJudged => _link is { HostJudges: true } && _format == DuelFormat.PvE && !IsWatching && (!_remotes.IsEmpty || _open && _link.LocksCome);

    /// <summary>A terminal pick is held for take-back here: only multiplayer PvE now (held until the host locks the side when every teammate has
    /// picked). The screen shows the held state with a Take back control and NO Confirm — the host, not this screen, locks the side in. U32 (user,
    /// update 0.8.4.3): a team battle has no Confirm step. In single-player PvE the person controls one wizard (its allies are computers), planned
    /// in a sequential phase with no step-back, so there is nothing a local hold could wait for; its pick commits at once exactly like a lone
    /// wizard's (there was no Confirm to keep). See E6-W3-report.md for why single-player keeps no local take-back.</summary>
    public bool CanHoldPick => HostJudged;

    /// <summary>True while a terminal pick is held (waiting for confirm, or for the host to lock the side). The screen clears its held view when
    /// this goes false (the host locked the side, or the pick was taken back).</summary>
    public bool HasHeldPick { get { lock (_gate) return _heldChoice is not null; } }

    /// <summary>How many of this person's take-backs the host has refused as too late (the side was already locked). Only grows; the screen
    /// reads it to tell the person. Item 12.</summary>
    public int TakeBacksRefused { get { lock (_gate) return _takeBackRefused; } }

    /// <summary>Item 12a(a) (Coordinator, 2026-12-07): in a multiplayer PvE duel a teammate at another computer may pick while the person here is
    /// still choosing (the person is planned before the remote people, so a remote pick can already have arrived). Their pick, once it is here,
    /// shows on their plate. VIEW ONLY — built on the engine thread while it is parked for the person here (nothing is mutating then) and read by
    /// the UI under the lock; it never touches the dice, what travels, the step stream or the snapshot, so the duel is byte-for-byte the same
    /// with or without it (proven by the sync suite + TeammatePreviewTests). While choosing only; the screen overlays it on top of
    /// <see cref="DuelView.Plans"/>, which always wins once the engine formally plans a seat.</summary>
    public IReadOnlyList<PlanView> LivePreviews { get { lock (_gate) return _livePreviews.Count == 0 ? Array.Empty<PlanView>() : _livePreviews.Values.ToArray(); } }

    /// <summary>Live previews only exist for a PvE duel that has people at other computers (nobody remote to preview otherwise). Off outside PvE.</summary>
    private bool PreviewsRemotes => _format == DuelFormat.PvE && _remotes.Count > 0;

    /// <summary>The dice a wizard draws its treasure cards with: its own, from the seed and its place, so the order in which wizards choose
    /// changes nothing. The same for the host's quick duels of computers (<see cref="Tournament.Fight"/>) and for those who watch them.</summary>
    internal static IRandom TreasureDiceFor(int seed, Seat place) => new SeededRandom(unchecked(seed * 7919 + place.Team * 131 + place.Position * 17 + 3));

    // ---- from the other computers (any thread) ----

    /// <summary>Somebody else did this. Kept until the engine here asks for it.</summary>
    internal void Feed(Seat place, SeatChoice choice)
    {
        lock (_gate)
        {
            if (SaidBy(place) is not { IsGone: false } r) return;
            r.Said.Enqueue(new Said(choice));
            _moves.Add(new ReplayMove(place, choice));
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Somebody comes into the duel, from the round it says on. It must be told before the host locks the round before that one.</summary>
    /// <summary>Who came into this duel after it began, in the order they came.</summary>
    public IReadOnlyList<DuelJoin> Joins { get { lock (_gate) return _joins.ToArray(); } }

    internal void FeedJoin(DuelJoin join)
    {
        lock (_gate)
        {
            if (_joins.Any(j => j.Place == join.Place)) return;
            _joins.Add(join);
            _waitingJoins.Add(join);
            JoinsHeard++;
            if (join.Place != _own || IsWatching) _remotes.TryAdd(join.Place, new Remote());
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>How many have come into this duel so far, counted when the news of them comes: then everybody has the whole time to choose again (user 2026-12-23).</summary>
    public int JoinsHeard { get; private set; }

    /// <summary>The line to the host is gone (or something else changed that a waiting turn has to look at).</summary>
    internal void Nudge() { lock (_gate) Monitor.PulseAll(_gate); }

    /// <summary>Engine thread, before a round: who comes into the duel now. The rounds before are locked by then, so the news has come to every computer.</summary>
    private IReadOnlyList<DuelEngine.Arrival> ArrivalsOf(int round)
    {
        if (_inStep && (IsWatching || HostJudged)) WaitForLockOf(round - 1);
        DuelJoin[] now;
        lock (_gate)
        {
            now = _waitingJoins.Where(j => j.Round <= round).OrderBy(j => j.Place.Position).ToArray();
            _waitingJoins.RemoveAll(now.Contains);
        }
        if (now.Length == 0) return Array.Empty<DuelEngine.Arrival>();
        var come = new List<DuelEngine.Arrival>();
        foreach (var join in now)
        {
            bool isMe = _entering?.Join == join || _entering is { } e && e.Join.Place == join.Place;
            int level = join.Wizard.Level ?? _plan.Level;
            Combatant who; Combatant? enemy; IDuelController? plays;
            if (isMe) (_, who, enemy, plays) = _entering!.Value;
            else (who, enemy, plays, level) = Make(join);
            var against = new Seat(1, _plan.SideB.Count);
            lock (_gate)
            {
                if (!isMe) _seats.Came(who, join.Place, level, isPlayer: false, join.Wizard);
                if (enemy is not null) _seats.Came(enemy, against, join.Enemy!.FoeLevel ?? join.Enemy.Level ?? _plan.Level, isPlayer: false, join.Enemy);
                _plan = _plan.With(join);
            }
            _controllers[who] = Wrapped(new PersonSeat(() => this, join.Place));
            if (_seats.SeatOf(who).Team == 0) _stats[_seats.SeatOf(who)] = Roguelike.RunStats.Read(who);
            come.Add(new(who, join.Place.Team, join.Place.Position));
            if (enemy is null) continue;
            _controllers[enemy] = Wrapped(plays!);
            come.Add(new(enemy, 1, against.Position));
        }
        return come;
    }

    /// <summary>Builds the wizard of somebody who comes into the duel, and the enemy that comes with them. Their dice are of the duel's seed and their place, so every computer builds the same.</summary>
    private (Combatant Who, Combatant? Enemy, IDuelController? EnemyPlays, int Level) Make(DuelJoin join)
    {
        var two = _firstPlan with { Seed = unchecked(_firstPlan.Seed * 397 ^ (join.Place.Position + 1)), SideA = new[] { join.Wizard }, SideB = new[] { join.Enemy ?? _firstPlan.SideB[0] } };
        var built = DuelSetup.Build(_pack, two, new Seat(0, 0), _ => new PersonSeat(() => this, join.Place));
        var (who, enemy) = (built.State.TeamA[0], built.State.TeamB[0]);
        return (who, join.Enemy is null ? null : enemy, join.Enemy is null ? null : built.Controllers[enemy], built.Seats.LevelOf(who));
    }

    /// <summary>Everybody in the circle, and the person here also while they are still on their way into it.</summary>
    private IEnumerable<Combatant> Standing() =>
        _entering is { } mine && !_state.TeamA.Contains(mine.Who) ? _state.TeamA.Append(mine.Who).Concat(_state.TeamB) : _state.TeamA.Concat(_state.TeamB);

    private IDuelController Wrapped(IDuelController inner) => inner is IDuelWatcher ? new WatchedWatcher(inner, this) : new Watched(inner, this);

    /// <summary>What the person of this place did, or null when nothing is told about them here: nobody plays the place, or it is the person here and it is no past. Call with the lock held.</summary>
    private Remote? SaidBy(Seat place) => _remotes.TryGetValue(place, out var r) ? r : _isPast && place == _own ? _ownPast : null;

    /// <summary>Somebody who was gone is back and chooses again from this round on; until then the computer plays for them.</summary>
    internal void FeedBack(Seat place, int round)
    {
        lock (_gate)
        {
            _away.Remove(place);
            if (SaidBy(place) is not { IsGone: true } r) return;
            r.IsGone = false;
            r.Said.Enqueue(new Said(null, BackFrom: round));
            _moves.Add(new ReplayMove(place) { BackFrom = round });
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>The fight waits for somebody whose line was lost, this long at the most; 0: not any more. Only to be shown.</summary>
    internal void NoteAway(Seat place, int seconds)
    {
        lock (_gate)
        {
            if (seconds > 0) _away[place] = DateTime.UtcNow.AddSeconds(seconds); else _away.Remove(place);
        }
    }

    /// <summary>Nothing more will come from this person, unless they come back. It takes effect when the engine next needs a choice from them, so it happens at the
    /// same moment of the duel on every computer.</summary>
    internal void FeedGone(Seat place, bool fled)
    {
        lock (_gate)
        {
            _away.Remove(place);
            if (SaidBy(place) is not { IsGone: false } r) return;
            r.IsGone = true;
            r.Said.Enqueue(new Said(null, Gone: true, Fled: fled));
            _moves.Add(new ReplayMove(place, Gone: true, Fled: fled));
            Monitor.PulseAll(_gate);
        }
    }

    private readonly Dictionary<Seat, DateTime> _away = new();       // guarded by _gate

    /// <summary>Somebody's line was lost and the fight waits for them, this many seconds more at the most. Null when it waits for nobody. A place of the plan, as <see cref="Own"/>.</summary>
    public (Seat Seat, int SecondsLeft)? Away
    {
        get
        {
            lock (_gate)
                return _away.Count == 0 ? null : _away.OrderBy(a => a.Value).Select(a => (a.Key, Math.Max(0, (int)Math.Ceiling((a.Value - DateTime.UtcNow).TotalSeconds)))).First();
        }
    }

    /// <summary>What the screens say while the fight waits for somebody (<see cref="Away"/>), or null.</summary>
    public string? AwayText => Away is { } a ? $"{PersonAt(a.Seat)} lost the line. The fight waits: {a.SecondsLeft} s" : null;

    /// <summary>True when everybody on the other side has gone away. The duel ends when the engine next needs a choice of theirs, which can be after a turn of the player here.</summary>
    public bool IsOtherSideGone
    {
        get { lock (_gate) return _remotes.Where(r => r.Key.Team != _own.Team).Select(r => r.Value.IsGone).DefaultIfEmpty(false).All(gone => gone); }
    }

    /// <summary>Item 12 (host-judge): a remote teammate's tentative pick (null = they sit the round out), only for the live preview — it is NOT
    /// fed to the engine until the host locks the side. A take-back clears it (<see cref="RetractTentative"/>).</summary>
    internal void FeedTentative(Seat place, SeatChoice? choice)
    {
        lock (_gate)
        {
            if (!_remotes.ContainsKey(place)) return;
            if (choice is { } c) _tentatives[place] = c; else _tentatives.Remove(place);
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Item 12 (host-judge): a remote teammate took their tentative pick back; drop the preview.</summary>
    internal void RetractTentative(Seat place)
    {
        lock (_gate) { _tentatives.Remove(place); Monitor.PulseAll(_gate); }
    }

    /// <summary>Item 12 (host-judge): the host locked one side for a round with these authoritative picks. The remote people's picks are fed to
    /// the engine now; the person here, if they are on this side, has their held pick replaced by the locked one (so a take-back that lost the
    /// race to the lock changes nothing — the host's pick is what resolves). Only these picks ever resolve, so every computer agrees.</summary>
    internal void Lock(int round, IReadOnlyList<LockedPick> picks)
    {
        lock (_gate)
        {
            foreach (var p in picks)
            {
                _tentatives.Remove(p.Place);
                if (SaidBy(p.Place) is { } r)
                {
                    if (r.IsGone) continue;
                    r.Said.Enqueue(new Said(p.What));
                    _moves.Add(new ReplayMove(p.Place, p.What));
                }
                else if (p.Place == _own) _lockOwn = p.What;
            }
            _lockedThrough = Math.Max(_lockedThrough, round);
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Runs <paramref name="work"/> holding this session's lock. For the host's lobby (C5 hang #2): the engine thread calls the
    /// <see cref="IDuelLink"/> with this lock held and the host's link takes the lobby's lock, so a thread that holds the lobby's lock while it
    /// calls into this session must take this lock FIRST. One order everywhere: this session, then the lobby.</summary>
    internal void Exclusive(Action work)
    {
        lock (_gate) work();
    }

    /// <summary>Item 12: the host refused this person's take-back (the side was already locked). The screen tells them.</summary>
    internal void NoteTakeBackRefused() { lock (_gate) { _takeBackRefused++; Monitor.PulseAll(_gate); } }

    /// <summary>Host-judge: the host took this person's take-back; their side is still choosing, so their commands may go on.</summary>
    internal void TakeBackTaken() { lock (_gate) { _takenBack = true; Monitor.PulseAll(_gate); } }

    /// <summary>Engine thread, PvE: the people about to plan this round. If our own person is not among them (knocked out, stunned or resting) we
    /// tell the host so it does not wait for a pick from us (host-judge take-back). Only in the host-judge path; it changes nothing in the duel.</summary>
    private void PlanningThisRound(IReadOnlyList<Combatant> actors)
    {
        if (_inStep && (IsWatching || HostJudged)) WaitForLockOf(_round - 1);
        if (!HostJudged) return;
        if (_inStep && _remotes.Keys.Where(p => _seats.Has(p) && !actors.Contains(_seats.At(_seats.Turn(p)))).ToArray() is { Length: > 0 } sitting) _link!.SitsOut(_round, sitting);
        if (actors.Contains(_player)) return;
        int round; lock (_gate) round = _round;
        _link!.Tentative(round, null);      // a skip: no pick from us this round
    }

    /// <summary>Engine thread: with everybody knocked out or stunned nothing else would hold this computer back, and it could be rounds ahead of the others.</summary>
    private void WaitForLockOf(int round)
    {
        lock (_gate)
        {
            // Nobody locks anything any more when the line to the host is gone, or when all who are watched here are.
            bool Comes() => IsWatching ? _remotes.Values.Any(r => !r.IsGone) : _link is { LocksCome: true } || _remotes.Values.Any(r => !r.IsGone);
            while (_lockedThrough < round && Comes() && !Stopped)
            {
                _waitsForLock = true;
                Monitor.Wait(_gate);
            }
            _waitsForLock = false;
            if (Stopped) throw new DuelAbortedException();
        }
    }

    /// <summary>The computers no longer agree: the duel ends now, without a result.</summary>
    internal void StopOutOfStep() => Stop(DuelEnding.OutOfStep);

    private bool Stop(DuelEnding ending)
    {
        lock (_gate)
        {
            if (_stop is not null || _disposed) return false;
            _stop = ending;
            Monitor.PulseAll(_gate);
            return true;
        }
    }

    private bool Stopped => _disposed || _stop is not null;

    private int ViewTeam(int side) => _own.Team == 0 ? side : 1 - side;

    /// <summary>The dice a wizard draws treasure cards with: its own, from the seed and its place in the plan, the same on every computer.</summary>
    private IRandom TreasureDiceOf(Combatant wizard)
    {
        if (_treasureDice.TryGetValue(wizard, out var dice)) return dice;
        return _treasureDice[wizard] = TreasureDiceFor(_plan.Seed, _seats.Turn(_seats.SeatOf(wizard)));
    }

    /// <summary>The numbers of a wizard of the own side as it came into the duel (level, health, damage, resist and so on), or null: the other side and minions show none.</summary>
    public Roguelike.RunStats? StatsOf(Seat seat) => _stats.GetValueOrDefault(seat);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Seat, Roguelike.RunStats> _stats;

    /// <summary>Seconds the person here has to choose; 0 = no limit.</summary>
    public int TurnSeconds => _plan.TurnSeconds;

    /// <summary>A wizard chose. A wizard of the own side shows it on its plate until it is cast: in PvE all of them, in PvP the teammates
    /// for a moment before they cast (user, 2026-12-05, item 14b). Engine thread.</summary>
    private void OnPlanned(Combatant actor, DuelAction action)
    {
        if (action.Spell is null) return;
        var seat = _seats.SeatOf(actor);
        if (seat.Team != 0 || actor.AsMinion is not null) return;
        // The local person's own pick is shown by RunPlayerTurn in PvP (not revealed) and wherever a pick is held (single-player confirm or the
        // multiplayer host-judge tentative), where RunPlayerTurn emits the held preview itself.
        if (ReferenceEquals(actor, _player) && (_format != DuelFormat.PvE || CanHoldPick)) return;
        SetPlan(actor, action);
        EmitBlocking(WithLog(Finish(actor, (b, a) => new DuelStep.Planned(seat) { Before = b, After = a })));
    }

    /// <summary>Records a wizard's planned spell into <see cref="DuelView.Plans"/>. The caller emits the step that shows it.</summary>
    private void SetPlan(Combatant actor, DuelAction action)
    {
        if (action.Spell is not { } spell) return;
        var seat = _seats.SeatOf(actor);
        var on = (action.Targets.Count > 0 ? action.Targets : action.Target is { } t ? new[] { t } : Array.Empty<Combatant>()).Select(_seats.SeatOf).ToArray();
        _plans[seat] = new PlanView(seat, spell, on);
    }

    /// <summary>Engine thread, caller holds <see cref="_gate"/>, called while parked for the person here: turns every remote teammate's
    /// already-arrived Cast into a plate preview (item 12a(a)). Reads only (the engine is not running its state then), writes only
    /// <see cref="_livePreviews"/> — it changes nothing the duel depends on.</summary>
    private void RefreshLivePreviewsLocked()
    {
        if (!PreviewsRemotes) return;
        foreach (var (place, remote) in _remotes)
        {
            if (remote.IsGone || remote.TakenOver is not null || !_seats.Has(place)) continue;
            var wizard = _seats.At(_seats.Turn(place));
            var seat = _seats.SeatOf(wizard);
            if (seat.Team != 0 || wizard.AsMinion is not null || ReferenceEquals(wizard, _player)) continue;
            if (_plans.ContainsKey(seat)) { _livePreviews.Remove(seat); continue; }       // the engine has formally planned it: DuelView.Plans wins
            // Host-judge (item 12): the pick is a tentative that has not been fed to the engine yet, so read it from there; otherwise (the old
            // direct-fed path, used by tests) read the queued choice as before.
            var cast = HostJudged
                ? (_tentatives.TryGetValue(place, out var t) && t.Kind == ChoiceKind.Cast ? t : null)
                : remote.Said.LastOrDefault(s => s.Choice?.Kind == ChoiceKind.Cast).Choice;
            var card = cast is null ? null : wizard.Cards?.Hand.FirstOrDefault(c => c.Id == cast.CardId);
            if (card is null) { _livePreviews.Remove(seat); continue; }                     // only a resolvable Cast shows; a Pass, or a drawn card we cannot map yet, shows nothing
            _livePreviews[seat] = new PlanView(seat, card.Spell, Array.Empty<Seat>());
        }
    }

    /// <summary>Tells the session what every controller chose.</summary>
    private class Watched(IDuelController inner, DuelSession session) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => SelectAction(duel, actor, null);

        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
        {
            var action = inner.SelectAction(duel, actor, cards);
            session.OnPlanned(actor, action);
            return action;
        }
    }

    /// <summary>A wrapped controller that watches the duel (Hard): the engine tells only controllers that ARE watchers, so the wrapper must be one too
    /// and pass what it sees on. Easy and Medium are not watchers and are wrapped as before.</summary>
    private sealed class WatchedWatcher : Watched, IDuelWatcher
    {
        private readonly IDuelWatcher _watching;
        public WatchedWatcher(IDuelController inner, DuelSession session) : base(inner, session) => _watching = (IDuelWatcher)inner;
        public void Saw(DuelEvent e) => _watching.Saw(e);
    }

    // ---- UI-thread surface ----

    /// <summary>The state after the last step the screen finished.</summary>
    public DuelView View { get { lock (_gate) return _view; } }

    /// <summary>Next step, or null when there is none yet. Never blocks. UI thread only.</summary>
    public DuelStep? TryTake()
    {
        lock (_gate) return _steps.Count > 0 ? _steps.Dequeue() : null;
    }

    /// <summary>The screen has shown this step; the engine may go on.</summary>
    public void Finished(DuelStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        lock (_gate)
        {
            _lastFinished = step;
            _view = step.After;
            // A prompt opens the turn only while that turn is open: the one that opens it, or one shown again while it is (a take-back).
            // A prompt shown again after a take-back that the host's lock overtook is finished when the turn is already over (C5 fix):
            // counting it would leave IsChoosing true with no turn open, and the next pick would wait forever.
            if (step is DuelStep.ChoosePrompt && (ReferenceEquals(step, _openingPrompt) || _awaitingCommand)) _isChoosing = true;
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>True after a <see cref="DuelStep.ChoosePrompt"/> was finished, until an action is accepted.</summary>
    public bool IsChoosing { get { lock (_gate) return _isChoosing; } }

    /// <summary>The prompt that opens the turn being chosen, while the engine waits for the screen to show it.</summary>
    private DuelStep? _openingPrompt;

    /// <summary>Somebody at another computer has to choose, and the duel waits for them. Null when it does not.</summary>
    public Seat? WaitingFor { get { lock (_gate) return _waitingFor; } }

    public CommandResult Discard(int cardId) => Post(new SeatChoice(ChoiceKind.Discard, cardId));
    public CommandResult DrawTreasure() => Post(new SeatChoice(ChoiceKind.DrawTreasure));
    public CommandResult Cast(int cardId, Seat? target) => Post(new SeatChoice(ChoiceKind.Cast, cardId, target is { } t ? _seats.Turn(t) : null));
    /// <summary>A card on the enemies picked for it.</summary>
    public CommandResult CastOn(int cardId, IReadOnlyList<Seat> targets) => Post(new SeatChoice(ChoiceKind.Cast, cardId, Targets: targets.Select(_seats.Turn).ToArray()));
    /// <summary>Puts an enchant of the hand on another card of it. It does not use the turn.</summary>
    public CommandResult Enchant(int enchantId, int onId) => Post(new SeatChoice(ChoiceKind.Enchant, enchantId, OnId: onId));
    /// <summary>Makes one card out of two of the hand, in either order. It does not use the turn.</summary>
    public CommandResult Fuse(int aId, int bId, string? version = null) => Post(new SeatChoice(ChoiceKind.Fuse, aId, OnId: bId, Version: version));
    /// <summary>Chooses the school of the school pips to come. It does not use the turn.</summary>
    public CommandResult ChoosePipSchool(string school)
    {
        int at = Spell.SevenSchools.ToList().IndexOf(school);
        return at < 0 ? CommandResult.No("There are no pips of that school.") : Post(new SeatChoice(ChoiceKind.PipSchool, at));
    }
    public CommandResult Pass() => Post(new SeatChoice(ChoiceKind.Pass));
    /// <summary>Takes back a held pick (multiplayer PvE host-judge, <see cref="CanHoldPick"/>): the person chooses again. A retraction travels to
    /// the host, which refuses it if the side is already locked.</summary>
    public CommandResult TakeBack() => Post(new SeatChoice(ChoiceKind.TakeBack));

    /// <summary>Ends the duel as a loss; works at any moment. The engine emits a fled <see cref="DuelStep.DuelOver"/>.</summary>
    public void Flee()
    {
        if (!Stop(DuelEnding.YouFled)) return;
        if (!IsWatching) lock (_gate) _moves.Add(new ReplayMove(_own, Gone: true, Fled: true));
        _link?.Left();
    }

    /// <summary>The engine thread died: the screen shows a plain message.</summary>
    public Exception? Error { get { lock (_gate) return _error; } }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            Monitor.PulseAll(_gate);
        }
        if (_thread.IsAlive) _thread.Join(TimeSpan.FromSeconds(1));
    }

    /// <summary>Blocks (bounded) until there is a step to take, a command can be posted, or the duel ends.
    /// Internal helper for <see cref="AutoPlayer"/>; the public contract uses <see cref="TryTake"/>.</summary>
    internal void WaitForWork(int milliseconds)
    {
        lock (_gate)
        {
            if (_steps.Count > 0 || _awaitingCommand || _error is not null || Stopped) return;
            Monitor.Wait(_gate, milliseconds);
        }
    }

    // ---- command handshake (UI posts, engine consumes) ----

    private CommandResult Post(SeatChoice cmd)
    {
        lock (_gate)
        {
            // Close the tiny window between the prompt being finished and the engine parking for commands.
            while (_isChoosing && !_awaitingCommand && _error is null && !Stopped)
                Monitor.Wait(_gate);

            if (_error is not null) return CommandResult.No("The duel ended with an error.");
            if (Stopped) return CommandResult.No("The duel is over.");
            if (!_awaitingCommand) return CommandResult.No("It is not your turn.");

            _pendingCommand = cmd;
            _commandDone = false;
            _commandResult = null;
            Monitor.PulseAll(_gate);

            while (!_commandDone && _error is null && !Stopped)
                Monitor.Wait(_gate);

            return _commandResult ?? CommandResult.No("The duel is over.");
        }
    }

    /// <summary>Runs the player's turn on the engine thread: prompt, then command loop. Returns the chosen action.</summary>
    private DuelAction RunPlayerTurn(DuelState duel, Combatant actor, CardSelection cards)
    {
        if (_ownPast is { } before && RunSaid(duel, actor, cards, _own, before, isPast: true) is { } done) return done;
        var opening = WithLog(Finish(actor, (b, a) => new DuelStep.ChoosePrompt { Before = b, After = a }));
        lock (_gate) _openingPrompt = opening;
        EmitBlocking(opening);

        lock (_gate)
        {
            _openingPrompt = null;
            _awaitingCommand = true;
            _livePreviews.Clear();            // item 12a(a): this round's teammate previews are built fresh as their picks arrive
            _lockOwn = null;                  // item 12: a lock is for the round being chosen now
            _heldChoice = null;
            _takenBack = false;
            Monitor.PulseAll(_gate);
            DuelAction? held = null;          // a pick held for confirm/take-back (single-player) or for the host's lock (multiplayer PvE)
            SeatChoice? heldCmd = null;
            bool judged = HostJudged;         // fixed for the turn: the host decides the lock, the pick travels as a tentative
            // Host-judge: a take-back went to the host and it has not answered. Commands wait: if the host had already locked the side, its lock
            // resolves this turn, and anything done here meanwhile (a discard, an enchant...) would land in this turn here but in the next one at
            // the other computers (checked after C5). The host's answer is the lock or TakeBackTaken.
            bool retracting = false;
            void TakeBackFirst() { retracting = true; _takenBack = false; Drop(); _link!.Retract(_round); Reprompt(); }   // flags first: the host's own answer comes back inside Retract
            var ownSeat = _seats.SeatOf(actor);
            void Reprompt() => Emit(WithLog(Finish(actor, (b, a) => new DuelStep.ChoosePrompt { Before = b, After = a })), blocking: false);
            void Drop() { held = null; heldCmd = null; _heldChoice = null; _plans.Remove(ownSeat); }
            while (true)
            {
                while ((_pendingCommand is null || retracting && !_takenBack) && _lockOwn is null && _error is null && !Stopped)
                {
                    // Item 12: the host is the judge. If everybody else is gone (the host closed, so the line is lost and every remote went gone),
                    // no lock can ever come. Commit what is held (or a pass) as our own pick so the engine plans on and reaches the usual
                    // gone-person ending, exactly as it did before the host-judge path existed — otherwise this turn would wait for a lock forever.
                    if (judged && _link is not { LocksCome: true } && _remotes.Values.All(r => r.IsGone))
                    {
                        if (_remotes.IsEmpty)           // alone in a fight others could have joined: it goes on here without a host
                        {
                            (judged, retracting) = (false, false);
                            _lockOwn = heldCmd;
                            continue;
                        }
                        _lockOwn = heldCmd ?? new SeatChoice(ChoiceKind.Pass);
                        break;
                    }
                    RefreshLivePreviewsLocked();     // item 12a(a): show a teammate's pick that arrived while the person here is still choosing
                    Monitor.Wait(_gate);
                }
                RefreshLivePreviewsLocked();
                if (Stopped) throw new DuelAbortedException();
                if (retracting && _takenBack) retracting = false;

                // The host locked our side (multiplayer PvE): its pick is final, whatever we were holding or re-choosing — a take-back that lost
                // the race to the lock changes nothing. Record it (never re-broadcast: the host already has it) and resolve.
                if (_lockOwn is { } locked)
                {
                    _lockOwn = null;
                    bool voided = _pendingCommand is not null;
                    _pendingCommand = null;       // a command (take-back or a fresh pick) that raced the lock is void: the lock is final
                    Drop();
                    var (lr, laction) = ProcessCommand(duel, actor, cards, locked, blocking: false);
                    _moves.Add(new ReplayMove(_own, locked));
                    _awaitingCommand = false;
                    _isChoosing = false;
                    _commandResult = voided ? CommandResult.No("Too late: your side had already picked.") : lr;
                    _commandDone = true;
                    Monitor.PulseAll(_gate);
                    return laction ?? DuelAction.Pass;
                }

                var cmd = _pendingCommand!;
                _pendingCommand = null;

                // Take back a held pick: clear the preview and let the person choose again. Multiplayer PvE also tells the host (a retraction);
                // the host refuses it if the side is already locked, and then the lock arrives above and resolves regardless.
                if (cmd.Kind == ChoiceKind.TakeBack)
                {
                    if (held is not null)
                    {
                        if (judged) TakeBackFirst();
                        else { Drop(); Reprompt(); }
                        _commandResult = CommandResult.Ok;
                    }
                    else _commandResult = CommandResult.No("There is no pick to take back.");
                    _commandDone = true;
                    Monitor.PulseAll(_gate);
                    continue;
                }

                // Host-judge: a command that changes the duel at once (not a pick) on a held pick takes the pick back first and waits for the
                // host's answer, as after a take-back. It stays pending; the lock voids it.
                if (judged && held is not null && cmd.Kind is not (ChoiceKind.Cast or ChoiceKind.Pass))
                {
                    TakeBackFirst();
                    _pendingCommand = cmd;
                    continue;
                }

                // Any other command supersedes a held pick; the old preview is dropped (a fresh terminal pick replaces it below).
                bool dropped = held is not null;
                if (dropped) Drop();

                var (result, action) = ProcessCommand(duel, actor, cards, cmd, blocking: false);
                bool holding = action is not null && CanHoldPick;      // a held pick waits for confirm (single-player) or the lock (multiplayer)
                if (result.Accepted && !holding)
                {
                    _moves.Add(new ReplayMove(_own, cmd));
                    _link?.Chose(cmd);          // a sub-action (enchant/discard/...) still travels at once; only the terminal pick is held
                }
                _commandResult = result;

                if (action is not null)
                {
                    if (holding)
                    {
                        held = action; heldCmd = cmd; _heldChoice = cmd;
                        SetPlan(actor, action);
                        if (judged) _link!.Tentative(_round, cmd);    // travels as a tentative; it also feeds the teammates' live preview
                        Emit(WithLog(Finish(actor, (b, a) => new DuelStep.Planned(ownSeat) { Before = b, After = a })), blocking: false);
                        _commandDone = true;
                        Monitor.PulseAll(_gate);
                        continue;
                    }
                    _awaitingCommand = false;
                    _isChoosing = false;
                    _commandDone = true;
                    Monitor.PulseAll(_gate);
                    return action;
                }

                if (dropped)        // an in-between command cleared the held pick; take the tentative back and show the person choosing again
                {
                    if (judged) TakeBackFirst();
                    else Reprompt();
                }
                _commandDone = true;
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <summary>Runs somebody else's turn on the engine thread: their choices one after the other, waiting for what has not come yet.</summary>
    private DuelAction RunRemoteTurn(DuelState duel, Combatant actor, CardSelection cards, Seat place) => RunSaid(duel, actor, cards, place, _remotes[place], isPast: false)!;

    /// <summary>A turn made of what a person did, one after the other. <paramref name="isPast"/>: the person is here and came back into the duel; null when there is nothing more of their past, so they choose now.</summary>
    private DuelAction? RunSaid(DuelState duel, Combatant actor, CardSelection cards, Seat place, Remote remote, bool isPast)
    {
        while (true)
        {
            Said said;
            lock (_gate)
            {
                if (Stopped) throw new DuelAbortedException();
                // The computer plays for them until the round they are back in, the same on every computer whenever the news came.
                if (remote.TakenOver is not null && !(remote.Said.TryPeek(out var next) && next.BackFrom <= _round)) said = default;
                else
                {
                    while (remote.Said.Count == 0 && !Stopped)
                    {
                        if (isPast) return null;
                        _waitingFor = _seats.Turn(place);
                        Monitor.Wait(_gate);
                    }
                    _waitingFor = null;
                    if (Stopped) throw new DuelAbortedException();
                    said = remote.Said.Dequeue();
                    // Gone and back again before they had to choose anything.
                    if (said.Gone && remote.Said.TryPeek(out var then) && then.BackFrom <= _round) { remote.Said.Dequeue(); continue; }
                }
            }

            if (said.BackFrom is not null) { PersonIsBack(place, remote); continue; }
            if (said.Choice is not { } choice)
            {
                if (remote.TakenOver is null) PersonIsGone(place, remote, said.Fled);
                return remote.TakenOver!.SelectAction(duel, actor, cards);
            }
            var (result, action) = ProcessCommand(duel, actor, cards, choice, blocking: true);
            // It was accepted where it was made. Refused here means the two duels are not the same any more.
            if (!result.Accepted) throw new DuelBrokenOffException(null, DuelEnding.OutOfStep);
            if (action is not null) return action;
        }
    }

    /// <summary>Somebody went away. With nobody left on their side the duel is over; otherwise the computer plays their wizard on.</summary>
    private void PersonIsGone(Seat place, Remote remote, bool fled)
    {
        // Somebody who only watches (or a replay) is nobody on the side it is seen from: when its people are all gone, that side is gone.
        bool sideHasPeople = (place.Team == _own.Team && !IsWatching)
            || _remotes.Any(r => r.Key.Team == place.Team && r.Key != place && (r.Value.TakenOver is null || IsComingBack(r.Value)));
        if (!sideHasPeople)
            throw fled
                ? new DuelBrokenOffException(1 - ViewTeam(place.Team), DuelEnding.OtherSideLeft)
                : new DuelBrokenOffException(null, DuelEnding.ConnectionLost);

        var wizard = _seats.At(_seats.Turn(place));
        remote.TakenOver = DuelSetup.TakeOver(_pack, wizard.OwnSchoolId, _format, Plan.Level);
        EmitBlocking(WithLog(Finish(wizard, (b, a) =>
        {
            var seat = _seats.SeatOf(wizard);
            if (fled) _fleers.Add(a.Wizards.First(w => w.Seat == seat));
            return new DuelStep.PersonLeft(seat) { Before = b, After = a };
        })));
    }

    private bool IsComingBack(Remote gone) { lock (_gate) return gone.Said.Any(s => s.BackFrom is not null); }

    /// <summary>Somebody the computer played for chooses again. They did not flee after all, so the end of the duel is theirs too.</summary>
    private void PersonIsBack(Seat place, Remote remote)
    {
        remote.TakenOver = null;
        var wizard = _seats.At(_seats.Turn(place));
        var seat = _seats.SeatOf(wizard);
        _fleers.RemoveAll(f => f.Seat == seat);
        EmitBlocking(WithLog(Finish(wizard, (b, a) => new DuelStep.PersonBack(seat) { Before = b, After = a })));
    }

    /// <param name="blocking">Whether the steps of a discard or a treasure draw wait until the screen has shown them. Not for the
    /// person here: their screen is waiting for the answer at that moment.</param>
    private (CommandResult Result, DuelAction? Action) ProcessCommand(
        DuelState duel, Combatant actor, CardSelection cards, SeatChoice cmd, bool blocking)
    {
        switch (cmd.Kind)
        {
            case ChoiceKind.Pass:
                return (CommandResult.Ok, DuelAction.Pass);

            case ChoiceKind.Cast:
            {
                var card = cards.Hand.FirstOrDefault(c => c.Id == cmd.CardId);
                if (card is null) return (CommandResult.No("That card is not in your hand."), null);
                if (card.Spell.IsEnchant) return (CommandResult.No("It goes on another card in your hand."), null);
                if (card.OnlyForFusing) return (CommandResult.No("In PvP this card is only for fusing."), null);
                if (!actor.Pips.CanAfford(card.Spell))
                    return (CommandResult.No("Not enough pips for that card."), null);
                if (!actor.CanPay(card.Spell)) return (CommandResult.No("Not enough mana for that card."), null);
                if (card.Spell.OnlySummons && !duel.IsUsable(actor, card.Spell)) return (CommandResult.No("There is no free place for a minion."), null);
                if (card.Spell.PicksSeveral)
                    return Picked(duel, actor, card.Spell.Mode, cmd) is { } picked ? (CommandResult.Ok, DuelAction.CastOn(card, picked))
                        : (CommandResult.No(card.Spell.Mode == TargetMode.SelectedAllies ? "Choose one or more of your own side." : "Choose one or more living enemies."), null);
                if (cmd.Targets is not null) return (CommandResult.No("That card has one target."), null);
                var target = ResolveTarget(duel, actor, card.Spell, cmd.Target, out string? why);
                if (why is not null) return (CommandResult.No(why), null);
                return (CommandResult.Ok, DuelAction.Cast(card, target));
            }

            case ChoiceKind.Discard:
            {
                var card = cards.Hand.FirstOrDefault(c => c.Id == cmd.CardId);
                if (card is null) return (CommandResult.No("That card is not in your hand."), null);
                _inCommand = !blocking;
                var r = cards.Discard(card);
                _inCommand = false;
                return (r == CardRequestResult.Done ? CommandResult.Ok : CommandResult.No(Reason(r)), null);
            }

            case ChoiceKind.Enchant:
            {
                Card? enchant = cards.Hand.FirstOrDefault(c => c.Id == cmd.CardId), on = cards.Hand.FirstOrDefault(c => c.Id == cmd.OnId);
                if (enchant is null || on is null) return (CommandResult.No(Reason(CardRequestResult.NotInHand)), null);
                _inCommand = !blocking;
                var r = cards.Enchant(enchant, on);
                _inCommand = false;
                return (r == CardRequestResult.Done ? CommandResult.Ok : CommandResult.No(Reason(r)), null);
            }

            case ChoiceKind.Fuse:
            {
                Card? a = cards.Hand.FirstOrDefault(c => c.Id == cmd.CardId), b = cards.Hand.FirstOrDefault(c => c.Id == cmd.OnId);
                if (a is null || b is null) return (CommandResult.No(Reason(CardRequestResult.NotInHand)), null);
                _inCommand = !blocking;
                var r = cards.Fuse(a, b, out _, cmd.Version);
                _inCommand = false;
                return (r == CardRequestResult.Done ? CommandResult.Ok : CommandResult.No("These two cards do not go together."), null);
            }

            case ChoiceKind.DrawTreasure:
            {
                _inCommand = !blocking;
                var r = cards.DrawTreasure(out _);
                _inCommand = false;
                return (r == CardRequestResult.Done ? CommandResult.Ok : CommandResult.No(Reason(r)), null);
            }

            case ChoiceKind.PipSchool:
            {
                if (cmd.CardId < 0 || cmd.CardId >= Spell.SevenSchools.Count) return (CommandResult.No("There are no pips of that school."), null);
                string school = Spell.SevenSchools[cmd.CardId];
                cards.ChoosePipSchool(school);
                // Nobody else is told.
                if (_seats.IsPlayer(actor))
                    Emit(WithLog(Finish(actor, (b, a) => new DuelStep.PipSchoolChosen(_seats.SeatOf(actor), school) { Before = b, After = a })), blocking);
                return (CommandResult.Ok, null);
            }

            default:
                return (CommandResult.No("Unknown command."), null);
        }
    }

    /// <summary>The living enemies somebody picked, or those of the own side, or null when one of them is none or stands there twice. The list may come from another computer.</summary>
    private IReadOnlyList<Combatant>? Picked(DuelState duel, Combatant actor, TargetMode mode, SeatChoice cmd)
    {
        var seats = cmd.Targets ?? (cmd.Target is { } one ? new[] { one } : Array.Empty<Seat>());
        if (seats.Count is 0 or > DuelState.Places || seats.Distinct().Count() < seats.Count) return null;
        var there = mode == TargetMode.SelectedAllies ? duel.AlliesOf(actor) : duel.EnemiesOf(actor);
        var picked = new List<Combatant>();
        foreach (var seat in seats)
            if (_seats.TryAt(_seats.Turn(seat), out var t) && there.Contains(t)) picked.Add(t);
            else return null;
        return picked;
    }

    private Combatant? ResolveTarget(DuelState duel, Combatant actor, Spell spell, Seat? target, out string? why)
    {
        why = null;
        switch (spell.Mode)
        {
            case TargetMode.SingleEnemy:
            {
                if (target is not { } seat || !_seats.TryAt(_seats.Turn(seat), out var t) || !duel.EnemiesOf(actor).Contains(t))
                {
                    why = "Choose a living enemy to target.";
                    return null;
                }
                return t;
            }
            case TargetMode.SelfOrAlly:
            {
                if (target is null) return actor;
                if (!_seats.TryAt(_seats.Turn(target.Value), out var t) || !duel.AlliesOf(actor).Contains(t))
                {
                    why = "Choose yourself or an ally.";
                    return null;
                }
                return t;
            }
            case TargetMode.OtherAlly:
            {
                if (target is not { } seat || !_seats.TryAt(_seats.Turn(seat), out var t) || ReferenceEquals(t, actor) || t.IsDefeated || !duel.AlliesOf(actor).Contains(t))
                {
                    why = "Choose a teammate, not yourself.";
                    return null;
                }
                return t;
            }
            case TargetMode.EnemyMinion:
            {
                if (target is not { } seat || !_seats.TryAt(_seats.Turn(seat), out var t) || t.AsMinion is null || !duel.EnemiesOf(actor).Contains(t))
                {
                    why = "Choose a minion of the other side.";
                    return null;
                }
                return t;
            }
            case TargetMode.OwnMinion:
            {
                // Several (a Myth wizard, item 8): the one picked, else the newest.
                if (DuelState.MinionOf(actor) is not { } mine) { why = "You have no minion."; return null; }
                return target is { } seat && _seats.TryAt(_seats.Turn(seat), out var t) ? DuelState.OwnMinion(actor, t) : mine;
            }
            case TargetMode.AllEnemies:
            {
                // Against two teams of four the enemy picked names the team that is hit (boss-4v8.md rule 5). Nobody named: the engine's own choice.
                if (target is not { } seat) return null;
                if (!_seats.TryAt(_seats.Turn(seat), out var t) || !duel.EnemiesOf(actor).Contains(t))
                {
                    why = "Choose an enemy of the team to hit.";
                    return null;
                }
                return t;
            }
            default:
                return null; // Self / AllAllies: the engine expands; no explicit target.
        }
    }

    private static string Reason(CardRequestResult r) => r switch
    {
        CardRequestResult.NotInHand => "That card is not in your hand.",
        CardRequestResult.DrawnThisTurn => "A treasure card cannot be discarded the turn it was drawn.",
        CardRequestResult.HandFull => "Your hand is full.",
        CardRequestResult.SideDeckEmpty => "No treasure cards left.",
        CardRequestResult.DoesNotFit => "It does not fit on that card.",
        CardRequestResult.SelectionEnded => "It is not your turn.",
        _ => "That cannot be done right now.",
    };

    // ---- engine thread ----

    private void EngineLoop()
    {
        try
        {
            _engine.Run(_state, _controllers, maxRounds: MaxRounds, format: _format,
                startingTeam: _startingTeam, onEvent: OnEngineEvent);
        }
        catch (DuelAbortedException)
        {
            if (_stop is { } ending && !_disposed)
                EnqueueDuelOver(ending == DuelEnding.YouFled ? 1 : null, ending);   // fled: your side loses
        }
        catch (DuelBrokenOffException ex)
        {
            EnqueueDuelOver(ex.Winner, ex.Ending);
        }
        catch (Exception ex)
        {
            lock (_gate) { _error = ex; Monitor.PulseAll(_gate); }
        }
    }

    private void OnEngineEvent(DuelEvent ev)
    {
        switch (ev)
        {
            case DuelEvent.DuelStarted ds:
                _startingSide = ViewTeam(ds.StartingTeam);
                _turnOrder = ds.TurnOrder.Select(_seats.SeatOf).ToArray();
                break;
            case DuelEvent.Arrived here:
                _turnOrder = here.TurnOrder.Select(_seats.SeatOf).ToArray();
                break;
            case DuelEvent.MinionCame came:
                _turnOrder = came.TurnOrder.Select(_seats.SeatOf).ToArray();
                break;
            case DuelEvent.MinionLeft left:
                _turnOrder = left.TurnOrder.Select(_seats.SeatOf).ToArray();
                break;
            case DuelEvent.SpellCast { Cheat: null } sc:          // a cheat is out of turn: the boss's plan stays
                _plans.Remove(_seats.SeatOf(sc.Result.Caster));
                break;
            case DuelEvent.Passed p:
                _plans.Remove(_seats.SeatOf(p.Combatant));
                break;
            case DuelEvent.RoundStarted rs:
                _plans.Clear();
                _round = rs.Round;
                _link?.Round(_round, Fingerprint());
                break;
        }

        var step = WithLog(Translate(ev));
        Emit(step, blocking: !_inCommand);
    }

    private void Emit(DuelStep step, bool blocking)
    {
        if (!blocking)
        {
            lock (_gate) { _steps.Enqueue(step); _enqueued++; Monitor.PulseAll(_gate); }
            return;
        }
        EmitBlocking(step);
    }

    private void EmitBlocking(DuelStep step)
    {
        lock (_gate)
        {
            _steps.Enqueue(step);
            _enqueued++;
            Monitor.PulseAll(_gate);
            while (!ReferenceEquals(_lastFinished, step) && _error is null && !Stopped)
                Monitor.Wait(_gate);
            if (Stopped) throw new DuelAbortedException();
        }
    }

    private void EnqueueDuelOver(int? winner, DuelEnding ending)
    {
        lock (_gate)
        {
            var after = Snapshot(null);
            var step = WithLog(new DuelStep.DuelOver(winner, _round, Fled: ending == DuelEnding.YouFled)
            { Before = _lastSnapshot, After = after, Ending = ending, Fleers = _fleers.ToArray() });
            _lastSnapshot = after;
            _steps.Enqueue(step);
            _enqueued++;
            Monitor.PulseAll(_gate);
        }
    }

    // ---- translation: DuelEvent + live state -> DuelStep (with before/after views) ----

    private DuelStep Translate(DuelEvent ev)
    {
        switch (ev)
        {
            case DuelEvent.DuelStarted:
                return Finish(null, (b, a) => new DuelStep.DuelStarted { Before = b, After = a });
            case DuelEvent.RoundStarted rs:
                return Finish(null, (b, a) => new DuelStep.RoundStarted(rs.Round) { Before = b, After = a });
            case DuelEvent.Arrived ar:
                return Finish(ar.Who, (b, a) => new DuelStep.Arrived(_seats.SeatOf(ar.Who)) { Before = b, After = a });
            case DuelEvent.PipGained pg:
                return Finish(pg.Combatant, (b, a) => new DuelStep.PipGained(_seats.SeatOf(pg.Combatant), pg.IsPower) { Before = b, After = a });
            case DuelEvent.PipTurned pt:
                return Finish(pt.Combatant, (b, a) => new DuelStep.PipTurned(_seats.SeatOf(pt.Combatant), pt.School) { Before = b, After = a });
            case DuelEvent.CardsDrawn cd:
            {
                bool player = _seats.IsPlayer(cd.Combatant);
                var ids = player ? (IReadOnlyList<int>)cd.Cards.Select(c => c.Id).ToArray() : null;
                return Finish(cd.Combatant, (b, a) => new DuelStep.CardsDrawn(_seats.SeatOf(cd.Combatant), ids, cd.Cards.Count) { Before = b, After = a });
            }
            case DuelEvent.CardDiscarded cd:
            {
                int? id = _seats.IsPlayer(cd.Combatant) ? cd.Card.Id : null;
                return Finish(cd.Combatant, (b, a) => new DuelStep.CardDiscarded(_seats.SeatOf(cd.Combatant), id) { Before = b, After = a });
            }
            case DuelEvent.CardEnchanted ce:
            {
                bool player = _seats.IsPlayer(ce.Combatant);
                return Finish(ce.Combatant, (b, a) => new DuelStep.CardEnchanted(_seats.SeatOf(ce.Combatant), player ? ce.Enchant.Id : null, player ? ce.On.Id : null) { Before = b, After = a });
            }
            case DuelEvent.CardsFused cf:
            {
                bool player = _seats.IsPlayer(cf.Combatant);
                return Finish(cf.Combatant, (b, a) => new DuelStep.CardsFused(_seats.SeatOf(cf.Combatant),
                    player ? cf.A.Id : null, player ? cf.B.Id : null, player ? cf.Made.Id : null) { Before = b, After = a });
            }
            case DuelEvent.TreasureDrawn td:
            {
                int? id = _seats.IsPlayer(td.Combatant) ? td.Card.Id : null;
                return Finish(td.Combatant, (b, a) => new DuelStep.TreasureDrawn(_seats.SeatOf(td.Combatant), id) { Before = b, After = a });
            }
            case DuelEvent.Reshuffled rs:
                return Finish(rs.Combatant, (b, a) => new DuelStep.Reshuffled(_seats.SeatOf(rs.Combatant)) { Before = b, After = a });
            case DuelEvent.OverTimeTicked ot:
                return Finish(ot.Combatant, (b, a) => new DuelStep.OverTimeTicked(_seats.SeatOf(ot.Combatant), ot.Amount, ot.IsHeal, ot.SchoolId)
                { Before = b, After = a, Source = ot.Source is { } who ? _seats.SeatOf(who) : null });
            case DuelEvent.SpellCast sc:
                return Finish(sc.Result.Caster, (b, a) => BuildCast(sc, b, a));
            case DuelEvent.Passed p:
                return Finish(p.Combatant, (b, a) => new DuelStep.Passed(_seats.SeatOf(p.Combatant), p.Reason) { Before = b, After = a });
            case DuelEvent.StunBlocked sb:
                return Finish(sb.Combatant, (b, a) => new DuelStep.StunBlocked(_seats.SeatOf(sb.Combatant)) { Before = b, After = a });
            case DuelEvent.OutOfCards oc:
                return Finish(oc.Combatant, (b, a) => new DuelStep.OutOfCards(_seats.SeatOf(oc.Combatant)) { Before = b, After = a });
            case DuelEvent.Defeated d:
                return Finish(d.Combatant, (b, a) => new DuelStep.Defeated(_seats.SeatOf(d.Combatant)) { Before = b, After = a });
            case DuelEvent.Revived r:
                return Finish(r.Combatant, (b, a) => new DuelStep.Revived(_seats.SeatOf(r.Combatant)) { Before = b, After = a });
            case DuelEvent.AuraEnded au:
                return Finish(au.Combatant, (b, a) => new DuelStep.AuraEnded(_seats.SeatOf(au.Combatant)) { Before = b, After = a, IsForm = au.IsForm });
            case DuelEvent.ShadowPipGained sp:
                return Finish(sp.Combatant, (b, a) => new DuelStep.ShadowPipGained(_seats.SeatOf(sp.Combatant)) { Before = b, After = a });
            case DuelEvent.PipReturned pr:
                return Finish(pr.Who, (b, a) => new DuelStep.PipReturned(_seats.SeatOf(pr.Who)) { Before = b, After = a });
            case DuelEvent.PactTurned pt:
                return Finish(pt.Caster, (b, a) => new DuelStep.PactTurned(_seats.SeatOf(pt.Caster), _seats.SeatOf(pt.Holder), pt.What, pt.Turn, pt.Level, pt.Damage) { Before = b, After = a });
            case DuelEvent.ShapeEnded se:
                return Finish(se.Combatant, (b, a) => new DuelStep.ShapeEnded(_seats.SeatOf(se.Combatant), se.Was) { Before = b, After = a });
            case DuelEvent.MinionCame mc:
                return Finish(mc.Owner, (b, a) => new DuelStep.MinionCame(_seats.SeatOf(mc.Minion), _seats.SeatOf(mc.Owner)) { Before = b, After = a });
            case DuelEvent.MinionLeft ml:
                return Finish(null, (b, a) => new DuelStep.MinionLeft(_seats.SeatOf(ml.Minion), ml.Reason) { Before = b, After = a });
            case DuelEvent.CheatSaid said:
                return Finish(said.Boss, (b, a) => new DuelStep.BossSays(_seats.SeatOf(said.Boss), said.Words) { Before = b, After = a });
            case DuelEvent.CheatChanged ch:
                return Finish(ch.Boss, (b, a) => new DuelStep.SpellChanged(_seats.SeatOf(ch.Boss), _seats.SeatOf(ch.Caster), ch.Was, ch.Now, ch.ToBoss) { Before = b, After = a });
            case DuelEvent.DuelOver over:
                return Finish(null, (b, a) => new DuelStep.DuelOver(WinnerTeam(over.Outcome.Winner), over.Outcome.Rounds, Fled: false) { Before = b, After = a, Fleers = _fleers.ToArray() });
            default:
                throw new NotSupportedException($"Unhandled duel event: {ev.GetType().Name}");
        }
    }

    private int? WinnerTeam(IReadOnlyList<Combatant>? winner) => winner switch
    {
        null => null,
        _ when ReferenceEquals(winner, _state.TeamA) => ViewTeam(0),
        _ => ViewTeam(1),
    };

    /// <summary>One number for everything that matters in the duel right now, every hand included. FNV-1a over the numbers as text.</summary>
    private ulong Fingerprint()
    {
        ulong hash = 14695981039346656037;
        void Add(string text)
        {
            foreach (char ch in text) { hash ^= ch; hash *= 1099511628211; }
        }
        foreach (var c in _state.TeamA.Concat(_state.TeamB))
        {
            Add($"|{c.SchoolId},{c.Health},{c.Pips.PlainPips},{c.Pips.PowerPips},{string.Join('+', c.Pips.SchoolPips)},{c.PipSchool}");
            Add(FormattableString.Invariant($",{c.StoredPower}"));
            if (c.Mana is { } mana) Add($"&{mana}/{c.MaxMana}");
            if (c.Pips.ShadowPips > 0 || c.ShadowGauge > 0) Add(FormattableString.Invariant($"!{c.Pips.ShadowPips},{c.ShadowGauge}"));
            if (c.Shape is { } shape) Add($"%{shape.Kind.Id},{shape.RoundsLeft}");
            foreach (var e in c.Effects)
            {
                Add(Key(e));
                if (e.Step > 0 || e.DoublePipEvery > 0) Add($"@{e.Step},{e.PipsSeen}");
            }
            if (c.AsMinion is { } m) Add($"^{m.Kind.Id},{c.Place},{m.RanksLeft},{m.CastsLeft},{m.Arriving},{m.BorrowedTurns}");
            foreach (var w in c.Waiting) Add($"~{w.Spell.Id},{w.Spell.Delay},{w.Spell.PipValue}");
            if (c.Cards is { } p)
                Add($"#{p.MainCount},{p.SideCount}:{string.Join(',', p.Hand.Select(h => (h.Enchant is { } on ? $"{h.Id}+{on.Id}" : $"{h.Id}") + (h.Spell.Fusion is null ? "" : h.Spell.Id)))};{string.Join(',', p.DiscardPile.Select(h => h.Id))}");
        }
        if (_state.Global is { } global) Add($"*{global.SpellId},{Key(global.Modifiers)}");
        return hash;
    }

    /// <summary>Attaches the log lines for a step (shared by both screens so the log is produced once).</summary>
    private static DuelStep WithLog(DuelStep step) => step with { Log = LogText.For(step) };

    /// <summary>Builds the before/after snapshots, advances the baseline, and hands them to the step factory.</summary>
    private DuelStep Finish(Combatant? acting, Func<DuelView, DuelView, DuelStep> make)
    {
        var before = _lastSnapshot;
        var after = Snapshot(acting);
        _lastSnapshot = after;
        return make(before, after);
    }

    private DuelStep.Cast BuildCast(DuelEvent.SpellCast sc, DuelView before, DuelView after)
    {
        var hits = new List<CastHit>(sc.Result.Targets.Count);
        foreach (var t in sc.Result.Targets)
        {
            var seat = _seats.SeatOf(t.Target);
            var (gained, lost) = EffectDelta(before, after, seat);
            hits.Add(new CastHit(seat, t.DamageDealt, t.HealingDone, t.Drained, t.WasCrit, t.WasBlocked,
                t.StunWasBlocked, t.WasDefeated, t.WasRevived, gained, lost) { Strikes = t.Strikes });
        }

        return new DuelStep.Cast(_seats.SeatOf(sc.Result.Caster), sc.Result.Spell,
            sc.Card?.IsTreasure ?? false, sc.Result.Outcome, hits, sc.Result.CasterHealing)
        {
            Before = before, After = after, Arrives = sc.Card is null && sc.Result.Spell.Delay != Delay.None && sc.Result.Outcome == CastOutcome.Resolved,
            IsCheat = sc.Cheat is not null, PipCameBack = sc.Result.PipReturned,
            Overheal = sc.Result.Overheal.ToDictionary(o => _seats.SeatOf(o.Key), o => o.Value),
        };
    }

    private static (IReadOnlyList<CombatantEffect> Gained, IReadOnlyList<CombatantEffect> Lost) EffectDelta(
        DuelView before, DuelView after, Seat seat)
    {
        var b = before.Wizards.FirstOrDefault(w => w.Seat == seat)?.Effects ?? Array.Empty<CombatantEffect>();
        var a = after.Wizards.FirstOrDefault(w => w.Seat == seat)?.Effects ?? Array.Empty<CombatantEffect>();
        var gained = Difference(a, b);
        var lost = Difference(b, a);
        return (gained, lost);
    }

    /// <summary>Multiset difference by a structural key (record list equality is by reference, so we key by value).</summary>
    private static IReadOnlyList<CombatantEffect> Difference(IReadOnlyList<CombatantEffect> from, IReadOnlyList<CombatantEffect> remove)
    {
        var counts = new Dictionary<string, int>();
        foreach (var e in remove) counts[Key(e)] = counts.GetValueOrDefault(Key(e)) + 1;
        var result = new List<CombatantEffect>();
        foreach (var e in from)
        {
            var k = Key(e);
            if (counts.GetValueOrDefault(k) > 0) counts[k]--;
            else result.Add(e);
        }
        return result;
    }

    private static string Key(CombatantEffect e) =>   // the same text on every computer, whatever its language
        FormattableString.Invariant($"{e.Kind}|{e.Percent}|{e.Amount}|{e.Remaining}|{string.Join(',', e.Schools)}|{e.SpellId}|{e.FromTreasure}|{e.Stat}|{e.OverTimeOnly}|{e.To}|{e.IsCharm}|{e.AtEnd}|{e.Protected}|{e.Cloaked}|{Key(e.Modifiers)}") + (e.Kind < CombatantEffectKind.Form ? e.Power ? "|p" : "" : $"|{e.What}|{e.ByOther}|{e.Power}");

    private static string Key(IReadOnlyList<Modifier> modifiers) =>
        string.Join(';', modifiers.Select(m => FormattableString.Invariant($"{m.Stat},{m.Percent},{m.School},{m.Incoming}{(m.To is null ? "" : "," + m.To)}")));

    // ---- snapshot ----

    /// <summary>The plan of the place of a wizard; null for a minion.</summary>
    private SeatPlan? SeatPlanOf(Combatant c)
    {
        if (c.AsMinion is not null) return null;
        if (_entering is { } mine && ReferenceEquals(mine.Who, c)) return mine.Join.Wizard;
        var seat = _seats.Turn(_seats.SeatOf(c));          // the plan's place: whoever plays on side B sees the sides turned
        var side = seat.Team == 0 ? _plan.SideA : _plan.SideB;
        return seat.Position >= 0 && seat.Position < side.Count ? side[seat.Position] : null;
    }

    private readonly Dictionary<Combatant, IReadOnlyList<string>> _worn = new();

    /// <summary>The looks of the gear a wizard wears, looked up once: a plan never changes its gear.</summary>
    private IReadOnlyList<string> WornBy(Combatant c)
    {
        if (_worn.TryGetValue(c, out var looks)) return looks;
        return SeatPlanOf(c) is not { Character: null } seat ? Array.Empty<string>() : _worn[c] = DuelSetup.GearOf(_pack, seat.GearIds).Select(g => g.Look).ToArray();
    }

    private DuelView Snapshot(Combatant? acting)
    {
        var wizards = new List<WizardView>(_state.TeamA.Count + _state.TeamB.Count);
        foreach (var c in Standing())
            wizards.Add(new WizardView(
                _seats.SeatOf(c), _seats.NameOf(c), c.SchoolId, _seats.LevelOf(c), c.Health, c.MaxHealth,
                c.Pips.PlainPips, c.Pips.PowerPips, c.Effects.Select(e => Hiding.Seen(e, _seats.SeatOf(c).Team == 0)).ToArray(), c.IsDefeated, _seats.IsPlayer(c))
            {
                Waiting = c.Waiting.Select(w => w.Spell).ToArray(),
                Minion = c.AsMinion is { } m ? new MinionView(m.Kind, _seats.SeatOf(m.Owner), m.RanksLeft, m.CastsLeft, m.FullHealth, m.Arriving, m.BorrowedTurns, m.Owner.Minions.ToList().IndexOf(c)) : null,
                HasMinionPlace = c.AsMinion is null && _state.PlaceFor(c) is not null, MinionWouldReplace = c.AsMinion is null && _state.WouldReplace(c),
                ShadowPips = c.Pips.ShadowPips, Weaknesses = c.Weaknesses, Shape = c.Shape is { } shape ? new ShapeView(shape.Kind, shape.RoundsLeft) : null, OwnSchoolId = c.OwnSchoolId,
                OwnHealth = c.Shape is null ? null : c.OwnHealth,
                Mana = c.Mana, MaxMana = c.MaxMana, Badge = SeatPlanOf(c)?.Badge, Look = SeatPlanOf(c)?.Look, Wearing = WornBy(c),
                Boss = c.AsMinion is null && SeatPlanOf(c)?.Character is { } boss ? BossFights.LookOf(boss) : null,
                Group = _state.GroupOf(c), IsResting = _state.IsResting(c),
                SchoolPips = c.Pips.SchoolPips, StoredPower = _seats.IsPlayer(c) ? c.StoredPower : 0.0, PipSchool = _seats.IsPlayer(c) ? c.PipSchool : null,
                Looks = c.AsMinion is null && SeatPlanOf(c)?.Character is { } who ? _pack.Characters.FirstOrDefault(d => d.Id == who)?.Roguelike?.Looks : null,
            });

        var hand = new List<CardView>();
        var fusions = new List<FusionView>();
        int main = 0, sideCount = 0;
        if (_player.Cards is { } piles && !IsWatching)
        {
            main = piles.MainCount;
            sideCount = piles.SideCount;
            foreach (var card in piles.Hand)
                hand.Add(new CardView(card.Id, Shown(card.Spell), card.IsTreasure, _player.CanPay(card.Spell))
                {
                    TooLittleMana = _player.Pips.CanAfford(card.Spell) && !_player.CanPay(card.Spell),
                    EnchantName = card.Enchant?.Spell.Name, OnlyForFusing = card.OnlyForFusing, IsItem = card.IsItem,
                    FastPierce = _state.FastPvP && card.Spell.HurtsAnybody ? DuelState.FastPierce : 0.0,
                });
            foreach (var card in piles.Hand)
                fusions.AddRange(piles.FusionsOf(card).Select(f => new FusionView(card.Id, f.Partner?.Id, f.Into)));
        }

        Seat? actingSeat = acting is null ? null : _seats.SeatOf(acting);
        // Fast PvP shows its boost on the cards, as an enchant does (user, 2026-12-05 night). Only shown: the engine adds it when cast.
        Spell Shown(Spell spell) => _state.FastPvP ? spell.Boosted(DuelState.FastBoostAt(_round)) : spell;
        return new DuelView(_round, _startingSide, _format, _turnOrder, actingSeat, wizards, hand, main, sideCount)
        {
            Fusions = fusions,
            Plans = _plans.Values.Concat(MinionPlans()).ToArray(),
            Global = _state.Global is { } g ? _pack.Spells.FirstOrDefault(s => s.Id == g.SpellId) : null,
            FastPvP = _state.FastPvP,
            FastBoost = _state.FastPvP ? DuelState.FastBoostAt(_round) : 0.0,
        };
    }

    /// <summary>What the minions that work for the own side have chosen for this round (user, 2026-12-22, playtest: "show what minions are about to cast"). Read off the minions each time, so one
    /// that falls away (stunned, borrowed, starts again) is gone at once.</summary>
    private IEnumerable<PlanView> MinionPlans() =>
        from c in _state.TeamA.Concat(_state.TeamB)
        where c is { IsDefeated: false, AsMinion.Chosen: not null }
        let seat = _seats.SeatOf(c)
        where (c.AsMinion!.BorrowedTurns > 0 ? 1 - seat.Team : seat.Team) == 0
        let chosen = c.AsMinion!.Chosen!.Value
        select new PlanView(seat, chosen.Spell, chosen.Target is { } t ? new[] { _seats.SeatOf(t) } : Array.Empty<Seat>());

    /// <summary>The engine-side controller for a place that a person plays, here or at another computer. Defers to the owning session.</summary>
    private sealed class PersonSeat(Func<DuelSession> session, Seat place) : IDuelController
    {

        public DuelAction SelectAction(DuelState duel, Combatant actor) =>
            SelectAction(duel, actor, null);

        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
        {
            // A person's wizard is always built with a hand, so cards is non-null in practice.
            if (cards is null) throw new InvalidOperationException("A person's wizard must have a card selection.");
            var s = session();
            return place == s._own && !s.IsWatching ? s.RunPlayerTurn(duel, actor, cards) : s.RunRemoteTurn(duel, actor, cards, place);
        }
    }
}
