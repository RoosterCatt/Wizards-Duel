using System.Diagnostics;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The mode selection page (0.8.4.2, spec 5.3), the Gl2D twin of the WPF <c>ModesPageTests</c>: alone and in a lobby, the flow around it, and the preview pictures. Pages are built over
/// real lobbies on this computer; routers play through their own boards (clicks, the 40 ms pump) with a host and a guest on localhost. Each test has a CONTROL line that shows its check can tell.
/// </summary>
[Collection("GlSounds")]
public sealed class ModesPageGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-modes-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _open = new();
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- the harness (the same shapes as AllCardsLobbyGlTests)

    private AppRouter Router(string computer, string? who = "RoosterCat", bool title = true)
    {
        string at = Path.Combine(_root, computer);
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = who is null ? null : new PlayerStore(Path.Combine(at, "players")).SignIn(who, out _)!.Name }.Save(at);
        var router = new AppRouter(at, title) { DuelClock = () => _now, HostPort = 0 };
        router.Host.Layout(W, H);
        _routers.Add(router);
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

    /// <summary>A tap on the mode's board of the modes page (what a person does to look at a mode). A board gets its colours when it is drawn and these tests only lay out, so it is
    /// tapped, not clicked at a place: a board without its colours is nothing to hit.</summary>
    private static void PickMode(AppRouter router, string id) =>
        ((ModesPage)router.Current).ModeButtons.Single(m => m.Mode.Id == id).Pick.Tap();

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private void Frame(AppRouter router, double seconds = 0.05)
    {
        _now = _now.AddMilliseconds(seconds * 1000);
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

    private static bool Wait(Func<bool> until, double seconds = 10)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > seconds) return false;
            Thread.Sleep(5);
        }
        return true;
    }

    /// <summary>A host router with its lobby open (on the modes page) and a guest router joined to it.</summary>
    private (AppRouter Host, AppRouter Guest) Joined(string hostName = "RoosterCat", string guestName = "Ben")
    {
        var host = Router("one", hostName);
        var guest = Router("two", guestName);
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        Expect<ModesPage>(host, AppRouter.Route.Modes);
        Join(guest, host);
        return (host, guest);
    }

    private void Join(AppRouter guest, AppRouter host, params AppRouter[] also)
    {
        if (guest.CurrentRoute == AppRouter.Route.Title) ClickButton(guest, "Play with others");
        var others = Expect<OthersPage>(guest, AppRouter.Route.Others);
        others.Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
        ClickButton(guest, "Join");
        Assert.True(Pump(() => guest.Lobby is not null && guest.CurrentRoute != AppRouter.Route.Others, 15, new[] { host, guest }.Concat(also).ToArray()), $"the guest did not get into the lobby: {guest.CurrentRoute} {others.Problem}");
    }

    /// <summary>The host takes the lobby to a mode: Back to the modes page when on another page, then the mode, then Go.</summary>
    private void HostGoes(AppRouter host, string mode, params AppRouter[] also)
    {
        if (host.Current is not ModesPage)
            ClickButton(host, host.Current is LobbyScreen { OpenBossList: not null } ? "Close" : "Back");    // an open list of boss fights is closed first: that is Back
        PickMode(host, mode);
        ClickButton(host, "Go");
        Pump(() => false, 0.12, new[] { host }.Concat(also).ToArray());
    }

    private static HostLobby HostLobbyNamed(string name)
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    private HostLobby OpenHost(string name)
    {
        var lobby = HostLobbyNamed(name);
        _open.Add(lobby);
        return lobby;
    }

    private GuestLobby GuestOf(HostLobby host, string name, string? school = "storm")
    {
        var (lobby, why) = GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school).GetAwaiter().GetResult();
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private static UiHost Mount(Element page, int w = W, int h = H)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static void Click(UiHost host, Element e)
    {
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static ModesPerson Me => new("RoosterCat", "fire", "Bruised Battler", false, true);

    private static Point Middle(Element e)
    {
        var r = HoverTip.OnScreen(e);
        return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
    }

    // ---------------------------------------------------------------- the page

    [Fact]
    public void ModesPage_Solo_OwnPlateOnly_NoChat()
    {
        var page = new ModesPage(null, Me, Pack);
        Mount(page);
        Assert.Equal(new[] { "RoosterCat" }, page.PlayerNames);                                              // alone: your own plate only
        Assert.Contains(Seen.Words(page), t => t.EndsWith("Bruised Battler", StringComparison.Ordinal));                              // with the badge you wear
        Assert.Null(Find<ChatView>(page));                                                                    // and no chat
        Assert.Null(page.LobbyChat);
        Assert.Equal(new[] { "duel", "tournament", "bosses", "roguelike", "career" }, page.ModeButtons.Select(m => m.Mode.Id));
        Assert.StartsWith("Roguelike", Seen.Said(page.ModeButtons[3].Pick));

        // CONTROL: the same page over a real lobby has the chat and a plate for everybody, so the checks above can tell.
        var host = OpenHost("Zed");
        GuestOf(host, "Ben");
        Assert.True(Wait(() => host.State.People.Count == 2));
        var lobbyPage = new ModesPage(host, null, Pack);
        Mount(lobbyPage);
        Assert.NotNull(Find<ChatView>(lobbyPage));
        Assert.Equal(2, lobbyPage.PlayerNames.Count);
    }

    [Fact]
    public void ModesPage_Lobby_ChatAndPlates_HostFirst()
    {
        var host = OpenHost("Zed");                                // a name that sorts last: sorting by name would show it last
        var guests = new[] { "Cleo", "Ben", "Odo" }.Select(n => GuestOf(host, n)).ToArray();
        Assert.True(Wait(() => host.State.People.Count == 4));
        host.Say(ChatChannel.Lobby, "hello room");
        Assert.True(Wait(() => host.ChatHeard == 1));
        var page = new ModesPage(host, null, Pack);
        Mount(page);
        page.SyncChat();
        Mount(page);

        var expected = new[] { "Zed", "Cleo", "Ben", "Odo" };                                                 // host first, then the order they joined
        Assert.Equal(expected, page.PlayerNames);
        Assert.Equal(expected, host.State.People.Select(p => p.Name));                                        // as the state gives them: not re-sorted
        Assert.NotEqual(expected.Order(StringComparer.Ordinal), page.PlayerNames);                            // CONTROL: a sort by name would differ
        Assert.Contains(Seen.Words(page), t => t == "Host");                                         // the host is marked

        // The corners of a 1280 x 720 window: modes top left, players top right, chat bottom left (only with others), the picked mode's Go bottom right.
        var chat = page.LobbyChat!;
        var (modes, players, chatAt, go) = (Middle(page.ModeButtons[0].Pick), Middle(page.Plates[0]), Middle(chat), Middle(page.GoButton));
        Assert.True(modes.X < W / 2 && modes.Y < H / 2, $"modes at {modes}");
        Assert.True((Seen.New ? HoverTip.OnScreen(page.Plates[0]).Left >= HoverTip.OnScreen(page.ModeButtons[0].Pick).Right : players.X > W / 2) && players.Y < H / 2, $"players at {players}");
        Assert.True(chatAt.X < W / 2 && chatAt.Y > H / 2, $"chat at {chatAt}");
        Assert.True(go.X > W / 2 && go.Y > H / 2, $"go at {go}");
        if (!NewLook.On)
        {
            var (picture, sheet) = (HoverTip.OnScreen(page.PictureBox), HoverTip.OnScreen(BoxOf(page.PictureBox)));      // the picture of the corner lies inside its sheet, also in the short lobby corner
            Assert.True(picture.X >= sheet.X - 1 && picture.Y >= sheet.Y - 1 && picture.Right <= sheet.Right + 1 && picture.Bottom <= sheet.Bottom + 1, $"picture {picture} sticks out of its sheet {sheet}");
        }
        Assert.Contains("Zed: hello room", chat.Shown);                                                       // the chat shows the lobby's lines
        Assert.True(chat.CanWrite);

        // CONTROL: a guest's page lists the same people in the same order and has the same chat.
        var guestPage = new ModesPage(guests[1], null, Pack);
        Mount(guestPage);
        Assert.True(Wait(() => guests[1].State.People.Count == 4));
        guestPage.Refresh();
        Assert.Equal(expected, guestPage.PlayerNames);
        Assert.NotNull(guestPage.LobbyChat);
    }

    [Fact]
    public void Sixteen_people_all_have_a_plate_host_first()
    {
        var host = OpenHost("Zed");
        foreach (var n in Enumerable.Range(1, 15)) GuestOf(host, $"G{n:00}");
        Assert.True(Wait(() => host.State.People.Count == 16));
        var page = new ModesPage(host, null, Pack);
        foreach (var (w, h) in new[] { (960, 600), (1280, 720), (2560, 1040) })
        {
            Mount(page, w, h);
            Assert.Equal(16, page.Plates.Count);
            Assert.Equal("Zed", page.PlayerNames[0]);
            Assert.Equal(16, page.PlayerNames.Count);
            for (int i = 0; i < page.Plates.Count; i++)                                                   // none lies over another (a collapsed column would stack three in one place)
                for (int j = i + 1; j < page.Plates.Count; j++)
                {
                    var (a, b) = (HoverTip.OnScreen(page.Plates[i]), HoverTip.OnScreen(page.Plates[j]));
                    Assert.False(a.X < b.Right - 1 && b.X < a.Right - 1 && a.Y < b.Bottom - 1 && b.Y < a.Bottom - 1, $"plates {i + 1} and {j + 1} overlap in {w}x{h}: {a} and {b}");
                }
            // Nothing is cut off and nothing is tiny: every plate lies inside the window, and the shrinking leaves them readable.
            foreach (var p in page.Plates)
            {
                var at = HoverTip.OnScreen(p);
                Assert.True(at.X >= 0 && at.Y >= 0 && at.Right <= w && at.Bottom <= h, $"plate at {at} in {w}x{h}");
                Assert.True(at.Height >= 24, $"a plate only {at.Height} tall in {w}x{h}");
                if (NewLook.On) continue;                                                                       // no part of its own is the board there: the paper holds the plates
                var box = HoverTip.OnScreen(BoxOf(p));                                                         // and lies inside the framed board of the players, not over its edge
                Assert.True(at.X >= box.X - 1 && at.Y >= box.Y - 1 && at.Right <= box.Right + 1 && at.Bottom <= box.Bottom + 1, $"plate at {at} sticks out of its board {box} in {w}x{h}");
            }
        }
        if (!NewLook.On) Assert.True(page.PlatesScale > 0.5, $"the plates were shrunk to {page.PlatesScale}");
    }

    [Fact]
    public void Roguelike_StartableSolo_AndStartableInLobby()
    {
        // Alone (C5): the preview and the text show, and the Go starts it.
        var solo = new ModesPage(null, Me, Pack);
        var ui = Mount(solo);
        var started = new List<string>();
        solo.GoWanted += m => started.Add(m.Id);
        solo.Select(GameModes.Roguelike);
        Frame(ui);
        Assert.Equal("Roguelike", solo.CornerTitle);
        if (!NewLook.On) Assert.Equal("mode.roguelike", solo.PictureId);                                                      // the picture really drawn
        Assert.NotEmpty(solo.AboutLines);
        Assert.True(solo.GoButton.IsEnabled);
        Assert.Equal("", solo.Note);
        Assert.Equal(1, solo.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Opacity);
        Assert.True(solo.IsAvailable(GameModes.Roguelike));        // not greyed in the list
        Click(ui, solo.GoButton);
        Assert.Equal(new[] { "roguelike" }, started);

        // With a saved run the same Go says "Continue run"; the other modes keep "Go". CONTROL: without a saved run it says "Go".
        Assert.Equal("Go", solo.GoButton.Text);
        var saved = new ModesPage(null, Me, Pack, runSaved: true);
        var savedUi = Mount(saved);
        saved.Select(GameModes.Roguelike);
        Frame(savedUi);
        Assert.Equal("Continue run", saved.GoButton.Text);
        saved.Select(GameModes.Duel);
        Frame(savedUi);
        Assert.Equal("Go", saved.GoButton.Text);

        // In a lobby (E9, P5c): the plain name "Roguelike" (no "coming soon"), not greyed, and the host's Go is ON; it asks the router to take everybody to the roguelike page.
        var host = OpenHost("Zed");
        var lobby = new ModesPage(host, null, Pack);
        var lobbyUi = Mount(lobby);
        var (_, pick) = lobby.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike);
        Assert.StartsWith("Roguelike", Seen.Said(pick));
        Assert.Equal(1, pick.Opacity);
        Assert.True(lobby.IsAvailable(GameModes.Roguelike));
        lobby.Select(GameModes.Roguelike);
        Frame(lobbyUi);
        Assert.Equal("Roguelike", lobby.CornerTitle);
        Assert.True(lobby.GoButton.IsEnabled);
        Assert.Equal("", lobby.Note);
        if (!NewLook.On) Assert.Equal("mode.roguelike", lobby.PictureId);                                                    // the preview and the text still show
        Assert.NotEmpty(lobby.AboutLines);
        var wanted = new List<string>();
        lobby.GoWanted += m => wanted.Add(m.Id);
        Click(lobbyUi, lobby.GoButton);
        Assert.Equal(new[] { GameModes.Roguelike }, wanted);
        // And the host's own page of the lobby follows: GoTo(Roguelike) puts everybody on the roguelike step, in the competitive pick (what the router does for that Go).
        host.GoTo(LobbyStep.Roguelike);
        Assert.Equal(LobbyStep.Roguelike, host.State.Step);
        Assert.Equal(RoguelikeMode.Competitive, host.State.Roguelike);
        // CONTROL: the Duel of the same lobby can be started by the host, and shows its plain name.
        lobby.Select(GameModes.Duel);
        Frame(lobbyUi);
        Assert.True(lobby.GoButton.IsEnabled);
        Assert.StartsWith("Duel", Seen.Said(lobby.ModeButtons[0].Pick));
    }

    [Fact]
    public void A_guest_can_look_at_every_mode_but_only_the_hosts_Go_moves_anybody()
    {
        var host = OpenHost("Zed");
        var ben = GuestOf(host, "Ben");
        Assert.True(Wait(() => ben.State.People.Count == 2));
        var page = new ModesPage(ben, null, Pack);
        var ui = Mount(page);
        bool went = false;
        page.GoWanted += _ => went = true;
        Click(ui, page.ModeButtons.Single(m => m.Mode.Id == GameModes.Tournament).Pick);                    // a guest looks
        Frame(ui);
        Assert.Equal("Tournament", page.CornerTitle);
        if (!NewLook.On) Assert.Equal("mode.tournament", page.PictureId);
        Assert.False(page.GoButton.IsEnabled);
        Assert.Contains("Zed", (string)page.GoButton.ToolTip!);                                              // whose it is
        Click(ui, page.GoButton);
        Assert.False(went);
        Assert.Equal(LobbyStep.Modes, host.State.Step);                                                      // nobody moved

        // CONTROL: the host's page has the Go on, and it asks the router to move everybody.
        var hostPage = new ModesPage(host, null, Pack);
        var hostUi = Mount(hostPage);
        bool hostWent = false;
        hostPage.GoWanted += _ => hostWent = true;
        Click(hostUi, hostPage.GoButton);
        Assert.True(hostPage.GoButton.IsEnabled && hostWent);
    }

    // ---------------------------------------------------------------- the flow

    [Fact]
    public void Title_Play_OpensModes()
    {
        var router = Router("here", who: null);
        Expect<TitleScreen>(router, AppRouter.Route.Title);
        ClickButton(router, "Play");
        Expect<SignInPage>(router, AppRouter.Route.SignIn);                                                  // nobody is signed in yet: the sign-in comes first...
        Assert.Null(router.Player);
        ((SignInPage)router.Current).SignIn("RoosterCat");
        var page = Expect<ModesPage>(router, AppRouter.Route.Modes);                                         // ...and goes on to the modes page, not the duel setup
        Assert.Null(page.LobbyChat);                                                                         // alone
        Assert.Equal(new[] { "RoosterCat" }, page.PlayerNames);
        Assert.Null(router.Lobby);

        // CONTROL: the next time the player is known and Play goes straight to it; it is never the old duel setup.
        ClickButton(router, "Menu");
        Expect<TitleScreen>(router, AppRouter.Route.Title);
        ClickButton(router, "Play");
        Assert.IsNotType<StartScreen>(router.Current);
        Expect<ModesPage>(router, AppRouter.Route.Modes);
    }

    [Fact]
    public void Modes_Duel_OpensStart_BackReturns()
    {
        var router = Router("here");
        ClickButton(router, "Play");
        PickMode(router, "duel");
        ClickButton(router, "Go");
        Expect<StartScreen>(router, AppRouter.Route.Start);
        ClickButton(router, "Back");                                                                         // Back from the duel setup: the modes page, with the Duel still picked
        Assert.Equal("duel", Expect<ModesPage>(router, AppRouter.Route.Modes).SelectedMode);

        ClickButton(router, "Back");                                                                         // Back on the modes page is the main screen
        Expect<TitleScreen>(router, AppRouter.Route.Title);

        // CONTROL: the other modes go to their own setups and come back to the modes page the same way.
        ClickButton(router, "Play");
        PickMode(router, "tournament");
        ClickButton(router, "Go");
        Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
        Assert.True(router.Lobby is HostLobby { IsAlone: true });                                            // a tournament alone is a lobby nobody can join
        ClickButton(router, "Back");
        Assert.Equal("tournament", Expect<ModesPage>(router, AppRouter.Route.Modes).SelectedMode);
        Assert.Null(router.Lobby);                                                                           // and it is closed
    }

    [Fact]
    public void A_tournament_alone_never_shows_the_modes_page_as_a_lobby()
    {
        var router = Router("here");
        ClickButton(router, "Play");
        PickMode(router, "tournament");
        ClickButton(router, "Go");
        var lobby = Assert.IsType<HostLobby>(router.Lobby);
        Assert.True(lobby.IsAlone);
        Assert.Equal(LobbyStep.Modes, lobby.State.Step);                                                     // the lobby itself never moved off the modes step...
        Pump(() => false, 0.2, router);                                                                      // (the router looks every 40 ms)
        Expect<TournamentScreen>(router, AppRouter.Route.Tournament);                                        // ...but its page is the tournament, whatever the step says
        // CONTROL: with others the very same step shows the modes page (a lobby that can be joined has the chat).
        var others = OpenHost("Zed");
        Assert.Equal(LobbyStep.Modes, others.State.Step);
        Assert.NotNull(new ModesPage(others, null, Pack).LobbyChat);
    }

    [Fact]
    public void StartScreen_HasNoTournamentOrBossButtons()
    {
        var start = new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 2 }, pack: Pack);
        Mount(start);
        var texts = new List<string>();
        void Collect(Element e)
        {
            if (e is ActionButton b) texts.Add(b.Text);
            foreach (var c in e.VisualChildren) Collect(c);
        }
        Collect(start);
        Assert.DoesNotContain("Tournament", texts);
        Assert.DoesNotContain("Boss fights", texts);
        // CONTROL: the check sees the boards the screen does have (and the new Back), and the modes page holds the two that left.
        Assert.Contains("All cards", texts);
        Assert.Contains("Back", texts);
        var modes = new ModesPage(null, Me, Pack);
        Assert.Contains(modes.ModeButtons, m => m.Mode.Id == GameModes.Tournament);
        Assert.Contains(modes.ModeButtons, m => m.Mode.Id == GameModes.Bosses);
    }

    [Fact]
    public void Guest_FollowsHostStep()
    {
        var (host, guest) = Joined();
        var hostLobby = (HostLobby)host.Lobby!;
        Assert.True(Pump(() => guest.Lobby!.State.People.Count == 2 && hostLobby.State.People.Count == 2, 10, host, guest));

        // CONTROL: the host only looks at the Tournament and the guest stays where it is; nothing moves until the host's Go.
        PickMode(host, "tournament");
        Pump(() => false, 0.3, host, guest);
        Expect<ModesPage>(guest, AppRouter.Route.Modes);
        Assert.Equal(LobbyStep.Modes, guest.Lobby!.State.Step);

        hostLobby.GoTo(LobbyStep.Duel);                                                                      // the host's Go on the Duel...
        Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Lobby && host.CurrentRoute == AppRouter.Route.Lobby, 10, host, guest), $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");
        Assert.Equal(LobbyStep.Duel, guest.Lobby.State.Step);

        ClickButton(host, "Back");                                                                           // ...and the host's Back on it takes everybody back
        Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Modes && host.CurrentRoute == AppRouter.Route.Modes, 10, host, guest), $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");
        Assert.Equal(LobbyStep.Modes, hostLobby.State.Step);
        Assert.NotNull(host.Lobby);                                                                          // the lobby was not closed by it

        // The other pages: the tournament and the boss fights follow the same way.
        HostGoes(host, "tournament", guest);
        Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Tournament && host.CurrentRoute == AppRouter.Route.Tournament, 10, host, guest), $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");
        HostGoes(host, "bosses", guest);
        Assert.True(Pump(() => guest.Current is LobbyScreen { OpenBossList: null } && host.Current is LobbyScreen { OpenBossList: not null }, 10, host, guest), "the host chooses the fight, the guest waits");
        Assert.Equal("Boss fights: the host is choosing one.", ((LobbyScreen)guest.Current).RulesText);
    }

    [Fact]
    public void HostBackOnModes_GuestToOthers_WithMessage()
    {
        var (host, guest) = Joined("Zed", "Ben");
        // CONTROL first: a guest's Back only takes that guest out; the lobby and the host stay.
        ClickButton(guest, "Back");
        var others = Expect<OthersPage>(guest, AppRouter.Route.Others);
        Assert.Equal("", others.Problem);
        Assert.True(Pump(() => ((HostLobby)host.Lobby!).State.People.Count == 1, 10, host, guest), "the host sees them go");
        Expect<ModesPage>(host, AppRouter.Route.Modes);

        // Another guest comes in; now the host's Back on the modes page closes the lobby.
        var third = Router("three", "Odo");
        Join(third, host, guest);
        ClickButton(host, "Back");
        Expect<OthersPage>(host, AppRouter.Route.Others);                                                    // the host to Play with others, where it opened the lobby (D2, P1 note 10: it was the title)
        Assert.Null(host.Lobby);
        Assert.True(Pump(() => third.CurrentRoute == AppRouter.Route.Others && ((OthersPage)third.Current).Problem == "The host closed the lobby.", 10, host, third),
            $"{third.CurrentRoute}");                                                                        // the guest goes to Play with others with the message
        Assert.Null(third.Lobby);
    }

    [Fact]
    public void A_guests_Leave_on_a_sub_page_leaves_and_the_host_stays_on_it()
    {
        var (host, guest) = Joined("Zed", "Ben");
        HostGoes(host, "duel", guest);
        Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Lobby && host.CurrentRoute == AppRouter.Route.Lobby, 10, host, guest));
        // A guest's Leave there is leaving, not going back: the host stays on the duel page (CONTROL of the host's Back, which takes everybody back).
        ClickButton(guest, "Leave");
        Expect<OthersPage>(guest, AppRouter.Route.Others);
        Assert.IsType<LobbyScreen>(host.Current);
        Assert.NotNull(host.Lobby);
    }

    // ---------------------------------------------------------------- P1 note 10: Back in the lobby flow never jumps to the main menu (user, 2026-12-09)
    // Every path of Back, reproduced one by one: solo (Title -> Play), a hosted lobby (Play with others -> Open a lobby) and a joined one.

    [Fact]
    public void Back_Solo_EveryPageGoesBackToWhereItCameFrom_AndTheModesPageToTheTitle()
    {
        var router = Router("here");
        ClickButton(router, "Play");
        Expect<ModesPage>(router, AppRouter.Route.Modes);

        // Each mode's own page: Back is the modes page (never the title), with that mode still picked.
        PickMode(router, "duel");
        ClickButton(router, "Go");
        Expect<StartScreen>(router, AppRouter.Route.Start);
        ClickButton(router, "Back");
        Assert.Equal("duel", Expect<ModesPage>(router, AppRouter.Route.Modes).SelectedMode);

        PickMode(router, "tournament");
        ClickButton(router, "Go");
        Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
        ClickButton(router, "Back");
        Assert.Equal("tournament", Expect<ModesPage>(router, AppRouter.Route.Modes).SelectedMode);

        PickMode(router, "bosses");
        ClickButton(router, "Go");
        Assert.True(Expect<ModesPage>(router, AppRouter.Route.Modes).BossListOpen);
        ClickButton(router, "Choose");
        Expect<BossPage>(router, AppRouter.Route.Bosses);
        ClickButton(router, "Back");
        Assert.Equal("bosses", Expect<ModesPage>(router, AppRouter.Route.Modes).SelectedMode);

        // The modes page itself: Back is where Play was pressed, the title.
        ClickButton(router, "Back");
        Expect<TitleScreen>(router, AppRouter.Route.Title);
        // CONTROL: the title is not where every Back lands: the three pages above all stopped on the modes page first (asserted above), and Play still opens the modes page.
        ClickButton(router, "Play");
        Expect<ModesPage>(router, AppRouter.Route.Modes);
    }

    [Fact]
    public void Back_HostedLobby_ModesPage_ClosesTheLobby_AndGoesToPlayWithOthers_NotTheTitle()
    {
        var router = Router("here");
        ClickButton(router, "Play with others");
        ClickButton(router, "Open a lobby");
        Expect<ModesPage>(router, AppRouter.Route.Modes);
        Assert.NotNull(router.Lobby);

        ClickButton(router, "Back");                                                                         // the lobby's page, "Back": where the player came through
        var others = Expect<OthersPage>(router, AppRouter.Route.Others);
        Assert.Null(router.Lobby);                                                                           // the host's lobby is closed (the C3 rule stays)
        Assert.Equal("", others.Problem);                                                                    // no "host closed" message for the host: it was their own wish

        // The Back of that page is the title, where Play with others was opened (control: the chain is Title -> Others -> Lobby, and Back walks it backwards one step at a time).
        ClickButton(router, "Back");
        Expect<TitleScreen>(router, AppRouter.Route.Title);
    }

    [Fact]
    public void Back_HostedLobby_SubSteps_GoToTheModesPage_TheLobbyStays_AndGuestsFollow()
    {
        var (host, guest) = Joined("Zed", "Ben");
        Assert.True(Pump(() => ((HostLobby)host.Lobby!).State.People.Count == 2 && guest.Lobby!.State.People.Count == 2, 10, host, guest));
        foreach (var (mode, step) in new[] { ("duel", LobbyStep.Duel), ("tournament", LobbyStep.Tournament), ("bosses", LobbyStep.Bosses) })
        {
            HostGoes(host, mode, guest);
            Assert.True(Pump(() => ((HostLobby)host.Lobby!).State.Step == step && guest.Lobby!.State.Step == step, 10, host, guest), $"{mode}: both on the page");
            Assert.IsNotType<ModesPage>(host.Current);
            ClickButton(host, host.Current is LobbyScreen { OpenBossList: not null } ? "Close" : "Back");     // the boss list's Close is its Back
            Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Modes && guest.CurrentRoute == AppRouter.Route.Modes, 10, host, guest), $"{mode}: Back goes to the modes page, for the guest too ({host.CurrentRoute}, {guest.CurrentRoute})");
            Assert.Equal(LobbyStep.Modes, ((HostLobby)host.Lobby!).State.Step);
            Assert.NotNull(host.Lobby);                                                                      // not closed, not the title or Play with others
            Assert.NotNull(guest.Lobby);
        }
    }

    [Fact]
    public void Back_Guest_OnTheModesPage_LeavesToPlayWithOthers_AndTheHostStaysOnItsModesPage()
    {
        var (host, guest) = Joined("Zed", "Ben");
        ClickButton(guest, "Back");
        Expect<OthersPage>(guest, AppRouter.Route.Others);                                                   // Play with others, where the guest joined from; not the title
        Assert.Null(guest.Lobby);
        Assert.True(Pump(() => ((HostLobby)host.Lobby!).State.People.Count == 1, 10, host, guest), "the host sees them go");
        Expect<ModesPage>(host, AppRouter.Route.Modes);
        // The guest's Back there is the title (the page was opened from it).
        ClickButton(guest, "Back");
        Expect<TitleScreen>(guest, AppRouter.Route.Title);
    }

    [Fact]
    public void ModePreviews_AllDrawn()
    {
        Assert.Equal(5, GameModes.All.Count);
        foreach (var mode in GameModes.All)
        {
            if (mode.Id == GameModes.Career) { Assert.True(ArcanaDuel.Art.ArtBook.Game.Has(mode.Preview)); continue; }      // drawn for the new look only
            Assert.True(CardArt.Has(mode.Preview), $"{mode.Id}: no doodle {mode.Preview} in doodles.txt");
            var parts = DoodleRender.Parts(mode.Preview, "#c8442a");
            Assert.NotEmpty(parts);
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (var p in parts)
            {
                if (p.Shape.Path.IsEmpty) continue;
                var b = p.Shape.Path.Bounds(p.Place);
                (x0, y0, x1, y1) = (Math.Min(x0, b.X), Math.Min(y0, b.Y), Math.Max(x1, b.Right), Math.Max(y1, b.Bottom));
            }
            Assert.True(y1 - y0 > 40 && x1 - x0 > 60, $"{mode.Preview} is too small: {x1 - x0} x {y1 - y0}");
            Assert.True(x0 >= -0.01 && y0 >= -0.01 && x1 <= CardArt.FrameWidth + 0.01 && y1 <= CardArt.FrameHeight + 0.01, $"{mode.Preview} pokes out of its frame: {x0},{y0} to {x1},{y1}");
            // Drawn: the picture puts many colours on the page.
            var picture = new Sketchbook { Drawing = CardArt.For(mode.Preview, "#c8442a") };
            var picHost = new UiHost(Fonts) { Root = picture };
            var rgba = Draw2DSurface.RenderRgba(240, 180, c => { picHost.Layout(240, 180); picHost.Render(c); });
            Assert.True(Colours(rgba) > 8, $"{mode.Preview} drew almost nothing");
        }
        Assert.Equal(5, GameModes.All.Select(m => m.Preview).Distinct().Count());                            // one each, none shared
        Assert.False(CardArt.Has("mode.no-such-mode"));                                                      // CONTROL: a mode with no drawing would be caught
    }

    /// <summary>The framed board a part lies in: its nearest parent that is a sticker board.</summary>
    private static Element BoxOf(Element e)
    {
        var p = e.Parent;
        while (p is not null and not StickerBorder) p = p.Parent;
        return p ?? throw new InvalidOperationException("no framed board round the plate");
    }

    private static int Colours(byte[] rgba)
    {
        var seen = new HashSet<uint>();
        for (int i = 0; i + 3 < rgba.Length; i += 4) seen.Add((uint)(rgba[i] | rgba[i + 1] << 8 | rgba[i + 2] << 16 | rgba[i + 3] << 24));
        return seen.Count;
    }
}

/// <summary>An element that draws one little picture of the card file at twice its size, from the top left corner of the frame.</summary>
internal sealed class Sketchbook : Element
{
    public CardDrawing Drawing { get; set; } = null!;

    public override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(Matrix2D.Scale(2, 2));
        Drawing.Draw(dc);
        dc.Pop();
    }
}
