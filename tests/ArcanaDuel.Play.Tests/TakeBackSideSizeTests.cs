using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// P1 note 4 (user, 2026-12-09; also note 1 for duels): take back, and so the held pick with its Confirm, exists only when the person's own
/// side has TWO OR MORE wizards (minions do not count). A lone wizard's pick locks on the click. Everything else about the hold is as it was:
/// opt-in (<see cref="DuelSession.HoldPicks"/>), never in PvP, never with a link (the host-judged multiplayer hold is a separate necessity).
/// Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class TakeBackSideSizeTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Own = new(0, 0);

    private static DuelSession StartPvE(int sideSize, int seed = 13) => DuelSession.Start(Pack,
        new DuelChoices { Format = DuelFormat.PvE, SideSize = sideSize, Seed = seed, EasyOpponent = true, PlayerSchool = "fire", OpponentSchool = "ice" });

    // ---------------------------------------------------------------- a lone wizard: no take back, no Confirm, the pick locks on the click ----------------------------------------------------------------

    [Fact]
    public void Solo_PvE_HasNoTakeBackAndNoHeldPick_AndThePickCastsOnTheClick()
    {
        using var s = StartPvE(sideSize: 1);
        s.HoldPicks = true;                                     // what the windows do for a duel with nobody else: the OLD predicate would now hold the pick
        Assert.Equal(1, s.OwnSideWizards);
        Assert.False(s.CanTakeBack, "a lone wizard has nobody to take a pick back for.");
        Assert.False(s.CanHoldPick, "and so no pick is held (no Confirm to press either).");
        AdvanceToChoose(s);

        var (id, target) = PickCastable(s.View);
        Assert.True(id >= 0, "no castable card for this seed: adjust the seed.");
        Assert.True(s.Cast(id, target).Accepted);

        // No Confirm is ever posted: the cast resolves on the click, and nothing was ever held.
        var cast = AdvanceUntil(s, st => st is DuelStep.Cast c && c.Caster == Own, held: s);
        Assert.IsType<DuelStep.Cast>(cast);
        Assert.False(s.HasHeldPick);
        Assert.False(s.TakeBack().Accepted, "there is nothing to take back once the pick is made.");
        Assert.False(s.Confirm().Accepted, "there is nothing to confirm.");
        s.Flee();
    }

    [Fact]
    public void TwoWizardsOnTheSide_StillHoldsThePick_ForConfirmAndTakeBack_SameFlagsAsTheSoloTest()
    {
        // CONTROL for the test above: the same flags (HoldPicks on, PvE, no link), only the side is two wizards: now the pick IS held.
        using var s = StartPvE(sideSize: 2);
        s.HoldPicks = true;
        Assert.Equal(2, s.OwnSideWizards);
        Assert.True(s.CanTakeBack);
        Assert.True(s.CanHoldPick);
        AdvanceToChoose(s);

        var (id, target) = PickCastable(s.View);
        Assert.True(id >= 0);
        Assert.True(s.Cast(id, target).Accepted);
        AdvanceUntil(s, st => st is DuelStep.Planned p && p.Seat == Own);
        Assert.True(s.HasHeldPick);
        Assert.True(s.IsChoosing);
        Assert.False(ResolvedOwnTurn(s), "the pick resolved before it was confirmed.");
        s.Flee();
    }

    [Fact]
    public void TwoVersusTwo_TakeBackWorksUntilTheSideResolves_ThenThereIsNone()
    {
        using var s = StartPvE(sideSize: 2);
        s.HoldPicks = true;
        AdvanceToChoose(s);

        // Pick, take back, pick again: all before the side resolves.
        var (id, target) = PickCastable(s.View);
        Assert.True(s.Cast(id, target).Accepted);
        AdvanceUntil(s, st => st is DuelStep.Planned p && p.Seat == Own);
        Assert.True(s.TakeBack().Accepted);
        AdvanceUntil(s, st => st is DuelStep.ChoosePrompt);
        Assert.False(s.HasHeldPick);
        Assert.DoesNotContain(s.View.Plans, pl => pl.Seat == Own);
        var (id2, target2) = PickCastable(s.View);
        Assert.True(s.Cast(id2, target2).Accepted);
        AdvanceUntil(s, st => st is DuelStep.Planned p && p.Seat == Own);

        // Confirm locks the side: our card is cast, and after that no take back is possible (CONTROL: before the Confirm it was).
        Assert.True(s.Confirm().Accepted);
        AdvanceUntil(s, st => st is DuelStep.Cast c && c.Caster == Own);
        Assert.False(s.HasHeldPick);
        Assert.False(s.TakeBack().Accepted, "the side has resolved: there is nothing to take back.");
        s.Flee();
    }

    // ---------------------------------------------------------------- how the side is counted ----------------------------------------------------------------

    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(1, 3, false)]       // a bigger enemy side does not give a lone wizard a take back
    [InlineData(2, 1, true)]
    [InlineData(3, 3, true)]
    [InlineData(4, 4, true)]
    [InlineData(5, 2, true)]
    public void TheSideIsCounted_NotHardcoded_OnlyTheOwnSideMatters(int mine, int theirs, bool takeBack)
    {
        using var s = DuelSession.Start(Pack, new DuelPlan(DuelFormat.PvE, 7,
            Enumerable.Range(0, mine).Select(i => i == 0 ? new SeatPlan("fire", "You") : new SeatPlan("fire", Easy: true)).ToArray(),
            Enumerable.Range(0, theirs).Select(_ => new SeatPlan("ice", Easy: true)).ToArray()), Own, null);
        s.HoldPicks = true;
        Assert.Equal(mine, s.OwnSideWizards);
        Assert.Equal(takeBack, s.CanTakeBack);
        Assert.Equal(takeBack, s.CanHoldPick);
        s.Flee();
    }

    [Fact]
    public void AMinionIsNoWizard_ALoneMythWizardWithAMinionStillHasNoTakeBack()
    {
        var deck = DeckRules.New("mine", "Mine", "myth") with { Cards = new[] { new DeckCard("myth.cardboard-robot", 7) } };
        using var s = DuelSession.Start(Pack, new DuelPlan(DuelFormat.PvE, 1,
            new[] { new SeatPlan("myth", "You") { Deck = deck } },
            new[] { new SeatPlan("ice", Easy: true) }) { Level = 100 }, Own, null);
        s.HoldPicks = true;
        AdvanceToChoose(s);
        Assert.False(s.CanTakeBack);

        // Summon: the pick locks on the click, and the minion stands on our side.
        Assert.True(s.Cast(s.View.Hand[0].Id, null).Accepted);
        AdvanceUntil(s, st => st is DuelStep.MinionCame, held: s);
        AdvanceToChoose(s);
        var mine = s.View.Wizards.Where(w => w.Seat.Team == 0).ToArray();
        Assert.Equal(2, mine.Length);                            // CONTROL: counting every combatant of the side WOULD say two
        Assert.Single(mine, w => w.Minion is not null);
        Assert.Equal(1, s.OwnSideWizards);
        Assert.False(s.CanTakeBack, "a minion is no wizard: the side is still one wizard.");
        Assert.False(s.CanHoldPick);

        Assert.True(s.Cast(s.View.Hand[0].Id, null).Accepted);   // the next pick locks on the click as well: no held pick
        Assert.False(s.HasHeldPick);
        s.Flee();
    }

    [Fact]
    public void PvP_And_Watching_NeverGetATakeBack_EvenWithTwoWizardsOnTheSide()
    {
        // The window turns HoldPicks on for every duel with nobody else (CanPause); the format still decides: PvP is not given a take back.
        using var s = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, Seed = 5, EasyOpponent = true, PlayerSchool = "fire", OpponentSchool = "ice" });
        s.HoldPicks = true;
        Assert.Equal(2, s.OwnSideWizards);
        Assert.False(s.CanTakeBack);
        Assert.False(s.CanHoldPick);
        s.Flee();
    }

    // ---------------------------------------------------------------- helpers ----------------------------------------------------------------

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

    private static bool ResolvedOwnTurn(DuelSession s)
    {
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
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), "never reached a player prompt.");
            s.WaitForWork(25);
        }
    }

    /// <summary>Takes steps until one fits. With <paramref name="held"/> given, also asserts that no pick was ever held on the way.</summary>
    private static DuelStep AdvanceUntil(DuelSession s, Func<DuelStep, bool> pred, DuelSession? held = null)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (held is not null) Assert.False(held.HasHeldPick, "a pick was held.");
            var step = s.TryTake();
            if (step is not null) { s.Finished(step); if (pred(step)) return step; continue; }
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            s.WaitForWork(25);
        }
        throw new TimeoutException("expected step never arrived.");
    }
}
