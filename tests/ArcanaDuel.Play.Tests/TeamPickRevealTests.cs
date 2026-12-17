using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Item 12a (user 0.8.4.1; Coordinator correction 2026-12-07): in a PvE duel the whole side picks at the same time, and a wizard who has
/// NOT yet picked sees its side's already-made picks. The computer allies now plan before the local person (<see cref="DuelSession"/>
/// PlanFirst), so by the time the person is asked their ally's pick is already in <see cref="DuelView.Plans"/> — visible while choosing.
/// Each assertion names the control that would fail if the rule broke.
/// </summary>
[Collection(Alone.Name)]
public sealed class TeamPickRevealTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private sealed record Seen(int Round, string Kind, Seat? Seat, int OwnPlans, bool AllyInPlans);

    /// <summary>Drives a 2-against-2 PvE duel (local player at (0,0), one computer ally at (0,1)) and records the step
    /// stream with its round, kind, own-side plan count and whether the ally's pick is already in the after view.</summary>
    private static List<Seen> PlayAndRecord(int seed)
    {
        using var s = DuelSession.Start(Pack, new DuelChoices
        {
            Format = DuelFormat.PvE, SideSize = 2, Seed = seed, Difficulty = Difficulty.Easy,
        });
        var log = new List<Seen>();
        int round = 0;
        var auto = new AutoPlayer(s, AutoPlayer.Policy.Sensible, seed);
        auto.Run(TimeSpan.FromSeconds(20), step =>
        {
            if (step is DuelStep.RoundStarted rs) round = rs.Round;
            Seat? seat = step switch
            {
                DuelStep.Planned p => p.Seat,
                DuelStep.Cast c => c.Caster,
                _ => null,
            };
            int ownPlans = step.After.Plans.Count(pl => pl.Seat.Team == 0);
            bool allyInPlans = step.After.Plans.Any(pl => pl.Seat == new Seat(0, 1));
            log.Add(new Seen(round, step.GetType().Name, seat, ownPlans, allyInPlans));
        });
        return log;
    }

    [Fact]
    public void In_PvE_the_ally_pick_is_already_shown_when_the_local_player_is_asked_to_choose()
    {
        var log = PlayAndRecord(seed: 7);

        var rounds = log.Where(e => e.Kind is nameof(DuelStep.Planned) or nameof(DuelStep.Cast))
                        .Select(e => e.Round).Distinct().ToArray();
        bool sawBoth = false;

        foreach (var r in rounds)
        {
            var inRound = log.Where(e => e.Round == r).ToList();

            int firstCast = inRound.FindIndex(e => e.Kind == nameof(DuelStep.Cast));
            var plannedIdx = inRound.Select((e, i) => (e, i)).Where(t => t.e.Kind == nameof(DuelStep.Planned)).Select(t => t.i).ToList();
            if (firstCast < 0 || plannedIdx.Count == 0) continue;
            sawBoth = true;

            // (A) same-time picking: every own-side Planned of the round comes before the round's first Cast.
            foreach (var pi in plannedIdx)
                Assert.True(pi < firstCast, $"round {r}: a Planned step (index {pi}) came after the first Cast (index {firstCast}).");
        }

        Assert.True(sawBoth, "no round both planned and cast — the measurement is empty.");

        // (B) the person sees the team's pick WHILE choosing: in some round the ally's Planned was revealed before the local
        //     player's ChoosePrompt, so the ChoosePrompt's own after-view already carries the ally's plan (item 12a).
        //     CONTROL: revert DuelSession.PlanFirst so the local player is order 0 again → the ally is planned after the prompt
        //     and no ChoosePrompt carries the ally's plan → this fails.
        bool allyShownAtPrompt = log.Any(e => e.Kind == nameof(DuelStep.ChoosePrompt) && e.AllyInPlans);
        Assert.True(allyShownAtPrompt, "no ChoosePrompt showed the ally's pick already in DuelView.Plans — the team pick was not visible while choosing.");

        // (C) the ally's pick IS in Plans at least once (the reveal exists at all).
        bool allyRevealed = log.Any(e => e.Kind == nameof(DuelStep.Planned) && e.Seat == new Seat(0, 1) && e.OwnPlans >= 1);
        Assert.True(allyRevealed, "the computer ally's pick was never put into DuelView.Plans (no reveal to the side).");
    }
}
