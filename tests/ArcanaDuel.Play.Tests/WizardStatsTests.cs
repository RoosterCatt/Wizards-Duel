using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>The sandbox's base wizard stats (user, 2026-12-05 night): sliders that change every wizard of a duel, computer wizards too.</summary>
public sealed class WizardStatsTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static DuelChoices Choices(WizardStats stats) => new()
    {
        Seed = 8, SideSize = 2, PlayerSchool = "fire", OpponentSchool = "ice", Format = DuelFormat.PvE, Rules = new GameRules { Stats = stats },
    };

    private static IReadOnlyList<Combatant> Wizards(WizardStats stats)
    {
        var built = DuelSetup.Build(Pack, Choices(stats), new Passer());
        return built.State.TeamA.Concat(built.State.TeamB).ToArray();
    }

    private sealed class Passer : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    [Fact]
    public void The_stats_change_every_wizard_and_the_default_changes_nothing()
    {
        var plain = Wizards(new WizardStats());
        var stats = new WizardStats
        {
            Health = 150, StartingPips = 3, PowerPips = 10, Damage = 40, Resist = 20, Critical = 30, Block = 25, Pierce = 12, Accuracy = 5,
            HealingOut = 15, HealingIn = 35,
        };
        var changed = Wizards(stats);
        Assert.Equal(4, changed.Count);
        for (int i = 0; i < plain.Count; i++)
        {
            var (a, b) = (plain[i], changed[i]);
            Assert.Equal(a.Name, b.Name);                                           // the same wizards, only stronger
            Assert.Equal(Math.Round(a.MaxHealth * 1.5, MidpointRounding.AwayFromZero), b.MaxHealth);
            Assert.Equal(a.Pips.PlainPips + 3, b.Pips.PlainPips);
            Assert.Equal(Math.Min(1.0, a.PowerPipChance + 0.10), b.PowerPipChance, 6);
            Assert.Equal(a.DamageBoost + 0.40, b.DamageBoost, 6);
            foreach (var school in new[] { "fire", "ice", "storm", "myth", "life", "death", "balance", "star", "sun", "moon", "shadow" })
                Assert.Equal(a.ResistFor(school) + 0.20, b.ResistFor(school), 6);
            Assert.Equal(a.CritChance + 0.30, b.CritChance, 6);
            Assert.Equal(a.BlockChance + 0.25, b.BlockChance, 6);
            Assert.Equal(a.Pierce + 0.12, b.Pierce, 6);
            Assert.Equal(a.AccuracyBonus + 0.05, b.AccuracyBonus, 6);
            Assert.Equal(a.HealingOut + 0.15, b.HealingOut, 6);
            Assert.Equal(a.HealingIn + 0.35, b.HealingIn, 6);
        }

        // Control: the default is no change at all, and is not even written in the plan.
        Assert.Null(DuelSetup.PlanFor(Pack, Choices(new WizardStats())).Stats);
        Assert.Equal(stats, DuelSetup.PlanFor(Pack, Choices(stats)).Stats);
        var again = Wizards(new WizardStats());
        Assert.Equal(plain.Select(w => (w.MaxHealth, w.Pips.PlainPips, w.DamageBoost)), again.Select(w => (w.MaxHealth, w.Pips.PlainPips, w.DamageBoost)));
    }

    [Fact]
    public void A_plan_never_carries_stats_out_of_range()
    {
        var wild = new WizardStats { Health = 900, StartingPips = -2, PowerPips = -80, Pierce = 70 };
        Assert.False(wild.IsSane);
        var plan = DuelSetup.PlanFor(Pack, Choices(wild));
        Assert.Equal(new WizardStats { Health = 300, StartingPips = 0, PowerPips = -50, Pierce = 50 }, plan.Stats);
        Assert.True(plan.Stats!.IsSane);
        // The power pip chance stays between nothing and always.
        Assert.All(Wizards(new WizardStats { PowerPips = -50 }), w => Assert.InRange(w.PowerPipChance, 0.0, 1.0));
        Assert.All(Wizards(new WizardStats { PowerPips = 60 }), w => Assert.InRange(w.PowerPipChance, 0.0, 1.0));
    }

    [Fact]
    public void Settings_keep_the_stats_and_skip_wild_ones()
    {
        var stats = new WizardStats { Health = 120, PowerPips = -15, HealingIn = 40 };
        var back = Settings.Parse(new Settings { Rules = new GameRules { PvESeconds = 45, Stats = stats } }.ToJson());
        Assert.Equal(new GameRules { PvESeconds = 45, Stats = stats }, back.Rules);
        // A value no slider offers is not read (as the other settings): that stat stays where it starts, the others are kept.
        var wild = Settings.Parse(new Settings { Rules = new GameRules { Stats = new WizardStats { Health = 5000, Damage = -9, Block = 30 } } }.ToJson());
        Assert.Equal(new WizardStats { Block = 30 }, wild.Rules.Stats);
        Assert.Equal(new WizardStats(), Settings.Parse(new Settings().ToJson()).Rules.Stats);          // control: none set, none read
    }

    [Fact]
    public void A_duel_with_stats_plays_back_the_same()
    {
        var stats = new WizardStats { Health = 60, Damage = 80, Critical = 40 };
        using var live = DuelSession.Start(Pack, Choices(stats) with { SideSize = 1 });
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 8).Run(TimeSpan.FromSeconds(60), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);
        var replay = live.Record("Stats", "0.8.3");
        Assert.Equal(stats, replay.Plan.Stats);

        using var again = replay.Play(Pack);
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
            .Select(s => string.Join(' ', s.After.Wizards.Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}/{w.MaxHealth}"))));
        Assert.Equal(Healths(steps), Healths(seen));
    }
}
