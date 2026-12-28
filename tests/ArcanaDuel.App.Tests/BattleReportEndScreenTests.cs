using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Item 10a (user, 0.8.4.1): the post-duel report on the end screen, and its Sandbox toggle in the rules page. Each test names its control.
/// </summary>
public sealed class BattleReportEndScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static (DuelStep.DuelOver Over, BattleReport Report) PlayOne()
    {
        using var s = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = 3, Difficulty = Difficulty.Easy });
        var report = new BattleReport();
        DuelStep.DuelOver? over = null;
        new AutoPlayer(s, AutoPlayer.Policy.Sensible, 3).Run(TimeSpan.FromSeconds(25), step =>
        {
            report.Add(step);
            if (step is DuelStep.DuelOver o) over = o;
        });
        return (over!, report);
    }

    private static string[] Ids(DependencyObject root) => Sta.Descendants(root).OfType<FrameworkElement>()
        .Select(AutomationProperties.GetAutomationId).Where(s => !string.IsNullOrEmpty(s)).ToArray()!;

    private static void Tap(UIElement e) => Sta.Tap(e, MouseButton.Left);

    private static FrameworkElement Pick(DependencyObject root, string id)
    {
        Sta.Layout((FrameworkElement)root, 1280, 720);          // a click may have drawn it again
        return Sta.Descendants(root).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == id);
    }

    [Fact]
    public void The_end_screen_shows_the_report_when_it_is_given_and_hides_it_when_it_is_not()
    {
        Sta.Run(() =>
        {
            var (over, report) = PlayOne();

            var withReport = new EndScreen(over, report: report);
            Sta.Layout(withReport, 1280, 720);
            Assert.Contains("BattleReport", Ids(withReport));
            Assert.Contains("ToggleReport", Ids(withReport));
            // Final pass: the report is a solid board, the duel does not show through its numbers (control: drop its Background and this fails).
            var board = Sta.Descendants(withReport).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == "BattleReport");
            Assert.True(ArcanaDuel.Art.NewLook.On || ((System.Windows.Controls.Border)board).Background is { Opacity: 1.0 }, "the report board is not solid");

            var without = new EndScreen(over, report: null);        // control: the Sandbox toggle off (or a duel that did not count)
            Sta.Layout(without, 1280, 720);
            Assert.DoesNotContain("BattleReport", Ids(without));
            Assert.DoesNotContain("ToggleReport", Ids(without));
        });
    }

    [Fact]
    public void The_rules_page_has_a_battle_report_toggle_that_the_host_sets_and_a_guest_only_reads()
    {
        Sta.Run(() =>
        {
            var page = new RulesPage(new GameRules { ShowBattleReport = true });
            Sta.Layout(page, 1280, 720);
            Tap(Pick(page, "BattleReportOff"));
            Assert.False(page.Rules.ShowBattleReport);               // control: ignore the pick in the handler and this stays true
            Tap(Pick(page, "BattleReportOn"));
            Assert.True(page.Rules.ShowBattleReport);

            // Read-only: a guest's look does not change it.
            var ro = new RulesPage(new GameRules { ShowBattleReport = true }, readOnly: true);
            Sta.Layout(ro, 1280, 720);
            Tap(Pick(ro, "BattleReportOff"));
            Assert.True(ro.Rules.ShowBattleReport);
        });
    }

    [Fact]
    public void The_rules_page_has_a_pet_places_toggle_that_the_host_sets_and_a_guest_only_reads()
    {
        // 0.8.4.1 item 8a, beside the battle report toggle.
        Sta.Run(() =>
        {
            var page = new RulesPage(new GameRules());
            Sta.Layout(page, 1280, 720);
            var words = Sta.Words(page).ToArray();
            Assert.Contains("Minion places", words);                 // question BK default (0.8.4.2): the heading says minion, the saved key PetPlaces stays
            Assert.DoesNotContain("Pet places", words);              // control: the old heading is gone
            Assert.Contains(words, w => w.Contains("a minion stands just behind its wizard", StringComparison.OrdinalIgnoreCase));
            Tap(Pick(page, "PetPlacesOn"));
            Assert.True(page.Rules.PetPlaces);                       // control: ignore the pick in the handler and this stays false
            Assert.True(Sta.On(page.PetPick(on: true)));
            Tap(Pick(page, "PetPlacesOff"));
            Assert.False(page.Rules.PetPlaces);

            var ro = new RulesPage(new GameRules { PetPlaces = true }, readOnly: true);

            Sta.Layout(ro, 1280, 720);
            Tap(Pick(ro, "PetPlacesOff"));
            Assert.True(ro.Rules.PetPlaces);
        });
    }

    [Fact]
    public void The_rules_page_has_a_boss_cheats_switch_that_the_host_sets_and_a_guest_only_reads()
    {
        // Task 5.5. Control: ignore the pick in the handler and the editable half fails.
        Sta.Run(() =>
        {
            var page = new RulesPage(new GameRules());
            Sta.Layout(page, 1280, 720);
            var words = Sta.Words(page).ToArray();
            Assert.Contains("Boss cheats", words);
            Assert.Contains(words, w => w.Contains("earns no badge"));
            Assert.True(Sta.On(page.CheatsPick(on: true)));                  // on by default
            Tap(Pick(page, "BossCheatsOff"));
            Assert.False(page.Rules.BossCheats);
            Assert.True(Sta.On(page.CheatsPick(on: false)));
            Tap(Pick(page, "BossCheatsOn"));
            Assert.True(page.Rules.BossCheats);

            var ro = new RulesPage(new GameRules { BossCheats = false }, readOnly: true);

            Sta.Layout(ro, 1280, 720);
            Tap(Pick(ro, "BossCheatsOn"));
            Assert.False(ro.Rules.BossCheats);
        });
    }

    [Fact]
    public void The_rules_page_has_a_mana_switch_for_the_Roguelike() => Sta.Run(() =>
    {
        var page = new RulesPage(new GameRules());
        Sta.Layout(page, 1280, 720);
        Assert.Contains("Mana in the Roguelike", Sta.Words(page));
        Assert.True(Sta.On(page.ManaPick(on: true)));
        Tap(page.ManaPick(on: false));
        Assert.False(page.Rules.RunMana);
        Assert.True(Sta.On(page.ManaPick(on: false)));
        var ro = new RulesPage(new GameRules { RunMana = false }, readOnly: true);
        Sta.Layout(ro, 1280, 720);
        Tap(ro.ManaPick(on: true));
        Assert.False(ro.Rules.RunMana);
    });

    [Fact]
    public void A_pet_place_stands_just_behind_its_wizard_out_of_the_ring_and_its_plate_comes_right_after()
    {
        // 0.8.4.1 item 8a: a seat below 0 is the pet place of the wizard on place -1 - seat.
        foreach (int side in new[] { 1, 4, 8 })
            foreach (int team in new[] { 0, 1 })
                for (int place = 0; place < side; place++)
                {
                    var wizard = ArcanaDuel.App.Logic.CircleLayout.Of(new Seat(team, place), side, side);
                    var pet = ArcanaDuel.App.Logic.CircleLayout.Of(new Seat(team, -1 - place), side, side);
                    double Out(ArcanaDuel.App.Logic.SeatSpot s) => Math.Pow((s.X - 0.5) / ArcanaDuel.App.Logic.CircleLayout.RadiusX, 2) + Math.Pow((s.Y - 0.5) / ArcanaDuel.App.Logic.CircleLayout.RadiusY, 2);
                    Assert.True(Out(pet) > Out(wizard) * 1.3, $"{side} a side, team {team}, place {place}: the pet is out of the ring");   // control: no reach and this fails
                    Assert.Equal(wizard.Mark, pet.Mark);
                    Assert.True(Math.Abs(pet.X - wizard.X) < 0.25 && Math.Abs(pet.Y - wizard.Y) < 0.25, "near its wizard");
                }
        var order = new[] { new Seat(0, 1), new Seat(0, -2), new Seat(0, 0), new Seat(0, -1) }.OrderBy(ArcanaDuel.App.Logic.CircleLayout.OrderOf);
        Assert.Equal([new Seat(0, 0), new Seat(0, -1), new Seat(0, 1), new Seat(0, -2)], order);
        Assert.Equal(1, ArcanaDuel.App.Logic.CircleLayout.SideSize(ShotStates.Pets4v4().View with { Wizards = ShotStates.Pets4v4().View.Wizards.Where(w => w.Seat.Position <= 0).ToArray() }));
    }
}
