using System.IO;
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
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Update 0.8.4.1, campaign C1 "menus", the 2D game: Change player on the title screen (item 2), Sandbox Options in the lobby with the host editing
/// and a guest looking (item 3), the boss helpers and the lobby's computer wizards set by the host (item 11), and the list of boss fights (item 1).
/// Every test names its control. Tests that open windows save settings: run from the Bash tool, as the others do.
/// </summary>
public sealed class MenusC1Tests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-menus-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // ---------------------------------------------------------------- helpers (the same shapes as WindowTests)

    private static IEnumerable<T> All<T>(FrameworkElement page) where T : DependencyObject
    {
        page.UpdateLayout();
        return Sta.Descendants(page).OfType<T>();
    }

    private static string Id(DependencyObject e) => AutomationProperties.GetAutomationId(e);

    private static void Tap(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    private static void Click(FrameworkElement page, string id)
    {
        Sta.Layout(page, 1280, 720);
        var button = Sta.Descendants(page).OfType<ButtonBase>().Single(b => Id(b) == id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void TapId(FrameworkElement page, string id)
    {
        Sta.Layout(page, 1280, 720);
        Tap(Sta.Descendants(page).OfType<FrameworkElement>().Single(e => Id(e) == id));
    }

    private static void ClickSeat(FrameworkElement page, Seat seat)
    {
        Sta.Layout(page, 1280, 720);
        var circle = Sta.Descendants(page).OfType<CircleView>().Single();
        circle.FigureOf(seat).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
    }

    private MainWindow Open(string computer)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string folder = Path.Combine(_root, computer);
        if (!File.Exists(Path.Combine(folder, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        return new MainWindow(folder, title: false) { HostPort = 0 };
    }

    private static T Page<T>(MainWindow window) where T : FrameworkElement
    {
        var page = Assert.IsType<T>(window.Content);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static void Press(MainWindow window, string id) => Click((FrameworkElement)window.Content, id);

    /// <summary>A lobby opens on the modes page (0.8.4.2). Go on the Duel takes everybody to the duel page, where these tests carry on.</summary>
    private static void ToDuelPage(MainWindow host)
    {
        Page<ModesPage>(host);
        Press(host, "ModesGo");
        Page<LobbyScreen>(host);
    }

    /// <summary>The host takes the lobby to a mode: Back to the modes page when on another page, then the mode, then Go.</summary>
    private static void HostGoes(MainWindow host, string mode)
    {
        if (host.Content is not ModesPage) Press(host, "Back");
        TapOn(host, $"Mode_{mode}");
        Press(host, "ModesGo");
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(120));
    }

    /// <summary>Alone: from the start screen (or the modes page) on to the tournament setup, the way a player goes now.</summary>
    private static void ToTournament(MainWindow window)
    {
        if (window.Content is StartScreen) Press(window, "Back");
        TapOn(window, "Mode_tournament");
        Press(window, "ModesGo");
    }

    private static void TapOn(MainWindow window, string id)
    {
        TapId((FrameworkElement)window.Content, id);
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(120));
    }

    private static void SignIn(MainWindow window, string name)
    {
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = name;
        Press(window, "SignIn");
    }

    private static void ToOthers(MainWindow window)
    {
        Press(window, "Menu");
        Page<TitleScreen>(window);
        Press(window, "PlayWithOthers");
        Page<OthersPage>(window);
    }

    private (MainWindow Host, MainWindow Guest) JoinedLobby()
    {
        var (host, guest) = (Open("one"), Open("two"));
        SignIn(host, "RoosterCat");
        SignIn(guest, "Ben");
        ToOthers(host);
        Press(host, "OpenLobby");
        ToDuelPage(host);
        ToOthers(guest);
        Page<OthersPage>(guest).Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
        Press(guest, "Join");
        Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, Wait), "Ben is in the lobby");
        Assert.True(Sta.Pump(() => host.Lobby!.State.People.Count == 2, Wait), "the host sees Ben");
        return (host, guest);
    }

    private static HostLobby OpenHost(int side = 2)
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = side, Difficulty = Difficulty.Easy, PlayerSchool = "fire", Level = 20 }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    private static GuestLobby JoinAs(HostLobby host, string name, string? school)
    {
        var task = GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(Sta.Pump(() => task.IsCompleted, TimeSpan.FromSeconds(15)), "the guest joined");
        var (lobby, why) = task.Result;
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    // ---------------------------------------------------------------- item 2: Change player

    [Fact]
    public void Change_player_is_a_button_of_the_title_screen_and_the_start_screen_has_none() => Sta.Run(() =>
    {
        var title = new TitleScreen("0.8.4.1");
        Sta.Layout(title, 1280, 720);
        bool wanted = false;
        title.PlayerWanted += () => wanted = true;
        Assert.Contains(All<ButtonBase>(title), b => Id(b) == "ChangePlayer" && (string?)b.Content == "Change player");
        Click(title, "ChangePlayer");
        Assert.True(wanted);

        var player = new Player("RoosterCat", DateTime.UtcNow, Array.Empty<DuelRecord>());
        var start = new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 2 }, player, pack: Pack);
        Sta.Layout(start, 1280, 720);
        Assert.Contains(All<ButtonBase>(start), b => Id(b) == "Stats");              // CONTROL: the player's links are there, so the missing button is really gone
        Assert.DoesNotContain(All<ButtonBase>(start), b => Id(b) == "ChangePlayer");
    });

    // ---------------------------------------------------------------- item 3: Sandbox Options

    [Fact]
    public void The_title_screen_has_no_Sandbox_Options_and_the_start_screen_keeps_it() => Sta.Run(() =>
    {
        var title = new TitleScreen("0.8.4.1");
        Sta.Layout(title, 1280, 720);
        Assert.DoesNotContain(All<ButtonBase>(title), b => Id(b) == "TitleSandboxOptions" || (b.Content as string) == "Sandbox Options");
        Assert.Contains(All<ButtonBase>(title), b => Id(b) == "TitleSchools");        // CONTROL: the other main-screen buttons are still found by the same search

        var start = new StartScreen(new DuelChoices { PlayerSchool = "fire", SideSize = 2 }, pack: Pack);
        Sta.Layout(start, 1280, 720);
        bool wanted = false;
        start.RulesWanted += () => wanted = true;
        Click(start, "SandboxOptions");
        Assert.True(wanted);
    });

    [Fact]
    public void A_read_only_rules_page_shows_the_hosts_rules_and_changes_nothing() => Sta.Run(() =>
    {
        var theirs = new GameRules { PvPSeconds = 45, PvESeconds = 0, FastPvP = true, Stats = new WizardStats { Health = 120 } };

        void TapAll(RulesPage page)
        {
            Sta.Layout(page, 1280, 720);
            foreach (var pick in Sta.Descendants(page).OfType<StartScreen.PickButton>().ToArray()) Tap(pick);        // every second count, Fast PvP On and Off
            page.ShowTab(stats: true);
            Sta.Layout(page, 1280, 720);
            foreach (var stat in WizardStats.Sliders) { page.SliderFor(stat.Id).Nudge(2); page.SliderFor(stat.Id).Move(stat.Min); }
            page.ResetStats();
        }

        // Read only: the host's choices are shown, nothing a guest does changes them or raises Changed.
        var look = new RulesPage(theirs, readOnly: true);
        var changes = new List<GameRules>();
        look.Changed += changes.Add;
        Sta.Layout(look, 1280, 720);
        Assert.True(look.IsReadOnly);
        Assert.Contains(Sta.Descendants(look).OfType<TextBlock>(), t => Id(t) == "HostSetsThese" && t.Text.Contains("host", StringComparison.OrdinalIgnoreCase));
        Assert.True(Sta.Descendants(look).OfType<StartScreen.PickButton>().Single(p => Id(p) == "PvPSeconds45").On);           // it shows what the host chose
        TapAll(look);
        Assert.Empty(changes);
        Assert.Equal(theirs, look.Rules);
        Assert.Equal("120%", look.SliderFor("Health").Shown);

        // CONTROL: the same taps on an editable page DO change it and raise Changed (so the page above did not stay still by accident).
        var mine = new RulesPage(theirs);
        var edits = new List<GameRules>();
        mine.Changed += edits.Add;
        TapAll(mine);
        Assert.NotEmpty(edits);
        Assert.NotEqual(theirs, mine.Rules);
    });

    [Fact]
    public void In_the_lobby_the_host_edits_the_sandbox_options_and_the_guest_only_looks() => Sta.Run(() =>
    {
        var (host, guest) = JoinedLobby();
        var (hostLobby, guestLobby) = (host.Lobby!, guest.Lobby!);

        // The host: the same page as the duel screen's, editable; the lobby and its connection stay, and Back comes back to it.
        Press(host, "LobbySandboxOptions");
        Assert.False(Page<RulesPage>(host).IsReadOnly);
        Assert.Same(hostLobby, host.Lobby);
        TapOn(host, "PvPSeconds45");
        TapOn(host, "FastPvPOn");
        Assert.Equal((45, true), (hostLobby.State.Rules.PvPSeconds, hostLobby.State.Rules.FastPvP));
        Press(host, "Back");
        Page<LobbyScreen>(host);
        Assert.Same(hostLobby, host.Lobby);

        // The guest sees the host's rules in the same page, read-only.
        Assert.True(Sta.Pump(() => guestLobby.State.Rules is { PvPSeconds: 45, FastPvP: true }, Wait), "the rules travel to the guest");
        Press(guest, "LobbySandboxOptions");
        var look = Page<RulesPage>(guest);
        Assert.True(look.IsReadOnly);
        Assert.Equal((45, true), (look.Rules.PvPSeconds, look.Rules.FastPvP));
        TapOn(guest, "PvPSeconds10");
        TapOn(guest, "FastPvPOff");
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
        Assert.Equal((45, true), (look.Rules.PvPSeconds, look.Rules.FastPvP));                           // CONTROL: the guest's taps did nothing here...
        Assert.Equal((45, true), (hostLobby.State.Rules.PvPSeconds, hostLobby.State.Rules.FastPvP));     // ...and nothing reached the host
        Press(guest, "Back");
        Page<LobbyScreen>(guest);
        Assert.Same(guestLobby, guest.Lobby);

        // The host's page is saved as the host's own Sandbox Options too.
        host.SaveAndClose();
        guest.SaveAndClose();
        Assert.Equal((45, true), (Settings.Load(Path.Combine(_root, "one")).Rules.PvPSeconds, Settings.Load(Path.Combine(_root, "one")).Rules.FastPvP));
    });

    // ---------------------------------------------------------------- item 11: the boss helpers

    [Fact]
    public void The_boss_helpers_are_set_by_clicking_them_in_the_ring_and_reach_the_plan() => Sta.Run(() =>
    {
        var page = new BossPage(Pack, new BossChoices { School = "fire", Seed = 5 });
        Sta.Layout(page, 1280, 720);
        var panel = Sta.Descendants(page).OfType<ComputerPanel>().Single();
        Assert.Empty(panel.PlayPicks);                                             // the helpers always play well: no Gentle or Hard (DuelSetup ignores it for your own side)
        Assert.Equal(new Seat(0, 1), page.ChosenHelper);

        // Only a helper can be chosen: your own wizard and a boss do nothing.
        ClickSeat(page, new Seat(0, 2));
        Assert.Equal(new Seat(0, 2), page.ChosenHelper);
        ClickSeat(page, new Seat(0, 0));
        ClickSeat(page, new Seat(1, 3));
        Assert.Equal(new Seat(0, 2), page.ChosenHelper);                           // CONTROL: those clicks changed nothing, the earlier one did

        // School, then a deck of it.
        TapId(page, "ComputerStorm");
        var deck = panel.DeckChoices().Skip(1).First();
        deck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var set = Assert.Single(page.Choices().Helpers!);
        Assert.Equal((new Seat(0, 2), "storm"), (set.Seat, set.School));
        string deckId = AutomationProperties.GetAutomationId(deck)["ComputerDeck".Length..];
        Assert.Equal(deckId, set.Deck!.Id);

        // Another helper Random (a school and a deck drawn at the start): it sets nothing, so it is not in the choices.
        ClickSeat(page, new Seat(0, 3));
        TapId(page, "ComputerIce");
        Assert.Equal(2, page.Choices().Helpers!.Count);
        TapId(page, "ComputerRandom");
        Assert.Equal(new[] { new Seat(0, 2) }, page.Choices().Helpers!.Select(h => h.Seat));

        // What was set reaches the plan of the fight, and comes back when the page is built again from its choices (Play again, the decks).
        var choices = page.Choices() with { Seed = 5 };
        var plan = BossFights.PlanFor(Pack, choices);
        Assert.Equal(("storm", deckId), (plan.SideA[2].School, plan.SideA[2].Deck!.Id));
        var again = new BossPage(Pack, choices);
        Assert.Equal("storm", again.HelperAt(new Seat(0, 2)).School);
        Assert.Null(again.HelperAt(new Seat(0, 3)).School);
    });

    [Fact]
    public void A_boss_fight_is_reached_from_the_modes_pages_list_and_starts_with_the_helpers_that_were_set() => Sta.Run(() =>
    {
        var window = Open("here");
        SignIn(window, "RoosterCat");
        Page<StartScreen>(window);
        Press(window, "Back");                                           // the start screen's Back is the modes page
        TapOn(window, "Mode_bosses");
        Press(window, "ModesGo");
        Assert.True(Page<ModesPage>(window).BossListOpen);
        Press(window, "BossListChoose4v8");
        var page = Page<BossPage>(window);
        Assert.Equal(new Seat(0, 1), page.ChosenHelper);

        ClickSeat(page, new Seat(0, 2));
        TapOn(window, "ComputerStorm");
        ClickSeat(page, new Seat(0, 1));
        TapOn(window, "ComputerLife");
        Press(window, "BossFight");
        Assert.True(Sta.Pump(() => window.Session?.IsChoosing == true, TimeSpan.FromSeconds(30)));
        var plan = window.Session!.Plan;
        Assert.Equal(("life", "storm"), (plan.SideA[1].School, plan.SideA[2].School));
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}"), plan.SideB.Select(b => b.Character));
        window.SaveAndClose();
    });

    // ---------------------------------------------------------------- item 11: the lobby's computer wizards

    [Fact]
    public void The_host_sets_a_computer_wizard_in_the_lobby_and_a_guest_cannot() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = OpenHost(side: 2);
        using var guest = JoinAs(host, "Ben", "ice");
        Assert.True(Sta.Pump(() => host.State.People.Count == 2 && guest.State.People.Count == 2, Wait));
        Assert.Equal(new Seat(1, 0), guest.Me.Place);                              // the free places are (0, 1) and (1, 1)

        var page = new LobbyScreen(host, decks: null);
        Sta.Layout(page, 1280, 720);
        var guestPage = new LobbyScreen(guest);
        Sta.Layout(guestPage, 1280, 720);
        Assert.Equal(new[] { "SetComputer01", "SetComputer11" }, All<ButtonBase>(page).Select(Id).Where(i => i.StartsWith("SetComputer", StringComparison.Ordinal)).Order());
        Assert.DoesNotContain(All<ButtonBase>(guestPage), b => Id(b).StartsWith("SetComputer", StringComparison.Ordinal));      // CONTROL: the host's page has them, the guest's does not
        guestPage.EditComputer(new Seat(0, 1));
        Assert.Null(guestPage.EditingComputer);                                    // and a guest can not open the editor any other way

        // The host opens the editor for the place and sets a school, how it plays, a deck, then Random.
        Click(page, "SetComputer01");
        Assert.Equal(new Seat(0, 1), page.EditingComputer);
        TapId(page, "ComputerStorm");
        Assert.Equal(("storm", new Seat(0, 1)), (host.State.Computers![0].School, host.State.Computers[0].Seat));
        TapId(page, "ComputerMedium");
        Assert.Equal(Difficulty.Medium, host.State.Computers[0].Difficulty);
        var deck = page.ComputerEditor.DeckChoices().Skip(1).First();
        deck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.NotNull(host.State.Computers[0].Deck);
        page.Refresh();
        Assert.Contains(All<TextBlock>(page), t => t.Text == "Storm computer");

        // The guest sees what the host set.
        Assert.True(Sta.Pump(() => guest.State.Computers is { Count: 1 }, Wait), "the guest sees the computer");
        guestPage.Refresh();
        Assert.Contains(All<TextBlock>(guestPage), t => t.Text == "Storm computer");

        // Random clears the school and the deck (a deck belongs to its school), Hard off clears the rest: the place is as if never set.
        TapId(page, "ComputerRandom");
        Assert.Null(host.State.Computers![0].School);
        Assert.Null(host.State.Computers[0].Deck);
        TapId(page, "ComputerMedium");
        Assert.Null(host.State.Computers);

        // Somebody sits on the place while the host edits it: the editor closes.
        TapId(page, "ComputerFire");
        Assert.NotNull(host.State.Computers);
        guest.PickPlace(new Seat(0, 1));
        Assert.True(Sta.Pump(() => host.State.At(new Seat(0, 1)) is not null, Wait), "Ben sat down");
        page.Refresh();
        Assert.Null(page.EditingComputer);
        Click(page, "SetComputer11");
        Click(page, "ComputerDone");
        Assert.Null(page.EditingComputer);
    });

    /// <summary>On the page after layout (a page in a test has no window, so IsVisible is no use): drawn, and no parent collapsed.</summary>
    private static bool Laid(FrameworkElement e)
    {
        for (DependencyObject? at = e; at is not null; at = System.Windows.Media.VisualTreeHelper.GetParent(at))
            if (at is UIElement { Visibility: not Visibility.Visible }) return false;
        return e.ActualWidth > 0 && e.ActualHeight > 0;
    }

    [Fact]
    public void In_a_boss_lobby_the_computer_editor_offers_no_Gentle_or_Hard_and_in_a_duel_lobby_it_does() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = OpenHost(side: 2);
        var page = new LobbyScreen(host, decks: null);
        Sta.Layout(page, 1280, 720);
        page.EditComputer(new Seat(0, 1));
        Sta.Layout(page, 1280, 720);
        Assert.Equal(3, page.ComputerEditor.PlayPicks.Count);
        Assert.All(page.ComputerEditor.PlayPicks, p => Assert.True(Laid(p.Pick), "a duel lobby lets the host set how a computer plays"));      // CONTROL: the same editor shows them outside a boss fight

        // The lobby becomes a boss fight: the open editor loses Gentle and Hard (the helpers always play well), keeps the school and deck.
        host.SetBoss(BossMode.Standard);
        page.Refresh();
        Sta.Layout(page, 1280, 720);
        Assert.Equal(new Seat(0, 1), page.EditingComputer);
        Assert.All(page.ComputerEditor.PlayPicks, p => Assert.False(Laid(p.Pick), "the helpers of a boss fight have no play style to set"));
        Assert.Contains(Sta.Descendants(page).OfType<FrameworkElement>(), e => Id(e) == "ComputerStorm" && Laid(e));

        // And back to duels: they are there again.
        host.SetBoss(null);
        page.Refresh();
        Sta.Layout(page, 1280, 720);
        Assert.All(page.ComputerEditor.PlayPicks, p => Assert.True(Laid(p.Pick)));
    });

    // ---------------------------------------------------------------- item 1: the list of boss fights

    [Fact]
    public void The_list_of_boss_fights_shows_each_fight_with_its_eight_bosses() => Sta.Run(() =>
    {
        var list = new BossList(Pack, inLobby: false);
        Sta.Layout(list, 1280, 720);
        Assert.Equal(BossFights.List.Select(f => f.Id), list.Entries.Select(e => e.Fight.Id));
        Assert.Contains(All<TextBlock>(list), t => t.Text == BossFights.List[0].Title);
        Assert.Equal(8, All<Border>(list).Count(b => b.ToolTip is string tip && tip.EndsWith(" boss", StringComparison.Ordinal)));     // the eight medallions
        Assert.Empty(list.ModePicks);                                                                                                // the duel screen picks the mode on the boss page

        BossFightEntry? chosen = null;
        list.Chosen += (fight, _) => chosen = fight;
        list.Entries[0].Choose.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal("4v8", chosen?.Id);
    });
}
