using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// [V11, user 2026-12-16] The Gl2D twin of the WPF <c>RandomSchoolScreenTests</c>. The solo run start page has a "Random" choice beside the seven schools. With it picked, the ROUTER (never the page)
/// turns the run's seed into a school with <see cref="Runs.RandomSchool"/> before <see cref="Runs.New"/>: deterministic, never the clock. The picked school is then plain on the start pack and on the
/// map. Every test has a CONTROL that fails if Random is hard-wired or a normal pick stops working.
/// </summary>
[Collection("GlSounds")]
public sealed class RandomSchoolGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-v11-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- the harness

    private static void Frame(UiHost host) => Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); });

    private static UiHost Mount(Element page)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host);
        return host;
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

    private static string[] Texts(Element root) => All<TextBlock>(root).Select(t => t.Text).ToArray();

    /// <summary>A router with Tester signed in, on the title, the speed Instant, and every run's seed from <paramref name="seed"/>.</summary>
    private AppRouter Router(string computer, Func<int> seed)
    {
        string at = Path.Combine(_root, computer);
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name }.Save(at);
        var router = new AppRouter(at, title: true) { HostPort = 0, NewRunSeed = seed };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = All<ActionButton>(router.Root).First(x => x.Text == text);
        Assert.True(b.IsEnabled, $"{text}: {b.ToolTip}");
        Click(router.Host, b);
    }

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        router.Host.Layout(W, H);
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    /// <summary>Title, Play, Roguelike, Go: the solo run start page.</summary>
    private static RunStartPage ToRunStart(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        return Expect<RunStartPage>(router, AppRouter.Route.RunStart);
    }

    /// <summary>A seed for each of three DIFFERENT schools (so the router tests can not pass with a school that is always the same), found through the Play rule itself.</summary>
    private static int[] SeedsOfThreeSchools() =>
        Enumerable.Range(1, 200).GroupBy(Runs.RandomSchool).Select(g => g.First()).Take(3).ToArray();

    private static string Name(string school) => Palette.SchoolName(school);

    // ---------------------------------------------------------------- the page

    [Fact]
    public void RunStart_OffersARandomChoice_BesideTheSevenSchools()
    {
        var page = new RunStartPage(0, null);
        var host = Mount(page);
        Assert.Equal("Random", page.RandomTile.Name);                              // a plain "Random" label, not a school
        Assert.Contains("Random", Texts(page));
        var tiles = All<SchoolTile>(page);
        Assert.Equal(8, tiles.Count);                                              // the seven and Random, in one row
        Assert.Same(page.RandomTile, tiles[^1]);                                   // Random last, right after the seven
        // CONTROL: the seven schools are still there, in order, and Random is not one of them.
        Assert.Equal(7, page.SchoolTiles.Count);
        Assert.Equal(Palette.SchoolOrder, page.SchoolTiles.Select(t => t.School).ToArray());
        Assert.Equal(Palette.SchoolOrder.Select(Name), page.SchoolTiles.Select(t => t.Tile.Name));
        Assert.DoesNotContain(page.SchoolTiles, t => ReferenceEquals(t.Tile, page.RandomTile));
        Assert.False(Palette.IsMainSchool(RunStartPage.RandomChoice));             // the sentinel is not a school: the router has to resolve it
        _ = host;
    }

    [Fact]
    public void RandomChoice_IsExclusiveWithTheSevenSchools_InTheHighlight()
    {
        var page = new RunStartPage(0, "ice");
        var host = Mount(page);
        int Lit() => page.SchoolTiles.Count(t => t.Tile.On) + (page.RandomTile.On ? 1 : 0);
        Assert.True(page.SchoolTiles.Single(t => t.School == "ice").Tile.On);
        Assert.False(page.RandomTile.On);                                          // CONTROL: Random is not lit until it is picked
        Assert.Equal(1, Lit());

        Click(host, page.RandomTile);                                              // a real click on the tile
        Assert.Equal(RunStartPage.RandomChoice, page.School);
        Assert.True(page.RandomTile.On);
        Assert.DoesNotContain(page.SchoolTiles, t => t.Tile.On);                   // none of the seven stays lit
        Assert.Equal(1, Lit());

        foreach (string school in Palette.SchoolOrder)                             // and back to every school: exactly one lit each time
        {
            page.ChooseSchool(school);
            Assert.False(page.RandomTile.On);
            Assert.Equal(school, Assert.Single(page.SchoolTiles, t => t.Tile.On).School);
            Assert.Equal(1, Lit());
        }

        page.ChooseSchool(RunStartPage.RandomChoice);
        page.ChooseSchool("not-a-school");                                         // CONTROL: anything else does nothing
        Assert.Equal(RunStartPage.RandomChoice, page.School);
        Assert.Equal(1, Lit());
    }

    [Fact]
    public void RandomThenStart_RaisesStartedWithTheSentinel_ANormalSchoolStillRaisesItself()
    {
        var page = new RunStartPage(0, "fire");
        var host = Mount(page);
        var started = new List<(string, int)>();
        page.Started += (s, f) => started.Add((s, f));

        Click(host, page.RandomTile);
        Click(host, page.StartButton);
        Assert.Equal(new[] { (RunStartPage.RandomChoice, 1) }, started);           // the page does NOT resolve it: the sentinel, not a school
        Assert.False(Palette.IsMainSchool(started[0].Item1));

        started.Clear();
        Click(host, page.SchoolTiles.Single(t => t.School == "ice").Tile);
        Click(host, page.StartButton);
        Assert.Equal(new[] { ("ice", 1) }, started);                               // CONTROL: a normal pick is carried as it was
    }

    // ---------------------------------------------------------------- the router

    [Fact]
    public void RandomStart_InTheRealRouter_GivesTheSchoolOfRunsRandomSchool_ForThatSeed()
    {
        var seeds = SeedsOfThreeSchools();
        Assert.Equal(3, seeds.Select(Runs.RandomSchool).Distinct().Count());       // the seeds really give three different schools
        var seen = new List<string>();
        foreach (int seed in seeds)
        {
            var router = Router($"seed{seed}", () => seed);
            var start = ToRunStart(router);
            Click(router.Host, start.RandomTile);
            ClickButton(router, "Start the run");
            Expect<RewardPickPage>(router, AppRouter.Route.RunReward);             // the start pack follows, as for every new run

            var run = router.CurrentRun!;
            Assert.Equal(Runs.RandomSchool(seed), run.School);                     // exactly what Play says for this seed
            Assert.Contains(run.School, Palette.SchoolOrder);                      // and a real one of the seven
            Assert.Equal(seed, run.Seed);                                          // the run is made from that same seed (the map too)
            seen.Add(run.School);
        }
        Assert.Equal(3, seen.Distinct().Count());                                  // CONTROL: the school follows the seed, it is not one fixed pick
    }

    [Fact]
    public void RandomStart_TakesTheSeedOnce_AndTheSameSeedAlwaysGivesTheSameSchool()
    {
        int calls = 0;
        var router = Router("once", () => 4000 + calls++);                         // every call would give a new number
        Click(router.Host, ToRunStart(router).RandomTile);
        ClickButton(router, "Start the run");
        var run = router.CurrentRun!;
        Assert.Equal(1, calls);                                                    // asked for once: the school and the run share one seed
        Assert.Equal(4000, run.Seed);
        Assert.Equal(Runs.RandomSchool(4000), run.School);

        var again = Router("twice", () => 4000);                                   // DETERMINISM: another router, the same seed
        Click(again.Host, ToRunStart(again).RandomTile);
        ClickButton(again, "Start the run");
        Assert.Equal(run.School, again.CurrentRun!.School);
        Assert.Equal(run.Map.Nodes.Select(n => (n.Id, n.Kind, n.Level)), again.CurrentRun!.Map.Nodes.Select(n => (n.Id, n.Kind, n.Level)));      // CONTROL: and the whole run is the same, so nothing else (the clock) came in
    }

    [Fact]
    public void ANormalSchool_StillStartsAsPicked_WhateverTheSeedWouldHaveRandomlyGiven()
    {
        int seed = Enumerable.Range(1, 200).First(s => Runs.RandomSchool(s) != "ice");
        var router = Router("normal", () => seed);
        ToRunStart(router).ChooseSchool("ice");
        ClickButton(router, "Start the run");
        Assert.Equal("ice", router.CurrentRun!.School);                            // CONTROL: Random is not hard-wired over a normal pick
        Assert.NotEqual(Runs.RandomSchool(seed), router.CurrentRun.School);        // (and this seed would have given another school)
    }

    [Fact]
    public void ThePickedSchool_IsShownPlainly_OnTheStartPackAndOnTheMap()
    {
        int seed = SeedsOfThreeSchools()[0];
        string school = Runs.RandomSchool(seed);
        string other = Palette.SchoolOrder.First(s => s != school);
        var router = Router("shown", () => seed);
        Click(router.Host, ToRunStart(router).RandomTile);
        ClickButton(router, "Start the run");

        var pack = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        Assert.Contains($"Your {Name(school)} wizard", Texts(pack));               // the start pack says which school came out
        Assert.DoesNotContain($"Your {Name(other)} wizard", Texts(pack));          // CONTROL: and it is this one, not another

        ClickButton(router, "Collection only");
        ClickButton(router, "Take them all");
        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.Contains($"{Name(school)} wizard", Texts(map));                     // the map names it too
        Assert.DoesNotContain($"{Name(other)} wizard", Texts(map));
    }
}
