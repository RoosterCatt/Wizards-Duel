using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>
/// The headless, deterministic driver of ONE co-operative roguelike run (0.8.4.3, E9, W6): the sequencing subsystem parallel to a duel/tournament session, built on
/// the per-step maths of <see cref="Runs"/>, <see cref="RunEvents"/> and <see cref="RunCoop"/> — it never duplicates node maths. The party shares ONE map and ONE run
/// seed; each player keeps their OWN run (school, deck, gear, gold, level, health, collection). The party VOTES the next node, fights each shared node as a scaled
/// co-op duel, and every player gains a SOLO player's XP and gold. A knocked-out wizard returns after the party wins at low health; the run ends only when the whole
/// party is down (<see cref="RunCoop.PartyDown"/>) or the floor's boss falls.
/// <para>
/// BOTH the host and every guest hold one of these and feed it the SAME travelled choices (the shared seed, the roster, each <c>RogueChoice</c>/<c>RoguePathVote</c>),
/// so every computer reconstructs the SAME run state — "only choices travel". The HOST is the judge: it resolves a path vote (<see cref="RunCoop.ResolvePathVote"/>),
/// seats each fight and reads its outcome, then that result travels so the guests apply the same. A player who left is played by the computer: their run DECISIONS are
/// filled by <see cref="RogueLeaver"/> (seeded, so every computer agrees) and their wizard is computer-played in the fight; the roster stays STABLE (a leaver is never dropped).
/// </para>
/// <para>SCOPE (W6): this worker drives the PATH + SHARED-FIGHT spine (a Duel/PvPDuel/Boss node, a question-mark that rolls a fight, a campfire Rest) with per-player XP/gold,
/// knock-out/return, party-down, the host save and the leaver. The interactive CONTENT of the other node kinds (a bazaar's shopping, a dungeon's three-fight chain, a
/// story's branches, and the reward-OFFER lists) is the documented remaining work (see the W6 report); such a node is walked through as finished so the map stays walkable
/// and the run still reaches the boss. Pure of transport, screens and threads.</para>
/// </summary>
public sealed class RogueSession
{
    /// <summary>The run id (as a duel id is), from <c>RogueStart</c>.</summary>
    public int Run { get; }
    /// <summary>The one shared run seed the host drew (host-authoritative, travelled in <c>RogueStart</c>). Every map/reward/fight derives from it.</summary>
    public int Seed { get; }
    /// <summary>The floor this run is on (co-op starts on floor 1).</summary>
    public int Arc { get; }

    private readonly ContentPack _pack;
    /// <summary>[F1] The content pack this run is built on — the host's pool-driven run pack online, or the built-in pack. Exposed so the lobby's <c>RunCards</c> and the run screens read the RUN's pack.</summary>
    public ContentPack Pack => _pack;
    private readonly int _hostId;
    private readonly List<Member> _party = new();
    private readonly Dictionary<int, int> _pathVotes = new();    // playerId -> node id this fight's vote
    private readonly Dictionary<int, IReadOnlyList<RewardOffer>> _rewards = new();   // playerId -> the offers it may pick after the party won (W7); cleared on the next move
    private MapNode? _fighting;                                  // the node whose fight is on, else null
    private int _dungeonFight = -1;                             // [W8] which of a dungeon's three fights is on (0..2), or -1 when the fight on is not a dungeon's

    // ---- [W8] a non-fight node the party is AT (the readiness gate): each present player interacts locally and signals done, the party moves on when all present are done ----
    private MapNode? _atNode;                                   // the non-fight node the party is at (null when not AtNode)
    private EventKind _atKind;                                  // what it resolved to (a question mark becomes a bazaar/campfire/chest/story)
    private int _storySeed;                                     // the story's seed (when _atKind rolled a story), else 0
    private readonly HashSet<int> _ready = new();              // the players who have finished the current non-fight node
    private readonly Dictionary<int, BazaarState> _shop = new();    // playerId -> its own bazaar shelves + reroll count (at a bazaar)
    private readonly Dictionary<int, ChestResult> _chest = new();   // playerId -> its own chest offer (at a chest)
    private readonly Dictionary<int, StoryResult> _storyGave = new();   // playerId -> its resolved story result (once it chose)
    private readonly Dictionary<int, DungeonReward> _prize = new();     // playerId -> its own dungeon prize (at a cleared dungeon)

    /// <summary>One player's own bazaar session at a bazaar node: the shelves it sees now and how many times it has rerolled (so a buy/reroll reconstructs identically on every computer).</summary>
    private sealed class BazaarState { public required BazaarStock Stock { get; set; } public int Rerolls { get; set; } }

    /// <summary>Choosing a node / picking rewards, in a fight, or over.</summary>
    public RoguePhase Phase { get; private set; } = RoguePhase.Choosing;
    /// <summary>When <see cref="Phase"/> is <see cref="RoguePhase.Over"/>: the floor's boss was beaten (a win) rather than a wipe.</summary>
    public bool Cleared { get; private set; }

    private sealed class Member
    {
        public required int Id { get; init; }
        public required string Person { get; init; }
        public required Run Run { get; set; }
        public bool Left { get; set; }
    }

    private RogueSession(int run, int seed, int arc, ContentPack pack, int hostId)
    {
        Run = run;
        Seed = seed;
        Arc = arc;
        _pack = pack;
        _hostId = hostId;
    }

    /// <summary>
    /// Begins a co-op run. <paramref name="roster"/> is the party (lobby id, the name shown on the seat, and the player's picked school or null for a deterministic pick),
    /// in a STABLE order (it never changes for the run — a leaver stays in). Every player's run is built from the ONE shared seed on floor 1 (<see cref="Runs.New"/>), so
    /// every player walks the SAME map. Both the host and the guests call this with the same roster (read from the shared lobby state), so they build identical parties.
    /// </summary>
    public static RogueSession StartCoop(int run, int seed, ContentPack pack, IReadOnlyList<(int Id, string Person, string? School)> roster, int hostId = 0)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(roster);
        if (roster.Count < RunCoop.MinPlayers || roster.Count > RunCoop.MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(roster), roster.Count, $"A co-op party is {RunCoop.MinPlayers} to {RunCoop.MaxPlayers} wizards.");

        var session = new RogueSession(run, seed, arc: 1, pack, hostId);
        foreach (var (id, person, school) in roster)
        {
            string sch = DuelSetup.IsMainSchool(school) ? school! : PickSchool(seed, id);
            session._party.Add(new Member { Id = id, Person = person ?? "", Run = Runs.New(seed, sch, 1, pack) });
        }
        return session;
    }

    /// <summary>A deterministic school for a player who picked "random" (null): one of the seven, by a <see cref="RunSeeds.For"/> roll keyed on the run seed and the
    /// player's id, so every computer picks the SAME school for that player (no clock, no hash order).</summary>
    private static string PickSchool(int seed, int playerId)
    {
        var schools = DuelSetup.Schools;
        int roll = RunSeeds.For(seed, 1, 0, $"coop-school-{playerId}");
        return schools[(int)((uint)roll % (uint)schools.Count)];
    }

    // ---- reading the state ----

    /// <summary>The lobby ids of the party, in roster order (stable for the run). A leaver is still in it.</summary>
    public IReadOnlyList<int> PartyIds => _party.Select(m => m.Id).ToArray();

    /// <summary>The party member's run, by lobby id (for the host save and tests).</summary>
    public Run RunOf(int playerId) => MemberOf(playerId).Run;

    /// <summary>True when that player is being played by the computer (they left).</summary>
    public bool IsLeft(int playerId) => MemberOf(playerId).Left;

    private Member MemberOf(int id) => _party.First(m => m.Id == id);

    /// <summary>The nodes the party may enter next (<see cref="Runs.NextNodes"/> of the shared run): the first row at the floor start, else where the current node leads.</summary>
    public IReadOnlyList<MapNode> LegalNodes() => Runs.NextNodes(_party[0].Run);

    /// <summary>The node whose fight is on, or null when the party is not fighting.</summary>
    public MapNode? FightingAt => _fighting;

    /// <summary>The snapshot for the player at this computer (<paramref name="myId"/>): their own full run, and the party HUD. Built locally, never sent.</summary>
    public RogueView ViewFor(int myId)
    {
        var me = MemberOf(myId).Run;
        var party = _party.Select(m => new RogueMember(m.Id, m.Person, m.Run.School, m.Run.Level, m.Run.Health,
            RunGear.MaxHealth(m.Run), m.Run.Gold, Down: m.Run.Health <= 0, Left: m.Left)).ToArray();
        return new RogueView(Run, RoguelikeMode.Coop, me, party, Phase, Cleared)
        {
            Rewards = _rewards.TryGetValue(myId, out var offers) ? offers : Array.Empty<RewardOffer>(),
            NodeKind = Phase == RoguePhase.AtNode ? _atKind : null,
            Shop = _shop.TryGetValue(myId, out var shop) ? shop.Stock : null,
            Chest = _chest.TryGetValue(myId, out var chest) ? chest : null,
            Story = Phase == RoguePhase.AtNode && _atKind == EventKind.Mystery && _storySeed != 0 ? Stories.For(_storySeed) : null,
            StorySeed = _storySeed,
            StoryTaken = _storyGave.TryGetValue(myId, out var sr) ? sr : null,
            DungeonPrize = _prize.TryGetValue(myId, out var prize) ? prize : null,
            Done = _ready.ToArray(),
        };
    }

    // ---- the path vote: the party picks the next node, the host breaks a tie ----

    /// <summary>Records one player's vote for the next node (ignored unless it is a legal node and the party is choosing). A player may change their vote until it resolves.</summary>
    public void VotePath(int playerId, int nodeId)
    {
        if (Phase != RoguePhase.Choosing || _party.All(m => m.Id != playerId)) return;
        if (LegalNodes().Any(n => n.Id == nodeId)) _pathVotes[playerId] = nodeId;
    }

    /// <summary>True once every PRESENT (non-left) player has voted, so the host may resolve the path. A party of only-leavers (none present) is also ready (the computer decides for all).</summary>
    public bool PathVoteReady => Phase == RoguePhase.Choosing && _party.Where(m => !m.Left).All(m => _pathVotes.ContainsKey(m.Id));

    /// <summary>
    /// HOST ONLY: resolves the collected votes to the next node (<see cref="RunCoop.ResolvePathVote"/>, host tie-break), filling an absent player's vote with the seeded
    /// <see cref="RogueLeaver.PathPick"/> so the field stays stable. Returns the chosen node id — which TRAVELS to the guests (a <c>RogueChoice</c> of kind
    /// <see cref="RogueChoiceKind.Path"/>), who apply it with <see cref="MoveTo"/>; the host applies it the same way. Returns null when it is not the moment (not choosing).
    /// </summary>
    public int? ResolvePath()
    {
        if (Phase != RoguePhase.Choosing) return null;
        var legal = LegalNodes().Select(n => n.Id).ToArray();
        if (legal.Length == 0) return null;
        var votes = new Dictionary<int, int>();
        foreach (var m in _party)
            votes[m.Id] = m.Left ? RogueLeaver.PathPick(Seed, _party[0].Run.At ?? 0, m.Id, legal)
                                 : _pathVotes.TryGetValue(m.Id, out int v) ? v : RogueLeaver.PathPick(Seed, _party[0].Run.At ?? 0, m.Id, legal);
        return RunCoop.ResolvePathVote(legal, votes, _hostId);
    }

    /// <summary>
    /// Moves the WHOLE party to <paramref name="nodeId"/> (the resolved path; every computer applies the same one). A node that is, or rolls, a fight enters
    /// <see cref="RoguePhase.Fighting"/> — call <see cref="FightPlan"/> to seat it and <see cref="ApplyFightResult"/> when it ends (a Dungeon node runs its three fights
    /// one after the other through the same path). Any other node enters <see cref="RoguePhase.AtNode"/>: the deterministic arrival effect is applied at once (a campfire heals,
    /// a bazaar heals and stocks each player's shelves, a chest gives its XP and offers gear), then each player interacts LOCALLY (a buy, a pick, a story choice — each travels as a
    /// <c>RogueChoice</c>) and signals done (<see cref="LeaveNode"/>); the party moves on only when every PRESENT player is done (the readiness gate), to the next path vote. Clears
    /// the path votes. Does nothing if the party is not choosing or the node is not legal now.
    /// </summary>
    public void MoveTo(int nodeId)
    {
        if (Phase != RoguePhase.Choosing) return;
        if (LegalNodes().FirstOrDefault(n => n.Id == nodeId) is not { } node) return;
        _pathVotes.Clear();
        _rewards.Clear();       // leaving the last node: its reward offers are gone
        ClearNodeState();

        if (LeadsToFight(node))
        {
            _fighting = node;
            _dungeonFight = node.Kind == EventKind.Dungeon ? 0 : -1;    // [W8] a dungeon runs three fights in a row through this fight path
            Phase = RoguePhase.Fighting;
            return;
        }

        EnterNode(node);
    }

    /// <summary>[W8] Enters a non-fight node (<see cref="RoguePhase.AtNode"/>): resolves what a question mark became, applies the deterministic arrival effect to every player's run at
    /// once, and builds each player's own offers. Every offer and effect reuses the SAME solo functions on each player's own run, so a party of one is byte-identical to a solo run.</summary>
    private void EnterNode(MapNode node)
    {
        _atNode = node;
        _ready.Clear();
        // A question mark that is not a fight is either a story or a non-fight event (a bazaar/campfire/chest it became). Resolve it once (one shared seeded roll).
        if (node.Kind == EventKind.Mystery)
        {
            var outcome = Mystery.Roll(_party[0].Run, node);
            _atKind = outcome.Kind == MysteryKind.Story ? EventKind.Mystery : outcome.Event ?? EventKind.Campfire;
            _storySeed = outcome.Kind == MysteryKind.Story ? outcome.StorySeed : 0;
        }
        else { _atKind = node.Kind; _storySeed = 0; }

        foreach (var m in _party)
        {
            switch (_atKind)
            {
                case EventKind.Campfire:
                    m.Run = RunEvents.Rest(m.Run, node).Run;                       // heal now; the node is finished when the party moves on
                    break;
                case EventKind.Bazaar:
                    m.Run = Bazaar.Arrive(m.Run);                                  // arrival heal
                    _shop[m.Id] = new BazaarState { Stock = Bazaar.Stock(m.Run, node, _pack), Rerolls = 0 };
                    break;
                case EventKind.Treasure:
                    _chest[m.Id] = RunEvents.Chest(m.Run, node, _pack);            // the chest's XP is in the step; gear is the pick
                    m.Run = _chest[m.Id].Step.Run;
                    break;
                case EventKind.Mystery:                                            // a story: nothing changes until the player makes their choice
                    break;
            }
        }
        Phase = RoguePhase.AtNode;
    }

    /// <summary>[W8] Forgets the per-node interactive state (offers, readiness) — called when the party leaves a node or starts a new fight.</summary>
    private void ClearNodeState()
    {
        _atNode = null;
        _ready.Clear();
        _shop.Clear();
        _chest.Clear();
        _storyGave.Clear();
        _prize.Clear();
        _storySeed = 0;
    }

    private bool LeadsToFight(MapNode node) => Runs.LeadsToFight(_party[0].Run, node);

    // ---- the shared fight ----

    /// <summary>
    /// The duel plan of the node the party is fighting (<see cref="RoguePhase.Fighting"/>): the whole party on one side against the scaled enemies, via
    /// <see cref="RunCoop.CoopDuel"/> (a Duel/PvPDuel/Boss node) or <see cref="RunCoop.CoopForMystery"/> (a question-mark that rolled a fight). A leaver is still in the party
    /// (their wizard is computer-played). Deterministic — every computer builds the same plan. Throws when the party is not fighting.
    /// </summary>
    public RunDuelPlan FightPlan()
    {
        if (_fighting is not { } node) throw new InvalidOperationException("The party is not fighting.");
        var party = _party.Select(m => new CoopPlayer(m.Run, m.Person)).ToArray();
        RunDuelPlan plan =
            node.Kind == EventKind.Dungeon ? RunCoop.CoopDungeonFight(party, node, _pack, _dungeonFight)   // [W8] the current one of the dungeon's three fights
            : node.Kind == EventKind.Mystery ? RunCoop.CoopForMystery(party, node, _pack, Mystery.Roll(_party[0].Run, node))
            : RunCoop.CoopDuel(party, node, _pack);
        // [F2/V3] Every ONLINE co-op fight runs on a turn clock, so one stalled wizard can not hold the whole party. The pure RunCoop builder leaves TurnSeconds 0 (solo stays
        // byte-identical); this ONLINE session stamps it. The screen's countdown then auto-passes only the LOCAL player's own turn, a travelling choice, exactly as lobby PvP.
        return plan with { Plan = plan.Plan with { TurnSeconds = Runs.OnlineTurnSeconds } };
    }

    /// <summary>[W8] The 1-based number of the dungeon fight on now (1..3), or 0 when the fight on is not a dungeon's — for a screen's "fight N of 3" label.</summary>
    public int DungeonFightNumber => _dungeonFight < 0 ? 0 : _dungeonFight + 1;

    /// <summary>
    /// Applies the outcome of the shared fight (host reads it from its own duel session and it travels so every computer applies the same). <paramref name="partyWon"/> is
    /// whether the party beat the enemies; <paramref name="endHealth"/> is each party member's health at the end of the fight, by lobby id (0 or below = knocked out).
    /// <list type="bullet">
    /// <item>The party LOST (a wipe, <see cref="RunCoop.PartyDown"/>): the run is over (the host deletes the save). Nothing is gained.</item>
    /// <item>The party WON: EVERY player gains a SOLO player's XP and gold and their own reward/level-up offers (<see cref="RunEvents.AfterDuel"/> with the
    /// <see cref="RunCoop.SoloFightXp"/> numbers — never split, never scaled by the extra enemies), whether they survived or were knocked out ([F2/V2] a knocked-out wizard is on the
    /// winning team, so it earns the same as a survivor). A SURVIVING player (end health above 0) keeps their end health; a KNOCKED-OUT player (end health 0 or below) returns at
    /// <see cref="RunCoop.ReturnHealth"/> instead. The node is finished for everyone. If the floor's boss fell the run is over as a WIN (<see cref="Cleared"/>).</item>
    /// </list>
    /// Back to <see cref="RoguePhase.Choosing"/> for the next node (or <see cref="RoguePhase.Over"/>). Does nothing if the party is not fighting.
    /// </summary>
    public void ApplyFightResult(bool partyWon, IReadOnlyDictionary<int, int> endHealth)
    {
        ArgumentNullException.ThrowIfNull(endHealth);
        if (_fighting is not { } node) return;

        if (!partyWon)
        {
            _fighting = null;
            _dungeonFight = -1;
            Phase = RoguePhase.Over;
            Cleared = false;
            return;
        }

        // The SOLO XP numbers of THIS fight: for a dungeon, the specific fight's own enemies (regular/elite/miniboss) and the dungeon's flat event XP, exactly as the solo window
        // pays each dungeon fight; for every other node, the solo Duel plan's. Each surviving player gains these exact numbers (never split, never scaled by the extra wizards).
        (long eventXp, IReadOnlyList<long> enemyXp) = _dungeonFight >= 0
            ? (Runs.EventXp(node), Runs.EnemyXp(_pack, RunEvents.DungeonFights(_party[0].Run, node, _pack)[_dungeonFight].Duel))
            : RunCoop.SoloFightXp(_party[0].Run, node, _pack);
        // AfterDuel reads only Winner/Fled/Counts of the outcome (not the duel views), so the view fields are not needed for the run step.
        var won = new DuelStep.DuelOver(Winner: 0, Rounds: 0, Fled: false) { Before = null!, After = null! };

        _rewards.Clear();
        foreach (var m in _party)
        {
            int end = endHealth.TryGetValue(m.Id, out int h) ? h : m.Run.Health;
            // [F2/V2] A knocked-out wizard (end <= 0) is still on the winning team: it gains the SAME solo XP/gold and reward offers as a survivor (never split, never
            // scaled by the extra enemies), but returns at RunCoop.ReturnHealth instead of its end health. A survivor carries its own end health. Both go through the one
            // solo AfterDuel, so a party of one stays byte-identical to solo and the node is finished on every player's run.
            int carried = end > 0 ? end : RunCoop.ReturnHealth(RunGear.MaxHealth(m.Run));
            var step = RunEvents.AfterDuel(m.Run, node, won, eventXp, enemyXp, carried);
            m.Run = step.Run;
            // A plain fight offers this player its own seeded reward offers (W7); a dungeon fight does not (its reward is the dungeon prize after the last fight), matching solo.
            if (_dungeonFight < 0 && RunRewards.For(node, step, _pack) is { Count: > 0 } offers) _rewards[m.Id] = offers;
        }

        // [W8] A dungeon runs its three fights in a row: after a won fight that is not the last, seat the next one (health carries, a knocked-out wizard has returned low above); after the
        // last, the dungeon's prize is offered per-player at the gated node (reuse RunEvents.DungeonRewards). Every other fight ends the step straight away.
        if (_dungeonFight >= 0 && _dungeonFight < RunCoop.DungeonFightCount - 1)
        {
            _dungeonFight++;
            return;                                             // stay Fighting; the screen seats FightPlan() again
        }
        if (_dungeonFight >= 0)
        {
            _dungeonFight = -1;
            EnterDungeonPrize(node);
            return;
        }

        _fighting = null;
        AfterStep();
    }

    /// <summary>[W8] After a dungeon's three fights are won: each player's own prize (<see cref="RunEvents.DungeonRewards"/> of their own run — the gear picks depend on the player's level) is
    /// offered at the gated node. The node is already finished (each fight's <see cref="RunEvents.AfterDuel"/> marked it). Players take gear/pack picks and leave; the party moves on when all present are done.</summary>
    private void EnterDungeonPrize(MapNode node)
    {
        _fighting = null;
        _atNode = node;
        _atKind = EventKind.Dungeon;
        _storySeed = 0;
        _ready.Clear();
        foreach (var m in _party) _prize[m.Id] = RunEvents.DungeonRewards(m.Run, node, _pack);
        Phase = RoguePhase.AtNode;
    }

    /// <summary>After any finished step: the floor is cleared (the boss fell) ⇒ the run is over as a win; else back to choosing the next node.</summary>
    private void AfterStep()
    {
        if (Runs.IsFloorCleared(_party[0].Run))
        {
            Phase = RoguePhase.Over;
            Cleared = true;
        }
        else Phase = RoguePhase.Choosing;
    }

    // ---- per-player reward/bazaar/chest/story/gear choices that travel, and the readiness gate ----

    /// <summary>[W8] The bazaar-action prefix a <see cref="RogueChoiceKind.Bazaar"/> pick carries: "buy:&lt;spellId&gt;" to buy that spell off the shelves, or "reroll" to reroll them.</summary>
    public const string BazaarBuy = "buy:", BazaarReroll = "reroll";

    /// <summary>[F2/V9] The gear-action prefix a <see cref="RogueChoiceKind.Gear"/> pick carries so the ONE kind covers both the chest/dungeon reward take (a bare gear id → the bag) and the backpack
    /// equip/unequip write-back: "equip:&lt;gearId&gt;" wears a piece from the bag, "unequip:&lt;gearId&gt;" takes a worn piece off into the bag. A bare id (no prefix) stays the reward take, unchanged.</summary>
    public const string GearEquip = "equip:", GearUnequip = "unequip:";

    /// <summary>
    /// Applies a player's own CHOICE that travelled (a <c>RogueChoice</c>): it changes only that one player's run, so each player keeps their own school/deck/gear/gold/collection, and
    /// every computer applies the host-attributed choice identically (host-as-judge, ruling E9-q18/q24). Each kind:
    /// <list type="bullet">
    /// <item><see cref="RogueChoiceKind.Reward"/>: a card pick after a fight or a level-up (<paramref name="picked"/> a card id), OR — at a cleared dungeon's prize — a pack-kind pick (<paramref name="picked"/> a pack kind:
    /// the school spell and the chosen pack's cards join the collection, <see cref="RunEvents.DungeonReward.CardsFor"/>).</item>
    /// <item><see cref="RogueChoiceKind.Chest"/>: a treasure-chest level-up card pick (a card id).</item>
    /// <item><see cref="RogueChoiceKind.Gear"/>: a bare gear id is a reward take from a chest/dungeon prize — it goes to the bag (<see cref="RunGear.Gain"/>, not auto-worn). [F2/V9] A <see cref="GearEquip"/>-prefixed id
    /// wears a bag piece (<see cref="RunGear.Equip"/>) and a <see cref="GearUnequip"/>-prefixed id takes a worn piece off (<see cref="RunGear.Unequip"/>) — the per-player backpack write-back, applied identically on every computer.</item>
    /// <item><see cref="RogueChoiceKind.Bazaar"/>: a bazaar buy (<see cref="BazaarBuy"/> + a spell id) or reroll (<see cref="BazaarReroll"/>) against that player's own shelves.</item>
    /// <item><see cref="RogueChoiceKind.Story"/>: a question-mark story branch (<paramref name="picked"/> the choice index 0..2); the reward lands through <see cref="Stories.Resolve"/>, and a card-reward choice then offers its card as a <see cref="RogueChoiceKind.Reward"/> pick.</item>
    /// <item><see cref="RogueChoiceKind.Leave"/>: the readiness-gate "done" signal — see <see cref="LeaveNode"/>.</item>
    /// </list>
    /// A pick the pack/shelves/state does not know, or for an unknown player, is ignored. Deterministic — reuses the solo functions, so a party of one is byte-identical to solo.
    /// </summary>
    public void PickReward(int playerId, RogueChoiceKind kind, string picked)
    {
        if (_party.FirstOrDefault(m => m.Id == playerId) is not { } m) return;
        ArgumentNullException.ThrowIfNull(picked);
        switch (kind)
        {
            case RogueChoiceKind.Leave:
                LeaveNode(playerId);
                break;

            case RogueChoiceKind.Reward when _prize.TryGetValue(playerId, out var prize) && prize.CardsFor(picked) is { Count: > 0 } packCards:
                // A dungeon prize: the chosen pack kind gives the school spell and that pack's cards (all kept), to the collection.
                m.Run = Runs.GainCards(m.Run, packCards, _pack, Runs.DefaultDestination(false));
                break;

            case RogueChoiceKind.Reward or RogueChoiceKind.Chest when _pack.AnySpell(picked) is { } card:
                // A single card pick (a fight/level-up/story/chest offer): one copy to the collection (Runs.GainCards tries the main deck under the run's limits).
                m.Run = Runs.GainCards(m.Run, new[] { card }, _pack, Runs.DefaultDestination(false));
                break;

            case RogueChoiceKind.Gear:
                ApplyGear(m, picked);
                break;

            case RogueChoiceKind.Bazaar when _shop.TryGetValue(playerId, out var shop):
                ApplyBazaar(m, shop, picked);
                break;

            case RogueChoiceKind.Story when _atNode is { } sn && _atKind == EventKind.Mystery && _storySeed != 0 && !_storyGave.ContainsKey(playerId)
                                              && int.TryParse(picked, System.Globalization.CultureInfo.InvariantCulture, out int choice)
                                              && choice >= 0 && choice < Stories.For(_storySeed).Choices.Count:
                var result = Stories.Resolve(m.Run, sn, _pack, _storySeed, choice);
                m.Run = result.Step.Run;
                _storyGave[playerId] = result;
                // A card-reward story leaves its card to pick next (reuse the win-reward path); the levels it reached offer their picks too.
                if (RunRewards.For(sn, result.Step, _pack) is { Count: > 0 } offers) _rewards[playerId] = offers;
                break;
        }
    }

    /// <summary>[F2/V9] A gear action for one player: a bare id is a reward take to the bag (a chest/dungeon pick, unchanged); an <see cref="GearEquip"/>/<see cref="GearUnequip"/>-prefixed id is a backpack
    /// equip/unequip (<see cref="RunGear.Equip"/>/<see cref="RunGear.Unequip"/>), applied only when the deal succeeds (the piece is in the bag/worn and the wizard may wear it) — otherwise ignored, exactly as a
    /// refused bazaar action is. Pure: RunGear has no randomness, so every computer that applies the same choice reaches the same worn/bag state.</summary>
    private void ApplyGear(Member m, string picked)
    {
        if (picked.StartsWith(GearEquip, StringComparison.Ordinal))
        {
            var deal = RunGear.Equip(m.Run, _pack, picked[GearEquip.Length..]);
            if (deal.Ok) m.Run = deal.Run;
        }
        else if (picked.StartsWith(GearUnequip, StringComparison.Ordinal))
        {
            var deal = RunGear.Unequip(m.Run, _pack, picked[GearUnequip.Length..]);
            if (deal.Ok) m.Run = deal.Run;
        }
        else if (_pack.Gear.Any(g => g.Id == picked))
            m.Run = RunGear.Gain(m.Run, _pack, picked, equip: false);     // a reward gear id (no prefix): to the bag, as before
    }

    /// <summary>[W8] A bazaar action for one player, against their own shelves: a buy takes the spell off the shelf and spends the gold; a reroll spends the gold and restocks (its own
    /// reroll-count seed). Nothing happens when the action is unknown or refused (not on the shelves, not enough gold) — exactly as the solo bazaar refuses it.</summary>
    private void ApplyBazaar(Member m, BazaarState shop, string picked)
    {
        if (_atNode is not { } node) return;
        if (picked == BazaarReroll)
        {
            var deal = Bazaar.Reroll(m.Run, shop.Rerolls);
            if (!deal.Ok) return;
            m.Run = deal.Run;
            shop.Rerolls++;
            shop.Stock = Bazaar.Stock(m.Run, node, _pack, shop.Rerolls);
        }
        else if (picked.StartsWith(BazaarBuy, StringComparison.Ordinal))
        {
            string id = picked[BazaarBuy.Length..];
            if (shop.Stock.Spells.FirstOrDefault(o => o.Spell.Id == id) is not { } offer) return;
            var deal = Bazaar.Buy(m.Run, shop.Stock, offer, _pack);
            if (!deal.Ok) return;
            m.Run = deal.Run;
            if (deal.Stock is { } left) shop.Stock = left;
        }
    }

    /// <summary>[W8] The readiness-gate "done" signal for one player at a non-fight node: they have finished (pressed Leave / made their last pick). Does nothing when the party is not
    /// at a node or the player is not in it. When every PRESENT (non-left) player is done, the party advances — see <see cref="NodeGateReady"/>/<see cref="FinishNode"/>, which the lobby drives.</summary>
    public void LeaveNode(int playerId)
    {
        if (Phase == RoguePhase.AtNode && _party.Any(m => m.Id == playerId)) _ready.Add(playerId);
    }

    /// <summary>[W8] True when the party is at a non-fight node and every PRESENT (non-left) player has finished it (a leaver is auto-done — the computer makes no interactive pick for them),
    /// so the party may move on. A party of only-leavers is ready at once.</summary>
    public bool NodeGateReady => Phase == RoguePhase.AtNode && _party.Where(m => !m.Left).All(m => _ready.Contains(m.Id));

    /// <summary>[W8] Finishes the current non-fight node for the WHOLE party (marks it done on every player's run; a chest/dungeon already is, which is idempotent) and advances to the next
    /// path vote (or the run over if the floor is somehow cleared). Call only when <see cref="NodeGateReady"/>; the lobby calls it host-authoritatively, and every computer reaches it from the
    /// SAME travelled Leave signals, so all advance together. Does nothing when the party is not at a node.</summary>
    public void FinishNode()
    {
        if (_atNode is not { } node || Phase != RoguePhase.AtNode) return;
        foreach (var m in _party) m.Run = RunEvents.Finished(m.Run, node);
        ClearNodeState();
        AfterStep();
    }

    // ---- the leaver ----

    /// <summary>Marks a player as having left (played by the computer from now on) or as back. The roster stays STABLE; a leaver's run DECISIONS come from <see cref="RogueLeaver"/>
    /// and their wizard is computer-played in fights.</summary>
    public void SetLeft(int playerId, bool left)
    {
        if (_party.FirstOrDefault(m => m.Id == playerId) is { } m) m.Left = left;
    }

    /// <summary>TEST SEAM (internal): sets a player's gold, so a bazaar/economy test can prove a per-player buy without walking enough fights to earn the price. Changes nothing a run plays by.</summary>
    internal void GiveGoldForTest(int playerId, int gold)
    {
        if (_party.FirstOrDefault(m => m.Id == playerId) is { } m) m.Run = m.Run with { Gold = m.Run.Gold + gold };
    }

    // ---- the host save ----

    /// <summary>HOST ONLY: saves every party member's run to the one shared store after a finished step (<see cref="RunStore.Save"/>, keyed by the player name). Co-op is ONE
    /// shared run, so the host keeps the save; per-player saves are a competitive concern, not this worker's. Returns whether every save succeeded.</summary>
    public bool SaveAll(RunStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        bool ok = true;
        foreach (var m in _party) ok &= store.Save(m.Person, m.Run);
        return ok;
    }
}
