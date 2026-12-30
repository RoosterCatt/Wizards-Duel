using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// The roguelike run with others (0.8.4.3, E9, P5b): the lobby page where the host picks Competitive or Co-op, and the pages of both runs, built over real Play sessions and real lobbies on this
/// computer. Every page is also drawn at three window sizes; set <c>WIZARDSDUEL_ROGUE_SHOTS</c> to a folder to have the test write the pictures there.
/// </summary>
public sealed partial class RogueMultiplayerScreenTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-roguemp-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static string Id(DependencyObject e) => AutomationProperties.GetAutomationId(e);
    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject => Sta.Descendants(root).OfType<T>();
    private static string[] Words(DependencyObject root) => Sta.Words(root).Where(t => t.Length > 0).ToArray();
    private static void Tap(UIElement e) => Sta.Tap(e, MouseButton.Left);
    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static HostLobby Host(string name = "Zed")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    private static GuestLobby Guest(HostLobby host, string name, string? school = "storm")
    {
        var task = GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(Sta.Pump(() => task.IsCompleted, Wait), "the guest joined");
        var (lobby, why) = task.Result;
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    // ---------------------------------------------------------------- the lobby page

    [Fact]
    public void The_roguelike_page_lets_the_host_pick_competitive_or_coop_and_start_and_tells_a_guest_what_was_picked() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = Host();
        host.GoTo(LobbyStep.Roguelike);
        var page = new RogueLobbyScreen(host);
        Sta.Layout(page, 1280, 720);

        // Alone: competitive needs two, so Start is off and says why (the same words Play gives the host).
        Assert.Equal(RoguelikeMode.Competitive, page.Mode);
        Assert.False(page.GoButton.IsEnabled);
        Assert.Equal("A competitive run needs at least 2 wizards.", page.HintText);
        Assert.Contains("2 to 8 wizards", page.LimitText);
        // CONTROL: the same lobby in co-op may start (a party of one plays as a solo run), and the limit line changes.
        Tap(All<FrameworkElement>(page).Single(e => Id(e) == "Rogue_Coop"));
        Assert.Equal(RoguelikeMode.Coop, host.State.Roguelike);
        page.Refresh();
        Assert.True(page.GoButton.IsEnabled);
        Assert.Contains("Up to 4 wizards", page.LimitText);

        using var ben = Guest(host, "Ben");
        Assert.True(Sta.Pump(() => host.State.People.Count == 2 && ben.State.Roguelike == RoguelikeMode.Coop, Wait));
        var guestPage = new RogueLobbyScreen(ben);
        Sta.Layout(guestPage, 1280, 720);
        Assert.Equal(RoguelikeMode.Coop, guestPage.Mode);                                  // the guest sees the host's pick
        Assert.False(guestPage.GoButton.IsEnabled);                                        // and cannot start it
        Assert.Contains("Zed", (string)guestPage.GoButton.ToolTip);
        Assert.All(guestPage.ModeButtons, m => Assert.False(m.Pick.IsEnabled));            // nor change it
        page.Refresh();
        Assert.Equal(new[] { "Zed", "Ben" }, page.Players);                                // who plays, in join order
        Sta.Layout(page, 1280, 720);

        // Back to competitive: with two it can start.
        Tap(All<FrameworkElement>(page).Single(e => Id(e) == "Rogue_Competitive"));
        Assert.Equal(RoguelikeMode.Competitive, host.State.Roguelike);
        page.Refresh();
        Assert.True(page.GoButton.IsEnabled);
    });

    [Fact]
    public void A_fifth_wizard_in_a_coop_lobby_is_shown_sitting_the_run_out_and_competitive_takes_them()
    {
        Sta.Run(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            using var host = Host();
            host.GoTo(LobbyStep.Roguelike);
            var guests = new[] { "Ben", "Cleo", "Dov", "Eli" }.Select(n => Guest(host, n)).ToArray();
            try
            {
                Assert.True(Sta.Pump(() => host.State.People.Count == 5, Wait));
                host.SetRoguelike(RoguelikeMode.Coop);
                var page = new RogueLobbyScreen(host);
                Sta.Layout(page, 1280, 720);
                Assert.Equal(new[] { "Zed", "Ben", "Cleo", "Dov" }, page.Players);              // four play
                Assert.Contains(Words(page), w => w.StartsWith("Sitting this run out (1)", StringComparison.Ordinal));
                Assert.Contains(Words(page), w => w == "Eli" || w.StartsWith("Sitting this run out (1): Eli.", StringComparison.Ordinal));
                host.SetRoguelike(RoguelikeMode.Competitive);
                page.Refresh();
                Assert.Equal(5, page.Players.Count);                                           // CONTROL: competitive takes all five, nobody sits out
                Assert.DoesNotContain(Words(page), w => w.StartsWith("Sitting this run out", StringComparison.Ordinal));
            }
            finally { foreach (var g in guests) g.Dispose(); }
        });
    }

    // ---------------------------------------------------------------- the competitive pages

    [Fact]
    public void The_scoreboard_orders_by_points_and_the_wait_page_says_who_has_not_arrived() => Sta.Run(() =>
    {
        var (gate, _) = RogueShots.Contest(1);
        var view = gate.ViewFor(0);
        Assert.Equal(new[] { 2, 3, 4 }, view.Waiting.OrderBy(i => i));
        var page = RogueScreens.Wait(view, 0, "Waiting at the PvP round", "The round starts when every wizard is here.");
        Sta.Layout(page, 1280, 720);
        // Ben has 7 points, RoosterCat 5+3*3=14, Cleo 4+9=13, Odo 6, Wren 3: best first.
        var rows = All<FrameworkElement>(page).Where(b => Id(b).StartsWith("Score_", StringComparison.Ordinal)).Select(b => Id(b)).ToArray();
        Assert.Equal(new[] { "Score_0", "Score_2", "Score_1", "Score_3", "Score_4" }, rows);
        Assert.Contains("At the gate, waiting", Words(page));                                  // two have arrived
        Assert.Equal(3, Words(page).Count(w => w == "Still on the way"));                      // three have not
        // CONTROL: with nobody waiting (a quiet running view), nobody is "still on the way".
        var quiet = RogueScreens.Wait(RogueShots.Contest(0).Contest.ViewFor(0), 0, "x", "y");
        Sta.Layout(quiet, 1280, 720);
        Assert.DoesNotContain("Still on the way", Words(quiet));
    });

    /// <summary>[2026-12-25] Every boon there is can be offered, and the page draws a sign for it: Resist asked for a sign that does not exist, and the game stopped with the first Resist boon in the new look.</summary>
    [Fact]
    public void The_boon_page_draws_every_boon_there_is() => Sta.Run(() =>
    {
        using var look = Sta.NewOne();
        var (award, _) = RogueShots.Contest(2);
        int chooser = RogueShots.Chooser(award);
        var view = award.ViewFor(chooser);
        foreach (var boon in Boons.All)
        {
            var page = RogueScreens.BoonAward(view with { Decisions = view.Decisions.Select(d => d with { Offers = new[] { boon, boon, boon } }).ToArray() }, chooser, (_, _, _) => { });
            Assert.Null(Record.Exception(() => Sta.Layout(page, 1280, 720)));
            Assert.Contains(Boons.Describe(boon), Words(page));
        }
    });

    [Fact]
    public void The_boon_page_offers_three_for_each_decision_and_sends_the_choice_and_a_made_one_is_shut() => Sta.Run(() =>
    {
        var (award, _) = RogueShots.Contest(2);
        int chooser = RogueShots.Chooser(award);
        var view = award.ViewFor(chooser);
        Assert.NotEmpty(view.Decisions);
        var sent = new List<(int Recipient, string Boon, bool Voting)>();
        var page = RogueScreens.BoonAward(view, chooser, (r, b, v) => sent.Add((r, b, v)));
        Sta.Layout(page, 1280, 720);
        var buttons = All<ButtonBase>(page).Where(b => Id(b).StartsWith("Boon_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(view.Decisions.Count * 3, buttons.Length);                                // three offers a decision
        foreach (var d in view.Decisions)
        {
            Assert.Equal(3, d.Offers.Count);
            Assert.All(d.Offers, o => Assert.Contains(Boons.Describe(o), Words(page)));       // every offer shows Play's plain line
        }
        var first = view.Decisions[0];
        var pick = buttons.First(b => Id(b) == $"Boon_{first.Recipient}_{first.Offers[1].Id}");
        Assert.True(pick.IsEnabled);
        Click(pick);
        Assert.Equal((first.Recipient, first.Offers[1].Id, first.Voting), Assert.Single(sent));
        // After the choice is in, Play says it is made and the same page shuts its buttons.
        award.PickBoon(chooser, first.Recipient, first.Offers[1].Id);
        var after = award.ViewFor(chooser);
        if (!first.Voting)
        {
            Assert.True(after.Decisions.First(d => d.Recipient == first.Recipient).Made);
            var shut = RogueScreens.BoonAward(after, chooser, (r, b, v) => sent.Add((r, b, v)));
            Sta.Layout(shut, 1280, 720);
            Assert.All(All<FrameworkElement>(shut).Where(b => Id(b).StartsWith($"Boon_{first.Recipient}_", StringComparison.Ordinal)), b => Assert.False(b.IsEnabled));
            Assert.Equal($"Boon_{first.Recipient}_{first.Offers[1].Id}", Id(Assert.Single(All<FrameworkElement>(shut), b => Sta.Said(b) == "Your choice")));          // and which one was chosen
        }
    });

    [Fact]
    public void The_standings_page_orders_by_the_final_standings_and_names_the_winner() => Sta.Run(() =>
    {
        var (over, _) = RogueShots.Contest(3);
        var view = over.ViewFor(0);
        Assert.Equal(ContestPhase.Over, view.Contest);
        bool back = false;
        var page = RogueScreens.Standings(view, 0, () => back = true);
        Sta.Layout(page, 1280, 720);
        var expected = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed).Select(s => $"Score_{s.Id}").ToArray();
        Assert.Equal(expected, All<FrameworkElement>(page).Where(b => Id(b).StartsWith("Score_", StringComparison.Ordinal)).Select(b => Id(b)));
        Assert.Equal("You won the run!", page.Lead);                                           // RoosterCat has the most points
        Click(All<ButtonBase>(page).Single(b => Id(b) == "StandingsBack"));
        Assert.True(back);
        // CONTROL: seen from another wizard the winner is named instead.
        var other = RogueScreens.Standings(over.ViewFor(1), 1, () => { });
        Assert.Equal("RoosterCat won the run.", other.Lead);
    });

    [Fact]
    public void The_active_boon_is_shown_on_the_map_side_and_none_says_so() => Sta.Run(() =>
    {
        var (running, _) = RogueShots.Contest(0);
        var good = Boons.Good[0];
        var view = running.ViewFor(0) with { MyBoon = good };
        var map = RogueShots.MapWith(view.Me, view, 0, competitive: true);
        Sta.Layout(map, 1280, 720);
        var banner = All<FrameworkElement>(map).Single(b => Id(b) == "ActiveBoon");
        Assert.Contains(good.Name, ArcanaDuel.Art.NewLook.On ? Sta.Said(banner) : AutomationProperties.GetName(banner));
        Assert.Contains(Words(map), w => w.StartsWith(Boons.Describe(good), StringComparison.Ordinal));
        // CONTROL: no boon.
        var none = RogueShots.MapWith(running.ViewFor(0).Me, running.ViewFor(0), 0, competitive: true);
        Sta.Layout(none, 1280, 720);
        if (!ArcanaDuel.Art.NewLook.On) Assert.Equal("No boon", AutomationProperties.GetName(All<FrameworkElement>(none).Single(b => Id(b) == "ActiveBoon")));
        Assert.Contains(Words(none), w => w.Contains("none until the next PvP round", StringComparison.OrdinalIgnoreCase));
    });

    // ---------------------------------------------------------------- the co-op pages

    [Fact]
    public void The_party_shows_every_wizard_and_says_who_is_knocked_out_and_the_node_page_sends_the_players_own_choices() => Sta.Run(() =>
    {
        var coop = RogueShots.CoopView();
        var party = RogueScreens.Party(coop, 0);
        Sta.Layout(party, 400, 600);
        Assert.Equal(3, All<FrameworkElement>(party).Count(b => Id(b).StartsWith("Member_", StringComparison.Ordinal)));
        Assert.Contains(Words(party), w => w.StartsWith("Knocked out", StringComparison.Ordinal));      // Cleo is down
        Assert.Equal("Cleo knocked out", AutomationProperties.GetName(All<FrameworkElement>(party).Single(b => Id(b) == "Member_2")));
        // CONTROL: with nobody down no wizard is called knocked out.
        var well = RogueScreens.Party(coop with { Party = coop.Party.Select(m => m with { Down = false, Health = m.MaxHealth }).ToArray() }, 0);
        Sta.Layout(well, 400, 600);
        Assert.DoesNotContain(Words(well), w => w.StartsWith("Knocked out", StringComparison.Ordinal));

        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var node = Runs.NextNodes(coop.Me)[0];
        var rich = coop.Me with { Gold = 400 };
        CoopNodeState Cards() { var ui = new CoopNodeState(); ui.Tab.Choose("Cards"); return ui; }
        var shop = RogueScreens.CoopNode(coop with { Me = rich, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(rich, node, Pack) }, 0, lobby, Pack, Cards());
        Sta.Layout(shop, 1280, 720);
        var buys = All<FrameworkElement>(shop).Where(b => Id(b).StartsWith("Buy_", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(buys);
        Assert.All(buys, b => Assert.True(b.IsEnabled));                                       // 400 gold buys any shelf card
        Assert.Equal("Move on", Sta.Said(Sta.Part(shop, "NodeLeave")));
        Assert.Equal("Everybody has to press Move on. Still missing: you, Ben and Cleo.", Sta.Said(Sta.Part(shop, "NodeWait")));
        // CONTROL: with no gold nothing can be bought, and a wizard who has pressed Move on waits.
        var poor = coop.Me with { Gold = 0 };
        var broke = RogueScreens.CoopNode(coop with { Me = poor, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(poor, node, Pack), Done = new[] { 0 } }, 0, lobby, Pack, Cards());
        Sta.Layout(broke, 1280, 720);
        Assert.All(All<FrameworkElement>(broke).Where(b => Id(b).StartsWith("Buy_", StringComparison.Ordinal)), b => Assert.False(b.IsEnabled));
        Assert.False(All<FrameworkElement>(broke).Single(b => Id(b) == "NodeLeave").IsEnabled);
    });

    // ---------------------------------------------------------------- every page drawn

    [Fact]
    public void Every_new_page_is_drawn_at_three_window_sizes_and_fits() => Sta.Run(() =>
    {
        string? folder = Environment.GetEnvironmentVariable("WIZARDSDUEL_ROGUE_SHOTS");
        if (folder is not null) Directory.CreateDirectory(folder);
        var names = new List<string>();
        RogueShots.Pages((name, page) =>
        {
            names.Add(name);
            foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
            {
                Sta.Layout(page, w, h);
                Assert.True(page.ActualWidth > 0 && page.ActualHeight > 0, $"{name} at {w}x{h} has a size");
                // Nothing of a board page hangs out of the window: every text block that is on show lies inside it.
                foreach (var t in All<TextBlock>(page).Where(t => t.Text.Length > 0 && t.IsVisible && t.ActualWidth > 0 && t.ActualHeight > 0))
                {
                    var box = t.TransformToAncestor(page).TransformBounds(new Rect(0, 0, t.ActualWidth, t.ActualHeight));
                    if (box.Top > h + 1 && FirstScroll(t) is null) Assert.Fail($"{name} at {w}x{h}: \"{t.Text}\" lies below the window at {box}");
                }
                if (folder is not null) Shots.Save(page, w, h, Path.Combine(folder, $"{name}_{w}x{h}.png"));
            }
        });
        Assert.True(names.Count >= 20, $"only {names.Count} pages: {string.Join(", ", names)}");
        Assert.Equal(names.Count, names.Distinct().Count());
    });

    private static ScrollViewer? FirstScroll(DependencyObject e)
    {
        for (var p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p)) if (p is ScrollViewer s) return s;
        return null;
    }

    // ---------------------------------------------------------------- the window, over real lobbies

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

    private static void Press(MainWindow window, string id)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        var button = All<ButtonBase>(page).Single(b => Id(b) == id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        if (button.Command is RoutedCommand command) command.Execute(button.CommandParameter, button);
        else Click(button);
    }

    private static void TapOn(MainWindow window, string id)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        Tap(All<FrameworkElement>(page).Single(b => Id(b) == id));
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(120));
    }

    private (MainWindow Host, MainWindow Guest) JoinedOnTheRoguelikePage(RoguelikeMode mode)
    {
        var (host, guest) = (Open("one"), Open("two"));
        All<TextBox>(Page<SignInPage>(host)).Single().Text = "RoosterCat";
        Press(host, "SignIn");
        All<TextBox>(Page<SignInPage>(guest)).Single().Text = "Ben";
        Press(guest, "SignIn");
        foreach (var w in new[] { host, guest }) { Press(w, "Menu"); Page<TitleScreen>(w); Press(w, "PlayWithOthers"); Page<OthersPage>(w); }
        Press(host, "OpenLobby");
        Page<ModesPage>(host);
        Page<OthersPage>(guest).Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
        Press(guest, "Join");
        Assert.True(Sta.Pump(() => guest.Content is ModesPage, Wait), "Ben is in the lobby");
        Assert.True(Sta.Pump(() => host.Lobby!.State.People.Count == 2, Wait), "the host sees Ben");
        TapOn(host, "Mode_roguelike");
        Press(host, "ModesGo");
        Assert.True(Sta.Pump(() => host.Content is RogueLobbyScreen && guest.Content is RogueLobbyScreen, Wait), "both are on the roguelike page");
        if (mode == RoguelikeMode.Coop) TapOn(host, "Rogue_Coop");
        Assert.True(Sta.Pump(() => guest.Lobby!.State.Roguelike == mode, Wait));
        return (host, guest);
    }

    [Fact]
    public void A_competitive_run_starts_on_both_windows_and_each_player_gets_their_own_start_pack_then_the_map_with_the_scoreboard()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Competitive);
            try
            {
                Press(host, "StartRun");
                Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait), "each wizard opens with their own start pack");
                Assert.True(host.InMultiRun && guest.InMultiRun);
                Assert.Equal(RoguelikeMode.Competitive, host.MultiView!.Mode);
                Assert.Equal(host.MultiView.Me.Seed, guest.MultiView!.Me.Seed);                     // one shared run seed
                Assert.Null(host.CurrentRun);                                                       // the solo run slot is untouched
                Press(host, "RewardTakeAll");
                Press(guest, "RewardTakeAll");
                var map = Page<RunMapPage>(host);
                var guestMap = Page<RunMapPage>(guest);
                Assert.Equal(2, All<FrameworkElement>(map).Count(b => Id(b).StartsWith("Score_", StringComparison.Ordinal)));      // the live scoreboard is in the side
                Assert.Contains(Words(map), w => w.EndsWith("none until the next PvP round.", StringComparison.OrdinalIgnoreCase));
                Assert.Same(guestMap, guest.Content);
                Assert.False(Directory.Exists(Path.Combine(_root, "one", "players")) && Directory.EnumerateFiles(Path.Combine(_root, "one", "players"), "*run*", SearchOption.AllDirectories).Any(), "no solo run save was written");

                // Both wizards report that they reached PvP round 0: the host seats the duels and both windows show the duel screen.
                var run = host.MultiView!.Me;
                host.Lobby!.ReportProgress(0, new PlayerScore(5), run);
                guest.Lobby!.ReportProgress(0, new PlayerScore(4), guest.MultiView!.Me);
                Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, Wait), "the PvP duel is on both screens");
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    /// <summary>[user 2026-12-18] From row 3 only PvP rooms are open; the first wizard to enter one waits, and when the other enters theirs the two fight each other. CONTROL: alone at the gate there is no duel yet.</summary>
    [Fact]
    public void In_a_competitive_run_every_room_of_the_4th_row_is_the_pvp_duel_against_the_other_player()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Competitive);
            try
            {
                Press(host, "StartRun");
                Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait));
                Press(host, "RewardTakeAll");
                Press(guest, "RewardTakeAll");
                const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                foreach (var w in new[] { host, guest })                                            // both stand on row 3 now
                {
                    var run = w.MultiView!.Me;
                    typeof(MainWindow).GetField("_mRun", Hidden)!.SetValue(w, run with { At = run.Map.Nodes.First(n => n.Row == 3).Id });
                    typeof(MainWindow).GetMethod("ShowMultiMap", Hidden)!.Invoke(w, new object?[] { null });
                    var open = Page<RunMapPage>(w).Nodes.Where(n => n.Clickable).ToArray();
                    Assert.NotEmpty(open);
                    Assert.All(open, n => Assert.Equal((4, EventKind.PvPDuel), (n.Node.Row, n.Node.Kind)));
                }
                Tap(Page<RunMapPage>(host).Nodes.First(n => n.Clickable).Element);
                Assert.True(Sta.Pump(() => host.Content is FrameworkElement e && Words(e).Contains("Waiting at the PvP round"), Wait), "the first wizard waits at the round");
                Sta.Pump(() => false, TimeSpan.FromSeconds(0.5));
                Assert.IsNotType<DuelScreen>(host.Content);
                Tap(Page<RunMapPage>(guest).Nodes.First(n => n.Clickable).Element);
                Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, Wait), "the two meet");
                var plan = host.Session!.Plan;
                Assert.Equal(2, plan.SideA.Concat(plan.SideB).Count(s => !string.IsNullOrEmpty(s.Person)));
                Assert.Single(plan.SideA);
                Assert.Single(plan.SideB);

                // The room pays its winner like a normal duel: gold, XP and a card pick before the map. CONTROL: the loser goes straight to the map with nothing.
                var before = host.MultiView!.Me;
                Sta.Pump(() => false, TimeSpan.FromSeconds(0.5));
                host.Session!.Flee();
                Assert.True(Sta.Pump(() => host.Content is RogueBoardPage { Title: "Boons for the round" } && guest.Content is RogueBoardPage { Title: "Boons for the round" }, Wait), "both get the boon page");
                // The boons do not cut off the duel of whoever sees its end a little later: both have told that they are back, or a guest would be thrown out at the next round.
                Assert.True(Sta.Pump(() => new[] { host, guest }.All(w => w.Lobby!.State is { Live: null or { Count: 0 } } s && s.People.All(p => !p.InDuel)), TimeSpan.FromSeconds(3)), "nobody is still in the duel");
                void PickFirstBoon(MainWindow w)
                {
                    var page = (FrameworkElement)w.Content;
                    Sta.Layout(page, 1280, 720);
                    Click(All<ButtonBase>(page).First(b => Id(b).StartsWith("Boon_", StringComparison.Ordinal)));
                }
                PickFirstBoon(guest);
                Sta.Pump(() => false, TimeSpan.FromSeconds(0.3));
                PickFirstBoon(host);
                Assert.True(Sta.Pump(() => guest.Content is RewardPickPage && host.Content is RunMapPage, Wait), "the winner picks a card, the loser is on the map");
                Assert.True(guest.MultiView!.Me.Gold > 0 && guest.MultiView.Me.Level > before.Level);
                Assert.Equal((0, before.Level), (host.MultiView!.Me.Gold, host.MultiView.Me.Level));
                for (int guard = 0; guest.Content is RewardPickPage page && guard < 30; guard++)
                {
                    if (page.IsPack)
                    {
                        Sta.Layout(page, 1280, 720);
                        Click(All<ButtonBase>(page).First(b => Id(b).StartsWith("RewardPack_", StringComparison.Ordinal)));
                        Press(guest, "RewardTakeAll");
                    }
                    else if (page.Cards.Count == 0) Press(guest, "RewardContinue");
                    else page.Take(0);
                }
                Assert.IsType<RunMapPage>(guest.Content);                                           // back on the map, not at the gate again
                int id = guest.Lobby!.Me.Id;
                Assert.True(Sta.Pump(() => host.Lobby!.ContestState!.RunOf(id).Collection.Values.Sum() == guest.Lobby!.ContestState!.RunOf(id).Collection.Values.Sum()
                    && host.Lobby.ContestState.RunOf(id).Collection.Values.Sum() > before.Collection.Values.Sum(), Wait), "the other computer holds the picked cards too");
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    /// <summary>[0.8.4.4] The other computer is done with the duel first and its result brings the boons: whoever still sees the end of the duel sees it out, gets the boon page then, and has told that they are back. Before, the
    /// boon page cut the duel off, the lobby kept them in it for ever, and a guest was thrown out when the next round's duel came.</summary>
    [Fact]
    public void The_boons_wait_for_whoever_still_sees_the_end_of_the_pvp_duel() => Sta.Run(() =>
    {
        var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Competitive);
        try
        {
            Press(host, "StartRun");
            Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait));
            foreach (var w in new[] { host, guest }) Press(w, "RewardTakeAll");
            host.Lobby!.ReportProgress(0, new PlayerScore(5), host.MultiView!.Me);
            guest.Lobby!.ReportProgress(0, new PlayerScore(4), guest.MultiView!.Me);
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, Wait), "the PvP duel is on both screens");
            host.Lobby.RogueDone(new DuelStep.DuelOver(1, 1, true) { Before = null!, After = null! });
            Assert.True(Sta.Pump(() => guest.Lobby.ContestState!.Phase == ContestPhase.Awarding, Wait), "the boons are on");
            Sta.Pump(() => false, TimeSpan.FromSeconds(0.5));
            Assert.IsType<DuelScreen>(guest.Content);
            Assert.False(guest.Session!.IsOtherSideGone);
            foreach (var w in new[] { host, guest }) w.Session!.Flee();                 // each sees an end of its own
            Assert.True(Sta.Pump(() => host.Content is RogueBoardPage { Title: "Boons for the round" } && guest.Content is RogueBoardPage { Title: "Boons for the round" }, Wait), "both get the boon page");
            Assert.True(Sta.Pump(() => new[] { host, guest }.All(w => w.Lobby!.State is { Live: null or { Count: 0 } } s && s.People.All(p => !p.InDuel)), Wait), "nobody is still in the duel");
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    [Fact]
    public void A_coop_run_starts_on_both_windows_with_the_party_map_a_vote_and_a_shared_fight()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Coop);
            try
            {
                Press(host, "StartRun");
                Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait), "both windows open with the start pack [F3 part 2]");
                foreach (var w0 in new[] { host, guest }) Press(w0, "RewardTakeAll");
                Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), "both windows show the party's map");
                var map = Page<RunMapPage>(host);
                Assert.Equal(2, All<FrameworkElement>(map).Count(b => Id(b).StartsWith("Member_", StringComparison.Ordinal)));       // the party in the side
                var open = map.Nodes.First(n => n.Clickable);
                Assert.NotNull(open);
                // Each player votes for the same open place: the vote is sent and the window waits for the party.
                int id = open.Node.Id;
                Tap(map.Nodes.First(n => n.Node.Id == id).Element);
                Assert.True(Sta.Pump(() => host.Content is RogueBoardPage, Wait), "the voter waits for the rest");
                Tap(Page<RunMapPage>(guest).Nodes.First(n => n.Node.Id == id).Element);
                Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, Wait), "the party's fight is on both screens");
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    [Fact]
    public void Gear_found_in_a_party_run_is_listed_on_the_computer_of_its_own_wizard_only() => Sta.Run(() =>
    {
        // 0.8.4.4, task 6.1: the first news of the run after the piece came puts it in the file, not only the end of the step.
        var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Coop);
        try
        {
            Press(host, "StartRun");
            Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait), "both windows open with the start pack");
            foreach (var w in new[] { host, guest }) Press(w, "RewardTakeAll");
            Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), "both windows show the party's map");
            const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            foreach (var w in new[] { host, guest })
            {
                var session = typeof(Lobby).GetProperty("RogueState", Hidden)!.GetValue(w.Lobby)!;
                object zed = ((System.Collections.IEnumerable)typeof(RogueSession).GetField("_party", Hidden)!.GetValue(session)!).Cast<object>().First();       // the host's wizard, on both computers
                var run = zed.GetType().GetProperty("Run")!;
                run.SetValue(zed, RunGear.Take((Run)run.GetValue(zed)!, "gear.mine"));
                w.OnRogueEvent(new LobbyEvent.RogueChanged(((RogueSession)session).ViewFor(w.Lobby!.MyId)));
            }
            Assert.Equal(new[] { "gear.mine" }, new PlayerStore(Path.Combine(_root, "one", "players")).Find("RoosterCat")!.GearFound);
            Assert.Equal(new[] { "gear.mine" }, host.Player!.GearFound);
            Assert.Empty(new PlayerStore(Path.Combine(_root, "two", "players")).Find("Ben")!.GearFound);
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    // ---------------------------------------------------------------- [F1/W2] the host's pool file drives the online run

    // A pool fixture that MOVES a real card off its shipped lane and carries a gear pool row: RunPools.Of(pack).HasGearPools is true (the built-in Pack has neither).
    private const string PoolFixture = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{"death":{"7":["death.three-day-flu"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{"fire":{"5":["custom.gear.flametest"]}}}}
        """;

    private string WritePool(string name, string text)
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void The_host_seam_gives_the_pool_files_bytes_and_the_embedded_default_when_there_is_no_usable_file() => Sta.Run(() =>
    {
        var window = Open("seam");
        try
        {
            // NO seam and a test folder: nothing is read from Documents, the host still has the embedded default (online ALWAYS has a pool).
            Assert.Equal(SampleContent.DefaultRoguePoolBytes, window.RoguePoolBytes);
            // A fixture file: its bytes, byte for byte.
            window.PoolFileForTest = WritePool("fixture.json", PoolFixture);
            Assert.Equal(System.Text.Encoding.UTF8.GetBytes(PoolFixture), window.RoguePoolBytes);
            Assert.NotEqual(SampleContent.DefaultRoguePoolBytes, window.RoguePoolBytes);     // CONTROL: the file, not the default
            // A missing file and a broken one both fall to the default, never to nothing.
            window.PoolFileForTest = Path.Combine(_root, "missing.json");
            Assert.Equal(SampleContent.DefaultRoguePoolBytes, window.RoguePoolBytes);
            window.PoolFileForTest = WritePool("broken.json", "{ this is not json");
            Assert.Equal(SampleContent.DefaultRoguePoolBytes, window.RoguePoolBytes);
        }
        finally { window.SaveAndClose(); }
    });

    [Fact]
    public void An_online_run_started_by_a_host_with_a_pool_file_plays_on_that_files_pack_on_both_windows_and_the_lobby_pack_stays_built_in() => Sta.Run(() =>
    {
        var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Coop);
        try
        {
            host.PoolFileForTest = WritePool("host-pool.json", PoolFixture);
            // CONTROL (before the run): the run pack is still the built-in pack with no pools on both, and so is MultiPack.
            Assert.Null(RunPools.Of(host.Lobby!.RunCards));
            Assert.Null(RunPools.Of(guest.Lobby!.RunCards));
            Assert.Null(RunPools.Of(host.MultiPack));

            Press(host, "StartRun");
            Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait), "both windows open with the start pack [F3 part 2]");
            foreach (var w0 in new[] { host, guest }) Press(w0, "RewardTakeAll");
            Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), "both windows show the party's map");
            foreach (var w in new[] { host, guest })
            {
                var pools = RunPools.Of(w.MultiPack);
                Assert.NotNull(pools);                                                       // this FAILS without W2: MultiPack was the lobby's built-in pack, RunPools.Of null
                Assert.True(pools!.HasGearPools);
                Assert.Same(w.Lobby!.RunCards, w.MultiPack);                                 // MultiPack reads the RUN pack
                Assert.Null(RunPools.Of(w.Lobby.Cards));                                     // the lobby (PvP/draft) pack is untouched
            }
            Assert.Equal(7, host.MultiPack.Spell("death.three-day-flu").Level);              // the host's file moved the card; the guest got it over the wire, not from a file
            Assert.Equal(7, guest.MultiPack.Spell("death.three-day-flu").Level);
            Assert.NotEqual(7, SampleContent.StarterPack.Spell("death.three-day-flu").Level);
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    [Fact]
    public void A_guest_that_cannot_read_the_hosts_pools_is_told_and_no_run_begins_on_either_window() => Sta.Run(() =>
    {
        var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Coop);
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return true; };
        try
        {
            host.PoolFileForTest = WritePool("host-pool.json", PoolFixture);
            ((HostLobby)host.Lobby!).ManglePoolBytesForTest = bytes => { var bad = (byte[])bytes.Clone(); bad[bad.Length / 2] ^= 0x55; return bad; };
            Press(host, "StartRun");
            Assert.True(Sta.Pump(() => asked.Any(a => a.Contains("could not be read")) && asked.Any(a => a.Contains("could not be shared")), Wait), "the guest and the host were told: " + string.Join(" | ", asked));
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
            Assert.False(host.InMultiRun || guest.InMultiRun);                                // nobody began
            Assert.Null(((HostLobby)host.Lobby!).RogueState);
            Assert.Null(((GuestLobby)guest.Lobby!).RogueState);
            Assert.IsType<RogueLobbyScreen>(host.Content);                                    // both are back on the roguelike page
            Assert.IsType<RogueLobbyScreen>(guest.Content);
            Assert.Null(RunPools.Of(guest.Lobby!.RunCards));                                  // and the run pack is still the built-in one
            Assert.Single(asked, a => a.Contains("could not be read"));                       // the guest is told what happened to it (its own words)
            Assert.Contains(asked, a => a.Contains("could not be shared"));                   // the host is told why the run did not start (Play also relays that note to the guest)
        }
        finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
    });

    /// <summary>[task 7.2] A wizard one step before the boss of <paramref name="floor"/>.</summary>
    private static Run BeforeTheBoss(Run run, int floor)
    {
        var made = Runs.New(run.Seed, run.School, floor);
        var boss = made.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        return made with { FloorsBefore = run.FloorsBefore, Health = 7, Gold = 90, At = made.Map.Nodes.First(n => n.Next.Contains(boss.Id)).Id };
    }

    /// <summary>[task 7.2] The party of this computer beats the boss of a floor (the same calls on every computer, as after a fight they all played), with no card picks waiting.</summary>
    private static void BeatTheBoss(Lobby lobby, int floor)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var s = (RogueSession)typeof(Lobby).GetProperty("RogueState", hidden | System.Reflection.BindingFlags.Public)!.GetValue(lobby)!;
        lock (typeof(Lobby).GetField("Gate", hidden)!.GetValue(lobby)!)
        {
            s.RestoreRuns(s.PartyIds.ToDictionary(id => id, id => BeforeTheBoss(s.RunOf(id), floor)));
            s.MoveTo(s.RunOf(0).Map.Nodes.Single(n => n.Kind == EventKind.Boss).Id);
            s.ApplyFightResult(true, new Dictionary<int, int>());
            ((System.Collections.IDictionary)typeof(RogueSession).GetField("_rewards", hidden)!.GetValue(s)!).Clear();
            typeof(Lobby).GetMethod("OfferRogueStep", hidden)!.Invoke(lobby, null);
        }
    }

    private static string? WaitLine(MainWindow w) => Sta.Part((FrameworkElement)w.Content, "RunOverWait") is { } line ? Sta.Said(line) : null;

    [Fact]
    public void After_a_floors_boss_both_windows_show_the_cleared_floor_say_who_is_waited_for_and_go_on_together()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Coop);
            var asked = new List<string>();
            try
            {
                Press(host, "StartRun");
                Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait));
                foreach (var w in new[] { host, guest }) Press(w, "RewardTakeAll");
                Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait));
                foreach (var w in new[] { host, guest }) BeatTheBoss(w.Lobby!, 1);
                Assert.True(Sta.Pump(() => host.Content is RunOverPage && guest.Content is RunOverPage, Wait), "both windows show the cleared floor");
                Page<RunOverPage>(host);
                Page<RunOverPage>(guest);
                Assert.Equal("Everybody has to press Continue. Still missing: you and Ben.", WaitLine(host));      // said before anybody has pressed (2026-12-22)
                Assert.Equal(1, host.Player!.RogueFloorsCleared);
                Assert.All(new[] { host, guest }, w => Assert.Contains("You earned 40 points (score 8 x 5). You now have 40.", Words((FrameworkElement)w.Content)));      // [task 7.6] in the words of a solo run

                Press(host, "RunOverContinue");
                Assert.True(Sta.Pump(() => host.MultiView!.Done.Count == 1 && guest.MultiView!.Done.Count == 1 && host.Content is RunOverPage, Wait));
                Page<RunOverPage>(host);
                Page<RunOverPage>(guest);
                Assert.Equal("Everybody has to press Continue. Still missing: Ben.", WaitLine(host));
                Assert.Equal("Everybody has to press Continue. Still missing: you.", WaitLine(guest));
                Assert.Contains(Words((FrameworkElement)host.Content), t => t.Contains("\"Stop and save\" stops the run for everybody."));
                Assert.Contains(Words((FrameworkElement)guest.Content), t => t.Contains("The host can continue the saved run later: only the host sees it, under Co-op."));
                Assert.DoesNotContain(All<FrameworkElement>(host), b => Id(b) == "RunOverContinue");          // pressed once is enough

                Sketch.Answer = text => { asked.Add(text); return false; };
                Press(host, "RunOverModes");                                                             // "Stop and save" asks first; "Stay" changes nothing
                Assert.Contains(RunBankText.StopTogether(host: true), asked.Single());
                Assert.IsType<RunOverPage>(host.Content);

                Press(guest, "RunOverContinue");
                Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), "both windows show the map of floor 2");
                Assert.Equal((2, 2), (host.MultiView!.Me.Arc, guest.MultiView!.Me.Arc));

                foreach (var w in new[] { host, guest }) BeatTheBoss(w.Lobby!, 5);                       // CONTROL: after the last floor there is nothing to go on to
                Assert.True(Sta.Pump(() => host.Content is RogueBoardPage && guest.Content is RogueBoardPage, Wait), "the run is complete");
                Assert.True(host.MultiView!.Cleared);
                Assert.All(new[] { host, guest }, w =>
                {
                    Assert.Contains("You earned 40 points (score 8 x 5). You now have 80.", Words((FrameworkElement)w.Content));
                    Assert.Equal((80, 2), (w.Player!.RunPoints, w.Player.Runs.Count));                    // every page was shown more than once, each floor is paid once
                });
            }
            finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    [Fact]
    public void In_a_competitive_run_each_wizard_goes_on_or_stops_alone()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Competitive);
            try
            {
                Press(host, "StartRun");
                Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait));
                foreach (var w in new[] { host, guest })
                {
                    Press(w, "RewardTakeAll");
                    var run = w.MultiView!.Me;
                    var boss = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
                    Field("_mRun").SetValue(w, run with { At = boss.Id, Done = new[] { boss.Id }, Health = 7 });
                    typeof(MainWindow).GetMethod("MultiFinishStep", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(w, new object[] { boss });
                    Page<RunOverPage>(w);
                    Assert.True(Sta.Pump(() => w.Player!.RogueFloorsCleared == 1, Wait), "the floor counts for this wizard");      // a guest hears its own report back from the host
                }
                Press(host, "RunOverContinue");
                Page<RunMapPage>(host);
                var on = (Run)Field("_mRun").GetValue(host)!;
                Assert.Equal((2, RunGear.MaxHealth(on)), (on.Arc, on.Health));
                Assert.True(Sta.Pump(() => guest.MultiView!.Scores.Count == 2 && guest.Lobby!.ContestState!.RunOf(0).Arc == 2, Wait), "the guest's computer has the host on floor 2");

                Sketch.Answer = _ => true;
                Press(guest, "RunOverModes");
                Assert.Equal("Your run is over", Page<RogueBoardPage>(guest).Title);
                Assert.IsType<RunMapPage>(host.Content);
            }
            finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    private static void EndRun(MainWindow w, int fights)
    {
        var run = w.MultiView!.Me with { Score = new PlayerScore(Fights: fights) };
        Field("_mScore").SetValue(w, run.Score);
        typeof(MainWindow).GetMethod("MultiRunEnded", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(w, new object[] { run.Map.Nodes[0], run, true });
    }

    private static FrameworkElement LaidOut(MainWindow w)
    {
        var page = (FrameworkElement)w.Content;
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static string[] Shown(MainWindow w) => Words(LaidOut(w));
    private static ButtonBase? WatchButton(MainWindow w) => All<ButtonBase>(LaidOut(w)).FirstOrDefault(b => Id(b).StartsWith("Watch", StringComparison.Ordinal));

    /// <summary>[task 7.6, user 2026-12-21: "they can just spectate"] Two of four have fallen. Their page shows what the run paid, the scoreboard and, once the others meet, their duel with a Watch button; one watches and
    /// stops, back on the page; the other still watches when nobody plays any more, and both see the standings.</summary>
    [Fact]
    public void Whose_run_has_ended_watches_the_duels_of_the_others_and_comes_back()
    {
        Sta.Run(() =>
        {
            var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Competitive);
            var (cleo, dee) = (Guest((HostLobby)host.Lobby!, "Cleo"), Guest((HostLobby)host.Lobby!, "Dee"));
            try
            {
                Press(host, "StartRun");
                Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage && cleo.ContestState is not null && dee.ContestState is not null, Wait));
                foreach (var w in new[] { host, guest }) Press(w, "RewardTakeAll");
                foreach (var w in new[] { host, guest })
                {
                    EndRun(w, 2);
                    Assert.Equal("Your run is over", Page<RogueBoardPage>(w).Title);
                    Assert.Contains(RunBankText.NoDuels, Shown(w));                                     // CONTROL: nobody fights yet
                    Assert.True(Sta.Pump(() => w.MultiView!.Me.Health == 0 && (ArcanaDuel.Art.NewLook.On || Shown(w).Any(t => t.StartsWith("Health 0 of ", StringComparison.Ordinal))), Wait), "no health left");         // the wizard fell
                    Assert.Contains("You earned 10 points (score 2 x 5). You now have 10.", Shown(w));
                    Assert.Contains(RunBankText.BoardOnly, Shown(w));
                }
                foreach (var l in new[] { cleo, dee }) l.ReportProgress(0, new PlayerScore(3), l.ContestState!.RunOf(l.MyId));
                Assert.True(Sta.Pump(() => new[] { host, guest }.All(w => WatchButton(w) is not null), Wait), "the duel of the others is on both pages");
                Assert.All(new[] { host, guest }, w => { Assert.IsType<RogueBoardPage>(w.Content); Assert.DoesNotContain(RunBankText.NoDuels, Shown(w)); });
                Assert.Contains(Shown(host), t => t.StartsWith("Run over. 2 fights", StringComparison.Ordinal));

                foreach (var w in new[] { host, guest })
                {
                    Sta.Layout((FrameworkElement)w.Content, 1280, 720);
                    Click(WatchButton(w)!);
                    Assert.True(Sta.Pump(() => w.Content is DuelScreen { IsWatching: true }, Wait), "watching");
                }
                Press(guest, "StopWatching");
                Assert.Equal("Your run is over", Page<RogueBoardPage>(guest).Title);
                Assert.NotNull(WatchButton(guest));                                                     // and may watch again
                var before = Page<RogueBoardPage>(guest);
                if (ArcanaDuel.Art.NewLook.On) return;                 // a page of the new look is fitted to the window: it does not scroll as a whole, and NewLookListPlaceTests asks after its lists
                Sta.Layout(before, 1280, 480);
                before.Scroll.ScrollToVerticalOffset(20);
                Sta.Layout(before, 1280, 480);
                Assert.Equal(20, before.Scroll.VerticalOffset, 1);
                typeof(MainWindow).GetMethod("RefreshMulti", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(guest, null);
                var after = Page<RogueBoardPage>(guest);
                Sta.Layout(after, 1280, 480);
                Assert.NotSame(before, after);
                Assert.Equal(20, after.Scroll.VerticalOffset, 1);                                       // a report of the others does not scroll the page back to the top

                cleo.Dispose();
                dee.Dispose();
                Assert.True(Sta.Pump(() => new[] { host, guest }.All(w => w.Content is RogueBoardPage { Title: "Final standings" }), Wait), "the standings come, also over a watched duel");
                Assert.Null(host.Session);
                Assert.Contains("You earned 10 points (score 2 x 5). You now have 10.", Shown(host));
                Assert.All(new[] { host, guest }, w => Assert.Equal((10, 1), (w.Player!.RunPoints, w.Player.Runs.Count)));
            }
            finally { cleo.Dispose(); dee.Dispose(); guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    /// <summary>[task 7.6] Out of a competitive run on purpose (or because the host closed the lobby) the run ends with its points and its record; a line that was lost ends nothing and pays nothing.</summary>
    [Theory]
    [InlineData("leaves", 15)]
    [InlineData("host closes", 15)]
    [InlineData("line lost", 0)]
    public void Leaving_a_competitive_run_ends_it_and_a_lost_line_does_not(string how, int points)
    {
        Sta.Run(() =>
        {
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Competitive);
            var asked = new List<string>();
            Sketch.Answer = text => { asked.Add(text); return true; };
            try
            {
                Press(host, "StartRun");
                Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait));
                foreach (var w in new[] { host, guest }) Press(w, "RewardTakeAll");
                var run = guest.MultiView!.Me;
                Field("_mRun").SetValue(guest, run with { At = 1, Done = new[] { 1 }, Score = new PlayerScore(Fights: 3) });
                int id = guest.Lobby!.Me.Id;
                var contest = host.Lobby!.ContestState!;
                if (how == "leaves")
                {
                    typeof(MainWindow).GetMethod("LeaveMultiRun", hidden)!.Invoke(guest, null);
                    Assert.Contains(asked, t => t.Contains("Your run ends now with the points you have"));
                    Assert.True(Sta.Pump(() => contest.HasEnded(id) && contest.IsLeft(id), Wait), "the others know that the run has ended");
                }
                else if (how == "host closes") host.SaveAndClose();
                else
                {
                    var line = typeof(GuestLobby).GetField("_line", hidden)!.GetValue(guest.Lobby)!;
                    line.GetType().GetMethod("Cut", hidden)!.Invoke(line, null);
                    Assert.True(Sta.Pump(() => contest.IsLeft(id), Wait));
                    Assert.False(contest.HasEnded(id));                                                 // away is not ended
                }
                Assert.True(Sta.Pump(() => guest.Lobby is null, Wait), "out of the lobby");
                Assert.Equal((points, points > 0 ? 1 : 0), (guest.Player!.RunPoints, guest.Player.Runs.Count));
                Assert.All(guest.Player.Runs, r => Assert.False(r.Cleared));
            }
            finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    private static System.Reflection.FieldInfo Field(string name) => typeof(MainWindow).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
}
