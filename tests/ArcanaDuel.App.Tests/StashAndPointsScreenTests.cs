using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>Items 10 and 11 on the Windows screens: upgrades and stash gold on the start page, the stash of a bazaar, and what a run brings when it ends. The real window, its own buttons.</summary>
public sealed class StashAndPointsScreenTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-bank-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // ---- the harness ----

    /// <summary>Runs a test body on its own STA thread with every question (Flee, Leave, Delete) answered yes by <see cref="Sketch.Answer"/>, set on THAT thread (it is
    /// thread-static): without it a real parchment window would open on the desktop and wait for a person. Reset when the body ends.</summary>
    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private MainWindow Open(string computer = "here")
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string folder = Path.Combine(_root, computer);
        if (!File.Exists(Path.Combine(folder, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        return new MainWindow(folder, title: false) { HostPort = 0, NewRunSeed = () => 11 };
    }

    private static T Page<T>(MainWindow window) where T : FrameworkElement
    {
        var page = Assert.IsType<T>(window.Content);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static ButtonBase Button(FrameworkElement page, string id) =>
        Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Press(MainWindow window, string id)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        var button = Button(page, id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Tap(UIElement element) =>
        Sta.Tap(element, MouseButton.Left);

    private static void TapId(FrameworkElement page, string id) =>
        Tap(Sta.Descendants(page).OfType<FrameworkElement>().First(b => AutomationProperties.GetAutomationId(b) == id));

    /// <summary>Signs in as Tester and goes to the modes page (title, Play).</summary>
    private static ModesPage ToModes(MainWindow window)
    {
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
        Press(window, "SignIn");
        Press(window, "Menu");
        Press(window, "TitlePlay");
        return Page<ModesPage>(window);
    }

    /// <summary>On the modes page, Roguelike, Go.</summary>
    private static void GoRogue(MainWindow window)
    {
        var modes = Page<ModesPage>(window);
        modes.Select(GameModes.Roguelike);
        Press(window, "ModesGo");
    }

    /// <summary>Signed in, a new run of <paramref name="school"/> on floor 1, on its map.</summary>
    private static RunMapPage NewRun(MainWindow window, string school = "ice")
    {
        ToModes(window);
        GoRogue(window);
        var start = Page<RunStartPage>(window);
        start.ChooseSchool(school);
        Press(window, "RunStart");
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only.
        Page<RewardPickPage>(window).ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");
        return Page<RunMapPage>(window);
    }

    /// <summary>Plays the node on the map: a tap on its element.</summary>
    private static void EnterNode(RunMapPage map, MapNode node) => Tap(map.Nodes.Single(n => n.Node.Id == node.Id).Element);

    private static MapNode First(Run run) => Runs.NextNodes(run)[0];

    private PlayerStore Store => new(Path.Combine(_root, "here", "players"));
    private Player Saved => Store.Find("Tester")!;

    /// <summary>Signed in with this many points and this much stash gold, on the page that starts a run.</summary>
    private RunStartPage StartWith(MainWindow window, int fights, int gold)
    {
        ToModes(window);
        Store.Add(Saved, RunRecord.Of(Runs.New(1, "ice", 1) with { Score = new PlayerScore(Fights: fights), Stashed = gold }, false, DateTime.UtcNow), out bool saved);
        Assert.True(saved);
        GoRogue(window);
        return Page<RunStartPage>(window);
    }

    /// <summary>Takes the pack on show into the collection; gives how many cards it held.</summary>
    private static int TakePack(MainWindow window)
    {
        var page = Page<RewardPickPage>(window);
        page.ChooseDestination(CardDestination.Collection);
        if (page.IsPack && page.ChosenKind is null) page.ChoosePackKind(Rewards.UniversalKind);
        int cards = page.Cards.Count;
        Press(window, "RewardTakeAll");
        return cards;
    }

    private static string Words(FrameworkElement page) => string.Join(" ", Sta.Words(page));

    [Fact]
    public void Upgrades_and_gold_go_into_the_new_run_and_are_paid_when_it_is_saved() => Quiet(() =>
    {
        var window = Open();
        var start = StartWith(window, fights: 47, gold: 90);                    // 235 points
        Assert.Contains("You have 235 points", Words(start));
        start.ChooseSchool("ice");
        TapId(start, "RunUpgradeGear");
        TapId(start, "RunUpgradeCards");
        Press(window, "RunGoldMore");
        Press(window, "RunGoldMore");
        Assert.Equal(new RunUpgrades(true, true, 50), start.Upgrades);
        Press(window, "RunStart");

        var gear = Page<StartGearPage>(window);
        Assert.Equal(3, gear.Pieces.Count);
        string piece = gear.Pieces[1];
        Press(window, "StartGear_1");
        int bought = TakePack(window);                                          // the bought pack
        Assert.True(bought > 0);
        Assert.Equal((235, 90), (Saved.RunPoints, Saved.StashGold));            // nothing is paid yet
        Assert.False(window.Rogue.Exists("Tester"));
        int started = TakePack(window);                                         // the start pack every run has
        Page<RunMapPage>(window);

        Assert.Equal((35, 40), (Saved.RunPoints, Saved.StashGold));
        Assert.True(window.Rogue.TryLoad("Tester", out var run, out _));
        Assert.Equal((1, 50), (run!.Level, run.Gold));
        var fresh = Runs.New(run.Seed, run.School, 1, Pack);
        Assert.Contains(piece, run.GearWorn);                                   // a level 5 piece on a level 1 wizard
        Assert.Equal(5, Pack.GearById(piece).Level);
        // Every card of both packs is one more than the start deck holds of it.
        Assert.Equal(bought + started, run.Collection.Sum(c => c.Value - Copies(c.Key)));
        int Copies(string id) => fresh.Deck!.Cards.Concat(fresh.Deck.SideCards).Where(c => c.SpellId == id).Sum(c => c.Copies);

        // The first fight starts with the piece on.
        EnterNode(Page<RunMapPage>(window), First(run));
        Assert.Equal(WizardLevels.Exact("ice", 1).Health + Pack.GearById(piece).MaxHealth, window.Session!.View.Player.MaxHealth);
    });

    [Fact]
    public void Leaving_before_the_run_is_saved_costs_nothing() => Quiet(() =>
    {
        var window = Open();
        var start = StartWith(window, fights: 20, gold: 60);
        TapId(start, "RunUpgradeGear");
        Press(window, "RunGoldMost");
        Press(window, "RunStart");
        var gear = Page<StartGearPage>(window);
        using (var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("wd-test") { Width = 10, Height = 10, WindowStyle = 0 }))
            gear.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Assert.IsNotType<StartGearPage>(window.Content);
        Assert.Equal((100, 60), (Saved.RunPoints, Saved.StashGold));
        Assert.False(window.Rogue.Exists("Tester"));
    });

    [Fact]
    public void Points_spent_by_another_open_game_stop_the_new_run() => Quiet(() =>
    {
        var window = Open();
        var start = StartWith(window, fights: 20, gold: 0);
        TapId(start, "RunUpgradeCards");
        Press(window, "RunStart");
        TakePack(window);
        Store.Spend(Saved, new RunUpgrades(Cards: true), 1, out bool paid);
        Assert.True(paid);
        TakePack(window);
        Page<RunStartPage>(window);                                             // back at the start, with nothing spent twice
        Assert.Equal(0, Saved.RunPoints);
        Assert.False(window.Rogue.Exists("Tester"));
        Assert.Null(window.CurrentRun);
    });

    [Fact]
    public void The_start_page_refuses_what_the_player_can_not_pay() => Quiet(() =>
    {
        var page = new RunStartPage(2, "fire", points: 120, stashGold: 250);
        page.Want(new RunUpgrades(Gear: true));
        Assert.Equal("", page.UpgradeNote);
        page.Want(page.Upgrades with { Cards = true });
        Assert.NotEqual("", page.UpgradeNote);
        Assert.Equal(new RunUpgrades(Gear: true), page.Upgrades);
        page.ChooseFloor(3);
        page.Want(page.Upgrades with { Gold = 250 });
        Assert.Equal(250, page.Upgrades.Gold);
        page.ChooseFloor(1);                                                    // floor 1 allows 100
        Assert.Equal(100, page.Upgrades.Gold);

        // CONTROL: a new player has nothing to spend, and a plain run starts as it did.
        var fresh = new RunStartPage(0, null);
        fresh.Want(new RunUpgrades(Gear: true));
        Assert.True(fresh.Upgrades.IsNothing);
    });

    [Fact]
    public void A_bazaar_of_a_run_has_the_stash_and_a_page_without_one_has_not() => Quiet(() =>
    {
        var node = new MapNode(40, 5, 2, EventKind.Bazaar, 12, Array.Empty<int>());
        var run = Runs.New(7, "fire", 1, Pack) with { Gold = 70, Stashed = 40 };
        var page = new RunEventPage(run, node, Pack, stash: true);
        page.ChooseBazaarTab("Stash");
        Sta.Layout(page, 1280, 720);
        Button(page, "StashPut_50").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal((20, 90), (page.Run.Gold, page.Run.Stashed));
        Sta.Layout(page, 1280, 720);
        Button(page, "StashPutAll").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal((0, 110), (page.Run.Gold, page.Run.Stashed));
        Sta.Layout(page, 1280, 720);
        Button(page, "StashBack").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal((70, 40), (page.Run.Gold, page.Run.Stashed));
        page.PutInStash(30);
        StepResult? step = null;
        page.Finished += s => step = s;
        page.Leave();
        Assert.Equal((40, 70), (step!.Run.Gold, step.Run.Stashed));

        var online = new RunEventPage(run, node, Pack);
        Sta.Layout(online, 1280, 720);
        Assert.DoesNotContain(Sta.Descendants(online).OfType<FrameworkElement>(), b => AutomationProperties.GetAutomationId(b).StartsWith("Stash", StringComparison.Ordinal) || AutomationProperties.GetAutomationId(b) == "BazaarTab_Stash");
    });

    [Fact]
    public void A_flee_the_computer_is_slow_to_answer_still_ends_on_the_map() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var run = Runs.New(11, "fire", 1, Pack) with { Level = 45, Health = 1000 };
        while (First(run).Kind != EventKind.Boss) run = RunEvents.Finished(run, First(run));
        Assert.True(window.Rogue.Save("Tester", run));
        GoRogue(window);
        EnterNode(Page<RunMapPage>(window), First(run));
        Page<DuelScreen>(window).FleeWait = TimeSpan.Zero;          // the end of the duel is never there in time
        PageParts.GoToMenu(Page<DuelScreen>(window));
        Assert.True(Sta.Pump(() => window.Content is RunMapPage, Wait), "after the flee the map is shown");
    });

    [Fact]
    public void A_lost_run_pays_its_points_and_its_stash_and_says_so() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var dying = Runs.New(11, "fire", 1) with { Health = 1, Gold = 33, Score = new PlayerScore(Fights: 3), Stashed = 80 };
        Assert.True(window.Rogue.Save("Tester", dying));
        GoRogue(window);
        EnterNode(Page<RunMapPage>(window), First(dying));
        var session = window.Session!;
        Assert.True(Sta.Pump(() =>
        {
            if (window.Content is RunOverPage) return true;
            if (session.IsChoosing) session.Pass();
            return false;
        }, Wait), "the wizard fell and the run is over");
        string words = Words(Page<RunOverPage>(window));
        Assert.Contains("You earned 15 points (score 3 x 5). You now have 15.", words);
        Assert.Contains("80 gold went into your stash. It now holds 80.", words);
        Assert.Equal((15, 80), (Saved.RunPoints, Saved.StashGold));             // the 33 in the purse are lost
    });

    [Fact]
    public void A_fled_boss_is_not_beaten_and_waits_on_the_map() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var run = Runs.New(11, "fire", 1, Pack) with { Level = 45, Health = 1000 };
        while (First(run).Kind != EventKind.Boss) run = RunEvents.Finished(run, First(run));
        Assert.True(window.Rogue.Save("Tester", run));
        GoRogue(window);
        var boss = First(run);
        for (int attempt = 1; attempt <= 2; attempt++)                             // it can be fought again, and fled again
        {
            EnterNode(Page<RunMapPage>(window), boss);
            var duel = Page<DuelScreen>(window);
            Assert.Contains("boss stays", duel.FleeWords);
            Sta.Descendants(duel).OfType<CombatButton>().Single(b => b.Text == "Flee").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(Sta.Pump(() => window.Content is RunMapPage, Wait), "after the flee the map is shown");
            Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
            Assert.Equal(boss.Id, First(saved!).Id);
            Assert.Equal(attempt, saved!.FightTries[boss.Id]);                     // fresh dice each time
        }
        Assert.Equal((0, 0), (Saved.RogueFloorsCleared, window.CurrentRun!.Score.Total));
    });

    [Fact]
    public void A_fled_fight_scores_nothing_and_ending_the_run_pays_the_stash() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var run = Runs.New(11, "fire", 1, Pack) with { Score = new PlayerScore(Fights: 2), Stashed = 25 };
        Assert.True(window.Rogue.Save("Tester", run));
        GoRogue(window);
        EnterNode(Page<RunMapPage>(window), First(run));
        var duel = Page<DuelScreen>(window);
        Sta.Descendants(duel).OfType<CombatButton>().Single(b => b.Text == "Flee").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(Sta.Pump(() => window.Content is RunMapPage, Wait), "after the flee the map is shown");
        Assert.Equal(2, window.CurrentRun!.Score.Total);
        Assert.Single(window.CurrentRun.Done);                                  // control: the node is finished all the same

        typeof(MainWindow).GetMethod("AbandonRun", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, null);
        Assert.Contains("You have 10 points", Words(Page<RunStartPage>(window)));
        Assert.Equal((10, 25), (Saved.RunPoints, Saved.StashGold));
    });
}
