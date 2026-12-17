using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// U32 (user, update 0.8.4.3): a team battle has no Confirm step. On the 2D duel screen a single-player PvE pick — lone wizard or team — commits
/// at once on the click: no pick is ever held, and no Confirm or Take back board is ever shown. (The networked host-judge hold, Take back only
/// with no Confirm, is on-screen proof in <see cref="MpTakeBackScreenTests"/>.)
/// </summary>
public sealed class TakeBackScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Own = new(0, 0);

    private static DuelSession StartPvE(int sideSize) => DuelSession.Start(Pack,
        new DuelChoices { Format = DuelFormat.PvE, SideSize = sideSize, Seed = 13, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });

    [Theory]
    [InlineData(2)]     // a team battle: U32 — no Confirm, nothing held
    [InlineData(1)]     // a lone wizard: unchanged, locks on the click (CONTROL — the same behaviour as the team case now)
    public void A_single_player_pass_commits_on_the_click_with_no_held_pick_and_no_controls(int sideSize)
    {
        Sta.Run(() =>
        {
            using var session = StartPvE(sideSize);
            Assert.False(session.CanHoldPick, "single-player never holds a pick (U32: a team battle has no Confirm step).");
            var screen = new DuelScreen();
            bool over = false, resolved = false, everHeld = false, everShown = false;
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
                if (screen.TakeBackShown) everShown = true;
                if (!passed && session.IsChoosing && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal)) { screen.TestPass(); passed = true; }
                return resolved;
            }, TimeSpan.FromSeconds(30));

            screen.Stop();
            Assert.Null(fail);
            // CONTROL: were a single-player hold restored (a Confirm step put back), the pass would be held — everHeld / everShown would trip and
            // the pass would not resolve on the click. The clean resolve with nothing held proves the pick commits at once.
            Assert.False(everHeld, "a single-player pick was held.");
            Assert.False(everShown, "a Take back board was shown for a single-player pick (U32: there is no Confirm/Take back in single-player).");
            Assert.True(done && resolved, "the pass did not lock and resolve on the click.");
            session.Flee();
        });
    }
}
