using System.Reflection;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[U38] The Gl2D twin of the WPF <c>EquipNewGearScreenTests</c>: the "Equip new gear" setting (backpack Settings tab, saved with the other settings, ON by default) and the "Equip" tick box of the
/// gear pages (chest, dungeon prize, bazaar). The tick STARTS as the setting says; ticking or unticking it changes only that page's pieces, never the setting; taking or buying a piece with the tick on
/// wears it (<see cref="RunGear.Gain"/>), with it off the piece goes to the bag. The rule is in Play's <c>EquipNewGearTests</c>; these prove the screens ask it with the tick's answer. The wizard is a level 12
/// fire wizard on floor 1 (nothing worn). Where the tick stands on the board was never checked by a picture here. Runs serial with the rest of the suite.</summary>
[Collection("GlSounds")]
public sealed class EquipNewGearGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-u38-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static MapNode Node(EventKind kind) => new(40, 5, 2, kind, 12, Array.Empty<int>());

    private static RogueRun Wizard(int gold = 0) => Runs.New(3, "fire", 1) with { Level = 12, Gold = gold };

    private static UiHost Mount(Element page)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host);
        return host;
    }

    private static void Frame(UiHost host) => Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); });

    private static void Click(UiHost host, Element e)
    {
        host.Layout(W, H);
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static List<T> All<T>(Element e) where T : Element
    {
        var found = new List<T>();
        void Walk(Element x)
        {
            if (x is T t) found.Add(t);
            foreach (var c in x.VisualChildren) Walk(c);
        }
        Walk(e);
        return found;
    }

    /// <summary>The tick of a page: a box in the old look, an On and an Off board in the new one.</summary>
    private static bool Ticked(RunEventPage page) => Seen.New ? page.Button("EquipGear")!.On() : page.EquipBox!.IsOn;

    private static void Tick(RunEventPage page, UiHost host, bool on)
    {
        if (!Seen.New) page.EquipBox!.IsOn = on;
        else page.Button(on ? "EquipGear" : "EquipGearOff")!.Tap();
        Frame(host);
    }

    /// <summary>An opened chest page on a host. <paramref name="taken"/> gives the step once a piece is taken.</summary>
    private static (RunEventPage Page, UiHost Host) OpenChest(bool setting, out Func<StepResult?> taken, bool? tick = null)
    {
        var page = new RunEventPage(Wizard(), Node(EventKind.Treasure), Pack) { EquipNewGear = setting };
        var host = Mount(page);
        StepResult? step = null;
        page.Finished += s => step = s;
        Click(host, page.Button("ChestOpen")!);
        Frame(host);
        if (tick is { } on) Tick(page, host, on);
        taken = () => step;
        return (page, host);
    }

    private static (RunEventPage Page, UiHost Host) ClearedDungeon(bool setting)
    {
        var run = Wizard();
        var page = new RunEventPage(run, Node(EventKind.Dungeon), Pack) { EquipNewGear = setting };
        var host = Mount(page);
        page.FightWanted += (_, _) => { };
        for (int fight = 0; fight < 3; fight++)
        {
            Frame(host);
            Click(host, page.Button("EventFight")!);
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        Frame(host);
        return (page, host);
    }

    // ---- the setting in the backpack ----

    [Fact]
    public void TheBackpackSettingsTab_HasEquipNewGear_OnByDefault_AndAChoiceIsReportedAndShown()
    {
        var popup = new BackpackPopup(Wizard(), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack);
        var host = Mount(popup);
        Assert.True(popup.EquipNewGear);                                                            // ON by default (the constructor's default too)
        Assert.True(popup.EquipGearButton(true).On());
        Assert.False(popup.EquipGearButton(false).On());
        Assert.Contains(Seen.New ? "Put on new gear" : "Equip new gear", Seen.Words(popup));

        var chosen = new List<bool>();
        popup.EquipGearChosen += chosen.Add;
        popup.EquipGearButton(false).Tap();
        Assert.Equal(new[] { false }, chosen);
        Frame(host);
        Assert.False(popup.EquipNewGear);
        Assert.True(popup.EquipGearButton(false).On());                                               // the tab is drawn again with Off picked
        Assert.False(popup.EquipGearButton(true).On());

        var offAtStart = new BackpackPopup(Wizard(), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack, equipNewGear: false);      // CONTROL: opened with the setting off, it starts Off
        Mount(offAtStart);
        Assert.False(offAtStart.EquipNewGear);
        Assert.True(offAtStart.EquipGearButton(false).On());
    }

    // ---- the chest ----

    [Fact]
    public void Chest_TheEquipTick_StartsAsTheSettingSays_AndTakingThePieceWearsItWhenTicked()
    {
        var (page, host) = OpenChest(setting: true, out var taken);
        Assert.True(Ticked(page));                                                           // starts as the setting says
        var piece = page.Chest!.GearPicks[0];
        Click(host, page.Button("ChestGear_0")!);
        var step = taken()!;
        Assert.Equal(new[] { piece }, step.Run.GearWorn);                                           // ticked + empty slot: worn at once
        Assert.Empty(step.Run.GearBag);
        Assert.Equal(Pack.GearById(piece).MaxHealth, step.Run.GearHealth);                          // through the equip path: the piece's health is in
        Assert.True(page.EquipNewGear);                                                             // the tick never touches the setting

        // CONTROL: the setting off starts the tick unticked, and a take puts the piece in the bag.
        var (off, offHost) = OpenChest(setting: false, out var takenOff);
        Assert.False(Ticked(off));
        Click(offHost, off.Button("ChestGear_0")!);
        Assert.Empty(takenOff()!.Run.GearWorn);
        Assert.Equal(new[] { off.Chest!.GearPicks[0] }, takenOff()!.Run.GearBag);
    }

    [Fact]
    public void Chest_UntickingTheBox_OnlyForThisPage_SendsThePieceToTheBag_AndTickingItWearsEvenWhenTheSettingIsOff()
    {
        var (page, host) = OpenChest(setting: true, out var taken, tick: false);
        var piece = page.Chest!.GearPicks[1];
        Click(host, page.Button("ChestGear_1")!);
        Assert.Empty(taken()!.Run.GearWorn);                                                        // unticked: bag
        Assert.Equal(new[] { piece }, taken()!.Run.GearBag);
        Assert.True(page.EquipNewGear);                                                             // and the setting stayed ON

        var (ticked, tickedHost) = OpenChest(setting: false, out var takenTicked, tick: true);      // the other way round: setting off, box ticked for this page
        var piece2 = ticked.Chest!.GearPicks[1];
        Click(tickedHost, ticked.Button("ChestGear_1")!);
        Assert.Equal(new[] { piece2 }, takenTicked()!.Run.GearWorn);
        Assert.False(ticked.EquipNewGear);
    }

    // ---- the dungeon prize ----

    [Fact]
    public void Dungeon_TheEquipTick_DecidesWornOrBagForTheTwoPieces_AndStartsAsTheSettingSays()
    {
        foreach (bool ticked in new[] { true, false })
        {
            var (page, host) = ClearedDungeon(setting: true);
            Assert.True(Ticked(page));
            Tick(page, host, ticked);
            StepResult? step = null;
            page.Finished += s => step = s;
            var picks = page.Prize!.GearPicks;
            for (int k = 0; k < picks.Count; k++) { Click(host, page.Button($"DungeonGear_{k}_{picks[k][0]}")!); Frame(host); }
            Click(host, page.Button($"DungeonPack_{page.Prize.Packs[0].Kind}")!);
            Frame(host);
            Assert.Equal(ticked, Ticked(page));                                              // the page redraws with the tick as it was left
            Click(host, page.Button("EventTakePrize")!);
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
        Assert.False(Ticked(ClearedDungeon(setting: false).Page));                          // CONTROL: the setting off starts it unticked
    }

    // ---- the bazaar ----

    [Fact]
    public void Bazaar_TheEquipTick_WearsABoughtPieceWhenTicked_AndKeepsTheBagWhenNot()
    {
        var page = new RunEventPage(Wizard(1000), Node(EventKind.Bazaar), Pack) { EquipNewGear = true };
        var host = Mount(page);
        Assert.True(Ticked(page));
        string id = page.Stock.Gear.First(g => RunGear.CanWear(page.Run, Pack.GearById(g)));
        page.BuyGear(id);
        Assert.Equal(new[] { id }, page.Run.GearWorn);                                              // ticked: worn at once
        Assert.Empty(page.Run.GearBag);
        Assert.Equal($"You bought {Pack.GearById(id).Name} and put it on.", page.Note);
        Frame(host);
        Assert.True(Ticked(page));                                                           // the page was redrawn: the tick is still as it was

        Tick(page, host, false);                                                                // unticked for the next purchase only
        string other = page.Stock.Gear.First(g => RunGear.CanWear(page.Run, Pack.GearById(g)));
        page.BuyGear(other);
        Assert.Equal(new[] { id }, page.Run.GearWorn);                                              // unticked: the second piece did not move the first
        Assert.Equal(new[] { other }, page.Run.GearBag);
        Assert.Equal($"You bought {Pack.GearById(other).Name}.", page.Note);
        Frame(host);
        Assert.False(Ticked(page));
        Assert.True(page.EquipNewGear);

        // CONTROL: the setting off starts the bazaar unticked, and a buy goes to the bag.
        var off = new RunEventPage(Wizard(1000), Node(EventKind.Bazaar), Pack) { EquipNewGear = false };
        Mount(off);
        Assert.False(Ticked(off));
        string third = off.Stock.Gear.First(g => RunGear.CanWear(off.Run, Pack.GearById(g)));
        off.BuyGear(third);
        Assert.Empty(off.Run.GearWorn);
        Assert.Equal(new[] { third }, off.Run.GearBag);
    }

    // ---- the router ----

    private AppRouter Router(string computer, bool? equip, bool freshSettings = true)
    {
        string at = Path.Combine(_root, computer);
        if (freshSettings)
            new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name, EquipNewGear = equip ?? true }.Save(at);
        var router = new AppRouter(at, title: true) { DuelClock = () => new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc), HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = All<ActionButton>(router.Root).FirstOrDefault(x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        Assert.True(b.IsEnabled, $"{text}: {b.ToolTip}");
        Click(router.Host, b);
    }

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        router.Host.Layout(W, H);
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private static void ToRoguelike(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
    }

    private static RunMapPage ToMap(AppRouter router)
    {
        ToRoguelike(router);
        Expect<RunStartPage>(router, AppRouter.Route.RunStart).ChooseSchool("storm");
        ClickButton(router, "Start the run");
        Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        ClickButton(router, "Collection only");
        ClickButton(router, "Take them all");
        return Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    private static void Enter(AppRouter router, EventKind kind) =>
        router.GetType().GetMethod("EnterNode", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(router, new object[] { new MapNode(40, 1, 2, kind, 5, Array.Empty<int>()) });

    [Fact]
    public void TheChoice_IsSavedWithTheSettings_TheNextRouterStartsWithIt_AndANodeEnteredStartsItsGearTickFromIt()
    {
        var router = Router("here", equip: null);
        var map = ToMap(router);
        string at = Path.Combine(_root, "here");
        Assert.True(Settings.Load(at).EquipNewGear);                                                // CONTROL: on before the tap
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        router.Host.Layout(W, H);
        map.Popup!.EquipGearButton(false).Tap();
        Assert.False(Settings.Load(at).EquipNewGear);                                               // saved with the other settings at once
        Assert.True(Settings.Load(at).AddWonCardsToDeck);                                           // and the neighbouring switch was not touched

        Enter(router, EventKind.Bazaar);                                                            // a level 1 chest holds no gear, so the bazaar shows the tick
        var shop = Assert.IsType<RunEventPage>(router.Current);
        shop.ChooseBazaarTab("Gear");
        router.Host.Layout(W, H);
        Assert.False(shop.EquipNewGear);
        Assert.False(Ticked(shop));

        var again = Router("here", equip: true, freshSettings: false);                              // a new router on the same folder reads it back (the argument is ignored)
        ToRoguelike(again);
        var map2 = Expect<RunMapPage>(again, AppRouter.Route.RunMap);
        map2.OpenBackpack(BackpackPopup.Tab.Settings);
        again.Host.Layout(W, H);
        Assert.False(map2.Popup!.EquipNewGear);
    }

    [Fact]
    public void WithTheSettingOn_ANodeEnteredStartsItsGearTickTicked()
    {
        var router = Router("on", equip: true);
        ToMap(router);
        Enter(router, EventKind.Bazaar);
        var shop = Assert.IsType<RunEventPage>(router.Current);
        shop.ChooseBazaarTab("Gear");
        router.Host.Layout(W, H);
        Assert.True(shop.EquipNewGear);
        Assert.True(Ticked(shop));
    }
}
