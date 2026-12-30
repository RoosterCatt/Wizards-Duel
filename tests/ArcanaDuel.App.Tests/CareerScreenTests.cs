using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Tests;

/// <summary>Career mode in the real window: slots, the world, its doors, a fight, and the way back in.</summary>
public sealed class CareerScreenTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);
    private string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-career-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private MainWindow Open(string name = "Tester", PlaySpeed speed = PlaySpeed.Instant)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        if (!File.Exists(Path.Combine(_root, Settings.FileName)))
            new Settings { Speed = speed, LastPlayer = new PlayerStore(Path.Combine(_root, "players")).SignIn(name, out _)!.Name }.Save(_root);
        return new MainWindow(_root, title: true) { HostPort = 0, NewRunSeed = () => 11 };
    }

    private static void Press(FrameworkElement page, string id)
    {
        Sta.Layout(page, 1280, 720);
        var button = Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static CareerHome Home(MainWindow window)
    {
        Press((FrameworkElement)window.Content, "TitlePlay");
        var modes = Assert.IsType<ModesPage>(window.Content);
        modes.Select(GameModes.Career);
        Press(modes, "ModesGo");
        return Slots(window);
    }

    private static CareerHome Slots(MainWindow window) => Assert.IsType<CareerHome>(Assert.IsType<CareerView>(window.Content).Page);

    private static CareerScreen World(MainWindow window)
    {
        var screen = Assert.IsType<CareerScreen>(window.Content);
        Sta.Layout(screen, 1280, 720);
        return screen;
    }

    private static CareerScreen Start(MainWindow window, string school)
    {
        CareerShots.After(Home(window), "New_1", "School_" + school, "NewStart");
        return World(window);
    }

    [Fact]
    public void ANewCareer_IsWrittenDown_AndGoesOnInItsSlot() => Quiet(() =>
    {
        var window = Open();
        var world = Start(window, "storm");
        Assert.Equal(("storm", 1, "square"), (world.World.Game.Mine.School, world.World.Game.Mine.Level, world.World.Game.Mine.At));
        world.World.Game.Walker.Put(1400);
        window.SaveAndClose();

        var again = Open();
        CareerShots.After(Home(again), "Continue_1");
        Assert.Equal(("storm", 1400d), (World(again).World.Game.Mine.School, World(again).World.Game.Walker.X));
        // CONTROL: the slot is held while it is played, so a second window is told so and stays on its slots.
        var second = Open();
        var home = Home(second);
        CareerShots.After(home, "Continue_1");
        Assert.Same(home, Slots(second));
        Assert.Equal(CareerWords.HeldElsewhere, home.Note);
        again.SaveAndClose();
        second.SaveAndClose();
    });

    [Fact]
    public void ALostFight_BringsYouBackToTheSquare() => Quiet(() =>
    {
        var window = Open();
        var game = Start(window, "ice").World.Game;
        Assert.Null(game.Travel("toaster-peak"));
        var first = CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy);
        Assert.Null(game.Fight(first));
        var duel = Assert.IsType<DuelScreen>(window.Content);
        Assert.Equal(CareerWords.FleeFight, duel.FleeWords);
        Assert.Equal(("ice", 1), (window.Session!.View.Player.SchoolId, window.Session.View.Player.Level));
        Sta.Layout(duel, 1280, 720);
        Sta.Descendants(duel).OfType<CombatButton>().Single(b => b.Text == "Flee").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(Sta.Pump(() => window.Content is CareerScreen, Wait), "after the flight the world is shown");
        Assert.Equal(("square", 0), (game.Mine.At, game.Mine.StateOf("toaster-peak").Beaten.Count()));
        Assert.True(World(window).World.IsBusy);                  // the board that says so
        window.SaveAndClose();
    });

    [Fact]
    public void TheMusicKnowsThePlace_AndHearsOfAJourney() => Quiet(() =>
    {
        var window = Open();
        Home(window);
        Assert.Equal(new SongScene(SongPlace.Menu), window.SceneOf(window.Content));
        CareerShots.After(Slots(window), "New_1", "School_ice", "NewStart");
        var page = World(window);
        Assert.Equal(new SongScene(SongPlace.Lobby, 0, null, "square"), window.SceneOf(page));
        int moved = 0;
        page.World.Tick(.01);
        page.World.Moved += () => moved++;
        page.World.Tick(.01);
        Assert.Equal(0, moved);
        Assert.Null(page.World.Game.Travel("toaster-peak"));
        page.World.Tick(.01);
        Assert.Equal(1, moved);
        Assert.Equal(new SongScene(SongPlace.Explore, 1, null, "toaster-peak"), window.SceneOf(page));
        Assert.Null(page.World.Game.Fight(CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy)));
        Assert.Equal(new SongScene(SongPlace.Fight, 1, null, "toaster-peak"), window.SceneOf(Assert.IsType<DuelScreen>(window.Content)));
        window.SaveAndClose();
    });

    [Fact]
    public void TheBazaar_BuysAndSellsCards_AndItsOtherDoorIsTheOneForGear() => Quiet(() =>
    {
        var window = Open();
        var page = Start(window, "fire").World;
        var game = page.Game;
        game.Change(game.Mine with { Wizard = game.Mine.Wizard with { Gold = 900 } });
        page.Use(game.Spots.First(s => s.Kind == SpotKind.Bazaar));
        Assert.IsType<CareerScreen>(window.Content);
        var offer = CareerMarket.Offers(game.Mine, game.Pack).First(o => o.Spell.Level <= 1);
        CareerShots.After(page, $"BuyCard_{offer.Slot}");
        Assert.Equal(900 - offer.Price, game.Mine.Wizard.Gold);
        Assert.Contains(offer.Spell.Id, game.Mine.Cards.Keys);
        CareerShots.After(page, "MarketSell", $"SellCard_{offer.Spell.Id}");
        Assert.True(game.Mine.Wizard.Gold > 900 - offer.Price);
        Assert.DoesNotContain(offer.Spell.Id, game.Mine.Cards.Keys);
        CareerShots.After(page, "MarketGear");
        Assert.IsNotType<CareerScreen>(window.Content);
        window.SaveAndClose();
    });

    [Fact]
    public void ClosingTheWindow_LosesABet_ButNotAnotherFight() => Quiet(() =>
    {
        var window = Open();
        var game = Start(window, "fire").World.Game;
        game.Change(game.Mine with { Wizard = game.Mine.Wizard with { Gold = 40 } });
        Assert.Null(game.Bet(30, false));
        Assert.Equal(CareerWords.FleeBet, Assert.IsType<DuelScreen>(window.Content).FleeWords);
        window.SaveAndClose();
        Assert.Equal(10, window.Careers.Load("Tester", 1).Career!.Wizard.Gold);

        // CONTROL: an enemy of a place: as if it had not been fought.
        var again = Open();
        CareerShots.After(Home(again), "Continue_1");
        game = World(again).World.Game;
        Assert.Null(game.Travel("toaster-peak"));
        Assert.Null(game.Fight(CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy)));
        again.SaveAndClose();
        var kept = again.Careers.Load("Tester", 1).Career!;
        Assert.Equal((10, "toaster-peak"), (kept.Wizard.Gold, kept.At));
    });

    [Fact]
    public void AFriendComesIn_FightsAlong_AndGoesHomeWhenTheWorldCloses() => Quiet(() =>
    {
        var host = Open();
        var mine = Start(host, "fire").World.Game;
        CareerShots.After(World(host).World, "Menu");             // back to the slots, to open the world
        CareerShots.After(Slots(host), "Friends_1", "Invite_1");
        var world = Assert.IsType<HostCareer>(World(host).World.Game);

        string root = _root;
        _root = root + "-friend";
        try
        {
            var friend = Open("Mira", PlaySpeed.Fast);
            Start(friend, "ice");
            CareerShots.After(World(friend).World, "Menu");
            CareerShots.After(Slots(friend), "Friends_1", "Join_1");
            var door = Assert.IsType<OthersPage>(friend.Content);
            Sta.Layout(door, 1280, 720);
            Assert.DoesNotContain(Sta.Descendants(door).OfType<ButtonBase>(), b => (b.Content as string) == "Open a lobby");
            door.Address = $"127.0.0.1:{world.Port}";
            Press(door, "Join");
            Assert.True(Sta.Pump(() => friend.Career is GuestCareer && world.Friends.Count == 1, Wait), door.Problem);
            var guest = (GuestCareer)friend.Career!;
            Assert.Null(world.Travel("toaster-peak"));
            Assert.Null(guest.Travel("toaster-peak"));
            Assert.True(Sta.Pump(() => world.Friends[0].At == "toaster-peak", Wait), "both are on the island");
            var settled = DateTime.UtcNow.AddMilliseconds(400);
            Sta.Pump(() => DateTime.UtcNow > settled, Wait);
            Assert.Null(world.Fight(CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy)));
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && friend.Content is DuelScreen, Wait), "both see the fight");
            Assert.Equal(CareerWords.FleeParty, ((DuelScreen)host.Content).FleeWords);
            // They play at different speeds: both are asked, both fights wait, and one against one it is the host's pick (user 2026-12-23).
            var (hosts, miras) = ((DuelScreen)host.Content, (DuelScreen)friend.Content);
            Assert.True(Sta.Pump(() => hosts.PicksSpeed && miras.PicksSpeed, Wait), "both are asked for one speed");
            Assert.Equal(new[] { "Mira plays at Fast", "Tester plays at Instant" }, miras.SpeedChoice.Words.Order());
            miras.SpeedChoice.Pick(PlaySpeed.Fast);
            hosts.SpeedChoice.Pick(PlaySpeed.Normal);
            Assert.True(Sta.Pump(() => !hosts.PicksSpeed && !miras.PicksSpeed, Wait), "the vote is over");
            Assert.True(hosts.SpeedIs == PlaySpeed.Normal && miras.SpeedIs == PlaySpeed.Normal);
            // Later one of them proposes another speed, and the other must agree.
            miras.TestPickSpeed(PlaySpeed.Instant);
            Assert.True(Sta.Pump(() => hosts.SpeedYesShown && hosts.SpeedPromptShown, Wait), "the host is asked");
            hosts.TestSpeedYes();
            Assert.True(Sta.Pump(() => hosts.SpeedIs == PlaySpeed.Instant && miras.SpeedIs == PlaySpeed.Instant, Wait), "both play at Instant");
            // Mira's window closes: the host fights on, and closing the world is no trouble.
            friend.SaveAndClose();
            Assert.Null(friend.Career);
            Assert.True(Sta.Pump(() => world.Friends.Count == 0, Wait), "Mira is gone");
            Assert.IsType<DuelScreen>(host.Content);
            host.SaveAndClose();
            Assert.Equal("square", friend.Careers.Load("Mira", 1).Career!.At);
        }
        finally
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
            _root = root;
        }
    });

    [Fact]
    public void AFriendWalksIntoARunningFight_AndBothScreensShowThem() => Quiet(() =>
    {
        var host = Open();
        Start(host, "fire");
        CareerShots.After(World(host).World, "Menu");
        CareerShots.After(Slots(host), "Friends_1", "Invite_1");
        var world = (HostCareer)host.Career!;
        string root = _root;
        _root = root + "-friend";
        try
        {
            var friend = Open("Mira", PlaySpeed.Normal);
            Start(friend, "ice");
            CareerShots.After(World(friend).World, "Menu");
            CareerShots.After(Slots(friend), "Friends_1", "Join_1");
            var door = (OthersPage)friend.Content;
            door.Address = $"127.0.0.1:{world.Port}";
            Press(door, "Join");
            Assert.True(Sta.Pump(() => friend.Career is GuestCareer, Wait), door.Problem);
            var guest = (GuestCareer)friend.Career!;
            Assert.Null(world.Travel("toaster-peak"));
            Assert.Null(guest.Travel("toaster-peak"));
            guest.Walker.Put(4000);
            Assert.True(Sta.Pump(() => world.Friends[0] is { At: "toaster-peak", X: > 3900 }, Wait), "Mira stands far away");
            Assert.Null(world.Fight(CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy)));
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Running.Count == 1, Wait), "the host fights alone");
            Assert.IsType<CareerScreen>(friend.Content);
            Assert.False(host.Session!.CanPause);
            Assert.Single(host.Session.View.Wizards, w => w.Seat.Team == 0);

            var his = (DuelScreen)host.Content;
            Assert.True(Sta.Pump(() => { Sta.Layout(his, 1280, 720); return his.ClockLeft is > 0 and <= 28; }, Wait), "his time to choose runs");

            var fight = guest.Running[0];
            guest.Walker.Put(fight.X + CareerWalk.Circle + 40, fight.Z);
            guest.Step(.016, 0, 0);
            guest.Walker.Put(fight.X + CareerWalk.Circle - 40, fight.Z);
            guest.Step(.016, 0, 0);
            Assert.True(Sta.Pump(() => friend.Content is DuelScreen, Wait), "Mira is in the fight");
            // The host shows the fight at Instant, she at Normal: both are asked, also as it began alone.
            var hers = (DuelScreen)friend.Content;
            Assert.True(Sta.Pump(() => his.PicksSpeed && hers.PicksSpeed, Wait), "both are asked for one speed");
            foreach (var screen in new[] { his, hers }) screen.SpeedChoice.Pick(PlaySpeed.Instant);
            Assert.True(Sta.Pump(() => !his.PicksSpeed && !hers.PicksSpeed, Wait), "one speed for both");
            Assert.Equal((PlaySpeed.Instant, PlaySpeed.Instant), (his.SpeedIs, hers.SpeedIs));
            Assert.True(Sta.Pump(() => his.ClockLeft >= 29, Wait), $"somebody joined, so he has the whole time again: {his.ClockLeft}");
            var circle = Sta.Descendants((DuelScreen)host.Content).OfType<CircleView>().Single();
            Assert.True(Sta.Pump(() =>
            {
                if (host.Session is { IsChoosing: true } s && s.View.Wizards.Count(w => w.Seat.Team == 0) == 1) s.Pass();       // the round she comes in begins
                Sta.Layout((DuelScreen)host.Content, 1280, 720);
                return circle.PlateOf(new Seat(0, 1)) is { } plate && plate.Plate.NameText == "Mira";
            }, Wait), "the host sees her plate");
            Assert.Equal("ice", friend.Session!.View.Player.SchoolId);
            Assert.True(Sta.Pump(() => friend.Session is { IsChoosing: true }, Wait), "she chooses");
            friend.SaveAndClose();
            host.SaveAndClose();
        }
        finally
        {
            try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch (IOException) { }      // still open: the test has failed before
            _root = root;
        }
    });

    [Fact]
    public void TheHostCloses_WhileAGuestEditsTheirDeck_AndNoRunIsLeftBehind() => Quiet(() =>
    {
        var host = Open();
        Start(host, "fire");
        CareerShots.After(World(host).World, "Menu");
        CareerShots.After(Slots(host), "Friends_1", "Invite_1");
        var world = (HostCareer)host.Career!;
        string root = _root;
        _root = root + "-friend";
        try
        {
            var friend = Open("Mira");
            Start(friend, "ice");
            CareerShots.After(World(friend).World, "Menu");
            CareerShots.After(Slots(friend), "Friends_1", "Join_1");
            var door = (OthersPage)friend.Content;
            door.Address = $"127.0.0.1:{world.Port}";
            Press(door, "Join");
            Assert.True(Sta.Pump(() => friend.Career is GuestCareer, Wait), door.Problem);
            World(friend).World.Use(CareerWalk.Spots("square").First(s => s.Kind == SpotKind.Library));
            CareerShots.After(World(friend).World, "ToDeck");
            Assert.IsType<CareerDeckPage>(friend.Content);
            host.SaveAndClose();
            Assert.True(Sta.Pump(() => friend.Content is CareerView, Wait), "Mira is home");
            Assert.Contains("closed their world", Slots(friend).Note);
            Assert.Null(friend.CurrentRun);
            friend.SaveAndClose();
        }
        finally
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
            _root = root;
        }
    });

    [Fact]
    public void AWrongAddress_SaysWhy_AndTheWayBackIsTheSlots() => Quiet(() =>
    {
        var window = Open();
        Start(window, "ice");
        CareerShots.After(World(window).World, "Menu");
        CareerShots.After(Slots(window), "Friends_1", "Join_1");
        var door = Assert.IsType<OthersPage>(window.Content);
        door.Address = "127.0.0.1:1";
        Press(door, "Join");
        Assert.True(Sta.Pump(() => door.Problem != "", Wait), "the page says why not");
        Press(door, "Back");
        CareerShots.After(Slots(window), "Continue_1");           // the slot was let go
        Assert.IsType<SoloCareer>(World(window).World.Game);
        window.SaveAndClose();
    });

    [Fact]
    public void TheBazaar_SellsGearAndPotions_AndTheDeckEditorComesBack() => Quiet(() =>
    {
        var window = Open();
        var world = Start(window, "life");
        var game = world.World.Game;
        int health = game.Mine.Wizard.Health;
        game.Change(game.Mine with { Wizard = game.Mine.Wizard with { Gold = 500, Health = health - 100 } });
        world.World.Use(CareerWalk.Spots("square").First(s => s.Kind == SpotKind.Bazaar));
        CareerShots.After(world.World, "MarketGear");
        var shop = Assert.IsType<RunEventPage>(window.Content);
        Assert.Equal((500, health - 100), (shop.Run.Gold, shop.Run.Health));          // nobody gets well by coming in
        Sta.Layout(shop, 1280, 720);
        var words = Sta.Descendants(shop).OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).ToList();
        Assert.DoesNotContain(words, w => w.EndsWith("Stash", StringComparison.Ordinal) || w.EndsWith("Tab-Cards", StringComparison.Ordinal));
        shop.ChooseBazaarTab("Sell");
        Sta.Layout(shop, 1280, 720);
        Press(shop, "BazaarLeave");
        world = World(window);
        Assert.Equal(500, game.Mine.Wizard.Gold);

        world.OpenBackpack(BackpackPopup.Tab.Gear);
        Assert.True(world.World.Paused);
        Sta.Layout(world, 1280, 720);
        Press(world, "BackpackClose");
        Assert.False(world.World.Paused);

        world.Open(CareerDoor.Save);
        Sta.Layout(world, 1280, 720);
        Assert.Equal(BackpackPopup.Tab.Save, world.Popup!.Shown);
        Press(world, "BackpackMap");
        Assert.Null(world.Popup);
        Assert.Contains(world.World.Shown, new[] { "Here", "Board" });
        world.World.Close();

        world.World.Use(CareerWalk.Spots("square").First(s => s.Kind == SpotKind.Library));
        CareerShots.After(world.World, "ToDeck");
        var deck = Assert.IsType<CareerDeckPage>(window.Content);
        Sta.Layout(deck, 1280, 720);
        CareerShots.After(deck.Book, "Done");
        Assert.IsType<CareerScreen>(window.Content);
        window.SaveAndClose();
    });

    /// <summary>User, 2026-12-29: gear of career mode is for duels too, "just like the roguelike".</summary>
    [Fact]
    public void GearFoundInACareer_IsThePlayersForDuels() => Quiet(() =>
    {
        var window = Open();
        var game = Start(window, "storm").World.Game;
        string hat = game.Pack.Gear.First(g => RunGear.IsReal(g) && !g.SchoolOnly && g.Slot == "hat").Id;
        game.Change(game.Mine with { Wizard = RunGear.Take(game.Mine.Wizard, hat) });
        Assert.Empty(window.Player!.GearFound);                         // CONTROL
        World(window).Open(CareerDoor.Menu);
        Slots(window);
        Assert.Contains(hat, window.Player!.GearFound);
        window.SaveAndClose();
    });
}
