using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using Run = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The Gl2D twin of the WPF <c>BossNamePlateTests</c> (U13, 0.8.4.3): the plates of the Arc 1 floor boss and its elite show their WHOLE names, legibly. Before, a wizard's plate
/// showed the first word alone ("Grimble" and "The"), and a name shrunk to one line had no floor. Now a name whose first word is only an article or a title, or that has a
/// subtitle, is shown whole; one that does not fit a line at <see cref="PlateName.Floor"/> goes in up to three lines at <see cref="PlateName.Wrapped"/> and the plate grows by
/// <see cref="PlateName.Extra"/>. Each test names its control.
/// </summary>
public class BossNamePlateGlTests
{
    private const string Boss = "Grimble Drudge, Master of Slightly Dead Things", Elite = "The Late Missus Drudge";

    private static DuelView BossDuel()
    {
        var pack = SampleContent.StarterPack;
        var run = new Run(77, "fire", 1, 45, 0, 1300, 0, new Dictionary<string, int>(), null, Array.Empty<string>(), Array.Empty<string>(),
            MapMaker.Make(77, Arcs.For(1)), null, Array.Empty<int>(), Run.CurrentVersion);
        using var session = DuelSession.Start(pack, RunDuels.Duel(run, new MapNode(99, 2, 1, EventKind.Boss, 45, Array.Empty<int>()), pack));
        return session.View;
    }

    private static T? Find<T>(Element e) where T : Element
    {
        if (e is T t) return t;
        foreach (var c in e.VisualChildren)
            if (Find<T>(c) is { } hit) return hit;
        return null;
    }

    [Fact]
    public void The_two_names_are_the_ones_of_the_card_file_and_a_plate_shows_them_whole_while_a_plain_wizard_keeps_the_first_name()
    {
        var names = SampleContent.StarterPack.Characters.ToDictionary(c => c.Id, c => c.Build.Name);
        Assert.Equal(Boss, names["rogue.grimble-drudge"]);
        Assert.Equal(Elite, names["rogue.the-late-missus-drudge"]);
        Assert.Equal(Boss, PlateName.Shown(Boss, false));
        Assert.Equal(Elite, PlateName.Shown(Elite, false));
        // CONTROL: everybody else is as before: the first name alone, a minion's whole name.
        Assert.Equal("Barnaby", PlateName.Shown("Barnaby Toastwick", false));
        Assert.Equal("Rented", PlateName.Shown("Rented Spook", false));
        Assert.Equal("Sir Pounce", PlateName.Shown("Sir Pounce", true));
    }

    [Theory]
    [InlineData(150, 0.79)]
    [InlineData(190, 1.0)]
    [InlineData(230, 1.0)]
    [InlineData(175, 0.92)]
    public void The_full_names_fit_their_room_at_no_less_than_the_floor(double plateWidth, double size)
    {
        double room = PlateName.Room(plateWidth, size);
        foreach (var name in new[] { Boss, Elite })
        {
            var lines = PlateName.Lines(name, room);
            Assert.InRange(lines.Count, 1, PlateName.MostLines);
            double high = lines.Count > 1 ? PlateName.Wrapped : PlateName.OneLine;
            Assert.All(lines, l => Assert.True(PlateName.Width(l, high) <= room + 1e-9 || PlateName.Width(l, PlateName.Floor) <= room, $"'{l}' fits {room}"));
            Assert.Equal(name.Replace(" ", ""), string.Concat(lines).Replace(" ", ""));
            if (lines.Count == 1) Assert.True(PlateName.Width(name, PlateName.Floor) <= room);
        }
        Assert.Equal(3, PlateName.Lines(Boss, room).Count);
        Assert.True(PlateName.Extra(3) > PlateName.Extra(2) && PlateName.Extra(2) > PlateName.Extra(1) && PlateName.Extra(1) == 0);
        // CONTROL (today's code): one line shrunk evenly to the room has no floor, and the boss's name ends far below it (about 5.8 of 14.5 at the widest room, 4.3 at the narrowest).
        double today = PlateName.OneLine * room / PlateName.Width(Boss, PlateName.OneLine);
        Assert.True(today < PlateName.Floor - 4, $"one line would be {today:0.0} high");
    }

    [Fact]
    public void On_the_duel_screen_the_boss_and_its_elite_show_their_full_names_legibly_and_the_other_plate_is_as_before()
    {
        // RUN control: in WizardBadge.SetSize put back `w.Name.Split(' ')[0]` (the plates say "Grimble" and "The"), or in NamePlate.Set make the lines always one (the letters
        // shrink to about 5 high): this fails.
        var view = BossDuel();
        var (boss, elite, own) = (view.Wizards.Single(w => w.Name == Boss), view.Wizards.Single(w => w.Name == Elite), view.Player);
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (1024, 600) })
        {
            var screen = new DuelScreen();
            screen.ShowSnapshot(view, PlaySpeed.Normal, true, null, Array.Empty<Seat>(), null, null);
            var host = new UiHost { Root = screen };
            host.Layout(w, h);
            var circle = Find<CircleView>(screen)!;
            var badges = new[] { boss, elite, own }.Select(x => circle.PlateOf(x.Seat)!).ToArray();
            var (bp, ep, op) = ((NamePlate)badges[0].Plate, (NamePlate)badges[1].Plate, (NamePlate)badges[2].Plate);
            Assert.Equal((Boss, Elite), (bp.NameText, ep.NameText));
            Assert.All(new[] { bp, ep }, p => Assert.True(p.NameLetterHeight >= PlateName.Floor - 1e-9, $"{p.NameText} at {w}x{h}: {p.NameLetterHeight:0.0} high"));
            Assert.True(bp.NameLines.Count >= 2, $"{bp.NameLines.Count} lines at {w}x{h}");
            // The plate is as much taller as its lines need, and sits inside the screen without touching the other one.
            var (bb, eb) = (HoverTip.OnScreen(bp), HoverTip.OnScreen(ep));
            Assert.Equal((74 + PlateName.Taller(bp.NameLines.Count, pipsOnTop: true)) * badges[0].PlateSize, bb.Height, 3);      // an enemy's: two lines fit under the health
            Assert.True(bb.Bottom <= eb.Y + 1e-6 || eb.Bottom <= bb.Y + 1e-6, $"the two plates are apart: {bb} {eb}");
            Assert.True(bb.X >= 0 && bb.Y >= 0 && bb.Right <= w && bb.Bottom <= h && eb.X >= 0 && eb.Y >= 0 && eb.Right <= w && eb.Bottom <= h, $"inside the screen {bb} {eb}");
            // The player's plate is the one it always was: the first name, one line, 74 units high.
            Assert.Equal(("Barnaby", 1), (op.NameText, op.NameLines.Count));
            Assert.Equal(PlateName.OneLine, op.NameLetterHeight, 6);
        }
    }

    /// <summary>Every enemy's plate says its whole name (playtest of 0.8.4.4: "Static", "Twiggy"), the own plate the first name as before.</summary>
    [Fact]
    public void Every_enemys_plate_says_its_whole_name_and_your_own_plate_is_as_before()
    {
        // RUN control: in WizardBadge.SetSize drop `isEnemy:` and this fails ("Archibald").
        var view = ArcanaDuel.App.Ui.ShotStates.Big8v8().View;
        foreach (var (w, h) in new[] { (1280, 720), (1024, 600) })
        {
            var screen = new DuelScreen();
            screen.ShowSnapshot(view, PlaySpeed.Normal, true, null, Array.Empty<Seat>(), null, null);
            var host = new UiHost { Root = screen };
            host.Layout(w, h);
            var circle = Find<CircleView>(screen)!;
            var plates = view.Wizards.Select(x => (Who: x, Plate: (NamePlate)circle.PlateOf(x.Seat)!.Plate)).ToArray();
            foreach (var (who, plate) in plates)
            {
                Assert.Equal(who.Seat.Team == 0 ? who.Name.Split(' ')[0] : who.Name, plate.NameText);
                Assert.True(plate.NameLetterHeight >= PlateName.Floor - 1e-9, $"{plate.NameText} at {w}x{h}: {plate.NameLetterHeight:0.0} high");
                var box = HoverTip.OnScreen(plate);
                Assert.True(box.X >= 0 && box.Y >= 0 && box.Right <= w && box.Bottom <= h, $"{plate.NameText} inside the screen at {w}x{h}: {box}");
            }
        }
    }
}
