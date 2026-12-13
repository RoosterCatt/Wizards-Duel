using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// [U40, E2e] The WPF screens of the setting "Keep a copy of the run save at every reward pick" (OFF by default): the switch is in the backpack's Settings tab and is saved with the settings,
/// and the window writes a timestamped COPY of the run at each reward pick only when it is on, keeps the newest 20, and never touches the live save. The store's own rules are Play's
/// <c>RunSaveCopyTests</c>. Each window has a folder of its own under the temp folder; the settings are saved there, so these run from Bash.
/// </summary>
public sealed class RunSaveCopyScreenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-u40-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;
    private const string Kw = "life.kind-word";

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); } finally { Sketch.Answer = null; }
    });

    private static void Tap(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    private static void TapId(FrameworkElement page, string id)
    {
        Sta.Layout(page, 1280, 720);
        Tap(Sta.Descendants(page).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == id));
    }

    private MainWindow Open(bool keep)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        if (!File.Exists(Path.Combine(_root, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant, KeepRunSaveCopyAtEveryRewardPick = keep }.Save(_root);
        return new MainWindow(_root, title: false) { HostPort = 0, NewRunSeed = () => 11 };
    }

    private static T Page<T>(MainWindow window) where T : FrameworkElement
    {
        var page = Assert.IsType<T>(window.Content);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static void Press(MainWindow window, string id)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        var b = Sta.Descendants(page).OfType<ButtonBase>().Single(x => AutomationProperties.GetAutomationId(x) == id);
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    /// <summary>Signs in and starts a new storm run, stopping on the start pack (a reward pick of its own).</summary>
    private static RewardPickPage ToStartPack(MainWindow window)
    {
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
        Press(window, "SignIn");
        Press(window, "Menu");
        Press(window, "TitlePlay");
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Press(window, "ModesGo");
        Page<RunStartPage>(window).ChooseSchool("storm");
        Press(window, "RunStart");
        return Page<RewardPickPage>(window);
    }

    private static void TakeStartPack(MainWindow window)
    {
        Page<RewardPickPage>(window).ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");
        Page<RunMapPage>(window);
    }

    private static void ShowRewards(MainWindow window, int picks)
    {
        var card = Pack.Spell(Kw);
        var offers = Enumerable.Range(0, picks).Select(i => new RewardOffer(false, new[] { card }, i == 0 ? (int?)null : 6 + i)).ToList();
        window.GetType().GetMethod("ShowRewards", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object?[] { offers, 0 });
    }

    private string Players => Path.Combine(_root, "players");
    private string CopiesDir => Path.Combine(Players, RunStore.CopiesFolder);
    private string[] Copies() => Directory.Exists(CopiesDir) ? Directory.GetFiles(CopiesDir, "rogue-tester.*.json").Order(StringComparer.Ordinal).ToArray() : Array.Empty<string>();
    private static int KwIn(string file) => JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("collection").GetProperty(Kw).GetInt32();
    private int KwLive() => JsonDocument.Parse(File.ReadAllText(Path.Combine(Players, "rogue-tester.json"))).RootElement.GetProperty("collection").GetProperty(Kw).GetInt32();

    // ---- the Settings tab ----

    [Fact]
    public void BackpackSettings_HasTheCopySwitch_OffByDefault_AndEachButtonSaysWhatWasChosen() => Quiet(() =>
    {
        var popup = new BackpackPopup(Runs.New(5, "fire", 1, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack);
        Sta.Layout(popup, 1280, 720);
        Assert.Contains("Keep a copy of the run save at every reward pick", string.Join("|", Sta.Descendants(popup).OfType<TextBlock>().Select(t => t.Text)));
        Assert.False(popup.KeepRunSaveCopies);                                                              // OFF by default
        Assert.True(popup.AddWonToDeck);                                                                    // CONTROL: the switch beside it did not move
        var chosen = new List<bool>();
        popup.KeepCopyChosen += chosen.Add;
        TapId(popup, "BackpackKeepCopy_On");
        Assert.Equal(new[] { true }, chosen);
        Assert.True(popup.KeepRunSaveCopies);
        TapId(popup, "BackpackKeepCopy_Off");
        Assert.Equal(new[] { true, false }, chosen);
        Assert.False(popup.KeepRunSaveCopies);

        // CONTROL: a popup made with it on shows it on (the buttons follow the value).
        var on = new BackpackPopup(Runs.New(5, "fire", 1, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack, keepRunSaveCopies: true);
        Sta.Layout(on, 1280, 720);
        Assert.True(on.KeepRunSaveCopies);
    });

    [Fact]
    public void TheCopySwitch_IsSavedWithTheSettings_AndTheNextWindowStartsWithIt() => Quiet(() =>
    {
        var window = Open(keep: false);
        ToStartPack(window);
        TakeStartPack(window);
        var map = Page<RunMapPage>(window);
        Assert.False(Settings.Load(_root).KeepRunSaveCopyAtEveryRewardPick);                                // CONTROL: off before the tap
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        TapId(map, "BackpackKeepCopy_On");
        Assert.True(Settings.Load(_root).KeepRunSaveCopyAtEveryRewardPick);                                 // saved with the other settings at once
        Assert.True(Settings.Load(_root).AddWonCardsToDeck);                                                // and the other switch was not touched

        var again = Open(keep: false);                                                                      // a new window reads it back (the file is there, the argument is ignored)
        if (again.Content is SignInPage)
        {
            Sta.Descendants(Page<SignInPage>(again)).OfType<TextBox>().Single().Text = "Tester";
            Press(again, "SignIn");
        }
        Press(again, "Menu");
        Press(again, "TitlePlay");
        Page<ModesPage>(again).Select(GameModes.Roguelike);
        Press(again, "ModesGo");
        var map2 = Page<RunMapPage>(again);                                                                 // the saved run is taken up
        map2.OpenBackpack(BackpackPopup.Tab.Settings);
        Sta.Layout(map2, 1280, 720);
        Assert.True(map2.Popup!.KeepRunSaveCopies);
    });

    // ---- the window honours it ----

    [Fact]
    public void WithTheSettingOff_NoCopyIsEverWritten_AndTheLiveSaveIsCurrent() => Quiet(() =>
    {
        var window = Open(keep: false);
        ToStartPack(window);
        TakeStartPack(window);
        ShowRewards(window, 3);
        for (int i = 0; i < 3; i++) Press(window, "RewardTake_0");
        Page<RunMapPage>(window);

        Assert.False(Directory.Exists(CopiesDir));                                                          // nothing written: not even the folder
        Assert.Empty(Copies());
        Assert.Equal(1 + 3, KwIn(Path.Combine(Players, "rogue-tester.json")));                              // the live save holds the start pack + 3 picks (it is saved as before)
    });

    [Fact]
    public void WithTheSettingOn_EachRewardPickWritesOneCopy_EachHoldingTheRunAfterThatPick_AndTheLiveSaveIsOnlyWrittenByTheStep() => Quiet(() =>
    {
        var window = Open(keep: true);
        ToStartPack(window);
        Assert.Empty(Copies());                                                                             // nothing before a card is taken
        TakeStartPack(window);
        Assert.Single(Copies());                                                                            // the start pack is a reward pick: one copy
        Assert.Equal(1, KwIn(Copies()[0]));                                                                 // holding the run after it (one Kind Word)
        Assert.Equal(1, KwLive());                                                                          // the live save was written by the start step as before

        ShowRewards(window, 3);                                                                             // one step with three reward picks
        Press(window, "RewardTake_0");
        Assert.Equal(2, Copies().Length);                                                                   // one copy per pick ...
        Assert.Equal(2, KwIn(Copies()[1]));                                                                 // ... holding the run after THAT pick
        Assert.Equal(1, KwLive());                                                                          // the live save is not touched by a copy: still the start-pack state mid-step
        Press(window, "RewardTake_0");
        Press(window, "RewardTake_0");
        Page<RunMapPage>(window);
        Assert.Equal(new[] { 1, 2, 3, 4 }, Copies().Select(KwIn));                                          // 4 picks, 4 copies, in order
        Assert.Equal(4, KwLive());                                                                          // the step then saved the live run as before: always current
        Assert.Equal(KwLive(), KwIn(Copies()[^1]));                                                         // and the newest copy is that same run
        Assert.Single(Directory.GetFiles(Players, "rogue-*.json"));                                         // the copies are not among the live saves
    });

    [Fact]
    public void WithTheSettingOn_TheTwentyFirstCopyPrunes_AtMostTwentyRemain_TheOldestGone_TheNewestKept() => Quiet(() =>
    {
        var window = Open(keep: true);
        ToStartPack(window);
        TakeStartPack(window);                                                                              // copy 1 (one Kind Word)
        ShowRewards(window, 22);                                                                            // copies 2..23
        for (int i = 0; i < 22; i++) Press(window, "RewardTake_0");
        Page<RunMapPage>(window);

        var kept = Copies().Select(KwIn).ToArray();
        Assert.Equal(20, kept.Length);                                                                      // 23 picks, 20 copies remain
        Assert.DoesNotContain(1, kept);                                                                     // the oldest are gone
        Assert.DoesNotContain(2, kept);
        Assert.DoesNotContain(3, kept);
        Assert.Equal(Enumerable.Range(4, 20), kept);                                                        // the newest 20, in order
        Assert.Equal(23, kept[^1]);                                                                         // the newest is kept
        Assert.Equal(23, KwLive());                                                                         // the live save is current throughout
    });
}
