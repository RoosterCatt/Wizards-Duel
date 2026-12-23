using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The player's main deck, face down, and to its right the hand: up to seven slots that keep a card in its place (via
/// <see cref="HandSlots"/>), with empty slots drawn quiet. What one can do besides stands beneath, as in Wizard101: Pass under the first card, Draw in the
/// middle, Flee under the last one. Treasure cards and unaffordable cards look different on their own faces.</summary>
internal sealed class HandBar : StackPanel
{
    private readonly HandRow _row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _counts = Theme.Label("", 17, Theme.Body, Palette.Paper, bold: true).With(t =>
    {
        (t.HorizontalAlignment, t.VerticalAlignment, t.TextAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Center, TextAlignment.Center);
        (t.TextWrapping, t.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
    });
    private readonly DeckPile _pile = new() { Margin = new Thickness(4, 0, 14, 0) };
    private readonly List<(CardView? Card, bool Selected, bool Fits, string Fuses)> _shown = new();       // what stands in the row behind the pile
    private IReadOnlyList<CardView?> _slots = HandSlots.Empty();

    private int? _under;
    private int _level = WizardLevels.Default;

    /// <summary>The name of the deck that is played, when it has one.</summary>
    public string? DeckName { get; set; }

    public event Action<int>? Picked;
    public event Action<int>? DiscardRequested;

    public HandBar(UIElement left, UIElement middle, UIElement right)
    {
        _row.Children.Add(_pile);
        // All places are there before the first card: the screen measures the hand when the window gets its size, and that is before the cards come.
        foreach (var _ in _slots)
        {
            _shown.Add((null, false, false, ""));
            _row.Children.Add(Place(null, false, false));
        }
        _row.MouseLeave += (_, _) => _under = null;
        // The deck and seven full-size cards are 1494 px wide; on a narrower window the row scales down as one, never clips.
        double pile = _pile.Width + _pile.Margin.Left + _pile.Margin.Right;
        var actions = new Grid { Margin = new Thickness(pile + 4, 10, 4, 2) };
        foreach (var (button, side) in new[] { (left, HorizontalAlignment.Left), (middle, HorizontalAlignment.Center), (right, HorizontalAlignment.Right) })
        {
            button.SetValue(HorizontalAlignmentProperty, side);
            button.SetValue(MarginProperty, new Thickness(0));
            actions.Children.Add(button);
        }
        var all = new StackPanel();
        all.Children.Add(_row);
        var under = new Grid();
        under.Children.Add(actions);
        if (NewLook.On)
            under.Children.Add(LookPage.OnSheet(_counts, PaperLook.Paper, new Thickness(8, 3, 8, 4)).With(s =>
            {
                s.HorizontalAlignment = HorizontalAlignment.Left;
                s.Margin = new Thickness(_pile.Margin.Left, 8, 0, 0);
                s.Width = _pile.Width;
            }));
        else under.Children.Add(_counts.With(c => c.Width = pile));
        all.Children.Add(under);
        Children.Add(new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = all });
    }

    public void Show(DuelView view, int? selectedId)
    {
        ArgumentNullException.ThrowIfNull(view);
        _slots = HandSlots.Next(_slots, view.Hand);
        _level = view.Player.Level;
        _pile.Show(view.MainCount);
        _pile.ToolTip = $"Your main deck{(DeckName is null ? "" : $", {DeckName}")}: {PageParts.Count(view.MainCount, "card")} left to draw.";
        // This runs at every step of a duel, and most of them leave the hand alone: only a place that looks different is drawn again.
        // Where the card that is picked up can go: on these, or together with them.
        var fits = selectedId is { } picked ? Enchanting.Fits(view, picked).Concat(Fusing.Partners(view, picked)).ToArray() : Array.Empty<int>();
        for (int i = 0; i < _slots.Count; i++)
        {
            var face = _slots[i] is { } slot ? DisplayModels.HandFace(view, slot) : null;
            var now = (_slots[i], _slots[i] is { } c && c.Id == selectedId, _slots[i] is { } on && fits.Contains(on.Id), face is null ? "" : string.Join('\n', face.Fuses));
            if (i < _shown.Count && _shown[i] == now) continue;
            var place = Place(face, now.Item2, now.Item3);
            if (i < _shown.Count) { _shown.RemoveAt(i); _row.Children.RemoveAt(i + 1); }
            _shown.Insert(i, now);
            _row.Children.Insert(i + 1, place);
        }
        _row.InvalidateVisual();
        _counts.Text = $"{DeckName ?? "Main deck"}\nTreasure cards: {view.SideCount}";
    }

    private Border Place(CardFace? face, bool selected, bool fits)
    {
        if (face is null) return CardControl.EmptySlot().With(e => e.Margin = new Thickness(4, 0, 4, 0));
        var card = new CardControl { Margin = new Thickness(4, 0, 4, 0), SpikesBelow = true };
        card.Update(face, selected, fits);
        MinionSpells.OnLongHover(card, face.Minions, _level);
        card.Picked += id => Picked?.Invoke(id);
        card.DiscardRequested += id => DiscardRequested?.Invoke(id);
        card.MouseEnter += (_, _) =>
        {
            if (_under != face.Id) Sound.Sounds.Play(Play.Sound.Sfx.CardHover);      // a card that is drawn again under the mouse is not a new one
            _under = face.Id;
        };
        return card;
    }

    public void Reset() => _slots = HandSlots.Empty();

    /// <summary>The deck and the places side by side; the spikes of enchanted cards lie under all cards.</summary>
    private sealed class HandRow : StackPanel
    {
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var on = new LookBoard(dc, this);
            foreach (var card in Children.OfType<CardControl>()) card.Spikes(on, VisualTreeHelper.GetOffset(card));
        }
    }
}

internal static class ElementExtensions
{
    public static T With<T>(this T element, Action<T> configure) where T : UIElement
    {
        configure(element);
        return element;
    }
}
