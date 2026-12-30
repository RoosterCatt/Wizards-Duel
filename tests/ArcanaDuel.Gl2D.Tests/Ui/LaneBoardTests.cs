using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Lanes;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The painted ground of Monster Lanes (user, 2026-12-29: "make the lanes and everything look a lot nicer").</summary>
[Collection("GlSounds")]
public sealed class LaneBoardTests
{
    private static readonly ContentPack Pack = LanePack.Make(SampleContent.StarterPack);

    [Fact]
    public void Monsters_walk_on_the_road_all_the_way_and_there_is_ground_between_the_lanes()
    {
        for (int lane = -1; lane <= 1; lane++)
            for (int z = 0; z <= 1496; z += 22) Assert.True(LaneBoard.Edge(lane * LaneLook.LaneWide * LaneLook.Bow(z / 1496.0), z) < -60, $"lane {lane} at {z}");
        foreach (double between in new[] { -.5, .5 })
            for (int z = 200; z <= 1300; z += 22) Assert.True(LaneBoard.Edge(between * LaneLook.LaneWide * LaneLook.Bow(z / 1496.0), z) > 5, $"between at {z}");
        // They do not run into one before a ring: at its edge there is still ground between them.
        foreach (double y in new[] { LaneLook.MyRing - 104, LaneLook.TheirRing + 64 })
        {
            var (along, _) = LaneRoom.Depth(y);
            foreach (double between in new[] { -.5, .5 }) Assert.True(LaneBoard.Edge(between * LaneLook.LaneWide * LaneLook.Bow(along), along * 1496) > 5, $"at {y}");
        }
    }

    [Fact]
    public void Every_island_can_be_painted_without_a_hole()
    {
        bool wait = NewLook.Wait;
        NewLook.Wait = true;
        try
        {
            var seen = new HashSet<string>();
            foreach (var place in Places.All)
            {
                var picture = LaneBoard.Of(place.Id, 1920, .5);
                Assert.NotNull(picture);
                Assert.Equal((960, 540), (picture.Width, picture.Height));
                for (int i = 3; i < picture.Pixels.Length; i += 4) if (picture.Pixels[i] != 255) Assert.Fail($"{place.Id} has a hole at {i / 4 % 960}, {i / 4 / 960}");
                Assert.True(seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(picture.Pixels))), $"{place.Id} looks like another one");
                Assert.Same(picture, LaneBoard.Of(place.Id, 1920, .5));
            }
        }
        finally { NewLook.Wait = wait; }
    }

    [Fact]
    public void The_next_match_is_on_another_island()
    {
        for (int seed = -20; seed < 20; seed++)
        {
            var page = new LanePage(Pack, LaneDeck.Starter(), LaneDeck.Starter(), Difficulty.Easy, seed);
            Assert.NotEqual(Places.For(seed), page.Next);
        }
        Assert.Equal(Places.Of("ice"), new LanePage(Pack, LaneDeck.Starter(), LaneDeck.Starter(), Difficulty.Easy, 1, Places.Of("ice")).Place);
    }

    /// <summary>"Dont let duels overlap please" (user, 2026-12-29).</summary>
    [Fact]
    public void Two_duels_of_a_lane_never_lie_over_each_other()
    {
        var kit = new CareerKit();
        var look = new LaneLook(kit, Pack);
        foreach (var (mine, theirs) in new[] { (false, false), (true, false), (false, true), (true, true) })
            for (int a = 800; a <= 9200; a += 200)
                for (int b = a; b <= 9200; b += 200)
                {
                    var (y, small) = LaneRoom.Spread([look.At(1, a / 10000.0).Y, look.At(1, b / 10000.0).Y], mine, theirs);
                    double Size(int i) => LaneRoom.Depth(y[i]).Size * small;
                    string at = $"{a} and {b}, {mine} {theirs}: {y[0]:0} and {y[1]:0}, {small}";
                    Assert.True(y[0] - LaneRoom.Up * Size(0) >= y[1] + LaneRoom.Down * Size(1) - .5, at);
                    Assert.True(y[0] + LaneRoom.Down * Size(0) <= (mine ? 648.5 : 716.5), at);
                    Assert.True(y[1] - LaneRoom.Up * Size(1) >= (theirs ? 199.5 : 164.5), at);
                    Assert.True(small >= .8, at);
                }
        // Beside each other they have their own lanes, stones and fighters too.
        for (int a = 0; a <= 10000; a += 200)
        {
            var (y, small) = LaneRoom.Spread([look.At(0, a / 10000.0).Y], false, false);
            var (along, size) = LaneRoom.Depth(y[0]);
            double lanes = look.At(1, along).X - look.At(0, along).X;
            Assert.True(2 * 166 * size * small < lanes && 2 * (LaneLook.Place(3, true, size * small).X + 44 * size * small) < lanes, $"{a}: {size * small} in {lanes}");
        }
        // One with room enough stays where it is.
        Assert.Equal(look.At(0, .5).Y, LaneRoom.Spread([look.At(0, .5).Y], false, false).Y[0], 6);
    }

    [Fact]
    public void In_real_matches_no_ring_touches_another_one()
    {
        int two = 0;
        for (int seed = 1; seed <= 4; seed++)
        {
            var page = new LanePage(Pack, LaneDeck.Random(Pack, seed), LaneDeck.Random(Pack, seed + 100), Difficulty.Hard, seed);
            var me = new LaneComputer(0, Difficulty.Hard, seed + 9);
            for (int guard = 0; page.Match.Now < 1500 && page.Match.Result is null && guard < 200_000; guard++)
            {
                int now = page.Match.Now;
                page.Tick(.1);
                if (page.Match.Now == now) { Thread.Sleep(1); continue; }
                me.Think(page.Match);
                foreach (var lane in page.Match.Fights.Where(f => f.Wizard is null).GroupBy(f => f.Lane))
                {
                    Assert.True(lane.Count() <= 2, $"{lane.Count()} duels in a lane");
                    if (lane.Count() < 2 || lane.Any(f => f.Round == 0)) continue;        // they slide apart while a new one begins
                    two++;
                    var y = lane.Select(page.Middle).OrderByDescending(p => p.Y).ToArray();
                    Assert.True(y[0].Y - y[1].Y > 78 * (y[0].Size + y[1].Size), $"match {seed} at {page.Match.Now}: {y[0]} and {y[1]}");
                }
            }
        }
        Assert.True(two > 50, $"only {two} times two duels in a lane");
    }

    [Fact]
    public void Every_guard_can_be_seen_from_behind() =>
        Assert.Equal("", string.Join(", ", Pack.Minions.Where(m => !ArtBook.Game.Has(m.Id + ".back")).Select(m => m.Id)));
}
