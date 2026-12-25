using ArcanaDuel.Content;
using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The end of a run: lost (the save is gone, the floors cleared before are kept) or a floor cleared (its boss is down: the run is saved at the start of the next floor, and the player goes
/// on or stops; after floor 5 it is complete). It only tells; the window has already done the saving, the deleting and the keeping. One framed board (0.8.4.2, C7): the drawing and the wizard on the left, the words
/// and the five floors (cleared ones filled) on the right.
/// </summary>
internal sealed class RunOverPage : Grid
{
    public event Action? Closed;
    /// <summary>"Continue to floor N" of a cleared floor.</summary>
    public event Action? Continued;

    /// <param name="run">The run as it was when it ended; after a lost fight that is the run from before it, so the page of a lost run shows no health left.</param>
    /// <param name="cleared">The floor's boss was beaten.</param>
    /// <param name="floorsCleared">The floors this player has cleared in all, now.</param>
    /// <param name="player">The player as the run left them, for the points and the gold it brought; null = those lines are left out.</param>
    /// <param name="next">The run on the next floor, saved and waiting; null = the run is over.</param>
    /// <param name="others">[task 7.2] The words of a run with others; null = a solo run.</param>
    public RunOverPage(Run run, bool cleared, int floorsCleared, Player? player = null, Run? next = null, ContentPack? pack = null, FloorWithOthers? others = null)
    {
        string title = cleared ? $"Floor {run.Arc} cleared" : "The run is over";
        string lead = cleared
            ? others?.Lead ?? RunBankText.Cleared(run, next)
            : $"Your {Palette.SchoolName(run.School)} wizard fell on floor {run.Arc}, at level {run.Level}. The run is gone, but the floors you cleared stay cleared.";

        if (NewLook.On)
        {
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            var bank = player is null ? Array.Empty<string>() : RunBankText.Ended(run, player.RunPoints, player.StashGold);
            var who = new Traveller(cleared ? run : run with { Health = 0 }, pack ?? SampleContent.StarterPack, null);
            PaperView.Fill(this, PageGrounds.OfRun(cleared ? "Floor cleared" : "Run over"), p => RunGifts.Over(p, who, cleared, title, lead, floorsCleared, bank, next, others, () => Continued?.Invoke(), () => Closed?.Invoke()));
            return;
        }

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
        if (others?.Wait is { } wait) content.Children.Add(RunParts.Words(wait, 24, Palette.Gold, 0).With(t => { t.Margin = new Thickness(0, 22, 0, 0); System.Windows.Automation.AutomationProperties.SetAutomationId(t, "RunOverWait"); }));
        if (others?.SaveHint is { } hint) content.Children.Add(RunParts.Words(hint, 17, PageParts.Quiet, 0).With(t => { t.Margin = new Thickness(0, 14, 0, 0); System.Windows.Automation.AutomationProperties.SetAutomationId(t, "RunOverSaveHint"); }));
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        if (next is not null && others is not { Ready: true }) actions.Children.Add(RunParts.Big(RunBankText.GoOn(next), "RunOverContinue", () => Continued?.Invoke()));
        actions.Children.Add(RunParts.Big(next is null ? "Back to the modes" : others?.Stop ?? RunBankText.StopHere, "RunOverModes", () => Closed?.Invoke(), primary: next is null));

        RunParts.Rows(this, RunParts.Head(cleared ? "Floor cleared" : "Run over", null),
            RunParts.Standard(cleared ? run : run with { Health = 0 }, pack, cleared ? EventKind.Boss : EventKind.Duel, title, lead, content, actions, dim: !cleared), PageGrounds.OfRun(cleared ? "Floor cleared" : "Run over"));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }
}
