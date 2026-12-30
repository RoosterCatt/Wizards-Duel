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

    /// <summary>User, 2026-12-30: "a lot of the maps are symmetrical and lots of repeated assets. repeated assets arent bad but we should make them have varience".</summary>
    [Fact]
    public void No_side_of_an_island_mirrors_the_other_and_copies_differ()
    {
        bool wait = NewLook.Wait;
        NewLook.Wait = true;
        try
        {
            foreach (var place in Places.All)
            {
                var all = LaneBoard.Plan(place.Id, WalkScene.Of(place.Id)!);
                Assert.Equal(all.Select(p => (p.Of.Name, p.X, p.Z)), LaneBoard.Plan(place.Id, WalkScene.Of(place.Id)!).Select(p => (p.Of.Name, p.X, p.Z)));      // always the same island
                WalkScene.Forget(place.Id);
                var large = all.Where(p => p.High > 130 && p.Z < 1.5 * 1496).ToArray();
                Assert.InRange(large.Length, 24, 60);
                // None has its like on the other side at the same place.
                int mirrored = large.Count(p => large.Any(q => q.X * p.X < 0 && Math.Abs(q.X + p.X) < 110 && Math.Abs(q.Z - p.Z) < 90 && q.Of.Name == p.Of.Name));
                Assert.True(mirrored == 0, $"{place.Id}: {mirrored} mirrored");
                Assert.True(all.Count(p => p.Flip) > all.Count / 5, $"{place.Id}: {all.Count(p => p.Flip)} the other way round");
                // Neighbours of one picture are not of one size too.
                foreach (var p in large)
                    foreach (var q in large.Where(q => q != p && q.Of.Name == p.Of.Name && Math.Abs(q.X - p.X) < 260 && Math.Abs(q.Z - p.Z) < 260))
                        Assert.True(Math.Abs(q.High - p.High) > 1 || q.Flip != p.Flip || Math.Abs(q.Hue - p.Hue) > 2, $"{place.Id}: two {p.Of.Name}");
                Assert.All(large, p => Assert.True(LaneBoard.Clear(p), $"{place.Id}: {p.Of.Name} at {p.X:0}, {p.Z:0} lies over a lane"));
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
                    Assert.True(y[0] + LaneRoom.Down * Size(0) <= (mine ? 620.5 : 706.5), at);
                    Assert.True(y[1] - LaneRoom.Up * Size(1) >= (theirs ? 207.5 : 164.5), at);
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

    /// <summary>User, 2026-12-30: "enemies and friendlies should line up around the duel circle as well not just be in a straight line".</summary>
    [Fact]
    public void They_stand_round_the_circle()
    {
        var kit = new CareerKit();
        var look = new LaneLook(kit, Pack);
        // In a duel of a lane, and round both wizards: whoever is further out is nearer to those across.
        Assert.True(LaneLook.Place(2, true, 1).Y < LaneLook.Place(0, true, 1).Y - 20 && LaneLook.Place(3, false, 1).Y > LaneLook.Place(1, false, 1).Y + 20);
        foreach (bool team in new[] { false, true })
        {
            Assert.True(look.Home(0, 3, team).Y < look.Home(0, 0, team).Y - 15 && look.Home(1, 3, team).Y > look.Home(1, 0, team).Y + 10);
            Assert.True(look.Home(0, 3, team).Y > look.Attack(0, 3).Y + 40 && look.Home(1, 3, team).Y < look.Attack(1, 3).Y - 30);
        }
        Assert.True(look.Attack(0, 2).Y > look.Attack(0, 0).Y + 15 && look.Attack(1, 2).Y < look.Attack(1, 0).Y - 15);
    }

    [Fact]
    public void Side_spells_that_wait_for_a_home_fight_hang_on_the_ends_of_its_circle()
    {
        var kit = new CareerKit();
        var look = new LaneLook(kit, Pack);
        foreach (int home in new[] { 0, 1 })
            foreach (int many in new[] { 1, 4, 8 })
                for (int i = 0; i < many; i++)
                {
                    var (left, y, _) = look.WaitsAt(home, 0, i, many);
                    var (right, same, _) = look.WaitsAt(home, 1, i, many);
                    double half = home == 0 ? 338 : 225, end = home == 0 ? LaneLook.MyRing : LaneLook.TheirRing;
                    Assert.Equal(kit.W, left + right, 6);
                    Assert.Equal(y, same, 6);
                    Assert.InRange(kit.W / 2 - left, half * .8, half);                              // over the end of the ring, never out on the ground
                    Assert.True(kit.W / 2 - left > kit.W / 2 - look.Attack(home, 2).X + 20);        // and beside whoever stands furthest out
                    Assert.InRange(y, Math.Max(10, end - 240), end);
                }
    }

    [Theory]
    [InlineData(1920)]
    [InlineData(2560)]
    public void The_tip_of_the_hand_leaves_the_middle_of_the_field_free(double wide)
    {
        foreach (bool left in new[] { true, false })
        {
            double x = LanePage.HandTipX(left, wide);
            Assert.True(left ? x + LaneLook.AboutW < wide / 2 - 400 : x > wide / 2 + 400, $"{left}: {x}");
            Assert.InRange(x, 0, wide - LaneLook.AboutW);
        }
        // Where fewer monsters are, whichever card it is; with as many on both sides the side of the card.
        double[] onTheLeft = [wide / 2 - 500, wide / 2 - 480, wide / 2, wide / 2 + 500];
        Assert.False(LanePage.TipLeft(.3 * wide, wide, onTheLeft));
        Assert.True(LanePage.TipLeft(.7 * wide, wide, onTheLeft.Select(x => wide - x)));
        Assert.True(LanePage.TipLeft(.3 * wide, wide, [wide / 2]));
        Assert.False(LanePage.TipLeft(.7 * wide, wide, []));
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
