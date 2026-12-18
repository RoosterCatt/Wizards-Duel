using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Item 12 (user 0.8.4.1; Coordinator 2026-12-07): MULTIPLAYER PvE take-back on the duel screen, host-as-judge. The person's pick is held and
/// travels as a tentative; there is no Confirm (the host, not this screen, locks the side in), only Take back. When the host's lock arrives the
/// held pick resolves and the held chrome clears; a take-back that lost the race to the lock is refused and the screen says so. The control is
/// the single-player chrome (Confirm shown) and the live single-player flow in <see cref="TakeBackScreenTests"/>.
/// </summary>
public sealed class MpTakeBackScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Own = new(0, 0), Mate = new(0, 1);

    /// <summary>A 2-people-vs-2-computers PvE plan, so the person here has a living remote teammate — the host-judge path needs a side with more
    /// than one person.</summary>
    private static DuelPlan CoOp(int turnSeconds = 0) => new(DuelFormat.PvE, 13,
        new[] { new SeatPlan(null, "You"), new SeatPlan(null, "Mate") },
        new[] { new SeatPlan(null, null, Difficulty: Difficulty.Easy), new SeatPlan(null, null, Difficulty: Difficulty.Easy) }) { StartingTeam = 0, TurnSeconds = turnSeconds };

    /// <summary>Stands in for the host's line: the person's pick travels as a tentative, a take-back as a retraction; nothing comes back on its
    /// own (the test plays the host and sends the lock).</summary>
    private sealed class HostLink : IDuelLink
    {
        public int LastRound;
        public int Retracts;
        public bool HostJudges => true;
        public void Chose(SeatChoice choice) { }
        public void Round(int round, ulong fingerprint) { }
        public void Left() { }
        public void Tentative(int round, SeatChoice? choice) => LastRound = round;
        public void Retract(int round) { Retracts++; LastRound = round; }
    }

    [Fact]
    public void A_held_pick_shows_take_back_only_no_confirm_then_the_hosts_lock_resolves_it()
    {
        Sta.Run(() =>
        {
            var link = new HostLink();
            using var session = DuelSession.Start(Pack, CoOp(), Own, link);
            var screen = new DuelScreen();
            bool over = false, resolved = false, mpHeld = false, clearedAfterLock = false;
            Exception? fail = null;
            screen.Ended += _ => over = true;
            screen.Failed += ex => fail = ex;
            screen.StepBegun += step => { if (mpHeld && step is DuelStep.Passed p && p.Seat == Own) resolved = true; };
            screen.Begin(session, PlaySpeed.Fast);
            Sta.Layout(screen, 1600, 900);

            int phase = 0;
            bool MyTurn() => session.IsChoosing && !screen.HeldPick && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal);

            bool done = Sta.Pump(() =>
            {
                if (fail is not null || over) return true;
                switch (phase)
                {
                    case 0: if (MyTurn()) { screen.TestPass(); phase = 1; } break;
                    case 1:
                        if (screen.HeldPick)
                        {
                            // The heart of item 12 / U32 on the screen: Take back is offered (there is no Confirm — the host locks the side), Cast is hidden.
                            mpHeld = screen.TakeBackShown && !screen.CastShown;
                            // Play the host: the whole side is now locked with the picks it holds — the person's Pass and the mate's Pass.
                            session.Lock(link.LastRound, new[] { new LockedPick(Own, new SeatChoice(ChoiceKind.Pass)), new LockedPick(Mate, new SeatChoice(ChoiceKind.Pass)) });
                            phase = 2;
                        }
                        break;
                    case 2:
                        // The lock resolves the turn, then a later pump tick (once the steps drain and the turn is no longer choosing) clears the
                        // held chrome. Wait for that clear rather than checking the instant the resolve step begins.
                        if (resolved && !screen.HeldPick) { clearedAfterLock = !screen.TakeBackShown; phase = 3; }
                        break;
                }
                return phase == 3;
            }, TimeSpan.FromSeconds(30));

            screen.Stop();
            Assert.Null(fail);
            Assert.True(mpHeld, "a multiplayer held pick must show Take back, no Confirm, no Cast.");
            Assert.True(done && resolved, "the host's lock did not resolve the held pick.");
            Assert.True(clearedAfterLock, "the held chrome did not clear after the lock resolved the turn.");
            session.Flee();
        });
    }

    [Fact]
    public void A_take_back_that_lost_the_race_to_the_lock_is_refused_and_the_screen_says_so()
    {
        Sta.Run(() =>
        {
            var link = new HostLink();
            using var session = DuelSession.Start(Pack, CoOp(), Own, link);
            var screen = new DuelScreen();
            bool over = false, sawRefused = false, retracted = false;
            Exception? fail = null;
            screen.Ended += _ => over = true;
            screen.Failed += ex => fail = ex;
            screen.Begin(session, PlaySpeed.Fast);
            Sta.Layout(screen, 1600, 900);

            int phase = 0;
            bool MyTurn() => session.IsChoosing && !screen.HeldPick && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal);

            bool done = Sta.Pump(() =>
            {
                if (fail is not null || over) return true;
                if (screen.InfoText.Contains("Too late", StringComparison.Ordinal)) sawRefused = true;
                switch (phase)
                {
                    case 0: if (MyTurn()) { screen.TestPass(); phase = 1; } break;
                    case 1:
                        if (screen.HeldPick) { screen.TestTakeBack(); phase = 2; }   // take it back — but the host had already locked
                        break;
                    case 2:
                        // The host refused the retraction (it came after the lock) and sends the side's lock anyway with the original picks.
                        retracted = link.Retracts > 0;
                        session.NoteTakeBackRefused();
                        session.Lock(link.LastRound, new[] { new LockedPick(Own, new SeatChoice(ChoiceKind.Pass)), new LockedPick(Mate, new SeatChoice(ChoiceKind.Pass)) });
                        phase = 3;
                        break;
                }
                return sawRefused && phase == 3;
            }, TimeSpan.FromSeconds(30));

            screen.Stop();
            Assert.Null(fail);
            Assert.True(retracted, "the take back did not travel to the host as a retraction.");
            Assert.True(sawRefused, "the screen never told the person their late take-back was refused.");
            session.Flee();
        });
    }

    /// <summary>User 2026-12-18: taking a pick back must not reset the turn clock. While a pick is held the clock stands still like Pause (the held time
    /// does not count), and after the take-back it goes on from the time that was left. The screen runs on the wall clock, so the numbers carry a second of slack.
    /// CONTROL (RUN: the clock fix reverted in TickClock/Pump, the test seen to fail): the old code restarted from the full time (<c>after == 30</c>), and
    /// counting the held time would leave about 4 seconds less, so the window <c>[before - 1, before]</c> fails both.</summary>
    [Fact]
    public void A_take_back_goes_on_from_the_time_that_was_left_not_from_the_full_time()
    {
        Sta.Run(() =>
        {
            const int Turn = 30;
            var link = new HostLink();
            using var session = DuelSession.Start(Pack, CoOp(Turn), Own, link);
            var screen = new DuelScreen();
            Exception? fail = null;
            screen.Failed += ex => fail = ex;
            screen.Begin(session, PlaySpeed.Fast);
            Sta.Layout(screen, 1600, 900);

            Assert.Equal(Turn, session.TurnSeconds);
            Assert.True(Sta.Pump(() => session.IsChoosing && !screen.HeldPick && screen.ClockLeft > 0, TimeSpan.FromSeconds(30)), "it never became the person's turn");
            Sta.Pump(() => false, TimeSpan.FromSeconds(2));
            int before = screen.ClockLeft;
            Assert.InRange(before, Turn - 4, Turn - 1);                  // the clock ran: some seconds are gone, not all

            screen.TestPass();
            Assert.True(screen.HeldPick);
            Sta.Pump(() => false, TimeSpan.FromSeconds(3));               // held for 3 more seconds: they must not count
            Assert.True(screen.HeldPick);
            screen.TestTakeBack();
            Assert.False(screen.HeldPick);
            Sta.Pump(() => false, TimeSpan.FromSeconds(0.3));
            int after = screen.ClockLeft;

            screen.Stop();
            Assert.Null(fail);
            Assert.NotEqual(Turn, after);                                 // not reset to the full time
            Assert.InRange(after, before - 1, before);                    // and not reduced by the 3 held seconds
            session.Flee();
        });
    }

    [Fact]
    public void The_held_chrome_shows_take_back_only_and_never_a_confirm()
    {
        Sta.Run(() =>
        {
            // A static control for the held chrome, no threading (U32: a team battle has no Confirm step): a held snapshot renders Take back,
            // never a Confirm, with the "Waiting for your team" text — the host locks the side. This is the exact branch the live test exercises.
            using var session = DuelSession.Start(Pack, CoOp(), Own, new HostLink());
            var view = session.View;

            var held = new DuelScreen();
            held.ShowSnapshot(view, PlaySpeed.Normal, yourTurn: true, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null, held: true);
            Sta.Layout(held, 1600, 900);
            Assert.True(held.TakeBackShown, "a held pick must show Take back.");
            Assert.False(held.CastShown, "a held pick hides Cast.");
            Assert.Contains("Waiting for your team", held.InfoText, StringComparison.Ordinal);

            session.Flee();
        });
    }
}
