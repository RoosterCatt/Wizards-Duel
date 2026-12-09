using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The end of a run: lost (the save is gone, the floors cleared before are kept) or a floor cleared (its boss is down: the save is gone, the next floor is open to
/// start). It only tells; the window has already done the deleting and the keeping.
/// </summary>
internal sealed class RunOverPage : Grid
{
    public event Action? Closed;

    /// <param name="run">The run as it was when it ended.</param>
    /// <param name="cleared">The floor's boss was beaten.</param>
    /// <param name="floorsCleared">The floors this player has cleared in all, now.</param>
    public RunOverPage(Run run, bool cleared, int floorsCleared)
    {
        var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 700, Margin = new Thickness(14, 0, 14, 16) };
        body.Children.Add(PageParts.Text(cleared ? $"Floor {run.Arc} cleared" : "The run is over", 34, Palette.Paper, 10, bold: true).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        body.Children.Add(RunParts.Picture(cleared ? EventKind.Boss : EventKind.Duel, run.School, 180, dim: !cleared)
            .With(p => { p.HorizontalAlignment = HorizontalAlignment.Center; p.Margin = new Thickness(0, 0, 0, 10); }));
        body.Children.Add(RunParts.Words(cleared
            ? $"The boss of floor {run.Arc} is down. You can start a new run on the next floor from the modes page."
            : $"Your {Palette.SchoolName(run.School)} wizard fell on floor {run.Arc}, at level {run.Level}. The run is gone, but the floors you cleared stay cleared.", 18, Palette.Paper, 10)
            .With(t => t.TextAlignment = TextAlignment.Center));
        body.Children.Add(RunParts.Words(floorsCleared == 0 ? "No floors cleared yet." : $"Floors cleared so far: {floorsCleared} of 5.", 17, PageParts.Quiet, 18)
            .With(t => t.TextAlignment = TextAlignment.Center));
        var back = PageParts.Button("Back to the modes", "RunOverModes", () => Closed?.Invoke(), primary: true);
        back.FontSize = 21;
        back.Padding = new Thickness(30, 8, 30, 10);
        back.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(back);

        RunParts.Rows(this, RunParts.Head(cleared ? "Floor cleared" : "Run over", null), PageParts.Scroll(body, VerticalAlignment.Center));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }
}
