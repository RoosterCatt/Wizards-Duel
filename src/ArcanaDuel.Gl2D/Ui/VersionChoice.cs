using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>All versions of one card side by side, over whatever is behind. The owner says what a click does. A click beside the cards closes it.
/// The Gl2D twin of the WPF <c>VersionChoice</c>: the overlay fills the cell it is put in and dims what is behind (<c>#cc0d2527</c>); the felt panel with the title, the words
/// and the cards stands in its middle, the cards as large as there is room for, in quarters. Left click on a card: <see cref="Picked"/>; right click: <see cref="RightPicked"/>.
/// A long <see cref="Words"/> line that wraps is left-aligned (the toolkit's text has no centring).</summary>
public sealed class VersionChoice : Border
{
    private readonly TextBlock title = new() { FontSize = 26, FontWeight = FontWeight.Bold, Foreground = GlTheme.Paper, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock words = new() { FontSize = 17, Foreground = GlTheme.Paper, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) };
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly PartScale scaled;
    private readonly List<Place> places = new();
    private double scale = 1;

    public event Action<Spell>? Picked;
    public event Action<Spell>? RightPicked;

    public VersionChoice()
    {
        Background = GlTheme.Brush("#cc0d2527");
        Visibility = Visibility.Collapsed;
        scaled = new PartScale(row, (_, _) => scale) { HorizontalAlignment = HorizontalAlignment.Center };
        var all = new StackPanel();
        foreach (var part in new Element[] { title, words, scaled }) all.Children.Add(part);
        if (NewLook.On)          // big letters and the cards in the air: a click beside a card closes it
        {
            title.FontSize = 56;
            words.FontSize = 20;
            Background = GlTheme.Brush("#cc0d2527");
            all.Children.Add(new TextBlock { Text = "Click beside the cards to go back.", FontSize = 17, Foreground = GlTheme.Paper, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) });
            Child = new Border { Child = all, Padding = new Thickness(10, 0, 10, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return;
        }
        Child = new Sink
        {
            Child = all, Background = GlTheme.Felt, BorderBrush = GlTheme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(22),
            Padding = new Thickness(26, 18, 26, 30), Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public bool IsOpen => Visibility == Visibility.Visible;
    internal IReadOnlyList<Spell> Shown => places.Select(p => p.Spell).ToArray();
    internal string? BadgeOn(Spell spell) => places.First(p => p.Spell.Id == spell.Id).Badge;
    internal string Title => title.Text;
    internal string Words { get => words.Text; set { words.Text = value; OwnerHost?.InvalidateLayout(); } }

    /// <summary>The scale the cards are drawn at now (0.75 to 2, in quarters), as of the last layout.</summary>
    internal double CardScale => scale;

    /// <summary>The cards of one place, for a test or a film.</summary>
    internal CardControl CardAt(int index) => places[index].Card;

    public void Open(IReadOnlyList<Spell> versions, string title, string words, int level)
    {
        ArgumentNullException.ThrowIfNull(versions);
        (this.title.Text, this.words.Text) = (title, words);
        Clear();
        foreach (var spell in versions)
        {
            var place = new Place(spell, level);
            place.Left += () => Pick(spell);
            place.Right += () => RightPicked?.Invoke(spell);
            places.Add(place);
            row.Children.Add(place);
        }
        Visibility = Visibility.Visible;
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>As WPF's: the click that is made on a card (the owner's keys use it too).</summary>
    internal void Pick(Spell spell) => Picked?.Invoke(spell);

    public void Close()
    {
        Visibility = Visibility.Collapsed;
        Clear();
        OwnerHost?.InvalidateLayout();
    }

    private void Clear()
    {
        row.Children.Clear();
        places.Clear();
    }

    public void SetBadges(Func<Spell, string?> badge)
    {
        ArgumentNullException.ThrowIfNull(badge);
        foreach (var place in places) place.Badge = badge(place.Spell);
    }

    /// <summary>A click beside the panel closes it.</summary>
    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button is not (MouseButton.Left or MouseButton.Right)) return;
        Close();
        e.Handled = true;
    }

    /// <summary>As large as there is room for, in quarters: they keep the lines of a card sharp.</summary>
    protected override Size MeasureOverride(Size available)
    {
        Fit(available);
        return base.MeasureOverride(available);
    }

    /// <summary>A grid may measure its star rows without a height: the room is known only here.</summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        double before = scale;
        Fit(finalSize);
        if (scale != before) base.MeasureOverride(finalSize);
        return base.ArrangeOverride(finalSize);
    }

    private void Fit(Size room)
    {
        if (places.Count == 0 || double.IsInfinity(room.Width) || double.IsInfinity(room.Height) || room.Width <= 0) return;
        double most = Math.Min((room.Width - 90) / places.Count / (CardControl.CardWidth + 24), (room.Height - (NewLook.On ? 210 : 170)) / (CardControl.CardHeight + 18));
        scale = Math.Clamp(Math.Floor(most * 4) / 4, 0.75, 2);
    }

    /// <summary>The panel takes the clicks that are beside a card but not beside the panel.</summary>
    private sealed class Sink : Border
    {
        public override void OnMouseDown(MouseButtonEventArgs e) => e.Handled = true;
        public override void OnMouseUp(MouseButtonEventArgs e) => e.Handled = true;
    }

    /// <summary>One version. The card takes no mouse itself, its own clicks mean a hand.</summary>
    private sealed class Place : Element
    {
        private readonly TextBlock badgeText = new() { FontSize = 14, FontWeight = FontWeight.Bold, Foreground = GlTheme.Paper };
        private readonly Border badge;
        /// <summary>The ring that shows under the mouse: 2 wide, from 1 to 3 outside the card. Over it, for a card of the new look has a pale edge of its own there.</summary>
        private readonly Border ring = new()
        {
            BorderBrush = GlTheme.Paper, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), IsHitTestVisible = false, Visibility = Visibility.Hidden,
        };

        public Place(Spell spell, int level)
        {
            Spell = spell;
            (Width, Height, Margin) = (CardControl.CardWidth, CardControl.CardHeight, new Thickness(12, 0, 12, 12));
            Card = new CardControl { IsHitTestVisible = false };
            Card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
            ToolTip = Card.ToolTip;
            badge = new Border
            {
                Child = badgeText, Background = GlTheme.FeltDeep, BorderBrush = GlTheme.Paper, BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(11),
                Padding = new Thickness(9, 0, 9, 2), IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            };
            AddChild(Card);
            AddChild(ring);
            AddChild(badge);
        }

        public Spell Spell { get; }
        public CardControl Card { get; }

        public event Action? Left, Right;

        public string? Badge
        {
            get => badge.Visibility == Visibility.Visible ? badgeText.Text : null;
            set
            {
                (badgeText.Text, badge.Visibility) = (value ?? "", string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible);
                OwnerHost?.InvalidateLayout();
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            Card.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
            badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            ring.Measure(new Size(CardControl.CardWidth + 6, CardControl.CardHeight + 6));
            return new Size(CardControl.CardWidth, CardControl.CardHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var b = RenderBounds;
            Card.Arrange(b);
            ring.Arrange(new Rect(b.X - 3, b.Y - 3, b.Width + 6, b.Height + 6));
            var d = badge.DesiredSize;
            badge.Arrange(new Rect(b.X + (b.Width - d.Width) / 2, b.Bottom + 14 - d.Height, d.Width, d.Height));       // the bottom edge 14 under the card's
            return finalSize;
        }

        public override void OnMouseEnter(MouseEventArgs e) => ring.Visibility = Visibility.Visible;
        public override void OnMouseLeave(MouseEventArgs e) => ring.Visibility = Visibility.Hidden;

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button == MouseButton.Left) Left?.Invoke();
            else if (e.Button == MouseButton.Right) Right?.Invoke();
            else return;
            e.Handled = true;
        }
    }
}
