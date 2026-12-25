using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>All versions of one card side by side, over whatever is behind. The owner says what a click does. A click beside the cards closes it.</summary>
internal sealed class VersionChoice : Border
{
    private readonly TextBlock _title = Theme.Label("", 26, Theme.Heading, Palette.Paper, bold: true);
    private readonly TextBlock _words = Theme.Label("", 17, Theme.Body, Palette.Paper);
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<Place> _places = new();

    public event Action<Spell>? Picked;
    public event Action<Spell>? RightPicked;

    public VersionChoice()
    {
        Background = Theme.Brush("#cc0d2527");
        Visibility = Visibility.Collapsed;
        MouseLeftButtonDown += (_, e) => { Close(); e.Handled = true; };
        MouseRightButtonDown += (_, e) => { Close(); e.Handled = true; };
        _title.HorizontalAlignment = _words.HorizontalAlignment = HorizontalAlignment.Center;
        _title.Margin = new Thickness(0, 0, 0, 4);
        _words.Margin = new Thickness(0, 0, 0, 16);
        _words.TextAlignment = TextAlignment.Center;
        var all = new StackPanel();
        foreach (var part in new UIElement[] { _title, _words, _row }) all.Children.Add(part);
        var panel = new Border
        {
            Child = all, Background = Theme.Felt, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(22),
            Padding = new Thickness(26, 18, 26, 30), Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        if (NewLook.On)          // big letters and the cards in the air: a click beside a card closes it
        {
            _title.FontSize = 56;
            _words.FontSize = 20;
            (panel.Background, panel.BorderThickness, panel.Padding) = (null, new Thickness(0), new Thickness(10, 0, 10, 0));
            Background = Theme.Brush("#cc0d2527");
            all.Children.Add(Theme.Label("Click beside the cards to go back.", 17, Theme.Body, Palette.Paper).With(t => (t.HorizontalAlignment, t.Margin) = (HorizontalAlignment.Center, new Thickness(0, 14, 0, 0))));
            Child = panel;
            SizeChanged += (_, _) => Fit();
            return;
        }
        panel.MouseLeftButtonDown += (_, e) => e.Handled = true;       // beside a card, but not beside the panel
        panel.MouseRightButtonDown += (_, e) => e.Handled = true;
        Child = panel;
        SizeChanged += (_, _) => Fit();
    }

    internal bool IsOpen => Visibility == Visibility.Visible;
    internal IReadOnlyList<Spell> Shown => _places.Select(p => p.Spell).ToArray();
    internal string? BadgeOn(Spell spell) => _places.First(p => p.Spell.Id == spell.Id).Badge;
    internal string Title => _title.Text;
    internal string Words { get => _words.Text; set => _words.Text = value; }

    public void Open(IReadOnlyList<Spell> versions, string title, string words, int level)
    {
        (_title.Text, _words.Text) = (title, words);
        _row.Children.Clear();
        _places.Clear();
        foreach (var spell in versions)
        {
            var place = new Place(spell, level);
            place.MouseLeftButtonDown += (_, e) => { e.Handled = true; Pick(spell); };
            place.MouseRightButtonDown += (_, e) => { e.Handled = true; RightPicked?.Invoke(spell); };
            _places.Add(place);
            _row.Children.Add(place);
        }
        Visibility = Visibility.Visible;
        Fit();
    }

    internal void Pick(Spell spell) => Picked?.Invoke(spell);

    public void Close()
    {
        Visibility = Visibility.Collapsed;
        _row.Children.Clear();
        _places.Clear();
    }

    public void SetBadges(Func<Spell, string?> badge)
    {
        foreach (var place in _places) place.Badge = badge(place.Spell);
    }

    /// <summary>As large as there is room for, in quarters: they keep the lines of a card sharp.</summary>
    private void Fit()
    {
        if (_places.Count == 0 || ActualWidth <= 0) return;
        double most = Math.Min((ActualWidth - 90) / _places.Count / (CardControl.CardWidth + 24), (ActualHeight - (NewLook.On ? 210 : 170)) / (CardControl.CardHeight + 18));
        double scale = Math.Clamp(Math.Floor(most * 4) / 4, 0.75, 2);
        _row.LayoutTransform = new ScaleTransform(scale, scale);
    }

    /// <summary>One version. The card takes no mouse itself, its own clicks mean a hand.</summary>
    private sealed class Place : Grid
    {
        private readonly TextBlock _badgeText = Theme.Label("", 14, Theme.Heading, Palette.Paper, bold: true);
        private readonly Border _badge;

        public Place(Spell spell, int level)
        {
            Spell = spell;
            (Width, Height, Margin) = (CardControl.CardWidth, CardControl.CardHeight, new Thickness(12, 0, 12, 12));
            (Background, Cursor) = (Brushes.Transparent, Cursors.Hand);
            var card = new CardControl { IsHitTestVisible = false };
            card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
            ToolTip = card.ToolTip;
            var hover = new Border
            {
                BorderBrush = Theme.Paper, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Margin = new Thickness(-3), IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            };
            _badge = new Border
            {
                Child = _badgeText, Background = Theme.FeltDeep, BorderBrush = Theme.Paper, BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(11),
                Padding = new Thickness(9, 0, 9, 2), Margin = new Thickness(0, 0, 0, -14), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            };
            Children.Add(card);
            Children.Add(hover);
            Children.Add(_badge);
            MouseEnter += (_, _) => hover.Visibility = Visibility.Visible;
            MouseLeave += (_, _) => hover.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(this, $"Version{spell.Letter}");
        }

        public Spell Spell { get; }

        public string? Badge
        {
            get => _badge.Visibility == Visibility.Visible ? _badgeText.Text : null;
            set => (_badgeText.Text, _badge.Visibility) = (value ?? "", string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible);
        }
    }
}
