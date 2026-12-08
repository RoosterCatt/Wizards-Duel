using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>Fast PvP as a rule of the sandbox (user, 2026-12-05 night), as Wizard101's Quick Match tournaments.</summary>
public sealed class FastPvPPlayTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static DuelChoices Choices(bool fast, DuelFormat format = DuelFormat.PvPAlternating) => new()
    {
        Seed = 5, SideSize = 1, PlayerSchool = "fire", OpponentSchool = "storm", Format = format, Rules = new GameRules { FastPvP = fast },
    };

    private sealed class Passer : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    [Fact]
    public void Only_duels_against_people_are_fast()
    {
        Assert.True(DuelSetup.PlanFor(Pack, Choices(true)).FastPvP);
        Assert.False(DuelSetup.PlanFor(Pack, Choices(true, DuelFormat.PvE)).FastPvP);            // against computers alone: never
        Assert.False(DuelSetup.PlanFor(Pack, Choices(false)).FastPvP);                           // control: off
        var forged = DuelSetup.PlanFor(Pack, Choices(false, DuelFormat.PvE)) with { FastPvP = true };
        Assert.False(DuelSetup.Build(Pack, forged, new Seat(0, 0), _ => new Passer()).State.FastPvP);
        Assert.True(DuelSetup.Build(Pack, DuelSetup.PlanFor(Pack, Choices(true)), new Seat(0, 0), _ => new Passer()).State.FastPvP);
    }

    [Fact]
    public void Settings_keep_it()
    {
        Assert.True(Settings.Parse(new Settings { Rules = new GameRules { FastPvP = true } }.ToJson()).Rules.FastPvP);
        Assert.False(Settings.Parse(new Settings().ToJson()).Rules.FastPvP);
    }

    [Fact]
    public void The_cards_show_the_boost_and_the_pierce_and_the_log_says_it()
    {
        using var fast = DuelSession.Start(Pack, Choices(true));
        using var plain = DuelSession.Start(Pack, Choices(false));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!(fast.IsChoosing && plain.IsChoosing) && sw.Elapsed < TimeSpan.FromSeconds(20))
        {
            foreach (var s in new[] { fast, plain })
                if (s.TryTake() is { } step) s.Finished(step);
                else Thread.Sleep(1);
        }
        Assert.True(fast.IsChoosing && plain.IsChoosing);
        int round = fast.View.Round;
        Assert.Equal(DuelState.FastBoostAt(round), fast.View.FastBoost, 9);
        double k = 1 + DuelState.FastBoostAt(round);
        int hits = 0;
        foreach (var card in fast.View.Hand)
        {
            var was = plain.View.Hand.Single(c => c.Id == card.Id).Spell;
            Assert.Equal(was.Id, card.Spell.Id);
            if (was.Effects.FirstOrDefault(e => e is DamageEffect) is DamageEffect d)
            {
                var now = (DamageEffect)card.Spell.Effects.First(e => e is DamageEffect);
                Assert.Equal((int)Math.Round(d.Min * k, MidpointRounding.AwayFromZero), now.Min);
                Assert.Equal(was.Pierce, card.Spell.Pierce, 9);              // the card itself keeps its own pierce
                Assert.Equal(0.20, card.FastPierce, 9);                      // Fast PvP's is shown apart
                hits++;
            }
            else if (!was.HurtsAnybody) { Assert.Equal(was, card.Spell); Assert.Equal(0, card.FastPierce); }     // control: a card that hurts nobody is as it was
        }
        Assert.True(hits > 0, "no attack in the hand");
        Assert.All(plain.View.Hand, c => Assert.Equal(0, c.FastPierce));                                           // control: not fast, nothing shown
        Assert.Contains("Fast PvP: damage +10%, pierce +20%.", string.Concat(LogText.For(new DuelStep.RoundStarted(1) { Before = fast.View, After = fast.View }).SelectMany(l => l.Parts).Select(p => p.Text)));
    }

    [Fact]
    public void A_fast_duel_plays_back_the_same()
    {
        using var live = DuelSession.Start(Pack, Choices(true) with { Format = DuelFormat.PvPAlternating });
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 5).Run(TimeSpan.FromSeconds(60), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);
        var replay = live.Record("Fast", "0.8.3");
        Assert.True(replay.Plan.FastPvP);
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
            .Select(s => string.Join(' ', s.After.Wizards.Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}"))));
        Assert.Equal(Healths(steps), Healths(seen));
    }
}
