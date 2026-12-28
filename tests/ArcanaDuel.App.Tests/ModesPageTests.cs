using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Sound;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Tests;

/// <summary>The mode selection page (0.8.4.2, spec 5.3): alone and in a lobby, the flow around it, and the preview pictures. Pages are built over real
/// lobbies on this computer; windows play through their own buttons.</summary>
public sealed class ModesPageTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-modes-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // ---- the harness (as WindowTests has it) ----

    private MainWindow Open(string computer = "here", bool title = false)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string folder = Path.Combine(_root, computer);
        if (!File.Exists(Path.Combine(folder, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        return new MainWindow(folder, title) { HostPort = 0 };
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
        var button = Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Tap(UIElement element) =>
        Sta.Tap(element, MouseButton.Left);

    private static void TapOn(MainWindow window, string id)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        Tap(Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == id));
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

    /// <summary>A host window with its lobby open (on the modes page) and a guest window joined to it.</summary>
    private (MainWindow Host, MainWindow Guest) Joined(string hostComputer = "one", string guestComputer = "two", string hostName = "RoosterCat", string guestName = "Ben")
    {
        var (host, guest) = (Open(hostComputer), Open(guestComputer));
        SignIn(host, hostName);
        SignIn(guest, guestName);
        ToOthers(host);
        Press(host, "OpenLobby");
        Join(guest, host);
        return (host, guest);
    }

    private static void Join(MainWindow guest, MainWindow host)
    {
        ToOthers(guest);
        Page<OthersPage>(guest).Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
        Press(guest, "Join");
        Assert.True(Sta.Pump(() => guest.Content is ModesPage, Wait), "the guest is in the lobby");
    }

    private static HostLobby HostLobbyNamed(string name)
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    private static GuestLobby GuestOf(HostLobby host, string name, string? school = "storm")
    {
        var task = GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(Sta.Pump(() => task.IsCompleted, Wait), "the guest joined");
        var (lobby, why) = task.Result;
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    private static ModesPerson Me => new("RoosterCat", "fire", "Bruised Battler", false, true);

    /// <summary>The grid cell of a part of the page: its column and row in the 2 by 2 body.</summary>
    private static (int Column, int Row) CellOf(FrameworkElement part)
    {
        DependencyObject at = part;
        while (System.Windows.Media.VisualTreeHelper.GetParent(at) is { } up)
        {
            if (up is Grid { ColumnDefinitions.Count: 2, RowDefinitions.Count: 2 } body) return (Grid.GetColumn((UIElement)at), Grid.GetRow((UIElement)at));
            at = up;
        }
        throw new InvalidOperationException("not in the body of the modes page");
    }

    // ---- the page ----

    [Fact]
    public void ModesPage_Solo_OwnPlateOnly_NoChat() => Sta.Run(() =>
    {
        var page = new ModesPage(null, Me, Pack);
        Sta.Layout(page, 1280, 720);
        Assert.Equal(new[] { "RoosterCat" }, page.PlayerNames);                                     // alone: your own plate only
        Assert.Contains(Sta.Words(page), t => t.EndsWith("Bruised Battler", StringComparison.Ordinal));   // with the badge you wear
        Assert.Empty(Sta.Descendants(page).OfType<ChatView>());                                     // and no chat
        Assert.Null(page.LobbyChat);
        Assert.Equal(new[] { "duel", "tournament", "bosses", "roguelike", "career" }, page.ModeButtons.Select(m => m.Mode.Id));
        Assert.Equal("Roguelike", page.ModeButtons[3].Mode.TitleIn(false));

        // CONTROL: the same page over a real lobby has the chat and a plate for everybody, so the checks above can tell.
        using var host = HostLobbyNamed("Zed");
        using var ben = GuestOf(host, "Ben");
        Assert.True(Sta.Pump(() => host.State.People.Count == 2, Wait));
        var lobbyPage = new ModesPage(host, null, Pack);
        Sta.Layout(lobbyPage, 1280, 720);
        Assert.Single(Sta.Descendants(lobbyPage).OfType<ChatView>());
        Assert.Equal(2, lobbyPage.PlayerNames.Count);
    });

    [Fact]
    public void ModesPage_Lobby_ChatAndPlates_HostFirst() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = HostLobbyNamed("Zed");                    // a name that sorts last: sorting by name would show it last
        var guests = new[] { "Cleo", "Ben", "Odo" }.Select(n => GuestOf(host, n)).ToArray();
        try
        {
            Assert.True(Sta.Pump(() => host.State.People.Count == 4, Wait));
            host.Say(ChatChannel.Lobby, "hello room");
            Assert.True(Sta.Pump(() => host.ChatHeard == 1, Wait));
            var page = new ModesPage(host, null, Pack);
            Sta.Layout(page, 1280, 720);

            var expected = new[] { "Zed", "Cleo", "Ben", "Odo" };                                    // host first, then the order they joined
            Assert.Equal(expected, page.PlayerNames);
            Assert.Equal(expected, host.State.People.Select(p => p.Name));                           // as the state gives them: not re-sorted
            Assert.NotEqual(expected.Order(StringComparer.Ordinal), page.PlayerNames);               // CONTROL: a sort by name would differ
            Assert.Contains(Sta.Words(page), t => t == "Host");       // the host is marked

            // The corners: modes top left, players top right, chat bottom left (only with others), the picked mode's name bottom right.
            var chat = Sta.Descendants(page).OfType<ChatView>().Single();
            if (ArcanaDuel.Art.NewLook.On)
            {
                var (modes, players, chatAt, go) = (Sta.Box(page, page.ModeButtons[0].Pick), Sta.Box(page, Sta.Part(page, Sta.Ids(page, "Player")[0])!), Sta.Box(page, chat), Sta.Box(page, page.GoButton));
                Assert.True(modes.Right <= players.Left && modes.Top < 360 && players.Bottom < 360, $"modes at {modes}, players at {players}");
                Assert.True(chatAt.Top + chatAt.Height / 2 > 360 && chatAt.Right <= go.Left && go.Top > 360, $"chat at {chatAt}, go at {go}");
                Sta.EverythingHasItsRoom(page, 1280, 720, "the modes of a lobby");
            }
            else
            {
                Assert.Equal((0, 1), CellOf(chat));
                Assert.Equal((0, 0), CellOf(page.ModeButtons[0].Pick));
                Assert.Equal((1, 0), CellOf(Sta.Descendants(page).OfType<UniformGrid>().Single()));
                Assert.Equal((1, 1), CellOf(page.GoButton));
            }
            Assert.Contains("Zed: hello room", chat.Shown);                                           // the chat shows the lobby's lines
            Assert.True(chat.CanWrite);

            // CONTROL: a guest's page lists the same people in the same order and has the same chat.
            var guestPage = new ModesPage(guests[1], null, Pack);
            Sta.Layout(guestPage, 1280, 720);
            Assert.True(Sta.Pump(() => guests[1].State.People.Count == 4, Wait));
            guestPage.Refresh();
            Assert.Equal(expected, guestPage.PlayerNames);
        }
        finally { foreach (var g in guests) g.Dispose(); }
    });

    [Fact]
    public void Chat_Send_chimes_only_when_a_line_is_really_sent() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = HostLobbyNamed("Zed");
        using var ben = GuestOf(host, "Ben");
        var heard = new List<Sfx>();
        Sounds.Heard = cue => heard.Add(cue.Id.What);
        try
        {
            Assert.True(Sta.Pump(() => host.State.People.Count == 2, Wait));
            var page = new ModesPage(host, null, Pack);
            Sta.Layout(page, 1280, 720);
            var chat = Sta.Descendants(page).OfType<ChatView>().Single();

            chat.Type("hello Ben");
            chat.Send();                                                                              // Enter goes through Send
            Assert.Equal(new[] { Sfx.ChatSent }, heard);

            // The Send button goes through Send as well.
            chat.Type("again");
            var send = Sta.Descendants(chat).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "ChatLobbySend");
            send.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(new[] { Sfx.ChatSent, Sfx.ChatSent }, heard);

            // CONTROLS: nothing to say makes no sound (empty, only spaces), and a chat with no lobby neither.
            heard.Clear();
            chat.Type("");
            chat.Send();
            chat.Type("     ");
            chat.Send();
            var nobody = new ChatView(ChatChannel.Lobby);
            nobody.Type("hello?");
            nobody.Send();
            Assert.Empty(heard);
        }
        finally { Sounds.Heard = null; }
    });

    [Fact]
    public void Sixteen_people_all_have_a_plate_host_first() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = HostLobbyNamed("Zed");
        var guests = Enumerable.Range(1, 15).Select(i => GuestOf(host, $"G{i:00}")).ToArray();
        try
        {
            Assert.True(Sta.Pump(() => host.State.People.Count == 16, Wait));
            var page = new ModesPage(host, null, Pack);
            foreach (var (w, h) in new[] { (960, 600), (1280, 720), (2560, 1040) })
            {
                Sta.Layout(page, w, h);
                var plates = Sta.Descendants(page).OfType<FrameworkElement>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("Player", StringComparison.Ordinal)).ToArray();
                Assert.Equal(16, plates.Length);
                Assert.Equal(Enumerable.Range(1, 16).Select(i => $"Player{i}"), plates.Select(b => AutomationProperties.GetAutomationId(b)));
                // Nothing is cut off: every plate lies inside the box of the players, which lies inside the window.
                foreach (var p in plates)
                {
                    var at = p.TransformToAncestor(page).TransformBounds(new Rect(p.RenderSize));
                    Assert.True(at.Left >= 0 && at.Top >= 0 && at.Right <= w && at.Bottom <= h, $"{AutomationProperties.GetName(p)} at {at} in {w}x{h}");
                }
            }
            Assert.Equal("Zed", page.PlayerNames[0]);
        }
        finally { foreach (var g in guests) g.Dispose(); }
    });

    [Fact]
    public void Roguelike_StartableSolo_AndStartableInLobby() => Sta.Run(() =>
    {
        // Alone (C5): the preview and the text show, and the Go starts it.
        var solo = new ModesPage(null, Me, Pack);
        Sta.Layout(solo, 1280, 720);
        var started = new List<string>();
        solo.GoWanted += m => started.Add(m.Id);
        solo.Select(GameModes.Roguelike);
        Assert.Equal("Roguelike", solo.CornerTitle);
        Assert.Equal("mode.roguelike", solo.PreviewId);
        Assert.NotEmpty(solo.AboutLines);
        Assert.True(solo.GoButton.IsEnabled);
        Assert.Equal("", solo.Note);
        Assert.Equal(1, solo.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Opacity);   // not greyed in the list
        solo.GoButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(new[] { "roguelike" }, started);

        // With a saved run the same Go says "Continue run"; the other modes keep "Go".
        var saved = new ModesPage(null, Me, Pack, runSaved: true);
        saved.Select(GameModes.Roguelike);
        Assert.Equal("Continue run", Sta.Said(saved.GoButton));
        saved.Select(GameModes.Duel);
        Assert.Equal("Go", Sta.Said(saved.GoButton));

        // In a lobby (E9, P5b): the plain name "Roguelike" (no "coming soon"), not greyed, and the host's Go is ON; it asks the window to take everybody to the roguelike page.
        using var host = HostLobbyNamed("Zed");
        var lobby = new ModesPage(host, null, Pack);
        Sta.Layout(lobby, 1280, 720);
        var (rogue, pick) = lobby.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike);
        if (ArcanaDuel.Art.NewLook.On) Assert.StartsWith("Roguelike", Sta.Said(pick)); else Assert.Equal("Roguelike", AutomationProperties.GetName(pick));
        Assert.Equal(1, pick.Opacity);
        Assert.True(lobby.IsAvailable(GameModes.Roguelike));
        lobby.Select(GameModes.Roguelike);
        Assert.Equal("Roguelike", lobby.CornerTitle);
        Assert.True(lobby.GoButton.IsEnabled);
        Assert.Equal("", lobby.Note);
        Assert.Equal("mode.roguelike", lobby.PreviewId);
        Assert.NotEmpty(lobby.AboutLines);
        var wanted = new List<string>();
        lobby.GoWanted += m => wanted.Add(m.Id);
        lobby.GoButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(new[] { GameModes.Roguelike }, wanted);
        // And the host's own page of the lobby follows: GoTo(Roguelike) puts everybody on the roguelike step, in the competitive pick (what the window does for that Go).
        host.GoTo(LobbyStep.Roguelike);
        Assert.Equal(LobbyStep.Roguelike, host.State.Step);
        Assert.Equal(RoguelikeMode.Competitive, host.State.Roguelike);
        // CONTROL: the Duel of the same lobby can be started by the host, and shows its plain name.
        lobby.Select(GameModes.Duel);
        Assert.True(lobby.GoButton.IsEnabled);
        if (ArcanaDuel.Art.NewLook.On) Assert.StartsWith("Duel", Sta.Said(lobby.ModeButtons[0].Pick)); else Assert.Equal("Duel", AutomationProperties.GetName(lobby.ModeButtons[0].Pick));
    });

    [Fact]
    public void A_guest_can_look_at_every_mode_but_only_the_hosts_Go_moves_anybody() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = HostLobbyNamed("Zed");
        using var ben = GuestOf(host, "Ben");
        Assert.True(Sta.Pump(() => ben.State.People.Count == 2, Wait));
        var page = new ModesPage(ben, null, Pack);
        Sta.Layout(page, 1280, 720);
        bool went = false;
        page.GoWanted += _ => went = true;
        page.Select(GameModes.Tournament);                                                           // a guest looks
        Assert.Equal("Tournament", page.CornerTitle);
        Assert.Equal("mode.tournament", page.PreviewId);
        Assert.False(page.GoButton.IsEnabled);
        Assert.Contains("Zed", (string)page.GoButton.ToolTip);                                       // whose it is
        page.GoButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(went);
        Assert.Equal(LobbyStep.Modes, host.State.Step);                                              // nobody moved

        // CONTROL: the host's page has the Go on, and it asks the window to move everybody.
        var hostPage = new ModesPage(host, null, Pack);
        Sta.Layout(hostPage, 1280, 720);
        bool hostWent = false;
        hostPage.GoWanted += _ => hostWent = true;
        hostPage.GoButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(hostPage.GoButton.IsEnabled && hostWent);
    });

    // ---- the flow ----

    [Fact]
    public void Title_Play_OpensModes() => Sta.Run(() =>
    {
        var window = Open("here", title: true);
        Page<TitleScreen>(window);
        Press(window, "TitlePlay");
        Assert.Null(window.Player);                                                                  // nobody is signed in yet: the sign-in comes first...
        SignIn(window, "RoosterCat");
        var page = Page<ModesPage>(window);                                                          // ...and goes on to the modes page, not the duel setup
        Assert.Null(page.LobbyChat);                                                                 // alone
        Assert.Equal(new[] { "RoosterCat" }, page.PlayerNames);
        Assert.Null(window.Lobby);

        // CONTROL: the next time the player is known and Play goes straight to it; it is never the old duel setup.
        Press(window, "Menu");
        Page<TitleScreen>(window);
        Press(window, "TitlePlay");
        Assert.IsNotType<StartScreen>(window.Content);
        Page<ModesPage>(window);
        window.SaveAndClose();
    });

    [Fact]
    public void Modes_Duel_OpensStart_BackReturns() => Sta.Run(() =>
    {
        var window = Open("here", title: true);
        Press(window, "TitlePlay");
        SignIn(window, "RoosterCat");
        TapOn(window, "Mode_duel");
        Press(window, "ModesGo");
        Page<StartScreen>(window);
        Press(window, "Back");                                                                       // Back from the duel setup: the modes page, with the Duel still picked
        var page = Page<ModesPage>(window);
        Assert.Equal("duel", page.SelectedMode);

        // Back on the modes page is the main screen.
        Press(window, "Back");
        Page<TitleScreen>(window);

        // CONTROL: the other modes go to their own setups and come back to the modes page the same way.
        Press(window, "TitlePlay");
        TapOn(window, "Mode_tournament");
        Press(window, "ModesGo");
        Page<TournamentScreen>(window);
        Assert.True(window.Lobby is HostLobby { IsAlone: true });                                    // a tournament alone is a lobby nobody can join
        Press(window, "Back");
        Assert.Equal("tournament", Page<ModesPage>(window).SelectedMode);
        Assert.Null(window.Lobby);                                                                   // and it is closed
        window.SaveAndClose();
    });

    [Fact]
    public void A_tournament_alone_never_shows_the_modes_page_as_a_lobby() => Sta.Run(() =>
    {
        var window = Open("here", title: true);
        Press(window, "TitlePlay");
        SignIn(window, "RoosterCat");
        TapOn(window, "Mode_tournament");
        Press(window, "ModesGo");
        var lobby = Assert.IsType<HostLobby>(window.Lobby);
        Assert.True(lobby.IsAlone);
        Assert.Equal(LobbyStep.Modes, lobby.State.Step);                                             // the lobby itself never moved off the modes step...
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(200));                                        // (the window looks every 40 ms)
        Page<TournamentScreen>(window);                                                              // ...but its page is the tournament, whatever the step says
        // CONTROL: with others the very same step shows the modes page (a lobby that can be joined has the chat).
        using var others = HostLobbyNamed("Zed");
        Assert.Equal(LobbyStep.Modes, others.State.Step);
        Assert.NotNull(new ModesPage(others, null, Pack).LobbyChat);
        window.SaveAndClose();
    });

    [Fact]
    public void StartScreen_HasNoTournamentOrBossButtons() => Sta.Run(() =>
    {
        var start = new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 2 }, pack: Pack);
        Sta.Layout(start, 1280, 720);
        var buttons = Sta.Descendants(start).OfType<ActionButton>().ToArray();
        var ids = buttons.Select(b => AutomationProperties.GetAutomationId(b)).ToArray();
        Assert.DoesNotContain("Tournament", ids);
        Assert.DoesNotContain("BossFights", ids);
        Assert.DoesNotContain(buttons, b => b.Content is "Tournament" or "Boss fights");
        // CONTROL: the check sees the buttons the screen does have (and the new Back), and the modes page holds the two that left.
        Assert.Contains("AllCards", ids);
        Assert.Contains("Back", ids);
        var modes = new ModesPage(null, Me, Pack);
        Assert.Contains(modes.ModeButtons, m => m.Mode.Id == GameModes.Tournament);
        Assert.Contains(modes.ModeButtons, m => m.Mode.Id == GameModes.Bosses);
    });

    [Fact]
    public void Guest_FollowsHostStep() => Sta.Run(() =>
    {
        var (host, guest) = Joined();
        var hostLobby = (HostLobby)host.Lobby!;
        try
        {
            Page<ModesPage>(host);
            Assert.True(Sta.Pump(() => guest.Lobby!.State.People.Count == 2, Wait));

            // CONTROL: the host only looks at the Tournament and the guest stays where it is; nothing moves until the host's Go.
            TapOn(host, "Mode_tournament");
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
            Assert.IsType<ModesPage>(guest.Content);
            Assert.Equal(LobbyStep.Modes, guest.Lobby!.State.Step);

            hostLobby.GoTo(LobbyStep.Duel);                                                          // the host's Go on the Duel...
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen && host.Content is LobbyScreen, Wait), "both on the duel lobby page");
            Assert.Equal(LobbyStep.Duel, guest.Lobby.State.Step);

            Press(host, "Back");                                                                     // ...and the host's Back on it takes everybody back
            Assert.True(Sta.Pump(() => guest.Content is ModesPage && host.Content is ModesPage, Wait), "both on the modes page again");
            Assert.Equal(LobbyStep.Modes, hostLobby.State.Step);
            Assert.NotNull(host.Lobby);                                                              // the lobby was not closed by it

            // The other pages: the tournament and the boss fights follow the same way.
            HostGoes(host, "tournament");
            Assert.True(Sta.Pump(() => guest.Content is TournamentScreen && host.Content is TournamentScreen, Wait), "both on the tournament page");
            HostGoes(host, "bosses");
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen { OpenBossList: null } && host.Content is LobbyScreen { OpenBossList: not null }, Wait), "the host chooses the fight, the guest waits");
            Assert.Equal("Boss fights: the host is choosing one.", ((LobbyScreen)guest.Content).RulesText);
        }
        finally
        {
            guest.SaveAndClose();
            host.SaveAndClose();
        }
    });

    private static void HostGoes(MainWindow host, string mode)
    {
        if (host.Content is not ModesPage) Press(host, "Back");
        TapOn(host, $"Mode_{mode}");
        Press(host, "ModesGo");
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(120));
    }

    [Fact]
    public void HostBackOnModes_GuestToOthers_WithMessage() => Sta.Run(() =>
    {
        var (host, guest) = Joined();
        // CONTROL first: a guest's Back only takes that guest out; the lobby and the host stay.
        Press(guest, "Back");
        Page<OthersPage>(guest);
        Assert.Equal("", Page<OthersPage>(guest).Problem);
        Assert.True(Sta.Pump(() => ((HostLobby)host.Lobby!).State.People.Count == 1, Wait), "the host sees them go");
        Page<ModesPage>(host);

        // Another guest comes in; now the host's Back on the modes page closes the lobby.
        var third = Open("three");
        SignIn(third, "Odo");
        Join(third, host);
        Press(host, "Back");
        Page<OthersPage>(host);                                                                      // the host to Play with others, where it opened the lobby (D2, P1 note 10: it was the title)
        Assert.Null(host.Lobby);
        Assert.True(Sta.Pump(() => third.Content is OthersPage { Problem: "The host closed the lobby." }, Wait), "the guest goes to Play with others with the message");
        Assert.Null(third.Lobby);
        third.SaveAndClose();
        guest.SaveAndClose();
        host.SaveAndClose();
    });

    [Fact]
    public void A_guests_Leave_on_a_sub_page_leaves_and_the_host_stays_on_it() => Sta.Run(() =>
    {
        var (host, guest) = Joined("one", "two", "Zed", "Ben");
        try
        {
            HostGoes(host, "duel");
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, Wait));
            // A guest's Leave there is leaving, not going back: the host stays on the duel page (CONTROL of the host's Back, which takes everybody back).
            Press(guest, "Leave");
            Page<OthersPage>(guest);
            Assert.IsType<LobbyScreen>(host.Content);
            Assert.NotNull(host.Lobby);
        }
        finally
        {
            guest.SaveAndClose();
            host.SaveAndClose();
        }
    });

    // ---- P1 note 10: Back in the lobby flow never jumps to the main menu (user, 2026-12-09) ----
    // Every path of Back, reproduced one by one: solo (Title -> Play), a hosted lobby (Play with others -> Open a lobby) and a joined one.

    [Fact]
    public void Back_Solo_EveryPageGoesBackToWhereItCameFrom_AndTheModesPageToTheTitle() => Sta.Run(() =>
    {
        var window = Open("here", title: true);
        Press(window, "TitlePlay");
        SignIn(window, "RoosterCat");
        Page<ModesPage>(window);

        // Each mode's own page: Back is the modes page (never the title), with that mode still picked.
        TapOn(window, "Mode_duel");
        Press(window, "ModesGo");
        Page<StartScreen>(window);
        Press(window, "Back");
        Assert.Equal("duel", Page<ModesPage>(window).SelectedMode);

        TapOn(window, "Mode_tournament");
        Press(window, "ModesGo");
        Page<TournamentScreen>(window);
        Press(window, "Back");
        Assert.Equal("tournament", Page<ModesPage>(window).SelectedMode);

        TapOn(window, "Mode_bosses");
        Press(window, "ModesGo");
        Assert.True(Page<ModesPage>(window).BossListOpen);
        Press(window, "BossListChoose4v8");
        Page<BossPage>(window);
        Press(window, "Back");
        Assert.Equal("bosses", Page<ModesPage>(window).SelectedMode);

        // The modes page itself: Back is where Play was pressed, the title.
        Press(window, "Back");
        Page<TitleScreen>(window);
        // CONTROL: the title is not where every Back lands: the three pages above all stopped on the modes page first (asserted above), and Play still opens the modes page.
        Press(window, "TitlePlay");
        Page<ModesPage>(window);
        window.SaveAndClose();
    });

    [Fact]
    public void Back_HostedLobby_ModesPage_ClosesTheLobby_AndGoesToPlayWithOthers_NotTheTitle() => Sta.Run(() =>
    {
        var window = Open("here");
        SignIn(window, "RoosterCat");
        ToOthers(window);
        Press(window, "OpenLobby");
        Page<ModesPage>(window);
        Assert.NotNull(window.Lobby);

        Press(window, "Back");                                                                       // the lobby's page, "Back": where the player came through
        Page<OthersPage>(window);
        Assert.Null(window.Lobby);                                                                   // the host's lobby is closed (the C3 rule stays)
        Assert.Equal("", Page<OthersPage>(window).Problem);                                          // no "host closed" message for the host: it was their own wish

        // The Back of that page is the title, where Play with others was opened (control: the chain is Title -> Others -> Lobby, and Back walks it backwards one step at a time).
        Press(window, "Back");
        Page<TitleScreen>(window);
        window.SaveAndClose();
    });

    [Fact]
    public void Back_HostedLobby_SubSteps_GoToTheModesPage_TheLobbyStays_AndGuestsFollow() => Sta.Run(() =>
    {
        var (host, guest) = Joined("one", "two", "Zed", "Ben");
        try
        {
            Assert.True(Sta.Pump(() => ((HostLobby)host.Lobby!).State.People.Count == 2, Wait));
            foreach (var (mode, step) in new[] { ("duel", LobbyStep.Duel), ("tournament", LobbyStep.Tournament), ("bosses", LobbyStep.Bosses) })
            {
                HostGoes(host, mode);
                Assert.True(Sta.Pump(() => ((HostLobby)host.Lobby!).State.Step == step && guest.Lobby!.State.Step == step, Wait), $"{mode}: both on the page");
                Assert.IsNotType<ModesPage>(host.Content);
                Press(host, host.Content is LobbyScreen { OpenBossList: not null } ? "BossListClose" : "Back");   // the boss list's Close is its Back
                Assert.True(Sta.Pump(() => host.Content is ModesPage && guest.Content is ModesPage, Wait), $"{mode}: Back goes to the modes page, for the guest too");
                Assert.Equal(LobbyStep.Modes, ((HostLobby)host.Lobby!).State.Step);
                Assert.NotNull(host.Lobby);                                                          // not closed, not the title or Play with others
                Assert.NotNull(guest.Lobby);
            }
        }
        finally
        {
            guest.SaveAndClose();
            host.SaveAndClose();
        }
    });

    [Fact]
    public void Back_Guest_OnTheModesPage_LeavesToPlayWithOthers_AndTheHostStaysOnItsModesPage() => Sta.Run(() =>
    {
        var (host, guest) = Joined("one", "two", "Zed", "Ben");
        try
        {
            Press(guest, "Back");
            Page<OthersPage>(guest);                                                                 // Play with others, where the guest joined from; not the title
            Assert.Null(guest.Lobby);
            Assert.True(Sta.Pump(() => ((HostLobby)host.Lobby!).State.People.Count == 1, Wait), "the host sees them go");
            Page<ModesPage>(host);
            // The guest's Back there is the title (the page was opened from it).
            Press(guest, "Back");
            Page<TitleScreen>(guest);
        }
        finally
        {
            guest.SaveAndClose();
            host.SaveAndClose();
        }
    });

    [Fact]
    public void ModePreviews_AllDrawn() => Sta.Run(() =>
    {
        Assert.Equal(5, GameModes.All.Count);
        foreach (var mode in GameModes.All)
        {
            Assert.True(Doodles.Has(mode.Preview) || ArcanaDuel.Art.ArtBook.Game.Has(mode.Preview), $"{mode.Id}: no doodle {mode.Preview} in doodles.txt");
            foreach (bool dim in new[] { false, true })
            {
                Rect b = Doodles.For(mode.Preview, "#c8442a", dim).Bounds;
                Assert.False(b.IsEmpty);
                Assert.True(b.Height > 40 && b.Width > 60, $"{mode.Preview} is too small: {b}");
                Assert.True(b.Left >= -0.01 && b.Top >= -0.01 && b.Right <= Doodles.FrameWidth + 0.01 && b.Bottom <= Doodles.FrameHeight + 0.01, $"{mode.Preview}: {b}");
            }
        }
        Assert.Equal(5, GameModes.All.Select(m => m.Preview).Distinct().Count());                    // one each, none shared
        Assert.False(Doodles.Has("mode.no-such-mode"));                                              // CONTROL: a mode with no drawing would be caught
    });
}
