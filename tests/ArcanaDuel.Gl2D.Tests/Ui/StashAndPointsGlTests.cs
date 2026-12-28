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

/// <summary>Items 10 and 11 on the OpenGL screens, the twin of the WPF <c>StashAndPointsScreenTests</c>: upgrades and stash gold on the start page, the stash of a bazaar, and what a run brings when it ends.</summary>
[Collection("GlSounds")]
public sealed class StashAndPointsGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-bank-" + Guid.NewGuid().ToString("N"));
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

    private static MapNode First(RogueRun run) => Runs.NextNodes(run)[0];
    private static void EnterNode(RunMapPage map, MapNode node) => map.Nodes.Single(n => n.Node.Id == node.Id).Element.Tap();
    private PlayerStore Store => new(Path.Combine(_root, "here", "players"));
    private Player Saved => Store.Find("Tester")!;

    /// <summary>Signed in with this many points and this much stash gold, on the page that starts a run.</summary>
    private RunStartPage StartWith(AppRouter router, int fights, int gold)
    {
        ToModes(router);
        Store.Add(Saved, RunRecord.Of(Runs.New(1, "ice", 1) with { Score = new PlayerScore(Fights: fights), Stashed = gold }, false, DateTime.UtcNow), out bool saved);
        Assert.True(saved);
        GoRogue(router);
        return Expect<RunStartPage>(router, AppRouter.Route.RunStart);
    }

    /// <summary>Takes the pack on show into the collection; gives how many cards it held.</summary>
    private static int TakePack(AppRouter router)
    {
        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        page.ChooseDestination(CardDestination.Collection);
        page.ChoosePackKind(Rewards.UniversalKind);             // nothing on a pack without a choice
        int cards = page.Cards.Count;
        ClickButton(router, "Take them all");
        return cards;
    }

    [Fact]
    public void Upgrades_and_gold_go_into_the_new_run_and_are_paid_when_it_is_saved() => Quiet(() =>
    {
        var router = Router();
        var start = StartWith(router, fights: 47, gold: 90);                    // 235 points
        Assert.Contains("You have 235 points", string.Join("\n", Seen.Words(start)));
        start.ChooseSchool("ice");
        start.UpgradesPanel.GearPick.Tap();              // a tap: a board gets its colours when drawn, and these tests only lay out
        start.UpgradesPanel.CardsPick.Tap();              // a tap: a board gets its colours when drawn, and these tests only lay out
        ClickElement(router, start.UpgradesPanel.GoldMore);
        ClickElement(router, start.UpgradesPanel.GoldMore);
        Assert.Equal(new RunUpgrades(true, true, 50), start.Upgrades);
        ClickButton(router, "Start the run");

        var gear = Expect<StartGearPage>(router, AppRouter.Route.RunReward);
        Assert.Equal(3, gear.Pieces.Count);
        string piece = gear.Pieces[1];
        ClickElement(router, gear.Takes[1]);
        int bought = TakePack(router);
        Assert.True(bought > 0);
        Assert.Equal((235, 90), (Saved.RunPoints, Saved.StashGold));            // nothing is paid yet
        Assert.False(router.Rogue.Exists("Tester"));
        int started = TakePack(router);
        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);

        Assert.Equal((35, 40), (Saved.RunPoints, Saved.StashGold));
        Assert.True(router.Rogue.TryLoad("Tester", out var run, out _));
        Assert.Equal((1, 50), (run!.Level, run.Gold));
        Assert.Contains(piece, run.GearWorn);                                   // a level 5 piece on a level 1 wizard
        Assert.Equal(bought + started, Runs.CardsOwned(run) - DeckRules.Count(run.Deck!, false) - DeckRules.Count(run.Deck!, true));          // beside the deck it starts with
        EnterNode(map, First(run));
        Assert.Equal(WizardLevels.Exact("ice", 1).Health + Pack.GearById(piece).MaxHealth, router.Session!.View.Player.MaxHealth);
    });

    [Fact]
    public void Leaving_before_the_run_is_saved_costs_nothing() => Quiet(() =>
    {
        var router = Router();
        var start = StartWith(router, fights: 20, gold: 60);
        start.UpgradesPanel.GearPick.Tap();              // a tap: a board gets its colours when drawn, and these tests only lay out
        ClickElement(router, start.UpgradesPanel.GoldMost);
        ClickButton(router, "Start the run");
        Expect<StartGearPage>(router, AppRouter.Route.RunReward);
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        Assert.IsNotType<StartGearPage>(router.Current);
        Assert.Equal((100, 60), (Saved.RunPoints, Saved.StashGold));
        Assert.False(router.Rogue.Exists("Tester"));
    });

    [Fact]
    public void Points_spent_by_another_open_game_stop_the_new_run() => Quiet(() =>
    {
        var router = Router();
        var start = StartWith(router, fights: 20, gold: 0);
        start.UpgradesPanel.CardsPick.Tap();              // a tap: a board gets its colours when drawn, and these tests only lay out
        ClickButton(router, "Start the run");
        TakePack(router);
        Store.Spend(Saved, new RunUpgrades(Cards: true), 1, out bool paid);
        Assert.True(paid);
        TakePack(router);
        Expect<RunStartPage>(router, AppRouter.Route.RunStart);
        Assert.Equal(0, Saved.RunPoints);
        Assert.False(router.Rogue.Exists("Tester"));
        Assert.Null(router.CurrentRun);
    });

    [Fact]
    public void The_start_page_refuses_what_the_player_can_not_pay()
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
        var fresh = new RunStartPage(0, null);
        fresh.Want(new RunUpgrades(Gear: true));
        Assert.True(fresh.Upgrades.IsNothing);
    }

    [Fact]
    public void A_bazaar_of_a_run_has_the_stash_and_a_page_without_one_has_not()
    {
        var node = new MapNode(40, 5, 2, EventKind.Bazaar, 12, Array.Empty<int>());
        var run = Runs.New(7, "fire", 1, Pack) with { Gold = 70, Stashed = 40 };
        var page = new RunEventPage(run, node, Pack, stash: true);
        page.ChooseBazaarTab("Stash");
        Assert.False(page.Button("StashBack")!.IsEnabled);
        page.PutInStash(50);
        Assert.Equal((20, 90), (page.Run.Gold, page.Run.Stashed));
        Assert.False(page.Button("StashPut_50")!.IsEnabled);
        Assert.True(page.Button("StashBack")!.IsEnabled);
        page.TakeBackStash();
        Assert.Equal((70, 40), (page.Run.Gold, page.Run.Stashed));
        page.PutInStash(30);
        StepResult? step = null;
        page.Finished += s => step = s;
        page.LeaveBazaar();
        Assert.Equal((40, 70), (step!.Run.Gold, step.Run.Stashed));
        Assert.DoesNotContain(new RunEventPage(run, node, Pack).ButtonIds, id => id.StartsWith("Stash", StringComparison.Ordinal) || id == "BazaarTab_Stash");
    }

    [Fact]
    public void A_fled_boss_is_not_beaten_and_waits_on_the_map() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var run = Runs.New(11, "fire", 1, Pack) with { Level = 45, Health = 1000 };
        while (First(run).Kind != EventKind.Boss) run = RunEvents.Finished(run, First(run));
        Assert.True(router.Rogue.Save("Tester", run));
        GoRogue(router);
        var boss = First(run);
        for (int attempt = 1; attempt <= 2; attempt++)                             // it can be fought again, and fled again
        {
            EnterNode(Expect<RunMapPage>(router, AppRouter.Route.RunMap), boss);
            Assert.Contains("boss stays", Expect<DuelScreen>(router, AppRouter.Route.Duel).FleeWords);
            router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
            Assert.True(Pump(router, () => router.CurrentRoute == AppRouter.Route.RunMap), "after the flee the map is shown");
            Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
            Assert.Equal(boss.Id, First(saved!).Id);
            Assert.Equal(attempt, saved!.FightTries[boss.Id]);                     // fresh dice each time
        }
        Assert.Equal((0, 0), (Saved.RogueFloorsCleared, router.CurrentRun!.Score.Total));
    });

    [Fact]
    public void A_flee_the_computer_is_slow_to_answer_still_ends_on_the_map() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var run = Runs.New(11, "fire", 1, Pack) with { Level = 45, Health = 1000 };
        while (First(run).Kind != EventKind.Boss) run = RunEvents.Finished(run, First(run));
        Assert.True(router.Rogue.Save("Tester", run));
        GoRogue(router);
        EnterNode(Expect<RunMapPage>(router, AppRouter.Route.RunMap), First(run));
        Expect<DuelScreen>(router, AppRouter.Route.Duel).FleeWait = TimeSpan.Zero;          // the end of the duel is never there in time
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        Assert.True(Pump(router, () => router.CurrentRoute == AppRouter.Route.RunMap), "after the flee the map is shown");
    });

    [Fact]
    public void A_lost_run_pays_its_points_and_its_stash_and_says_so() => Quiet(() =>
    {
        var router = Router();
        ToModes(router);
        var dying = Runs.New(11, "fire", 1) with { Health = 1, Gold = 33, Score = new PlayerScore(Fights: 3), Stashed = 80 };
        Assert.True(router.Rogue.Save("Tester", dying));
        GoRogue(router);
        EnterNode(Expect<RunMapPage>(router, AppRouter.Route.RunMap), First(dying));
        var session = router.Session!;
        Assert.True(Pump(router, () => { if (router.CurrentRoute == AppRouter.Route.RunOver) return true; if (session.IsChoosing) session.Pass(); return false; }), "the run is over");
        Assert.Equal(new[] { "You earned 15 points (score 3 x 5). You now have 15.", "80 gold went into your stash. It now holds 80." },
            Expect<RunOverPage>(router, AppRouter.Route.RunOver).BankLines);
        Assert.Equal((15, 80), (Saved.RunPoints, Saved.StashGold));             // the 33 in the purse are lost

        typeof(AppRouter).GetField("run", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(router, dying with { Seed = 12 });
        typeof(AppRouter).GetMethod("AbandonRun", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(router, null);
        Assert.Contains("You have 30 points", string.Join("\n", Seen.Words(Expect<RunStartPage>(router, AppRouter.Route.RunStart))));
        Assert.Equal((30, 160), (Saved.RunPoints, Saved.StashGold));            // a run ended from the backpack pays the same way
    });
}
