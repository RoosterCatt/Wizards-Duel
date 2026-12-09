using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Item 12 (user 0.8.4.1; Coordinator approval 2026-12-07): in single-player PvE a pick is held so the person can take it back
/// (while they have not confirmed) or confirm it to resolve. The hold is opt-in (<see cref="DuelSession.HoldPicks"/>) and only
/// bites in single-player PvE (<see cref="DuelSession.CanTakeBack"/>), so nothing travels and a take-back is never un-sent.
/// </summary>
[Collection(Alone.Name)]
public sealed class TakeBackTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    // Two wizards on the side: take back needs a side of 2 or more (P1 note 4; a lone wizard's pick locks on the click, see TakeBackSideSizeTests).
    private static DuelChoices Choices(int seed) =>
        new() { Format = DuelFormat.PvE, SideSize = 2, Seed = seed, EasyOpponent = true, PlayerSchool = "fire", OpponentSchool = "ice" };

    private static readonly Seat Own = new(0, 0);

    [Fact]
    public void A_held_pick_is_not_resolved_until_confirmed_and_a_take_back_lets_the_person_choose_again()
    {
        using var s = DuelSession.Start(Pack, Choices(seed: 13));
        s.HoldPicks = true;
        Assert.True(s.CanTakeBack, "single-player PvE with HoldPicks on and two wizards on the side should allow take-back.");
        AdvanceToChoose(s);

        var (id, target) = PickCastable(s.View);
        Assert.True(id >= 0, "the opening hand had no castable card for this seed — adjust the seed.");

        // Pick: the engine holds it as a preview (own plan shows) and does NOT resolve — still choosing, no cast yet.
        Assert.True(s.Cast(id, target).Accepted);
        AdvanceUntil(s, st => st is DuelStep.Planned p && p.Seat == Own);
        Assert.Contains(s.View.Plans, pl => pl.Seat == Own);
        Assert.True(s.IsChoosing);
        Assert.False(ResolvedOwnTurn(s), "the pick resolved before it was confirmed.");

        // Take it back: the own plan clears and the person may choose again.
        Assert.True(s.TakeBack().Accepted);
        AdvanceUntil(s, st => st is DuelStep.ChoosePrompt);
        Assert.DoesNotContain(s.View.Plans, pl => pl.Seat == Own);

        // Pick again and confirm: now the side resolves — our card is cast.
        var (id2, target2) = PickCastable(s.View);
        Assert.True(s.Cast(id2, target2).Accepted);
        AdvanceUntil(s, st => st is DuelStep.Planned p && p.Seat == Own);
        Assert.True(s.Confirm().Accepted);
        var cast = AdvanceUntil(s, st => st is DuelStep.Cast c && c.Caster == Own);
        Assert.IsType<DuelStep.Cast>(cast);

        s.Flee();
    }

    [Fact]
    public void Without_HoldPicks_a_pick_commits_at_once_and_cannot_be_taken_back()
    {
        // CONTROL for the feature above: the hold is opt-in. With the default (off) a Cast resolves immediately, exactly as before
        // this change, and there is nothing to take back — so AutoPlayer, tools and every existing test are unaffected.
        using var s = DuelSession.Start(Pack, Choices(seed: 13));
        Assert.False(s.CanTakeBack, "HoldPicks is off by default, so no pick should be held.");
        AdvanceToChoose(s);

        var (id, target) = PickCastable(s.View);
        Assert.True(id >= 0);
        Assert.True(s.Cast(id, target).Accepted);
        // No Confirm is posted; the cast resolves on its own.
        var cast = AdvanceUntil(s, st => st is DuelStep.Cast c && c.Caster == Own);
        Assert.IsType<DuelStep.Cast>(cast);

        s.Flee();
    }

    // ---- helpers ----

    private static (int Id, Seat? Target) PickCastable(DuelView v)
    {
        foreach (var c in v.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant && !c.OnlyForFusing))
            switch (c.Spell.Mode)
            {
                case TargetMode.SingleEnemy: return (c.Id, new Seat(1, 0));
                case TargetMode.SelfOrAlly: return (c.Id, v.Player.Seat);
            }
        return (-1, null);
    }

    /// <summary>True once the player's own wizard has cast or passed this round (its turn resolved).</summary>
    private static bool ResolvedOwnTurn(DuelSession s)
    {
        // Drain anything queued without blocking; a resolved own turn would have produced a Cast or Passed for (0,0).
        bool resolved = false;
        for (int i = 0; i < 4; i++)
        {
            var step = s.TryTake();
            if (step is null) { s.WaitForWork(25); continue; }
            s.Finished(step);
            if ((step is DuelStep.Cast c && c.Caster == Own) || (step is DuelStep.Passed p && p.Seat == Own)) resolved = true;
        }
        return resolved;
    }

    private static void AdvanceToChoose(DuelSession s)
    {
        var sw = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            var step = s.TryTake();
            if (step is not null) { s.Finished(step); continue; }
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), "never reached a player prompt.");
            s.WaitForWork(25);
        }
    }

    private static DuelStep AdvanceUntil(DuelSession s, Func<DuelStep, bool> pred)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(5))
        {
            var step = s.TryTake();
            if (step is not null) { s.Finished(step); if (pred(step)) return step; continue; }
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            s.WaitForWork(25);
        }
        throw new TimeoutException("expected step never arrived.");
    }
}
