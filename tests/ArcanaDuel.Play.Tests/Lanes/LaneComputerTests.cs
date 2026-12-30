using ArcanaDuel.Play.Lanes;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

public sealed class LaneComputerTests
{
    private static LaneMatch New(int seed) => new(LaneKit.Pack, LaneDeck.Starter(), LaneDeck.Random(LaneKit.Pack, seed, "ice"), seed, inline: true);

    [Fact]
    public void It_answers_a_monster_in_an_empty_lane()
    {
        for (int seed = 0; seed < 8; seed++)
            for (int lane = 0; lane < 3; lane++)
            {
                var m = New(seed);
                var c = new LaneComputer(1, Difficulty.Medium, seed);
                int hand = Array.IndexOf(m.Side(0).Hand, m.Side(0).Hand.MinBy(x => x.Cost)!);
                Assert.True(m.Play(0, hand, lane));
                while (m.Monsters.All(x => x.Side == 0) && m.Monsters[0].Way < 8000) { m.Step(); c.Think(m); }
                Assert.Equal(lane, m.Monsters.Single(x => x.Side == 1).Lane);
            }
    }

    [Theory, InlineData(Difficulty.Easy), InlineData(Difficulty.Medium), InlineData(Difficulty.Hard)]
    public void It_never_chooses_what_it_can_not_play(Difficulty difficulty)
    {
        var m = New(5);
        var (a, b) = (new LaneComputer(0, difficulty, 1), new LaneComputer(1, difficulty, 2));
        int plays = 0;
        while (m.Result is null)
        {
            m.Step();
            foreach (var (c, side) in new[] { (a, 0), (b, 1) })
                if (m.Now % 10 == 0 && c.Choose(m) is { } p) { Assert.Null(m.WhyNot(side, p.Hand, p.Lane)); Assert.True(m.Play(side, p.Hand, p.Lane)); plays++; }
        }
        Assert.True(plays > 20);
    }

    [Theory, InlineData(Difficulty.Easy), InlineData(Difficulty.Medium), InlineData(Difficulty.Hard)]
    public void It_throws_side_spells_and_few_of_them_come_too_late(Difficulty difficulty)
    {
        int thrown = 0, back = 0, monsters = 0;
        for (int seed = 0; seed < 4; seed++)
        {
            var m = New(seed);
            var (a, b) = (new LaneComputer(0, difficulty, seed), new LaneComputer(1, difficulty, seed + 9));
            while (m.Result is null)
            {
                m.Step();
                back += m.News.Count(n => n.Kind == LaneNewsKind.PipsBack);
                monsters += m.News.Count(n => n.Kind == LaneNewsKind.Came);
                thrown += m.News.Count(n => n.Kind is LaneNewsKind.Thrown or LaneNewsKind.GuardHealed);
                a.Think(m); b.Think(m);
            }
        }
        Assert.InRange(thrown, 12, monsters);
        Assert.True(back * 4 <= thrown, $"{back} of {thrown} too late");
    }

    [Fact]
    public void It_beats_a_player_who_does_nothing()
    {
        for (int seed = 0; seed < 5; seed++)
        {
            var m = New(seed);
            var c = new LaneComputer(1, Difficulty.Medium, seed);
            while (m.Result is null) { m.Step(); c.Think(m); }
            Assert.Equal(1, m.Result);
        }
    }

    [Fact]
    public void The_same_match_twice_is_the_same()
    {
        string Play()
        {
            var m = New(2);
            var (a, b) = (new LaneComputer(0, Difficulty.Medium, 1), new LaneComputer(1, Difficulty.Easy, 2));
            while (m.Result is null) { m.Step(); a.Think(m); b.Think(m); }
            return m.Text();
        }
        Assert.Equal(Play(), Play());
    }
}
