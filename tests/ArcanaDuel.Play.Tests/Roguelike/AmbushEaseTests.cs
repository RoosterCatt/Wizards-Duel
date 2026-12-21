using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[user 2026-12-18] An ambush one player faces alone: three enemies have 60% of their health, four have 40%, and they gain a pip only every other round.</summary>
public class AmbushEaseTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private static Run Hero(int level = 20) => Runs.New(4242, "fire", 1, Pack) with { Level = level, Health = WizardLevels.Exact("fire", level).Health };
    private static MapNode Qm(int level = 20) => Fx.Node(level, EventKind.Mystery, 7);
    private static RunDuelPlan Ambush(int enemies, Run? run = null) => RunDuels.ForMystery(run ?? Hero(), Qm(), Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = enemies });
    private static DuelSetup.Built Build(DuelPlan plan) => DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));

    [Theory]
    [InlineData(3, 60)]
    [InlineData(4, 40)]
    public void The_enemies_are_weaker_and_slower_and_everything_else_is_as_it_was(int enemies, int percent)
    {
        var eased = Ambush(enemies).Plan;
        Assert.All(eased.SideB, s => Assert.Equal((percent, true), (s.HealthPercent, s.SlowPips)));
        Assert.Equal((100, false, enemies - 1), (eased.SideA[0].HealthPercent, eased.SideA[0].SlowPips, eased.SideA[0].ExtraStartingPips));

        // The same plan without the easing: the built enemies have exactly the share, the player is the same.
        var before = eased with { SideB = eased.SideB.Select(s => s with { HealthPercent = 100, SlowPips = false }).ToArray() };
        var (now, then) = (Build(eased).State, Build(before).State);
        Assert.Equal(then.TeamB.Select(c => c.Name), now.TeamB.Select(c => c.Name));
        Assert.Equal(then.TeamB.Select(c => Math.Max(1, (int)Math.Round(c.MaxHealth * percent / 100m, MidpointRounding.AwayFromZero))), now.TeamB.Select(c => c.MaxHealth));
        Assert.All(now.TeamB, c => Assert.True(c.SlowPips && c.Health == c.MaxHealth));
        Assert.All(then.TeamB, c => Assert.False(c.SlowPips));
        Assert.Equal((then.TeamA[0].Health, then.TeamA[0].MaxHealth, false), (now.TeamA[0].Health, now.TeamA[0].MaxHealth, now.TeamA[0].SlowPips));
    }

    [Fact]
    public void A_plain_wizard_seat_is_eased_too()
    {
        // Without enemies of its own in the card file (the pack without them; every floor has them since 0.8.4.4) an ambush seats plain wizards: the other branch of the build.
        var run = Runs.New(4242, "fire", 2, Pack);
        var plan = RunDuels.ForMystery(run, Fx.Node(60, EventKind.Mystery, 7), Fx.NoEnemyContent, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 }).Plan;
        Assert.All(plan.SideB, s => Assert.Null(s.Character));
        Assert.All(Build(plan).State.TeamB, c => Assert.True(c.SlowPips && c.Health == c.MaxHealth && c.MaxHealth < WizardLevels.Exact(c.SchoolId, 60).Health));
    }

    [Fact]
    public void No_other_fight_is_eased_and_neither_is_a_party()
    {
        var run = Hero();
        var plans = new List<DuelPlan>
        {
            RunDuels.Duel(run, Fx.Node(20, EventKind.Duel), Pack).Plan,
            RunDuels.ForMystery(run, Qm(), Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 }).Plan,
            RunDuels.ForMystery(run, Qm(), Pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = 18 }).Plan,
            RunDuels.ForMystery(run, Qm(), Pack, new MysteryOutcome(MysteryKind.Miniboss)).Plan,
        };
        var party = new[] { new CoopPlayer(run, "Ann"), new CoopPlayer(Hero() with { School = "ice" }, "Ben") };
        plans.Add(RunCoop.CoopForMystery(party, Qm(), Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 }).Plan);
        Assert.All(plans.SelectMany(p => p.SideA.Concat(p.SideB)), s => Assert.Equal((100, false), (s.HealthPercent, s.SlowPips)));

        // A party that is down to one is a lone player.
        var last = RunCoop.CoopForMystery(party.Take(1).ToArray(), Qm(), Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 }).Plan;
        Assert.All(last.SideB, s => Assert.Equal((60, true), (s.HealthPercent, s.SlowPips)));
    }

    [Fact]
    public void Experience_goes_by_the_enemies_not_by_their_health()
    {
        var eased = Ambush(4);
        var before = eased with { Plan = eased.Plan with { SideB = eased.Plan.SideB.Select(s => s with { HealthPercent = 100, SlowPips = false }).ToArray() } };
        Assert.Equal(Runs.EnemyXp(Pack, before), Runs.EnemyXp(Pack, eased));
    }

    [Fact]
    public void The_easing_travels_in_the_plan_and_an_older_plan_has_none()
    {
        var seat = Ambush(4).Plan.SideB[0];
        var back = JsonSerializer.Deserialize<SeatPlan>(JsonSerializer.Serialize(seat))!;
        Assert.Equal((40, true), (back.HealthPercent, back.SlowPips));
        var old = JsonSerializer.Deserialize<SeatPlan>("""{"School":"fire"}""")!;
        Assert.Equal((100, false), (old.HealthPercent, old.SlowPips));
    }

    /// <summary>The page before the fight says "weaker" and "slow" only when it is so: never for a party, and never for two enemies.</summary>
    [Theory]
    [InlineData(1, 3, " They are weaker than usual, and slow to gather pips.")]
    [InlineData(1, 2, "")]
    [InlineData(2, 4, "")]
    public void The_words_before_an_ambush_say_what_is_true(int players, int enemies, string rest)
    {
        var party = Enumerable.Range(0, players).Select(i => new CoopPlayer(Hero(), "P" + i)).ToArray();
        var plan = players == 1 ? Ambush(enemies).Plan : RunCoop.CoopForMystery(party, Qm(), Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = enemies }).Plan;
        Assert.Equal($"An ambush! {plan.SideB.Count} enemies leap out at you." + rest, RunWords.Ambush(plan));
        Assert.Equal(" They are slow to gather pips.", RunWords.Ambush(plan with { SideB = plan.SideB.Select(s => s with { HealthPercent = 100, SlowPips = true }).ToArray() })[$"An ambush! {plan.SideB.Count} enemies leap out at you.".Length..]);
    }
}
