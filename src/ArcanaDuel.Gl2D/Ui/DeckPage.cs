using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The decks of one school: the player's own and the ready-made ones on the left, the cards of the picked deck beside them. A click on a deck picks it, so the gold one
/// is always the one that is played. A ready-made deck is changed by making a copy. The Gl2D twin of the WPF <c>DeckPage</c>, with the same events.
/// <para>Where the toolkit has no twin of what WPF uses: the automation ids are gone (a test finds a board by its words or its place); a name that is too long is cut with
/// dots by <see cref="Trimmed"/> (the toolkit's text has no trimming); the cards of the picked deck are the <see cref="CardBrowser"/> without its filters, as in WPF. Esc and the
/// Menu board go to the main screen (<see cref="ScreenPage.MenuWanted"/>); a page shown alone closes on Esc.</para>
/// </summary>
public sealed class DeckPage : ScreenPage
{
    private const double ListWidth = 340;

    private readonly DeckBook _book;
    private readonly ContentPack _pack;
    private readonly Dictionary<string, Spell> _spells;
    private readonly List<(string School, PickButton Pick)> _schools = new();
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
        if (NewLook.On)
        {
            Show();
            return;
        }
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        Body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(ListWidth + 30)));
        Body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        _view.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        _view.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        BackButton = PageParts.Button("Back", () => Closed?.Invoke());
        BackButton.Margin = new Thickness(0, 0, 18, 0);
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        var title = PageParts.Text("Decks", 28, Palette.Paper, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(0, 0, 24, 0);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 10) };
        head.Children.Add(BackButton);
        head.Children.Add(menu);
        head.Children.Add(title);
        foreach (string s in Palette.SchoolOrder)
        {
            var pick = CardBrowser.SchoolPick(s);
            pick.Tapped += () => { _school = s; Show(); };
            _schools.Add((s, pick));
            head.Children.Add(pick);
        }
        GearSetsButton = PageParts.Button("Gearsets", () => GearSetsWanted?.Invoke(_school));
        GearSetsButton.Margin = new Thickness(18, 0, 0, 0);
        GearSetsButton.VerticalAlignment = VerticalAlignment.Center;
        GearSetsButton.ToolTip = "What your wizards wear in duels.";
        head.Children.Add(GearSetsButton);
        Grid.SetColumnSpan(head, 2);
        Body.Children.Add(head);

        var scroll = PageParts.Scroll(_list, VerticalAlignment.Top);
        scroll.Margin = new Thickness(12, 0, 0, 8);
        Grid.SetRow(scroll, 1);
        Body.Children.Add(scroll);
        Grid.SetRow(_view, 1);
        Grid.SetColumn(_view, 1);
        Body.Children.Add(_view);

        Show();
    }

    /// <summary>The deck of the school that is played now (the gold one).</summary>
    internal Deck Picked => _book.Chosen(_school);

    /// <summary>The school the page shows.</summary>
    internal string School => _school;

    /// <summary>The Back board.</summary>
    public ActionButton BackButton { get; private set; } = null!;

    /// <summary>The board to the gearsets.</summary>
    internal ActionButton GearSetsButton { get; private set; } = null!;

    /// <summary>The boards of the head, one per school, in the order of <see cref="Palette.SchoolOrder"/>.</summary>
    internal IReadOnlyList<(string School, Element Pick)> SchoolPicks => NewLook.On
        ? Palette.SchoolOrder.Select(s => (s, (Element)Boards["Decks" + Palette.SchoolName(s)])).ToArray() : _schools.Select(s => (s.School, (Element)s.Pick)).ToArray();

    /// <summary>The decks of the list, the player's own first, then the ready-made ones.</summary>
    internal IReadOnlyList<Listed> Rows => _made is null
        ? _list.Children.OfType<DeckRow>().Select(r => new Listed(r.Deck, r, r.Words.ToArray(), r.BorderThickness.Left == 3)).ToArray()
        : _book.Own(_school).Concat(_book.Ready(_school)).Select(d => new Listed(d, _made.Spots["Deck_" + d.Id], PaperView.WordsOn(_made.Spots["Deck_" + d.Id]), d.Id == Picked.Id)).ToArray();

    /// <summary>A deck of the list, the place to click, what is said there, and whether it is the picked one.</summary>
    internal sealed record Listed(Deck Deck, Element Row, IReadOnlyList<string> Words, bool On);

    /// <summary>The boards of the list and of the picked deck: null where the page has none now (a ready-made deck has no Copy and no Delete).</summary>
    internal ActionButton? NewDeckButton { get; private set; }
    internal ActionButton? ChangeButton { get; private set; }
    internal ActionButton? CopyButton { get; private set; }
    internal ActionButton? DeleteButton { get; private set; }

    /// <summary>The cards of the picked deck, or null while the deck has none.</summary>
    internal CardBrowser? Cards => _cards ?? _view.Children.OfType<CardBrowser>().FirstOrDefault();

    /// <summary>The words under the name of the picked deck, in order.</summary>
    internal IEnumerable<string> DeckWords => _made is not null ? _made.Said : _view.Children.OfType<DockPanel>().SelectMany(d => d.Children).OfType<StackPanel>()
        .SelectMany(p => p.Children).OfType<TextBlock>().Select(t => t.Text);

    protected override void Leave() => Closed?.Invoke();

    // ---- [new look] the page as it was drawn: DeckPages, for both versions ----

    private bool _sure;             // Delete was clicked once
    private double _at;             // how far the list of decks is scrolled
    private CardBrowser? _cards;
    private PaperView? _made;

    /// <summary>[new look] The boards that are on the page, by their WPF automation ids.</summary>
    internal IReadOnlyDictionary<string, ActionButton> Boards { get; private set; } = new Dictionary<string, ActionButton>();

    private void Lay()
    {
        Body.Children.Clear();
        var deck = Picked;
        var spells = deck.Cards.Concat(deck.SideCards).Select(c => c.SpellId).Distinct().Select(id => _spells[id]).ToArray();
        _cards = spells.Length == 0 ? null : new CardBrowser(spells, _level, filters: false) { BadgeOf = s => "x" + Badge(deck, s), CountWords = n => n == 1 ? "1 card" : $"{n} different cards" };
        void Again(Action what) { what(); Show(); }
        Body.Children.Add(PaperView.Of(p => DeckPages.Decks(p, new(_book, _pack, _school, _level, Size, Groups(deck), _cards, _sure, _at),
            new(() => Closed?.Invoke(), s => Again(() => (_school, _at) = (s, 0)), () => GearSetsWanted?.Invoke(_school), d => Again(() => _book.Choose(d)),
                () => Change(_book.Create(_school, $"My {Palette.SchoolName(_school)} deck")), () => Change(deck), () => Change(_book.Copy(deck)),
                () => { if (_sure) Again(() => _book.Delete(deck)); else { _sure = true; Lay(); } }, at => _at = at)), out var made));
        (_made, Boards) = (made, made.Buttons);
        (BackButton, GearSetsButton) = (made.Buttons["Back"], made.Buttons["GearSets"]);
        (NewDeckButton, ChangeButton, CopyButton, DeleteButton) = (made.Buttons.GetValueOrDefault("NewDeck"), made.Buttons.GetValueOrDefault("ChangeDeck"), made.Buttons.GetValueOrDefault("CopyDeck"), made.Buttons.GetValueOrDefault("DeleteDeck"));
        OwnerHost?.InvalidateLayout();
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
        OwnerHost?.InvalidateLayout();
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
        var make = PageParts.Button("New deck", () => Change(_book.Create(_school, $"My {Palette.SchoolName(_school)} deck")));
        make.HorizontalAlignment = HorizontalAlignment.Left;
        make.Margin = new Thickness(0, 2, 0, 18);
        NewDeckButton = make;
        _list.Children.Add(make);

        _list.Children.Add(PageParts.Text("Ready-made decks", 18, Palette.Paper, 6, bold: true));
        foreach (var deck in _book.Ready(_school)) _list.Children.Add(Row(deck, picked));
    }

    private DeckRow Row(Deck deck, Deck picked)
    {
        bool on = deck.Id == picked.Id;
        var board = Sketch.Board(on, false);
        var words = new StackPanel();
        // With the larger text, as many rows as before fit at 720.
        var name = new ShadowedText(deck.Name, NameSize, true, GlTheme.Brush(on ? Sketch.Letters : Sketch.LettersDim), GlTheme.Brush(Sketch.LetterEdge), 1.6, 290);
        words.Children.Add(new Trimmed(name, deck.Name, NameSize, true, text => name.Text = text));
        words.Children.Add(PageParts.Text(Size(deck), 12.5, on ? "#fff6d0" : "#d9cfa8"));
        var row = new DeckRow
        {
            Deck = deck, Child = words, Background = board.Wood, BorderBrush = board.Rim,
            BorderThickness = new Thickness(on ? 3 : 2.4), CornerRadius = new CornerRadius(5), Padding = NewLook.On ? new Thickness(24, 8, 18, 10) : new Thickness(14, 5, 14, 7), Margin = new Thickness(0, 0, 0, 7),
        };
        row.Tapped += () => { _book.Choose(deck); Show(); };
        return row;
    }

    private static double NameSize => NewLook.On ? 20 : 16 * PageParts.TextScale;

    /// <summary>One deck of the list: a board that is clicked (or chosen with the keys) to pick the deck.</summary>
    internal sealed class DeckRow : Tappable
    {
        public required Deck Deck { get; init; }

        /// <summary>The words of its name as they are shown (cut with dots when too long) and the words of its size.</summary>
        public IEnumerable<string> Words => Child is StackPanel p ? p.Children.OfType<Trimmed>().Select(t => t.Shown).Concat(p.Children.OfType<TextBlock>().Select(t => t.Text)) : Array.Empty<string>();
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
        (ChangeButton, CopyButton, DeleteButton) = (null, null, null);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var change = own
            ? PageParts.Button("Change this deck", () => Change(deck), primary: true)
            : PageParts.Button("Copy and change", () => Change(_book.Copy(deck)), primary: true);
        ChangeButton = change;
        buttons.Children.Add(change);
        if (own)
        {
            var copy = PageParts.Button("Copy", () => Change(_book.Copy(deck)));
            copy.Margin = new Thickness(8, 0, 0, 0);
            CopyButton = copy;
            buttons.Children.Add(copy);
            bool sure = false;
            ActionButton? delete = null;
            delete = PageParts.Button("Delete", () =>
            {
                if (!sure)
                {
                    sure = true;
                    delete!.Text = "Really delete it?";
                    OwnerHost?.InvalidateLayout();
                    return;
                }
                _book.Delete(deck);
                Show();
            });
            delete.Margin = new Thickness(8, 0, 0, 0);
            DeleteButton = delete;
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
        Element cards = spells.Length > 0
            ? new CardBrowser(spells, _level, filters: false) { BadgeOf = s => Badge(deck, s), CountWords = n => n == 1 ? "1 card" : $"{n} different cards" }
            : Empty();
        Grid.SetRow(cards, 1);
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

    /// <summary>One line of words that is cut with dots where it would run past its room (WPF <c>TextTrimming.CharacterEllipsis</c>; the toolkit's text has none). It holds the
    /// words (a <see cref="TextBlock"/> or a <see cref="ShadowedText"/>) and says what to show.</summary>
    internal sealed class Trimmed : Element
    {
        private static UiFonts? fallback;
        private readonly Element _view;
        private readonly string _full;
        private readonly double _size;
        private readonly bool _bold;
        private readonly Action<string> _show;

        public Trimmed(Element view, string full, double size, bool bold, Action<string> show)
        {
            (_view, _full, _size, _bold, _show) = (view, full, size, bold, show);
            show(full);
            AddChild(view);
        }

        /// <summary>The words as they are shown now.</summary>
        public string Shown { get; private set; } = "";

        protected override Size MeasureOverride(Size available)
        {
            Shown = !double.IsInfinity(available.Width) && Measured(_full) > available.Width ? Cut(available.Width) : _full;
            _show(Shown);
            _view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return _view.DesiredSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _view.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, finalSize.Width, finalSize.Height));
            return finalSize;
        }

        private double Measured(string s)
        {
            var fonts = OwnerHost?.Fonts ?? (fallback ??= UiFonts.Lato());
            return fonts.Atlas(_bold, _size).Measure(s, kern: true).Width;
        }

        /// <summary>The longest start of the words that fits with the dots after it.</summary>
        private string Cut(double room)
        {
            int low = 0, high = _full.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (Measured(_full[..mid].TrimEnd() + "…") <= room) low = mid; else high = mid - 1;
            }
            return _full[..low].TrimEnd() + "…";
        }
    }
}
