using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>Playtest of 0.8.4.4, bug 12: an enemy's plate said its first word alone ("Static", "Twiggy", "Three-Horned", "Queen"). Every enemy's plate says the whole name.</summary>
public sealed class ClearerNamesTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static readonly string[] Playtest = { "rogue.static-alley-cat", "rogue.twiggy-heckler", "rogue.three-horned-gardener", "rogue.queen-spindle-silk" };

    /// <summary>The longest names of the card file, for the wide circle.</summary>
    private static readonly string[] Longest =
    {
        "rogue.grimble-drudge", "rogue.ghostly-hundred-shoe-centipede", "rogue.the-thing-under-the-bunk-bed", "rogue.teeter-totter-dessert-bear",
        "rogue.scales-of-justice-sphinx", "rogue.eight-legged-banana-thief", "rogue.badger-who-cares-too-much", "rogue.extension-cord-serpent",
    };

    private static DuelView Duel(string[] enemies, int ownSide)
    {
        var sideA = Enumerable.Range(0, ownSide).Select(i => new SeatPlan("fire", i == 0 ? "RoosterCat" : null)).ToArray();      // the first place is the person looking
        var sideB = enemies.Select(id => new SeatPlan(Pack.CharacterById(id).Build.SchoolId) { Character = id }).ToArray();
        using var session = DuelSession.Start(Pack, new RunDuelPlan(new DuelPlan(DuelFormat.PvE, 7, sideA, sideB) { Level = 50 }, enemies.Select(_ => false).ToArray()));
        return session.View;
    }

    private static string NameOf(string id) => Pack.CharacterById(id).Build.Name;

    private static (DuelScreen Screen, CircleView Circle) Show(DuelView view, int w, int h)
    {
        var screen = new DuelScreen();
        screen.ShowSnapshot(view, PlaySpeed.Normal, true, null, Array.Empty<Seat>(), null, null);
        Sta.Layout(screen, w, h);
        return (screen, Sta.Descendants(screen).OfType<CircleView>().Single());
    }

    private static void Look(FrameworkElement screen, int w, int h, string name)
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 } folder) return;
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(screen);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = System.IO.File.Create(System.IO.Path.Combine(folder, name + ".png"));
        png.Save(file);
    }

    [Fact]
    public void Every_enemys_plate_says_its_whole_name_and_your_own_plate_is_as_before() => Sta.Run(() =>
    {
        var view = Duel(Playtest, 1);
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (1024, 600) })
        {
            var (screen, circle) = Show(view, w, h);
            var enemies = view.Wizards.Where(x => x.Seat.Team == 1).Select(x => circle.PlateOf(x.Seat)!.Plate).ToArray();
            Assert.Equal(Playtest.Select(NameOf).Order(), enemies.Select(p => p.NameText).Order());
            Assert.All(enemies, p => Assert.True(p.NameLetterHeight >= PlateName.Floor - 1e-9, $"{p.NameText} at {w}x{h}: {p.NameLetterHeight:0.0} high"));
            Assert.Equal(view.Player.Name.Split(' ')[0], circle.PlateOf(view.Player.Seat)!.Plate.NameText);
            Look(screen, w, h, $"names-four_{w}x{h}");
        }
    });

    /// <summary>The narrowest room a name ever has: a plate of the wide circle, more than four a side.</summary>
    [Fact]
    public void Every_enemy_boss_and_minion_name_fits_a_plate_of_the_wide_circle_without_being_shrunk_below_the_floor()
    {
        double plate = (1024 - 16 - 6 * 7) / 8.0, room = PlateName.Room(plate, plate / 190);
        var names = Pack.Characters.Select(c => c.Build.Name).Concat(Pack.Minions.Select(m => m.Name)).Distinct().ToArray();
        Assert.True(names.Length > 100, $"{names.Length} names");
        var shrunk = new List<string>();
        foreach (var name in names)
        {
            var lines = PlateName.Lines(name, room);
            Assert.InRange(lines.Count, 1, PlateName.MostLines);
            if (lines.Any(l => PlateName.Width(l, PlateName.Floor) > room + 1e-9)) shrunk.Add($"{name} => {string.Join(" / ", lines)}");
        }
        Assert.True(shrunk.Count == 0, $"room {room:0}: {string.Join("; ", shrunk)}");
    }

    [Fact]
    public void Eight_long_names_in_the_wide_circle_are_whole_and_every_plate_stays_on_the_screen_and_apart() => Sta.Run(() =>
    {
        var view = Duel(Longest, 8);
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (1024, 600) })
        {
            var (screen, circle) = Show(view, w, h);
            var plates = view.Wizards.Select(x => (x.Seat, circle.PlateOf(x.Seat)!.Plate)).ToArray();
            var enemies = plates.Where(p => p.Seat.Team == 1).Select(p => p.Plate).ToArray();
            Assert.Equal(Longest.Select(NameOf).Order(), enemies.Select(p => p.NameText).Order());
            Assert.All(enemies, p => Assert.True(p.NameLetterHeight >= PlateName.Floor - 1e-9, $"{p.NameText} at {w}x{h}: {p.NameLetterHeight:0.0} high"));
            var boxes = plates.Select(p => p.Plate.TransformToAncestor(screen).TransformBounds(new Rect(p.Plate.RenderSize))).ToArray();
            for (int i = 0; i < boxes.Length; i++)
            {
                Assert.True(new Rect(0, 0, w, h).Contains(boxes[i]), $"inside {w}x{h}: {boxes[i]}");
                for (int k = 0; k < i; k++)
                {
                    var both = Rect.Intersect(boxes[i], boxes[k]);
                    Assert.True(both.IsEmpty || both.Width < 1 || both.Height < 1, $"plates {boxes[i]} and {boxes[k]} at {w}x{h}");
                }
            }
            Look(screen, w, h, $"names-eight_{w}x{h}");
        }
    });
}
