using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Round 4a, the integration seam: the router reaches EVERY page the WPF game shows and none of them is a coming-soon board. Every menu action is driven from the title and from the start
/// screen, each must land on the real page (route and type), and the lobby pump (a 40 ms tick of the router) must deliver what a lobby has to tell. A control proves the check itself
/// would fire on a coming-soon board.
/// </summary>
[Collection("GlSounds")]
public class AppRouterRoutingTests : IDisposable
{
    private const int W = 1280, H = 720;
    private const double StepMs = 17;
    private readonly ITestOutputHelper output;
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-r4a-" + Guid.NewGuid().ToString("N"));
    private readonly string guestFolder = Path.Combine(Path.GetTempPath(), "wd-r4a-g-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    public AppRouterRoutingTests(ITestOutputHelper output) => this.output = output;

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (string f in new[] { folder, guestFolder })
            try { if (Directory.Exists(f)) Directory.Delete(f, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>A router with <paramref name="who"/> signed in (nobody when null), on the title or on the start screen, with a duel clock of hand.</summary>
    private AppRouter Router(string? who = "Morgana", bool title = true, string? at = null, PlaySpeed speed = PlaySpeed.Instant, bool host = false)
    {
        string where = at ?? folder;
        var settings = new Settings { Speed = speed };
        if (who is not null) settings = settings with { LastPlayer = new PlayerStore(Path.Combine(where, "players")).SignIn(who, out _)!.Name };
        settings.Save(where);
        var router = new AppRouter(where, title) { DuelClock = () => now, HostPort = host ? 0 : Lobby.DefaultPort };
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

    /// <summary>The gate: the router shows the page it should, a real one. A coming-soon board (or a page the router does not know) fails here.</summary>
    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        Assert.NotEqual(AppRouter.Route.ComingSoon, router.CurrentRoute);
        Assert.Null(router.ComingSoonTitle);
        Assert.IsNotType<ComingSoon>(router.Current);
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    /// <summary>One frame of the router: the clock of the duels goes on, the router is ticked (its duel screen and its lobby pump with it).</summary>
    private void Frame(AppRouter router, double seconds = StepMs / 1000)
    {
        now = now.AddMilliseconds(seconds * 1000);
        router.Tick(seconds);
        router.Host.Layout(W, H);               // a page on the host takes the keys and runs its timers and animations once it is laid out
    }

    /// <summary>Frames of every router until the condition holds (false when it did not within the wall seconds).</summary>
    private bool Pump(Func<bool> until, double wallSeconds, params AppRouter[] routers)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > wallSeconds) return false;
            foreach (var r in routers) Frame(r, 0.05);          // more than the pump's 40 ms, so every frame takes the events
            Thread.Sleep(5);
        }
        return true;
    }

    private static DuelChoices Pve(int seed) => new() { Seed = seed, Format = DuelFormat.PvE, SideSize = 1 };

    private static void CommandDriver(AppRouter router)
    {
        if (router.Current is not DuelScreen { InputShown: true } || router.Session is not { IsChoosing: true } session) return;
        var view = session.View;
        foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipCost))
        {
            var options = Targeting.For(view, card);
            Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
            if (options.NeedsChoice && target is null) continue;
            if (WhyNot.Cast(view, card.Id, true) is not null) continue;
            if ((options.Several && options.Choices.Count > 1 ? session.CastOn(card.Id, new[] { options.Choices[0] }) : session.Cast(card.Id, target)).Accepted) { Confirm(session); return; }
        }
        session.Pass();
        Confirm(session);
    }

    /// <summary>U32 (update 0.8.4.3): a team battle has no Confirm step — a single-player pick commits at once, so there is nothing for a driver to
    /// confirm. Kept as a no-op at the old call sites so the driving flow reads unchanged.</summary>
    private static void Confirm(DuelSession session) { }

    private bool PlayToEnd(AppRouter router, double seconds = 90)
    {
        var wall = Stopwatch.StartNew();
        while (router.CurrentRoute != AppRouter.Route.End)
        {
            if (wall.Elapsed.TotalSeconds > seconds || router.CurrentRoute != AppRouter.Route.Duel) return false;
            CommandDriver(router);
            Frame(router);
        }
        return true;
    }

    // ---------------------------------------------------------------- the title

    [Fact]
    public void Title_Schools_Sandbox_Options_and_Play_with_others_are_the_real_pages_and_Back_comes_back()
    {
        var router = Router();
        Expect<TitleScreen>(router, AppRouter.Route.Title);
        foreach (var (board, route) in new[] { ("Schools", AppRouter.Route.Schools), ("Change player", AppRouter.Route.SignIn), ("Play with others", AppRouter.Route.Others) })
        {
            ClickButton(router, board);
            if (route == AppRouter.Route.Schools) Expect<SchoolsPage>(router, route);
            else if (route == AppRouter.Route.SignIn) Expect<SignInPage>(router, route);
            else Expect<OthersPage>(router, route);
            ClickButton(router, "Back");
            Expect<TitleScreen>(router, AppRouter.Route.Title);
        }
    }

    [Fact]
    public void Title_Play_with_others_signs_in_first_when_nobody_is_and_then_shows_the_page()
    {
        var router = Router(who: null);
        ClickButton(router, "Play with others");
        Expect<SignInPage>(router, AppRouter.Route.SignIn);
        Draw2DSurface.RenderRgba(W, H, c => router.Render(c));              // the page takes the keys when it is first drawn
        foreach (char c in "Zed") router.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));
        ClickButton(router, "Sign in");
        Expect<OthersPage>(router, AppRouter.Route.Others);
        Assert.Equal("Zed", router.Player?.Name);
        ClickButton(router, "Menu");
        Expect<TitleScreen>(router, AppRouter.Route.Title);
    }

    [Fact]
    public void Title_Play_goes_to_the_modes_page_for_a_signed_in_player_and_Duel_goes_on_to_start()
    {
        var router = Router();
        ClickButton(router, "Play");
        Expect<ModesPage>(router, AppRouter.Route.Modes);                    // 0.8.4.2: Play opens the modes page, not the duel setup
        Assert.Equal("Morgana", router.Player?.Name);
        ClickButton(router, "Go");                                           // the Duel is picked first
        Expect<StartScreen>(router, AppRouter.Route.Start);
    }

    // ---------------------------------------------------------------- the start screen

    [Fact]
    public void Start_every_menu_action_is_the_real_page_and_Back_comes_back()
    {
        var router = Router(title: false);
        Expect<StartScreen>(router, AppRouter.Route.Start);
        var seen = new List<AppRouter.Route>();
        void Round<T>(string board, AppRouter.Route route, string back = "Back", string? then = null) where T : ScreenPage
        {
            ClickButton(router, board);
            if (then is not null) ClickButton(router, then);              // Boss fights opens a list first: Choose goes on to the page
            Expect<T>(router, route);
            seen.Add(router.CurrentRoute);
            ClickButton(router, back);
            Expect<StartScreen>(router, AppRouter.Route.Start);
        }
        Round<CardPage>("All cards", AppRouter.Route.Cards);
        Round<StatsPage>("Stats", AppRouter.Route.Stats);
        Round<BadgesPage>("Badges", AppRouter.Route.Badges);
        Round<ReplaysPage>("Replays", AppRouter.Route.Replays);
        Round<RulesPage>("Sandbox Options", AppRouter.Route.Rules);

        // Decks: the board under the school tiles.
        ClickElement(router, Seen.Or(router.Root, "Decks", () => Find<DeckButton>(router.Root)!));
        Expect<DeckPage>(router, AppRouter.Route.Decks);
        seen.Add(router.CurrentRoute);
        ClickButton(router, "Back");
        Expect<StartScreen>(router, AppRouter.Route.Start);

        // Tournament: a lobby nobody can join.
        ClickButton(router, "Back");                // 0.8.4.2: Tournament is on the modes page now
        Seen.Mode(router.Current, GameModes.Tournament).Tap();     // tapped: a board has its colours only once drawn
        ClickButton(router, "Go");
        Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
        seen.Add(router.CurrentRoute);
        Assert.True(router.Lobby is HostLobby { IsAlone: true });
        ClickButton(router, "Back");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);       // alone: Back goes to the modes page (0.8.4.2)
        Assert.Null(router.Lobby);

        // Boss fights: from the modes page, a list first (Choose goes on to the page), and the page's Back is the modes page.
        modes.Select(GameModes.Bosses);
        ClickButton(router, "Go");
        ClickButton(router, "Choose");
        Expect<BossPage>(router, AppRouter.Route.Bosses);
        seen.Add(router.CurrentRoute);
        ClickButton(router, "Back");
        Expect<ModesPage>(router, AppRouter.Route.Modes);

        output.WriteLine("routes reached from the start screen: " + string.Join(", ", seen));
        Assert.Equal(8, seen.Count);
        Assert.DoesNotContain(AppRouter.Route.ComingSoon, seen);
    }

    [Fact]
    public void Change_player_is_on_the_title_and_Sandbox_Options_on_the_start_screen_not_the_other_way_round()
    {
        // 0.8.4.1, items 2 and 3: the title has Change player and no Sandbox Options; the duel screen has Sandbox Options and no Change player.
        var router = Router();
        Assert.Null(Find<ActionButton>(router.Root, b => b.Text == "Sandbox Options"));
        ClickButton(router, "Change player");
        Expect<SignInPage>(router, AppRouter.Route.SignIn);
        ClickButton(router, "Back");
        Expect<TitleScreen>(router, AppRouter.Route.Title);                 // opened from the title: back to the title
        ClickButton(router, "Play");
        ClickButton(router, "Go");                                          // the modes page first (0.8.4.2), then the Duel's setup
        Expect<StartScreen>(router, AppRouter.Route.Start);
        Assert.Null(Find<ActionButton>(router.Root, b => b.Text == "Change player"));
        ClickButton(router, "Sandbox Options");
        Expect<RulesPage>(router, AppRouter.Route.Rules);
        ClickButton(router, "Back");
        Expect<StartScreen>(router, AppRouter.Route.Start);                 // opened from the start screen: back to start
    }

    [Fact]
    public void Cards_to_a_new_deck_in_the_editor_and_back_and_Decks_to_the_editor_and_back()
    {
        var router = Router(title: false);
        ClickButton(router, "All cards");
        ClickButton(router, "Create deck");
        var editor = Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);
        Assert.NotEmpty(router.Decks!.HomeMade);                            // the deck was made in the player's book
        ClickButton(router, "Done");
        Expect<CardPage>(router, AppRouter.Route.Cards);
        ClickButton(router, "Back");
        Expect<StartScreen>(router, AppRouter.Route.Start);

        ClickElement(router, Seen.Or(router.Root, "Decks", () => Find<DeckButton>(router.Root)!));
        Expect<DeckPage>(router, AppRouter.Route.Decks);
        ClickButton(router, "New deck");
        Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);
        ClickButton(router, "Done");
        Expect<DeckPage>(router, AppRouter.Route.Decks);                    // the editor goes back to the decks of its school
        ClickButton(router, "Back");
        Expect<StartScreen>(router, AppRouter.Route.Start);
        Assert.NotSame(editor, router.Current);
    }

    [Fact]
    public void Esc_and_Menu_on_every_page_go_to_the_title()
    {
        var router = Router(title: false);
        foreach (string board in new[] { "All cards", "Stats", "Badges", "Replays", "Sandbox Options", "Back", "Go" })       // "Back" = the modes page, "Go" = a tournament alone (after Back)
        {
            if (board == "Go") { router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape)); ClickButton(router, "Play"); Expect<ModesPage>(router, AppRouter.Route.Modes); Seen.Mode(router.Current, GameModes.Tournament).Tap(); }
            ClickButton(router, board);
            if (board == "Go") Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
            Assert.NotEqual(AppRouter.Route.Start, router.CurrentRoute);
            router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
            Expect<TitleScreen>(router, AppRouter.Route.Title);
            Assert.Null(router.Lobby);
            ClickButton(router, "Play");
            ClickButton(router, "Go");
        }
    }

    [Fact]
    public void Control_a_coming_soon_board_would_fail_the_gate()
    {
        var router = Router(title: false);
        router.Show(new ComingSoon("All cards"));                           // what the routing used to do
        Assert.Equal(AppRouter.Route.ComingSoon, router.CurrentRoute);
        Assert.Equal("All cards", router.ComingSoonTitle);
        Assert.ThrowsAny<XunitException>(() => Expect<CardPage>(router, AppRouter.Route.Cards));
        Assert.ThrowsAny<XunitException>(() => Expect<ComingSoon>(router, AppRouter.Route.ComingSoon));
        // and the real board does pass the gate
        router.Show(new CardPage(SampleContent.StarterPack.Spells, 50));
        Expect<CardPage>(router, AppRouter.Route.Cards);
    }

    // ---------------------------------------------------------------- duels, boss fights, replays

    [Fact]
    public void A_duel_counts_in_the_stats_with_a_note_and_saves_its_replay_for_real_and_the_replay_plays()
    {
        var router = Router(title: false);
        router.StartDuel(Pve(21));
        Expect<DuelScreen>(router, AppRouter.Route.Duel);
        Assert.True(PlayToEnd(router), "the duel did not end");
        var end = router.End!;
        Assert.Contains(end.Lines, l => l.Contains("Morgana:") && l.Contains("won"));          // the note: DuelTally -> Count
        Assert.Equal(1, router.Player!.Stats.All.Won + router.Player.Stats.All.Lost + router.Player.Stats.All.Drawn);

        Assert.Equal("Saved", end.SaveButton is { } ? Save(router) : "");
        string[] files = Directory.GetFiles(Path.Combine(folder, "replays"), "*.wdreplay");
        Assert.Single(files);

        ClickButton(router, "Change wizards");
        Expect<StartScreen>(router, AppRouter.Route.Start);
        ClickButton(router, "Replays");
        var page = Expect<ReplaysPage>(router, AppRouter.Route.Replays);
        router.Host.Layout(W, H);
        ClickElement(router, page.WatchButtons.Single()!);
        Expect<DuelScreen>(router, AppRouter.Route.Duel);
        Assert.True(router.Replaying);
        Assert.True(((DuelScreen)router.Current).IsWatching);
        var wall = Stopwatch.StartNew();
        while (router.CurrentRoute == AppRouter.Route.Duel && wall.Elapsed.TotalSeconds < 90) Frame(router);
        Expect<ReplaysPage>(router, AppRouter.Route.Replays);               // at its end, back to the replays
        Assert.False(router.Replaying);
        Assert.Equal(1, router.Player!.Stats.All.Won + router.Player.Stats.All.Lost + router.Player.Stats.All.Drawn);       // a replay counts for nobody
    }

    private string Save(AppRouter router)
    {
        ClickElement(router, router.End!.SaveButton);
        return router.End.SaveButton.Text;
    }

    [Fact]
    public void A_boss_fight_starts_and_its_end_screen_goes_back_to_the_bosses_not_the_start_screen()
    {
        var router = Router(title: false);
        ClickButton(router, "Back");
        Expect<ModesPage>(router, AppRouter.Route.Modes).Select(GameModes.Bosses);
        ClickButton(router, "Go");
        ClickButton(router, "Choose");
        ClickButton(router, "Fight");
        Expect<DuelScreen>(router, AppRouter.Route.Duel);
        var session = router.Session!;
        output.WriteLine($"boss fight sides: {session.Plan.SideA.Count} against {session.Plan.SideB.Count}");
        Assert.True(session.Plan.SideA.Count + session.Plan.SideB.Count > 2);
        for (int i = 0; i < 5; i++) Frame(router);
        session.Flee();
        var wall = Stopwatch.StartNew();
        while (router.CurrentRoute != AppRouter.Route.End && wall.Elapsed.TotalSeconds < 60) Frame(router);
        Assert.Equal(AppRouter.Route.End, router.CurrentRoute);

        ClickButton(router, "Play again");
        Expect<DuelScreen>(router, AppRouter.Route.Duel);                   // a boss fight again, not the duel against the computer
        Assert.Equal(session.Plan.SideA.Count + session.Plan.SideB.Count, router.Session!.Plan.SideA.Count + router.Session.Plan.SideB.Count);
        router.Session.Flee();
        wall.Restart();
        while (router.CurrentRoute != AppRouter.Route.End && wall.Elapsed.TotalSeconds < 60) Frame(router);
        ClickButton(router, "Change wizards");
        Expect<BossPage>(router, AppRouter.Route.Bosses);
        ClickButton(router, "Back");
        Expect<ModesPage>(router, AppRouter.Route.Modes);                   // the boss page's Back is the modes page (0.8.4.2)
    }

    // ---------------------------------------------------------------- the lobby, and its pump

    private (AppRouter Host, AppRouter Guest) InLobby()
    {
        var host = Router("Merlin", title: true, at: folder, host: true);
        var guest = Router("Ben", title: true, at: guestFolder, host: true);
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        ClickButton(host, "Go");              // 0.8.4.2: a lobby opens on the modes page; Go on the Duel takes everybody to the duel page
        Expect<LobbyScreen>(host, AppRouter.Route.Lobby);
        int port = ((HostLobby)host.Lobby!).Port;

        ClickButton(guest, "Play with others");
        var others = Expect<OthersPage>(guest, AppRouter.Route.Others);
        others.Address = $"127.0.0.1:{port}";
        ClickButton(guest, "Join");
        Assert.True(others.IsBusy);                                          // joining: the page says so
        Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Lobby, 15, host, guest), $"the guest did not get into the lobby: {guest.CurrentRoute} {others.Problem}");
        Expect<LobbyScreen>(guest, AppRouter.Route.Lobby);
        return (host, guest);
    }

    [Fact]
    public void A_host_opens_a_lobby_a_guest_joins_and_the_pump_delivers_the_lobby_events()
    {
        var (host, guest) = InLobby();
        try
        {
            // The host page learns of the guest only through the pump (a Changed event): Refresh runs from TakeLobbyEvents.
            var hostPage = (LobbyScreen)host.Current;
            Assert.True(Pump(() => hostPage.HintText.Contains("Ben"), 10, host, guest), $"the host's page never heard of Ben: '{hostPage.HintText}'");
            Assert.Equal(2, host.Lobby!.State.People.Count);
            output.WriteLine($"host hint: {hostPage.HintText}");

            // News: the guest leaves, the host is told by a News line in the pump.
            Sketch.Answer = _ => true;
            guest.GoToMenu();                                                // asks "Leave the lobby and go to the menu?" and goes to the title
            Expect<TitleScreen>(guest, AppRouter.Route.Title);
            Assert.Null(guest.Lobby);
            Assert.True(Pump(() => host.Lobby!.State.People.Count == 1, 10, host), "the host still has the guest");
            Expect<LobbyScreen>(host, AppRouter.Route.Lobby);
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void The_menu_in_a_lobby_with_others_asks_first_and_the_host_closing_sends_the_guest_to_the_Others_page_with_why()
    {
        var (host, guest) = InLobby();
        try
        {
            string? asked = null;
            Sketch.Answer = text => { asked = text; return false; };          // Stay
            host.GoToMenu();
            Assert.Equal("Leave the lobby and go to the menu?", asked);
            Expect<LobbyScreen>(host, AppRouter.Route.Lobby);

            Sketch.Answer = _ => true;                                         // Leave
            host.GoToMenu();
            Expect<TitleScreen>(host, AppRouter.Route.Title);
            Assert.Null(host.Lobby);
            Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Others, 10, guest), $"the guest stayed on {guest.CurrentRoute}");
            var page = Expect<OthersPage>(guest, AppRouter.Route.Others);
            Assert.False(string.IsNullOrEmpty(page.Problem));                  // the reason the lobby closed, as WPF's LeaveLobby(why)
            output.WriteLine($"guest told: {page.Problem}");
            Assert.Null(guest.Lobby);
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void A_lobby_page_shown_again_after_the_decks_listens_to_the_menu_once()
    {
        var (host, guest) = InLobby();
        try
        {
            var page = (LobbyScreen)host.Current;
            ClickElement(host, Seen.Or(page, "Decks", () => page.DeckBoard));
            Expect<DeckPage>(host, AppRouter.Route.Decks);
            Assert.NotNull(host.Lobby);                                      // the lobby waits while the decks are looked at
            ClickButton(host, "Back");
            Assert.Same(page, Expect<LobbyScreen>(host, AppRouter.Route.Lobby));     // the same page, shown again
            int asked = 0;
            Sketch.Answer = _ => { asked++; return false; };
            host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
            Assert.Equal(1, asked);                                          // one question, not one for every time the page was shown
            Expect<LobbyScreen>(host, AppRouter.Route.Lobby);
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void A_tournament_with_a_draft_opens_the_draft_page_and_comes_back_to_the_tournament()
    {
        var router = Router("Merlin", title: false);
        ClickButton(router, "Back");                // 0.8.4.2: Tournament is on the modes page now
        Seen.Mode(router.Current, GameModes.Tournament).Tap();     // tapped: a board has its colours only once drawn
        ClickButton(router, "Go");
        var page = Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
        var rules = new TournamentRules { Draft = new DraftRules(3, 10, new[] { new PackKind(PackTheme.School, "fire") }, 7) };
        Assert.True(rules.IsSane);
        ((HostLobby)router.Lobby!).SetTournament(rules);
        Assert.True(Pump(() => Find<ActionButton>(router.Root, b => b.Text == "Ready to open the packs") is not null, 10, router), "the pump never showed the draft");
        ClickButton(router, "Ready to open the packs");                      // item 7: ready up first; alone, everybody is ready at once and the packs open
        Assert.True(Pump(() => Find<ActionButton>(router.Root, b => b.Text == "Open your packs") is not null, 10, router), "the packs never opened");
        ClickButton(router, "Open your packs");
        var draftPage = Expect<DraftPage>(router, AppRouter.Route.Draft);
        Draw2DSurface.RenderRgba(W, H, c => router.Render(c));              // the tearing starts when it is first drawn
        Assert.True(Pump(() => draftPage.Rip is null, 20, router), "the packs were never torn open");      // the tearing covers the page and takes the clicks
        ClickButton(router, "Back");
        Assert.Same(page, Expect<TournamentScreen>(router, AppRouter.Route.Tournament));
        Assert.True(page.DraftOpened);
        Sketch.Answer = _ => true;
        router.GoToMenu();                                                   // not yet playing, alone: no question
        Expect<TitleScreen>(router, AppRouter.Route.Title);
    }

    [Fact]
    public void A_tournament_alone_is_left_without_asking_and_the_Menu_goes_to_the_title()
    {
        var router = Router("Merlin", title: false);
        ClickButton(router, "Back");                // 0.8.4.2: Tournament is on the modes page now
        Seen.Mode(router.Current, GameModes.Tournament).Tap();     // tapped: a board has its colours only once drawn
        ClickButton(router, "Go");
        Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
        string? asked = null;
        Sketch.Answer = text => { asked = text; return false; };
        ClickButton(router, "Menu");
        Assert.Null(asked);                                                  // alone and not yet playing: nothing to ask
        Expect<TitleScreen>(router, AppRouter.Route.Title);
        Assert.Null(router.Lobby);
    }

    [Fact]
    public void The_host_going_from_duels_to_a_tournament_changes_the_guests_page_through_the_pump()
    {
        var (host, guest) = InLobby();
        try
        {
            ((HostLobby)host.Lobby!).GoTo(LobbyStep.Tournament);                // 0.8.4.2: the page follows the host's step
            Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Tournament && host.CurrentRoute == AppRouter.Route.Tournament, 10, host, guest),
                $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");
            Expect<TournamentScreen>(guest, AppRouter.Route.Tournament);
            Expect<TournamentScreen>(host, AppRouter.Route.Tournament);
            ((HostLobby)host.Lobby!).GoTo(LobbyStep.Duel);
            Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Lobby && host.CurrentRoute == AppRouter.Route.Lobby, 10, host, guest),
                $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void A_duel_of_the_lobby_starts_through_the_pump_ends_and_goes_back_to_the_lobby()
    {
        var (host, guest) = InLobby();
        try
        {
            var lobby = (HostLobby)host.Lobby!;
            lobby.SetRules(DuelFormat.PvPAlternating, 1, difficulty: Difficulty.Medium);
            Assert.True(Pump(() => guest.Lobby!.State.SideSize == 1 && guest.Lobby.State.Format == DuelFormat.PvPAlternating, 10, host, guest));
            var hostPage = (LobbyScreen)host.Current;
            hostPage.PickSchool("fire");
            ((LobbyScreen)guest.Current).PickSchool("ice");
            guest.Lobby!.PickPlace(new Seat(1, 0));
            guest.Lobby.SetReady(true);
            Assert.True(Pump(() => lobby.State.WhyNotStart() is null, 10, host, guest), $"{lobby.State.WhyNotStart()}");
            lobby.StartDuel();
            Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, 20, host, guest),
                $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");
            // Both leave through Flee: the end screens come up, and BackToLobby is the lobby page again.
            host.Session!.Flee();
            Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.End, 30, host, guest), $"host {host.CurrentRoute}");
            ClickButton(host, "Back to the lobby");
            Expect<LobbyScreen>(host, AppRouter.Route.Lobby);
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }

    [Fact]
    public void A_join_nobody_answers_stays_on_the_page_with_the_problem_and_can_be_tried_again()
    {
        var router = Router("Ben", title: true);
        ClickButton(router, "Play with others");
        var page = Expect<OthersPage>(router, AppRouter.Route.Others);
        page.Address = "127.0.0.1:1";                                        // nothing listens there
        ClickButton(router, "Join");
        Assert.True(Pump(() => !page.IsBusy, 20, router), "the join never answered");
        Expect<OthersPage>(router, AppRouter.Route.Others);
        Assert.False(string.IsNullOrEmpty(page.Problem));
        Assert.Null(router.Lobby);
        Assert.Equal("127.0.0.1:1", router.Settings.LastAddress);            // remembered, as WPF does

        // A join given up (Back) while it goes on does not open a lobby later.
        page.Address = "127.0.0.1:1";
        ClickButton(router, "Join");
        ClickButton(router, "Back");
        Expect<TitleScreen>(router, AppRouter.Route.Title);
        for (int i = 0; i < 40; i++) { Frame(router, 0.05); Thread.Sleep(5); }
        Expect<TitleScreen>(router, AppRouter.Route.Title);
    }
}
