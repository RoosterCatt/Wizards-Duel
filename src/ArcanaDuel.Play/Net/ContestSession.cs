using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>Which part of a COMPETITIVE run the contest is in (0.8.4.3, E9, W9). Kept apart from <see cref="RoguePhase"/> (the co-op phase) so the two
/// modes never overload one enum; a competitive screen reads this off <see cref="RogueView.Contest"/>. New values only at the END (it is carried in a view).</summary>
public enum ContestPhase
{
    /// <summary>Everybody plays their OWN PvE run locally; some may be waiting at the gate for a PvP round (the live scoreboard shows who has not arrived).</summary>
    Running,
    /// <summary>A PvP round is on: the pairings are set and the 1v1 duels (and the odd one out's computer duel) are being fought.</summary>
    Dueling,
    /// <summary>The PvP duels are done; the boons are being picked (winner↔loser) and the odd one out's is being voted.</summary>
    Awarding,
    /// <summary>Every player's run has ended: the final standings stand.</summary>
    Over,
}

/// <summary>
/// The headless, deterministic coordinator of ONE COMPETITIVE roguelike run (0.8.4.3, E9, W9), under the SETTLED Model A (E9-q13): each player plays their OWN
/// solo-style PvE run LOCALLY (byte-identical to a solo run — the screen drives it with the local run engine) and REPORTS run-LEVEL results up (their score, that they
/// reached a PvP round, and their run save). This class holds the shared state every computer agrees on — the scoreboard, the PvP-round GATE (who has arrived), the
/// authoritative PAIRING, the per-round full-HP-then-restore, the boon AWARD flow and the final STANDINGS — built on the pure rules of <see cref="RunContest"/> and
/// <see cref="Boons"/>; it drives no PvE and knows nothing of screens, networks or threads. BOTH the host and every guest hold one and feed it the SAME travelled facts
/// (the shared seed + roster from <c>RogueStart</c>, each <c>RogueProgress</c>, the <c>RogueBoonPick</c>/<c>RogueBoonVote</c> choices), so every computer reconstructs the
/// same contest — "only choices travel". The HOST is the judge: it keeps a save per player (<see cref="SaveAll"/>, E9-q17), opens each round and relays the pairing.
/// [user 2026-12-21: "they can just spectate"] Two facts keep a player out of the later PvP rounds, and they are kept apart: their run has ENDED (<see cref="HasEnded"/>: fallen, stopped, or every floor
/// cleared; for good) or they are AWAY (<see cref="IsLeft"/>: they left or their line was lost; <see cref="SetLeft"/> can undo it). Nobody waits for either, and their score stays on the board. Only those
/// still playing (<see cref="Playing"/>) are paired. A round that is already on when somebody goes ends as before: the boon picks they owe come from <see cref="RogueLeaver"/> (seeded, so every computer
/// agrees). A boon is NEVER applied inside a PvP round (full health, fair).
/// </summary>
public sealed class ContestSession
{
    /// <summary>The run id (as a duel id is), from <c>RogueStart</c>.</summary>
    public int Run { get; }
    /// <summary>The one shared run seed the host drew (host-authoritative, travelled in <c>RogueStart</c>). Every player's map, every pairing and every boon offer derives from it.</summary>
    public int Seed { get; }

    private readonly ContentPack _pack;
    /// <summary>[F1] The content pack this contest is built on — the host's pool-driven run pack online, or the built-in pack. Exposed so the lobby's <c>RunCards</c> and the run screens read the RUN's pack.</summary>
    public ContentPack Pack => _pack;
    private readonly int _hostId;
    private readonly List<Member> _party = new();

    private RunGate? _gate;                 // the gate of the pending/current PvP round, or null between rounds
    private RunPvPPairing? _pairing;        // set when the round opens (OpenRound), cleared at AfterRound
    private readonly List<RunPvPPairing> _past = new();     // every round opened so far: who has met whom
    private int _round = -1;                // the global PvP round of the current/last gate
    private readonly HashSet<int> _wonPvP = new();      // the players who WON their PvP duel this round (a pair winner, or an odd one out who beat the computer)
    private readonly HashSet<int> _resolved = new();    // the players whose PvP duel this round has a recorded result
    private readonly Dictionary<int, Boon> _awarded = new();     // recipientId -> the boon awarded this round (pending until AfterRound attaches it)
    private readonly Dictionary<int, string> _votes = new();     // the odd one out's boon vote: voterId -> boonId

    /// <summary>The contest phase (Running / Dueling / Awarding / Over).</summary>
    public ContestPhase Phase { get; private set; } = ContestPhase.Running;

    private sealed class Member
    {
        public required int Id { get; init; }
        public required string Person { get; init; }
        public required Run Run { get; set; }
        public string? Badge { get; init; }
        public string? Look { get; init; }          // the plate trim for the school of their run
        public PlayerScore Score { get; set; } = new();
        public Boon? Boon { get; set; }             // the active boon applied in this player's PvE until the next PvP round, or null
        public bool Left { get; set; }              // they are away (left, or their line was lost): says nothing about their run
        public bool Done { get; set; }              // their local run has ended (reported)
        public StepResult? Pay { get; set; }        // [user 2026-12-18] what winning the last PvP round paid (already in Run), until this player's next report: their screen shows its card picks
        public int PreRoundHealth { get; set; }     // the health they arrived at the gate with (restored after the round)
        public int Arrived { get; set; } = -1;      // [task 7.7] the last PvP round they reported to be at: somebody who came back can be there while the round before is still on
    }

    private ContestSession(int run, int seed, ContentPack pack, int hostId)
    {
        Run = run;
        Seed = seed;
        _pack = pack;
        _hostId = hostId;
    }

    /// <summary>
    /// Begins a competitive run. <paramref name="roster"/> is the stable player field (lobby id, seat name, picked school or null for a deterministic pick), 2..8
    /// players (<see cref="RunContest.MinPlayers"/>..<see cref="RunContest.MaxPlayers"/>, E9-q3), in a STABLE order (it never changes — a leaver stays in). Every player's
    /// run is built from the ONE shared seed on <paramref name="floor"/> with what they bought (<paramref name="takes"/>, <see cref="RunBank.Fresh"/>), so everyone walks the SAME map, with the PvP rooms of a competitive run (<see cref="RunContest.WithPvPRooms"/>). Both host and guests call this with the same roster.
    /// </summary>
    /// <param name="cheatsOff">[task 5.5] The host's "Boss cheats" was off: every player's run has <see cref="Run.CheatsOff"/>.</param>
    /// <param name="manaOff">The host's "Mana" was off: <see cref="Run.ManaOff"/>, the rounds against each other too.</param>
    /// <param name="worn">The badge and the plate trims by school of each player (<see cref="LobbyPerson.Badge"/>, <see cref="LobbyPerson.Looks"/>), from the shared lobby: their seats in the fights show them.</param>
    public static ContestSession StartContest(int run, int seed, ContentPack pack, IReadOnlyList<(int Id, string Person, string? School)> roster, int hostId = 0, bool cheatsOff = false,
        int floor = 1, IReadOnlyDictionary<int, RunUpgrades>? takes = null,
        IReadOnlyDictionary<int, (string? Badge, IReadOnlyDictionary<string, string>? Looks)>? worn = null, bool manaOff = false)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(roster);
        if (roster.Count < RunContest.MinPlayers || roster.Count > RunContest.MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(roster), roster.Count, $"A competitive run is {RunContest.MinPlayers} to {RunContest.MaxPlayers} wizards.");

        var session = new ContestSession(run, seed, pack, hostId);
        foreach (var (id, person, school) in roster)
        {
            string sch = DuelSetup.IsMainSchool(school) ? school! : PickSchool(seed, id);
            session._party.Add(new Member { Id = id, Person = person ?? "", Run = RunContest.WithPvPRooms(RunBank.Fresh(seed, sch, floor, pack, cheatsOff, manaOff, takes?.GetValueOrDefault(id))), Badge = worn?.GetValueOrDefault(id).Badge, Look = worn?.GetValueOrDefault(id).Looks?.GetValueOrDefault(sch) });
        }
        return session;
    }

    /// <summary>[F3/G20] Restores each player's run from the travelled saved runs (keyed by lobby id), back in the Running phase at each player's own saved node. The saved runs travelled from the host
    /// (<see cref="NetMessage.RogueStart.Saves"/>) — choice-derived data, never a local file — so every computer reconstructs the identical contest's runs. A player with no saved run keeps their fresh
    /// run. NOTE (banked F-q20): only the RUN is restored, not the accumulated SCORE — the run save does not carry a score, so a resumed contest's scores start fresh; persisting scores is follow-up work.</summary>
    public void RestoreRuns(IReadOnlyDictionary<int, Run> saves)
    {
        ArgumentNullException.ThrowIfNull(saves);
        foreach (var m in _party) if (saves.TryGetValue(m.Id, out var saved)) m.Run = Runs.NextFloor(saved) ?? saved;          // [task 7.2] saved after a floor's boss: on at the next floor
    }

    /// <summary>A deterministic school for a player who picked "random" (null): one of the seven by a <see cref="RunSeeds.For"/> roll keyed on the seed and the player's id
    /// (purpose <c>"contest-school-{id}"</c>), so every computer picks the same school for that player (no clock, no hash order).</summary>
    private static string PickSchool(int seed, int playerId)
    {
        var schools = DuelSetup.Schools;
        int roll = RunSeeds.For(seed, 1, 0, $"contest-school-{playerId}");
        return schools[(int)((uint)roll % (uint)schools.Count)];
    }

    // ---- reading the state ----

    /// <summary>The lobby ids of the players, in roster order (stable for the run — a leaver is still in it; the pairing's no-repeat rule needs the field stable).</summary>
    public IReadOnlyList<int> PartyIds => _party.Select(m => m.Id).ToArray();

    /// <summary>A player's latest known run (their last reported save; the local player keeps it current with <see cref="SetLocalRun"/>). Used to seat their PvP duel and for the host save.</summary>
    public Run RunOf(int playerId) => MemberOf(playerId).Run;

    /// <summary>A player's current score.</summary>
    public PlayerScore ScoreOf(int playerId) => MemberOf(playerId).Score;

    /// <summary>A player's active boon (applies in their PvE until the next PvP round), or null.</summary>
    public Boon? BoonOf(int playerId) => MemberOf(playerId).Boon;

    /// <summary>True when that player is away: they left, or their line was lost.</summary>
    public bool IsLeft(int playerId) => MemberOf(playerId).Left;

    /// <summary>True when that player's own run has ended: they fell, stopped after a floor, cleared the last one, or left the run for good.</summary>
    public bool HasEnded(int playerId) => MemberOf(playerId).Done;

    /// <summary>The players still playing, in roster order: here, and with a run that goes on. The next PvP round is theirs, and only they are waited for.</summary>
    public IReadOnlyList<int> Playing => _party.Where(m => !m.Left && !m.Done).Select(m => m.Id).ToArray();

    /// <summary>The players of the round that is on (none between rounds).</summary>
    private IEnumerable<Member> InRound => _party.Where(m => _pairing is { } p && (p.OddOneOut == m.Id || p.OpponentOf(m.Id) is not null));

    private Member MemberOf(int id) => _party.First(m => m.Id == id);

    /// <summary>The gate of the pending/current PvP round (who is expected and who has arrived), or null between rounds. The screen shows its live scoreboard + who it is still waiting on (E9-q5).</summary>
    public RunGate? Gate => _gate;

    /// <summary>The authoritative pairing of the current PvP round (<see cref="OpenRound"/>), or null when no round is open.</summary>
    public RunPvPPairing? Pairing => _pairing;

    /// <summary>The global PvP round of the current/last gate, or -1 before any.</summary>
    public int Round => _round;

    /// <summary>The snapshot for the player at this computer (<paramref name="myId"/>): their own run, the scoreboard, their active boon, the pairing and the contest phase. Built locally, never sent.</summary>
    public RogueView ViewFor(int myId)
    {
        var me = MemberOf(myId).Run;
        var party = _party.Select(m => new RogueMember(m.Id, m.Person, m.Run.School, m.Run.Level, m.Run.Health,
            RunGear.MaxHealth(m.Run), m.Run.Gold, Down: false, Left: m.Left, RunGear.ManaOf(m.Run, _pack), RunGear.MaxMana(m.Run, _pack)) { Badge = m.Badge }).ToArray();
        return new RogueView(Run, RoguelikeMode.Competitive, me, party,
            Phase == ContestPhase.Dueling ? RoguePhase.Fighting : Phase == ContestPhase.Over ? RoguePhase.Over : RoguePhase.Choosing,
            Cleared: Phase == ContestPhase.Over)
        {
            Mana = RunGear.ManaOf(me, _pack), MaxMana = RunGear.MaxMana(me, _pack),
            Contest = Phase,
            Scores = _party.Select(m => new RogueScore(m.Id, m.Score)).ToArray(),
            MyBoon = MemberOf(myId).Boon,
            PvP = _pairing,
            Waiting = _gate is { } g ? g.Waiting.Intersect(Playing).ToArray() : Array.Empty<int>(),
            Ended = _party.Where(m => m.Done).Select(m => m.Id).ToArray(),
            Round = _round,
            Decisions = DecisionsFor(myId),
            PvPPay = MemberOf(myId).Pay,
        };
    }

    /// <summary>[P5b] What the player owes at this round's award (<see cref="RogueView.Decisions"/>): a pick for the recipient they are the chooser of (<see cref="ChooserFor"/>), and — when there is an
    /// odd one out and they fought in the round — a vote on that player's boon. Empty outside <see cref="ContestPhase.Awarding"/>, for a leaver (the computer decides for them) and for somebody who only watched.</summary>
    private IReadOnlyList<BoonDecision> DecisionsFor(int myId)
    {
        if (Phase != ContestPhase.Awarding || _pairing is not { } pair || MemberOf(myId).Left) return Array.Empty<BoonDecision>();
        var list = new List<BoonDecision>();
        foreach (var m in _party.Where(m => ChooserFor(m.Id) == myId))
            list.Add(new BoonDecision(m.Id, KindFor(m.Id), Voting: false, OffersFor(m.Id), Made: _awarded.ContainsKey(m.Id), _awarded.GetValueOrDefault(m.Id)?.Id));
        if (pair.OddOneOut is { } odd && pair.OpponentOf(myId) is not null)
            list.Add(new BoonDecision(odd, KindFor(odd), Voting: true, OffersFor(odd), Made: _votes.ContainsKey(myId) || _awarded.ContainsKey(odd), _votes.GetValueOrDefault(myId)));
        return list;
    }

    /// <summary>The screen keeps the local player's live PvE run in sync here (competitive: the run is driven by the local run engine, not this coordinator), so the HUD and the
    /// PvP seat read the current run. Local only — it is not a reported fact and does not travel. Does nothing for an unknown player or outside <see cref="ContestPhase.Running"/>.</summary>
    public void SetLocalRun(int playerId, Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (Phase == ContestPhase.Running && _party.FirstOrDefault(m => m.Id == playerId) is { } m && !m.Left) m.Run = run;
    }

    // ---- the gate: a player reaches a PvP round and waits for the rest ----

    /// <summary>
    /// A player reports run-LEVEL progress (Model A, E9-q13): their current <paramref name="score"/> and <paramref name="save"/> (every computer stores them so the scoreboard
    /// and the PvP seat agree), and — when they have reached a PvP round (<paramref name="reachedRound"/> ≥ 0, from <see cref="RunContest.RoundAfter"/>) — that they have ARRIVED
    /// at that round's gate. Early arrivals wait (<see cref="GateReady"/>) until the rest come; a late report for an already-open round is ignored. <paramref name="runOver"/> marks
    /// their local run ended. A player of the round that is on can only end their run while it is on; [task 7.7] somebody who came back in the middle of it goes on with their own run, so theirs counts. A round that is over
    /// (they were away) is passed by: they do not arrive there and nobody waits. Ignored for an unknown player, and once their run has ended.
    /// </summary>
    public void ReportProgress(int playerId, int reachedRound, PlayerScore score, Run save, bool runOver = false)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(save);
        if (_party.FirstOrDefault(m => m.Id == playerId) is not { Done: false } m) return;
        if (Phase != ContestPhase.Running && (Phase == ContestPhase.Over || InRound.Contains(m))) { if (runOver) m.Done = true; return; }
        m.Run = save;
        m.Score = score;
        m.Pay = null;
        if (runOver) { m.Done = true; EndIfNobodyPlays(); return; }
        if (reachedRound <= _round) return;
        m.Arrived = reachedRound;
        m.PreRoundHealth = save.Health;
        if (Phase == ContestPhase.Running) AtTheGate(m);          // else after the round that is on
    }

    /// <summary>The gate of a round: the first arrival opens it (for the stable field); a report for a different round than the open gate is ignored (players share the map, so all reach the same round).</summary>
    private void AtTheGate(Member m)
    {
        if (_gate is null) _gate = RunGate.For(m.Arrived, PartyIds);
        if (_gate.Round == m.Arrived) _gate = _gate.With(m.Id);
    }

    /// <summary>True once everybody still playing (<see cref="Playing"/>) has arrived at the gate, so the host may open the round.</summary>
    public bool GateReady => _gate is { } g && Playing is { Count: > 0 } playing && playing.All(g.Arrived.Contains);

    /// <summary>
    /// HOST ONLY: opens the pending PvP round once <see cref="GateReady"/>. Decides the pairing (<see cref="RunContest.Pair(int, int, IReadOnlyList{int}, IReadOnlyList{RunPvPPairing})"/> of those still playing,
    /// one of them alone against a computer when they are odd), which the host RELAYS and every other computer takes as it is, and enters <see cref="ContestPhase.Dueling"/>. Returns the pairing, or null
    /// when it is not the moment.
    /// </summary>
    public RunPvPPairing? OpenRound()
    {
        if (Phase != ContestPhase.Running || !GateReady || _gate is not { } g) return null;
        Begin(g.Round, RunContest.Pair(Seed, g.Round, Playing, _past));
        return _pairing;
    }

    private void Begin(int round, RunPvPPairing pairing)
    {
        (_round, _pairing) = (round, pairing);
        _past.Add(pairing);
        _wonPvP.Clear();
        _resolved.Clear();
        _awarded.Clear();
        _votes.Clear();
        Phase = ContestPhase.Dueling;
    }

    /// <summary>GUEST: takes the host's relayed pairing for a round as it is and enters <see cref="ContestPhase.Dueling"/>. Does nothing unless the gate is for this round.</summary>
    public void ApplyPairing(int round, RunPvPPairing pairing)
    {
        ArgumentNullException.ThrowIfNull(pairing);
        if (Phase != ContestPhase.Running || _gate is not { Round: var gr } || gr != round) return;
        Begin(round, pairing);
    }

    /// <summary>True when this player is the odd one out of the current round (they fight a computer PvP wizard). False outside a round.</summary>
    public bool IsOddOneOut(int playerId) => _pairing?.OddOneOut == playerId;

    /// <summary>The opponent this player faces in the current round, or null when they are the odd one out (a computer) or are not in a round.</summary>
    public int? OpponentOf(int playerId) => _pairing?.OpponentOf(playerId);

    /// <summary>
    /// Maps a finished PvP duel's VIEW-RELATIVE outcome (as every computer reads it from its OWN seat: <paramref name="iWon"/> = this computer's own side — its own seat, which
    /// <see cref="PvPPlanFor"/> puts on team 0 for the lower-id player and the odd one out, team 1 for the higher-id player — won the duel) to the round's ABSOLUTE result
    /// (winnerId, loserId, odd, oddWon), keyed on the pairing. This is the one place that reconciles the per-computer view with the roster ids, so a pair's two ends — one on
    /// team 0, one on team 1 — build the SAME result from their opposite views. Null when no round is open or <paramref name="myId"/> is not in it.
    /// </summary>
    public (int Winner, int Loser, bool Odd, bool OddWon)? ResultFor(int myId, bool iWon)
    {
        if (_pairing is null) return null;
        if (IsOddOneOut(myId)) return (myId, myId, true, iWon);                 // the odd one out is always on team 0, so iWon IS whether they beat the computer
        if (OpponentOf(myId) is not { } opp) return null;
        int lo = Math.Min(myId, opp), hi = Math.Max(myId, opp);                 // PvPPlanFor seats the lower id on team 0, the higher on team 1
        bool loWon = myId == lo ? iWon : !iWon;                                 // my own-side result, turned into the lower-id (team 0) seat's result
        return (loWon ? lo : hi, loWon ? hi : lo, false, false);
    }

    // ---- seating the PvP duels (full health, no boon — fair) ----

    /// <summary>
    /// The duel plan for the player's PvP duel this round (<see cref="ContestPhase.Dueling"/>): a 1v1 <see cref="DuelFormat.PvPAlternating"/> match at FULL health with NO boon
    /// (PvP rounds are always fair). A normal pairing seats the two human wizards (their run school/deck/gear, their own level — the higher of the two is the plan level); the odd
    /// one out faces one computer PvP wizard (<see cref="OddDuelPlan"/>). Every seed is a NEW purpose (<c>"pvp-duel"</c>/<c>"pvp-computer"</c>), so every computer builds the same
    /// plan. Throws when no round is open or the player is not in it.
    /// </summary>
    public DuelPlan PvPPlanFor(int playerId)
    {
        if (_pairing is not { } pair) throw new InvalidOperationException("No PvP round is open.");
        DuelPlan plan;
        if (pair.OddOneOut == playerId) plan = OddDuelPlan(MemberOf(playerId));
        else if (pair.OpponentOf(playerId) is not { } other) throw new InvalidOperationException("That player is not in this round.");
        else
        {
            var (a, b) = playerId < other ? (playerId, other) : (other, playerId);    // a stable low→high pair order so both seats and the seed are the same on every computer
            plan = PvPDuelPlan(MemberOf(a), MemberOf(b));
        }
        // [F2/V3] Every ONLINE competitive PvP round runs on a turn clock (a competitive player's own LOCAL PvE run keeps no clock — that path never comes through here). The screen's
        // countdown then auto-passes only the LOCAL player's own turn, a travelling choice, exactly as a lobby PvP duel. Stamped here so the pure plan builders stay clock-free.
        return plan with { TurnSeconds = Runs.OnlineTurnSeconds };
    }

    /// <summary>The 1v1 human duel plan: the lower-id player on team 0, the higher on team 1 (a stable order so every computer agrees), each at full health, no boon.</summary>
    private DuelPlan PvPDuelPlan(Member a, Member b)
    {
        int seed = RunSeeds.For(Seed, _round, PairKey(a.Id, b.Id), "pvp-duel");
        int level = Math.Max(a.Run.Level, b.Run.Level);
        var plan = new DuelPlan(DuelFormat.PvPAlternating, seed, new[] { SeatOf(a) }, new[] { SeatOf(b) }) { Level = level, NoMana = a.Run.ManaOff };
        // Deal a ready-made deck to a human with no deck of their own (kept: "no" seat is random-school); the PvP level cap fields the fight's level, as a run PvP fight does.
        return DuelSetup.DealRandomDecks(_pack, plan, Array.Empty<Deck>(), _ => false, level);
    }

    /// <summary>The odd one out's duel plan: the player (team 0) against ONE computer PvP wizard of a seeded school (team 1), at the player's level, full health.</summary>
    private DuelPlan OddDuelPlan(Member a)
    {
        int seed = RunSeeds.For(Seed, _round, a.Id, "pvp-computer");
        int level = a.Run.Level;
        var plan = new DuelPlan(DuelFormat.PvPAlternating, seed, new[] { SeatOf(a) }, new[] { new SeatPlan(null) }) { Level = level, NoMana = a.Run.ManaOff };
        // The computer opponent (team 1 seat 0) gets a random school and deck, capped to the fight's level like any PvP wizard.
        return DuelSetup.DealRandomDecks(_pack, plan, Array.Empty<Deck>(), s => s == new Seat(1, 0), level);
    }

    /// <summary>A player's PvP seat: their run school, name, deck and worn gear, their own level, FULL health and mana (no StartHealth, no StartMana) and NO boon — PvP rounds are fair.</summary>
    private SeatPlan SeatOf(Member m) =>
        new(m.Run.School, m.Person)
        {
            Deck = Runs.DeckForPack(m.Run, _pack),
            Level = m.Run.Level,
            GearIds = RunGear.WornIds(m.Run, _pack),
            ItemCardsOff = RunGear.ItemsOff(m.Run),
            Badge = m.Badge, Look = m.Look,
        };

    /// <summary>A stable key for a 1v1 pair (order-independent), so the duel seed is the same whichever side asks for the plan.</summary>
    private static int PairKey(int a, int b) => a < b ? a * 100003 + b : b * 100003 + a;

    // ---- recording the PvP results, then the boon award ----

    /// <summary>
    /// Records the result of one human 1v1 of the round: <paramref name="winnerId"/> beat the other. The winner gains a PvP win (+3, <see cref="PlayerScore.WonPvP"/>). Sets up the
    /// boon award for the pair — the winner gets a GOOD boon the LOSER picks, the loser gets a BAD boon the WINNER picks (<see cref="PickBoon"/>). Every computer records the same
    /// result from its own finished duel, so no result travels. Does nothing outside a round, for players not paired this round, or for an already-recorded pair.
    /// </summary>
    public void RecordDuel(int winnerId, int loserId)
    {
        if (Phase != ContestPhase.Dueling || _pairing is not { } pair || !pair.Meet(winnerId, loserId)) return;
        if (_resolved.Contains(winnerId) || _resolved.Contains(loserId)) return;
        _resolved.Add(winnerId);
        _resolved.Add(loserId);
        _wonPvP.Add(winnerId);
        MemberOf(winnerId).Score = MemberOf(winnerId).Score.WonPvP();
        MaybeAward();
    }

    /// <summary>
    /// Records the odd one out's computer duel: <paramref name="won"/> is whether they beat the computer. Beating it IS a PvP win (+3, E9-q10). Sets up their boon — a GOOD one if
    /// they won, else a BAD one — chosen by everyone else's VOTE (<see cref="VoteBoon"/>). Does nothing outside a round, when there is no odd one out, or when already recorded.
    /// </summary>
    public void RecordOdd(bool won)
    {
        if (Phase != ContestPhase.Dueling || _pairing?.OddOneOut is not { } odd || _resolved.Contains(odd)) return;
        _resolved.Add(odd);
        if (won) { _wonPvP.Add(odd); MemberOf(odd).Score = MemberOf(odd).Score.WonPvP(); }
        MaybeAward();
    }

    /// <summary>Every duel of the round has a result: enter <see cref="ContestPhase.Awarding"/> (the boons are now picked/voted). Fills an absent CHOOSER's/voter's pick with the seeded
    /// <see cref="RogueLeaver"/> at once, so a round of only-leavers resolves without input. Call-private.</summary>
    private void MaybeAward()
    {
        if (!InRound.All(m => _resolved.Contains(m.Id))) return;
        Phase = ContestPhase.Awarding;
        FillLeaverPicks();
        MaybeFinish();
    }

    /// <summary>The boon offered to a player this round is Good when they WON their duel, else Bad — the winner's reward or the loser's penalty.</summary>
    private BoonKind KindFor(int playerId) => _wonPvP.Contains(playerId) ? BoonKind.Good : BoonKind.Bad;

    /// <summary>The three boons offered to <paramref name="recipientId"/> this round (<see cref="RunContest.OffersFor"/>): Good if they won, Bad if they lost; never the boon they just held;
    /// power-pip boons only from level 10. The chooser (the loser for a winner's Good, the winner for a loser's Bad) picks one; the odd one out's three are voted on. Deterministic.</summary>
    public IReadOnlyList<Boon> OffersFor(int recipientId)
    {
        if (Phase != ContestPhase.Awarding) return Array.Empty<Boon>();
        var m = MemberOf(recipientId);
        return RunContest.OffersFor(Seed, _round, recipientId, m.Run.Level, KindFor(recipientId), m.Boon?.Id);
    }

    /// <summary>The player who PICKS the boon for <paramref name="recipientId"/> this round: the loser picks the winner's Good, the winner picks the loser's Bad. Null for the odd one out
    /// (their boon is voted, <see cref="VoteBoon"/>) or when no round is being awarded.</summary>
    public int? ChooserFor(int recipientId)
    {
        if (Phase != ContestPhase.Awarding || _pairing is not { } pair) return null;
        if (pair.OddOneOut == recipientId) return null;
        return pair.OpponentOf(recipientId);
    }

    /// <summary>
    /// A player picks the boon for the opponent they are the chooser of (<see cref="ChooserFor"/>): a loser picking the winner's Good, or a winner picking the loser's Bad. The pick must be
    /// one of <see cref="OffersFor"/>(recipient). It becomes the recipient's pending boon (attached at <see cref="AfterRound"/>). Ignored when the chooser is not the designated one or the id is not offered.
    /// [F2/V4] A chooser may CHANGE their pick while the round is still being awarded — the LAST pick before the award resolves (every boon of the round settled, <see cref="MaybeFinish"/>) wins, exactly as a
    /// boon vote may be changed until it tallies (<see cref="VoteBoon"/>). The pick travels as a <c>RogueBoonPick</c> and every computer applies the same stream in the same order, so the final tally is deterministic.
    /// </summary>
    public void PickBoon(int chooserId, int recipientId, string boonId)
    {
        if (Phase != ContestPhase.Awarding || ChooserFor(recipientId) != chooserId) return;
        if (OffersFor(recipientId).FirstOrDefault(b => b.Id == boonId) is not { } boon) return;
        _awarded[recipientId] = boon;
        MaybeFinish();
    }

    /// <summary>
    /// A voter's vote for the odd one out's boon (one of <see cref="OffersFor"/>(odd)). Everyone else of the round votes; the most-voted wins, a tie broken by the seed (<see cref="RunContest.ResolveVote"/>),
    /// and with nobody to vote (the odd one out plays alone) the seed picks. Resolves once every present voter has voted. The votes travel as <c>RogueBoonVote</c>; the tally is deterministic, so the result need not travel.
    /// </summary>
    public void VoteBoon(int voterId, string boonId)
    {
        if (Phase != ContestPhase.Awarding || _pairing?.OddOneOut is not { } odd || voterId == odd) return;
        if (InRound.All(m => m.Id != voterId) || _awarded.ContainsKey(odd)) return;
        if (OffersFor(odd).Any(b => b.Id == boonId)) _votes[voterId] = boonId;
        // The odd one out's boon resolves when every present non-odd voter has voted (a leaver's vote is filled below).
        if (InRound.Where(m => !m.Left && m.Id != odd).All(m => _votes.ContainsKey(m.Id)))
            ResolveOddBoon(odd);
    }

    /// <summary>Tallies the odd one out's votes and fixes their boon (seed tie-break). Call-private.</summary>
    private void ResolveOddBoon(int odd)
    {
        if (_awarded.ContainsKey(odd)) return;
        if (RunContest.ResolveVote(OffersFor(odd), _votes, Seed, _round, odd) is { } boon) _awarded[odd] = boon;
        MaybeFinish();
    }

    /// <summary>Fills every ABSENT chooser's/voter's boon pick with the seeded <see cref="RogueLeaver"/> (so the award never stalls on a leaver and every computer agrees). Call-private, at the
    /// start of awarding.</summary>
    private void FillLeaverPicks()
    {
        if (_pairing is not { } pair) return;
        // A leaver who must PICK a boon for their opponent: pick it from the recipient's offers via the seeded leaver choice.
        foreach (var m in InRound.Where(m => m.Left))
            foreach (var recipient in _party.Where(r => ChooserFor(r.Id) == m.Id && !_awarded.ContainsKey(r.Id)))
                _awarded[recipient.Id] = RogueLeaver.BoonPick(OffersFor(recipient.Id), Seed, _round, recipient.Id);
        // A leaver who must VOTE for the odd one out: cast the seeded vote.
        if (pair.OddOneOut is { } odd)
            foreach (var m in InRound.Where(m => m.Left && m.Id != odd))
                _votes[m.Id] = RogueLeaver.BoonPick(OffersFor(odd), Seed, _round, m.Id).Id;
    }

    /// <summary>Every boon of the round is settled (picked or voted): attach them, restore health (<see cref="AfterRound"/>) and go back to <see cref="ContestPhase.Running"/>. Call-private.</summary>
    private void MaybeFinish()
    {
        if (Phase != ContestPhase.Awarding) return;
        // Resolve the odd one out's vote if everyone present has voted but it has not tallied yet (e.g. after a leaver fill).
        if (_pairing?.OddOneOut is { } odd && !_awarded.ContainsKey(odd)
            && InRound.Where(m => !m.Left && m.Id != odd).All(m => _votes.ContainsKey(m.Id)))
            ResolveOddBoon(odd);
        if (!InRound.All(m => _awarded.ContainsKey(m.Id))) return;
        AfterRound();
    }

    /// <summary>
    /// Ends the round: restores each player's health to what they arrived with (the PvP duel was a separate full-health copy and never wounded the run), with the EXPIRING boon's G8 Second Wind
    /// leaving them at FULL health once (<see cref="RunContest.AfterRound"/>); then attaches each player's newly-awarded boon (it applies in their PvE until the next round) and pays the winners (<see cref="RunEvents.PvPRoundWon"/>). Who did not fight in it is not touched. Back to Running.
    /// </summary>
    private void AfterRound()
    {
        foreach (var m in InRound)
        {
            var expiring = m.Boon;                                      // the boon they held through the PvE just finished (the one whose G8 may fire)
            m.Run = RunContest.AfterRound(m.Run with { Health = Math.Clamp(m.PreRoundHealth, 1, RunGear.MaxHealth(m.Run)) }, expiring);
            m.Boon = _awarded.TryGetValue(m.Id, out var won) ? won : null;
            // [user 2026-12-18] A PvP room pays its winner like a normal duel there. Worked out on every computer from the same run, so it does not travel; the cards picked do, with the player's next report.
            // A wizard who left or whose own run has ended is paid nothing.
            m.Pay = _wonPvP.Contains(m.Id) && !m.Left && !m.Done && m.Run.Map.Nodes.FirstOrDefault(n => n.Id == m.Run.At) is { } room && RunContest.IsPvPRoom(m.Run, room)
                ? RunEvents.PvPRoundWon(m.Run, room, _pack, RunPools.Of(_pack)?.LevelUps ?? LevelUps.BuiltIn) : null;
            if (m.Pay is { } pay) m.Run = pay.Run;
        }
        _gate = null;
        _pairing = null;
        Phase = ContestPhase.Running;
        foreach (var m in _party.Where(m => m.Arrived > _round && !m.Done)) AtTheGate(m);
        EndIfNobodyPlays();         // the last ones playing left during the round
    }

    /// <summary>The run of everybody who is here has ended: the final standings. They do not wait for somebody who is away.</summary>
    private void EndIfNobodyPlays()
    {
        if (Phase == ContestPhase.Running && _party.Any(m => !m.Left) && Playing.Count == 0) Phase = ContestPhase.Over;
    }

    // ---- the leaver ----

    /// <summary>Marks a player as away (they left, or their line was lost) or as back. They stay in the roster with their last reported run and score, and out of the PvP rounds that open while they are away
    /// (ours: their run stands still, so they are treated like those whose run ended). It does not END their run.</summary>
    public void SetLeft(int playerId, bool left)
    {
        if (_party.FirstOrDefault(m => m.Id == playerId) is not { } m) return;
        m.Left = left;
        if (!left)
        {
            if (Phase == ContestPhase.Over && !m.Done) Phase = ContestPhase.Running;          // [task 7.7] everybody else's run had ended: theirs goes on, and the standings come once more
            return;
        }
        // [task 7.2] Nobody waits for somebody who left: not for their boon picks, and not for the end of their run when everybody else's has ended.
        if (Phase == ContestPhase.Awarding) { FillLeaverPicks(); MaybeFinish(); }
        else EndIfNobodyPlays();
    }

    // ---- [task 7.7] somebody comes back ----

    /// <summary>All of it as it stands, for the computer of somebody who comes back.</summary>
    internal ContestSoFar SoFar() => new(Phase, _round, _gate, ContestPairs.Of(_pairing), _past.Select(p => ContestPairs.Of(p)!).ToArray(), _wonPvP.ToArray(), _resolved.ToArray(),
        _awarded.ToDictionary(a => a.Key, a => a.Value.Id), _votes,
        _party.Select(m => new ContestPlayer(m.Id, m.Run, m.Score, m.Boon?.Id, m.Left, m.Done, m.Pay, m.PreRoundHealth, m.Arrived)).ToArray());

    /// <summary>The other end of <see cref="SoFar"/>: a contest that was just started becomes that one. Throws when it makes no sense.</summary>
    internal void Take(ContestSoFar now)
    {
        static Boon Known(string id) => Boons.ById(id) ?? throw new ArgumentException("There is no such boon.", nameof(now));
        foreach (var (m, was) in _party.Zip(now.Members))
        {
            m.Run = was.Run ?? throw new ArgumentException("A player without a run.", nameof(now));
            m.Score = was.Score ?? throw new ArgumentException("A player without a score.", nameof(now));
            m.Boon = was.Boon is { } boon ? Known(boon) : null;
            (m.Left, m.Done, m.Pay, m.PreRoundHealth, m.Arrived) = (was.Left, was.Done, was.Pay, was.PreRoundHealth, was.Arrived);
        }
        (Phase, _round, _gate, _pairing) = (now.Phase, now.Round, now.Gate, now.Pairing?.Back());
        _past.AddRange(now.Past.Select(p => p.Back()));
        _wonPvP.UnionWith(now.WonPvP);
        _resolved.UnionWith(now.Resolved);
        foreach (var (id, boon) in now.Awarded) _awarded[id] = Known(boon);
        foreach (var (id, boon) in now.Votes) _votes[id] = boon;
    }

    // ---- standings + the host save ----

    /// <summary>The final standings (<see cref="RunContest.FinalStandings"/>): by total score, ties by PvP score, then a seeded key (E9-q6). Read at the end of the run.</summary>
    public IReadOnlyList<(int Id, PlayerScore Score)> Standings() =>
        RunContest.FinalStandings(_party.Select(m => (m.Id, m.Score)), Seed);

    /// <summary>HOST ONLY: keeps a save per player (<see cref="RunStore.Save"/>, keyed by the player name) so a leaver can be played by the computer and the run resumed (E9-q17). Returns whether every save succeeded.</summary>
    public bool SaveAll(RunStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        bool ok = true;
        foreach (var m in _party) ok &= store.Save(m.Person, m.Run);
        return ok;
    }
}
