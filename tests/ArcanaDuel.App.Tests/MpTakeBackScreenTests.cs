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
    private static DuelPlan CoOp() => new(DuelFormat.PvE, 13,
        new[] { new SeatPlan(null, "You"), new SeatPlan(null, "Mate") },
        new[] { new SeatPlan(null, null, Easy: true), new SeatPlan(null, null, Easy: true) }) { StartingTeam = 0 };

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
                            // The heart of item 12 on the screen: Take back is offered, Confirm is NOT (the host locks the side), Cast is hidden.
                            mpHeld = screen.TakeBackShown && !screen.ConfirmShown && !screen.CastShown;
                            // Play the host: the whole side is now locked with the picks it holds — the person's Pass and the mate's Pass.
                            session.Lock(link.LastRound, new[] { new LockedPick(Own, new SeatChoice(ChoiceKind.Pass)), new LockedPick(Mate, new SeatChoice(ChoiceKind.Pass)) });
                            phase = 2;
                        }
                        break;
                    case 2:
                        // The lock resolves the turn, then a later pump tick (once the steps drain and the turn is no longer choosing) clears the
                        // held chrome. Wait for that clear rather than checking the instant the resolve step begins.
                        if (resolved && !screen.HeldPick) { clearedAfterLock = !screen.ConfirmShown && !screen.TakeBackShown; phase = 3; }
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

    [Fact]
    public void The_chrome_control_single_player_shows_confirm_multiplayer_hides_it()
    {
        Sta.Run(() =>
        {
            // A static control for the held chrome, no threading: the same held snapshot renders Confirm + Take back when confirmable (single-
            // player), and Take back only when not (multiplayer host-judge). This is the exact branch the live tests exercise.
            using var session = DuelSession.Start(Pack, CoOp(), Own, new HostLink());
            var view = session.View;

            var sp = new DuelScreen();
            sp.ShowSnapshot(view, PlaySpeed.Normal, yourTurn: true, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null, held: true, confirmable: true);
            Sta.Layout(sp, 1600, 900);
            Assert.True(sp.ConfirmShown && sp.TakeBackShown, "single-player held chrome must show Confirm and Take back.");

            var mp = new DuelScreen();
            mp.ShowSnapshot(view, PlaySpeed.Normal, yourTurn: true, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null, held: true, confirmable: false);
            Sta.Layout(mp, 1600, 900);
            Assert.True(!mp.ConfirmShown && mp.TakeBackShown, "multiplayer held chrome must show Take back only, no Confirm.");
            Assert.Contains("Waiting for your team", mp.InfoText, StringComparison.Ordinal);

            session.Flee();
        });
    }
}
