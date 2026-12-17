using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// [V11, user 2026-12-16] The solo run start page has a "Random" choice beside the seven schools. With it picked, the WINDOW (never the page) turns the run's seed into a school with
/// <see cref="Runs.RandomSchool"/> before <see cref="Runs.New"/>: deterministic, never the clock. The picked school is then plain on the start pack and on the map ("Your Fire wizard", "Fire wizard").
/// Every test has a CONTROL that fails if Random is hard-wired or a normal pick stops working.
/// </summary>
public sealed class RandomSchoolScreenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-v11-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private MainWindow Open(string computer, Func<int> seed)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string folder = Path.Combine(_root, computer);
        if (!File.Exists(Path.Combine(folder, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        return new MainWindow(folder, title: false) { HostPort = 0, NewRunSeed = seed };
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

    private static FrameworkElement ById(FrameworkElement page, string id) =>
        Sta.Descendants(page).OfType<FrameworkElement>().First(b => AutomationProperties.GetAutomationId(b) == id);

    private static string[] Texts(FrameworkElement page) => Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text).ToArray();

    /// <summary>Signed in, on the solo run start page.</summary>
    private static RunStartPage ToRunStart(MainWindow window)
    {
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
        Press(window, "SignIn");
        Press(window, "Menu");
        Press(window, "TitlePlay");
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Press(window, "ModesGo");
        return Page<RunStartPage>(window);
    }

    /// <summary>A seed for each of three DIFFERENT schools (so the window tests can not pass with a school that is always the same), found through the Play rule itself.</summary>
    private static int[] SeedsOfThreeSchools() =>
        Enumerable.Range(1, 200).GroupBy(Runs.RandomSchool).Select(g => g.First()).Take(3).ToArray();

    private static string Name(string school) => Palette.SchoolName(school);

    // ---- the page ----

    [Fact]
    public void RunStart_OffersARandomChoice_BesideTheSevenSchools() => Quiet(() =>
    {
        var page = new RunStartPage(0, null);
        Sta.Layout(page, 1280, 720);
        var random = ById(page, "RunSchool_random");
        Assert.Same(page.RandomTile, random);
        Assert.Equal("Random", AutomationProperties.GetName(random));              // a plain "Random" label, not a school
        Assert.Contains("Random", Texts(page));
        // CONTROL: the seven schools are still there, each with its own id, and Random is not one of them.
        Assert.Equal(7, page.SchoolTiles.Count);
        Assert.Equal(Palette.SchoolOrder, page.SchoolTiles.Select(t => t.School).ToArray());
        foreach (var (school, tile) in page.SchoolTiles) Assert.Same(tile, ById(page, $"RunSchool_{school}"));
        Assert.DoesNotContain(page.SchoolTiles, t => ReferenceEquals(t.Tile, page.RandomTile));
        Assert.False(Palette.IsMainSchool(RunStartPage.RandomChoice));             // the sentinel is not a school: the window has to resolve it
    });

    [Fact]
    public void RandomChoice_IsExclusiveWithTheSevenSchools_InTheHighlight() => Quiet(() =>
    {
        var page = new RunStartPage(0, "ice");
        Sta.Layout(page, 1280, 720);
        int Lit() => page.SchoolTiles.Count(t => t.Tile.On) + (page.RandomTile.On ? 1 : 0);
        Assert.True(page.SchoolTiles.Single(t => t.School == "ice").Tile.On);
        Assert.False(page.RandomTile.On);                                          // CONTROL: Random is not lit until it is picked
        Assert.Equal(1, Lit());

        Tap(page.RandomTile);                                                      // a real tap on the tile
        Assert.Equal(RunStartPage.RandomChoice, page.School);
        Assert.True(page.RandomTile.On);
        Assert.DoesNotContain(page.SchoolTiles, t => t.Tile.On);                    // none of the seven stays lit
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
    });

    [Fact]
    public void RandomThenStart_RaisesStartedWithTheSentinel_ANormalSchoolStillRaisesItself() => Quiet(() =>
    {
        var page = new RunStartPage(0, "fire");
        Sta.Layout(page, 1280, 720);
        var started = new List<(string, int)>();
        page.Started += (s, f) => started.Add((s, f));

        Tap(page.RandomTile);
        Button(page, "RunStart").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(new[] { (RunStartPage.RandomChoice, 1) }, started);           // the page does NOT resolve it: the sentinel, not a school
        Assert.False(Palette.IsMainSchool(started[0].Item1));

        started.Clear();
        Tap(page.SchoolTiles.Single(t => t.School == "ice").Tile);
        Button(page, "RunStart").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(new[] { ("ice", 1) }, started);                               // CONTROL: a normal pick is carried as it was
    });

    // ---- the window ----

    [Fact]
    public void RandomStart_InTheRealWindow_GivesTheSchoolOfRunsRandomSchool_ForThatSeed() => Quiet(() =>
    {
        var seeds = SeedsOfThreeSchools();
        Assert.Equal(3, seeds.Select(Runs.RandomSchool).Distinct().Count());       // the seeds really give three different schools
        var seen = new List<string>();
        foreach (int seed in seeds)
        {
            var window = Open($"seed{seed}", () => seed);
            var start = ToRunStart(window);
            Tap(start.RandomTile);
            Press(window, "RunStart");
            Page<RewardPickPage>(window);                                          // the start pack follows, as for every new run

            var run = window.CurrentRun!;
            string expected = Runs.RandomSchool(seed);
            Assert.Equal(expected, run.School);                                    // exactly what Play says for this seed
            Assert.Contains(run.School, Palette.SchoolOrder);                       // and a real one of the seven
            Assert.Equal(seed, run.Seed);                                          // the run is made from that same seed (the map too)
            seen.Add(run.School);
        }
        Assert.Equal(3, seen.Distinct().Count());                                  // CONTROL: the school follows the seed, it is not one fixed pick
    });

    [Fact]
    public void RandomStart_TakesTheSeedOnce_AndTheSameSeedAlwaysGivesTheSameSchool() => Quiet(() =>
    {
        int calls = 0;
        var window = Open("once", () => 4000 + calls++);                           // every call would give a new number
        var start = ToRunStart(window);
        Tap(start.RandomTile);
        Press(window, "RunStart");
        var run = window.CurrentRun!;
        Assert.Equal(1, calls);                                                    // asked for once: the school and the run share one seed
        Assert.Equal(4000, run.Seed);
        Assert.Equal(Runs.RandomSchool(4000), run.School);

        var again = Open("twice", () => 4000);                                     // DETERMINISM: another window, the same seed
        Tap(ToRunStart(again).RandomTile);
        Press(again, "RunStart");
        Assert.Equal(run.School, again.CurrentRun!.School);
        Assert.Equal(run.Map.Nodes.Select(n => (n.Id, n.Kind, n.Level)), again.CurrentRun!.Map.Nodes.Select(n => (n.Id, n.Kind, n.Level)));      // CONTROL: and the whole run is the same, so nothing else (the clock) came in
    });

    [Fact]
    public void ANormalSchool_StillStartsAsPicked_WhateverTheSeedWouldHaveRandomlyGiven() => Quiet(() =>
    {
        int seed = Enumerable.Range(1, 200).First(s => Runs.RandomSchool(s) != "ice");
        var window = Open("normal", () => seed);
        var start = ToRunStart(window);
        start.ChooseSchool("ice");
        Press(window, "RunStart");
        Assert.Equal("ice", window.CurrentRun!.School);                            // CONTROL: Random is not hard-wired over a normal pick
        Assert.NotEqual(Runs.RandomSchool(seed), window.CurrentRun.School);        // (and this seed would have given another school)
    });

    [Fact]
    public void ThePickedSchool_IsShownPlainly_OnTheStartPackAndOnTheMap() => Quiet(() =>
    {
        int seed = SeedsOfThreeSchools()[0];
        string school = Runs.RandomSchool(seed);
        string other = Palette.SchoolOrder.First(s => s != school);
        var window = Open("shown", () => seed);
        Tap(ToRunStart(window).RandomTile);
        Press(window, "RunStart");

        var pack = Page<RewardPickPage>(window);
        Assert.Contains($"Your {Name(school)} wizard", Texts(pack));               // the start pack says which school came out
        Assert.DoesNotContain($"Your {Name(other)} wizard", Texts(pack));          // CONTROL: and it is this one, not another

        pack.ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");
        var map = Page<RunMapPage>(window);
        Assert.Contains($"{Name(school)} wizard", Texts(map));                     // the map names it too
        Assert.DoesNotContain($"{Name(other)} wizard", Texts(map));
    });
}
