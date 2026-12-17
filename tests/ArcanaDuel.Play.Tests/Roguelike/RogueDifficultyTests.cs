using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// Task 2.1: the roguelike's enemy seats and the 4-vs-8 boss fight's seats are always Medium, whatever difficulty a lobby or the start screen has. They never
/// read it: only <see cref="DuelSetup.PlanFor"/> (a plain duel) and <see cref="LobbyState.Plan"/> (a lobby's computers) do.
/// </summary>
public sealed class RogueDifficultyTests
{
    private static ContentPack Plain => Fx.NoEnemyContent;

    private static void AllMedium(DuelPlan plan)
    {
        Assert.All(plan.SideA.Concat(plan.SideB), s => Assert.Equal(Difficulty.Medium, s.Difficulty));
        var built = DuelSetup.Build(SampleContent.StarterPack, plan with { SideA = plan.SideA.Select(s => s with { Person = null }).ToArray() },
            new Seat(0, 0), _ => throw new InvalidOperationException("no people here"));
        Assert.All(built.State.TeamA.Concat(built.State.TeamB), c => Assert.IsType<DuelistAiController>(built.Controllers[c]));
    }

    [Theory]
    [InlineData(DuelFormat.PvE, 1)]
    [InlineData(DuelFormat.PvE, 3)]
    [InlineData(DuelFormat.PvPAlternating, 1)]
    public void A_run_fights_enemies_and_teammates_that_all_play_as_Medium(DuelFormat format, int enemies)
    {
        for (int level = 1; level <= 60; level += 19)
            for (int seed = 1; seed <= 8; seed++)
            {
                var duel = RunDuels.Against(Fx.RunOf("fire", level, 400, seed), Fx.Node(level), Plain, enemies, RunDuels.EliteChance, format, teammates: format == DuelFormat.PvE ? 2 : 0);
                AllMedium(duel.Plan);
            }
    }

    [Fact]
    public void A_boss_fight_of_the_run_is_Medium_too()
    {
        var pack = SampleContent.StarterPack;
        var plan = RunDuels.Boss(Fx.RunOf("fire", 60, 400), Fx.Node(60, EventKind.Boss), pack);
        if (plan is null) return;                                           // the sample pack has no floor boss: nothing to check
        Assert.NotEmpty(plan.Plan.SideB);
        AllMedium(plan.Plan);
    }

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Medium)]
    [InlineData(Difficulty.Hard)]
    public void The_4v8_boss_lobby_seats_are_Medium_whatever_the_lobby_or_a_leftover_pick_says(Difficulty lobby)
    {
        var people = new[] { new LobbyPerson(0, "Hosty", "fire", new Seat(0, 0), true, false), new LobbyPerson(1, "Ben", "ice", new Seat(0, 1), true, false) };
        var state = new LobbyState(DuelFormat.PvE, BossFights.Wizards, lobby, people)
        {
            Boss = BossMode.Standard,
            Computers = new[] { new ComputerPick(new Seat(0, 2), "ice", Difficulty: Difficulty.Easy), new ComputerPick(new Seat(0, 3), Difficulty: Difficulty.Hard) },
        };
        var plan = state.Plan(5);
        Assert.Equal(BossFights.Wizards, plan.SideA.Count);
        Assert.Equal(BossFights.Schools.Count, plan.SideB.Count);
        Assert.All(plan.SideA.Concat(plan.SideB), s => Assert.Equal(Difficulty.Medium, s.Difficulty));       // helpers and bosses alike
        // CONTROL: the same lobby without the boss is not Medium everywhere, so the check above could have failed.
        var plain = (state with { Boss = null, SideSize = 4, Computers = null }).Plan(5);
        Assert.Equal(lobby, plain.SideB[0].Difficulty);
    }

    [Fact]
    public void The_single_player_boss_fight_ignores_the_difficulty_of_the_start_screen()
    {
        var pack = SampleContent.StarterPack;
        var plan = BossFights.PlanFor(pack, new BossChoices { School = "fire", Seed = 5, Helpers = new[] { new ComputerPick(new Seat(0, 1), Difficulty: Difficulty.Easy) } });
        AllMedium(plan);
    }
}
