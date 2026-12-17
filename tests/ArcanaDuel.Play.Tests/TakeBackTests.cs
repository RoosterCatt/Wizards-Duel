using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// U32 (user, update 0.8.4.3): a TEAM BATTLE has no Confirm step. In single-player PvE the person controls one wizard (its allies are
/// computers), planned in a sequential phase with no step-back, so there is nothing a local hold could ever wait for: the pick commits at once
/// exactly like a lone wizard's, and there is no Confirm and no local take-back. (The networked host-judge hold — a pick held for the host's one
/// "side locked" message, take back only — is unchanged and proven in <see cref="TakeBackMpTests"/>.)
/// </summary>
[Collection(Alone.Name)]
public sealed class TakeBackTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    // A single-player team battle: two wizards on the person's own side (the ally is a computer), against the computer.
    private static DuelChoices Choices(int seed) =>
        new() { Format = DuelFormat.PvE, SideSize = 2, Seed = seed, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" };

    private static readonly Seat Own = new(0, 0);

    [Fact]
    public void A_single_player_team_pick_commits_at_once_with_no_hold_and_no_Confirm_and_the_round_resolves()
    {
        using var s = DuelSession.Start(Pack, Choices(seed: 13));
        Assert.False(s.CanHoldPick, "single-player PvE never holds a pick: there is no Confirm step in a team battle (U32).");
        AdvanceToChoose(s);

        var (id, target) = PickCastable(s.View);
        Assert.True(id >= 0, "the opening hand had no castable card for this seed — adjust the seed.");

        // The pick counts at once: no Confirm is ever posted, nothing is ever held, and the card is cast. The round then resolves (the computer
        // ally — the last on the side to pick — is planned straight after, so the side goes).
        Assert.True(s.Cast(id, target).Accepted);
        var cast = AdvanceUntil(s, st => st is DuelStep.Cast c && c.Caster == Own, neverHeld: s);
        Assert.IsType<DuelStep.Cast>(cast);
        Assert.False(s.HasHeldPick, "a single-player team pick must not be held.");

        // CONTROL: were the single-player hold restored (CanHoldPick true for single-player), the Cast above would never arrive — the turn would
        // sit on a held pick waiting for a Confirm — and `neverHeld` would trip (HasHeldPick goes true). The reached Cast proves it commits at once.
        s.Flee();
    }

    [Fact]
    public void There_is_nothing_to_take_back_in_a_single_player_team_battle()
    {
        // The take-back command is for the networked host-judge hold only (see TakeBackMpTests). With no link and no hold there is nothing to take
        // back: a take-back is refused, and no pick is ever held on the way to the cast.
        using var s = DuelSession.Start(Pack, Choices(seed: 13));
        AdvanceToChoose(s);
        Assert.False(s.TakeBack().Accepted, "there is no held pick to take back in single-player.");

        var (id, target) = PickCastable(s.View);
        Assert.True(id >= 0);
        Assert.True(s.Cast(id, target).Accepted);
        var cast = AdvanceUntil(s, st => st is DuelStep.Cast c && c.Caster == Own, neverHeld: s);
        Assert.IsType<DuelStep.Cast>(cast);
        Assert.False(s.TakeBack().Accepted, "there is nothing to take back once the pick is cast.");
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
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), "never reached a player prompt.");
            s.WaitForWork(25);
        }
    }

    /// <summary>Takes steps until one fits. With <paramref name="neverHeld"/> given, asserts no pick was ever held on the way (the U32 control).</summary>
    private static DuelStep AdvanceUntil(DuelSession s, Func<DuelStep, bool> pred, DuelSession? neverHeld = null)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (neverHeld is not null) Assert.False(neverHeld.HasHeldPick, "a single-player team pick was held (U32: it must commit at once).");
            var step = s.TryTake();
            if (step is not null) { s.Finished(step); if (pred(step)) return step; continue; }
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            s.WaitForWork(25);
        }
        throw new TimeoutException("expected step never arrived.");
    }
}
