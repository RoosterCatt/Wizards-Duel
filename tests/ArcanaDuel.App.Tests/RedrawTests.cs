using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>A step of a duel draws only what it changes (user 2026-12-24: 60 pictures a second at all times). Before, everybody was taken off the ring and put back at each
/// step: up to 100 ms in 8 against 8. The picture must still be the one of a ring that is made anew.</summary>
public class RedrawTests : IDisposable
{
    public RedrawTests() => (NewLook.On, NewLook.Wait) = (false, false);
    public void Dispose() => Sta.AsStarted();

    private const double W = 1920, H = 700;
    private static readonly FieldInfo Drawn = typeof(UIElement).GetField("_drawingContent", BindingFlags.NonPublic | BindingFlags.Instance)!;

    public static TheoryData<string> Fights => new() { "Big4v4", "Big8v8", "Pets4v4", "Pets8v8", "Minions" };

    private static ShotStates.Shot Shot(string name) => (ShotStates.Shot)typeof(ShotStates).GetMethod(name)!.Invoke(null, null)!;

    private static void Show(CircleView ring, DuelView view, Seat? acting = null, params Seat[] targets)
    {
        ring.Show(view, 0, targets, acting);
        Sta.Layout(ring, W, H);
    }

    /// <summary>The same people as a new snapshot tells them: equal, with lists of its own.</summary>
    private static DuelView Again(DuelView v) => v with
    {
        Wizards = v.Wizards.Select(w => w with { Effects = w.Effects.ToArray(), SchoolPips = w.SchoolPips.ToArray(), Wearing = w.Wearing.ToArray() }).ToArray(),
    };

    private static DuelView Hurt(DuelView v, int who, int health) => v with { Wizards = v.Wizards.Select((w, i) => i == who ? w with { Health = health } : w).ToArray() };

    /// <summary>What was drawn, element by element. The signs round a wizard turn all the time and are left out.</summary>
    private static Dictionary<UIElement, object?> Drawings(CircleView ring) =>
        Sta.Descendants(ring).OfType<UIElement>().Where(e => e is not SignLayer).ToDictionary(e => e, e => Drawn.GetValue(e));

    private static UIElement[] DrawnAgain(CircleView ring, Dictionary<UIElement, object?> before) =>
        Drawings(ring).Where(d => !before.TryGetValue(d.Key, out var was) || !ReferenceEquals(was, d.Value)).Select(d => d.Key).ToArray();

    [Theory]
    [MemberData(nameof(Fights))]
    public void A_step_that_changes_nothing_draws_nothing(string fight) => Sta.Run(() =>
    {
        var view = Shot(fight).View;
        var ring = new CircleView { AtOnce = true };
        Show(ring, view, view.Acting);
        var before = Drawings(ring);
        Assert.True(before.Count(d => d.Value is not null) > 20);
        Show(ring, Again(view), view.Acting);
        Assert.Empty(DrawnAgain(ring, before));
    });

    [Theory]
    [MemberData(nameof(Fights))]
    public void Only_the_one_who_is_hurt_is_drawn_again(string fight) => Sta.Run(() =>
    {
        var view = Shot(fight).View;
        var ring = new CircleView { AtOnce = true };
        Show(ring, view, view.Acting);
        var before = Drawings(ring);
        Show(ring, Hurt(Again(view), 1, 123), view.Acting);
        var again = DrawnAgain(ring, before);
        Assert.Contains(ring.PlateOf(view.Wizards[1].Seat)!.Plate, again);
        var mine = Sta.Descendants(ring.PlateOf(view.Wizards[1].Seat)!).ToHashSet();
        Assert.All(again, e => Assert.Contains(e, mine));
    });

    [Theory]
    [MemberData(nameof(Fights))]
    public void After_any_change_the_ring_looks_as_if_it_were_made_anew(string fight) => Sta.Run(() =>
    {
        NewLook.On = NewLook.Wait = true;
        var first = Shot(fight).View;
        var seats = first.Wizards.Select(w => w.Seat).ToArray();
        var steps = new (string Name, DuelView View, Seat? Acting, Seat[] Targets)[]
        {
            ("hurt", Hurt(first, 1, 77), seats[1], []),
            ("somebody falls", Hurt(first, 2, 0) with { Wizards = first.Wizards.Select((w, i) => i == 2 ? w with { Health = 0, IsDefeated = true } : w).ToArray() }, null, []),
            ("pips", first with { Wizards = first.Wizards.Select((w, i) => i % 2 == 0 ? w with { PlainPips = 3, PowerPips = 2, SchoolPips = ["ice"] } : w).ToArray() }, seats[0], []),
            ("targets", first, seats[0], seats[^2..]),
            ("somebody leaves", first with { Wizards = first.Wizards.Where((w, i) => i != first.Wizards.Count - 1).ToArray() }, null, []),
            ("a long name", first with { Wizards = first.Wizards.Select((w, i) => i == first.Wizards.Count - 1 ? w with { Name = "The Honourable Bartholomew Butterworth-Gooseberry, Keeper of Spoons" } : w).ToArray() }, null, []),
            ("back", first, first.Acting, []),
        };
        var ring = new CircleView { AtOnce = true };
        Show(ring, first, first.Acting);
        foreach (var (name, view, acting, targets) in steps)
        {
            Show(ring, view, acting, targets);
            var fresh = new CircleView { AtOnce = true };
            Show(fresh, view, acting, targets);
            Assert.True(Pixels(fresh).AsSpan().SequenceEqual(Pixels(ring)), $"{fight}: {name}");
        }
    });

    private static byte[] Pixels(CircleView ring)
    {
        var target = new RenderTargetBitmap((int)W, (int)H, 96, 96, PixelFormats.Pbgra32);
        target.Render(ring);
        var px = new byte[(int)W * (int)H * 4];
        target.CopyPixels(px, (int)W * 4, 0);
        return px;
    }
}
