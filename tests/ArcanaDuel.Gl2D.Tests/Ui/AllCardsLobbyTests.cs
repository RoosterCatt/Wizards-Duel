using System.Diagnostics;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// "All cards" in the online lobby (user, 2026-12-06), the Gl2D twin of the WPF tests: a board in the head of the lobby page (shared by the duel lobby and the tournament page) opens
/// the card page of the main menu OVER the lobby; the lobby and its connection are neither left nor closed, Back returns to the same lobby page, and a duel that starts underneath is
/// still shown. Driven through the real <see cref="AppRouter"/> (clicks, the 40 ms pump) with a host and a guest on localhost. Controls show the gates fail when it is not so.
/// </summary>
[Collection("GlSounds")]
public class AllCardsLobbyGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-allcards-" + Guid.NewGuid().ToString("N"));
    private readonly string guestFolder = Path.Combine(Path.GetTempPath(), "wd-allcards-g-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (string f in new[] { folder, guestFolder })
            try { if (Directory.Exists(f)) Directory.Delete(f, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- helpers (the same shapes as AppRouterRoutingTests)

    private AppRouter Router(string who, string at, bool title = true)
    {
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn(who, out _)!.Name }.Save(at);
        var router = new AppRouter(at, title) { DuelClock = () => now, HostPort = 0 };
        router.Host.Layout(W, H);
        return router;
    }

    private static T? Find<T>(Element e, Func<T, bool>? where = null) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Find(c, where) is { } hit) return hit;
        return null;
    }

    private static void ClickElement(AppRouter router, Element e)
    {
        router.Host.Layout(W, H);
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = Find<ActionButton>(router.Root, x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        ClickElement(router, b);
    }

    /// <summary>A tap on the mode's board of the modes page. A board gets its colours when it is drawn and these tests only lay out, so it is tapped, not clicked at a place
    /// (the same helper as ModesPageGlTests).</summary>
    private static void PickMode(AppRouter router, string id) =>
        ((ModesPage)router.Current).ModeButtons.Single(m => m.Mode.Id == id).Pick.Tap();

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private void Frame(AppRouter router, double seconds = 0.05)
    {
        now = now.AddMilliseconds(seconds * 1000);
        router.Tick(seconds);
        router.Host.Layout(W, H);
    }

    private bool Pump(Func<bool> until, double wallSeconds, params AppRouter[] routers)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > wallSeconds) return false;
            foreach (var r in routers) Frame(r);
            Thread.Sleep(5);
        }
        return true;
    }

    private (AppRouter Host, AppRouter Guest) InLobby()
    {
        var host = Router("Merlin", folder);
        var guest = Router("Ben", guestFolder);
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        ClickButton(host, "Go");              // 0.8.4.2: a lobby opens on the modes page; Go on the Duel takes everybody to the duel page
        Expect<LobbyScreen>(host, AppRouter.Route.Lobby);
        int port = ((HostLobby)host.Lobby!).Port;

        ClickButton(guest, "Play with others");
        var others = Expect<OthersPage>(guest, AppRouter.Route.Others);
        others.Address = $"127.0.0.1:{port}";
        ClickButton(guest, "Join");
        Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Lobby, 15, host, guest), $"the guest did not get into the lobby: {guest.CurrentRoute} {others.Problem}");
        Assert.True(Pump(() => host.Lobby!.State.People.Count == 2, 10, host, guest), "the host never saw Ben");
        return (host, guest);
    }

    /// <summary>The gate "the board is in the head": the page has its All cards board, and it is on.</summary>
    private static ActionButton AssertHasBoard(LobbyPage page)
    {
        var board = page.AllCardsButton;
        Assert.NotNull(board);
        Assert.Equal("All cards", board.Text);
        Assert.True(board.IsEnabled);
        return board;
    }

    /// <summary>The gate "the lobby is still alive": the very same lobby object is still the router's, and the people are still connected.</summary>
    private static void AssertKept(AppRouter router, Lobby lobby, int people)
    {
        Assert.NotNull(router.Lobby);
        Assert.Same(lobby, router.Lobby);
        Assert.Equal(people, lobby.State.People.Count);
    }

    /// <summary>From the lobby (or tournament) page, over the cards and back, the gate checked on every step.</summary>
    private void CardsAndBack<TPage>(AppRouter router, AppRouter other, AppRouter.Route route, int people) where TPage : LobbyPage
    {
        var lobby = router.Lobby!;
        var page = Expect<TPage>(router, route);
        ClickElement(router, AssertHasBoard(page));
        Expect<CardPage>(router, AppRouter.Route.Cards);        // the card page of the main menu, shown over the lobby
        AssertKept(router, lobby, people);
        for (int i = 0; i < 10; i++) Frame(router);              // the pump goes on with the card page shown
        AssertKept(router, lobby, people);
        Assert.True(other.Lobby is not null && other.Lobby.State.People.Count == people, "the other side is still in the lobby");

        ClickButton(router, "Back");
        Assert.Same(page, Expect<TPage>(router, route));        // the same lobby page, shown again
        AssertKept(router, lobby, people);
        AssertHasBoard(page);
    }

    // ---------------------------------------------------------------- the duel lobby

    [Fact]
    public void All_cards_in_the_duel_lobby_opens_the_cards_over_it_and_back_keeps_the_lobby_and_the_connection()
    {
        var (host, guest) = InLobby();
        try
        {
            CardsAndBack<LobbyScreen>(host, guest, AppRouter.Route.Lobby, 2);
            CardsAndBack<LobbyScreen>(guest, host, AppRouter.Route.Lobby, 2);

            // The connection really is alive: what the host sets reaches the guest after the trip over the cards.
            ((HostLobby)host.Lobby!).SetRules(DuelFormat.PvPAlternating, 2, difficulty: Difficulty.Medium);
            Assert.True(Pump(() => guest.Lobby!.State.SideSize == 2 && guest.Lobby.State.Format == DuelFormat.PvPAlternating, 10, host, guest), "the guest still hears the host");
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void Looking_at_the_cards_does_not_change_whether_the_guest_is_ready()
    {
        var (host, guest) = InLobby();
        try
        {
            guest.Lobby!.SetReady(true);
            Assert.True(Pump(() => host.Lobby!.State.People.Any(p => p.Name == "Ben" && p.Ready), 10, host, guest));
            ClickElement(guest, AssertHasBoard((LobbyScreen)guest.Current));
            Expect<CardPage>(guest, AppRouter.Route.Cards);
            for (int i = 0; i < 10; i++) { Frame(guest); Frame(host); }
            Assert.True(guest.Lobby.Me.Ready);                                           // the Decks board would have cleared it; the cards do not
            Assert.Contains(host.Lobby!.State.People, p => p.Name == "Ben" && p.Ready);  // and the host still sees it
            ClickButton(guest, "Back");
            Expect<LobbyScreen>(guest, AppRouter.Route.Lobby);
            Assert.True(guest.Lobby.Me.Ready);
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void A_duel_that_starts_while_the_cards_are_shown_is_shown_at_once()
    {
        var (host, guest) = InLobby();
        try
        {
            var lobby = (HostLobby)host.Lobby!;
            lobby.SetRules(DuelFormat.PvPAlternating, 1, difficulty: Difficulty.Medium);
            Assert.True(Pump(() => guest.Lobby!.State.SideSize == 1 && guest.Lobby.State.Format == DuelFormat.PvPAlternating, 10, host, guest));
            ((LobbyScreen)host.Current).PickSchool("fire");
            ((LobbyScreen)guest.Current).PickSchool("ice");
            guest.Lobby!.PickPlace(new Seat(1, 0));
            guest.Lobby.SetReady(true);
            Assert.True(Pump(() => lobby.State.WhyNotStart() is null, 10, host, guest), $"{lobby.State.WhyNotStart()}");

            var guestLobby = guest.Lobby;
            ClickElement(guest, AssertHasBoard((LobbyScreen)guest.Current));
            Expect<CardPage>(guest, AppRouter.Route.Cards);

            lobby.StartDuel();                                                            // the host starts it while the guest looks at the cards
            Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, 20, host, guest),
                $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");
            Assert.Same(guestLobby, guest.Lobby);                                         // the connection that the duel runs on was kept
            Assert.NotNull(guest.Session);
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    // ---------------------------------------------------------------- the tournament page

    [Fact]
    public void All_cards_on_the_tournament_page_opens_the_cards_over_it_and_back_keeps_the_lobby_and_the_connection()
    {
        var (host, guest) = InLobby();
        try
        {
            ((HostLobby)host.Lobby!).GoTo(LobbyStep.Tournament);                // 0.8.4.2: the page follows the host's step
            Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Tournament && host.CurrentRoute == AppRouter.Route.Tournament, 10, host, guest),
                $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");

            CardsAndBack<TournamentScreen>(host, guest, AppRouter.Route.Tournament, 2);
            CardsAndBack<TournamentScreen>(guest, host, AppRouter.Route.Tournament, 2);

            ((HostLobby)host.Lobby!).GoTo(LobbyStep.Duel);                                // the host still leads the lobby after the trip
            Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Lobby && host.CurrentRoute == AppRouter.Route.Lobby, 10, host, guest),
                $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void The_host_changing_the_mode_while_the_guest_looks_at_the_cards_brings_the_guest_back_to_the_right_page()
    {
        var (host, guest) = InLobby();
        try
        {
            var lobby = guest.Lobby!;
            ClickElement(guest, AssertHasBoard((LobbyScreen)guest.Current));
            Expect<CardPage>(guest, AppRouter.Route.Cards);
            ((HostLobby)host.Lobby!).GoTo(LobbyStep.Tournament);                // 0.8.4.2: the page follows the host's step
            Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Tournament && guest.Lobby!.State.Tournament is not null, 10, host, guest));
            Expect<CardPage>(guest, AppRouter.Route.Cards);                               // the cards stay shown
            ClickButton(guest, "Back");
            Expect<TournamentScreen>(guest, AppRouter.Route.Tournament);                  // the page that fits the lobby now
            AssertKept(guest, lobby, 2);
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void A_tournament_alone_has_the_board_too_and_comes_back_to_itself()
    {
        var router = Router("Merlin", folder, title: false);
        try
        {
            ClickButton(router, "Back");                // 0.8.4.2: Tournament is on the modes page now
            PickMode(router, "tournament");
            ClickButton(router, "Go");
            var page = Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
            var lobby = router.Lobby!;
            Assert.True(lobby is HostLobby { IsAlone: true });
            ClickElement(router, AssertHasBoard(page));
            Expect<CardPage>(router, AppRouter.Route.Cards);
            AssertKept(router, lobby, 1);
            ClickButton(router, "Back");
            Assert.Same(page, Expect<TournamentScreen>(router, AppRouter.Route.Tournament));
            AssertKept(router, lobby, 1);
        }
        finally { router.SaveAndClose(); }
    }

    // ---------------------------------------------------------------- Create deck from the cards over the lobby, and the main menu's own route

    [Fact]
    public void Create_deck_from_the_cards_over_the_lobby_returns_to_the_cards_and_then_to_the_lobby()
    {
        var (host, guest) = InLobby();
        try
        {
            var lobby = host.Lobby!;
            var page = (LobbyScreen)host.Current;
            ClickElement(host, AssertHasBoard(page));
            Expect<CardPage>(host, AppRouter.Route.Cards);
            int decks = host.Decks!.HomeMade.Count;
            ClickButton(host, "Create deck");
            Expect<DeckEditor>(host, AppRouter.Route.DeckEditor);
            Assert.Equal(decks + 1, host.Decks.HomeMade.Count);                           // saved in the player's own book, as from the main menu
            AssertKept(host, lobby, 2);
            ClickButton(host, "Done");
            Expect<CardPage>(host, AppRouter.Route.Cards);                                // back to the cards, not to the main menu
            ClickButton(host, "Back");
            Assert.Same(page, Expect<LobbyScreen>(host, AppRouter.Route.Lobby));          // and from the cards, back to the lobby
            AssertKept(host, lobby, 2);
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void The_main_menus_All_cards_still_goes_back_to_the_start_screen()
    {
        var router = Router("Merlin", folder, title: false);
        try
        {
            ClickButton(router, "All cards");
            Expect<CardPage>(router, AppRouter.Route.Cards);
            ClickButton(router, "Back");
            Expect<StartScreen>(router, AppRouter.Route.Start);
            Assert.Null(router.Lobby);
        }
        finally { router.SaveAndClose(); }
    }

    // ---------------------------------------------------------------- controls: the gates fail when the thing they guard is not so

    [Fact]
    public void Control_the_board_gate_fails_for_a_page_without_the_board()
    {
        var router = Router("Merlin", folder, title: false);
        try
        {
            ClickButton(router, "Back");                // 0.8.4.2: Tournament is on the modes page now
            PickMode(router, "tournament");
            ClickButton(router, "Go");
            var page = Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
            AssertHasBoard(page);                                                         // a real lobby page passes
            // A lobby page that never built its head has no board: the gate must not pass it.
            Assert.ThrowsAny<Exception>(() => AssertHasBoard(new HeadlessLobbyPage()));
        }
        finally { router.SaveAndClose(); }
    }

    [Fact]
    public void Control_the_alive_gate_fails_when_the_lobby_was_closed_on_the_way()
    {
        var router = Router("Merlin", folder, title: false);
        try
        {
            ClickButton(router, "Back");                // 0.8.4.2: Tournament is on the modes page now
            PickMode(router, "tournament");
            ClickButton(router, "Go");
            var lobby = router.Lobby!;
            AssertKept(router, lobby, 1);                                                 // alive: the gate passes
            ClickButton(router, "Back");                                                  // 0.8.4.2: the host's head board; alone it closes the lobby
            Assert.Null(router.Lobby);
            Assert.ThrowsAny<Exception>(() => AssertKept(router, lobby, 1));            // gone: the gate fails
        }
        finally { router.SaveAndClose(); }
    }

    /// <summary>A lobby page that has no head (so no All cards board): the control for the board gate.</summary>
    private sealed class HeadlessLobbyPage : LobbyPage
    {
        public override void Refresh() { }
        public override void TakeDecks() { }
    }
}
