using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// "All cards" in the online lobby (user, 2026-12-06): a board in the head of the lobby page, shared by the duel lobby and the tournament page, opens the same card page as the
/// main menu OVER the lobby. The lobby (and its connection) is not left or closed, Back returns to the same lobby page, and a duel that starts underneath is still shown.
/// Controls: the helpers that decide "the board is there" and "the lobby is still alive" are shown to fail when it is not so.
/// </summary>
public sealed class AllCardsLobbyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-allcards-" + Guid.NewGuid().ToString("N"));
    private const string AllCardsId = "LobbyAllCards";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // ---------------------------------------------------------------- helpers (the same shapes as WindowTests)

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

    private static ButtonBase ButtonById(MainWindow window, string automationId)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        return Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == automationId);
    }

    private static void Press(MainWindow window, string automationId)
    {
        var button = ButtonById(window, automationId);
        Assert.True(button.IsEnabled, $"{automationId}: {button.ToolTip}");
        if (button.Command is RoutedCommand command) command.Execute(button.CommandParameter, button);
        else button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    /// <summary>The Back board of the card page (it has no automation id; its words are all it has).</summary>
    private static void PressBack(MainWindow window)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        var back = Sta.Descendants(page).OfType<ButtonBase>().Single(b => b.Content is "Back");
        back.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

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

    private static void TapOn(MainWindow window, string automationId)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        var target = Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == automationId);
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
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

    /// <summary>A host with a guest in the lobby, both on the lobby page.</summary>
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

    /// <summary>The gate "the board is in the head": exactly one All cards board, and it is on.</summary>
    private static void AssertHasBoard(MainWindow window)
    {
        var button = ButtonById(window, AllCardsId);
        Assert.True(button.IsEnabled);
        Assert.Equal("All cards", button.Content);
    }

    /// <summary>The gate "the lobby is still alive": the very same lobby object is still the window's, and the other side is still connected.</summary>
    private static void AssertKept(MainWindow window, Lobby lobby, int people)
    {
        Assert.NotNull(window.Lobby);
        Assert.Same(lobby, window.Lobby);
        Assert.Equal(people, lobby.State.People.Count);
    }

    /// <summary>From the lobby (or tournament) page, over the cards and back, with the gate checked on every step.</summary>
    private static void CardsAndBack<TPage>(MainWindow window, MainWindow other, int people) where TPage : LobbyPage
    {
        var lobby = window.Lobby!;
        var page = Page<TPage>(window);
        AssertHasBoard(window);

        Press(window, AllCardsId);
        Page<CardPage>(window);                                  // the card page of the main menu, shown over the lobby
        AssertKept(window, lobby, people);
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(250));      // the pump goes on with the card page shown
        AssertKept(window, lobby, people);
        Assert.True(other.Lobby is not null && other.Lobby.State.People.Count == people, "the other side is still in the lobby");

        PressBack(window);
        Assert.Same(page, Page<TPage>(window));                  // the same lobby page, shown again
        AssertKept(window, lobby, people);
        AssertHasBoard(window);
    }

    // ---------------------------------------------------------------- the duel lobby

    [Fact]
    public void All_cards_in_the_duel_lobby_opens_the_cards_over_it_and_back_keeps_the_lobby_and_the_connection()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedLobby();
            try
            {
                CardsAndBack<LobbyScreen>(host, guest, 2);
                CardsAndBack<LobbyScreen>(guest, host, 2);

                // The connection really is alive: what the host sets reaches the guest after the trip over the cards.
                ((HostLobby)host.Lobby!).SetRules(DuelFormat.PvPAlternating, 2, difficulty: Difficulty.Medium);
                Assert.True(Sta.Pump(() => guest.Lobby!.State.SideSize == 2 && guest.Lobby.State.Format == DuelFormat.PvPAlternating, Wait), "the guest still hears the host");
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    [Fact]
    public void Looking_at_the_cards_does_not_change_whether_the_guest_is_ready()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedLobby();
            try
            {
                Press(guest, "Ready");
                Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Everybody is ready.", Wait), Page<LobbyScreen>(host).HintText);
                Press(guest, AllCardsId);
                Page<CardPage>(guest);
                Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
                Assert.True(guest.Lobby!.Me.Ready);                                     // the Decks board would have cleared it; the cards do not
                Assert.Equal("Everybody is ready.", Page<LobbyScreen>(host).HintText);   // and the host's lobby page (still shown) says so
                PressBack(guest);
                Page<LobbyScreen>(guest);
                Assert.True(guest.Lobby!.Me.Ready);
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    [Fact]
    public void A_duel_that_starts_while_the_cards_are_shown_is_shown_at_once()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedLobby();
            try
            {
                Press(guest, "Ready");
                Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Everybody is ready.", Wait), Page<LobbyScreen>(host).HintText);
                var lobby = guest.Lobby!;
                Press(guest, AllCardsId);
                Page<CardPage>(guest);

                Press(host, "StartDuel");                                                // the host starts it while the guest looks at the cards
                Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, Wait), "the duel is on both screens, the guest's from the cards");
                Assert.Same(lobby, guest.Lobby);                                         // the connection that the duel runs on was kept
                Assert.NotNull(guest.Session);
                Assert.Equal(("RoosterCat", "Ben"), (host.Session!.View.Player.Name, guest.Session!.View.Player.Name));
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    // ---------------------------------------------------------------- the tournament page

    [Fact]
    public void All_cards_on_the_tournament_page_opens_the_cards_over_it_and_back_keeps_the_lobby_and_the_connection()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedLobby();
            try
            {
                Page<LobbyScreen>(host);
                HostGoes(host, "tournament");
                Assert.True(Sta.Pump(() => host.Content is TournamentScreen && guest.Content is TournamentScreen, Wait), "both see the tournament");

                CardsAndBack<TournamentScreen>(host, guest, 2);
                CardsAndBack<TournamentScreen>(guest, host, 2);

                HostGoes(host, "duel");                                               // the host still leads the lobby after the trip
                Assert.True(Sta.Pump(() => host.Content is LobbyScreen && guest.Content is LobbyScreen, Wait), "and back to duels on both");
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    [Fact]
    public void A_tournament_alone_has_the_board_too_and_comes_back_to_itself()
    {
        Sta.Run(() =>
        {
            var window = Open("alone");
            SignIn(window, "RoosterCat");
            ToTournament(window);
            var lobby = window.Lobby!;
            Assert.True(lobby is HostLobby { IsAlone: true });
            var page = Page<TournamentScreen>(window);
            AssertHasBoard(window);
            Press(window, AllCardsId);
            Page<CardPage>(window);
            AssertKept(window, lobby, 1);
            PressBack(window);
            Assert.Same(page, Page<TournamentScreen>(window));
            AssertKept(window, lobby, 1);
            window.SaveAndClose();
        });
    }

    // ---------------------------------------------------------------- the way out of the cards by Create deck keeps the lobby too

    [Fact]
    public void Create_deck_from_the_cards_over_the_lobby_returns_to_the_cards_and_then_to_the_lobby()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedLobby();
            try
            {
                var lobby = host.Lobby!;
                var page = Page<LobbyScreen>(host);
                Press(host, AllCardsId);
                var create = Sta.Descendants(Page<CardPage>(host)).OfType<ButtonBase>().Single(b => b.Content is "Create deck");
                int decks = host.Decks!.HomeMade.Count;
                create.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Page<DeckEditor>(host);
                Assert.Equal(decks + 1, host.Decks.HomeMade.Count);                      // saved in the player's own book, as from the main menu
                AssertKept(host, lobby, 2);
                Press(host, "Done");
                Page<CardPage>(host);                                                    // back to the cards, not to the main menu
                PressBack(host);
                Assert.Same(page, Page<LobbyScreen>(host));                              // and from the cards, back to the lobby
                AssertKept(host, lobby, 2);
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    // ---------------------------------------------------------------- the main menu still opens the cards and goes back to the start screen

    [Fact]
    public void The_main_menus_All_cards_still_goes_back_to_the_start_screen()
    {
        Sta.Run(() =>
        {
            var window = Open("menu");
            SignIn(window, "RoosterCat");
            Page<StartScreen>(window);
            Press(window, "AllCards");
            Page<CardPage>(window);
            PressBack(window);
            Page<StartScreen>(window);
            Assert.Null(window.Lobby);
            window.SaveAndClose();
        });
    }

    // ---------------------------------------------------------------- controls: the gates fail when the thing they guard is not so

    [Fact]
    public void Control_the_board_gate_fails_on_a_page_that_has_no_All_cards_board()
    {
        Sta.Run(() =>
        {
            var window = Open("control-a");
            SignIn(window, "RoosterCat");
            Page<StartScreen>(window);                                                   // the start screen has its own AllCards, not the lobby head's
            Assert.ThrowsAny<Exception>(() => AssertHasBoard(window));
            window.SaveAndClose();
        });
    }

    [Fact]
    public void Control_the_alive_gate_fails_when_the_lobby_was_closed_on_the_way()
    {
        Sta.Run(() =>
        {
            var window = Open("control-b");
            SignIn(window, "RoosterCat");
            ToTournament(window);
            var lobby = window.Lobby!;
            AssertKept(window, lobby, 1);                                                // alive: the gate passes
            Press(window, "Back");                                                       // what a route that closes the lobby does (alone, Back leaves to the modes page)
            Assert.Null(window.Lobby);
            Assert.ThrowsAny<Exception>(() => AssertKept(window, lobby, 1));            // gone: the gate fails
            window.SaveAndClose();
        });
    }
}
