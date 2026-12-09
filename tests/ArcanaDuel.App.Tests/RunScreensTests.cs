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
        // CONTROL: the map has the Backpack, and it opens over it with its four tabs and no way into a duel.
        Press(window, "Backpack");
        Assert.True(map.BackpackOpen);
        var tabs = Sta.Descendants(map).OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).Where(i => i.StartsWith("BackpackTab_")).ToArray();
        Assert.Equal(new[] { "BackpackTab_Gear", "BackpackTab_Deck", "BackpackTab_Settings", "BackpackTab_Save" }, tabs);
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
        session.HoldPicks = false;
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

        var chest = new RunEventPage(run, EventNode(EventKind.Treasure), Pack);
        Sta.Layout(chest, 1280, 720);
        StepResult? closed = null;
        chest.Finished += s => closed = s;
        Button(chest, "ChestOpen").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Layout(chest, 1280, 720);
        Assert.Contains(Sta.Descendants(chest).OfType<TextBlock>(), t => t.Text.Contains("gear comes with a later update"));
        Assert.Null(closed);
        Button(chest, "EventContinue").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Contains(40, closed!.Run.Done);
        Assert.False(closed.OffersReward);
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
        Assert.Contains(Sta.Descendants(popup).OfType<TextBlock>(), t => t.Text.Contains("Gear comes with a later update"));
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
}
