using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

public enum PartyLevel { Average, Host }

/// <summary>Levels and experience of career mode (docs/new-look-career-plan.md, C1).</summary>
public static class CareerLevels
{
    /// <summary>The spots of enemies on an island's paths, the fights of its dungeon, and its boss: fifteen fights.</summary>
    public const int PathSpots = 11, DungeonRooms = 3, Fights = PathSpots + DungeonRooms + 1;
    public const int BossWorth = 3;
    /// <summary>From so many levels above an enemy it lets the wizard walk past.</summary>
    public const int WalkPastFrom = 20;

    private static readonly int[] Rises = { 21, 22, 12, 17, 7 };
    private static readonly double[] FightXp = { 1.16, 1.3, 0.72, 1.04, 0.48 };

    public static int BossLevel(int stretch) => Arcs.For(stretch).BossMinLevel;
    /// <summary>The level an arc brings the wizard to.</summary>
    public static int EndLevel(int stretch) => Arcs.For(stretch).EndLevel;
    public static int Rise(int stretch) => Rises[stretch - 1];

    /// <summary>No enemy of an island is above the boss of the next arc the wizard has to clear.</summary>
    public static int Limit(Career career) => BossLevel(CareerMap.NextArc(career));

    /// <summary>The level of an island at its first visit: the wizard's; with friends the average of all or the host's (first in the list). Never above <paramref name="limit"/>.</summary>
    public static int IslandLevel(IReadOnlyList<int> party, PartyLevel choice, int limit)
    {
        if (party.Count == 0) throw new ArgumentException("Nobody is there.", nameof(party));
        int level = choice == PartyLevel.Host ? party[0] : (2 * party.Sum() + party.Count) / (2 * party.Count);      // rounded half up
        return Math.Clamp(level, 1, limit);
    }

    /// <summary>The level of fight <paramref name="fight"/> (0 the first enemy of the path, <see cref="Fights"/> - 1 the boss) on an island that starts at <paramref name="start"/>.</summary>
    public static int EnemyLevel(int start, int stretch, int limit, int fight) =>
        Math.Min(limit, start + (int)Math.Round(Rise(stretch) * fight / (Fights - 1.0), MidpointRounding.AwayFromZero));

    /// <summary>The experience of a won fight: a share of the enemy's level, 10% less for each level the wizard is above it, nothing from ten on.</summary>
    public static long Xp(int stretch, int enemyLevel, int wizardLevel, bool boss)
    {
        int pays = Math.Clamp(10 - Math.Max(0, wizardLevel - enemyLevel), 0, 10);
        return (long)Math.Round(FightXp[stretch - 1] * (boss ? BossWorth : 1) * RunLevels.XpFor(Math.Clamp(enemyLevel, 1, RunLevels.MaxLevel)) * pays / 10.0, MidpointRounding.AwayFromZero);
    }

    public static bool WalksPast(int wizardLevel, int enemyLevel) => wizardLevel >= enemyLevel + WalkPastFrom;
}
