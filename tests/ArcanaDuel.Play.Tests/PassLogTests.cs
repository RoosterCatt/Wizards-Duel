using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// P1 note 11 (user 2026-12-09): "the combat log should say if someone passes, in all modes". The duel screens of both games print
/// <see cref="LogText.Short"/> for every step (App <c>DuelScreen.ApplyVisuals</c>, Gl2D the same), and the short log left passes out, so a wizard that passed was
/// silent. These tests play real duels through <see cref="DuelSession"/> in each mode, make the person pass, and read what the SCREEN's log text says for that step.
/// Display only: nothing here (or in the fix) touches a roll or the order of steps.
/// </summary>
[Collection(Alone.Name)]
public sealed class PassLogTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Own = new(0, 0);

    public static IEnumerable<object[]> Modes() => new[]
    {
        new object[] { "solo PvE" },
        new object[] { "team PvE" },
        new object[] { "PvP" },
        new object[] { "boss" },
        new object[] { "roguelike" },
    };

    private static DuelSession Start(string mode)
    {
        switch (mode)
        {
            case "solo PvE":
                return DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 1, Seed = 13, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });
            case "team PvE":
                return DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = 13, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });
            case "PvP":
                return DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 1, Seed = 13, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });
            case "boss":
                return DuelSession.Start(Pack, new BossChoices { School = "fire", Mode = BossMode.Standard, Seed = 5 });
            case "roguelike":
                var run = Runs.New(11, "ice", 1, Pack);
                return DuelSession.Start(Pack, RunDuels.Duel(run, Runs.NextNodes(run)[0], Pack));
            default:
                throw new ArgumentException(mode);
        }
    }

    /// <summary>Plays until the person's own turn has been resolved (a pass or a cast) and gives every step seen, in order. <paramref name="pass"/>: the person passes at
    /// their first prompt; otherwise they cast the first card they can pay at the enemy (or themselves), the control.</summary>
    private static List<DuelStep> PlayOwnTurn(DuelSession s, bool pass)
    {
        var steps = new List<DuelStep>();
        bool chose = false;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(15))
        {
            var step = s.TryTake();
            if (step is not null)
            {
                steps.Add(step);
                s.Finished(step);
                if (chose && (step is DuelStep.Passed p && p.Seat == Own || step is DuelStep.Cast c && c.Caster == Own)) return steps;
                continue;
            }
            if (s.Error is { } err) throw new InvalidOperationException("engine error", err);
            if (s.IsChoosing && !s.HasHeldPick && !chose)
            {
                chose = true;
                if (pass) Assert.True(s.Pass().Accepted);
                else
                {
                    var view = s.View;
                    var card = view.Hand.First(h => h.CanPay && !h.Spell.IsEnchant && !h.OnlyForFusing && h.Spell.Mode is TargetMode.SingleEnemy or TargetMode.SelfOrAlly);
                    var target = card.Spell.Mode == TargetMode.SingleEnemy ? view.Wizards.First(w => w.Seat.Team == 1 && !w.IsDefeated).Seat : view.Player.Seat;
                    Assert.True(s.Cast(card.Id, target).Accepted);
                }
            }
            else s.WaitForWork(25);
        }
        throw new TimeoutException("the person's turn never resolved.");
    }

    private static string[] Texts(IReadOnlyList<LogLine> lines) => lines.Select(l => string.Concat(l.Parts.Select(p => p.Text))).ToArray();

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_pass_by_the_person_is_in_the_log_the_screen_shows_in_every_mode(string mode)
    {
        using var s = Start(mode);
        var steps = PlayOwnTurn(s, pass: true);
        s.Flee();

        var passed = Assert.IsType<DuelStep.Passed>(steps[^1]);
        Assert.Equal(PassReason.ChoseTo, passed.Reason);
        string name = passed.After.Wizards.First(w => w.Seat == Own).Name;

        // What the screen prints for that step (LogText.Short is what both DuelScreens append).
        Assert.Equal(new[] { $"{name} passes." }, Texts(LogText.Short(passed)));
        // The same words as the full log of the step: the short log did not make up another sentence.
        Assert.Equal(Texts(LogText.For(passed)), Texts(LogText.Short(passed)));
        // The pass is the own wizard's coloured name, as for any line.
        Assert.Equal(LogRole.PlayerName, LogText.Short(passed)[0].Parts[0].Role);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void CONTROL_a_turn_that_casts_says_cast_and_never_says_passes(string mode)
    {
        using var s = Start(mode);
        var steps = PlayOwnTurn(s, pass: false);
        s.Flee();

        Assert.IsType<DuelStep.Cast>(steps[^1]);
        var shown = steps.SelectMany(LogText.Short).SelectMany(l => Texts(new[] { l })).ToArray();
        Assert.Contains(shown, t => t.Contains(" casts "));                 // the short log does say what was cast
        Assert.DoesNotContain(shown, t => t.Contains("passes"));            // and nothing says pass when nobody passed (the person's own cast, no pass step)
        Assert.DoesNotContain(steps, st => st is DuelStep.Passed p && p.Seat == Own);
    }

    [Fact]
    public void Every_reason_for_a_pass_is_said_in_the_short_log_and_the_steps_that_are_not_passes_stay_out_of_it()
    {
        var v = Kit.OneVsOne();
        var borin = new Seat(1, 0);
        foreach (var reason in Enum.GetValues<PassReason>())
        {
            var step = new DuelStep.Passed(borin, reason) { Before = v, After = v };
            Assert.NotEmpty(LogText.Short(step));                                        // a pass is never silent, whatever made it
            Assert.Equal(Texts(LogText.For(step)), Texts(LogText.Short(step)));
        }
        // CONTROL: the rest of what the short log leaves out is still left out (pips, rounds, the start, draws).
        Assert.Empty(LogText.Short(new DuelStep.PipGained(borin, false) { Before = v, After = v }));
        Assert.Empty(LogText.Short(new DuelStep.RoundStarted(3) { Before = v, After = v }));
        Assert.Empty(LogText.Short(new DuelStep.CardsDrawn(borin, null, 2) { Before = v, After = v }));
    }
}
