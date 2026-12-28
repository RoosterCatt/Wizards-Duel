using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Team tournaments and the room of 32 (0.8.4.3, U14, GI-GL) as the Gl2D screens show them, the twin of the WPF <c>TeamTournamentScreenTests</c>. Everything is built over real
/// lobbies on this computer; each test has a CONTROL that shows its check can tell.</summary>
[Collection("GlSounds")]
public sealed class TeamTournamentGlTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly LocalAddress[] Addresses = { new("25.12.34.56", true, "Hamachi"), new("192.168.1.20", false, "Ethernet") };
    private static readonly string?[] Mine = { "fire", "storm", null };

    private static TournamentScreen Screen(Lobby lobby) => new(lobby, Mine, () => Addresses);

    private static UiHost Mount(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = 1280, int h = 720) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static void Click(UiHost host, Element e, int w = 1280, int h = 720)
    {
        Frame(host, w, h);
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static IEnumerable<Element> All(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in All(c)) yield return d;
    }

    /// <summary>The picker named by its caption on the rules board (the row of stickers under it) with this text.</summary>
    private static Element Picker(TournamentScreen page, string caption, string text)
    {
        if (Seen.New) return Seen.The(page, caption == "People in a team" ? $"TeamSize{(text == "Alone" ? "1" : text)}" : caption + text);
        foreach (var t in page.Shown.OfType<TextBlock>().Where(t => t.Text == caption))
            if (t.Parent is StackPanel body)
            {
                var kids = body.VisualChildren.ToList();
                int at = kids.IndexOf(t);
                if (at >= 0 && at + 1 < kids.Count && kids[at + 1] is WrapPanel row && row.VisualChildren.OfType<PickButton>().FirstOrDefault(p => p.Text == text) is { } hit) return hit;
            }
        throw new InvalidOperationException($"no picker '{text}' under '{caption}'");
    }

    private static bool HasPicker(TournamentScreen page, string caption, string text)
    {
        try { Picker(page, caption, text); return true; } catch (InvalidOperationException) { return false; }
    }

    private static void Tap(TournamentScreen page, UiHost host, string caption, string text)
    {
        Seen.Tap(Picker(page, caption, text));
        page.Refresh();
        Frame(host);
    }

    // ---------------------------------------------------------------- T1: 32 names fit

    /// <summary>What is wrong with the names on a laid-out page: a name that is not on it, one cut with dots, one that lies outside the window. Empty when all of <paramref name="names"/> are whole and inside.</summary>
    private static List<string> NameProblems(Element page, int width, int height, IEnumerable<string> names, string where)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, width, height);
        if (Seen.New && Seen.Parts(page).OfType<PaperView.Back>().Any()) return Seen.NameProblems(page, names).Select(p => $"{where}: {p}").ToList();
        var shown = All(page).Select(e => e switch { TextBlock t => (e, t.Text), LobbyPage.Trimmed tr => (e, tr.Shown), _ => (e, "") }).Where(x => x.Item2.Length > 0).ToArray();
        var problems = new List<string>();
        foreach (string name in names)
        {
            var whole = shown.Where(x => x.Item2 == name && HoverTip.OnScreen(x.e).Width > 0).ToArray();        // a collapsed board's words are not on the page
            if (whole.Length == 0)
            {
                bool cut = shown.Any(x => x.Item2.EndsWith('…') && name.StartsWith(x.Item2[..^1], StringComparison.Ordinal));
                problems.Add(cut ? $"{where}: '{name}' is cut with dots" : $"{where}: '{name}' is not on the page");
                continue;
            }
            foreach (var (e, _) in whole)
            {
                var at = HoverTip.OnScreen(e);
                if (at.Width <= 0) continue;                                             // not drawn (a collapsed board): the same name shown elsewhere counts
                if (at.X < -1 || at.Right > width + 1) problems.Add($"{where}: '{name}' lies outside the window ({at.X:0}..{at.Right:0} of {width})");
            }
        }
        return problems;
    }

    private static void NoProblems(List<string> problems) => Assert.True(problems.Count == 0, string.Join("\n", problems.Take(12)));

    private static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080) };

    [Fact]
    public void A_room_of_32_shows_every_name_whole_and_inside_on_the_modes_lobby_tournament_and_team_pages()
    {
        string temp = Path.Combine(Path.GetTempPath(), "wd-team-gl-fit-" + Guid.NewGuid().ToString("N"));
        using var room = PageShots.Room(Pack, 31, 8, out var guests);
        try
        {
            PageShots.Heard(room, st => st.People.Count == 32);
            var names = room.State.People.Select(p => p.Name).ToArray();
            Assert.Equal(32, names.Distinct().Count());
            var decks = new DeckBook(Pack, temp, "RoosterCat");
            foreach (var (w, h) in Sizes)
            {
                var modes = new ModesPage(room, null, Pack, findAddresses: () => Addresses);
                modes.SyncChat();
                NoProblems(NameProblems(modes, w, h, names, $"modes {w}x{h}"));
                Assert.Equal(32, modes.Plates.Count);
                // Four columns of eight rows, not three of eleven: MEASURED the plates keep 0.60 of their size at 1280x720 (three columns shrink them to 0.44 there).
                if (Seen.New)
                {
                    Seen.EverythingHasItsRoom(modes, w, h, "modes");
                    Assert.All(modes.Plates, p => Assert.True(HoverTip.OnScreen(p).Height >= 26.0 * h / 720, $"a plate is {HoverTip.OnScreen(p)} in {w}x{h}"));
                }
                else Assert.True(modes.PlatesScale >= 0.55, $"the 32 plates were shrunk to {modes.PlatesScale} in {w}x{h}");

                var seats = new LobbyScreen(room, () => Addresses, decks);
                seats.PickSchool("fire");
                seats.Refresh();
                Assert.Equal(16, seats.SittingOut.Count);                                // 16 in the circle, 16 sit out
                NoProblems(NameProblems(seats, w, h, seats.SittingOut, $"sit-out {w}x{h}"));
            }

            room.SetTournament(new TournamentRules(1));
            room.SetTournamentSize(32);
            foreach (var (w, h) in Sizes) NoProblems(NameProblems(Screen(room), w, h, names, $"solo 32 {w}x{h}"));

            room.SetTournament(new TournamentRules(1) { TeamSize = 4 });
            room.SetTournamentSize(8);
            PageShots.Told(guests, st => st.Tournament is { TeamSize: 4 } && st.TournamentSize == 8);
            room.PickTeam(0);
            for (int i = 0; i < guests.Count; i++) if (i % 4 != 3 && i != 24) guests[i].PickTeam(i % 8);        // 24 on a team (team 1 is the host and three guests: a fifth would be turned away in an order nobody can pin), the rest have none yet
            PageShots.Heard(room, st => st.People.Count(p => p.Team is not null) == 24);
            foreach (var (w, h) in Sizes) NoProblems(NameProblems(Screen(room), w, h, names, $"teams of 4 {w}x{h}"));
        }
        finally
        {
            foreach (var g in guests) g.Dispose();
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>CONTROL of the fit check: a name in a board that is too narrow is reported cut; a roomy one reports nothing; a name that is not there is reported.</summary>
    [Fact]
    public void Control_the_fit_check_tells_a_cut_name_from_a_whole_one()
    {
        Element Page(double width)
        {
            var name = new TextBlock { FontSize = 20 };
            return new Canvas { Children = { new Border { Width = width, Child = new LobbyPage.Trimmed(name, "Mira_Stormscale", 20, false) } } };
        }
        NoProblems(NameProblems(Page(400), 800, 200, new[] { "Mira_Stormscale" }, "roomy"));
        Assert.Contains(NameProblems(Page(40), 800, 200, new[] { "Mira_Stormscale" }, "tight"), p => p.Contains("cut with dots"));
        Assert.NotEmpty(NameProblems(Page(400), 800, 200, new[] { "Nobody" }, "missing"));
    }

    // ---------------------------------------------------------------- T2-T4: the boards

    [Fact]
    public void Join_and_Leave_boards_put_a_person_on_a_team_and_take_them_off_and_a_full_team_cannot_be_joined()
    {
        using var host = PageShots.Room(Pack, 2, 4, out var guests);
        try
        {
            host.SetTournament(new TournamentRules(3) { TeamSize = 2 });
            host.SetTournamentSize(2);
            PageShots.Told(guests, st => st.Tournament is { TeamSize: 2 } && st.TournamentSize == 2);
            guests[0].PickTeam(0);
            guests[1].PickTeam(0);
            PageShots.Heard(host, st => st.People.Count(p => p.Team == 0) == 2);
            var page = Screen(host);
            var ui = Mount(page);
            Assert.Null(host.Me.Team);
            var full = page.TeamBoards.Single(b => b.Team == 0).Board;
            Assert.False(full.IsEnabled);                                                  // Team 1 holds its two
            Assert.Equal("This team is full.", full.ToolTip);
            Assert.True(page.TeamBoards.Single(b => b.Team == 1).Board.IsEnabled);

            Click(ui, page.TeamBoards.Single(b => b.Team == 1).Board);                     // Join
            Assert.Equal(1, host.Me.Team);                                                 // CONTROL: a Join that does nothing leaves this null
            page.Refresh();
            Frame(ui);
            Assert.Equal("Leave", page.TeamBoards.Single(b => b.Team == 1).Board.Text);
            Click(ui, page.TeamBoards.Single(b => b.Team == 1).Board);                     // Leave
            Assert.Null(host.Me.Team);
            page.Refresh();
            Frame(ui);
            Assert.Equal("Join", page.TeamBoards.Single(b => b.Team == 1).Board.Text);
        }
        finally { foreach (var g in guests) g.Dispose(); }
    }

    [Fact]
    public void Shuffle_teams_is_the_hosts_board_only_and_gives_everybody_a_team()
    {
        using var host = PageShots.Room(Pack, 3, 4, out var guests);
        try
        {
            host.SetTournament(new TournamentRules(3) { TeamSize = 2 });
            host.SetTournamentSize(2);
            PageShots.Told(guests, st => st.Tournament is { TeamSize: 2 } && st.TournamentSize == 2);
            var hostPage = Screen(host);
            var guestPage = Screen(guests[0]);
            var ui = Mount(hostPage);
            Mount(guestPage);
            Assert.NotNull(hostPage.ShuffleBoard);
            Assert.Null(guestPage.ShuffleBoard);                                           // CONTROL: a guest has no such board
            Assert.All(host.State.People, p => Assert.Null(p.Team));                      // before: nobody has a team

            Click(ui, hostPage.ShuffleBoard!);
            PageShots.Heard(host, st => st.People.All(p => p.Team is not null));
            var teams = host.State.People.GroupBy(p => p.Team).ToArray();
            Assert.Equal(2, teams.Length);
            Assert.All(teams, t => Assert.Equal(2, t.Count()));                          // four people, two teams of two
        }
        finally { foreach (var g in guests) g.Dispose(); }
    }

    [Fact]
    public void The_pickers_set_the_team_size_the_team_count_and_the_solo_size()
    {
        using var alone = HostLobby.Alone(Pack, "RoosterCat", new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating }, out _)!;
        alone.SetTournament(new TournamentRules(3));
        var page = Screen(alone);
        var ui = Mount(page);
        Assert.False(HasPicker(page, "Teams", "4"));                                      // solo: no team counts offered
        Assert.True(HasPicker(page, "Players", "8"));

        Tap(page, ui, "Players", "8");
        Assert.Equal(4, alone.State.SideSize);                                            // up to 16 the side size follows, as it always did
        Assert.Equal(8, alone.State.TournamentSize);
        Tap(page, ui, "Players", "32");
        Assert.Equal(32, alone.State.TournamentSize);
        Assert.Equal(4, alone.State.SideSize);                                            // past 16 only the tournament's size grows

        Tap(page, ui, "People in a team", "3");
        Assert.Equal(3, alone.State.Tournament!.TeamSize);
        Assert.False(HasPicker(page, "Players", "8"));                                    // team mode: team counts instead
        Tap(page, ui, "Teams", "4");
        Assert.Equal(4, alone.State.TournamentSize);
        Assert.False(HasPicker(page, "Teams", "12"));                                     // 12 teams of 3 would be 36 people: over the 32
        Assert.True(HasPicker(page, "Teams", "10"));                                      // 10 teams of 3 = 30: the most there is room for, always offered

        Tap(page, ui, "People in a team", "Alone");
        Assert.Equal(1, alone.State.Tournament!.TeamSize);
        Assert.True(HasPicker(page, "Players", "8"));
    }

    // ---------------------------------------------------------------- T5: the standings of teams

    private static (TournamentScreen Page, Tournament T, HostLobby Lobby) TeamTournament(int lives = 3)
    {
        var alone = HostLobby.Alone(Pack, "RoosterCat", new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 }, out _)!;
        var rules = new TournamentRules(lives) { TeamSize = 2 };
        alone.SetTournament(rules);
        IReadOnlyList<WizardChoice> Wizards() => new[] { new WizardChoice(null), new WizardChoice(null), new WizardChoice(null) };
        var t = new Tournament(Pack, rules, DuelFormat.PvPAlternating, 60, Difficulty.Medium, new[]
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
        var (page, t, lobby) = TeamTournament();
        using (lobby)
        {
            page.ShowForPicture(t.State);
            Mount(page, 1920, 1080);
            var words = page.PageWords;
            Assert.Contains("The teams", words);                                         // before round 1
            Assert.Contains("The last team standing wins.", words);
            Assert.Contains("RoosterCat, Ben", words);                                   // members of our team
            Assert.Contains("Cleopatra, Odo", words);
            Assert.Contains("0 won, 0 lost, 3 lives left", words);

            // One round by hand: team 2 (ours) beats team 1. Winner 1 won, 0 lost, 3 lives; loser 0 won, 1 lost, 2 lives.
            var duel = Assert.Single(t.NextRound());
            var match = t.State.Matches.Single(m => m.Id == duel.Match);
            t.Report(duel.Match, match.A == 1 ? 0 : 1);
            page.ShowForPicture(t.State);
            Mount(page, 1920, 1080);
            words = page.PageWords;
            Assert.Contains("1 won, 0 lost, 3 lives left", words);
            Assert.Contains("0 won, 1 lost, 2 lives left", words);
            Assert.Contains("How the teams stand", words);
        }
    }

    [Fact]
    public void The_banner_says_your_team_wins_for_a_member_and_the_team_name_for_somebody_elses_win()
    {
        foreach (bool ours in new[] { true, false })
        {
            var (page, t, lobby) = TeamTournament(lives: 1);
            using (lobby)
            {
                while (!t.State.IsOver)
                    foreach (var d in t.NextRound())
                    {
                        var m = t.State.Matches.Single(x => x.Id == d.Match);
                        int ourSide = m.A == 1 ? 0 : 1;                                  // entrant 1 is the team with the host in it
                        t.Report(d.Match, ours ? ourSide : 1 - ourSide);
                    }
                page.ShowForPicture(t.State);
                Mount(page, 1920, 1080);
                var words = page.PageWords;
                if (ours) { Assert.Contains("Your team wins the tournament!", words); Assert.DoesNotContain("Team 2 wins the tournament!", words); }
                else { Assert.Contains("Team 1 wins the tournament!", words); Assert.DoesNotContain("Your team wins the tournament!", words); }   // CONTROL: the other team's win is not ours
                Assert.Contains(words, w => w.Contains("winner"));
            }
        }
    }

    [Fact]
    public void A_solo_tournament_page_is_unchanged_no_teams_no_lives_line()
    {
        using var alone = HostLobby.Alone(Pack, "RoosterCat", new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 }, out _)!;
        alone.SetTournament(new TournamentRules(3));
        var page = Screen(alone);
        Mount(page);
        var words = page.PageWords;
        Assert.True(words.All(w => !w.Contains("team", StringComparison.OrdinalIgnoreCase) || w == "People in a team"), string.Join(" | ", words.Where(w => w.Contains("team", StringComparison.OrdinalIgnoreCase))));
        Assert.Contains("Players", words);
        Assert.Null(page.ShuffleBoard);
        Assert.Empty(page.TeamBoards);
        Assert.True(HasPicker(page, "People in a team", "Alone") && HasPicker(page, "People in a team", "2"));
    }

    /// <summary>Pictures of the new pages, for a look: set WIZARDSDUEL_LOOK to a folder.</summary>
    [Fact]
    public void Team_pages_for_a_look()
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(Path.GetTempPath(), "wd-team-gl-look-" + Guid.NewGuid().ToString("N"));
        try
        {
            var decks = new DeckBook(SampleContent.StarterPack, temp, "RoosterCat");
            foreach (var (w, h) in new[] { (1280, 720), (1920, 1080) })
                foreach (var (name, page) in PageShots.TeamPages(SampleContent.StarterPack, decks))
                    PngWriter.WriteFile(Path.Combine(folder, $"{name}_{w}x{h}.png"), ChromeSheet.Render(page, w, h), w, h);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }
}
