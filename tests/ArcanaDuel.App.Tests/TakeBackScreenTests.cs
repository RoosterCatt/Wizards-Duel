using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Item 12 (user 0.8.4.1; Coordinator 2026-12-07): on the duel screen, a single-player PvE pick is held so the person sees it and can
/// take it back or confirm it. The hold is opt-in (<see cref="DuelSession.HoldPicks"/>, set by the window for single-player PvE), so
/// without it a pick commits at once exactly as before — that is the control.
/// </summary>
public sealed class TakeBackScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Own = new(0, 0);

    private static DuelSession StartPvE() => DuelSession.Start(Pack,
        new DuelChoices { Format = DuelFormat.PvE, SideSize = 1, Seed = 13, EasyOpponent = true, PlayerSchool = "fire", OpponentSchool = "ice" });

    [Fact]
    public void A_pick_is_held_with_confirm_and_take_back_then_take_back_lets_you_choose_again_and_confirm_resolves()
    {
        Sta.Run(() =>
        {
            using var session = StartPvE();
            session.HoldPicks = true;                       // what the window does for single-player PvE
            var screen = new DuelScreen();
            bool over = false, confirmed = false, resolved = false;
            Exception? fail = null;
            screen.Ended += _ => over = true;
            screen.Failed += ex => fail = ex;
            screen.StepBegun += step => { if (confirmed && step is DuelStep.Passed p && p.Seat == Own) resolved = true; };
            screen.Begin(session, PlaySpeed.Fast);
            Sta.Layout(screen, 1600, 900);

            int phase = 0;
            bool heldShown = false, clearedAfterTakeBack = false, heldAgain = false;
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
                            heldShown = screen.ConfirmShown && screen.TakeBackShown && !screen.CastShown;
                            screen.TestTakeBack(); phase = 2;
                        }
                        break;
                    case 2:
                        if (MyTurn())
                        {
                            clearedAfterTakeBack = !screen.ConfirmShown && !screen.TakeBackShown;
                            screen.TestPass(); phase = 3;
                        }
                        break;
                    case 3:
                        if (screen.HeldPick) { heldAgain = true; confirmed = true; screen.TestConfirm(); phase = 4; }
                        break;
                }
                return resolved;
            }, TimeSpan.FromSeconds(30));

            screen.Stop();
            Assert.Null(fail);
            Assert.True(heldShown, "the pick was not held with Confirm and Take back shown (and Cast hidden).");
            Assert.True(clearedAfterTakeBack, "after Take back the screen did not return to choosing.");
            Assert.True(heldAgain, "the second pick was not held.");
            // CONTROL: the lower test shows that WITHOUT HoldPicks the pass would have resolved at once with no held state.
            Assert.True(done && resolved, "the confirmed pick never resolved.");
            session.Flee();
        });
    }

    [Fact]
    public void Without_HoldPicks_a_pass_commits_at_once_and_is_never_held()
    {
        Sta.Run(() =>
        {
            using var session = StartPvE();                 // HoldPicks left off (the default)
            var screen = new DuelScreen();
            bool over = false, resolved = false, everHeld = false;
            Exception? fail = null;
            screen.Ended += _ => over = true;
            screen.Failed += ex => fail = ex;
            screen.StepBegun += step => { if (step is DuelStep.Passed p && p.Seat == Own) resolved = true; };
            screen.Begin(session, PlaySpeed.Fast);
            Sta.Layout(screen, 1600, 900);

            bool passed = false;
            bool done = Sta.Pump(() =>
            {
                if (fail is not null || over) return true;
                if (screen.HeldPick) everHeld = true;
                if (!passed && session.IsChoosing && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal)) { screen.TestPass(); passed = true; }
                return resolved;
            }, TimeSpan.FromSeconds(30));

            screen.Stop();
            Assert.Null(fail);
            Assert.False(session.CanTakeBack, "HoldPicks is off, so the session should not hold picks.");
            Assert.False(everHeld, "a pick was held even though HoldPicks was off.");
            Assert.True(done && resolved, "the pass did not resolve on its own without a confirm.");
            session.Flee();
        });
    }
}
