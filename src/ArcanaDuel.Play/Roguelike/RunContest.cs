using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// One player's score in a competitive run (U42). A win is worth: <see cref="FightPoints"/> for a PvE fight, <see cref="PvPPoints"/> for a PvP-round
/// win, <see cref="BossPoints"/> for a boss, <see cref="ArcPoints"/> for an arc cleared. <see cref="Total"/> is the sum (the PvP part is in it).
/// Immutable; a win is added with the <c>Won*</c> helpers so no screen adds up the points itself. Deterministic — no rolls.
/// </summary>
/// <param name="Fights">PvE fights won; a won ambush counts once for each of its enemies (N-q17, user 2026-12-18).</param>
/// <param name="PvPWins">PvP-round duels won (a human opponent or, for the odd one out, the computer).</param>
/// <param name="Bosses">Arc bosses beaten.</param>
/// <param name="ArcsCleared">Arcs cleared.</param>
public sealed record PlayerScore(int Fights = 0, int PvPWins = 0, int Bosses = 0, int ArcsCleared = 0)
{
    /// <summary>[ours, E9 brief] Points a PvE fight win is worth.</summary>
    public const int FightPoints = 1;
    /// <summary>[ours, E9 brief] Points a PvP-round win is worth.</summary>
    public const int PvPPoints = 3;
    /// <summary>[ours, E9 brief] Points a boss is worth.</summary>
    public const int BossPoints = 5;
    /// <summary>[ours, E9 brief] Points an arc cleared is worth.</summary>
    public const int ArcPoints = 2;

    /// <summary>The whole score: every kind of win at its points. The PvP part (<see cref="PvPScore"/>) is included.</summary>
    public int Total => Fights * FightPoints + PvPWins * PvPPoints + Bosses * BossPoints + ArcsCleared * ArcPoints;

    /// <summary>The PvP part of the score (the first tie-break of the final standings, E9-q6).</summary>
    public int PvPScore => PvPWins * PvPPoints;

    public PlayerScore WonFight() => this with { Fights = Fights + 1 };
    public PlayerScore WonPvP() => this with { PvPWins = PvPWins + 1 };
    public PlayerScore WonBoss() => this with { Bosses = Bosses + 1 };
    public PlayerScore ClearedArc() => this with { ArcsCleared = ArcsCleared + 1 };
}

/// <summary>
/// Who fights whom at one PvP round. Every duel is 1v1 between two players (<see cref="Duels"/>: the ids of the two). With an odd number of players
/// one of them (<see cref="OddOneOut"/>, null when the count is even) has no human opponent and fights a computer wizard instead. The ids are the
/// players' lobby ids. A copy: it does not change. This is the pairing a screen/net layer seats and reports the winners of; it decides nothing itself.
/// </summary>
public sealed record RunPvPPairing(IReadOnlyList<(int A, int B)> Duels, int? OddOneOut)
{
    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> are the two players of one of the duels (order does not matter).</summary>
    public bool Meet(int a, int b) => Duels.Any(d => (d.A == a && d.B == b) || (d.A == b && d.B == a));

    /// <summary>The opponent of a player this round, or null when they are the odd one out (they fight a computer) or are not in this round.</summary>
    public int? OpponentOf(int player) =>
        Duels.Where(d => d.A == player || d.B == player).Select(d => (int?)(d.A == player ? d.B : d.A)).FirstOrDefault();
}

/// <summary>
/// The gate every player waits at before a PvP round: the round it is for, all the players expected, and those who have arrived. A player who reaches
/// the round first waits (<see cref="AllArrived"/> false) until the rest arrive; the net/screen layer does the actual waiting and shows the scoreboard
/// (E9-q5). Immutable; <see cref="With"/> marks one arrived. The run core decides who is expected and when all are in; it never blocks a thread.
/// </summary>
public sealed record RunGate(int Round, IReadOnlyList<int> Players, IReadOnlyList<int> Arrived)
{
    /// <summary>A fresh gate for a round: nobody has arrived yet.</summary>
    public static RunGate For(int round, IEnumerable<int> players) =>
        new(round, players.ToArray(), Array.Empty<int>());

    /// <summary>The gate with this player marked arrived (idempotent: a player already in is left as is; a player not expected is ignored).</summary>
    public RunGate With(int player) =>
        !Players.Contains(player) || Arrived.Contains(player) ? this : this with { Arrived = Arrived.Append(player).ToArray() };

    /// <summary>Every expected player has arrived: the PvP round may begin.</summary>
    public bool AllArrived => Players.All(Arrived.Contains);

    /// <summary>The players not here yet (the scoreboard shows who the round is still waiting on).</summary>
    public IReadOnlyList<int> Waiting => Players.Where(p => !Arrived.Contains(p)).ToArray();
}

/// <summary>
/// The headless core of a COMPETITIVE run (U42): N players (2-8, E9-q3) each play their own run on the SAME map (the same run seed) and meet at PvP
/// rounds in the rooms of rows 4, 8 and 12 of each arc. This class holds the deterministic, pure rules a screen/net layer asks for — when a PvP round is due,
/// who fights whom, the full-health-then-restore of a round, which boons are offered, how a vote resolves, and the final standings — and nothing about
/// screens, networks or threads. Every roll is a NEW <see cref="RunSeeds.For"/> purpose, so every computer agrees and no existing roll shifts.
/// A boon is NEVER applied inside a PvP round: PvP rounds are always fair (full health, no boon). Boons apply to PvE only (see <see cref="RunDuels"/>
/// and the economy functions, which take the active boon).
/// </summary>
public static class RunContest
{
    /// <summary>[E9-q3, ours] The competitive player count: 2 (always an opponent) to 8 (a duel side's most).</summary>
    public const int MinPlayers = 2, MaxPlayers = 8;

    /// <summary>[user 2026-12-18] Every 4th row is the PvP round and nothing else: every room of rows 4, 8 and 12 of each arc (<see cref="WithPvPRooms"/>). Three rounds an arc; the next 4th row is the boss.</summary>
    public static readonly IReadOnlyList<int> PvPRows = new[] { 4, 8, 12 };

    /// <summary>Three PvP rounds an arc (rows 4, 8, 12).</summary>
    public const int RoundsPerArc = 3;

    /// <summary>The local index (0, 1 or 2) of the PvP round that comes after finishing a node on this row, or null when no PvP round follows it
    /// (every row but 4, 8 and 12). The boss row (<see cref="MapMaker.BossRow"/>) is never a gate.</summary>
    public static int? GateIndexAfter(int row)
    {
        int i = PvPRows.ToList().IndexOf(row);
        return i < 0 ? null : i;
    }

    /// <summary>The global PvP round number for an arc (1-based) and a local gate index (0, 1, 2): <c>(arc - 1) * 3 + gateIndex</c>. So arc 1's rounds
    /// are 0, 1, 2, arc 2's are 3, 4, 5, and so on. The row-12 round of an arc and the row-4 round of the next are consecutive (a row-12 boon covers the
    /// boss and the next arc's rows 1-3 — the span between two rounds).</summary>
    public static int GlobalRound(int arc, int gateIndex) => (arc - 1) * RoundsPerArc + gateIndex;

    /// <summary>The global PvP round a player reaches when they finish a node on this (arc, row), or null when the node is not a PvP gate.</summary>
    public static int? RoundAfter(int arc, int row) =>
        GateIndexAfter(row) is { } gate ? GlobalRound(arc, gate) : null;

    // ---- the PvP rooms of the map ----

    /// <summary>
    /// [user 2026-12-18: "the pvp rooms should be every 4 floors, only give you that as an option, and should be against another player"] The run with the map of a competitive run: every room of the
    /// <see cref="PvPRows"/> is a PvP room, so whatever road a player takes they meet there, and every OTHER PvP room (a computer wizard in a solo run) is an ordinary duel. A question mark follows
    /// (<see cref="Mystery.Roll"/> reads <see cref="Run.PvPRooms"/>). Only kinds change, after the map is made: no roll moves, the roads, levels and other rooms are those of the seed.
    /// </summary>
    public static Run WithPvPRooms(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var nodes = run.Map.Nodes.Select(n =>
            PvPRows.Contains(n.Row) ? n with { Kind = EventKind.PvPDuel }
            : n.Kind == EventKind.PvPDuel ? n with { Kind = EventKind.Duel } : n).ToArray();
        return run with { Map = run.Map with { Nodes = nodes }, PvPRooms = true };
    }

    /// <summary>True for a room that IS the PvP round: entering it has no fight of its own, the player goes to the round's gate and meets another player there.</summary>
    public static bool IsPvPRoom(Run run, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        return run.PvPRooms && node.Kind == EventKind.PvPDuel;
    }

    // ---- pairing: seeded, 1v1, without repeats; a rotating odd-one-out fights a computer ----

    /// <summary>
    /// Who fights whom at PvP <paramref name="round"/>, for the players in the contest (<paramref name="players"/>, their lobby ids; the set is stable
    /// across a run — a leaver is played by a computer and stays in, E9-q4). 1v1 by the round-robin circle method on a seeded base order of the players
    /// (the NEW purpose <c>"pvp-pair"</c>), rotated by the round: so nobody meets the same opponent again until they have met everyone, and two players meet
    /// every round. With an odd number of players one of them sits out of the human pairings and fights a computer (<see cref="RunPvPPairing.OddOneOut"/>);
    /// the circle's bye rotates, so nobody gets the computer twice before everyone has had it once. Deterministic — the same (seed, round, players) always
    /// gives the same pairing, and every computer that knows the player set agrees. (This is the tournament's rotation idea, specialised to a stable field.)
    /// </summary>
    public static RunPvPPairing Pair(int runSeed, int round, IReadOnlyList<int> players)
    {
        ArgumentNullException.ThrowIfNull(players);

        // The seeded base order: fixed for the whole run (round-independent), so the rotation below is a true round-robin and every computer agrees.
        var ring = Shuffle(players, new SeededRandom(RunSeeds.For(runSeed, 0, 0, "pvp-pair")));
        const int Bye = int.MinValue;                 // a sentinel opponent: whoever is paired with it is the odd one out (fights a computer)
        if (ring.Count % 2 == 1) ring.Add(Bye);
        int m = ring.Count;                           // now even
        int period = m - 1;                           // the schedule repeats every (m-1) rounds; every pair has met once by then
        int r = period == 0 ? 0 : ((round % period) + period) % period;

        // Circle method: ring[0] stays put, the tail [1..m-1] rotates by r. Pair position i with position m-1-i.
        var arr = new int[m];
        arr[0] = ring[0];
        for (int i = 1; i < m; i++)
            arr[i] = ring[1 + (i - 1 + r) % (m - 1)];

        var duels = new List<(int, int)>();
        int? oddOneOut = null;
        for (int i = 0; i < m / 2; i++)
        {
            int a = arr[i], b = arr[m - 1 - i];
            if (a == Bye) oddOneOut = b;
            else if (b == Bye) oddOneOut = a;
            else duels.Add((a, b));
        }
        return new RunPvPPairing(duels, oddOneOut);
    }

    /// <summary>
    /// [user 2026-12-21: "they can just spectate"] The same for a field that gets smaller during the run: <paramref name="players"/> are those still playing, <paramref name="past"/> the rounds fought so far.
    /// Of all ways to pair them it takes one with the fewest pairs that have met before, then with the fewest second turns against the computer. The rotation of <see cref="Pair(int, int, IReadOnlyList{int})"/>
    /// is taken whenever none is better, so a field that never changed is paired exactly as before. Deterministic.
    /// </summary>
    public static RunPvPPairing Pair(int runSeed, int round, IReadOnlyList<int> players, IReadOnlyList<RunPvPPairing> past)
    {
        ArgumentNullException.ThrowIfNull(past);
        (int Pairs, int Computer) Again(RunPvPPairing p) => (p.Duels.Sum(d => past.Count(q => q.Meet(d.A, d.B))), p.OddOneOut is { } alone ? past.Count(q => q.OddOneOut == alone) : 0);
        var best = Pair(runSeed, round, players);
        var fewest = Again(best);
        var ring = best.Duels.SelectMany(d => new int?[] { d.A, d.B }).ToList();
        if (best.OddOneOut is { } odd) ring.AddRange(new int?[] { odd, null });
        foreach (var other in AllPairings(ring))
            if (Again(other) is var again && again.CompareTo(fewest) < 0) (best, fewest) = (other, again);
        return best;
    }

    /// <summary>Every way to pair these players (at most 105, for eight); null, always the last, is the computer.</summary>
    private static IEnumerable<RunPvPPairing> AllPairings(IReadOnlyList<int?> left)
    {
        if (left.Count == 0) { yield return new RunPvPPairing(Array.Empty<(int, int)>(), null); yield break; }
        for (int i = 1; i < left.Count; i++)
            foreach (var rest in AllPairings(left.Where((_, at) => at != 0 && at != i).ToArray()))
                yield return left[i] is { } b ? rest with { Duels = rest.Duels.Prepend((left[0]!.Value, b)).ToArray() } : rest with { OddOneOut = left[0] };
    }

    /// <summary>A new list of the ids in a seeded order (index-pick-and-remove, the same draw as <see cref="Boons.ThreeOffers"/> and the map).</summary>
    private static List<int> Shuffle(IReadOnlyList<int> ids, SeededRandom rng)
    {
        var pool = ids.ToList();
        var order = new List<int>(pool.Count);
        while (pool.Count > 0)
        {
            int i = (int)(rng.NextDouble() * pool.Count);
            order.Add(pool[i]);
            pool.RemoveAt(i);
        }
        return order;
    }

    // ---- full health for the fight, then the old health back (U42a) ----

    /// <summary>
    /// The health a player leaves a PvP round with. A PvP round is fought at FULL health (<paramref name="maxHealth"/>) and does not touch the PvE run,
    /// so afterwards the player's health is restored to what it was before the round (<paramref name="preRoundHealth"/>) — losing a PvP never ends the
    /// run. EXCEPTION, G8 Second Wind (<see cref="BoonEffect.PvPFullHeal"/>): a player holding it leaves at FULL health instead, once. Pure.
    /// </summary>
    public static int HealthAfterRound(int preRoundHealth, int maxHealth, Boon? incomingBoon) =>
        incomingBoon?.Effect == BoonEffect.PvPFullHeal ? maxHealth : preRoundHealth;

    /// <summary>
    /// The run after a PvP round: its health is the player's pre-round health restored (a PvP round does not wound the PvE run), unless the player was
    /// holding G8 Second Wind (<paramref name="incomingBoon"/>) — then full health, once. The run's health is already its pre-round health (the PvP fight
    /// seats a full-health copy and never writes back), so for a normal boon this is a no-op; G8 raises it to the maximum. Clears nothing else.
    /// </summary>
    public static Run AfterRound(Run run, Boon? incomingBoon)
    {
        ArgumentNullException.ThrowIfNull(run);
        int health = HealthAfterRound(run.Health, RunGear.MaxHealth(run), incomingBoon);
        return health == run.Health ? run : run with { Health = health };
    }

    // ---- the boon award flow: offers (seeded), a picked boon, a voted boon ----

    /// <summary>
    /// The three boons offered to a player at a PvP round (<see cref="Boons.ThreeOffers"/>), seeded so every computer agrees. <paramref name="kind"/> is
    /// Good for a winner's reward (the loser picks one of the three), Bad for a loser's penalty (the winner picks). The draw is keyed by the round and the
    /// recipient (so each player's three are their own), by the recipient's <paramref name="recipientLevel"/> (power-pip boons only from level 10) and by
    /// the boon that just expired (<paramref name="justHadId"/>, never offered again at once). The screen shows these; the pick travels as a choice.
    /// </summary>
    public static IReadOnlyList<Boon> OffersFor(int runSeed, int round, int recipientId, int recipientLevel, BoonKind kind, string? justHadId = null) =>
        Boons.ThreeOffers(runSeed, arc: round, nodeId: recipientId, recipientLevel, kind, justHadId);

    /// <summary>
    /// The boon the odd one out gets, chosen by everyone else's vote. <paramref name="offers"/> is their three (from <see cref="OffersFor"/>);
    /// <paramref name="votes"/> maps each voter's lobby id to the boon id they voted for (only votes for one of the three count). The boon with the most
    /// votes wins; a tie is broken by the seed (purpose <c>"boon-vote"</c>, keyed by the round and the recipient) among the tied boons only, so every
    /// computer agrees. With no valid vote the seed picks among all three. Deterministic. Returns null only when <paramref name="offers"/> is empty.
    /// </summary>
    public static Boon? ResolveVote(IReadOnlyList<Boon> offers, IReadOnlyDictionary<int, string> votes, int runSeed, int round, int recipientId)
    {
        ArgumentNullException.ThrowIfNull(offers);
        ArgumentNullException.ThrowIfNull(votes);
        if (offers.Count == 0) return null;

        var tally = offers.ToDictionary(b => b.Id, _ => 0);
        foreach (var id in votes.Values)
            if (tally.ContainsKey(id)) tally[id]++;

        int most = tally.Values.Max();
        // The tied boons in the offers' own order (stable), then the seed picks one of them.
        var tied = offers.Where(b => tally[b.Id] == most).ToList();
        if (tied.Count == 1) return tied[0];
        var rng = new SeededRandom(RunSeeds.For(runSeed, round, recipientId, "boon-vote"));
        return tied[(int)(rng.NextDouble() * tied.Count)];
    }

    // ---- final standings (E9-q6) ----

    /// <summary>
    /// The players ordered as the end-of-run scoreboard shows them: by <see cref="PlayerScore.Total"/> (highest first), ties broken by
    /// <see cref="PlayerScore.PvPScore"/> (highest first), and any remaining tie by the seed (purpose <c>"standings"</c>, keyed by the player id) so the
    /// order is fixed and every computer agrees — the run seed is shared, so the player id is what tells two otherwise-tied players apart. A copy of the
    /// input, reordered; it changes nothing. Deterministic.
    /// </summary>
    public static IReadOnlyList<(int Id, PlayerScore Score)> FinalStandings(IEnumerable<(int Id, PlayerScore Score)> players, int runSeed)
    {
        ArgumentNullException.ThrowIfNull(players);
        return players
            .OrderByDescending(p => p.Score.Total)
            .ThenByDescending(p => p.Score.PvPScore)
            .ThenBy(p => RunSeeds.For(runSeed, 0, p.Id, "standings"))
            .ThenBy(p => p.Id)
            .ToArray();
    }

    /// <summary>
    /// [P5b, ours] What a finished PvE step of a competitive run adds to its player's score: a won fight (a duel, a PvP-style duel, a dungeon or the boss) is a fight, the boss is a boss on top
    /// (+5) and, when the step cleared the floor, an arc (+2). Other nodes (a bazaar, a campfire, a chest, a story) score nothing. One rule for every screen (the WPF and the Linux ones call this
    /// and do not decide it); the PvP wins are NOT added here, they come from the contest. Pure: the same inputs give the same score.
    /// </summary>
    public static PlayerScore ScoreStep(PlayerScore score, EventKind kind, bool floorCleared)
    {
        ArgumentNullException.ThrowIfNull(score);
        if (kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Dungeon or EventKind.Boss) score = score.WonFight();
        if (kind == EventKind.Boss) score = score.WonBoss();
        return floorCleared ? score.ClearedArc() : score;
    }

    /// <summary>The same for a finished step: only a WON fight scores (N-q16, user 2026-12-18: a fled one adds nothing), and a PvP room adds nothing here, because its points come from the round
    /// itself (<see cref="PlayerScore.WonPvP"/>). A question mark that was a fight scores as a fight (N-q17, user 2026-12-18): 1 point, and for an ambush 1 more for each enemy beyond the first
    /// (3 or 4 in all); which fight it was is its roll (<see cref="Mystery.Roll"/>, the same on every computer). What the screens call.</summary>
    public static PlayerScore ScoreStep(PlayerScore score, StepResult step, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (!step.Won || IsPvPRoom(step.Run, node)) return score;
        if (node.Kind == EventKind.Mystery)
            return score with { Fights = score.Fights + (Mystery.Roll(step.Run, node) is { Kind: MysteryKind.Ambush, Enemies: > 1 and var enemies } ? enemies : 1) };
        return ScoreStep(score, node.Kind, Runs.IsFloorCleared(step.Run));
    }
}
