using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The boss fight on the 2D screen (0.8.3, boss-4v8.md): the Boss fights mode of the modes page (0.8.4.2; before, a button of the start screen), the page, and the plates of the duel.</summary>
public sealed class BossScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static IEnumerable<T> All<T>(FrameworkElement page) where T : DependencyObject
    {
        page.UpdateLayout();
        return Sta.Descendants(page).OfType<T>();
    }

    private static void Press(FrameworkElement page, string id) =>
        All<FrameworkElement>(page).Single(b => AutomationProperties.GetAutomationId(b) == id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Tap(UIElement element) =>
        Sta.Tap(element, MouseButton.Left);

    [Fact]
    public void The_modes_pages_Boss_fights_Go_opens_the_list_and_choosing_the_fight_goes_to_the_boss_page() => Sta.Run(() =>
    {
        var start = new ModesPage(null, new ModesPerson("RoosterCat", "fire", null, false, true), Pack);
        Sta.Layout(start, 1280, 720);
        bool wanted = false;
        start.BossesChosen += () => wanted = true;
        Assert.False(start.BossListOpen);
        start.Select(GameModes.Bosses);
        Press(start, "ModesGo");
        Assert.True(start.BossListOpen);
        Assert.False(wanted);                                          // CONTROL: the Go alone does not go to the boss page

        // Closing the list is not choosing.
        Press(start, "BossListClose");
        Assert.False(start.BossListOpen);
        Assert.False(wanted);

        // The list has the 4 against 8 fight; choosing it goes on to the boss page.
        Press(start, "ModesGo");
        Sta.Layout(start, 1280, 720);
        var entries = All<FrameworkElement>(start).Where(b => AutomationProperties.GetAutomationId(b).StartsWith("BossListChoose", StringComparison.Ordinal)).ToArray();
        Assert.Equal(BossFights.List.Select(f => $"BossListChoose{f.Id}"), entries.Select(b => AutomationProperties.GetAutomationId(b)));
        Assert.DoesNotContain(All<FrameworkElement>(start), p => AutomationProperties.GetAutomationId(p).StartsWith("BossList", StringComparison.Ordinal) && p is not BossList && AutomationProperties.GetAutomationId(p) is not "BossListClose" && !AutomationProperties.GetAutomationId(p).StartsWith("BossListChoose", StringComparison.Ordinal));     // no Standard/Challenge here: the boss page has them
        Press(start, "BossListChoose4v8");
        Assert.True(wanted);
        Assert.False(start.BossListOpen);
    });

    [Fact]
    public void The_page_shows_the_eight_and_Fight_starts_with_what_is_picked() => Sta.Run(() =>
    {
        foreach (var (w, h) in new[] { (1280, 720), (2560, 1080) })
        {
            var page = new BossPage(Pack, new BossChoices { School = "fire" });
            Sta.Layout(page, w, h);
            if (ArcanaDuel.Art.NewLook.On)          // each boss with its name, and all eight in the ring
            {
                var said = Sta.Words(page).Select(t => t.Replace("\n", " ")).ToArray();
                foreach (string s in BossFights.Schools)
                {
                    Assert.Contains(Pack.Characters.First(c => c.Id == $"boss.{s}").Build.Name, said);
                    Assert.Contains(said, t => t.StartsWith($"{ArcanaDuel.App.Logic.Palette.SchoolName(s)} boss", StringComparison.Ordinal));
                }
                Sta.EverythingHasItsRoom(page, w, h, "the boss page");
            }
            else
            {
            var figures = All<WizardFigure>(page).Where(f => f.Parent is System.Windows.Controls.StackPanel).ToArray();      // the eight tiles, not those of the helpers' ring
            Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}"), figures.Select(f => f.Minion));
            Assert.All(figures, f => Assert.True(f.IsShape));
            }
            Assert.Equal((BossMode.Standard, "fire"), (page.Mode, page.School));

            Tap(All<FrameworkElement>(page).Single(p => AutomationProperties.GetAutomationId(p) == "BossChallenge"));
            Sta.Layout(page, w, h);
            Tap(ArcanaDuel.Art.NewLook.On ? Sta.Part(page, "BossSchoolice")! : All<StartScreen.SchoolTile>(page).First(t => AutomationProperties.GetName(t) == "Ice"));     // the player's row comes first; the helpers' panel has an Ice too
            BossChoices? started = null;
            page.Started += c => started = c;
            Press(page, "BossFight");
            Assert.Equal((BossMode.Challenge, "ice"), (started!.Mode, started.School));

            // The Fight button is on the screen without scrolling, at both sizes.
            var fight = All<FrameworkElement>(page).Single(b => AutomationProperties.GetAutomationId(b) == "BossFight");
            var at = fight.TransformToAncestor(page).Transform(new Point(0, fight.ActualHeight));
            Assert.True(at.Y <= h, $"Fight ends at {at.Y} of {h}");
        }
    });

    [Fact]
    public void In_round_one_the_second_team_of_bosses_rests_and_its_plates_say_so() => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, new BossChoices { School = "life", Seed = 6 });
        var duel = new DuelScreen();
        duel.Begin(session, PlaySpeed.Instant);
        Sta.Layout(duel, 1280, 720);
        Assert.True(Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(30)));
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(200));
        Assert.Equal(1, session.View.Round);
        Assert.Equal(new[] { 4, 5, 6, 7 }, session.View.Wizards.Where(v => v.IsResting).Select(v => v.Seat.Position).Order());
        Assert.Equal(4, All<NamePlate>(duel).Count(p => p.NoteText == "rests"));
        Assert.Equal(8, All<WizardFigure>(duel).Count(f => f.Minion is { } m && m.StartsWith("boss.", StringComparison.Ordinal) && f.IsShape));
        duel.Stop();
    });

    /// <summary>The user, 2026-12-06: in the boss fight "Your turn" and the clock go above the health ball, in the empty space left of the plates.</summary>
    [Fact]
    public void In_a_boss_fight_the_clock_stands_above_the_health_ball_and_covers_no_plate() => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, new BossChoices { School = "fire", Seed = 8 });
        var duel = new DuelScreen();
        duel.Begin(session, PlaySpeed.Instant);
        Assert.True(Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(30)));
        foreach (var (w, h) in new[] { (1280, 720), (2560, 1080) })
        {
            Sta.Layout(duel, w, h);
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(150));
            Sta.Layout(duel, w, h);
            Rect Box(FrameworkElement e) => e.TransformToAncestor(duel).TransformBounds(new Rect(e.RenderSize));
            var clock = All<TurnClock>(duel).Single();
            Assert.True(clock.Stacked);
            Assert.Equal("Your turn", duel.TurnClockShown.Words);
            var at = Box(clock);
            var ball = Box(All<HealthBall>(duel).Single());
            Assert.True(at.Width > 40 && at.Height > 60, $"{w}x{h}: {at}");
            Assert.True(at.Left >= 0 && at.Right < w * 0.25, $"{w}x{h}: {at}");
            Assert.True(at.Bottom <= ball.Top, $"{w}x{h}: clock {at}, ball {ball}");
            Assert.All(All<NamePlate>(duel).Where(p => p.IsVisible), p => Assert.False(Box(p).IntersectsWith(at), $"{w}x{h}: clock {at} covers a plate {Box(p)}"));
        }
        duel.Stop();
    });

    [Fact]
    public void In_an_ordinary_duel_the_clock_stays_over_the_ring() => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, new DuelChoices { Seed = 8, SideSize = 4 });
        var duel = new DuelScreen();
        duel.Begin(session, PlaySpeed.Instant);
        Sta.Layout(duel, 1280, 720);
        Assert.True(Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(30)));
        Sta.Layout(duel, 1280, 720);
        var clock = All<TurnClock>(duel).Single();
        Assert.False(clock.Stacked);
        Assert.Equal(HorizontalAlignment.Stretch, clock.HorizontalAlignment);
        duel.Stop();
    });
}
