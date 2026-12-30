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

    private static string Words(Element e) => string.Join("|", Seen.Words(e));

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
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only.
        ClickButton(router, "Collection only");
        ClickButton(router, "Take them all");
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
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only.
        ClickButton(router, "Collection only");
        ClickButton(router, "Take them all");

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
        // CONTROL: the map has the Backpack, and it opens over it with its five tabs.
        ClickButton(router, "Backpack");
        Assert.True(map.BackpackOpen);
        Assert.Equal(new[] { "Gear", "Stats", "Deck", "Settings", "Save" }, map.Popup!.Tabs.Select(t => Seen.Said(t.Pick)));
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
    public void EndRun_AsksFirst_ThenDeletesTheSave_AndShowsTheRunStartForANewRun_WithNoFloorCredit() => Quiet(() =>
    {
        var router = Router();
        var map = NewRun(router, "fire");
        Assert.True(router.Rogue.Exists("Tester"));                    // a run is saved from its start
        ClickButton(router, "Backpack");
        var popup = Expect<RunMapPage>(router, AppRouter.Route.RunMap).Popup!;
        popup.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Save).Pick.Tap();
        router.Host.Layout(W, H);
        Assert.Equal(Seen.New ? "End the run" : "End Run", popup.EndRunButton!.Text);

        // Said no: the question was asked (once, in these words), and NOTHING happened - the run, the save and the map are as they were. (Fails if the confirm is skipped.)
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return false; };
        ClickButton(router, Seen.New ? "End the run" : "End Run");
        Assert.Equal(new[] { BackpackPopup.EndRunWords }, asked);
        Assert.Equal(AppRouter.Route.RunMap, router.CurrentRoute);
        Assert.True(router.Rogue.Exists("Tester"));
        Assert.NotNull(router.CurrentRun);

        // Said yes: the save is deleted (fails if it is not), the run is gone and the run-start page is on the screen.
        Sketch.Answer = text => { asked.Add(text); return true; };
        ClickButton(router, Seen.New ? "End the run" : "End Run");
        Assert.Equal(2, asked.Count);
        var start = Expect<RunStartPage>(router, AppRouter.Route.RunStart);
        Assert.False(router.Rogue.Exists("Tester"));
        Assert.Null(router.CurrentRun);
        // An abandon is no win: no floor is credited, so a new player still starts on floor 1 only (a cleared floor 1 would offer floor 2 too).
        Assert.Equal(new[] { 1 }, start.Floors);

        // It is a NEW run: choose a school, start, and the same path as any first run gives a map and a save again.
        start.ChooseSchool("ice");
        ClickButton(router, "Start the run");
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only.
        ClickButton(router, "Collection only");
        ClickButton(router, "Take them all");
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.Equal("ice", router.CurrentRun!.School);
        Assert.True(router.Rogue.Exists("Tester"));
    });

    [Fact]
    public void DeckEditor_ItemCardClick_InTheRealRouter_SwitchesTheCardOffAndTheStickStaysWorn_AndTheBackpackSaveKeepsIt() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var geared = Runs.New(7, "fire", 2, Pack);                      // floor 2: the plain level 50 set is worn (the stick brings Moral Thump x5)
        Assert.Contains("gear.grand-plain-stick", geared.GearWorn);
        Assert.True(router.Rogue.Save("Tester", geared));
        GoRogue(router);
        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        ClickButton(router, "Backpack");
        map.Popup!.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Deck).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, Seen.New ? "Change the deck" : "Edit deck");
        var editor = Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);
        Assert.StartsWith("Item cards from your gear (7)", editor.ItemsHead);

        ClickElement(router, editor.ItemTileOf("item.myth.moral-thump")!);
        var run = router.CurrentRun!;
        Assert.Equal(new[] { RunGear.ItemKey("gear.grand-plain-stick", "item.myth.moral-thump") }, run.ItemCardsOff);
        Assert.Equal(geared.GearWorn, run.GearWorn);                    // CONTROL (today's code took the stick off): worn gear and bag are as they were
        Assert.Equal(geared.GearBag, run.GearBag);
        router.Host.Layout(W, H);
        Assert.StartsWith("Item cards from your gear (2)", editor.ItemsHead);

        // Back to the map, Save: the file holds the switch, and a load brings it back.
        ClickButton(router, "Done");
        var back = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        back.Popup!.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Save).Pick.Tap();
        router.Host.Layout(W, H);
        ClickElement(router, back.Popup!.SaveButton!);
        Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(run.ItemCardsOff, saved!.ItemCardsOff);
        Assert.Equal(2, RunGear.ItemCards(saved, Pack).Sum(c => c.Copies));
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

    /// <summary>0.8.4.4: the mana of the run goes into the fight, and what the fight left goes back into the run. (The first spell that costs something may win it; if not, the wizard flees.)</summary>
    [Fact]
    public void Mana_goes_into_the_fight_and_what_is_left_comes_back() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var tired = Runs.New(11, "fire", 1) with { Mana = 9 };
        Assert.True(router.Rogue.Save("Tester", tired));
        GoRogue(router);
        EnterNode(Expect<RunMapPage>(router, AppRouter.Route.RunMap), First(tired));
        var session = router.Session!;
        Assert.Equal((9, 15), (session.View.Player.Mana, session.View.Player.MaxMana));
        // The first card that costs a pip is cast, then the wizard flees.
        Assert.True(Pump(router, () =>
        {
            if (!(router.CurrentRoute == AppRouter.Route.Duel)) return true;
            if (!session.IsChoosing) return false;
            if (session.View.Player.Mana < 9) return true;
            var card = session.View.Hand.FirstOrDefault(c => c.CanPay && c.Spell.PipCost > 0 && Targeting.For(session.View, c).Choices.Count > 0);
            if (card is null) session.Pass(); else session.Cast(card.Id, Targeting.For(session.View, card).Choices[0]);
            return false;
        }), "a spell was paid for");
        int left = session.View.Player.Mana!.Value;
        if (router.CurrentRoute == AppRouter.Route.Duel) FleeFight(router);
        var run = router.CurrentRun!;
        Assert.Equal(left + 1 + WizardLevels.Mana(run.Level) - 15, run.Mana);          // 5% of 15 comes back
        Assert.True(left < 9, "CONTROL: something was spent");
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

    // ---------------------------------------------------------------- item 14: every solo run that ends leaves exactly one record in the player's file

    private IReadOnlyList<RunRecord> SavedRuns(string computer = "here") =>
        new PlayerStore(Path.Combine(_root, computer, "players")).Find("Tester")!.Runs;

    [Fact]
    public void A_lost_run_adds_exactly_one_run_record_and_no_floor() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var dying = Runs.New(11, "fire", 1) with { Health = 1 };
        Assert.True(router.Rogue.Save("Tester", dying));
        Assert.Empty(SavedRuns());                                      // CONTROL: before the fight there is none, in the file and in the router
        Assert.Empty(router.Player!.Runs);
        GoRogue(router);
        EnterNode(Expect<RunMapPage>(router, AppRouter.Route.RunMap), First(dying));
        var session = router.Session!;
        Assert.True(Pump(router, () => { if (router.CurrentRoute == AppRouter.Route.RunOver) return true; if (session.IsChoosing) session.Pass(); return false; }), "the run is over");

        foreach (var runs in new[] { SavedRuns(), router.Player!.Runs })        // the file and the player the router holds say the same
        {
            var record = Assert.Single(runs);
            Assert.Equal(("fire", 1, false), (record.School, record.Arc, record.Cleared));
            Assert.Equal(dying.Level, record.Level);
            Assert.True(record.WhenUtc > DateTime.UtcNow.AddMinutes(-5));
        }
        Assert.Equal(0, router.Player!.RogueFloorsCleared);
    });

    [Fact]
    public void A_cleared_run_adds_one_record_marked_cleared_with_the_floor_credited() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var run = Runs.New(11, "storm", 1) with { Gold = 77, Level = 12 };
        run = run with { Done = run.Map.Nodes.Select(n => n.Id).ToArray() };               // the boss and every node before it: the floor is cleared
        Assert.True(router.Rogue.Save("Tester", run));
        GoRogue(router);
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.Empty(SavedRuns());
        typeof(AppRouter).GetMethod("EndRun", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(router, new object[] { true });
        Expect<RunOverPage>(router, AppRouter.Route.RunOver);
        var record = Assert.Single(SavedRuns());
        Assert.Equal(("storm", 1, true, 12, 77, 16), (record.School, record.Arc, record.Cleared, record.Level, record.Gold, record.RowsDone));
        Assert.Equal(run.Done.Count, record.NodesDone);
        Assert.Equal(1, router.Player!.RogueFloorsCleared);
    });

    /// <summary>The router with a run whose floor is just cleared, on the page that says so.</summary>
    private (AppRouter Router, RunOverPage Page) FloorCleared(int floor)
    {
        var router = Router();
        ToModes(router);
        var run = Runs.New(11, "storm", floor) with { Gold = 77, Level = 60, Health = 5, Score = new PlayerScore(Fights: 10), Stashed = 40 };
        run = run with { Done = run.Map.Nodes.Select(n => n.Id).ToArray() };
        Assert.True(router.Rogue.Save("Tester", run));
        GoRogue(router);
        typeof(AppRouter).GetMethod("EndRun", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(router, new object[] { true });
        return (router, Expect<RunOverPage>(router, AppRouter.Route.RunOver));
    }

    [Fact]
    public void A_cleared_floor_goes_on_to_the_next_with_the_same_wizard() => Quiet(() =>
    {
        var (router, _) = FloorCleared(1);
        ClickButton(router, "Continue to floor 2");
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        var on = router.CurrentRun!;
        Assert.Equal(("storm", 2, 60, 77, 1), (on.School, on.Arc, on.Level, on.Gold, on.FloorsBefore));
        Assert.Equal(WizardLevels.Exact("storm", 60).Health, on.Health);
        Assert.Equal((50, 40), (router.Player!.RunPoints, router.Player.StashGold));      // floor 1 has paid, once
    });

    [Fact]
    public void A_cleared_floor_can_be_left_and_continued_later_and_restarting_then_is_no_lost_run() => Quiet(() =>
    {
        var (router, _) = FloorCleared(1);
        ClickButton(router, "Stop and save");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        Assert.Null(router.CurrentRun);
        Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal((2, (int?)null), (saved!.Arc, saved.At));
        modes.Select(GameModes.Roguelike);
        Assert.Equal("Continue run", modes.GoButton.Text);

        Sketch.Answer = _ => true;
        ClickButton(router, "Restart run");
        Expect<RunStartPage>(router, AppRouter.Route.RunStart);
        Assert.True(Assert.Single(SavedRuns()).Cleared);                // floor 1, cleared; no second record for a floor 2 that never began
        Assert.Equal((50, 40), (router.Player!.RunPoints, router.Player.StashGold));
    });

    [Fact]
    public void The_last_floor_ends_the_run() => Quiet(() =>
    {
        var (router, page) = FloorCleared(5);
        Assert.Null(page.ContinueButton);
        Assert.Null(router.CurrentRun);
        Assert.False(router.Rogue.Exists("Tester"));
        ClickButton(router, "Back to the modes");
        Expect<ModesPage>(router, AppRouter.Route.Modes);
    });

    [Fact]
    public void Restart_run_asks_first_then_gives_the_saved_run_up_and_opens_the_run_start() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.Select(GameModes.Roguelike);
        Assert.False(modes.RestartButton is { Visibility: Visibility.Visible });       // CONTROL: no saved run, nothing to restart
        Assert.True(router.Rogue.Save("Tester", Runs.New(11, "storm", 1)));
        GoRogue(router);
        ClickButton(router, "Backpack");
        Expect<RunMapPage>(router, AppRouter.Route.RunMap).Popup!.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Save).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, "Save and quit");
        modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.Select(GameModes.Roguelike);
        Assert.Equal(Visibility.Visible, modes.RestartButton!.Visibility);

        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return false; };
        ClickButton(router, "Restart run");
        Assert.Contains("floor 1, level 1", Assert.Single(asked));
        Expect<ModesPage>(router, AppRouter.Route.Modes);
        Assert.True(router.Rogue.Exists("Tester"));                     // said no: everything is as it was

        Sketch.Answer = _ => true;
        ClickButton(router, "Restart run");
        Expect<RunStartPage>(router, AppRouter.Route.RunStart);
        Assert.False(router.Rogue.Exists("Tester"));
        Assert.False(Assert.Single(SavedRuns()).Cleared);
    });

    [Fact]
    public void End_Run_from_the_backpack_adds_one_record_only_when_it_is_really_ended() => Quiet(() =>
    {
        var router = Router();
        NewRun(router, "fire");
        ClickButton(router, "Backpack");
        var popup = Expect<RunMapPage>(router, AppRouter.Route.RunMap).Popup!;
        popup.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Save).Pick.Tap();
        router.Host.Layout(W, H);

        Sketch.Answer = _ => false;                                     // said no: nothing ended, nothing recorded (CONTROL)
        ClickButton(router, Seen.New ? "End the run" : "End Run");
        Assert.Equal(AppRouter.Route.RunMap, router.CurrentRoute);
        Assert.Empty(SavedRuns());

        Sketch.Answer = _ => true;
        ClickButton(router, Seen.New ? "End the run" : "End Run");
        Expect<RunStartPage>(router, AppRouter.Route.RunStart);
        var record = Assert.Single(SavedRuns());
        Assert.Equal(("fire", 1, false), (record.School, record.Arc, record.Cleared));
        Assert.Equal(0, record.NodesDone);
        Assert.Single(router.Player!.Runs);
        Assert.Equal(0, router.Player.RogueFloorsCleared);              // an abandon is no win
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
        ClickButton(router, Seen.New ? "Change the deck" : "Edit deck");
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
        page.ChooseBazaarTab("Cards");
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
        page.ChooseSellTab(SellTab.Collection);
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
        page.ChooseBazaarTab("Cards");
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
        page.ChooseSellTab(SellTab.Collection);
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

        var chest = new RunEventPage(run, EventNode(EventKind.Treasure), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        var chestHost = Mount(chest);
        StepResult? closed = null;
        chest.Finished += s => closed = s;
        Assert.Null(chest.Button("EventContinue"));                      // CONTROL: before it is opened there is only the Open board
        Click(chestHost, chest.Button("ChestOpen")!);
        Frame(chestHost);
        Assert.Contains("The chest holds gear", Words(chest));                   // C7: it holds two pieces now; one is taken
        Assert.Null(closed);
        Click(chestHost, chest.Button("ChestGear_0")!);
        Assert.Contains(40, closed!.Run.Done);
        Assert.False(closed.OffersReward);
        Assert.Single(closed.Run.GearBag);

        // CONTROL: below level 5 there is no gear at all (the file starts at 5): the chest is empty, says so, and closes with Continue.
        var empty = new RunEventPage(RunAt(4, 0), EventNode(EventKind.Treasure, level: 4), Pack);
        var emptyHost = Mount(empty);
        StepResult? shut = null;
        empty.Finished += s => shut = s;
        Click(emptyHost, empty.Button("ChestOpen")!);
        Frame(emptyHost);
        Assert.Contains("The chest is empty", Words(empty));
        Click(emptyHost, empty.Button("EventContinue")!);
        Assert.Contains(40, shut!.Run.Done);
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

    /// <summary>One question-mark node for each story (the first node, counting from 0, whose roll is that story) in this run: the page of that node shows that story.</summary>
    private static Dictionary<string, MapNode> StoryNodes(RogueRun run) =>
        Enumerable.Range(0, 4000).Select(i => EventNode(EventKind.Mystery) with { Id = i })
            .Select(n => (Node: n, Roll: Mystery.Roll(run, n))).Where(x => x.Roll.Kind == MysteryKind.Story)
            .GroupBy(x => Stories.For(x.Roll).Id).ToDictionary(g => g.Key, g => g.First().Node);

    /// <summary>What a click chooses something with: a board of the old look, a place of the page in the new one.</summary>
    private static Element Place(RunEventPage page, string id) => page.Button(id) ?? Seen.The(page, id);

    /// <summary>All there is to click, without the menu board that every page of the new look has.</summary>
    private static string[] Places(RunEventPage page) => (Seen.New ? Seen.Ids(page).Where(id => id is not ("Menu" or "Cog" or "StoryReward")) : page.ButtonIds).Order().ToArray();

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
            Mount(page);
            var story = page.TheStory!;
            Assert.Equal(id, story.Id);
            Assert.Equal(MysteryKind.Story, page.Rolled!.Kind);
            // The story's own words and exactly its three choices, each on a board with the choice's own label; no way on before a choice is made.
            Assert.Contains(story.Intro, Words(page));
            Assert.Equal(new[] { "Potion", "StoryChoice_0", "StoryChoice_1", "StoryChoice_2" }, Places(page));
            for (int i = 0; i < 3; i++) Assert.Contains(story.Choices[i].Label, Seen.Said(Place(page, $"StoryChoice_{i}")).Split('\n'));
            Assert.Null(page.Button("EventContinue"));

            // Each choice, on a page of its own, clicked: the run changes by that reward and nothing else (worked out here from the kind, not asked of Stories).
            for (int i = 0; i < 3; i++)
            {
                var p = new RunEventPage(run, node, Pack);
                var host = Mount(p);
                StepResult? step = null;
                p.Finished += s => step = s;
                var choice = story.Choices[i];
                Click(host, Place(p, $"StoryChoice_{i}"));
                Frame(host);
                // [U26] A pack reward first asks a 3-way kind choice; pick a kind, then the reward resolves as the others do.
                if (choice.Reward.Kind == StoryRewardKind.Pack)
                {
                    Assert.Null(p.StoryGave);                                              // not resolved until a kind is chosen
                    var kindIds = (Seen.New ? Seen.Ids(p) : p.ButtonIds).Where(bid => bid.StartsWith("StoryPack_", StringComparison.Ordinal)).ToArray();
                    Assert.NotEmpty(kindIds);
                    Click(host, Place(p, kindIds[0]));
                    Frame(host);
                }
                Assert.Null(step);                                                         // the step ends with Continue, not with the click
                Assert.Equal(new[] { "EventContinue", "Potion" }, Places(p));
                Assert.Contains(p.StoryGave!.Words, Words(p));
                Click(host, p.Button("EventContinue")!);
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
                        Assert.True(step.OffersReward, at);                                // the router shows the card reward as it shows a win's
                        Assert.Equal((5, run.Health), (r.Gold, r.Health));
                        break;
                    case StoryRewardKind.Pack:
                        Assert.Equal(Rewards.PackSize, Runs.CardsOwned(r) - Runs.CardsOwned(run));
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
        Assert.Contains("Nothing in the bag", Words(popup));                       // C7: a floor-1 wizard wears and carries nothing
        Assert.Equal(8, popup.WornLines.Count);
        Assert.All(popup.WornLines.Values, l => Assert.EndsWith(": nothing", l.Words));
        popup.Show(BackpackPopup.Tab.Deck);
        Frame(host);
        Assert.NotNull(popup.EditDeckButton);
        bool edit = false;
        popup.DeckEditWanted += () => edit = true;
        Click(host, popup.EditDeckButton!);
        Assert.True(edit);

        popup.Show(BackpackPopup.Tab.Settings);
        Frame(host);
        Assert.Contains(Seen.New ? "Sandbox and unlocks" : "Sandbox Options", Words(popup), StringComparison.OrdinalIgnoreCase);                // the note: they do not apply
        Assert.Equal(new[] { PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant }, popup.SpeedPicks.Select(s => s.Speed));
        Assert.True(popup.SpeedPicks.Single(s => s.Speed == PlaySpeed.Normal).Pick.On());
        var speeds = new List<PlaySpeed>();
        popup.SpeedChosen += speeds.Add;
        popup.SpeedPicks.Single(s => s.Speed == PlaySpeed.Fast).Pick.Tap();
        Assert.Equal(new[] { PlaySpeed.Fast }, speeds);
        Assert.True(popup.SpeedPicks.Single(s => s.Speed == PlaySpeed.Fast).Pick.On());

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
        Click(host, popup.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Settings).Pick);   // CONTROL: a click on a board of the popup does not close it
        Assert.True(map.BackpackOpen);
        Assert.Equal(BackpackPopup.Tab.Settings, popup.Shown);
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        Assert.False(map.BackpackOpen);                                  // Esc closes it, and the page does not leave

        map.OpenBackpack();
        Frame(host);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, 4, 4, Button: MouseButton.Left));       // the dim sheet, far from the board
        if (Seen.New)                                                    // the new one is a whole page: there is no sheet beside it, its board closes it
        {
            Assert.True(map.BackpackOpen);
            Click(host, map.Popup!.CloseButton);
        }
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

    // ---- the map that scrolls (0.8.4.2 C6, user: "events larger ... map scrolls up to the boss"): the screen only SHOWS what Runs.NextNodes decides ----

    /// <summary>A run of floor 1 taken <paramref name="steps"/> steps up the map (always the first place offered), by Play's own rules.</summary>
    private static RogueRun Climbed(int steps)
    {
        var run = Runs.New(7, "fire", 1);
        for (int i = 0; i < steps; i++) run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
        return run;
    }

    /// <summary>The page of the run, laid out and drawn once at this size (a frame draws the bar, whose thumb is then known).</summary>
    private static (RunMapPage Map, UiHost Host) MapOf(RogueRun run, int w = W, int h = H)
    {
        var map = new RunMapPage(run, PlaySpeed.Normal);
        return (map, Mount(map, w, h));
    }

    private static Point Middle(Rect r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

    private static int BossId(RogueRun run) => run.Map.Nodes.Single(n => n.Kind == EventKind.Boss).Id;

    [Fact]
    public void Map_Start_ViewSitsAtTheBottom_RowOneShown() => Quiet(() =>
    {
        var (map, host) = MapOf(Runs.New(7, "fire", 1));
        Assert.True(map.ScrollMost > 0);                                                       // the map is taller than the view
        Assert.Equal(map.ScrollMost, map.ScrollOffset, 0.5);                                   // the view is at the bottom
        Assert.All(map.Nodes.Where(n => n.Node.Row == 1), n => Assert.True(map.InView(n.Node.Id), $"row 1 node {n.Node.Id} in view"));
        Assert.DoesNotContain(map.Nodes, n => n.Node.Kind == EventKind.Boss && map.InView(n.Node.Id));      // the boss is far above, not in view yet
        // CONTROL: scrolled to the top, the very same page shows the boss and NOT row 1 (so "in view" is not true of everything).
        map.ScrollTo(0);
        Frame(host);
        Assert.Contains(map.Nodes, n => n.Node.Kind == EventKind.Boss && map.InView(n.Node.Id));
        Assert.DoesNotContain(map.Nodes, n => n.Node.Row == 1 && map.InView(n.Node.Id));
    });

    [Fact]
    public void Map_AfterAStep_NextNodesAndTheRoadAheadAreInView() => Quiet(() =>
    {
        // At every step of the floor, at the smallest window the game allows and at the usual ones: the place the player stands on and every place Play says is next lie inside the view.
        foreach (var (w, h) in new[] { (1280, 720), (960, 600), (1920, 1080) })
            for (int steps = 0; steps <= 14; steps++)
            {
                var run = Climbed(steps);
                var (map, _) = MapOf(run, w, h);
                var next = Runs.NextNodes(run);
                Assert.NotEmpty(next);
                Assert.All(next, n => Assert.True(map.InView(n.Id), $"{w}x{h}, after {steps} steps: next node {n.Id} (row {n.Row}) in view; offset {map.ScrollOffset} of {map.ScrollMost}"));
                if (run.At is { } at) Assert.True(map.InView(at), $"{w}x{h}, after {steps} steps: the place the player stands on is in view");
                // The road ahead: a place of the row after the next one is (at least half) in view while there is such a row.
                if (steps <= 13)
                    Assert.Contains(map.Nodes, n => n.Node.Row == next[0].Row + 1 && map.ViewRect.Contains(Middle(map.NodeRect(n.Node.Id))));
                // The player stands in the LOWER part of the view, unless the top of the map (the boss) is already in view.
                if (map.ScrollOffset > 0 && run.At is { } here)
                    Assert.True(Middle(map.NodeRect(here)).Y - map.ViewRect.Top > map.ViewRect.Height / 2, $"{w}x{h}, after {steps} steps: the player's place is in the lower half");
                // The screen shows, Play decides: the open places are Play's, wherever the view is.
                var open = next.Select(n => n.Id).OrderBy(i => i).ToArray();
                Assert.Equal(open, map.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).OrderBy(i => i));
            }
        // CONTROL: the same run in the same window with the view held at the bottom (as it was at the start) does NOT have its next places in view once the player is well up the map.
        var high = Climbed(8);
        var (low, host) = MapOf(high);
        Assert.All(Runs.NextNodes(high), n => Assert.True(low.InView(n.Id)));
        low.ScrollTo(low.ScrollMost);
        Frame(host);
        Assert.All(Runs.NextNodes(high), n => Assert.False(low.InView(n.Id), "with the view held at the bottom the next places are out of it"));
    });

    [Fact]
    public void Map_AfterARealStep_InTheRouter_TheViewFollows() => Quiet(() =>
    {
        var router = Router();
        var first = NewRun(router);
        Assert.Equal(first.ScrollMost, first.ScrollOffset, 0.5);                       // opens at the bottom
        var node = First(router.CurrentRun!);
        EnterNode(first, node);
        FleeFight(router);
        var after = Expect<RunMapPage>(router, AppRouter.Route.RunMap);                 // the page the router makes after the step
        Assert.NotEmpty(Runs.NextNodes(router.CurrentRun!));
        Assert.All(Runs.NextNodes(router.CurrentRun!), n => Assert.True(after.InView(n.Id)));
        Assert.True(after.InView(node.Id));                                            // and the place just taken
        // CONTROL: the next places are in view because of the page, not by luck: the same page held at the top of the map has them out of view.
        after.ScrollTo(0);
        router.Host.Layout(W, H);
        Assert.All(Runs.NextNodes(router.CurrentRun!), n => Assert.False(after.InView(n.Id)));
    });

    [Fact]
    public void Map_Boss_ComesIntoViewAsThePlayerClimbs_AndByWheelAndBar() => Quiet(() =>
    {
        Assert.False(MapOf(Climbed(0)).Map.InView(BossId(Climbed(0))));                // at the start: out of view
        Assert.False(MapOf(Climbed(6)).Map.InView(BossId(Climbed(6))));                // part way: still out of view
        var near = Climbed(14);
        Assert.True(MapOf(near).Map.InView(BossId(near)));                             // next to the boss: the boss row is in view, at the end of the climb

        // Free scroll from the start, by the real mouse events: the wheel moves the view up a little each notch ...
        var (map, host) = MapOf(Climbed(0));
        var centre = Middle(map.ViewRect);
        double before = map.ScrollOffset;
        host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, (int)centre.X, (int)centre.Y, Wheel: 1));
        Frame(host);
        Assert.True(map.ScrollOffset < before && map.ScrollOffset > before - 400, "a notch of the wheel up scrolls up by a little");
        double afterOne = map.ScrollOffset;
        host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, (int)centre.X, (int)centre.Y, Wheel: -1));
        Frame(host);
        Assert.Equal(before, map.ScrollOffset, 0.5);                                   // CONTROL: a notch down undoes it (and the wheel at the bottom stays at the bottom)
        Assert.True(afterOne < before);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, (int)centre.X, (int)centre.Y, Wheel: -5));
        Frame(host);
        Assert.Equal(map.ScrollMost, map.ScrollOffset, 0.5);

        // ... and the thumb of the bar is dragged to the top: the boss row is reached.
        var thumb = map.BarThumb;
        Assert.False(thumb.IsEmpty);                                                   // a bar to drag is there, drawn at the right of the map
        Assert.True(thumb.Left >= map.ViewRect.Right);
        var grab = Middle(thumb);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)grab.X, (int)grab.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)grab.X, (int)grab.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)grab.X, (int)map.ViewRect.Top - 30));     // past the top: held at the top
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)grab.X, (int)map.ViewRect.Top - 30, Button: MouseButton.Left));
        Frame(host);
        Assert.Equal(0, map.ScrollOffset, 0.5);
        Assert.True(map.InView(BossId(Climbed(0))), "free scroll reaches the boss row");
        // A click on the track (not the thumb) jumps there: at the bottom end of the track it goes to the bottom.
        var track = new Point(map.ViewRect.Right + 7, map.ViewRect.Bottom - 4);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)track.X, (int)track.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)track.X, (int)track.Y, Button: MouseButton.Left));
        Frame(host);
        Assert.Equal(map.ScrollMost, map.ScrollOffset, 0.5);
        Assert.False(map.InView(BossId(Climbed(0))));
        // The scroll did not change what Play opens.
        Assert.Equal(Runs.NextNodes(Climbed(0)).Select(n => n.Id).OrderBy(i => i), map.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).OrderBy(i => i));
    });

    [Fact]
    public void Map_ClicksLandOnTheNodeShown_NotOnOneScrolledAwayOverTheHead() => Quiet(() =>
    {
        // At the bottom of the map, with places scrolled out above the view, a click is taken by the place under the mouse, and a place out of the view takes none (it must not catch a click meant for the Menu board above the map).
        foreach (var (w, h) in new[] { (1280, 720), (960, 600) })        // the second is fitted to the width: the hit goes back through the scale
        {
            var (map, host) = MapOf(Runs.New(7, "fire", 1), w, h);
            foreach (var n in map.Nodes)
            {
                var r = map.NodeRect(n.Node.Id);
                var c = Middle(r);
                if (map.InView(n.Node.Id)) Assert.Same(n.Element, host.Root!.HitTest(c));               // a place in view is the one hit at its centre
                else if (r.Intersect(map.ViewRect).IsEmpty) Assert.NotSame(n.Element, host.Root!.HitTest(c));    // a place scrolled right out is hit by nothing
            }
            Assert.Contains(map.Nodes, n => map.NodeRect(n.Node.Id).Intersect(map.ViewRect).IsEmpty);       // CONTROL: there ARE places scrolled out, so the second branch ran
            // And a click on the open place in view is a choice (Play still says it is open).
            Node(map);
        }

        static void Node(RunMapPage map)
        {
            MapNode? chosen = null;
            map.NodeChosen += n => chosen = n;
            map.Enter(map.Nodes.First(n => n.Clickable).Node.Id);
            Assert.NotNull(chosen);
        }
    });

    [Fact]
    public void Map_Nodes_AreBig_Readable_AndNeverOverlap() => Quiet(() =>
    {
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
        {
            var (map, _) = MapOf(Climbed(3), w, h);
            foreach (var n in map.Nodes)
            {
                var r = map.NodeRect(n.Node.Id);
                double least = Seen.New ? 80 : RunMapPage.MinNodeSize;            // the new page is made smaller as a whole in a small window
                Assert.True(r.Width >= least && r.Height >= least, $"{w}x{h}: node {n.Node.Id} is {r.Width:0}x{r.Height:0} on screen");
                var level = All<TextBlock>(n.Element).Single(t => t.Text.StartsWith("Lv "));
                double high = Seen.New ? level.FontSize * r.Width / n.Element.Width : level.FontSize;
                Assert.True(high >= (Seen.New ? 17.5 : 18), $"{w}x{h}: 'Lv N' is {high} high");     // easily read at 1280x720 (the first map's was 13.5, shrunk to ~10)
            }
            // Rows do not overlap: no two places' boxes share any area.
            var rects = map.Nodes.Select(n => map.NodeRect(n.Node.Id)).ToArray();
            for (int i = 0; i < rects.Length; i++)
                for (int j = i + 1; j < rects.Length; j++)
                {
                    var overlap = rects[i].Intersect(rects[j]);
                    Assert.True(overlap.IsEmpty || overlap.Width * overlap.Height < 1, $"{w}x{h}: nodes {i} and {j} overlap");
                }
        }
        // CONTROL: in a window far narrower than the game allows the map is fitted to the width and the places shrink below the minimum, so the check does measure what is on screen.
        var (squeezed, _) = MapOf(Climbed(3), 500, 720);
        Assert.True(squeezed.NodeRect(squeezed.Nodes[0].Node.Id).Width < (Seen.New ? 80 : RunMapPage.MinNodeSize));
    });

    /// <summary>The eight school-only pieces of a school at level 50, one a slot (the data has a school piece in every slot).</summary>
    private static string[] FullSet(string school) =>
        RunGear.Slots.Select(slot => Pack.Gear.First(g => g.SchoolOnly && g.Slot == slot && g.Level == 50 && string.Equals(g.School, school, StringComparison.OrdinalIgnoreCase)).Id).ToArray();

    [Fact]
    public void Equipping_the_eighth_school_piece_records_the_gear_set_at_once_and_earns_its_badge() => Quiet(() =>
    {
        // 0.8.4.2 C8 W3: the set is recorded when it is put on, not only at the next save, so a run lost in the first fight after wearing it still counts.
        var router = Router();
        ToModes(router);
        var set = FullSet("fire");
        var run = Runs.New(11, "fire", 2, Pack) with { GearBag = set };
        foreach (var id in set.Take(7)) run = RunGear.Equip(run, Pack, id).Run;                  // seven of the eight on; the eighth waits in the bag
        Assert.Null(RunGear.FullSchoolSetWorn(run, Pack));
        Assert.True(router.Rogue.Save("Tester", run));
        var file = new PlayerStore(Path.Combine(_root, "here", "players"));
        Assert.Empty(file.Find("Tester")!.GearSetsWorn);
        GoRogue(router);
        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);

        map.OpenBackpack();
        router.Host.Layout(W, H);
        Find<BackpackPopup>(router.Root)!.Equip(set[7]);
        Assert.Equal("fire.50", RunGear.FullSchoolSetWorn(router.CurrentRun!, Pack));
        Assert.Equal(new[] { "fire.50" }, router.Player!.GearSetsWorn);                           // the router's player knows it ...
        Assert.Equal(new[] { "fire.50" }, file.Find("Tester")!.GearSetsWorn);                     // ... and so does the file
        Assert.Contains("gear.fire.50", Badges.EarnedBy(file.Find("Tester")!).Select(b => b.Id));
        // The run on disk is still the one with seven pieces: nothing saved the run, so this was the equip, not RunStore.Save.
        Assert.True(router.Rogue.TryLoad("Tester", out var onDisk, out _));
        Assert.Null(RunGear.FullSchoolSetWorn(onDisk!, Pack));

        // CONTROL: the file was empty with seven pieces on (above), and no other school's set was recorded.
        Assert.DoesNotContain("gear.ice.50", Badges.EarnedBy(file.Find("Tester")!).Select(b => b.Id));
    });

    [Fact]
    public void Saving_the_run_puts_the_gear_it_found_on_the_players_list_and_the_router_knows_it() => Quiet(() =>
    {
        // 0.8.4.4, task 6.1.
        var router = Router();
        ToModes(router);
        string piece = Pack.Gear.First(g => RunGear.IsReal(g) && !g.SchoolOnly).Id;
        Assert.True(router.Rogue.Save("Tester", RunGear.Take(Runs.New(11, "fire", 1, Pack), piece)));
        Assert.Empty(router.Player!.GearFound);                                                   // CONTROL: the router has not saved anything yet
        GoRogue(router);
        Expect<RunMapPage>(router, AppRouter.Route.RunMap).OpenBackpack(BackpackPopup.Tab.Save);
        router.Host.Layout(W, H);
        ClickElement(router, Find<BackpackPopup>(router.Root)!.SaveButton!);
        Assert.Equal(new[] { piece }, router.Player!.GearFound);
        Assert.Equal(new[] { piece }, new PlayerStore(Path.Combine(_root, "here", "players")).Find("Tester")!.GearFound);
    });
}
