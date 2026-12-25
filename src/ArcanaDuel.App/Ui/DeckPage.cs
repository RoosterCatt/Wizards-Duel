using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The decks of one school: the player's own and the ready-made ones on the left, the cards of the picked deck beside them.
/// A click on a deck picks it, so the gold one is always the one that is played. A ready-made deck is changed by making a copy.</summary>
internal sealed class DeckPage : Grid
{
    private const double ListWidth = 340;

    private readonly DeckBook _book;
    private readonly ContentPack _pack;
    private readonly Dictionary<string, Spell> _spells;
    private readonly List<(string School, StartScreen.PickButton Pick)> _schools = new();
    private readonly StackPanel _list = new();
    private readonly Grid _view = new() { Margin = new Thickness(16, 0, 10, 0) };
    private string _school;
    private readonly int _level;

    public event Action? Closed;
    /// <summary>The player wants to change this deck, one of their own.</summary>
    public event Action<Deck>? ChangeWanted;
    /// <summary>The player wants the gearsets of this school (<see cref="GearSetPage"/>).</summary>
    public event Action<string>? GearSetsWanted;

    /// <param name="level">The level the player duels at: it says which cards PvP allows.</param>
    public DeckPage(DeckBook book, ContentPack pack, string school, int level)
    {
        _level = level;
        _book = book ?? throw new ArgumentNullException(nameof(book));
        _pack = pack ?? throw new ArgumentNullException(nameof(pack));
        _spells = pack.Spells.ToDictionary(s => s.Id);
        _school = school;
        Background = Sketch.Felt;
        if (NewLook.On)
        {
            Show();
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            return;
        }
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ListWidth + 30) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var back = PageParts.Button("Back", "Back", () => Closed?.Invoke());
        back.Margin = new Thickness(0, 0, 18, 0);
        var title = PageParts.Text("Decks", 28, Palette.Paper, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(0, 0, 24, 0);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 10) };
        head.Children.Add(back);
        head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(title);
        foreach (string s in Palette.SchoolOrder)
        {
            var pick = CardBrowser.SchoolPick(s);
            pick.Tapped += () => { _school = s; Show(); };
            AutomationProperties.SetAutomationId(pick, $"Decks{Palette.SchoolName(s)}");
            _schools.Add((s, pick));
            head.Children.Add(pick);
        }
        head.Children.Add(PageParts.Button("Gearsets", "GearSets", () => GearSetsWanted?.Invoke(_school)).With(b =>
        {
            b.Margin = new Thickness(18, 0, 0, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.ToolTip = "What your wizards wear in duels.";
        }));
        SetColumnSpan(head, 2);
        Children.Add(head);

        var scroll = PageParts.Scroll(_list, VerticalAlignment.Top);
        scroll.Margin = new Thickness(12, 0, 0, 8);
        SetRow(scroll, 1);
        Children.Add(scroll);
        SetRow(_view, 1);
        SetColumn(_view, 1);
        Children.Add(_view);

        Show();
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    internal Deck Picked => _book.Chosen(_school);

    // ---- [new look] the page as it was drawn: DeckPages, for both versions ----

    private bool _sure;             // Delete was clicked once
    private double _at;             // how far the list of decks is scrolled

    private void Lay()
    {
        if (IsKeyboardFocusWithin) Focus();
        Children.Clear();
        var deck = Picked;
        var spells = deck.Cards.Concat(deck.SideCards).Select(c => c.SpellId).Distinct().Select(id => _spells[id]).ToArray();
        var cards = spells.Length == 0 ? null : new CardBrowser(spells, _level, filters: false) { BadgeOf = s => "x" + Badge(deck, s), CountWords = n => n == 1 ? "1 card" : $"{n} different cards" };
        void Again(Action what) { what(); Show(); }
        Children.Add(PaperView.Of(p => DeckPages.Decks(p, new(_book, _pack, _school, _level, Size, Groups(deck), cards, _sure, _at),
            new(() => Closed?.Invoke(), s => Again(() => (_school, _at) = (s, 0)), () => GearSetsWanted?.Invoke(_school), d => Again(() => _book.Choose(d)),
                () => Change(_book.Create(_school, $"My {Palette.SchoolName(_school)} deck")), () => Change(deck), () => Change(_book.Copy(deck)),
                () => { if (_sure) Again(() => _book.Delete(deck)); else { _sure = true; Lay(); } }, at => _at = at))));
    }

    private void Show()
    {
        if (NewLook.On)
        {
            _sure = false;
            Lay();
            return;
        }
        foreach (var (school, pick) in _schools) pick.On = school == _school;
        ShowList();
        ShowDeck();
    }

    // ---- the list ----

    private void ShowList()
    {
        _list.Children.Clear();
        _list.Width = ListWidth;
        var picked = Picked;

        var own = _book.Own(_school);
        _list.Children.Add(PageParts.Text("Your decks", 18, Palette.Paper, 6, bold: true));
        foreach (var deck in own) _list.Children.Add(Row(deck, picked));
        if (own.Count == 0)
            _list.Children.Add(PageParts.Text($"None for {Palette.SchoolName(_school)} yet. Start with an empty one, or copy a ready-made deck and change it.", 15, bottom: 8));
        var make = PageParts.Button("New deck", "NewDeck", () => Change(_book.Create(_school, $"My {Palette.SchoolName(_school)} deck")));
        make.HorizontalAlignment = HorizontalAlignment.Left;
        make.Margin = new Thickness(0, 2, 0, 18);
        _list.Children.Add(make);

        _list.Children.Add(PageParts.Text("Ready-made decks", 18, Palette.Paper, 6, bold: true));
        foreach (var deck in _book.Ready(_school)) _list.Children.Add(Row(deck, picked));
    }

    private DeckRow Row(Deck deck, Deck picked)
    {
        bool on = deck.Id == picked.Id;
        var words = new StackPanel();
        var name = PageParts.Text(deck.Name, 16, on ? Sketch.Letters : Sketch.LettersDim, bold: true);      // with the larger text, as many rows as before fit at 720
        Sketch.OnBoard(name);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (NewLook.On) (name.MayBeCut, name.FontSize, name.Effect) = (true, 20, null);
        words.Children.Add(name);
        words.Children.Add(PageParts.Text(Size(deck), 12.5, on ? "#fff6d0" : "#d9cfa8"));
        var row = new DeckRow
        {
            Deck = deck, Child = words, Background = Sketch.Board(on, false).Wood, BorderBrush = Sketch.Board(on, false).Rim,
            BorderThickness = new Thickness(on ? 3 : 2.4), CornerRadius = new CornerRadius(5), Padding = NewLook.On ? new Thickness(24, 8, 18, 10) : new Thickness(14, 5, 14, 7), Margin = new Thickness(0, 0, 0, 7),
        };
        AutomationProperties.SetName(row, deck.Name);
        row.Tapped += () => { _book.Choose(deck); Show(); };
        return row;
    }

    internal sealed class DeckRow : StartScreen.Tappable
    {
        public required Deck Deck { get; init; }
    }

    internal static string Size(Deck deck)
    {
        int cards = DeckRules.Count(deck, false), treasure = DeckRules.Count(deck, true);
        return treasure == 0 ? PageParts.Count(cards, "card") : $"{PageParts.Count(cards, "card")}, {PageParts.Count(treasure, "treasure card")}";
    }

    // ---- the picked deck ----

    private void ShowDeck()
    {
        var deck = Picked;
        bool own = _book.IsOwn(deck);
        _view.Children.Clear();
        _view.RowDefinitions.Clear();
        _view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _view.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var change = own
            ? PageParts.Button("Change this deck", "ChangeDeck", () => Change(deck), primary: true)
            : PageParts.Button("Copy and change", "CopyDeck", () => Change(_book.Copy(deck)), primary: true);
        buttons.Children.Add(change);
        if (own)
        {
            var copy = PageParts.Button("Copy", "CopyDeck", () => Change(_book.Copy(deck)));
            copy.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(copy);
            bool sure = false;
            ActionButton? delete = null;
            delete = PageParts.Button("Delete", "DeleteDeck", () =>
            {
                if (!sure) { sure = true; delete!.Content = "Really delete it?"; return; }
                _book.Delete(deck);
                Show();
            });
            delete.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(delete);
        }

        var words = new StackPanel { Margin = new Thickness(0, 0, 16, 8) };
        words.Children.Add(PageParts.Text(deck.Name, 26, Palette.Paper, 2, bold: true));
        if (deck.About is { } about) words.Children.Add(PageParts.Text(about, 17, Palette.Paper, 3));
        words.Children.Add(PageParts.Text(Groups(deck), 15, bottom: 2));
        words.Children.Add(PvPWords(_pack, deck, _level));
        if (!_book.IsSaved) words.Children.Add(PageParts.Text("Your decks could not be saved on this computer.", 15, PageParts.Bad));
        var head = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        head.Children.Add(buttons);
        head.Children.Add(words);
        _view.Children.Add(head);

        var spells = deck.Cards.Concat(deck.SideCards).Select(c => c.SpellId).Distinct().Select(id => _spells[id]).ToArray();
        FrameworkElement cards = spells.Length > 0
            ? new CardBrowser(spells, _level, filters: false) { BadgeOf = s => Badge(deck, s), CountWords = n => n == 1 ? "1 card" : $"{n} different cards" }
            : Empty();
        SetRow(cards, 1);
        _view.Children.Add(cards);
    }

    private static TextBlock Empty()
    {
        var empty = PageParts.Text("There are no cards in this deck yet.", 20, Palette.Paper);
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        empty.VerticalAlignment = VerticalAlignment.Center;
        return empty;
    }

    private void Change(Deck deck)
    {
        _book.Choose(deck);
        ChangeWanted?.Invoke(deck);
    }

    private static string Badge(Deck deck, Spell spell)
    {
        int main = DeckRules.Copies(deck, spell.Id, false), side = DeckRules.Copies(deck, spell.Id, true);
        return (main, side) switch
        {
            (_, 0) => $"{main}",
            (0, _) => $"{side} treasure",
            _ => $"{main} and {side} treasure",
        };
    }

    /// <summary>"9 attacks, 2 heals, 4 blades and traps": what the main deck is made of.</summary>
    internal string Groups(Deck deck)
    {
        var counts = deck.Cards.GroupBy(c => CardFilter.GroupOf(_spells[c.SpellId])).OrderBy(g => g.Key).Select(g => (g.Key, Cards: g.Sum(c => c.Copies)));
        return string.Join(", ", counts.Select(c => c.Key switch
        {
            CardGroup.Attack => PageParts.Count(c.Cards, "attack"),
            CardGroup.Heal => PageParts.Count(c.Cards, "heal"),
            CardGroup.BladeOrTrap => c.Cards == 1 ? "1 blade or trap" : $"{c.Cards} blades and traps",
            CardGroup.Shield => PageParts.Count(c.Cards, "shield"),
            CardGroup.Enchant => PageParts.Count(c.Cards, "enchant"),
            _ => $"{c.Cards} other",
        }));
    }

    /// <summary>Which of the cards are left out in PvP, and why.</summary>
    internal static TextBlock PvPWords(ContentPack pack, Deck deck, int level)
    {
        if (deck.Cards.Count + deck.SideCards.Count == 0) return PageParts.Text("", 15);
        return DeckRules.LeftOutInPvP(pack, deck, level) is { } why
            ? PageParts.Text(why, 15, why.Contains("leaves them out", StringComparison.Ordinal) ? PageParts.Bad : Palette.Paper)
            : PageParts.Text($"Every card may be used in PvP at level {level}.", 15);
    }
}
