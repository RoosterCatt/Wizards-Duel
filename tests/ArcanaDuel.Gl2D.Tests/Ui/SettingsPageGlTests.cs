using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The settings (user, 2026-12-29): on the main screen, over any page without leaving it, with the sound, the speed, the helpers of a run and the Sandbox options.</summary>
[Collection("GlSounds")]
public class SettingsPageGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-settings-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { }
    }

    private AppRouter Router(bool title = true)
    {
        new Settings { LastPlayer = new PlayerStore(Path.Combine(folder, "players")).SignIn("Morgana", out _)!.Name }.Save(folder);
        var router = new AppRouter(folder, title) { DuelClock = () => now };
        Frame(router);
        return router;
    }

    private void Frame(AppRouter router)
    {
        now = now.AddMilliseconds(17);
        router.Tick(.017);
        router.Host.Layout(W, H);
        Draw2DSurface.RenderRgba(W, H, router.Render);
    }

    private void Click(AppRouter router, Element e)
    {
        Frame(router);
        var m = Seen.Middle(e);
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)m.X, (int)m.Y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)m.X, (int)m.Y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)m.X, (int)m.Y, Button: MouseButton.Left));
        Frame(router);
    }

    private void Press(AppRouter router, Key key)
    {
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));
        Frame(router);
    }

    private Settings Kept => Settings.Load(folder);

    [Fact]
    public void The_main_screen_has_a_Settings_board_and_the_way_back_is_the_main_screen()
    {
        var router = Router();
        var title = Assert.IsType<TitleScreen>(router.Current);
        Click(router, title.SettingsBoard);
        var page = router.SettingsPage!;
        Assert.Equal(OptionPages.GameTab, page.ShownTab);
        Assert.Equal(2, Seen.Parts(page).OfType<SoundButton>().Count());
        Press(router, Key.Escape);
        Assert.Null(router.SettingsPage);
        Assert.Same(title, router.Current);
        Press(router, Key.Enter);                          // the keys are with the page again
        Assert.Equal(AppRouter.Route.Modes, router.CurrentRoute);
    }

    [Fact]
    public void Unlock_everything_is_kept_with_the_player_and_goes_off_again()
    {
        Player Morgana() => new PlayerStore(Path.Combine(folder, "players")).Find("Morgana")!;
        var router = Router();
        router.OpenSettings();
        Click(router, router.SettingsPage!.SwitchPick("AllOpen", true));
        Assert.Equal((true, 5), (Morgana().AllOpen, Unlocks.Floors(Morgana()).Count));
        router.CloseSettings();
        router.OpenSettings();
        Click(router, router.SettingsPage!.SwitchPick("AllOpen", false));
        Assert.Equal((false, 1), (Morgana().AllOpen, Unlocks.Floors(Morgana()).Count));
    }

    [Fact]
    public void Monster_cards_are_the_starters_the_beaten_ones_and_with_the_switch_all()
    {
        var router = Router();
        var store = new PlayerStore(Path.Combine(folder, "players"));
        store.Beat(store.Find("Morgana")!, ["rogue.queen-spindle-silk"], out _);
        router.ShowLanes();                                         // reads the player again
        Assert.True(router.OwnsMonster(ArcanaDuel.Play.Lanes.LaneDeck.Starter().Monsters[0]));
        Assert.True(router.OwnsMonster("rogue.queen-spindle-silk"));
        Assert.False(router.OwnsMonster("rogue.grimble-drudge"));   // CONTROL: never beaten
        router.OpenSettings();
        Click(router, router.SettingsPage!.SwitchPick("AllOpen", true));
        Assert.True(router.OwnsMonster("rogue.grimble-drudge"));
        Click(router, router.SettingsPage!.SwitchPick("AllOpen", false));
        Assert.False(router.OwnsMonster("rogue.grimble-drudge"));
    }

    [Fact]
    public void Every_choice_is_kept_in_the_settings_file()
    {
        var router = Router();
        router.OpenSettings();
        Click(router, router.SettingsPage!.SpeedPick(PlaySpeed.Fast));
        Click(router, router.SettingsPage!.SwitchPick("AddWon", false));
        Click(router, router.SettingsPage!.SwitchPick("EquipGear", false));
        Click(router, router.SettingsPage!.SwitchPick("KeepCopy", true));
        Assert.Equal((PlaySpeed.Fast, false, false, true), (Kept.Speed, Kept.AddWonCardsToDeck, Kept.EquipNewGear, Kept.KeepRunSaveCopyAtEveryRewardPick));
        Click(router, router.SettingsPage!.RulesTab);
        Click(router, router.SettingsPage!.FastPick(true));
        Assert.True(Kept.Rules.FastPvP);
        Click(router, router.SettingsPage!.StatsTab);
        Assert.True(router.SettingsPage!.ShowingStats);
        Assert.Equal(PlaySpeed.Fast, Kept.Speed);
    }

    [Fact]
    public void F1_opens_and_closes_them_over_a_duel_which_waits_and_goes_on()
    {
        var router = Router(title: false);
        Press(router, Key.Enter);
        var duel = Assert.IsType<DuelScreen>(router.Current);
        for (int i = 0; i < 30; i++) Frame(router);
        Assert.False(duel.Paused);
        Press(router, Key.F1);
        Assert.NotNull(router.SettingsPage);
        Assert.Same(duel, router.Current);
        Assert.True(duel.Paused);
        router.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: 'l'));         // a letter for the duel is not heard there
        Click(router, router.SettingsPage!.SpeedPick(PlaySpeed.Instant));
        Assert.Equal((PlaySpeed.Instant, PlaySpeed.Instant), (duel.SpeedIs, Kept.Speed));
        Press(router, Key.F1);
        Assert.Null(router.SettingsPage);
        Assert.False(duel.Paused);
        Assert.Same(duel, router.Host.FocusedElement);
    }

    [Fact]
    public void A_page_below_that_takes_the_keys_does_not_hear_them()
    {
        var router = Router(title: false);
        Press(router, Key.Enter);
        var duel = Assert.IsType<DuelScreen>(router.Current);
        Press(router, Key.F1);
        router.Host.SetFocus(duel);                        // as a duel with others does when a round begins
        Press(router, Key.Escape);
        Assert.Null(router.SettingsPage);
        Assert.Same(duel, router.Current);
    }

    [Fact]
    public void A_guest_sees_the_rules_of_the_host_but_sets_the_own_speed()
    {
        var page = new RulesPage(new GameRules { FastPvP = true }, readOnly: true, all: new Settings(), tab: OptionPages.RulesTab);
        Settings? now = null;
        page.SettingChanged += change => now = change(new Settings());
        page.Changed += _ => Assert.Fail("a guest changed the rules");
        page.Heard(new Settings { Speed = PlaySpeed.Fast });
        Assert.True(page.Rules.FastPvP);
        page.ShowTab(OptionPages.GameTab);
        var host = new UiHost(UiFonts.Lato()) { Root = page };
        for (int i = 0; i < 2; i++) { host.Layout(W, H); Draw2DSurface.RenderRgba(W, H, host.Render); }
        var m = Seen.Middle(page.SpeedPick(PlaySpeed.Instant));
        foreach (var kind in new[] { WindowEventKind.MouseMove, WindowEventKind.MouseDown, WindowEventKind.MouseUp }) host.Dispatch(new WindowEvent(kind, (int)m.X, (int)m.Y, Button: MouseButton.Left));
        Assert.Equal(PlaySpeed.Instant, now!.Speed);
    }

    [Fact]
    public void A_duel_that_was_paused_before_stays_paused()
    {
        var router = Router(title: false);
        Press(router, Key.Enter);
        var duel = Assert.IsType<DuelScreen>(router.Current);
        for (int i = 0; i < 30; i++) Frame(router);
        duel.TogglePause();
        Press(router, Key.F1);
        Press(router, Key.F1);
        Assert.True(duel.Paused);
    }

    [Fact]
    public void The_page_below_hears_what_was_chosen_and_never_takes_the_keys()
    {
        var router = Router();
        var map = new RunMapPage(Runs.New(7, "fire", 2, SampleContent.StarterPack), PlaySpeed.Normal, SampleContent.StarterPack);
        router.Show(map);
        Frame(router);
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        Frame(router);
        router.OpenSettings();
        Click(router, router.SettingsPage!.SwitchPick("AddWon", false));
        for (int i = 0; i < 5; i++) Frame(router);
        for (var e = router.Host.FocusedElement; !ReferenceEquals(e, router.SettingsPage); e = e.Parent) Assert.NotNull(e);
        Press(router, Key.Escape);
        Assert.Same(map, router.Current);
        Assert.False(map.Popup!.AddWonToDeck);
    }

    [Fact]
    public void Another_page_below_leaves_them_open_and_a_duel_closes_them()
    {
        var router = Router();
        router.OpenSettings();
        router.Show(new SchoolsPage(50));
        Frame(router);
        Assert.NotNull(router.SettingsPage);
        Assert.Contains(router.SettingsPage, router.Root.Children);
        router.Show(new DuelScreen());
        Assert.Null(router.SettingsPage);
    }

    [Fact]
    public void The_duel_and_the_page_before_it_have_no_sliders_of_their_own()
    {
        var router = Router(title: false);
        Assert.Empty(Seen.Parts(router.Current).OfType<SoundButton>());
        Press(router, Key.Enter);
        Assert.IsType<DuelScreen>(router.Current);
        Assert.Empty(Seen.Parts(router.Current).OfType<SoundButton>());
        double loud = GlSounds.Volume;
        router.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: 'm'));         // the key still turns the sounds off and on
        Assert.Equal(0, GlSounds.Volume);
        router.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: 'm'));
        Assert.Equal(loud, GlSounds.Volume);
    }

    [Fact]
    public void In_the_new_look_the_cog_is_on_every_head_and_everything_has_its_room()
    {
        using var look = Seen.NewOne();
        var router = Router();
        router.Show(new SchoolsPage(50));
        Click(router, Seen.The(router.Root, "Cog"));
        foreach (int tab in new[] { OptionPages.GameTab, OptionPages.RulesTab, OptionPages.StatsTab })
            foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
            {
                router.SettingsPage!.ShowTab(tab);
                router.Host.Layout(w, h);
                Assert.Null(Seen.Part(router.SettingsPage!, "Cog"));
                Assert.Null(Seen.Part(router.SettingsPage!, "Menu"));
                Seen.EverythingHasItsRoom(router.SettingsPage!, w, h, $"settings tab {tab}");
            }
    }
}
