using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;

namespace ArcanaDuel.App.Tests;

/// <summary>The parchment look of tooltips puts words in a TextBlock, but a tooltip that brings its own picture keeps the picture
/// (user, 2026-12-05: the duel log showed "ArcanaDuel.App.Ui.CardControl" instead of the card).</summary>
public sealed class TooltipTests
{
    private static ToolTip Shown(object content)
    {
        var tip = new ToolTip { Style = Sketch.TipStyle(), Content = content };
        Sta.Layout(tip, 800, 800);
        return tip;
    }

    private static IEnumerable<TextBlock> Words(DependencyObject root) => Sta.Descendants(root).OfType<TextBlock>();

    [Fact]
    public void Words_are_wrapped_in_parchment_ink()
    {
        Sta.Run(() =>
        {
            var tip = Shown("Click to look at your decks.");
            var text = Assert.Single(Words(tip));
            Assert.Equal("Click to look at your decks.", text.Text);
            Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
        });
    }

    [Fact]
    public void A_picture_is_shown_and_not_its_type_name()
    {
        Sta.Run(() =>
        {
            var picture = new Border { Width = 40, Height = 40, Child = new TextBlock { Text = "inside" } };
            var tip = Shown(picture);
            Assert.Contains(picture, Sta.Descendants(tip));
            Assert.DoesNotContain(Words(tip), t => t.Text.Contains("System.Windows", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void The_log_card_tip_draws_the_card()
    {
        Sta.Run(() =>
        {
            var spell = SampleContent.StarterPack.Spells.First(s => s.GoesInDecks);
            var run = new Run(spell.Name);
            LogPanel.CardTip(run, spell, 50);
            var tip = Assert.IsType<ToolTip>(run.ToolTip);
            tip.Style = Sketch.TipStyle();                 // the look every window installs for tooltips

            var opening = (ToolTipEventArgs)typeof(ToolTipEventArgs)
                .GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, new[] { typeof(bool) })!.Invoke(new object[] { true });
            opening.RoutedEvent = FrameworkContentElement.ToolTipOpeningEvent;
            run.RaiseEvent(opening);

            Sta.Layout(tip, 800, 800);
            Assert.Single(Sta.Descendants(tip).OfType<CardControl>());
            Assert.DoesNotContain(Words(tip), t => t.Text.Contains("ArcanaDuel.App.Ui", StringComparison.Ordinal));
        });
    }
}
