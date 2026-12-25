using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The page with every card: a title, how many cards are shown, and the <see cref="CardBrowser"/>. A click on a card
/// shows it large with its words beside it, a button explains the signs. Back or Esc leaves the page.</summary>
internal sealed class CardPage : Grid
{
    private readonly CardBrowser _browser;
    private readonly int _level;
    private readonly int _others;
    private readonly ContentPack? _pack;
    private readonly TextBlock _count = Theme.Label("", 18, Theme.Body, Palette.Paper);
    private readonly Border _large = new()
    {
        Background = Theme.Brush("#cc0d2527"), Visibility = Visibility.Collapsed, Cursor = Cursors.Hand,
    };

    public event Action? Closed;
    /// <summary>A new deck of this school in the deck editor (user, 2026-12-05).</summary>
    public event Action<string?>? CreateDeckWanted;

    /// <param name="pack">Where the spells of the minions are, to say what they do.</param>
    public CardPage(IReadOnlyList<Spell> spells, int level, ContentPack? pack = null)
    {
        _pack = pack;
        _level = level;
        ArgumentNullException.ThrowIfNull(spells);
        _others = spells.Count(s => s.Version is not null);
        Background = Sketch.Felt;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var back = new ActionButton("Back") { Focusable = false, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        back.Click += (_, _) => Closed?.Invoke();
        var title = Theme.Label("All cards", 28, Theme.Heading, Palette.Paper, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        _count.VerticalAlignment = VerticalAlignment.Center;
        _count.Margin = new Thickness(16, 7, 0, 0);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        head.Children.Add(back);
        head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(title);
        head.Children.Add(_count);
        var signs = new ActionButton("What the signs mean") { Focusable = false, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        signs.Click += (_, _) => ShowSigns();
        head.Children.Add(signs);
        var create = new ActionButton("Create deck") { Focusable = false, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "A new deck in the deck editor, for the school picked below, or else for your wizard's school." };
        create.Click += (_, _) => CreateDeckWanted?.Invoke(_browser?.PickedSchools is { Count: 1 } one ? one.First() : null);
        System.Windows.Automation.AutomationProperties.SetAutomationId(create, "CreateDeck");
        head.Children.Add(create);
        Children.Add(head);

        _browser = new CardBrowser(spells, level) { Margin = new Thickness(20, 0, 10, 0) };
        _browser.FilterChanged += ShowCount;
        _browser.CardClicked += ShowLarge;
        _browser.CardRightClicked += ShowMinions;
        SetRow(_browser, 1);
        Children.Add(_browser);
        ShowCount();

        if (NewLook.On)
        {
            // [new look] the page as it was drawn: the same parts on a page of 1920 x 1080
            Children.Clear();
            _count.HorizontalAlignment = HorizontalAlignment.Left;
            head.Children.Clear();
            _browser.Margin = _count.Margin = new Thickness(0);
            _count.Foreground = Theme.Brush(Paper.Ink);
            Children.Add(PaperView.Of(p => DeckPages.AllCards(p, _browser, _count, () => Closed?.Invoke(), ShowSigns, () => CreateDeckWanted?.Invoke(_browser.PickedSchools is { Count: 1 } one ? one.First() : null))));
            RowDefinitions.Clear();
        }
        SetRowSpan(_large, 2);
        _large.MouseLeftButtonDown += (_, e) => { HideLarge(); e.Handled = true; };
        Children.Add(_large);

        Loaded += (_, _) => _browser.Focus();   // so the keys work at once
        PreviewKeyDown += OnKey;
    }

    internal CardBrowser Browser => _browser;

    private void ShowCount() => _count.Text = _browser.Shown.Count == _browser.Total
        ? CardBrowser.CountText(_browser.Total) + (_others > 0 ? $", and {_others} other versions of them" : "")
        : $"{_browser.Shown.Count} of {CardBrowser.CountText(_browser.Total)}";

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool large = _large.Visibility == Visibility.Visible;
        if (large && e.Key is Key.Escape or Key.Enter or Key.Space) HideLarge();
        else if (e.Key == Key.Escape) { if (!PageParts.GoToMenu(this)) Closed?.Invoke(); }
        else if (!large || e.Key == Key.System) return;
        e.Handled = true;   // the list does not move behind a large card
    }

    // ---- one card, large ----

    internal void ShowLarge(Spell spell)
    {
        var info = CardText.For(spell);

        var card = new CardControl { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
        card.Update(DisplayModels.Face(new CardView(0, spell, false, true), _level), selected: false);
        double scale = Math.Clamp(Math.Floor((ActualHeight - 100) / CardControl.CardHeight * 4) / 4, 1, 2.5);   // quarters keep its lines sharp
        card.LayoutTransform = new ScaleTransform(scale, scale);

        var words = new StackPanel { Width = 400, Margin = new Thickness(32, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Line(info.Title, 32, Theme.Heading, bold: true, space: 6));
        if (_browser.VersionsOf(spell) is { Count: > 1 } versions)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 10) };
            foreach (var version in versions)
            {
                var pick = new StartScreen.PickButton($"Version {version.Letter}", 60, null) { On = version.Id == spell.Id };
                pick.Tapped += () => ShowLarge(version);
                row.Children.Add(pick);
            }
            words.Children.Add(row);
        }
        var school = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        school.Children.Add(CardBrowser.SchoolMark(info.SchoolId, 26));
        school.Children.Add(Line($"{Palette.SchoolName(info.SchoolId)} card, {info.CostWords}", 19, Theme.Body, bold: false, space: 0));
        words.Children.Add(school);
        if (info.MadeOf is not null) words.Children.Add(Line(info.MadeOf, 19, Theme.Body, bold: false, space: 10));
        words.Children.Add(Line(info.Kind, 19, Theme.Body, bold: false, space: 4));
        foreach (var line in info.Lines) words.Children.Add(Line(line.Text, 21, Theme.Body, bold: true, space: 5));
        if (_pack is not null)
            foreach (string own in spell.Summons.SelectMany(m => MinionText.OwnSpells(_pack, m)).Concat(spell.Effects.OfType<ShapeEffect>().SelectMany(s => MinionText.OwnSpells(_pack, s.Kind))).Distinct())
                words.Children.Add(Line(own, 16, Theme.Body, bold: false, space: 3, colour: "#cfe0d8"));
        words.Children.Add(new Border { Height = 1.4, Background = Theme.Brush("#3a6e6f"), Margin = new Thickness(0, 10, 0, 12) });
        words.Children.Add(Line(info.Accuracy, 19, Theme.Body, bold: false, space: 4));
        words.Children.Add(Line(info.AllowedInPvE ? "Allowed in PvE" : "Not allowed in PvE", 19, Theme.Body, bold: false, space: 4));
        words.Children.Add(Line(
            !info.AllowedInPvP ? "Not allowed in PvP" : info.PvPLevel is not { } level ? "Allowed in PvP at any level"
                : level > _level ? $"Allowed in PvP only from level {level}, and you play at {_level}" : $"Allowed in PvP from level {level}",
            19, Theme.Body, bold: false, space: 4));
        if (info.CopyLimit is not null) words.Children.Add(Line(info.CopyLimit, 19, Theme.Body, bold: false, space: 4));
        if (info.Version is not null) words.Children.Add(Line("All its versions share their copies in a deck", 19, Theme.Body, bold: false, space: 4));
        words.Children.Add(Line("Click or press Esc to go back to the cards.", 15, Theme.Body, bold: false, space: 0, top: 18, colour: "#a9c1bd"));

        // A card with many words gets a wider place for them, so that all of it is in the window.
        for (double room = ActualHeight - 80; words.Width < 640; words.Width += 60)
        {
            words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (words.DesiredSize.Height <= room) break;
        }

        var both = new StackPanel { Orientation = Orientation.Horizontal };
        both.Children.Add(card);
        both.Children.Add(words);
        _large.Child = new Border
        {
            Child = both, Background = Theme.Felt, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        _large.Visibility = Visibility.Visible;
    }

    /// <summary>What the minions of a card cast, as cards (right click). Nothing for a card without minions.</summary>
    internal void ShowMinions(Spell spell)
    {
        if (MinionSpells.Panel(spell.Summons, _level, cardScale: 1.0) is not { } panel) return;
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.VerticalAlignment = VerticalAlignment.Center;
        _large.Child = panel;
        _large.Visibility = Visibility.Visible;
    }

    internal void ShowSigns()
    {
        _large.Child = NewLook.On
            ? PaperView.Of(p => EndPages.Signs(p, SignList.Examples, text => new SignText { Text = text, FontSize = 18, Colour = "#2a1b10", Width = 300 }, HideLarge))
            : new SignList();
        _large.Visibility = Visibility.Visible;
    }

    private void HideLarge()
    {
        _large.Visibility = Visibility.Collapsed;
        _large.Child = null;
    }


    private static TextBlock Line(string text, double size, FontFamily font, bool bold, double space, double top = 0, string? colour = null)
    {
        var line = Theme.Label(text, size, font, colour ?? Palette.Paper, bold);
        line.Margin = new Thickness(0, top, 0, space);
        return line;
    }
}
