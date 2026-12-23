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

/// <summary>[N-duel item 1] The roguelike screens count a try of a node as a fight starts and save it at once (<see cref="RogueRun.FightTries"/>). The real router is driven: a fight left by CLOSING the window leaves the
/// node unfinished on disk (the way the same fight came back with the same dice), and entering it again plays another seed; the Menu's Flee, by contrast, finishes the node (it can never be entered again).
/// The rules are Play's <c>FightTriesTests</c>. A router has a temp folder of its own; settings are saved there, so these run from Bash.</summary>
[Collection("GlSounds")]
public sealed class FightTriesGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-fighttries-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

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
        void Walk(Element x) { if (x is T t) found.Add(t); foreach (var c in x.VisualChildren) Walk(c); }
        Walk(e);
        return found;
    }

    private AppRouter Router(bool freshSettings = true)
    {
        string at = Path.Combine(_root, "here");
        if (freshSettings)
            new Settings { Speed = PlaySpeed.Normal, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name }.Save(at);
        var router = new AppRouter(at, title: true) { DuelClock = () => _now, HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = All<ActionButton>(router.Root).FirstOrDefault(x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        Click(router.Host, b);
    }

    /// <summary>Starts a new run (seed 11, ice) or takes up the saved one of the folder, and returns its map.</summary>
    private static RunMapPage RunMap(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Assert.IsType<ModesPage>(router.Current);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        if (router.CurrentRoute == AppRouter.Route.RunStart)
        {
            Assert.IsType<RunStartPage>(router.Current).ChooseSchool("ice");
            ClickButton(router, "Start the run");
            ClickButton(router, "Collection only");
            ClickButton(router, "Take them all");
        }
        router.Host.Layout(W, H);
        return Assert.IsType<RunMapPage>(router.Current);
    }

    private static void Frames(AppRouter router, int n)
    {
        for (int i = 0; i < n; i++) Draw2DSurface.RenderRgba(W, H, c => { router.Host.Layout(W, H); router.Host.Render(c); });
    }

    private RunStore Store => new(Path.Combine(_root, "here", "players"));

    private static int SeedOf(RogueRun run, MapNode node, string purpose) => RunSeeds.For(run.Seed, run.Arc, node.Id, purpose);

    [Fact]
    public void AFightLeftByClosingTheWindow_IsANewTryWithOtherDice_WhenTheRunIsPlayedAgain()
    {
        var router = Router();
        var map = RunMap(router);
        var run0 = router.CurrentRun!;
        var node = Runs.NextNodes(run0).First(n => n.Kind == EventKind.Duel);

        map.Enter(node.Id);                                                                  // the fight starts
        Frames(router, 30);
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        Assert.Equal(SeedOf(run0, node, "duel"), router.Session!.Plan.Seed);                  // the first try rolls exactly as before (byte-identical purpose "duel")
        int firstSeed = router.Session.Plan.Seed;
        router.SaveAndClose();                                                               // the window is closed mid-fight (a crash or a quit is the same: nothing finishes the step)

        Assert.True(Store.TryLoad("Tester", out var saved, out string? why), why);
        Assert.Equal(1, saved!.FightTries[node.Id]);                                         // the count was saved as the fight began
        Assert.DoesNotContain(node.Id, saved.Done);                                          // and the node is NOT finished: it is still a node the player can enter
        Assert.Contains(Runs.NextNodes(saved), n => n.Id == node.Id);

        var again = Router(freshSettings: false);                                            // the game is opened again, the run is continued
        var map2 = RunMap(again);
        Assert.Equal(1, again.CurrentRun!.FightTries[node.Id]);
        map2.Enter(node.Id);
        Frames(again, 30);
        Assert.Equal(AppRouter.Route.Duel, again.CurrentRoute);
        Assert.Equal(SeedOf(run0, node, "duel#1"), again.Session!.Plan.Seed);                 // the same node: other dice
        Assert.NotEqual(firstSeed, again.Session.Plan.Seed);
        Assert.Equal(2, again.CurrentRun!.FightTries[node.Id]);
    }

    /// <summary>Playtest of 0.8.4.4, bug 5: the badge and the plate trim are on the wizard in a fight of a run, as in an ordinary duel.</summary>
    [Fact]
    public void AFightShowsTheBadgeAndThePlateTrimOfThePlayer()
    {
        var store = new PlayerStore(Path.Combine(_root, "here", "players"));
        var player = store.SetRogueFloors(store.SignIn("Tester", out _)!, 5, out _);
        store.Dress(player, "rogue.run", new Dictionary<string, string> { ["ice"] = "look.run" }, out _);
        var router = Router();
        var map = RunMap(router);
        map.Enter(Runs.NextNodes(router.CurrentRun!).First(n => n.Kind == EventKind.Duel).Id);
        Frames(router, 3);
        var view = router.Session!.View;
        Assert.Equal(("Run Conqueror", "look.run"), (view.Player.Badge, view.Player.Look));
        Assert.All(view.Wizards.Where(w => !w.IsPlayer), w => Assert.Null(w.Badge));             // CONTROL
    }

    [Fact]
    public void FleeingByTheMenu_FinishesTheNode_SoItCanNeverBeEnteredAgain()
    {
        // CONTROL for the one above, MEASURED: the Menu's Flee is not the way the same fight came back. It finishes the node and saves it, so the fight cannot be entered twice.
        var router = Router();
        var map = RunMap(router);
        var node = Runs.NextNodes(router.CurrentRun!).First(n => n.Kind == EventKind.Duel);
        map.Enter(node.Id);
        Frames(router, 30);
        Sketch.Answer = _ => true;                                                           // "Flee"
        router.GoToMenu();
        Frames(router, 5);
        Assert.Equal(AppRouter.Route.RunMap, router.CurrentRoute);
        Assert.True(Store.TryLoad("Tester", out var saved, out string? why), why);
        Assert.Contains(node.Id, saved!.Done);
        Assert.DoesNotContain(Runs.NextNodes(saved), n => n.Id == node.Id);
    }
}
