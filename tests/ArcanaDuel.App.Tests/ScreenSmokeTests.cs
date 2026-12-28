using ArcanaDuel.App.Sound;
using ArcanaDuel.Play.Sound;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Round 2 found a crash by looking: the duel screen added a pointer twice, while 909 tests were green. These
/// build the real screens, show many snapshots one after another on the same screen, and play whole duels through it.</summary>
public class ScreenSmokeTests
{
    private static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080) };

    [Fact]
    public void DuelScreen_shows_every_shot_state_in_turn_on_one_screen()
    {
        Sta.Run(() =>
        {
            var shots = ShotStates.All();
            Assert.True(shots.Count >= 4);
            foreach (var (w, h) in Sizes)
            {
                var screen = new DuelScreen();
                var firstCount = new Dictionary<string, int>();
                // Three times through the whole list on the SAME screen. Pass 0 is a warm-up (WPF builds a hidden button's
                // template only when it first shows); passes 1 and 2 must then match exactly, or a child is added twice.
                for (int pass = 0; pass < 3; pass++)
                {
                    foreach (var shot in shots)
                    {
                        screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
                        Sta.Layout(screen, w, h);
                        int count = Sta.Descendants(screen).Count();
                        if (pass == 1) firstCount[shot.Name] = count;
                        else if (pass == 2) Assert.True(firstCount[shot.Name] == count,
                            $"{shot.Name} at {w}x{h}: {firstCount[shot.Name]} visuals on pass 1, {count} on pass 2");
                    }
                }
            }
        });
    }

    [Fact]
    public void The_main_deck_lies_face_down_left_of_the_hand_and_gets_thinner()
    {
        Sta.Run(() =>
        {
            Assert.Equal(new[] { 0, 1, 1, 2, 5, 5 }, new[] { 0, 1, 12, 13, 53, 60 }.Select(DeckPile.Layers));
            var shot = ShotStates.Big4v4();
            foreach (var (w, h) in Sizes.Append((2560, 1040)))
                foreach (int left in new[] { 53, 1, 0 })
                {
                    var screen = new DuelScreen();
                    screen.ShowSnapshot(shot.View with { MainCount = left }, PlaySpeed.Fast, shot.YourTurn, null, Array.Empty<Seat>(), null, null);
                    Sta.Layout(screen, w, h);
                    Rect Box(FrameworkElement e) => e.TransformToAncestor(screen).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
                    var pile = Sta.Descendants(screen).OfType<DeckPile>().Single();
                    var cards = Sta.Descendants(screen).OfType<CardControl>().Select(Box).ToArray();
                    Assert.Equal(left, pile.Cards);
                    Assert.Equal(left.ToString(), Sta.Descendants(pile).OfType<CardSign>().Single().Number);
                    Assert.Contains($"{left} card", (string)pile.ToolTip);
                    Assert.True(Box(pile).Left >= 8 && Box(pile).Bottom <= h, $"{Box(pile)} at {w}x{h}");
                    Assert.All(cards, c => Assert.True(c.Left > Box(pile).Right && Math.Abs(c.Top - Box(pile).Top) < 1, $"{c} and the pile {Box(pile)}"));
                    Assert.True(cards.Max(c => c.Right) <= w);
                }
        });
    }

    [Fact]
    public void The_hand_draws_again_only_what_looks_different()
    {
        Sta.Run(() =>
        {
            var view = ShotStates.Big4v4().View;
            var hand = new HandBar(new CombatButton("Pass"), new CombatButton("Draw"), new CombatButton("Flee"));
            CardControl[] Cards() => Sta.Descendants(hand).OfType<CardControl>().ToArray();
            hand.Show(view, null);
            var first = Cards();
            Assert.Equal(view.Hand.Select(c => c.Id), first.Select(c => c.CardId));
            hand.Show(view, null);
            Assert.Equal(first, Cards());

            hand.Show(view, view.Hand[1].Id);                                           // picked: that one alone
            Assert.Equal(new[] { 1 }, Enumerable.Range(0, first.Length).Where(i => Cards()[i] != first[i]));

            var fewer = view with { Hand = view.Hand.Skip(1).ToArray() };               // gone: its place stays empty, the others stay
            hand.Show(fewer, null);
            Assert.Equal(first.Skip(2), Cards().Skip(1));
            Assert.Equal(fewer.Hand.Select(c => c.Id), Cards().Select(c => c.CardId));

            var dear = view with { Hand = view.Hand.Select(c => c with { CanPay = false }).ToArray() };
            hand.Show(dear, null);
            Assert.All(Cards(), c => Assert.Equal((Color)ColorConverter.ConvertFromString(CardControl.CannotPay), c.Cost.NumberColour));
            Assert.Equal(view.Hand.Select(c => c.Id).Order(), Cards().Select(c => c.CardId).Order());
        });
    }

    [Fact]
    public void The_stats_page_shows_won_and_lost_for_every_school_and_for_all_together()
    {
        Sta.Run(() =>
        {
            DuelRecord D(DuelResult result, string school, string against) => new() { Result = result, School = school, Against = new[] { against }, SideSize = 1, Rounds = 4 };
            var player = new Player("RoosterCat", DateTime.UtcNow, new[]
            {
                D(DuelResult.Won, "fire", "ice"), D(DuelResult.Won, "fire", "ice"), D(DuelResult.Lost, "fire", "storm"),
                D(DuelResult.Fled, "death", "ice"), D(DuelResult.Drawn, "death", "ice"),
            });
            var page = new StatsPage(player, SampleContent.StarterPack.Spells);
            Sta.Layout(page, 1280, 720);
            if (ArcanaDuel.Art.NewLook.On) { Sta.Tap(Sta.Part(page, "StatsAll")!); Sta.Layout(page, 1280, 720); }          // its second page has every number
            string[] Lines(string heading)
            {
                if (ArcanaDuel.Art.NewLook.On) return NewLines(heading);
                var title = Sta.Descendants(page).OfType<TextBlock>().Single(t => t.Text == heading);
                return ((StackPanel)title.Parent).Children.OfType<DockPanel>()
                    .Select(l => string.Join(" ", Sta.Words(l).Where(t => t.Length > 0).OrderBy(t => char.IsDigit(t[0]) ? 1 : 0))).ToArray();
            }
            // Drawn in the new look: the heads after the heading, then a place for each line.
            string[] NewLines(string heading)
            {
                Assert.Contains(heading, Sta.Words(page));
                foreach (string head in new[] { "Won", "Lost", "Drawn", "Wins" }) Assert.Contains(head, Sta.Words(page));
                return Sta.Ids(page, $"Score_{heading}_").Select(i => Sta.Said(Sta.Part(page, i)).Replace('\n', ' ')).Prepend("Won Lost Drawn Wins").ToArray();
            }
            Assert.Equal(new[]
            {
                "Won Lost Drawn Wins", "Fire 2 1 0 67%", "Ice 0 0 0", "Storm 0 0 0", "Myth 0 0 0", "Life 0 0 0", "Death 0 1 1 0%", "Balance 0 0 0", "All schools 2 2 1 40%",
            }, Lines("Your schools"));
            Assert.Equal("Ice 2 1 1 50%", Lines("Against schools")[2]);
        });
    }

    /// <summary>A wizard that gains a second line of effects makes its plate taller; the plates below must move at once.
    /// They used to stay put for a whole cast and cover the new line.</summary>
    [Fact]
    public void Plates_do_not_overlap_when_a_wizard_gains_effects()
    {
        Sta.Run(() =>
        {
            var shot = ShotStates.Big4v4();
            var bare = shot.View with { Wizards = shot.View.Wizards.Select(w => w with { Effects = w.Effects.Take(1).ToArray() }).ToArray() };
            var screen = new DuelScreen();
            foreach (var view in new[] { bare, shot.View })
            {
                screen.ShowSnapshot(view, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
                Sta.Layout(screen, 2560, 1040);
            }
            var plates = Sta.Descendants(screen).OfType<WizardBadge>()
                .Select(p => (p.Seat, Box: new Rect(p.TranslatePoint(new Point(), screen), p.RenderSize))).ToList();
            Assert.Equal(8, plates.Count);
            foreach (var side in plates.GroupBy(p => p.Seat.Team))
            {
                var column = side.OrderBy(p => p.Box.Top).ToList();
                for (int i = 1; i < column.Count; i++)
                    Assert.True(column[i].Box.Top >= column[i - 1].Box.Bottom, $"{column[i].Seat} covers {column[i - 1].Seat}");
            }
        });
    }

    /// <summary>The same state shown again and again must not grow the tree.</summary>
    [Fact]
    public void DuelScreen_showing_one_state_ten_times_does_not_grow()
    {
        Sta.Run(() =>
        {
            var shot = ShotStates.Big4v4();
            var screen = new DuelScreen();
            int? baseline = null;
            for (int i = 0; i < 10; i++)
            {
                screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
                Sta.Layout(screen, 1920, 1080);
                int count = Sta.Descendants(screen).Count();
                baseline ??= count;
                Assert.Equal(baseline, count);
            }
        });
    }

    [Fact]
    public void StartScreen_and_EndScreen_build_and_lay_out_at_both_sizes()
    {
        Sta.Run(() =>
        {
            var choices = new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 2 };
            var view = ShotStates.Fresh1v1().View;
            foreach (var (w, h) in Sizes)
            {
                var start = new StartScreen(choices);
                Sta.Layout(start, w, h);
                Assert.True(Sta.Descendants(start).OfType<Button>().Any());

                foreach (var over in new[]
                {
                    new DuelStep.DuelOver(0, 7, false) { Before = view, After = view },
                    new DuelStep.DuelOver(1, 3, false) { Before = view, After = view },
                    new DuelStep.DuelOver(null, 9, false) { Before = view, After = view },
                    new DuelStep.DuelOver(null, 2, true) { Before = view, After = view },
                })
                {
                    var end = new EndScreen(over);
                    Sta.Layout(end, w, h);
                    Assert.True(Sta.Descendants(end).OfType<Button>().Count() >= 2);
                }
            }
        });
    }

    [Theory]
    [InlineData(1, 11, DuelFormat.PvE)]
    [InlineData(2, 5, DuelFormat.PvPAlternating)]
    [InlineData(4, 3, DuelFormat.PvE)]
    [InlineData(8, 6, DuelFormat.PvPAlternating)]
    public void A_whole_duel_plays_through_DuelScreen_at_instant_speed(int sideSize, int seed, DuelFormat format)
    {
        Sta.Run(() =>
        {
            var choices = new DuelChoices { Seed = seed, Format = format, SideSize = sideSize };
            using var session = DuelSession.Start(SampleContent.StarterPack, choices);
            var screen = new DuelScreen();
            Exception? failure = null;
            DuelStep.DuelOver? over = null;
            int moves = 0;
            screen.Ended += o => over = o;
            screen.Failed += ex => failure = ex;
            screen.Begin(session, PlaySpeed.Instant);
            Sta.Layout(screen, 1920, 1080);

            // The player's clicks, through the same session commands the buttons post: cast what can be paid, else pass.
            var driver = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(3),
            };
            driver.Tick += (_, _) =>
            {
                if (!session.IsChoosing) return;
                var view = session.View;
                foreach (var card in view.Hand.Where(c => c.CanPay).OrderByDescending(c => c.Spell.PipCost))
                {
                    var options = Targeting.For(view, card);
                    Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
                    if (options.NeedsChoice && target is null) continue;
                    if (session.Cast(card.Id, target).Accepted) { moves++; return; }
                }
                session.Pass();
                moves++;
            };
            driver.Start();

            bool finished = Sta.Pump(() => over is not null || failure is not null, TimeSpan.FromSeconds(120));
            driver.Stop();
            screen.Stop();

            Assert.Null(failure);
            Assert.True(finished, "The duel did not end in 120 seconds (a hang).");
            Assert.NotNull(over);
            Assert.True(moves > 0);
            Sta.Layout(screen, 1920, 1080);   // the screen still draws after the last step
        });
    }

    /// <summary>A duel against computers can be paused (user, 2026-12-05): the time to choose stands still and no step is shown, then
    /// everything goes on where it was.</summary>
    [Fact]
    public void A_duel_against_computers_pauses_the_clock_and_the_steps()
    {
        Sta.Run(() =>
        {
            var choices = new DuelChoices { Seed = 21, Format = DuelFormat.PvPAlternating, SideSize = 2 };
            using var session = DuelSession.Start(SampleContent.StarterPack, choices);
            Assert.True(session.CanPause);
            Assert.True(session.TurnSeconds > 3);
            var screen = new DuelScreen();
            int begun = 0;
            screen.StepBegun += _ => begun++;
            screen.Begin(session, PlaySpeed.Normal);
            Sta.Layout(screen, 1280, 720);
            Assert.True(Sta.Pump(() => session.IsChoosing && screen.ClockLeft > 0, TimeSpan.FromSeconds(60)));

            screen.TogglePause();
            Assert.True(screen.Paused);
            int left = screen.ClockLeft;
            Sta.Pump(() => false, TimeSpan.FromSeconds(2.2));
            Assert.Equal(left, screen.ClockLeft);                 // the time stood still
            Assert.True(session.IsChoosing);
            screen.TogglePause();
            Sta.Pump(() => false, TimeSpan.FromSeconds(1.5));
            Assert.True(screen.ClockLeft < left, $"{screen.ClockLeft} of {left}");   // control: it runs again

            // Steps: after a pass the computers take their turns, but not while paused.
            Assert.True(session.Pass().Accepted);
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(50));
            screen.TogglePause();
            int before = begun;
            Sta.Pump(() => false, TimeSpan.FromSeconds(2));
            Assert.Equal(before, begun);
            screen.TogglePause();
            Assert.True(Sta.Pump(() => begun > before, TimeSpan.FromSeconds(10)));   // control: they come again
            screen.Stop();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]       // control: an ordinary duel shows nothing of it
    public void Fast_PvP_shows_the_damage_growing_at_a_new_round(bool fast)
    {
        // The user, 2026-12-05 night: "there should be something to visualize the damage boosting when it happens at new turn order".
        Sta.Run(() =>
        {
            var choices = new DuelChoices { Seed = 21, Format = DuelFormat.PvPAlternating, SideSize = 1, Rules = new GameRules { FastPvP = fast } };
            using var session = DuelSession.Start(SampleContent.StarterPack, choices);
            var screen = new DuelScreen();
            try
            {
                screen.Begin(session, PlaySpeed.Instant);
                Sta.Layout(screen, 1280, 720);
                Assert.True(Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(30)));
                Sta.Pump(() => false, TimeSpan.FromMilliseconds(200));
                if (fast)
                {
                    Assert.Equal("Damage +10%", screen.FastShown.Surge);
                    Assert.Equal("Fast PvP: damage +10%, pierce +20%", screen.FastShown.Line);
                    session.Pass();
                    Assert.True(Sta.Pump(() => screen.FastShown.Surge == "Damage +20%", TimeSpan.FromSeconds(30)), screen.FastShown.Surge);
                }
                else Assert.Equal(("", ""), screen.FastShown);
            }
            finally
            {
                screen.Stop();
            }
        });
    }

    [Fact]
    public void The_red_clock_beeps_lightly_each_second()
    {
        // The user, 2026-12-05 night: "the countdown timer when red should start beeping lightly just like w101 timer".
        Sta.Run(() =>
        {
            var heard = new List<(int Left, double Gain)>();
            var choices = new DuelChoices { Seed = 21, Format = DuelFormat.PvE, SideSize = 1, Rules = new GameRules { PvESeconds = 15 } };
            using var session = DuelSession.Start(SampleContent.StarterPack, choices);
            var screen = new DuelScreen();
            try
            {
                Sounds.Heard = cue => { if (cue.Id.What == Sfx.ClockBeep) heard.Add((screen.ClockLeft, cue.Gain)); };
                screen.Begin(session, PlaySpeed.Instant);
                Sta.Layout(screen, 1280, 720);
                Assert.True(Sta.Pump(() => session.IsChoosing && screen.ClockLeft > 0, TimeSpan.FromSeconds(30)));
                Assert.True(Sta.Pump(() => screen.ClockLeft == TurnClock.HurryFrom + 1, TimeSpan.FromSeconds(15)));
                Assert.Empty(heard);                                                    // control: not while the clock is not red
                Assert.True(Sta.Pump(() => !session.IsChoosing || screen.ClockLeft == 0, TimeSpan.FromSeconds(16)));
                Assert.Equal(new[] { 10, 9, 8, 7, 6, 5, 4, 3, 2, 1 }, heard.Select(h => h.Left));     // red from 10, as the recording       // once each red second, never twice
                Assert.All(heard, h => Assert.True(h.Gain < 1));                        // lightly
            }
            finally
            {
                Sounds.Heard = null;
                screen.Stop();
            }
        });
    }

    /// <summary>Found by filming a real 4 a side duel: after a cast, "Choosing a target for..." and Cancel stayed up for
    /// everybody else's turns.</summary>
    [Fact]
    public void After_a_cast_the_old_choice_is_gone_while_the_others_take_their_turns()
    {
        Sta.Run(() =>
        {
            var choices = new DuelChoices { Seed = 21, Format = DuelFormat.PvPAlternating, SideSize = 4 };
            using var session = DuelSession.Start(SampleContent.StarterPack, choices);
            var screen = new DuelScreen();
            screen.Begin(session, PlaySpeed.Instant);
            Sta.Layout(screen, 1920, 1080);
            Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn"), TimeSpan.FromSeconds(30)));
            Assert.True(Sta.Pump(() => screen.TurnClockShown.Words == "Your turn", TimeSpan.FromSeconds(5)));     // big over the duel (user, 2026-12-05)
            if (session.TurnSeconds > 0) Assert.InRange(screen.TurnClockShown.Seconds, 1, session.TurnSeconds);       // and the time on its dial

            var card = session.View.Hand.First(c => c.CanPay && Targeting.For(session.View, c).NeedsChoice);
            var seat = Targeting.For(session.View, card).Choices[0];
            Click(Sta.Descendants(screen).OfType<CardControl>().First(c => c.CardId == card.Id));
            Assert.True(screen.CancelShown);                                  // control: the choice was up
            Assert.StartsWith("Choosing a target", screen.InfoText);

            Click(Sta.Descendants(screen).OfType<WizardBadge>().First(b => b.Seat == seat));
            Assert.True(Sta.Pump(() => screen.InfoText == DuelScreen.WaitingText, TimeSpan.FromSeconds(5)), screen.InfoText);
            Assert.False(screen.CancelShown);
            Assert.True(Sta.Pump(() => screen.InfoText.StartsWith("Your turn"), TimeSpan.FromSeconds(30)));
            screen.Stop();
        });
    }

    [Fact]
    public void The_player_chooses_the_school_of_the_next_pips_on_their_turn()
    {
        Sta.Run(() =>
        {
            using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 21, Format = DuelFormat.PvPAlternating, PlayerSchool = "fire", Level = 100 });
            var screen = new DuelScreen();
            screen.Begin(session, PlaySpeed.Instant);
            Sta.Layout(screen, 1280, 720);
            Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn"), TimeSpan.FromSeconds(30)));
            var picker = Sta.Descendants(screen).OfType<PipSchoolPicker>().Single();
            Assert.Equal(("fire", true), (picker.School, picker.CanChoose));
            var ice = picker.Open().Single(b => (string)b.Tag == "ice");
            ice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(Sta.Pump(() => picker.School == "ice", TimeSpan.FromSeconds(5)));
            Assert.True(session.IsChoosing);
            screen.Stop();
        });
    }

    private static void Click(UIElement element) =>
        element.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0,
            System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent });
}
