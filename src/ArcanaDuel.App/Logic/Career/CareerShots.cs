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
        public override string? Travel(string place) { Mine = CareerRules.Enter(Mine, place); return null; }
        public override string? Fight(WalkSpot spot) => null;
        public override string? Bet(int gold, bool hard) => null;
        public override string? Buy(MarketCard card) => null;
        public override string? Sell(string spell) => null;
        public override void Change(Play.Careers.Career mine) => Mine = mine;
        public override void Keep() { }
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
            new CareerFriend(1, "Ben", "storm", 22, "bathtub-bay", 1900, CareerWalk.Road, false, false, false, Array.Empty<string>()), new CareerFriend(2, "Mira Stormscale", "life", 20, "bathtub-bay", 2420, 1720, true, true, true, Array.Empty<string>()),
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
