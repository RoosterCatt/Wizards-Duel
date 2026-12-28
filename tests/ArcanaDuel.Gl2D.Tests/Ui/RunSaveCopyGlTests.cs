using System.Reflection;
using System.Text.Json;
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
/// [U40, E2e] The Gl2D twin of the WPF <c>RunSaveCopyScreenTests</c>: the setting "Keep a copy of the run save at every reward pick" (OFF by default) in the backpack's Settings tab, saved with the settings,
/// and the router writing a timestamped COPY of the run at each reward pick only when it is on, keeping the newest 20, never touching the live save. The store's own rules are Play's
/// <c>RunSaveCopyTests</c>. Every router has a folder of its own under the temp folder; the settings are saved there, so these run from Bash (their own copy of the settings folder).
/// </summary>
[Collection("GlSounds")]
public sealed class RunSaveCopyGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private const string Kw = "life.kind-word";
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-u40-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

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

    private static string Words(Element e) => string.Join("|", Seen.Words(e));

    private AppRouter Router(string computer, bool keep = false, bool freshSettings = true)
    {
        string at = Path.Combine(_root, computer);
        if (freshSettings)
            new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name, KeepRunSaveCopyAtEveryRewardPick = keep }.Save(at);
        var router = new AppRouter(at, title: true) { DuelClock = () => _now, HostPort = 0, NewRunSeed = () => 11 };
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

    /// <summary>Opens the roguelike of the router: a new storm run stopping on the start pack, or the saved run's map.</summary>
    private static void ToRoguelike(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
    }

    private static void StartPackOnly(AppRouter router)
    {
        ToRoguelike(router);
        Expect<RunStartPage>(router, AppRouter.Route.RunStart).ChooseSchool("storm");
        ClickButton(router, "Start the run");
        Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
    }

    private static void TakeStartPack(AppRouter router)
    {
        ClickButton(router, "Collection only");
        ClickButton(router, "Take them all");
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    private static void ShowRewards(AppRouter router, int picks)
    {
        var card = Pack.Spell(Kw);
        var offers = Enumerable.Range(0, picks).Select(i => new RewardOffer(false, new[] { card }, i == 0 ? (int?)null : 6 + i)).ToList();
        router.GetType().GetMethod("ShowRewards", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(router, new object?[] { offers, 0 });
    }

    private static void TakeFirst(AppRouter router)
    {
        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        Click(router.Host, page.TakeButtons[0]);
    }

    private string Players(string computer) => Path.Combine(_root, computer, "players");
    private string CopiesDir(string computer) => Path.Combine(Players(computer), RunStore.CopiesFolder);
    private string[] Copies(string computer) =>
        Directory.Exists(CopiesDir(computer)) ? Directory.GetFiles(CopiesDir(computer), "rogue-tester.*.json").Order(StringComparer.Ordinal).ToArray() : Array.Empty<string>();
    private static int KwIn(string file) => JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("collection").GetProperty(Kw).GetInt32();
    private int KwLive(string computer) => KwIn(Path.Combine(Players(computer), "rogue-tester.json"));

    // ---- the Settings tab ----

    [Fact]
    public void BackpackSettings_HasTheCopySwitch_OffByDefault_AndEachButtonSaysWhatWasChosen()
    {
        var popup = new BackpackPopup(Runs.New(5, "fire", 1, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack);
        var host = Mount(popup);
        Assert.Contains(Seen.New ? "Keep a copy of every save" : "Keep a copy of the run save at every reward pick", Words(popup));
        Assert.False(popup.KeepRunSaveCopies);                                                        // OFF by default
        Assert.True(popup.KeepCopyButton(false).On());
        Assert.True(popup.AddWonToDeck);                                                              // CONTROL: the switch beside it did not move
        var chosen = new List<bool>();
        popup.KeepCopyChosen += chosen.Add;
        popup.KeepCopyButton(true).Tap();
        Assert.Equal(new[] { true }, chosen);
        Frame(host);
        Assert.True(popup.KeepRunSaveCopies);
        Assert.True(popup.KeepCopyButton(true).On());                                                   // the tab is drawn again with On picked
        Assert.False(popup.KeepCopyButton(false).On());
        popup.KeepCopyButton(false).Tap();
        Assert.Equal(new[] { true, false }, chosen);
        Assert.False(popup.KeepRunSaveCopies);

        // CONTROL: a popup made with it on shows it on (the buttons follow the value, they are not always "Off").
        var on = new BackpackPopup(Runs.New(5, "fire", 1, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack, keepRunSaveCopies: true);
        Mount(on);
        Assert.True(on.KeepRunSaveCopies);
        Assert.True(on.KeepCopyButton(true).On());
    }

    [Fact]
    public void TheCopySwitch_IsSavedWithTheSettings_AndTheNextRouterStartsWithIt()
    {
        var router = Router("here");
        StartPackOnly(router);
        TakeStartPack(router);
        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.False(Settings.Load(Path.Combine(_root, "here")).KeepRunSaveCopyAtEveryRewardPick);   // CONTROL: off before the tap
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        router.Host.Layout(W, H);
        map.Popup!.KeepCopyButton(true).Tap();
        Assert.True(Settings.Load(Path.Combine(_root, "here")).KeepRunSaveCopyAtEveryRewardPick);    // saved with the other settings at once
        Assert.True(Settings.Load(Path.Combine(_root, "here")).AddWonCardsToDeck);                   // and the other switch was not touched

        var again = Router("here", freshSettings: false);                                            // a new router on the same folder reads it back
        ToRoguelike(again);
        var map2 = Expect<RunMapPage>(again, AppRouter.Route.RunMap);                                // the saved run is taken up
        map2.OpenBackpack(BackpackPopup.Tab.Settings);
        again.Host.Layout(W, H);
        Assert.True(map2.Popup!.KeepRunSaveCopies);
    }

    // ---- the router honours it ----

    [Fact]
    public void WithTheSettingOff_NoCopyIsEverWritten_AndTheLiveSaveIsCurrent()
    {
        var router = Router("here", keep: false);
        StartPackOnly(router);
        TakeStartPack(router);
        ShowRewards(router, 3);
        for (int i = 0; i < 3; i++) TakeFirst(router);
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);

        Assert.False(Directory.Exists(CopiesDir("here")));                                           // nothing written: not even the folder
        Assert.Empty(Copies("here"));
        Assert.Equal(1 + 3, KwLive("here"));                                                         // the live save holds the start pack + 3 picks (saved as before)
    }

    [Fact]
    public void WithTheSettingOn_EachRewardPickWritesOneCopy_EachHoldingTheRunAfterThatPick_AndTheLiveSaveIsOnlyWrittenByTheStep()
    {
        var router = Router("here", keep: true);
        StartPackOnly(router);
        Assert.Empty(Copies("here"));                                                                // nothing before a card is taken
        TakeStartPack(router);
        Assert.Single(Copies("here"));                                                               // the start pack is a reward pick: one copy
        Assert.Equal(1, KwIn(Copies("here")[0]));                                                    // holding the run after it
        Assert.Equal(1, KwLive("here"));                                                             // the live save was written by the start step as before

        ShowRewards(router, 3);                                                                      // one step with three reward picks
        TakeFirst(router);
        Assert.Equal(2, Copies("here").Length);                                                      // one copy per pick ...
        Assert.Equal(2, KwIn(Copies("here")[1]));                                                    // ... holding the run after THAT pick
        Assert.Equal(1, KwLive("here"));                                                             // a copy does not touch the live save: still the start-pack state mid-step
        TakeFirst(router);
        TakeFirst(router);
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.Equal(new[] { 1, 2, 3, 4 }, Copies("here").Select(KwIn));                             // 4 picks, 4 copies, in order
        Assert.Equal(4, KwLive("here"));                                                             // the step then saved the live run as before: always current
        Assert.Equal(KwLive("here"), KwIn(Copies("here")[^1]));                                      // and the newest copy is that same run
        Assert.Single(Directory.GetFiles(Players("here"), "rogue-*.json"));                          // the copies are not among the live saves
    }

    [Fact]
    public void WithTheSettingOn_TheTwentyFirstCopyPrunes_AtMostTwentyRemain_TheOldestGone_TheNewestKept()
    {
        var router = Router("here", keep: true);
        StartPackOnly(router);
        TakeStartPack(router);                                                                       // copy 1 (one Kind Word)
        ShowRewards(router, 22);                                                                     // copies 2..23
        for (int i = 0; i < 22; i++) TakeFirst(router);
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);

        var kept = Copies("here").Select(KwIn).ToArray();
        Assert.Equal(20, kept.Length);                                                               // 23 picks, 20 copies remain
        Assert.DoesNotContain(1, kept);                                                              // the oldest are gone
        Assert.DoesNotContain(2, kept);
        Assert.DoesNotContain(3, kept);
        Assert.Equal(Enumerable.Range(4, 20), kept);                                                 // the newest 20, in order
        Assert.Equal(23, kept[^1]);                                                                  // the newest is kept
        Assert.Equal(23, KwLive("here"));                                                            // the live save is current throughout
    }
}
