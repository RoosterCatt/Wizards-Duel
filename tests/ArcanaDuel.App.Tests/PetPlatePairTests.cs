using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Pet places (item 8a, the user's picture of 2026-12-07): a wizard and the minion on its pet place share one slot. The minion's plate lies BEHIND the wizard's,
/// moved a little right and down like a stacked card, and only a band of it shows under the wizard's plate: the minion's health, "Spells left" and its Spells
/// button, no name and no pips. A red disc with a gold rim on the lower left corner swaps them; then the minion's whole plate is in front, with its pips, and the
/// wizard's band shows the wizard's health and pips. No effect chips hang under any plate: the hover shows them. Nothing covers a figure or a plate.
/// Each test names its control.
/// </summary>
public sealed class PetPlatePairTests
{
    private static readonly Seat Wizard = new(0, 0), Pet = new(0, -1);

    private static CircleView Shown(ShotStates.Shot shot, int side, double w, double h)
    {
        var circle = new CircleView();
        Sta.Layout(circle, w, h);
        circle.Show(shot.View, side, Array.Empty<Seat>(), shot.View.Player.Seat);
        Sta.Layout(circle, w, h);
        return circle;
    }

    /// <summary>The duel screen as a player sees it, and the ring in it.</summary>
    private static (DuelScreen Screen, CircleView Circle) OnScreen(ShotStates.Shot shot, double w, double h)
    {
        var screen = new DuelScreen();
        screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
        Sta.Layout(screen, w, h);
        return (screen, Sta.Descendants(screen).OfType<CircleView>().Single());
    }

    /// <summary>Where an element is drawn, in the circle's coordinates (its scale included).</summary>
    private static Rect Box(Visual within, FrameworkElement e) => e.TransformToAncestor(within).TransformBounds(new Rect(e.RenderSize));

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void The_minions_plate_lies_behind_the_wizards_moved_right_and_down_and_only_its_band_shows(int side)
    {
        // RUN control: in CircleView.PutSlot put the plate behind at the front plate's place (SetLeft(back, x); SetTop(back, y)): it no longer reaches past the
        // right edge nor down to the band, and this fails.
        Sta.Run(() =>
        {
            var circle = Shown(side == 4 ? ShotStates.Pets4v4() : ShotStates.Pets8v8(), side, 1280, 720);
            var (front, back) = (circle.PlateOf(Wizard)!, circle.PlateOf(Pet)!);
            Assert.Equal(PlateRole.Front, front.Role);
            Assert.Equal(PlateRole.Back, back.Role);
            Assert.True(circle.Children.IndexOf(back) < circle.Children.IndexOf(front), "the plate behind is drawn first");

            var (f, b, plate) = (Box(circle, front), Box(circle, back), Box(circle, front.Plate));
            double k = plate.Height / 74;                                   // the plate's own scale (74 = its full height)
            Assert.True(b.Left > f.Left + 10 * k, "moved right");
            Assert.True(b.Right > plate.Right + 1, "it reaches a little past the front plate's right edge");
            Assert.True(b.Top > f.Top && b.Top < plate.Bottom - 30 * k, "moved down, its top hidden under the front plate");
            Assert.InRange(b.Bottom - plate.Bottom, 20 * k, 26 * k);          // only the band shows under the front plate
            Assert.InRange(f.Bottom - b.Bottom, -1, 1);                       // and the pair takes no more room than that band: one slot

            // A wizard with no minion is alone and has no swap button.
            Assert.Equal(PlateRole.Alone, circle.PlateOf(new Seat(0, 1))!.Role);
            Assert.Null(circle.SwapOf(new Seat(0, 1)));
        });
    }

    [Fact]
    public void The_band_of_a_minion_shows_its_health_spells_left_and_Spells_button_but_no_name_and_no_pips()
    {
        // RUN control: in WizardBadge.SetSize pass `sliver: false`: the minion's plate is drawn whole with its name and its four pips, and this fails.
        Sta.Run(() =>
        {
            var circle = Shown(ShotStates.Pets4v4(), 4, 1280, 720);
            var (front, back) = (circle.PlateOf(Wizard)!, circle.PlateOf(Pet)!);
            Assert.Equal(4, circle.ChromeOf(Pet)!.Pips.Count);                // the minion HAS pips: the band hides them
            Assert.True(back.Plate.Sliver);
            Assert.False(back.Plate.NameDrawn);
            Assert.Equal(0, back.Plate.PipsDrawn);
            Assert.True(back.Plate.NoteDrawn);
            Assert.StartsWith("Spells left", back.Plate.NoteText);
            Assert.False(string.IsNullOrEmpty(back.Plate.HealthText));

            // Its Spells button shows without the mouse, in the band: under the front plate, covering none of it, and inside the plate behind.
            Assert.True(back.SpellsShown);
            var (spells, plate, b) = (Box(circle, back.SpellsButton), Box(circle, front.Plate), Box(circle, back));
            Assert.True(spells.Top >= plate.Bottom - 0.5, $"the Spells button ({spells.Top:0.0}) stays under the front plate ({plate.Bottom:0.0})");
            Assert.True(spells.Bottom <= b.Bottom + 0.5 && spells.Right <= b.Right + 0.5, "and inside the plate behind");

            // The wizard in front is drawn whole.
            Assert.True(front.Plate.NameDrawn);
            Assert.Equal(circle.ChromeOf(Wizard)!.Pips.Count, front.Plate.PipsDrawn);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_swap_button_is_a_disc_on_the_lower_left_corner_of_the_plate_in_front(bool swapped)
    {
        // RUN control: put the swap button back where it was (SetLeft(swap, x + plateW * 0.15)): it is no longer at the left corner and this fails.
        Sta.Run(() =>
        {
            var circle = Shown(ShotStates.Pets4v4(), 4, 1280, 720);
            if (swapped) { circle.SwapOf(Wizard)!.Tap(); Sta.Layout(circle, 1280, 720); }
            var front = circle.PlateOf(swapped ? Pet : Wizard)!;
            Assert.Equal(PlateRole.Front, front.Role);
            var (arrow, plate) = (Box(circle, circle.SwapOf(Wizard)!), Box(circle, front.Plate));
            double k = plate.Height / 74;
            Assert.InRange(arrow.Width, 20 * k, 34 * k);
            Assert.Equal(arrow.Width, arrow.Height, 3);
            Assert.InRange(arrow.Left - plate.Left, -2, 6 * k);                                  // at the left edge
            Assert.InRange(arrow.Top + arrow.Height / 2 - plate.Bottom, -4 * k, 24 * k);           // at the bottom, over the band
        });
    }

    [Fact]
    public void Swapped_the_minion_is_in_front_with_its_pips_and_the_wizards_band_shows_its_health_and_pips()
    {
        // RUN control: in the Swapped handler of CircleView do not change _swapped: nothing changes and this fails.
        Sta.Run(() =>
        {
            var circle = Shown(ShotStates.Pets4v4(), 4, 1280, 720);
            circle.SwapOf(Wizard)!.Tap();
            Sta.Layout(circle, 1280, 720);
            var (pet, wizard) = (circle.PlateOf(Pet)!, circle.PlateOf(Wizard)!);

            Assert.True(circle.IsSwapped(Wizard));
            Assert.Equal(PlateRole.Front, pet.Role);
            Assert.Equal(PlateRole.Back, wizard.Role);
            Assert.True(circle.Children.IndexOf(wizard) < circle.Children.IndexOf(pet));
            Assert.True(pet.Plate.NameDrawn);
            Assert.Equal(4, pet.Plate.PipsDrawn);                              // the minion's pips show only now, in front
            Assert.True(pet.SpellsShown, "the minion in front keeps its Spells button, at the end of the band");
            Assert.True(Box(circle, pet.SpellsButton).Top >= Box(circle, pet.Plate).Bottom - 0.5);

            Assert.True(wizard.Plate.Sliver);
            Assert.False(wizard.Plate.NameDrawn);
            Assert.True(circle.ChromeOf(Wizard)!.Pips.Count > 0);
            Assert.Equal(circle.ChromeOf(Wizard)!.Pips.Count, wizard.Plate.PipsDrawn);   // the wizard's band: health and pips
            Assert.False(wizard.Plate.NoteDrawn);

            // It stays swapped when the duel is shown again (a new round), and a second click puts it back.
            var shot = ShotStates.Pets4v4();
            circle.Show(shot.View, 4, Array.Empty<Seat>(), shot.View.Player.Seat);
            Assert.True(circle.IsSwapped(Wizard));
            circle.SwapOf(Wizard)!.Tap();
            Assert.False(circle.IsSwapped(Wizard));
            Assert.Equal(PlateRole.Back, circle.PlateOf(Pet)!.Role);
            Assert.Equal(0, circle.PlateOf(Pet)!.Plate.PipsDrawn);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_click_on_the_band_goes_to_the_plate_behind_and_a_click_on_the_front_plate_to_its_own_seat(bool newLook)
    {
        // RUN control: in WizardBadge.SetRole give the front plate a Transparent background too: it catches the click on the band and this fails.
        bool was = ArcanaDuel.Art.NewLook.On;
        ArcanaDuel.Art.NewLook.On = newLook;
        try
        {
            Sta.Run(() =>
            {
                var circle = Shown(ShotStates.Pets4v4(), 4, 1280, 720);
                var (front, back) = (circle.PlateOf(Wizard)!, circle.PlateOf(Pet)!);
                var (plate, b) = (Box(circle, front.Plate), Box(circle, back));
                WizardBadge? At(Point p) => (VisualTreeHelper.HitTest(circle, p)?.VisualHit as DependencyObject) is { } hit ? Up(hit) : null;
                static WizardBadge? Up(DependencyObject d)
                {
                    for (var at = d; at is not null; at = VisualTreeHelper.GetParent(at)) if (at is WizardBadge badge) return badge;
                    return null;
                }
                var band = new Point(b.Left + b.Width * 0.45, (plate.Bottom + b.Bottom) / 2);
                Assert.Same(back, At(band));
                Assert.Same(front, At(new Point(plate.Left + plate.Width * 0.6, plate.Top + plate.Height * 0.4)));
            });
        }
        finally { ArcanaDuel.Art.NewLook.On = was; }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void At_1280x720_no_plate_covers_another_plate_or_a_figure(int side)
    {
        // RUN control: in CircleView.MeasureSlot return the front plate's height without its band (subtract NamePlate.Band * size): in the 8 against 8 rows
        // the band reaches into the ring and covers figures, and the 8 case fails (the 4 against 4 columns still have room between their slots).
        Sta.Run(() =>
        {
            var (_, circle) = OnScreen(side == 4 ? ShotStates.Pets4v4() : ShotStates.Pets8v8(), 1280, 720);
            var slots = new List<(string Who, Rect Box)>();
            foreach (var chrome in circle.Chromes)
            {
                var badge = circle.PlateOf(chrome.Seat)!;
                if (badge.Role == PlateRole.Back) continue;                         // it lies inside its partner's slot
                var box = Box(circle, badge);
                if (badge.Role == PlateRole.Front)
                {
                    box.Union(Box(circle, circle.PlateOf(new Seat(chrome.Seat.Team, -1 - chrome.Seat.Position))!));     // its partner, behind
                }
                slots.Add((chrome.Name, box));
            }
            for (int i = 0; i < slots.Count; i++)
                for (int j = i + 1; j < slots.Count; j++)
                    Assert.False(slots[i].Box.IntersectsWith(Shrunk(slots[j].Box, 0.5)), $"{slots[i].Who} and {slots[j].Who} overlap");
            foreach (var chrome in circle.Chromes)
            {
                var fig = Box(circle, circle.FigureOf(chrome.Seat));
                var body = new Rect(fig.X + fig.Width * 0.2, fig.Y, fig.Width * 0.6, fig.Height);   // the figure's box is wider than the one in it
                foreach (var (who, box) in slots) Assert.False(body.IntersectsWith(Shrunk(box, 0.5)), $"the plates of {who} cover {chrome.Name}");
            }
        });
    }

    private static Rect Shrunk(Rect r, double by) => new(r.X + by, r.Y + by, Math.Max(0, r.Width - 2 * by), Math.Max(0, r.Height - 2 * by));

    [Fact]
    public void In_8_against_8_at_1280x720_the_ring_flattens_before_the_figures_shrink()
    {
        // Measured 2026-12-07: the ring there is about 353 high. Without pets the figures keep their full 96 (the ring 112 high); with pets the rows are a band
        // taller and the figures 82 (the ring 84 high). RUN control: in CircleView.Reposition shrink the figures before flattening the ring (the old order):
        // with pets the figures come out 57 and this fails.
        Sta.Run(() =>
        {
            var (_, plain) = OnScreen(ShotStates.Big8v8(), 1280, 720);
            Assert.Equal(96, plain.FigureFloor);
            Assert.True(plain.RingBox.Height >= (ArcanaDuel.Art.NewLook.On ? 84 : 100), $"the ring is {plain.RingBox.Height:0} high");
            var (_, pets) = OnScreen(ShotStates.Pets8v8(), 1280, 720);
            Assert.True(pets.FigureFloor >= 80, $"the figures are {pets.FigureFloor:0} high");
            Assert.True(pets.RingBox.Height >= 84, $"the ring is {pets.RingBox.Height:0} high");
        });
    }

    [Fact]
    public void In_8_against_8_a_pair_takes_one_place_in_the_row_so_the_plates_are_wider()
    {
        // RUN control: count the pets as slots of their own in PlaceRow (`SlotsOf` returning a slot per seat): the plates are narrower and this fails.
        Sta.Run(() =>
        {
            var circle = Shown(ShotStates.Pets8v8(), 8, 1280, 720);
            double width = circle.PlateOf(new Seat(0, 1))!.ActualWidth;
            Assert.True(width >= 145, $"a plate is {width:0} wide; 8 slots at 1280 give about 150, 10 slots about 120");
        });
    }

    [Fact]
    public void No_effect_chips_hang_under_a_plate_and_the_hover_still_lists_them()
    {
        // RUN control: put the chips back in WizardBadge.SetSize: the effects panel shows and this fails.
        Sta.Run(() =>
        {
            var shot = ShotStates.Pets8v8();
            var circle = Shown(shot, 8, 1280, 720);
            var withEffects = shot.View.Wizards.First(w => w.Effects.Count > 0);
            var plate = circle.PlateOf(withEffects.Seat)!;
            var chips = Sta.Descendants(plate).OfType<WrapPanel>().Single();
            Assert.Equal(Visibility.Collapsed, chips.Visibility);
            Assert.Empty(chips.Children);
            var tip = Assert.IsType<ToolTip>(plate.ToolTip);
            Assert.DoesNotContain(Sta.Words((DependencyObject)tip.Content), t => t == "Nothing on them.");
        });
    }
}
