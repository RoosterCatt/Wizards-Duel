using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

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

    private sealed class Votes : ISpeedVotes
    {
        public readonly List<string> Said = new();
        public void ShowsAt(PlaySpeed speed) => Said.Add($"shows {speed}");
        public void PickSpeed(PlaySpeed speed) => Said.Add($"picks {speed}");
        public void ProposeSpeed(PlaySpeed speed) => Said.Add($"wants {speed}");
        public void VoteSpeed(bool yes) => Said.Add($"says {yes}");
    }

    private static readonly SpeedOf[] Differ = { new("You", PlaySpeed.Normal, null), new("Mate", PlaySpeed.Instant, PlaySpeed.Fast) };

    /// <summary>User 2026-12-23: players at different speeds pick one for all, and the duel waits for it.</summary>
    [Fact]
    public void Different_speeds_hold_the_duel_until_one_is_picked_for_all()
    {
        Sta.Run(() =>
        {
            using var session = DuelSession.Start(Pack, CoOp(), Own, new HostLink());
            var (screen, votes) = (new DuelScreen(), new Votes());
            screen.Begin(session, PlaySpeed.Normal);
            screen.VoteWith(votes);
            Assert.Equal(new[] { "shows Normal" }, votes.Said);
            Sta.Layout(screen, 1600, 900);

            int begun = 0;
            screen.StepBegun += _ => begun++;
            Assert.True(screen.HearSpeed(new LobbyEvent.SpeedsDiffer(Differ, 20)));
            Assert.True(screen.PicksSpeed);
            Assert.Equal(new[] { "You plays at Normal", "Mate plays at Instant and picked Fast" }, screen.SpeedChoice.Words);
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
            Assert.Equal(0, begun);                             // the duel stands

            screen.SpeedChoice.Buttons[PlaySpeed.Instant].RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            screen.TestPickSpeed(PlaySpeed.Fast);               // the buttons at the top are a pick now, no proposal
            Assert.Equal(new[] { "shows Normal", "picks Instant", "picks Fast" }, votes.Said);
            Assert.Equal(new[] { false, true, false }, Enum.GetValues<PlaySpeed>().Select(s => screen.SpeedChoice.Buttons[s].Picked));

            PlaySpeed? changed = null;
            screen.SpeedChanged += s => changed = s;
            screen.HearSpeed(new LobbyEvent.SpeedSettled(PlaySpeed.Fast));
            Assert.False(screen.PicksSpeed);
            Assert.Equal(PlaySpeed.Fast, changed);
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
            Assert.True(begun > 0);                             // and it goes on
            session.Flee();
        });
    }

    [Fact]
    public void A_vote_whose_end_never_comes_lets_the_duel_go_on()
    {
        Sta.Run(() =>
        {
            using var session = DuelSession.Start(Pack, CoOp(), Own, new HostLink());
            var screen = new DuelScreen();
            screen.Begin(session, PlaySpeed.Normal);
            screen.AskSpeeds(Differ, 1);
            screen.SpeedChoice.Tick(5000);
            Assert.False(screen.SpeedChoice.IsOverdue);
            screen.SpeedChoice.Tick(1500);
            Assert.True(screen.SpeedChoice.IsOverdue);
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(200));
            Assert.False(screen.PicksSpeed);
            session.Flee();
        });
    }

    [Fact]
    public void Alone_the_speed_is_told_to_nobody()
    {
        Sta.Run(() =>
        {
            using var session = DuelSession.Start(Pack, Solo(), Own, link: null);
            var (screen, votes) = (new DuelScreen(), new Votes());
            screen.Begin(session, PlaySpeed.Normal);
            screen.VoteWith(votes);
            screen.TestPickSpeed(PlaySpeed.Fast);
            Assert.Empty(votes.Said);
            session.Flee();
        });
    }
}
