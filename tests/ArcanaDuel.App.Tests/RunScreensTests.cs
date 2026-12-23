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

/// <summary>The screens of a roguelike run (0.8.4.2, C5): start, map, events, rewards, backpack, run over. They play the real window through its own pages and
/// buttons. Every window has a folder of its own under the temp folder, so a save never touches the real game's.</summary>
public sealed class RunScreensTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-run-" + Guid.NewGuid().ToString("N"));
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
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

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

    private static void FleeFight(MainWindow window)
    {
        var duel = Page<DuelScreen>(window);
        var flee = Sta.Descendants(duel).OfType<CombatButton>().Single(b => b.Text == "Flee");
        flee.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(Sta.Pump(() => window.Content is RunMapPage, Wait), "after the flee the map is shown");
    }

    private static MapNode First(Run run) => Runs.NextNodes(run)[0];

    // ---- the six named tests ----

    [Fact]
    public void Run_StartToFirstDuel() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        // CONTROL: with no saved run the Go says "Go", and the Roguelike can be started alone.
        var modes = Page<ModesPage>(window);
        modes.Select(GameModes.Roguelike);
        Assert.True(modes.IsAvailable(GameModes.Roguelike));
        Assert.Equal("Go", modes.GoButton.Content);
        Assert.False(window.Rogue.Exists("Tester"));
        Press(window, "ModesGo");

        var start = Page<RunStartPage>(window);
        Assert.Equal(new[] { 1 }, start.Floors);                       // a new player may start on floor 1 only
        start.ChooseFloor(3);
        Assert.Equal(1, start.Floor);                                  // a floor that is not offered does nothing
        start.ChooseSchool("ice");
        Press(window, "RunStart");
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only.
        Page<RewardPickPage>(window).ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");

        var map = Page<RunMapPage>(window);
        var run = window.CurrentRun!;
        Assert.Equal(("ice", 1, 1, 500, 0), (run.School, run.Arc, run.Level, run.Health, run.Gold));      // ice, floor 1, level 1, 500 health (level chart)
        Assert.True(window.Rogue.Exists("Tester"));                    // saved at the start
        Assert.All(map.Nodes.Where(n => n.Clickable), n => Assert.Equal(1, n.Node.Row));

        EnterNode(map, First(run));
        var duel = Page<DuelScreen>(window);
        var player = window.Session!.View.Player;
        Assert.Equal(("ice", 1, 500), (player.SchoolId, player.Level, player.Health));
        Assert.Equal(1, window.Session.View.Wizards.Count(w => w.Seat.Team == 1));      // below level 10: one enemy
        Assert.NotNull(duel);
    });

    /// <summary>Playtest of 0.8.4.4, bug 5: the badge and the plate trim are on the wizard in a fight of a run, as in an ordinary duel.</summary>
    [Fact]
    public void Run_AFightShowsTheBadgeAndThePlateTrimOfThePlayer() => Quiet(() =>
    {
        var store = new PlayerStore(Path.Combine(_root, "here", "players"));
        var player = store.SetRogueFloors(store.SignIn("Tester", out _)!, 5, out _);
        store.Dress(player, "rogue.run", new Dictionary<string, string> { ["ice"] = "look.run" }, out _);
        var window = Open();
        var map = NewRun(window);
        EnterNode(map, First(window.CurrentRun!));
        Page<DuelScreen>(window);
        var wizards = window.Session!.View.Wizards;
        Assert.Equal(("Run Conqueror", "look.run"), (window.Session.View.Player.Badge, window.Session.View.Player.Look));
        Assert.All(wizards.Where(w => !w.IsPlayer), w => Assert.Null(w.Badge));                  // CONTROL
    });

    [Fact]
    public void Map_OnlyNextNodesClickable() => Quiet(() =>
    {
        var window = Open();
        var map = NewRun(window);
        var run = window.CurrentRun!;
        var next = Runs.NextNodes(run).Select(n => n.Id).ToHashSet();
        Assert.Equal(next, map.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).ToHashSet());
        Assert.Equal(4, next.Count);                                   // the first row: four open places
        Assert.True(map.Nodes.Count > next.Count);                     // and many that are not

        // A node that is not next does nothing when it is clicked: the map stays, no fight starts.
        var far = map.Nodes.First(n => !n.Clickable && n.Node.Row == 2);
        Tap(far.Element);
        Tap(map.Nodes.First(n => !n.Clickable && n.Node.Kind == EventKind.Boss).Element);
        Assert.Same(map, window.Content);
        Assert.Null(window.Session);

        // CONTROL: a node that IS next does start its fight.
        Tap(map.Nodes.First(n => n.Clickable).Element);
        Assert.IsType<DuelScreen>(window.Content);
        Assert.NotNull(window.Session);
    });

    [Fact]
    public void Map_AfterAStep_OnlyWhatTheNodeLeadsTo() => Quiet(() =>
    {
        var window = Open();
        var map = NewRun(window);
        var node = First(window.CurrentRun!);
        EnterNode(map, node);
        FleeFight(window);
        var after = Page<RunMapPage>(window);
        Assert.Equal(node.Next.OrderBy(i => i), after.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).OrderBy(i => i));
        Assert.DoesNotContain(after.Nodes, n => n.Clickable && n.Node.Row == 1);       // a first row place is behind now
    });

    [Fact]
    public void Backpack_NotInDuel() => Quiet(() =>
    {
        var window = Open();
        var map = NewRun(window);
        // CONTROL: the map has the Backpack, and it opens over it with its five tabs and no way into a duel.
        Press(window, "Backpack");
        Assert.True(map.BackpackOpen);
        var tabs = Sta.Descendants(map).OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).Where(i => i.StartsWith("BackpackTab_")).ToArray();
        Assert.Equal(new[] { "BackpackTab_Gear", "BackpackTab_Stats", "BackpackTab_Deck", "BackpackTab_Settings", "BackpackTab_Save" }, tabs);
        Press(window, "BackpackClose");
        Assert.False(map.BackpackOpen);

        EnterNode(map, First(window.CurrentRun!));
        var duel = Page<DuelScreen>(window);
        Assert.DoesNotContain(Sta.Descendants(duel).OfType<FrameworkElement>(), e => AutomationProperties.GetAutomationId(e) is "Backpack" or "Backpack_Popup" || e is BackpackPopup);
        Assert.DoesNotContain(Sta.Descendants(duel).OfType<ActionButton>(), b => b.Content as string == "Backpack");
    });

    [Fact]
    public void SaveAndQuit_ThenContinue_SameMapPlace() => Quiet(() =>
    {
        var window = Open();
        var map = NewRun(window, "fire");
        var node = First(window.CurrentRun!);
        EnterNode(map, node);
        FleeFight(window);                                              // a step done: the run is on a node, saved
        var before = window.CurrentRun!;
        Assert.Equal(node.Id, before.At);

        Press(window, "Backpack");
        TapId((FrameworkElement)window.Content, "BackpackTab_Save");
        Press(window, "BackpackSaveQuit");
        var modes = Page<ModesPage>(window);                           // left to the modes page
        Assert.Null(window.CurrentRun);
        Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal((before.At, before.Health, before.Seed), (saved!.At, saved.Health, saved.Seed));

        // Continue: the Roguelike's Go says so, and it brings back the same map place.
        modes.Select(GameModes.Roguelike);
        Assert.Equal("Continue run", modes.GoButton.Content);
        Press(window, "ModesGo");
        var back = Page<RunMapPage>(window);
        var run = window.CurrentRun!;
        Assert.Equal((before.At, before.Seed, before.School, before.Arc), (run.At, run.Seed, run.School, run.Arc));
        Assert.Equal(before.Done, run.Done);
        Assert.Equal(node.Next.OrderBy(i => i), back.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).OrderBy(i => i));
        // CONTROL: a fresh start would have been on the first row; this one is not.
        Assert.DoesNotContain(back.Nodes, n => n.Clickable && n.Node.Row == 1);
    });

    [Fact]
    public void EndRun_AsksFirst_ThenDeletesTheSave_AndShowsTheRunStartForANewRun_WithNoFloorCredit() => Quiet(() =>
    {
        var window = Open();
        var map = NewRun(window, "fire");
        Assert.True(window.Rogue.Exists("Tester"));                    // a run is saved from its start
        Press(window, "Backpack");
        TapId((FrameworkElement)window.Content, "BackpackTab_Save");

        // Said no: the question was asked (once, in these words), and NOTHING happened - the run, the save and the map are as they were. (Fails if the confirm is skipped.)
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return false; };
        Press(window, "BackpackEndRun");
        Assert.Equal(new[] { BackpackPopup.EndRunWords }, asked);
        Assert.Same(map, window.Content);
        Assert.True(window.Rogue.Exists("Tester"));
        Assert.NotNull(window.CurrentRun);

        // Said yes: the save is deleted (fails if it is not), the run is gone and the run-start page is on the screen.
        Sketch.Answer = text => { asked.Add(text); return true; };
        Press(window, "BackpackEndRun");
        Assert.Equal(2, asked.Count);
        var start = Page<RunStartPage>(window);
        Assert.False(window.Rogue.Exists("Tester"));
        Assert.Null(window.CurrentRun);
        // An abandon is no win: no floor is credited, so a new player still starts on floor 1 only (a cleared floor 1 would offer floor 2 too).
        Assert.Equal(new[] { 1 }, start.Floors);

        // It is a NEW run: choose a school, start, and the same path as any first run gives a map and a save again.
        start.ChooseSchool("ice");
        Press(window, "RunStart");
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only.
        Page<RewardPickPage>(window).ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");
        Page<RunMapPage>(window);
        Assert.Equal("ice", window.CurrentRun!.School);
        Assert.True(window.Rogue.Exists("Tester"));
    });

    [Fact]
    public void DeckEditor_ItemCardClick_InTheRealWindow_SwitchesTheCardOffAndTheStickStaysWorn_AndTheBackpackSaveKeepsIt() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var geared = Runs.New(7, "fire", 2, Pack);                      // floor 2: the plain level 50 set is worn (the stick brings Moral Thump x5)
        Assert.Contains("gear.grand-plain-stick", geared.GearWorn);
        Assert.True(window.Rogue.Save("Tester", geared));
        GoRogue(window);
        Page<RunMapPage>(window);
        Press(window, "Backpack");
        TapId((FrameworkElement)window.Content, "BackpackTab_Deck");
        Press(window, "BackpackEditDeck");
        var editor = Page<DeckEditor>(window);
        Assert.Contains(Sta.Descendants(editor).OfType<TextBlock>(), t => t.Text.StartsWith("Item cards from your gear (7)", StringComparison.Ordinal));

        TapId(editor, "ItemCard_item.myth.moral-thump");
        var run = window.CurrentRun!;
        Assert.Equal(new[] { RunGear.ItemKey("gear.grand-plain-stick", "item.myth.moral-thump") }, run.ItemCardsOff);
        Assert.Equal(geared.GearWorn, run.GearWorn);                    // CONTROL (today's code took the stick off): worn gear and bag are as they were
        Assert.Equal(geared.GearBag, run.GearBag);
        Sta.Layout(editor, 1280, 720);
        Assert.Contains(Sta.Descendants(editor).OfType<TextBlock>(), t => t.Text.StartsWith("Item cards from your gear (2)", StringComparison.Ordinal));

        // Back to the map, Save: the file holds the switch, and a load brings it back.
        Press(window, "Done");
        Page<RunMapPage>(window);
        TapId((FrameworkElement)window.Content, "BackpackTab_Save");
        Press(window, "BackpackSave");
        Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(run.ItemCardsOff, saved!.ItemCardsOff);
        Assert.Equal(2, RunGear.ItemCards(saved, Pack).Sum(c => c.Copies));
    });

    [Fact]
    public void Flee_BackToMapWithHealth() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        // A wounded wizard: 200 of 415 health, saved as a run, then continued.
        var wounded = Runs.New(11, "fire", 1) with { Health = 200 };
        Assert.True(window.Rogue.Save("Tester", wounded));
        GoRogue(window);
        var map = Page<RunMapPage>(window);
        EnterNode(map, First(wounded));
        Assert.Equal(200, window.Session!.View.Player.Health);          // the fight begins wounded
        FleeFight(window);

        var run = window.CurrentRun!;
        Assert.Equal(200, run.Health);                                  // a flee is no free heal
        Assert.NotEqual(415, run.Health);
        Assert.Equal((0L, 0, 1), (run.Xp, run.Gold, run.Level));        // no XP, no gold
        Assert.Contains(First(wounded).Id, run.Done);                    // the place is finished
        Assert.True(window.Rogue.Exists("Tester"));
        Assert.IsType<RunMapPage>(window.Content);
    });

    /// <summary>0.8.4.4: the mana of the run goes into the fight, and what the fight left goes back into the run. (The first spell that costs something may win it; if not, the wizard flees.)</summary>
    [Fact]
    public void Mana_goes_into_the_fight_and_what_is_left_comes_back() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var tired = Runs.New(11, "fire", 1) with { Mana = 9 };
        Assert.True(window.Rogue.Save("Tester", tired));
        GoRogue(window);
        EnterNode(Page<RunMapPage>(window), First(tired));
        var session = window.Session!;
        Assert.Equal((9, 15), (session.View.Player.Mana, session.View.Player.MaxMana));
        // The first card that costs a pip is cast, then the wizard flees.
        Assert.True(Sta.Pump(() =>
        {
            if (!(window.Content is DuelScreen)) return true;
            if (!session.IsChoosing) return false;
            if (session.View.Player.Mana < 9) return true;
            var card = session.View.Hand.FirstOrDefault(c => c.CanPay && c.Spell.PipCost > 0 && Targeting.For(session.View, c).Choices.Count > 0);
            if (card is null) session.Pass(); else session.Cast(card.Id, Targeting.For(session.View, card).Choices[0]);
            return false;
        }, Wait), "a spell was paid for");
        int left = session.View.Player.Mana!.Value;
        if (window.Content is DuelScreen) FleeFight(window);
        var run = window.CurrentRun!;
        Assert.Equal(left + 1 + WizardLevels.Mana(run.Level) - 15, run.Mana);          // 5% of 15 comes back
        Assert.True(left < 9, "CONTROL: something was spent");
    });

    [Fact]
    public void RunOver_OnLoss() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var dying = Runs.New(11, "fire", 1) with { Health = 1 };       // one hit ends it
        Assert.True(window.Rogue.Save("Tester", dying));
        Assert.True(window.Rogue.Exists("Tester"));                     // CONTROL: the save is there before the fight
        GoRogue(window);
        EnterNode(Page<RunMapPage>(window), First(dying));
        var session = window.Session!;
        // Pass every turn until the wizard falls.
        Assert.True(Sta.Pump(() =>
        {
            if (window.Content is RunOverPage) return true;
            if (session.IsChoosing) session.Pass();
            return false;
        }, Wait), "the wizard fell and the run is over");
        var over = Page<RunOverPage>(window);
        Assert.False(window.Rogue.Exists("Tester"));                    // the save is deleted
        Assert.Null(window.CurrentRun);
        Assert.Equal(0, window.Player!.RogueFloorsCleared);             // floors cleared stay as they were
        Press(window, "RunOverModes");
        Page<ModesPage>(window);
        _ = over;
    });

    // ---- item 14: every solo run that ends leaves exactly one record in the player's file ----

    private IReadOnlyList<RunRecord> SavedRuns(string computer = "here") =>
        new PlayerStore(Path.Combine(_root, computer, "players")).Find("Tester")!.Runs;

    [Fact]
    public void A_lost_run_adds_exactly_one_run_record_and_no_floor() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var dying = Runs.New(11, "fire", 1) with { Health = 1 };
        Assert.True(window.Rogue.Save("Tester", dying));
        Assert.Empty(SavedRuns());                                      // CONTROL: before the fight there is none, in the file and in the window
        Assert.Empty(window.Player!.Runs);
        GoRogue(window);
        EnterNode(Page<RunMapPage>(window), First(dying));
        var session = window.Session!;
        Assert.True(Sta.Pump(() => { if (window.Content is RunOverPage) return true; if (session.IsChoosing) session.Pass(); return false; }, Wait), "the run is over");

        foreach (var runs in new[] { SavedRuns(), window.Player!.Runs })        // the file and the player the window holds say the same
        {
            var record = Assert.Single(runs);
            Assert.Equal(("fire", 1, false), (record.School, record.Arc, record.Cleared));
            Assert.Equal(dying.Level, record.Level);
            Assert.True(record.WhenUtc > DateTime.UtcNow.AddMinutes(-5));
        }
        Assert.Equal(0, window.Player!.RogueFloorsCleared);
    });

    [Fact]
    public void A_cleared_run_adds_one_record_marked_cleared_with_the_floor_credited() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var run = Runs.New(11, "storm", 1) with { Gold = 77, Level = 12 };
        run = run with { Done = run.Map.Nodes.Select(n => n.Id).ToArray() };               // the boss and every node before it: the floor is cleared
        Assert.True(window.Rogue.Save("Tester", run));
        GoRogue(window);
        Page<RunMapPage>(window);
        Assert.Empty(SavedRuns());
        typeof(MainWindow).GetMethod("EndRun", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, new object[] { true });
        Page<RunOverPage>(window);
        var record = Assert.Single(SavedRuns());
        Assert.Equal(("storm", 1, true, 12, 77, 16), (record.School, record.Arc, record.Cleared, record.Level, record.Gold, record.RowsDone));
        Assert.Equal(run.Done.Count, record.NodesDone);
        Assert.Equal(1, window.Player!.RogueFloorsCleared);
    });

    /// <summary>The window with a run whose floor is just cleared, on the page that says so.</summary>
    private (MainWindow Window, Run Finished) FloorCleared(int floor)
    {
        var window = Open();
        ToModes(window);
        var run = Runs.New(11, "storm", floor) with { Gold = 77, Level = 60, Health = 5, Score = new PlayerScore(Fights: 10), Stashed = 40 };
        run = run with { Done = run.Map.Nodes.Select(n => n.Id).ToArray() };
        Assert.True(window.Rogue.Save("Tester", run));
        GoRogue(window);
        typeof(MainWindow).GetMethod("EndRun", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, new object[] { true });
        Page<RunOverPage>(window);
        return (window, run);
    }

    [Fact]
    public void A_cleared_floor_goes_on_to_the_next_with_the_same_wizard() => Quiet(() =>
    {
        var (window, _) = FloorCleared(1);
        Press(window, "RunOverContinue");
        Page<RunMapPage>(window);
        var on = window.CurrentRun!;
        Assert.Equal(("storm", 2, 60, 77, 1), (on.School, on.Arc, on.Level, on.Gold, on.FloorsBefore));
        Assert.Equal(WizardLevels.Exact("storm", 60).Health, on.Health);
        Assert.Equal((50, 40), (window.Player!.RunPoints, window.Player.StashGold));      // floor 1 has paid, once
    });

    [Fact]
    public void A_cleared_floor_can_be_left_and_continued_later_and_giving_it_up_then_is_no_lost_run() => Quiet(() =>
    {
        var (window, _) = FloorCleared(1);
        Press(window, "RunOverModes");
        var modes = Page<ModesPage>(window);
        Assert.Null(window.CurrentRun);
        modes.Select(GameModes.Roguelike);
        Assert.Equal("Continue run", modes.GoButton.Content);
        Press(window, "ModesGo");
        Page<RunMapPage>(window);
        Assert.Equal((2, (int?)null), (window.CurrentRun!.Arc, window.CurrentRun.At));

        Press(window, "Backpack");
        TapId((FrameworkElement)window.Content, "BackpackTab_Save");
        Sketch.Answer = _ => true;
        Press(window, "BackpackEndRun");
        Page<RunStartPage>(window);
        Assert.True(Assert.Single(SavedRuns()).Cleared);                // floor 1, cleared; no second record for a floor 2 that never began
        Assert.Equal((50, 40), (window.Player!.RunPoints, window.Player.StashGold));
    });

    [Fact]
    public void The_last_floor_ends_the_run() => Quiet(() =>
    {
        var (window, _) = FloorCleared(5);
        Assert.Null(window.CurrentRun);
        Assert.False(window.Rogue.Exists("Tester"));
        Press(window, "RunOverModes");
        Page<ModesPage>(window);
    });

    [Fact]
    public void Restart_run_asks_first_then_gives_the_saved_run_up_and_opens_the_run_start() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        var modes = Page<ModesPage>(window);
        modes.Select(GameModes.Roguelike);
        Assert.Equal(Visibility.Collapsed, modes.RestartButton.Visibility);       // CONTROL: no saved run, nothing to restart
        var old = Runs.New(11, "storm", 1) with { Level = 12, Score = new PlayerScore(Fights: 3), Stashed = 40 };
        Assert.True(window.Rogue.Save("Tester", old));
        GoRogue(window);
        Press(window, "Backpack");
        TapId((FrameworkElement)window.Content, "BackpackTab_Save");
        Press(window, "BackpackSaveQuit");
        modes = Page<ModesPage>(window);
        Assert.Equal(Visibility.Visible, modes.RestartButton.Visibility);
        modes.Select(GameModes.Duel);
        Assert.Equal(Visibility.Collapsed, modes.RestartButton.Visibility);
        modes.Select(GameModes.Roguelike);

        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return false; };
        Press(window, "ModesRestartRun");
        Assert.Contains("floor 1, level 12", Assert.Single(asked));
        Assert.Same(modes, window.Content);
        Assert.True(window.Rogue.Exists("Tester"));                     // said no: everything is as it was
        Assert.Empty(SavedRuns());

        Sketch.Answer = _ => true;
        Press(window, "ModesRestartRun");
        Page<RunStartPage>(window);
        Assert.False(window.Rogue.Exists("Tester"));
        Assert.False(Assert.Single(SavedRuns()).Cleared);
        Assert.Equal((15, 40), (window.Player!.RunPoints, window.Player.StashGold));      // what the old run earned is kept
    });

    [Fact]
    public void Restart_run_works_on_a_save_that_cannot_be_read() => Quiet(() =>
    {
        var window = Open();
        ToModes(window);
        File.WriteAllText(Path.Combine(_root, "here", "players", "rogue-tester.json"), "broken");
        Sketch.Answer = _ => false;
        var modes = Page<ModesPage>(window);
        modes.Select(GameModes.Roguelike);
        Press(window, "ModesGo");                                       // asks about the damaged run; "Keep it" goes back to the modes
        modes = Page<ModesPage>(window);
        modes.Select(GameModes.Roguelike);
        Sketch.Answer = _ => true;
        Press(window, "ModesRestartRun");
        Page<RunStartPage>(window);
        Assert.False(window.Rogue.Exists("Tester"));
        Assert.Empty(SavedRuns());
    });

    [Fact]
    public void End_Run_from_the_backpack_adds_one_record_only_when_it_is_really_ended() => Quiet(() =>
    {
        var window = Open();
        var map = NewRun(window, "fire");
        Press(window, "Backpack");
        TapId((FrameworkElement)window.Content, "BackpackTab_Save");

        Sketch.Answer = _ => false;                                     // said no: nothing ended, nothing recorded (CONTROL)
        Press(window, "BackpackEndRun");
        Assert.Same(map, window.Content);
        Assert.Empty(SavedRuns());

        Sketch.Answer = _ => true;
        Press(window, "BackpackEndRun");
        Page<RunStartPage>(window);
        var record = Assert.Single(SavedRuns());
        Assert.Equal(("fire", 1, false), (record.School, record.Arc, record.Cleared));
        Assert.Equal(0, record.NodesDone);
        Assert.Single(window.Player!.Runs);
        Assert.Equal(0, window.Player.RogueFloorsCleared);              // an abandon is no win
    });

    // ---- the pages ----

    [Fact]
    public void Start_OffersOnlyTheStartableFloors() => Quiet(() =>
    {
        Assert.Equal(new[] { 1 }, new RunStartPage(0, null).Floors);
        Assert.Equal(new[] { 1, 2, 3 }, new RunStartPage(2, "fire").Floors);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, new RunStartPage(9, null).Floors);      // never past 5
        var page = new RunStartPage(1, "storm");
        Sta.Layout(page, 1280, 720);
        Assert.Equal(("storm", 2), (page.School, page.Floor));          // the newest floor offered is picked first
        page.ChooseFloor(1);
        Assert.Equal(1, page.Floor);
        page.ChooseFloor(4);
        Assert.Equal(1, page.Floor);                                    // CONTROL: floor 4 is not offered to this player
        var started = new List<(string, int)>();
        page.Started += (s, f) => started.Add((s, f));
        ((ButtonBase)Button(page, "RunStart")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(new[] { ("storm", 1) }, started);
    });

    private static MapNode EventNode(EventKind kind, int level = 12) => new(40, 5, 2, kind, level, Array.Empty<int>());

    private static Run RunAt(int level, int gold, string school = "fire")
    {
        var run = Runs.New(3, school, 1);
        return run with { Level = level, Health = WizardLevels.Exact(school, level).Health - 100, Gold = gold };
    }

    [Fact]
    public void Bazaar_ArrivalHeals_BuyRerollAndSell() => Quiet(() =>
    {
        var run = RunAt(12, gold: 1000);
        var page = new RunEventPage(run, EventNode(EventKind.Bazaar), Pack);
        page.ChooseBazaarTab("Cards");
        Sta.Layout(page, 1280, 720);
        int max = WizardLevels.Exact("fire", 12).Health;
        Assert.Equal(Math.Min(max, run.Health + (int)Math.Round(max * 0.2m, MidpointRounding.AwayFromZero)), page.Run.Health);   // 20% back on arrival
        Assert.Equal(6, page.Stock.Spells.Count);
        Assert.Equal(6, Sta.Descendants(page).OfType<CardControl>().Count());

        var offer = page.Stock.Spells[0];
        page.Buy(0);
        Assert.Equal(1000 - offer.Price, page.Run.Gold);
        Assert.Equal(1, page.Run.Collection[offer.Spell.Id]);
        Assert.Equal(5, page.Stock.Spells.Count);                       // off the shelf
        Sta.Layout(page, 1280, 720);
        Assert.Equal(5, Sta.Descendants(page).OfType<CardControl>().Count());

        int gold = page.Run.Gold;
        page.Reroll();
        Assert.Equal(gold - Bazaar.RerollPrice(0), page.Run.Gold);      // 20
        page.Reroll();
        Assert.Equal(gold - 20 - 40, page.Run.Gold);                    // each one dearer
        Assert.Equal(2, page.Rerolls);

        // Sell what was bought: 10% of its price.
        page.ChooseSellTab(SellTab.Collection);
        gold = page.Run.Gold;
        page.Sell(offer.Spell.Id);
        Assert.Equal(gold + Bazaar.SpellSellPrice(offer.Spell), page.Run.Gold);
        Assert.False(page.Run.Collection.ContainsKey(offer.Spell.Id));
        page.Sell(offer.Spell.Id);                                      // CONTROL: nothing left to sell, nothing changes
        Assert.Equal(gold + Bazaar.SpellSellPrice(offer.Spell), page.Run.Gold);

        StepResult? step = null;
        page.Finished += s => step = s;
        page.Leave();
        Assert.Contains(40, step!.Run.Done);                             // leaving finishes the node
        Assert.Equal(40, step.Run.At);
    });

    [Fact]
    public void Bazaar_PoorPlayerCannotBuy_AndSaleKeepsTheDecksCopy() => Quiet(() =>
    {
        var run = RunAt(12, gold: 0);
        var page = new RunEventPage(run, EventNode(EventKind.Bazaar), Pack);
        page.ChooseBazaarTab("Cards");
        Sta.Layout(page, 1280, 720);
        page.Buy(0);
        Sta.Layout(page, 1280, 720);
        Assert.Equal(0, page.Run.Gold);
        Assert.Empty(page.Run.Collection);
        Assert.Contains("costs", page.Note);
        Assert.False(Button(page, "BazaarBuy_0").IsEnabled);
        Assert.False(Button(page, "BazaarReroll").IsEnabled);
    });

    [Fact]
    public void Campfire_RestHeals_And_ChestClosesWithANote() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var camp = new RunEventPage(run, EventNode(EventKind.Campfire), Pack);
        Sta.Layout(camp, 1280, 720);
        StepResult? step = null;
        camp.Finished += s => step = s;
        Button(camp, "CampRest").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        int max = WizardLevels.Exact("fire", 12).Health;
        Assert.Equal(Math.Min(max, run.Health + (int)Math.Round(max * 0.6m, MidpointRounding.AwayFromZero)), step!.Run.Health);
        Assert.Contains(40, step.Run.Done);

        var chest = new RunEventPage(run, EventNode(EventKind.Treasure), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        Sta.Layout(chest, 1280, 720);
        StepResult? closed = null;
        chest.Finished += s => closed = s;
        Button(chest, "ChestOpen").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Layout(chest, 1280, 720);
        Assert.Contains(Sta.Descendants(chest).OfType<TextBlock>(), t => t.Text.Contains("The chest holds gear"));      // C7: it holds two pieces now; one is taken
        Assert.Null(closed);
        Button(chest, "ChestGear_0").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Contains(40, closed!.Run.Done);
        Assert.False(closed.OffersReward);
        Assert.Single(closed.Run.GearBag);

        // CONTROL: below level 5 there is no gear at all (the file starts at 5): the chest is empty, says so, and closes with Continue.
        var empty = new RunEventPage(RunAt(4, 0), EventNode(EventKind.Treasure, level: 4), Pack);
        Sta.Layout(empty, 1280, 720);
        StepResult? shut = null;
        empty.Finished += s => shut = s;
        Button(empty, "ChestOpen").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Layout(empty, 1280, 720);
        Assert.Contains(Sta.Descendants(empty).OfType<TextBlock>(), t => t.Text.Contains("The chest is empty"));
        Button(empty, "EventContinue").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Contains(40, shut!.Run.Done);
        Assert.Empty(shut.Run.GearBag);
    });

    [Fact]
    public void Mystery_RollsOnce_AndTheSameWayEveryTime() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var node = EventNode(EventKind.Mystery);
        var a = new RunEventPage(run, node, Pack);
        var b = new RunEventPage(run, node, Pack);
        Assert.Equal(a.Rolled!.Kind, b.Rolled!.Kind);
        Assert.Equal(Mystery.Roll(run, node).Kind, a.Rolled.Kind);    // what the page shows is what Play rolled
        // Whatever it rolled, the page can be played on: a fight, a story, or one of the other events.
        Sta.Layout(a, 1280, 720);
        Assert.NotEmpty(Sta.Descendants(a).OfType<ButtonBase>());
    });

    /// <summary>One question-mark node for each story (the first node, counting from 0, whose roll is that story) in this run: the page of that node shows that story.</summary>
    private static Dictionary<string, MapNode> StoryNodes(Run run) =>
        Enumerable.Range(0, 4000).Select(i => EventNode(EventKind.Mystery) with { Id = i })
            .Select(n => (Node: n, Roll: Mystery.Roll(run, n))).Where(x => x.Roll.Kind == MysteryKind.Story)
            .GroupBy(x => Stories.For(x.Roll).Id).ToDictionary(g => g.Key, g => g.First().Node);

    [Fact]
    public void Story_ShowsThreeChoices_AndEachChoiceGivesItsReward() => Quiet(() =>
    {
        var run = RunAt(12, gold: 5);
        int max = WizardLevels.Exact("fire", 12).Health;
        var nodes = StoryNodes(run);
        Assert.Equal(Stories.All.Count, nodes.Count);                                     // every story can be reached by a question mark of this run
        foreach (var (id, node) in nodes)
        {
            var page = new RunEventPage(run, node, Pack);
            Sta.Layout(page, 1280, 720);
            var story = page.TheStory!;
            Assert.Equal(id, story.Id);
            Assert.Equal(MysteryKind.Story, page.Rolled!.Kind);
            // The story's own words and exactly its three choices, each on a button with the choice's own label; no way on before a choice is made.
            Assert.Contains(Sta.Descendants(page).OfType<TextBlock>(), t => t.Text == story.Intro);
            var buttons = Sta.Descendants(page).OfType<ButtonBase>().Select(b => AutomationProperties.GetAutomationId(b)).Where(a => a.StartsWith("StoryChoice_")).ToArray();
            Assert.Equal(new[] { "StoryChoice_0", "StoryChoice_1", "StoryChoice_2" }, buttons.Order());
            Assert.Equal(story.Choices.Select(c => c.Label), Enumerable.Range(0, 3).Select(i => ((ActionButton)Button(page, $"StoryChoice_{i}")).Content?.ToString() ?? ""));
            Assert.DoesNotContain(Sta.Descendants(page).OfType<ButtonBase>(), b => AutomationProperties.GetAutomationId(b) == "EventContinue");

            // Each choice, on a page of its own: the run changes by that reward and nothing else (worked out here from the kind, not asked of Stories).
            for (int i = 0; i < 3; i++)
            {
                var p = new RunEventPage(run, node, Pack);
                Sta.Layout(p, 1280, 720);
                StepResult? step = null;
                p.Finished += s => step = s;
                var choice = story.Choices[i];
                Button(p, $"StoryChoice_{i}").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));      // the real click on the real button
                Sta.Layout(p, 1280, 720);
                // [U26] A pack reward first asks a 3-way kind choice; pick a kind, then the reward resolves as the others do.
                if (choice.Reward.Kind == StoryRewardKind.Pack)
                {
                    Assert.Null(p.StoryGave);                                              // not resolved until a kind is chosen
                    var kindButtons = Sta.Descendants(p).OfType<ButtonBase>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("StoryPack_")).ToArray();
                    Assert.NotEmpty(kindButtons);
                    kindButtons[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Sta.Layout(p, 1280, 720);
                }
                Assert.Null(step);                                                         // the step ends with Continue, not with the click
                Assert.DoesNotContain(Sta.Descendants(p).OfType<ButtonBase>(), b => AutomationProperties.GetAutomationId(b).StartsWith("StoryChoice_"));
                Assert.Contains(Sta.Descendants(p).OfType<TextBlock>(), t => t.Text == p.StoryGave!.Words);
                Button(p, "EventContinue").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var r = step!.Run;
                string at = $"{id}/{i}";
                Assert.Contains(node.Id, r.Done);
                Assert.Equal(node.Id, r.At);
                Assert.False(step.RunOver, at);
                var n = (int)choice.Reward.Amount;
                switch (choice.Reward.Kind)
                {
                    case StoryRewardKind.Nothing:
                        Assert.Equal((5, run.Health, 12, 0L), (r.Gold, r.Health, r.Level, r.Xp));
                        Assert.Empty(r.Collection);
                        Assert.False(step.OffersReward, at);
                        break;
                    case StoryRewardKind.Gold:
                        Assert.Equal(5 + n * (10 + 12), r.Gold);                           // one enemy's gold is 10 + the node's level
                        Assert.Equal((run.Health, 12, 0L), (r.Health, r.Level, r.Xp));
                        break;
                    case StoryRewardKind.Xp:
                        Assert.True(r.Xp > 0 || r.Level > 12, at);
                        Assert.Equal(5, r.Gold);
                        break;
                    case StoryRewardKind.Heal:
                        Assert.Equal(Math.Min(max, run.Health + (int)Math.Round(max * choice.Reward.Amount, MidpointRounding.AwayFromZero)), r.Health);
                        Assert.Equal((5, 12, 0L), (r.Gold, r.Level, r.Xp));
                        break;
                    case StoryRewardKind.CardPick:
                        Assert.True(step.OffersReward, at);                                // the window shows the card reward as it shows a win's
                        Assert.Equal((5, run.Health), (r.Gold, r.Health));
                        break;
                    case StoryRewardKind.Pack:
                        Assert.Equal(Rewards.PackSize, r.Collection.Values.Sum());
                        Assert.Equal((5, run.Health), (r.Gold, r.Health));
                        break;
                }
                // CONTROL: a second pick on a finished story changes nothing (the page does not give two rewards).
                var before = p.StoryGave;
                p.Choose((i + 1) % 3);
                Assert.Same(before, p.StoryGave);
            }
        }
    });

    [Fact]
    public void Reward_VictoryPack_AsksAKindChoice_ThenShowsThatKindsLevelUpLayout_AndTakesItsCards() => Quiet(() =>
    {
        // [U26/U29] A victory pack: first a 3-way kind choice (Universal / a school of your choice / the seeded "other"), then that kind's 4-card layout, kept with "Take them all".
        var run = RunAt(120, gold: 0, school: "storm");
        int otherSeed = RunSeeds.For(run.Seed, run.Arc, 7, "pack-other");
        var options = Rewards.PackChoiceKinds(run, otherSeed)
            .Select(k => new PackKindOption(k, Rewards.PackKindName(k), Rewards.VictoryPack(run, Pack, k, RunSeeds.For(run.Seed, run.Arc, 7, "reward-pack-" + k))))
            .Where(o => o.Cards.Count > 0).ToArray();
        var offer = new RewardOffer(true, System.Array.Empty<Spell>(), null) { PackChoices = options, OtherKind = Rewards.OtherKind(run, otherSeed) };
        IReadOnlyList<Spell>? taken = null;
        var page = new RewardPickPage(offer, run.Level, run, Pack);
        page.Taken += c => taken = c;
        Sta.Layout(page, 1280, 720);

        var kindButtons = Sta.Descendants(page).OfType<ButtonBase>().Select(b => AutomationProperties.GetAutomationId(b)).Where(a => a.StartsWith("RewardPack_")).ToArray();
        Assert.Contains("RewardPack_universal", kindButtons);                               // the Universal choice
        Assert.Contains("RewardPack_storm", kindButtons);                                   // a school of your choice (the own school is shown among the seven)
        Assert.Equal(options.Select(o => $"RewardPack_{o.Kind}").Order(), kindButtons.Order());
        Assert.Empty(Sta.Descendants(page).OfType<CardControl>());                          // no cards before a kind is chosen
        Assert.False(((ActionButton)Button(page, "RewardTakeAll")).IsEnabled);              // and nothing can be taken
        Assert.Equal("Pick a kind of pack first.", ((ActionButton)Button(page, "RewardTakeAll")).ToolTip);

        // Choose Universal: its 4-card victory layout shows, "Take them all" keeps exactly those cards.
        var uni = options.Single(o => o.Kind == "universal");
        Assert.InRange(uni.Cards.Count, 1, Rewards.VictoryPackSize);
        Button(page, "RewardPack_universal").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Layout(page, 1280, 720);
        Assert.Equal("universal", page.ChosenKind);
        Assert.Equal(uni.Cards.Count, Sta.Descendants(page).OfType<CardControl>().Count()); // 4 (the level-up layout), not the dungeon's 5
        Assert.True(((ActionButton)Button(page, "RewardTakeAll")).IsEnabled);
        Button(page, "RewardTakeAll").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(uni.Cards.Select(c => c.Id), taken!.Select(c => c.Id));
        Assert.Equal(Rewards.VictoryPackSize, 4);                                           // the victory pack is 4; the dungeon/story pack stays 5 (RunGearScreensTests)
    });

    [Fact]
    public void Reward_PickOneOfThree_PackTakesAll_NothingDoesNotCrash() => Quiet(() =>
    {
        var cards = Pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1 and <= 5).Take(5).ToArray();
        var pick = new RewardPickPage(new RewardOffer(false, cards.Take(3).ToArray(), null), 5);
        Sta.Layout(pick, 1280, 720);
        Assert.Equal(3, Sta.Descendants(pick).OfType<CardControl>().Count());
        IReadOnlyList<Spell>? taken = null;
        pick.Taken += t => taken = t;
        pick.Take(1);
        Assert.Equal(new[] { cards[1].Id }, taken!.Select(s => s.Id));

        var pack = new RewardPickPage(new RewardOffer(true, cards, null), 5);
        Sta.Layout(pack, 1280, 720);
        pack.Taken += t => taken = t;
        pack.Take(0);                                                    // a pack has no single pick
        Assert.Single(taken!);                                           // (still the earlier pick: nothing happened)
        Button(pack, "RewardTakeAll").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(5, taken!.Count);

        var two = new RewardPickPage(new RewardOffer(false, cards.Take(2).ToArray(), 7), 5);
        Sta.Layout(two, 1280, 720);
        Assert.Equal(2, Sta.Descendants(two).OfType<CardControl>().Count());

        var none = new RewardPickPage(new RewardOffer(false, Array.Empty<Spell>(), null), 5);
        Sta.Layout(none, 1280, 720);
        taken = null;
        none.Taken += t => taken = t;
        Button(none, "RewardContinue").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Empty(taken!);
    });

    [Fact]
    public void Backpack_GearIsEmpty_DeckEditsFromTheCollection_SettingsHaveNoSandbox() => Quiet(() =>
    {
        var run = Runs.New(5, "fire", 1);
        var popup = new BackpackPopup(run, PlaySpeed.Normal);
        Sta.Layout(popup, 1280, 720);
        Assert.Contains(Sta.Descendants(popup).OfType<TextBlock>(), t => t.Text.StartsWith("Nothing in the bag", StringComparison.Ordinal));      // C7: a floor-1 wizard wears and carries nothing
        Assert.Equal(8, Sta.Descendants(popup).OfType<FrameworkElement>().Count(e => AutomationProperties.GetAutomationId(e).StartsWith("GearWorn_", StringComparison.Ordinal)));
        Assert.All(Sta.Descendants(popup).OfType<FrameworkElement>().Where(e => AutomationProperties.GetAutomationId(e).StartsWith("GearWorn_", StringComparison.Ordinal)), e => Assert.EndsWith(": nothing", AutomationProperties.GetName(e)));
        popup.Show(BackpackPopup.Tab.Settings);
        Sta.Layout(popup, 1280, 720);
        var words = string.Join("|", Sta.Descendants(popup).OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("Sandbox Options", words);                      // the note: they do not apply
        Assert.DoesNotContain(Sta.Descendants(popup).OfType<Slider>(), _ => true);
        var speeds = new List<PlaySpeed>();
        popup.SpeedChosen += speeds.Add;
        TapId(popup, "BackpackSpeed_Fast");
        Assert.Equal(new[] { PlaySpeed.Fast }, speeds);

        popup.Show(BackpackPopup.Tab.Save);
        Sta.Layout(popup, 1280, 720);
        popup.Save = () => false;                                       // a save that fails keeps the run open and says so
        bool quit = false;
        popup.QuitWanted += () => quit = true;
        popup.SaveAndQuit();
        Assert.False(quit);
        Assert.Contains("could not be saved", popup.SaveNote);
        popup.Save = () => true;                                        // CONTROL
        popup.SaveAndQuit();
        Assert.True(quit);
    });

    [Fact]
    public void DeckEditor_InARun_UsesOnlyTheCollection_AndKeepsTheSchool() => Quiet(() =>
    {
        var run = Runs.New(5, "fire", 1);
        var card = Pack.Spells.First(s => s.GoesInDecks && s.Level == 1 && s.SchoolId == "fire");
        run = Runs.WithCards(run, new[] { card, card });
        var deck = DeckRules.Ready(Pack, "fire", DuelFormat.PvE, 1).FirstOrDefault() ?? new Deck("d", "Mine", "fire", Array.Empty<DeckCard>());
        Deck? saved = null;
        var editor = new DeckEditor(Pack, deck, run.Level, Runs.DeckPool(run, deck), d => saved = d, schoolLocked: true);
        Sta.Layout(editor, 1280, 720);
        Assert.False(editor.SchoolsChangeable);
        editor.ChangeSchool("ice");                                      // no school buttons in a run
        Assert.Equal("fire", editor.Deck.School);
        Assert.Null(saved);
        // CONTROL: the draft's editor, with the same pool, may change the school.
        var draft = new DeckEditor(Pack, deck, run.Level, Runs.DeckPool(run, deck), _ => { });
        Assert.True(draft.SchoolsChangeable);
    });

    // ---- the map that scrolls (0.8.4.2 C6, user: "events larger ... map scrolls up to the boss"): the screen only SHOWS what Runs.NextNodes decides ----

    /// <summary>A run of floor 1 taken <paramref name="steps"/> steps up the map (always the first place offered), by Play's own rules.</summary>
    private static Run Climbed(int steps)
    {
        var run = Runs.New(7, "fire", 1);
        for (int i = 0; i < steps; i++) run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
        return run;
    }

    private static RunMapPage MapOf(Run run, double width = 1280, double height = 720)
    {
        var map = new RunMapPage(run, PlaySpeed.Normal);
        Sta.Layout(map, width, height);
        return map;
    }

    private static Point Middle(Rect r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

    [Fact]
    public void Map_Start_ViewSitsAtTheBottom_RowOneShown() => Quiet(() =>
    {
        var run = Runs.New(7, "fire", 1);
        var map = MapOf(run);
        Assert.True(map.ScrollMost > 0);                                                       // the map is taller than the view
        Assert.Equal(map.ScrollMost, map.ScrollOffset, 0.5);                                   // the view is at the bottom
        Assert.All(map.Nodes.Where(n => n.Node.Row == 1), n => Assert.True(map.InView(n.Node.Id), $"row 1 node {n.Node.Id} in view"));
        Assert.DoesNotContain(map.Nodes, n => n.Node.Kind == EventKind.Boss && map.InView(n.Node.Id));      // the boss is far above, not in view yet
        // CONTROL: scrolled to the top, the very same page shows the boss and NOT row 1 (so "in view" is not true of everything).
        map.ScrollTo(0);
        Assert.Contains(map.Nodes, n => n.Node.Kind == EventKind.Boss && map.InView(n.Node.Id));
        Assert.DoesNotContain(map.Nodes, n => n.Node.Row == 1 && map.InView(n.Node.Id));
    });

    [Fact]
    public void Map_AfterAStep_NextNodesAndTheRoadAheadAreInView() => Quiet(() =>
    {
        // At every step of the floor, at the smallest window the game allows and at the usual one: the place the player stands on and every place Play says is next lie inside the view.
        foreach (var (w, h) in new[] { (1280.0, 720.0), (960.0, 600.0), (1920.0, 1080.0) })
            for (int steps = 0; steps <= 14; steps++)
            {
                var run = Climbed(steps);
                var map = MapOf(run, w, h);
                var next = Runs.NextNodes(run);
                Assert.NotEmpty(next);
                Assert.All(next, n => Assert.True(map.InView(n.Id), $"{w}x{h}, after {steps} steps: next node {n.Id} (row {n.Row}) in view; offset {map.ScrollOffset} of {map.ScrollMost}"));
                if (run.At is { } at) Assert.True(map.InView(at), $"{w}x{h}, after {steps} steps: the place the player stands on is in view");
                // The road ahead: a place of the row after the next one is (at least half) in view while there is such a row.
                if (steps <= 13)
                    Assert.Contains(map.Nodes, n => n.Node.Row == next[0].Row + 1 && map.ViewRect.Contains(Middle(map.NodeRect(n.Node.Id))));
                // The player stands in the LOWER part of the view, unless the top of the map (the boss) is already in view.
                if (map.ScrollOffset > 0 && run.At is { } here)
                    Assert.True(Middle(map.NodeRect(here)).Y > map.ViewRect.Height / 2, $"{w}x{h}, after {steps} steps: the player's place is in the lower half");
                // The screen shows, Play decides: the open places are Play's, wherever the view is.
                var open = next.Select(n => n.Id).OrderBy(i => i).ToArray();
                Assert.Equal(open, map.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).OrderBy(i => i));
            }
        // CONTROL: the same run in the same window with the view left at the bottom (as it was at the start) does NOT have its next places in view once the player is well up the map.
        var high = Climbed(8);
        var low = MapOf(high);
        Assert.All(Runs.NextNodes(high), n => Assert.True(low.InView(n.Id)));
        low.ScrollTo(low.ScrollMost);
        Assert.All(Runs.NextNodes(high), n => Assert.False(low.InView(n.Id), "with the view held at the bottom the next places are out of it"));
    });

    [Fact]
    public void Map_Boss_ComesIntoViewAsThePlayerClimbs_AndByScrolling() => Quiet(() =>
    {
        int BossId(Run run) => run.Map.Nodes.Single(n => n.Kind == EventKind.Boss).Id;
        Assert.False(MapOf(Climbed(0)).InView(BossId(Climbed(0))));                 // at the start: out of view
        Assert.False(MapOf(Climbed(6)).InView(BossId(Climbed(6))));                 // part way: still out of view
        var near = Climbed(14);
        var map = MapOf(near);
        Assert.True(map.InView(BossId(near)));                                       // next to the boss: the boss row is in view, at the end of the climb
        Assert.Equal(0, map.ScrollOffset, 0.5);

        // Free scroll from the start: the wheel moves the view up, a page-up of the bar moves it further, and the boss row can be reached.
        var start = MapOf(Climbed(0));
        double before = start.ScrollOffset;
        var node = start.Nodes[0].Element;
        node.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.MouseWheelEvent });       // a notch of the wheel up
        start.UpdateLayout();
        Assert.True(start.ScrollOffset < before, "a notch of the wheel up scrolls up");
        var scroll = Sta.Descendants(start).OfType<ScrollViewer>().First();
        var bar = Sta.Descendants(start).OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
        Assert.Equal(Visibility.Visible, bar.Visibility);                           // a bar to drag is there
        Assert.True(bar.Maximum > 0);
        int guard = 0;
        double last = start.ScrollOffset;
        while (start.ScrollOffset > 0.5 && guard++ < 50)
        {
            ScrollBar.PageUpCommand.Execute(null, scroll);                          // what the bar's track does
            start.UpdateLayout();
            Assert.True(start.ScrollOffset < last, "each page up moves the view up");
            last = start.ScrollOffset;
        }
        Assert.True(start.InView(BossId(Climbed(0))), "free scroll reaches the boss row");
        // CONTROL: the boss was NOT in view before the scroll (above), and scrolling back down leaves it again.
        start.ScrollTo(start.ScrollMost);
        Assert.False(start.InView(BossId(Climbed(0))));
        // The scroll did not change what Play opens.
        Assert.Equal(Runs.NextNodes(Climbed(0)).Select(n => n.Id).OrderBy(i => i), start.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).OrderBy(i => i));
    });

    [Fact]
    public void Map_Nodes_AreBig_Readable_AndNeverOverlap() => Quiet(() =>
    {
        foreach (var (w, h) in new[] { (1280.0, 720.0), (1920.0, 1080.0), (2560.0, 1040.0) })
        {
            var map = MapOf(Climbed(3), w, h);
            foreach (var n in map.Nodes)
            {
                var r = map.NodeRect(n.Node.Id);
                Assert.True(r.Width >= RunMapPage.MinNodeSize && r.Height >= RunMapPage.MinNodeSize, $"{w}x{h}: node {n.Node.Id} is {r.Width:0}x{r.Height:0} on screen");
                var level = Sta.Descendants(n.Element).OfType<TextBlock>().Single(t => t.Text.StartsWith("Lv "));
                Assert.True(level.FontSize >= 18, $"{w}x{h}: 'Lv N' is {level.FontSize} high");     // easily read at 1280x720 (the first map's was 13.5, shrunk to ~10)
            }
            // Rows do not overlap: no two places' boxes share any area.
            var rects = map.Nodes.Select(n => map.NodeRect(n.Node.Id)).ToArray();
            for (int i = 0; i < rects.Length; i++)
                for (int j = i + 1; j < rects.Length; j++)
                {
                    var overlap = Rect.Intersect(rects[i], rects[j]);
                    Assert.True(overlap.IsEmpty || overlap.Width * overlap.Height < 1, $"{w}x{h}: nodes {i} and {j} overlap");
                }
        }
        // CONTROL: in a window far narrower than the game allows the map is fitted to the width and the places shrink below the minimum, so the check does measure what is on screen.
        var squeezed = MapOf(Climbed(3), 500, 720);
        Assert.True(squeezed.NodeRect(squeezed.Nodes[0].Node.Id).Width < RunMapPage.MinNodeSize);
    });

    [Fact]
    public void Map_AfterARealStep_InTheRealWindow_TheViewFollows() => Quiet(() =>
    {
        var window = Open();
        var first = NewRun(window);
        Assert.Equal(first.ScrollMost, first.ScrollOffset, 0.5);                       // opens at the bottom
        var node = First(window.CurrentRun!);
        EnterNode(first, node);
        FleeFight(window);
        var after = Page<RunMapPage>(window);                                          // the page the window makes after the step
        Assert.NotEmpty(Runs.NextNodes(window.CurrentRun!));
        Assert.All(Runs.NextNodes(window.CurrentRun!), n => Assert.True(after.InView(n.Id)));
        Assert.True(after.InView(node.Id));                                            // and the place just taken
        // CONTROL: the next places are in view because of the page, not by luck: the same page held at the top of the map has them out of view.
        after.ScrollTo(0);
        Assert.All(Runs.NextNodes(window.CurrentRun!), n => Assert.False(after.InView(n.Id)));
    });

    /// <summary>The eight school-only pieces of a school at level 50, one a slot (the data has a school piece in every slot).</summary>
    private static string[] FullSet(string school) =>
        RunGear.Slots.Select(slot => Pack.Gear.First(g => g.SchoolOnly && g.Slot == slot && g.Level == 50 && string.Equals(g.School, school, StringComparison.OrdinalIgnoreCase)).Id).ToArray();

    [Fact]
    public void Equipping_the_eighth_school_piece_records_the_gear_set_at_once_and_earns_its_badge() => Quiet(() =>
    {
        // 0.8.4.2 C8 W3: the set is recorded when it is put on, not only at the next save, so a run lost in the first fight after wearing it still counts.
        var window = Open();
        ToModes(window);
        var set = FullSet("fire");
        var run = Runs.New(11, "fire", 2, Pack) with { GearBag = set };
        foreach (var id in set.Take(7)) run = RunGear.Equip(run, Pack, id).Run;                  // seven of the eight on; the eighth waits in the bag
        Assert.Null(RunGear.FullSchoolSetWorn(run, Pack));
        Assert.True(window.Rogue.Save("Tester", run));
        var file = new PlayerStore(Path.Combine(_root, "here", "players"));
        Assert.Empty(file.Find("Tester")!.GearSetsWorn);
        GoRogue(window);
        Page<RunMapPage>(window);

        Press(window, "Backpack");
        Press(window, $"GearEquip_{set[7]}");
        Assert.Equal("fire.50", RunGear.FullSchoolSetWorn(window.CurrentRun!, Pack));
        Assert.Equal(new[] { "fire.50" }, window.Player!.GearSetsWorn);                           // the window's player knows it ...
        Assert.Equal(new[] { "fire.50" }, file.Find("Tester")!.GearSetsWorn);                     // ... and so does the file
        Assert.Contains("gear.fire.50", Badges.EarnedBy(file.Find("Tester")!).Select(b => b.Id));
        // The run on disk is still the one with seven pieces: nothing saved the run, so this was the equip, not RunStore.Save.
        Assert.True(window.Rogue.TryLoad("Tester", out var onDisk, out _));
        Assert.Null(RunGear.FullSchoolSetWorn(onDisk!, Pack));

        // CONTROL: the file was empty with seven pieces on (above), and no other school's set was recorded.
        Assert.DoesNotContain("gear.ice.50", Badges.EarnedBy(file.Find("Tester")!).Select(b => b.Id));
    });

    [Fact]
    public void Saving_the_run_puts_the_gear_it_found_on_the_players_list_and_the_window_knows_it() => Quiet(() =>
    {
        // 0.8.4.4, task 6.1.
        var window = Open();
        ToModes(window);
        string piece = Pack.Gear.First(g => RunGear.IsReal(g) && !g.SchoolOnly).Id;
        Assert.True(window.Rogue.Save("Tester", RunGear.Take(Runs.New(11, "fire", 1, Pack), piece)));
        Assert.Empty(window.Player!.GearFound);                                                   // CONTROL: the window has not saved anything yet
        GoRogue(window);
        Page<RunMapPage>(window).OpenBackpack(BackpackPopup.Tab.Save);
        Press(window, "BackpackSave");
        Assert.Equal(new[] { piece }, window.Player!.GearFound);
        Assert.Equal(new[] { piece }, new PlayerStore(Path.Combine(_root, "here", "players")).Find("Tester")!.GearFound);
    });
}
