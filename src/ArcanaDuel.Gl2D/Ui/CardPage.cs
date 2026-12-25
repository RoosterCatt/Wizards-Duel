using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The page with every card: a title, how many cards are shown, and the <see cref="CardBrowser"/>. A click on a card shows it large with its words beside it, a button
/// explains the signs. Back or Esc leaves the page. The Gl2D twin of the WPF <c>CardPage</c>, with the same events.
/// <para>Where the toolkit has no twin of what WPF uses: the large card (or the signs, or the minions' cards) lies over the page on a dark sheet that takes the keys
/// while it is up (the WPF page lets its <c>PreviewKeyDown</c> swallow them), and the card is enlarged through a <see cref="PartScale"/>.</para>
/// </summary>
public sealed class CardPage : ScreenPage
{
    private readonly CardBrowser _browser;
    private readonly int _level;
    private readonly int _others;
    private readonly ContentPack? _pack;
    private readonly TextBlock _count = PageParts.Label("", 18, Palette.Paper);
    private readonly Overlay _large;

    public event Action? Closed;
    /// <summary>A new deck of this school in the deck editor (user, 2026-12-05).</summary>
    public event Action<string?>? CreateDeckWanted;

    /// <param name="pack">Where the spells of the minions are, to say what they do.</param>
    public CardPage(IReadOnlyList<Spell> spells, int level, ContentPack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(spells);
        _pack = pack;
        _level = level;
        _others = spells.Count(s => s.Version is not null);
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        var back = new ActionButton("Back") { Focusable = false, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        back.Click += () => Closed?.Invoke();
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        var title = PageParts.Label("All cards", 28, Palette.Paper, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        _count.VerticalAlignment = VerticalAlignment.Center;
        _count.Margin = new Thickness(16, 7, 0, 0);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        head.Children.Add(back);
        head.Children.Add(menu);
        head.Children.Add(title);
        head.Children.Add(_count);
        var signs = new ActionButton("What the signs mean") { Focusable = false, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        signs.Click += ShowSigns;
        head.Children.Add(signs);
        var create = new ActionButton("Create deck")
        {
            Focusable = false, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "A new deck in the deck editor, for the school picked below, or else for your wizard's school.",
        };
        create.Click += () => CreateDeckWanted?.Invoke(_browser?.PickedSchools is { Count: 1 } one ? one.First() : null);
        head.Children.Add(create);
        BackButton = back;
        SignsButton = signs;
        CreateDeckButton = create;
        Grid.SetRow(head, 0);
        Body.Children.Add(head);

        _browser = new CardBrowser(spells, level) { Margin = new Thickness(20, 0, 10, 0) };
        _browser.FilterChanged += ShowCount;
        _browser.CardClicked += ShowLarge;
        _browser.CardRightClicked += ShowMinions;
        Grid.SetRow(_browser, 1);
        Body.Children.Add(_browser);
        ShowCount();

        if (NewLook.On)
        {
            // [new look] the page as it was drawn: the same parts on a page of 1920 x 1080
            Body.Children.Clear();
            Body.RowDefinitions.Clear();
            head.Children.Clear();
            _browser.Margin = _count.Margin = new Thickness(0);
            _count.Foreground = GlTheme.Brush(Paper.Ink);
            Body.Children.Add(PaperView.Of(p => DeckPages.AllCards(p, _browser, _count, () => Closed?.Invoke(), ShowSigns, () => CreateDeckWanted?.Invoke(_browser.PickedSchools is { Count: 1 } one ? one.First() : null)), out var made));
            (BackButton, SignsButton, CreateDeckButton) = (made.Buttons["Back"], made.Buttons["CardSigns"], made.Buttons["CreateDeck"]);
        }
        _large = new Overlay(this);
        Grid.SetRowSpan(_large, 2);
        Body.Children.Add(_large);
    }

    internal CardBrowser Browser => _browser;

    /// <summary>The Back, "What the signs mean" and "Create deck" boards of the page.</summary>
    public ActionButton BackButton { get; private set; }
    public ActionButton SignsButton { get; private set; }
    public ActionButton CreateDeckButton { get; private set; }

    /// <summary>The words about how many cards there are, as shown.</summary>
    public string Count => _count.Text;

    /// <summary>The page with the large card (or the signs, or the minions' cards) over it is up.</summary>
    public bool LargeShown => _large.Visibility == Visibility.Visible;

    /// <summary>The cards have the keys when the page opens.</summary>
    protected override Element FocusTarget => _browser;

    /// <summary>Esc where nobody listens to the menu: back.</summary>
    protected override void Leave() => Closed?.Invoke();

    private void ShowCount() => PageParts.Say(_count, _browser.Shown.Count == _browser.Total
        ? CardBrowser.CountText(_browser.Total) + (_others > 0 ? $", and {_others} other versions of them" : "")
        : $"{_browser.Shown.Count} of {CardBrowser.CountText(_browser.Total)}");

    // ---- one card, large ----

    internal void ShowLarge(Spell spell)
    {
        var info = CardText.For(spell);

        var card = new CardControl { IsHitTestVisible = false };
        card.Update(DisplayModels.Face(new CardView(0, spell, false, true), _level), selected: false);
        double scale = Math.Clamp(Math.Floor((RenderBounds.Height - 100) / CardControl.CardHeight * 4) / 4, 1, 2.5);   // quarters keep its lines sharp
        var big = new PartScale(card, PartScale.Fixed(scale)) { VerticalAlignment = VerticalAlignment.Center };

        var words = new StackPanel { Width = 400, Margin = new Thickness(32, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Line(info.Title, 32, bold: true, space: 6));
        if (_browser.VersionsOf(spell) is { Count: > 1 } versions)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 10) };
            foreach (var version in versions)
            {
                var pick = new PickButton($"Version {version.Letter}", 60, null) { On = version.Id == spell.Id };
                pick.Tapped += () => ShowLarge(version);
                row.Children.Add(pick);
            }
            words.Children.Add(row);
        }
        var school = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        school.Children.Add(CardBrowser.SchoolMark(info.SchoolId, 26));
        school.Children.Add(Line($"{Palette.SchoolName(info.SchoolId)} card, {info.CostWords}", 19, bold: false, space: 0));
        words.Children.Add(school);
        if (info.MadeOf is not null) words.Children.Add(Line(info.MadeOf, 19, bold: false, space: 10));
        words.Children.Add(Line(info.Kind, 19, bold: false, space: 4));
        foreach (var line in info.Lines) words.Children.Add(Line(line.Text, 21, bold: true, space: 5));
        if (_pack is not null)
            foreach (string own in spell.Summons.SelectMany(m => MinionText.OwnSpells(_pack, m)).Concat(spell.Effects.OfType<ShapeEffect>().SelectMany(s => MinionText.OwnSpells(_pack, s.Kind))).Distinct())
                words.Children.Add(Line(own, 16, bold: false, space: 3, colour: "#cfe0d8"));
        words.Children.Add(new Border { Height = 1.4, Background = GlTheme.Brush("#3a6e6f"), Margin = new Thickness(0, 10, 0, 12) });
        words.Children.Add(Line(info.Accuracy, 19, bold: false, space: 4));
        words.Children.Add(Line(info.AllowedInPvE ? "Allowed in PvE" : "Not allowed in PvE", 19, bold: false, space: 4));
        words.Children.Add(Line(
            !info.AllowedInPvP ? "Not allowed in PvP" : info.PvPLevel is not { } level ? "Allowed in PvP at any level"
                : level > _level ? $"Allowed in PvP only from level {level}, and you play at {_level}" : $"Allowed in PvP from level {level}",
            19, bold: false, space: 4));
        if (info.CopyLimit is not null) words.Children.Add(Line(info.CopyLimit, 19, bold: false, space: 4));
        if (info.Version is not null) words.Children.Add(Line("All its versions share their copies in a deck", 19, bold: false, space: 4));
        words.Children.Add(Line("Click or press Esc to go back to the cards.", 15, bold: false, space: 0, top: 18, colour: "#a9c1bd"));

        // A card with many words gets a wider place for them, so that all of it is in the window.
        for (double room = RenderBounds.Height - 80; words.Width < 640; words.Width += 60)
        {
            words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (words.DesiredSize.Height <= room) break;
        }

        var both = new StackPanel { Orientation = Orientation.Horizontal };
        both.Children.Add(big);
        both.Children.Add(words);
        _large.Show(new Border
        {
            Child = both, Background = GlTheme.Felt, BorderBrush = GlTheme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        });
    }

    /// <summary>What the minions of a card cast, as cards (right click). Nothing for a card without minions.</summary>
    internal void ShowMinions(Spell spell)
    {
        if (MinionSpells.Panel(spell.Summons, _level, cardScale: 1.0) is not { } panel) return;
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.VerticalAlignment = VerticalAlignment.Center;
        _large.Show(panel);
    }

    /// <summary>The list of signs. It is as wide as its words (the Lato of this game is wider than the font of the WPF page), so a window narrower than that shrinks it to fit.</summary>
    internal void ShowSigns() => _large.Show(NewLook.On
        ? PaperView.Of(p => EndPages.Signs(p, SignList.Examples, text => new SignText { Text = text, FontSize = 18, Colour = "#2a1b10", Width = 300 }, HideLarge))
        : new PartScale(new SignList(), PartScale.FitDown)
        { Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });

    internal void HideLarge() => _large.Hide();

    private static TextBlock Line(string text, double size, bool bold, double space, double top = 0, string? colour = null)
    {
        var line = PageParts.Label(text, size, colour ?? Palette.Paper, bold);
        line.Margin = new Thickness(0, top, 0, space);
        return line;
    }

    /// <summary>The dark sheet over the page with the large card, the signs or the minions' cards on it. A click takes it away; it takes the keys while it is up (Esc,
    /// Enter and Space take it away, every other key is swallowed so the list does not move behind it) and gives them back to the cards.</summary>
    private sealed class Overlay : Border
    {
        private readonly CardPage _page;
        private bool _wantKeys;

        public Overlay(CardPage page)
        {
            _page = page;
            Focusable = true;
            Background = GlTheme.Brush("#cc0d2527");
            Visibility = Visibility.Collapsed;
        }

        public void Show(Element content)
        {
            Child = content;
            Visibility = Visibility.Visible;
            _wantKeys = true;
            if (OwnerHost is { } host)
            {
                host.SetFocus(this);
                _wantKeys = false;
                host.InvalidateLayout();
            }
        }

        public void Hide()
        {
            bool was = Visibility == Visibility.Visible;
            Visibility = Visibility.Collapsed;
            Child = null;
            _wantKeys = false;
            if (!was) return;
            if (OwnerHost is { } host)
            {
                if (IsFocused) host.SetFocus(_page._browser);
                host.InvalidateLayout();
            }
        }

        public override void OnRender(DrawingContext dc)
        {
            if (_wantKeys && OwnerHost is { } host)
            {
                _wantKeys = false;
                host.SetFocus(this);
            }
            base.OnRender(dc);
        }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left) return;
            Hide();
            e.Handled = true;
        }

        public override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key is Key.Escape or Key.Enter or Key.Space) Hide();
            e.Handled = true;       // the list does not move behind a large card
        }
    }
}
