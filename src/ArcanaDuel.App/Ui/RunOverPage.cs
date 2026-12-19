using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The end of a run: lost (the save is gone, the floors cleared before are kept) or a floor cleared (its boss is down: the save is gone, the next floor is open to
/// start). It only tells; the window has already done the deleting and the keeping. One framed board (0.8.4.2, C7): the drawing and the wizard on the left, the words
/// and the five floors (cleared ones filled) on the right.
/// </summary>
internal sealed class RunOverPage : Grid
{
    public event Action? Closed;

    /// <param name="run">The run as it was when it ended.</param>
    /// <param name="cleared">The floor's boss was beaten.</param>
    /// <param name="floorsCleared">The floors this player has cleared in all, now.</param>
    /// <param name="player">The player as the run left them, for the points and the gold it brought; null = those lines are left out.</param>
    public RunOverPage(Run run, bool cleared, int floorsCleared, Player? player = null)
    {
        string title = cleared ? $"Floor {run.Arc} cleared" : "The run is over";
        string lead = cleared
            ? $"The boss of floor {run.Arc} is down. You can start a new run on the next floor from the modes page."
            : $"Your {Palette.SchoolName(run.School)} wizard fell on floor {run.Arc}, at level {run.Level}. The run is gone, but the floors you cleared stay cleared.";

        var content = new StackPanel();
        content.Children.Add(PageParts.Text(floorsCleared == 0 ? "No floors cleared yet." : $"Floors cleared so far: {floorsCleared} of 5.", 21, Palette.Paper, 10, bold: true));
        var floors = new StackPanel { Orientation = Orientation.Horizontal };
        for (int floor = 1; floor <= 5; floor++)
        {
            bool on = floor <= floorsCleared;
            var tile = new StickerBorder
            {
                Child = PageParts.Text($"Floor {floor}", 18, on ? Palette.Gold : PageParts.Quiet, 0, bold: on).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }),
                Width = 112, Height = 64, Margin = new Thickness(0, 0, 12, 0), CornerRadius = new CornerRadius(10),
                Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, on ? 0.55 : 0.9), BorderBrush = Theme.Brush(on ? Sketch.Rim : Sketch.RimDull), BorderThickness = new Thickness(on ? 3 : 2),
            };
            System.Windows.Automation.AutomationProperties.SetAutomationId(tile, $"Floor_{floor}");
            floors.Children.Add(tile);
        }
        content.Children.Add(floors);
        if (player is not null)
        {
            var bank = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetAutomationId(bank, "RunOverBank");
            foreach (string line in RunBankText.Ended(run, player.RunPoints, player.StashGold)) bank.Children.Add(RunParts.Words(line, 21, Palette.Gold, 4));
            content.Children.Add(bank);
        }
        var back = RunParts.Big("Back to the modes", "RunOverModes", () => Closed?.Invoke());

        RunParts.Rows(this, RunParts.Head(cleared ? "Floor cleared" : "Run over", null),
            RunParts.Standard(run, cleared ? EventKind.Boss : EventKind.Duel, title, lead, content, back, dim: !cleared));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }
}
