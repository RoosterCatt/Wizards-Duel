using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// 0.8.4.3, E6/W4b: the LOBBY side of team tournaments and 32-entrant tournaments (U14/GI-GL) — people join a tournament lobby past the duel
/// seats, pick a team, the host sets the team count and shuffles, and <c>StartTournament</c> groups the lobby into N-vs-N teams (computers filling
/// the rest). Real lobbies on real loopback sockets. Every test names its control: a second reading that would fail if the rule broke.
/// </summary>
public sealed class TeamLobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private static WizardChoice Wizard(string? school) => new(school);

    private HostLobby Host(int size = 1, string name = "Hosty")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = size, Level = 20 }, out string? why, port: 0);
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

    private static async Task<string?> Refused(HostLobby host, string name)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, null);
        Assert.Null(lobby);
        return why;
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

    /// <summary>Item 1 (E6b): a TOURNAMENT lobby, like a plain one, seats people past its duel seats at <see cref="LobbyState.NoSeat"/> up to the
    /// 32 cap instead of refusing them — a tournament's places do not matter. CONTROL: a BOSS lobby still refuses once its four wizard places are
    /// taken (the <c>Now.Boss is null</c> guard is untouched), so the change did not switch the refusal off everywhere.</summary>
    [Fact]
    public async Task A_tournament_lobby_seats_people_past_its_seats_but_a_boss_lobby_still_refuses()
    {
        var host = Host(size: 1);
        host.GoTo(LobbyStep.Tournament);                         // the tournament page does not widen the sides (1 a side = two seats)
        await Guest(host, "Second");
        await Guest(host, "Third");                              // the two seats are now taken
        await Until(() => host.State.People.Count == 3, "both guests joined");
        Assert.Equal(2, host.State.People.Count(p => host.State.IsPlace(p.Place)));

        await Guest(host, "Fourth");                             // past the seats: joins and sits out (before E6b this was refused)
        await Until(() => host.State.People.Count == 4, "the fourth joined");
        Assert.Equal(LobbyState.NoSeat, host.State.People.Single(p => p.Name == "Fourth").Place);

        // control: a boss lobby keeps the old refusal once its four places are full.
        var boss = Host(size: 1, name: "Bosser");
        boss.SetBoss(BossMode.Standard);
        for (int i = 1; i <= 3; i++) await Guest(boss, $"B{i}");
        await Until(() => boss.State.People.Count == 4, "the boss lobby has its four");
        Assert.Equal("All places in this lobby are taken.", await Refused(boss, "Fifth"));
    }

    /// <summary>Items 2 + 5: people pick a team (<see cref="Lobby.PickTeam"/>), and <c>StartTournament</c> groups ALL the lobby's people (seated and
    /// unseated alike) into the teams they chose — members in join order — filling the leftover slots and whole empty teams with computers. A person
    /// with no team goes to the lowest-numbered team with room. CONTROL: a team already full of people cannot be joined (computers yield to people),
    /// so the third person's attempt to pick the full team is refused and they land on another one.</summary>
    [Fact]
    public async Task A_team_tournament_groups_the_lobby_into_teams_and_fills_the_rest_with_computers()
    {
        var host = Host(size: 1);                                // 1 a side on the tournament page: two seats, the rest sit out but still enter
        host.GoTo(LobbyStep.Tournament);
        host.SetTournament(new TournamentRules(1) { TeamSize = 2 });
        host.SetTournamentSize(3);                               // three teams of two

        var g1 = await Guest(host, "Ben");
        var g2 = await Guest(host, "Cleo");
        var g3 = await Guest(host, "Dot");
        await Until(() => host.State.People.Count == 4, "everybody joined");
        Assert.Equal(2, host.State.People.Count(p => p.Place == LobbyState.NoSeat));      // two of the four sit out, yet all four will enter

        host.PickTeam(0);
        g1.PickTeam(0);                                          // team 0 is now full of people (two)
        await Until(() => host.State.People.Single(p => p.Id == g1.MyId).Team == 0, "Ben is on team 0");

        // control: Cleo sees team 0 full (two people), tries it anyway, and is refused (computers yield to people, a full team of PEOPLE does not).
        await Until(() => g2.State.People.Count(p => p.Team == 0) == 2, "Cleo sees team 0 full");
        g2.PickTeam(0);
        Assert.Null(g2.Me.Team);                                                          // the guest's own apply already refuses the full team
        g2.PickTeam(1);
        await Until(() => host.State.People.Single(p => p.Id == g2.MyId).Team == 1, "Cleo is on team 1");
        // Dot stays unassigned (null) and will fall into the lowest team with room (team 1).

        host.PickWizards(new[] { Wizard("fire") });
        foreach (var g in new[] { g1, g2, g3 }) { g.PickWizards(new[] { Wizard("storm") }); g.SetReady(true); }
        await Until(() => host.State.WhyNotStart() is null, "the seated people are ready");

        Assert.Null(host.StartTournament(7));
        var end = host.State.Standing!;
        Assert.Equal(3, end.Entrants.Count);                                             // the host-set team count
        Assert.All(end.Entrants, e => Assert.Equal(2, e.Members!.Count));                // every team has TeamSize members
        Assert.Equal(6, end.Entrants.SelectMany(e => e.Members!).Select(m => m.Id).Distinct().Count());

        var team0 = end.Entrants.Single(e => e.Id == 0).Members!.Select(m => m.Id).ToHashSet();
        var team1 = end.Entrants.Single(e => e.Id == 1).Members!.Select(m => m.Id).ToHashSet();
        var team2 = end.Entrants.Single(e => e.Id == 2).Members!;
        Assert.Equal(new[] { 0, g1.MyId }.ToHashSet(), team0);                            // the two who picked team 0
        Assert.Equal(new[] { g2.MyId, g3.MyId }.ToHashSet(), team1);                      // Cleo (picked) + Dot (fell in)
        Assert.All(team2, m => Assert.False(m.IsPerson));                                 // the empty team is all computers
    }

    /// <summary>Item 4 (GI-GL): the host's shuffle re-draws everyone's team from a host-drawn seed that travels (never a clock), spread as evenly
    /// as the teams allow. The SAME seed gives the SAME split on two lobbies; CONTROL: a different seed gives a different split (so the seed, not a
    /// fixed order, decides), and no team ever holds more than TeamSize people.</summary>
    [Fact]
    public async Task The_same_shuffle_seed_splits_the_teams_the_same_way_and_another_seed_differs()
    {
        async Task<Dictionary<string, int?>> SplitWith(int seed)
        {
            var host = Host(size: 2);                            // four seats, so all six... (two sit out) — all enter the shuffle regardless
            host.GoTo(LobbyStep.Tournament);
            host.SetTournament(new TournamentRules(1) { TeamSize = 2 });
            host.SetTournamentSize(3);                           // three teams of two
            for (int i = 1; i <= 3; i++) await Guest(host, $"G{i}");
            await Until(() => host.State.People.Count == 4, "everybody joined");
            host.NextShuffleSeed = () => seed;
            host.ShuffleTeams();
            return host.State.People.ToDictionary(p => p.Name, p => p.Team);
        }

        var a = await SplitWith(123);
        var b = await SplitWith(123);
        Assert.Equal(a, b);                                                              // same seed → identical split (deterministic, travels as the result)
        Assert.All(a.Values, t => Assert.True(t is >= 0 and < 3));                        // everyone placed on a real team
        foreach (var g in a.Values.GroupBy(t => t)) Assert.True(g.Count() <= 2, "no team over TeamSize");

        // control: search for a seed whose split differs — it must exist, proving the seed decides (not a fixed order).
        bool differs = false;
        for (int s = 124; s < 170 && !differs; s++) differs = !(await SplitWith(s)).OrderBy(kv => kv.Key).SequenceEqual(a.OrderBy(kv => kv.Key));
        Assert.True(differs, "a different seed gives a different split");
    }

    /// <summary>E6l: a person who leaves a TEAM tournament does NOT withdraw their whole team — the team plays on with its remaining/stored members
    /// (the leaver's seat counts as fled per duel, handled elsewhere). CONTROL: no team is forfeited when a member leaves, even though the leaver's
    /// lobby id (1) collides with a team index — proving the team-granular <c>Withdraw</c> is NOT called with a member id.</summary>
    [Fact]
    public async Task A_member_leaving_a_team_tournament_does_not_withdraw_the_team()
    {
        var host = Host(size: 2);                                // four seats for the four people
        host.GoTo(LobbyStep.Tournament);
        host.SetTournament(new TournamentRules(1) { TeamSize = 2 });
        host.SetTournamentSize(2);                               // two teams of two
        var g1 = await Guest(host, "Ben");                       // first guest → lobby id 1, which collides with team index 1
        var g2 = await Guest(host, "Cleo");
        var g3 = await Guest(host, "Dot");
        await Until(() => host.State.People.Count == 4, "everybody joined");
        host.PickWizards(new[] { Wizard("fire") });
        foreach (var g in new[] { g1, g2, g3 }) { g.PickWizards(new[] { Wizard("storm") }); g.SetReady(true); }
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");

        Assert.Null(host.StartTournament(5));
        Assert.Equal(1, g1.MyId);                                                        // the collision the control relies on
        Assert.All(host.State.Standing!.Entrants, e => Assert.True(e.IsIn));             // every team is in before anyone leaves

        g1.Dispose();                                                                    // a member drops out
        await Until(() => host.State.People.All(p => p.Id != g1.MyId), "Ben left the lobby");
        await Task.Delay(50);
        // No team is forfeited: all still in, nobody placed, nobody has lost a life. (Remove the guard and Withdraw(1) would forfeit team 1.)
        Assert.All(host.State.Standing!.Entrants, e => Assert.True(e.IsIn));
        Assert.Equal(0, host.State.Standing!.Entrants.Sum(e => e.Lost));
        Assert.DoesNotContain(host.State.Standing!.Entrants, e => e.Place is not null);
    }

    /// <summary>Item 6: a guest accepts a team <see cref="TournamentState"/> (its entrants' members validated) and rejects a malformed one.
    /// CONTROL: the same state with a team of the wrong member count is rejected; a solo state still passes (today's shape unchanged).</summary>
    [Fact]
    public void A_team_tournament_state_is_accepted_and_a_malformed_one_is_rejected()
    {
        var rules = new TournamentRules(1) { TeamSize = 2 };
        var teams = new[]
        {
            new Tournament.Team("Alpha", new (int, string, IReadOnlyList<WizardChoice>)[] { (0, "RoosterCat", new[] { Wizard("fire") }), (1, "Ben", new[] { Wizard("ice") }) }),
        };
        var good = new Tournament(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Medium, teams, teamCount: 2, seed: 7).State;
        Assert.True(GuestLobby.IsSane(good));                                            // a valid 2-vs-2 team state

        // control: a team with the wrong number of members (one, not TeamSize two) is rejected.
        var bad = good with { Entrants = good.Entrants.Select((e, i) => i == 0 ? e with { Members = e.Members!.Take(1).ToArray() } : e).ToArray() };
        Assert.False(GuestLobby.IsSane(bad));

        // a solo tournament state (null members, own schools) still passes — today's shape is unchanged.
        var solo = new Tournament(Pack, new TournamentRules(1), DuelFormat.PvPAlternating, 50, Difficulty.Medium,
            new (int, string, IReadOnlyList<WizardChoice>)[] { (0, "RoosterCat", new[] { Wizard("storm") }) }, size: 4, seed: 1).State;
        Assert.True(GuestLobby.IsSane(solo));
    }

    /// <summary>Item 7: the settings keep the team size and a 32-size tournament through a round trip. CONTROL: a size past the 2..32 range is left
    /// at the default, and a team size outside 1..4 falls back to a solo (1) size.</summary>
    [Fact]
    public void Settings_keep_the_team_size_and_a_tournament_of_thirtytwo()
    {
        var s = new Settings { TournamentSize = 32, TournamentRules = new TournamentRules(3, false) { TeamSize = 3 } };
        var back = Settings.Parse(s.ToJson());
        Assert.Equal((32, 3), (back.TournamentSize, back.TournamentRules.TeamSize));
        Assert.Equal(new TournamentRules(3, false) { TeamSize = 3 }, back.TournamentRules);

        // control: a size past the cap keeps the default 8; a team size out of range falls back to 1 (solo).
        var odd = Settings.Parse(new Settings { TournamentSize = 40, TournamentRules = new TournamentRules(1) { TeamSize = 9 } }.ToJson());
        Assert.Equal((8, 1), (odd.TournamentSize, odd.TournamentRules.TeamSize));
    }
}
