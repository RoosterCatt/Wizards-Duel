using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Tests;

/// <summary>Team tournaments and the room of 32 (0.8.4.3, U14, GI-GL) as the 2D screens show them. Everything is built over real lobbies on this computer.</summary>
public sealed class TeamTournamentScreenTests
{
    /// <summary>Pictures of the new pages, for a look: set WIZARDSDUEL_LOOK to a folder.</summary>
    [Fact]
    public void Team_pages_for_a_look()
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 } folder) return;
        Sta.Run(() =>
        {
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(Path.GetTempPath(), "wd-team-look-" + Guid.NewGuid().ToString("N"));
            try
            {
                var decks = new DeckBook(SampleContent.StarterPack, temp, "RoosterCat");
                var addresses = new[] { new LocalAddress("25.12.34.56", true, "Hamachi"), new LocalAddress("192.168.1.20", false, "Ethernet") };
                foreach (var (w, h) in new[] { (1280, 720), (1920, 1080) })
                    Shots.TeamPages((name, page) => Shots.Save(page, w, h, Path.Combine(folder, $"{name}_{w}x{h}.png")), addresses, decks);
            }
            finally
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
            }
        });
    }

    private static readonly LocalAddress[] Addresses = { new("25.12.34.56", true, "Hamachi"), new("192.168.1.20", false, "Ethernet") };
    private static readonly string?[] Mine = { "fire", "storm", null };

    private static TournamentScreen Screen(Lobby lobby, DeckBook? decks = null) => new(lobby, Mine, () => Addresses, decks);

    private static FrameworkElement Find(DependencyObject page, string id) =>
        Sta.Descendants(page).OfType<FrameworkElement>().SingleOrDefault(b => AutomationProperties.GetAutomationId(b) == id)
        ?? throw new InvalidOperationException($"no element '{id}'");

    private static bool Has(DependencyObject page, string id) => Sta.Descendants(page).OfType<FrameworkElement>().Any(b => AutomationProperties.GetAutomationId(b) == id);

    /// <summary>A click on a board, as a person does (the command of a board, else its Click).</summary>
    private static void Press(TournamentScreen page, string id)
    {
        Sta.Layout(page, 1280, 720);
        var button = (ButtonBase)Find(page, id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        if (button.Command is RoutedCommand command) command.Execute(button.CommandParameter, button);
        else button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        page.Refresh();
        Sta.Layout(page, 1280, 720);
    }

    /// <summary>A tap on a picker (a sticker with a number), as a person does.</summary>
    private static void Tap(TournamentScreen page, string id)
    {
        Sta.Layout(page, 1280, 720);
        Sta.Tap(Find(page, id));
        page.Refresh();
        Sta.Layout(page, 1280, 720);
    }

    private static IEnumerable<string> Texts(DependencyObject page) => Sta.Words(page);

    // ---------------------------------------------------------------- T1: 32 names fit

    /// <summary>What is wrong with the names on a laid-out page: a name cut short with dots (its box is narrower than the words need), a name that sticks out of the page, or out of
    /// a board or a card that holds it. Empty when all of <paramref name="names"/> are there, whole and inside.</summary>
    private static List<string> NameProblems(FrameworkElement page, double width, double height, IEnumerable<string> names, string where)
    {
        Sta.Layout(page, width, height);
        var problems = new List<string>();
        if (ArcanaDuel.Art.NewLook.On && Sta.Descendants(page).OfType<PaperView.Back>().Any())          // drawn words are fitted to their place: what is asked is whether each name is there, whole
        {
            var said = Sta.Words(page).ToArray();
            foreach (string name in names) if (!said.Any(s => s.Contains(name, StringComparison.Ordinal))) problems.Add($"{where}: '{name}' is not on the page");
            return problems;
        }
        var texts = Sta.Descendants(page).OfType<TextBlock>().Where(t => t.ActualWidth > 0).ToArray();
        foreach (string name in names)
        {
            var mine = texts.Where(t => t.Text == name).ToArray();
            if (mine.Length == 0) { problems.Add($"{where}: '{name}' is not on the page"); continue; }
            foreach (var t in mine)
            {
                var probe = new TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, FontStyle = t.FontStyle, FontStretch = t.FontStretch };
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (t.ActualWidth + 0.5 < probe.DesiredSize.Width) problems.Add($"{where}: '{name}' is cut: {t.ActualWidth:0.#} of {probe.DesiredSize.Width:0.#}");
                var box = t.TransformToAncestor(page).TransformBounds(new Rect(0, 0, t.ActualWidth, t.ActualHeight));
                if (box.Left < -1 || box.Right > width + 1) problems.Add($"{where}: '{name}' lies outside the page ({box.Left:0}..{box.Right:0} of {width})");
                for (DependencyObject up = VisualTreeHelper.GetParent(t); up is not null && !ReferenceEquals(up, page); up = VisualTreeHelper.GetParent(up))
                {
                    if (up is not Border { ActualWidth: > 0 } holder) continue;
                    var inner = holder.TransformToAncestor(page).TransformBounds(new Rect(0, 0, holder.ActualWidth, holder.ActualHeight));
                    if (box.Right > inner.Right + 1) { problems.Add($"{where}: '{name}' sticks out of its board ({box.Right:0} past {inner.Right:0})"); break; }
                }
            }
        }
        return problems;
    }

    private static void NoProblems(List<string> problems) => Assert.True(problems.Count == 0, string.Join("\n", problems.Take(12)));

    private static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080) };

    [Fact]
    public void A_room_of_32_shows_every_name_whole_and_inside_on_the_modes_lobby_tournament_and_team_pages()
    {
        Sta.Run(() =>
        {
            string temp = Path.Combine(Path.GetTempPath(), "wd-team-fit-" + Guid.NewGuid().ToString("N"));
            var pack = SampleContent.StarterPack;
            using var room = Shots.Room(31, 8, out var guests);
            try
            {
                Shots.Heard(room, st => st.People.Count == 32);
                var names = room.State.People.Select(p => p.Name).ToArray();
                Assert.Equal(32, names.Length);
                Assert.Equal(32, names.Distinct().Count());
                var decks = new DeckBook(pack, temp, "RoosterCat");
                foreach (var (w, h) in Sizes)
                {
                    var modes = new ModesPage(room, null, pack, findAddresses: () => Addresses);
                    modes.SyncChat();
                    NoProblems(NameProblems(modes, w, h, names, $"modes {w}x{h}"));
                    Assert.Equal(32, modes.PlayerNames.Count);

                    var seats = new LobbyScreen(room, () => Addresses, decks);
                    seats.PickSchool("fire");
                    seats.Refresh();
                    Assert.Equal(16, seats.SittingOut.Count);                                            // 16 in the circle, 16 sit out
                    NoProblems(NameProblems(seats, w, h, seats.SittingOut, $"sit-out {w}x{h}"));
                }

                room.SetTournament(new TournamentRules(1));
                room.SetTournamentSize(32);
                foreach (var (w, h) in Sizes) NoProblems(NameProblems(Screen(room), w, h, names, $"solo 32 {w}x{h}"));

                room.SetTournament(new TournamentRules(1) { TeamSize = 4 });
                room.SetTournamentSize(8);
                Shots.Told(guests, st => st.Tournament is { TeamSize: 4 } && st.TournamentSize == 8);
                room.PickTeam(0);
                for (int i = 0; i < guests.Count; i++) if (i % 4 != 3 && i != 24) guests[i].PickTeam(i % 8);        // 24 on a team (team 1 is the host and three guests: a fifth would be turned away in an order nobody can pin), the rest have none yet
                Shots.Heard(room, st => st.People.Count(p => p.Team is not null) == 24);
                foreach (var (w, h) in Sizes) NoProblems(NameProblems(Screen(room), w, h, names, $"teams of 4 {w}x{h}"));
            }
            finally
            {
                foreach (var g in guests) g.Dispose();
                if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
            }
        });
    }

    /// <summary>CONTROL of the fit check: the same check on a name in a board that is too narrow reports it cut and sticking out; on a roomy one it reports nothing.</summary>
    [Fact]
    public void Control_the_fit_check_tells_a_cut_name_from_a_whole_one()
    {
        Sta.Run(() =>
        {
            FrameworkElement Page(double boardWidth) => new Grid
            {
                Children =
                {
                    new Border
                    {
                        Width = boardWidth, HorizontalAlignment = HorizontalAlignment.Left, Child = new TextBlock { Text = "Mira_Stormscale", FontSize = 20, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            NoProblems(NameProblems(Page(400), 800, 200, new[] { "Mira_Stormscale" }, "roomy"));
            var cut = NameProblems(Page(40), 800, 200, new[] { "Mira_Stormscale" }, "tight");
            Assert.Contains(cut, p => p.Contains("is cut"));
            Assert.NotEmpty(NameProblems(Page(400), 800, 200, new[] { "Nobody" }, "missing"));
        });
    }

    // ---------------------------------------------------------------- T2-T4: the boards

    [Fact]
    public void Join_and_Leave_boards_put_a_person_on_a_team_and_take_them_off_and_a_full_team_cannot_be_joined()
    {
        Sta.Run(() =>
        {
            using var host = Shots.Room(2, 4, out var guests);
            try
            {
                host.SetTournament(new TournamentRules(3) { TeamSize = 2 });
                host.SetTournamentSize(2);
                Shots.Told(guests, st => st.Tournament is { TeamSize: 2 } && st.TournamentSize == 2);
                guests[0].PickTeam(0);
                guests[1].PickTeam(0);
                Shots.Heard(host, st => st.People.Count(p => p.Team == 0) == 2);
                var page = Screen(host);
                Sta.Layout(page, 1280, 720);
                Assert.Null(host.Me.Team);
                var full = (ActionButton)Find(page, "Team1Pick");
                Assert.False(full.IsEnabled);                                                              // Team 1 holds its two
                Assert.Equal("This team is full.", full.ToolTip);
                Assert.True(((ActionButton)Find(page, "Team2Pick")).IsEnabled);

                Press(page, "Team2Pick");                                                                  // Join
                Assert.Equal(1, host.Me.Team);                                                             // CONTROL: a Join that does nothing leaves this null
                Assert.Equal("Leave", Sta.Said(Find(page, "Team2Pick")));
                Press(page, "Team2Pick");                                                                  // Leave
                Assert.Null(host.Me.Team);
                Assert.Equal("Join", Sta.Said(Find(page, "Team2Pick")));
            }
            finally { foreach (var g in guests) g.Dispose(); }
        });
    }

    [Fact]
    public void Shuffle_teams_is_the_hosts_board_only_and_gives_everybody_a_team()
    {
        Sta.Run(() =>
        {
            using var host = Shots.Room(3, 4, out var guests);
            try
            {
                host.NextShuffleSeed = () => 7;
                host.SetTournament(new TournamentRules(3) { TeamSize = 2 });
                host.SetTournamentSize(2);
                Shots.Told(guests, st => st.Tournament is { TeamSize: 2 } && st.TournamentSize == 2);
                var hostPage = Screen(host);
                var guestPage = Screen(guests[0]);
                Sta.Layout(hostPage, 1280, 720);
                Sta.Layout(guestPage, 1280, 720);
                Assert.True(Has(hostPage, "ShuffleTeams"));
                Assert.False(Has(guestPage, "ShuffleTeams"));                                                // CONTROL: a guest has no such board
                Assert.All(host.State.People, p => Assert.Null(p.Team));                                    // before: nobody has a team

                Press(hostPage, "ShuffleTeams");
                Shots.Heard(host, st => st.People.All(p => p.Team is not null));
                var teams = host.State.People.GroupBy(p => p.Team).ToArray();
                Assert.Equal(2, teams.Length);
                Assert.All(teams, t => Assert.Equal(2, t.Count()));                                        // four people, two teams of two
            }
            finally { foreach (var g in guests) g.Dispose(); }
        });
    }

    [Fact]
    public void The_pickers_set_the_team_size_the_team_count_and_the_solo_size()
    {
        Sta.Run(() =>
        {
            var pack = SampleContent.StarterPack;
            using var alone = HostLobby.Alone(pack, "RoosterCat", new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating }, out _)!;
            alone.SetTournament(new TournamentRules(3));
            var page = Screen(alone);
            Sta.Layout(page, 1280, 720);
            Assert.False(Has(page, "Teams4"));                                                             // solo: no team counts offered
            Assert.True(Has(page, "Players8"));

            Tap(page, "Players8");
            Assert.Equal(4, alone.State.SideSize);                                                         // up to 16 the side size follows, as it always did
            Assert.Equal(8, alone.State.TournamentSize);
            Tap(page, "Players32");
            Assert.Equal(32, alone.State.TournamentSize);
            Assert.Equal(4, alone.State.SideSize);                                                         // past 16 only the tournament's size grows

            Tap(page, "TeamSize3");
            Assert.Equal(3, alone.State.Tournament!.TeamSize);
            Assert.False(Has(page, "Players8"));                                                           // team mode: team counts instead
            Tap(page, "Teams4");
            Assert.Equal(4, alone.State.TournamentSize);
            Assert.False(Has(page, "Teams12"));                                                            // 12 teams of 3 would be 36 people: over the 32
            Assert.True(Has(page, "Teams10"));                                                             // 10 teams of 3 = 30 people: the most there is room for, always offered
            Assert.True(Has(page, "Teams8"));

            Tap(page, "TeamSize1");                                                                         // and back to alone
            Assert.Equal(1, alone.State.Tournament!.TeamSize);
            Assert.True(Has(page, "Players8"));
        });
    }

    // ---------------------------------------------------------------- T5: the standings of teams

    private static (TournamentScreen Page, Tournament T, HostLobby Lobby) TeamTournament(ContentPack pack, int lives = 3)
    {
        var alone = HostLobby.Alone(pack, "RoosterCat", new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 }, out _)!;
        var rules = new TournamentRules(lives) { TeamSize = 2 };
        alone.SetTournament(rules);
        IReadOnlyList<WizardChoice> Wizards() => new[] { new WizardChoice(null), new WizardChoice(null), new WizardChoice(null) };
        var t = new Tournament(pack, rules, DuelFormat.PvPAlternating, 60, Difficulty.Medium, new[]
            {
                // Our team is the SECOND (entrant 1) while the host's lobby id is 0: a screen that took its lobby id for its team would find the wrong one.
                new Tournament.Team(null, new[] { (2, "Cleopatra", Wizards()), (3, "Odo", Wizards()) }),
                new Tournament.Team(null, new[] { (0, "RoosterCat", Wizards()), (1, "Ben", Wizards()) }),
            }, 2, 12);
        return (Screen(alone), t, alone);
    }

    [Fact]
    public void Team_standings_show_each_team_with_its_members_and_lives_and_whose_team_wins()
    {
        Sta.Run(() =>
        {
            var pack = SampleContent.StarterPack;
            var (page, t, lobby) = TeamTournament(pack);
            using (lobby)
            {
                page.ShowForPicture(t.State);
                Sta.Layout(page, 1920, 1080);
                var words = Texts(page).ToArray();
                Assert.Contains("How the teams stand".Replace("How the teams stand", "The teams"), words);       // before round 1: "The teams"
                Assert.Contains("The last team standing wins.", words);
                Assert.Contains("RoosterCat, Ben", words);                                                    // members of Team 1
                Assert.Contains("Cleopatra, Odo", words);
                Assert.Contains("0 won, 0 lost, 3 lives left", words);

                // One round by hand: team 2 (our team) beats team 1. Winner 1 won, 0 lost, 3 lives; loser 0 won, 1 lost, 2 lives.
                var duel = Assert.Single(t.NextRound());
                var match = t.State.Matches.Single(m => m.Id == duel.Match);
                t.Report(duel.Match, match.A == 1 ? 0 : 1);     // team 2 (ours, entrant 1) wins
                page.ShowForPicture(t.State);
                Sta.Layout(page, 1920, 1080);
                words = Texts(page).ToArray();
                Assert.Contains("1 won, 0 lost, 3 lives left", words);
                Assert.Contains("0 won, 1 lost, 2 lives left", words);
                Assert.Contains("How the teams stand", words);
                Assert.Contains(words, w => w.StartsWith("Your team has 3 lives left", StringComparison.Ordinal) || w.Contains("Your team has 3 lives left"));
            }
        });
    }

    [Fact]
    public void The_banner_says_your_team_wins_for_a_member_and_the_team_name_for_somebody_elses_win()
    {
        Sta.Run(() =>
        {
            var pack = SampleContent.StarterPack;
            foreach (bool ours in new[] { true, false })
            {
                var (page, t, lobby) = TeamTournament(pack, lives: 1);
                using (lobby)
                {
                    while (!t.State.IsOver)
                        foreach (var d in t.NextRound())
                        {
                            var m = t.State.Matches.Single(x => x.Id == d.Match);
                            int ourSide = m.A == 1 ? 0 : 1;                                                   // entrant 1 is the team with the host in it
                            t.Report(d.Match, ours ? ourSide : 1 - ourSide);
                        }
                    page.ShowForPicture(t.State);
                    Sta.Layout(page, 1920, 1080);
                    var words = Texts(page).ToArray();
                    if (ours) { Assert.Contains("Your team wins the tournament!", words); Assert.DoesNotContain("Team 2 wins the tournament!", words); }
                    else { Assert.Contains("Team 1 wins the tournament!", words); Assert.DoesNotContain("Your team wins the tournament!", words); }   // CONTROL: the other team's win is not ours
                    Assert.Contains(words, w => w.Contains("winner"));
                }
            }
        });
    }

    [Fact]
    public void A_solo_tournament_page_is_unchanged_no_teams_no_lives_line()
    {
        Sta.Run(() =>
        {
            var pack = SampleContent.StarterPack;
            using var alone = HostLobby.Alone(pack, "RoosterCat", new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 }, out _)!;
            alone.SetTournament(new TournamentRules(3));
            var page = Screen(alone);
            Sta.Layout(page, 1280, 720);
            var words = Texts(page).ToArray();
            Assert.True(words.All(w => !w.Contains("team", StringComparison.OrdinalIgnoreCase) || w == "People in a team"), string.Join(" | ", words.Where(w => w.Contains("team", StringComparison.OrdinalIgnoreCase))));
            Assert.Contains("Players", words);
            Assert.False(Has(page, "ShuffleTeams"));
            Assert.True(Has(page, "TeamSize1") && Has(page, "TeamSize2"));
        });
    }
}
