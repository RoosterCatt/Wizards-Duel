using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// The rules of a floor's map. Each rule is a small checker that lists what is wrong; the test runs it over many seeds and all five arcs,
/// and a control hands the same checker a map built by hand with the rule broken (it must say so), so a checker that finds nothing is not trusted.
/// Expected numbers (level tables, row counts) are worked by hand in the tests, never read back from the generator.
/// </summary>
public class RunMapTests
{
    private const int Seeds = 200;

    private static IEnumerable<(int Seed, Arc Arc, RunMap Map)> AllMaps()
    {
        foreach (var arc in Arcs.All)
            for (int seed = 0; seed < Seeds; seed++)
                yield return (seed, arc, MapMaker.Make(seed, arc));
    }

    // ---- hand-built maps: a single chain of 15 rows then the boss, ids 0..15 ----

    private static MapNode Node(int id, int row, EventKind kind, int level, params int[] next) =>
        new(id, row, 0, kind, level, next);

    /// <summary>A valid chain for arc 1: row r has id r-1, level from the hand table, kind Duel, except row 15 Campfire; the boss is id 15.</summary>
    private static RunMap Chain()
    {
        var nodes = new List<MapNode>();
        for (int r = 1; r <= 15; r++)
            nodes.Add(Node(r - 1, r, r == 15 ? EventKind.Campfire : EventKind.Duel, Arc1Levels[r - 1], r));
        nodes.Add(Node(15, 16, EventKind.Boss, 45));
        return new RunMap(1, nodes);
    }

    private static RunMap Replace(RunMap map, int id, Func<MapNode, MapNode> change) =>
        map with { Nodes = map.Nodes.Select(n => n.Id == id ? change(n) : n).ToList() };

    // Hand-worked: level of row r (1..15) in arc 1 = 1 + round(44 * (r - 1) / 15); the boss (row 16) is 45.
    // 44*k/15 for k=0..14 = 0, 2.93, 5.87, 8.8, 11.73, 14.67, 17.6, 20.53, 23.47, 26.4, 29.33, 32.27, 35.2, 38.13, 41.07.
    private static readonly int[] Arc1Levels = { 1, 4, 7, 10, 13, 16, 19, 22, 24, 27, 30, 33, 36, 39, 42 };

    // Hand-worked: arc 5 (170 -> 178): 8*k/15 = 0, .53, 1.07, 1.6, 2.13, 2.67, 3.2, 3.73, 4.27, 4.8, 5.33, 5.87, 6.4, 6.93, 7.47.
    private static readonly int[] Arc5Levels = { 170, 171, 171, 172, 172, 173, 173, 174, 174, 175, 175, 176, 176, 177, 177 };

    // ---- checkers ----

    private static bool Same(RunMap a, RunMap b) =>
        a.Arc == b.Arc && a.Nodes.Count == b.Nodes.Count &&
        a.Nodes.Zip(b.Nodes).All(p =>
            p.First.Id == p.Second.Id && p.First.Row == p.Second.Row && p.First.Column == p.Second.Column &&
            p.First.Kind == p.Second.Kind && p.First.Level == p.Second.Level && p.First.Next.SequenceEqual(p.Second.Next));

    private static List<string> RowProblems(RunMap map)
    {
        var bad = new List<string>();
        for (int r = 1; r <= 15; r++)
            if (!map.Nodes.Any(n => n.Row == r)) bad.Add($"row {r} has no node");
        if (map.Nodes.Any(n => n.Row < 1 || n.Row > 16)) bad.Add("a node is outside rows 1 to 16");
        var boss = map.Nodes.Where(n => n.Row == 16).ToList();
        if (boss.Count != 1) bad.Add($"{boss.Count} nodes in the boss row");
        else if (boss[0].Kind != EventKind.Boss) bad.Add("the boss row's node is not a Boss");
        if (map.Nodes.Count(n => n.Kind == EventKind.Boss) != 1) bad.Add("not exactly one Boss node");
        return bad;
    }

    private static List<string> ReachProblems(RunMap map)
    {
        var bad = new List<string>();
        var byId = map.Nodes.ToDictionary(n => n.Id);
        foreach (var n in map.Nodes)
            foreach (int to in n.Next)
                if (!byId.TryGetValue(to, out var target) || target.Row != n.Row + 1)
                    bad.Add($"node {n.Id} leads to {to}, which is not a node of the next row");
        if (bad.Count > 0) return bad;

        // Forward from row 1.
        var seen = new HashSet<int>(map.Nodes.Where(n => n.Row == 1).Select(n => n.Id));
        var todo = new Queue<int>(seen);
        while (todo.Count > 0)
            foreach (int to in byId[todo.Dequeue()].Next)
                if (seen.Add(to)) todo.Enqueue(to);
        foreach (var n in map.Nodes.Where(n => !seen.Contains(n.Id))) bad.Add($"node {n.Id} is not reachable from row 1");

        // Backward from the boss: a node reaches the boss when one of its next nodes does.
        var reaches = new HashSet<int>(map.Nodes.Where(n => n.Kind == EventKind.Boss).Select(n => n.Id));
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var n in map.Nodes)
                if (!reaches.Contains(n.Id) && n.Next.Any(reaches.Contains)) { reaches.Add(n.Id); grew = true; }
        }
        foreach (var n in map.Nodes.Where(n => !reaches.Contains(n.Id))) bad.Add($"node {n.Id} can not reach the boss");
        return bad;
    }

    private static List<string> LevelProblems(RunMap map, Arc arc)
    {
        var bad = new List<string>();
        foreach (var n in map.Nodes.Where(n => n.Row == 1))
            if (n.Level != arc.StartLevel) bad.Add($"row 1 node {n.Id} is level {n.Level}, not {arc.StartLevel}");
        foreach (var n in map.Nodes.Where(n => n.Kind == EventKind.Boss))
            if (n.Level != arc.BossMinLevel) bad.Add($"the boss is level {n.Level}, not {arc.BossMinLevel}");
        foreach (var a in map.Nodes)
            foreach (int to in a.Next)
            {
                var b = map.Nodes.First(x => x.Id == to);
                if (b.Level < a.Level) bad.Add($"level falls from node {a.Id} to {b.Id}");
            }
        return bad;
    }

    private static List<string> Row1Problems(RunMap map) =>
        map.Nodes.Where(n => n.Row == 1 && n.Kind != EventKind.Duel).Select(n => $"row 1 node {n.Id} is {n.Kind}").ToList();

    private static List<string> Row15Problems(RunMap map) =>
        map.Nodes.Where(n => n.Row == 15 && n.Kind != EventKind.Campfire).Select(n => $"row 15 node {n.Id} is {n.Kind}").ToList();

    /// <summary>[E2/U3] A treasure chest gives gear and gear starts at level 5, and the first rows are no place for one: none on rows 1-2 and none under level 5 (written from the rule, not from the generator).</summary>
    private static List<string> TreasureProblems(RunMap map) =>
        map.Nodes.Where(n => n.Kind == EventKind.Treasure && (n.Row < 3 || n.Level < 5)).Select(n => $"node {n.Id} is a Treasure on row {n.Row} at level {n.Level}").ToList();

    private static List<string> DungeonProblems(RunMap map) =>
        map.Nodes.Where(n => n.Row < 5 && n.Kind == EventKind.Dungeon).Select(n => $"Dungeon at row {n.Row}").ToList();

    // ---- Arcs ----

    [Fact]
    public void Arcs_HaveTheBoundValues()
    {
        // (number, start, end, boss minimum) from the campaign plan, Global Constraints, and the C4 handoff.
        var expected = new[] { (1, 1, 50, 45), (2, 50, 100, 97), (3, 100, 130, 125), (4, 130, 170, 165), (5, 170, 180, 178) };
        Assert.Equal(5, Arcs.All.Count);
        for (int i = 0; i < 5; i++)
        {
            var a = Arcs.All[i];
            Assert.Equal(expected[i], (a.Number, a.StartLevel, a.EndLevel, a.BossMinLevel));
            Assert.Equal($"arc{i + 1}-boss", a.BossEncounter);
            Assert.Same(a, Arcs.For(i + 1));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => Arcs.For(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Arcs.For(6));
    }

    // ---- the map rules ----

    [Fact]
    public void Map_SameSeed_SameMap()
    {
        foreach (var (seed, arc, map) in AllMaps())
            Assert.True(Same(map, MapMaker.Make(seed, arc)), $"seed {seed} arc {arc.Number} made two different maps");

        // Control 1: the comparison sees a single changed kind, a changed link and a changed level.
        var chain = Chain();
        Assert.True(Same(chain, Chain()));
        Assert.False(Same(chain, Replace(chain, 3, n => n with { Kind = EventKind.Mystery })));
        Assert.False(Same(chain, Replace(chain, 3, n => n with { Next = new[] { 9 } })));
        Assert.False(Same(chain, Replace(chain, 3, n => n with { Level = n.Level + 1 })));

        // Control 2: the seed matters (otherwise "same seed, same map" proves nothing): not every seed gives seed 0's map.
        var first = MapMaker.Make(0, Arcs.For(1));
        Assert.Contains(Enumerable.Range(1, 20), s => !Same(first, MapMaker.Make(s, Arcs.For(1))));
    }

    [Fact]
    public void Map_HasFifteenRowsThenBoss()
    {
        foreach (var (seed, arc, map) in AllMaps())
            Assert.True(RowProblems(map).Count == 0, $"seed {seed} arc {arc.Number}: {string.Join("; ", RowProblems(map))}");

        var chain = Chain();
        Assert.Empty(RowProblems(chain));
        Assert.Equal(16, chain.Nodes.Count); // hand count: 15 rows of one node and the boss
        // Controls: a missing row, a second boss row node, a boss that is not a Boss.
        Assert.NotEmpty(RowProblems(chain with { Nodes = chain.Nodes.Where(n => n.Row != 8).ToList() }));
        Assert.NotEmpty(RowProblems(chain with { Nodes = chain.Nodes.Append(Node(16, 16, EventKind.Boss, 45)).ToList() }));
        Assert.NotEmpty(RowProblems(Replace(chain, 15, n => n with { Kind = EventKind.Duel })));
    }

    [Fact]
    public void Map_EveryNodeReachable_AndReachesBoss()
    {
        foreach (var (seed, arc, map) in AllMaps())
            Assert.True(ReachProblems(map).Count == 0, $"seed {seed} arc {arc.Number}: {string.Join("; ", ReachProblems(map))}");

        var chain = Chain();
        Assert.Empty(ReachProblems(chain));
        // Controls: a node nothing leads to, a dead end, a link that skips a row.
        var orphan = chain with { Nodes = chain.Nodes.Append(Node(16, 5, EventKind.Mystery, 13, 5)).ToList() };
        Assert.Contains(ReachProblems(orphan), p => p.Contains("not reachable"));
        Assert.Contains(ReachProblems(Replace(chain, 6, n => n with { Next = Array.Empty<int>() })), p => p.Contains("can not reach the boss"));
        Assert.Contains(ReachProblems(Replace(chain, 6, n => n with { Next = new[] { 8 } })), p => p.Contains("not a node of the next row"));
    }

    [Fact]
    public void Map_LevelsRiseToBossMin()
    {
        foreach (var (seed, arc, map) in AllMaps())
            Assert.True(LevelProblems(map, arc).Count == 0, $"seed {seed} arc {arc.Number}: {string.Join("; ", LevelProblems(map, arc))}");

        // Hand-worked tables for arc 1 and arc 5, every row of the generated maps (not read back from the generator).
        for (int seed = 0; seed < 20; seed++)
        {
            AssertRowLevels(MapMaker.Make(seed, Arcs.For(1)), Arc1Levels, 45);
            AssertRowLevels(MapMaker.Make(seed, Arcs.For(5)), Arc5Levels, 178);
        }

        var chain = Chain();
        Assert.Empty(LevelProblems(chain, Arcs.For(1)));
        // Controls: a boss one level off, a start one level off, a level that falls.
        Assert.NotEmpty(LevelProblems(Replace(chain, 15, n => n with { Level = 44 }), Arcs.For(1)));
        Assert.NotEmpty(LevelProblems(Replace(chain, 0, n => n with { Level = 2 }), Arcs.For(1)));
        Assert.NotEmpty(LevelProblems(Replace(chain, 7, n => n with { Level = 5 }), Arcs.For(1)));
        // The table itself is checked against the checker's rules too: the chain built from it is clean, and the same chain judged as arc 5 is not.
        Assert.NotEmpty(LevelProblems(chain, Arcs.For(5)));
    }

    private static void AssertRowLevels(RunMap map, int[] rowLevels, int bossLevel)
    {
        foreach (var n in map.Nodes)
            Assert.Equal(n.Kind == EventKind.Boss ? bossLevel : rowLevels[n.Row - 1], n.Level);
    }

    [Fact]
    public void Map_Row1OnlyDuels()
    {
        foreach (var (seed, arc, map) in AllMaps())
            Assert.True(Row1Problems(map).Count == 0, $"seed {seed} arc {arc.Number}: {string.Join("; ", Row1Problems(map))}");

        var chain = Chain();
        Assert.Empty(Row1Problems(chain));
        Assert.NotEmpty(Row1Problems(Replace(chain, 0, n => n with { Kind = EventKind.Mystery })));
        // Not vacuous: paths start in four different columns, so row 1 has four nodes (hand count: 4 paths, 4 different start columns).
        foreach (var (_, _, map) in AllMaps())
            Assert.Equal(4, map.Nodes.Count(n => n.Row == 1));
    }

    [Fact]
    public void Map_Row15Campfire()
    {
        foreach (var (seed, arc, map) in AllMaps())
            Assert.True(Row15Problems(map).Count == 0, $"seed {seed} arc {arc.Number}: {string.Join("; ", Row15Problems(map))}");

        var chain = Chain();
        Assert.Empty(Row15Problems(chain));
        Assert.NotEmpty(Row15Problems(Replace(chain, 14, n => n with { Kind = EventKind.Treasure })));
    }

    [Fact]
    public void Map_NoDungeonBeforeRow5()
    {
        foreach (var (seed, arc, map) in AllMaps())
            Assert.True(DungeonProblems(map).Count == 0, $"seed {seed} arc {arc.Number}: {string.Join("; ", DungeonProblems(map))}");

        var chain = Chain();
        Assert.Empty(DungeonProblems(chain));
        Assert.NotEmpty(DungeonProblems(Replace(chain, 2, n => n with { Kind = EventKind.Dungeon })));  // row 3
        Assert.NotEmpty(DungeonProblems(Replace(chain, 3, n => n with { Kind = EventKind.Dungeon })));  // row 4
        Assert.Empty(DungeonProblems(Replace(chain, 4, n => n with { Kind = EventKind.Dungeon })));     // row 5 is allowed

        // Not vacuous: dungeons do appear, and only from row 5 on.
        var dungeons = AllMaps().SelectMany(m => m.Map.Nodes).Where(n => n.Kind == EventKind.Dungeon).ToList();
        Assert.NotEmpty(dungeons);
        Assert.All(dungeons, n => Assert.InRange(n.Row, 5, 14));
    }
    [Fact]
    public void Map_NoTreasureOnRows1And2_OrBelowLevel5_YetChestsDoAppearFromRow3()
    {
        foreach (var (seed, arc, map) in AllMaps())
            Assert.True(TreasureProblems(map).Count == 0, $"seed {seed} arc {arc.Number}: {string.Join("; ", TreasureProblems(map))}");

        var chain = Chain();                       // row r is id r-1; arc 1 levels 1, 4, 7, 10 ...
        Assert.Empty(TreasureProblems(chain));
        // Controls: the checker says so for a chest on row 2 (level 4, both rules broken), on row 1, and on a row 3 node whose level is under 5 (the level rule alone);
        // a row 3 node at level 7 (row 3 of arc 1) and a row 5 node are fine.
        Assert.NotEmpty(TreasureProblems(Replace(chain, 1, n => n with { Kind = EventKind.Treasure })));
        Assert.NotEmpty(TreasureProblems(Replace(chain, 0, n => n with { Kind = EventKind.Treasure })));
        Assert.NotEmpty(TreasureProblems(Replace(chain, 2, n => n with { Kind = EventKind.Treasure, Level = 4 })));
        Assert.Empty(TreasureProblems(Replace(chain, 2, n => n with { Kind = EventKind.Treasure })));
        Assert.Empty(TreasureProblems(Replace(chain, 4, n => n with { Kind = EventKind.Treasure })));

        // Not vacuous: row 2 holds hundreds of nodes over the maps (so a chest at 7% would have shown up on today's code), chests do appear from row 3, and the gate itself says what it should.
        var nodes = AllMaps().SelectMany(m => m.Map.Nodes).ToList();
        Assert.True(nodes.Count(n => n.Row == 2) > 1500, "row 2 should hold thousands of nodes over the 1000 maps");
        var chests = nodes.Where(n => n.Kind == EventKind.Treasure).ToList();
        Assert.True(chests.Count > 500);
        Assert.Equal(new[] { 3 }, new[] { chests.Min(n => n.Row) });           // the first row a chest may be on is the one that does show one
        Assert.False(MapMaker.TreasureAllowed(1, 1));
        Assert.False(MapMaker.TreasureAllowed(2, 4));
        Assert.False(MapMaker.TreasureAllowed(2, 50));    // the row rule alone
        Assert.False(MapMaker.TreasureAllowed(3, 4));     // the level rule alone
        Assert.True(MapMaker.TreasureAllowed(3, 7));
        Assert.True(MapMaker.TreasureAllowed(3, 5));
    }
}
