using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>What the minions of a card cast, each spell as a card (user, 2026-12-05, item 14a): shown after a long rest of the mouse on a
/// minion card in a duel, and with a right click on one in All cards. The Gl2D twin of the WPF <c>MinionSpells</c>, same public surface.</summary>
public static class MinionSpells
{
    /// <summary>How long the mouse rests on a card in the hand before the minion's spells show.</summary>
    public const int HoverDelay = 1200;

    /// <summary>The spells of every minion the card can bring, or null when it brings none.</summary>
    public static Element? Panel(IEnumerable<MinionKind> minions, int level, double cardScale = 0.8)
    {
        ArgumentNullException.ThrowIfNull(minions);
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
                var card = new CardControl { IsHitTestVisible = false };
                card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
                cards.Children.Add(new PartScale(card, PartScale.Fixed(cardScale)) { Margin = new Thickness(gap) });
            }
            all.Children.Add(cards);
        }
        return new Border
        {
            Child = all, Background = GlTheme.Felt, BorderBrush = GlTheme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(14),
        };
    }

    /// <summary>Shows the panel when the mouse has rested on <paramref name="element"/> for <see cref="HoverDelay"/>: above it, made when first wanted (it takes the place of the element's own tooltip).</summary>
    public static void OnLongHover(Element element, IEnumerable<MinionKind> minions, int level)
    {
        ArgumentNullException.ThrowIfNull(element);
        var kinds = minions.ToArray();
        if (kinds.Length == 0) return;
        element.ToolTip = new HoverTip(HoverDelay, () => Panel(kinds, level), HoverTip.Side.Top, () => HoverTip.OnScreen(element));
    }

    private static TextBlock Line(string text, double size, bool bold, double top) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, Foreground = GlTheme.Paper,
        Margin = new Thickness(0, top, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 640,
    };
}
