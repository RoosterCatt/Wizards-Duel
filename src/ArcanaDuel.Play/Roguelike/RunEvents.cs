using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// What a step of a run gives back. <see cref="Run"/> is the run after the step (save it with <see cref="RunStore.Save"/> only now: a step that is
/// not finished is not saved). <see cref="RunOver"/>: the run ended (the caller deletes the save). <see cref="OffersReward"/>: the screen shows the
/// reward pick. <see cref="LevelsReached"/>: the levels newly reached by this step (empty when none), one card offer for each.
/// </summary>
public sealed record StepResult(Run Run, bool RunOver, bool OffersReward)
{
    public IReadOnlyList<int> LevelsReached { get; init; } = Array.Empty<int>();
    /// <summary>The fight of this step was won (for a dungeon: all three, its prize is taken). A fled fight finishes its node as well (not a boss), so only this says that it counts for a score.</summary>
    public bool Won { get; init; }
}

/// <summary>A chest: the step (the node is finished) and the gear pieces to pick one of (<see cref="RunEvents.ChestGearChoices"/>, ids). With no gear to offer the list is
/// empty and <see cref="StepResult.OffersReward"/> is false (nothing to pick).</summary>
public sealed record ChestResult(StepResult Step, IReadOnlyList<string> GearPicks);

/// <summary>Who a fight of a dungeon is against. <see cref="Miniboss"/>: the floor's content miniboss is in the seat (the plan's elite flag is false for it).</summary>
public enum FightKind { Regular, Elite, Miniboss }

/// <summary>One fight of a dungeon: who it is against, and its plan.</summary>
public sealed record DungeonFight(FightKind Kind, RunDuelPlan Duel);

/// <summary>One kind of pack a dungeon offers: its id (<see cref="Rewards.PackKinds"/>), its name on a screen, and the 5 cards it holds (the preview, and exactly what taking it gives).</summary>
public sealed record DungeonPack(string Kind, string Name, IReadOnlyList<Spell> Cards);

/// <summary>What a cleared dungeon gives: <see cref="GearPicks"/> is two picks, each a list of gear ids to take one of (empty lists when the pack has no gear to offer), the best spell of
/// the school at or below the level (null if the school has none), and the kinds of pack to choose ONE of (user 2026-12-09: <see cref="Packs"/>, up to nine,
/// never an empty one). Nothing is given before the player takes the prize (<see cref="CardsFor"/> is what that step gives).</summary>
public sealed record DungeonReward(IReadOnlyList<IReadOnlyList<string>> GearPicks, Spell? SchoolSpell, IReadOnlyList<DungeonPack> Packs)
{
    /// <summary>The spell cards the prize gives when the player chose this kind of pack: the school spell and the 5 cards of the kind; none when the kind is not offered.</summary>
    public IReadOnlyList<Spell> CardsFor(string kind)
    {
        var chosen = Packs.FirstOrDefault(p => p.Kind == kind);
        if (chosen is null) return Array.Empty<Spell>();
        var cards = new List<Spell>();
        if (SchoolSpell is { } s) cards.Add(s);
        cards.AddRange(chosen.Cards);
        return cards;
    }
}

/// <summary>The steps of a run, one after the other: what an event does to the run. (The XP of an event and of its enemies are given by the
/// caller: their values are content, not rules.)</summary>
public static class RunEvents
{
    /// <summary>[ours] Gold for each enemy beaten: this plus the node's level.</summary>
    public const int GoldBase = 10;

    /// <summary>[ours] A PvP duel pays this much more gold.</summary>
    public const decimal PvPGoldFactor = 1.5m;

    /// <summary>[ours, P1 note 9, user 2026-12-09] Every win's gold is multiplied by this (a small raise). Applied before the half-away rounding.</summary>
    public const decimal GoldMultiplier = 1.2m;

    /// <summary>
    /// The end of a Duel or PvPDuel node. <paramref name="outcome"/> is what the duel session reported (<c>DuelStep.DuelOver</c>; team 0 is the
    /// player's side).
    /// <list type="bullet">
    /// <item><b>Win</b> (own side won): the health left at the end is kept, then
    /// <paramref name="eventXp"/> + the sum of <paramref name="enemyXp"/> is gained (<see cref="RunLevels.Gain"/>, health share kept), gold =
    /// (<see cref="GoldBase"/> + node level) per enemy (one enemy for each number in <paramref name="enemyXp"/>; a PvPDuel node pays for <see cref="RunDuels.EnemyCount"/> enemies, the fight it was before U39), x <see cref="PvPGoldFactor"/>
    /// for a PvP node, x <see cref="GoldMultiplier"/> (P1 note 9), rounded half away from zero. A reward is offered. The node is finished: <see cref="Run.At"/> is the node and its id joins
    /// <see cref="Run.Done"/>.</item>
    /// <item><b>Flee</b>: the health the player had when leaving (<paramref name="healthLeft"/>, clamped like a win; null = the run's) is kept, so a
    /// flee is no free heal. No XP, no gold, no reward. The node is finished as above, but NOT a boss (N-q16, user 2026-12-18): it is not beaten, stays on the map and can be fought again.</item>
    /// <item><b>No result</b> (a draw at the round limit, or a duel that broke off): treated like a flee.</item>
    /// <item><b>Loss</b>: the run is over; nothing is changed or given.</item>
    /// </list>
    /// <paramref name="manaLeft"/> is the mana left at the end (<see cref="WizardView.ManaLeft"/>), kept on a win, a draw and a flee alike, 0 included; null = none was spent: the run's own stays, and a full
    /// wizard is still full when the level or the gear grows. Then a share of the most comes back (<see cref="RunGear.WithManaBack"/>, user 2026-12-22), before the XP: every game gives its
    /// <paramref name="pack"/>, null = nothing comes back.
    /// </summary>
    public static StepResult AfterDuel(Run run, MapNode node, DuelStep.DuelOver outcome, long eventXp, IReadOnlyList<long> enemyXp, int? healthLeft = null, Boon? boon = null, LevelUps? levelUps = null, int? manaLeft = null, ContentPack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(enemyXp);

        bool fled = outcome.Fled || !outcome.Counts || outcome.Winner is null;
        if (!fled && outcome.Winner != 0) return new StepResult(run, RunOver: true, OffersReward: false);

        // Win and flee both carry the player's health at the end of the duel into the run (a fled player stays wounded).
        int max = RunGear.MaxHealth(run);
        var done = (fled && node.Kind == EventKind.Boss ? run : Finished(run, node)) with { Health = healthLeft is { } left ? Math.Clamp(left, 1, max) : run.Health, Mana = manaLeft ?? run.Mana };
        if (pack is not null) done = RunGear.WithManaBack(done, pack);
        if (fled) return new StepResult(done, RunOver: false, OffersReward: false);

        // [E4f, E3h-gold, user 2026-12-13] A PvPDuel seats one opponent since U39 but pays the gold of the fight it was before: per enemy x the count RunDuels.EnemyCount gives the node
        // (its own seeded "enemycount" purpose, the same value the pre-U39 duel seated; a fresh SeededRandom of its own, so no other roll moves). Every other fight pays per seated enemy.
        int paidEnemies = node.Kind == EventKind.PvPDuel ? RunDuels.EnemyCount(run, node) : enemyXp.Count;
        return Pay(done, node, eventXp + enemyXp.Sum(), paidEnemies, boon, levelUps);
    }

    /// <summary>The question before a fight of a run is fled, for both games. A fled boss is not beaten (<see cref="AfterDuel"/>), so there it says so.</summary>
    public static string FleeWords(MapNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return "Flee this fight? You keep your wounds, and gain no XP, gold or card." + (node.Kind == EventKind.Boss ? " The boss stays on the map: you have to beat it to clear the floor." : "");
    }

    /// <summary>[task 7.9] The same question in a fight of a co-op run.</summary>
    public const string PartyFleeWords = "Flee this fight? You keep your wounds, and gain no XP, gold or card. The others fight on and the computer plays your wizard; if they lose, the run is over for you too. "
        + "A boss that nobody beat stays on the map.";

    /// <summary>
    /// [user 2026-12-18: a competitive PvP room should "pay like a normal duel"] What the WINNER of a PvP round gets for the room at <paramref name="node"/>: the XP, gold and card pick of an ordinary duel won there.
    /// What a duel pays goes by the enemies it draws, so ONE duel sets the XP and gold of the whole row, the one the row's first room would have been (<see cref="RunDuels.Duel(Run, MapNode, ContentPack, Boon?)"/>,
    /// the same on every computer and for every player): all winners of a round are paid the same whatever road they took. No boon counts, as in the round itself. The loser gets nothing, as a wizard who flees a duel.
    /// </summary>
    public static StepResult PvPRoundWon(Run run, MapNode node, ContentPack pack, LevelUps? levelUps = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        var duel = run.Map.Nodes.Where(n => n.Row == node.Row).MinBy(n => n.Id)! with { Kind = EventKind.Duel };
        var enemyXp = Runs.EnemyXp(pack, RunDuels.Duel(run, duel, pack));
        return Pay(Finished(run, node), duel, Runs.EventXp(duel) + enemyXp.Sum(), enemyXp.Count, null, levelUps);
    }

    /// <summary>The pay of a won fight: the XP, the gold for <paramref name="paidEnemies"/> and the card pick.</summary>
    private static StepResult Pay(Run won, MapNode node, long xp, int paidEnemies, Boon? boon, LevelUps? levelUps)
    {
        // [E9] An XP boon (G10/B8) scales the fight's XP; a gold boon (G9/B7) scales the gold. null (the solo path) leaves both byte-identical.
        var (gained, levels) = RunLevels.Gain(won, xp, boon, levelUps);
        decimal gold = (GoldBase + node.Level) * paidEnemies * (node.Kind == EventKind.PvPDuel ? PvPGoldFactor : 1m) * GoldMultiplier * Boons.GoldFactor(boon);
        gained = gained with { Gold = gained.Gold + (int)Math.Round(gold, MidpointRounding.AwayFromZero) };
        return new StepResult(gained, RunOver: false, OffersReward: true) { LevelsReached = levels, Won = true };
    }

    /// <summary>[ours] A campfire's rest gives back this share of the maximum health, and all the mana.</summary>
    public const decimal RestHeal = 0.60m;

    /// <summary>[ours] A campfire's strengthen is worth this many elites' XP.</summary>
    public const int StrengthenElites = 2;

    /// <summary>[user] Gear picks of a dungeon, and the gear pieces in each (1 of 3).</summary>
    public const int DungeonGearPicks = 2, DungeonGearChoices = 3;

    /// <summary>[user] Gear pieces in a chest (1 of 2).</summary>
    public const int ChestGearChoices = 2;

    /// <summary>The run with <paramref name="share"/> of its maximum health (the exact level's, rounded half away from zero) added, never above the maximum.</summary>
    internal static Run Heal(Run run, decimal share)
    {
        ArgumentNullException.ThrowIfNull(run);
        int max = RunGear.MaxHealth(run);
        int back = (int)Math.Round(max * share, MidpointRounding.AwayFromZero);
        return run with { Health = Math.Min(max, run.Health + back) };
    }

    /// <summary>A campfire, Rest: health +60% of the maximum (capped at the maximum) and all the mana, the node finished.</summary>
    public static StepResult Rest(Run run, MapNode node, Boon? boon = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        // [E9] A campfire boon (G12 Deep Rest 100%, B10 Restless Night 40%) replaces the rest share of the health; null = the normal 60%, so the solo path is unchanged.
        return new StepResult(Finished(Heal(run, Boons.CampfireHealShare(boon, RestHeal)) with { Mana = null }, node), RunOver: false, OffersReward: false);
    }

    /// <summary>A campfire, Strengthen: XP equal to two elites (<paramref name="eliteXp"/> is the content's XP of one elite, like the XP of
    /// <see cref="AfterDuel"/>), through <see cref="RunLevels.Gain"/>. The levels it reaches are in <see cref="StepResult.LevelsReached"/>, one card offer each.</summary>
    public static StepResult Strengthen(Run run, MapNode node, long eliteXp, LevelUps? levelUps = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        var (gained, levels) = RunLevels.Gain(Finished(run, node), StrengthenElites * eliteXp, levelUps: levelUps);
        return new StepResult(gained, RunOver: false, OffersReward: false) { LevelsReached = levels };
    }

    /// <summary>[user 2026-12-12, E2/U8] A treasure chest gives this share of what a regular single-enemy duel at its node pays (<see cref="Runs.FightXp"/> of the node's level, without the
    /// flat <see cref="Runs.EventXp"/>): less than battling, but a chest is no longer only gear.</summary>
    public const decimal ChestXpShare = 0.30m;

    /// <summary>The XP a chest at a node of this level gives: <see cref="ChestXpShare"/> x <see cref="Runs.FightXp"/>, rounded half away from zero (the fight total is a multiple of 5, so 30% of
    /// it is a half whenever it is an odd multiple: 5 gives 2 (1.5 rounds to 2), 15 gives 5 (4.5 rounds to 5)).</summary>
    public static long ChestXp(int level) => (long)Math.Round(ChestXpShare * Runs.FightXp(level), MidpointRounding.AwayFromZero);

    /// <summary>A treasure chest: the node is finished, the wizard gains <see cref="ChestXp"/> of the node's level (through <see cref="RunLevels.Gain"/>, exactly as <see cref="Strengthen"/>: the levels
    /// it reaches are in <see cref="StepResult.LevelsReached"/>, one card offer each), and there is 1 gear piece of 2 to pick (the wizard's school or universal, school slightly rarer:
    /// <see cref="RunGear.ChestPieces"/>, at or below the level band). The gear is cut by the level the wizard has on arriving, before the chest's XP is gained. Without a
    /// <paramref name="pack"/> there is no gear to offer and the picks are empty. <see cref="StepResult.OffersReward"/> is about the gear pick only; the level-up picks follow it from
    /// <see cref="StepResult.LevelsReached"/> (a screen that takes the gear must pass them on).</summary>
    public static ChestResult Chest(Run run, MapNode node, ContentPack? pack = null, LevelUps? levelUps = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        IReadOnlyList<string> picks = pack is null ? Array.Empty<string>() : RunGear.ChestPieces(run, node, pack);
        var (gained, levels) = RunLevels.Gain(Finished(run, node), ChestXp(node.Level), levelUps: levelUps);
        return new ChestResult(new StepResult(gained, RunOver: false, OffersReward: picks.Count > 0) { LevelsReached = levels }, picks);
    }

    /// <summary>
    /// A dungeon's three fights in a row: regular enemies (no elite), elites (every seat), a miniboss alone. Each is <see cref="RunDuels.Against"/> at the node's level,
    /// rolled apart (own stage in the seed). Play them one after the other with <see cref="AfterDuel"/>, which keeps the health and the mana from fight to fight; save only
    /// after the third, so a quit in the middle starts the dungeon again.
    /// </summary>
    public static IReadOnlyList<DungeonFight> DungeonFights(Run run, MapNode node, ContentPack pack)
    {
        int enemies = RunDuels.EnemyCount(run, node);
        return new[]
        {
            // [E1/U12 XP1] The regular and elite fights seat EnemyCount enemies, so their XP rescales to the historic total; the miniboss seats one and is left as before.
            new DungeonFight(FightKind.Regular, RunDuels.Against(run, node, pack, enemies, 0.0, DuelFormat.PvE, ":regular") with { ScalesXpToHistoricSeats = true }),
            new DungeonFight(FightKind.Elite, RunDuels.Against(run, node, pack, enemies, 1.0, DuelFormat.PvE, ":elite") with { ScalesXpToHistoricSeats = true }),
            new DungeonFight(FightKind.Miniboss, RunDuels.Against(run, node, pack, 1, 0.0, DuelFormat.PvE, ":miniboss", kind: FightKind.Miniboss)),
        };
    }

    /// <summary>What the dungeon gives after the third fight (call it with the run as it is then: the level may have risen). Two gear picks of 3 (<see cref="RunGear.DungeonPieces"/>), the school
    /// spell, and a 5-card pack for each kind of the U26 choice (<see cref="Rewards.PackChoiceKinds"/>: Universal, the seven schools, the seeded "other") that has a card (each rolled apart: the
    /// purpose is <c>"dungeon-pack-" + kind</c>). The player picks one kind.</summary>
    public static DungeonReward DungeonRewards(Run run, MapNode node, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        // [U26/E3c] The kind choice is narrowed to Universal, a school of the player's choice, and the seeded "other" kind (no longer the flat up-to-nine list); the pack stays 5 cards.
        int otherSeed = RunSeeds.For(run.Seed, run.Arc, node.Id, "pack-other");
        var packs = Rewards.PackChoiceKinds(run, otherSeed)
            .Select(kind => new DungeonPack(kind, Rewards.PackKindName(kind), Rewards.PackOfKind(run, pack, kind, RunSeeds.For(run.Seed, run.Arc, node.Id, "dungeon-pack-" + kind))))
            .Where(p => p.Cards.Count > 0).ToArray();
        return new DungeonReward(RunGear.DungeonPieces(run, node, pack),
            Rewards.SchoolSpell(run, pack, RunSeeds.For(run.Seed, run.Arc, node.Id, "dungeon-spell")), packs);
    }

    /// <summary>The run with this node as the one the player is on and finished. A step that has nothing to wait for (campfire, chest) does it itself; the bazaar and a
    /// question mark that turns into one are left by the player, so their screen calls it.</summary>
    public static Run Finished(Run run, MapNode node) =>
        run with { At = node.Id, Done = run.Done.Contains(node.Id) ? run.Done : run.Done.Append(node.Id).ToArray() };
}
