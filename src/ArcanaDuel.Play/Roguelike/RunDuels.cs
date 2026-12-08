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
    internal static RunDuelPlan Against(Run run, MapNode node, ContentPack pack, int enemies, double eliteChance, DuelFormat format, string stage = "")
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);

        var sideA = new List<SeatPlan> { new(run.School, "") { Deck = run.Deck, Level = run.Level, StartHealth = run.Health } };
        var sideB = new List<SeatPlan>();
        var elite = new List<bool>();
        for (int i = 0; i < enemies; i++)
        {
            double school = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"enemyschool{i}{stage}")).NextDouble();
            sideB.Add(new SeatPlan(DuelSetup.Schools[(int)(school * DuelSetup.Schools.Count)]) { Level = node.Level });
            elite.Add(new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, $"elite{i}{stage}")).NextDouble() < eliteChance);
        }

        // The sandbox is left at its defaults on purpose: Stats null, FastPvP false, PetPlaces false.
        var plan = new DuelPlan(format, RunSeeds.For(run.Seed, run.Arc, node.Id, "duel" + stage), sideA, sideB) { Level = node.Level };
        // Random decks for the enemies only: the player's seat has a person, and "no" keeps it as the run has it.
        return new RunDuelPlan(DuelSetup.DealRandomDecks(pack, plan, Array.Empty<Deck>(), _ => false), elite);
    }
}
