using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The player's main deck, face down, and to its right the hand: up to seven slots that keep a card in its place (via
/// <see cref="HandSlots"/>), with empty slots drawn quiet. What one can do besides stands beneath, as in Wizard101: Pass under the first card, Draw in the
/// middle, Flee under the last one. Treasure cards and unaffordable cards look different on their own faces. The Gl2D twin of the WPF <c>HandBar</c>, the same
/// public surface. The whole bar (the deck and seven full-size cards are 1494 px wide) scales down as one to fit the room it is given, never clips; <see cref="Scale"/> asks for it smaller still.</summary>
public sealed class HandBar : Element
{
    private readonly Row row = new();
    private readonly CountLabel counts = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    private readonly DeckPile pile = new() { Margin = new Thickness(4, 0, 14, 0) };
    private readonly List<(CardView? Card, bool Selected, bool Fits, string Fuses)> shown = new();       // what stands in the row behind the pile
    private readonly PartScale scaled;
    private IReadOnlyList<CardView?> slots = HandSlots.Empty();
    private double scale = 1;
    private int? under;
    private int level = WizardLevels.Default;

    /// <summary>How a sound is made (<see cref="GlSounds.Play(Sfx, double)"/>); a test swaps it to hear what would be heard.</summary>
    internal Action<Sfx> Say { get; set; } = what => GlSounds.Play(what);

    /// <summary>The name of the deck that is played, when it has one.</summary>
    public string? DeckName { get; set; }

    public event Action<int>? Picked;
    public event Action<int>? DiscardRequested;

    public HandBar(Element left, Element middle, Element right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(middle);
        ArgumentNullException.ThrowIfNull(right);
        row.Children.Add(pile);
        // All places are there before the first card: the screen measures the hand when the window gets its size, and that is before the cards come.
        foreach (var _ in slots)
        {
            shown.Add((null, false, false, ""));
            row.Children.Add(Place(null, false, false));
        }
        row.Left += () => under = null;
        double pileWidth = pile.Width + pile.Margin.Horizontal;
        // A Grid with a lone star row has no height of its own in the toolkit: the rows are Auto.
        var actions = new Grid { Margin = new Thickness(pileWidth + 4, 10, 4, 2) };
        actions.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        foreach (var (button, side) in new[] { (left, HorizontalAlignment.Left), (middle, HorizontalAlignment.Center), (right, HorizontalAlignment.Right) })
        {
            button.HorizontalAlignment = side;
            button.Margin = new Thickness(0);
            actions.Children.Add(button);
        }
        counts.Width = pileWidth;
        if (NewLook.On) (counts.Width, counts.Margin) = (pile.Width, new Thickness(pile.Margin.Left, 8, 0, 0));
        var beneath = new Grid();
        beneath.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        beneath.Children.Add(actions);
        beneath.Children.Add(counts);
        var all = new StackPanel();
        all.Children.Add(row);
        all.Children.Add(beneath);
        scaled = new PartScale(all, (room, natural) => Math.Min(scale, PartScale.FitDown(room, natural)));
        AddChild(scaled);
    }

    /// <summary>Never larger than this (1 = as drawn): the screen's own scale for a small window. The bar still shrinks further to fit the room.</summary>
    public double Scale
    {
        get => scale;
        set { scale = Math.Clamp(value, 0.05, 1); OwnerHost?.InvalidateLayout(); }
    }

    /// <summary>The scale the bar is drawn at now, as of the last layout.</summary>
    internal double Drawn => scaled.Factor;

    /// <summary>The card of a place (0 to 6), or null while the place is empty.</summary>
    internal CardControl? CardAt(int index) => row.Children[index + 1] is Slot s ? s.Card : null;

    /// <summary>The deck at the left of the hand.</summary>
    internal DeckPile Pile => pile;

    /// <summary>The words under the deck: the deck's name and the treasure cards.</summary>
    internal IReadOnlyList<string> CountLines => counts.Lines;

    protected override Size MeasureOverride(Size available)
    {
        scaled.Measure(available);
        return scaled.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        scaled.Arrange(RenderBounds);
        return finalSize;
    }

    public void Show(DuelView view, int? selectedId)
    {
        ArgumentNullException.ThrowIfNull(view);
        slots = HandSlots.Next(slots, view.Hand);
        level = view.Player.Level;
        pile.Show(view.MainCount);
        pile.ToolTip = $"Your main deck{(DeckName is null ? "" : $", {DeckName}")}: {Count(view.MainCount, "card")} left to draw.";
        // This runs at every step of a duel, and most of them leave the hand alone: only a place that looks different is drawn again.
        // Where the card that is picked up can go: on these, or together with them.
        var fits = selectedId is { } picked ? Enchanting.Fits(view, picked).Concat(Fusing.Partners(view, picked)).ToArray() : Array.Empty<int>();
        for (int i = 0; i < slots.Count; i++)
        {
            var face = slots[i] is { } slot ? DisplayModels.HandFace(view, slot) : null;
            var now = (slots[i], slots[i] is { } c && c.Id == selectedId, slots[i] is { } on && fits.Contains(on.Id), face is null ? "" : string.Join('\n', face.Fuses));
            if (i < shown.Count && shown[i] == now) continue;
            var place = Place(face, now.Item2, now.Item3);
            if (i < shown.Count) { shown.RemoveAt(i); row.Children.Remove(row.Children[i + 1]); }
            shown.Insert(i, now);
            row.Children.Insert(i + 1, place);
        }
        counts.Set(DeckName ?? "Main deck", $"Treasure cards: {view.SideCount}");
        OwnerHost?.InvalidateLayout();
    }

    private Element Place(CardFace? face, bool selected, bool fits)
    {
        if (face is null) return WithMargin(CardControl.EmptySlot());
        var card = new CardControl { SpikesBelow = true };
        card.Update(face, selected, fits);
        MinionSpells.OnLongHover(card, face.Minions, level);
        card.Picked += id => Picked?.Invoke(id);
        card.DiscardRequested += id => DiscardRequested?.Invoke(id);
        return new Slot(card, () =>
        {
            if (under != face.Id) Say(Sfx.CardHover);      // a card that is drawn again under the mouse is not a new one
            under = face.Id;
        });
    }

    private static T WithMargin<T>(T e) where T : Element
    {
        e.Margin = new Thickness(4, 0, 4, 0);
        return e;
    }

    public void Reset() => slots = HandSlots.Empty();

    /// <summary>"3 cards".</summary>
    private static string Count(int n, string one) => $"{n.ToString(CultureInfo.InvariantCulture)} {(n == 1 ? one : one + "s")}";

    /// <summary>A card in its place: 4 each side. It hears the mouse come (the sound of a card under it), the card itself keeps the clicks.</summary>
    private sealed class Slot : Element
    {
        private readonly Action entered;

        public Slot(CardControl card, Action entered)
        {
            Card = card;
            this.entered = entered;
            Margin = new Thickness(4, 0, 4, 0);
            AddChild(card);
        }

        public CardControl Card { get; }

        protected override Size MeasureOverride(Size available)
        {
            Card.Measure(available);
            return Card.DesiredSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Card.Arrange(RenderBounds);
            return finalSize;
        }

        public override void OnMouseEnter(MouseEventArgs e) => entered();
    }

    /// <summary>The deck and the seven places side by side, the middle of the bar. It hears the mouse leave (the next card under it is a new one).</summary>
    private sealed class Row : Panel
    {
        public event Action? Left;

        /// <summary>The spikes of enchanted cards lie under all cards.</summary>
        public override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            foreach (var slot in Children.OfType<Slot>()) slot.Card.Spikes(dc);
        }

        protected override Size MeasureOverride(Size available)
        {
            double w = 0, h = 0;
            foreach (var child in VisualChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, available.Height));
                w += child.DesiredSize.Width;
                h = Math.Max(h, child.DesiredSize.Height);
            }
            return new Size(w, h);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = RenderBounds.X;
            foreach (var child in VisualChildren)
            {
                child.Arrange(new Rect(x, RenderBounds.Y, child.DesiredSize.Width, finalSize.Height));
                x += child.DesiredSize.Width;
            }
            return finalSize;
        }

        public override void OnMouseLeave(MouseEventArgs e) => Left?.Invoke();
    }

    /// <summary>Two lines of 17 bold words, each in the middle of the width and cut with an ellipsis when it is too wide (the WPF <c>TextBlock</c> with centred, trimmed text).</summary>
    private sealed class CountLabel : Element
    {
        private const double Size = 17;
        private string first = "", second = "";

        public IReadOnlyList<string> Lines => new[] { first, second };

        public void Set(string a, string b) => (first, second) = (a, b);

        protected override Size MeasureOverride(Size available)
        {
            double lh = OwnerHost?.Fonts.Atlas(true, Size).LineHeight ?? 21;
            return new Size(0, 2 * lh + (NewLook.On ? 7 : 0));
        }

        public override void OnRender(DrawingContext dc)
        {
            var atlas = dc.Fonts.Atlas(true, Size);
            double y = RenderBounds.Y;
            if (NewLook.On && first.Length > 0)
            {
                PageLook.Sheet(new LookBoard(dc, RenderBounds), RenderBounds.Width, RenderBounds.Height, PaperLook.Paper, null, 8, true);
                y += 3;
            }
            foreach (string line in new[] { first, second })
            {
                string text = line;
                double w = atlas.Measure(text, kern: true).Width;
                while (w > RenderBounds.Width && text.Length > 1)
                {
                    text = text[..^1];
                    w = atlas.Measure(text + "…", kern: true).Width;
                }
                if (text.Length < line.Length) text += "…";
                dc.DrawText(text, true, Size, NewLook.On ? GlTheme.Brush(PaperLook.Ink) : GlTheme.Paper, new Point(RenderBounds.X + Math.Max(0, (RenderBounds.Width - w) / 2), y));
                y += atlas.LineHeight;
            }
        }
    }
}
