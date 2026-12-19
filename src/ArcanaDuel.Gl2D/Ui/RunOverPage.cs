using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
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
    /// <param name="player">The player as the run left them, for the points and the gold it brought; null = those lines are left out.</param>
    public RunOverPage(RogueRun run, bool cleared, int floorsCleared, Player? player = null)
    {
        Cleared = cleared;
        string title = cleared ? $"Floor {run.Arc} cleared" : "The run is over";
        string lead = cleared ? $"The boss of floor {run.Arc} is down. You can start a new run on the next floor from the modes page."
            : $"Your {Palette.SchoolName(run.School)} wizard fell on floor {run.Arc}, at level {run.Level}. The run is gone, but the floors you cleared stay cleared.";
        var content = new StackPanel();
        content.Children.Add(PageParts.Text(floorsCleared == 0 ? "No floors cleared yet." : $"Floors cleared so far: {floorsCleared} of 5.", 22, Palette.Paper, 10, bold: true));
        var floors = new StackPanel { Orientation = Orientation.Horizontal };
        for (int n = 1; n <= 5; n++)
        {
            bool done = n <= floorsCleared;
            floors.Children.Add(new StickerBorder
            {
                Child = PageParts.Text($"Floor {n}", 22, done ? Palette.Gold : PageParts.Quiet, 0, bold: done), Padding = new Thickness(18, 12, 18, 13), Margin = new Thickness(0, 0, 10, 0),
                CornerRadius = new CornerRadius(10), Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, done ? 0.55 : 0.9),
                BorderBrush = GlTheme.Brush(done ? Sketch.Rim : Sketch.RimDull), BorderThickness = new Thickness(done ? 3 : 2),
            });
        }
        content.Children.Add(floors);
        if (player is not null)
        {
            BankLines = RunBankText.Ended(run, player.RunPoints, player.StashGold);
            var bank = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
            foreach (string line in BankLines) bank.Children.Add(RunParts.Words(line, 21, Palette.Gold, 4));
            content.Children.Add(bank);
        }
        Title = PageParts.Text(title, 34, Palette.Paper, 6, bold: true);
        ModesButton = RunParts.Big("Back to the modes", () => Closed?.Invoke());
        var board = RunParts.Standard(run, cleared ? EventKind.Boss : EventKind.Duel, title, lead, content, ModesButton, dim: !cleared, place: VerticalAlignment.Center);
        FloorChips = floors;
        RunParts.Rows(Body, RunParts.Head(cleared ? "Floor cleared" : "Run over", null), board);
    }
    protected override void Leave() => Closed?.Invoke();

    /// <summary>The "Back to the modes" board.</summary>
    internal ActionButton ModesButton { get; }
    /// <summary>The five floor boards (the cleared ones marked).</summary>
    internal StackPanel FloorChips { get; }
    /// <summary>The big words of the page.</summary>
    internal TextBlock Title { get; }
    internal bool Cleared { get; }
    /// <summary>The lines about the points and the stash gold the run brought; none without a player.</summary>
    internal IReadOnlyList<string> BankLines { get; } = Array.Empty<string>();
}
