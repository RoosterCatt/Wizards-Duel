using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>
/// The headless, deterministic driver of ONE co-operative roguelike run (0.8.4.3, E9, W6): the sequencing subsystem parallel to a duel/tournament session, built on
/// the per-step maths of <see cref="Runs"/>, <see cref="RunEvents"/> and <see cref="RunCoop"/> — it never duplicates node maths. The party shares ONE map and ONE run
/// seed; each player keeps their OWN run (school, deck, gear, gold, level, health, collection). The party VOTES the next node, fights each shared node as a scaled
/// co-op duel, and every player gains a SOLO player's XP and gold. A knocked-out wizard returns after the party wins at low health; the run ends only when the whole
/// party is down (<see cref="RunCoop.PartyDown"/>) or the boss of the last floor falls; after the boss of another floor the party goes on together (<see cref="NextFloor"/>).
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
    /// <summary>The floor the party is on (the host picks where it starts; it goes on from there, <see cref="NextFloor"/>).</summary>
    public int Arc => _party[0].Run.Arc;

    private readonly ContentPack _pack;
    /// <summary>[F1] The content pack this run is built on — the host's pool-driven run pack online, or the built-in pack. Exposed so the lobby's <c>RunCards</c> and the run screens read the RUN's pack.</summary>
    public ContentPack Pack => _pack;

    /// <summary>[F3/G18] The host run pack's level-up settings (<see cref="RunPools.Of"/> of the shared run pack), or <see cref="LevelUps.BuiltIn"/> when there is no pool file. The co-op win/story
    /// steps pass this exactly as solo does, so an online run with a custom pool matches solo; the embedded default pool carries no level-ups, so with no file it is byte-identical to today
    /// (null and <see cref="LevelUps.BuiltIn"/> are the same to every reader). Deterministic: every computer reconstructs the run on the SAME shared pack (F1 pool transfer).</summary>
    private LevelUps PoolLevelUps => RunPools.Of(_pack)?.LevelUps ?? LevelUps.BuiltIn;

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
    private readonly HashSet<int> _tookPrizePack = new();               // [F3/G17] players who have already taken their one dungeon-prize pack kind, so a doubled/forged pack pick (same or another kind) adds nothing extra
    private readonly Dictionary<int, HashSet<int>> _tookGear = new();    // [F3/G17] playerId -> the offer groups (chest = 0; a dungeon's list indices) it has already taken a gear piece from, so a doubled/forged take adds nothing extra
    private readonly Dictionary<int, HashSet<int>> _tookReward = new();   // [F3/MF1] playerId -> the reward-OFFER indexes it has already taken a card from. The offer list stays STABLE (never removed/reordered) so the screen's index walk still reaches every offer; a second take of a taken offer is refused.
    private readonly List<(int Player, RogueChoiceKind Kind, string Picked)> _queuedWhileFighting = new();   // [F3/MF2] run-changing choices that were relayed while THIS computer was still in its own copy of the fight; drained in arrival order the instant the fight step leaves Fighting, so every computer applies [fight step, then the choices] in one order.
    private readonly Dictionary<int, List<string>> _took = new();        // [task 7.7] playerId -> what they took of all these (RogueView.Took)
    private readonly HashSet<int> _campfireChosen = new();               // [F3/G9] players who have made their campfire Rest/Strengthen choice (one each)
    /// <summary>[task 7.9] The party is in the middle of a dungeon: nothing of it goes into the save, as in a solo run (who stops here starts the dungeon again).</summary>
    internal bool InsideDungeon { get; private set; }
    private readonly HashSet<int> _fledDungeon = new();                   // [task 7.9] who fled one of the dungeon's fights: no prize and no score for it, as in a solo run
    private readonly Dictionary<int, List<int>> _dungeonLevels = new();   // [F3/G11] playerId -> the levels each reached ACROSS the dungeon's three fights, accumulated so the prize offers one level-up card pick per level (solo carries them to the end). Reset per node (ClearNodeState).

    /// <summary>One player's own bazaar session at a bazaar node: the shelves it sees now, how many times it has rerolled, and whether it has bought this visit's potion (so a buy/reroll reconstructs identically on every computer, and a bought potion does not reappear on reroll).</summary>
    private sealed class BazaarState { public required BazaarStock Stock { get; set; } public int Rerolls { get; set; } public bool PotionBought { get; set; } public bool ManaPotionBought { get; set; } public int StashedBefore { get; init; } }
    private readonly Dictionary<int, string> _said = new();              // [task 7.8] playerId -> the words of their last deal here (RogueView.Said)

    /// <summary>Choosing a node / picking rewards, in a fight, or over.</summary>
    public RoguePhase Phase { get; private set; } = RoguePhase.Choosing;
    /// <summary>When <see cref="Phase"/> is <see cref="RoguePhase.Over"/>: the floor's boss was beaten (a win) rather than a wipe.</summary>
    public bool Cleared { get; private set; }
    /// <summary>[user 2026-12-21] When <see cref="Phase"/> is <see cref="RoguePhase.Over"/>: the whole party fell in a fight, so the run has ended for good. False when the fight was only left or broke off.</summary>
    public bool Fell { get; private set; }

    private sealed class Member
    {
        public required int Id { get; init; }
        public required string Person { get; init; }
        public required Run Run { get; set; }
        public bool Left { get; set; }
        public string? Badge { get; init; }
        public string? Look { get; init; }          // the plate trim for the school of their run
    }

    private RogueSession(int run, int seed, ContentPack pack, int hostId)
    {
        Run = run;
        Seed = seed;
        _pack = pack;
        _hostId = hostId;
    }

    /// <summary>
    /// Begins a co-op run. <paramref name="roster"/> is the party (lobby id, the name shown on the seat, and the player's picked school or null for a deterministic pick),
    /// in a STABLE order (it never changes for the run — a leaver stays in). Every player's run is built from the ONE shared seed on <paramref name="floor"/> with what they bought (<paramref name="takes"/>, <see cref="RunBank.Fresh"/>), so
    /// every player walks the SAME map. Both the host and the guests call this with the same roster (read from the shared lobby state), so they build identical parties.
    /// </summary>
    /// <param name="cheatsOff">[task 5.5] The host's "Boss cheats" was off: every run of the party has <see cref="Run.CheatsOff"/>. The roster's computers all read it from the host's rules.</param>
    /// <param name="manaOff">The same for the host's "Mana" (<see cref="Run.ManaOff"/>).</param>
    /// <param name="worn">The badge and the plate trims by school of each player (<see cref="LobbyPerson.Badge"/>, <see cref="LobbyPerson.Looks"/>), from the shared lobby: their seats in the fights show them.</param>
    public static RogueSession StartCoop(int run, int seed, ContentPack pack, IReadOnlyList<(int Id, string Person, string? School)> roster, int hostId = 0, bool cheatsOff = false,
        int floor = 1, IReadOnlyDictionary<int, RunUpgrades>? takes = null,
        IReadOnlyDictionary<int, (string? Badge, IReadOnlyDictionary<string, string>? Looks)>? worn = null, bool manaOff = false)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(roster);
        if (roster.Count < RunCoop.MinPlayers || roster.Count > RunCoop.MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(roster), roster.Count, $"A co-op party is {RunCoop.MinPlayers} to {RunCoop.MaxPlayers} wizards.");

        var session = new RogueSession(run, seed, pack, hostId);
        foreach (var (id, person, school) in roster)
        {
            string sch = DuelSetup.IsMainSchool(school) ? school! : PickSchool(seed, id);
            var run0 = RunBank.Fresh(seed, sch, floor, pack, cheatsOff, manaOff, takes?.GetValueOrDefault(id));
            session._party.Add(new Member { Id = id, Person = person ?? "", Run = run0, Badge = worn?.GetValueOrDefault(id).Badge, Look = worn?.GetValueOrDefault(id).Looks?.GetValueOrDefault(sch) });
            // [F3/G1] Offer each player the deterministic start pack (RunRewards.StartPackOffer, seeded from the run seed), exactly as solo offers it at the run start. It is a flat pack
            // (IsPack, no kind choice); the party takes it like any reward through the Reward channel (RewardPackAll + destination, G13) before the first path vote. Null = the pack is empty.
            if (RunBank.OpenPacks(run0, pack) is { Count: > 0 } packs) session._rewards[id] = packs;       // [task 7.8] the bought pack first
        }
        return session;
    }

    /// <summary>[F3/G20] Restores each party member's run from the travelled saved runs (keyed by lobby id), returning the party to Choosing at each player's saved node (saves are written only after a
    /// FINISHED step, so there is no mid-fight resume). The saved runs travelled from the host (<see cref="NetMessage.RogueStart.Saves"/>) — choice-derived data, never a local file — so every computer
    /// reconstructs the identical resumed run. Clears the fresh build's start-pack and any other offers (a resumed run already took them). A member with no saved run keeps its fresh run.
    /// [task 7.2] A run saved after a floor's boss goes on at the start of the next floor, as a solo run does.</summary>
    public void RestoreRuns(IReadOnlyDictionary<int, Run> saves)
    {
        ArgumentNullException.ThrowIfNull(saves);
        _rewards.Clear();
        _tookReward.Clear();
        foreach (var m in _party) if (saves.TryGetValue(m.Id, out var saved)) m.Run = saved;
        Cleared = false;
        AfterStep();
        NextFloor();
        foreach (var m in _party) if (m.Run.ToPick is not null) _rewards[m.Id] = RunBank.OpenPacks(m.Run, _pack);       // [task 7.8] bought, and stopped before it was picked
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
            RunGear.MaxHealth(m.Run), m.Run.Gold, Down: m.Run.Health <= 0, Left: m.Left, RunGear.ManaOf(m.Run, _pack), RunGear.MaxMana(m.Run, _pack))).ToArray();
        return new RogueView(Run, RoguelikeMode.Coop, me, party, Phase, Cleared)
        {
            Fell = Fell,
            Mana = RunGear.ManaOf(me, _pack), MaxMana = RunGear.MaxMana(me, _pack),
            Rewards = _rewards.TryGetValue(myId, out var offers) ? offers : Array.Empty<RewardOffer>(),
            Took = _took.TryGetValue(myId, out var things) ? things.ToArray() : Array.Empty<string>(),
            RewardsTaken = _tookReward.TryGetValue(myId, out var took) ? took.Count : 0,
            NodeKind = Phase == RoguePhase.AtNode ? _atKind : null,
            Node = Phase == RoguePhase.AtNode ? _atNode : null,
            Ahead = Phase == RoguePhase.BeforeFight && _fighting is { } ahead
                ? new FightAhead(FightPlan(), ahead, DungeonFightNumber, _dungeonFight < 0 ? Mystery.Roll(_party[0].Run, ahead with { Kind = EventKind.Mystery }) : null) : null,
            Shop = _shop.TryGetValue(myId, out var shop) ? shop.Stock : null,
            Rerolls = _shop.TryGetValue(myId, out var shopR) ? shopR.Rerolls : 0,            // [F3/G5] the reroll count the screen reads instead of guessing
            PotionBought = _shop.TryGetValue(myId, out var shopP) && shopP.PotionBought,     // [F3/G3] true once this visit's potion was bought (the Shop's Potion is then null)
            ManaPotionBought = _shop.TryGetValue(myId, out var shopM) && shopM.ManaPotionBought,
            Chest = _chest.TryGetValue(myId, out var chest) ? chest : null,
            Story = Phase == RoguePhase.AtNode && _atKind == EventKind.Mystery && _storySeed != 0 ? Stories.For(_storySeed) : null,
            StorySeed = _storySeed,
            StoryTaken = _storyGave.TryGetValue(myId, out var sr) ? sr : null,
            DungeonPrize = _prize.TryGetValue(myId, out var prize) ? prize : null,
            Done = _ready.ToArray(),
            StartGear = Phase == RoguePhase.Choosing ? RunBank.OpenGear(me, _pack) : Array.Empty<string>(),
            Said = _said.GetValueOrDefault(myId) ?? "",
            StashedBefore = _shop.TryGetValue(myId, out var shopS) ? shopS.StashedBefore : 0,
            Votes = Phase == RoguePhase.Choosing ? _pathVotes.OrderBy(v => v.Key).ToDictionary(v => v.Key, v => v.Value) : new Dictionary<int, int>(),      // [P1] display only (ResolvePath reads _pathVotes itself)
        };
    }

    // ---- the path vote: the party picks the next node, the host breaks a tie ----

    /// <summary>Records one player's vote for the next node (ignored unless it is a legal node and the party is choosing). A player may change their vote until it resolves.</summary>
    public bool VotePath(int playerId, int nodeId)
    {
        if (Phase != RoguePhase.Choosing || _party.All(m => m.Id != playerId)) return false;
        if (!LegalNodes().Any(n => n.Id == nodeId)) return false;
        _pathVotes[playerId] = nodeId;
        return true;
    }

    /// <summary>[P1] GUEST: notes a vote the host accepted and relayed (<c>RogueVoteSeen</c>), so this computer can show it. The host already checked it, and this computer may still be
    /// finishing its own copy of the fight that came before (the host can be a step ahead), so only the player is checked, not the phase. A guest never resolves a road from these:
    /// the host's resolved node travels, and <see cref="MoveTo"/> clears them.</summary>
    public void NoteSeenVote(int playerId, int nodeId)
    {
        if (_party.Any(m => m.Id == playerId)) _pathVotes[playerId] = nodeId;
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
        _tookReward.Clear();    // [F3/MF1] and the taken-offer bookkeeping that tracks them
        foreach (var m in _party) if (m.Run.ToPick is not null) m.Run = m.Run with { ToPick = null };
        ClearNodeState();

        if (LeadsToFight(node))
        {
            // [bugfix] A "?" (Mystery) node whose roll is an Event-kind fight (Event → Duel or PvPDuel) is fought as THAT event kind, exactly as solo rewrites the node
            // (RunEventPage.Outcome) before RunDuels.Duel. Rewriting _fighting here routes FightPlan to CoopDuel (not CoopForMystery, whose Event arm throws) and makes the
            // after-fight XP/reward path read the event node — so a party of one stays byte-identical to solo. A deterministic re-roll means every computer rewrites the same.
            // Team/Ambush/PvP/Miniboss mysteries keep Kind = Mystery and still go through CoopForMystery.
            _fighting = node.Kind == EventKind.Mystery && Mystery.Roll(_party[0].Run, node) is { Kind: MysteryKind.Event, Event: EventKind.Duel or EventKind.PvPDuel } outcome
                ? node with { Kind = outcome.Event.Value }
                : node;
            _dungeonFight = node.Kind == EventKind.Dungeon ? 0 : -1;    // [W8] a dungeon runs three fights in a row through this fight path
            // [N-duel item 1] A fight of this node starts: count it on EVERY member's run (the plan reads the party's first run, FightPlan below), the same on every computer because every computer
            // applies this same MoveTo. The host saves it right away (Lobby.ApplyRoguePath), so a run resumed after a quit mid-fight meets this node as its next try, with fresh in-duel dice.
            foreach (var m in _party) m.Run = Runs.CountFightTry(m.Run, node);
            Phase = node.Kind is EventKind.Mystery or EventKind.Dungeon ? RoguePhase.BeforeFight : RoguePhase.Fighting;      // [task 7.9] the page that says who waits, as in a solo run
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
                    break;                                                         // [F3/G9] no auto-rest: the player chooses Rest OR Strengthen (a travelling choice), mirroring solo (RunEventPage.ShowCampfire)
                                                                                   // the node is finished for everyone when the party moves on (FinishNode)
                case EventKind.Bazaar:
                    m.Run = Bazaar.Arrive(m.Run);                                  // arrival heal
                    _shop[m.Id] = new BazaarState { Stock = Bazaar.Stock(m.Run, node, _pack), Rerolls = 0, StashedBefore = m.Run.Stashed };
                    break;
                case EventKind.Treasure:
                    // [F3/G10] Pass the pool's level-ups so the chest's XP can level a player up, and OFFER the solo level-up card picks for the levels reached (the gear pick stays the
                    // chest's own, taken via _chest/_tookGear). Only the level-up offers (ForLevel set) are added — the chest's OffersReward flag is the GEAR pick, not a card pick, so the
                    // win-reward offer of RunRewards.For is skipped here.
                    _chest[m.Id] = RunEvents.Chest(m.Run, node, _pack, PoolLevelUps);   // the chest's XP is in the step; gear is the pick
                    m.Run = _chest[m.Id].Step.Run;
                    _tookReward.Remove(m.Id);
                    if (LevelUpOffers(node, _chest[m.Id].Step) is { Count: > 0 } chestOffers) _rewards[m.Id] = chestOffers;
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
        _said.Clear();
        _chest.Clear();
        _storyGave.Clear();
        _prize.Clear();
        _tookPrizePack.Clear();     // [F3/G17] a new node: the dungeon-prize pack may be taken again
        _tookGear.Clear();
        _took.Clear();
        _campfireChosen.Clear();    // [F3/G9] a new node: the campfire choice is open again
        _fledDungeon.Clear();
        _dungeonLevels.Clear();     // [F3/G11] a new node: start accumulating the dungeon's level-ups afresh
        InsideDungeon = false;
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
        var party = _party.Select(m => new CoopPlayer(m.Run, m.Person) { Badge = m.Badge, Look = m.Look }).ToArray();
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
    /// <paramref name="endMana"/> is the mana left of each who spent some (<see cref="WizardView.ManaLeft"/>); who is not in it keeps the run's own. A knocked-out wizard keeps what it had left (ours).
    /// <list type="bullet">
    /// <item>The party LOST (a wipe, <see cref="RunCoop.PartyDown"/>): the run is over (the host deletes the save). Nothing is gained.</item>
    /// <item>The party WON: EVERY player gains a SOLO player's XP and gold and their own reward/level-up offers (<see cref="RunEvents.AfterDuel"/> with the
    /// <see cref="RunCoop.SoloFightXp"/> numbers — never split, never scaled by the extra enemies), whether they survived or were knocked out ([F2/V2] a knocked-out wizard is on the
    /// winning team, so it earns the same as a survivor). A SURVIVING player (end health above 0) keeps their end health; a KNOCKED-OUT player (end health 0 or below) returns at
    /// <see cref="RunCoop.ReturnHealth"/> instead. The node is finished for everyone. If the floor's boss fell the run is over as a WIN (<see cref="Cleared"/>).</item>
    /// </list>
    /// Back to <see cref="RoguePhase.Choosing"/> for the next node (or <see cref="RoguePhase.Over"/>). Does nothing if the party is not fighting.
    /// </summary>
    /// <param name="fell">Of a fight that was not won: the party really lost it (<see cref="Fell"/>); false = it was left or broke off.</param>
    /// <param name="fled">[task 7.9, user 2026-12-21] Who fled it, with their health and mana of that moment: wounds and nothing else, as in a solo run, also when the others won. A fight that was not won and has somebody
    /// here was left by the whole party (all fled, or a draw): the run goes on, and a boss stays on the map. A LOST fight ends the run also for who fled it before.</param>
    public void ApplyFightResult(bool partyWon, IReadOnlyDictionary<int, int> endHealth, IReadOnlyDictionary<int, int>? endMana = null, bool fell = true, IReadOnlyList<int>? fled = null)
    {
        ArgumentNullException.ThrowIfNull(endHealth);
        if (_fighting is not { } node) return;
        StepResult Fled(Member m) => RunEvents.AfterDuel(m.Run, node, new DuelStep.DuelOver(Winner: 1, Rounds: 0, Fled: true) { Before = null!, After = null! }, 0, Array.Empty<long>(),
            endHealth.TryGetValue(m.Id, out int left) ? left : null, manaLeft: endMana is not null && endMana.TryGetValue(m.Id, out int mana) ? mana : null, pack: _pack);

        if (!partyWon && !fell && fled is { Count: > 0 })
        {
            foreach (var m in _party) m.Run = Fled(m).Run;
            _fighting = null;
            _dungeonFight = -1;
            _rewards.Clear();
            _tookReward.Clear();
            ClearNodeState();
            AfterStep();
            DrainQueuedWhileFighting();
            return;
        }
        if (!partyWon)
        {
            _fighting = null;
            _dungeonFight = -1;
            Phase = RoguePhase.Over;
            Cleared = false;
            Fell = fell;
            _queuedWhileFighting.Clear();        // [F3/MF2] the run is over (a wipe): any choice queued mid-fight is moot and dropped identically on every computer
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
        _tookReward.Clear();     // [F3/MF1] the fresh offers below start with nothing taken
        foreach (var m in _party)
        {
            if (fled?.Contains(m.Id) == true)
            {
                m.Run = RunEvents.Finished(Fled(m).Run, node);           // the others beat it, a boss too: it is done for the whole party
                if (_dungeonFight >= 0) _fledDungeon.Add(m.Id);
                continue;
            }
            int end = endHealth.TryGetValue(m.Id, out int h) ? h : m.Run.Health;
            // [F2/V2] A knocked-out wizard (end <= 0) is still on the winning team: it gains the SAME solo XP/gold and reward offers as a survivor (never split, never
            // scaled by the extra enemies), but returns at RunCoop.ReturnHealth instead of its end health. A survivor carries its own end health. Both go through the one
            // solo AfterDuel, so a party of one stays byte-identical to solo and the node is finished on every player's run.
            int carried = end > 0 ? end : RunCoop.ReturnHealth(RunGear.MaxHealth(m.Run));
            var step = RunEvents.AfterDuel(m.Run, node, won, eventXp, enemyXp, carried, boon: null, levelUps: PoolLevelUps,
                manaLeft: endMana is not null && endMana.TryGetValue(m.Id, out int mana) ? mana : null, pack: _pack);
            // [user 2026-12-21] The step scores as in a solo run (a dungeon once, for its last fight), on each player's own run.
            m.Run = _dungeonFight is >= 0 and < RunCoop.DungeonFightCount - 1 || _fledDungeon.Contains(m.Id) ? step.Run : RunBank.Scored(step, node);
            // A plain fight offers this player its own seeded reward offers (W7); a dungeon fight does not offer per-fight (its card reward is the dungeon prize after the last fight), matching solo.
            if (_dungeonFight < 0 && RunRewards.For(node, step, _pack, PoolLevelUps) is { Count: > 0 } offers) _rewards[m.Id] = offers;
            // [F3/G11] A dungeon fight: ACCUMULATE the levels this player reached across the three fights, so the prize can offer one level-up card pick per level (solo carries them to the end).
            else if (_dungeonFight >= 0 && step.LevelsReached.Count > 0)
                (_dungeonLevels.TryGetValue(m.Id, out var lv) ? lv : _dungeonLevels[m.Id] = new List<int>()).AddRange(step.LevelsReached);
        }

        // [W8] A dungeon runs its three fights in a row: after a won fight that is not the last, seat the next one (health carries, a knocked-out wizard has returned low above); after the
        // last, the dungeon's prize is offered per-player at the gated node (reuse RunEvents.DungeonRewards). Every other fight ends the step straight away.
        if (_dungeonFight >= 0 && _dungeonFight < RunCoop.DungeonFightCount - 1)
        {
            _dungeonFight++;
            _ready.Clear();
            InsideDungeon = true;
            Phase = RoguePhase.BeforeFight;                     // [task 7.9] the next fight begins when everybody has passed its page
            DrainQueuedWhileFighting();
            return;
        }
        if (_dungeonFight >= 0)
        {
            _dungeonFight = -1;
            EnterDungeonPrize(node);
            DrainQueuedWhileFighting();          // [F3/MF2] now at the dungeon prize (Phase left Fighting): replay the mid-fight choices in order
            return;
        }

        _fighting = null;
        AfterStep();
        DrainQueuedWhileFighting();              // [F3/MF2] back to Choosing/Over (Phase left Fighting): replay the mid-fight choices in order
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
        foreach (var m in _party)
        {
            if (!_fledDungeon.Contains(m.Id)) _prize[m.Id] = RunEvents.DungeonRewards(m.Run, node, _pack);
            // [F3/G11] Offer the level-up card picks for the levels this player reached across the dungeon's three fights (a synthetic step carrying the accumulated levels; OffersReward false so
            // only the level-up offers are built, not a win-reward). Picked via the Reward channel, as every single-card pick is; the gear/pack prize stays in _prize.
            if (_dungeonLevels.TryGetValue(m.Id, out var levels) && levels.Count > 0
                && LevelUpOffers(node, new StepResult(m.Run, RunOver: false, OffersReward: false) { LevelsReached = levels }) is { Count: > 0 } offers)
            {
                _tookReward.Remove(m.Id);
                _rewards[m.Id] = offers;
            }
        }
        Phase = RoguePhase.AtNode;
    }

    /// <summary>After any finished step: back to choosing the next node; when the floor is cleared (the boss fell), the end of the floor, and after the last floor the run is over as a win.</summary>
    private void AfterStep()
    {
        if (!Runs.IsFloorCleared(_party[0].Run)) { Phase = RoguePhase.Choosing; return; }
        Cleared = Arc >= Arcs.All.Count;
        Phase = Cleared ? RoguePhase.Over : RoguePhase.FloorCleared;
        _ready.Clear();
    }

    /// <summary>[task 7.2] True when the floor is cleared and every PRESENT player pressed "Continue": the party may go on (<see cref="NextFloor"/>). Somebody who left is not waited for.</summary>
    public bool FloorGateReady => Phase == RoguePhase.FloorCleared && _party.Where(m => !m.Left).All(m => _ready.Contains(m.Id));

    /// <summary>[task 7.2] The whole party stands at the start of the next floor (<see cref="Runs.NextFloor"/> of each own run: the same map for all, full health and mana, everything else kept).
    /// Every computer reaches it from the same travelled signals. Does nothing when no floor was just cleared.</summary>
    public void NextFloor()
    {
        if (Phase != RoguePhase.FloorCleared) return;
        foreach (var m in _party)
            if (Runs.NextFloor(m.Run) is { } next) m.Run = next with { FloorsDone = m.Run.FloorsDone.Append(RunRecord.Of(m.Run, cleared: true, default)).ToArray() };
        _rewards.Clear();
        _tookReward.Clear();
        ClearNodeState();
        Phase = RoguePhase.Choosing;
    }

    // ---- per-player reward/bazaar/chest/story/gear choices that travel, and the readiness gate ----

    /// <summary>
    /// The bazaar/backpack-action vocabulary a <see cref="RogueChoiceKind.Bazaar"/> pick carries (all against the local player's OWN run/shelves):
    /// <list type="bullet">
    /// <item>[W8] <c>reroll</c> (<see cref="BazaarReroll"/>): reroll the shelves (spends gold).</item>
    /// <item>[F3/G4] <c>buy:&lt;tab&gt;:&lt;index&gt;</c> (<see cref="BazaarBuy"/>, tab ∈ school/universal/other/flat): buy the EXACT offer at that position of the shelf tab (reference match, so a card on two tabs
    ///   at two prices charges the clicked one). <c>buy:&lt;spellId&gt;</c> still works as a defensive id fallback (first flat match).</item>
    /// <item>[F3/G2] <c>buygear:&lt;gearId&gt;</c> (<see cref="BazaarBuyGear"/>): buy a gear piece off the shelf to the bag.</item>
    /// <item>[F3/G3] <c>buypotion</c> (<see cref="BazaarBuyPotion"/>): buy this visit's health potion (does not restock on reroll). <c>buymana</c> (<see cref="BazaarBuyManaPotion"/>): the mana potion, the same.</item>
    /// <item>[F3/G6, task 7.1] <c>sellspell:&lt;pile&gt;:&lt;spellId&gt;</c> (<see cref="BazaarSellSpell"/>, pile a <see cref="SellTab"/> name: Collection, Treasure or MainDeck) / <c>sellgear:&lt;gearId&gt;</c>
    ///   (<see cref="BazaarSellGear"/>, a piece of the bag) / <c>sellworn:&lt;gearId&gt;</c> (<see cref="BazaarSellWorn"/>, a worn piece) / <c>sellwear:&lt;gearId&gt;</c>
    ///   (<see cref="BazaarSellWear"/>, the same with the Equip tick on: the best piece of the bag takes its place): sold at a bazaar only, as solo sells it.</item>
    /// <item>[F3/G8] <c>combine:&lt;upgradeId&gt;:&lt;dest&gt;</c> (<see cref="BazaarCombine"/>, dest a <see cref="CardDestination"/> name): a free combine, allowed at a bazaar or a campfire.</item>
    /// </list>
    /// A pick the shelves/pack/state does not know, or one refused (too little gold, not on the shelves), changes nothing — exactly as the solo bazaar refuses it.
    /// </summary>
    public const string BazaarBuy = "buy:", BazaarReroll = "reroll", BazaarBuyGear = "buygear:", BazaarBuyPotion = "buypotion", BazaarBuyManaPotion = "buymana",
        BazaarSellSpell = "sellspell:", BazaarSellGear = "sellgear:", BazaarCombine = "combine:", BazaarSellWorn = "sellworn:", BazaarSellWear = "sellwear:";

    /// <summary>[task 7.8] What solo's bazaar has too: <c>weargear:&lt;gearId&gt;</c> buys a piece with the Equip tick on, <c>swapgear:&lt;gearId&gt;</c> buys it, puts it on and sells the piece it replaces
    /// (<see cref="Bazaar.BuyGearReplacing"/>), <c>stash:&lt;gold&gt;</c> puts gold into the stash (<see cref="RunBank.PutIn"/>) and <c>stashback</c> takes back what was put in at this bazaar. A
    /// <see cref="BazaarBuy"/> may end in <c>:&lt;dest&gt;</c>, where the card goes.</summary>
    public const string BazaarWearGear = "weargear:", BazaarSwapGear = "swapgear:", BazaarStash = "stash:", BazaarStashBack = "stashback";

    /// <summary>[F3/G9] Campfire Rest/Strengthen actions, carried (like <see cref="BazaarReroll"/>) on the per-player <see cref="RogueChoiceKind.Bazaar"/> action channel — no NetMessage schema change.
    /// The player chooses one at a campfire (mirroring solo's <c>RunEventPage.ShowCampfire</c>): <see cref="CampfireRest"/> heals, <see cref="CampfireStrengthen"/> gains two elites' XP (its
    /// level-ups offer their card picks). Gated to a campfire node, one choice per player; the chosen effect reconstructs identically on every computer.</summary>
    public const string CampfireRest = "rest", CampfireStrengthen = "strengthen";

    /// <summary>[F2/V9] The gear-action prefix a <see cref="RogueChoiceKind.Gear"/> pick carries so the ONE kind covers the chest/dungeon reward take (a bare gear id → the bag), the backpack
    /// equip/unequip write-back ("equip:&lt;gearId&gt;" wears a bag piece, "unequip:&lt;gearId&gt;" takes a worn piece off into the bag), and [F3/G19] "takeon:&lt;gearId&gt;" which takes an OFFERED
    /// reward piece AND equips it in one travelling choice (solo's equip-on-take tick). A bare id (no prefix) stays the reward take, unchanged.</summary>
    public const string GearEquip = "equip:", GearUnequip = "unequip:", GearTakeEquip = "takeon:";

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
        // [F3/MF2] Each computer ends its OWN copy of the shared fight independently (ApplyFightResult is local, not relayed), but a per-player choice is relayed by the host only AFTER the
        // host's fight step. A lagging computer can still be in its Fighting phase when that relay arrives: applying it now would diverge (a card/gear-take finds no offers yet and is dropped;
        // an equip changes the MaxHealth the KO return-health reads). Queue any run-changing choice and replay it, in arrival order, the instant this computer's fight step leaves Fighting —
        // so every computer applies [fight step, then the choices] in the one order the host relayed. A Path is harmless during a fight and passes through.
        // [task 7.2] A Leave waits too: at a dungeon's prize a quick friend's "done" can come while this computer still shows the last fight, and this computer would then wait for them for ever.
        if (Phase == RoguePhase.Fighting && kind is not RogueChoiceKind.Path)
        {
            _queuedWhileFighting.Add((playerId, kind, picked));
            return;
        }
        switch (kind)
        {
            case RogueChoiceKind.Leave:
                LeaveNode(playerId);
                break;

            case RogueChoiceKind.NextFloor when Phase == RoguePhase.FloorCleared:
                _ready.Add(playerId);
                break;

            case RogueChoiceKind.Reward or RogueChoiceKind.Chest:
                ApplyRewardPick(m, playerId, kind, picked);
                break;

            case RogueChoiceKind.Gear:
                ApplyGear(m, playerId, picked);
                break;

            case RogueChoiceKind.Bazaar:
                ApplyBazaar(m, playerId, picked);
                break;

            case RogueChoiceKind.Deck when DecodeDeck(picked) is { } deck && DeckFitsRun(m.Run, deck):
                // [F3/G7] A deck edit travels as the chosen deck serialized to JSON in the pick string; a legal edit (the run's school, within the run's gear-driven limits) is applied, an
                // illegal or garbage payload changes nothing (ignored, like a refused bazaar action). No roll — a deck edit is deterministic from the choice alone.
                m.Run = Runs.WithDeck(m.Run, deck);          // the old cards go to the collection, as in a solo run
                break;

            case RogueChoiceKind.ItemCards:
                var known = RunGear.ItemCardSources(m.Run, _pack).Select(s => RunGear.ItemKey(s.Piece.Id, s.Spell.Id)).ToHashSet();
                m.Run = m.Run with { ItemCardsOff = picked.Split('\n').Where(known.Remove).ToArray() };
                break;

            case RogueChoiceKind.SeenCards:
                m.Run = Runs.ClearNewCards(m.Run);
                break;

            case RogueChoiceKind.Story when _atNode is { } sn && _atKind == EventKind.Mystery && _storySeed != 0 && !_storyGave.ContainsKey(playerId)
                                              && int.TryParse(picked, System.Globalization.CultureInfo.InvariantCulture, out int choice)
                                              && choice >= 0 && choice < Stories.For(_storySeed).Choices.Count:
                ApplyStoryChoice(m, playerId, sn, choice);
                break;
        }
    }

    /// <summary>[F3/G1] The reserved pick id that takes a FLAT reward pack (the start pack): a sentinel that no card id or pack kind can equal (ids never begin with '*'). The travelling pick is
    /// <c>*pack:&lt;dest&gt;</c> (a <see cref="CardDestination"/> name), decoded by <see cref="SplitDest"/>. A kind-choice pack (victory/story) is taken by its kind id instead.</summary>
    public const string RewardPackAll = "*pack";

    /// <summary>[F3/G13] Splits a reward pick into its id and the chosen <see cref="CardDestination"/>: <c>&lt;id&gt;:&lt;dest&gt;</c> (dest a CardDestination name) carries the destination the screen
    /// picked; a bare <c>&lt;id&gt;</c> (back-compat) keeps <see cref="CardDestination.Collection"/>. Split on the LAST ':' only when the suffix parses as a destination, so a card id or pack kind
    /// (neither contains ':') is never mistaken for one. An unknown dest leaves Collection.</summary>
    private static (string Id, CardDestination Dest) SplitDest(string picked)
    {
        int bar = picked.LastIndexOf(':');
        return bar > 0 && bar + 1 < picked.Length && char.IsAsciiLetter(picked[bar + 1]) && Enum.TryParse<CardDestination>(picked[(bar + 1)..], out var dest) ? (picked[..bar], dest) : (picked, CardDestination.Collection);
    }

    /// <summary>[F3/G13] Applies a <see cref="RogueChoiceKind.Reward"/>/<see cref="RogueChoiceKind.Chest"/> pick to one player's run, honouring the chosen <see cref="CardDestination"/> (<see cref="SplitDest"/>):
    /// <list type="bullet">
    /// <item>a cleared DUNGEON prize's pack kind (<paramref name="playerId"/> has a <see cref="_prize"/> and the kind is offered) gives the school spell + that kind's cards, ONE pack per prize (<see cref="_tookPrizePack"/>, G17);</item>
    /// <item>a reward PACK offer in <see cref="_rewards"/> — the FLAT start pack (<see cref="RewardPackAll"/>, G1) or a kind-choice victory/story pack (G12/G15) — gives its cards, one take per offer (<see cref="_tookReward"/>, MF1);</item>
    /// <item>a single card pick gives that one offered card (<see cref="TakeOfferedCard"/>, G17).</item>
    /// </list>
    /// Each lands through <see cref="Runs.GainCards"/> at the chosen destination (Collection / the run's main deck / treasure, under the run's limits). A pick the state does not know adds nothing.</summary>
    private void ApplyRewardPick(Member m, int playerId, RogueChoiceKind kind, string picked)
    {
        var (id, dest) = SplitDest(picked);
        if (kind == RogueChoiceKind.Reward && _prize.TryGetValue(playerId, out var prize) && !_tookPrizePack.Contains(playerId) && prize.CardsFor(id) is { Count: > 0 } packCards)
        {
            _tookPrizePack.Add(playerId);
            NoteTaken(playerId, "pack:" + id);
            m.Run = Runs.GainCards(m.Run, packCards, _pack, dest);
            return;
        }
        // [task 7.9] No pack could be made: the school spell is the whole prize, as in a solo run.
        if (kind == RogueChoiceKind.Reward && id == RewardPackAll && _prize.TryGetValue(playerId, out var bare) && bare is { Packs.Count: 0, SchoolSpell: { } own } && _tookPrizePack.Add(playerId))
        {
            NoteTaken(playerId, "pack:");
            m.Run = Runs.GainCards(m.Run, new[] { own }, _pack, dest);
            return;
        }
        if (kind == RogueChoiceKind.Reward && TakeOfferedPack(playerId, id) is { Count: > 0 } offerCards)
        {
            m.Run = RunBank.Picked(Runs.GainCards(m.Run, offerCards, _pack, dest), id == RewardPackAll ? RunBank.PickStart : RunBank.PickCards);
            return;
        }
        if (TakeOfferedCard(playerId, id) is { } card)
            m.Run = Runs.GainCards(m.Run, new[] { card }, _pack, dest);
    }

    /// <summary>[F3/G1/G12/G15] The cards of a reward PACK offer this player holds now, marking that offer's INDEX taken (<see cref="_tookReward"/>, MF1 — the list is never reordered so the screen's index
    /// walk still reaches every offer). A FLAT pack (no kind choice, e.g. the start pack) is taken with <paramref name="id"/> = <see cref="RewardPackAll"/> and gives all its cards; a kind-choice pack
    /// (victory/story) is taken with the kind id and gives that kind's cards. Null when no current, not-yet-taken pack offer matches (a doubled or forged pack pick then adds nothing).</summary>
    private IReadOnlyList<Spell>? TakeOfferedPack(int playerId, string id)
    {
        if (!_rewards.TryGetValue(playerId, out var offers)) return null;
        var taken = _tookReward.TryGetValue(playerId, out var t) ? t : (_tookReward[playerId] = new HashSet<int>());
        for (int i = 0; i < offers.Count; i++)
        {
            if (!offers[i].IsPack || taken.Contains(i)) continue;
            if (offers[i].PackChoices is { Count: > 0 } choices)
            {
                if (choices.FirstOrDefault(o => o.Kind == id) is { } option) { taken.Add(i); return option.Cards; }
            }
            else if (id == RewardPackAll) { taken.Add(i); return offers[i].Cards; }
        }
        return null;
    }

    /// <summary>[F3/G10/G11] The LEVEL-UP card picks of <paramref name="step"/> only (<see cref="RewardOffer.ForLevel"/> set), never the win's own reward offer — for a chest's or a dungeon's XP that
    /// levelled the player up, where the step's own reward is gear/a prize, not a card pick. The seeds are the solo level-up seeds (<see cref="RunRewards.For"/>), so a party of one matches solo.</summary>
    private IReadOnlyList<RewardOffer> LevelUpOffers(MapNode node, StepResult step) =>
        RunRewards.For(node, step, _pack, PoolLevelUps).Where(o => o.ForLevel is not null).ToArray();

    /// <summary>[F3/G15] Resolves one player's story choice. A story that gives a PACK is DEFERRED to a U26 kind choice + destination (like the dungeon prize): the node effect is finished but no pack
    /// cards are granted yet — a kind-choice pack offer (<see cref="RunRewards.StoryPackChoices"/>) is placed in <see cref="_rewards"/>, and the player picks a kind + destination through the Reward
    /// channel (<see cref="ApplyRewardPick"/>). Every other story reward resolves at once (<see cref="Stories.Resolve"/> with the pool level-ups); a card-reward story then leaves its card to pick.</summary>
    private void ApplyStoryChoice(Member m, int playerId, MapNode node, int choice)
    {
        NoteTaken(playerId, RogueView.StoryTook + choice.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var story = Stories.For(_storySeed);
        // [U26, parity with the solo RunEventPage.Choose] A story PACK with a kind to choose (StoryPackChoices non-empty) is DEFERRED: finish the node's story effect but grant no cards yet, and offer the
        // kind choice + destination through the Reward channel so the chosen kind and destination travel (ApplyRewardPick grants PackOfKind — the SAME cards Stories.Resolve grants for that kind). When NO
        // kind gives a card, solo falls through to the whole-pool pack (Stories.Resolve, packKind null), so this does too.
        if (story.Choices[choice].Reward.Kind == StoryRewardKind.Pack && RunRewards.StoryPackChoices(m.Run, node, _pack) is { Count: > 0 } choices)
        {
            m.Run = RunEvents.Finished(m.Run, node);
            _storyGave[playerId] = new StoryResult(new StepResult(m.Run, RunOver: false, OffersReward: true),
                story.Choices[choice].Result + " A pack of spell cards is yours to choose.", Array.Empty<Spell>());
            _tookReward.Remove(playerId);
            _rewards[playerId] = new[] { new RewardOffer(true, Array.Empty<Spell>(), null) { PackChoices = choices } };
            return;
        }
        var result = Stories.Resolve(m.Run, node, _pack, _storySeed, choice, addToDeck: false, packKind: null, levelUps: PoolLevelUps);
        m.Run = result.Step.Run;
        _storyGave[playerId] = result;
        // A card-reward story leaves its card to pick next (reuse the win-reward path); the levels it reached offer their picks too.
        _tookReward.Remove(playerId);       // [F3/MF1] a fresh offer list for this player starts with nothing taken
        if (RunRewards.For(node, result.Step, _pack, PoolLevelUps) is { Count: > 0 } offers) _rewards[playerId] = offers;
    }

    /// <summary>[F2/V9] A gear action for one player: a bare id is a reward take to the bag (a chest/dungeon pick, unchanged); an <see cref="GearEquip"/>/<see cref="GearUnequip"/>-prefixed id is a backpack
    /// equip/unequip (<see cref="RunGear.Equip"/>/<see cref="RunGear.Unequip"/>), applied only when the deal succeeds (the piece is in the bag/worn and the wizard may wear it) — otherwise ignored, exactly as a
    /// refused bazaar action is. Pure: RunGear has no randomness, so every computer that applies the same choice reaches the same worn/bag state.</summary>
    private void ApplyGear(Member m, int playerId, string picked)
    {
        if (picked.StartsWith(GearEquip, StringComparison.Ordinal))
        {
            var deal = RunGear.Equip(m.Run, _pack, picked[GearEquip.Length..]);     // a backpack write-back: unguarded by the offer list (it only moves a piece the player owns)
            if (deal.Ok) m.Run = deal.Run;
        }
        else if (picked.StartsWith(GearUnequip, StringComparison.Ordinal))
        {
            var deal = RunGear.Unequip(m.Run, _pack, picked[GearUnequip.Length..]);
            if (deal.Ok) m.Run = deal.Run;
        }
        else if (picked.StartsWith(GearTakeEquip, StringComparison.Ordinal))
        {
            // [F3/G19] Take an OFFERED reward piece AND equip it in one travelling choice (solo's equip-on-take tick). Still passes the G17 one-take guard; RunGear.Gain(equip:true) wears it
            // when the slot is empty or the piece is the same level or higher (RunGear.WearsOnGain), else it goes to the bag — exactly as solo's tick.
            string id = picked[GearTakeEquip.Length..];
            if (TakeOfferedGear(playerId, id)) m.Run = RunGear.Gain(m.Run, _pack, id, equip: true);
        }
        else if (Phase == RoguePhase.Choosing && RunBank.OpenGear(m.Run, _pack).Contains(picked))
            m.Run = RunBank.Picked(RunBank.WearStartGear(m.Run, _pack, picked), RunBank.PickGear);       // [task 7.8] the bought piece, as in solo
        else if (TakeOfferedGear(playerId, picked))
            m.Run = RunGear.Gain(m.Run, _pack, picked, equip: false);     // [F3/G17] a reward gear id (no prefix): only a piece this player is OFFERED now, one per offer group, to the bag
    }

    /// <summary>[F3/G17] One-take guard for a bare gear reward id: it must be a piece this player is OFFERED now — a chest piece (<see cref="ChestResult.GearPicks"/>, one piece per chest) or a
    /// dungeon-prize piece (<see cref="DungeonReward.GearPicks"/>, one piece from each list) — and a group it has not already taken from. Returns true (and marks the group taken) when the take
    /// is allowed; false when the id is not offered now or its group was already taken, so a doubled or forged message adds nothing extra. Equip/unequip (prefixed) do not come here.</summary>
    private bool TakeOfferedGear(int playerId, string gearId)
    {
        var taken = _tookGear.TryGetValue(playerId, out var t) ? t : (_tookGear[playerId] = new HashSet<int>());
        if (_chest.TryGetValue(playerId, out var chest))
            return chest.GearPicks.Contains(gearId) && taken.Add(0) && NoteTaken(playerId, gearId);             // a chest is one group (0): one piece a chest
        if (_prize.TryGetValue(playerId, out var prize))
            for (int g = 0; g < prize.GearPicks.Count; g++)                       // a dungeon prize: one piece from each list (the list index is the group)
                if (prize.GearPicks[g].Contains(gearId) && taken.Add(g)) return NoteTaken(playerId, gearId);
        return false;
    }

    private bool NoteTaken(int playerId, string what)
    {
        (_took.TryGetValue(playerId, out var things) ? things : _took[playerId] = new()).Add(what);
        return true;
    }

    /// <summary>[F3/MF1] The card of an offer this player holds now whose id is <paramref name="cardId"/>, marking that offer's INDEX taken so it can not be taken twice; null when no current,
    /// not-yet-taken offer holds it (so a doubled or forged card pick adds nothing). The offer list (<see cref="_rewards"/>) is NEVER removed from or reordered — both screens walk it by index
    /// (<c>view.Rewards[idx]</c>), so removing an offer would shift the list and make the screen skip the later offers. Instead the taken offers are tracked in a per-player index set
    /// (<see cref="_tookReward"/>, like <see cref="_tookGear"/>). A pack offer (the dungeon/victory pack) is taken by kind elsewhere, not by a single card id, so it is skipped here.</summary>
    private Spell? TakeOfferedCard(int playerId, string cardId)
    {
        if (!_rewards.TryGetValue(playerId, out var offers)) return null;
        var taken = _tookReward.TryGetValue(playerId, out var t) ? t : (_tookReward[playerId] = new HashSet<int>());
        for (int i = 0; i < offers.Count; i++)
        {
            if (offers[i].IsPack || taken.Contains(i)) continue;
            if (offers[i].Cards.FirstOrDefault(s => s.Id == cardId) is { } card)
            {
                taken.Add(i);           // mark THIS offer taken; the list stays stable, so the screen's index walk still finds every other offer
                return card;
            }
        }
        return null;
    }

    /// <summary>[F3/MF2] Replays, in arrival order, the run-changing choices that were queued while this computer was still in its own copy of the fight (see the gate in <see cref="PickReward"/>).
    /// Called the instant the fight step leaves Fighting; by then Phase is Choosing/AtNode/Over so each replayed pick applies normally (and never re-queues).</summary>
    private void DrainQueuedWhileFighting()
    {
        if (_queuedWhileFighting.Count == 0) return;
        var pending = _queuedWhileFighting.ToArray();
        _queuedWhileFighting.Clear();
        foreach (var (p, k, pick) in pending) PickReward(p, k, pick);
    }

    /// <summary>[W8] A bazaar action for one player, against their own shelves: a buy takes the spell off the shelf and spends the gold; a reroll spends the gold and restocks (its own
    /// reroll-count seed). Nothing happens when the action is unknown or refused (not on the shelves, not enough gold) — exactly as the solo bazaar refuses it.</summary>
    private void ApplyBazaar(Member m, int playerId, string picked)
    {
        // [F3/MF3] SELL is gated EXACTLY as solo. Solo sells SPELLS only at the bazaar, out of the pile of the open tab (SellList.Sell, which refuses what solo refuses: no copy in that pile, the last
        // card of the deck). GEAR is sold from the bag and worn, at the bazaar and [user 2026-12-21, N-q57] from the backpack anywhere.
        if (picked.StartsWith(BazaarSellSpell, StringComparison.Ordinal))
        {
            var parts = picked[BazaarSellSpell.Length..].Split(':', 2);
            if (_atNode is not null && _atKind == EventKind.Bazaar && parts.Length == 2 && Enum.TryParse<SellTab>(parts[0], out var tab) && _pack.AnySpell(parts[1]) is { } spell)
            {
                var sold = SellList.Sell(m.Run, _pack, spell, tab);
                Say(sold, $"You sold {spell.Name} for {Bazaar.SpellSellPrice(m.Run, _pack, spell)} gold{(SellList.AsksFirst(tab) ? ", out of your deck" : "")}.");
                if (sold.Ok) m.Run = sold.Run;
            }
            return;
        }
        bool wearNext = picked.StartsWith(BazaarSellWear, StringComparison.Ordinal);
        if (wearNext || picked.StartsWith(BazaarSellWorn, StringComparison.Ordinal))
        {
            if (Phase != RoguePhase.Over)
            {
                string worn = picked[(wearNext ? BazaarSellWear : BazaarSellWorn).Length..];
                var sold = Bazaar.SellWorn(m.Run, _pack, worn, wearNext);
                Say(sold, sold.Ok ? SellList.WornSold(m.Run, sold.Run, _pack, worn) : "");
                if (sold.Ok) m.Run = sold.Run;
            }
            return;
        }
        if (picked.StartsWith(BazaarSellGear, StringComparison.Ordinal))
        {
            if (Phase != RoguePhase.Over)
            {
                var sold = Bazaar.SellGear(m.Run, _pack, picked[BazaarSellGear.Length..]);
                Say(sold, sold.Ok ? SoldGear(picked[BazaarSellGear.Length..], sold.Run.Gold - m.Run.Gold) : "");
                if (sold.Ok) m.Run = sold.Run;
            }
            return;
        }
        // [F3/G9] Campfire: the player chooses Rest OR Strengthen (mirrors solo RunEventPage.ShowCampfire). One choice per player; the chosen effect travels and reconstructs identically.
        if (picked == CampfireRest || picked == CampfireStrengthen)
        {
            if (_atNode is not { } cf || _atKind != EventKind.Campfire || !_campfireChosen.Add(playerId)) return;
            NoteTaken(playerId, picked == CampfireRest ? "rest" : "strengthen");
            if (picked == CampfireRest)
                m.Run = RunEvents.Rest(m.Run, cf).Run;                                // heal 60% of max (RunEvents.RestHeal), node finished
            else
            {
                var step = RunEvents.Strengthen(m.Run, cf, Runs.EliteXp(cf.Level), PoolLevelUps);    // two elites' XP; levels reached offer card picks
                m.Run = step.Run;
                _tookReward.Remove(playerId);                                         // [F3/MF1] a fresh offer list starts with nothing taken
                if (RunRewards.For(cf, step, _pack, PoolLevelUps) is { Count: > 0 } offers) _rewards[playerId] = offers;
            }
            return;
        }
        // [F3/G8] COMBINE is free (no gold, no roll) and allowed at a bazaar OR a campfire, as solo. Form "combine:<upgradeId>:<dest>".
        if (picked.StartsWith(BazaarCombine, StringComparison.Ordinal))
        {
            if (_atNode is null || (_atKind != EventKind.Bazaar && _atKind != EventKind.Campfire)) return;
            string rest = picked[BazaarCombine.Length..];
            int bar = rest.LastIndexOf(':');
            if (bar <= 0 || !Enum.TryParse<CardDestination>(rest[(bar + 1)..], out var dest) || _pack.AnySpell(rest[..bar]) is not { } upgrade) return;
            var deal = Bazaar.Combine(m.Run, upgrade, _pack, dest);
            Say(deal, deal.Ok ? RunWords.Combined(deal.Run, upgrade, dest) : "");
            if (deal.Ok) m.Run = deal.Run;
            return;
        }

        // The remaining actions act on the player's OWN shelves, so they need the party to be at a bazaar node with those shelves built.
        if (_atNode is not { } node || !_shop.TryGetValue(playerId, out var shop)) return;
        if (picked == BazaarReroll)
        {
            var deal = Bazaar.Reroll(m.Run, shop.Rerolls);
            Say(deal, "The shelves are new.");
            if (!deal.Ok) return;
            m.Run = deal.Run;
            shop.Rerolls++;
            shop.Stock = Bazaar.Stock(m.Run, node, _pack, shop.Rerolls, potionBought: shop.PotionBought, manaPotionBought: shop.ManaPotionBought);   // [F3/G3] a bought potion does not restock on reroll
        }
        else if (picked == BazaarBuyPotion)
        {
            var deal = Bazaar.BuyPotion(m.Run, shop.Stock);
            Say(deal, RunWords.PotionDrunk);
            if (!deal.Ok) return;
            m.Run = deal.Run;
            shop.PotionBought = true;
            if (deal.Stock is { } left) shop.Stock = left;
        }
        else if (picked == BazaarBuyManaPotion)
        {
            var deal = Bazaar.BuyManaPotion(m.Run, shop.Stock);
            Say(deal, RunWords.ManaPotionDrunk);
            if (!deal.Ok) return;
            m.Run = deal.Run;
            shop.ManaPotionBought = true;
            if (deal.Stock is { } left) shop.Stock = left;
        }
        else if (picked.StartsWith(BazaarBuyGear, StringComparison.Ordinal))
        {
            BuyGear(picked[BazaarBuyGear.Length..], equip: false);
        }
        else if (picked.StartsWith(BazaarWearGear, StringComparison.Ordinal))
        {
            BuyGear(picked[BazaarWearGear.Length..], equip: true);
        }
        else if (picked.StartsWith(BazaarSwapGear, StringComparison.Ordinal))
        {
            string id = picked[BazaarSwapGear.Length..];
            if (Bazaar.WouldReplace(m.Run, shop.Stock, _pack, id, equip: true) is not { } replace) { BuyGear(id, equip: true); return; }
            var deal = Bazaar.BuyGearReplacing(m.Run, shop.Stock, _pack, id);
            Say(deal, $"You bought {replace.New.Name}, put it on and sold {replace.Old.Name} for {replace.SellPrice} gold.");
            if (!deal.Ok) return;
            m.Run = deal.Run;
            if (deal.Stock is { } left) shop.Stock = left;
        }
        else if (picked.StartsWith(BazaarStash, StringComparison.Ordinal))
        {
            if (!int.TryParse(picked[BazaarStash.Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int gold) || gold < 1 || gold > m.Run.Gold) return;
            m.Run = RunBank.PutIn(m.Run, gold);
            _said[playerId] = RunWords.PutInStash(gold);
        }
        else if (picked == BazaarStashBack)
        {
            int before = m.Run.Gold;
            m.Run = RunBank.TakeBack(m.Run, shop.StashedBefore);
            if (m.Run.Gold > before) _said[playerId] = RunWords.TookFromStash(m.Run.Gold - before);
        }
        else if (picked.StartsWith(BazaarBuy, StringComparison.Ordinal))
        {
            var (what, dest) = SplitDest(picked[BazaarBuy.Length..]);
            if (ResolveOffer(shop.Stock, what) is not { } offer) return;
            var deal = Bazaar.Buy(m.Run, shop.Stock, offer, _pack, dest == CardDestination.MainDeck);
            Say(deal, $"You bought {offer.Spell.Name}.");     // [F3/G4] pass the EXACT shelf offer object: Bazaar.Buy reference-matches it, so a card on two tabs charges the clicked one
            if (!deal.Ok) return;
            m.Run = deal.Run;
            if (deal.Stock is { } left) shop.Stock = left;
        }

        void BuyGear(string id, bool equip)
        {
            var deal = Bazaar.BuyGear(m.Run, shop.Stock, _pack, id, equip);
            Say(deal, deal.Ok ? $"You bought {_pack.GearById(id).Name}{(deal.Run.GearWorn.Contains(id) && !m.Run.GearWorn.Contains(id) ? " and put it on" : "")}." : "");
            if (!deal.Ok) return;
            m.Run = deal.Run;
            if (deal.Stock is { } left) shop.Stock = left;
        }
        void Say(Bazaar.Deal deal, string done) => _said[playerId] = deal.Ok ? done : deal.Why ?? "";
        string SoldGear(string id, int gold) => $"You sold {_pack.GearById(id).Name} for {gold} gold.";
    }

    /// <summary>[F3/G4] The exact shelf offer a <c>buy:</c> pick names. "&lt;tab&gt;:&lt;index&gt;" (tab ∈ school/universal/other/flat) is the offer at that position of the shelf tab — the SAME object the
    /// screen clicked, so <see cref="Bazaar.Buy"/>'s reference match charges that entry's own price even when a card sits on two tabs at two prices. A bare "&lt;spellId&gt;" (no index) is the defensive
    /// id fallback: the first flat-list offer with that id. Null when it does not resolve (a bad tab/index is refused rather than buying the wrong entry).</summary>
    private static BazaarOffer? ResolveOffer(BazaarStock stock, string rest)
    {
        int bar = rest.IndexOf(':');
        if (bar > 0 && int.TryParse(rest[(bar + 1)..], System.Globalization.CultureInfo.InvariantCulture, out int index) && index >= 0)
        {
            IReadOnlyList<BazaarOffer>? tab = rest[..bar] switch
            {
                "school" => stock.SchoolSpells,
                "universal" => stock.UniversalSpells,
                "other" => stock.OtherSpells,
                "flat" => stock.Spells,
                _ => null,
            };
            return tab is not null && index < tab.Count ? tab[index] : null;
        }
        return stock.Spells.FirstOrDefault(o => o.Spell.Id == rest);
    }

    // ---- [F3/G7] the deck-edit payload: the chosen deck as JSON in the pick string (the one RogueChoice carries), validated against the run's limits before it is applied ----

    private static readonly JsonSerializerOptions DeckJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>[F3/G7] The chosen deck of a <see cref="RogueChoiceKind.Deck"/> edit serialized to JSON, for <see cref="Lobby.EditDeck"/> to put in the travelling pick string. The deserializer
    /// (<see cref="DecodeDeck"/>) uses the same options, so it round-trips on every computer; the string travels byte-for-byte in <see cref="NetMessage.RogueChoice.Picked"/>.</summary>
    public static string EncodeDeck(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return JsonSerializer.Serialize(deck, DeckJson);
    }

    /// <summary>The deck a <see cref="RogueChoiceKind.Deck"/> pick carries, or null when the payload is not a deck (garbage changes nothing).</summary>
    internal static Deck? DecodeDeck(string json)
    {
        try { return JsonSerializer.Deserialize<Deck>(json, DeckJson); }
        catch (JsonException) { return null; }
    }

    /// <summary>[F3/G7] True when <paramref name="deck"/> is a legal deck for this run: the run's own school, and within the run's gear-driven deck limits (<see cref="RunGear.Limits"/>) — every card
    /// exists in the pack and adds under those limits (<see cref="DeckRules.WhyNotAdd"/>), so an over-size/over-copy or wrong-school deck is rejected. Reuses the solo deck rules; rolls nothing.</summary>
    private bool DeckFitsRun(Run run, Deck deck)
    {
        if (deck is not { Id.Length: > 0, Cards: not null, SideCards: not null } || !DuelSetup.IsMainSchool(deck.School)
            || !string.Equals(deck.School, run.School, StringComparison.OrdinalIgnoreCase) || DeckRules.CleanName(deck.Name) is not { } name)
            return false;
        // A deck over its room (a start deck of 64, a deck piece taken off) can still be made smaller: then every card of it is one the deck has already.
        if (run.Deck is { } held && new[] { false, true }.All(t => DeckRules.Pile(deck, t).All(c => c is { SpellId: not null, Copies: >= 1 } && _pack.AnySpell(c.SpellId) is not null)
                && DeckRules.Pile(deck, t).GroupBy(c => c.SpellId).All(c => c.Sum(x => (long)x.Copies) <= DeckRules.Copies(held, c.Key, t)))) return true;
        var limits = RunGear.Limits(run, _pack);
        var test = DeckRules.New(deck.Id, name, deck.School);
        foreach (bool treasure in new[] { false, true })
            foreach (var c in DeckRules.Pile(deck, treasure))
            {
                if (c?.SpellId is not { } id || c.Copies < 1 || _pack.AnySpell(id) is not { } spell) return false;
                for (int i = 0; i < c.Copies; i++)
                {
                    if (DeckRules.WhyNotAdd(test, spell, treasure, limits) is not null) return false;
                    test = DeckRules.Add(test, spell, treasure, limits);
                }
            }
        return true;
    }

    /// <summary>[W8] The readiness-gate "done" signal for one player at a non-fight node: they have finished (pressed Leave / made their last pick). Does nothing when the party is not
    /// at a node or the player is not in it. When every PRESENT (non-left) player is done, the party advances — see <see cref="NodeGateReady"/>/<see cref="FinishNode"/>, which the lobby drives.</summary>
    public void LeaveNode(int playerId)
    {
        if (Phase is RoguePhase.AtNode or RoguePhase.BeforeFight && _party.Any(m => m.Id == playerId)) _ready.Add(playerId);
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

    /// <summary>[task 7.9] True when the party stands before a fight and every PRESENT player pressed "Fight".</summary>
    private bool FightGateReady => Phase == RoguePhase.BeforeFight && _party.Where(m => !m.Left).All(m => _ready.Contains(m.Id));

    // ---- the leaver ----

    /// <summary>Marks a player as having left (played by the computer from now on) or as back. The roster stays STABLE; a leaver's run DECISIONS come from <see cref="RogueLeaver"/>
    /// and their wizard is computer-played in fights.</summary>
    public void SetLeft(int playerId, bool left)
    {
        if (_party.FirstOrDefault(m => m.Id == playerId) is { } m) m.Left = left;
    }

    /// <summary>[task 7.7] Goes through something the host relayed once more, at the computer of somebody who comes back: what <see cref="Lobby"/> does with it, without telling a screen. Throws for anything else.</summary>
    internal void Redo(NetMessage said)
    {
        switch (said)
        {
            case NetMessage.RogueVoteSeen v: NoteSeenVote(v.Player, v.NodeId); return;
            case NetMessage.RogueChoice { Kind: RogueChoiceKind.Path } p: MoveTo(int.Parse(p.Picked, System.Globalization.CultureInfo.InvariantCulture)); return;
            case NetMessage.RogueFight f: ApplyFightResult(f.Won, f.Health, f.Mana, f.Fell, f.Fled); return;
            case NetMessage.RogueBack b: SetLeft(b.Player, false); return;
            case NetMessage.RogueChoice c: PickReward(c.Player, c.Kind, c.Picked); break;
            case NetMessage.RogueLeft l: SetLeft(l.Player, true); break;
            default: throw new ArgumentException("That is no step of a run.", nameof(said));
        }
        PassGates();
    }

    /// <summary>The party goes on when everybody who is here is done with the room, with the page before a fight or with the page of the cleared floor. False when somebody is still waited for.</summary>
    internal bool PassGates()
    {
        if (NodeGateReady) FinishNode();
        else if (FloorGateReady) NextFloor();
        else if (FightGateReady)
        {
            _ready.Clear();
            Phase = RoguePhase.Fighting;
        }
        else return false;
        return true;
    }

    /// <summary>TEST SEAM (internal): sets a player's gold, so a bazaar/economy test can prove a per-player buy without walking enough fights to earn the price. Changes nothing a run plays by.</summary>
    internal void GiveGoldForTest(int playerId, int gold)
    {
        if (_party.FirstOrDefault(m => m.Id == playerId) is { } m) m.Run = m.Run with { Gold = m.Run.Gold + gold };
    }

    /// <summary>TEST SEAM (internal): adds copies of a card to a player's collection, so a sell/combine test can prove a per-player deal without walking the fights to earn the copies. Changes nothing a run plays by.</summary>
    internal void GiveCardsForTest(int playerId, string spellId, int count)
    {
        if (_party.FirstOrDefault(m => m.Id == playerId) is { } m)
        {
            var col = new Dictionary<string, int>(m.Run.Collection) { [spellId] = m.Run.Collection.GetValueOrDefault(spellId) + count };
            m.Run = m.Run with { Collection = col };
        }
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
