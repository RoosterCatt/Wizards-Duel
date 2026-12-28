using ArcanaDuel.Content;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>Alone: they switch the whole program to deep places.</summary>
[CollectionDefinition(nameof(DeepWalk), DisableParallelization = true)]
public sealed class DeepWalk { }

/// <summary>The ground of the 3D test (docs/career-3d.md): roads, bumping, turning, and everything of the flat places in reach.</summary>
[Collection(nameof(DeepWalk))]
public sealed class DeepWalkTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    public DeepWalkTests() => CareerWalk.Deep = true;
    public void Dispose() => CareerWalk.Deep = false;

    public static IEnumerable<object[]> Places => CareerMap.All.Select(p => new object[] { p.Id });

    private static Career In(string place, int level = 1)
    {
        var c = Career.New(new Guid(1, 2, 3, new byte[8]), 7, "fire", Pack);
        c = c with { Wizard = c.Wizard with { Level = level, Health = WizardLevels.Exact("fire", level).Health } };
        return c.With(place, c.StateOf(place) with { Level = 1, Seen = 1e6, Beaten = level >= 100 && CareerMap.For(place).Kind == PlaceKind.Arc ? Enumerable.Range(0, CareerLevels.ArcSpots).ToArray() : Array.Empty<int>() }) with { At = place };       // also one that is not open yet; all of it has its colours
    }

    /// <summary>A place nobody has been to.</summary>
    private static Career Pencil(string place, int level = 1) => In(place, level) is var c ? c.With(place, c.StateOf(place) with { Seen = 0 }) : c;

    private static Walker At(string place, double x = 0, double z = 0)
    {
        var w = new Walker { Totems = 2 };
        w.PutDeep(place, x, z);
        return w;
    }

    private static WalkSpot? Hold(Walker w, Career c, int right, int down, double seconds)
    {
        for (double t = 0; t < seconds; t += .016) if (w.Step(.016, right, down, c, c) is { } met) return met;
        return null;
    }

    /// <summary>A game alone in a place, without a file.</summary>
    private sealed class Alone(Career career) : CareerGame(career, DeepWalkTests.Pack)
    {
        public override Career World => Mine;
        public override bool OwnsWorld => true;
        public override string? Travel(string place) => null;
        public override string? Fight(WalkSpot spot) => null;
        public override string? Bet(int gold, bool hard) => null;
        public override string? Buy(MarketCard card) => null;
        public override string? Sell(string spell) => null;
        public override void Change(Career mine) => Mine = mine;
        public override void Keep() { }
        protected override void SeenTo(double x) => Mine = Mine.With(Mine.At, Mine.StateOf(Mine.At) with { Seen = x });
    }

    /// <summary>Walks along the middle of the road until it stops.</summary>
    private static void Along(CareerGame g, double seconds)
    {
        var laid = PlaceLayout.Of(g.World.At);
        for (double t = 0; t < seconds; t += .016)
        {
            double ahead = g.Walker.X + 500;
            g.Walker.Look(Walker.Angle(Math.Atan2(laid.MiddleAt(ahead) - g.Walker.Z, 500) * 180 / Math.PI - g.Walker.Turn));
            g.Step(.016, 0, -1);
        }
    }

    public static IEnumerable<object[]> Islands => CareerMap.All.Where(p => p.Kind != PlaceKind.Square).Select(p => new object[] { p.Id });

    [Theory, MemberData(nameof(Islands))]
    public void The_wizard_stops_where_the_colours_end_and_colours_the_next_part_itself(string place)
    {
        var g = new Alone(Pencil(place, 100));
        int cast = 0;
        double last = 0;
        while (g.World.StateOf(place).Seen < PlaceLayout.Of(place).MaxX && cast < 12)
        {
            Assert.False(g.CanColour, $"{cast} parts coloured: it can go on before it has walked there");
            double edge = CareerWalk.Coloured(g.World);
            Along(g, 9);
            Assert.InRange(g.Walker.X, edge - CareerWalk.Before - 1, edge - CareerWalk.Before + 1);
            Assert.True(g.CanColour);
            Assert.Null(g.Near);                                    // so the key is the spell's alone
            Assert.InRange(edge - last, 1200, 4600);
            last = edge;
            var (from, to) = g.Colour()!.Value;
            Assert.Equal(edge, from);
            Assert.True(to > from + 1000);
            Assert.Equal(to, CareerWalk.Coloured(g.World));
            Assert.Null(g.Colour());
            cast++;
        }
        Assert.InRange(cast, 3, 6);
        Along(g, 9);
        Assert.True(g.Walker.X > last + 1000);
    }

    private const string OneHouse = """
        {"roads": [{"ground": "stones", "wide": 1000, "points": [[0, 0], [6000, 0]]}],
         "things": [{"name": "hatfire", "x": 3000, "z": 900, "turn": 270, "scale": 2.5, "stand": "box", "deep": 240, "solid": 440, "inside": "in-hat", "body": "house", "brim": 0.36}]}
        """;

    [Fact]
    public void A_door_can_be_walked_up_to_and_the_walls_beside_it_not()
    {
        var laid = PlaceLayout.Read("toaster-peak", OneHouse);
        var house = laid.Things.Single();
        Assert.Equal(("in-hat", "house", .36), (house.Inside, house.Body, house.Brim));
        // The front looks to the road (-Z): its door is at 3000, 780.
        var (x, z) = laid.Walk(3000, 760, 0, 1);
        Assert.Equal((3000, 760), (Math.Round(x), Math.Round(z)));
        Assert.Same(house, laid.DoorAt(3000, 730));
        Assert.Null(laid.DoorAt(3000, 600));
        Assert.Null(laid.DoorAt(3300, 730));
        Assert.True(laid.Walk(3000, 900, 0, 1) is var inside && inside.Z < 780);          // not through the front
        Assert.True(laid.Walk(3260, 800, 0, 1) is var beside && Math.Sqrt((beside.X - 3000) * (beside.X - 3000) + (beside.Z - 900) * (beside.Z - 900)) > 439);
        // Step by step from the road, a little beside the middle: it gets there and never jumps.
        (double X, double Z) at = (3140, 300);
        for (int i = 0; i < 60; i++)
        {
            var next = laid.Walk(at.X, at.Z + 14, 0, 1);
            Assert.True(Math.Abs(next.X - at.X) + Math.Abs(next.Z - at.Z) < 45, $"a jump at {at}");
            at = next;
        }
        Assert.Same(house, laid.DoorAt(at.X, at.Z));
    }

    /// <summary>User, 2026-12-27: "there's like an invisible wall. You have to hit it in the right spot. It should just be easy to go in".</summary>
    [Theory, MemberData(nameof(Places))]
    public void Walking_straight_at_the_front_of_a_house_goes_in(string place)
    {
        var laid = PlaceLayout.Of(place);
        foreach (var house in laid.Things.Where(t => t.Inside is not null))
            foreach (double side in new[] { -300.0, -200, -100, 0, 100, 200, 300 })
            {
                double far = 200;
                while (far < 1400 && !(house.Before(far, side) is var (fx, fz) && laid.Hold(fx, fz) is var held && Math.Abs(held.X - fx) + Math.Abs(held.Z - fz) < 1)) far += 10;
                if (far >= 1400) continue;
                var g = new Alone(In(place, 100));
                var (x, z) = house.Before(far, side);
                g.Walker.PutDeep(place, x, z);
                g.Walker.TurnTo(house.Turn + 180, 360);
                int steps = 0;
                while (!g.AtDoor && steps++ < 400) g.Step(1 / 60.0, 0, -1);
                Assert.True(g.AtDoor, $"{place}: {house.Name} from {side} aside stops at {house.From(g.Walker.X, g.Walker.Z)}");
                Assert.True(g.Pass());
                Assert.Same(house, g.House);
            }
    }

    [Fact]
    public void Walking_past_a_house_does_not_go_in()
    {
        var laid = PlaceLayout.Of(CareerMap.Square);
        foreach (var house in laid.Things.Where(t => t.Inside is not null))
        {
            var g = new Alone(In(CareerMap.Square, 100));
            var (x, z) = house.Before(260, -500);
            g.Walker.PutDeep(CareerMap.Square, x, z);
            for (int i = 0; i < 60; i++)
            {
                g.Walker.TurnTo(house.Turn - 90, 360);
                g.Step(1 / 60.0, 0, -1);
                g.Walker.TurnTo(house.Turn + 90, 360);
                Assert.False(g.AtDoor, $"{house.Name}: {house.From(g.Walker.X, g.Walker.Z)}");
            }
        }
    }

    public static IEnumerable<object[]> Doors => CareerMap.All.SelectMany(p => PlaceLayout.Of(p.Id).Things.Where(t => t.Inside is not null).Select(t => t.Inside!)).Distinct().Select(r => new object[] { r });

    [Fact]
    public void In_a_house_one_walks_by_oneself_and_comes_out_before_its_door()
    {
        CareerWalk.Deep = true;
        var (place, house) = CareerMap.All.SelectMany(p => PlaceLayout.Of(p.Id).Things.Where(t => t.Inside is not null).Select(t => (p.Id, t))).First();
        var g = new Alone(In(place, 100));
        var (x, z) = house.Before(30);
        g.Walker.PutDeep(place, x, z);
        Assert.True(g.AtDoor);
        Assert.True(g.Pass());
        Assert.Equal(house.Inside, g.Room!.Place);
        Assert.Same(g.Room, g.Feet);
        Assert.False(g.AtDoor);
        Assert.True(Math.Abs(Walker.Angle(g.Walker.Turn - house.Turn)) < .01);
        var (outX, outZ) = (g.Walker.X, g.Walker.Z);
        Assert.Null(g.Near);
        Assert.False(g.CanColour);
        g.Busy = false;
        Assert.True(g.Busy);           // a friend's fight outside does not pull it out
        for (int i = 0; i < 40; i++) g.Step(.016, 0, -1);
        Assert.True(g.Room.X > -500);
        Assert.Equal((outX, outZ), (g.Walker.X, g.Walker.Z));       // for the others it stands before the door
        for (int i = 0; i < 400 && !g.AtDoor; i++) g.Step(.016, 0, 1);       // back to the door
        Assert.True(g.AtDoor);
        Assert.True(g.Pass());
        Assert.Null(g.Room);
        Assert.False(g.Busy);
        Assert.False(g.AtDoor);
        Assert.Same(g.Walker, g.Feet);
        g.Walker.PutDeep(place, x, z);
        g.Pass();
        Assert.NotNull(g.Room);
    }

    [Theory, MemberData(nameof(Places))]
    public void Every_door_can_be_walked_to_from_the_road(string place)
    {
        var laid = PlaceLayout.Of(place);
        var c = In(place, 100);
        foreach (var house in laid.Things.Where(t => t.Inside is not null))
        {
            // From the free ground before it straight to the door, a little to the side each time.
            foreach (double side in new[] { -170.0, 0, 170 })
            {
                double far = 0;
                while (far < 650) far += 10;
                var (x, z) = house.Before(far, side);
                var w = At(place, x, z);
                for (int i = 0; i < 600 && laid.DoorAt(w.X, w.Z) is null; i++)
                {
                    var (dx, dz) = house.Before(0, side * .5);
                    w.TurnTo(Math.Atan2(dz - w.Z, dx - w.X) * 180 / Math.PI, 360);
                    w.Step(1 / 144.0, 0, -1, c, c);
                }
                Assert.True(laid.DoorAt(w.X, w.Z) is not null, $"{place}: {house.Name} at {house.X} {house.Z} is not reached from {side}, but {w.X:0} {w.Z:0}");
            }
        }
    }

    [Theory, MemberData(nameof(Doors))]
    public void Every_room_has_a_start_and_a_way_out_and_nobody_leaves_it_through_a_wall(string room)
    {
        var laid = PlaceLayout.Of(room);
        Assert.True(laid.IsDrawn);
        Assert.Empty(laid.Spots);
        Assert.Equal((laid.Start.X, laid.Start.Z), laid.Hold(laid.Start.X, laid.Start.Z));
        Assert.True(laid.Hold(-1000, 0).X < -960);
        for (int a = 0; a < 360; a += 5)
        {
            var (x, z) = laid.Hold(Math.Cos(a * Math.PI / 180) * 3000, Math.Sin(a * Math.PI / 180) * 3000);
            Assert.True(Math.Sqrt(x * x + z * z) < 1200, $"{room}: out at {a} degrees");
        }
    }

    [Fact]
    public void The_square_and_a_cleared_place_have_all_their_colours()
    {
        var c = Pencil("toaster-peak");
        Assert.True(CareerWalk.Coloured(c with { At = CareerMap.Square }) > 1e5);
        Assert.True(CareerWalk.Coloured(c.With("toaster-peak", c.StateOf("toaster-peak") with { Cleared = true })) > 1e5);
        Assert.True(CareerWalk.Coloured(c) < 6000);
        // What was coloured stays so, wherever it ended.
        Assert.Equal(7123, CareerWalk.Coloured(c.With("toaster-peak", c.StateOf("toaster-peak") with { Seen = 7123 })));
        var g = new Alone(c.With("toaster-peak", c.StateOf("toaster-peak") with { Seen = 7123 }) with { X = 9000, Z = 1 });
        double at = g.Walker.X;                                            // the road may have set it aside a little
        Along(g, 1);
        Assert.InRange(g.Walker.X, at - 100, at + 3);                          // past the end already: it may go back, not on
        Assert.True(g.CanColour);
    }

    [Theory, MemberData(nameof(Places))]
    public void Every_place_has_all_its_spots_once_and_each_can_be_reached(string place)
    {
        var laid = PlaceLayout.Of(place);
        // Whoever has a house is in it, and an island has a second world door beside its boss.
        var home = laid.Things.Where(t => t.Inside is not null).Select(t => CareerPeople.Of(t.Home, place)).OfType<WalkSpot>().ToArray();
        var wanted = CareerWalk.Flat(place).Where(s => !home.Any(h => CareerPeople.Same(h, s))).Select(s => (s.Kind, s.Number, s.School));
        if (CareerMap.For(place).Kind != PlaceKind.Square) wanted = wanted.Append((SpotKind.Exit, 1, null));
        if (CareerMap.For(place).Kind == PlaceKind.Arc) wanted = wanted.Concat(Enumerable.Range(0, CareerLevels.ArcSpots).Select(i => (SpotKind.Enemy, i, (string?)null)));
        Assert.Equal(wanted.OrderBy(s => s), laid.Spots.Select(s => (s.Kind, s.Number, s.School)).OrderBy(s => s));
        foreach (var spot in laid.Spots)
        {
            var (x, z) = laid.Hold(spot.X, spot.Z);
            Assert.True(Math.Sqrt((x - spot.X) * (x - spot.X) + (z - spot.Z) * (z - spot.Z)) < CareerWalk.Reach * .9, $"{spot.Kind} {spot.Number} of {place} is out of reach");
        }
        Assert.True(laid.Edge(laid.Start.X, laid.Start.Z) < 0, "it starts beside the road");
    }

    [Theory, MemberData(nameof(Places))]
    public void The_road_leads_from_the_start_past_everything_to_the_end(string place)
    {
        // A wizard so high that nobody stops it walks to each thing in turn by clicking on it.
        var c = In(place, 100);
        var w = At(place);
        foreach (var spot in PlaceLayout.Of(place).Spots.Where(s => s.Kind != SpotKind.Boss && CareerWalk.IsThere(c, c, s)))
        {
            w.GoTo(spot);
            var met = Hold(w, c, 0, 0, 40);
            Assert.True(ReferenceEquals(spot, met), $"{place}: on the way to {spot.Kind} {spot.Number} it stopped at {w.X:0} {w.Z:0}");
        }
    }

    [Theory, MemberData(nameof(Places))]
    public void A_click_on_anything_finds_the_way_from_anywhere(string place)
    {
        var laid = PlaceLayout.Of(place);
        var c = In(place, 100);
        var spots = laid.Spots.Where(s => s.Kind != SpotKind.Boss && CareerWalk.IsThere(c, c, s)).ToArray();
        foreach (var from in new[] { 0, spots.Length / 2, spots.Length - 1 })
            foreach (var to in spots)
            {
                if (ReferenceEquals(to, spots[from])) continue;
                var w = At(place, spots[from].X, spots[from].Z);
                w.GoTo(to);
                Assert.True(ReferenceEquals(to, Hold(w, c, 0, 0, 40)), $"{place}: from {spots[from].Kind} {spots[from].Number} to {to.Kind} {to.Number} it stopped at {w.X:0} {w.Z:0}");
            }
    }

    [Fact]
    public void Nobody_ends_up_inside_a_thing_at_the_end_of_the_ground()
    {
        // The rock stands 200 beside the road, so on its outer side there is no room.
        var laid = PlaceLayout.Read("toaster-peak", """{ "roads": [ { "wide": 1400, "points": [[0,0],[9000,0],[14000,0]] } ], "things": [ { "name": "rock", "x": 2000, "z": 900, "solid": 170 } ] }""");
        for (int x = 1700; x <= 2300; x += 20)
            for (int z = 600; z <= 1300; z += 20)
            {
                var (hx, hz) = laid.Hold(x, z);
                Assert.True(Math.Sqrt((hx - 2000) * (hx - 2000) + (hz - 900) * (hz - 900)) >= 169.9 && laid.Edge(hx, hz) <= PlaceLayout.Verge + 1, $"{x} {z} -> {hx:0} {hz:0}");
            }
    }

    [Theory, MemberData(nameof(Places))]
    public void Whoever_walks_along_the_edge_of_the_ground_never_jumps(string place)
    {
        var c = In(place, 100);
        foreach (int side in new[] { -1, 1 })
        {
            var laid = PlaceLayout.Of(place);
            var w = At(place, 1500, laid.MiddleAt(1500) + side * 950);
            w.Look(side * 25);
            for (int i = 0; i < 1200; i++)
            {
                var (x, z) = (w.X, w.Z);
                w.Step(.016, i % 90 < 20 ? -side : 0, -1, c, c);
                Assert.True(w.Away(x, z) <= 3 * CareerWalk.DeepSpeed * .016 + CareerWalk.Touch, $"{place}: from {x:0} {z:0} to {w.X:0} {w.Z:0}");
                Assert.DoesNotContain(laid.Things, t => t.Solid > 0 && w.Away(t.X, t.Z) < t.Solid - 1 && !(t.Inside is not null && t.From(w.X, w.Z).Out >= 7));       // before its front one may stand
            }
        }
    }

    [Fact]
    public void The_way_goes_round_a_thing_and_straight_where_nothing_stands()
    {
        var laid = PlaceLayout.Read("toaster-peak", """{ "roads": [ { "wide": 1400, "points": [[0,0],[9000,0],[14000,0]] } ], "things": [ { "name": "rock", "x": 2000, "z": 0, "solid": 400 } ] }""");
        Assert.Equal((3000.0, 0.0), Assert.Single(laid.Way(2600, 0, 3000, 0)));
        var way = laid.Way(1000, 0, 3000, 0);
        Assert.True(way.Count > 2);
        Assert.Equal((3000.0, 0.0), way[^1]);
        Assert.All(way, p => Assert.True(Math.Sqrt((p.X - 2000) * (p.X - 2000) + p.Z * p.Z) >= 400));
    }

    [Fact]
    public void Forward_is_where_it_looks_and_right_turns_to_the_right()
    {
        var c = In("toaster-peak", 100);
        var w = At("toaster-peak", 3000, PlaceLayout.Of("toaster-peak").MiddleAt(3000));
        var (x, z) = (w.X, w.Z);
        Hold(w, c, 0, -1, .3);
        Assert.InRange(w.X - x, 180, 240);          // 270 less the moment it takes to get going
        Assert.Equal(z, w.Z, 6);
        Hold(w, c, 1, 0, 90 / CareerWalk.TurnSpeed);
        Assert.InRange(w.Turn, 85, 95);
        (x, z) = (w.X, w.Z);
        Hold(w, c, 0, -1, .3);
        Assert.InRange(w.Z - z, 180, 240);          // the right hand of somebody who walks along the place
        double there = w.Z;
        Hold(w, c, 0, 1, .3);
        Assert.InRange(there - w.Z, 240 * CareerWalk.Backwards, 300 * CareerWalk.Backwards);          // already on its way
        Assert.InRange(w.Turn, 85, 95);             // backwards does not turn round
    }

    [Fact]
    public void Nobody_leaves_the_road_further_than_its_verge_and_walks_on_along_it()
    {
        var c = In("toaster-peak", 100);
        var laid = PlaceLayout.Of("toaster-peak");
        var w = At("toaster-peak", 3000, laid.MiddleAt(3000));
        w.Look(50);
        double x = w.X;
        for (int i = 0; i < 200; i++)
        {
            w.Step(.016, 0, -1, c, c);
            Assert.True(laid.Edge(w.X, w.Z) <= PlaceLayout.Verge + 1);
        }
        Assert.True(w.X - x > 900, $"it stuck at the edge after {w.X - x:0}");
    }

    [Fact]
    public void An_enemy_is_touched_and_there_is_much_room_to_go_round_it()
    {
        var c = In("toaster-peak");
        var laid = PlaceLayout.Of("toaster-peak");
        var enemy = laid.Spots.First(s => s.Kind == SpotKind.Enemy);
        var w = At("toaster-peak", enemy.X - 600, enemy.Z);
        Assert.Same(enemy, Hold(w, c, 0, -1, 3));
        Assert.Equal(CareerWalk.Touch, w.Away(enemy.X, enemy.Z), 3);
        foreach (int side in new[] { -1, 1 })
            Assert.True(laid.Edge(enemy.X, enemy.Z + side * (CareerWalk.Touch + 100)) < PlaceLayout.Verge, "no way round");
    }

    [Fact]
    public void A_thing_is_walked_round()
    {
        var laid = PlaceLayout.Read("toaster-peak", """{ "roads": [ { "wide": 1400, "points": [[0,0],[9000,0],[14000,0]] } ], "things": [ { "name": "rock", "x": 2000, "z": 10, "solid": 200 } ] }""");
        var (x, z) = laid.Hold(1900, 0);
        Assert.Equal(200, Math.Sqrt((x - 2000) * (x - 2000) + (z - 10) * (z - 10)), 3);
        Assert.Equal("stones", laid.GroundAt(500, 300));
        Assert.Equal("grass", laid.GroundAt(500, 900));
        Assert.Equal(CareerWalk.Flat("toaster-peak").Count + 1, laid.Spots.Count);      // with the far door; spots the file leaves out stand somewhere
    }

    [Fact]
    public void Clicking_turns_the_wizard_to_where_it_goes()
    {
        var c = In("toaster-peak", 100);
        var w = At("toaster-peak", 3000, PlaceLayout.Of("toaster-peak").MiddleAt(3000));
        w.GoTo(w.X, w.Z + 600);
        Hold(w, c, 0, 0, 1);
        Assert.Equal(90, w.Turn, 0);
        Assert.False(w.Walks);
    }

    [Fact]
    public void Wisps_float_over_the_road()
    {
        var wisps = new CareerWisps();
        wisps.In("a", 12, 5, true, "bathtub-bay");
        var laid = PlaceLayout.Of("bathtub-bay");
        for (int i = 0; i < 300; i++) wisps.Step(.05, 0, 0, false, false);
        Assert.All(wisps.All, w => Assert.True(laid.Edge(w.X, w.Z) <= PlaceLayout.Verge + 1));
        Assert.True(wisps.All.Max(w => w.X) > 9000);
    }

    [Fact]
    public void A_wizard_takes_a_moment_to_get_going()
    {
        var c = In("toaster-peak", 100);
        var w = At("toaster-peak", 3000, PlaceLayout.Of("toaster-peak").MiddleAt(3000));
        double Next() { double way = w.Way; w.Step(.016, 0, -1, c, c); return w.Way - way; }
        double first = Next();
        Assert.InRange(first, .1, CareerWalk.DeepSpeed * .016 * .3);
        for (int i = 0; i < 12; i++) Next();
        Assert.Equal(CareerWalk.DeepSpeed * .016, Next(), 3);
        w.Step(.016, 0, 0, c, c);
        Assert.Equal(first, Next(), 3);
    }
}
