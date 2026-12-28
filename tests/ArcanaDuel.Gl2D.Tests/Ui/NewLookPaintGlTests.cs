using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>What the paint of the new look has to say: the twins of the tests that are pinned to the paint of the old one (<see cref="Seen.OldLook"/>).</summary>
public class NewLookPaintGlTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly IDisposable _look = Seen.NewOne();
    public NewLookPaintGlTests(ITestOutputHelper output) => _output = output;
    public void Dispose() => _look.Dispose();

    // ---- the pictures

    private sealed record Shot(byte[] Px, int W, int H)
    {
        public (int R, int G, int B) At(int x, int y) => (Px[(y * W + x) * 4], Px[(y * W + x) * 4 + 1], Px[(y * W + x) * 4 + 2]);

        private IEnumerable<(int X, int Y)> In(Rect? part)
        {
            var r = part ?? new Rect(0, 0, W, H);
            for (int y = Math.Max(0, (int)r.Top); y < Math.Min(H, r.Bottom); y++)
                for (int x = Math.Max(0, (int)r.Left); x < Math.Min(W, r.Right); x++) yield return (x, y);
        }

        public int Count(Func<int, int, int, bool> test, Rect? part = null) => In(part).Count(p => { var (r, g, b) = At(p.X, p.Y); return test(r, g, b); });
        public int Unlike(Shot other, Rect? part = null) => In(part).Count(p => { var (a, b) = (At(p.X, p.Y), other.At(p.X, p.Y)); return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 30; });
        public double Light(Rect? part = null) => In(part).Average(p => { var (r, g, b) = At(p.X, p.Y); return .3 * r + .59 * g + .11 * b; });
        /// <summary>How far the colours are from grey.</summary>
        public double Colour(Rect? part = null) => In(part).Average(p => { var (r, g, b) = At(p.X, p.Y); return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)); });
        /// <summary>The highest row that is not as in another picture.</summary>
        public int Top(Shot other) => In(null).Where(p => At(p.X, p.Y) != other.At(p.X, p.Y)).Min(p => p.Y);
    }

    private static Shot Draw(Element? e, int w, int h, double x = 0, double y = 0)
    {
        var root = new Canvas { Width = w, Height = h };
        if (e is not null)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            root.Children.Add(e);
        }
        return new Shot(ChromeSheet.Render(root, w, h), w, h);
    }

    private static bool Gold(int r, int g, int b) => r > 215 && g is > 130 and < 235 && b < 110;
    private static bool Red(int r, int g, int b) => r > 150 && r - g > 80 && r - b > 60;

    // ---- the boards

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_board_says_with_its_paint_what_it_can_do(bool ofADuel)
    {
        Shot Board(ActionButton.ButtonPreview preview = default, string? why = null, bool? picked = null)
        {
            ActionButton b = ofADuel ? new CombatButton("Pass") { Width = CombatButton.BoardWidth, Height = CombatButton.BoardHeight } : new ActionButton("Pass") { Width = 150, Height = 44, Margin = default };
            b.Preview = preview;
            if (picked is { } p) b.Picked = p;
            b.SetReason(why);
            return Draw(b, 190, 66, 6, 6);
        }
        var (rest, off, over, down) = (Board(), Board(why: "You have already chosen."), Board(ActionButton.ButtonPreview.Hover), Board(ActionButton.ButtonPreview.Pressed));
        var felt = Draw(null, 190, 66);
        Assert.Equal(0, rest.Unlike(Board()));                                      // CONTROL: the same board twice is the same
        Assert.True(rest.Unlike(felt) > 3000, "a board is there");
        _output.WriteLine($"colour {rest.Colour():0} off {off.Colour():0}; light {rest.Light():0} over {over.Light():0}; top {rest.Top(felt)} down {down.Top(felt)}; gold {rest.Count(Gold)} off {off.Count(Gold)}");
        Assert.True(off.Colour() < rest.Colour() * .75, "one that is off is greyer");
        Assert.True(rest.Count(Gold) > 150 && off.Count(Gold) < rest.Count(Gold) / 4, "and its letters are not gold");
        Assert.True(over.Unlike(rest) > 300 && over.Light() > rest.Light(), "under the mouse it is brighter");
        Assert.True(down.Unlike(rest) > 300, "a pressed one moves");
        if (ofADuel) return;
        var (picked, dim) = (Board(picked: true), Board(picked: false));
        Assert.True(picked.Unlike(dim) > 1000, "the picked one of a row stands out");
    }

    // ---- the plates

    private static WizardView Wizard(int team, int health = 2019, int pips = 0, int power = 0) => ChromeSheet.Wizard(team, 0, "Bryn", "ice", health, 2019, pips, power, false);

    [Fact]
    public void A_plate_shows_its_name_its_pips_its_note_and_whose_turn_it_is()
    {
        Shot Plate(Element plate) => Draw(plate, 310, 110, 4, 14);
        var plain = Plate(ChromeSheet.Plate(Wizard(1)));
        Assert.Equal(0, plain.Unlike(Plate(ChromeSheet.Plate(Wizard(1)))));
        var changed = new Dictionary<string, Shot>
        {
            ["no name"] = Plate(ChromeSheet.Plate(Wizard(1), name: "")), ["turn"] = Plate(ChromeSheet.Plate(Wizard(1), acting: true)), ["may be picked"] = Plate(ChromeSheet.Plate(Wizard(1), targetable: true)),
            ["picked"] = Plate(ChromeSheet.Plate(Wizard(1), picked: true)), ["pips"] = Plate(ChromeSheet.Plate(Wizard(1, pips: 3, power: 1))), ["note"] = Plate(ChromeSheet.Plate(Wizard(1), note: "2 spells left")),
            ["hurt"] = Plate(ChromeSheet.Plate(Wizard(1, health: 400))),
        };
        foreach (var (what, shot) in changed) _output.WriteLine($"{what}: {shot.Unlike(plain)}");
        Assert.All(changed, c => Assert.True(c.Value.Unlike(plain) > 100, $"{c.Key} can not be seen"));
        foreach (var (a, b) in new[] { ("turn", "may be picked"), ("turn", "picked"), ("may be picked", "picked") }) Assert.True(changed[a].Unlike(changed[b]) > 100, $"{a} looks like {b}");
    }

    /// <summary>The wizard's plate behind that of its pet: health, mana, pips, none on top of the next.</summary>
    [Fact]
    public void The_band_of_a_wizard_behind_its_pet_has_room_for_all_its_words()
    {
        foreach (var (shot, side) in new[] { (ShotStates.Pets4v4(), 4), (ShotStates.Pets8v8(), 8) })
        {
            var circle = new CircleView();
            var host = new UiHost(UiFonts.Lato()) { Root = circle };
            void Lay() => Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });
            Lay();
            circle.Show(shot.View, side, Array.Empty<Seat>(), shot.View.Player.Seat);
            Lay();
            circle.SwapOf(new Seat(0, 0))!.Tap();
            Lay();
            var plate = (NamePlate)circle.PlateOf(new Seat(0, 0))!.Plate;
            Assert.True(plate.Sliver);
            Assert.Equal("120/120", plate.ManaText);
            Assert.Equal("", ((NamePlate)circle.PlateOf(new Seat(0, -1))!.Plate).ManaText);
        }
    }

    // ---- the health ball and the clock

    [Fact]
    public void The_ball_is_as_full_as_the_wizard_is_well()
    {
        Shot Ball(int health)
        {
            var ball = ChromeSheet.Ball(ChromeSheet.Wizard(0, 0, "Aric", "fire", health, 1493, 0, 0, true));
            (ball.Width, ball.Height) = (400, 408);
            return Draw(ball, 400, 408);
        }
        var shots = new[] { 1493, 1000, 700, 300, 0 }.Select(Ball).ToArray();
        int[] red = shots.Select(s => s.Count(Red, new Rect(306, 110, 22, 200))).ToArray();        // beside the number, which covers more of the glass the longer it is
        _output.WriteLine(string.Join(" ", red));
        for (int i = 1; i < 3; i++) Assert.True(red[i] < red[i - 1] - 30, $"step {i}: {string.Join(" ", red)}");
        int Low(Shot s) => s.Count(Red, new Rect(150, 300, 100, 40));
        Assert.True(red[0] > 1500 && Low(shots[3]) > 1000 && Low(shots[4]) < 50, $"{string.Join(" ", red)}; low {Low(shots[3])} {Low(shots[4])}");
        Assert.True(shots[0].Count(Gold, new Rect(100, 150, 200, 130)) > 150, "the number stands on the glass");
    }

    [Fact]
    public void The_clock_runs_out_and_turns_red_for_the_last_ten_seconds()
    {
        Shot Clock(int left, int of)
        {
            var c = new TurnClock { Stacked = true };
            c.Show("", left, of);
            return Draw(c, 100, 100);
        }
        var (calm, rush) = (Clock(23, 30), Clock(7, 30));
        _output.WriteLine($"red: calm {calm.Count(Red)}, rush {rush.Count(Red)}; 60 against 20 of 100: {Clock(60, 100).Unlike(Clock(20, 100))}");
        Assert.True(rush.Count(Red) > calm.Count(Red) + 80);
        Assert.True(Clock(60, 100).Unlike(Clock(20, 100)) > 100, "less time is less of the ring");
        Assert.Equal(0, calm.Unlike(Clock(23, 30)));
        var words = new TurnClock { Width = 700, Height = 70 };
        words.Show("Your turn", 23, 30);
        Assert.True(Draw(words, 700, 70).Count(Gold) > 300, "gold words");
    }

    // ---- the ring and the signs

    private static Shot Signs(WizardSigns signs)
    {
        var root = new Canvas { Width = 420, Height = 600 };
        foreach (Element layer in new Element[] { signs.Back, signs.Front })
        {
            (layer.Width, layer.Height) = (156, 250);
            Canvas.SetLeft(layer, 130);
            Canvas.SetTop(layer, 190);
            root.Children.Add(layer);
        }
        return new Shot(SignSheet.Render(root, 420, 600), 420, 600);
    }

    [Fact]
    public void Stars_go_round_a_stunned_wizard_and_a_used_sign_bursts_and_is_gone()
    {
        var nothing = Signs(new WizardSigns());
        var signs = new WizardSigns();
        signs.Set(new ArenaLook(Array.Empty<ArenaSign>(), true, false, false, false), true);
        signs.Tick(120);
        Assert.True(Signs(signs).Unlike(nothing) > 100, "the stars");

        var used = new WizardSigns();
        used.Set(new ArenaLook(new[] { ArenaSigns.Of(new CombatantEffect(CombatantEffectKind.Shield, .25, new[] { "ice" }, 10, 3))! }, false, false, false, false), atOnce: true);
        used.Tick(150);
        Assert.True(Signs(used).Unlike(nothing) > 1000, "a sign");
        used.Set(ArenaLook.Nothing, atOnce: false);
        used.Tick(100);
        Assert.False(used.IsEmpty);
        Assert.True(Signs(used).Unlike(nothing) > 20, "it bursts");
        for (int i = 0; i < 6; i++) used.Tick(150);
        Assert.True(used.IsEmpty);
        Assert.Equal(0, Signs(used).Unlike(nothing));
    }

    [Fact]
    public void The_ring_lies_in_the_middle_and_leaves_the_corners_free()
    {
        var ring = new RingLayer { Width = 640, Height = 360 };
        var root = new Canvas { Width = 640, Height = 360 };
        var empty = new Shot(SignSheet.Render(new Canvas { Width = 640, Height = 360 }, 640, 360), 640, 360);
        root.Children.Add(ring);
        var shot = new Shot(SignSheet.Render(root, 640, 360), 640, 360);
        Assert.True(shot.Unlike(empty, new Rect(200, 100, 240, 160)) > 240 * 160 / 2, "the ring is there");
        Assert.All(new[] { (0, 0), (620, 0), (0, 340), (620, 340) }, c => Assert.Equal(0, shot.Unlike(empty, new Rect(c.Item1, c.Item2, 20, 20))));
    }

    [Fact]
    public void The_place_of_a_wizard_has_the_colour_of_its_school_and_shows_when_it_acts_or_can_be_picked()
    {
        Shot Disc(string school, bool acting = false, bool targetable = false, bool picked = false)
        {
            var disc = new SigilDisc { Width = 240, Height = 120 };
            disc.Set(Palette.SchoolColour(school), 0, 0, Array.Empty<PipMark>(), acting, targetable, false, picked);
            var root = new Canvas { Width = 240, Height = 120 };
            root.Children.Add(disc);
            return new Shot(SignSheet.Render(root, 240, 120), 240, 120);
        }
        var quiet = Disc("fire");
        var others = new Dictionary<string, Shot> { ["ice"] = Disc("ice"), ["acting"] = Disc("fire", acting: true), ["may be picked"] = Disc("fire", targetable: true), ["picked"] = Disc("fire", picked: true) };
        foreach (var (what, shot) in others) _output.WriteLine($"{what}: {shot.Unlike(quiet)}");
        Assert.Equal(0, quiet.Unlike(Disc("fire")));
        Assert.All(others, o => Assert.True(o.Value.Unlike(quiet) > 100, $"{o.Key} can not be seen"));
        Assert.True(others["picked"].Unlike(others["may be picked"]) > 100);
    }

    // ---- the wizards

    [Fact]
    public void A_wizard_looks_the_way_it_faces_and_wears_the_colour_of_its_school()
    {
        Shot Figure(string school, Facing facing)
        {
            var figure = new WizardFigure { Width = 200, Height = 320 };
            figure.Set(school, Palette.SchoolColour(school), facing, Pose.Stand, null, false);
            var root = new Canvas { Width = 200, Height = 320 };
            root.Children.Add(figure);
            return new Shot(FigureSheet.Render(root, 200, 320), 200, 320);
        }
        var (away, toward) = (Figure("fire", Facing.Away), Figure("fire", Facing.Toward));
        var turned = new Shot(new byte[away.Px.Length], 200, 320);
        for (int y = 0; y < 320; y++) for (int x = 0; x < 200; x++) Array.Copy(toward.Px, (y * 200 + 199 - x) * 4, turned.Px, (y * 200 + x) * 4, 4);
        _output.WriteLine($"as it is {away.Unlike(toward)}, turned round {away.Unlike(turned)}");
        Assert.True(away.Unlike(toward) > 4 * away.Unlike(turned), "one is the other in a mirror");

        var schools = Palette.SchoolOrder.Select(s => Figure(s, Facing.Away)).ToArray();
        for (int i = 0; i < schools.Length; i++) for (int j = i + 1; j < schools.Length; j++) Assert.True(schools[i].Unlike(schools[j]) > 3000, $"{Palette.SchoolOrder[i]} looks like {Palette.SchoolOrder[j]}");
        static bool Blue(int r, int g, int b) => b > 110 && b - r > 40;
        Assert.True(Figure("fire", Facing.Away).Count(Red) > 5 * Figure("ice", Facing.Away).Count(Red) && Figure("ice", Facing.Away).Count(Blue) > 5 * Figure("fire", Facing.Away).Count(Blue), "fire is red and ice is blue");
    }

    // ---- the cards

    [Fact]
    public void A_card_shows_its_level_and_where_it_may_not_be_used()
    {
        var spell = SampleContent.StarterPack.Spells.Single(s => s.Id == "fire.cinder-strike");
        Shot Card(Spell s)
        {
            var card = new CardControl();
            card.Update(DisplayModels.Face(new CardView(1, s, false, true), 50), selected: false);
            return Draw(card, 200, 290, 10, 10);
        }
        var bar = new Rect(0, 230, 200, 60);
        var (all, noPvP, noPvE, noLevel) = (Card(spell), Card(spell with { AllowedInPvP = false }), Card(spell with { AllowedInPvE = false }), Card(spell with { Level = null }));
        Assert.Equal(0, all.Unlike(Card(spell)));
        _output.WriteLine($"no PvP {noPvP.Unlike(all, bar)}, no PvE {noPvE.Unlike(all, bar)}, no level {noLevel.Unlike(all, bar)}");
        Assert.True(noPvP.Unlike(all, bar) > 60 && noPvE.Unlike(all, bar) > 60 && noPvP.Unlike(noPvE, bar) > 60, "each mark goes dim by itself");
        Assert.True(noPvP.Colour(bar) < all.Colour(bar) && noPvE.Colour(bar) < all.Colour(bar));
        Assert.True(noLevel.Unlike(all, bar) > 20 && noLevel.Count(Gold, bar) < all.Count(Gold, bar), "no level, no number");
    }

    /// <summary>The twins of the frame, the price, the treasure card and the item card of the old look, and of its empty place.</summary>
    [Fact]
    public void A_card_wears_its_school_goes_pale_when_it_costs_too_much_and_a_treasure_and_an_item_card_are_told_apart()
    {
        var spells = SampleContent.StarterPack.Spells;
        Shot Card(Spell s, bool pay = true, bool treasure = false, bool item = false, bool picked = false)
        {
            var card = new CardControl();
            card.Update(DisplayModels.Face(new CardView(1, s, treasure, pay) { IsItem = item }, 50), selected: picked);
            return Draw(card, 200, 290, 10, 10);
        }
        var (fire, ice) = (spells.First(s => s.SchoolId == "fire"), spells.First(s => s.SchoolId == "ice"));
        static bool Blue(int r, int g, int b) => b > 110 && b - r > 40;
        var (plain, cold) = (Card(fire), Card(ice));
        _output.WriteLine($"red {plain.Count(Red)} {cold.Count(Red)}, blue {plain.Count(Blue)} {cold.Count(Blue)}, colour {plain.Colour():0} pale {Card(fire, pay: false).Colour():0}");
        Assert.True(plain.Count(Red) > 2 * cold.Count(Red) && cold.Count(Blue) > 2 * plain.Count(Blue), "each has the colour of its school");
        Assert.True(Card(fire, pay: false).Colour() < plain.Colour() * .8, "one that costs too much has less colour");
        var changed = new[] { Card(fire, treasure: true), Card(fire, item: true), Card(fire, picked: true) };
        foreach (var shot in changed) _output.WriteLine($"changed {shot.Unlike(plain)}");
        Assert.All(changed, c => Assert.True(c.Unlike(plain) > 1000));
        Assert.True(changed[0].Unlike(changed[1]) > 1000);
        Assert.True(Draw(CardControl.EmptySlot(), 200, 290, 10, 10).Unlike(Draw(null, 200, 290)) > 300, "an empty place can be seen");
    }

    // ---- the first pages

    [Fact]
    public void The_title_has_its_big_letters_and_the_coming_soon_page_a_sheet_and_a_way_back()
    {
        var title = new TitleScreen("1.2.3");
        var host = new UiHost(UiFonts.Lato()) { Root = title };
        Shot Seen_(UiHost h) => new(Draw2DSurface.RenderRgba(1280, 720, c => { h.Layout(1280, 720); h.Render(c); }), 1280, 720);
        int gold = Seen_(host).Count(Gold);
        _output.WriteLine($"gold of the title {gold}");
        Assert.True(gold > 6000, $"{gold}");
        Assert.Equal(new[] { "Play with others", "Schools", "Change player", "Quit" }, title.Others.Select(b => b.Text));

        var page = new ComingSoon("All cards");
        host = new UiHost(UiFonts.Lato()) { Root = page };
        var shot = Seen_(host);
        Assert.Equal("All cards", page.Title);
        var at = HoverTip.OnScreen(page.Board);
        Assert.True(shot.Light(new Rect(at.X + 20, at.Y + 20, at.Width - 40, 20)) > 180, "a bright sheet");
        bool back = false;
        page.Closed += () => back = true;
        page.BackButton.Tap();
        Assert.True(back);
    }
}
