using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// U32 (user, update 0.8.4.3): a team battle has no Confirm step. In single-player PvE the person controls one wizard, so there is nothing a
/// local hold could wait for: the pick commits at once whatever the side size — a lone wizard and a team both lock on the click, with no held
/// pick and no local take-back. (The only held pick now is the networked host-judge one, a separate necessity of the network, with a link and
/// other people present — proven in <see cref="TakeBackMpTests"/>.) This file pins that single-player never holds, for every side size. Each test
/// names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class TakeBackSideSizeTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Own = new(0, 0);

    private static DuelSession StartPvE(int sideSize, int seed = 13) => DuelSession.Start(Pack,
        new DuelChoices { Format = DuelFormat.PvE, SideSize = sideSize, Seed = seed, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });

    [Fact]
    public void Solo_PvE_commits_on_the_click_with_no_held_pick_and_no_take_back()
    {
        using var s = StartPvE(sideSize: 1);
        Assert.False(s.CanHoldPick, "a lone wizard never holds a pick.");
        AdvanceToChoose(s);

        var (id, target) = PickCastable(s.View);
        Assert.True(id >= 0, "no castable card for this seed: adjust the seed.");
        Assert.True(s.Cast(id, target).Accepted);

        var cast = AdvanceUntil(s, st => st is DuelStep.Cast c && c.Caster == Own, neverHeld: s);
        Assert.IsType<DuelStep.Cast>(cast);
        Assert.False(s.HasHeldPick);
        Assert.False(s.TakeBack().Accepted, "there is nothing to take back once the pick is made.");
        s.Flee();
    }

    [Fact]
    public void Team_PvE_also_commits_on_the_click_with_no_held_pick_and_no_Confirm()
    {
        // U32: the same behaviour as the solo test, now that a team battle has no Confirm step. Before U32 a two-wizard side HELD the pick for a
        // Confirm; now it commits at once exactly like a lone wizard. CONTROL: the solo test above (one wizard) does the identical thing — the side
        // size no longer changes whether a pick is held.
        using var s = StartPvE(sideSize: 2);
        Assert.False(s.CanHoldPick, "single-player never holds a pick, even with a team (U32).");
        AdvanceToChoose(s);

        var (id, target) = PickCastable(s.View);
        Assert.True(id >= 0);
        Assert.True(s.Cast(id, target).Accepted);
        var cast = AdvanceUntil(s, st => st is DuelStep.Cast c && c.Caster == Own, neverHeld: s);
        Assert.IsType<DuelStep.Cast>(cast);
        Assert.False(s.HasHeldPick);
        s.Flee();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 3)]
    [InlineData(2, 1)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(5, 2)]
    public void Single_player_never_holds_whatever_the_side_sizes(int mine, int theirs)
    {
        using var s = DuelSession.Start(Pack, new DuelPlan(DuelFormat.PvE, 7,
            Enumerable.Range(0, mine).Select(i => i == 0 ? new SeatPlan("fire", "You") : new SeatPlan("fire", Difficulty: Difficulty.Easy)).ToArray(),
            Enumerable.Range(0, theirs).Select(_ => new SeatPlan("ice", Difficulty: Difficulty.Easy)).ToArray()), Own, null);
        Assert.False(s.CanHoldPick, "no link, so no host-judge hold, and single-player no longer holds for any side size (U32).");
        s.Flee();
    }

    [Fact]
    public void PvP_And_Watching_NeverHoldAPick_EitherWay()
    {
        // The format still matters for the host-judge hold: PvP never holds, with or without a team. (Single-player PvE no longer holds either, so
        // CanHoldPick is false across the board for a duel with nobody else.)
        using var s = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, Seed = 5, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });
        Assert.False(s.CanHoldPick);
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

    private static DuelStep AdvanceUntil(DuelSession s, Func<DuelStep, bool> pred, DuelSession? neverHeld = null)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (neverHeld is not null) Assert.False(neverHeld.HasHeldPick, "a single-player pick was held (U32: it must commit at once).");
            var step = s.TryTake();
            if (step is not null) { s.Finished(step); if (pred(step)) return step; continue; }
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            s.WaitForWork(25);
        }
        throw new TimeoutException("expected step never arrived.");
    }
}
