using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// One wizard of a co-op party: their OWN run (school, deck, gear, gold, level, health, reward/bazaar/chest picks) and the name their seat shows. Every
/// player of a party shares the same run <see cref="Run.Seed"/>, <see cref="Run.Arc"/> and <see cref="Run.Map"/> (one map, one run); only the per-player
/// fields differ. Immutable; the net layer (W4) keeps one of these per player and carries the per-player choices. <paramref name="Person"/> is the lobby
/// username shown on the wizard (<see cref="SeatPlan.Person"/>); it must be non-null (empty is allowed, as the solo player's seat uses).
/// </summary>
public sealed record CoopPlayer(Run Run, string Person)
{
    /// <summary>The badge they wear and the plate trim for the school of their run (<see cref="SeatPlan.Badge"/>, <see cref="SeatPlan.Look"/>), from the lobby, so the same on every computer. Only for the eye.</summary>
    public string? Badge { get; init; }
    public string? Look { get; init; }
}

/// <summary>
/// The headless core of a CO-OPERATIVE run (E9 P3): up to <see cref="MaxPlayers"/> players as ONE team take on the SAME run — one map, one seed — with
/// everything else exactly as solo, only compensating for the party with more enemies. Pure and deterministic: the rules a screen/net layer asks for and
/// nothing else — how many enemies a fight seats, the duel plan (the party on side A against the scaled enemies on side B), the path vote with the host's
/// tie-break, each player's own full solo XP and gold, and the knock-out / return / party-down state. There is no transport, no screen and no thread here.
/// <para>
/// CO-OP USES NO BOONS (boons are competitive-only, W1/W2): no seat ever carries boon gear and no economy factor is applied. Every enemy is rolled by
/// <see cref="RunDuels.EnemySeats"/> with the SAME seed purposes as a solo fight (<c>enemyschool{i}</c>, <c>elite{i}</c>, <c>rogue{i}</c>), extended by
/// the seat index, so a party of ONE (<see cref="MinPlayers"/>) seats and plays byte-identically to what a solo run seats today. The +1-per-extra-wizard
/// scaling is the ONLY difference, and it never changes a player's per-fight XP or gold (see <see cref="SoloFightXp"/>).
/// </para>
/// </summary>
public static class RunCoop
{
    /// <summary>[E9 brief] A co-op party is 1 (= solo, byte-identical) to 4 players.</summary>
    public const int MinPlayers = 1, MaxPlayers = 4;

    /// <summary>[E9 brief] The most enemies a co-op fight seats, bosses included: +1 per extra wizard, capped here.</summary>
    public const int MaxEnemies = 4;

    /// <summary>[ours, E9-q banked] The share of their maximum health a knocked-out wizard returns with after the party wins the fight — low, but back in the run.</summary>
    public const double ReturnHealthShare = 0.25;

    private static void CheckSize(int partySize)
    {
        if (partySize < MinPlayers || partySize > MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(partySize), partySize, $"A co-op party is {MinPlayers} to {MaxPlayers} wizards.");
    }

    // ---- enemy scaling: +1 enemy per EXTRA wizard, capped at 4 (bosses too) ----

    /// <summary>
    /// How many enemies a regular co-op PvE fight at this node seats: the solo count (<see cref="RunDuels.EnemyCount"/>, its own seeded "enemycount" roll,
    /// unchanged) plus ONE per extra wizard beyond the first, capped at <see cref="MaxEnemies"/>. A party of one seats exactly the solo count, so the solo
    /// run is unchanged. Deterministic — the only roll is the solo count's, so a given (seed, node, party size) always gives the same number.
    /// </summary>
    public static int EnemyCount(Run shared, MapNode node, int partySize)
    {
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(node);
        CheckSize(partySize);
        return Math.Min(MaxEnemies, RunDuels.EnemyCount(shared, node) + (partySize - 1));
    }

    /// <summary>
    /// How many seats a co-op BOSS fight seats in total: the boss's own seats (<paramref name="bossBaseSeats"/> — the boss and its elite,
    /// <see cref="RunEnemies.BossSeats(ContentPack, Arc, int)"/> against one wizard, which is 2 in Arcs 1 and 2, 1 in Arcs 3 to 5) plus ONE regular enemy per extra wizard, capped at <see cref="MaxEnemies"/>.
    /// A party of one seats exactly the boss and its elite, as solo. The extras are rolled like ordinary regular enemies, seated beside the boss.
    /// </summary>
    public static int BossSeatCount(int bossBaseSeats, int partySize)
    {
        CheckSize(partySize);
        return Math.Min(MaxEnemies, bossBaseSeats + (partySize - 1));
    }

    // ---- the co-op duel plan: the party on side A, the scaled enemies on side B ----

    /// <summary>
    /// The duel of a co-op PvE node (a Duel node or the floor's Boss node): the whole party on side A — each player built from their OWN run (school, exact
    /// level, carried health, worn gear and their own deck), seat 0 first — against the scaled enemies on side B. A Boss node with the floor's boss
    /// characters in the pack seats the boss and its elite plus the extra regulars (<see cref="BossSeatCount"/>); every other node seats
    /// <see cref="EnemyCount"/> regulars. No boon gear is ever added (co-op uses no boons). Deterministic; a party of one is byte-identical to
    /// <see cref="RunDuels.Duel"/>. The shared run fields (seed, arc, node) come from the first player's run.
    /// </summary>
    public static RunDuelPlan CoopDuel(IReadOnlyList<CoopPlayer> party, MapNode node, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        if (party.Count < MinPlayers || party.Count > MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(party), party.Count, $"A co-op party is {MinPlayers} to {MaxPlayers} wizards.");

        var shared = party[0].Run;
        var sideA = party.Select(p => PlayerSeat(p, pack)).ToList();

        // A boss node with the floor's boss characters: the boss and its elite, plus the extra regulars. (A floor without boss content falls through to
        // an ordinary scaled fight, exactly as RunDuels.Duel routes a content-less boss node to Against.)
        if (node.Kind == EventKind.Boss && RunEnemies.BossSeats(pack, Arcs.For(shared.Arc), party.Count) is { } bossIds)
            return CoopBoss(shared, node, pack, bossIds, sideA, party.Count);

        // [W3-q2] A PvPDuel node is an equal match: solo seats the player's side size (1) plain opponent in PvPAlternating (RunDuels.Duel). Co-op seats the
        // party against min(4, 1 + extra wizards) plain opponents, the SAME +1-per-extra rule, so it stays an N-vs-N equal match. Keeps the solo node's XP flag.
        if (node.Kind == EventKind.PvPDuel)
            return CoopAgainst(sideA, shared, node, pack, soloEnemies: 1, RunDuels.EliteChance, DuelFormat.PvPAlternating, party.Count, enemyLevel: null, FightKind.Regular, scalesXp: true);

        int enemies = EnemyCount(shared, node, party.Count);
        var (sideB, elite) = RunDuels.EnemySeats(shared, node, pack, enemies, RunDuels.EliteChance, DuelFormat.PvE);
        var plan = new DuelPlan(DuelFormat.PvE, RunSeeds.For(shared.Seed, shared.Arc, node.Id, "duel"), sideA, sideB) { Level = node.Level, NoMana = shared.ManaOff };
        // A scaled PvE fight keeps the solo Duel node's XP flag; it is not consulted for the per-player payout (SoloFightXp uses the solo plan), but is set so the plan is coherent.
        return RunDuels.Helped(new RunDuelPlan(RunDuels.WithTry(DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false), shared, node, ""), elite) { ScalesXpToHistoricSeats = node.Kind is EventKind.Duel }, shared.Arc, pack);
    }

    private static RunDuelPlan CoopBoss(Run shared, MapNode node, ContentPack pack, IReadOnlyList<string> bossIds, IReadOnlyList<SeatPlan> sideA, int partySize)
    {
        // The boss and its elite are content seats (their deck capped to the node level), boss first; its elite flag is false, every seat beside it is an elite.
        var sideB = bossIds.Select(id => new SeatPlan(pack.CharacterById(id).Build.SchoolId) { Character = id, CardLevelCap = node.Level, ReshuffleWhenEmpty = true }).ToList();     // [N-duel item 13] a run's enemy reshuffles its discard instead of running out
        var elite = bossIds.Select((_, i) => i > 0).ToList();
        // The extras fill up to the count the boss's seats against ONE wizard give (task 5.4: the queen's forms that come for more wizards take their places).
        int extras = Math.Max(0, BossSeatCount(RunEnemies.BossSeats(Arcs.For(shared.Arc), 1).Count, partySize) - bossIds.Count);
        if (extras > 0)
        {
            // The extra regulars seated beside the boss, rolled like ordinary regular enemies, at the seat indices PAST the boss and its elite (so their
            // "enemyschool{i}" / "elite{i}" / "rogue{i}" purposes do not collide with anything — the boss node rolls none of them today).
            var (extraSeats, extraElite) = RunDuels.EnemySeats(shared, node, pack, extras, RunDuels.EliteChance, DuelFormat.PvE, startIndex: bossIds.Count);
            sideB.AddRange(extraSeats);
            elite.AddRange(extraElite);
        }
        var plan = new DuelPlan(DuelFormat.PvE, RunSeeds.For(shared.Seed, shared.Arc, node.Id, "duel"), sideA, sideB) { Level = node.Level, BossCheats = !shared.CheatsOff, NoMana = shared.ManaOff };
        return RunDuels.Helped(new RunDuelPlan(RunDuels.WithTry(DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false), shared, node, ""), elite.ToArray()), shared.Arc, pack);
    }

    // ---- co-op seating of the PvPDuel node and the question-mark fights (W3-q2) ----

    /// <summary>
    /// [W3-q2] The co-op duel of a node that seats the whole party against SCALED enemies/opponents: side A is the party (already built), side B is
    /// <c>min(4, soloEnemies + extra wizards)</c> enemies, rolled by the SAME seed purposes as a solo fight (<see cref="RunDuels.EnemySeats"/>, stage ""). This is
    /// the one +1-enemy-per-extra-wizard rule the whole co-op mode uses, so it covers the PvPDuel node and every question-mark fight. [user 2026-12-21, N-q57] As in a solo run a team duel
    /// brings computer teammates, as many as fill the side up to what a solo player would have there (<paramref name="teamSize"/>; of the first player's level), and an ambush
    /// (<paramref name="ambush"/>) gives everybody of the party an extra starting pip for each enemy after the first. Co-op uses no boons. Deterministic. A PvP/off-level fight stays plain wizards (card-capped), a PvE fight seats the floor's characters.
    /// </summary>
    private static RunDuelPlan CoopAgainst(IReadOnlyList<SeatPlan> sideA, Run shared, MapNode node, ContentPack pack, int soloEnemies, double eliteChance,
        DuelFormat format, int partySize, int? enemyLevel, FightKind kind, bool scalesXp, string stage = "", int teamSize = 0, bool ambush = false)
    {
        int enemies = Math.Min(MaxEnemies, soloEnemies + (partySize - 1));
        if (ambush) sideA = sideA.Select(s => s with { ExtraStartingPips = Math.Max(0, enemies - 1) }).ToArray();
        sideA = sideA.Concat(RunDuels.Teammates(shared, node, Math.Min(teamSize, MaxPlayers) - partySize, stage)).ToArray();
        int level = enemyLevel ?? node.Level;
        // [W8] stage names the fight of an event with several (a dungeon's :regular/:elite/:miniboss), added to every seed purpose exactly as the solo RunDuels.Against does, so a
        // party of ONE reuses the SAME seeded draws as solo and is byte-identical. Default "" (the PvPDuel node, the question-mark fights) leaves every purpose unchanged.
        var (sideB, elite) = RunDuels.EnemySeats(shared, node, pack, enemies, eliteChance, format, stage, enemyLevel, kind);
        var plan = new DuelPlan(format, RunSeeds.For(shared.Seed, shared.Arc, node.Id, "duel" + stage), sideA, sideB) { Level = level, NoMana = shared.ManaOff };
        // A PvP (or off-level) opponent holds only cards up to the fight's level, exactly as the solo Against deals them; a PvE enemy is dealt as usual.
        var dealt = RunDuels.WithTry(DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false, format == DuelFormat.PvPAlternating ? level : null), shared, node, stage);
        return RunDuels.Helped(RunDuels.Geared(new RunDuelPlan(dealt, elite) { ScalesXpToHistoricSeats = scalesXp }, shared, node, pack), shared.Arc, pack);
    }

    /// <summary>
    /// [W8] One fight of a co-op DUNGEON (<paramref name="fightIndex"/> 0, 1 or 2), the co-op analogue of the solo <see cref="RunEvents.DungeonFights"/>: the whole party on side A
    /// against the scaled enemies of that fight — regular enemies (0), elites (1, every seat), one miniboss (2; the seats that come for more players are regular enemies, user 2026-12-22) — each rolled with the SAME seed purposes and stages
    /// (<c>:regular</c>, <c>:elite</c>, <c>:miniboss</c>) the solo dungeon uses, so a party of ONE is byte-identical to <see cref="RunEvents.DungeonFights"/>[fightIndex]. The regular and
    /// elite fights seat <see cref="EnemyCount"/> (the solo count + one per extra wizard, capped at <see cref="MaxEnemies"/>); the miniboss scales from one the same +1-per-extra way
    /// (as the question-mark miniboss does). The regular/elite fights keep the historic-XP seat flag. Each fight's side A is built from the party's CURRENT runs, so carried health
    /// flows from fight to fight exactly as solo. Deterministic. Throws for an index outside 0..2.
    /// </summary>
    public static RunDuelPlan CoopDungeonFight(IReadOnlyList<CoopPlayer> party, MapNode node, ContentPack pack, int fightIndex)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        if (party.Count < MinPlayers || party.Count > MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(party), party.Count, $"A co-op party is {MinPlayers} to {MaxPlayers} wizards.");

        var shared = party[0].Run;
        var sideA = party.Select(p => PlayerSeat(p, pack)).ToList();
        int enemies = RunDuels.EnemyCount(shared, node);     // the solo regular/elite seat count; CoopAgainst adds +1 per extra wizard
        return fightIndex switch
        {
            0 => CoopAgainst(sideA, shared, node, pack, enemies, 0.0, DuelFormat.PvE, party.Count, null, FightKind.Regular, scalesXp: true, stage: ":regular"),
            1 => CoopAgainst(sideA, shared, node, pack, enemies, 1.0, DuelFormat.PvE, party.Count, null, FightKind.Regular, scalesXp: true, stage: ":elite"),
            2 => CoopAgainst(sideA, shared, node, pack, 1, 0.0, DuelFormat.PvE, party.Count, null, FightKind.Miniboss, scalesXp: false, stage: ":miniboss"),
            _ => throw new ArgumentOutOfRangeException(nameof(fightIndex), fightIndex, "A dungeon has three fights, 0 to 2."),
        };
    }

    /// <summary>[W8] How many fights a dungeon has (the solo <see cref="RunEvents.DungeonFights"/> count), so the net layer sequences them without hardcoding the number.</summary>
    public const int DungeonFightCount = 3;

    /// <summary>
    /// [W3-q2] The co-op duel of a question-mark node whose outcome (<see cref="Mystery.Roll"/>, shared by the whole party: it is one seeded roll of the shared run)
    /// is a FIGHT: the party on side A against the scaled enemies of the outcome. Team and Ambush seat the floor's characters (PvE), PvP one plain wizard a wizard-level
    /// (<see cref="MysteryOutcome.WizardLevel"/>, PvPAlternating), Miniboss one miniboss of the floor and regular enemies beside it (never elite). The enemy count is the outcome's solo base plus one per
    /// extra wizard (capped at <see cref="MaxEnemies"/>), via <see cref="CoopAgainst"/>. Event and Story are not fights of their own and throw, as <see cref="RunDuels.ForMystery"/>
    /// does (an Event node is replayed as its own <see cref="MysteryOutcome.Event"/> kind — a Duel/PvPDuel then routes through <see cref="CoopDuel"/>). Deterministic.
    /// </summary>
    public static RunDuelPlan CoopForMystery(IReadOnlyList<CoopPlayer> party, MapNode node, ContentPack pack, MysteryOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(outcome);
        if (party.Count < MinPlayers || party.Count > MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(party), party.Count, $"A co-op party is {MinPlayers} to {MaxPlayers} wizards.");

        var shared = party[0].Run;
        var sideA = party.Select(p => PlayerSeat(p, pack)).ToList();
        return outcome.Kind switch
        {
            MysteryKind.Team => CoopAgainst(sideA, shared, node, pack, outcome.TeamSize, RunDuels.EliteChance, DuelFormat.PvE, party.Count, null, FightKind.Regular, scalesXp: false, teamSize: outcome.TeamSize),
            MysteryKind.Ambush => RunDuels.Eased(CoopAgainst(sideA, shared, node, pack, outcome.Enemies, RunDuels.EliteChance, DuelFormat.PvE, party.Count, null, FightKind.Regular, scalesXp: false, ambush: true), pack),
            MysteryKind.PvP => CoopAgainst(sideA, shared, node, pack, 1, RunDuels.EliteChance, DuelFormat.PvPAlternating, party.Count, outcome.WizardLevel, FightKind.Regular, scalesXp: false),
            MysteryKind.Miniboss => CoopAgainst(sideA, shared, node, pack, 1, 0.0, DuelFormat.PvE, party.Count, null, FightKind.Miniboss, scalesXp: false),
            _ => throw new ArgumentException($"A '{outcome.Kind}' outcome is not a fight of its own.", nameof(outcome)),
        };
    }

    /// <summary>One party player's side-A seat, built from their own run exactly as the solo player's seat is (school, carried health and mana, exact level, worn gear
    /// and their own deck), but with their own <see cref="CoopPlayer.Person"/> and NO boon gear (co-op uses no boons). With an empty person, it is identical to a solo Duel seat.</summary>
    internal static SeatPlan PlayerSeat(CoopPlayer player, ContentPack pack)
    {
        var run = player.Run;
        return new SeatPlan(run.School, player.Person)
        {
            Deck = Runs.DeckForPack(run, pack),
            Level = run.Level,
            StartHealth = run.Health,
            StartMana = run.Mana,
            GearIds = RunGear.WornIds(run, pack),
            ItemCardsOff = RunGear.ItemsOff(run),
            Badge = player.Badge, Look = player.Look,
        };
    }

    // ---- the path vote: the party picks the next place, the host breaks a tie ----

    /// <summary>
    /// The map node the party moves to next, voted on. <paramref name="legalNodes"/> is the ids the party may enter now (<see cref="Runs.NextNodes"/>, in
    /// their order); <paramref name="votes"/> maps each player's lobby id to the node id they voted for (only votes for a legal node count). The node with
    /// the most votes wins; a TIE is broken by the HOST (<paramref name="hostId"/>): if the host voted for one of the tied nodes, that one wins, otherwise
    /// the lowest-id tied node (a deterministic fallback for a host who did not vote for a tied node). Pure and deterministic — no seed, no roll — so every
    /// computer agrees. Throws if <paramref name="legalNodes"/> is empty (there is nowhere to go).
    /// </summary>
    public static int ResolvePathVote(IReadOnlyList<int> legalNodes, IReadOnlyDictionary<int, int> votes, int hostId)
    {
        ArgumentNullException.ThrowIfNull(legalNodes);
        ArgumentNullException.ThrowIfNull(votes);
        if (legalNodes.Count == 0) throw new ArgumentException("The party has no node to move to.", nameof(legalNodes));

        var tally = legalNodes.ToDictionary(n => n, _ => 0);
        foreach (int nodeId in votes.Values)
            if (tally.ContainsKey(nodeId)) tally[nodeId]++;

        int most = tally.Values.Max();
        var tied = legalNodes.Where(n => tally[n] == most).ToList();     // legalNodes' own order, so the fallback is stable
        if (tied.Count == 1) return tied[0];
        // The host breaks the tie with their own vote, if it is one of the tied; otherwise the lowest-id tied node.
        if (votes.TryGetValue(hostId, out int hostVote) && tied.Contains(hostVote)) return hostVote;
        return tied.Min();
    }

    // ---- knock-out and return: back after a won fight at low health; the run ends only when the whole party is down ----

    /// <summary>The health a knocked-out wizard returns with after the party wins a fight: <see cref="ReturnHealthShare"/> of their maximum (rounded half
    /// away from zero), at least 1. Low, but enough to fight on.</summary>
    public static int ReturnHealth(int maxHealth) =>
        Math.Max(1, (int)Math.Round(maxHealth * (decimal)ReturnHealthShare, MidpointRounding.AwayFromZero));

    /// <summary>The whole party is knocked out — every wizard's health is 0 or below — so the co-op run ends. False while at least one wizard still stands
    /// (a won fight). An empty list is not "down" (there is no party). Pure.</summary>
    public static bool PartyDown(IReadOnlyList<int> healths)
    {
        ArgumentNullException.ThrowIfNull(healths);
        return healths.Count > 0 && healths.All(h => h <= 0);
    }

    /// <summary>
    /// Each player's health going into the NEXT fight after the party WON this one: a knocked-out wizard (post-fight health 0 or below) is back at
    /// <see cref="ReturnHealth"/> of their maximum; a wizard still standing keeps their post-fight health. In the order given. Precondition: the party won
    /// (not <see cref="PartyDown"/>) — a won fight is why a knocked-out wizard returns; if the whole party is down the run is over and this is not called.
    /// Pure and deterministic.
    /// </summary>
    public static IReadOnlyList<int> HealthsAfterWonFight(IReadOnlyList<(int Post, int Max)> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        return players.Select(p => p.Post > 0 ? p.Post : ReturnHealth(p.Max)).ToArray();
    }

    // ---- XP and gold: each player gets EXACTLY a solo player's, never split and never scaled by the enemy count ----

    /// <summary>
    /// The SOLO fight's XP values for this node — the flat event XP (<see cref="Runs.EventXp"/>) and the per-enemy XP of a SOLO plan
    /// (<see cref="Runs.EnemyXp"/> of <see cref="RunDuels.Duel"/>, i.e. a party of one). The net layer awards EACH surviving player these exact numbers
    /// through <see cref="RunEvents.AfterDuel"/>, so every player gains exactly what a solo player would (nothing split, nothing scaled down). It must be
    /// the SOLO numbers, not the scaled co-op plan's: the co-op plan's extra enemies would inflate the gold (paid per seated enemy) and, at a boss, the XP
    /// (a boss node does not rescale its enemy XP to a historic total). Deterministic. This is how the brief's "each player gets a solo player's XP and
    /// gold, and the enemy scaling must not change it" is met.
    /// </summary>
    public static (long EventXp, IReadOnlyList<long> EnemyXp) SoloFightXp(Run shared, MapNode node, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        var solo = RunDuels.Duel(shared, node, pack);
        return (Runs.EventXp(node), Runs.EnemyXp(pack, solo));
    }
}
