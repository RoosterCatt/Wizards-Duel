using System;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A plain parchment board for a page that has not been moved to this version yet (the pages of Phase D: cards, decks, stats, the tournament, the lobby ...). It says which
/// page it stands for and gives a way back, so the way into a duel still works. <see cref="Closed"/> is the Back board; Esc and Menu go to the main screen like on every page.
/// </summary>
public sealed class ComingSoon : ScreenPage
{
    /// <summary>Back to where the player came from.</summary>
    public event Action? Closed;

    /// <param name="title">The name of the page that is not here yet ("All cards", "Stats" ...).</param>
    public ComingSoon(string title)
    {
        Title = title ?? throw new ArgumentNullException(nameof(title));
        var ink = GlTheme.Brush(Sketch.ParchmentInk);
        var words = new StackPanel { MaxWidth = 520 };
        words.Children.Add(new TextBlock { Text = title, FontSize = 30, FontWeight = FontWeight.Bold, Foreground = ink, Margin = new Thickness(0, 0, 0, 8) });
        words.Children.Add(new TextBlock
        {
            Text = "This page is coming soon to this version of the game. Everything on the way into a duel is here already: the title, who is playing, and the start screen.",
            FontSize = 17, Foreground = ink, TextWrapping = TextWrapping.Wrap,
        });
        BackButton = PageParts.Button("Back", () => Closed?.Invoke(), primary: true);
        BackButton.Margin = new Thickness(0, 0, 14, 0);
        words.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0),
            Children = { BackButton, PageParts.MenuButton() },
        });
        Board = new StickerBorder
        {
            Margin = new Thickness(10, 10, 14, 16), Padding = new Thickness(28, 20, 28, 22), CornerRadius = new CornerRadius(10),
            Background = Sketch.Sheet, BorderBrush = GlTheme.Brush(Sketch.ParchmentLine), BorderThickness = new Thickness(3), Child = words,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        Body.Children.Add(Board);
    }

    /// <summary>The page this stands for.</summary>
    public string Title { get; }

    /// <summary>The parchment.</summary>
    public StickerBorder Board { get; }

    /// <summary>The Back board.</summary>
    public ActionButton BackButton { get; }

    protected override Element FocusTarget => BackButton;

    protected override void Leave() => Closed?.Invoke();
}
