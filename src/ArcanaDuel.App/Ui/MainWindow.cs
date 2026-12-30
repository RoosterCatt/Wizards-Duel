using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>The window: it routes between the pages, owns the settings, the signed-in player, the duel session and the lobby, and
/// turns an engine-thread error into a plain message and a log beside the settings.</summary>
internal sealed partial class MainWindow : Window
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private readonly string _folder;
    private readonly ReplayBook _replays;
    private bool _replaying;            // the duel on the screen is a replay

    /// <summary>The version of this game, written into every replay.</summary>
    internal static string AppVersion => AppVersions.Of(typeof(MainWindow).Assembly);
    private readonly PlayerStore _players;
    private readonly HabitStore _habits;                // what Hard has learned of the players here (Task 2.3)
    private Settings _settings;
    private DuelChoices _lastChoices;
    private Player? _player;
    private DeckBook? _decks;                       // the signed-in player's

    private DuelSession? _session;
    private DuelScreen? _duel;

    private Lobby? _lobby;
    private LobbyPage? _lobbyScreen;
    private LobbyStep _lobbyPage;                       // the step the page on show was made for (0.8.4.2)
    private string _modeId = GameModes.Duel;            // the mode last looked at on the modes page, alone or in a lobby
    private int? _countedTournament;                // already in the player's stats
    private string? _lobbyClosed;                   // why, while a duel or its end is still on the screen
    private readonly DispatcherTimer _lobbyClock;
    private CancellationTokenSource? _joining;

    /// <param name="folder">Where the settings and the players are kept.</param>
    /// <param name="title">Begin with the title screen (the game itself; tests go straight to the pages).</param>
    public MainWindow(string? folder = null, bool title = false)
    {
        _folder = folder ?? AppPaths.Folder;
        if (_folder == AppPaths.Folder) ArcanaDuel.Play.Roguelike.RunPools.EnsureGameFolder();   // Documents\WizardsDuel for the website's "Push to game"; never writes the file
        _players = new PlayerStore(Path.Combine(_folder, "players"));
        _habits = new HabitStore(Path.Combine(_folder, "players"));
        _replays = new ReplayBook(Path.Combine(_folder, "replays"));
        _settings = Settings.Load(_folder);
        if (!_settings.NewLook) ArcanaDuel.Art.NewLook.On = false;
        Doodles.PaintBeforeShowing(this);
        foreach (string school in Palette.SchoolOrder) Doodles.AskFigure($"wizard.{school}.stand", Palette.SchoolColour(school), "");     // the largest pictures of the title: they are painted while the window is made
        CardBrowser.BarsForAll();
        _lastChoices = _settings.LastChoices;
        _player = _settings.LastPlayer is { } name ? _players.Find(name) : null;
        OpenDecks();
        Sound.Sounds.Volume = _settings.Volume;
        Sound.Sounds.VolumeChosen = volume => Remember(_settings with { Volume = volume });
        Sound.Sounds.MusicVolume = _settings.MusicVolume;
        Sound.Sounds.MusicVolumeChosen = volume => Remember(_settings with { MusicVolume = volume });

        Title = $"WizardsDuel {AppVersion}";      // every version is a file of its own: say which one this is
        Width = _settings.WindowWidth;
        Height = _settings.WindowHeight;
        MinWidth = 960;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Sketch.Felt;
        Sketch.Install(Resources);          // parchment tooltips everywhere in the window

        _lobbyClock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _lobbyClock.Tick += (_, _) => { TakeLobbyEvents(); SyncBanner(); };

        CommandBindings.Add(new CommandBinding(PageParts.Menu, (_, _) => GoToMenu(), (_, e) => e.CanExecute = Content is not TitleScreen));

        ListenForSettings();

        if (title) ShowTitle();
        else if (_player is null) ShowSignIn();
        else ShowStart();

        Closing += (_, _) => SaveAndClose();
    }

    internal Player? Player => _player;
    internal DeckBook? Decks => _decks;
    internal DuelSession? Session => _session;

    private void OpenDecks() => _decks = _player is null ? null : new DeckBook(SoloPack, Path.Combine(_folder, "players"), _player.Name);   // [E7c] solo deck management/validation uses the live card levels

    private void Remember(Settings settings)
    {
        _settings = settings;
        _settings.Save(_folder);
    }

    // ---- the pages around the duel ----

    /// <summary>Back to the main screen from wherever one is (user, 2026-12-05: Esc or Menu on every page). Leaving a duel is fleeing it
    /// and leaving a lobby with others ends being in it, so both are asked first.</summary>
    private void GoToMenu()
    {
        if (Content is TitleScreen) return;
        if (_duel is { } duel && Content == duel)
        {
            if (_runFlee is { } fleeRun)
            {
                // A fight of a roguelike run: leaving is fleeing it, and the run goes on from its map with the wounds kept.
                bool wasPaused = false;
                if (_session is { CanPause: true } && !duel.Paused) { duel.TogglePause(); wasPaused = true; }
                if (!Sketch.Ask(this, "To the menu", duel.FleeWords ?? "Flee this fight?", "Flee", "Stay"))
                {
                    if (wasPaused) duel.TogglePause();
                    return;
                }
                if (duel.Paused) duel.TogglePause();
                fleeRun();
                return;
            }
            bool paused = false;
            if (duel.IsWatching)
            {
                if (!_replaying && !Sketch.Ask(this, "To the menu", "Stop watching and leave the lobby?", "Leave", "Stay")) return;
                DisposeSession();
            }
            else
            {
                if (_session is { CanPause: true } && !duel.Paused) { duel.TogglePause(); paused = true; }
                if (!Sketch.Ask(this, "To the menu", "Go to the menu? You flee this duel, so it counts as lost.", "Flee", "Stay"))
                {
                    if (paused) duel.TogglePause();
                    return;
                }
                if (duel.Paused) duel.TogglePause();
                duel.FleeNow();         // counted as fled, as with the Flee board
                DisposeSession();
            }
        }
        else if (_lobby is { } lobby)
        {
            bool others = lobby is not HostLobby { IsAlone: true };
            bool playing = lobby.State.Standing is { Champion: null };
            if ((others || playing) && !Sketch.Ask(this, "To the menu", others ? "Leave the lobby and go to the menu?" : "Leave the tournament and go to the menu?", "Leave", "Stay"))
                return;
        }
        _joining?.Cancel();
        CloseLobby();
        DisposeSession();
        ShowTitle();
    }

    private void ShowStart()
    {
        DisposeSession();
        var start = new StartScreen(_lastChoices, _player, _decks, SoloPack);   // [E7c] solo duel setup: live card levels
        start.Started += StartDuel;
        start.CardsWanted += () => { _lastChoices = start.Choices(); ShowCards(); };
        start.StatsWanted += () => { _lastChoices = start.Choices(); ShowStats(); };
        start.DecksWanted += school => { _lastChoices = start.Choices(); ShowDecks(school, _lastChoices.Level, ShowStart); };
        start.BackWanted += () => { _lastChoices = start.Choices(); ShowModes(); };
        start.BadgesWanted += () => { _lastChoices = start.Choices(); ShowBadges(); };
        start.ReplaysWanted += () => { _lastChoices = start.Choices(); ShowReplays(); };
        start.RulesWanted += () => { _lastChoices = start.Choices(); ShowRules(); };
        Content = start;
    }

    private void ShowTitle()
    {
        CloseCareer();
        var page = new TitleScreen(AppVersion);
        page.PlayWanted += () => { if (_player is null) ShowSignIn(ShowModes, ShowTitle); else ShowModes(); };
        page.SchoolsWanted += () => ShowSchools(ShowTitle);
        page.PlayerWanted += () => ShowSignIn(ShowTitle);
        page.OthersWanted += () => { if (_player is null) ShowSignIn(ShowOthersFromTitle); else ShowOthersFromTitle(); };
        page.QuitWanted += Close;
        Content = page;
    }

    private void ShowSchools(Action back)
    {
        var page = new SchoolsPage(_lastChoices.Level, SoloPack);   // [E7c] a solo info page: live card levels (parity with Gl2D)
        page.Closed += back;
        Content = page;
    }

    private void ShowOthersFromTitle() => ShowOthers();

    /// <param name="then">Where to go once somebody is signed in; the start screen when null.</param>
    /// <param name="closed">Where Back goes; <paramref name="then"/> when null.</param>
    private void ShowSignIn(Action? then = null, Action? closed = null)
    {
        var page = new SignInPage(_players, _player);
        page.SignedIn += player =>
        {
            _player = player;
            OpenDecks();
            Remember(_settings with { LastPlayer = player.Name });
            (then ?? ShowStart)();
        };
        page.Closed += closed ?? then ?? ShowStart;
        Content = page;
    }

    // ---- the modes page (0.8.4.2, spec 5.3) ----

    /// <summary>"Play": the modes page alone. Duel goes on to the duel setup, Tournament to the tournament setup, Boss fights to the list of
    /// boss fights; Back is the main screen.</summary>
    private void ShowModes()
    {
        CloseCareer();
        DisposeSession();
        var self = new ModesPerson(_player?.Name ?? "You", Palette.IsMainSchool(_lastChoices.PlayerSchool) ? _lastChoices.PlayerSchool : null,
            _player is null ? null : Badges.Worn(_player)?.Name, IsHost: false, IsMe: true);
        _run = null;
        var page = new ModesPage(null, self, SoloPack, _modeId, runSaved: _player is not null && RogueStore.Exists(_player.Name));   // [E7c] the solo modes page: live card levels
        page.ModeSelected += id => _modeId = id;
        page.BackPressed += ShowTitle;
        page.GoWanted += mode =>
        {
            _modeId = mode.Id;
            if (mode.Id == GameModes.Duel) ShowStart();
            else if (mode.Id == GameModes.Tournament)
            {
                if (_player is null) ShowSignIn(ShowTournament, ShowModes);
                else ShowTournament();
            }
            else if (mode.Id == GameModes.Career)
            {
                if (_player is null) ShowSignIn(ShowCareers, ShowModes);
                else ShowCareers();
            }
            else if (mode.Id == GameModes.Roguelike)
            {
                if (_player is null) ShowSignIn(ShowRogue, ShowModes);
                else ShowRogue();
            }
        };
        page.BossesChosen += ShowBosses;
        page.RestartWanted += RestartRun;
        Content = page;
    }

    /// <summary>The decks, and from there the editor. <paramref name="back"/>: where the player came from.</summary>
    private void ShowDecks(string school, int level, Action back)
    {
        var page = new DeckPage(_decks!, SoloPack, school, level);   // [E7c] solo deck management/checks: live card levels
        page.Closed += back;
        page.GearSetsWanted += of => ShowGearSets(of, level, back);
        page.ChangeWanted += deck =>
        {
            var editor = new DeckEditor(_decks!, SoloPack, deck, level);
            editor.Closed += () => ShowDecks(editor.Deck.School, level, back);     // its school may have been changed
            Content = editor;
        };
        Content = page;
    }

    /// <param name="back">Where the player came from: the start screen, or the lobby (user, 2026-12-06); the create-deck editor returns to the cards first.</param>
    /// <param name="level">The level of the cards shown; the start screen's, or the lobby's.</param>
    private void ShowCards(Action? back = null, int? level = null)
    {
        back ??= ShowStart;
        int shownLevel = level ?? _lastChoices.Level;
        var page = new CardPage(SoloPack.Spells, shownLevel, SoloPack);   // [E7c] the card browser: live card levels
        page.Closed += back;
        page.CreateDeckWanted += school =>
        {
            if (_decks is null) return;
            school = Logic.Palette.IsMainSchool(school) ? school! : Logic.Palette.IsMainSchool(_lastChoices.PlayerSchool) ? _lastChoices.PlayerSchool! : Logic.Palette.SchoolOrder[0];
            var editor = new DeckEditor(_decks, SoloPack, _decks.Create(school, $"My {Logic.Palette.SchoolName(school)} deck"), shownLevel);
            editor.Closed += () => ShowCards(back, level);
            Content = editor;
        };
        Content = page;
    }

    private void ShowStats()
    {
        _player = _players.Find(_player!.Name) ?? _player;
        var page = new StatsPage(_player, SoloPack.Spells, _habits);   // [E7c] solo stats page: live card levels
        page.Closed += ShowStart;
        Content = page;
    }

    private void ShowBadges()
    {
        _player = _players.Find(_player!.Name) ?? _player;
        _player = CareerGear.RecordFound(_players, _player, Careers);          // what the careers did counts at once
        var page = new BadgesPage(_player, (player, badge, looks) => _player = _players.Dress(player, badge, looks, out _));
        page.Closed += ShowStart;
        Content = page;
    }

    /// <summary>The choices with what the player wears, for a duel or a lobby.</summary>
    private DuelChoices Dressed(DuelChoices choices) => _player is null ? choices
        : choices with { PlayerBadge = Badges.Worn(_player)?.Name, PlayerLooks = Looks(_player) };

    private static IReadOnlyDictionary<string, string>? Looks(Player player) =>
        Palette.SchoolOrder.Select(s => (s, Badges.WornLook(player, s)?.Id)).Where(x => x.Id is not null).ToDictionary(x => x.s, x => x.Id!) is { Count: > 0 } d ? d : null;

    private void ShowRules(Action? back = null)
    {
        var page = new RulesPage(_settings.Rules);
        page.Changed += rules => Remember(_settings with { Rules = rules });
        page.Closed += back ?? ShowStart;
        Content = page;
    }

    /// <summary>Sandbox Options over the lobby (0.8.4.1, item 3). The host edits the rules of the lobby's duels (kept as their own Sandbox
    /// Options too); a guest sees the host's, read-only. Back to the lobby, which stays as it is with its connection.</summary>
    private void ShowLobbyRules(Lobby lobby)
    {
        // Guests always look only; the host too once the rules are locked (draft open / tournament on) — item BK.
        var page = new RulesPage(lobby.State.Rules, readOnly: lobby is not HostLobby || lobby.State.RulesLocked);
        if (lobby is HostLobby host)
            page.Changed += rules =>
            {
                host.SetGameRules(rules);
                Remember(_settings with { Rules = rules });
            };
        page.Closed += () =>
        {
            if (_lobby != lobby) return;
            ShowLobby();
        };
        Content = page;
    }

    // ---- the boss fights (0.8.3, boss-4v8.md) ----

    private BossChoices _lastBoss = new();
    /// <summary>The duel now is a boss fight: play again starts it again and the end screen's other button goes to the boss page.</summary>
    private bool _inBossFight;

    private void ShowBosses()
    {
        DisposeSession();
        var school = Palette.IsMainSchool(_lastBoss.School) ? _lastBoss.School
            : Palette.IsMainSchool(_lastChoices.PlayerSchool) ? _lastChoices.PlayerSchool! : _lastBoss.School;
        var page = new BossPage(SoloPack, _lastBoss with { School = school }, _decks);   // [E7c] solo boss fights: live card levels
        page.Closed += ShowModes;
        page.DecksWanted += s => { _lastBoss = page.Choices(); ShowDecks(s, BossFights.Level, ShowBosses); };
        page.Started += StartBoss;
        Content = page;
    }

    private void StartBoss(BossChoices choices)
    {
        _lastBoss = choices with { Deck = null };
        DisposeSession();
        DuelSession session;
        try
        {
            session = DuelSession.Start(SoloPack, choices with   // [E7c] solo boss fight: live card levels
            {
                Rules = _settings.Rules, PlayerName = _player?.Name, HomeMade = _decks?.HomeMade,
                Deck = _decks?.Chosen(choices.School) ?? choices.Deck,
                PlayerBadge = _player is null ? null : Badges.Worn(_player)?.Name,
                PlayerLook = _player is null ? null : Badges.WornLook(_player, choices.School)?.Id, Gear = MyGear,
            });
        }
        catch (Exception ex)
        {
            Fail("Could not start the boss fight.", ex);
            return;
        }
        _inBossFight = true;
        ShowDuel(session);
    }

    /// <summary>[task 6.4] The gear of the player for a duel or a lobby. null = the run pack, which reads the pool file, is not even asked: no gear is found.</summary>
    private DuelGear? MyGear => _player is { } me && Unlocks.AnyGear(me) ? DuelGear.Of(me, RunPack) : null;

    /// <summary>Tells a lobby what the player wears, whenever the lobby is shown: the sets may just have changed.</summary>
    private void WearGearIn(Lobby lobby)
    {
        lobby.GearFile = () => RoguePoolBytes;
        if (_player is { } me) lobby.WearGear(MyGear ?? new DuelGear(Pack, Array.Empty<GearSet>(), 0));
    }

    // ---- a duel against the computer ----

    internal void StartDuel(DuelChoices choices)
    {
        _inBossFight = false;
        _lastChoices = choices;
        Remember(_settings with { LastChoices = choices });

        DisposeSession();
        DuelSession session;
        try { session = DuelSession.Start(SoloPack, Dressed(choices) with { Rules = _settings.Rules, PlayerName = _player?.Name, Decks = _decks?.ChosenDecks, HomeMade = _decks?.HomeMade, PlayerHabit = _player is null ? null : _habits.PriorForPlan(_player.Name), Gear = MyGear }); }   // [E7c] solo practice duel: live card levels
        catch (Exception ex)
        {
            Fail("Could not start the duel.", ex);
            return;
        }
        ShowDuel(session);
    }

    // ---- any duel ----

    private void ShowDuel(DuelSession session)
    {
        _session = session;
        if (session.SetupWarnings.Count > 0)
            Sketch.Ask(this, "A word first", "Some schools had too few cards for a full placeholder deck:\n\n" + string.Join("\n", session.SetupWarnings));

        var tally = new DuelTally(session.Plan, session.Own, () => session.Joins);
        var report = new BattleReport();
        string? note = null;
        _duel = new DuelScreen();
        _duel.StepBegun += step =>
        {
            tally.Add(step);
            report.Add(step);
            if (step is DuelStep.DuelOver) session.RememberHabits(_habits);       // Task 2.3: this computer's own file learns from the fight, host or guest
            if (step is DuelStep.DuelOver && tally.Finished is { } duel) note = Count(_player is null ? duel : Unlocks.Of(_player, _mView is { } view ? _mRun ?? view.Me : _run, session.Plan, duel));
        };
        _duel.Ended += over => ShowEnd(over, note, _settings.Rules.ShowBattleReport && report.Done ? report : null);
        _duel.Failed += ex => Fail("The duel hit an unexpected error.", ex);
        _duel.SpeedChanged += speed => Remember(_settings with { Speed = speed });
        Content = _duel;
        _duel.Begin(session, _settings.Speed);
        _duel.VoteWith(_lobby);
        _duel.ShowChat(_lobby is HostLobby { IsAlone: true } ? null : _lobby);
    }

    /// <summary>Stops the duel on the screen that is only watched, if there is one.</summary>
    private void StopWatched()
    {
        if (_duel is not { IsWatching: true } watched) return;
        watched.Stop();
        _lobby?.StopWatching();
        _session = null;
        _duel = null;
    }

    /// <summary>A duel of others, to watch. It counts for nobody here; at its end, or on Stop watching, back to the lobby, or to the page of the run it belongs to.</summary>
    private void ShowWatch(DuelSession session, string title)
    {
        _session = session;
        var lobby = _lobby;
        void Back(string? news)
        {
            if (_lobby != lobby || !(_duel?.IsWatching ?? false)) return;
            var replay = session.Record(title, AppVersion);         // what was seen, before the session is closed
            StopWatched();
            if (_lobbyClosed is { } why) { LeaveLobby(why); return; }
            if (_mView is { Mode: RoguelikeMode.Coop }) ShowMulti(() => RogueScreens.CoopWait(_mView!, MyId, ReturnTries.BackTitle, ReturnTries.BackInFight));          // [task 7.7] back during the party's fight
            else if (InMultiRun) ShowMultiSpectator(news);
            else ShowLobby();
            if (news is not null) _lobbyScreen?.AddNews(news, ("Save replay", () => SaveReplay(replay)));
        }
        _duel = new DuelScreen();
        _duel.Ended += over => Back(over switch
        {
            { Counts: false } => $"The duel you watched broke off: {title}.",
            { Winner: { } side } => Replay.WonLine(title, side),
            _ => $"The duel you watched was a draw: {title}.",
        });
        _duel.Failed += _ => Back("The duel you watched could not be shown.");
        _duel.SpeedChanged += speed => Remember(_settings with { Speed = speed });
        Content = _duel;
        _duel.Watch(session, _settings.Speed, title, () => Back(null));
        _duel.ShowChat(lobby);
    }

    /// <summary>Adds a finished duel to the player's stats; gives the line for the end screen.</summary>
    private string? Count(DuelRecord duel)
    {
        if (_player is null) return null;
        _player = _players.Add(_player, duel, out bool saved);
        var all = _player.Stats.All;
        var school = _player.Stats.BySchool.First(s => string.Equals(s.Id, duel.School, StringComparison.OrdinalIgnoreCase)).Score;
        static string Told(Score s) => $"{s.Won} won, {s.Lost} lost{(s.Drawn > 0 ? $", {s.Drawn} drawn" : "")}";
        return saved ? $"{_player.Name}: {Told(all)}. With {Logic.Palette.SchoolName(duel.School)}: {Told(school)}"
            : "This duel could not be saved to your stats.";
    }

    private void ShowEnd(DuelStep.DuelOver over, string? note, BattleReport? report = null)
    {
        var end = new EndScreen(over, _lobby is not null, note, _lobby?.State.Standing is not null, report, Pack);
        if (_duel?.Place is { } place) end.StandIn(place);
        var session = _session;
        end.SaveReplay += () => session is null ? "Not saved" : SaveReplay(session.Record(Replay.TitleOf(session.Plan), AppVersion));
        end.PlayAgain += () => { if (_inBossFight) StartBoss(_lastBoss); else StartDuel(_lastChoices); };
        end.ChangeWizards += () => { if (_inBossFight) ShowBosses(); else ShowStart(); };
        end.BackToLobby += () =>
        {
            DisposeSession();
            if (_lobbyClosed is { } why) LeaveLobby(why);
            else ShowLobby();
        };
        Content = end;
        _lobby?.DuelDone(over);
    }

    // ---- replays (user, 2026-12-05) ----

    /// <summary>Keeps a replay; gives the words for the button that saved it.</summary>
    private string SaveReplay(Replay replay)
    {
        try { _replays.Save(replay); return "Saved"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppPaths.LogError("A replay could not be saved.", ex); return "Could not save"; }
    }

    private void ShowReplays()
    {
        DisposeSession();
        _replaying = false;
        var page = new ReplaysPage(Pack, _replays);
        page.Closed += ShowStart;
        page.WatchWanted += ShowReplay;
        Content = page;
    }

    /// <summary>Plays a saved duel. It counts for nobody; at its end, or on Stop watching, back to the replays.</summary>
    private void ShowReplay(Replay replay)
    {
        DuelSession session;
        try { session = replay.Play(Pack); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Sketch.Ask(this, "Replay", "This replay can not be played in this version.");
            return;
        }
        _session = session;
        _replaying = true;
        bool back = false;
        void Back()
        {
            if (back) return;
            back = true;
            ShowReplays();
        }
        _duel = new DuelScreen();
        _duel.Ended += _ => Back();
        _duel.Failed += _ => Back();
        _duel.SpeedChanged += speed => Remember(_settings with { Speed = speed });
        Content = _duel;
        _duel.Watch(session, _settings.Speed, replay.Title, Back);
    }

    internal bool Replaying => _replaying;

    private void Fail(string message, Exception ex)
    {
        CloseCareer();
        AppPaths.LogError(message, ex);
        _duel?.Stop();
        CloseLobby();
        Sketch.Ask(this, "Something went wrong", $"{message}\n\nA log was written to:\n{AppPaths.ErrorLog}");
        ShowStart();
    }

    private void DisposeSession()
    {
        _runFlee = null;
        _duel?.Stop();
        _duel = null;
        _session?.Dispose();
        _session = null;
    }

    // ---- tournaments ----

    /// <summary>A tournament against computers: a lobby that nobody can join.</summary>
    private void ShowTournament()
    {
        var lobby = HostLobby.Alone(SoloPack, _player!.Name, Dressed(_lastChoices) with { SideSize = Math.Clamp(_settings.TournamentSize / 2, 1, DuelChoices.MaxSide), Rules = _settings.Rules }, out _)!;     // [E7c] an offline (solo) tournament: live card levels; a player's name is always fine
        lobby.SetTournament(_settings.TournamentRules);
        lobby.SetTournamentSize(_settings.TournamentSize);      // up to 32 (U14), not tied to the side size; the number of teams in a team tournament
        OpenLobby(lobby);
    }

    /// <summary>Remembers the rules and wizards, and adds a tournament that is over for this player to their stats, once.</summary>
    private void AfterTournamentChange()
    {
        if (_lobby is not { State: { Tournament: { } rules } state } lobby) return;
        if (lobby.IsHost && state.Standing is null) _settings = _settings with { TournamentRules = rules, TournamentSize = state.TournamentSize ?? 2 * state.SideSize };
        if (_lobbyScreen is TournamentScreen page) _settings = _settings with { TournamentSchools = page.Schools };
        if (_player is null || state.Standing is not { } standing || _countedTournament == standing.Id || standing.Rules.TeamSize > 1      // a team's result is not one person's record
            || TournamentRecord.Of(standing, lobby.MyId, state.Level, state.Difficulty) is not { } record) return;
        _countedTournament = standing.Id;
        _player = _players.Add(_player, record, out _);
    }

    // ---- playing with others ----

    private void ShowOthers(string? problem = null)
    {
        var page = new OthersPage(_player!.Name, _settings.LastAddress, problem, Places.Find(_player.Name));
        page.HostWanted += () =>
        {
            var lobby = HostLobby.Open(Pack, _player.Name, Dressed(_lastChoices) with { Rules = _settings.Rules }, out string? why, HostPort);
            if (lobby is null) page.ShowProblem(why);
            else OpenLobby(lobby);
        };
        page.JoinWanted += address => Join(page, address, PlaceAt(address));
        page.ReturnWanted += place => Join(page, place.Address, place);
        page.Closed += () =>
        {
            _joining?.Cancel();
            ShowTitle();        // it is opened from the main screen (user, 2026-12-05)
        };
        Content = page;
    }

    /// <summary>The port this computer hosts on. Tests take any free one (0).</summary>
    internal int HostPort { get; init; } = Lobby.DefaultPort;

    internal Lobby? Lobby => _lobby;

    private async void Join(OthersPage page, string address, KeptPlace? back)
    {
        Remember(_settings with { LastAddress = address });
        page.SetBusy(true);
        await JoinAt(address, back, why =>
        {
            page.ShowProblem(why);
            page.ShowPlace(Places.Find(_player!.Name));
        });
    }

    /// <summary>Joins a lobby, [task 7.7] or goes back into the run at it with a place (<paramref name="back"/>). <paramref name="problem"/> is told when that did not work, nothing when the player stopped it.</summary>
    private async Task JoinAt(string address, KeptPlace? back, Action<string?> problem)
    {
        var cancel = _joining = new CancellationTokenSource();
        try
        {
            var (lobby, why) = await GuestLobby.Join(Pack, address, _player!.Name, _lastChoices.PlayerSchool, cancel.Token,
                patience: back is null ? null : KeptPlace.Patience, badge: Badges.Worn(_player)?.Name, looks: Looks(_player), back: back, places: Places, reached: Reached);
            if (lobby is null) problem(why);
            else if (cancel.IsCancellationRequested) lobby.Dispose();
            else
            {
                OpenLobby(lobby);
                if (back is not null && !lobby.IsBack) _lobbyScreen!.AddNews(ReturnTries.Gone);
                TakeLobbyEvents();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppPaths.LogError("joining", ex);
            problem("Joining did not work. Try again.");
        }
        finally
        {
            if (_joining == cancel) _joining = null;
            cancel.Dispose();
        }
    }

    /// <summary>[task 7.8] The highest floor this player may start a run on, by their file as it is now.</summary>
    private int Reached
    {
        get
        {
            _player = _players.Find(_player!.Name) ?? _player;
            return Unlocks.Floors(_player)[^1];
        }
    }

    private void OpenLobby(Lobby lobby)
    {
        _lobby = lobby;
        if (lobby is HostLobby habitHost) habitHost.Habits = _habits;      // Task 2.3: the host's record of each person goes into the plan of a duel with a Hard computer
        if (lobby is HostLobby host) host.RunSaves = OnlineRunStore;      // [F3/G20] the host's finished steps of a run with others are saved (to the online store, never the solo save)
        lobby.Purse = new RunPurse(_players, _player!.Name);      // [task 7.8] what a run with others is started with is paid out of this player's file
        _lobbyClosed = null;
        _draftStartLocal = null;
        _draft = null;
        MakeLobbyPage(lobby);
        TrackDraft();
        _lobbyClock.Start();
        ShowLobby();
    }

    /// <summary>The step a lobby's page is for: where the host took everybody, and the tournament page for a tournament alone.</summary>
    private static LobbyStep PageStep(Lobby lobby) => lobby is HostLobby { IsAlone: true } ? LobbyStep.Tournament : lobby.State.Step;

    /// <summary>The page for where this lobby is: the modes page, the duel page, the tournament page or the boss fights page.</summary>
    private void MakeLobbyPage(Lobby lobby)
    {
        var step = PageStep(lobby);
        LobbyPage page = step switch
        {
            LobbyStep.Modes => MakeModesPage(lobby),
            LobbyStep.Tournament => new TournamentScreen(lobby, _settings.TournamentSchools, decks: _decks),
            LobbyStep.Roguelike => new RogueLobbyScreen(lobby, poolBytes: () => RoguePoolBytes, saves: OnlineRunStore),
            _ => new LobbyScreen(lobby, decks: _decks),
        };
        _lobbyPage = step;
        _lobbyScreen = page;
        page.Left += () => LeaveLobby(null);
        page.BackWanted += () => LobbyBack(lobby);
        // All cards over the lobby: the lobby stays as it is (and its connection), only the page changes; the pump goes on, so a duel that starts is shown at once.
        page.CardsWanted += () => ShowCards(() =>
        {
            if (_lobby != lobby) return;
            ShowLobby();
        }, lobby.State.Level);
        page.RulesWanted += () => ShowLobbyRules(lobby);
        page.DecksWanted += school =>
        {
            if (!lobby.IsHost) lobby.SetReady(false);       // so no duel starts while they look at their decks
            ShowDecks(school, lobby.State.Level, () =>
            {
                if (_lobby != lobby) return;
                _lobbyScreen!.TakeDecks();
                ShowLobby();
            });
        };
        if (page is TournamentScreen tournament)
        {
            bool kept = _draft is { } work && work.Rules == lobby.State.Tournament?.Draft;
            tournament.DraftDeck = kept ? _draft!.Deck : null;
            tournament.DraftOpened = kept;
            tournament.DraftPicks = _draftPicks;
            tournament.DraftWanted += () => ShowDraft(lobby, tournament);
        }
        page.TakeDecks();
    }

    private ModesPage MakeModesPage(Lobby lobby)
    {
        var page = new ModesPage(lobby, null, Pack, _modeId);
        page.ModeSelected += id => _modeId = id;
        page.GoWanted += mode => { if (lobby is HostLobby host) GoHost(host, mode); };
        page.BackPressed += () =>
        {
            if (_lobby != lobby) return;
            if (lobby is HostLobby)         // the host's Back on the modes page closes the lobby and goes back to "Play with others", where it was opened; the guests go there too (D2, P1 note 10)
            {
                _joining?.Cancel();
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
        var step = mode.Id switch { GameModes.Tournament => LobbyStep.Tournament, GameModes.Bosses => LobbyStep.Bosses, GameModes.Roguelike => LobbyStep.Roguelike, _ => LobbyStep.Duel };
        _modeId = mode.Id;
        host.GoTo(step);
        if (host.State.Step != step) (_lobbyScreen as ModesPage)?.Refused("Not now: somebody is still in a duel.");
        else TakeLobbyEvents();
    }

    /// <summary>Back on a page of the lobby: the host takes everybody back to the modes page (a tournament alone leaves to the modes page).</summary>
    private void LobbyBack(Lobby lobby)
    {
        if (_lobby != lobby) return;
        if (lobby is not HostLobby { IsAlone: false } host) { LeaveLobby(null); return; }
        host.GoTo(LobbyStep.Modes);
        if (host.State.Step != LobbyStep.Modes) _lobbyScreen?.AddNews(host.State.RulesLocked ? "End the tournament first, then go back." : "Wait until everybody is out of their duel, then go back.");
        else TakeLobbyEvents();
    }

    /// <summary>The draft of this player while it goes on; a new one when the host changes the draft.</summary>
    private DraftWork? _draft;
    /// <summary>The packs this player picked, when everybody picks their own (user, 2026-12-05).</summary>
    private readonly List<PackKind> _draftPicks = new();
    /// <summary>When this computer first saw the host open the packs (user, 0.8.4.1, item 7): the local anchor of the synced build countdown.
    /// Null until the draft is open. The duration is the host's; the anchor is this client's receipt of the signal, so no clock sync is needed.</summary>
    private DateTime? _draftStartLocal;

    /// <summary>Follows the host's draft-open signal in the shared state: notes the local start once the packs open, and forgets the whole draft
    /// (so a fresh one is built next time) once it is no longer open. Keeps the draft and its deck across a Back while it is open (item 6).</summary>
    private void TrackDraft()
    {
        if (_lobby?.State.DraftStartUtc is not null) _draftStartLocal ??= DateTime.UtcNow;
        else { _draftStartLocal = null; _draft = null; }
    }

    private void ShowDraft(Lobby lobby, TournamentScreen tournament)
    {
        if (lobby.State.Tournament?.Draft is not { } rules) return;
        if (lobby.State.DraftStartUtc is null) return;          // the packs are not open yet (item 7): everybody is still getting draft-ready
        _draftStartLocal ??= DateTime.UtcNow;                   // the synced start: this client's receipt of the host's open signal
        var draftPack = lobby is HostLobby { IsAlone: true } ? SoloPack : Pack;    // [E7c] an offline (Alone) draft uses the live solo levels; a net draft keeps the built-in levels (cross-play)
        if (_draft?.Rules != rules)
            _draft = new DraftWork(draftPack, rules, lobby.Me.Name, lobby.State.Level, _draftStartLocal.Value, rules.PlayersPick ? _draftPicks.ToArray() : null);
        tournament.DraftOpened = true;
        if (!lobby.IsHost) lobby.SetReady(false);       // no tournament starts while they build
        var page = new DraftPage(draftPack, _draft, lobby.State.Level, lobby.State.Format, _settings.WarnOnDraftDone,
            () => Remember(_settings with { WarnOnDraftDone = false }));
        void Back(ArcanaDuel.Core.Deck? deck)
        {
            if (_lobby != lobby) return;
            tournament.DraftDeck = deck;
            tournament.TakeDecks();
            ShowLobby();
        }
        page.Finished += deck => Back(deck);
        page.Closed += () => Back(_draft.Deck);
        Content = page;
    }

    private void ShowLobby()
    {
        if (_lobby is HostLobby host && _decks is not null) host.HomeMade = _decks.HomeMade;    // they may just have changed a deck
        if (_lobby is { } geared) { WearGearIn(geared); geared.SetReached(Reached); }
        MatchLobbyPage();
        (_lobbyScreen as RogueLobbyScreen)?.ReadPurse();
        _lobbyScreen!.Refresh();
        Content = _lobbyScreen;
    }

    private void TakeLobbyEvents()
    {
        _duel?.SyncChat();
        _lobbyScreen?.SyncChat();
        bool changed = false;
        while (_lobby?.TryTake() is { } e)
            switch (e)
            {
                case LobbyEvent.Changed: changed = true; break;
                case LobbyEvent.News n: _lobbyScreen!.AddNews(n.Text); break;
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
                    OnRogueEvent(e);            // a roguelike run with others (E9): the pages are MainWindow.RunMulti.cs
                    break;
                case LobbyEvent.SpeedProposed or LobbyEvent.SpeedSettled or LobbyEvent.SpeedsDiffer: _duel?.HearSpeed(e); break;
                case LobbyEvent.Closed c:
                    _lineLost = !c.ByHost;
                    if (_lineLost && _lobby is GuestLobby { Kept: { } place }) { LoseLine(place); return; }          // [task 7.7] in a run with others
                    // A duel on the screen is shown to its end first.
                    if (_duel is null) LeaveLobby(c.Why);
                    else _lobbyClosed = c.Why;
                    return;
            }
        if (!changed) return;
        if (_mOver) RefreshMulti();         // the duels to watch have changed
        AfterTournamentChange();
        TrackDraft();
        bool shown = Content == _lobbyScreen;
        MatchLobbyPage();
        _lobbyScreen!.Refresh();
        if (shown) Content = _lobbyScreen;
    }

    /// <summary>The host may have moved everybody to another page of the lobby: every screen follows.</summary>
    private void MatchLobbyPage()
    {
        if (_lobby is { } lobby && _lobbyPage != PageStep(lobby)) MakeLobbyPage(lobby);
    }

    /// <summary>Out of the lobby, with the reason when it was not the player's own wish.</summary>
    private void LeaveLobby(string? why)
    {
        bool alone = _lobby is HostLobby { IsAlone: true };
        CloseLobby();
        if (alone) ShowModes();
        else ShowOthers(why);
    }

    private void CloseLobby()
    {
        _lobbyClock.Stop();
        EndMultiRunHere();
        ResetMultiRun();
        _lobby?.Dispose();
        _lobby = null;
        _lobbyScreen = null;
        _lobbyClosed = null;
        _lineLost = false;
        SyncBanner();
    }

    // ---- the end ----

    internal void SaveAndClose()
    {
        _joining?.Cancel();
        _careerBet?.Invoke();
        CloseCareer();
        _duel?.FleeNow();       // leaving a duel by closing the window is fleeing it
        CloseLobby();
        Remember(_settings with
        {
            WindowWidth = (int)Math.Clamp(ActualWidth, Settings.MinWindowWidth, Settings.MaxWindowSize),
            WindowHeight = (int)Math.Clamp(ActualHeight, Settings.MinWindowHeight, Settings.MaxWindowSize),
            LastChoices = _lastChoices,
        });
        DisposeSession();
    }
}
