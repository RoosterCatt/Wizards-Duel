using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[U38] The "Equip new gear" setting and the "Equip" tick box of the gear pages (chest, dungeon prize, bazaar), WPF game. The Backpack's Settings tab has On and Off for it and saves it with the
/// other settings (<see cref="Settings.EquipNewGear"/>, ON by default). Each gear page's tick STARTS as the setting says; ticking or unticking it changes only that page's pieces, never the setting; taking
/// or buying a piece with the tick on wears it (<see cref="RunGear.Gain"/>: slot empty, or the same level or higher; level and school still apply), with it off the piece goes to the bag as before.
/// The wearing rule itself is in <c>EquipNewGearTests</c> (Play); these tests prove the screens ask it with the tick's answer. The wizard is a level 12 fire wizard on floor 1: nothing worn, so every
/// piece a level-12 page offers is wearable into an empty slot.</summary>
public sealed class EquipNewGearScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static MapNode Node(EventKind kind) => new(40, 5, 2, kind, 12, Array.Empty<int>());

    private static Run Wizard(int gold = 0) => Runs.New(3, "fire", 1) with { Level = 12, Gold = gold };

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static CheckBox Tick(FrameworkElement page) => Sta.Descendants(page).OfType<CheckBox>().Single(b => AutomationProperties.GetAutomationId(b) == "EquipGear");

    private static StartScreen.PickButton Pick(FrameworkElement page, string id) =>
        Sta.Descendants(page).OfType<StartScreen.PickButton>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Tap(FrameworkElement page, string id) =>
        Pick(page, id).RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent });

    private static void Click(FrameworkElement page, string id) => Btn(page, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>A chest page, opened. <paramref name="taken"/> gives the step once a piece is taken.</summary>
    private static RunEventPage OpenChest(bool setting, out Func<StepResult?> taken, bool? tick = null)
    {
        var page = new RunEventPage(Wizard(), Node(EventKind.Treasure), Pack) { EquipNewGear = setting };
        Sta.Layout(page, 1280, 720);
        StepResult? step = null;
        page.Finished += s => step = s;
        Click(page, "ChestOpen");
        Sta.Layout(page, 1280, 720);
        if (tick is { } on) Tick(page).IsChecked = on;
        taken = () => step;
        return page;
    }

    private static RunEventPage ClearedDungeon(bool setting)
    {
        var run = Wizard();
        var page = new RunEventPage(run, Node(EventKind.Dungeon), Pack) { EquipNewGear = setting };
        page.FightWanted += (_, _) => { };
        for (int fight = 0; fight < 3; fight++)
        {
            Sta.Layout(page, 1280, 720);
            Click(page, "EventFight");
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        Sta.Layout(page, 1280, 720);
        return page;
    }

    // ---- the setting in the backpack ----

    [Fact]
    public void TheBackpackSettingsTab_HasEquipNewGear_OnByDefault_AndAChoiceIsReportedAndShown() => Quiet(() =>
    {
        var popup = new BackpackPopup(Wizard(), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack);
        Sta.Layout(popup, 1280, 720);
        Assert.True(popup.EquipNewGear);                                                            // ON by default (the constructor's default too)
        Assert.True(Pick(popup, "BackpackEquipGear_On").On);
        Assert.False(Pick(popup, "BackpackEquipGear_Off").On);
        Assert.Contains(Sta.Descendants(popup).OfType<TextBlock>(), t => t.Text == "Equip new gear");

        var chosen = new List<bool>();
        popup.EquipGearChosen += chosen.Add;
        Tap(popup, "BackpackEquipGear_Off");
        Sta.Layout(popup, 1280, 720);
        Assert.Equal(new[] { false }, chosen);
        Assert.False(popup.EquipNewGear);                                                           // the popup shows Off now
        Assert.True(Pick(popup, "BackpackEquipGear_Off").On);

        var offAtStart = new BackpackPopup(Wizard(), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack, equipNewGear: false);      // CONTROL: opened with the setting off, it starts Off
        Sta.Layout(offAtStart, 1280, 720);
        Assert.False(offAtStart.EquipNewGear);
        Assert.True(Pick(offAtStart, "BackpackEquipGear_Off").On);
    });

    // ---- the chest ----

    [Fact]
    public void Chest_TheEquipTick_StartsAsTheSettingSays_AndTakingThePieceWearsItWhenTicked() => Quiet(() =>
    {
        var page = OpenChest(setting: true, out var taken);
        Assert.True(Tick(page).IsChecked);                                                          // starts as the setting says
        var piece = page.Chest!.GearPicks[0];
        Click(page, "ChestGear_0");
        var step = taken()!;
        Assert.Equal(new[] { piece }, step.Run.GearWorn);                                           // ticked + empty slot: worn at once
        Assert.Empty(step.Run.GearBag);
        Assert.Equal(Pack.GearById(piece).MaxHealth, step.Run.GearHealth);                          // through the equip path: the piece's health is in
        Assert.True(page.EquipNewGear);                                                             // the tick never touches the setting

        // CONTROL: the setting off starts the tick unticked, and a take puts the piece in the bag.
        var off = OpenChest(setting: false, out var takenOff);
        Assert.False(Tick(off).IsChecked);
        Click(off, "ChestGear_0");
        Assert.Empty(takenOff()!.Run.GearWorn);
        Assert.Equal(new[] { off.Chest!.GearPicks[0] }, takenOff()!.Run.GearBag);
    });

    [Fact]
    public void Chest_UntickingTheBox_OnlyForThisPage_SendsThePieceToTheBag_AndTickingItWearsEvenWhenTheSettingIsOff() => Quiet(() =>
    {
        var page = OpenChest(setting: true, out var taken, tick: false);
        var piece = page.Chest!.GearPicks[1];
        Click(page, "ChestGear_1");
        Assert.Empty(taken()!.Run.GearWorn);                                                        // unticked: bag
        Assert.Equal(new[] { piece }, taken()!.Run.GearBag);
        Assert.True(page.EquipNewGear);                                                             // and the setting stayed ON

        var ticked = OpenChest(setting: false, out var takenTicked, tick: true);                    // the other way round: setting off, box ticked for this page
        var piece2 = ticked.Chest!.GearPicks[1];
        Click(ticked, "ChestGear_1");
        Assert.Equal(new[] { piece2 }, takenTicked()!.Run.GearWorn);
        Assert.False(ticked.EquipNewGear);
    });

    // ---- the dungeon prize ----

    [Fact]
    public void Dungeon_TheEquipTick_DecidesWornOrBagForTheTwoPieces_AndStartsAsTheSettingSays() => Quiet(() =>
    {
        foreach (bool ticked in new[] { true, false })
        {
            var page = ClearedDungeon(setting: true);
            Assert.True(Tick(page).IsChecked);
            Tick(page).IsChecked = ticked;
            StepResult? step = null;
            page.Finished += s => step = s;
            var picks = page.Prize!.GearPicks;
            for (int k = 0; k < picks.Count; k++) { Click(page, $"DungeonGear_{k}_{picks[k][0]}"); Sta.Layout(page, 1280, 720); }
            Click(page, $"DungeonPack_{page.Prize.Packs[0].Kind}");
            Sta.Layout(page, 1280, 720);
            Assert.True(Tick(page).IsChecked == ticked);                                            // the page redraws with the tick as it was left
            Click(page, "EventTakePrize");
            var taken = picks.Select(l => l[0]).ToArray();
            if (ticked)
            {
                Assert.NotEmpty(step!.Run.GearWorn);                                                // nothing was worn, so the first piece at least is put on
                Assert.Equal(taken.Order(), step.Run.GearWorn.Concat(step.Run.GearBag).Order());    // every piece is somewhere: worn or in the bag
                Assert.Equal(step.Run.GearWorn.Count, step.Run.GearWorn.Select(id => Pack.GearById(id).Slot).Distinct().Count());      // one a slot
            }
            else
            {
                Assert.Empty(step!.Run.GearWorn);                                                   // CONTROL: unticked, the same prize is all bag
                Assert.Equal(taken, step.Run.GearBag);
            }
            Assert.True(page.EquipNewGear);
        }
        Assert.False(Tick(ClearedDungeon(setting: false)).IsChecked);                              // CONTROL: the setting off starts it unticked
    });

    // ---- the bazaar ----

    [Fact]
    public void Bazaar_TheEquipTick_WearsABoughtPieceWhenTicked_AndKeepsTheBagWhenNot() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(1000), Node(EventKind.Bazaar), Pack) { EquipNewGear = true };
        Sta.Layout(page, 1280, 720);
        Assert.True(Tick(page).IsChecked);
        string id = page.Stock.Gear.First(g => RunGear.CanWear(page.Run, Pack.GearById(g)));
        page.BuyGear(id);
        Assert.Equal(new[] { id }, page.Run.GearWorn);                                              // ticked: worn at once
        Assert.Empty(page.Run.GearBag);
        Assert.Equal($"You bought {Pack.GearById(id).Name} and put it on.", page.Note);
        Sta.Layout(page, 1280, 720);
        Assert.True(Tick(page).IsChecked);                                                          // the page was redrawn: the tick is still as it was

        Tick(page).IsChecked = false;                                                               // unticked for the next purchase only
        string other = page.Stock.Gear.First(g => RunGear.CanWear(page.Run, Pack.GearById(g)));
        page.BuyGear(other);
        Assert.Equal(new[] { id }, page.Run.GearWorn);                                              // unticked: the second piece did not move the first
        Assert.Equal(new[] { other }, page.Run.GearBag);
        Assert.Equal($"You bought {Pack.GearById(other).Name}.", page.Note);
        Sta.Layout(page, 1280, 720);
        Assert.False(Tick(page).IsChecked);
        Assert.True(page.EquipNewGear);

        // CONTROL: the setting off starts the bazaar unticked, and a buy goes to the bag.
        var off = new RunEventPage(Wizard(1000), Node(EventKind.Bazaar), Pack) { EquipNewGear = false };
        Sta.Layout(off, 1280, 720);
        Assert.False(Tick(off).IsChecked);
        string third = off.Stock.Gear.First(g => RunGear.CanWear(off.Run, Pack.GearById(g)));
        off.BuyGear(third);
        Assert.Empty(off.Run.GearWorn);
        Assert.Equal(new[] { third }, off.Run.GearBag);
    });
}

/// <summary>[U38] The window: the Settings tab's choice is saved with the other settings (and read back by the next window), and a node entered gives its gear page the saved setting as the tick's start.
/// Each window has a folder of its own under the temp folder, so these run from Bash.</summary>
public sealed class EquipNewGearWindowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-u38-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); } finally { Sketch.Answer = null; }
    });

    private MainWindow Open(bool? equip)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        if (!File.Exists(Path.Combine(_root, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant, EquipNewGear = equip ?? true }.Save(_root);
        return new MainWindow(_root, title: false) { HostPort = 0, NewRunSeed = () => 11 };
    }

    private static T Page<T>(MainWindow window) where T : FrameworkElement
    {
        var page = Assert.IsType<T>(window.Content);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static void Press(MainWindow window, string id)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        var b = Sta.Descendants(page).OfType<ButtonBase>().Single(x => AutomationProperties.GetAutomationId(x) == id);
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static RunMapPage ToMap(MainWindow window)
    {
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
        Press(window, "SignIn");
        Press(window, "Menu");
        Press(window, "TitlePlay");
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Press(window, "ModesGo");
        Page<RunStartPage>(window).ChooseSchool("storm");
        Press(window, "RunStart");
        Page<RewardPickPage>(window).ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");
        return Page<RunMapPage>(window);
    }

    private static void Enter(MainWindow window, EventKind kind) =>
        window.GetType().GetMethod("EnterNode", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { new MapNode(40, 1, 2, kind, 5, Array.Empty<int>()) });

    [Fact]
    public void TheChoice_IsSavedWithTheSettings_TheNextWindowStartsWithIt_AndANodeEnteredStartsItsGearTickFromIt() => Quiet(() =>
    {
        var window = Open(equip: null);
        var map = ToMap(window);
        Assert.True(Settings.Load(_root).EquipNewGear);                                             // CONTROL: on before the tap
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        Sta.Layout(map, 1280, 720);
        var off = Sta.Descendants(map).OfType<StartScreen.PickButton>().Single(b => AutomationProperties.GetAutomationId(b) == "BackpackEquipGear_Off");
        off.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent });
        Assert.False(Settings.Load(_root).EquipNewGear);                                            // saved with the other settings at once
        Assert.True(Settings.Load(_root).AddWonCardsToDeck);                                        // and the neighbouring switch was not touched

        Enter(window, EventKind.Bazaar);                                                            // the gear page the window builds now starts unticked (a level 1 chest holds no gear, so the bazaar shows the tick)
        Page<RunEventPage>(window).ChooseBazaarTab("Gear");
        var shop = Page<RunEventPage>(window);
        Assert.False(shop.EquipNewGear);
        Assert.False(Sta.Descendants(shop).OfType<CheckBox>().Single(b => AutomationProperties.GetAutomationId(b) == "EquipGear").IsChecked);

        var again = Open(equip: true);                                                              // a new window reads the file (the argument is ignored: the file is there)
        if (again.Content is SignInPage)
        {
            Sta.Descendants(Page<SignInPage>(again)).OfType<TextBox>().Single().Text = "Tester";
            Press(again, "SignIn");
        }
        Press(again, "Menu");
        Press(again, "TitlePlay");
        Page<ModesPage>(again).Select(GameModes.Roguelike);
        Press(again, "ModesGo");
        var map2 = Page<RunMapPage>(again);
        map2.OpenBackpack(BackpackPopup.Tab.Settings);
        Sta.Layout(map2, 1280, 720);
        Assert.False(map2.Popup!.EquipNewGear);
    });

    [Fact]
    public void WithTheSettingOn_ANodeEnteredStartsItsGearTickTicked() => Quiet(() =>
    {
        var window = Open(equip: true);
        ToMap(window);
        Enter(window, EventKind.Bazaar);
        Page<RunEventPage>(window).ChooseBazaarTab("Gear");
        var shop = Page<RunEventPage>(window);
        Assert.True(shop.EquipNewGear);
        Assert.True(Sta.Descendants(shop).OfType<CheckBox>().Single(b => AutomationProperties.GetAutomationId(b) == "EquipGear").IsChecked);
    });
}
