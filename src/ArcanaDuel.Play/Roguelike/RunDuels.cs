using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>A duel of a run: the plan, and for each enemy of side B (in order) whether the slot rolled an elite. A seat with a content character (C6) is that
/// character; the flag then says which kind of character the slot asked for (an elite seat is an elite character).</summary>
public sealed record RunDuelPlan(DuelPlan Plan, IReadOnlyList<bool> EnemyElite)
{
    /// <summary>[E1/U12 XP1, user ruling 2026-12-11] True for any roguelike fight whose seat count came from <see cref="RunDuels.EnemyCount"/> (the PvE Duel node, the PvPDuel node,
    /// and a dungeon's regular and elite fights). Since that count can differ from the historic XP seat divisor (<see cref="RunDuels.EnemyCountByLevel"/>), <see cref="Runs.EnemyXp"/>
    /// rescales each enemy's XP so the FIGHT TOTAL stays what it paid before GD/U12 whatever the actual count. False (no rescale) for boss, ambush, miniboss, team and the dungeon
    /// miniboss, whose counts GD/U12 did not change.</summary>
    public bool ScalesXpToHistoricSeats { get; init; }
}

/// <summary>
/// Turns a step of a run into a <see cref="DuelPlan"/>. The player's seat takes the run's school, exact level, health and deck; the enemies are computer
/// wizards of the node's level, or, in a floor that has its enemies in the card file (<see cref="RunEnemies"/>), those characters (C6): a regular seat is a regular
/// character, an elite seat an elite one, a miniboss a miniboss, and the boss node seats the floor's boss. A PvP opponent is always a plain wizard (ruling CV).
/// The Sandbox options are never read: no wizard stats, no Fast PvP, no pet places. Every roll comes from <see cref="RunSeeds.For"/>, so the same run and node
/// always give the same plan.
/// </summary>
public static class RunDuels
{
    /// <summary>[user] Historic single two-enemy threshold (P1 Wave 3: moved from 10 to 20). Since E1/U12 the ACTUAL number of enemies in a fight comes from <see cref="EnemyCount"/>
    /// (1-14 one, 15-30 one-or-two 50/50, &gt;30 two). This constant now governs only the XP SEAT DIVISOR (<see cref="EnemyCountByLevel"/>): the per-enemy XP keeps dividing the
    /// level's XP by this historic level rule, so every authored character XP, <see cref="Runs.EliteXp"/> and campfire/story XP stay byte-identical to before.</summary>
    public const int TwoEnemiesFromLevel = 20;

    /// <summary>[ours] The chance that an enemy slot is an elite.</summary>
    public const double EliteChance = 0.08;

    /// <summary>The historic level-based seat count (one below <see cref="TwoEnemiesFromLevel"/>, two from it). Used ONLY as the XP divisor in <see cref="Runs.FormulaXp"/> so XP
    /// numbers are unchanged by E1/U12; it is NOT the number of enemies a fight seats (that is <see cref="EnemyCount"/>).</summary>
    internal static int EnemyCountByLevel(int level) => level < TwoEnemiesFromLevel ? 1 : 2;

    /// <summary>[user, E1/U12] How many enemies a regular PvE duel at this node has (a PvPDuel node no longer draws it, E2b/U39: it seats the player's side size): levels 1-14 one enemy, levels 15-30 one OR two at 50/50, levels above 30 always two.
    /// The 50/50 is a SEEDED roll of our own (purpose "enemycount"), independent of the duel's <see cref="IRandom"/> and deterministic per run and node, so the same (seed, arc, node)
    /// always gives the same count and no existing roll shifts. (Boss and ambush nodes seat their own counts and never call this.)</summary>
    public static int EnemyCount(Run run, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        if (node.Level <= 14) return 1;
        if (node.Level > 30) return 2;
        return new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, "enemycount")).NextDouble() < 0.5 ? 1 : 2;
    }

    /// <summary>The duel of a Duel or PvPDuel node. [E9] A <paramref name="boon"/> of B11 Marked doubles the elite chance (clamped to [0,1]); a STAT boon (G1-G7, B1-B6) is added to the
    /// player's seat as hidden gear (<see cref="BoonGear"/>, PvE only); null = the plain <see cref="EliteChance"/> and no boon gear, so the solo path is byte-identical.</summary>
    public static RunDuelPlan Duel(Run run, MapNode node, ContentPack pack, Boon? boon = null) =>
        Duel(run, node, pack, Math.Clamp(EliteChance * Boons.EliteChanceFactor(boon), 0.0, 1.0), boon);

    /// <summary>The fight with the badge and the plate trim this player wears, at their own seat, as in an ordinary duel (<see cref="DuelChoices.PlayerBadge"/>). Only for the eye: nothing in the duel reads them.</summary>
    public static RunDuelPlan Dressed(RunDuelPlan fight, Player? player)
    {
        if (player is null) return fight;
        var me = fight.Plan.SideA[0];
        me = me with { Badge = Badges.Worn(player)?.Name, Look = me.School is { } school ? Badges.WornLook(player, school)?.Id : null };
        return fight with { Plan = fight.Plan with { SideA = fight.Plan.SideA.Skip(1).Prepend(me).ToArray() } };
    }

    /// <summary>[user, E2b/U39] The size of the player's side at a roguelike PvP node: the player alone (<see cref="Against"/> seats no teammates for a node duel). A PvPDuel node seats
    /// exactly this many opponents, so it is always an equal match (N-vs-N) and never draws <see cref="EnemyCount"/>.</summary>
    private const int PlayerSideSize = 1;

    internal static RunDuelPlan Duel(Run run, MapNode node, ContentPack pack, double eliteChance, Boon? playerBoon = null) =>
        node.Kind == EventKind.Boss && Boss(run, node, pack, playerBoon) is { } boss ? boss
            // [E1/U12 XP1] A PvE Duel seats the seed-variable EnemyCount, so its XP is rescaled to the historic total (ScalesXpToHistoricSeats) or the fight's total would be seed-dependent.
            // [E2b/U39] A PvPDuel seats the player's side size (an equal match, 1 at a plain node) and does NOT draw EnemyCount; it keeps ScalesXpToHistoricSeats so the fight's XP TOTAL is
            // still what XP1 gives (the plain wizards pay FormulaXp, in the model) although the seats dropped. Its "enemycount" seed purpose is simply no longer drawn.
            : Against(run, node, pack, node.Kind == EventKind.PvPDuel ? PlayerSideSize : EnemyCount(run, node), eliteChance, node.Kind == EventKind.PvPDuel ? DuelFormat.PvPAlternating : DuelFormat.PvE, playerBoon: playerBoon)
                with { ScalesXpToHistoricSeats = node.Kind is EventKind.Duel or EventKind.PvPDuel };

    /// <summary>[E9] The hidden gear a stat boon adds to the player's PvE seat (<see cref="SeatPlan.ExtraGear"/>), or null for an economy / PvP / no boon. The MaxHealth-% base is the run's
    /// max incl. worn gear (<see cref="RunGear.MaxHealth"/>, E9-q7). A single piece in a one-item list; the aggregator sums it with the worn gear.</summary>
    private static IReadOnlyList<Gear>? BoonGear(Run run, Boon? playerBoon) =>
        Boons.StatGear(playerBoon, RunGear.MaxHealth(run)) is { } g ? new[] { g } : null;

    /// <summary>The duel of a floor's boss node: the floor's boss and the elite beside it (<see cref="RunEnemies.BossSeats(Arc, int)"/>), PvE, at the node's level (the characters
    /// have their own). Null when the floor has no boss characters in the pack.</summary>
    internal static RunDuelPlan? Boss(Run run, MapNode node, ContentPack pack, Boon? playerBoon = null)
    {
        if (RunEnemies.BossSeats(pack, Arcs.For(run.Arc), 1) is not { } seats) return null;
        // [E9] A row-15 boon covers the arc's boss, so the player's boss seat carries its stat gear (PvE); null = unchanged.
        var sideA = new List<SeatPlan> { new(run.School, "") { Deck = Runs.DeckForPack(run, pack), Level = run.Level, StartHealth = run.Health, StartMana = run.Mana, GearIds = RunGear.WornIds(run, pack), ItemCardsOff = RunGear.ItemsOff(run), ExtraGear = BoonGear(run, playerBoon) } };
        // [P1 note 3] The boss and its elite field only cards at or below the node level (their own boss spells excepted): the boss node is always above level 1, so never exempt.
        var sideB = seats.Select(id => new SeatPlan(pack.CharacterById(id).Build.SchoolId) { Character = id, CardLevelCap = node.Level, ReshuffleWhenEmpty = true }).ToList();     // [N-duel item 13] a run's enemy reshuffles its discard instead of running out
        var plan = new DuelPlan(DuelFormat.PvE, RunSeeds.For(run.Seed, run.Arc, node.Id, "duel"), sideA, sideB) { Level = node.Level, BossCheats = !run.CheatsOff, NoMana = run.ManaOff };
        // The boss is the first seat; every seat beside it is an elite.
        return Helped(new RunDuelPlan(WithTry(DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false), run, node, ""), seats.Select((_, i) => i > 0).ToArray()), run.Arc, pack);
    }

    /// <summary>
    /// [N-duel item 1] The plan of a fight with the in-duel dice of its TRY. <see cref="Run.FightTries"/> counts the fights of this node started so far (the one being planned included): the first
    /// start (count 0 or 1) returns <paramref name="dealt"/> itself, so it rolls EXACTLY as before; a later start of a node that was left unfinished (the window closed, a crash, a co-op resume)
    /// gets the seed purpose <c>"duel" + stage + "#" + (count - 1)</c> instead, so the same node does not roll the same dice (the same second spell fizzling again). ONLY <see cref="DuelPlan.Seed"/>
    /// changes, and it is swapped in AFTER the decks are dealt (<see cref="DuelSetup.DealRandomDecks"/> reads the seed too), so the node keeps its enemies, their decks and its level: the
    /// enemy schools, elites and characters come from their own seed purposes, which are not touched.
    /// </summary>
    internal static DuelPlan WithTry(DuelPlan dealt, Run run, MapNode node, string stage)
    {
        int tries = run.FightTries.GetValueOrDefault(node.Id);
        return tries <= 1 ? dealt : dealt with { Seed = RunSeeds.For(run.Seed, run.Arc, node.Id, "duel" + stage + "#" + (tries - 1)) };
    }

    /// <summary>The duel against <paramref name="enemies"/> computer wizards of the node's level (also for the later events that need another number).
    /// An elite replaces its slot: the seat count is always <paramref name="enemies"/>. <paramref name="stage"/> is added to every seed purpose: it
    /// is empty for the node's own duel and names the fight of an event with several (a dungeon), so they do not all roll the same wizards.
    /// In a floor with its enemies in the card file (C6), a PvE fight against the node's level seats characters of the floor: <see cref="FightKind.Miniboss"/> a miniboss,
    /// else each seat a regular or, where its slot rolled an elite, an elite (<see cref="RunEnemies.Pick"/>, its own seed purpose <c>rogue{i}{stage}</c>). The rolls of the
    /// school, the elite flag, the teammates and the duel are the same as before, so nothing else in the plan moves. A PvP fight and a fight at another level
    /// (<paramref name="enemyLevel"/>) stay plain wizards.</summary>
    internal static RunDuelPlan Against(Run run, MapNode node, ContentPack pack, int enemies, double eliteChance, DuelFormat format, string stage = "",
        int teammates = 0, int? enemyLevel = null, FightKind kind = FightKind.Regular, int playerExtraPips = 0, Boon? playerBoon = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);

        // [E1/U30] playerExtraPips > 0 only for an ambush (enemies-1): every other fight leaves the player seat at 0 and so unchanged.
        // [E9] playerBoon's stat gear (BoonGear) is added to the player's PvE seat; null = no boon gear, so the solo path is byte-identical.
        var sideA = new List<SeatPlan> { new(run.School, "") { Deck = Runs.DeckForPack(run, pack), Level = run.Level, StartHealth = run.Health, StartMana = run.Mana, GearIds = RunGear.WornIds(run, pack), ItemCardsOff = RunGear.ItemsOff(run), ExtraStartingPips = playerExtraPips, ExtraGear = BoonGear(run, playerBoon) } };
        // Teammates (a team duel): computer wizards of the PLAYER's level on side A after the player (place 1 on), each school rolled apart ("mateschool{j}")
        // from the enemies' ("enemyschool{i}"). Full health, a deck dealt below like an enemy's. The player is always seat 0.
        sideA.AddRange(Teammates(run, node, teammates, stage));
        // The enemies are of the node's level unless an event names another (the PvP wizard of a question mark).
        int level = enemyLevel ?? node.Level;
        // [E9] The side-B enemy seats, rolled from the seed. Extracted into EnemySeats so the co-op mode (RunCoop) reuses the SAME rolls and seed
        // purposes, extended by seat index. With startIndex 0 the rolls and order are exactly as before, so the solo path is byte-identical.
        var (sideB, elite) = EnemySeats(run, node, pack, enemies, eliteChance, format, stage, enemyLevel, kind);

        // The sandbox is left at its defaults on purpose: Stats null, FastPvP false, PetPlaces false.
        var plan = new DuelPlan(format, RunSeeds.For(run.Seed, run.Arc, node.Id, "duel" + stage), sideA, sideB) { Level = level, NoMana = run.ManaOff };
        // Random decks for the computers only (enemies, and teammates of a team duel): the player's seat has a person, and "no" keeps it as the run has it.
        // The plain wizards of a PvP event (a PvPDuel node, a question mark's PvP wizard) hold only cards up to the event's level (P1 note 2); PvE enemies are dealt as before.
        return Helped(Geared(new RunDuelPlan(WithTry(DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false, format == DuelFormat.PvPAlternating ? level : null), run, node, stage), elite), run, node, pack), run.Arc, pack);
    }

    /// <summary>The computer teammates of a team duel, for a solo run and for a party (<see cref="RunCoop"/>).</summary>
    internal static IEnumerable<SeatPlan> Teammates(Run run, MapNode node, int count, string stage = "")
    {
        for (int j = 0; j < count; j++)
        {
            double mate = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"mateschool{j}{stage}")).NextDouble();
            yield return new SeatPlan(DuelSetup.Schools[(int)(mate * DuelSetup.Schools.Count)]) { Level = run.Level };
        }
    }

    /// <summary>
    /// [E9] The side-B enemy seats of a fight and their elite flags, rolled from the seed, in order. This is the exact enemy-rolling loop <see cref="Against"/>
    /// has always used, pulled out so the CO-OP mode (<see cref="RunCoop"/>) can seat its scaled enemies with the SAME seed purposes
    /// (<c>enemyschool{i}{stage}</c>, <c>elite{i}{stage}</c>, <c>rogue{i}{stage}</c>) extended by the seat index. <paramref name="startIndex"/> is the first
    /// seat index (0 for a whole fight; a boss co-op fight seats its extra regulars at the index past the boss and its elite). The seat index is used only
    /// in the seed purpose and never in the roll value, so a given (seed, node, index) always gives the same seat. <paramref name="enemies"/> seats are rolled.
    /// A PvE fight (not at another level) seats the floor's roguelike characters (<see cref="RunEnemies.Pick"/>); a PvP or off-level fight stays plain wizards.
    /// </summary>
    internal static (List<SeatPlan> Seats, List<bool> Elite) EnemySeats(Run run, MapNode node, ContentPack pack, int enemies, double eliteChance,
        DuelFormat format, string stage = "", int? enemyLevel = null, FightKind kind = FightKind.Regular, int startIndex = 0)
    {
        int level = enemyLevel ?? node.Level;
        var sideB = new List<SeatPlan>();
        var elite = new List<bool>();
        var seated = new List<string>();
        bool real = format == DuelFormat.PvE && enemyLevel is null;     // a PvP opponent stays a plain wizard
        // [V12, user 2026-12-16] The FIRST fight of a run (row 1) always seats the arc's fixed 55 HP level-1 enemy (Arc 1's Wandering Dust Bunny) in EVERY seat - co-op
        // scaled seats too - and never an elite. This is gated on the arc actually HAVING that enemy (RunEnemies.FirstFightEnemy): a floor without it (Arcs 2-5, a
        // content-less pack, or a higher start level whose band-1/55 HP regular is absent) returns null and keeps its ordinary seating AND elite flag fully unchanged (F-q22).
        var firstFight = real && node.Row == 1 ? RunEnemies.FirstFightEnemy(pack, run.Arc) : null;
        for (int s = 0; s < enemies; s++)
        {
            int i = startIndex + s;
            double school = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"enemyschool{i}{stage}")).NextDouble();
            var seat = new SeatPlan(DuelSetup.Schools[(int)(school * DuelSetup.Schools.Count)]) { Level = level };
            bool isElite = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"elite{i}{stage}")).NextDouble() < eliteChance;
            // The enemyschool / elite / rogue rolls are STILL drawn for every seat (below), so the pinned roll order is untouched (no roll added, dropped or reordered) and,
            // because each is an INDEPENDENT FNV seed (RunSeeds.For per purpose, no shared stream), overriding row 1's outcome shifts no other node's draws. Off row 1
            // (firstFight is null), every value stands exactly as before.
            if (firstFight is not null) isElite = false;                 // the fixed first enemy is a regular
            elite.Add(isElite);
            if (real)
            {
                double roll = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"rogue{i}{stage}")).NextDouble();
                if (firstFight is { } firstId)
                {
                    // [V12] Every row-1 seat is the fixed 55 HP enemy directly (repeats intended, so co-op seats it in every slot); NOT added to `seated`, bypassing Pick.
                    // The rogue roll above is still drawn (independent seed) but unused here. [P1 note 3] Row-1 nodes (level 1) are EXEMPT from the card-level cap, as C8.
                    seat = new SeatPlan(pack.CharacterById(firstId).Build.SchoolId) { Character = firstId, CardLevelCap = level > 1 ? level : null };
                }
                else
                {
                    var wanted = kind == FightKind.Miniboss && i == 0 ? RoguelikeKind.Miniboss :      // [user 2026-12-22] one miniboss a fight; whoever comes with more players is a regular
                        isElite ? RoguelikeKind.Elite : RoguelikeKind.Regular;
                    if (RunEnemies.Pick(pack, run.Arc, level, wanted, roll, seated) is { } id)
                    {
                        seated.Add(id);
                        // [P1 note 3] A PvE enemy character fields only cards at or below the fight's level, like the player's deck; row-1 nodes (level 1) are EXEMPT so row 1 is as C8.
                        // [user 2026-12-20] A pick seated below its band (the last rows, RunEnemies.Pick) keeps its whole deck: its cards are capped at its own level instead.
                        var c = pack.CharacterById(id);
                        int cap = RunEnemies.OnTheLastRows(run.Arc, level) && c.Roguelike!.LastRows ? Math.Max(level, c.Build.Level) : level;
                        seat = new SeatPlan(c.Build.SchoolId) { Character = id, CardLevelCap = cap > 1 ? cap : null };
                    }
                }
            }
            // [N-duel item 13, user 2026-12-18 N-q5] Every PvE roguelike enemy seat (solo or co-op: RunCoop reuses this) reshuffles its discard when its deck runs dry. A PvP opponent stays unflagged
            // (out of cards is a loss, as before): never running out would strengthen the computer in PvP, which only the user may order. After the rolls above: no roll moves.
            sideB.Add(seat with { ReshuffleWhenEmpty = format == DuelFormat.PvE });
        }
        return (sideB, elite);
    }

    /// <summary>[user 2026-12-18, measured] The health of the enemies of an ambush one player faces alone, in percent: 60 when there are three, 40 when there are four, or what the website's
    /// pool file says (<see cref="AmbushEase"/>). Two or fewer are not eased.</summary>
    internal static int AmbushHealthPercent(int enemies, AmbushEase ease) => enemies >= 4 ? ease.FourHealth : enemies == 3 ? ease.ThreeHealth : 100;

    /// <summary>[user 2026-12-18] An ambush for ONE player: every enemy has less health (<see cref="AmbushHealthPercent"/>) and gains a pip only every other round (unless the pool file of <paramref name="pack"/> says otherwise). Nothing is rolled, so the enemies, their
    /// decks and the duel's dice are the ones they were; XP and gold go by the enemies, not by their health. A party of two or more gets no easing.</summary>
    internal static RunDuelPlan Eased(RunDuelPlan ambush, ContentPack pack)
    {
        if (ambush.Plan.SideA.Count != 1 || ambush.Plan.SideB.Count < 3) return ambush;
        var ease = RunPools.Of(pack)?.Ambush ?? AmbushEase.BuiltIn;
        int percent = AmbushHealthPercent(ambush.Plan.SideB.Count, ease);
        return ambush with { Plan = ambush.Plan with { SideB = ambush.Plan.SideB.Select(seat => seat with { HealthPercent = Math.Min(percent, seat.HealthPercent), SlowPips = ease.SlowPips }).ToArray() } };
    }

    /// <summary>[user 2026-12-23] How many pieces more or fewer than the player across from them a computer wizard of a run's PvP fight may wear: 6 to 8 against all eight, 2 to 6 against four.</summary>
    internal const int RivalPiecesApart = 2;

    /// <summary>[user 2026-12-22, 2026-12-23] The computer wizards of a PvP fight wear gear like the players'. How many pieces is drawn round the number the player across from them wears
    /// (<see cref="RivalPiecesApart"/>, every number in the range as likely), the slots that player wears first. Each is like the player's piece there (<see cref="LikePiece"/>); one in a slot the player
    /// leaves empty is like another piece of theirs, or a common one of the player's level if they wear none. Its own seeds (<c>rivalgear{i}</c>), so nothing else moves.</summary>
    internal static RunDuelPlan Geared(RunDuelPlan fight, Run run, MapNode node, ContentPack pack)
    {
        var plan = fight.Plan;
        if (plan.Format == DuelFormat.PvE) return fight;
        SeatPlan Dressed(SeatPlan seat, int i)
        {
            if (seat.School is not { } school || i >= plan.SideA.Count) return seat;
            var worn = (plan.SideA[i].GearIds ?? Array.Empty<string>()).Select(pack.GearById).ToArray();
            var dice = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"rivalgear{i}"));
            int fewest = Math.Max(0, worn.Length - RivalPiecesApart), most = Math.Min(RunGear.Slots.Count, worn.Length + RivalPiecesApart);
            int pieces = fewest + (int)(dice.NextDouble() * (most - fewest + 1));
            var ids = RunGear.Slots.Select((slot, at) =>
                {
                    double order = dice.NextDouble(), roll = dice.NextDouble(), other = dice.NextDouble();      // always three, so a slot never moves the rolls of the next
                    var mine = worn.FirstOrDefault(g => g.Slot == slot);
                    var like = mine ?? (worn.Length > 0 ? worn[(int)(other * worn.Length)] : null);
                    return (At: at, Empty: mine is null, Order: order, Piece: LikePiece(pack, school, slot, like?.Level ?? plan.SideA[i].Level ?? run.Level, like?.SchoolOnly ?? false, like?.Tier ?? GearTier.Common, roll));
                })
                .Where(p => p.Piece is not null).OrderBy(p => p.Empty).ThenBy(p => p.Order).Take(pieces).OrderBy(p => p.At).Select(p => p.Piece!.Id).ToArray();
            return ids.Length > 0 ? seat with { GearIds = ids } : seat;
        }
        return fight with { Plan = plan with { SideB = plan.SideB.Select(Dressed).ToArray() } };
    }

    /// <summary>A piece for this slot of a wizard of <paramref name="school"/>: of this level or the nearest below that the pools have, for one school or for every school and as rare as asked
    /// if there is such a piece. null = the pools have nothing for the slot. <paramref name="roll"/> (0 up to but not including 1) picks among them.</summary>
    private static Gear? LikePiece(ContentPack pack, string school, string slot, int level, bool schoolOnly, GearTier tier, double roll)
    {
        for (int at = level; at >= 1; at = at / Rewards.PackBand * Rewards.PackBand - 1)
        {
            var there = RunGear.Pool(pack, school, at).Where(g => g.Slot == slot && g.Level <= level).ToArray();
            if (there.Length == 0) continue;
            foreach (var alike in new Func<Gear, bool>[] { g => g.SchoolOnly == schoolOnly && g.Tier == tier, g => g.SchoolOnly == schoolOnly, _ => true })
                if (there.Where(alike).ToArray() is { Length: > 0 } some) return some[(int)(roll * some.Length)];
        }
        return null;
    }

    /// <summary>[user 2026-12-22] The enemies of a PvE fight have less health when fewer than four wizards face them (computer teammates count: they fight too), as <see cref="SmallPartyHelp"/> or the
    /// website's pool file says. An enemy with a base health of <see cref="SmallPartyHelp.FullHealthUpTo"/> or less keeps all of it. Nothing is rolled, and XP and gold go by the enemies, not by their
    /// health. Every builder of a run's fight, solo and co-op, ends here; a fight between wizards (PvP) is left alone.</summary>
    internal static RunDuelPlan Helped(RunDuelPlan fight, int floor, ContentPack pack)
    {
        var plan = fight.Plan;
        if (plan.Format != DuelFormat.PvE) return fight;
        var help = RunPools.Of(pack)?.SmallParty ?? SmallPartyHelp.BuiltIn;
        int share = help.Share(plan.SideA.Count, plan.SideA.Max(s => s.Level ?? plan.Level), floor);
        if (share >= 100) return fight;
        bool Small(SeatPlan seat) => seat.Character is not null && Careers.CareerFoes.Seated(pack, seat).Build.BaseMaxHealth <= help.FullHealthUpTo;
        return fight with { Plan = plan with { SideB = plan.SideB.Select(seat => Small(seat) ? seat : seat with { HealthPercent = Math.Min(share, seat.HealthPercent) }).ToArray() } };
    }

    /// <summary>The duel of a question mark that turned into a fight (<paramref name="outcome"/> from <see cref="Mystery.Roll"/>), so a screen never seats anybody itself:
    /// <list type="bullet">
    /// <item><b>Team</b>: <see cref="MysteryOutcome.TeamSize"/> a side, PvE. The player (seat 0, the run's school, level and health) and TeamSize - 1 computer teammates of the
    /// player's level on side A (plain wizards with random schools, ruling CV); TeamSize enemies of the node's level on side B (the floor's characters).</item>
    /// <item><b>Ambush</b>: the lone player against <see cref="MysteryOutcome.Enemies"/> enemies of the node's level (the floor's characters), PvE ("elite chance as usual").</item>
    /// <item><b>PvP</b>: the lone player against ONE enemy at <see cref="MysteryOutcome.WizardLevel"/> (not the node's level), PvP format, in gear like the player's (<see cref="Geared"/>).</item>
    /// <item><b>Miniboss</b>: one enemy slot, never flagged elite, the floor's content miniboss (a plain wizard in a floor without one), PvE.</item>
    /// </list>
    /// Event and Story are not fights of this kind and throw <see cref="ArgumentException"/>: an Event is the node of its own <see cref="MysteryOutcome.Event"/> (the caller
    /// plays it as that event: a Duel or PvPDuel needs a node with that kind, <see cref="Duel"/> reads it from the node), a Story is C6's text with three choices.
    /// The same stage ("") as the node's own duel is right here: a question mark has no other duel.</summary>
    public static RunDuelPlan ForMystery(Run run, MapNode node, ContentPack pack, MysteryOutcome outcome, Boon? boon = null) =>
        ForMystery(run, node, pack, outcome, Math.Clamp(EliteChance * Boons.EliteChanceFactor(boon), 0.0, 1.0), boon);

    internal static RunDuelPlan ForMystery(Run run, MapNode node, ContentPack pack, MysteryOutcome outcome, double eliteChance, Boon? playerBoon = null)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        // [E9] A question mark's fight is PvE (Team/Ambush/Miniboss) or PvP. The stat boon reaches the player's seat for the PvE kinds; a PvP kind seats a fair fight and the
        // caller passes no boon there, but BoonGear is a no-op for a null/economy/PvP boon anyway, so threading it through is safe for every kind.
        return outcome.Kind switch
        {
            MysteryKind.Team => Against(run, node, pack, outcome.TeamSize, eliteChance, DuelFormat.PvE, teammates: outcome.TeamSize - 1, playerBoon: playerBoon),
            // [E1/U30] An ambush gives the player one extra starting pip per enemy beyond the first (enemies-1, 0 when Enemies <= 1). Every other path leaves the player seat at 0.
            MysteryKind.Ambush => Eased(Against(run, node, pack, outcome.Enemies, eliteChance, DuelFormat.PvE, playerExtraPips: Math.Max(0, outcome.Enemies - 1), playerBoon: playerBoon), pack),
            MysteryKind.PvP => Against(run, node, pack, 1, eliteChance, DuelFormat.PvPAlternating, enemyLevel: outcome.WizardLevel, playerBoon: playerBoon),
            MysteryKind.Miniboss => Against(run, node, pack, 1, 0.0, DuelFormat.PvE, kind: FightKind.Miniboss, playerBoon: playerBoon),
            _ => throw new ArgumentException($"A '{outcome.Kind}' outcome is not a fight of its own.", nameof(outcome)),
        };
    }
}
