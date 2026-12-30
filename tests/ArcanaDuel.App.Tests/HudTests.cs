using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Sound;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Tests;

/// <summary>0.8.1: the health ball, the signs round the wizards, the sounds, and that all of them change as the spell lands.</summary>
public class HudTests
{
    private static Rect Box(FrameworkElement e, Visual on) => e.TransformToAncestor(on).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));

    [Fact]
    public void The_health_ball_stands_bottom_left_and_covers_nothing()
    {
        Sta.Run(() =>
        {
            foreach (var shot in ShotStates.All())
                foreach (var (w, h) in new[] { (2560, 1080), (1920, 1080), (1280, 720), (960, 600) })
                {
                    var screen = new DuelScreen();
                    Sta.Layout(screen, w, h);           // as in the game: the window has its size before there are any cards
                    screen.ShowSnapshot(shot.View, PlaySpeed.Fast, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
                    Sta.Layout(screen, w, h);
                    var ball = Box(screen.Ball, screen);
                    Assert.True(ball.Left >= 4 && ball.Left < 30 && ball.Bottom <= h && ball.Bottom > h - 40, $"{ball} at {w}x{h}");
                    Assert.True(ball.Height >= h * 0.2, $"{ball} at {w}x{h}");
                    var others = Sta.Descendants(screen).Where(d => d is CardControl or DeckPile or WizardBadge or ActionButton).Cast<FrameworkElement>().Where(e => e.IsVisible || e.ActualWidth > 0).Select(e => Box(e, screen));
                    Assert.All(others, o => Assert.False(o.IntersectsWith(ball), $"{o} and the ball {ball}, {shot.Name} at {w}x{h}"));
                    if (w == 2560)
                    {
                        var hand = Box(screen.Hand, screen);
                        Assert.Equal(w / 2.0, hand.Left + hand.Width / 2, 0);
                    }
                    Assert.Equal(shot.View.Player.Health, screen.Ball.Motion.Health);
                    Assert.Equal(shot.View.Player.AllPips + shot.View.Player.ShadowPips, screen.Ball.Pips.Count);
                }
        });
    }

    /// <summary>0.8.1, second build: the plates and the three boards look and stand as in the user's pictures of Wizard101.</summary>
    [Fact]
    public void Every_plate_shows_name_health_and_pips_and_the_three_boards_stand_under_the_hand()
    {
        Sta.Run(() =>
        {
            foreach (var shot in ShotStates.All())
                foreach (var (w, h) in new[] { (2560, 1040), (1280, 720) })
                {
                    var screen = new DuelScreen();
                    Sta.Layout(screen, w, h);
                    screen.ShowSnapshot(shot.View, PlaySpeed.Fast, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
                    Sta.Layout(screen, w, h);
                    var plates = Sta.Descendants(screen).OfType<WizardBadge>().ToArray();
                    foreach (var wizard in shot.View.Wizards)
                    {
                        var badge = plates.Single(b => b.Seat == wizard.Seat);
                        Assert.Equal(DisplayModels.HealthOf(wizard.Health, wizard.MaxHealth), badge.Plate.HealthText);
                        Assert.True(badge.Plate.NameText.Length > 0 && Letters.CanWrite(badge.Plate.NameText), badge.Plate.NameText);
                        Assert.Equal(wizard.AllPips + wizard.ShadowPips, badge.Plate.Pips.Count);      // minions too (user, 2026-12-05)
                    }
                    for (int i = 0; i < plates.Length; i++)
                        for (int k = 0; k < i; k++)
                        {
                            // A wizard and the pet on its pet place are stacked on purpose (user, 2026-12-07); their slot against the rest: PetPlatePairTests.
                            if (plates[i].Seat.Team == plates[k].Seat.Team && plates[i].Seat.Position == -1 - plates[k].Seat.Position) continue;
                            var (a, b) = (Box(plates[i].Plate, screen), Box(plates[k].Plate, screen));
                            a.Intersect(b);
                            Assert.True(a.IsEmpty || a.Width < 1 || a.Height < 1, $"plates of {plates[i].Seat} and {plates[k].Seat}, {shot.Name} at {w}x{h}");
                        }

                    var boards = Sta.Descendants(screen).OfType<CombatButton>().Where(b => b.Text is "Pass" or "Draw" or "Flee").OrderBy(b => Box(b, screen).Left).ToArray();
                    Assert.Equal(new[] { "Pass", "Draw", "Flee" }, boards.Select(b => b.Text));
                    Assert.Single(boards.Select(b => Math.Round(Box(b, screen).Top)).Distinct());
                    Assert.True(Box(boards[0], screen).Right < Box(boards[1], screen).Left && Box(boards[1], screen).Right < Box(boards[2], screen).Left);
                    Assert.All(boards, b => Assert.Equal(CombatButton.BoardWidth / CombatButton.BoardHeight, b.ActualWidth / b.ActualHeight, 1));
                    Assert.All(boards, b => Assert.True(Box(b, screen).Bottom <= h && System.Windows.Automation.AutomationProperties.GetName(b) == b.Text));
                }
        });
    }

    [Fact]
    public void The_eight_places_have_eight_signs_and_everybody_keeps_theirs()
    {
        var signs = new[] { 0, 1 }.SelectMany(team => Enumerable.Range(1, 4).Select(mark => PlaceSign.Name(team, mark))).ToArray();
        Assert.Equal(new[] { "sun", "eye", "star", "moon", "dagger", "key", "ruby", "spiral" }, signs);
        Assert.Equal(8, new[] { 0, 1 }.SelectMany(team => Enumerable.Range(1, 4).Select(mark => PlaceSign.Colour(team, mark))).Distinct().Count());
        Sta.Run(() =>
        {
            foreach (string sign in signs)
            {
                var drawn = new DrawingVisual();
                using (var dc = drawn.RenderOpen()) PlaceSign.Draw(dc, sign, new Point(50, 50), 20, Brushes.White, Brushes.Black);
                Assert.InRange(drawn.ContentBounds.Width, 14, 48);
                Assert.InRange(drawn.ContentBounds.Height, 14, 48);
            }
        });
    }

    [Fact]
    public void Seven_pips_lie_over_the_ball_and_none_on_another()
    {
        var places = Enumerable.Range(0, 7).Select(i => HealthBall.PipPlace(i, false)).Concat(Enumerable.Range(0, 2).Select(i => HealthBall.PipPlace(i, true))).ToArray();
        for (int i = 0; i < places.Length; i++)
        {
            Assert.InRange(places[i].X, 9, HealthBall.FrameWidth - 9);
            Assert.InRange(places[i].Y, 9, HealthBall.FrameHeight - 9);
            for (int k = 0; k < i; k++) Assert.True((places[i] - places[k]).Length > 21, $"{i} and {k}");
        }
        Assert.True(places.Take(7).All(p => p.Y < 100));
    }

    /// <summary>Every sign on every wizard of every picture is drawn, and the layers let clicks through to the wizard.</summary>
    [Fact]
    public void The_signs_stand_round_their_wizard_and_take_no_clicks()
    {
        Sta.Run(() =>
        {
            foreach (var shot in ShotStates.All())
            {
                var screen = new DuelScreen();
                screen.ShowSnapshot(shot.View, PlaySpeed.Fast, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
                Sta.Layout(screen, 2560, 1080);
                foreach (var wizard in shot.View.Wizards)
                {
                    var signs = screen.Circle.SignsOf(wizard.Seat);
                    var look = ArenaSigns.Of(wizard);
                    Assert.Equal(look.Signs.Count, signs.Rings.Sum(r => r.Orbit.Count));
                    Assert.All(look.Signs, s => Assert.NotNull(SignArt.Picture(s)));
                    Assert.False(signs.Front.IsHitTestVisible || signs.Back.IsHitTestVisible);
                    var children = screen.Circle.Children;
                    var figure = children.OfType<WizardFigure>().Single(f => Math.Abs(System.Windows.Controls.Canvas.GetLeft(f) - System.Windows.Controls.Canvas.GetLeft(signs.Front)) < 0.01
                        && Math.Abs(System.Windows.Controls.Canvas.GetTop(f) - System.Windows.Controls.Canvas.GetTop(signs.Front)) < 0.01);
                    Assert.True(children.IndexOf(signs.Back) < children.IndexOf(figure) && children.IndexOf(figure) < children.IndexOf(signs.Front));
                }
            }
        });
    }

    /// <summary>A real duel at Fast. While a spell is on its way the plate and the ball of whoever it will hit still show the health from before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Health_falls_as_the_spell_lands_and_not_before(bool skipping)
    {
        Sta.Run(() =>
        {
            using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 4, Format = DuelFormat.PvPAlternating, SideSize = 2 });
            var screen = new DuelScreen();
            var heard = new List<SoundCue>();
            var now = (Step: (DuelStep.Cast?)null, Landed: false);
            int early = 0, late = 0, prompts = 0;
            Exception? failure = null;
            bool over = false;
            string Plate(Seat seat) => Sta.Descendants(screen).OfType<WizardBadge>().First(b => b.Seat == seat).Plate.HealthText;
            Sounds.Heard = cue =>
            {
                heard.Add(cue);
                if (cue.Id.What == Sfx.Impact && now.Step is { } step && !now.Landed)
                {
                    // Heard just before the ring changes: the last moment at which everybody must look as before.
                    foreach (var hit in step.Hits.Where(h => h.Damage > 0))
                        if (step.Before.Wizards.FirstOrDefault(w => w.Seat == hit.Target) is { } was) { Assert.Equal(DisplayModels.HealthOf(was.Health, was.MaxHealth), Plate(hit.Target)); early++; }
                    now.Landed = true;
                }
            };
            try
            {
                screen.StepBegun += step =>
                {
                    if (now is { Step: { } done, Landed: true })
                        foreach (var hit in done.Hits.Where(h => h.Damage > 0))
                            if (done.After.Wizards.FirstOrDefault(w => w.Seat == hit.Target) is { } then) { Assert.Equal(DisplayModels.HealthOf(then.Health, then.MaxHealth), Plate(hit.Target)); late++; }
                    now = (step as DuelStep.Cast, false);
                    if (step is DuelStep.ChoosePrompt) prompts++;
                };
                screen.Ended += _ => over = true;
                screen.Failed += ex => failure = ex;
                screen.Begin(session, PlaySpeed.Fast);
                Sta.Layout(screen, 2560, 1080);
                var started = DateTime.UtcNow;
                bool enough = Sta.Pump(() =>
                {
                    if (session.IsChoosing && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal))
                    {
                        var card = session.View.Hand.FirstOrDefault(c => c.CanPay && c.Spell.IsDamaging && Targeting.For(session.View, c).Choices.Count > 0);
                        if (card is null || !session.Cast(card.Id, Targeting.For(session.View, card).Choices[0]).Accepted) session.Pass();
                    }
                    if (skipping && now is { Step: not null, Landed: false })
                        screen.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
                    return over || failure is not null || (early >= 4 && late >= 4);
                }, TimeSpan.FromSeconds(90));
                Assert.Null(failure);
                Assert.True(enough && early > 0 && late > 0, $"{early} {late}");
                Assert.Equal(prompts, heard.Count(c => c.Id.What == Sfx.YourTurn));
                Assert.Contains(heard, c => c.Id.What == Sfx.Cast && c.Id.Short);
                Assert.Contains(heard, c => c.Id.What is Sfx.Pip or Sfx.PowerPip);
            }
            finally
            {
                Sounds.Heard = null;
                screen.Stop();
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_sound_and_the_music_slider_are_heard_and_both_volumes_are_remembered(bool music)
    {
        string word = music ? "Music" : "Sound";
        double Kept(string from) => music ? Settings.Load(from).MusicVolume : Settings.Load(from).Volume;
        string folder = Path.Combine(Path.GetTempPath(), $"wizardsduel-sound-{Guid.NewGuid():N}");
        try
        {
            new PlayerStore(Path.Combine(folder, "players")).SignIn("Tester", out _);
            (new Settings() with { LastPlayer = "Tester", Volume = 0.5, MusicVolume = 0.5 }).Save(folder);
            Sta.Run(() =>
            {
                var window = new MainWindow(folder);
                window.OpenSettings();                 // they are in the settings since 2026-12-29
                var page = window.SettingsPage!;
                Sta.Layout(page, 1280, 720);
                var button = Sta.Descendants(page).OfType<SoundButton>().Single(b => ((string)b.Content).StartsWith(word, StringComparison.Ordinal));
                Assert.Equal($"{word}: 50%", button.Content);
                foreach (var (turn, volume) in new[] { (120, 0.55), (120, 0.6), (-120, 0.55), (-120, 0.5) })
                {
                    button.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, turn) { RoutedEvent = UIElement.MouseWheelEvent });
                    Assert.Equal($"{word}: {volume * 100:0}%", button.Content);
                    Assert.Equal(volume, Kept(folder), 6);
                }
                button.OffOrOn();
                Assert.Equal(0, Kept(folder));
                button.OffOrOn();
                Assert.Equal((0.5, 0.5), (Settings.Load(folder).Volume, Settings.Load(folder).MusicVolume));      // and the other one was left alone
            });
        }
        finally
        {
            Sounds.VolumeChosen = Sounds.MusicVolumeChosen = null;
            Sounds.Volume = 0.8;
            Sounds.MusicVolume = 0.5;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
