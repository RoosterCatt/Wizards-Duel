using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>4 against 8 through the plan (boss-4v8.md, 0.8.3): <see cref="DuelPlan.SplitTeam"/> and <see cref="DuelPlan.StartingTeam"/> reach Core,
/// a duel of it plays to its end and plays back the same, and a plan from elsewhere with a split that can not be is refused.</summary>
public sealed class SplitSidePlayTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private sealed class Passer : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    /// <summary>Four wizards against eight computer wizards, side B split, the wizards first.</summary>
    private static DuelPlan FourAgainstEight(int seed = 7)
    {
        var eight = DuelSetup.PlanFor(Pack, new DuelChoices { Seed = seed, SideSize = 8, PlayerSchool = "fire", OpponentSchool = "storm", Format = DuelFormat.PvE });
        return eight with { SideA = eight.SideA.Take(4).ToArray(), SplitTeam = 1, StartingTeam = 0 };
    }

    [Fact]
    public void The_split_and_the_first_side_reach_the_engine()
    {
        var built = DuelSetup.Build(Pack, FourAgainstEight(), new Seat(0, 0), _ => new Passer());
        Assert.Equal(1, built.State.SplitTeam);
        Assert.Equal(0, built.StartingTeam);
        var plain = DuelSetup.Build(Pack, DuelSetup.PlanFor(Pack, new DuelChoices { Seed = 7, SideSize = 4 }), new Seat(0, 0), _ => new Passer());
        Assert.Null(plain.State.SplitTeam);                         // control: an ordinary plan splits nothing
        Assert.Null(plain.StartingTeam);                            // and the engine still rolls who starts
    }

    [Theory]
    [InlineData(0, null)]       // side A has four: no split
    [InlineData(2, null)]       // no such side
    [InlineData(1, 2)]          // no such first side
    public void A_split_that_can_not_be_is_refused(int split, int? first)
    {
        var bad = FourAgainstEight() with { SplitTeam = split, StartingTeam = first };
        Assert.False(bad.HasSaneTurns);
        Assert.Throws<ArgumentException>(() => DuelSetup.Build(Pack, bad, new Seat(0, 0), _ => new Passer()));
        Assert.True(FourAgainstEight().HasSaneTurns);               // control
        var half = FourAgainstEight() with { SideB = FourAgainstEight().SideB.Take(6).ToArray() };
        Assert.False(half.HasSaneTurns);                            // a split side of six is not two teams of four
    }

    [Fact]
    public void Four_against_eight_plays_to_the_end_the_teams_take_turns_and_it_plays_back_the_same()
    {
        using var live = DuelSession.Start(Pack, FourAgainstEight(), new Seat(0, 0), link: null);
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 7).Run(TimeSpan.FromSeconds(90), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);
        Assert.Equal(0, steps.OfType<DuelStep.DuelStarted>().Single().After.StartingTeam);

        // Who cast in each round: side B's first team in odd rounds, its second team in even ones; side A in every round it has somebody up.
        int round = 0;
        var castsOfB = new List<(int Round, int Position)>();
        foreach (var s in steps)
        {
            if (s is DuelStep.RoundStarted r) round = r.Round;
            if (s is DuelStep.Cast { Arrives: false } c && c.Caster.Team == 1 && c.Before[c.Caster].Minion is null) castsOfB.Add((round, c.Caster.Position));
        }
        Assert.NotEmpty(castsOfB);
        Assert.All(castsOfB, c => Assert.Equal(c.Round % 2 == 1 ? 0 : 1, c.Position / DuelState.SplitSize));
        Assert.Contains(castsOfB, c => c.Position >= 4);            // control: the second team does cast

        var replay = live.Record("Four against eight", "0.8.3");
        Assert.Equal((1, 0), (replay.Plan.SplitTeam, replay.Plan.StartingTeam));
        using var again = replay.Play(Pack);
        var seen = new List<DuelStep>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(90))
        {
            if (again.TryTake() is not { } s) { Thread.Sleep(1); continue; }
            seen.Add(s);
            again.Finished(s);
            if (s is DuelStep.DuelOver) break;
        }
        static string Healths(IEnumerable<DuelStep> all) => string.Join("\n", all.Where(s => s is not DuelStep.ChoosePrompt)
            .Select(s => string.Join(' ', s.After.Wizards.Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}"))));
        Assert.Equal(Healths(steps), Healths(seen));

        // A replay file whose split can not be is not played; the same file with the split it had is.
        string path = Path.Combine(Path.GetTempPath(), $"split-{Guid.NewGuid():N}{Replay.Extension}");
        try
        {
            replay.Save(path);
            Assert.NotNull(Replay.Load(Pack, path, out _));
            (replay with { Plan = replay.Plan with { SplitTeam = 0 } }).Save(path);
            Assert.Null(Replay.Load(Pack, path, out _));
        }
        finally { File.Delete(path); }
    }
}
