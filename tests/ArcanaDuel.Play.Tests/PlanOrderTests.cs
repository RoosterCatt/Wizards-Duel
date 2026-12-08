using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>PvE: everybody picks at the same time, then side one casts, then side two (user, 2026-12-05, S3). Who of a side picks first must
/// change nothing, so the people at one computer may pick first without the duel coming out other than on the other computers.</summary>
public sealed class PlanOrderTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private static DuelPlan Computers(int seed, int side, DuelFormat format)
    {
        var plan = DuelSetup.PlanFor(Pack, new DuelChoices { Seed = seed, SideSize = side, Format = format });
        return plan with { SideA = plan.SideA.Select(s => s with { Person = null }).ToArray() };
    }

    /// <summary>A whole duel of computers: rounds and every wizard's health at the end, in turn order.</summary>
    private static (int Rounds, int[] Health, List<string> Events) Fight(DuelPlan plan, Func<Combatant, int>? first)
    {
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => throw new InvalidOperationException("no people here"));
        var dice = new Dictionary<Combatant, IRandom>(ReferenceEqualityComparer.Instance);
        var engine = new DuelEngine(new SeededRandom(plan.Seed))
        {
            TreasureDice = c => dice.TryGetValue(c, out var d) ? d : dice[c] = DuelSession.TreasureDiceFor(plan.Seed, built.Seats.Turn(built.Seats.SeatOf(c))),
            PlanFirst = first,
        };
        var events = new List<string>();
        var end = engine.Run(built.State, built.Controllers, DuelSession.MaxRounds, plan.Format, built.StartingTeam, e => events.Add(e.GetType().Name));
        return (end.Rounds, built.State.TeamA.Concat(built.State.TeamB).Where(c => c.AsMinion is null).Select(c => c.Health).ToArray(), events);
    }

    [Theory]
    [InlineData(4, 2)]
    [InlineData(9, 4)]
    [InlineData(21, 3)]
    public void In_PvE_who_picks_first_changes_nothing(int seed, int side)
    {
        var plan = Computers(seed, side, DuelFormat.PvE);
        var asTurns = Fight(plan, null);
        var lastFirst = Fight(plan, c => -c.Name.Length);                 // some other order
        Assert.Equal(asTurns.Rounds, lastFirst.Rounds);
        Assert.Equal(asTurns.Health, lastFirst.Health);
        // The same things happen; only what is told while picking may come in another order.
        Assert.Equal(asTurns.Events.Order(StringComparer.Ordinal), lastFirst.Events.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Treasure_dice_are_the_same_on_every_computer_and_different_for_every_place()
    {
        int Roll(int seed, Seat place) => (int)(DuelSession.TreasureDiceFor(seed, place).NextDouble() * 1_000_000_000);
        Assert.Equal(Roll(7, new Seat(1, 2)), Roll(7, new Seat(1, 2)));
        var all = new[] { new Seat(0, 0), new Seat(0, 1), new Seat(1, 0), new Seat(1, 1), new Seat(0, 3), new Seat(1, 3) }.Select(p => Roll(7, p)).ToArray();
        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.NotEqual(Roll(7, new Seat(0, 0)), Roll(8, new Seat(0, 0)));
    }

    [Fact]
    public void The_turn_times_are_kept_and_a_time_that_is_no_choice_is_not_taken()
    {
        var rules = new GameRules { PvESeconds = 45, PvPSeconds = 0 };
        var back = Settings.Parse((new Settings { Rules = rules }).ToJson()).Rules;
        Assert.Equal((45, 0), (back.PvESeconds, back.PvPSeconds));
        Assert.Equal((45, 0), (back.SecondsFor(DuelFormat.PvE), back.SecondsFor(DuelFormat.PvPAlternating)));
        var odd = Settings.Parse("{\"rules\":{\"pveSeconds\":37,\"pvpSeconds\":-5}}").Rules;
        Assert.Equal((new GameRules().PvESeconds, new GameRules().PvPSeconds), (odd.PvESeconds, odd.PvPSeconds));
        Assert.Equal(30, GameRules.Fit(33));
        Assert.Equal(0, GameRules.Fit(-4));
    }
}
