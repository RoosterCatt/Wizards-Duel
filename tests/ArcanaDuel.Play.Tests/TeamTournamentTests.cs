using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>Team tournaments (U14/GI-GL): teams of N fight N-vs-N, a team loses a life when it loses a team duel, the last team in wins.
/// Deterministic from the seed. Every test has a control that fails if the rule breaks.</summary>
public sealed class TeamTournamentTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static (int, string, IReadOnlyList<WizardChoice>) Person(int id, string name, params string?[] schools) =>
        (id, name, schools.Select(s => new WizardChoice(s)).ToArray());

    private static Tournament Team(TournamentRules rules, int teamCount, int seed, params Tournament.Team[] teams) =>
        new(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Medium, teams, teamCount, seed);

    // ---- the shape: a team is the unit, built from people + computer fills ----

    /// <summary>A 4-team knockout of pairs: one given team of two people, three all-computer teams. Every round is 2-vs-2, and the team that
    /// wins every team duel takes it. Control: if a side were hardcoded to one seat the 2-vs-2 assertion fails; if a bye/extra team crept in the
    /// count would not be 4.</summary>
    [Fact]
    public void A_four_team_knockout_of_pairs_runs_two_vs_two_and_the_last_team_wins()
    {
        var t = Team(new TournamentRules(1) { TeamSize = 2 }, teamCount: 4, seed: 7,
            new Tournament.Team("Reds", new[] { Person(0, "RoosterCat", "storm"), Person(1, "Ben", "fire") }));

        Assert.Equal(4, t.State.Entrants.Count);
        Assert.All(t.State.Entrants, e => Assert.Equal(2, e.Members!.Count));
        Assert.Equal(8, t.State.Entrants.SelectMany(e => e.Members!).Select(m => m.Id).Distinct().Count());    // every member is distinct
        var mine = t.State.Entrants.Single(e => e.Members!.Any(m => m.Id == 0));
        Assert.Equal("Reds", mine.Name);
        Assert.Equal(new[] { "RoosterCat", "Ben" }, mine.Members!.Select(m => m.Name));
        Assert.Equal(new[] { "storm", "fire" }, mine.Members!.Select(m => m.Schools[0]));
        Assert.All(t.State.Entrants, e => Assert.Empty(e.Schools));                                            // the team's own Schools is empty; schools live per member

        foreach (int duels in new[] { 2, 1 })
        {
            var round = t.NextRound();
            Assert.Equal(duels, round.Count);
            Assert.All(round, d => Assert.Equal((2, 2), (d.Plan.SideA.Count, d.Plan.SideB.Count)));            // N-vs-N, derived from the team
            foreach (var d in round) t.Report(d.Match, 0);                                                     // side 0 wins every team duel
        }
        Assert.True(t.State.IsOver);
        Assert.Equal(1, t.State.Entrants.Count(e => e.Place == 1));
        Assert.Equal((2, 0), (t.State.Champion!.Won, t.State.Champion.Lost));                                  // won both team duels, never lost a life
    }

    /// <summary>A lost team duel costs the team EXACTLY one life (team granularity), and the next round each member fields its next-life wizard.
    /// Control: if Report took a life per member the loser would be out (Lost 2) not at 2 lives left; if the life index did not advance the second
    /// round's seats would still show the first-life schools.</summary>
    [Fact]
    public void A_lost_team_duel_costs_one_life_and_the_next_round_fields_the_next_wizard()
    {
        var t = Team(new TournamentRules(3) { TeamSize = 2 }, teamCount: 2, seed: 3);   // two all-computer teams, three lives
        Assert.Equal(2, t.State.Entrants.Count);
        Assert.All(t.State.Entrants, e => Assert.All(e.Members!, m => Assert.Equal(3, m.Schools.Count)));      // a wizard per life

        var d1 = Assert.Single(t.NextRound());
        Assert.Equal((2, 2), (d1.Plan.SideA.Count, d1.Plan.SideB.Count));
        var m1 = t.State.Matches.Single(x => x.Id == d1.Match);
        int loserId = m1.B!.Value;
        Assert.Equal(0, t.State.Find(loserId)!.Lost);                                                         // no life lost yet

        t.Report(d1.Match, 0);                                                                                 // side 0 wins; the side-1 team loses ONE life
        Assert.Equal(1, t.State.Find(loserId)!.Lost);
        Assert.Equal(2, t.State.Find(loserId)!.LivesLeft);
        Assert.Equal(0, t.State.Find(m1.A)!.Lost);
        Assert.True(t.State.Find(loserId)!.IsIn);

        // Round 2: the 3-life winner (side 0) meets the 2-life loser (side 1); the loser now fields each member's life-1 wizard.
        var d2 = Assert.Single(t.NextRound());
        var loser = t.State.Find(loserId)!;
        Assert.Equal(loser.Members!.Select(m => m.Schools[1]), d2.Plan.SideB.Select(s => s.School));
        Assert.Equal(t.State.Find(m1.A)!.Members!.Select(m => m.Schools[0]), d2.Plan.SideA.Select(s => s.School));   // winner still on life 0
    }

    /// <summary>The engine really fights a 2-vs-2 team duel to a winning side. Control: WinnerOf/Fight sum health over a whole side, so a team
    /// of two is decided together; if a side were a single seat Fight would crash building the plan.</summary>
    [Fact]
    public void A_team_duel_plan_is_fought_by_the_engine_to_a_winner()
    {
        var t = Team(new TournamentRules(1) { TeamSize = 2 }, teamCount: 2, seed: 4);   // all computers: one 2-vs-2 duel
        var d = Assert.Single(t.NextRound());
        Assert.Equal((2, 2), (d.Plan.SideA.Count, d.Plan.SideB.Count));
        int side = Tournament.Fight(Pack, d.Plan);                                       // the real headless engine, two against two
        Assert.InRange(side, 0, 1);
        t.Report(d.Match, side);
        Assert.True(t.State.IsOver);
        Assert.Equal(1, t.State.Champion!.Won);
    }

    /// <summary>Two runs from the same seed give identical teams, members, pairings and duel seeds — nothing comes from the clock or a hash order.
    /// Control: a computer fill or pairing drawn from <c>Random.Shared</c> or dictionary order would differ between the two runs.</summary>
    [Fact]
    public void The_same_seed_gives_identical_teams_pairings_and_duels()
    {
        Tournament Make() => Team(new TournamentRules(3) { TeamSize = 3 }, teamCount: 3, seed: 99,
            new Tournament.Team(null, new[] { Person(0, "RoosterCat", "ice", "ice", "ice") }));

        static object Teams(Tournament t) =>
            t.State.Entrants.Select(e => (e.Id, e.Name, string.Join(",", e.Members!.Select(m => $"{m.Id}:{m.Name}:{string.Join('/', m.Schools)}")))).ToArray();
        static object Plans(IReadOnlyList<Tournament.Duel> ds) =>
            ds.Select(d => (d.Match, d.Plan.Seed, string.Join(",", d.Plan.SideA.Select(s => s.School)), string.Join(",", d.Plan.SideB.Select(s => s.School)))).ToArray();

        var a = Make();
        var b = Make();
        Assert.Equal(Teams(a), Teams(b));

        var rnd = new Random(1);
        while (!a.State.IsOver)
        {
            var da = a.NextRound();
            var db = b.NextRound();
            Assert.Equal(Plans(da), Plans(db));
            Assert.Equal(a.State.Matches, b.State.Matches);
            for (int i = 0; i < da.Count; i++) { int side = rnd.Next(2); a.Report(da[i].Match, side); b.Report(db[i].Match, side); }
        }
        Assert.Equal(
            a.State.Entrants.Select(e => (e.Id, e.Name, e.Place, e.Won, e.Lost)),
            b.State.Entrants.Select(e => (e.Id, e.Name, e.Place, e.Won, e.Lost)));
        Assert.NotNull(a.State.Champion);
    }

    /// <summary><see cref="Tournament.TeamOf"/> finds a member's team; a stranger is null.</summary>
    [Fact]
    public void TeamOf_finds_a_members_team()
    {
        var t = Team(new TournamentRules(1) { TeamSize = 2 }, teamCount: 3, seed: 1,
            new Tournament.Team("Reds", new[] { Person(5, "Zed", "myth") }));
        int? team = t.TeamOf(5);
        Assert.NotNull(team);
        Assert.Contains(t.State.Entrants.Single(e => e.Id == team).Members!, m => m.Id == 5);
        Assert.Null(t.TeamOf(999));
    }

    /// <summary>Control: team size 1 is a solo tournament and the team ctor refuses it; a team tournament is refused when the teams would not fit
    /// (teams x size &gt; 32, or fewer than 2 teams); and the solo ctor still builds solo entrants with a null Members (today's shape).</summary>
    [Fact]
    public void Team_size_one_uses_the_solo_constructor_and_oversized_team_tournaments_are_refused()
    {
        var pvp = DuelFormat.PvPAlternating;
        Assert.Throws<ArgumentException>(() => new Tournament(Pack, new TournamentRules(1) { TeamSize = 1 }, pvp, 50, Difficulty.Medium, Array.Empty<Tournament.Team>(), 2, 1));
        Assert.Throws<ArgumentException>(() => new Tournament(Pack, new TournamentRules(1) { TeamSize = 4 }, pvp, 50, Difficulty.Medium, Array.Empty<Tournament.Team>(), 9, 1));   // 9*4 = 36 > 32
        Assert.Throws<ArgumentException>(() => new Tournament(Pack, new TournamentRules(1) { TeamSize = 2 }, pvp, 50, Difficulty.Medium, Array.Empty<Tournament.Team>(), 1, 1));   // fewer than 2 teams

        var solo = new Tournament(Pack, new TournamentRules(1), pvp, 50, Difficulty.Medium, new[] { Person(0, "RoosterCat", "storm") }, 4, 1);
        Assert.All(solo.State.Entrants, e => Assert.Null(e.Members));                                          // solo keeps today's shape
    }
}
