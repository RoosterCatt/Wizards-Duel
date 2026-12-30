using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>What the minions of a card cast, each spell as a card (user, 2026-12-05, item 14a): shown after a long rest of the mouse on a
/// minion card in a duel, and with a right click on one in All cards.</summary>
internal static class MinionSpells
{
    /// <summary>How long the mouse rests on a card in the hand before the minion's spells show.</summary>
    public const int HoverDelay = 1200;

    /// <summary>The spells of every minion the card can bring, or null when it brings none.</summary>
    public static FrameworkElement? Panel(IEnumerable<MinionKind> minions, int level, double cardScale = 0.8)
    {
        var kinds = minions.Distinct().ToArray();
        if (kinds.Length == 0) return null;
        var all = new StackPanel();
        foreach (var kind in kinds)
        {
            all.Children.Add(Line(MinionText.Who(kind), 18, bold: true, top: all.Children.Count == 0 ? 0 : 12));
            all.Children.Add(Line($"Its turns: {MinionText.InOneLine(kind)}.", 14, bold: false, top: 2));
            double gap = ArcanaDuel.Art.NewLook.On ? 9 : 3;            // a card of the new look stands a little over its edge
            var cards = new WrapPanel { MaxWidth = 6 * (CardControl.CardWidth * cardScale + 2 * gap) + 24, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var spell in kind.Ways.SelectMany(w => w).SelectMany(s => s.Spells).DistinctBy(s => s.Id))
            {
                var card = new CardControl { IsHitTestVisible = false, Margin = new Thickness(gap), LayoutTransform = new ScaleTransform(cardScale, cardScale) };
                card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
                cards.Children.Add(card);
            }
            all.Children.Add(cards);
        }
        return new Border
        {
            Child = all, Background = Theme.Felt, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(14),
        };
    }

    /// <summary>Shows the panel when the mouse has rested on <paramref name="element"/> for <see cref="HoverDelay"/>.</summary>
    public static void OnLongHover(FrameworkElement element, IEnumerable<MinionKind> minions, int level)
    {
        var kinds = minions.ToArray();
        if (kinds.Length == 0) return;
        var tip = new ToolTip { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = false };
        element.ToolTip = tip;
        ToolTipService.SetInitialShowDelay(element, HoverDelay);
        ToolTipService.SetShowDuration(element, int.MaxValue);
        ToolTipService.SetPlacement(element, System.Windows.Controls.Primitives.PlacementMode.Top);
        element.ToolTipOpening += (_, _) => tip.Content ??= Panel(kinds, level);
    }

    private static TextBlock Line(string text, double size, bool bold, double top)
    {
        var line = Theme.Label(text, size, Theme.Body, Palette.Paper, bold);
        line.Margin = new Thickness(0, top, 0, 0);
        line.TextWrapping = TextWrapping.Wrap;
        line.MaxWidth = 640;
        return line;
    }
}
