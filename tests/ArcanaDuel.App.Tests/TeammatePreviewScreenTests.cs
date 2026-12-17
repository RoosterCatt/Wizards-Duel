using System.Diagnostics;
using System.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Item 12a part (a), screen side (Coordinator, 2026-12-07): the duel screen overlays a teammate's live preview (a pick that arrived while the
/// person here is still choosing, <see cref="DuelSession.LivePreviews"/>) on top of the formal <see cref="DuelView.Plans"/> when it draws the
/// ring (<see cref="CircleView.Show"/>'s extraPlans). A seat the engine has already planned keeps its formal plan. Each test names its control.
/// </summary>
public sealed class TeammatePreviewScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    [Fact]
    public void A_live_preview_plan_is_shown_on_that_seats_plate_and_a_formal_plan_is_not_overridden()
    {
        Sta.Run(() =>
        {
            using var s = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = 5, Difficulty = Difficulty.Easy });
            AdvanceToChoose(s);
            var view = s.View;

            var freeSeat = view.Wizards.Select(w => w.Seat).First(seat => view.Plans.All(p => p.Seat != seat));
            var spell = Pack.Spells.First(sp => sp.GoesInDecks);

            var circle = new CircleView();
            Sta.Layout(circle, 1280, 720);

            // CONTROL: with no extra plans that seat shows no chosen spell on its plate.
            circle.Show(view, 2, Array.Empty<Seat>(), view.Player.Seat);
            Assert.Null(circle.ChromeOf(freeSeat)?.Chosen);

            // FEATURE: the live preview, passed as an extra plan, shows the spell on that plate.
            circle.Show(view, 2, Array.Empty<Seat>(), view.Player.Seat, null, new[] { new PlanView(freeSeat, spell, Array.Empty<Seat>()) });
            Assert.Equal(spell.Id, circle.ChromeOf(freeSeat)?.Chosen?.Spell.Id);

            // A seat the engine has already planned is NOT overridden by an extra plan: the formal plan wins (the overlay only fills seats with
            // no plan yet). CONTROL for that rule: a different spell handed in for an already-planned seat must be ignored.
            if (view.Plans.Count > 0)
            {
                var planned = view.Plans[0];
                var other = Pack.Spells.First(sp => sp.GoesInDecks && sp.Id != planned.Spell.Id);
                circle.Show(view, 2, Array.Empty<Seat>(), view.Player.Seat, null, new[] { new PlanView(planned.Seat, other, Array.Empty<Seat>()) });
                Assert.Equal(planned.Spell.Id, circle.ChromeOf(planned.Seat)?.Chosen?.Spell.Id);
            }

            s.Flee();
        });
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
            Thread.Sleep(5);
        }
    }
}
