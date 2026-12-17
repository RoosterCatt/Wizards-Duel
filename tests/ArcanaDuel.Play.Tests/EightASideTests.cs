using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>8 against 8 (0.8.3): up to eight wizards a side. Lobby capacity and tournament entrants were raised to 32 in 0.8.4.3 (U14).</summary>
public sealed class EightASideTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    [Fact]
    public void Eight_a_side_plays_to_the_end_and_plays_back_the_same()
    {
        using var live = DuelSession.Start(Pack, new DuelChoices { Seed = 21, SideSize = 8, PlayerSchool = "fire", OpponentSchool = "fire", Format = DuelFormat.PvE });
        var first = live.View;
        Assert.Equal(16, first.Wizards.Count);
        foreach (int team in new[] { 0, 1 })
            Assert.Equal(Enumerable.Range(0, 8), first.Wizards.Where(w => w.Seat.Team == team).Select(w => w.Seat.Position).Order());
        // Many of one school: every wizard still has a first name of its own.
        var firsts = first.Wizards.Select(w => w.Name.Split(' ')[0]).ToArray();
        Assert.Equal(firsts.Length, firsts.Distinct().Count());

        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 21).Run(TimeSpan.FromSeconds(60), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);

        using var again = live.Record("Eight", "0.8.3").Play(Pack);
        var seen = new List<DuelStep>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(60))
        {
            if (again.TryTake() is not { } s) { Thread.Sleep(1); continue; }
            seen.Add(s);
            again.Finished(s);
            if (s is DuelStep.DuelOver) break;
        }
        static string Healths(IEnumerable<DuelStep> all) => string.Join("\n", all.Where(s => s is not DuelStep.ChoosePrompt)
            .Select(s => string.Join(' ', s.After.Wizards.Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}"))));
        Assert.Equal(Healths(steps), Healths(seen));
    }

    [Theory]
    [InlineData(8, 8)]
    [InlineData(9, 8)]      // control: more than eight is cut to eight
    [InlineData(0, 1)]
    public void A_side_has_one_to_eight(int asked, int got)
    {
        var plan = DuelSetup.PlanFor(Pack, new DuelChoices { Seed = 2, SideSize = asked });
        Assert.Equal((got, got), (plan.SideA.Count, plan.SideB.Count));
        var nine = plan with { SideA = plan.SideA.Concat(new[] { plan.SideA[0] }).ToArray() };
        if (got == 8) Assert.Throws<ArgumentException>(() => DuelSetup.Build(Pack, nine, new Seat(0, 0), _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void A_lobby_holds_thirtytwo_and_eight_a_side()
    {
        Assert.Equal(32, Lobby.MaxPeople);                               // U14 (0.8.4.3): 32, decoupled from the ≤8 duel side size
        using var host = HostLobby.Alone(Pack, "RoosterCat", new DuelChoices { SideSize = 8 }, out _)!;
        Assert.Equal(8, host.State.SideSize);
        using var nine = HostLobby.Alone(Pack, "RoosterCat", new DuelChoices { SideSize = 9 }, out _)!;
        Assert.Equal(8, nine.State.SideSize);
    }

    [Fact]
    public void Settings_keep_eight_a_side_and_a_tournament_of_sixteen()
    {
        var s = new Settings { LastChoices = new DuelChoices { SideSize = 8 }, TournamentSize = 16 };
        var back = Settings.Parse(s.ToJson());
        Assert.Equal((8, 16), (back.LastChoices.SideSize, back.TournamentSize));
        var odd = Settings.Parse(new Settings { LastChoices = new DuelChoices { SideSize = 9 }, TournamentSize = 33 }.ToJson());
        Assert.Equal((1, 8), (odd.LastChoices.SideSize, odd.TournamentSize));     // control: out of range (>32, U14 widened the set to 2..32) is not read
        Assert.Equal(8, new Settings().TournamentSize);                              // a new player still starts with eight
    }

    [Fact]
    public void A_tournament_has_two_to_thirtytwo()
    {
        Assert.Equal(32, Tournament.MaxEntrants);                        // U14 (0.8.4.3): up to 32 entrants
        var people = new (int, string, IReadOnlyList<WizardChoice>)[] { (0, "RoosterCat", new[] { new WizardChoice("storm") }) };
        var t = new Tournament(Pack, new TournamentRules(), DuelFormat.PvPAlternating, 50, Difficulty.Medium, people, size: 32, seed: 4);
        Assert.Equal(32, t.State.Entrants.Count);
        Assert.Equal(32, t.State.Entrants.Select(e => e.Name).Distinct().Count());
        Assert.Equal(16, t.NextRound().Count);
        // control: one past the cap is refused, with the 2-to-32 message.
        var over = Assert.Throws<ArgumentException>(() => new Tournament(Pack, new TournamentRules(), DuelFormat.PvPAlternating, 50, Difficulty.Medium, people, size: 33, seed: 4));
        Assert.StartsWith("A tournament has 2 to 32 entrants.", over.Message);
    }
}
