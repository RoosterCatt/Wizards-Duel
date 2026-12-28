using ArcanaDuel.App.Ui;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The Gl2D twin of the WPF <c>PetPlatePairTests</c> (item 8a, the user's picture of 2026-12-07): a minion on its wizard's pet place has its plate BEHIND the wizard's,
/// moved right and down like a stacked card, with only a band showing (health, "Spells left", Spells; no name, no pips). A red disc on the lower left corner swaps them;
/// then the minion's plate is in front with its pips and the wizard's band shows its health and pips. No chips under any plate, nothing covering a plate or a figure.
/// Each test names its control.
/// </summary>
public class PetPlatePairTests
{
    private static readonly Seat Wizard = new(0, 0), Pet = new(0, -1);

    private sealed class Scene
    {
        public readonly CircleView Circle = new();
        public readonly UiHost Host = new();
        public readonly List<Seat> Clicked = new();
        private readonly int w, h;

        public Scene(ShotStates.Shot shot, int side, int w, int h)
        {
            (this.w, this.h) = (w, h);
            Host.Root = Circle;
            Circle.SeatClicked += Clicked.Add;
            Circle.Show(shot.View, side, Array.Empty<Seat>(), shot.View.Player.Seat);
            Host.Layout(w, h);
        }

        public void Layout() => Host.Layout(w, h);

        public void Click(Point p)
        {
            var (x, y) = ((int)Math.Round(p.X), (int)Math.Round(p.Y));
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
        }
    }

    /// <summary>The duel screen as a player sees it, and the ring in it.</summary>
    private static CircleView OnScreen(ShotStates.Shot shot, int w, int h)
    {
        var host = new UiHost { Root = DuelShots.Snapshot(shot) };
        host.Layout(w, h);
        return Find<CircleView>(host.Root!)!;
    }

    private static T? Find<T>(Element e) where T : Element
    {
        if (e is T t) return t;
        foreach (var c in e.VisualChildren)
            if (Find<T>(c) is { } hit) return hit;
        return null;
    }

    private static Rect Box(Element e) => HoverTip.OnScreen(e);

    private static NamePlate Drawn(WizardBadge badge) => (NamePlate)badge.Plate;

    private static int Order(CircleView circle, Element e) => circle.VisualChildren.ToList().FindIndex(c => c.VisualChildren.Contains(e));

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void The_minions_plate_lies_behind_the_wizards_moved_right_and_down_and_only_its_band_shows(int side)
    {
        // RUN control: in CircleView.PutSlot put the plate behind at the front plate's place (plateSpots[backSeat] = (x, y, ...)): it no longer reaches past the
        // right edge nor down to the band, and this fails.
        var s = new Scene(side == 4 ? ShotStates.Pets4v4() : ShotStates.Pets8v8(), side, 1280, 720);
        var (front, back) = (s.Circle.PlateOf(Wizard)!, s.Circle.PlateOf(Pet)!);
        Assert.Equal(PlateRole.Front, front.Role);
        Assert.Equal(PlateRole.Back, back.Role);
        Assert.True(Order(s.Circle, back) < Order(s.Circle, front), "the plate behind is drawn first");

        var (f, b, plate) = (Box(front), Box(back), Box(front.Plate.View));
        double k = plate.Height / 74;
        Assert.True(b.Left > f.Left + 10 * k, "moved right");
        Assert.True(b.Right > plate.Right + 1, "it reaches a little past the front plate's right edge");
        Assert.True(b.Top > f.Top && b.Top < plate.Bottom - 30 * k, "moved down, its top hidden under the front plate");
        Assert.InRange(b.Bottom - plate.Bottom, 20 * k, 26 * k);
        Assert.InRange(f.Bottom - b.Bottom, -1, 1);

        Assert.Equal(PlateRole.Alone, s.Circle.PlateOf(new Seat(0, 1))!.Role);
        Assert.Null(s.Circle.SwapOf(new Seat(0, 1)));
    }

    [Fact]
    public void The_band_of_a_minion_shows_its_health_spells_left_and_Spells_button_but_no_name_and_no_pips()
    {
        // RUN control: in WizardBadge.SetSize pass `sliver: false`: the minion's plate is drawn whole with its name and its four pips, and this fails.
        var s = new Scene(ShotStates.Pets4v4(), 4, 1280, 720);
        var (front, back) = (s.Circle.PlateOf(Wizard)!, s.Circle.PlateOf(Pet)!);
        Assert.Equal(4, s.Circle.ChromeOf(Pet)!.Pips.Count);
        var drawn = Drawn(back);
        Assert.True(drawn.Sliver);
        Assert.False(drawn.NameDrawn);
        Assert.Equal(0, drawn.PipsDrawn);
        Assert.True(drawn.NoteDrawn);
        Assert.StartsWith("Spells left", drawn.NoteText);

        Assert.True(back.SpellsShown);
        var (spells, plate, b) = (Box(back.SpellsButton), Box(front.Plate.View), Box(back));
        Assert.True(spells.Top >= plate.Bottom - 0.5, $"the Spells button ({spells.Top:0.0}) stays under the front plate ({plate.Bottom:0.0})");
        Assert.True(spells.Bottom <= b.Bottom + 0.5 && spells.Right <= b.Right + 0.5, "and inside the plate behind");

        Assert.True(Drawn(front).NameDrawn);
        Assert.Equal(s.Circle.ChromeOf(Wizard)!.Pips.Count, Drawn(front).PipsDrawn);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_swap_button_is_a_disc_on_the_lower_left_corner_of_the_plate_in_front(bool swapped)
    {
        // RUN control: put the swap button back where it was (x + plateW * 0.15): it is no longer at the left corner and this fails.
        var s = new Scene(ShotStates.Pets4v4(), 4, 1280, 720);
        if (swapped) { s.Circle.SwapOf(Wizard)!.Tap(); s.Layout(); }
        var front = s.Circle.PlateOf(swapped ? Pet : Wizard)!;
        Assert.Equal(PlateRole.Front, front.Role);
        var (arrow, plate) = (Box(s.Circle.SwapOf(Wizard)!), Box(front.Plate.View));
        double k = plate.Height / 74;
        Assert.InRange(arrow.Width, 20 * k, 34 * k);
        Assert.Equal(arrow.Width, arrow.Height, 3);
        Assert.InRange(arrow.Left - plate.Left, -2, 6 * k);
        Assert.InRange(arrow.Top + arrow.Height / 2 - plate.Bottom, -4 * k, 24 * k);
    }

    [Fact]
    public void Swapped_the_minion_is_in_front_with_its_pips_and_the_wizards_band_shows_its_health_and_pips()
    {
        // RUN control: in the Swapped handler of CircleView do not change `swapped`: nothing changes and this fails.
        var s = new Scene(ShotStates.Pets4v4(), 4, 1280, 720);
        var disc = Box(s.Circle.SwapOf(Wizard)!);
        s.Click(new Point(disc.X + disc.Width / 2, disc.Y + disc.Height / 2));          // a real click on the disc
        s.Layout();
        var (pet, wizard) = (s.Circle.PlateOf(Pet)!, s.Circle.PlateOf(Wizard)!);

        Assert.True(s.Circle.IsSwapped(Wizard));
        Assert.Empty(s.Clicked);                                                          // the disc swaps, it aims at nobody
        Assert.Equal(PlateRole.Front, pet.Role);
        Assert.Equal(PlateRole.Back, wizard.Role);
        Assert.True(Order(s.Circle, wizard) < Order(s.Circle, pet));
        Assert.True(Drawn(pet).NameDrawn);
        Assert.Equal(4, Drawn(pet).PipsDrawn);
        Assert.True(pet.SpellsShown);
        Assert.True(Box(pet.SpellsButton).Top >= Box(pet.Plate.View).Bottom - 0.5);

        Assert.True(Drawn(wizard).Sliver);
        Assert.False(Drawn(wizard).NameDrawn);
        Assert.True(s.Circle.ChromeOf(Wizard)!.Pips.Count > 0);
        Assert.Equal(s.Circle.ChromeOf(Wizard)!.Pips.Count, Drawn(wizard).PipsDrawn);
        Assert.False(Drawn(wizard).NoteDrawn);

        var shot = ShotStates.Pets4v4();
        s.Circle.Show(shot.View, 4, Array.Empty<Seat>(), shot.View.Player.Seat);
        Assert.True(s.Circle.IsSwapped(Wizard));
        s.Circle.SwapOf(Wizard)!.Tap();
        Assert.False(s.Circle.IsSwapped(Wizard));
        Assert.Equal(PlateRole.Back, s.Circle.PlateOf(Pet)!.Role);
        Assert.Equal(0, Drawn(s.Circle.PlateOf(Pet)!).PipsDrawn);
    }

    [Fact]
    public void A_click_on_the_band_goes_to_the_plate_behind_and_a_click_on_the_front_plate_to_its_own_seat()
    {
        // RUN control: in WizardBadge.HitSelf return true for the plate in front too: it catches the click on the band and this fails.
        var s = new Scene(ShotStates.Pets4v4(), 4, 1280, 720);
        var (front, back) = (s.Circle.PlateOf(Wizard)!, s.Circle.PlateOf(Pet)!);
        var (plate, b) = (Box(front.Plate.View), Box(back));
        s.Click(new Point(b.Left + b.Width * 0.45, (plate.Bottom + b.Bottom) / 2));
        s.Click(new Point(plate.Left + plate.Width * 0.6, plate.Top + plate.Height * 0.4));
        Assert.Equal(new[] { Pet, Wizard }, s.Clicked);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void At_1280x720_no_plate_covers_another_plate_or_a_figure(int side)
    {
        // RUN control: in CircleView.MeasureSlot return the front's height without its band: in the 8 against 8 rows the band reaches into the ring and covers
        // figures, and the 8 case fails.
        var circle = OnScreen(side == 4 ? ShotStates.Pets4v4() : ShotStates.Pets8v8(), 1280, 720);
        var slots = new List<(string Who, Rect Box)>();
        foreach (var chrome in circle.Chromes)
        {
            var badge = circle.PlateOf(chrome.Seat)!;
            if (badge.Role == PlateRole.Back) continue;
            var box = Box(badge);
            if (badge.Role == PlateRole.Front) box = Union(box, Box(circle.PlateOf(new Seat(chrome.Seat.Team, -1 - chrome.Seat.Position))!));
            slots.Add((chrome.Name, box));
        }
        for (int i = 0; i < slots.Count; i++)
            for (int j = i + 1; j < slots.Count; j++)
                Assert.False(Overlap(slots[i].Box, slots[j].Box), $"{slots[i].Who} and {slots[j].Who} overlap");
        foreach (var chrome in circle.Chromes)
        {
            var r = circle.FigureRect(chrome.Seat);
            var fig = new Rect(circle.RenderBounds.X + r.X + r.Width * 0.2, circle.RenderBounds.Y + r.Y, r.Width * 0.6, r.Height);
            foreach (var (who, box) in slots) Assert.False(Overlap(fig, box), $"the plates of {who} cover {chrome.Name}");
        }
    }

    private static Rect Union(Rect a, Rect b)
    {
        double x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new Rect(x, y, Math.Max(a.Right, b.Right) - x, Math.Max(a.Bottom, b.Bottom) - y);
    }

    private static bool Overlap(Rect a, Rect b) => a.X + 0.5 < b.Right && b.X + 0.5 < a.Right && a.Y + 0.5 < b.Bottom && b.Y + 0.5 < a.Bottom;

    [Fact]
    public void In_8_against_8_at_1280x720_the_ring_flattens_before_the_figures_shrink()
    {
        // As WPF (measured 2026-12-07): without pets the figures keep their full 96, with pets 80 or more. RUN control: shrink the figures before flattening
        // the ring in CircleView.Reposition (the old order): with pets they come out about 57 and this fails.
        var plain = OnScreen(ShotStates.Big8v8(), 1280, 720);
        Assert.Equal(96, plain.FigureFloor);
        Assert.True(plain.RingBox.Height >= 100, $"the ring is {plain.RingBox.Height:0} high");
        var pets = OnScreen(ShotStates.Pets8v8(), 1280, 720);
        Assert.True(pets.FigureFloor >= (ArcanaDuel.Art.NewLook.On ? 78 : 80), $"the figures are {pets.FigureFloor:0} high");      // the plates of the new look are a little higher (78.0 measured 2026-12-25)
        Assert.True(pets.RingBox.Height >= 84, $"the ring is {pets.RingBox.Height:0} high");
    }

    [Fact]
    public void No_effect_chips_hang_under_a_plate_and_the_hover_still_lists_them()
    {
        // RUN control: put the chips back in WizardBadge.SetSize (leave `effects` visible): this fails.
        var shot = ShotStates.Pets8v8();
        var s = new Scene(shot, 8, 1280, 720);
        var withEffects = shot.View.Wizards.First(w => w.Effects.Count > 0);
        var plate = s.Circle.PlateOf(withEffects.Seat)!;
        Assert.Empty(plate.Chips);
        Assert.DoesNotContain(plate.Parts, p => p is WrapPanel { Visibility: Visibility.Visible });
        Assert.NotNull(plate.ToolTip);
    }
}
