using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Item 9a (BD) on the duel screen: speed is OUTSIDE the duel, so a change is instant when the person plays alone or against computers, but in a
/// duel with other people it becomes a proposal — the screen asks the window to put it to a vote (<see cref="DuelScreen.SpeedWanted"/>) and shows a
/// waiting banner, and a proposal from somebody else shows a Yes/No prompt. The real vote is tested over real sockets in the Play tests; here it is
/// the screen's two paths and the prompt. The control is the solo path (changes at once, never proposes).
/// </summary>
public sealed class SpeedVoteScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Own = new(0, 0);

    /// <summary>One person against one computer: no other person, so a speed change is instant.</summary>
    private static DuelPlan Solo() => new(DuelFormat.PvE, 7,
        new[] { new SeatPlan(null, "You") }, new[] { new SeatPlan(null, null, Difficulty: Difficulty.Easy) }) { StartingTeam = 0 };

    /// <summary>Two people against two computers: the person here has a living person teammate, so a speed change is a proposal.</summary>
    private static DuelPlan CoOp() => new(DuelFormat.PvE, 13,
        new[] { new SeatPlan(null, "You"), new SeatPlan(null, "Mate") },
        new[] { new SeatPlan(null, null, Difficulty: Difficulty.Easy), new SeatPlan(null, null, Difficulty: Difficulty.Easy) }) { StartingTeam = 0 };

    private sealed class HostLink : IDuelLink
    {
        public bool HostJudges => true;
        public void Chose(SeatChoice choice) { }
        public void Round(int round, ulong fingerprint) { }
        public void Left() { }
        public void Tentative(int round, SeatChoice? choice) { }
        public void Retract(int round) { }
    }

    [Fact]
    public void Picking_a_speed_alone_changes_it_at_once_and_never_proposes()
    {
        Sta.Run(() =>
        {
            using var session = DuelSession.Start(Pack, Solo(), Own, link: null);
            var screen = new DuelScreen();
            PlaySpeed? changed = null, proposed = null;
            screen.SpeedChanged += s => changed = s;
            screen.SpeedWanted += s => proposed = s;
            screen.Begin(session, PlaySpeed.Normal);
            Sta.Layout(screen, 1600, 900);

            screen.TestPickSpeed(PlaySpeed.Fast);

            Assert.Equal(PlaySpeed.Fast, changed);          // applied at once
            Assert.Null(proposed);                           // never put to a vote
            Assert.False(screen.SpeedPromptShown);
            session.Flee();
        });
    }

    [Fact]
    public void Picking_a_speed_with_others_proposes_it_and_waits_then_the_outcome_decides()
    {
        Sta.Run(() =>
        {
            using var session = DuelSession.Start(Pack, CoOp(), Own, new HostLink());
            var screen = new DuelScreen();
            PlaySpeed? changed = null, proposed = null;
            screen.SpeedChanged += s => changed = s;
            screen.SpeedWanted += s => proposed = s;
            screen.Begin(session, PlaySpeed.Normal);
            Sta.Layout(screen, 1600, 900);

            screen.TestPickSpeed(PlaySpeed.Fast);
            Assert.Equal(PlaySpeed.Fast, proposed);          // put to a vote, not applied yet
            Assert.Null(changed);
            Assert.True(screen.SpeedPromptShown);
            Assert.False(screen.SpeedYesShown);              // the proposer sees a waiting banner, no Yes/No
            Assert.Contains("Waiting", screen.SpeedPromptText, StringComparison.Ordinal);

            // The host said the others agreed: it applies for everybody and the banner clears.
            screen.SettleSpeed(PlaySpeed.Fast);
            Assert.Equal(PlaySpeed.Fast, changed);
            Assert.False(screen.SpeedPromptShown);

            // Control (the other outcome): a kept vote applies nothing and still clears the banner.
            PlaySpeed? after = null;
            screen.SpeedChanged += s => after = s;
            screen.TestPickSpeed(PlaySpeed.Instant);
            Assert.True(screen.SpeedPromptShown);
            screen.SettleSpeed(null);
            Assert.Null(after);                              // speed was not changed
            Assert.False(screen.SpeedPromptShown);
            session.Flee();
        });
    }

    [Fact]
    public void A_proposal_from_another_person_shows_a_yes_no_prompt_that_answers_the_vote()
    {
        Sta.Run(() =>
        {
            using var session = DuelSession.Start(Pack, CoOp(), Own, new HostLink());
            var screen = new DuelScreen();
            bool? answered = null;
            screen.SpeedAnswered += yes => answered = yes;
            screen.Begin(session, PlaySpeed.Normal);
            Sta.Layout(screen, 1600, 900);

            screen.AskSpeed("Mate", PlaySpeed.Fast);
            Assert.True(screen.SpeedPromptShown && screen.SpeedYesShown);
            Assert.Contains("Mate", screen.SpeedPromptText, StringComparison.Ordinal);

            screen.TestSpeedYes();
            Assert.True(answered);
            Assert.False(screen.SpeedPromptShown);           // the prompt clears on answering

            // No path.
            screen.AskSpeed("Mate", PlaySpeed.Instant);
            Assert.True(screen.SpeedPromptShown);
            screen.TestSpeedNo();
            Assert.False(answered);
            Assert.False(screen.SpeedPromptShown);
            session.Flee();
        });
    }
}
