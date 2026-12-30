using System.Diagnostics;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Career mode in the Linux window: slots, the world with its keys and mouse, a whole fight, the bazaar and the deck editor.</summary>
[Collection("GlSounds")]
public sealed class CareerScreenGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-career-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private AppRouter Router(string name = "Tester", PlaySpeed speed = PlaySpeed.Instant)
    {
        string root = name == "Tester" ? _root : Path.Combine(_root, name);
        Sketch.Answer = _ => true;
        if (!Directory.Exists(root)) new Settings { Speed = speed, LastPlayer = new PlayerStore(Path.Combine(root, "players")).SignIn(name, out _)!.Name }.Save(root);
        var router = new AppRouter(root, title: true) { DuelClock = () => _now, HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static T Find<T>(Element e, Func<T, bool>? where = null) where T : Element => Look(e, where) ?? throw new InvalidOperationException("no " + typeof(T).Name);

    private static T? Look<T>(Element e, Func<T, bool>? where) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Look(c, where) is { } hit) return hit;
        return null;
    }

    private static void Click(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var r = HoverTip.OnScreen(Find<ActionButton>(router.Root, b => b.Text == text));
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static CareerHome Home(AppRouter router)
    {
        Click(router, "Play");
        Assert.IsType<ModesPage>(router.Current).Select(GameModes.Career);
        Click(router, "Go");
        Assert.Equal(AppRouter.Route.Careers, router.CurrentRoute);
        return Assert.IsType<CareerHomePage>(router.Current).Home;
    }

    private static CareerScreen World(AppRouter router)
    {
        router.Host.Layout(W, H);
        return Assert.IsType<CareerScreen>(router.Current);
    }

    /// <summary>One picture of the window: a page takes the keys when it is first drawn.</summary>
    private static void Draw(AppRouter router) => Draw2DSurface.RenderRgba(W, H, router.Render);

    private static CareerScreen Start(AppRouter router, string school)
    {
        CareerShots.After(Home(router), "New_1", "School_" + school, "NewStart");
        return World(router);
    }

    [Fact]
    public void TheKeysWalk_AndLettingGoStops()
    {
        var router = Router();
        var world = Start(router, "storm");
        Draw(router);
        double from = world.World.Game.Walker.X;
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: Key.D));
        for (int i = 0; i < 20; i++) router.Tick(.05);
        double there = world.World.Game.Walker.X;
        Assert.True(there > from + 100, $"{from} to {there}");
        router.Dispatch(new WindowEvent(WindowEventKind.KeyUp, 0, 0, Key: Key.D));
        for (int i = 0; i < 20; i++) router.Tick(.05);
        Assert.InRange(world.World.Game.Walker.X, there - 1, there + 60);
        router.SaveAndClose();

        var again = Router();
        CareerShots.After(Home(again), "Continue_1");
        Assert.InRange(World(again).World.Game.Walker.X, there - 1, there + 60);
    }

    [Fact]
    public void TheMusicKnowsThePlace_AndHearsOfAJourney()
    {
        var router = Router();
        var page = Start(router, "ice");
        Assert.Equal(new SongScene(SongPlace.Lobby, 0, null, "square"), router.SceneOf(page));
        int moved = 0;
        page.World.Tick(.01);
        page.World.Moved += () => moved++;
        page.World.Tick(.01);
        Assert.Equal(0, moved);
        Assert.Null(page.World.Game.Travel("toaster-peak"));
        page.World.Tick(.01);
        Assert.Equal(1, moved);
        Assert.Equal(new SongScene(SongPlace.Explore, 1, null, "toaster-peak"), router.SceneOf(page));
        Assert.Null(page.World.Game.Fight(CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy)));
        Assert.Equal(new SongScene(SongPlace.Fight, 1, null, "toaster-peak"), router.SceneOf(Assert.IsType<DuelScreen>(router.Current)));
    }

    [Fact]
    public void AWholeFight_ComesBackToTheWorld()
    {
        var router = Router();
        var game = Start(router, "fire").World.Game;
        Assert.Null(game.Travel("toaster-peak"));
        var first = CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy);
        Assert.Null(game.Fight(first));
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        var wall = Stopwatch.StartNew();
        while (router.CurrentRoute == AppRouter.Route.Duel && wall.Elapsed.TotalSeconds < 60)
        {
            if (router.Current is DuelScreen { InputShown: true } && router.Session is { IsChoosing: true } session) Choose(session);
            _now = _now.AddMilliseconds(100);
            router.Tick(.1);
            if (router.Current is DuelScreen) router.Host.Layout(W, H);
        }
        var world = World(router);
        Assert.True(world.World.IsBusy);
        bool won = game.Mine.At == "toaster-peak";
        Assert.Equal(won, game.Mine.StateOf("toaster-peak").Beaten.Any());
        Assert.Equal(won, game.Mine.Wizard.Gold > 0);
        world.World.Tick(.1);
        CareerShots.After(world.World, "WonOn");
    }

    private static void Choose(DuelSession session)
    {
        var view = session.View;
        foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipCost))
        {
            var options = Targeting.For(view, card);
            Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
            if ((options.NeedsChoice && target is null) || WhyNot.Cast(view, card.Id, true) is not null) continue;
            if (session.Cast(card.Id, target).Accepted) return;
        }
        session.Pass();
    }

    [Fact]
    public void AFriendComesIn_FightsAlong_AndGoesHomeWhenTheWorldCloses()
    {
        var host = Router();
        Start(host, "fire");
        CareerShots.After(World(host).World, "Menu");
        CareerShots.After(((CareerHomePage)host.Current).Home, "Friends_1", "Invite_1");
        var world = Assert.IsType<HostCareer>(World(host).World.Game);
        var friend = Router("Mira", PlaySpeed.Fast);
        Start(friend, "ice");
        CareerShots.After(World(friend).World, "Menu");
        CareerShots.After(((CareerHomePage)friend.Current).Home, "Friends_1", "Join_1");
        var door = Assert.IsType<OthersPage>(friend.Current);
        door.Address = $"127.0.0.1:{world.Port}";
        Click(friend, "Join");
        Both(() => friend.Career is GuestCareer && world.Friends.Count == 1, "Mira is in");
        var guest = (GuestCareer)friend.Career!;
        Assert.Null(world.Travel("toaster-peak"));
        Assert.Null(guest.Travel("toaster-peak"));
        Both(() => world.Friends[0].At == "toaster-peak", "both are on the island");
        int more = 60;
        Both(() => more-- < 0, "a moment later");
        Assert.Null(guest.Fight(CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy)));
        Both(() => host.Current is DuelScreen && friend.Current is DuelScreen, "both see the fight");
        // They play at different speeds: both are asked, and one against one it is the host's pick (user 2026-12-23).
        var (hosts, miras) = ((DuelScreen)host.Current, (DuelScreen)friend.Current);
        Both(() => hosts.PicksSpeed && miras.PicksSpeed, "both are asked for one speed");
        Assert.Equal(new[] { "Mira plays at Fast", "Tester plays at Instant" }, miras.SpeedChoice.Words.Order());
        miras.SpeedChoice.Pick(PlaySpeed.Fast);
        hosts.SpeedChoice.Pick(PlaySpeed.Normal);
        Both(() => !hosts.PicksSpeed && !miras.PicksSpeed, "the vote is over");
        Assert.True(hosts.SpeedIs == PlaySpeed.Normal && miras.SpeedIs == PlaySpeed.Normal);
        miras.PickSpeed(PlaySpeed.Instant);         // later all must agree
        Both(() => hosts.SpeedYesShown && hosts.SpeedPromptShown, "the host is asked");
        Click(host, "Yes");
        Both(() => hosts.SpeedIs == PlaySpeed.Instant && miras.SpeedIs == PlaySpeed.Instant, "both play at Instant");
        host.SaveAndClose();
        Both(() => friend.CurrentRoute == AppRouter.Route.Careers, "Mira is home", hostToo: false);
        Assert.Contains("closed their world", ((CareerHomePage)friend.Current).Home.Note);

        void Both(Func<bool> done, string what, bool hostToo = true)
        {
            for (int i = 0; i < 1500 && !done(); i++)
            {
                _now = _now.AddMilliseconds(30);
                if (hostToo) host.Tick(.03);
                friend.Tick(.03);
                Thread.Sleep(5);
            }
            Assert.True(done(), what);
        }
    }

    [Fact]
    public void TheBazaar_BuysAndSellsCards_AndItsOtherDoorIsTheOneForGear()
    {
        var router = Router();
        var page = Start(router, "fire").World;
        var game = page.Game;
        game.Change(game.Mine with { Wizard = game.Mine.Wizard with { Gold = 900 } });
        page.Use(game.Spots.First(s => s.Kind == SpotKind.Bazaar));
        var offer = CareerMarket.Offers(game.Mine, game.Pack).First(o => o.Spell.Level <= 1);
        CareerShots.After(page, $"BuyCard_{offer.Slot}");
        Assert.Equal((900 - offer.Price, true), (game.Mine.Wizard.Gold, game.Mine.Cards.ContainsKey(offer.Spell.Id)));
        CareerShots.After(page, "MarketSell", $"SellCard_{offer.Spell.Id}");
        Assert.True(game.Mine.Wizard.Gold > 900 - offer.Price);
        CareerShots.After(page, "MarketGear");
        Assert.Equal(AppRouter.Route.RunEvent, router.CurrentRoute);
        Click(router, Seen.New ? "Leave" : "Leave the bazaar");
        Assert.False(World(router).World.Paused);
    }

    [Fact]
    public void AFriendWalksIntoARunningFight_AndBothScreensShowThem()
    {
        var host = Router();
        Start(host, "fire");
        CareerShots.After(World(host).World, "Menu");
        CareerShots.After(((CareerHomePage)host.Current).Home, "Friends_1", "Invite_1");
        var world = Assert.IsType<HostCareer>(World(host).World.Game);
        var friend = Router("Mira", PlaySpeed.Normal);
        Start(friend, "ice");
        CareerShots.After(World(friend).World, "Menu");
        CareerShots.After(((CareerHomePage)friend.Current).Home, "Friends_1", "Join_1");
        var door = Assert.IsType<OthersPage>(friend.Current);
        door.Address = $"127.0.0.1:{world.Port}";
        Click(friend, "Join");
        Both(() => friend.Career is GuestCareer, "Mira is in");
        var guest = (GuestCareer)friend.Career!;
        Assert.Null(world.Travel("toaster-peak"));
        Assert.Null(guest.Travel("toaster-peak"));
        guest.Walker.Put(4000);
        Both(() => world.Friends[0] is { At: "toaster-peak", X: > 3900 }, "Mira stands far away");
        Assert.Null(world.Fight(CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy)));
        Both(() => host.Current is DuelScreen && guest.Running.Count == 1, "the host fights alone");
        Assert.IsType<CareerScreen>(friend.Current);
        var his = (DuelScreen)host.Current;
        Both(() => { host.Host.Layout(W, H); return his.ClockLeft is > 0 and <= 28; }, "his time to choose runs");
        var fight = guest.Running[0];
        guest.Walker.Put(fight.X + CareerWalk.Circle + 40, fight.Z);
        guest.Step(.016, 0, 0);
        guest.Walker.Put(fight.X + CareerWalk.Circle - 40, fight.Z);
        guest.Step(.016, 0, 0);
        Both(() => friend.Current is DuelScreen, "Mira is in the fight");
        var hers = (DuelScreen)friend.Current;
        Both(() => { friend.Host.Layout(W, H); host.Host.Layout(W, H); return his.PicksSpeed && hers.PicksSpeed; }, "both are asked for one speed");
        foreach (var screen in new[] { his, hers }) screen.SpeedChoice.Pick(PlaySpeed.Instant);
        Both(() => !his.PicksSpeed && !hers.PicksSpeed, "one speed for both");
        Assert.Equal((PlaySpeed.Instant, PlaySpeed.Instant), (his.SpeedIs, hers.SpeedIs));
        Both(() => his.ClockLeft >= 29, "somebody joined, so he has the whole time again");
        var circle = Find<CircleView>(host.Current);
        Both(() =>
        {
            if (host.Session is { IsChoosing: true } s && s.View.Wizards.Count(w => w.Seat.Team == 0) == 1) s.Pass();
            host.Host.Layout(W, H);
            return circle.PlateOf(new Seat(0, 1)) is { } plate && plate.Plate is NamePlate { NameText: "Mira" };
        }, "the host sees her plate");
        Assert.Equal("ice", friend.Session!.View.Player.SchoolId);
        Both(() => { friend.Host.Layout(W, H); return friend.Session is { IsChoosing: true }; }, "she chooses");      // the window lays itself out for every picture

        void Both(Func<bool> done, string what)
        {
            for (int i = 0; i < 1500 && !done(); i++)
            {
                _now = _now.AddMilliseconds(30);
                host.Tick(.03);
                friend.Tick(.03);
                Thread.Sleep(5);
            }
            Assert.True(done(), what);
        }
    }

    [Fact]
    public void FleeingLosesTheFight_AndTheDoorsComeBack()
    {
        var router = Router();
        var world = Start(router, "life");
        var game = world.World.Game;
        game.Change(game.Mine with { Wizard = game.Mine.Wizard with { Gold = 500 } });
        Assert.Null(game.Bet(50, true));
        Assert.Equal(CareerWords.FleeBet, Assert.IsType<DuelScreen>(router.Current).FleeWords);
        router.GoToMenu();
        for (int i = 0; i < 200 && router.CurrentRoute == AppRouter.Route.Duel; i++) { _now = _now.AddMilliseconds(100); router.Tick(.1); Thread.Sleep(5); }
        world = World(router);
        Assert.Equal(450, game.Mine.Wizard.Gold);
        world.World.Tick(.1);
        CareerShots.After(world.World, "WonOn");

        world.World.Use(CareerWalk.Spots("square").First(s => s.Kind == SpotKind.Potions));
        Assert.Equal(AppRouter.Route.RunEvent, router.CurrentRoute);
        Click(router, Seen.New ? "Leave" : "Leave the bazaar");
        world = World(router);
        world.OpenBackpack(BackpackPopup.Tab.Gear);
        Assert.True(world.World.Paused);
        Click(router, "Close");
        Assert.False(world.World.Paused);
        // The map is one of the tabs, and Save behind it still opens Save.
        world.OpenBackpack(BackpackPopup.Tab.Settings);
        if (Seen.New) Click(router, "Save"); else world.Popup!.Show(BackpackPopup.Tab.Save);         // the tabs of the old look are another kind of button
        Assert.Equal(BackpackPopup.Tab.Save, world.Popup!.Shown);
        Click(router, "Map");
        Assert.Null(world.Popup);
        Assert.Contains(world.World.Shown, new[] { "Here", "Board" });
        world.World.Close();
        world.OpenBackpack(BackpackPopup.Tab.Deck);
        Click(router, Seen.New ? "Change the deck" : "Edit deck");
        Assert.Equal(AppRouter.Route.DeckEditor, router.CurrentRoute);
        CareerShots.After(Assert.IsType<CareerDeckPage>(router.Current).Book, "Done");
        Assert.False(World(router).World.Paused);
    }

    /// <summary>User, 2026-12-29: gear of career mode is for duels too, "just like the roguelike".</summary>
    [Fact]
    public void GearFoundInACareer_IsThePlayersForDuels()
    {
        var router = Router();
        var game = Start(router, "storm").World.Game;
        string[] hats = game.Pack.Gear.Where(g => RunGear.IsReal(g) && !g.SchoolOnly && g.Slot == "hat").Select(g => g.Id).Take(1).ToArray();
        game.Change(game.Mine with { Wizard = RunGear.Take(game.Mine.Wizard, hats[0]) });
        Assert.Empty(router.Player!.GearFound);                         // CONTROL
        World(router).Open(CareerDoor.Menu);
        Assert.Equal(AppRouter.Route.Careers, router.CurrentRoute);
        Assert.Contains(hats[0], router.Player!.GearFound);
    }
}
