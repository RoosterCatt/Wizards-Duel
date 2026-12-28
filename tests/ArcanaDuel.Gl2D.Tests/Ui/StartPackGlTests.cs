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

/// <summary>E3 W4 (0.8.4.3), the Gl2D twin of the WPF <c>StartPackScreenTests</c>. U21: a new run shows its START PACK (a pack offer with no kind choice, Kind Word last and once) BEFORE the
/// map, saves the run only when it is taken, and puts nothing but those cards in the collection. U20: a pack page names the real count of the pack on show, never a fixed number.</summary>
[Collection("GlSounds")]
public sealed class StartPackGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-w4-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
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
        void Walk(Element x) { if (x is T t) found.Add(t); foreach (var c in x.VisualChildren) Walk(c); }
        Walk(e);
        return found;
    }

    private AppRouter Router(bool addWon)
    {
        string at = Path.Combine(_root, "here");
        var s = new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name, AddWonCardsToDeck = addWon };
        s.Save(at);
        var router = new AppRouter(at, title: true) { HostPort = 0, NewRunSeed = () => 11 };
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

    private static void StartRunOnly(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        Expect<RunStartPage>(router, AppRouter.Route.RunStart).ChooseSchool("storm");
        ClickButton(router, "Start the run");
    }

    private static string[] Texts(Element root) => Seen.Words(root).ToArray();

    [Fact]
    public void ANewRun_ShowsTheStartPack_BeforeTheMap_WithKindWordLastAndOnce_AndNoKindChoice()
    {
        var router = Router(addWon: false);
        StartRunOnly(router);

        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);          // the start pack, not the map
        Assert.False(router.Rogue.Exists("Tester"));                                    // the run is saved when the pack is taken
        Assert.True(page.IsPack);
        Assert.Null(page.ChosenKind);                                                   // no kind choice on the start pack (U26 exception)

        var fresh = Runs.New(11, "storm", 1, Pack);
        var expected = Rewards.StartPack(fresh, Pack, RunSeeds.For(11, 1, 0, "start-pack")).Select(c => c.Id).ToArray();
        Assert.Equal(expected, page.Cards.Select(c => c.Id).ToArray());
        Assert.Equal(Rewards.KindWordId, page.Cards[^1].Id);
        Assert.Equal(1, page.Cards.Count(c => c.Id == Rewards.KindWordId));
        Assert.Equal(RunRewards.PackTitle(page.Cards.Count), page.Title);
        Assert.Empty(router.CurrentRun!.Collection);                                    // nothing owned until it is taken

        ClickButton(router, "Collection only");
        ClickButton(router, "Take them all");
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.True(router.Rogue.Exists("Tester"));
        var run = router.CurrentRun!;
        Assert.Equal(expected.Order().ToArray(), run.Collection.Keys.Order().ToArray());
        Assert.All(run.Collection, c => Assert.Equal(1 + DeckRules.Copies(run.Deck!, c.Key, false) + DeckRules.Copies(run.Deck!, c.Key, true), c.Value));      // one more than the deck has
        Assert.Equal(1, run.Collection[Rewards.KindWordId]);                            // CONTROL: exactly one Kind Word
    }

    [Fact]
    public void TheStartPackPage_OffersTheThreeDestinations_StartingAsTheSettingSays()
    {
        var router = Router(addWon: true);
        StartRunOnly(router);
        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        Assert.Equal(CardDestination.MainDeck, page.Destination);
        Assert.Equal(3, page.DestinationButtons.Count);
    }

    [Fact]
    public void APackPage_NamesTheRealCardCount_4ForAVictoryPack_5ForAFivePack_NotAFixedNumber()
    {
        var cards = Pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1).Take(5).ToArray();
        var five = new RewardPickPage(new RewardOffer(true, cards, null), 10);
        var four = new RewardPickPage(new RewardOffer(true, cards.Take(4).ToArray(), null), 10);
        var three = new RewardPickPage(new RewardOffer(true, cards.Take(3).ToArray(), null), 10);
        foreach (var p in new[] { five, four, three }) { var h = new UiHost(Fonts) { Root = p }; h.Layout(W, H); }
        Assert.Equal("A pack of 5 cards", five.Title);
        Assert.Equal("A pack of 4 cards", four.Title);
        Assert.Equal("A pack of 3 cards", three.Title);                                 // CONTROL: the number follows the pack
        Assert.Contains("A pack of 5 cards", Texts(five));
        Assert.Contains("A pack of 4 cards", Texts(four));
        Assert.DoesNotContain("A pack of 5 cards", Texts(four));
        if (!Seen.New) Assert.DoesNotContain("A pack of cards", Texts(five));                          // the old count-less title is gone
    }

    [Fact]
    public void AVictoryPackPage_NamesFour_WhateverKindIsChosen_AndNotAPick()
    {
        var run = Runs.New(7, "storm", 2, Pack);
        var node = run.Map.Nodes.First();
        var win = new StepResult(run, RunOver: false, OffersReward: true);
        RewardOffer? victory = null;
        for (int seed = 1; seed <= 400 && victory is null; seed++)
        {
            var r = run with { Seed = seed, Level = 60 };
            victory = RunRewards.For(node, win with { Run = r }, Pack).FirstOrDefault(o => o.IsPack && o.PackChoices is not null);
        }
        Assert.NotNull(victory);
        var page = new RewardPickPage(victory!, 60);
        Assert.Equal("A pack of 4 cards", page.Title);
        page.ChoosePackKind("universal");
        Assert.Equal(RunRewards.PackTitle(page.Cards.Count), page.Title);
        Assert.Equal("A pack of 4 cards", page.Title);
        var pick = new RewardPickPage(new RewardOffer(false, victory!.PackChoices![0].Cards, null), 60);
        Assert.Equal("Victory", pick.Title);                                            // CONTROL: a plain pick is no pack
    }
}
