using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>A duel of a run: the plan, and for each enemy of side B (in order) whether the slot rolled an elite. C6 turns the flag into a content elite;
/// until then an elite seat is the same wizard as any other of its level.</summary>
public sealed record RunDuelPlan(DuelPlan Plan, IReadOnlyList<bool> EnemyElite);

/// <summary>
/// Turns a step of a run into a <see cref="DuelPlan"/>. The player's seat takes the run's school, exact level, health and deck; the enemies are computer
/// wizards of the node's level. The Sandbox options are never read: no wizard stats, no Fast PvP, no pet places. Every roll comes from
/// <see cref="RunSeeds.For"/>, so the same run and node always give the same plan.
/// </summary>
public static class RunDuels
{
    /// <summary>[user] One enemy below this level, two from it.</summary>
    public const int TwoEnemiesFromLevel = 10;

    /// <summary>[ours] The chance that an enemy slot is an elite.</summary>
    public const double EliteChance = 0.08;

    /// <summary>How many enemies a regular or PvP duel at this level has.</summary>
    public static int EnemyCount(int level) => level < TwoEnemiesFromLevel ? 1 : 2;

    /// <summary>The duel of a Duel or PvPDuel node.</summary>
    public static RunDuelPlan Duel(Run run, MapNode node, ContentPack pack) => Duel(run, node, pack, EliteChance);

    internal static RunDuelPlan Duel(Run run, MapNode node, ContentPack pack, double eliteChance) =>
        Against(run, node, pack, EnemyCount(node.Level), eliteChance,
            node.Kind == EventKind.PvPDuel ? DuelFormat.PvPAlternating : DuelFormat.PvE);

    /// <summary>The duel against <paramref name="enemies"/> computer wizards of the node's level (also for the later events that need another number).
    /// An elite replaces its slot: the seat count is always <paramref name="enemies"/>. <paramref name="stage"/> is added to every seed purpose: it
    /// is empty for the node's own duel and names the fight of an event with several (a dungeon), so they do not all roll the same wizards.</summary>
    internal static RunDuelPlan Against(Run run, MapNode node, ContentPack pack, int enemies, double eliteChance, DuelFormat format, string stage = "",
        int teammates = 0, int? enemyLevel = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);

        var sideA = new List<SeatPlan> { new(run.School, "") { Deck = run.Deck, Level = run.Level, StartHealth = run.Health } };
        // Teammates (a team duel): computer wizards of the PLAYER's level on side A after the player (place 1 on), each school rolled apart ("mateschool{j}")
        // from the enemies' ("enemyschool{i}"). Full health, a deck dealt below like an enemy's. The player is always seat 0.
        for (int j = 0; j < teammates; j++)
        {
            double mate = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"mateschool{j}{stage}")).NextDouble();
            sideA.Add(new SeatPlan(DuelSetup.Schools[(int)(mate * DuelSetup.Schools.Count)]) { Level = run.Level });
        }
        // The enemies are of the node's level unless an event names another (the PvP wizard of a question mark).
        int level = enemyLevel ?? node.Level;
        var sideB = new List<SeatPlan>();
        var elite = new List<bool>();
        for (int i = 0; i < enemies; i++)
        {
            double school = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"enemyschool{i}{stage}")).NextDouble();
            sideB.Add(new SeatPlan(DuelSetup.Schools[(int)(school * DuelSetup.Schools.Count)]) { Level = level });
            elite.Add(new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"elite{i}{stage}")).NextDouble() < eliteChance);
        }

        // The sandbox is left at its defaults on purpose: Stats null, FastPvP false, PetPlaces false.
        var plan = new DuelPlan(format, RunSeeds.For(run.Seed, run.Arc, node.Id, "duel" + stage), sideA, sideB) { Level = level };
        // Random decks for the computers only (enemies, and teammates of a team duel): the player's seat has a person, and "no" keeps it as the run has it.
        return new RunDuelPlan(DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false), elite);
    }

    /// <summary>The duel of a question mark that turned into a fight (<paramref name="outcome"/> from <see cref="Mystery.Roll"/>), so a screen never seats anybody itself:
    /// <list type="bullet">
    /// <item><b>Team</b>: <see cref="MysteryOutcome.TeamSize"/> a side, PvE. The player (seat 0, the run's school, level and health) and TeamSize - 1 computer teammates of the
    /// player's level on side A; TeamSize enemies of the node's level on side B. Teammates and enemies have random schools, all plain synthesized wizards until C6 (ruling CV).</item>
    /// <item><b>Ambush</b>: the lone player against <see cref="MysteryOutcome.Enemies"/> enemies of the node's level, PvE ("elite chance as usual").</item>
    /// <item><b>PvP</b>: the lone player against ONE enemy at <see cref="MysteryOutcome.WizardLevel"/> (not the node's level), PvP format.</item>
    /// <item><b>Miniboss</b>: one enemy slot, never flagged elite (C6 puts the content miniboss there), PvE.</item>
    /// </list>
    /// Event and Story are not fights of this kind and throw <see cref="ArgumentException"/>: an Event is the node of its own <see cref="MysteryOutcome.Event"/> (the caller
    /// plays it as that event: a Duel or PvPDuel needs a node with that kind, <see cref="Duel"/> reads it from the node), a Story is C6's text with three choices.
    /// The same stage ("") as the node's own duel is right here: a question mark has no other duel.</summary>
    public static RunDuelPlan ForMystery(Run run, MapNode node, ContentPack pack, MysteryOutcome outcome) => ForMystery(run, node, pack, outcome, EliteChance);

    internal static RunDuelPlan ForMystery(Run run, MapNode node, ContentPack pack, MysteryOutcome outcome, double eliteChance)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.Kind switch
        {
            MysteryKind.Team => Against(run, node, pack, outcome.TeamSize, eliteChance, DuelFormat.PvE, teammates: outcome.TeamSize - 1),
            MysteryKind.Ambush => Against(run, node, pack, outcome.Enemies, eliteChance, DuelFormat.PvE),
            MysteryKind.PvP => Against(run, node, pack, 1, eliteChance, DuelFormat.PvPAlternating, enemyLevel: outcome.WizardLevel),
            MysteryKind.Miniboss => Against(run, node, pack, 1, 0.0, DuelFormat.PvE),
            _ => throw new ArgumentException($"A '{outcome.Kind}' outcome is not a fight of its own.", nameof(outcome)),
        };
    }
}
