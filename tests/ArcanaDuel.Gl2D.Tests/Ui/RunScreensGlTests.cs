using System.Diagnostics;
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

/// <summary>
/// The screens of a roguelike run (0.8.4.2, C5) in the OpenGL toolkit, the Gl2D twin of the WPF <c>RunScreensTests</c>: start, map, events, rewards, backpack, run over. The router tests
/// play the real <see cref="AppRouter"/> through its own boards (clicks, taps, the frame tick); the page tests mount one page. Every router has a folder of its own under the temp
/// folder, so a save never touches the real game's. No test opens a real window: <see cref="Quiet"/> sets <see cref="Sketch.Answer"/> on the thread of the test, so a question
/// (Flee, Delete) is answered at once and no parchment is raised (a person would have to answer it); the toolkit has no blocking box. Each test has a CONTROL line.
/// </summary>
[Collection("GlSounds")]
public sealed class RunScreensGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-run-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- the harness

    /// <summary>Runs a body with every question answered yes by <see cref="Sketch.Answer"/>, set on THIS thread (it is thread-static): the question is never raised, so nothing waits for a
    /// person. Reset when the body ends.</summary>
    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    /// <summary>A router with Tester signed in, on the title, the speed Instant, and every run's seed 11.</summary>
    private AppRouter Router(string computer = "here")
    {
        string at = Path.Combine(_root, computer);
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name }.Save(at);
        var router = new AppRouter(at, title: true) { DuelClock = () => _now, HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static T? Find<T>(Element e, Func<T, bool>? where = null) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Find(c, where) is { } hit) return hit;
        return null;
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

    private static string Words(Element e) => string.Join("|", All<TextBlock>(e).Select(t => t.Text));

    private static void ClickElement(AppRouter router, Element e)
    {
        router.Host.Layout(W, H);
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = Find<ActionButton>(router.Root, x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        Assert.True(b.IsEnabled, $"{text}: {b.ToolTip}");
        ClickElement(router, b);
    }

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        router.Host.Layout(W, H);
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private void Frame(AppRouter router, double seconds = 0.05)
    {
        _now = _now.AddMilliseconds(seconds * 1000);
        router.Tick(seconds);
        router.Host.Layout(W, H);
    }

    private bool Pump(AppRouter router, Func<bool> until, double wallSeconds = 15)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > wallSeconds) return false;
            Frame(router);
            Thread.Sleep(2);
        }
        return true;
    }

    /// <summary>Title, Play: the modes page of the signed-in player.</summary>
    private static ModesPage ToModes(AppRouter router)
    {
        ClickButton(router, "Play");
        return Expect<ModesPage>(router, AppRouter.Route.Modes);
    }

    /// <summary>On the modes page, Roguelike, Go.</summary>
    private static void GoRogue(AppRouter router)
    {
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();       // a tap: a board gets its colours when drawn, and these tests only lay out
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
    }

    /// <summary>Signed in, a new run of <paramref name="school"/> on floor 1, on its map.</summary>
    private static RunMapPage NewRun(AppRouter router, string school = "ice")
    {
        ToModes(router);
        GoRogue(router);
        var start = Expect<RunStartPage>(router, AppRouter.Route.RunStart);
        start.ChooseSchool(school);
        ClickButton(router, "Start the run");
        return Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    private static void EnterNode(RunMapPage map, MapNode node) => map.Nodes.Single(n => n.Node.Id == node.Id).Element.Tap();

    /// <summary>On the duel screen of a run: waits until the Flee board answers, then clicks it (the question is answered yes by <see cref="Quiet"/>), and waits for the map.</summary>
    private void FleeFight(AppRouter router)
    {
        var duel = Expect<DuelScreen>(router, AppRouter.Route.Duel);
        Assert.True(Pump(router, () => duel.InputShown), "the fight is ready for a choice");
        ClickElement(router, duel.FleeButton);
        Assert.True(Pump(router, () => router.CurrentRoute == AppRouter.Route.RunMap), "after the flee the map is shown");
    }

    private static MapNode First(RogueRun run) => Runs.NextNodes(run)[0];

    // ---- one page on its own ----

    private static UiHost Mount(Element page, int w = W, int h = H)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static void Click(UiHost host, Element e)
    {
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    // ---------------------------------------------------------------- the six named tests

    [Fact]
    public void Run_StartToFirstDuel() => Quiet(() =>
    {
        var router = Router();
        var modes = ToModes(router);
        // CONTROL: with no saved run the Go says "Go", and the Roguelike can be started alone.
        modes.Select(GameModes.Roguelike);
        router.Host.Layout(W, H);
        Assert.True(modes.IsAvailable(GameModes.Roguelike));
        Assert.Equal("Go", modes.GoButton.Text);
        Assert.False(router.Rogue.Exists("Tester"));
        GoRogue(router);

        var start = Expect<RunStartPage>(router, AppRouter.Route.RunStart);
        Assert.Equal(new[] { 1 }, start.Floors);                       // a new player may start on floor 1 only
        start.ChooseFloor(3);
        Assert.Equal(1, start.Floor);                                  // a floor that is not offered does nothing
        start.ChooseSchool("ice");
        ClickButton(router, "Start the run");

        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        var run = router.CurrentRun!;
        Assert.Equal(("ice", 1, 1, 500, 0), (run.School, run.Arc, run.Level, run.Health, run.Gold));      // ice, floor 1, level 1, 500 health (level chart)
        Assert.True(router.Rogue.Exists("Tester"));                    // saved at the start
        Assert.All(map.Nodes.Where(n => n.Clickable), n => Assert.Equal(1, n.Node.Row));

        EnterNode(map, First(run));
        var duel = Expect<DuelScreen>(router, AppRouter.Route.Duel);
        var player = router.Session!.View.Player;
        Assert.Equal(("ice", 1, 500), (player.SchoolId, player.Level, player.Health));
        Assert.Equal(1, router.Session.View.Wizards.Count(w => w.Seat.Team == 1));      // below level 10: one enemy
        Assert.NotNull(duel);
    });

    [Fact]
    public void Map_OnlyNextNodesClickable() => Quiet(() =>
    {
        var router = Router();
        var map = NewRun(router);
        var run = router.CurrentRun!;
        var next = Runs.NextNodes(run).Select(n => n.Id).ToHashSet();
        Assert.Equal(next, map.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).ToHashSet());
        Assert.Equal(4, next.Count);                                   // the first row: four open places
        Assert.True(map.Nodes.Count > next.Count);                     // and many that are not

        // A node that is not next does nothing when it is clicked (a tap on it, and a mouse click on the very place it is drawn): the map stays, no fight starts.
        var far = map.Nodes.First(n => !n.Clickable && n.Node.Row == 2);
        far.Element.Tap();
        map.Nodes.First(n => !n.Clickable && n.Node.Kind == EventKind.Boss).Element.Tap();
        Assert.Same(map, router.Current);
        Assert.Null(router.Session);
        map.Enter(far.Node.Id);
        Assert.Same(map, router.Current);

        // CONTROL: a node that IS next starts its fight, by a real mouse click at the place it is drawn (the scaled map is hit through its box).
        var open = map.Nodes.First(n => n.Clickable);
        ClickElement(router, open.Element);
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        Assert.NotNull(router.Session);
    });

    [Fact]
    public void Map_AfterAStep_OnlyWhatTheNodeLeadsTo() => Quiet(() =>
    {
        var router = Router();
        var map = NewRun(router);
        var node = First(router.CurrentRun!);
        // CONTROL: before the step the open places are the first row.
        Assert.All(map.Nodes.Where(n => n.Clickable), n => Assert.Equal(1, n.Node.Row));
        EnterNode(map, node);
        FleeFight(router);
        var after = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.Equal(node.Next.OrderBy(i => i), after.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).OrderBy(i => i));
        Assert.DoesNotContain(after.Nodes, n => n.Clickable && n.Node.Row == 1);       // a first row place is behind now
    });

    [Fact]
    public void Backpack_NotInDuel() => Quiet(() =>
    {
        var router = Router();
        var map = NewRun(router);
        // CONTROL: the map has the Backpack, and it opens over it with its four tabs.
        ClickButton(router, "Backpack");
        Assert.True(map.BackpackOpen);
        Assert.Equal(new[] { "Gear", "Deck", "Settings", "Save" }, map.Popup!.Tabs.Select(t => t.Pick.Text));
        Assert.NotNull(Find<BackpackPopup>(router.Root));
        ClickButton(router, "Close");
        Assert.False(map.BackpackOpen);
        Assert.Null(Find<BackpackPopup>(router.Root));

        EnterNode(map, First(router.CurrentRun!));
        var duel = Expect<DuelScreen>(router, AppRouter.Route.Duel);
        router.Host.Layout(W, H);
        Assert.Null(Find<BackpackPopup>(duel));
        Assert.Null(Find<ActionButton>(duel, b => b.Text == "Backpack"));
        Assert.Null(Find<ActionButton>(router.Root, b => b.Text == "Backpack"));
    });

    [Fact]
    public void SaveAndQuit_ThenContinue_SameMapPlace() => Quiet(() =>
    {
        var router = Router();
        var map = NewRun(router, "fire");
        var node = First(router.CurrentRun!);
        EnterNode(map, node);
        FleeFight(router);                                              // a step done: the run is on a node, saved
        var before = router.CurrentRun!;
        Assert.Equal(node.Id, before.At);

        ClickButton(router, "Backpack");
        var popup = Expect<RunMapPage>(router, AppRouter.Route.RunMap).Popup!;
        popup.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Save).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, "Save and quit");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);   // left to the modes page
        Assert.Null(router.CurrentRun);
        Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal((before.At, before.Health, before.Seed), (saved!.At, saved.Health, saved.Seed));

        // Continue: the Roguelike's Go says so, and it brings back the same map place.
        modes.Select(GameModes.Roguelike);
        router.Host.Layout(W, H);
        Assert.Equal("Continue run", modes.GoButton.Text);
        GoRogue(router);
        var back = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        var run = router.CurrentRun!;
        Assert.Equal((before.At, before.Seed, before.School, before.Arc), (run.At, run.Seed, run.School, run.Arc));
        Assert.Equal(before.Done, run.Done);
        Assert.Equal(node.Next.OrderBy(i => i), back.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).OrderBy(i => i));
        // CONTROL: a fresh start would have been on the first row; this one is not.
        Assert.DoesNotContain(back.Nodes, n => n.Clickable && n.Node.Row == 1);
    });

    [Fact]
    public void Flee_BackToMapWithHealth() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        // A wounded wizard: 200 of 415 health, saved as a run, then continued.
        var wounded = Runs.New(11, "fire", 1) with { Health = 200 };
        Assert.True(router.Rogue.Save("Tester", wounded));
        GoRogue(router);
        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        EnterNode(map, First(wounded));
        Assert.Equal(200, router.Session!.View.Player.Health);          // the fight begins wounded
        FleeFight(router);

        var run = router.CurrentRun!;
        Assert.Equal(200, run.Health);                                  // a flee is no free heal
        Assert.NotEqual(415, run.Health);
        Assert.Equal((0L, 0, 1), (run.Xp, run.Gold, run.Level));        // no XP, no gold
        Assert.Contains(First(wounded).Id, run.Done);                    // the place is finished
        Assert.True(router.Rogue.Exists("Tester"));
        Assert.Equal(AppRouter.Route.RunMap, router.CurrentRoute);
    });

    [Fact]
    public void RunOver_OnLoss() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var dying = Runs.New(11, "fire", 1) with { Health = 1 };       // one hit ends it
        Assert.True(router.Rogue.Save("Tester", dying));
        Assert.True(router.Rogue.Exists("Tester"));                     // CONTROL: the save is there before the fight
        GoRogue(router);
        EnterNode(Expect<RunMapPage>(router, AppRouter.Route.RunMap), First(dying));
        var session = router.Session!;
        session.HoldPicks = false;
        // Pass every turn until the wizard falls.
        Assert.True(Pump(router, () =>
        {
            if (router.CurrentRoute == AppRouter.Route.RunOver) return true;
            if (session.IsChoosing) session.Pass();
            return false;
        }), "the wizard fell and the run is over");
        var over = Expect<RunOverPage>(router, AppRouter.Route.RunOver);
        Assert.False(router.Rogue.Exists("Tester"));                    // the save is deleted
        Assert.Null(router.CurrentRun);
        Assert.Equal(0, router.Player!.RogueFloorsCleared);             // floors cleared stay as they were
        Assert.False(over.Cleared);
        Assert.Equal("The run is over", over.Title.Text);
        ClickButton(router, "Back to the modes");
        Expect<ModesPage>(router, AppRouter.Route.Modes);
    });

    // ---------------------------------------------------------------- the router around the pages

    [Fact]
    public void Esc_InARunFight_FleesToTheMap_AndStayKeepsTheFight()
    {
        var router = Router();
        var map = NewRun(router);
        var node = First(router.CurrentRun!);
        EnterNode(map, node);
        var duel = Expect<DuelScreen>(router, AppRouter.Route.Duel);
        Assert.Equal("Flee this fight? You keep your wounds, and gain no XP, gold or card.", duel.FleeWords);

        // Stay: the question is answered no, and the fight goes on (a duel in a run has no Menu board that quits it).
        string? asked = null;
        Sketch.Answer = text => { asked = text; return false; };
        try
        {
            router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
            Assert.Equal(duel.FleeWords, asked);
            Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
            Assert.DoesNotContain(node.Id, router.CurrentRun!.Done);        // nothing finished yet

            // Flee: the same question, yes: the map again, the place done, no loss and no reward.
            Sketch.Answer = text => true;
            router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
            Assert.True(Pump(router, () => router.CurrentRoute == AppRouter.Route.RunMap), "Esc flees to the map");
        }
        finally { Sketch.Answer = null; }
        Assert.Contains(node.Id, router.CurrentRun!.Done);
        Assert.True(router.Rogue.Exists("Tester"));
    }

    [Fact]
    public void Esc_OnTheMap_LeavesToTheTitle_NotTheRun()
    {
        var router = Router();
        NewRun(router);
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);       // the usual Esc: the title
        Assert.True(router.Rogue.Exists("Tester"));                      // and the run is still saved (it can be continued)
        // CONTROL: the title's Play, then the Roguelike's Go says "Continue run".
        var modes = ToModes(router);
        modes.Select(GameModes.Roguelike);
        router.Host.Layout(W, H);
        Assert.Equal("Continue run", modes.GoButton.Text);
    }

    [Fact]
    public void UnreadableSave_OffersDelete_KeepItLeavesIt()
    {
        var router = Router();
        ToModes(router);
        Assert.True(router.Rogue.Save("Tester", Runs.New(11, "fire", 1)));
        string file = Directory.GetFiles(Path.Combine(router.Folder, "players"), "rogue-*.json").Single();
        File.WriteAllText(file, "this is not a run");
        Assert.False(router.Rogue.TryLoad("Tester", out _, out _));       // CONTROL: really unreadable

        string? asked = null;
        Sketch.Answer = text => { asked = text; return false; };           // Keep it
        try
        {
            GoRogue(router);
            Assert.Contains("Delete it and start a new run?", asked);
            Expect<ModesPage>(router, AppRouter.Route.Modes);
            Assert.True(File.Exists(file));

            Sketch.Answer = _ => true;                                      // Delete it
            GoRogue(router);
            Expect<RunStartPage>(router, AppRouter.Route.RunStart);
            Assert.False(File.Exists(file));
        }
        finally { Sketch.Answer = null; }
    }

    [Fact]
    public void Backpack_EditDeck_GoesToTheEditorAndBackToTheDeckTab() => Quiet(() =>
    {
        var router = Router();
        var map = NewRun(router, "fire");
        ClickButton(router, "Backpack");
        map.Popup!.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Deck).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, "Edit deck");
        var editor = Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);
        Assert.False(editor.SchoolsChangeable);                         // in a run the wizard keeps its school
        ClickButton(router, "Done");
        var back = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.True(back.BackpackOpen);                                  // the backpack is open again,
        Assert.Equal(BackpackPopup.Tab.Deck, back.Popup!.Shown);         // on the Deck tab
        Assert.NotSame(map, back);                                       // CONTROL: a new page, so this is not the old one left on the screen
    });

    // ---------------------------------------------------------------- the pages

    [Fact]
    public void Start_OffersOnlyTheStartableFloors() => Quiet(() =>
    {
        Assert.Equal(new[] { 1 }, new RunStartPage(0, null).Floors);
        Assert.Equal(new[] { 1, 2, 3 }, new RunStartPage(2, "fire").Floors);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, new RunStartPage(9, null).Floors);      // never past 5
        var page = new RunStartPage(1, "storm");
        var host = Mount(page);
        Assert.Equal(("storm", 2), (page.School, page.Floor));          // the newest floor offered is picked first
        page.ChooseFloor(1);
        Assert.Equal(1, page.Floor);
        page.ChooseFloor(4);
        Assert.Equal(1, page.Floor);                                    // CONTROL: floor 4 is not offered to this player
        Assert.Equal(2, page.FloorPicks.Count);
        var started = new List<(string, int)>();
        page.Started += (s, f) => started.Add((s, f));
        Frame(host);
        Click(host, page.StartButton);
        Assert.Equal(new[] { ("storm", 1) }, started);
    });

    private static MapNode EventNode(EventKind kind, int level = 12) => new(40, 5, 2, kind, level, Array.Empty<int>());

    private static RogueRun RunAt(int level, int gold, string school = "fire")
    {
        var run = Runs.New(3, school, 1);
        return run with { Level = level, Health = WizardLevels.Exact(school, level).Health - 100, Gold = gold };
    }

    [Fact]
    public void Bazaar_ArrivalHeals_BuyRerollAndSell() => Quiet(() =>
    {
        var run = RunAt(12, gold: 1000);
        var page = new RunEventPage(run, EventNode(EventKind.Bazaar), Pack);
        Mount(page);
        int max = WizardLevels.Exact("fire", 12).Health;
        Assert.Equal(Math.Min(max, run.Health + (int)Math.Round(max * 0.2m, MidpointRounding.AwayFromZero)), page.Run.Health);   // 20% back on arrival
        Assert.Equal(6, page.Stock.Spells.Count);
        Assert.Equal(6, All<CardControl>(page).Count);

        var offer = page.Stock.Spells[0];
        page.Buy(0);
        Assert.Equal(1000 - offer.Price, page.Run.Gold);
        Assert.Equal(1, page.Run.Collection[offer.Spell.Id]);
        Assert.Equal(5, page.Stock.Spells.Count);                       // off the shelf
        Assert.Equal(5, All<CardControl>(page).Count);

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
        page.LeaveBazaar();
        Assert.Contains(40, step!.Run.Done);                             // leaving finishes the node
        Assert.Equal(40, step.Run.At);
    });

    [Fact]
    public void Bazaar_PoorPlayerCannotBuy() => Quiet(() =>
    {
        var run = RunAt(12, gold: 0);
        var page = new RunEventPage(run, EventNode(EventKind.Bazaar), Pack);
        var host = Mount(page);
        Assert.False(page.Button("BazaarBuy_0")!.IsEnabled);
        Assert.False(page.Button("BazaarReroll")!.IsEnabled);
        Assert.True(page.Button("BazaarLeave")!.IsEnabled);              // CONTROL: the leave board is not greyed, so the check can tell
        page.Buy(0);
        Frame(host);
        Assert.Equal(0, page.Run.Gold);
        Assert.Empty(page.Run.Collection);
        Assert.Contains("costs", page.Note);
        Assert.False(page.Button("BazaarBuy_0")!.IsEnabled);
    });

    [Fact]
    public void Bazaar_SellListHasOnlyWhatIsNotInTheDeck() => Quiet(() =>
    {
        var card = Pack.Spells.First(s => s.GoesInDecks && s.Level == 1 && s.SchoolId == "fire");
        var run = Runs.WithCards(RunAt(12, 100), new[] { card, card });
        var page = new RunEventPage(run, EventNode(EventKind.Bazaar), Pack);
        Mount(page);
        int free = Runs.FreeCopies(page.Run, card.Id);
        Assert.True(free >= 1);
        // CONTROL: a card the player owns is offered for sale ("Sell <price>" beside it); one owned by nobody is not.
        Assert.NotNull(page.Button($"BazaarSell_{card.Id}"));
        Assert.Null(page.Button("BazaarSell_nobody-has-this"));
        Assert.Equal($"Sell {Bazaar.SpellSellPrice(card)}", page.Button($"BazaarSell_{card.Id}")!.Text);
    });

    [Fact]
    public void Campfire_RestHeals_And_ChestClosesWithANote() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var camp = new RunEventPage(run, EventNode(EventKind.Campfire), Pack);
        var campHost = Mount(camp);
        StepResult? step = null;
        camp.Finished += s => step = s;
        Click(campHost, camp.Button("CampRest")!);
        int max = WizardLevels.Exact("fire", 12).Health;
        Assert.Equal(Math.Min(max, run.Health + (int)Math.Round(max * 0.6m, MidpointRounding.AwayFromZero)), step!.Run.Health);
        Assert.Contains(40, step.Run.Done);
        Assert.NotNull(camp.Button("CampStrengthen"));

        var chest = new RunEventPage(run, EventNode(EventKind.Treasure), Pack);
        var chestHost = Mount(chest);
        StepResult? closed = null;
        chest.Finished += s => closed = s;
        Assert.Null(chest.Button("EventContinue"));                      // CONTROL: before it is opened there is only the Open board
        Click(chestHost, chest.Button("ChestOpen")!);
        Frame(chestHost);
        Assert.Contains("gear comes with a later update", Words(chest));
        Assert.Null(closed);
        Click(chestHost, chest.Button("EventContinue")!);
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
        // CONTROL: another node of the same run can roll another way (the page does not always say the same).
        var kinds = Enumerable.Range(1, 40).Select(i => new RunEventPage(run, node with { Id = i }, Pack).Rolled!.Kind).Distinct().Count();
        Assert.True(kinds > 1);
        // Whatever it rolled, the page can be played on: a fight, a story, or one of the other events.
        Mount(a);
        Assert.NotEmpty(a.ButtonIds);
    });

    [Fact]
    public void Dungeon_ShowsItsFirstFight_AndFightsGoThroughTheRouter() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var page = new RunEventPage(run, EventNode(EventKind.Dungeon), Pack);
        var host = Mount(page);
        Assert.Equal(1, page.DungeonFightNumber);
        Assert.NotNull(page.Button("EventFight"));
        Assert.Null(page.Button("EventTakePrize"));                      // CONTROL: no prize before the fights are won
        RunDuelPlan? asked = null;
        page.FightWanted += (plan, _) => asked = plan;
        Click(host, page.Button("EventFight")!);
        Assert.NotNull(asked);
    });

    [Fact]
    public void Reward_PickOneOfThree_PackTakesAll_NothingDoesNotCrash() => Quiet(() =>
    {
        var cards = Pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1 and <= 5).Take(5).ToArray();
        var pick = new RewardPickPage(new RewardOffer(false, cards.Take(3).ToArray(), null), 5);
        var pickHost = Mount(pick);
        Assert.Equal(3, All<CardControl>(pick).Count);
        Assert.Equal(3, pick.TakeButtons.Count);
        IReadOnlyList<Spell>? taken = null;
        pick.Taken += t => taken = t;
        Click(pickHost, pick.TakeButtons[1]);
        Assert.Equal(new[] { cards[1].Id }, taken!.Select(s => s.Id));

        var pack = new RewardPickPage(new RewardOffer(true, cards, null), 5);
        var packHost = Mount(pack);
        taken = null;
        pack.Taken += t => taken = t;
        pack.Take(0);                                                    // a pack has no single pick
        Assert.Null(taken);                                              // CONTROL: nothing happened
        Assert.Empty(pack.TakeButtons);
        Click(packHost, pack.ContinueButton!);
        Assert.Equal(5, taken!.Count);

        var two = new RewardPickPage(new RewardOffer(false, cards.Take(2).ToArray(), 7), 5);
        Mount(two);
        Assert.Equal(2, All<CardControl>(two).Count);

        var none = new RewardPickPage(new RewardOffer(false, Array.Empty<Spell>(), null), 5);
        var noneHost = Mount(none);
        taken = null;
        none.Taken += t => taken = t;
        Click(noneHost, none.ContinueButton!);
        Assert.Empty(taken!);
    });

    [Fact]
    public void Backpack_GearIsEmpty_DeckEditsFromTheCollection_SettingsHaveNoSandbox() => Quiet(() =>
    {
        var run = Runs.New(5, "fire", 1);
        var popup = new BackpackPopup(run, PlaySpeed.Normal);
        var host = Mount(popup);
        Assert.Contains("Gear comes with a later update", Words(popup));
        popup.Show(BackpackPopup.Tab.Deck);
        Frame(host);
        Assert.NotNull(popup.EditDeckButton);
        bool edit = false;
        popup.DeckEditWanted += () => edit = true;
        Click(host, popup.EditDeckButton!);
        Assert.True(edit);

        popup.Show(BackpackPopup.Tab.Settings);
        Frame(host);
        Assert.Contains("Sandbox Options", Words(popup));                // the note: they do not apply
        Assert.Equal(new[] { PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant }, popup.SpeedPicks.Select(s => s.Speed));
        Assert.True(popup.SpeedPicks.Single(s => s.Speed == PlaySpeed.Normal).Pick.On);
        var speeds = new List<PlaySpeed>();
        popup.SpeedChosen += speeds.Add;
        popup.SpeedPicks.Single(s => s.Speed == PlaySpeed.Fast).Pick.Tap();
        Assert.Equal(new[] { PlaySpeed.Fast }, speeds);
        Assert.True(popup.SpeedPicks.Single(s => s.Speed == PlaySpeed.Fast).Pick.On);

        popup.Show(BackpackPopup.Tab.Save);
        Frame(host);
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
    public void Backpack_EscAndTheDimSheetClose_ABoardClickDoesNot() => Quiet(() =>
    {
        var map = new RunMapPage(Runs.New(5, "fire", 1), PlaySpeed.Normal);
        var host = Mount(map);
        map.OpenBackpack();
        Frame(host);
        Assert.True(map.BackpackOpen);
        var popup = map.Popup!;
        Click(host, popup.Tabs[2].Pick);                                 // CONTROL: a click on a board of the popup does not close it
        Assert.True(map.BackpackOpen);
        Assert.Equal(BackpackPopup.Tab.Settings, popup.Shown);
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        Assert.False(map.BackpackOpen);                                  // Esc closes it, and the page does not leave

        map.OpenBackpack();
        Frame(host);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, 4, 4, Button: MouseButton.Left));       // the dim sheet, far from the board
        Assert.False(map.BackpackOpen);

        // And while it is open the map below is dead: a node click does nothing.
        var nodeChosen = false;
        map.NodeChosen += _ => nodeChosen = true;
        map.OpenBackpack();
        map.Enter(map.Nodes.First(n => n.Clickable).Node.Id);
        Assert.False(nodeChosen);
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        map.Enter(map.Nodes.First(n => n.Clickable).Node.Id);
        Assert.True(nodeChosen);                                         // CONTROL: with it closed the same call goes through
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
        Mount(editor);
        Assert.False(editor.SchoolsChangeable);
        editor.ChangeSchool("ice");                                      // no school buttons in a run
        Assert.Equal("fire", editor.Deck.School);
        Assert.Null(saved);
        // CONTROL: the draft's editor, with the same pool, may change the school.
        var draft = new DeckEditor(Pack, deck, run.Level, Runs.DeckPool(run, deck), _ => { });
        Assert.True(draft.SchoolsChangeable);
    });

    [Fact]
    public void RunOver_SaysLostOrCleared_AndTheDoodlesAreTheSharedOnes() => Quiet(() =>
    {
        var run = Runs.New(5, "fire", 1);
        var lost = new RunOverPage(run, cleared: false, floorsCleared: 0);
        var won = new RunOverPage(run, cleared: true, floorsCleared: 1);
        Mount(lost);
        Mount(won);
        Assert.Equal("The run is over", lost.Title.Text);
        Assert.Equal("Floor 1 cleared", won.Title.Text);                 // CONTROL: the other way round
        Assert.Contains("No floors cleared yet.", Words(lost));
        Assert.Contains("Floors cleared so far: 1 of 5.", Words(won));
        // Every kind of place has a drawing of the shared set (rogue.<id>), none drawn here.
        foreach (var kind in Enum.GetValues<EventKind>())
        {
            string id = RunParts.DoodleOf(kind);
            Assert.StartsWith("rogue.", id);
            Assert.NotNull(CardArt.For(id, Palette.SchoolColour("fire")));
        }
    });
}
