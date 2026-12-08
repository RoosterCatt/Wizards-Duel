namespace ArcanaDuel.Play.Tests;

/// <summary>The base stats at every exact level 1 to 180 (<see cref="WizardLevels.Exact"/>). The numbers here are written out by hand from the live level chart
/// (docs/w101-reference/level-chart-health-live.txt) and docs/w101-reference/roguelike-levels.json, never read from them while the test runs.</summary>
public sealed class LevelExactTests
{
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    // Level, then health in the order Fire, Ice, Storm, Myth, Life, Death, Balance, then power pip chance (0 to 1), mana, shadow rating, archmastery.
    public static TheoryData<int, int[], double, int, int, double> Chart => new()
    {
        { 1, new[] { 415, 500, 400, 425, 460, 450, 480 }, 0.0, 15, 0, 0.0 },
        { 10, new[] { 613, 779, 553, 631, 738, 692, 731 }, 0.10, 34, 0, 0.0 },
        { 50, new[] { 1493, 2019, 1233, 1500, 1980, 1774, 1853 }, 0.40, 120, 0, 40.0 },
        { 100, new[] { 2720, 3569, 2133, 2597, 3167, 3124, 3203 }, 0.40, 148, 50, 80.0 },
        { 180, new[] { 4557, 5982, 3625, 4404, 5697, 5257, 5407 }, 0.40, 150, 90, 144.0 },
    };

    [Theory]
    [MemberData(nameof(Chart))]
    public void Exact_MatchesChart(int level, int[] health, double powerPips, int mana, int shadow, double archmastery)
    {
        for (int i = 0; i < Schools.Length; i++)
            Assert.Equal(new WizardLevels.LevelStats(health[i], powerPips, archmastery, mana, shadow), WizardLevels.Exact(Schools[i], level));
    }

    [Fact]
    public void Exact_Control_a_wrong_number_would_not_pass()
    {
        // The comparison above has teeth: one point off in health, or one level off, is a different record.
        Assert.NotEqual(new WizardLevels.LevelStats(3570, 0.40, 80.0, 148, 50), WizardLevels.Exact("ice", 100));
        Assert.NotEqual(WizardLevels.Exact("ice", 100), WizardLevels.Exact("ice", 101));
        Assert.Equal(WizardLevels.Exact("Ice", 100), WizardLevels.Exact("ICE", 100));
    }

    // The only cells at a multiple of ten where the old table and the live chart say different health: (school, level) -> (chart, old).
    private static readonly Dictionary<(string, int), (int Chart, int Old)> KnownDifferences = new()
    {
        [("ice", 30)] = (1399, 1403),
        [("ice", 40)] = (1709, 1714),
        [("storm", 50)] = (1233, 1200),
        [("storm", 70)] = (1593, 1527),
        [("ice", 100)] = (3569, 3581),
    };

    [Fact]
    public void Exact_AtTens_EqualsOldTable_except_the_five_known_cells()
    {
        var differing = new List<(string, int)>();
        foreach (string school in Schools)
            for (int level = 10; level <= 180; level += 10)
            {
                var exact = WizardLevels.Exact(school, level);
                if (KnownDifferences.TryGetValue((school, level), out var pair))
                {
                    Assert.Equal(pair.Chart, exact.Health);
                    Assert.Equal(pair.Old, WizardLevels.Health(school, level));
                }
                else
                    Assert.True(exact.Health == WizardLevels.Health(school, level), $"{school} {level}: chart {exact.Health}, old {WizardLevels.Health(school, level)}");
                if (exact.Health != WizardLevels.Health(school, level)) differing.Add((school, level));
                Assert.Equal(WizardLevels.PowerPipChance(level), exact.PowerPipChance);
            }
        // Control: the list above is not too long or too short. Exactly these five cells differ, no more, no fewer.
        Assert.Equal(KnownDifferences.Keys.OrderBy(k => k).ToArray(), differing.OrderBy(k => k).ToArray());
        Assert.Equal(5, differing.Count);
    }

    [Fact]
    public void Old_Health_has_not_moved_at_the_five_cells()
    {
        Assert.Equal(1403, WizardLevels.Health("ice", 30));
        Assert.Equal(1714, WizardLevels.Health("ice", 40));
        Assert.Equal(1200, WizardLevels.Health("storm", 50));
        Assert.Equal(1527, WizardLevels.Health("storm", 70));
        Assert.Equal(3581, WizardLevels.Health("ice", 100));
        // And the level is still rounded to a tenth there: the exact one is not.
        Assert.Equal(1403, WizardLevels.Health("ice", 33));
        Assert.NotEqual(WizardLevels.Health("ice", 33), WizardLevels.Exact("ice", 33).Health);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(181)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void Exact_OutOfRange_Throws(int level) => Assert.Throws<ArgumentOutOfRangeException>(() => WizardLevels.Exact("fire", level));

    [Fact]
    public void Exact_Control_the_two_ends_are_in_and_an_unknown_school_is_refused()
    {
        Assert.Equal(415, WizardLevels.Exact("fire", 1).Health);
        Assert.Equal(4557, WizardLevels.Exact("fire", 180).Health);
        Assert.Throws<ArgumentException>(() => WizardLevels.Exact("shadow", 50));
        Assert.Throws<ArgumentException>(() => WizardLevels.Exact(null!, 50));
    }

    [Fact]
    public void Exact_Filled_cells_are_the_straight_line_between_their_known_neighbours()
    {
        // The 21 cells the chart shows as "????".
        (string School, int First, int[] Values)[] filled =
        {
            ("life", 131, new[] { 4083, 4179, 4274, 4369, 4465 }),
            ("ice", 148, new[] { 5057, 5088 }),
            ("ice", 163, new[] { 5510, 5537, 5564, 5591, 5618, 5645, 5672 }),
            ("life", 177, new[] { 5662, 5674, 5685 }),
            ("balance", 177, new[] { 5324, 5352, 5380 }),
            ("death", 179, new[] { 5230 }),
        };
        Assert.Equal(21, filled.Sum(f => f.Values.Length));
        foreach (var (school, first, values) in filled)
            for (int i = 0; i < values.Length; i++)
                Assert.Equal(values[i], WizardLevels.Exact(school, first + i).Health);
        // Control: a filled cell is between its known neighbours (Ice 163..169 between the chart's 162 and 170).
        Assert.True(WizardLevels.Exact("ice", 162).Health < WizardLevels.Exact("ice", 163).Health);
        Assert.True(WizardLevels.Exact("ice", 169).Health < WizardLevels.Exact("ice", 170).Health);
    }

    [Fact]
    public void Exact_Cells_that_look_out_of_order_on_the_chart_are_copied_not_smoothed()
    {
        // Storm 50 and 70 are higher than the level after them on the chart; the table keeps that as it is.
        Assert.Equal(1233, WizardLevels.Exact("storm", 50).Health);
        Assert.Equal(1216, WizardLevels.Exact("storm", 51).Health);
        Assert.Equal(1233, WizardLevels.Exact("storm", 52).Health);
        Assert.Equal(1593, WizardLevels.Exact("storm", 70).Health);
        Assert.Equal(1543, WizardLevels.Exact("storm", 71).Health);
        Assert.True(WizardLevels.Exact("storm", 50).Health > WizardLevels.Exact("storm", 51).Health);
        Assert.True(WizardLevels.Exact("storm", 70).Health > WizardLevels.Exact("storm", 71).Health);
    }

    [Fact]
    public void Exact_Archmastery_is_the_chart_number_and_differs_from_the_old_method_below_50()
    {
        Assert.Equal(0.0, WizardLevels.Exact("fire", 49).Archmastery);
        Assert.Equal(40.0, WizardLevels.Exact("fire", 50).Archmastery);
        Assert.Equal(1.0, WizardLevels.Archmastery(30));   // old method, unchanged
        Assert.Equal(0.0, WizardLevels.Exact("fire", 30).Archmastery);
        Assert.Equal(WizardLevels.Archmastery(100), WizardLevels.Exact("fire", 100).Archmastery);
    }
}
