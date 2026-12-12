using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// Makes a floor's map, Slay-the-Spire style: a few paths walk up the floor, each step staying or moving one column,
/// and the map is the paths put together. So every node is on a path from row 1, and every path reaches row 15 and then the boss.
/// All randomness comes from one <see cref="SeededRandom"/> of the given seed (the caller makes it from
/// <see cref="RunSeeds.For"/> so each floor of a run is new), drawn in a fixed order: the start columns, the steps, then one kind per node in id order.
/// </summary>
public static class MapMaker
{
    public const int Rows = 15;           // [user] "about 15 steps then the boss"
    public const int BossRow = Rows + 1;
    private const int Columns = 5;        // [ours]
    private const int Paths = 4;          // [ours] paths walked; the map has at most 4 nodes in a row
    private const int DungeonFromRow = 5; // [ours] no Dungeon before row 5

    /// <summary>[user, E2/U3] No treasure chest on rows 1 and 2: from this row on only.</summary>
    public const int TreasureFromRow = 3;

    /// <summary>[user, E2/U3] A chest gives gear, and gear starts at level 5 (<see cref="RunGear"/>: nothing below it is offered), so no chest on a node under this level.</summary>
    public const int TreasureFromLevel = 5;

    /// <summary>[E2/U3, OURS] Whether a node of this row and level may be a treasure chest: row at least <see cref="TreasureFromRow"/> AND level at least <see cref="TreasureFromLevel"/>.
    /// Used by the map (<see cref="KindFor"/>) and by a question mark's event roll (<see cref="Mystery"/>). In arc 1 rows 1 and 2 are levels 1 and 4 (both gates say no) and row 3 is level 7 (both say yes); the level gate is kept
    /// beside the row gate so a changed level table can not let a chest in before gear.</summary>
    public static bool TreasureAllowed(int row, int level) => row >= TreasureFromRow && level >= TreasureFromLevel;

    // [ours] Kinds of rows 2 to 14 and their weights (the chance in percent: they add to 100 from row 5, to 95 on rows 3 and 4, to 88 on row 2: no Dungeon before row 5, no Treasure before row 3).
    private static readonly (EventKind Kind, int Weight)[] Pool =
    {
        (EventKind.Duel, 45), (EventKind.Mystery, 20), (EventKind.PvPDuel, 8), (EventKind.Bazaar, 8),
        (EventKind.Campfire, 7), (EventKind.Treasure, 7), (EventKind.Dungeon, 5),
    };

    public static RunMap Make(int seed, Arc arc)
    {
        var rng = new SeededRandom(seed);

        // Start columns: Paths different ones out of Columns.
        var free = Enumerable.Range(0, Columns).ToList();
        var starts = new List<int>();
        for (int i = 0; i < Paths; i++)
        {
            int k = (int)(rng.NextDouble() * free.Count);
            starts.Add(free[k]);
            free.RemoveAt(k);
        }

        // Walk each path from row 1 to row 15: the next column is one left, the same or one right (kept inside the map).
        var present = new bool[Rows + 1, Columns];
        var leadsTo = new SortedSet<int>?[Rows + 1, Columns];
        foreach (int start in starts)
        {
            int col = start;
            present[1, col] = true;
            for (int row = 1; row < Rows; row++)
            {
                int next = Math.Clamp(col + (int)(rng.NextDouble() * 3) - 1, 0, Columns - 1);
                (leadsTo[row, col] ??= new SortedSet<int>()).Add(next);
                present[row + 1, next] = true;
                col = next;
            }
        }

        // Ids run row by row, column by column; the boss comes last.
        var ids = new int[Rows + 1, Columns];
        int count = 0;
        for (int row = 1; row <= Rows; row++)
            for (int col = 0; col < Columns; col++)
                if (present[row, col]) ids[row, col] = count++;
        int bossId = count;

        var nodes = new List<MapNode>();
        for (int row = 1; row <= Rows; row++)
            for (int col = 0; col < Columns; col++)
            {
                if (!present[row, col]) continue;
                var next = row == Rows
                    ? new[] { bossId }
                    : leadsTo[row, col]!.Select(c => ids[row + 1, c]).ToArray();
                nodes.Add(new MapNode(ids[row, col], row, col, KindFor(row, LevelOf(arc, row), rng), LevelOf(arc, row), next));
            }
        nodes.Add(new MapNode(bossId, BossRow, Columns / 2, EventKind.Boss, arc.BossMinLevel, Array.Empty<int>()));
        return new RunMap(arc.Number, nodes);
    }

    /// <summary>
    /// Row 1 is 0 steps from the start and the boss row (16) is 15 steps: the level of row r is
    /// StartLevel + round((BossMinLevel - StartLevel) * (r - 1) / 15), so row 1 is the start level and the boss exactly BossMinLevel.
    /// The rounding is integer: (d * (r - 1) + 7) / 15 is the nearest whole number (15 is odd, so there is never a half).
    /// </summary>
    internal static int LevelOf(Arc arc, int row) =>
        arc.StartLevel + ((arc.BossMinLevel - arc.StartLevel) * (row - 1) + 7) / 15;

    private static bool Allowed(EventKind kind, int row, int level) =>
        kind == EventKind.Dungeon ? row >= DungeonFromRow : kind != EventKind.Treasure || TreasureAllowed(row, level);

    private static EventKind KindFor(int row, int level, IRandom rng)
    {
        if (row == 1) return EventKind.Duel;      // [ours] the first step is always a fight
        if (row == Rows) return EventKind.Campfire; // [ours] the step before the boss is always a campfire
        int total = 0;
        foreach (var (kind, weight) in Pool)
            if (Allowed(kind, row, level)) total += weight;
        double roll = rng.NextDouble() * total;
        foreach (var (kind, weight) in Pool)
        {
            if (!Allowed(kind, row, level)) continue;
            if (roll < weight) return kind;
            roll -= weight;
        }
        return EventKind.Duel; // not reached: roll < total
    }
}
