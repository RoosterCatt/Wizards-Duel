using System;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The end of a run: lost (the save is gone, the floors cleared before are kept) or a floor cleared (its boss is down: the save is gone, the next floor is open to
/// start). It only tells; the router has already done the deleting and the keeping. The Gl2D twin of the WPF <c>RunOverPage</c>. The toolkit's text has no alignment, so a centred
/// line is a block that is centred (and it is as wide as the room the page gives it, 700 at most, so a long one wraps).
/// </summary>
internal sealed class RunOverPage : ScreenPage
{
    public event Action? Closed;

    /// <param name="run">The run as it was when it ended.</param>
    /// <param name="cleared">The floor's boss was beaten.</param>
    /// <param name="floorsCleared">The floors this player has cleared in all, now.</param>
    public RunOverPage(RogueRun run, bool cleared, int floorsCleared)
    {
        Cleared = cleared;
        var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 700, Margin = new Thickness(14, 0, 14, 16) };
        Title = PageParts.Text(cleared ? $"Floor {run.Arc} cleared" : "The run is over", 34, Palette.Paper, 10, bold: true);
        Title.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(Title);
        var picture = RunParts.Picture(cleared ? EventKind.Boss : EventKind.Duel, run.School, 180, dim: !cleared);
        (picture.HorizontalAlignment, picture.Margin) = (HorizontalAlignment.Center, new Thickness(0, 0, 0, 10));
        body.Children.Add(picture);
        // Two short lines, each centred: the toolkit's text has no centring of its own, so a wrapped paragraph would be left-aligned inside its block.
        foreach (string line in cleared
            ? new[] { $"The boss of floor {run.Arc} is down.", "You can start a new run on the next floor from the modes page." }
            : new[] { $"Your {Palette.SchoolName(run.School)} wizard fell on floor {run.Arc}, at level {run.Level}.", "The run is gone, but the floors you cleared stay cleared." })
        {
            var what = RunParts.Words(line, 18, Palette.Paper, 4);
            what.HorizontalAlignment = HorizontalAlignment.Center;
            body.Children.Add(what);
        }
        var count = RunParts.Words(floorsCleared == 0 ? "No floors cleared yet." : $"Floors cleared so far: {floorsCleared} of 5.", 17, PageParts.Quiet, 18);
        count.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(count);
        ModesButton = PageParts.Button("Back to the modes", () => Closed?.Invoke(), primary: true);
        ModesButton.FontSize = 21;
        ModesButton.Padding = new Thickness(30, 8, 30, 10);
        ModesButton.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(ModesButton);

        RunParts.Rows(Body, RunParts.Head(cleared ? "Floor cleared" : "Run over", null), PageParts.Scroll(body, VerticalAlignment.Center));
    }

    protected override void Leave() => Closed?.Invoke();

    /// <summary>The "Back to the modes" board.</summary>
    internal ActionButton ModesButton { get; }
    /// <summary>The big words of the page.</summary>
    internal TextBlock Title { get; }
    internal bool Cleared { get; }
}
