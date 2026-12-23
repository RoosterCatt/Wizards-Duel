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

/// <summary>U36 (user 0.8.4.3), the Gl2D twin of the WPF <c>RewardDestinationChoiceTests</c>: every card reward page offers a 3-way destination — Collection only / Main deck / Treasure —
/// starting as the "Add won cards to my deck" setting says, choosing one does NOT change the setting, and a card that cannot reach the chosen pile stays in the collection and the page
/// says why. Settings are saved/loaded in the router's own folder, so these run from Bash.</summary>
[Collection("GlSounds")]
public sealed class RewardDestinationChoiceGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-u36-" + Guid.NewGuid().ToString("N"));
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

    private static void NewRun(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        if (router.CurrentRoute == AppRouter.Route.RunStart)
        {
            Expect<RunStartPage>(router, AppRouter.Route.RunStart).ChooseSchool("storm");
            ClickButton(router, "Start the run");
            // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only, and forget that place (it is remembered, WonCardsToDeck tests).
            ClickButton(router, "Collection only");
            ClickButton(router, "Take them all");
            var kept = typeof(AppRouter).GetField("settings", BindingFlags.Instance | BindingFlags.NonPublic)!;
            kept.SetValue(router, (Settings)kept.GetValue(router)! with { LastCardPlace = null });
        }
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    private static void ShowReward(AppRouter router, Spell card) =>
        router.GetType().GetMethod("ShowRewards", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(router, new object?[] { new List<RewardOffer> { new(false, new[] { card }, null) }, 0 });

    private static Spell KindWord => Pack.Spell("life.kind-word");

    [Theory]
    [InlineData(true, CardDestination.MainDeck)]
    [InlineData(false, CardDestination.Collection)]
    public void TheRewardPage_StartsAtTheSettingsDestination_AndShowsTheThreeChoices(bool setting, CardDestination start)
    {
        var router = Router(setting);
        NewRun(router);
        ShowReward(router, KindWord);
        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        Assert.Equal(start, page.Destination);
        Assert.Equal(3, page.DestinationButtons.Count);
    }

    [Theory]
    [InlineData(CardDestination.Collection, 0, 0)]
    [InlineData(CardDestination.MainDeck, 1, 0)]
    [InlineData(CardDestination.Treasure, 0, 1)]
    public void ChoosingADestination_RoutesTheTakenCard_AndNeverChangesTheSetting(CardDestination dest, int mainCopies, int treasureCopies)
    {
        var router = Router(addWon: true);
        NewRun(router);
        ShowReward(router, KindWord);
        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        Click(router.Host, page.DestinationButtons[dest]);
        Click(router.Host, page.TakeButtons[0]);

        var run = router.CurrentRun!;
        Assert.Equal(1 + 1, run.Collection.GetValueOrDefault(KindWord.Id));      // the card taken, plus the start pack's own Kind Word (U21)
        Assert.Equal(mainCopies, DeckRules.Copies(run.Deck!, KindWord.Id, false));
        Assert.Equal(treasureCopies, DeckRules.Copies(run.Deck!, KindWord.Id, true));
        Assert.True(Settings.Load(Path.Combine(_root, "here")).AddWonCardsToDeck);
    }

    [Fact]
    public void ACardThatDoesNotFitTheChosenPile_StaysInTheCollection_AndThePageSaysWhy()
    {
        var router = Router(addWon: true);
        NewRun(router);
        for (int i = 0; i < 4; i++)
        {
            ShowReward(router, KindWord);
            var p = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
            Click(router.Host, p.TakeButtons[0]);
            Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        }
        Assert.Equal(4, DeckRules.Copies(router.CurrentRun!.Deck!, KindWord.Id, false));

        ShowReward(router, KindWord);
        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        page.ChooseDestination(CardDestination.MainDeck);
        Assert.NotEqual("", page.WhyNote);
        Assert.Contains("collection", page.WhyNote);
        page.ChooseDestination(CardDestination.Collection);                 // CONTROL: fits the collection, no note
        Assert.Equal("", page.WhyNote);

        page.ChooseDestination(CardDestination.MainDeck);
        Click(router.Host, page.TakeButtons[0]);
        var run = router.CurrentRun!;
        Assert.Equal(5 + 1, run.Collection.GetValueOrDefault(KindWord.Id));      // owned five, plus the start pack's own Kind Word (U21)
        Assert.Equal(4, DeckRules.Copies(run.Deck!, KindWord.Id, false));
    }
}
