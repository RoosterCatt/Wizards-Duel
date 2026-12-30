using ArcanaDuel.Content;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>Round 3 of the 3D test (user, 2026-12-25): people in their houses, houses that are shut, enemies that walk in circles, world doors, and what the secret ones teach and sell.</summary>
[Collection(nameof(DeepWalk))]
public sealed class DeepPeopleTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    public DeepPeopleTests() => CareerWalk.Deep = true;
    public void Dispose() => CareerWalk.Deep = false;

    private static Career In(string place, int level = 1)
    {
        var c = Career.New(new Guid(1, 2, 3, new byte[8]), 7, "fire", Pack);
        c = c with { Wizard = c.Wizard with { Level = level, Health = WizardLevels.Exact("fire", level).Health } };
        return c.With(place, c.StateOf(place) with { Level = 1, Seen = 1e6 }) with { At = place };
    }

    private sealed class Alone(Career career) : CareerGame(career, DeepPeopleTests.Pack)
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

    private const string Village = """
        { "roads": [ { "wide": 1800, "points": [[0,0],[6000,0],[14000,0]] } ], "things": [
          { "name": "hat", "x": 3000, "z": 1200, "turn": 270, "deep": 300, "solid": 300, "inside": "in-hat", "home": "trainer-fire" },
          { "name": "books", "x": 5000, "z": 1200, "turn": 270, "deep": 300, "solid": 300, "inside": "in-books", "home": "library" },
          { "name": "hat", "x": 7000, "z": 1200, "turn": 270, "deep": 300, "solid": 300, "shut": true } ] }
        """;

    [Fact]
    public void Who_lives_in_a_house_does_not_stand_in_the_street()
    {
        var laid = PlaceLayout.Read(CareerMap.Square, Village);
        Assert.DoesNotContain(laid.Spots, s => s.Kind == SpotKind.Trainer && s.School == "fire");
        Assert.DoesNotContain(laid.Spots, s => s.Kind == SpotKind.Library);
        Assert.Contains(laid.Spots, s => s.Kind == SpotKind.Trainer && s.School == "ice");           // no house: it stays outside
        Assert.Contains(laid.Spots, s => s.Kind == SpotKind.Bazaar);
    }

    [Theory]
    [InlineData("trainer-storm", SpotKind.Trainer, 2, "storm")]
    [InlineData("library", SpotKind.Library, 0, null)]
    [InlineData("decks", SpotKind.Decks, 0, null)]
    [InlineData("secret-trainer-2", SpotKind.SecretTrainer, 2, null)]
    [InlineData("secret-seller-3", SpotKind.SecretSeller, 3, null)]
    public void Somebody_stands_in_the_room_of_their_house(string home, SpotKind kind, int number, string? school)
    {
        var who = CareerPeople.In("in-hat", home)!;
        Assert.Equal((kind, number, school), (who.Kind, who.Number, who.School));
        var laid = PlaceLayout.Of("in-hat");
        var (x, z) = laid.Hold(who.X, who.Z);
        Assert.True(Math.Sqrt((x - who.X) * (x - who.X) + (z - who.Z) * (z - who.Z)) < CareerWalk.Reach * .8);
        Assert.Null(CareerPeople.In("in-hat", null));
        Assert.Null(CareerPeople.In("in-hat", "nobody-we-know"));
    }

    [Fact]
    public void The_first_world_door_of_every_place_stands_in_its_big_building()
    {
        foreach (var place in CareerMap.All)
        {
            var laid = PlaceLayout.Of(place.Id);
            var kind = place.Kind == PlaceKind.Square ? SpotKind.Board : SpotKind.Exit;
            var hall = Assert.Single(laid.Things, t => t.Home == "world-door");
            Assert.Equal("in-world", hall.Inside);
            Assert.DoesNotContain(laid.Spots, s => s.Kind == kind && s.Number == 0);          // not on the street as well
            var door = CareerPeople.In(hall.Inside!, hall.Home, place.Id)!;
            Assert.Equal((kind, 0), (door.Kind, door.Number));
            // One can walk up to it from the door of the building.
            var (person, room) = (PlaceLayout.Of("in-world").Person, PlaceLayout.Of("in-world"));
            var (x, z) = room.Hold(person.X - CareerWalk.Reach * .8, person.Z);
            Assert.True(Math.Sqrt((x - person.X) * (x - person.X) + (z - person.Z) * (z - person.Z)) <= CareerWalk.Reach, place.Id);
        }
    }

    [Fact]
    public void A_journey_ends_at_the_world_door_of_the_other_place()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wd-door-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (game, _) = SoloCareer.Open(new CareerStore(folder), "Ann", 1, Pack, In(CareerMap.Square));
            foreach (string place in new[] { "toaster-peak", CareerMap.Square })
            {
                Assert.Null(game!.Travel(place));
                Assert.Equal("world-door", game.House?.Home);
                Assert.Equal(place == CareerMap.Square ? SpotKind.Board : SpotKind.Exit, game.Near?.Kind);
                Assert.False(game.AtDoor);
                // It comes out of the door: it looks into the room, and the way out is ahead.
                var (door, room) = (game.Resident!, game.Room!);
                Assert.True(Math.Cos(room.Turn * Math.PI / 180) * (door.X - room.X) + Math.Sin(room.Turn * Math.PI / 180) * (door.Z - room.Z) < 0, "it looks at the door");
                // Outside it is before the big building, where a saved career goes on.
                room.PutDeep(game.House!.Inside!, -1000, 0);
                Assert.True(game.Pass());
                Assert.InRange(game.Walker.Away(PlaceLayout.Of(place).Things.Single(t => t.Home == "world-door").X, PlaceLayout.Of(place).Things.Single(t => t.Home == "world-door").Z), 0, 1500);
            }
            game!.Dispose();
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    [Theory, MemberData(nameof(Islands))]
    public void No_enemy_waits_before_the_big_building_and_it_has_its_colours(string place)
    {
        var hall = PlaceLayout.Of(place).Things.Single(t => t.Home == "world-door");
        Assert.NotNull(CareerPeople.In(hall.Inside!, hall.Home!, place));          // a journey ends before it
        var walker = new Walker();
        walker.PutAtHall(place);
        var near = PlaceLayout.Of(place).Spots.Where(s => s.Kind is SpotKind.Enemy or SpotKind.Boss).MinBy(s => walker.Away(s.X, s.Z))!;
        Assert.True(walker.Away(near.X, near.Z) > 190 + CareerWalk.Touch + 60, $"enemy {near.Number} is {walker.Away(near.X, near.Z):0} away");
        Assert.True(walker.X < CareerWalk.Coloured(In(place) is var c ? c.With(place, c.StateOf(place) with { Seen = 0 }) : c), "it stands in pencil");
    }

    [Fact]
    public void Whoever_comes_back_to_the_square_stands_before_its_big_building()
    {
        var walker = new Walker();
        walker.PutAtHall(CareerMap.Square);
        var hall = PlaceLayout.Of(CareerMap.Square).Things.Single(t => t.Home == "world-door");
        Assert.InRange(walker.Away(hall.X, hall.Z), hall.Solid, hall.Solid + 700);
        Assert.Null(PlaceLayout.Of(CareerMap.Square).DoorAt(walker.X, walker.Z));             // not in its door again
        Assert.Equal(0, Walker.Angle(walker.Turn - hall.Turn), 3);                            // and looks away from it
    }

    [Theory, MemberData(nameof(Islands))]
    public void Nobody_arrives_in_front_of_an_enemy_or_in_pencil(string place)
    {
        var walker = new Walker();
        walker.PutDeep(place);
        var near = PlaceLayout.Of(place).Spots.Where(s => s.Kind is SpotKind.Enemy or SpotKind.Boss).MinBy(s => walker.Away(s.X, s.Z))!;
        Assert.True(walker.Away(near.X, near.Z) > 190 + CareerWalk.Touch + 60, $"enemy {near.Number} is {walker.Away(near.X, near.Z):0} away");
        Assert.True(walker.X < CareerWalk.Coloured(In(place)), "it stands in pencil");
    }

    [Fact]
    public void In_a_house_the_one_who_lives_there_is_near()
    {
        var g = new Alone(In(CareerMap.Square));
        var house = PlaceLayout.Of(CareerMap.Square).Things.First(t => t.Home == "trainer-ice");
        g.Walker.PutDeep(CareerMap.Square, house.Before(20).X, house.Before(20).Z);
        Assert.True(g.AtDoor);
        Assert.Null(g.Resident);
        g.Pass();
        Assert.Same(house, g.House);
        Assert.Equal("ice", g.Resident!.School);
        Assert.Null(g.Near);
        g.Room!.PutDeep(house.Inside!, g.Resident.X - 200, g.Resident.Z);
        Assert.Equal(g.Resident, g.Near);
        g.Room!.PutDeep(house.Inside!, -1000, 0);
        Assert.True(g.Pass());
        Assert.Null(g.House);
        Assert.Null(g.Resident);
    }

    [Fact]
    public void The_window_is_blue_while_the_own_trainer_has_something_new()
    {
        var c = In(CareerMap.Square);
        c = CareerSpells.LearnAllOwn(c, Pack);
        Assert.Null(CareerPeople.News(c, Pack));
        c = c with { Trained = Array.Empty<string>() };
        Assert.Equal("trainer-" + c.School, CareerPeople.News(c, Pack));
    }

    [Fact]
    public void Nobody_gets_into_a_dark_house()
    {
        var laid = PlaceLayout.Read(CareerMap.Square, Village);
        var shut = laid.Things.Single(t => t.Shut);
        Assert.Null(laid.DoorAt(shut.Before(20).X, shut.Before(20).Z));
        Assert.DoesNotContain(CareerMap.All.SelectMany(p => PlaceLayout.Of(p.Id).Things), t => t.Shut && t.Inside is not null);
    }

    [Fact]
    public void Every_open_house_has_somebody_in_it()
    {
        foreach (var place in CareerMap.All)
            foreach (var t in PlaceLayout.Of(place.Id).Things.Where(t => t.Inside is not null))
                Assert.True(CareerPeople.In(t.Inside!, t.Home, place.Id) is not null, $"{place.Id}: nobody is home in {t.Name}");
        Assert.DoesNotContain(PlaceLayout.Of(CareerMap.Square).Spots, s => s.Kind == SpotKind.Potions);          // the seller is in the teapot
    }

    [Fact]
    public void The_trainers_stand_in_groups_each_with_its_school_tree_in_a_pond()
    {
        var laid = PlaceLayout.Of(CareerMap.Square);
        LaidThing House(string school) => laid.Things.Single(t => t.Home == "trainer-" + school);
        double Away(LaidThing a, LaidThing b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        string[][] groups = [["fire", "ice", "storm"], ["life", "myth", "death"]];
        foreach (var group in groups)
        {
            var others = CareerWalk.TrainerRow.Except(group).Select(House).ToArray();
            double widest = group.Max(a => group.Max(b => Away(House(a), House(b))));
            Assert.True(widest < group.Min(a => others.Min(o => Away(House(a), o))), $"{group[0]} and its group stand {widest:0} apart");
        }
        foreach (string school in CareerWalk.TrainerRow)
        {
            var pond = laid.Things.Single(t => t.Name == "pond_" + school);
            Assert.True(CareerWalk.TrainerRow.All(s => Away(pond, House(school)) <= Away(pond, House(s)) + 60), $"the pond of {school} is nearer to another house");
            Assert.True(pond.Solid > 200);
            var (x, z) = House(school).Before(60);
            Assert.True(Math.Sqrt((x - pond.X) * (x - pond.X) + (z - pond.Z) * (z - pond.Z)) > pond.Solid + 100, $"the pond of {school} is before its door");
        }
    }

    // ---- enemies on their rounds

    [Fact]
    public void Enemies_walk_in_circles_and_the_boss_stays()
    {
        var g = new Alone(In("toaster-peak"));
        g.Walker.PutDeep("toaster-peak");
        var home = PlaceLayout.Of("toaster-peak").Spots.Where(s => s.Kind == SpotKind.Enemy).OrderBy(s => s.X).First();
        WalkSpot Now() => g.Spots.Single(s => s.Kind == SpotKind.Enemy && s.Number == home.Number);
        double far = 0, near = 1e9, turned = 0;
        var was = Now();
        for (int i = 0; i < 60 * 12; i++)
        {
            g.Step(1 / 60.0, 0, 0);
            var now = Now();
            double step = Math.Sqrt((now.X - was.X) * (now.X - was.X) + (now.Z - was.Z) * (now.Z - was.Z));
            Assert.InRange(step, 0, 6);                 // never a jump
            if (step > .5) Assert.InRange(Math.Abs(Walker.Angle(Math.Atan2(now.Z - was.Z, now.X - was.X) * 180 / Math.PI - now.Turn)), 0, 25);          // it looks where it goes
            turned += Walker.Angle(now.Turn - was.Turn) is var a && i > 0 ? Math.Abs(a) : 0;
            double off = Math.Sqrt((now.X - home.X) * (now.X - home.X) + (now.Z - home.Z) * (now.Z - home.Z));
            (far, near, was) = (Math.Max(far, off), Math.Min(near, off), now);
        }
        Assert.InRange(far, 100, 260);
        Assert.True(turned > 330, $"it turned only {turned:0} degrees");
        var boss = PlaceLayout.Of("toaster-peak").Spots.Single(s => s.Kind == SpotKind.Boss);
        Assert.Equal((boss.X, boss.Z), g.Spots.Where(s => s.Kind == SpotKind.Boss).Select(s => (s.X, s.Z)).Single());
    }

    // ---- and the chase

    /// <summary>A wizard near the first enemy of Toaster Peak that guards no chest, after the peace of arriving.</summary>
    private static (Alone Game, WalkSpot Home, Func<WalkSpot> Now) Hunted(double away, int level = 1, bool guard = false)
    {
        var g = new Alone(In("toaster-peak", level));
        var home = PlaceLayout.Of("toaster-peak").Spots.Where(s => s.Kind == SpotKind.Enemy && CareerDuels.Branches.Contains(s.Number) == guard).OrderBy(s => s.X).First();
        g.Walker.PutDeep("toaster-peak");
        g.Step(.01, 0, 0);
        g.Walker.Put(home.X - away, home.Z);
        return (g, home, () => g.Spots.Single(s => s.Kind == SpotKind.Enemy && s.Number == home.Number));
    }
    private static WalkSpot? Wait(Alone g, double seconds)
    {
        for (int i = 0; i < seconds * 60; i++) if (g.Step(1 / 60.0, 0, 0) is { } met) return met;
        return null;
    }
    private static double Far(WalkSpot a, WalkSpot b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    [Fact]
    public void An_enemy_comes_for_a_wizard_who_stands_near_but_not_before_the_peace_is_over()
    {
        var (g, home, _) = Hunted(380);
        Assert.Null(Wait(g, FoeRounds.Peace - .2));
        var met = Wait(g, 5);
        Assert.Equal((SpotKind.Enemy, home.Number), (met!.Kind, met.Number));
    }

    [Fact]
    public void It_does_not_come_from_far_nor_for_a_wizard_far_above_it()
    {
        Assert.Null(Wait(Hunted(FoeRounds.Notices + FoeRounds.Round + 60).Game, 12));
        Assert.Null(Wait(Hunted(300, level: 100).Game, 12));
        Assert.NotNull(Wait(Hunted(300).Game, 12));             // CONTROL
    }

    [Fact]
    public void Who_runs_gets_away_and_the_enemy_goes_back_to_its_round()
    {
        var (g, home, now) = Hunted(400);
        for (int i = 0; i < 60 * 12 && Far(now(), home) < FoeRounds.Round + 20; i++) g.Step(1 / 60.0, 0, 0);
        Assert.True(Far(now(), home) > FoeRounds.Round, "it did not come");
        g.Walker.Put(home.X - 1500, home.Z);
        var was = now();
        for (int i = 0; i < 60 * 10; i++)
        {
            Assert.Null(g.Step(1 / 60.0, 0, 0));
            Assert.InRange(Far(now(), was), 0, FoeRounds.Back / 60 * 3 + 1.1);               // never a jump
            was = now();
        }
        Assert.InRange(Far(now(), home), 0, FoeRounds.Round + 20);
        double x = now().X, z = now().Z;
        Wait(g, 1);
        Assert.NotEqual((x, z), (now().X, now().Z));            // and walks on
    }

    [Fact]
    public void The_guard_of_a_chest_stays_with_it()
    {
        var (g, home, now) = Hunted(FoeRounds.GuardLetsGo + 40, guard: true);
        for (int i = 0; i < 60 * 12; i++)
        {
            Assert.Null(g.Step(1 / 60.0, 0, 0));
            Assert.InRange(Far(now(), home), 0, FoeRounds.GuardLetsGo);
        }
    }

    [Fact]
    public void A_wizard_is_a_little_faster() => Assert.InRange(FoeRounds.Chase / CareerWalk.DeepSpeed, .75, .95);

    public static IEnumerable<object[]> Islands => CareerMap.All.Where(p => p.Kind != PlaceKind.Square).Select(p => new object[] { p.Id });

    [Theory, MemberData(nameof(Islands))]
    public void No_enemy_of_any_place_jumps_or_leaves_the_road(string place)
    {
        var g = new Alone(In(place));
        g.Walker.PutDeep(place);
        var laid = PlaceLayout.Of(place);
        WalkSpot[] Now() => g.Spots.Where(s => s.Kind == SpotKind.Enemy).OrderBy(s => s.Number).ToArray();
        var was = Now();
        for (int i = 0; i < 60 * 12; i++)
        {
            g.Step(1 / 60.0, 0, 0);
            var now = Now();
            for (int k = 0; k < now.Length; k++)
            {
                double step = Math.Sqrt((now[k].X - was[k].X) * (now[k].X - was[k].X) + (now[k].Z - was[k].Z) * (now[k].Z - was[k].Z));
                Assert.True(step < 12, $"{place}: enemy {now[k].Number} jumps {step:0} at {now[k].X:0} {now[k].Z:0}");
                Assert.True(laid.Edge(now[k].X, now[k].Z) <= PlaceLayout.Verge + 1, $"{place}: enemy {now[k].Number} leaves the road");
            }
            was = now;
        }
    }

    [Fact]
    public void An_enemy_that_does_not_chase_never_walks_into_somebody_and_walking_into_one_is_a_touch()
    {
        var g = new Alone(In("toaster-peak", 100));             // far above them: nobody comes for this wizard
        var home = PlaceLayout.Of("toaster-peak").Spots.Where(s => s.Kind == SpotKind.Enemy).OrderBy(s => s.X).First();
        g.Walker.PutDeep("toaster-peak", home.X - 400, home.Z);
        WalkSpot Now() => g.Spots.Single(s => s.Kind == SpotKind.Enemy && s.Number == home.Number);
        for (int i = 0; i < 60 * 15; i++)
        {
            Assert.Null(g.Step(1 / 60.0, 0, 0));
            Assert.True(g.Walker.Away(Now().X, Now().Z) >= CareerWalk.Touch - 1);
        }
        g = new Alone(In("toaster-peak"));
        g.Walker.PutDeep("toaster-peak", home.X - 500, home.Z);
        WalkSpot? met = null;
        for (int i = 0; i < 60 * (FoeRounds.Peace - 1) && met is null; i++)          // in the peace of arriving: the wizard walks, not the enemy
        {
            g.Walker.TurnTo(Math.Atan2(Now().Z - g.Walker.Z, Now().X - g.Walker.X) * 180 / Math.PI, 360);
            met = g.Step(1 / 60.0, 0, -1);
        }
        Assert.Equal((SpotKind.Enemy, home.Number), (met!.Kind, met.Number));
    }

    [Fact]
    public void An_enemy_in_pencil_does_not_move()
    {
        var c = In("toaster-peak");
        var g = new Alone(c.With("toaster-peak", c.StateOf("toaster-peak") with { Seen = 0 }));
        var last = PlaceLayout.Of("toaster-peak").Spots.Last(s => s.Kind == SpotKind.Enemy);
        for (int i = 0; i < 120; i++) g.Step(1 / 60.0, 0, 0);
        var now = g.Spots.Single(s => s.Kind == SpotKind.Enemy && s.Number == last.Number);
        Assert.Equal((last.X, last.Z), (now.X, now.Z));
    }

    // ---- world doors

    [Fact]
    public void A_second_world_door_stands_beside_the_boss_once_it_is_beaten()
    {
        foreach (var place in CareerMap.All.Where(p => p.Kind != PlaceKind.Square))
        {
            var laid = PlaceLayout.Of(place.Id);
            var (door, boss) = (laid.Spots.Single(s => s.Kind == SpotKind.Exit && s.Number == 1), laid.Spots.Single(s => s.Kind == SpotKind.Boss));
            double away = Math.Sqrt((door.X - boss.X) * (door.X - boss.X) + (door.Z - boss.Z) * (door.Z - boss.Z));
            Assert.InRange(away, 380, 1100);
            var (x, z) = laid.Hold(door.X, door.Z);
            Assert.True(Math.Abs(x - door.X) + Math.Abs(z - door.Z) < 200, $"{place.Id}: the door is out of reach");
            var c = In(place.Id);
            Assert.False(CareerWalk.IsThere(c, c, door));
            Assert.True(CareerWalk.IsThere(c.With(place.Id, c.StateOf(place.Id) with { Beaten = new[] { CareerRules.BossSpot } }), c, door));
        }
    }

    // ---- the secret ones

    [Fact]
    public void A_secret_trainer_teaches_the_other_versions_of_spells_one_knows()
    {
        var c = In("toaster-peak", 60);
        Assert.Empty(CareerSecrets.Lessons(c with { Trained = Array.Empty<string>() }, Pack, 1));
        var card = Pack.Spells.First(s => s.VersionOf is not null && s.SchoolId == "fire" && s.Level <= 60 && s.AllowedInPvE && s.GoesInDecks);
        c = c with { Trained = new[] { card.VersionOf! }, PointsSpent = 0 };
        var lessons = CareerSecrets.Lessons(c, Pack, 1);
        Assert.Contains(lessons, l => l.Spell.Id == card.Id && l.Points == 1 && l.WhyNot is null);
        Assert.All(lessons, l => Assert.Equal(card.VersionOf, l.Spell.VersionOf));
        Assert.Empty(CareerSecrets.Lessons(c, Pack, 2));                    // another school's
        int before = CareerSpells.PointsLeft(c);
        var learned = CareerSecrets.Learn(c, Pack, 1, card.Id);
        Assert.True(CareerSpells.IsTrained(learned, card.Id));
        Assert.Equal(before - 1, CareerSpells.PointsLeft(learned));
        Assert.Same(learned, CareerSecrets.Learn(learned, Pack, 1, card.Id));           // not twice
        var poor = c with { PointsSpent = CareerSpells.PointsAt(60) };
        Assert.All(CareerSecrets.Lessons(poor, Pack, 1), l => Assert.NotNull(l.WhyNot));
        Assert.Same(poor, CareerSecrets.Learn(poor, Pack, 1, card.Id));
    }

    [Fact]
    public void Every_version_has_one_secret_trainer_and_every_secret_seller_its_own_cards_at_the_price_of_the_bazaar()
    {
        var all = In("toaster-peak", 180) with { Trained = Pack.Spells.Where(s => s.VersionOf is null).Select(s => s.Id).ToArray() };
        var taught = new[] { 1, 2, 3 }.SelectMany(n => CareerSecrets.Lessons(all, Pack, n)).Select(l => l.Spell.Id).ToArray();
        Assert.Equal(taught.Length, taught.Distinct().Count());
        Assert.True(taught.Length > 200, $"{taught.Length} versions");
        var rich = In("toaster-peak", 60) is var r ? r with { Wizard = r.Wizard with { Gold = 100000 } } : null!;
        var bazaar = CareerMarket.Offers(rich, Pack).Select(o => o.Slot).ToHashSet();
        foreach (int n in new[] { 1, 2, 3 })
        {
            var offers = CareerSecrets.Offers(rich, Pack, n);
            Assert.Equal(CareerSecrets.Wares, offers.Count);
            Assert.All(offers, o => { Assert.NotNull(o.Spell.VersionOf); Assert.True(o.Spell.Level <= 60); Assert.Equal(CareerMarket.BuyPrice(rich, Pack, o.Spell), o.Price); Assert.DoesNotContain(o.Slot, bazaar); });
            var bought = CareerMarket.Buy(rich, offers[0]);
            Assert.Equal(1, bought.Cards[offers[0].Spell.Id]);
            Assert.DoesNotContain(CareerSecrets.Offers(bought, Pack, n), o => o.Slot == offers[0].Slot);          // each once, till the next trip
            Assert.Equal(CareerMarket.Offers(rich, Pack).Select(o => o.Spell.Id), CareerMarket.Offers(bought, Pack).Select(o => o.Spell.Id));
        }
    }
}
