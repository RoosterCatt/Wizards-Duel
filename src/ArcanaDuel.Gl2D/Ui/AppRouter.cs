using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.IO;
using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The Gl2D twin of the WPF <c>MainWindow</c>: owns the <see cref="UiHost"/>, the settings, the signed-in player and the page on the screen, and routes between the pages.
/// It walks every page of the game: title, sign in, start, Schools, Sandbox Options, Play with others, All cards, Stats, Decks and the deck editor, Tournament, Boss fights,
/// Badges, Replays, the lobbies (single duels and tournaments) with the draft, and the duels (against the computer, a boss fight, a replay or one of others to watch) with their end.
/// Esc and the Menu button go to the title as in WPF (in a duel or a lobby it is asked first, for leaving is fleeing it or ends being in the lobby); Esc on the title quits. Settings are read from the folder when the router is made and the last choices and the window size are saved by <see cref="SaveAndClose"/>.
/// <para>The program feeds it the window: <see cref="Dispatch"/> each event, <see cref="Tick"/> each frame, <see cref="Render"/> to draw, and ends when <see cref="QuitRequested"/>.</para>
/// </summary>
public sealed partial class AppRouter
{
    /// <summary>The pages that can be on the screen.</summary>
    public enum Route
    {
        Title, SignIn, Start, ComingSoon, Duel, End,
        Schools, Rules, Others, Cards, Decks, DeckEditor, Stats, Badges, Bosses, Replays, Lobby, Tournament, Draft,
        /// <summary>The mode selection page (0.8.4.2), alone or as the lobby's first page.</summary>
        Modes,
        /// <summary>The pages of a roguelike run (0.8.4.2, C5): its start, the map of a floor, an event of a node, a card reward and the end of the run.</summary>
        RunStart, RunMap, RunEvent, RunReward, RunOver,
        /// <summary>The roguelike page of a lobby (0.8.4.3, E9) and the boards of a run with others (waits, boons, standings, party, node pages).</summary>
        RogueLobby, RogueBoard,
        /// <summary>What a wizard wears in duels (0.8.4.4), opened from the decks.</summary>
        GearSets,
        /// <summary>The slots of career mode, and its world.</summary>
        Careers, Career,
        /// <summary>Monster Lanes: the page of a lobby, and a match (alone too).</summary>
        LaneLobby, LaneMatch,
    }

    private static ContentPack Pack => SampleContent.StarterPack;

    private readonly string folder;
    private readonly string version;
    private readonly PlayerStore players;
    private readonly HabitStore habits;                // what Hard has learned of the players here (Task 2.3)
    private readonly Grid root = new();
    private Settings settings;
    private DuelChoices lastChoices;
    private Player? player;
    private DeckBook? decks;
    private ScreenPage? current;
    private EndScreen? ending;              // the end screen is no ScreenPage (a plain board): while it is shown, current is null
    private DuelScreen? duel;
    private DuelSession? session;
    private int windowWidth, windowHeight;

    private readonly ReplayBook replays;
    private bool replaying;                 // the duel on the screen is a replay
    private Lobby? lobby;
    private LobbyPage? lobbyScreen;
    private LobbyStep lobbyPage;            // the step the page on show was made for (0.8.4.2)
    private string modeId = GameModes.Duel;     // the mode last looked at on the modes page, alone or in a lobby
    private int? countedTournament;         // already in the player's stats
    private string? lobbyClosed;            // why, while a duel or its end is still on the screen
    private double lobbyWait;               // seconds since the lobby's events were last taken
    private readonly List<Joining> joins = new();
    private BossChoices lastBoss = new();
    private bool inBossFight;               // the duel now is a boss fight: play again starts it again, the end screen's other board goes to the boss page
    private DraftWork? draft;               // the draft of this player while it goes on; kept across Back, forgotten only when the draft closes (0.8.4.1, item 6)
    private readonly List<PackKind> draftPicks = new();     // the packs this player picked, when everybody picks their own
    private DateTime? draftStartLocal;      // when this computer first saw the host open the packs (item 7): the local anchor of the synced build countdown

    /// <summary>How often the lobby's events are taken (WPF: a 40 ms timer), in seconds.</summary>
    private const double PumpEvery = 0.04;

    /// <summary>A join that is going on: it is finished by <see cref="Tick"/> on the thread of the screen, never from the thread of the network.</summary>
    private sealed record Joining(Task<(GuestLobby? Lobby, string? WhyNot)> Task, CancellationTokenSource Cancel, ScreenPage Page, KeptPlace? Back, Action<string?> Problem);

    /// <summary>The version of this game, written into every replay.</summary>
    internal static string AppVersion => AppVersions.Of(typeof(AppRouter).Assembly);

    /// <param name="folder">Where the settings and the players are kept (null: <see cref="GlAppPaths.Folder"/>).</param>
    /// <param name="title">Begin with the title screen (the game itself); false goes straight to sign in or the start screen (as the WPF tests do).</param>
    /// <param name="version">What the title says in its corner (null: the version of this program).</param>
    public AppRouter(string? folder = null, bool title = true, string? version = null)
    {
        this.folder = folder ?? GlAppPaths.Folder;
        if (this.folder == GlAppPaths.Folder) ArcanaDuel.Play.Roguelike.RunPools.EnsureGameFolder();   // Documents\WizardsDuel for the website's "Push to game"; never writes the file
        this.version = version ?? AppVersion;
        players = new PlayerStore(Path.Combine(this.folder, "players"));
        habits = new HabitStore(Path.Combine(this.folder, "players"));
        replays = new ReplayBook(Path.Combine(this.folder, "replays"));
        settings = Settings.Load(this.folder);
        if (!settings.NewLook) ArcanaDuel.Art.NewLook.On = false;
        lastChoices = settings.LastChoices;
        player = settings.LastPlayer is { } name ? players.Find(name) : null;
        OpenDecks();
        (windowWidth, windowHeight) = (settings.WindowWidth, settings.WindowHeight);
        GlSounds.Volume = settings.Volume;
        GlSounds.VolumeChosen = volume => Remember(settings with { Volume = volume });
        GlSounds.MusicVolume = settings.MusicVolume;
        GlSounds.MusicVolumeChosen = volume => Remember(settings with { MusicVolume = volume });

        Host = new UiHost { Root = root };
        if (title) ShowTitle();
        else if (player is null) ShowSignIn();
        else ShowStart();
    }

    /// <summary>The host that draws and hears the pages.</summary>
    public UiHost Host { get; }

    /// <summary>The root every page is put in (a dialog goes over it).</summary>
    public Panel Root => root;

    /// <summary>The page on the screen.</summary>
    public ScreenPage Current => current!;

    /// <summary>The session of the duel on the screen (or just ended), for a test to play it; null when there is none.</summary>
    internal DuelSession? Session => session;

    /// <summary>The end screen while it is shown, else null.</summary>
    public EndScreen? End => ending;

    public Route CurrentRoute => ending is not null ? Route.End : current switch
    {
        TitleScreen => Route.Title,
        SignInPage => Route.SignIn,
        StartScreen => Route.Start,
        DuelScreen => Route.Duel,
        SchoolsPage => Route.Schools,
        RulesPage => Route.Rules,
        OthersPage => Route.Others,
        CardPage => Route.Cards,
        DeckPage => Route.Decks,
        DeckEditor or CareerDeckPage => Route.DeckEditor,
        GearSetPage => Route.GearSets,
        StatsPage => Route.Stats,
        BadgesPage => Route.Badges,
        BossPage => Route.Bosses,
        ReplaysPage => Route.Replays,
        ModesPage => Route.Modes,
        LobbyScreen => Route.Lobby,
        TournamentScreen => Route.Tournament,
        DraftPage => Route.Draft,
        RunStartPage => Route.RunStart,
        RunMapPage => Route.RunMap,
        RunEventPage => Route.RunEvent,
        RewardPickPage or StartGearPage => Route.RunReward,
        RunOverPage => Route.RunOver,
        RogueLobbyScreen => Route.RogueLobby,
        LaneLobbyScreen => Route.LaneLobby,
        LaneMatchPage => Route.LaneMatch,
        RogueBoardPage => Route.RogueBoard,
        CareerHomePage => Route.Careers,
        CareerScreen => Route.Career,
        _ => Route.ComingSoon,          // only the ComingSoon board itself (nothing in the routing makes it any more) or a page this router does not know
    };

    /// <summary>When it is now for the duel screens made from here on (null: the wall clock). A test sets a clock it moves by hand, to play a duel at once.</summary>
    internal Func<DateTime>? DuelClock { get; set; }

    /// <summary>The name of the page of a <see cref="Route.ComingSoon"/> board ("All cards" ...), else null.</summary>
    public string? ComingSoonTitle => (current as ComingSoon)?.Title;

    public Player? Player => player;
    public DeckBook? Decks => decks;
    public Settings Settings => settings;
    public DuelChoices LastChoices => lastChoices;
    public string Folder => folder;
    public int WindowWidth => windowWidth;
    public int WindowHeight => windowHeight;

    /// <summary>The player chose Quit (or Esc on the title): the program ends its loop and calls <see cref="SaveAndClose"/>.</summary>
    public bool QuitRequested { get; private set; }

    // ---------------------------------------------------------------- the program's side

    /// <summary>Routes one window event to the page. A key with nothing in focus goes to the page (so Esc and Enter always work).</summary>
    public void Dispatch(WindowEvent e)
    {
        if (IsLockedOut(e)) return;
        if (e.Kind == WindowEventKind.Resized && e.X > 0 && e.Y > 0) (windowWidth, windowHeight) = (e.X, e.Y);
        if (e.Kind == WindowEventKind.KeyDown && e.Key == Key.F1)
        {
            if (settingsPage is null) OpenSettings(); else CloseSettings();
            return;
        }
        if (settingsPage is { } over)
        {
            if (e.Kind is WindowEventKind.KeyDown or WindowEventKind.TextInput && !Holds(over, Host.FocusedElement)) Host.SetFocus(over);        // a duel with others goes on below and may have taken them
            Host.Dispatch(e);
            return;
        }
        if (e.Kind == WindowEventKind.KeyDown && Host.FocusedElement is null && current is not null) Host.SetFocus(current);
        else if (e.Kind == WindowEventKind.KeyDown && Host.FocusedElement is null && ending is not null) Host.SetFocus(ending);       // Enter: the default board of the end screen
        if (e.Kind == WindowEventKind.KeyDown && e.Key == Key.Escape && ending is not null) { GoToMenu(); return; }   // the end screen is no page: its Esc is here
        Host.Dispatch(e);
    }

    /// <summary>Moves the page on by <paramref name="seconds"/>. The lobby's events are taken here about every 40 ms (as WPF's timer does), and a join that has finished is taken up.</summary>
    public void Tick(double seconds)
    {
        Host.Tick(seconds);
        FinishJoins();
        PumpCareer();
        (current as LineLostPage)?.Look();          // [task 7.7] the game tries by itself to come back
        if (lobby is null) return;
        lobbyWait += seconds;
        if (lobbyWait < PumpEvery) return;
        lobbyWait = 0;
        TakeLobbyEvents();
        SyncBanner();
    }

    private static readonly ArcanaDuel.Render.Draw2D.ColorF Felt = Color.Parse(Palette.Felt).ToColorF();

    /// <summary>One frame. When pictures of the new look are missing in it, it waits for them and draws it again, so nobody sees a page with holes in it. What a picture lies on may ask for more, so
    /// that can happen a few times.</summary>
    public void Render(Canvas2D canvas)
    {
        (windowWidth, windowHeight) = (canvas.Width, canvas.Height);
        for (int again = 0; ; again++)
        {
            canvas.Clear(Felt);
            Host.Render(canvas);
            if (again == 5 || !PaintedArt.WaitForWanted()) return;
        }
    }

    /// <summary>Saves what is remembered: the last choices and the size of the window. Called when the window closes.</summary>
    public void SaveAndClose(int? width = null, int? height = null)
    {
        CancelJoins();
        careerBet?.Invoke();
        CloseCareer();
        if (duel is { IsWatching: false } playing && ReferenceEquals(current, playing)) playing.FleeNow();      // leaving a duel by closing the window is fleeing it
        CloseLobby();
        Remember(settings with
        {
            WindowWidth = Math.Clamp(width ?? windowWidth, Settings.MinWindowWidth, Settings.MaxWindowSize),
            WindowHeight = Math.Clamp(height ?? windowHeight, Settings.MinWindowHeight, Settings.MaxWindowSize),
            LastChoices = lastChoices,
        });
        DisposeSession();
    }

    // ---------------------------------------------------------------- settings and the player

    private void OpenDecks() => decks = player is null ? null : new DeckBook(SoloPack, Path.Combine(folder, "players"), player.Name);   // [E7c] solo deck management/validation uses the live card levels

    private void Remember(Settings next)
    {
        settings = next;
        settings.Save(folder);
    }

    // ---------------------------------------------------------------- the pages

    /// <summary>Puts a page on the screen. Esc and the Menu button of every page but the title go to the title.</summary>
    internal void Show(ScreenPage page)
    {
        if (page is not TitleScreen) { page.MenuWanted -= GoToMenu; page.MenuWanted += GoToMenu; }       // a lobby page is shown again and again: listen once
        page.SettingsWanted -= OpenSettings;
        page.SettingsWanted += OpenSettings;
        page.Covered = false;
        if (page is not DuelScreen) DisposeSession();
        FollowWithMusic(page, current);
        current = page;
        ending = null;
        Put(page);
    }

    private void Put(Element page)
    {
        if (root.Children.OfType<LaneMatchPage>().Any()) PaintedArt.Moving = false;
        root.Children.Clear();
        root.Children.Add(page);
        Host.PointerHidden = false;
        Host.SetFocus(null);            // the page takes the keys when it is first drawn
        KeepSettingsOver(page);
        Host.InvalidateLayout();
    }


    /// <summary>Back to the main screen from wherever one is (Esc or Menu on every page). Leaving a duel is fleeing it and leaving a lobby with others ends being in it,
    /// so both are asked first (a duel waits while it is asked). Watching a replay is left without asking.</summary>
    public void GoToMenu()
    {
        if (current is TitleScreen) return;
        if (duel is { } screen && ReferenceEquals(current, screen))
        {
            if (runFlee is { } fleeRun)
            {
                // A fight of a roguelike run: leaving is fleeing it, and the run goes on from its map with the wounds kept.
                bool wasPaused = false;
                if (session is { CanPause: true } && !screen.Paused) { screen.TogglePause(); wasPaused = true; }
                Sketch.Ask(root, "To the menu", screen.FleeWords ?? "Flee this fight?", "Flee", "Stay", answered: yes =>
                {
                    if (!yes)
                    {
                        if (wasPaused && ReferenceEquals(duel, screen)) screen.TogglePause();
                        return;
                    }
                    if (screen.Paused) screen.TogglePause();
                    if (ReferenceEquals(duel, screen)) fleeRun();
                });
                return;
            }
            if (screen.IsWatching)
            {
                if (replaying) { LeaveToTitle(); return; }
                Sketch.Ask(root, "To the menu", "Stop watching and leave the lobby?", "Leave", "Stay", answered: yes => { if (yes && ReferenceEquals(duel, screen)) LeaveToTitle(); });
                return;
            }
            bool paused = false;
            if (session is { CanPause: true } && !screen.Paused) { screen.TogglePause(); paused = true; }
            Sketch.Ask(root, "To the menu", "Go to the menu? You flee this duel, so it counts as lost.", "Flee", "Stay", answered: yes =>
            {
                if (!yes)
                {
                    if (paused && ReferenceEquals(duel, screen)) screen.TogglePause();
                    return;
                }
                if (screen.Paused) screen.TogglePause();
                screen.FleeNow();           // counted as fled, as with the Flee board
                LeaveToTitle();
            });
            return;
        }
        if (lobby is { } here)
        {
            bool others = here is not HostLobby { IsAlone: true };
            bool playing = here.State.Standing is { Champion: null };
            if (others || playing)
            {
                Sketch.Ask(root, "To the menu", others ? "Leave the lobby and go to the menu?" : "Leave the tournament and go to the menu?", "Leave", "Stay",
                    answered: yes => { if (yes && ReferenceEquals(lobby, here)) LeaveToTitle(); });
                return;
            }
        }
        LeaveToTitle();
    }

    private void LeaveToTitle()
    {
        CancelJoins();
        CloseLobby();
        DisposeSession();
        ShowTitle();
    }

    /// <summary>Stops the duel screen and lets go of the session of the duel that was played (Show does it for every page but the duel).</summary>
    private void DisposeSession()
    {
        runFlee = null;
        duel?.Stop();
        duel = null;
        session?.Dispose();
        session = null;
    }

    // ---------------------------------------------------------------- the pages around the duel

    private void ShowTitle()
    {
        CloseCareer();
        var page = new TitleScreen(version);
        page.PlayWanted += () => { if (player is null) ShowSignIn(ShowModes, ShowTitle); else ShowModes(); };
        page.SchoolsWanted += () => ShowSchools(ShowTitle);
        page.PlayerWanted += () => ShowSignIn(ShowTitle);       // Change player is on the main screen (0.8.4.1, item 2): it comes back here
        page.OthersWanted += () => { if (player is null) ShowSignIn(() => ShowOthers()); else ShowOthers(); };
        page.QuitWanted += () => { QuitRequested = true; Quit?.Invoke(); };
        Show(page);
    }

    /// <summary>Raised when the player quits, for a program that wants to hear it as well as read <see cref="QuitRequested"/>.</summary>
    public event Action? Quit;

    private void ShowSchools(Action back)
    {
        var page = new SchoolsPage(lastChoices.Level, SoloPack);   // [E7c] a solo info page: live card levels
        page.Closed += back;
        Show(page);
    }

    /// <param name="then">Where to go once somebody is signed in; the start screen when null.</param>
    /// <param name="closed">Where Back goes; <paramref name="then"/> when null.</param>
    private void ShowSignIn(Action? then = null, Action? closed = null)
    {
        var page = new SignInPage(players, player);
        page.SignedIn += who =>
        {
            player = who;
            OpenDecks();
            Remember(settings with { LastPlayer = who.Name });
            (then ?? ShowStart)();
        };
        page.Closed += closed ?? then ?? ShowStart;
        Show(page);
    }

    // ---------------------------------------------------------------- the modes page (0.8.4.2, spec 5.3)

    /// <summary>"Play": the modes page alone. Duel goes on to the duel setup, Tournament to the tournament setup, Boss fights to the list of boss fights; Back is the main screen.</summary>
    internal void ShowModes()
    {
        CloseCareer();
        DisposeSession();
        var self = new ModesPerson(player?.Name ?? "You", Palette.IsMainSchool(lastChoices.PlayerSchool) ? lastChoices.PlayerSchool : null,
            player is null ? null : Badges.Worn(player)?.Name, IsHost: false, IsMe: true);
        run = null;
        var page = new ModesPage(null, self, SoloPack, modeId, runSaved: player is not null && RogueStore.Exists(player.Name));   // [E7c] the solo modes page: live card levels
        page.ModeSelected += id => modeId = id;
        page.BackPressed += ShowTitle;
        page.GoWanted += mode =>
        {
            modeId = mode.Id;
            if (mode.Id == GameModes.Duel) ShowStart();
            else if (mode.Id == GameModes.Tournament)
            {
                if (player is null) ShowSignIn(ShowTournament, ShowModes);
                else ShowTournament();
            }
            else if (mode.Id == GameModes.Career)
            {
                if (player is null) ShowSignIn(ShowCareers, ShowModes);
                else ShowCareers();
            }
            else if (mode.Id == GameModes.Lanes) ShowLanes();
            else if (mode.Id == GameModes.Roguelike)
            {
                if (player is null) ShowSignIn(ShowRogue, ShowModes);
                else ShowRogue();
            }
        };
        page.BossesChosen += ShowBosses;
        page.RestartWanted += RestartRun;
        Show(page);
    }

    private void ShowStart()
    {
        var start = new StartScreen(lastChoices, player, decks, SoloPack);   // [E7c] solo duel setup: live card levels
        start.Started += StartDuel;
        start.CardsWanted += () => { lastChoices = start.Choices(); ShowCards(); };
        start.StatsWanted += () => { lastChoices = start.Choices(); ShowStats(); };
        start.DecksWanted += school => { lastChoices = start.Choices(); ShowDecks(school, lastChoices.Level, ShowStart); };
        start.BackWanted += () => { lastChoices = start.Choices(); ShowModes(); };
        start.BadgesWanted += () => { lastChoices = start.Choices(); ShowBadges(); };
        start.ReplaysWanted += () => { lastChoices = start.Choices(); ShowReplays(); };
        start.RulesWanted += () => { lastChoices = start.Choices(); ShowRules(); };
        Show(start);
    }

    /// <summary>The decks, and from there the editor. <paramref name="back"/>: where the player came from.</summary>
    private void ShowDecks(string school, int level, Action back)
    {
        if (decks is null) { ShowSignIn(); return; }            // the decks are somebody's
        var book = decks;
        var page = new DeckPage(book, SoloPack, school, level);   // [E7c] solo deck management/checks: live card levels
        page.Closed += back;
        page.GearSetsWanted += of => ShowGearSets(of, level, back);
        page.ChangeWanted += deck =>
        {
            var editor = new DeckEditor(book, SoloPack, deck, level);
            editor.Closed += () => ShowDecks(editor.Deck.School, level, back);     // its school may have been changed
            Show(editor);
        };
        Show(page);
    }

    /// <param name="back">Where the player came from: the start screen, or the lobby (user, 2026-12-06); the create-deck editor returns to the cards first.</param>
    /// <param name="level">The level of the cards shown; the start screen's, or the lobby's.</param>
    private void ShowCards(Action? back = null, int? level = null)
    {
        back ??= ShowStart;
        int shownLevel = level ?? lastChoices.Level;
        var page = new CardPage(SoloPack.Spells, shownLevel, SoloPack);   // [E7c] the card browser: live card levels
        page.Closed += back;
        page.CreateDeckWanted += school =>
        {
            if (decks is not { } book) return;
            school = Palette.IsMainSchool(school) ? school! : Palette.IsMainSchool(lastChoices.PlayerSchool) ? lastChoices.PlayerSchool! : Palette.SchoolOrder[0];
            var editor = new DeckEditor(book, SoloPack, book.Create(school, $"My {Palette.SchoolName(school)} deck"), shownLevel);
            editor.Closed += () => ShowCards(back, level);
            Show(editor);
        };
        Show(page);
    }

    private void ShowStats()
    {
        if (player is null) { ShowSignIn(); return; }
        player = players.Find(player.Name) ?? player;
        var page = new StatsPage(player, SoloPack.Spells, habits);   // [E7c] solo stats page: live card levels
        page.Closed += ShowStart;
        Show(page);
    }

    private void ShowBadges()
    {
        if (player is null) { ShowSignIn(); return; }
        player = players.Find(player.Name) ?? player;
        player = CareerGear.RecordFound(players, player, Careers);          // what the careers did counts at once
        var page = new BadgesPage(player, (who, badge, looks) => player = players.Dress(who, badge, looks, out _));
        page.Closed += ShowStart;
        Show(page);
    }

    /// <summary>The choices with what the player wears, for a duel or a lobby.</summary>
    private DuelChoices Dressed(DuelChoices choices) => player is null ? choices
        : choices with { PlayerBadge = Badges.Worn(player)?.Name, PlayerLooks = Looks(player) };

    private static IReadOnlyDictionary<string, string>? Looks(Player who) =>
        Palette.SchoolOrder.Select(s => (School: s, Id: Badges.WornLook(who, s)?.Id)).Where(x => x.Id is not null).ToDictionary(x => x.School, x => x.Id!) is { Count: > 0 } d ? d : null;

    private void ShowRules(Action? back = null)
    {
        var page = new RulesPage(settings.Rules);
        page.Changed += rules => Remember(settings with { Rules = rules });
        page.Closed += back ?? ShowStart;
        Show(page);
    }

    /// <summary>Sandbox Options over the lobby (0.8.4.1, item 3): the host edits them (they count for the lobby's duels and are the host's own too), a guest looks, read-only.
    /// Back to the lobby, whose connection stayed.</summary>
    private void ShowLobbyRules(Lobby of)
    {
        var page = new RulesPage(of.State.Rules, readOnly: of is not HostLobby || of.State.RulesLocked);     // BK: greyed for the host too while the rules are locked
        if (of is HostLobby host)
            page.Changed += rules =>
            {
                host.SetGameRules(rules);
                Remember(settings with { Rules = rules });
            };
        page.Closed += () =>
        {
            if (lobby != of) return;
            ShowLobby();
        };
        Show(page);
    }

    // ---------------------------------------------------------------- the boss fights

    private void ShowBosses()
    {
        DisposeSession();
        var school = Palette.IsMainSchool(lastBoss.School) ? lastBoss.School
            : Palette.IsMainSchool(lastChoices.PlayerSchool) ? lastChoices.PlayerSchool! : lastBoss.School;
        var page = new BossPage(SoloPack, lastBoss with { School = school }, decks);   // [E7c] solo boss fights: live card levels
        page.Closed += ShowModes;
        page.DecksWanted += s => { lastBoss = page.Choices(); ShowDecks(s, BossFights.Level, ShowBosses); };
        page.Started += StartBoss;
        Show(page);
    }

    private void StartBoss(BossChoices choices)
    {
        lastBoss = choices with { Deck = null };
        DisposeSession();
        DuelSession started;
        try
        {
            started = DuelSession.Start(SoloPack, choices with   // [E7c] solo boss fight: live card levels
            {
                Rules = settings.Rules, PlayerName = player?.Name, HomeMade = decks?.HomeMade,
                Deck = decks?.Chosen(choices.School) ?? choices.Deck,
                PlayerBadge = player is null ? null : Badges.Worn(player)?.Name,
                PlayerLook = player is null ? null : Badges.WornLook(player, choices.School)?.Id, Gear = MyGear,
            });
        }
        catch (Exception ex)
        {
            Fail("Could not start the boss fight.", ex);
            return;
        }
        inBossFight = true;
        ShowDuel(started);
    }

    /// <summary>[task 6.4] The gear of the player for a duel or a lobby. null = the run pack, which reads the pool file, is not even asked: no gear is found.</summary>
    private DuelGear? MyGear => player is { } me && Unlocks.AnyGear(me) ? DuelGear.Of(me, RunPack) : null;

    /// <summary>Tells a lobby what the player wears, whenever the lobby is shown: the sets may just have changed.</summary>
    private void WearGearIn(Lobby shown)
    {
        shown.GearFile = () => RoguePoolBytes;
        if (player is { } me) shown.WearGear(MyGear ?? new DuelGear(Pack, Array.Empty<GearSet>(), 0));
    }

    // ---------------------------------------------------------------- the duel

    /// <summary>The start screen's "Enter the duel": remembers the choices and starts the duel against the computer.</summary>
    internal void StartDuel(DuelChoices choices)
    {
        inBossFight = false;
        lastChoices = choices;
        Remember(settings with { LastChoices = choices });

        DisposeSession();
        DuelSession started;
        try { started = DuelSession.Start(SoloPack, Dressed(choices) with { Rules = settings.Rules, PlayerName = player?.Name, Decks = decks?.ChosenDecks, HomeMade = decks?.HomeMade, PlayerHabit = player is null ? null : habits.PriorForPlan(player.Name), Gear = MyGear }); }   // [E7c] solo practice duel: live card levels
        catch (Exception ex)
        {
            Fail("Could not start the duel.", ex);
            return;
        }
        ShowDuel(started);
    }

    /// <summary>Any duel to play. A word first when some schools had too few cards for a placeholder deck (the duel waits for the answer).</summary>
    private void ShowDuel(DuelSession started)
    {
        session = started;
        if (started.SetupWarnings.Count == 0) { BeginDuel(started); return; }
        Sketch.Ask(root, "A word first", "Some schools had too few cards for a full placeholder deck:\n\n" + string.Join("\n", started.SetupWarnings),
            answered: _ => { if (ReferenceEquals(session, started)) BeginDuel(started); });
    }

    private void BeginDuel(DuelSession started)
    {
        var tally = new DuelTally(started.Plan, started.Own, () => started.Joins);
        var report = new BattleReport();
        string? note = null;
        var screen = new DuelScreen();
        duel = screen;
        if (DuelClock is { } clock) screen.Clock = clock;
        screen.StepBegun += step =>
        {
            tally.Add(step);
            report.Add(step);
            if (step is DuelStep.DuelOver) started.RememberHabits(habits);       // Task 2.3: this computer's own file learns from the fight, host or guest
            if (step is DuelStep.DuelOver && tally.Finished is { } finished) note = Count(player is null ? finished : Unlocks.Of(player, mView is { } view ? mRun ?? view.Me : run, started.Plan, finished));
        };
        screen.Ended += over => ShowEnd(over, note, settings.Rules.ShowBattleReport && report.Done ? report : null);
        screen.Failed += ex => Fail("The duel hit an unexpected error.", ex);
        screen.SpeedChanged += speed => Remember(settings with { Speed = speed });
        Show(screen);
        screen.Begin(started, settings.Speed);
        screen.VoteWith(lobby);
        screen.ShowChat(lobby is HostLobby { IsAlone: true } ? null : lobby);
    }

    /// <summary>Stops the duel on the screen that is only watched, if there is one.</summary>
    private void StopWatched()
    {
        if (duel is not { IsWatching: true } watched) return;
        watched.Stop();
        lobby?.StopWatching();
        session = null;
        duel = null;
    }

    /// <summary>A duel of others, to watch. It counts for nobody here; at its end, or on Stop watching, back to the lobby, or to the page of the run it belongs to.</summary>
    private void ShowWatch(DuelSession watched, string title)
    {
        session = watched;
        var here = lobby;
        var screen = new DuelScreen();
        void Back(string? news)
        {
            if (lobby != here || !ReferenceEquals(duel, screen)) return;
            var replay = watched.Record(title, AppVersion);         // what was seen, before the session is closed
            StopWatched();
            if (lobbyClosed is { } why) { LeaveLobby(why); return; }
            if (mView is { Mode: RoguelikeMode.Coop }) ShowMulti(() => RogueScreens.CoopWait(mView!, MyId, ReturnTries.BackTitle, ReturnTries.BackInFight));          // [task 7.7] back during the party's fight
            else if (InMultiRun) ShowMultiSpectator(news);
            else ShowLobby();
            if (news is not null) lobbyScreen?.AddNews(news, ("Save replay", () => SaveReplay(replay)));
        }
        duel = screen;
        if (DuelClock is { } clock) screen.Clock = clock;
        screen.Ended += over => Back(over switch
        {
            { Counts: false } => $"The duel you watched broke off: {title}.",
            { Winner: { } side } => Replay.WonLine(title, side),
            _ => $"The duel you watched was a draw: {title}.",
        });
        screen.Failed += _ => Back("The duel you watched could not be shown.");
        screen.SpeedChanged += speed => Remember(settings with { Speed = speed });
        Show(screen);
        screen.Watch(watched, settings.Speed, title, () => Back(null));
        screen.ShowChat(here);
    }

    /// <summary>Adds a finished duel to the player's stats; gives the line for the end screen.</summary>
    private string? Count(DuelRecord finished)
    {
        if (player is null) return null;
        player = players.Add(player, finished, out bool saved);
        var all = player.Stats.All;
        var school = player.Stats.BySchool.First(s => string.Equals(s.Id, finished.School, StringComparison.OrdinalIgnoreCase)).Score;
        static string Told(Score s) => $"{s.Won} won, {s.Lost} lost{(s.Drawn > 0 ? $", {s.Drawn} drawn" : "")}";
        return saved ? $"{player.Name}: {Told(all)}. With {Palette.SchoolName(finished.School)}: {Told(school)}"
            : "This duel could not be saved to your stats.";
    }

    private void ShowEnd(DuelStep.DuelOver over, string? note, BattleReport? report = null)
    {
        duel?.Stop();                   // the session stays until the next page: the end screen may still save the replay
        var played = session;
        var end = EndScene.WithCircle(new EndScreen(over, lobby is not null, note, lobby?.State.Standing is not null, report, Pack));
        if (duel?.Place is { } place) end.StandIn(place);
        end.SaveReplay += () => played is null ? "Not saved" : SaveReplay(played.Record(Replay.TitleOf(played.Plan), AppVersion));
        end.PlayAgain += () => { if (inBossFight) StartBoss(lastBoss); else StartDuel(lastChoices); };
        end.ChangeWizards += () => { if (inBossFight) ShowBosses(); else ShowStart(); };
        end.BackToLobby += () =>
        {
            DisposeSession();
            if (lobbyClosed is { } why) LeaveLobby(why);
            else ShowLobby();
        };
        end.MenuRequested += GoToMenu;
        current = null;
        ending = end;
        Put(end);
        lobby?.DuelDone(over);
    }

    // ---------------------------------------------------------------- replays

    /// <summary>Keeps a replay; gives the words for the board that saved it.</summary>
    private string SaveReplay(Replay replay)
    {
        try { replays.Save(replay); return "Saved"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { GlAppPaths.LogError(folder, "A replay could not be saved.", ex); return "Could not save"; }
    }

    private void ShowReplays()
    {
        DisposeSession();
        replaying = false;
        var page = new ReplaysPage(Pack, replays);
        page.Closed += ShowStart;
        page.WatchWanted += ShowReplay;
        Show(page);
    }

    /// <summary>Plays a saved duel. It counts for nobody; at its end, or on Stop watching, back to the replays.</summary>
    private void ShowReplay(Replay replay)
    {
        DuelSession played;
        try { played = replay.Play(Pack); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Sketch.Ask(root, "Replay", "This replay can not be played in this version.");
            return;
        }
        session = played;
        replaying = true;
        bool back = false;
        void Back()
        {
            if (back) return;
            back = true;
            ShowReplays();
        }
        var screen = new DuelScreen();
        duel = screen;
        if (DuelClock is { } clock) screen.Clock = clock;
        screen.Ended += _ => Back();
        screen.Failed += _ => Back();
        screen.SpeedChanged += speed => Remember(settings with { Speed = speed });
        Show(screen);
        screen.Watch(played, settings.Speed, replay.Title, Back);
    }

    internal bool Replaying => replaying;

    /// <summary>An engine-thread error: a plain message, a log beside the settings, and back to the start screen.</summary>
    internal void Fail(string message, Exception ex)
    {
        GlAppPaths.LogError(folder, message, ex);
        CloseCareer();
        DisposeSession();
        CancelJoins();
        CloseLobby();
        Sketch.Ask(root, "Something went wrong", $"{message}\n\nA log was written to:\n{Path.Combine(folder, "error.log")}", answered: _ => ShowStart());
    }

    // ---------------------------------------------------------------- tournaments

    /// <summary>A tournament against computers: a lobby that nobody can join.</summary>
    private void ShowTournament()
    {
        if (player is null) { ShowSignIn(); return; }
        var alone = HostLobby.Alone(SoloPack, player.Name, Dressed(lastChoices) with { SideSize = Math.Clamp(settings.TournamentSize / 2, 1, DuelChoices.MaxSide), Rules = settings.Rules }, out _)!;     // [E7c] an offline (solo) tournament: live card levels; a player's name is always fine
        alone.SetTournament(settings.TournamentRules);
        alone.SetTournamentSize(settings.TournamentSize);      // up to 32 (U14), not tied to the side size; the number of teams in a team tournament
        OpenLobby(alone);
    }

    /// <summary>Remembers the rules and wizards, and adds a tournament that is over for this player to their stats, once.</summary>
    private void AfterTournamentChange()
    {
        if (lobby is not { State: { Tournament: { } rules } state } here) return;
        if (here.IsHost && state.Standing is null) settings = settings with { TournamentRules = rules, TournamentSize = state.TournamentSize ?? 2 * state.SideSize };
        if (lobbyScreen is TournamentScreen page) settings = settings with { TournamentSchools = page.Schools };
        if (player is null || state.Standing is not { } standing || countedTournament == standing.Id || standing.Rules.TeamSize > 1      // a team's result is not one person's record
            || TournamentRecord.Of(standing, here.MyId, state.Level, state.Difficulty) is not { } record) return;
        countedTournament = standing.Id;
        player = players.Add(player, record, out _);
    }

    // ---------------------------------------------------------------- playing with others

    /// <summary>The port this computer hosts on. Tests take any free one (0).</summary>
    internal int HostPort { get; init; } = Lobby.DefaultPort;

    /// <summary>The lobby the player is in, or null.</summary>
    internal Lobby? Lobby => lobby;

    private void ShowOthers(string? problem = null)
    {
        if (player is null) { ShowSignIn(() => ShowOthers(problem)); return; }
        var who = player;
        var page = new OthersPage(who.Name, settings.LastAddress, problem, Places.Find(who.Name));
        page.HostWanted += () =>
        {
            var opened = HostLobby.Open(Pack, who.Name, Dressed(lastChoices) with { Rules = settings.Rules }, out string? why, HostPort);
            if (opened is null) page.ShowProblem(why);
            else OpenLobby(opened);
        };
        page.JoinWanted += address => Join(page, address, PlaceAt(address));
        page.ReturnWanted += place => Join(page, place.Address, place);
        page.Closed += () =>
        {
            CancelJoins();
            ShowTitle();        // it is opened from the main screen
        };
        Show(page);
    }

    /// <summary>Starts joining. WPF awaits it on the dispatcher; here the join runs on the network's thread and <see cref="Tick"/> takes the answer up on the screen's.</summary>
    private void Join(OthersPage page, string address, KeptPlace? back)
    {
        if (joins.Any(j => j.Page == page && !j.Cancel.IsCancellationRequested)) return;
        Remember(settings with { LastAddress = address });
        page.SetBusy(true);
        JoinAt(page, address, back, why =>
        {
            page.ShowProblem(why);
            page.ShowPlace(Places.Find(player!.Name));
        });
    }

    /// <summary>Joins a lobby, [task 7.7] or goes back into the run at it with a place (<paramref name="back"/>). <paramref name="problem"/> is told when that did not work, nothing when the player stopped it.</summary>
    private void JoinAt(ScreenPage page, string address, KeptPlace? back, Action<string?> problem)
    {
        var cancel = new CancellationTokenSource();
        var task = GuestLobby.Join(Pack, address, player!.Name, lastChoices.PlayerSchool, cancel.Token, back is null ? null : KeptPlace.Patience, Badges.Worn(player)?.Name, Looks(player), back, Places, Reached);
        joins.Add(new Joining(task, cancel, page, back, problem));
    }

    private void FinishJoins()
    {
        for (int i = joins.Count - 1; i >= 0; i--)
        {
            if (!joins[i].Task.IsCompleted) continue;
            var (task, cancel, _, back, problem) = joins[i];
            joins.RemoveAt(i);
            try
            {
                var (joined, why) = task.GetAwaiter().GetResult();
                if (joined is null) problem(why);
                else if (cancel.IsCancellationRequested) joined.Dispose();
                else
                {
                    OpenLobby(joined);
                    if (back is not null && !joined.IsBack) lobbyScreen!.AddNews(ReturnTries.Gone);
                    TakeLobbyEvents();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                GlAppPaths.LogError(folder, "joining", ex);
                problem("Joining did not work. Try again.");
            }
            finally { cancel.Dispose(); }
        }
    }

    /// <summary>Gives up the joins that are going on (their answers are still taken up, and thrown away).</summary>
    private void CancelJoins()
    {
        foreach (var j in joins)
            try { j.Cancel.Cancel(); } catch (ObjectDisposedException) { }
    }

    /// <summary>[task 7.8] The highest floor this player may start a run on, by their file as it is now.</summary>
    private int Reached
    {
        get
        {
            player = players.Find(player!.Name) ?? player;
            return Unlocks.Floors(player)[^1];
        }
    }

    private void OpenLobby(Lobby opened)
    {
        lobby = opened;
        TakeLaneNumbers();        // everybody plays with the same ones
        if (opened is HostLobby habitHost) habitHost.Habits = habits;      // Task 2.3: the host's record of each person goes into the plan of a duel with a Hard computer
        opened.Purse = new RunPurse(players, player!.Name);      // [task 7.8] what a run with others is started with is paid out of this player's file
        lobbyClosed = null;
        lobbyWait = 0;
        draftStartLocal = null;
        draft = null;
        MakeLobbyPage(opened);
        TrackDraft();
        ShowLobby();
    }

    /// <summary>The step a lobby's page is for: where the host took everybody, and the tournament page for a tournament alone.</summary>
    private static LobbyStep PageStep(Lobby of) => of is HostLobby { IsAlone: true } ? LobbyStep.Tournament : of.State.Step;

    /// <summary>The page for where this lobby is: the modes page, the duel page, the tournament page or the boss fights page.</summary>
    private void MakeLobbyPage(Lobby of)
    {
        var step = PageStep(of);
        LobbyPage page = step switch
        {
            LobbyStep.Modes => MakeModesPage(of),
            LobbyStep.Tournament => new TournamentScreen(of, settings.TournamentSchools, decks: decks),
            LobbyStep.Roguelike => MakeRogueLobbyPage(of),
            LobbyStep.Lanes => MakeLaneLobbyPage(of),
            _ => new LobbyScreen(of, decks: decks),
        };
        lobbyPage = step;
        lobbyScreen = page;
        page.Left += () => LeaveLobby(null);
        page.BackWanted += () => LobbyBack(of);
        // All cards over the lobby: the lobby stays as it is (and its connection), only the page changes; the pump goes on, so a duel that starts is shown at once.
        page.CardsWanted += () => ShowCards(() =>
        {
            if (lobby != of) return;
            ShowLobby();
        }, of.State.Level);
        page.RulesWanted += () => ShowLobbyRules(of);
        page.DecksWanted += school =>
        {
            if (!of.IsHost) of.SetReady(false);       // so no duel starts while they look at their decks
            ShowDecks(school, of.State.Level, () =>
            {
                if (lobby != of) return;
                lobbyScreen!.TakeDecks();
                ShowLobby();
            });
        };
        if (page is TournamentScreen tournament)
        {
            bool kept = draft is { } work && work.Rules == of.State.Tournament?.Draft;
            tournament.DraftDeck = kept ? draft!.Deck : null;
            tournament.DraftOpened = kept;
            tournament.DraftPicks = draftPicks;
            tournament.DraftWanted += () => ShowDraft(of, tournament);
        }
        page.TakeDecks();
    }

    private ModesPage MakeModesPage(Lobby of)
    {
        var page = new ModesPage(of, null, Pack, modeId);
        page.ModeSelected += id => modeId = id;
        page.GoWanted += mode => { if (of is HostLobby host) GoHost(host, mode); };
        page.BackPressed += () =>
        {
            if (lobby != of) return;
            if (of is HostLobby)            // the host's Back on the modes page closes the lobby and goes back to "Play with others", where it was opened; the guests go there too (D2, P1 note 10)
            {
                CancelJoins();
                CloseLobby();
                ShowOthers();
            }
            else LeaveLobby(null);
        };
        return page;
    }

    /// <summary>The host's Go on the modes page: everybody to that mode's page. A lobby that cannot move now says why in the corner.</summary>
    private void GoHost(HostLobby host, GameMode mode)
    {
        var step = mode.Id switch { GameModes.Tournament => LobbyStep.Tournament, GameModes.Bosses => LobbyStep.Bosses, GameModes.Roguelike => LobbyStep.Roguelike, GameModes.Lanes => LobbyStep.Lanes, _ => LobbyStep.Duel };
        modeId = mode.Id;
        host.GoTo(step);
        if (host.State.Step != step) (lobbyScreen as ModesPage)?.Refused("Not now: somebody is still in a duel.");
        else TakeLobbyEvents();
    }

    /// <summary>Back on a page of the lobby: the host takes everybody back to the modes page (a tournament alone leaves to the modes page).</summary>
    private void LobbyBack(Lobby of)
    {
        if (lobby != of) return;
        if (of is not HostLobby { IsAlone: false } host) { LeaveLobby(null); return; }
        host.GoTo(LobbyStep.Modes);
        if (host.State.Step != LobbyStep.Modes) lobbyScreen?.AddNews(host.State.RulesLocked ? "End the tournament first, then go back." : "Wait until everybody is out of their duel, then go back.");
        else TakeLobbyEvents();
    }

    /// <summary>Follows the host's draft-open signal in the shared state (user, 0.8.4.1, item 7): notes the local start once the packs open, and forgets the whole draft (so a fresh one is
    /// built next time) once it is no longer open. Keeps the draft and its deck across a Back while it is open (item 6).</summary>
    private void TrackDraft()
    {
        if (lobby?.State.DraftStartUtc is not null) draftStartLocal ??= DateTime.UtcNow;
        else { draftStartLocal = null; draft = null; }
    }

    private void ShowDraft(Lobby of, TournamentScreen tournament)
    {
        if (of.State.Tournament?.Draft is not { } rules) return;
        if (of.State.DraftStartUtc is null) return;         // the packs are not open yet (item 7): everybody is still getting draft-ready
        // The synced start: this client's receipt of the host's open signal, never the host's raw clock; the length of the draft is the host's (rules.Minutes).
        draftStartLocal ??= DateTime.UtcNow;
        var draftPack = of is HostLobby { IsAlone: true } ? SoloPack : Pack;    // [E7c] an offline (Alone) draft uses the live solo levels; a net draft keeps the built-in levels (cross-play)
        if (draft?.Rules != rules)
            draft = new DraftWork(draftPack, rules, of.Me.Name, of.State.Level, draftStartLocal.Value, rules.PlayersPick ? draftPicks.ToArray() : null);
        var work = draft;
        tournament.DraftOpened = true;
        if (!of.IsHost) of.SetReady(false);       // no tournament starts while they build
        var page = new DraftPage(draftPack, work, of.State.Level, of.State.Format, settings.WarnOnDraftDone, () => Remember(settings with { WarnOnDraftDone = false }));
        void Back(ArcanaDuel.Core.Deck? deck)
        {
            if (lobby != of) return;
            tournament.DraftDeck = deck;
            tournament.TakeDecks();
            ShowLobby();
        }
        page.Finished += deck => Back(deck);
        page.Closed += () => Back(work.Deck);
        Show(page);
    }

    private void ShowLobby()
    {
        if (lobby is HostLobby host && decks is not null) host.HomeMade = decks.HomeMade;    // they may just have changed a deck
        if (lobby is { } geared) { WearGearIn(geared); geared.SetReached(Reached); }
        MatchLobbyPage();
        (lobbyScreen as RogueLobbyScreen)?.ReadPurse();
        lobbyScreen!.Refresh();
        Show(lobbyScreen);
    }

    /// <summary>Takes what the lobby has to tell (called by <see cref="Tick"/> about every 40 ms).</summary>
    private void TakeLobbyEvents()
    {
        duel?.SyncChat();
        lobbyScreen?.SyncChat();
        bool changed = false;
        while (lobby?.TryTake() is { } e)
            switch (e)
            {
                case LobbyEvent.Changed: changed = true; break;
                case LobbyEvent.News n: lobbyScreen!.AddNews(n.Text); break;
                case LobbyEvent.Watching w:
                    DisposeSession();
                    ShowWatch(w.Session, w.Title);
                    break;
                case LobbyEvent.DuelStarted d:
                    DisposeSession();
                    ShowDuel(d.Session);
                    break;
                case LobbyEvent.RogueRunStarted or LobbyEvent.RogueChanged or LobbyEvent.RogueGate or LobbyEvent.RogueBoonOffer or LobbyEvent.RoguePathVote
                    or LobbyEvent.RogueFightStarting or LobbyEvent.RogueRunOver or LobbyEvent.RogueAborted or LobbyEvent.RogueReturned:
                    OnRogueEvent(e);            // a roguelike run with others (E9): the pages are AppRouter.RunMulti.cs
                    break;
                case LobbyEvent.LanesBegan or LobbyEvent.LanesWait or LobbyEvent.LanesOver: OnLanes(e); break;
                case LobbyEvent.SpeedProposed or LobbyEvent.SpeedSettled or LobbyEvent.SpeedsDiffer: duel?.HearSpeed(e); break;
                case LobbyEvent.Closed c:
                    lineLost = !c.ByHost;
                    if (lineLost && lobby is GuestLobby { Kept: { } place }) { LoseLine(place); return; }          // [task 7.7] in a run with others
                    // A duel on the screen is shown to its end first.
                    if (duel is null) LeaveLobby(c.Why);
                    else lobbyClosed = c.Why;
                    return;
            }
        if (!changed) return;
        if (mOver) RefreshMulti();         // the duels to watch have changed
        AfterTournamentChange();
        TrackDraft();
        var before = lobbyScreen;
        bool shown = ReferenceEquals(current, before);
        MatchLobbyPage();
        lobbyScreen!.Refresh();
        if (shown && !ReferenceEquals(before, lobbyScreen)) Show(lobbyScreen);      // the host moved everybody to another page of the lobby
    }

    /// <summary>The host may have moved everybody to another page of the lobby: every screen follows.</summary>
    private void MatchLobbyPage()
    {
        if (lobby is { } here && lobbyPage != PageStep(here)) MakeLobbyPage(here);
    }

    /// <summary>Out of the lobby, with the reason when it was not the player's own wish.</summary>
    private void LeaveLobby(string? why)
    {
        bool alone = lobby is HostLobby { IsAlone: true };
        CloseLobby();
        if (alone) ShowModes();
        else ShowOthers(why);
    }

    private void CloseLobby()
    {
        EndMultiRunHere();
        ResetMultiRun();
        lobby?.Dispose();
        lobby = null;
        lobbyScreen = null;
        lobbyClosed = null;
        lineLost = false;
        SyncBanner();
    }
}
