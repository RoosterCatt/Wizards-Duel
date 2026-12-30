using System.IO;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Career;

/// <summary>The pages of career mode for <c>--shot</c>, the same in both versions.</summary>
internal static class CareerShots
{
    /// <summary>A world for a picture: nothing is written down.</summary>
    private sealed class Still(Play.Careers.Career career, ContentPack pack, IReadOnlyList<CareerFriend>? friends = null, IReadOnlyList<RunningFight>? fights = null) : CareerGame(career, pack)
    {
        public override IReadOnlyList<RunningFight> Running => fights ?? base.Running;
        public override Play.Careers.Career World => Mine;
        public override bool OwnsWorld => true;
        public override IReadOnlyList<CareerFriend> Friends => friends ?? base.Friends;
        public override string? Travel(string place) { Mine = CareerRules.Enter(Mine, place); PutIn(place, through: true); return null; }
        public override string? Fight(WalkSpot spot) => null;
        public override string? Bet(int gold, bool hard) => null;
        public override string? Buy(MarketCard card) => null;
        public override string? Sell(string spell) => null;
        public override void Change(Play.Careers.Career mine) => Mine = mine;
        public override void Keep() { }
        protected override void SeenTo(double x) => Mine = Mine.With(Mine.At, Mine.StateOf(Mine.At) with { Seen = x });
    }

    private static readonly Guid Id = new(9, 9, 9, new byte[8]);

    /// <summary>A career at this level with the places before <paramref name="stretch"/> cleared and gear of its level on.</summary>
    internal static Play.Careers.Career At(string school, int level, int stretch, ContentPack pack)
    {
        var c = Play.Careers.Career.New(Id, 7, school, pack);
        foreach (var place in CareerMap.All.Where(p => p.Kind != PlaceKind.Square && p.Stretch < stretch))
            c = c.With(place.Id, c.StateOf(place.Id) with { Level = CareerLevels.BossLevel(place.Stretch) - 20, Cleared = true, Seen = CareerWalk.Wide });
        var worn = RunGear.Slots.Select(slot => pack.Gear.Where(g => RunGear.IsReal(g) && g.Slot == slot && g.Level <= level && (!g.SchoolOnly || g.School == school)).OrderByDescending(g => g.Level).FirstOrDefault()).Where(g => g is not null).Select(g => g!.Id).ToArray();
        var run = c.Wizard with { Level = level, GearWorn = worn, Gold = 340 + 9 * level, Bottles = Math.Min(4, stretch), FullBottles = 1, Xp = RunLevels.XpFor(level) * 2 / 5 };
        run = run with { Health = RunGear.MaxHealth(run) - 60 };
        return CareerSpells.LearnAllOwn(c with { Wizard = run }, pack);
    }

    /// <summary>The places in three dimensions: each from its start, and some of what stands in them. <see cref="CareerWalk.Deep"/> has to be on.</summary>
    public static IEnumerable<(string Name, CareerPage Page)> Deep(Func<IWalkLook> look)
    {
        var pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
        CareerWorld At3(string school, string place, int beaten, double share, double turn = 0, double off = 0, SpotKind? before = null, IReadOnlyList<CareerFriend>? friends = null, IReadOnlyList<RunningFight>? fights = null)
        {
            var laid = PlaceLayout.Of(place);
            var c = At(school, 34, 2, pack);
            foreach (string need in CareerMap.For(place).Needs) c = c.With(need, c.StateOf(need) with { Level = Math.Max(1, c.StateOf(need).Level), Cleared = true });
            if (place != CareerMap.Square) c = CareerRules.Enter(c, place);
            var ahead = CareerWalk.Spots(place).Where(s => s.Kind == SpotKind.Enemy).OrderBy(s => s.X).Take(beaten).ToArray();
            c = c.With(place, c.StateOf(place) with { Beaten = ahead.Select(s => s.Number).Where(n => !CareerDuels.Branches.Contains(n)).ToArray(), Rooms = beaten > 9 ? 3 : 0, Seen = beaten > 9 ? 1e6 : ahead.Length == 0 ? 2600 : ahead[^1].X + 700 });
            var game = new Still(c, pack, friends, fights);
            double x = laid.Start.X + (laid.MaxX - 2600 - laid.Start.X) * share;
            if (share == 0) game.Walker.PutDeep(place); else game.Walker.PutDeep(place, x, laid.MiddleAt(x) + off);
            if (before is { } kind) { game.Walker.PutBefore(place, kind); game.Walker.Look(180); }
            game.Walker.Look(turn);
            var page = new CareerWorld(game, look: look());
            for (int i = 0; i < 90; i++) page.Tick(.05);
            return page;
        }
        foreach (var p in CareerMap.All) yield return ($"deep-{p.Id}", At3("fire", p.Id, 0, 0));
        foreach (var p in CareerMap.All) yield return ($"deep-{p.Id}-middle", At3("storm", p.Id, 5, .45, 25));
        foreach (string id in new[] { CareerMap.Square, "toaster-peak", "bathtub-bay", "snoozing-hollow", "arc-1" }) yield return ($"film-{id}", At3("fire", id, 11, 0));
        yield return ("deep-shop", At3("fire", CareerMap.Square, 0, .2, before: SpotKind.Bazaar));
        // Everybody who lives in a house, the map, the world door and what the secret ones have.
        foreach (var place in CareerMap.All)
            foreach (var home in PlaceLayout.Of(place.Id).Things.Where(t => t.Home is not null))
            {
                var page = At3("fire", place.Id, 11, .5);
                page.Game.Walker.PutDeep(place.Id, home.Before(20).X, home.Before(20).Z);
                page.Game.Pass();
                var who = page.Game.Resident!;
                page.Game.Room!.PutDeep(home.Inside!, who.X - 330, who.Z + 90);
                for (int i = 0; i < 90; i++) page.Tick(.05);
                yield return ($"person-{home.Home}", page);
                if (who.Kind is not (SpotKind.SecretTrainer or SpotKind.SecretSeller or SpotKind.Trainer) || who.Number > 1) continue;
                page = At3("fire", place.Id, 11, .5);
                var mine = page.Game.Mine;
                page.Game.Change(mine with { Trained = mine.Trained.Concat(pack.Spells.Where(s => s.VersionOf is null && s.Level is > 0 and < 60).Select(s => s.Id)).Distinct().ToArray(), Wizard = mine.Wizard with { Level = 60, Gold = 900 } });
                page.Use(who);
                yield return ($"page-{home.Home}", page);
            }
        foreach (string id in new[] { CareerMap.Square, "toaster-peak", "bathtub-bay", "arc-1" })
        {
            var page = At3("fire", id, 5, .45, 25);
            page.OpenMap();
            yield return ($"map-{id}", page);
        }
        var library = At3("fire", CareerMap.Square, 0, 0);
        library.Use(new WalkSpot(SpotKind.Library, 0, 0, 0));
        yield return ("page-library", library);
        var picks = At3("fire", "bathtub-bay", 11, .5);
        var own = picks.Game.Mine;
        var dressed = pack.Gear.Where(g => RunGear.IsReal(g) && g.Level is >= 10 and <= 24 && RunGear.FitsSchool(g, "fire")).DistinctBy(g => g.Slot).Select(g => g.Id).ToArray();
        picks.Game.Change(own with { Wizard = own.Wizard with { GearWorn = dressed } });
        var chest = pack.Gear.Where(g => RunGear.IsReal(g) && g.Level is >= 28 and <= 35 && RunGear.FitsSchool(g, "fire")).DistinctBy(g => g.Slot).Take(3).Select(g => g.Id).ToArray();
        picks.Finished(new CareerResult(picks.Game.Mine, true, 4200, 131, Array.Empty<int>(), Array.Empty<CareerPlace>(), new IReadOnlyList<string>[] { chest }, true, false),
            CareerDuels.Fight(picks.Game.World, new[] { new CoopPlayer(picks.Game.Mine.Wizard, "Sam") }, "bathtub-bay", CareerFightKind.Boss, 0, pack));
        picks.Next();
        yield return ("page-pick", picks);
        var all = At3("fire", "toaster-peak", 11, .5);
        all.OpenMap(all: true);
        yield return ("map-all", all);
        var doors = At3("fire", "toaster-peak", 11, .5);
        doors.Use(new WalkSpot(SpotKind.Exit, 0, 0, 0));
        yield return ("page-doors", doors);
        foreach (string id in CareerMap.All.Select(p => p.Id))
        {
            var page = At3("fire", id, 11, .5);
            var hall = PlaceLayout.Of(id).Things.First(t => t.Home == "world-door");
            double a = hall.Turn * Math.PI / 180;
            page.Game.Walker.PutDeep(id, hall.X + Math.Cos(a) * 2300, hall.Z + Math.Sin(a) * 2300);
            page.Game.Walker.TurnTo(hall.Turn + 180, 360);
            for (int i = 0; i < 90; i++) page.Tick(.05);
            yield return ($"door-{id}", page);
        }
        // A walk along every road of every place, all of it in colour: the way ahead every few steps, and a look back from the end.
        foreach (var place in CareerMap.All)
        {
            int n = 0;
            foreach (var road in PlaceLayout.Of(place.Id).Roads)
            {
                double gone = 1e9;
                for (int i = 1; i < road.Line.Count; i++)
                {
                    var (was, now) = (road.Line[i - 1], road.Line[i]);
                    gone += Math.Sqrt((now.X - was.X) * (now.X - was.X) + (now.Z - was.Z) * (now.Z - was.Z));
                    bool last = i == road.Line.Count - 1;
                    if (gone < 2600 && !last) continue;
                    gone = 0;
                    var page = At3("fire", place.Id, 11, .5);
                    page.Game.Walker.PutDeep(place.Id, was.X, was.Z);
                    page.Game.Walker.TurnTo(Math.Atan2(now.Z - was.Z, now.X - was.X) * 180 / Math.PI + (last ? 180 : 0), 360);
                    for (int k = 0; k < 40; k++) page.Tick(.05);
                    yield return ($"tour-{place.Id}-{n++:00}", page);
                }
            }
        }
        // The yards of the schools, and every school tree in its pond.
        foreach (var (name, x, z, turn) in new[] { ("yard-south", 6750.0, 2650.0, 90.0), ("yard-north", 6750, -2650, 270), ("yard-middle", 5900, -350, 32) })
        {
            var page = At3("fire", CareerMap.Square, 0, .2);
            page.Game.Walker.PutDeep(CareerMap.Square, x, z);
            page.Game.Walker.TurnTo(turn, 360);
            for (int i = 0; i < 90; i++) page.Tick(.05);
            yield return (name, page);
        }
        foreach (var pond in PlaceLayout.Of(CareerMap.Square).Things.Where(t => t.Name.StartsWith("pond_", StringComparison.Ordinal)))
        {
            var page = At3("fire", CareerMap.Square, 0, .2);
            var house = PlaceLayout.Of(CareerMap.Square).Things.First(t => t.Home == "trainer-" + pond.Name[5..]);
            var (hx, hz) = house.Before(900);
            page.Game.Walker.PutDeep(CareerMap.Square, hx, hz);
            page.Game.Walker.TurnTo(Math.Atan2((pond.Z + house.Z) / 2 - hz, (pond.X + house.X) / 2 - hx) * 180 / Math.PI, 360);
            for (int i = 0; i < 90; i++) page.Tick(.05);
            yield return (pond.Name, page);
        }
        // The own trainer's window: blue before, yellow after.
        foreach (bool blue in new[] { true, false })
        {
            var page = At3("fire", CareerMap.Square, 0, .2);
            if (blue) page.Game.Change(page.Game.Mine with { Trained = Array.Empty<string>() });
            var house = PlaceLayout.Of(CareerMap.Square).Things.First(t => t.Home == "trainer-fire");
            page.Game.Walker.PutDeep(CareerMap.Square, house.Before(700).X, house.Before(700).Z);
            page.Game.Walker.TurnTo(house.Turn + 180, 360);
            for (int i = 0; i < 90; i++) page.Tick(.05);
            yield return (blue ? "window-blue" : "window-yellow", page);
        }
        foreach (int degrees in new[] { 60, 120, 180 })
        {
            var page = At3("fire", "toaster-peak", 11, .3);
            page.Look.Orbit(degrees);
            page.Tick(.05);
            yield return ($"front-{degrees}", page);
        }
        yield return ("deep-boss", At3("life", "bathtub-bay", 11, .5, before: SpotKind.Boss));
        yield return ("deep-back", At3("myth", "salad-garden", 11, .6, 180));
        // Round a house of every kind, in every room, and the spell that colours.
        CareerWorld Round(LaidThing house, string place, double degrees, double far = 1150)
        {
            var page = At3("fire", place, 11, .5);
            double a = (house.Turn + degrees) * Math.PI / 180;
            page.Game.Walker.PutDeep(place, house.X + Math.Cos(a) * far, house.Z + Math.Sin(a) * far);
            page.Game.Walker.TurnTo(house.Turn + degrees + 180, 360);
            for (int i = 0; i < 90; i++) page.Tick(.05);
            return page;
        }
        // A dark house shows its kind as well as an open one: barns and manors are all dark (user, 2026-12-26).
        string Kind(LaidThing t) => t.Inside ?? (t.Shut ? "in-" + new string(t.Name.TakeWhile(char.IsAsciiLetterLower).ToArray()) is var k && k.StartsWith("in-hat", StringComparison.Ordinal) ? "in-hat" : k : "stall");
        var houses = CareerMap.All.SelectMany(p => PlaceLayout.Of(p.Id).Things.Where(t => t.Inside is not null || t.Shut).Select(t => (Place: p.Id, House: t))).GroupBy(h => Kind(h.House)).Select(g => g.OrderBy(h => h.House.Shut).First()).ToList();
        if (CareerMap.All.SelectMany(p => PlaceLayout.Of(p.Id).Things.Where(t => t.Name.StartsWith("stall", StringComparison.Ordinal)).Select(t => (p.Id, t))).FirstOrDefault() is { t: not null } stall) houses.Add((stall.Id, stall.t));
        foreach (var (place, house) in houses)
            foreach (int degrees in new[] { 0, 50, 95, 180 }) yield return ($"house-{Kind(house)}-{degrees}", Round(house, place, degrees));
        // Every house there is, from the side: each place has huts of its own.
        foreach (var p in CareerMap.All)
            foreach (var house in PlaceLayout.Of(p.Id).Things.Where(t => t.Inside is not null || t.Shut).DistinctBy(t => t.Name))
                yield return ($"side-{p.Id}-{house.Name}", Round(house, p.Id, 62));
        foreach (var (place, house) in houses.Where(h => h.House.Inside is not null))
            foreach (int turn in new[] { 0, 130 })
            {
                var page = Round(house, place, 0);
                var (x, z) = house.Before(20);
                page.Game.Walker.PutDeep(place, x, z);
                page.Game.Pass();
                page.Game.Feet.Look(turn);
                for (int i = 0; i < 90; i++) page.Tick(.05);
                yield return ($"room-{house.Inside}-{turn}", page);
            }
        // What one sees on arriving, and the landmark with the world door inside.
        foreach (var place in CareerMap.All)
        {
            var laid = PlaceLayout.Of(place.Id);
            var page = At3("fire", place.Id, 11, .5);
            page.Game.Walker.PutDeep(place.Id, laid.Start.X, laid.Start.Z);
            page.Game.Walker.TurnTo(laid.Start.Turn, 360);
            for (int i = 0; i < 90; i++) page.Tick(.05);
            yield return ($"start-{place.Id}", page);
            foreach (var hall in laid.Things.Where(t => t.Home == "world-door"))
                foreach (int degrees in new[] { 0, 60, 180 }) yield return ($"landmark-{place.Id}-{degrees}", Round(hall, place.Id, degrees, 2300));
        }
        foreach (string place in new[] { "toaster-peak", "snoozing-hollow" })
            foreach (int tenths in new[] { 0, 4, 8, 13, 40 })
            {
                var c = At("fire", 34, 2, pack);
                foreach (string need in CareerMap.For(place).Needs) c = c.With(need, c.StateOf(need) with { Level = Math.Max(1, c.StateOf(need).Level), Cleared = true });
                c = CareerRules.Enter(c, place);
                c = c.With(place, c.StateOf(place) with { Beaten = Array.Empty<int>(), Cleared = false, Seen = 0 });
                var game = new Still(c, pack);
                double stop = PlaceLayout.Of(place).Parts[0] - CareerWalk.Before;
                game.Walker.PutDeep(place, stop, PlaceLayout.Of(place).MiddleAt(stop));
                var page = new CareerWorld(game, look: look());
                for (int i = 0; i < 90; i++) page.Tick(.05);
                if (tenths > 0) page.Colour();
                for (int i = 0; i < tenths * 2; i++) page.Tick(.05);
                yield return ($"colour-{place}-{tenths:00}", page);
            }
        var enemy = CareerWalk.Spots("bathtub-bay").Where(s => s.Kind == SpotKind.Enemy).OrderBy(s => s.X).ElementAt(3);
        yield return ("deep-friends", At3("ice", "bathtub-bay", 3, .3, friends: new[] { new CareerFriend(1, "Ben", "storm", 22, "bathtub-bay", enemy.X - 160, enemy.Z, false, false, true, Array.Empty<string>()) { Badge = "Notorious Noisemaker" }, new CareerFriend(2, "Mira", "life", 20, "bathtub-bay", enemy.X - 700, enemy.Z + 260, true, false, false, Array.Empty<string>()) },
            fights: new[] { new RunningFight(1, "bathtub-bay", enemy.X, enemy.Z, new[] { "Ben" }, true) }));
    }

    public static IEnumerable<(string Name, CareerPage Page)> Pages(string folder)
    {
        var pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
        var store = new CareerStore(Path.Combine(folder, "careers"));
        foreach (var (slot, career) in new[] { (1, At("fire", 34, 2, pack)), (2, At("life", 1, 1, pack)), (4, At("storm", 131, 5, pack)) }) store.Save("Sam", slot, career);
        yield return ("career-slots", new CareerHome(store, "Sam", pack));
        var fresh = new CareerHome(store, "Sam", pack);
        yield return ("career-new", After(fresh, "New_3"));

        CareerWorld World(Play.Careers.Career c, double x, IReadOnlyList<CareerFriend>? friends = null, IReadOnlyList<RunningFight>? fights = null)
        {
            var game = new Still(c, pack, friends, fights);
            game.Walker.Put(x);
            var page = new CareerWorld(game);
            for (int i = 0; i < 90; i++) page.Tick(.05);        // the name of the place is gone, the view stands
            return page;
        }
        var first = At("fire", 1, 1, pack);
        yield return ("career-square", World(first, 700));
        yield return ("career-square-trainers", World(At("ice", 34, 2, pack), 4000));

        Play.Careers.Career Going(Play.Careers.Career c, string place, int beaten, int rooms = 0)
        {
            foreach (string need in CareerMap.For(place).Needs) c = c.With(need, c.StateOf(need) with { Level = Math.Max(1, c.StateOf(need).Level), Cleared = true });
            c = CareerRules.Enter(c, place);
            var done = Enumerable.Range(0, 11).Where(i => i < beaten && !CareerDuels.Branches.Contains(i)).ToArray();
            return c.With(place, c.StateOf(place) with { Beaten = done, Rooms = rooms, Seen = beaten >= 11 ? CareerWalk.Wide : CareerWalk.SpotX(beaten) + 260 });
        }
        var friends = new[]
        {
            new CareerFriend(1, "Ben", "storm", 22, "bathtub-bay", 1900, CareerWalk.Road, false, false, false, Array.Empty<string>()) { Badge = "Notorious Noisemaker" }, new CareerFriend(2, "Mira Stormscale", "life", 20, "bathtub-bay", 2420, 1720, true, true, true, Array.Empty<string>()) { Badge = "Notorious Noisemaker" },
            new CareerFriend(3, "Tom", "death", 24, "square", 500, CareerWalk.Road, false, false, false, Array.Empty<string>()),
        };
        double there = CareerWalk.SpotX(4);
        yield return ("career-join", World(Going(At("ice", 22, 1, pack), "bathtub-bay", 4), there - 620, new[] { friends[0] with { X = there - 130, InFight = true } }, new[] { new RunningFight(1, "bathtub-bay", there, CareerWalk.Road, new[] { "Ben" }, true) }));
        yield return ("career-island", World(Going(first, "toaster-peak", 1), CareerWalk.SpotX(0) + 160));
        yield return ("career-friends", World(Going(At("fire", 22, 2, pack), "bathtub-bay", 5), 2160, friends));
        yield return ("career-island-end", World(Going(At("ice", 22, 2, pack), "bathtub-bay", 11, 3), 5000));
        foreach (var place in CareerMap.All.Where(p => p.Kind is PlaceKind.Arc)) yield return ($"career-{place.Id}", World(Going(At("myth", CareerLevels.BossLevel(place.Stretch), place.Stretch, pack), place.Id, 11, 3), 5000));
        yield return ("career-hidden-far", World(Going(At("balance", 45, 1, pack), "arc-1", 11), 1980));

        CareerWorld Using(Play.Careers.Career c, SpotKind kind, string? school = null)
        {
            var page = World(c, 520);
            page.Use(CareerWalk.Spots(c.At).First(s => s.Kind == kind && (school is null || s.School == school)));
            return page;
        }
        var some = At("fire", 34, 2, pack);
        yield return ("career-map", Using(some, SpotKind.Board));
        yield return ("career-map-late", After(Using(At("storm", 131, 5, pack), SpotKind.Board), "Place_arc-4"));
        yield return ("career-trainer", Using(some, SpotKind.Trainer, "fire"));
        yield return ("career-trainer-other", Using(some, SpotKind.Trainer, "ice"));
        var rich = some with { Wizard = some.Wizard with { Gold = 900 } };
        foreach (string card in CareerSpells.Shelf(pack, "ice").Skip(4).Take(3).Select(s => s.Id)) rich = CareerMarket.Put(CareerMarket.Gain(rich, card), card, "Mira");
        yield return ("career-market", Using(rich, SpotKind.Bazaar));
        yield return ("career-market-sell", After(Using(rich, SpotKind.Bazaar), "MarketSell"));
        yield return ("career-library", After(Using(some, SpotKind.Library), "Shelf_star"));
        yield return ("career-bet", Using(some, SpotKind.Bets));
        yield return ("career-hidden", Using(Going(At("fire", 60, 2, pack), "arc-1", 11), SpotKind.Hidden));
        var early = some;
        foreach (string need in CareerMap.For("arc-2").Needs) early = early.With(need, early.StateOf(need) with { Level = 24, Cleared = true });
        yield return ("career-warning", After(After(Using(early, SpotKind.Board), "Place_arc-2"), "Go"));

        // A real world with a real friend in it, on this computer only.
        store.Save("Mira", 1, At("life", 22, 2, pack));
        var (host, _) = HostCareer.Open(store, "Sam", 1, pack, null, port: 0);
        if (host is not null)
        {
            using var world = host;
            var joining = Task.Run(() => GuestCareer.Join(store, "Mira", 1, pack, null, $"127.0.0.1:{world.Port}"));
            for (int i = 0; i < 1000 && !(joining.IsCompleted && world.Friends.Count > 0); i++) { world.Pump(); Thread.Sleep(5); }
            using var guest = joining.IsCompletedSuccessfully ? joining.Result.Game : null; if (guest is null) throw new InvalidOperationException(joining.IsCompletedSuccessfully ? joining.Result.WhyNot : joining.Exception?.ToString() ?? "slow");
            CareerWorld.AddressesForTest = new[] { "Hamachi  25.12.34.56", "192.168.1.20" };
            foreach (var (name, game) in new (string, CareerGame?)[] { ("career-world-host", world), ("career-world-guest", guest) })
            {
                if (game is null) continue;
                for (int i = 0; i < 20; i++) { world.Pump(); guest?.Pump(); Thread.Sleep(5); }
                var page = new CareerWorld(game);
                for (int i = 0; i < 90; i++) page.Tick(.05);
                page.ShowFriends();
                yield return (name, page);
            }
            CareerWorld.AddressesForTest = null;
        }

        var won = World(Going(some, "bathtub-bay", 11, 3), 5200);
        var pieces = pack.Gear.Where(g => RunGear.IsReal(g) && g.Level is >= 25 and <= 35).DistinctBy(g => g.Slot).Take(3).Select(g => g.Id).ToArray();
        var fight = CareerDuels.Fight(won.Game.World, new[] { new CoopPlayer(won.Game.Mine.Wizard, "Sam") }, "bathtub-bay", CareerFightKind.Boss, 0, pack);
        var result = new CareerResult(some, true, 4200, 131, new[] { 35, 36 }, new[] { CareerMap.For("arc-2") }, new IReadOnlyList<string>[] { pieces }, true, true);
        won.Finished(result, fight);
        yield return ("career-won", won);
        var pick = World(Going(some, "bathtub-bay", 11, 3), 5200);
        pick.Finished(result, fight);
        yield return ("career-pick", After(pick, "WonOn"));
        var lost = World(some, 520);
        lost.Finished(new CareerResult(some, false, 0, 0, Array.Empty<int>(), Array.Empty<CareerPlace>(), Array.Empty<IReadOnlyList<string>>(), false, true), fight);
        yield return ("career-lost", lost);
    }

    /// <summary>The spell deck: a new storm wizard's, one of level 34 with gear, its treasure cards, a school's own cards, and the most a deck can hold.</summary>
    internal static IEnumerable<(string Name, CareerPage Page)> Decks()
    {
        var pack = CareerGear.Packed(RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack);
        CareerDeck Book(string school, int level, int stretch, int fill = 0)
        {
            var deck = new CareerDeck(new Still(At(school, level, stretch, pack), pack));
            for (int round = 0; round < fill; round++) foreach (var spell in deck.Shown) deck.PutIn(spell);
            if (fill > 0) deck.OpenTab(CareerDeck.All);
            return deck;
        }
        yield return ("deck-new", Book("storm", 1, 1));
        yield return ("deck-34", Book("ice", 34, 2, 2));
        yield return ("deck-34-school", After(Book("ice", 34, 2, 1), "Tab_ice", "PageOn"));
        yield return ("deck-34-treasure", After(Book("ice", 34, 2), "Treasure"));
        yield return ("deck-180", Book("fire", 180, 5, 4));
        yield return ("deck-clear", After(Book("life", 34, 2), "Clear"));
        var over = Book("storm", 34, 2, 1);
        over.Paint(NoBoard.Only, 2560, 1080);
        var square = over.Kit.Hots.First(h => h.Id == "Square_10");
        over.Move(square.X + 20, square.Y + 20);
        yield return ("deck-over", over);
    }

    /// <summary>The page after something on it was clicked; it has to be drawn once before, so it is drawn on nothing.</summary>
    internal static CareerPage After(CareerPage page, params string[] ids)
    {
        foreach (string id in ids)
        {
            page.Paint(NoBoard.Only, 1920, 1080);
            if (!page.Click(id)) throw new InvalidOperationException($"There is no {id} on this page: {string.Join(", ", page.Kit.Hots.Select(h => h.Id))}");
        }
        return page;
    }
}

/// <summary>A board that draws nothing and measures letters roughly, for clicking through pages without a screen.</summary>
internal sealed class NoBoard : Art.Look.IWideBoard
{
    public static readonly NoBoard Only = new();
    public List<string> Said { get; } = new();
    public bool Piece(string name, string colour, double x, double y, double scale = 1, in Art.Look.Placed how = default) => true;
    public double Wide(string text, double size) => text.Length * size * .75;
    public void Words(string text, double x, double y, double size, in Art.Look.Inked ink, double align = .5) => Say(text);
    public void Shape(string path, string? fill, string? line = null, double width = 0) { }
    public void Glow(double x, double y, double rx, double ry, string colour, double strength) { }
    public double TextWide(string text, double size, bool bold = true) => text.Length * size * .52;
    public void Text(string text, double x, double y, double size, string colour, double align = 0, bool bold = true) => Say(text);
    public void Push(double x, double y, double scale = 1, double turn = 0, double strength = 1) { }
    public void Pop() { }
    public void Photo(Art.Picture picture, double x, double y, double w, double h, double strength = 1) { }
    public void Moving(byte[] points, int wide, int high, double x, double y, double w, double h) { }
    public void Clip(double x, double y, double w, double h) { }
    private void Say(string text) { if (!ReferenceEquals(this, Only)) Said.Add(text); }
}
