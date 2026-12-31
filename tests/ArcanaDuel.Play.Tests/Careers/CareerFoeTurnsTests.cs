using System.Collections.Concurrent;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;
using Xunit.Abstractions;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>The enemies of career mode do something (user, 2026-12-27: "I'm fighting Freezer Burn Dragon and it doesn't seem to be doing anything"). Their hands filled up with cards they had no use for, so nothing new
/// came, and they passed for the rest of the fight.</summary>
public class CareerFoeTurnsTests(ITestOutputHelper say)
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private sealed record Told(string Who, int Turns, int Passes, int Longest);

    private static IReadOnlyList<Told> Play(string place, CareerFightKind kind, int number, int seed, int level, string school = "ice", Func<SeatPlan, SeatPlan>? change = null)
    {
        var c = Career.New(new Guid(1, 2, 3, new byte[8]), 100 + seed, school, Pack);
        c = c with { Wizard = c.Wizard with { Level = level, Health = WizardLevels.Exact(school, level).Health } };
        c = c.With(place, PlaceState.New with { Level = CareerMap.For(place).Level });
        var plan = CareerDuels.Fight(c, new[] { new CoopPlayer(c.Wizard, "") }, place, kind, number, Pack).Duel;
        plan = plan with { Plan = plan.Plan with { TurnSeconds = 0, SideB = plan.Plan.SideB.Select(s => (change ?? (x => x))(s with { HealthPercent = 100 })).ToArray() } };
        using var live = DuelSession.Start(Pack, plan);
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, seed).Run(TimeSpan.FromSeconds(90), steps.Add);
        return plan.Plan.SideB.Select((s, i) =>
        {
            int turns = 0, passes = 0, row = 0, most = 0;
            foreach (var step in steps)
                if (step is DuelStep.Cast { IsCheat: false } cast && cast.Caster == new Seat(1, i)) { turns++; row = 0; }
                else if (step is DuelStep.Passed pass && pass.Seat == new Seat(1, i)) { turns++; passes++; most = Math.Max(most, ++row); }
            return new Told(s.Character!, turns, passes, most);
        }).ToArray();
    }

    private static readonly Func<SeatPlan, SeatPlan> Dragon = s => new SeatPlan("ice") { Character = "rogue.freezer-burn-dragon", CardLevelCap = 35, FoeLevel = 35, ReshuffleWhenEmpty = true, NeverStuck = s.NeverStuck };

    /// <summary>User, 2026-12-30: "a mini boss at the end of each dungeon. It should be related to that school". One in four was of another school.</summary>
    [Fact]
    public void The_mini_boss_at_the_end_of_a_dungeon_is_of_the_school_of_its_island()
    {
        var places = CareerMap.All.Where(p => p.School is not null).ToArray();
        Assert.Equal(7, places.Length);
        foreach (var place in places)
            for (int seed = 1; seed <= 24; seed++)
            {
                var c = Career.New(new Guid(1, 2, 3, new byte[8]), 100 + seed, "fire", Pack);
                var foe = Pack.CharacterById(CareerDuels.Fight(c, new[] { new CoopPlayer(c.Wizard, "") }, place.Id, CareerFightKind.Room, CareerLevels.DungeonRooms - 1, Pack).Duel.Plan.SideB[0].Character!);
                Assert.Equal((RoguelikeKind.Miniboss, place.School), (foe.Roguelike!.Kind, foe.Build.SchoolId));
            }
    }

    [Fact]
    public void The_dragon_does_something()
    {
        var with = Enumerable.Range(1, 4).SelectMany(seed => Play("freezer-fjord", CareerFightKind.Room, 2, seed, 35, change: Dragon)).ToArray();
        // Control: the same dragon without the rule.
        var without = Enumerable.Range(1, 4).SelectMany(seed => Play("freezer-fjord", CareerFightKind.Room, 2, seed, 35, change: s => Dragon(s) with { NeverStuck = false })).ToArray();
        say.WriteLine($"with {string.Join(", ", with.Select(t => $"{t.Passes}/{t.Turns} row {t.Longest}"))}\nwithout {string.Join(", ", without.Select(t => $"{t.Passes}/{t.Turns} row {t.Longest}"))}");
        Assert.All(with, t => Assert.InRange(t.Longest, 0, 2));
        Assert.True(Share(with) < Share(without), $"{Share(with):0.00} against {Share(without):0.00}");
    }

    private static double Share(IEnumerable<Told> all) => all.Sum(t => t.Passes) / (double)Math.Max(1, all.Sum(t => t.Turns));

    [Fact]
    public void Nobody_in_career_mode_sits_still()
    {
        var jobs = CareerMap.All.Where(p => p.Kind != PlaceKind.Square).SelectMany(p => new[] { (CareerFightKind.Path, 5), (CareerFightKind.Room, 1), (CareerFightKind.Room, 2), (CareerFightKind.Boss, 0) }.Select((k, i) => (p, k, Seed: i + 1))).ToArray();
        var (all, before) = (new ConcurrentBag<(string Place, Told Told)>(), new ConcurrentBag<Told>());
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 3 }, j =>
        {
            string school = new[] { "ice", "fire", "life" }[j.Seed % 3];
            foreach (var t in Play(j.p.Id, j.k.Item1, j.k.Item2, j.Seed, j.p.Level, school)) all.Add((j.p.Id, t));
            if (j.k.Item1 == CareerFightKind.Path) foreach (var t in Play(j.p.Id, j.k.Item1, j.k.Item2, j.Seed, j.p.Level, school, s => s with { NeverStuck = false })) before.Add(t);
        });
        foreach (var g in all.GroupBy(a => a.Place)) say.WriteLine($"{g.Key,-20} passes {100 * Share(g.Select(x => x.Told)),3:0}%, most in a row {g.Max(x => x.Told.Longest)} ({g.MaxBy(x => x.Told.Longest).Told.Who})");
        say.WriteLine($"all {100 * Share(all.Select(a => a.Told)):0.0}%");
        Assert.All(all, a => Assert.True(a.Told.Longest <= 6, $"{a.Told.Who} in {a.Place} passed {a.Told.Longest} times in a row"));
        // Control: without the rule some of them never get going again.
        Assert.True(before.Max(t => t.Longest) > 20, $"at most {before.Max(t => t.Longest)}");
    }
}
