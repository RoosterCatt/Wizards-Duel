using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>The settings of the Windows version (user, 2026-12-29), the twin of SettingsPageGlTests: on the main screen, over any page without leaving it.</summary>
public class SettingsPageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
    }

    private MainWindow Window(bool title = true)
    {
        new PlayerStore(Path.Combine(_folder, "players")).SignIn("Tester", out _);
        (new Settings() with { LastPlayer = "Tester" }).Save(_folder);
        return new MainWindow(_folder, title) { HostPort = 0 };
    }

    private Settings Kept => Settings.Load(_folder);

    /// <summary>Clicks a board of either look by its id.</summary>
    private static void Click(FrameworkElement page, string id)
    {
        Sta.Layout(page, 1280, 720);
        var part = Sta.Part(page, id) ?? throw new InvalidOperationException("no " + id);
        if (part is ButtonBase button) button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); else Sta.Tap(part);
        Sta.Layout(page, 1280, 720);
    }

    [Fact]
    public void Unlock_everything_is_kept_with_the_player_and_goes_off_again() => Sta.Run(() =>
    {
        Player Tester() => new PlayerStore(Path.Combine(_folder, "players")).Find("Tester")!;
        var window = Window();
        window.OpenSettings();
        Click(window.SettingsPage!, "SettingsAllOpen_On");
        Assert.Equal((true, 5), (Tester().AllOpen, Unlocks.Floors(Tester()).Count));
        window.CloseSettings();
        window.OpenSettings();
        Click(window.SettingsPage!, "SettingsAllOpen_Off");
        Assert.Equal((false, 1), (Tester().AllOpen, Unlocks.Floors(Tester()).Count));
        var nobody = new RulesPage(new GameRules(), all: new Settings(), tab: OptionPages.GameTab);        // CONTROL: nobody is signed in
        Sta.Layout(nobody, 1280, 720);
        Assert.Null(Sta.Part(nobody, "SettingsAllOpen_On"));
        Assert.NotNull(Sta.Part(nobody, "SettingsKeepCopy_On"));
    });

    [Fact]
    public void The_main_screen_has_a_Settings_board_and_every_choice_is_kept() => Sta.Run(() =>
    {
        var window = Window();
        var title = (FrameworkElement)window.Content;
        Click(title, "TitleSettings");
        var page = window.SettingsPage!;
        Assert.Equal(OptionPages.GameTab, page.ShownTab);
        Click(page, "SettingsSpeed_Fast");
        Click(page, "SettingsAddWon_Off");
        Click(page, "SettingsEquipGear_Off");
        Click(page, "SettingsKeepCopy_On");
        Assert.Equal((PlaySpeed.Fast, false, false, true), (Kept.Speed, Kept.AddWonCardsToDeck, Kept.EquipNewGear, Kept.KeepRunSaveCopyAtEveryRewardPick));
        page.ShowTab(OptionPages.RulesTab);
        Sta.Layout(page, 1280, 720);
        var gear = page.GearPick(false);
        if (gear is ButtonBase button) button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); else Sta.Tap(gear);
        Assert.False(Kept.Rules.Gear);
        Assert.Equal(PlaySpeed.Fast, Kept.Speed);
        Click(page, "Back");
        Assert.Null(window.SettingsPage);
        Assert.Same(title, window.Content);
        window.Close();
    });

    [Fact]
    public void Shown_over_a_page_they_have_the_keys_until_F1_closes_them() => Sta.Run(() =>
    {
        var window = Window();
        window.Show();
        window.UpdateLayout();
        var title = (FrameworkElement)window.Content;
        void F1()
        {
            var source = PresentationSource.FromVisual(window)!;
            window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.F1) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            window.UpdateLayout();
        }
        F1();
        var page = window.SettingsPage!;
        Assert.True(page.IsVisible);
        Assert.True(page.ActualWidth > 600);
        Assert.Same(title, window.Content);
        title.Focus();                                     // the page below can not take the keys
        Assert.False(title.IsKeyboardFocusWithin);
        F1();
        Assert.Null(window.SettingsPage);
        Assert.False(page.IsVisible);
        window.Close();
    });

    [Fact]
    public void A_duel_below_waits_goes_on_and_hears_the_speed() => Sta.Run(() =>
    {
        var window = Window(title: false);
        window.StartDuel(new DuelChoices { PlayerSchool = "fire", Level = 50, Seed = 3 });
        var duel = Assert.IsType<DuelScreen>(window.Content);
        Sta.Layout(duel, 1280, 720);
        Assert.Empty(Sta.Descendants(duel).OfType<SoundButton>());
        Assert.True(Sta.Pump(() => { if (!duel.Paused) duel.TogglePause(); return duel.Paused; }, TimeSpan.FromSeconds(10)));
        duel.TogglePause();
        Assert.False(duel.Paused);
        Click(duel, "Settings");
        Assert.True(duel.Paused);
        Click(window.SettingsPage!, "SettingsSpeed_Instant");
        Assert.Equal(PlaySpeed.Instant, Kept.Speed);
        window.CloseSettings();
        Assert.False(duel.Paused);
        Assert.Same(duel, window.Content);
        duel.Stop();
        window.Close();
    });

    [Fact]
    public void The_backpack_below_hears_what_was_chosen() => Sta.Run(() =>
    {
        var window = Window();
        var map = new RunMapPage(Runs.New(7, "fire", 2, SampleContent.StarterPack), PlaySpeed.Normal, SampleContent.StarterPack);
        window.Content = map;
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        Click(map, "BackpackSandbox");
        Assert.Equal(OptionPages.RulesTab, window.SettingsPage!.ShownTab);
        window.SettingsPage.ShowTab(OptionPages.GameTab);
        Click(window.SettingsPage, "SettingsAddWon_Off");
        Assert.False(map.Popup!.AddWonToDeck);
        window.Content = new SchoolsPage(50);
        Assert.NotNull(window.SettingsPage);
        window.Content = new DuelScreen();
        Assert.Null(window.SettingsPage);
        window.Close();
    });

    [Fact]
    public void In_the_new_look_the_cog_opens_them_and_everything_has_its_room() => Sta.Run(() =>
    {
        using var look = Sta.NewOne();
        var window = Window();
        var schools = new SchoolsPage(50);
        window.Content = schools;
        Click(schools, "Cog");
        var page = window.SettingsPage!;
        foreach (int tab in new[] { OptionPages.GameTab, OptionPages.RulesTab, OptionPages.StatsTab })
        {
            page.ShowTab(tab);
            Assert.Null(Sta.Part(page, "Cog"));
            foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
            {
                Sta.Layout(page, w, h);
                Sta.EverythingHasItsRoom(page, w, h, $"settings tab {tab}");
            }
        }
        window.Close();
    });
}
