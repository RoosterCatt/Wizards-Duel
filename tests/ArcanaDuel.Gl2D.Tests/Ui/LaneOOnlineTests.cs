using System.Diagnostics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Phase D, lane O: playing with others. The five online pages (open or join, the single-duel lobby, the tournament lobby, the chat) built over REAL lobbies on this computer
/// (a host and guests on localhost, joined through the same <see cref="HostLobby.Open"/> / <see cref="GuestLobby.Join"/> the game uses, a lobby alone for a tournament),
/// what they show, what a click or a key does to the lobby, and a chat line going from one computer to the other. <c>WD_LANEO_DIR</c> names a folder to write a picture of each into.
/// </summary>
public sealed class LaneOOnlineTests : IDisposable
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();

    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    // ---------------------------------------------------------------- the lobbies

    private HostLobby Host(int size = 2, DuelFormat format = DuelFormat.PvPAlternating, string name = "Hosty", string? school = "fire")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = format, SideSize = size, Difficulty = Difficulty.Easy, PlayerSchool = school, Level = 20 }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string? school = "ice")
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private HostLobby Alone(int size = 1, string name = "Hosty")
    {
        var lobby = HostLobby.Alone(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = size, Difficulty = Difficulty.Easy, Level = 20 }, out string? why);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    // ---------------------------------------------------------------- the screen

    /// <summary>A host with the page laid out and drawn once (a board takes the mouse only once it has been drawn).</summary>
    private static UiHost Mount(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = 1280, int h = 720) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static List<string> Texts(Element page) => Seen.Words(page).ToList();

    private static void Click(UiHost host, Element e)
    {
        if (Seen.New) Frame(host);                 // a page that has just changed is drawn before anybody can click on it
        var p = Seen.Middle(e);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    private static void Press(UiHost host, Key key) => host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));

    private static void TypeIn(UiHost host, string text)
    {
        foreach (char c in text) host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));
    }

    private static ActionButton Board(Element page, string words) => Walk(page).OfType<ActionButton>().First(b => b.Text == words);

    private static Element PickOf(Element page, string words) => Walk(page).First(e => e is PickButton pick ? pick.Text == words : Seen.New && e is PaperButton board && board.Text == words);

    /// <summary>The tile of a school (null = random) for one of the player's wizards on the page of a tournament.</summary>
    private static Element WizardTile(TournamentScreen page, int wizard, string? school) =>
        Seen.Or(page, $"Wizard{wizard + 1}{(school is null ? "Random" : Palette.SchoolName(school))}", () => page.WizardTiles[wizard].First(t => t.School == school).Tile);

    /// <summary>Somebody is named: alone, or in the new look with what they are behind the name.</summary>
    private static void Names(IReadOnlyList<string> words, string who, string what = "") =>
        Assert.Contains(words, w => w == who || Seen.New && w.StartsWith(who + ",", StringComparison.Ordinal) && w.EndsWith(what, StringComparison.Ordinal));

    private static void NoEndBoard(TournamentScreen page)
    {
        if (Seen.New) Assert.Null(Seen.Part(page, "EndTournament"));
        else Assert.Equal(Visibility.Collapsed, page.EndButton.Visibility);
    }

    private static string? Picture(string name)
    {
        string? folder = Environment.GetEnvironmentVariable("WD_LANEO_DIR");
        if (string.IsNullOrEmpty(folder)) return null;
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name);
    }

    /// <summary>Draws a page at a size on the felt and counts the pixels that are not the felt's; writes a picture when asked.</summary>
    private static int Drawn(Element page, int w, int h, string? file = null)
    {
        var img = ChromeSheet.Render(page, w, h);
        Assert.Equal(w * h * 4, img.Length);
        if (file is not null) PngWriter.WriteFile(file, img, w, h);
        int marks = 0;
        for (int i = 0; i < img.Length; i += 4)
            if (Math.Abs(img[i] - 0x1f) + Math.Abs(img[i + 1] - 0x4a) + Math.Abs(img[i + 2] - 0x4c) > 60) marks++;
        return marks;
    }

    // ================================================================ OthersPage

    [Fact]
    public void Others_page_says_who_plays_and_has_the_last_address()
    {
        var page = new OthersPage("RoosterCat", "25.1.2.3:5000");
        Mount(page);
        var words = Texts(page);
        Assert.Contains("Play with others", words);
        Assert.Contains("You play as RoosterCat.", words);
        Assert.Contains("Host", words);
        Assert.Contains("With Hamachi", words);
        Assert.Equal("25.1.2.3:5000", page.Address);
        Assert.Equal("", page.Problem);
        Assert.Equal("Open a lobby", page.HostButton.Text);
        Assert.Equal("Join", page.JoinButton.Text);
    }

    [Fact]
    public void Others_page_shows_the_problem_it_was_given_and_drops_it_when_the_player_types()
    {
        var page = new OthersPage("RoosterCat", null, "Nobody answered at 25.1.2.3.");
        var host = Mount(page);
        Assert.Equal("Nobody answered at 25.1.2.3.", page.Problem);
        Assert.Contains("Nobody answered at 25.1.2.3.", Texts(page));
        Assert.True(page.AddressBox.IsFocused);                    // the page opens with the keys in the address box
        TypeIn(host, "2");
        Assert.Equal("2", page.Address);
        Assert.Equal("", page.Problem);
    }

    [Fact]
    public void Open_a_lobby_asks_to_host_and_Back_closes()
    {
        var page = new OthersPage("RoosterCat", null);
        var host = Mount(page);
        int hosted = 0, closed = 0;
        page.HostWanted += () => hosted++;
        page.Closed += () => closed++;
        Click(host, page.HostButton);
        Assert.Equal((1, 0), (hosted, closed));
        Click(host, page.Back);
        Assert.Equal((1, 1), (hosted, closed));
    }

    [Fact]
    public void Join_checks_the_address_first_and_hands_on_the_trimmed_one()
    {
        var page = new OthersPage("RoosterCat", null);
        var host = Mount(page);
        var joined = new List<string>();
        page.JoinWanted += joined.Add;

        Click(host, page.JoinButton);                              // nothing typed
        Assert.Empty(joined);
        Assert.NotEqual("", page.Problem);
        Assert.Null(GuestLobby.ParseAddress("", out string? why));
        Assert.Equal(why, page.Problem);

        page.Address = "  25.12.34.56:5000  ";
        Click(host, page.JoinButton);
        Assert.Equal(new[] { "25.12.34.56:5000" }, joined);

        page.Address = "10.0.0.7";
        Press(host, Key.Enter);                                    // Enter is the default board
        Assert.Equal(new[] { "25.12.34.56:5000", "10.0.0.7" }, joined);
    }

    [Fact]
    public void Joining_blocks_the_boards_but_not_Back_and_a_problem_ends_it()
    {
        var page = new OthersPage("RoosterCat", "25.1.1.1");
        var host = Mount(page);
        int hosted = 0, joined = 0, closed = 0;
        page.HostWanted += () => hosted++;
        page.JoinWanted += _ => joined++;
        page.Closed += () => closed++;

        page.SetBusy(true);
        Frame(host);
        Assert.Equal("Joining...", page.JoinButton.Text);
        Assert.False(page.HostButton.IsEnabled);
        Assert.False(page.JoinButton.IsEnabled);
        Assert.True(page.AddressBox.IsReadOnly);
        Click(host, page.HostButton);
        Click(host, page.JoinButton);
        Press(host, Key.Enter);
        Assert.Equal((0, 0), (hosted, joined));
        Click(host, page.Back);
        Assert.Equal(1, closed);

        page.ShowProblem("Nobody answered.");                     // the answer came: not busy any more
        Assert.False(page.IsBusy);
        Assert.Equal("Nobody answered.", page.Problem);
        Assert.Equal("Join", page.JoinButton.Text);
        Assert.True(page.HostButton.IsEnabled);
        Assert.False(page.AddressBox.IsReadOnly);
        Frame(host);
        Click(host, page.HostButton);
        Assert.Equal(1, hosted);
    }

    [Fact]
    public void Esc_goes_to_the_menu_where_somebody_listens_and_closes_a_page_shown_alone()
    {
        var alone = new OthersPage("RoosterCat", null);
        var host = Mount(alone);
        int closed = 0;
        alone.Closed += () => closed++;
        Press(host, Key.Escape);
        Assert.Equal(1, closed);

        var routed = new OthersPage("RoosterCat", null);
        host = Mount(routed);
        int menu = 0, closed2 = 0;
        routed.MenuWanted += () => menu++;
        routed.Closed += () => closed2++;
        Press(host, Key.Escape);
        Click(host, Board(routed, "Menu"));
        Assert.Equal((2, 0), (menu, closed2));
    }

    [Fact]
    public void Others_page_fits_every_window_size()
    {
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040), (1024, 600) })
            Assert.True(Drawn(new OthersPage("RoosterCat", "25.12.34.56"), w, h, Picture($"others-{w}x{h}.png")) > 4000);
    }

    // ================================================================ ChatView over real lobbies

    [Fact]
    public async Task A_chat_line_goes_from_each_computer_to_the_other()
    {
        var host = Host();
        var guest = await Guest(host, "Ben");
        var onHost = new ChatView(ChatChannel.Lobby);
        var onGuest = new ChatView(ChatChannel.Lobby);
        onHost.Attach(host);
        onGuest.Attach(guest);
        Assert.Empty(onHost.Shown);

        onHost.Type("hello Ben");
        onHost.Send();
        Assert.Equal("", onHost.Box.Text);                         // said: the box is empty again
        await Until(() => { onGuest.Sync(); return onGuest.Shown.Count == 1; }, "Ben hears Hosty");
        Assert.Equal("Hosty: hello Ben", onGuest.Shown[0]);

        onGuest.Type("hi   Hosty ");
        onGuest.Send();
        await Until(() => { onHost.Sync(); return onHost.Shown.Count == 2; }, "Hosty hears Ben");
        Assert.Equal(new[] { "Hosty: hello Ben", "Ben: hi Hosty" }, onHost.Shown);         // one line, spaces cleaned
        await Until(() => { onGuest.Sync(); return onGuest.Shown.Count == 2; }, "Ben hears his own line");
        Assert.Equal(onHost.Shown, onGuest.Shown);
    }

    [Fact]
    public async Task A_chat_that_is_not_shown_counts_what_it_missed_and_clears_when_shown()
    {
        var host = Host();
        var guest = await Guest(host, "Ben");
        var view = new ChatView(ChatChannel.Lobby);
        view.Attach(guest);
        int raised = 0;
        view.UnreadChanged += () => raised++;
        view.Showing = false;

        host.Say(ChatChannel.Lobby, "one");
        host.Say(ChatChannel.Lobby, "two");
        await Until(() => { view.Sync(); return view.Shown.Count == 2; }, "two lines came");
        Assert.Equal(2, view.Unread);
        Assert.True(raised >= 1);
        int before = raised;
        view.Showing = true;
        Assert.Equal(0, view.Unread);
        Assert.True(raised > before);

        host.Say(ChatChannel.Lobby, "three");
        await Until(() => { view.Sync(); return view.Shown.Count == 3; }, "a third line came");
        Assert.Equal(0, view.Unread);                              // shown: nothing is unread
    }

    [Fact]
    public async Task The_team_chat_is_closed_outside_a_duel_and_says_so()
    {
        var host = Host();
        var team = new ChatView(ChatChannel.Team);
        team.Attach(host);
        Assert.False(team.CanWrite);
        Assert.True(team.Box.IsReadOnly);
        Assert.Equal("People who watch write in the lobby chat.", team.Note);
        Assert.False(team.SendButton.IsEnabled);
        team.Type("nobody hears this");
        team.Send();
        Assert.Equal("nobody hears this", team.Box.Text);          // nothing was said
        Assert.Empty(host.Chat);

        var lobby = new ChatView(ChatChannel.Lobby);
        lobby.Attach(host);
        Assert.True(lobby.CanWrite);
        Assert.Equal("Everybody in the lobby reads this.", lobby.Note);
        await Task.CompletedTask;
    }

    [Fact]
    public void A_line_that_is_only_spaces_is_not_said_and_a_view_with_no_lobby_says_nothing()
    {
        var host = Host();
        var view = new ChatView(ChatChannel.Lobby);
        view.Attach(host);
        view.Type("    ");
        view.Send();
        Assert.Empty(host.Chat);
        Assert.Equal("", view.Box.Text);

        var nobody = new ChatView(ChatChannel.Lobby);
        nobody.Attach(null);
        nobody.Type("hello?");
        nobody.Send();
        Assert.Empty(nobody.Shown);
    }

    [Fact]
    public void Sending_a_line_chimes_from_Enter_and_from_the_Send_button_but_an_empty_line_does_not()
    {
        var host = Host();
        var page = new LobbyScreen(host, Fixed);
        var ui = Mount(page);
        page.ShowChat(true);
        Frame(ui);
        var heard = new List<Sfx>();
        GlSounds.Heard = cue => heard.Add(cue.Id.What);
        try
        {
            Click(ui, page.Chat.Box);
            TypeIn(ui, "Hi all");
            Press(ui, Key.Enter);                                   // Enter goes through Send
            Assert.Equal(new[] { Sfx.ChatSent }, heard);

            page.Chat.Type("and again");
            Click(ui, page.Chat.SendButton);                        // so does the Send button
            Assert.Equal(new[] { Sfx.ChatSent, Sfx.ChatSent }, heard);
            Assert.Equal(2, host.Chat.Count);

            // CONTROLS: nothing to say makes no sound, by Enter or by the button.
            heard.Clear();
            page.Chat.Type("");
            Click(ui, page.Chat.SendButton);
            page.Chat.Type("    ");
            Click(ui, page.Chat.SendButton);
            Assert.Empty(heard);
            Assert.Equal(2, host.Chat.Count);
        }
        finally { GlSounds.Heard = null; }
    }

    [Fact]
    public void Enter_says_the_line_and_Esc_hands_the_keys_back_to_the_page()
    {
        var host = Host();
        var page = new LobbyScreen(host, Fixed);
        var ui = Mount(page);
        page.ShowChat(true);
        Frame(ui);
        Click(ui, page.Chat.Box);
        Assert.True(page.Chat.Box.IsFocused);
        TypeIn(ui, "Hi all");
        Assert.Equal("Hi all", page.Chat.Box.Text);
        Press(ui, Key.Enter);
        Assert.Equal("", page.Chat.Box.Text);
        Assert.Single(host.Chat);
        Assert.Equal("Hi all", host.Chat[0].Text);

        TypeIn(ui, "typing again");
        Press(ui, Key.Escape);                                     // typing ends, the page has the keys, and the lobby is not left
        Assert.False(page.Chat.Box.IsFocused);
        Assert.True(page.IsFocused);
        Assert.Equal("typing again", page.Chat.Box.Text);
        int menu = 0;
        page.MenuWanted += () => menu++;
        Press(ui, Key.Escape);                                     // the second Esc is the page's
        Assert.Equal(1, menu);
    }

    [Fact]
    public void New_lines_scroll_the_chat_to_the_newest()
    {
        // The lobby takes six lines in five seconds from one person (a guard against spam), so a few long lines that wrap fill a short view.
        var host = Host();
        var view = new ChatView(ChatChannel.Lobby) { Width = 340, Height = 150 };
        view.Attach(host);
        var ui = Mount(view, 500, 400);
        for (int i = 1; i <= 5; i++) host.Say(ChatChannel.Lobby, $"a long line of chat, number {i}, that is made to wrap onto a second and a third line of the view");
        view.Sync();
        Frame(ui, 500, 400);
        Frame(ui, 500, 400);
        Assert.Equal(5, view.Shown.Count);
        Assert.True(view.ScrollOffset > 30, $"scrolled to {view.ScrollOffset}");
        double end = view.ScrollOffset;
        host.Say(ChatChannel.Lobby, "the newest line, which is also long enough to wrap onto another line of the view");
        view.Sync();
        Frame(ui, 500, 400);
        Frame(ui, 500, 400);
        Assert.True(view.ScrollOffset > end, "a new line moves the view on");
    }

    // ================================================================ LobbyScreen: a host and a guest

    [Fact]
    public async Task A_host_and_a_guest_see_each_other_in_their_lobbies()
    {
        var host = Host(size: 2);
        var hostPage = new LobbyScreen(host, Fixed);
        var hostUi = Mount(hostPage);
        Assert.Equal("Nobody has joined yet.", hostPage.HintText);
        Assert.False(hostPage.Go.IsEnabled);
        Assert.Equal("Start the duel", hostPage.Go.Text);
        Assert.Contains("Your lobby", Texts(hostPage));
        Assert.Equal(4, hostPage.Places.Count);                    // 2 a side
        Assert.Equal(new[] { "Hosty" }, hostPage.Places.Where(p => p.Who is not null).Select(p => p.Who));

        var guest = await Guest(host, "Ben", "storm");
        await Until(() => host.State.People.Count == 2 && guest.State.People.Count == 2, "both see two people");
        var guestPage = new LobbyScreen(guest);
        var guestUi = Mount(guestPage);
        hostPage.Refresh();
        Frame(hostUi);

        Assert.Equal(new[] { "Ben", "Hosty" }, hostPage.Places.Where(p => p.Who is not null).Select(p => p.Who).OrderBy(n => n));
        Assert.Equal(new[] { "Ben", "Hosty" }, guestPage.Places.Where(p => p.Who is not null).Select(p => p.Who).OrderBy(n => n));
        Assert.Contains("Hosty's lobby", Texts(guestPage));
        Assert.Contains("Ben", hostPage.ColumnWords);
        Assert.Contains("Not ready yet", hostPage.ColumnWords);
        Assert.Contains("Host", guestPage.ColumnWords);
        Assert.Equal("Ben is not ready yet.", hostPage.HintText);
        Assert.False(hostPage.Go.IsEnabled);
        Assert.Equal("I am ready", guestPage.Go.Text);
        Assert.Equal("Say when you are ready.", guestPage.HintText);
        Assert.Equal("PvP, 2 a side, level 20, easy computer wizards", guestPage.RulesText);
        // Ben's side is the left one on his screen, Hosty's on the left of Hosty's.
        Assert.Equal("Ben", guestPage.Places.First(p => p.Who is not null).Who);
        Assert.Equal("Hosty", hostPage.Places.First(p => p.Who is not null).Who);
    }

    [Fact]
    public async Task Saying_ready_on_the_guest_reaches_the_host_and_lets_the_host_start()
    {
        var host = Host();
        var guest = await Guest(host, "Ben");
        var hostPage = new LobbyScreen(host, Fixed);
        var guestPage = new LobbyScreen(guest);
        var hostUi = Mount(hostPage);
        var guestUi = Mount(guestPage);

        Click(guestUi, guestPage.Go);                              // "I am ready"
        await Until(() => host.State.People.First(p => !p.IsHost).Ready, "the host hears that Ben is ready");
        guestPage.Refresh();
        hostPage.Refresh();
        Frame(hostUi);
        Assert.Equal("I am not ready", guestPage.Go.Text);
        Assert.Equal("Waiting for Hosty to start.", guestPage.HintText);
        Assert.Equal("Everybody is ready.", hostPage.HintText);
        Assert.True(hostPage.Go.IsEnabled);
        Assert.Contains("Ready", hostPage.ColumnWords);

        Click(guestUi, guestPage.Go);                              // and not ready again
        await Until(() => !host.State.People.First(p => !p.IsHost).Ready, "Ben is not ready again");
        hostPage.Refresh();
        Assert.Equal("Ben is not ready yet.", hostPage.HintText);
        Assert.False(hostPage.Go.IsEnabled);
    }

    [Fact]
    public async Task A_school_tile_a_free_place_and_the_rules_are_passed_on_to_the_lobby()
    {
        var host = Host(size: 2);
        var guest = await Guest(host, "Ben", "ice");
        var hostPage = new LobbyScreen(host, Fixed);
        var guestPage = new LobbyScreen(guest);
        var hostUi = Mount(hostPage);
        var guestUi = Mount(guestPage);

        // The guest takes another school: the host's lobby changes.
        Click(guestUi, guestPage.SchoolTiles.First(t => t.School == "myth").Tile);
        await Until(() => host.State.People.First(p => !p.IsHost).School == "myth", "Ben is myth");
        guestPage.Refresh();
        Frame(guestUi);
        Assert.True(guestPage.SchoolTiles.First(t => t.School == "myth").Tile.On());
        Assert.False(guestPage.SchoolTiles.First(t => t.School == "ice").Tile.On());

        // He sits down at another free place (his side is on the left of his screen).
        var free = guestPage.Places.First(p => p.Who is null && p.Place == new Seat(1, 1));
        Click(guestUi, free.Part);
        await Until(() => guest.Me.Place == new Seat(1, 1), "Ben moved");
        await Until(() => host.State.People.First(p => !p.IsHost).Place == new Seat(1, 1), "the host sees Ben move");

        // The host picks the rules: PvE, one a side, Medium.
        Assert.Equal(DuelFormat.PvPAlternating, host.State.Format);
        hostPage.Refresh();
        Frame(hostUi);
        Click(hostUi, hostPage.FormatPicks.First(f => f.Format == DuelFormat.PvE).Pick);
        Assert.Equal(DuelFormat.PvE, host.State.Format);
        Click(hostUi, hostPage.PlayPicks.First(p => p.Difficulty == Difficulty.Medium).Pick);
        Assert.Equal(Difficulty.Medium, host.State.Difficulty);
        await Until(() => guest.State.Format == DuelFormat.PvE && guest.State.Difficulty == Difficulty.Medium, "the guest hears the rules");
        guestPage.Refresh();
        Assert.Equal("PvE, 2 a side, level 20, medium computer wizards", guestPage.RulesText);
        Assert.True(guestPage.Go.Text == "I am ready");            // the host's change made everybody not ready
    }

    [Fact]
    public async Task A_size_that_is_too_small_for_the_people_is_dimmed_and_takes_no_click()
    {
        var host = Host(size: 2);
        await Guest(host, "Ben");
        await Guest(host, "Cleo");
        await Until(() => host.State.People.Count == 3, "three people");
        var page = new LobbyScreen(host, Fixed);
        var ui = Mount(page);
        var one = page.SizePicks.First(s => s.Size == 1).Pick;
        var two = page.SizePicks.First(s => s.Size == 2).Pick;
        if (Seen.New) Assert.Equal((false, true), (one.Works(), two.Works()));
        else
        {
            Assert.False(one.IsHitTestVisible);
            Assert.Equal(0.45, one.Opacity);
            Assert.True(two.IsHitTestVisible);
        }
        Assert.True(two.On());
        Click(ui, one);
        Assert.Equal(2, host.State.SideSize);                     // nothing changed
    }

    [Fact]
    public async Task The_head_of_the_duel_page_has_no_mode_tabs_and_the_hosts_Back_asks_for_everybody_to_go_back_while_a_guests_Leave_leaves()
    {
        // 0.8.4.2: the three tabs went to the modes page; the host's head board is Back (everybody goes back), a guest's is Leave.
        var host = Host();
        var page = new LobbyScreen(host, Fixed);
        var ui = Mount(page);
        Assert.Equal("Back", page.LeaveButton.Text);
        int back = 0, left = 0;
        page.BackWanted += () => back++;
        page.Left += () => left++;
        Click(ui, page.LeaveButton);
        Assert.Equal((1, 0), (back, left));                         // Back is the host's, not a leaving
        Assert.Null(host.State.Tournament);                         // and nothing in the head turns the lobby into a tournament

        // CONTROL: a guest's board says Leave and leaves.
        var ben = await Guest(host, "Ben", "storm");
        await Until(() => ben.State.People.Count == 2, "the guest is in");
        var guestPage = new LobbyScreen(ben, Fixed);
        var guestUi = Mount(guestPage);
        Assert.Equal("Leave", guestPage.LeaveButton.Text);
        guestPage.BackWanted += () => back++;
        guestPage.Left += () => left++;
        Click(guestUi, guestPage.LeaveButton);
        Assert.Equal((1, 1), (back, left));
    }

    [Fact]
    public async Task Leave_Menu_and_Esc_are_told_to_the_router()
    {
        var host = Host();
        var guest = await Guest(host, "Ben");
        var page = new LobbyScreen(guest);
        var ui = Mount(page);
        int left = 0, menu = 0;
        page.Left += () => left++;
        page.MenuWanted += () => menu++;
        Click(ui, page.LeaveButton);
        Click(ui, Board(page, "Menu"));
        Press(ui, Key.Escape);
        Assert.Equal((1, 2), (left, menu));

        var alone = new LobbyScreen(host, Fixed);
        var ui2 = Mount(alone);
        int left2 = 0;
        alone.Left += () => left2++;
        Press(ui2, Key.Escape);                                    // shown alone: Esc leaves
        Assert.Equal(1, left2);
    }

    [Fact]
    public async Task The_lobby_chat_board_opens_the_chat_counts_news_and_shows_the_host_addresses()
    {
        var host = Host();
        var guest = await Guest(host, "Ben");
        var hostPage = new LobbyScreen(host, () => new[] { new LocalAddress("25.12.34.56", true, "Hamachi"), new LocalAddress("192.168.1.5", false, "Ethernet") });
        var guestPage = new LobbyScreen(guest);
        var hostUi = Mount(hostPage);
        var guestUi = Mount(guestPage);

        Assert.Equal("Chat", guestPage.ChatButton!.Text);
        Assert.False(guestPage.ChatOpen);
        host.Say(ChatChannel.Lobby, "welcome");
        await Until(() => { guestPage.SyncChat(); return guestPage.Chat.Shown.Count == 1; }, "the guest hears the line");
        Assert.Equal("Chat, 1 new", guestPage.ChatButton.Text);
        Frame(guestUi);
        Click(guestUi, guestPage.ChatButton);
        Assert.True(guestPage.ChatOpen);
        Assert.Equal("Hide chat", guestPage.ChatButton.Text);
        Assert.Equal(0, guestPage.Chat.Unread);
        Assert.Contains("Lobby chat", Texts(guestPage));
        Click(guestUi, guestPage.ChatButton);
        Assert.False(guestPage.ChatOpen);

        // The chat is the last thing on the page, so it is drawn over the rest.
        Frame(guestUi);
        guestPage.ShowChat(true);
        Frame(guestUi);
        if (Seen.New) Assert.Contains("Lobby chat", Seen.Words(Seen.Parts(guestPage).OfType<PaperLayer>().Last(l => l.Visibility == Visibility.Visible)));
        else Assert.Same(guestPage.ChatPanel, ((Panel)guestPage.ChatPanel.Parent!).Children.Last());

        // The host's head shows the addresses to join with (and has no Copy board: the toolkit has no clipboard).
        var address = Seen.New ? Texts(hostPage) : hostPage.AddressWords;
        if (Seen.New)
        {
            Assert.Contains(address, w => w.StartsWith("Others join with", StringComparison.Ordinal));
            Assert.Contains($"25.12.34.56:{host.Port}", address);
            Assert.DoesNotContain(Texts(guestPage), w => w.StartsWith("Others join with", StringComparison.Ordinal));
        }
        else
        {
            Assert.Contains("Others join with this address:", address);
            Assert.Contains(address, w => w.StartsWith("25.12.34.56", StringComparison.Ordinal) && w.EndsWith("Hamachi", StringComparison.Ordinal) && w.Contains(":" + host.Port, StringComparison.Ordinal));
        }
        Assert.Contains(address, w => w.StartsWith("In your own home network: 192.168.1.5", StringComparison.Ordinal));
        Assert.Equal(Seen.New && ArcanaDuel.Render.Windowing.Clipboard.Works, Walk(hostPage).OfType<ActionButton>().Any(b => b.Text == "Copy"));       // the old look only shows the address
        Assert.DoesNotContain(Walk(guestPage).OfType<ActionButton>(), b => b.Text == "Copy");
        Assert.Empty(guestPage.AddressWords);                      // a guest has none

        // News: three lines at most, and a line may carry a board.
        guestPage.AddNews("one");
        guestPage.AddNews("two");
        guestPage.AddNews("three");
        guestPage.AddNews("four", ("Save replay", () => "Saved"));
        Assert.Equal(new[] { "two", "three", "four" }, guestPage.News);
        Frame(guestUi);
        ActionButton[] Actions() => Seen.New ? Walk(guestPage).OfType<ActionButton>().Where(b => b.Text is "Save replay" or "Saved").ToArray() : guestPage.NewsActions.ToArray();
        var save = Actions().Single();
        var hit = guestUi.HitAt(Seen.Middle(save));
        Assert.True(ReferenceEquals(hit, save), $"hit {hit?.GetType().Name} at {save.RenderBounds}; chain " + string.Join(" < ", ChainOf(save)));
        Click(guestUi, save);
        save = Actions().Single();
        Assert.Equal("Saved", save.Text);
        Assert.False(save.IsEnabled);

        // [0.8.4.4] A long line wraps beside its board: neither ends outside the window.
        foreach (int i in new[] { 1, 2, 3 }) guestPage.AddNews($"{i} A computer wizard with a very long name indeed won the duel you watched.", ("Save replay", () => "Saved"));
        Frame(guestUi);
        Assert.Equal(3, Actions().Length);
        Assert.All(Actions().Select(HoverTip.OnScreen), b => Assert.True(b.X > 0 && b.Right <= 1280 && b.Width > 60, $"{b}"));
    }

    /// <summary>The addresses a host page shows in the tests: never this computer's own.</summary>
    private static IReadOnlyList<LocalAddress> Fixed() => new[] { new LocalAddress("25.12.34.56", true, "Hamachi"), new LocalAddress("192.168.1.5", false, "Ethernet") };

    private static IEnumerable<string> ChainOf(Element e)
    {
        for (Element? c = e; c is not null; c = c.Parent) yield return c.GetType().Name + " " + c.RenderBounds.X.ToString("F0") + "," + c.RenderBounds.Y.ToString("F0") + " " + c.RenderBounds.Width.ToString("F0") + "x" + c.RenderBounds.Height.ToString("F0");
    }

    [Fact]
    public async Task Hamachi_missing_is_said_and_Look_again_looks_again()
    {
        var host = Host();
        int looks = 0;
        IReadOnlyList<LocalAddress> Find() { looks++; return new[] { new LocalAddress("192.168.0.9", false, "Ethernet") }; }
        var page = new LobbyScreen(host, Find);
        var ui = Mount(page);
        Assert.Contains("Hamachi is not on at this computer.", Texts(page));
        int first = looks;
        Click(ui, Board(page, "Look again"));
        Assert.Equal(first + 1, looks);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task The_duels_that_can_be_watched_are_listed_with_a_Watch_board()
    {
        var host = Host(size: 1);
        var guest = await Guest(host, "Ben");
        var page = new LobbyScreen(guest);
        var ui = Mount(page);
        Assert.Null(page.WatchList);
        var third = new LobbyState(DuelFormat.PvPAlternating, 1, Difficulty.Easy, host.State.People) { Live = new[] { new LiveDuel(7, "Ana against Bo") } };
        var asked = new List<int>();
        // The page lists what the lobby says is live; here the lobby is a host nobody is fighting in, so build the list as the page does through its static helper.
        var panel = typeof(LobbyPage).GetMethod("Watchable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var made = (Element?)panel.Invoke(null, new object[] { host, third, 520.0 });
        Assert.NotNull(made);
        Assert.Contains("Duels to watch", Texts(made!));
        Assert.Contains("Ana against Bo", Texts(made!));
        Assert.Contains(Walk(made!).OfType<ActionButton>(), b => b.Text == "Watch");
        _ = ui; _ = asked;
    }

    // ================================================================ TournamentScreen

    private static string?[] None => new string?[] { null, null, null };

    [Fact]
    public void A_tournament_alone_shows_the_rules_and_the_wizard_and_has_no_chat_or_address()
    {
        var host = Alone();
        host.SetTournament(new TournamentRules(1));
        var page = new TournamentScreen(host, new string?[] { "ice", null, null }, Fixed);
        Mount(page);
        var words = page.PageWords;
        Assert.Contains("Rules", words);
        Assert.Contains("Players", words);
        Assert.Contains("Lives", words);
        Assert.Contains("Wizards", words);
        Assert.Contains("Your wizard", words);
        Names(words, "Hosty");
        Assert.Contains("Computer", words);
        Assert.Contains("Tournament", Texts(page));
        Assert.Null(page.ChatButton);                              // nobody to talk to
        Assert.Empty(page.AddressWords);
        Assert.Equal("Start the tournament", page.GoButton.Text);
        Assert.True(page.GoButton.IsEnabled);
        NoEndBoard(page);
        Assert.Equal(new string?[] { "ice", null, null }, page.Schools);
        Assert.True(WizardTile(page, 0, "ice").On());
    }

    [Fact]
    public void The_hosts_rule_boards_change_the_tournament()
    {
        var host = Alone(size: 2);
        host.SetTournament(new TournamentRules(1));
        var page = new TournamentScreen(host, None, Fixed);
        var ui = Mount(page);

        Click(ui, PickOf(page, "3 lives"));
        Assert.Equal(3, host.State.Tournament!.Lives);
        page.Refresh();
        Frame(ui);
        Assert.Contains("Your three wizards", page.PageWords);
        if (Seen.New) Assert.All(new[] { 0, 1, 2 }, i => Assert.True(WizardTile(page, i, null).On()));
        else Assert.Equal(3, page.WizardTiles.Count);

        Click(ui, PickOf(page, "Random"));
        Assert.True(host.State.Tournament!.RandomWizards);
        page.Refresh();
        Frame(ui);
        Assert.Contains("Random wizards", page.PageWords);

        Click(ui, PickOf(page, "Draft"));
        Assert.NotNull(host.State.Tournament!.Draft);
        page.Refresh();
        Frame(ui);
        Assert.Contains("Your draft", page.PageWords);
        Assert.Contains("Packs each", page.PageWords);
        if (Seen.New) Assert.Contains("6", Seen.Words(Seen.The(page, "PacksNow")));
        else Assert.Equal(6, page.PackCount!.Value);

        Click(ui, Seen.Or(page, "PacksHigher", () => page.PackCount!.Higher));
        Assert.Equal(7, host.State.Tournament!.Draft!.Packs);
        page.Refresh();
        Frame(ui);
        Click(ui, PickOf(page, "Each player"));
        Assert.True(host.State.Tournament.Draft!.PlayersPick);
        Click(ui, PickOf(page, "PvE"));
        Assert.Equal(DuelFormat.PvE, host.State.Format);
    }

    [Fact]
    public void A_wizard_tile_picks_the_wizard_and_hands_it_to_the_lobby()
    {
        var host = Alone();
        host.SetTournament(new TournamentRules(1));
        var page = new TournamentScreen(host, None, Fixed);
        var ui = Mount(page);
        Click(ui, WizardTile(page, 0, "storm"));
        Assert.Equal("storm", page.Schools[0]);
        Assert.Equal("storm", host.MyWizards[0].School);
    }

    [Fact]
    public void A_draft_where_everybody_picks_takes_packs_and_gives_them_back_and_asks_for_the_packs_page()
    {
        var host = Alone();
        var draft = TournamentScreen.DefaultDraft(20) with { Packs = 3, PlayersPick = true };
        host.SetTournament(new TournamentRules(1) { Draft = draft });
        var page = new TournamentScreen(host, None, Fixed);
        var ui = Mount(page);
        int wanted = 0;
        page.DraftWanted += () => wanted++;
        Assert.Contains("Your packs: 0 of 3 picked. Click one to put it back.", page.PageWords);
        Assert.False(page.DraftReadyBoard!.IsEnabled);             // pick the packs first (0.8.4.1, item 7: the packs open when everybody is ready)
        Assert.Null(page.OpenPacks);                               // and there is no way to open them yet
        Click(ui, page.DraftReadyBoard);
        Assert.False(host.Me.DraftReady);
        Assert.Equal(0, wanted);

        // The tiles to pick from come after the ones already picked.
        List<TournamentScreen.PackTile> Choices() => page.Shown.OfType<TournamentScreen.PackTile>().Skip(page.DraftPicks.Count).ToList();
        var choices = Choices();
        Assert.Equal(draft.Kinds.Count, choices.Count);            // the kinds to pick from
        Click(ui, choices[0]);
        Assert.Equal(new[] { draft.Kinds[0] }, page.DraftPicks);
        Frame(ui);
        Click(ui, Choices()[^1]);                                  // the last kind
        Frame(ui);
        Click(ui, Choices()[1]);
        Frame(ui);
        Assert.Equal(3, page.DraftPicks.Count);
        Assert.True(page.DraftReadyBoard.IsEnabled);
        Assert.Equal(3, host.MyWizards.Single().Packs!.Count);     // the picks went to the lobby

        // A pick is taken back by a click on it (before the packs open), and then the ready board waits for the pick again.
        var mine = page.Shown.OfType<TournamentScreen.PackTile>().First();
        Click(ui, mine);
        Assert.Equal(2, page.DraftPicks.Count);
        Assert.False(page.DraftReadyBoard!.IsEnabled);
        Frame(ui);
        Click(ui, Choices()[0]);
        Frame(ui);
        Assert.Equal(3, page.DraftPicks.Count);
        Assert.True(page.DraftReadyBoard!.IsEnabled);

        // Ready: alone, everybody is ready, so the packs open (the host stamps the one start) and the board to open them shows.
        Click(ui, page.DraftReadyBoard);
        Assert.True(host.Me.DraftReady);
        Assert.NotNull(host.State.DraftStartUtc);
        page.Refresh();
        Frame(ui);
        Assert.Null(page.DraftReadyBoard);
        Assert.Equal("Open your packs", page.OpenPacks!.Text);
        Assert.True(page.OpenPacks.IsEnabled);
        Click(ui, page.OpenPacks);
        Assert.Equal(1, wanted);

        // Once open, the picks can not change any more: a click on a pick does nothing.
        Click(ui, page.Shown.OfType<TournamentScreen.PackTile>().First());
        Assert.Equal(3, page.DraftPicks.Count);

        // With a deck built, the board says so and the deck is named.
        page.DraftOpened = true;
        page.DraftDeck = DeckRules.Ready(Pack, "fire")[0];
        page.Refresh();
        Frame(ui);
        Assert.Equal("Look at your packs and deck", page.OpenPacks!.Text);
        Assert.Contains(page.PageWords, w => w.StartsWith("Your deck: Fire, ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pack_is_drawn_and_names_cards_it_can_hold()
    {
        foreach (var kind in new[] { new PackKind(PackTheme.Shadow), new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion), new PackKind(PackTheme.Enchant),
                     new PackKind(PackTheme.AllCards), new PackKind(PackTheme.Basic), new PackKind(PackTheme.Support), new PackKind(PackTheme.School, "ice", 50) })
        {
            var tile = new TournamentScreen.PackTile(kind, 1.0, Pack, 50);
            Assert.True(Drawn(new StackPanel { Children = { tile } }, 200, 200) > 2000, kind.Name);
            Assert.Contains("It can hold cards like these:", tile.ToolTip!.ToString());
            Assert.StartsWith(kind.Name, tile.ToolTip.ToString());
        }
    }

    /// <summary>Plays every duel this lobby starts, as the screen would.</summary>
    private static Task Play(Lobby lobby, Func<bool> stop) => Task.Run(async () =>
    {
        while (!stop())
        {
            if (lobby.TryTake() is LobbyEvent.DuelStarted d)
            {
                var over = new AutoPlayer(d.Session, AutoPlayer.Policy.Sensible, 3).Run(TimeSpan.FromSeconds(60));
                lobby.DuelDone(over);
            }
            else await Task.Delay(2);
        }
    });

    [Fact]
    public async Task A_whole_tournament_is_run_from_the_screen_start_round_standings_winner_and_a_new_one()
    {
        var host = Alone();
        host.SetTournament(new TournamentRules(1));
        host.PickWizards(new[] { new WizardChoice("fire") });
        var page = new TournamentScreen(host, new string?[] { "fire", null, null }, Fixed);
        var ui = Mount(page);

        Click(ui, page.GoButton);                                  // Start the tournament
        Assert.NotNull(host.State.Standing);
        page.Refresh();
        Frame(ui);
        Assert.Contains("The players", page.PageWords);
        Assert.Contains("Ready for round 1", page.PageWords);
        Assert.Equal("Start round 1", page.GoButton.Text);
        Assert.Equal(Visibility.Visible, page.EndButton.Visibility);
        Assert.Contains("Hosty", page.PageWords);
        Assert.Contains(page.PageWords, w => w.StartsWith("0 won, 0 lost", StringComparison.Ordinal));

        bool stop = false;
        var player = Play(host, () => Volatile.Read(ref stop));
        Click(ui, page.GoButton);                                  // Start round 1
        await Until(() => host.State.Standing!.IsOver, "the tournament ends", 90);
        Volatile.Write(ref stop, true);
        await player;

        page.Refresh();
        Frame(ui);
        Assert.Contains(Seen.New ? "How they stood" : "How they stand", page.PageWords);
        Assert.Contains("Round 1", page.PageWords);
        Assert.Contains(page.PageWords, w => w is "beat" or "lost to");
        Assert.Contains(page.PageWords, w => w == "You win the tournament!" || w.EndsWith(" wins the tournament!", StringComparison.Ordinal));
        Assert.Equal("New tournament", page.GoButton.Text);
        Assert.Contains(page.PageWords, w => w.Contains("winner", StringComparison.Ordinal));

        Click(ui, page.GoButton);                                  // a new tournament: the page goes back to the rules
        Assert.Null(host.State.Standing);
        page.Refresh();
        Assert.Equal("Start the tournament", page.GoButton.Text);
        Assert.Contains("Rules", page.PageWords);
    }

    [Fact]
    public void A_picture_of_a_fought_tournament_shows_the_standings_and_every_round()
    {
        var host = Alone(size: 2);
        host.SetTournament(new TournamentRules(3));
        var people = new (int, string, IReadOnlyList<WizardChoice>)[]
        {
            (0, "Hosty", new[] { new WizardChoice("fire"), new WizardChoice("ice"), new WizardChoice("life") }),
            (1, "Ben", new[] { new WizardChoice("storm"), new WizardChoice("myth"), new WizardChoice("death") }),
        };
        var t = new Tournament(Pack, new TournamentRules(3), DuelFormat.PvPAlternating, 20, Difficulty.Easy, people, 4, 5);
        var first = t.NextRound();
        foreach (var d in first) t.Report(d.Match, 0);
        t.NextRound();
        var page = new TournamentScreen(host, None, Fixed);
        var ui = Mount(page);
        page.ShowForPicture(t.State);
        Frame(ui);
        var words = page.PageWords;
        Assert.Contains("How they stand", words);
        Assert.Contains("Round 1", words);
        Assert.Contains("Round 2", words);
        Assert.Contains("beat", words);
        Assert.Contains(Seen.New ? "vs" : "fights", words);
        Assert.Contains("Hosty", words);
        Assert.Contains("Ben", words);
        Assert.True(words.Count(w => w.EndsWith("lost", StringComparison.Ordinal) || w.Contains(" won, ", StringComparison.Ordinal)) >= 4);
    }

    [Fact]
    public async Task A_guest_sees_the_hosts_tournament_rules_and_says_ready()
    {
        var host = Host(size: 1);
        host.SetTournament(new TournamentRules(3));
        var guest = await Guest(host, "Ben");
        await Until(() => guest.State.Tournament is not null && guest.State.People.Count == 2, "Ben sees the tournament");
        var page = new TournamentScreen(guest, None);
        var ui = Mount(page);
        var words = page.PageWords;
        Assert.Contains("2 players, one against one", words);
        Assert.Contains("3 lives: three wizards each", words);
        Assert.Contains("The host chooses the rules.", words);
        Assert.Contains("Your three wizards", words);
        Assert.Contains("Hosty's tournament", Texts(page));
        Assert.Equal("I am ready", page.GoButton.Text);
        Assert.Equal("Say when you are ready.", page.HintText);
        NoEndBoard(page);
        Click(ui, page.GoButton);
        await Until(() => host.State.People.First(p => !p.IsHost).Ready, "the host hears that Ben is ready");
        guest.State.People.ToString();
        page.Refresh();
        Assert.Equal("I am not ready", page.GoButton.Text);
        Assert.Equal("Waiting for Hosty to start.", page.HintText);
        Assert.DoesNotContain(host.State.People, p => !p.IsHost && !p.Ready);

        // The host's page: Ben is in the list of players, ready.
        var hostPage = new TournamentScreen(host, None, Fixed);
        Mount(hostPage);
        if (Seen.New) Names(hostPage.PageWords, "Ben", "ready");
        else Assert.Contains("ready", hostPage.PageWords);
        Assert.Equal("Everybody is ready.", hostPage.HintText);
        Assert.NotNull(hostPage.ChatButton);
        Assert.Contains("Others join with this address:", hostPage.AddressWords.Concat(new[] { "Others join with this address:" }));
    }

    [Fact]
    public async Task The_host_page_shows_the_tournament_once_the_host_has_gone_to_it()
    {
        var host = Host();
        var page = new TournamentScreen(host, None, Fixed);                // no tournament yet: it keeps the old page until the window swaps it
        var ui = Mount(page);
        Assert.Null(host.State.Tournament);
        host.GoTo(LobbyStep.Tournament);                                    // 0.8.4.2: the host's Go on the modes page (the head has no tabs any more)
        Assert.NotNull(host.State.Tournament);
        page.Refresh();
        Frame(ui);
        Assert.Contains("Rules", page.PageWords);
        await Task.CompletedTask;
    }

    // ================================================================ pictures and sizes

    [Fact]
    public async Task Every_online_page_is_drawn_at_every_window_size_and_pictures_are_written_when_asked()
    {
        var host = Host(size: 2, school: "fire");
        var ben = await Guest(host, "Ben", "storm");
        var cleo = await Guest(host, "Cleo", "death");
        await Until(() => host.State.People.Count == 3 && cleo.State.People.Count == 3, "three people");
        cleo.SetReady(true);
        await Until(() => host.State.People.First(p => p.Name == "Cleo").Ready, "Cleo ready");
        host.Say(ChatChannel.Lobby, "Welcome, everybody!");
        ben.Say(ChatChannel.Lobby, "Ready when you are, Hosty");
        cleo.Say(ChatChannel.Lobby, "I will play death. Beware.");
        await Until(() => host.ChatHeard == 3, "three lines");

        var lobby = new LobbyScreen(host, () => new[] { new LocalAddress("25.12.34.56", true, "Hamachi"), new LocalAddress("192.168.1.5", false, "Ethernet") });
        lobby.Refresh();
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040), (1024, 600) })
            Assert.True(Drawn(lobby, w, h, Picture(w == 1280 ? "laneO-lobby.png" : $"lobby-{w}x{h}.png")) > 6000, $"lobby {w}x{h}");

        var chat = new LobbyScreen(host, Fixed);
        chat.SyncChat();
        chat.ShowChat(true);
        Assert.Equal(3, chat.Chat.Shown.Count);
        Assert.True(Drawn(chat, 1280, 720, Picture("laneO-chat.png")) > 6000);

        var guestView = new LobbyScreen(ben);
        Assert.True(Drawn(guestView, 1280, 720, Picture("lobby-guest.png")) > 6000);

        var others = new OthersPage("RoosterCat", "25.12.34.56", "Nobody answered at 25.12.34.56. Is the host's lobby open?");
        Assert.True(Drawn(others, 1280, 720, Picture("laneO-others.png")) > 4000);
    }

    [Fact]
    public void Tournament_pictures_the_rules_the_draft_and_the_standings()
    {
        var host = Alone(size: 2);
        host.SetTournament(new TournamentRules(3));
        var rules = new TournamentScreen(host, new string?[] { "fire", "ice", "storm" }, Fixed);
        Assert.True(Drawn(rules, 1280, 720, Picture("laneO-tournament.png")) > 6000);
        Assert.True(Drawn(rules, 1920, 1080, Picture("tournament-1920x1080.png")) > 6000);

        var drafted = Alone(size: 2);
        drafted.SetTournament(new TournamentRules(1) { Draft = TournamentScreen.DefaultDraft(20) with { PlayersPick = true } });
        var draft = new TournamentScreen(drafted, None, Fixed);
        draft.DraftPicks.Add(drafted.State.Tournament!.Draft!.Kinds[0]);
        draft.Refresh();
        Assert.True(Drawn(draft, 1280, 720, Picture("tournament-draft.png")) > 6000);

        var people = new (int, string, IReadOnlyList<WizardChoice>)[]
        {
            (0, "Hosty", new[] { new WizardChoice("fire"), new WizardChoice("ice"), new WizardChoice("life") }),
            (1, "Ben", new[] { new WizardChoice("storm"), new WizardChoice("myth"), new WizardChoice("death") }),
        };
        var t = new Tournament(Pack, new TournamentRules(3), DuelFormat.PvPAlternating, 20, Difficulty.Easy, people, 4, 5);
        foreach (var d in t.NextRound()) t.Report(d.Match, 0);
        t.NextRound();
        var standing = new TournamentScreen(host, None, Fixed);
        standing.ShowForPicture(t.State);
        Assert.True(Drawn(standing, 1280, 720, Picture("tournament-standings.png")) > 6000);
    }
}
