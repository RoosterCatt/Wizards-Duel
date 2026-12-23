using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>[playtest 0.8.4.4, item 3: "they must be able to play on in the same fight"] The judge and the duel itself, without a network: somebody goes, the computer plays for them, and from an agreed round on they
/// play again. The lobby around it: <see cref="RogueFightReturnTests"/>.</summary>
public sealed class FightReturnTests
{
    private static readonly Seat A = new(0, 0), B = new(0, 1), C = new(0, 2);
    private static readonly SeatChoice Pass = new(ChoiceKind.Pass);
    private static DuelJudge Judge(params Seat[] people) => new(people.ToDictionary(s => s, s => s.Team));

    // ---- the judge ----

    [Fact]
    public void Who_comes_back_is_waited_for_from_the_round_after_the_one_being_gathered()
    {
        var judge = Judge(A, B);
        judge.Tentative(A, 1, Pass);
        Assert.Equal(1, judge.Left(B).Round);                       // round 1 is locked without B
        Assert.Equal(3, judge.Returned(B));                         // round 2 may already be planned somewhere with the computer in B's place
        judge.Tentative(B, 2, Pass);                                // their computer catches up and says something about round 2: it does not count
        var second = judge.Tentative(A, 2, Pass);
        Assert.Equal((0, 2), (second.Lock, second.Round));
        Assert.Equal(new[] { A }, second.Picks.Select(p => p.Place));
        Assert.Null(judge.Tentative(A, 3, Pass).Lock);              // now B is waited for
        Assert.Equal(new[] { A, B }, judge.Tentative(B, 3, Pass).Picks.Select(p => p.Place));
    }

    [Fact]
    public void Who_never_was_given_up_is_simply_waited_for_and_their_old_pick_is_forgotten()
    {
        var judge = Judge(A, B);
        judge.Tentative(B, 1, Pass);
        Assert.Null(judge.Returned(B));
        Assert.True(judge.Forget(B));
        Assert.False(judge.Forget(B));
        Assert.Null(judge.Tentative(A, 1, Pass).Lock);
        Assert.Equal(1, judge.Tentative(B, 1, Pass).Round);
    }

    /// <summary>Everybody else goes in the round before the first one of somebody who came back: that round is locked with no pick, or their duel would wait for ever.</summary>
    [Fact]
    public void The_round_before_the_first_one_is_locked_when_nobody_else_is_left()
    {
        var judge = Judge(A, B);
        judge.Left(B);
        Assert.Equal(2, judge.Returned(B));
        var verdict = judge.Left(A);
        Assert.Equal((0, 1), (verdict.Lock, verdict.Round));
        Assert.Empty(verdict.Picks);
        Assert.Equal(2, judge.Tentative(B, 2, Pass).Round);
    }
}
