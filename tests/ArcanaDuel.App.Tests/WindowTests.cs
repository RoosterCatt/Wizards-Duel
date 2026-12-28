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

/// <summary>The real window with its own settings folder, driven through its own buttons: signing in, stats, the pages, and two windows
/// that play a whole duel against each other over a real connection.</summary>
public sealed class WindowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private MainWindow Open(string computer = "here", bool title = false)
    {
        // Joining goes on on the window's thread; inside the running program the dispatcher sees to that.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string folder = Path.Combine(_root, computer);
        if (!File.Exists(Path.Combine(folder, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        return new MainWindow(folder, title) { HostPort = 0 };
    }

    private static T Page<T>(MainWindow window) where T : FrameworkElement
    {
        var page = Assert.IsType<T>(window.Content);
        // Laid out, so its templates are built.
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static void Press(MainWindow window, string automationId)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        var button = Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == automationId);
        Assert.True(button.IsEnabled, $"{automationId}: {button.ToolTip}");
        if (button.Command is RoutedCommand command) command.Execute(button.CommandParameter, button);    // as a click does
        else button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    /// <summary>"Play with others" is on the main screen (user, 2026-12-05): from the start screen through Menu.</summary>
    private static void ToOthers(MainWindow window)
    {
        Press(window, "Menu");
        Page<TitleScreen>(window);
        Press(window, "PlayWithOthers");
        Page<OthersPage>(window);
    }

    private static void Tap(UIElement element) =>
        Sta.Tap(element, MouseButton.Left);

    /// <summary>The window looks at its lobby every 40 ms, so a page follows a change a moment later.</summary>
    private static readonly TimeSpan ScreenFollows = TimeSpan.FromMilliseconds(120);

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

    /// <summary>"Play" on the main screen, then the Duel on the modes page: the duel setup (the start screen).</summary>
    private static void PlayToStart(MainWindow window)
    {
        Press(window, "TitlePlay");
        TapOn(window, "Mode_duel");
        Press(window, "ModesGo");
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
        Tap(Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == automationId));
        Sta.Pump(() => false, ScreenFollows);
    }

    private static void SignIn(MainWindow window, string name)
    {
        var page = Page<SignInPage>(window);
        Sta.Descendants(page).OfType<TextBox>().Single().Text = name;
        Press(window, "SignIn");
    }

    /// <summary>Clicks for the person at this window: casts what can be paid, else passes.</summary>
    private static DispatcherTimer Driver(params MainWindow[] windows)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(3) };
        timer.Tick += (_, _) =>
        {
            foreach (var session in windows.Select(w => w.Session).OfType<DuelSession>().Where(s => s.IsChoosing))
            {
                var view = session.View;
                bool done = false;
                foreach (var card in view.Hand.Where(c => c.CanPay && c.Spell.IsDamaging).OrderByDescending(c => c.Spell.PipCost))
                {
                    var options = Targeting.For(view, card);
                    Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
                    if (options.NeedsChoice && target is null) continue;
                    if (done = session.Cast(card.Id, target).Accepted) break;
                }
                if (!done) session.Pass();   // U32: a single-player pick commits at once — no Confirm step
            }
        };
        timer.Start();
        return timer;
    }

    [Fact]
    public void The_first_start_asks_who_plays_and_later_ones_remember()
    {
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "a b");
            Assert.Contains("No spaces", Page<SignInPage>(window).Problem);
            SignIn(window, "RoosterCat");
            var start = Page<StartScreen>(window);
            Assert.Contains(Sta.Words(start), t => t == "RoosterCat");
            // Change player is on the main screen now (0.8.4.1, item 2), not on the duel screen.
            Assert.DoesNotContain(Sta.Descendants(start).OfType<FrameworkElement>(), b => AutomationProperties.GetAutomationId(b) == "ChangePlayer");
            window.SaveAndClose();

            window = Open();
            Page<StartScreen>(window);
            Assert.Equal("RoosterCat", window.Player!.Name);

            // Another spelling is the same player, with the name as it was first written. Signing in comes back to the main screen.
            Press(window, "Menu");
            Press(window, "ChangePlayer");
            SignIn(window, "ROOSTERcat");
            Page<TitleScreen>(window);
            Assert.Equal("RoosterCat", window.Player!.Name);
            Assert.Single(Directory.GetFiles(Path.Combine(_root, "here", "players")));

            // A second one, and back by a click on the known name.
            Press(window, "ChangePlayer");
            SignIn(window, "Ben");
            Page<TitleScreen>(window);
            Press(window, "ChangePlayer");
            var signIn = Page<SignInPage>(window);
            var known = ArcanaDuel.Art.NewLook.On ? Sta.Ids(signIn, "Player_").Select(i => (Name: i["Player_".Length..], Row: Sta.Part(signIn, i)!)).ToArray()
                : Sta.Descendants(signIn).OfType<SignInPage.PlayerRow>().Select(k => (Name: AutomationProperties.GetName(k), Row: (FrameworkElement)k)).ToArray();
            Assert.Equal(2, known.Length);
            Tap(known.Single(k => k.Name == "RoosterCat").Row);
            Assert.Equal("RoosterCat", window.Player!.Name);
            Page<TitleScreen>(window);
            PlayToStart(window);
            Page<StartScreen>(window);
            window.SaveAndClose();
        });
    }

    /// <summary>A window that is really shown, far outside the screen: one can type at once, and the X counts a running duel as fled.</summary>
    [Fact]
    public void A_shown_window_takes_the_name_at_once_and_closes_properly()
    {
        Sta.Run(() =>
        {
            var window = Open();
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            (window.Left, window.Top, window.ShowActivated, window.ShowInTaskbar) = (-20000, -20000, false, false);
            window.Show();
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
            Assert.Equal("Username", AutomationProperties.GetAutomationId(Assert.IsType<TextBox>(FocusManager.GetFocusedElement(window))));
            SignIn(window, "RoosterCat");
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(100));
            ToOthers(window);
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(100));
            Assert.Equal("Address", AutomationProperties.GetAutomationId(Assert.IsType<TextBox>(FocusManager.GetFocusedElement(window))));
            Press(window, "Back");
            PlayToStart(window);
            Press(window, "EnterDuel");
            Assert.True(Sta.Pump(() => window.Session!.IsChoosing, TimeSpan.FromSeconds(20)));
            window.Close();
            Assert.Equal(DuelResult.Fled, Assert.Single(new PlayerStore(Path.Combine(_root, "here", "players")).Find("RoosterCat")!.Duels).Result);
        });
    }

    [Fact]
    public void Every_page_opens_from_the_start_screen_and_goes_back()
    {
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "RoosterCat");
            Press(window, "AllCards");
            Assert.True(Page<CardPage>(window).Browser.Total > 100);
            Sta.Descendants((DependencyObject)window.Content).OfType<ActionButton>().First(b => Sta.Said(b) == "Back").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Press(window, "Stats");
            Page<StatsPage>(window);
            Press(window, "Back");
            ToOthers(window);
            Press(window, "Back");
            Page<TitleScreen>(window);                                  // it came from the main screen
            PlayToStart(window);
            Press(window, "SandboxOptions");
            Assert.Contains(Sta.Words(Page<RulesPage>(window)), t => t.Equals("Sandbox Options", StringComparison.OrdinalIgnoreCase));
            Press(window, "Back");
            Page<StartScreen>(window);
            Press(window, "Menu");
            Page<TitleScreen>(window);
            Press(window, "ChangePlayer");
            Page<SignInPage>(window);
            Press(window, "Back");
            Page<TitleScreen>(window);                                  // Change player is on the main screen and goes back to it
            window.SaveAndClose();
        });
    }

    private static void Key(MainWindow window, System.Windows.Input.Key key, RoutedEvent? how = null)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        using var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("keys") { WindowStyle = 0, Width = 10, Height = 10 });
        page.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = how ?? Keyboard.PreviewKeyDownEvent });
        Sta.Pump(() => false, ScreenFollows);
    }

    [Fact]
    public void Esc_on_the_main_screen_asks_before_it_closes_the_game()
    {
        // The user, 2026-12-27: hit Esc on the main screen by accident and the game was gone.
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "RoosterCat");
            Key(window, System.Windows.Input.Key.Escape);
            Page<TitleScreen>(window);
            bool closed = false, leave = false;
            var asked = new List<string>();
            window.Closed += (_, _) => closed = true;
            Sketch.Answer = words => { asked.Add(words); return leave; };
            try
            {
                Key(window, System.Windows.Input.Key.Escape, Keyboard.KeyDownEvent);          // the one the main screen listens to
                Assert.False(closed);
                Assert.Equal("Close the game?", Assert.Single(asked));
                Page<TitleScreen>(window);
                leave = true;
                Key(window, System.Windows.Input.Key.Escape, Keyboard.KeyDownEvent);
                Assert.True(closed);
            }
            finally { Sketch.Answer = null; }
        });
    }

    [Fact]
    public void Esc_and_Menu_bring_every_page_back_to_the_main_screen()
    {
        // The user, 2026-12-05: Esc or a Menu button goes to the main screen from every page.
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "RoosterCat");
            foreach (var (button, page) in new (string, Type)[]
                     {
                         ("Stats", typeof(StatsPage)), ("Badges", typeof(BadgesPage)), ("AllCards", typeof(CardPage)),
                         ("SandboxOptions", typeof(RulesPage)),
                     })
            {
                foreach (bool esc in new[] { true, false })
                {
                    Page<StartScreen>(window);
                    Press(window, button);
                    Assert.IsType(page, window.Content);
                    if (esc) Key(window, System.Windows.Input.Key.Escape);
                    else Press(window, "Menu");
                    Page<TitleScreen>(window);
                    PlayToStart(window);
                }
            }
            Key(window, System.Windows.Input.Key.Escape);          // the start screen itself
            Page<TitleScreen>(window);
            foreach (bool esc in new[] { true, false })             // Change player is a page of the main screen now
            {
                Press(window, "ChangePlayer");
                Assert.IsType<SignInPage>(window.Content);
                if (esc) Key(window, System.Windows.Input.Key.Escape);
                else Press(window, "Menu");
                Page<TitleScreen>(window);
            }

            // A tournament alone that has not begun is left at once; the deck editor too.
            Press(window, "TitlePlay");
            ToTournament(window);
            Page<TournamentScreen>(window);
            Press(window, "Menu");
            Page<TitleScreen>(window);
            Assert.Null(window.Lobby);
            PlayToStart(window);
            Press(window, "AllCards");
            Press(window, "CreateDeck");
            var editor = Page<DeckEditor>(window);
            Assert.True(window.Decks!.IsOwn(editor.Deck));
            Press(window, "Done");
            Page<CardPage>(window);
            Press(window, "CreateDeck");
            Key(window, System.Windows.Input.Key.Escape);
            Page<TitleScreen>(window);
            window.SaveAndClose();
        });
    }

    [Fact]
    public void The_title_leads_to_the_schools_and_the_game_and_the_rules_of_the_duel_screen_are_kept()
    {
        Sta.Run(() =>
        {
            var window = Open(title: true);
            var title = Page<TitleScreen>(window);
            Assert.DoesNotContain(Sta.Descendants(title).OfType<FrameworkElement>(), b => AutomationProperties.GetAutomationId(b) == "TitleSandboxOptions");     // Sandbox Options left the title (0.8.4.1, item 3)
            Press(window, "TitleSchools");
            var schools = Page<SchoolsPage>(window);
            Assert.Contains(Sta.Words(schools), t => t == "Storm");
            Press(window, "Back");
            Press(window, "TitlePlay");
            SignIn(window, "RoosterCat");
            Page<ModesPage>(window);                                     // signing in on the way to Play goes on to the modes page
            Press(window, "ModesGo");
            Page<StartScreen>(window);
            Press(window, "SandboxOptions");
            Page<RulesPage>(window);
            TapOn(window, "PvPSeconds45");
            TapOn(window, "PvESeconds0");
            TapOn(window, "FastPvPOn");

            // The second tab of the same page: the wizard stats (user, 2026-12-05 night).
            Assert.False(Page<RulesPage>(window).ShowingStats);
            TapOn(window, "StatsTab");
            var rules = Page<RulesPage>(window);
            Assert.True(rules.ShowingStats);
            rules.SliderFor("Health").Nudge(2);
            rules.SliderFor("PowerPips").Nudge(1);
            rules.SliderFor("Damage").Nudge(-1);                    // control: it does not go under its least
            rules.SliderFor("Pierce").Nudge(99);                    // nor over its most
            Assert.Equal(("120%", "+5%", "0%", "50%"), (rules.SliderFor("Health").Shown, rules.SliderFor("PowerPips").Shown,
                rules.SliderFor("Damage").Shown, rules.SliderFor("Pierce").Shown));
            Press(window, "Back");
            Press(window, "SandboxOptions");
            TapOn(window, "StatsTab");
            Assert.Equal("120%", Page<RulesPage>(window).SliderFor("Health").Shown);     // kept
            Press(window, "Back");
            Page<StartScreen>(window);
            window.SaveAndClose();
            Assert.Equal(new GameRules { PvPSeconds = 45, PvESeconds = 0, FastPvP = true, Stats = new WizardStats { Health = 120, PowerPips = 5, Pierce = 50 } },
                Settings.Load(Path.Combine(_root, "here")).Rules);
        });
    }

    [Fact]
    public void Each_computer_wizard_is_set_by_clicking_it_and_plays_that_way()
    {
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "RoosterCat");
            TapOn(window, "Side2");
            var start = Page<StartScreen>(window);
            Assert.Equal(new Seat(1, 0), start.ChosenComputer);
            Assert.Equal("Computer 1", Words(window, "ComputerName"));
            TapOn(window, "TheirDeath");                   // the first of the other side: the Opponent's school
            ClickWizard(window, new Seat(1, 1));
            Assert.Equal("Computer 2", Words(window, "ComputerName"));
            TapOn(window, "TheirStorm");
            var deck = start.ComputerDeckChoices().Skip(1).First();
            deck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            ClickWizard(window, new Seat(0, 1));            // your helper: the same column, without Gentle or Hard
            Assert.Equal("Computer 3", Words(window, "ComputerName"));
            TapOn(window, "TheirLife");
            ClickWizard(window, new Seat(1, 1));
            TapOn(window, "ComputerMedium");
            ClickWizard(window, new Seat(0, 0));            // your own wizard is not a computer
            Assert.Equal(new Seat(1, 1), start.ChosenComputer);
            Assert.True(Sta.On(Sta.Part(start, "TheirStorm")));

            Assert.Equal("death", start.Choices().OpponentSchool);
            Assert.Equal(2, start.Choices().Computers!.Count);
            Assert.DoesNotContain(Sta.Descendants(start).OfType<FrameworkElement>(), e => AutomationProperties.GetAutomationId(e) == "SetEachWizard");
            Press(window, "EnterDuel");
            Assert.True(Sta.Pump(() => window.Session?.IsChoosing == true, TimeSpan.FromSeconds(20)));
            var plan = window.Session!.Plan;
            Assert.Equal(("life", "death", "storm", Difficulty.Medium), (plan.SideA[1].School, plan.SideB[0].School, plan.SideB[1].School, plan.SideB[1].Difficulty));
            Assert.Equal(AutomationProperties.GetAutomationId(deck)["ComputerDeck".Length..], plan.SideB[1].Deck!.Id);
            window.SaveAndClose();
        });
    }

    private static void ClickWizard(MainWindow window, Seat seat)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        if (ArcanaDuel.Art.NewLook.On)
        {
            if (Sta.Part(page, $"Seat{seat.Team}{seat.Position}") is { } place) Sta.Tap(place);          // your own wizard has no place to click
            else Assert.Equal(new Seat(0, 0), seat);
            return;
        }
        var circle = Sta.Descendants(page).OfType<CircleView>().Single();
        var figure = circle.FigureOf(seat);
        figure.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
    }

    private static string Words(MainWindow window, string id)
    {
        ((FrameworkElement)window.Content).UpdateLayout();
        return Sta.Said(Sta.Descendants((FrameworkElement)window.Content).OfType<FrameworkElement>().Single(t => AutomationProperties.GetAutomationId(t) == id));
    }

    private static string? ButtonWords(MainWindow window, string id)
    {
        ((FrameworkElement)window.Content).UpdateLayout();
        return Sta.Said(Sta.Descendants((FrameworkElement)window.Content).OfType<FrameworkElement>().Single(t => AutomationProperties.GetAutomationId(t) == id));
    }

    /// <summary>Clicks cards of the pool in a draft's deck editor, one copy each, round after round, until what is in the deck can be played.</summary>
    private static void FillUntilPlayable(DeckEditor editor, DraftWork work, Lobby lobby)
    {
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        var (format, level) = (lobby.State.Format, lobby.State.Level);
        var spells = work.Pool.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(pack.Spell).Where(s => s.GoesInDecks && DeckRules.IsAllowed(s, format, level)).ToArray();
        for (int round = 0; round < 3 && !DeckRules.CanBePlayed(pack, editor.Deck, format, level); round++)
            foreach (var spell in spells)
            {
                if (DeckRules.CanBePlayed(pack, editor.Deck, format, level)) break;
                if (DeckRules.Copies(editor.Deck, spell.Id, false) < work.Pool[spell.Id]) editor.Click(spell);
            }
        Assert.True(DeckRules.CanBePlayed(pack, editor.Deck, format, level));
    }

    private static Deck PickReadyMade(MainWindow window, int which)
    {
        var page = Page<DeckPage>(window);
        if (ArcanaDuel.Art.NewLook.On)
        {
            Tap(Sta.Part(page, Sta.Ids(page, "Deck_")[which])!);
            return page.Picked;
        }
        var rows = Sta.Descendants(page).OfType<DeckPage.DeckRow>().ToArray();
        Tap(rows[which]);
        return rows[which].Deck;
    }

    private static string DeckShown(MainWindow window)
    {
        Sta.Layout((FrameworkElement)window.Content, 1280, 720);
        var button = Sta.Part((FrameworkElement)window.Content, "Decks");
        return button is StartScreen.DeckButton old ? old.Shown : Sta.Said(button);
    }

    [Fact]
    public void A_deck_is_picked_changed_and_played()
    {
        Sta.Run(() =>
        {
            new Settings { Speed = PlaySpeed.Instant, LastChoices = new DuelChoices { PlayerSchool = "fire", Format = DuelFormat.PvE } }.Save(Path.Combine(_root, "here"));
            var window = Open();
            SignIn(window, "RoosterCat");
            Assert.Equal("Hearth and Havoc", DeckShown(window));
            Press(window, "Decks");
            PickReadyMade(window, 1);
            Press(window, "Back");
            Assert.Equal("Slow Roast", DeckShown(window));

            Press(window, "Decks");
            Press(window, "CopyDeck");
            Page<DeckEditor>(window);
            foreach (string other in window.Decks!.Chosen("fire").Cards.Skip(1).Select(c => c.SpellId).ToArray())     // only one kind of card is left
                while (DeckRules.Copies(window.Decks.Chosen("fire"), other, false) > 0) Press(window, $"Less{other}");
            string left = window.Decks.Chosen("fire").Cards.Single().SpellId;
            Press(window, "Done");
            Press(window, "Back");
            Assert.Equal("Slow Roast 2", DeckShown(window));

            Press(window, "EnterDuel");
            Assert.True(Sta.Pump(() => window.Session!.IsChoosing, TimeSpan.FromSeconds(20)));
            Assert.All(window.Session!.View.Hand, c => Assert.Equal(left, c.Spell.Id));
            Assert.NotEmpty(window.Session.View.Hand);
            window.SaveAndClose();
            Assert.Equal("Slow Roast 2", Assert.Single(new PlayerStore(Path.Combine(_root, "here", "players")).Find("RoosterCat")!.Duels).Deck);

            // Somebody else on this computer has their own decks.
            window = Open();
            Press(window, "Menu");
            Press(window, "ChangePlayer");
            SignIn(window, "Ben");
            PlayToStart(window);
            Assert.Equal("Hearth and Havoc", DeckShown(window));
            window.SaveAndClose();
        });
    }

    [Fact]
    public void In_a_lobby_everybody_picks_their_own_deck()
    {
        Sta.Run(() =>
        {
            foreach (string computer in new[] { "one", "two" })
                new Settings { Speed = PlaySpeed.Instant, LastChoices = new DuelChoices { PlayerSchool = "ice" } }.Save(Path.Combine(_root, computer));
            var (host, guest) = (Open("one"), Open("two"));
            SignIn(host, "RoosterCat");
            SignIn(guest, "Ben");
            ToOthers(host);
            Press(host, "OpenLobby");
            ToDuelPage(host);
            ToOthers(guest);
            Page<OthersPage>(guest).Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
            Press(guest, "Join");
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, TimeSpan.FromSeconds(10)));
            Assert.Equal("Cold Shoulder", DeckShown(guest));

            Press(guest, "Ready");
            Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Everybody is ready.", TimeSpan.FromSeconds(10)));
            Press(guest, "Decks");                                       // looking at the decks is not being ready
            Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Ben is not ready yet.", TimeSpan.FromSeconds(10)), Page<LobbyScreen>(host).HintText);
            string name = PickReadyMade(guest, 1).Name;
            Press(guest, "Back");
            Assert.Equal(name, DeckShown(guest));
            Press(host, "Decks");
            PickReadyMade(host, 2);
            Press(host, "Back");
            Assert.Equal("Big Cold Cat", host.Lobby!.MyDeck!.Name);
            Press(guest, "Ready");
            Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Everybody is ready.", TimeSpan.FromSeconds(10)));
            Press(host, "StartDuel");
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, TimeSpan.FromSeconds(10)));
            guest.SaveAndClose();
            host.SaveAndClose();
            Assert.Equal(name, Assert.Single(new PlayerStore(Path.Combine(_root, "two", "players")).Find("Ben")!.Duels).Deck);
        });
    }

    [Fact]
    public void Duels_are_counted_for_the_player_and_closing_the_window_in_one_is_fleeing()
    {
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "RoosterCat");
            Press(window, "EnterDuel");
            Assert.Equal("RoosterCat", window.Session!.View.Player.Name);
            var driver = Driver(window);
            Assert.True(Sta.Pump(() => window.Content is EndScreen, TimeSpan.FromSeconds(60)), "the duel ends");
            var duel = Assert.Single(window.Player!.Duels);
            Assert.True(duel.Casts + duel.Fizzles > 0 && duel.Rounds > 0);      // in one duel of a hundred nothing of it lands
            Assert.Contains(Sta.Words(Page<EndScreen>(window)), t => t.StartsWith("RoosterCat: "));

            Press(window, "PlayAgain");
            Assert.True(Sta.Pump(() => window.Session?.View.Round >= 2 || window.Content is EndScreen, TimeSpan.FromSeconds(30)));
            driver.Stop();
            Page<DuelScreen>(window);
            window.SaveAndClose();

            var duels = new PlayerStore(Path.Combine(_root, "here", "players")).Find("roostercat")!.Duels;
            Assert.Equal(2, duels.Count);
            Assert.Equal(DuelResult.Fled, duels[1].Result);
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Two_windows_meet_in_a_lobby_and_play_duels_against_each_other(int size)
    {
        Sta.Run(() =>
        {
            var (host, guest) = (Open("one"), Open("two"));
            SignIn(host, "RoosterCat");
            SignIn(guest, "Ben");
            ToOthers(host);
            Press(host, "OpenLobby");
            ToDuelPage(host);
            ((HostLobby)host.Lobby!).SetRules(DuelFormat.PvPAlternating, size, difficulty: Difficulty.Medium);
            Page<LobbyScreen>(host);

            ToOthers(guest);
            Page<OthersPage>(guest).Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
            Press(guest, "Join");
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, TimeSpan.FromSeconds(10)), "Ben is in the lobby");

            for (int duel = 1; duel <= 2; duel++)
            {
                Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Ben is not ready yet.", TimeSpan.FromSeconds(10)), Page<LobbyScreen>(host).HintText);
                Press(guest, "Ready");
                Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Everybody is ready.", TimeSpan.FromSeconds(10)), Page<LobbyScreen>(host).HintText);
                Press(host, "StartDuel");
                Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, TimeSpan.FromSeconds(10)), "the duel is on both screens");
                Assert.Equal(("RoosterCat", "Ben"), (host.Session!.View.Player.Name, guest.Session!.View.Player.Name));

                // The one who does not choose is told who does.
                Assert.True(Sta.Pump(() => host.Session.IsChoosing && ((DuelScreen)guest.Content).InfoText == "Waiting for RoosterCat to choose."
                    || guest.Session.IsChoosing && ((DuelScreen)host.Content).InfoText == "Waiting for Ben to choose.", TimeSpan.FromSeconds(20)), "one waits for the other");

                var driver = Driver(host, guest);
                Assert.True(Sta.Pump(() => host.Content is EndScreen && guest.Content is EndScreen, TimeSpan.FromSeconds(100)), "the duel ends on both screens");
                driver.Stop();
                foreach (var w in new[] { host, guest })
                    Press(w, "BackToLobby");
                Page<LobbyScreen>(host);
                Page<LobbyScreen>(guest);
            }

            var (mine, theirs) = (host.Player!.Duels, guest.Player!.Duels);
            Assert.Equal(2, mine.Count);
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal((OpponentKind.People, "Ben"), (mine[i].Opponent, mine[i].PeopleAgainst.Single()));
                Assert.Equal("RoosterCat", theirs[i].PeopleAgainst.Single());
                Assert.Equal(mine[i].Rounds, theirs[i].Rounds);
                Assert.Equal(mine[i].Result, theirs[i].Result switch { DuelResult.Won => DuelResult.Lost, DuelResult.Lost => DuelResult.Won, var r => r });
            }

            // The host leaves: Back to the modes page, then Back again closes the lobby (D2); the guest is told why the lobby is gone.
            Press(host, "Back");
            Press(host, "Back");
            Assert.True(Sta.Pump(() => guest.Content is OthersPage { Problem: "The host closed the lobby." }, TimeSpan.FromSeconds(10)), "Ben hears of it");
            host.SaveAndClose();
            guest.SaveAndClose();
        });
    }

    [Fact]
    public void When_the_other_window_closes_in_a_duel_this_one_wins_and_hears_of_the_lobby_afterwards()
    {
        Sta.Run(() =>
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
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, TimeSpan.FromSeconds(10)));
            Press(guest, "Ready");
            Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Everybody is ready.", TimeSpan.FromSeconds(10)));
            Press(host, "StartDuel");
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, TimeSpan.FromSeconds(10)));

            host.SaveAndClose();
            var driver = Driver(guest);
            Assert.True(Sta.Pump(() => guest.Content is EndScreen, TimeSpan.FromSeconds(20)), "the guest's duel ends");
            driver.Stop();
            Assert.Equal(DuelResult.Won, Assert.Single(guest.Player!.Duels).Result);
            Assert.Equal(DuelResult.Fled, Assert.Single(new PlayerStore(Path.Combine(_root, "one", "players")).Find("RoosterCat")!.Duels).Result);
            Press(guest, "BackToLobby");
            Assert.Equal("The host closed the lobby.", Page<OthersPage>(guest).Problem);
            guest.SaveAndClose();
        });
    }

    [Fact]
    public void The_lobby_chat_and_the_team_chat_beside_the_duel_log()
    {
        // User, 2026-12-05: team and lobby chat. Ben stands with RoosterCat, so the two of them share the team chat.
        Sta.Run(() =>
        {
            var (host, guest) = (Open("one"), Open("two"));
            SignIn(host, "RoosterCat");
            SignIn(guest, "Ben");
            ToOthers(host);
            Press(host, "OpenLobby");
            ToDuelPage(host);
            ((HostLobby)host.Lobby!).SetRules(DuelFormat.PvPAlternating, 2, difficulty: Difficulty.Medium);
            ToOthers(guest);
            Page<OthersPage>(guest).Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
            Press(guest, "Join");
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, TimeSpan.FromSeconds(10)));

            var guestPage = Page<LobbyScreen>(guest);
            Press(guest, "LobbyChat");
            Assert.True(guestPage.ChatOpen);
            guestPage.Chat.Type("hello\tall");
            Press(guest, "ChatLobbySend");
            var hostPage = Page<LobbyScreen>(host);
            Assert.True(Sta.Pump(() => hostPage.Chat.Shown.Count == 1, TimeSpan.FromSeconds(10)), "the host reads it");
            Assert.Equal("Ben: hello all", hostPage.Chat.Shown[0]);
            Assert.Equal("Chat, 1 new", ButtonWords(host, "LobbyChat"));       // not open at the host: one new line
            Press(host, "LobbyChat");
            Assert.Equal("Hide chat", ButtonWords(host, "LobbyChat"));

            guest.Lobby!.PickPlace(new Seat(0, 1));
            Assert.True(Sta.Pump(() => host.Lobby!.State.People.Any(p => p.Name == "Ben" && p.Place == new Seat(0, 1)), TimeSpan.FromSeconds(10)));
            Press(guest, "Ready");
            Assert.True(Sta.Pump(() => Page<LobbyScreen>(host).HintText == "Everybody is ready.", TimeSpan.FromSeconds(10)));
            Press(host, "StartDuel");
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, TimeSpan.FromSeconds(10)));

            var (hostDuel, guestDuel) = ((DuelScreen)host.Content, (DuelScreen)guest.Content);
            Assert.Equal("Log", hostDuel.Log.PageShown);
            Assert.Equal(new[] { "Ben: hello all" }, guestDuel.Log.LobbyChat!.Shown);      // the lobby chat so far is there
            hostDuel.Log.ShowPage("Team");
            hostDuel.Log.TeamChat!.Type("I shield you");
            hostDuel.Log.TeamChat.Send();
            Assert.True(Sta.Pump(() => guestDuel.Log.TeamChat!.Shown.Count == 1, TimeSpan.FromSeconds(10)), "Ben reads the team chat");
            Assert.Equal("RoosterCat: I shield you", guestDuel.Log.TeamChat!.Shown[0]);
            Assert.Equal("Team 1", Sta.Descendants(guestDuel.Log).OfType<StartScreen.PickButton>().Single(t => AutomationProperties.GetAutomationId(t) == "TabTeam").Text);

            // A key typed in the chat box is a letter, not a key of the duel (L would hide the log).
            Sta.Layout(guestDuel, 1600, 900);
            string? toggle = ButtonWords(guest, "LogToggle");
            using (var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("keys") { WindowStyle = 0, Width = 10, Height = 10 }))
                guestDuel.Log.TeamChat.Box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, System.Windows.Input.Key.L) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Assert.Equal(toggle, ButtonWords(guest, "LogToggle"));
            host.SaveAndClose();
            guest.SaveAndClose();
        });
    }

    [Fact]
    public void A_duel_is_saved_as_a_replay_watched_again_and_deleted()
    {
        // User, 2026-12-05: save replays and play them back.
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "RoosterCat");
            Press(window, "EnterDuel");
            var driver = Driver(window);
            Assert.True(Sta.Pump(() => window.Content is EndScreen, TimeSpan.FromSeconds(90)), "the duel ends");
            driver.Stop();
            Press(window, "SaveReplay");
            Assert.Equal("Saved", ButtonWords(window, "SaveReplay"));
            Press(window, "ChangeWizards");
            Press(window, "Replays");
            Assert.Equal(1, Page<ReplaysPage>(window).Count);
            Press(window, "WatchReplay0");
            Assert.True(window.Replaying);
            Assert.True(window.Session!.IsWatching);
            Assert.True(Sta.Pump(() => window.Content is ReplaysPage, TimeSpan.FromSeconds(90)), "the replay plays to its end");
            Sketch.Answer = _ => true;
            try { Press(window, "DeleteReplay0"); }
            finally { Sketch.Answer = null; }
            Assert.Equal(0, Page<ReplaysPage>(window).Count);
            window.SaveAndClose();
        });
    }

    [Fact]
    public void Joining_nobody_shows_the_reason_and_can_be_tried_again()
    {
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "Ben");
            ToOthers(window);
            Page<OthersPage>(window).Address = "no good";
            Press(window, "Join");
            Assert.Contains("Type the address", Page<OthersPage>(window).Problem);
            Page<OthersPage>(window).Address = "127.0.0.1:9";
            Press(window, "Join");
            Assert.True(Sta.Pump(() => Page<OthersPage>(window).Problem.StartsWith("Nobody answers"), TimeSpan.FromSeconds(20)));
            Press(window, "Join");                                   // enabled again
            Press(window, "Back");                                   // and leaving while it tries
            Page<TitleScreen>(window);
            Sta.Pump(() => false, TimeSpan.FromSeconds(3));
            Page<TitleScreen>(window);
            Assert.Equal("127.0.0.1:9", Settings.Load(Path.Combine(_root, "here")).LastAddress);
            window.SaveAndClose();
        });
    }

    [Fact]
    public void The_level_is_picked_on_the_start_screen_and_by_the_host_for_everybody()
    {
        Sta.Run(() =>
        {
            var (host, guest) = (Open("one"), Open("two"));
            SignIn(host, "RoosterCat");
            SignIn(guest, "Ben");
            Assert.Equal(50, Page<StartScreen>(host).Choices().Level);
            TapOn(host, "LevelHigher");
            TapOn(host, "LevelHigher");
            TapOn(host, "LevelLower");
            Assert.Equal(60, Page<StartScreen>(host).Choices().Level);

            ToOthers(host);
            Press(host, "OpenLobby");
            ToDuelPage(host);
            ToOthers(guest);
            Page<OthersPage>(guest).Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
            Press(guest, "Join");
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, TimeSpan.FromSeconds(10)));
            TapOn(host, "LevelHigher");
            int level = host.Lobby!.State.Level;
            Assert.True(Sta.Pump(() => guest.Lobby!.State.Level == level && level != 50, TimeSpan.FromSeconds(10)), $"{level}");
            Sta.Pump(() => false, ScreenFollows);
            var page = Page<LobbyScreen>(guest);
            Assert.Contains(Sta.Words(page), b => b.Contains($"evel {level}"));
            Assert.DoesNotContain(Sta.Descendants(page).OfType<StartScreen.LevelPick>(), p => p.IsVisible);
            guest.SaveAndClose();
            host.SaveAndClose();
        });
    }

    [Fact]
    public void A_draft_tournament_opens_packs_builds_a_deck_out_of_them_and_plays_with_it()
    {
        Sta.Run(() =>
        {
            Sketch.Answer = _ => true;                 // "Are you sure?" on Done is auto-confirmed (item 7a); it is tested on its own below
            var window = Open();
            SignIn(window, "RoosterCat");
            ToTournament(window);
            TapOn(window, "Players2");
            TapOn(window, "WizardsDraft");
            TapOn(window, "PacksLower");
            TapOn(window, "PacksLower");               // 6 to 4
            TapOn(window, "PackSchoolice");
            var lobby = (HostLobby)window.Lobby!;
            var draft = lobby.State.Tournament!.Draft!;
            Assert.Equal(4, draft.Packs);
            Assert.Contains(new PackKind(PackTheme.School, "ice", lobby.State.Level), draft.Kinds);

            // The packs stay shut until everybody is draft-ready (item 7); alone, that is just this one ready-up.
            Assert.True(ShowsButton(window, "DraftReady"), "the draft-ready button shows");
            Press(window, "DraftReady");
            Assert.True(Sta.Pump(() => lobby.State.DraftStartUtc is not null, TimeSpan.FromSeconds(5)), "the packs open once ready");
            Assert.True(ShowsButton(window, "OpenPacks"), "the open-packs button shows");
            Press(window, "OpenPacks");
            var page = Page<DraftPage>(window);
            Assert.Equal(4, page.Work.Packs.Count);
            TapOn(window, "DraftSchoolice");
            var editor = Page<DraftPage>(window).Editor!;
            Assert.Contains("left", editor.Clock);
            foreach (var spell in page.Work.Pool.Keys.Select(id => ArcanaDuel.Content.SampleContent.StarterPack.Spell(id)).Where(s => s.SchoolId == "ice"))
                for (int i = 0; i < 3; i++) editor.Click(spell);
            Press(window, "Done");
            Page<DraftPage>(window);
            Press(window, "DraftDone");
            var deck = page.Work.Deck!;
            Assert.Equal("ice", deck.School);
            Assert.True(Draft.Fits(deck, page.Work.Pool));
            Page<TournamentScreen>(window);

            Press(window, "TournamentGo");
            Sta.Pump(() => false, ScreenFollows);
            Assert.Equal(new[] { "ice" }, lobby.State.Standing!.Find(lobby.MyId)!.Schools);
            var driver = Driver(window);
            Press(window, "TournamentGo");
            Assert.True(Sta.Pump(() => window.Content is DuelScreen, TimeSpan.FromSeconds(20)));
            Assert.Equal(deck, window.Session!.Plan.SideA.Concat(window.Session.Plan.SideB).Single(s => s.Person == "RoosterCat").Deck);
            driver.Stop();
            window.Close();
        });
    }

    [Fact]
    public void A_draft_deck_started_as_fire_and_filled_with_death_cards_can_become_a_death_wizard()
    {
        // The user, 2026-12-05: they picked cards, the game said fire, and a death and balance deck entered as fire.
        Sta.Run(() =>
        {
            Sketch.Answer = _ => true;                 // "Are you sure?" on Done is auto-confirmed (item 7a)
            var window = Open();
            SignIn(window, "RoosterCat");
            ToTournament(window);
            TapOn(window, "Players2");
            TapOn(window, "WizardsDraft");
            TapOn(window, "PacksHigher");
            TapOn(window, "PacksHigher");              // 6 to 8
            foreach (var school in new[] { "death", "balance" }) TapOn(window, $"PackSchool{school}");
            var lobby = (HostLobby)window.Lobby!;

            Assert.True(ShowsButton(window, "DraftReady"), "the draft-ready button shows");
            Press(window, "DraftReady");                      // ready up so the packs open (item 7)
            Assert.True(Sta.Pump(() => lobby.State.DraftStartUtc is not null, TimeSpan.FromSeconds(5)), "the packs open once ready");
            Assert.True(ShowsButton(window, "OpenPacks"), "the open-packs button shows");
            Press(window, "OpenPacks");
            var page = Page<DraftPage>(window);
            TapOn(window, "DraftSchoolfire");                 // the first button
            var editor = Page<DraftPage>(window).Editor!;
            var pack = ArcanaDuel.Content.SampleContent.StarterPack;
            foreach (var spell in page.Work.Pool.Keys.Select(pack.Spell).Where(s => s.SchoolId is "death" or "balance"))
                for (int i = 0; i < 3; i++) editor.Click(spell);
            Assert.StartsWith("Your wizard: Fire.", Sta.Words(editor).First(t => t.StartsWith("Your wizard", StringComparison.Ordinal)));
            int cards = DeckRules.Count(editor.Deck, false);

            TapOn(window, "WizardSchooldeath");
            Assert.Equal("death", editor.Deck.School);
            Assert.Equal(cards, DeckRules.Count(editor.Deck, false));      // no card is lost
            Assert.Contains(Sta.Words(editor), t => t.StartsWith("Your wizard: Death.", StringComparison.Ordinal));
            Press(window, "Done");
            Page<DraftPage>(window);
            TapOn(window, "DraftSchoolbalance");               // on the packs page too, the cards stay
            Assert.Equal(("balance", cards), (page.Work.Deck!.School, DeckRules.Count(page.Work.Deck, false)));
            TapOn(window, "WizardSchooldeath");
            Press(window, "Done");
            Press(window, "DraftDone");
            Assert.Equal("death", page.Work.Deck!.School);
            Page<TournamentScreen>(window);
            Press(window, "TournamentGo");
            Sta.Pump(() => false, ScreenFollows);
            Assert.Equal(new[] { "death" }, lobby.State.Standing!.Find(lobby.MyId)!.Schools);
            window.Close();
        });
    }

    [Fact]
    public void In_a_draft_everybody_may_pick_their_packs_sees_them_and_tears_them_open()
    {
        // The user, 2026-12-05: pictures of the packs with five cards to preview, any number of packs, players pick, torn open on a stack.
        Sta.Run(() =>
        {
            Sketch.Answer = _ => true;                 // "Are you sure?" on Done is auto-confirmed (item 7a)
            var window = Open();
            SignIn(window, "RoosterCat");
            ToTournament(window);
            TapOn(window, "Players2");
            TapOn(window, "WizardsDraft");
            TapOn(window, "PacksLower");
            TapOn(window, "PacksLower");
            TapOn(window, "PacksLower");                 // 6 to 3, a number that was no choice before
            TapOn(window, "PackSchoolice");
            TapOn(window, "PacksPicked");
            var lobby = (HostLobby)window.Lobby!;
            var draft = lobby.State.Tournament!.Draft!;
            Assert.Equal((3, true), (draft.Packs, draft.PlayersPick));
            // A fixed seed (the one the screen makes is Random.Shared's, and with it three ice packs hold 12 ice cards or more only most of the time).
            // With seed 1 the packs RoosterCat opens below hold 12 or more ice cards: the bound at the end is the old one.
            lobby.SetTournament(lobby.State.Tournament! with { Draft = draft with { Seed = 1 } });
            Assert.Equal(1, lobby.State.Tournament!.Draft!.Seed);

            var page = Page<TournamentScreen>(window);
            // Before anyone opens, the button readies you up (item 7); it is disabled until you have picked every pack.
            var ready = Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "DraftReady");
            Assert.False(ready.IsEnabled);                                      // nothing picked yet
            Assert.DoesNotContain(Sta.Descendants(page).OfType<FrameworkElement>(), b => AutomationProperties.GetAutomationId(b) == "OpenPacks");
            var ice = new PackKind(PackTheme.School, "ice", lobby.State.Level);
            TapOn(window, "TakePackSchoolice");
            TapOn(window, "TakePackSchoolice");
            TapOn(window, "TakePackMinion");
            TapOn(window, "MyPack2");                                            // put the minion pack back
            TapOn(window, "TakePackSchoolice");
            Assert.Equal(new[] { ice, ice, ice }, Assert.Single(lobby.MyWizards).Packs);
            var mine = Sta.Descendants(Page<TournamentScreen>(window)).OfType<PackArt>().Where(a => AutomationProperties.GetAutomationId(a).StartsWith("MyPack", StringComparison.Ordinal)).ToArray();
            Assert.Equal(3, mine.Length);
            Assert.All(mine, a => Assert.Equal(ice, a.Kind));
            var preview = PackArt.Preview(lobby.Cards, ice, lobby.State.Level);
            Sta.Layout(preview, 900, 600);
            Assert.Equal(5, Sta.Descendants(preview).OfType<CardControl>().Count());

            // All three packs picked: ready up (item 7), and alone that opens the packs for the one player.
            Assert.True(ShowsButton(window, "DraftReady"), "the draft-ready button is enabled once all packs are picked");
            Press(window, "DraftReady");
            Assert.True(Sta.Pump(() => lobby.State.DraftStartUtc is not null, TimeSpan.FromSeconds(5)), "the packs open once ready");
            Assert.True(ShowsButton(window, "OpenPacks"), "the open-packs button shows");
            Press(window, "OpenPacks");
            var draftPage = Page<DraftPage>(window);
            Assert.NotNull(draftPage.Rip);                                       // the packs are torn open
            Assert.Equal(new[] { ice, ice, ice }, draftPage.Work.Kinds);
            Assert.True(draftPage.Work.Pool.Where(p => lobby.Cards.Spell(p.Key).SchoolId == "ice").Sum(p => p.Value) >= 12);
            Assert.True(Sta.Pump(() => draftPage.Rip is null, TimeSpan.FromSeconds(PackRip.Seconds + 2)));   // and it ends by itself
            Press(window, "Back");
            Assert.DoesNotContain(Sta.Descendants(Page<TournamentScreen>(window)).OfType<PackArt>(), a => AutomationProperties.GetAutomationId(a).StartsWith("TakePack", StringComparison.Ordinal));   // the picks are fixed once opened
            Press(window, "OpenPacks");
            Assert.Null(Page<DraftPage>(window).Rip);                            // only once
            // No deck yet: the button says "Create deck" and opens the editor (FIX 1); it does not build one and leave.
            Assert.Equal("Create deck", ButtonWords(window, "DraftDone"));
            Press(window, "DraftDone");
            Assert.False(draftPage.Work.Done);
            var editor = Assert.IsType<DeckEditor>(Page<DraftPage>(window).Editor);
            Assert.Empty(editor.Deck.Cards);
            FillUntilPlayable(editor, draftPage.Work, lobby);
            Press(window, "Done");
            Page<DraftPage>(window);
            Assert.Equal("Done, enter with this deck", ButtonWords(window, "DraftDone"));
            Press(window, "DraftDone");
            Press(window, "TournamentGo");
            Sta.Pump(() => false, ScreenFollows);
            var built = draftPage.Work.Deck!;
            Assert.Equal(editor.Deck, built);                                    // the deck they built is the one they enter with
            Assert.True(Draft.Fits(built, draftPage.Work.Pool));
            Assert.NotNull(lobby.State.Standing);
            window.Close();
        });
    }

    /// <summary>Item BK: once the tournament is on (rules locked), the host's own "Sandbox Options" board opens read-only, not only
    /// ignored by the host code. Control: the existing non-locked host test shows the same board editable.</summary>
    [Fact]
    public void While_the_tournament_is_on_the_host_sandbox_options_open_read_only()
    {
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "RoosterCat");
            ToTournament(window);
            Page<TournamentScreen>(window);
            TapOn(window, "Players4");
            TapOn(window, "Lives3");
            TapOn(window, "TournamentEasy");
            Page<TournamentScreen>(window);
            TapOn(window, "Wizard1Fire");
            TapOn(window, "Wizard2Storm");
            TapOn(window, "Wizard3Random");
            var lobby = (HostLobby)window.Lobby!;

            // Before the tournament starts, the host edits them.
            Press(window, "LobbySandboxOptions");
            Assert.False(Page<RulesPage>(window).IsReadOnly);
            Press(window, "Back");
            Page<TournamentScreen>(window);

            // Starting the tournament locks the rules (Standing set, not over); the window stays on the lobby until a round is started.
            Press(window, "TournamentGo");
            Page<TournamentScreen>(window);
            Assert.True(lobby.State.RulesLocked, "the tournament is on, so the rules are locked");

            Press(window, "LobbySandboxOptions");
            Assert.True(Page<RulesPage>(window).IsReadOnly, "the host's board is read-only while the rules are locked");
            window.Close();
        });
    }

    [Fact]
    public void A_tournament_alone_is_set_up_fought_to_its_end_and_counted_once()
    {
        Sta.Run(() =>
        {
            var window = Open();
            SignIn(window, "RoosterCat");
            ToTournament(window);
            Page<TournamentScreen>(window);
            TapOn(window, "Players4");
            TapOn(window, "Lives3");
            TapOn(window, "TournamentEasy");
            Page<TournamentScreen>(window);
            TapOn(window, "Wizard1Fire");
            TapOn(window, "Wizard2Storm");
            TapOn(window, "Wizard3Random");
            var lobby = (HostLobby)window.Lobby!;
            Assert.True(lobby.IsAlone);
            Assert.Equal((2, Difficulty.Easy, new TournamentRules(3, false)), (lobby.State.SideSize, lobby.State.Difficulty, lobby.State.Tournament));
            Press(window, "TournamentGo");
            Sta.Pump(() => false, ScreenFollows);
            Assert.Equal(4, lobby.State.Standing!.Entrants.Count);
            Assert.Equal(new[] { "fire", "storm" }, lobby.State.Standing.Find(lobby.MyId)!.Schools.Take(2));

            int duels = 0;
            var driver = Driver(window);
            for (int round = 1; !lobby.State.Standing.IsOver && round < 20; round++)
            {
                Assert.True(Sta.Pump(() => lobby.State.Standing.IsOver || lobby.State.WhyNotNextRound() is null, TimeSpan.FromSeconds(120)), lobby.State.WhyNotNextRound());
                if (lobby.State.Standing.IsOver) break;
                Sta.Pump(() => false, ScreenFollows);
                Press(window, "TournamentGo");
                Assert.Equal(round, lobby.State.Standing.Round);
                Sta.Pump(() => window.Content is DuelScreen or EndScreen, TimeSpan.FromMilliseconds(400));
                if (window.Content is not (DuelScreen or EndScreen)) continue;      // no duel for me in this round
                Assert.True(Sta.Pump(() => window.Content is EndScreen, TimeSpan.FromSeconds(100)), "the duel ends");
                duels++;
                Press(window, "BackToLobby");
                Page<TournamentScreen>(window);
                // The other match of this round (the computers') runs on a background thread, so whether it is still live (a Watch button) or
                // already finished ("finished", no Watch button) when I am back at the lobby is a race — this flow does not assert on it. Item 10's
                // finished-vs-running Watchable panel is covered deterministically by FinishedDuelLobbyTests; live-watch by WatchCatchUpTests and
                // A_duel_is_saved_as_a_replay_watched_again_and_deleted.
            }
            driver.Stop();
            var standing = lobby.State.Standing!;
            Assert.True(standing.IsOver);
            Sta.Pump(() => false, ScreenFollows);
            Page<TournamentScreen>(window);
            Assert.Contains(Sta.Words((DependencyObject)window.Content), t => t.Contains("the tournament!"));
            var me = standing.Find(lobby.MyId)!;
            Assert.Equal(duels, me.Won + me.Lost);
            Assert.Equal(duels, window.Player!.Duels.Count);
            var record = Assert.Single(window.Player.Tournaments!);
            Assert.Equal((me.Place, 4, 3, false), (record.Place, record.Entrants, record.Lives, record.RandomWizards));

            // A new one can be set up at once, and what was picked is still there after leaving.
            Press(window, "TournamentGo");
            Assert.Null(lobby.State.Standing);
            Press(window, "Back");                       // a tournament alone: Back is the modes page
            Page<ModesPage>(window);
            ToTournament(window);
            Assert.Equal(new[] { "fire", "storm", null }, Page<TournamentScreen>(window).Schools);
            Assert.Equal(new TournamentRules(3, false), window.Lobby!.State.Tournament);
            Assert.Single(window.Player.Tournaments!);
            window.SaveAndClose();
        });
    }

    [Fact]
    public void A_host_switches_to_a_tournament_and_the_guest_follows_and_both_fight_it_out()
    {
        Sta.Run(() =>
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
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, TimeSpan.FromSeconds(10)));

            Page<LobbyScreen>(host);
            HostGoes(host, "tournament");
            Assert.True(Sta.Pump(() => host.Content is TournamentScreen && guest.Content is TournamentScreen, TimeSpan.FromSeconds(10)), "both see the tournament");
            HostGoes(host, "duel");
            Assert.True(Sta.Pump(() => host.Content is LobbyScreen && guest.Content is LobbyScreen, TimeSpan.FromSeconds(10)), "and back");
            HostGoes(host, "tournament");
            Assert.True(Sta.Pump(() => host.Content is TournamentScreen && guest.Content is TournamentScreen, TimeSpan.FromSeconds(10)));
            TapOn(host, "Players2");
            TapOn(host, "WizardsRandom");
            Assert.True(Sta.Pump(() => guest.Lobby!.State is { SideSize: 1, Tournament.RandomWizards: true }, TimeSpan.FromSeconds(10)));
            Press(guest, "TournamentGo");
            Assert.True(Sta.Pump(() => Page<TournamentScreen>(host).HintText == "Everybody is ready.", TimeSpan.FromSeconds(10)), Page<TournamentScreen>(host).HintText);
            Press(host, "TournamentGo");
            Sta.Pump(() => false, ScreenFollows);
            Press(host, "TournamentGo");
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, TimeSpan.FromSeconds(10)), "the duel is on both screens");
            var driver = Driver(host, guest);
            Assert.True(Sta.Pump(() => host.Content is EndScreen && guest.Content is EndScreen, TimeSpan.FromSeconds(100)), "the duel ends on both screens");
            driver.Stop();
            Press(host, "BackToLobby");
            Press(guest, "BackToLobby");
            Assert.True(Sta.Pump(() => guest.Lobby!.State.Standing is { IsOver: true } && host.Lobby!.State.Standing is { IsOver: true }, TimeSpan.FromSeconds(10)));
            Sta.Pump(() => false, ScreenFollows);
            Assert.Equal(new[] { 1, 2 }, new[] { host, guest }.Select(w => Assert.Single(w.Player!.Tournaments!).Place).Order());
            guest.SaveAndClose();
            host.SaveAndClose();
        });
    }

    [Fact]
    public void A_guest_clicks_Create_deck_builds_their_own_deck_from_their_own_packs_and_fights_the_duel_with_it()
    {
        // FIX 1: "Create deck" opens the deck editor for whoever clicks it, host or guest, over THEIR OWN packs; the deck built there is the deck of their duels.
        Sta.Run(() =>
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
            Assert.True(Sta.Pump(() => guest.Content is LobbyScreen, TimeSpan.FromSeconds(10)));

            Page<LobbyScreen>(host);
            HostGoes(host, "tournament");
            Assert.True(Sta.Pump(() => host.Content is TournamentScreen && guest.Content is TournamentScreen, TimeSpan.FromSeconds(10)), "both see the tournament");
            TapOn(host, "Players2");
            TapOn(host, "WizardsDraft");
            Assert.True(Sta.Pump(() => guest.Lobby!.State is { SideSize: 1, Tournament.Draft: not null }, TimeSpan.FromSeconds(10)), "the guest hears of the draft");
            Sketch.Answer = _ => true;                 // "Are you sure?" on Done is auto-confirmed (item 7a)
            var rules = guest.Lobby!.State.Tournament!.Draft!;
            var state = guest.Lobby.State;
            var pack = ArcanaDuel.Content.SampleContent.StarterPack;
            var benPool = Draft.Pool(Draft.Open(pack, rules, "Ben", state.Level));
            var merlinPool = Draft.Pool(Draft.Open(pack, rules, "RoosterCat", state.Level));
            string onlyHosts = merlinPool.Keys.OrderBy(k => k, StringComparer.Ordinal).First(id => !benPool.ContainsKey(id));      // the control: a card the host has and the guest has not

            // The packs open for everybody at once once both are draft-ready (item 7): nobody picks here, so both can ready up straight away.
            Sta.Pump(() => false, ScreenFollows);
            Assert.True(ShowsButton(guest, "DraftReady") && ShowsButton(host, "DraftReady"), "both see the draft-ready button");
            Press(guest, "DraftReady");
            Press(host, "DraftReady");
            Assert.True(Sta.Pump(() => guest.Lobby!.State.DraftStartUtc is not null && host.Lobby!.State.DraftStartUtc is not null, TimeSpan.FromSeconds(10)),
                "both ready: the packs open for both");

            // The GUEST opens their packs and clicks the primary button: the editor opens (nothing is built, nobody leaves), over Ben's packs.
            Sta.Pump(() => false, ScreenFollows);
            Assert.True(ShowsButton(guest, "OpenPacks"), "the open-packs button shows for the guest");
            Press(guest, "OpenPacks");
            var page = Page<DraftPage>(guest);
            Assert.Equal(benPool.OrderBy(p => p.Key, StringComparer.Ordinal), page.Work.Pool.OrderBy(p => p.Key, StringComparer.Ordinal));
            Assert.True(Sta.Pump(() => page.Rip is null, TimeSpan.FromSeconds(PackRip.Seconds + 2)));
            Assert.Equal("Create deck", ButtonWords(guest, "DraftDone"));
            Press(guest, "DraftDone");
            Assert.False(page.Work.Done);
            var editor = Assert.IsType<DeckEditor>(Page<DraftPage>(guest).Editor);
            Assert.Empty(editor.Deck.Cards);
            Assert.Equal(Draft.BestSchool(pack, benPool), editor.Deck.School);

            // The editor holds the guest's pool: a card that only the host got is refused.
            editor.Click(pack.Spell(onlyHosts));
            Assert.Empty(editor.Deck.Cards);

            FillUntilPlayable(editor, page.Work, guest.Lobby);
            var built = editor.Deck;
            Assert.True(Draft.Fits(built, benPool));
            var autoBuilt = Draft.Build(pack, benPool, built.School, state.Format, state.Level, "Ben's draft");
            Assert.NotEqual(built.Cards.Select(c => (c.SpellId, c.Copies)), autoBuilt.Cards.Select(c => (c.SpellId, c.Copies)));    // the control: this is not the deck that is built for a player with none
            Press(guest, "Done");
            Page<DraftPage>(guest);
            Assert.Equal("Done, enter with this deck", ButtonWords(guest, "DraftDone"));
            Press(guest, "DraftDone");
            Page<TournamentScreen>(guest);

            // The host says something (the guest says they are ready): the guest reads a NEW lobby state, with a new list of kinds in the draft rules.
            Press(guest, "TournamentGo");
            Assert.True(Sta.Pump(() => Page<TournamentScreen>(host).HintText == "Everybody is ready.", TimeSpan.FromSeconds(10)), Page<TournamentScreen>(host).HintText);
            Assert.NotSame(rules.Kinds, guest.Lobby!.State.Tournament!.Draft!.Kinds);        // the premise, measured: it is another list
            Assert.Equal(rules, guest.Lobby.State.Tournament.Draft);                          // with the same rules in it

            // The guest looks at their packs and deck again: the SAME draft, the deck they built still there — but locked now (item 7a), so it
            // can no longer be edited. (Item 6: nothing is lost and the packs are not torn open again.)
            Sta.Pump(() => false, ScreenFollows);
            Press(guest, "OpenPacks");
            var again = Page<DraftPage>(guest);
            Assert.True(Sta.Pump(() => Page<TournamentScreen>(host).HintText != "Everybody is ready.", TimeSpan.FromSeconds(10)), "opening the draft makes the guest not ready");
            Assert.Same(page.Work, again.Work);                                               // not a new draft (a new one has no deck and starts its clock again)
            Assert.Null(again.Rip);                                                           // the packs are not torn open a second time
            Assert.True(again.Work.Done);                                                     // the draft is locked after Done
            Assert.Equal(built.Cards.Select(c => (c.SpellId, c.Copies)), again.Work.Deck!.Cards.Select(c => (c.SpellId, c.Copies)));
            Assert.DoesNotContain(Sta.Descendants(again).OfType<ButtonBase>(),
                b => AutomationProperties.GetAutomationId(b) is "DraftDone" or "DraftEdit");  // locked: no Done and no edit button
            Press(guest, "Back");
            Page<TournamentScreen>(guest);

            // Ready; the host (who built nothing) starts the tournament and the round. Ben fights with the locked deck he built.
            Press(guest, "TournamentGo");
            Assert.True(Sta.Pump(() => Page<TournamentScreen>(host).HintText == "Everybody is ready.", TimeSpan.FromSeconds(10)), Page<TournamentScreen>(host).HintText);
            Press(host, "TournamentGo");
            Sta.Pump(() => false, ScreenFollows);
            Press(host, "TournamentGo");
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, TimeSpan.FromSeconds(10)), "the duel is on both screens");

            // The deck Ben fights with, on Ben's computer and on the host's, is the deck Ben built.
            foreach (var plan in new[] { guest.Session!.Plan, host.Session!.Plan })
            {
                var ben = plan.SideA.Concat(plan.SideB).Single(s => s.Person == "Ben").Deck!;
                Assert.Equal(built.School, ben.School);
                Assert.Equal(built.Cards.Select(c => (c.SpellId, c.Copies)), ben.Cards.Select(c => (c.SpellId, c.Copies)));
                Assert.NotEqual(autoBuilt.Cards.Select(c => (c.SpellId, c.Copies)), ben.Cards.Select(c => (c.SpellId, c.Copies)));
                // The host built none: their deck is the one built out of their own packs (the fallback stays).
                var merlin = plan.SideA.Concat(plan.SideB).Single(s => s.Person == "RoosterCat").Deck!;
                Assert.True(Draft.Fits(merlin, merlinPool));
                Assert.True(DeckRules.CanBePlayed(pack, merlin, state.Format, state.Level));
            }
            guest.SaveAndClose();
            host.SaveAndClose();
        });
    }

    /// <summary>Pumps until an enabled button with this id shows on the window, so a test waits for the screen to follow a lobby change.</summary>
    private static bool ShowsButton(MainWindow window, string id) => Sta.Pump(() =>
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        return Sta.Descendants(page).OfType<FrameworkElement>().Any(b => AutomationProperties.GetAutomationId(b) == id && b.IsEnabled);
    }, TimeSpan.FromSeconds(5));

    private static void ClickById(FrameworkElement page, string id)
    {
        Sta.Layout(page, 1280, 720);
        var button = Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    [Fact]
    public void The_hosts_scroll_position_in_the_tournament_screen_survives_a_lobby_change()
    {
        // User, 0.8.4.1, item 5: on the host's screen a lobby event (a guest's move, a rule flip) rebuilt the page and threw the scroll back to
        // the top. The page now keeps its one ScrollViewer across refreshes.
        Sta.Run(() =>
        {
            using var _ = Sta.OldLook();                 // a page of the new look is fitted to the window and does not scroll
            var window = Open();
            SignIn(window, "RoosterCat");
            ToTournament(window);
            TapOn(window, "Lives3");                         // three wizard rows: the page is tall
            var screen = Page<TournamentScreen>(window);
            Sta.Layout(screen, 1280, 240);                   // short, so the rules, wizards and players overflow and it scrolls
            Assert.Equal(0, screen.ScrollOffset);
            screen.ScrollTo(90);
            Sta.Layout(screen, 1280, 240);
            double at = screen.ScrollOffset;
            Assert.True(at > 0, "the page is tall enough to scroll");    // the control: scrolling really moved it, so the check below means something
            // A lobby change rebuilds the Before() page (Refresh): the offset must not jump back to 0. 0.8.4.3 (E6 W5): the rules board gained the "People in a team" row, so the page is
            // 32 px taller and TapOn's own 1280x720 layout now clamps the offset (the page scrolls a little at 720 where it did not before); the board is tapped where it stands, at the short size, instead.
            Tap(Sta.Descendants(screen).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "TournamentEasy"));
            Sta.Pump(() => false, ScreenFollows);
            Sta.Layout(screen, 1280, 240);
            Assert.Equal(at, screen.ScrollOffset, 1);
            Assert.True(screen.ScrollOffset > 0);
            window.Close();
        });
    }

    [Fact]
    public void After_building_a_draft_deck_going_Back_and_reopening_keeps_the_same_draft_and_deck()
    {
        // User, 0.8.4.1, item 6: "Back" then "Look at your packs and deck" used to re-open the packs and lose the deck and choices. The window
        // keeps the draft, so reopening shows the same packs (not torn open again) and the built deck.
        Sta.Run(() =>
        {
            Sketch.Answer = _ => true;
            var window = Open();
            SignIn(window, "RoosterCat");
            ToTournament(window);
            TapOn(window, "Players2");
            TapOn(window, "WizardsDraft");
            var lobby = (HostLobby)window.Lobby!;
            Assert.True(ShowsButton(window, "DraftReady"), "the draft-ready button shows");
            Press(window, "DraftReady");
            Assert.True(Sta.Pump(() => lobby.State.DraftStartUtc is not null, TimeSpan.FromSeconds(5)), "the packs open once ready");
            Assert.True(ShowsButton(window, "OpenPacks"), "the open-packs button shows");
            Press(window, "OpenPacks");
            var page = Page<DraftPage>(window);
            Assert.True(Sta.Pump(() => page.Rip is null, TimeSpan.FromSeconds(PackRip.Seconds + 2)));
            Press(window, "DraftDone");                      // "Create deck" opens the editor over this player's own packs
            var editor = Assert.IsType<DeckEditor>(Page<DraftPage>(window).Editor);
            FillUntilPlayable(editor, page.Work, lobby);
            Press(window, "Done");                           // back to the packs page, the deck built
            var built = page.Work.Deck!;
            Assert.NotNull(built);

            Press(window, "Back");
            Page<TournamentScreen>(window);
            Press(window, "OpenPacks");
            var again = Page<DraftPage>(window);
            Assert.Same(page.Work, again.Work);              // the same draft, not a fresh one (a fresh one has no deck)
            Assert.Null(again.Rip);                          // the packs are not torn open a second time
            Assert.Equal(built.Cards.Select(c => (c.SpellId, c.Copies)), again.Work.Deck!.Cards.Select(c => (c.SpellId, c.Copies)));
            window.Close();
        });
    }

    [Fact]
    public void Done_in_a_draft_asks_are_you_sure_then_locks_the_deck_and_can_turn_the_warning_off()
    {
        // User, 0.8.4.1, item 7a: "Done" shows an "Are you sure?" popup with a "do not show again" box in the same popup; Yes locks the draft deck.
        Sta.Run(() =>
        {
            var pack = ArcanaDuel.Content.SampleContent.StarterPack;
            var rules = new DraftRules(2, 10, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion) }, 7);
            var work = new DraftWork(pack, rules, "RoosterCat", 50, DateTime.UtcNow) { Deck = DeckRules.New("draft.fire", "My draft", "fire") };
            bool turnedOff = false;
            var page = new DraftPage(pack, work, 50, DuelFormat.PvPAlternating, warnOnDone: true, dontWarnAgain: () => turnedOff = true);
            Sta.Layout(page, 1280, 720);

            // Cancel: the popup is shown, but nothing is locked and the warning stays on.
            string? asked = null;
            Sketch.Answer = text => { asked = text; return false; };
            Sketch.AnswerOption = false;
            ClickById(page, "DraftDone");
            Assert.Contains("edit your deck again", asked);
            Assert.False(work.Done);
            Assert.False(turnedOff);

            // Yes, with "do not show again" ticked: the deck locks and the warning is turned off (the control for the cancel above).
            Sketch.Answer = _ => true;
            Sketch.AnswerOption = true;
            ClickById(page, "DraftDone");
            Assert.True(work.Done);
            Assert.True(turnedOff);
        });
    }

    /// <summary>Item 12a(a), final pass: a teammate at another computer picks while the person here is still choosing, and the person here does
    /// nothing. Their pick must show on the teammate's plate on its own (as in the Linux game), not only at the next click here.
    /// RUN control: drop the RefreshPreviews line from <c>DuelScreen.Pump</c>: the plate stays empty and the test fails.</summary>
    [Fact]
    public void A_teammates_pick_shows_on_their_plate_while_the_person_here_chooses_and_clicks_nothing()
    {
        Sta.Run(() =>
        {
            var host = Open("one");
            SignIn(host, "RoosterCat");
            ToOthers(host);
            Press(host, "OpenLobby");
            ToDuelPage(host);
            var lobby = (HostLobby)host.Lobby!;
            Page<LobbyScreen>(host);

            var joining = GuestLobby.Join(ArcanaDuel.Content.SampleContent.StarterPack, $"127.0.0.1:{lobby.Port}", "Ben", "ice");
            Assert.True(Sta.Pump(() => joining.IsCompleted, TimeSpan.FromSeconds(15)), "Ben never joined");
            var (guest, why) = joining.Result;
            Assert.True(guest is not null, why);
            DuelSession? guestSession = null;
            void PumpGuest()
            {
                while (guest!.TryTake() is { } e) if (e is LobbyEvent.DuelStarted d) guestSession = d.Session;
                if (guestSession is { } s) while (s.TryTake() is { } step) s.Finished(step);
            }
            bool Until(Func<bool> done, int seconds) => Sta.Pump(() => { PumpGuest(); return done(); }, TimeSpan.FromSeconds(seconds));

            try
            {
                lobby.SetRules(DuelFormat.PvE, 2, difficulty: Difficulty.Easy);
                Assert.True(Until(() => guest!.State.SideSize == 2, 10), "Ben never got the rules");
                lobby.PickSchool("fire");
                guest!.PickPlace(new Seat(0, 1));
                guest.SetReady(true);
                Assert.True(Until(() => lobby.State.WhyNotStart() is null, 10), lobby.State.WhyNotStart());
                Assert.Null(lobby.StartDuel(61));
                Assert.True(Until(() => host.Content is DuelScreen && guestSession is not null, 20), "the duel never started");

                var screen = Page<DuelScreen>(host);
                var session = host.Session!;
                var mate = new Seat(0, 1);
                CardView? card = null;
                DuelView view = null!;
                for (int round = 0; ; round++)
                {
                    Assert.True(Until(() => session.IsChoosing && guestSession!.IsChoosing, 20), $"both did not get to choose in round {round}");
                    view = guestSession!.View;
                    var seen = view;
                    card = view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant && WhyNot.Cast(seen, c.Id, true) is null)
                        .FirstOrDefault(c => Targeting.For(seen, c) is var o && (!o.NeedsChoice || o.Choices.Count > 0));
                    if (card is not null) break;
                    Assert.True(round < 8, "Ben never had a card to cast");
                    int before = view.Round;
                    session.Pass();                                                        // nothing to cast yet: both pass the round
                    guestSession.Pass();
                    Assert.True(Until(() => guestSession.View.Round > before, 20), "the round never ended");
                }
                Until(() => false, 1);                                                     // the screen has settled into choosing
                Assert.Null(screen.Circle.ChromeOf(mate)?.Chosen);                         // nothing picked yet: nothing on Ben's plate

                var options = Targeting.For(view, card!);
                Assert.True(guestSession.Cast(card!.Id, options.NeedsChoice ? options.Choices[0] : null).Accepted);   // Ben picks; the host here clicks nothing

                Assert.True(Until(() => screen.Circle.ChromeOf(mate)?.Chosen is not null, 10), "Ben's pick never showed on his plate");
                Assert.Equal(card.Spell.Id, screen.Circle.ChromeOf(mate)!.Chosen!.Spell.Id);
                Assert.True(session.IsChoosing);                                           // and the person here is still choosing
            }
            finally
            {
                guest?.Dispose();
                host.SaveAndClose();
            }
        });
    }
}
