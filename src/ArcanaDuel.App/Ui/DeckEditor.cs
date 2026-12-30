using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>What a run's deck editor knows of the worn gear (C7): the limits the worn deck piece sets (<see cref="RunGear.Limits"/>), the item cards the pieces bring, each with the piece
/// that brings it (<see cref="RunGear.ItemCardSources"/>), and what a click on one does (U11): it switches that card off (or back on) for the deck (<see cref="RunGear.SwitchItemCard"/>),
/// and the piece that brings it STAYS worn, so its stats stay. All of them are asked again each time the editor is drawn, so they follow the run.</summary>
/// <param name="Switch">A click on an item card: the piece that brings it and the card (the spell id). The window switches it with <see cref="RunGear.SwitchItemCard"/>.</param>
/// <param name="IsOff">Whether that piece's card is switched off now (<see cref="RunGear.IsItemCardOff"/>). Null = none are.</param>
/// <param name="Clear">The Clear button (P1 note 5): the window clears the run's deck, switches the item cards off (the gear stays worn) and puts the cards back in the collection (<see cref="Runs.ClearDeck"/>).</param>
internal sealed record DeckGear(Func<DeckLimits> Limits, Func<IReadOnlyList<(Spell Spell, int Copies, Gear Piece)>> Items, Action<string, string> Switch, Action? Clear = null, Func<string, string, bool>? IsOff = null);

/// <summary>Changes one of the player's own decks. All cards are on the left: a click puts one in, a right click takes one out. A card with several versions shows them first. The list
/// on the right is the pile that clicks go to, the main deck or the treasure cards. Every change is saved at once.</summary>
internal sealed class DeckEditor : Grid
{
    private const double SideWidth = 372;

    private readonly DeckBook? _book;
    private readonly Action<Deck>? _save;
    private readonly bool _schoolLocked;
    /// <summary>In a run: the worn gear (limits, and the item cards of the bottom row). Null elsewhere.</summary>
    private readonly DeckGear? _gear;
    private readonly WrapPanel _items = new();
    private readonly TextBlock _itemsHead = PageParts.Text("", 16, Palette.Paper, 4, bold: true);
    /// <summary>In a draft: how many of each card the player has out of their packs. Null = every card.</summary>
    private readonly IReadOnlyDictionary<string, int>? _pool;
    /// <summary>[U37] In a run: the families of the cards gained since the editor was last left (<see cref="Run.NewCardIds"/> as the editor was opened). Their tiles carry a star. Empty elsewhere.</summary>
    private readonly HashSet<string> _newFamilies = new(StringComparer.Ordinal);
    private readonly TextBlock _clock = PageParts.Text("", 20, Sketch.Letters, bold: true);
    private readonly ContentPack _pack;
    private readonly Dictionary<string, Spell> _spells;
    private CardBrowser _browser;
    private readonly TextBox _name;
    private readonly StartScreen.PickButton _mainPick = new("Main deck", 150, "The cards you draw from.");
    private readonly StartScreen.PickButton _sidePick = new("Treasure cards", 150, "Drawn only when you ask for one in a duel, and gone once they are cast.");
    private readonly TextBlock _count = PageParts.Text("", 20, Palette.Paper, 2, bold: true);
    private readonly TextBlock _hint = PageParts.Text("", 15);
    private readonly StackPanel _rows = new();
    private readonly StackPanel _foot = new();
    /// <summary>"Clear" (user 2026-12-09, P1 note 5): the deck goes to 0 cards, main, treasure and item cards. One question first, because it is rare and costly to undo.</summary>
    private readonly ActionButton _clear;
    private readonly VersionChoice _versions = new();
    /// <summary>Over the whole page: what the minions of one card cast, as cards (the "Spells" button of a card in the list). A click or Esc closes it.</summary>
    private readonly Border _minions = new()
    {
        Background = Theme.Brush("#cc0d2527"), Visibility = Visibility.Collapsed, Cursor = Cursors.Hand,
    };
    /// <summary>The school of the wizard, plainly, and the buttons that change it: in a draft (user, 2026-12-05: a death and balance deck
    /// entered as fire, because the deck had been started as fire) and in the player's own decks (user, 2026-12-06).</summary>
    private readonly TextBlock _schoolText = PageParts.Text("", 16, Palette.Paper, 8, bold: true);   // room below: the school buttons draw over a tight last line
    private readonly WrapPanel _schoolPicks = new() { Margin = new Thickness(0, 0, 0, 10) };
    /// <summary>The school the wizard starts collecting pips for (archmastery, user 0.8.4.1 item 15/BH): shown only when the level grants school
    /// pips, in a draft and in the player's own decks. Saved on the deck as <see cref="Core.Deck.FirstPipSchool"/>.</summary>
    private readonly WrapPanel _pipSchoolPicks = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBlock _pipSchoolText = PageParts.Text("", 16, Palette.Paper, 8, bold: true);   // room below: the school buttons draw over a tight last line
    private readonly StackPanel _head = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 10) };
    private Border _mark = null!;
    private bool _treasure;

    private readonly int _level;

    public event Action? Closed;

    public DeckEditor(DeckBook book, ContentPack pack, Deck deck, int level)
        : this(pack, deck, level, book ?? throw new ArgumentNullException(nameof(book)), null, null)
    {
    }

    /// <summary>A deck of a draft: only the cards of <paramref name="pool"/>, as often as they are there; <paramref name="save"/> gets every change.</summary>
    /// <param name="schoolLocked">The wizard keeps its school (a roguelike run): no school buttons.</param>
    /// <param name="gear">A run's worn gear: its limits replace the fixed ones and its item cards show in a row along the bottom (null = no gear, as before).</param>
    /// <param name="newCards">[U37] A run's cards gained since the editor was last left (<c>Run.NewCardIds</c>): a tile of a card with any version among them gets a star (null = none).</param>
    public DeckEditor(ContentPack pack, Deck deck, int level, IReadOnlyDictionary<string, int> pool, Action<Deck> save, bool schoolLocked = false, DeckGear? gear = null, IReadOnlyCollection<string>? newCards = null)
        : this(pack, deck, level, null, pool ?? throw new ArgumentNullException(nameof(pool)), save ?? throw new ArgumentNullException(nameof(save)), schoolLocked, gear, newCards)
    {
    }

    private DeckEditor(ContentPack pack, Deck deck, int level, DeckBook? book, IReadOnlyDictionary<string, int>? pool, Action<Deck>? save, bool schoolLocked = false, DeckGear? gear = null, IReadOnlyCollection<string>? newCards = null)
    {
        _level = level;
        _schoolLocked = schoolLocked;
        _gear = gear;
        (_book, _pool, _save) = (book, pool, save);
        _pack = pack ?? throw new ArgumentNullException(nameof(pack));
        Deck = deck ?? throw new ArgumentNullException(nameof(deck));
        _spells = pack.Spells.ToDictionary(s => s.Id);
        foreach (var id in newCards ?? Array.Empty<string>()) _newFamilies.Add(_spells.TryGetValue(id, out var gained) ? gained.Family : id);
        Background = Sketch.Felt;
        if (schoolLocked) LookPage.Lay(this, PageGrounds.RunDeck);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        if (gear is not null) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideWidth) });

        var done = PageParts.Button("Done", "Done", () => Closed?.Invoke(), primary: true);
        done.VerticalAlignment = VerticalAlignment.Center;
        done.Margin = new Thickness(0, 0, 18, 0);
        _clear = PageParts.Button("Clear", "ClearDeck", AskClear);
        _clear.FontSize = 16;
        _clear.Padding = new Thickness(14, 5, 14, 6);
        _clear.Margin = new Thickness(0, 12, 0, 0);
        _clear.HorizontalAlignment = HorizontalAlignment.Left;
        (var box, _name) = PageParts.Field("Name of the deck", 330, DeckRules.MaxNameLength, "DeckName");
        _name.Text = deck.Name;
        _name.TextChanged += (_, _) => { if (DeckRules.CleanName(_name.Text) is { } name) Take(Deck with { Name = name }); };
        var mark = Mark(deck.School);
        var how = PageParts.Text("Click a card to put it in, right click to take it out.", 17, Palette.Paper);
        how.VerticalAlignment = VerticalAlignment.Center;
        how.Margin = new Thickness(20, 0, 0, 0);
        var head = _head;
        if (pool is not null) how.Text = schoolLocked ? "Only the cards in your collection. Click to put one in, right click to take it out." : "Only the cards out of your packs. Click to put one in, right click to take it out.";
        _clock.VerticalAlignment = VerticalAlignment.Center;
        _clock.Margin = new Thickness(20, 0, 0, 0);
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        foreach (var part in new UIElement[] { done, menu, mark, box, how, _clock }) head.Children.Add(part);
        _mark = mark;
        SetColumnSpan(head, 2);
        Children.Add(head);

        _browser = NewBrowser();
        Children.Add(_browser);
        _versions.Picked += Add;
        _versions.RightPicked += TakeOut;
        SetRow(_versions, 1);
        Children.Add(_versions);

        var side = SidePanel();
        SetRow(side, 1);
        SetColumn(side, 1);
        Children.Add(side);

        if (gear is not null)
        {
            var bottom = ItemBoard();
            SetRow(bottom, 2);
            SetColumnSpan(bottom, 2);
            Children.Add(bottom);
        }

        SetRowSpan(_minions, RowDefinitions.Count);
        SetColumnSpan(_minions, 2);
        _minions.MouseLeftButtonDown += (_, e) => { HideMinions(); e.Handled = true; };
        _minions.MouseRightButtonDown += (_, e) => { HideMinions(); e.Handled = true; };
        Children.Add(_minions);

        if (NewLook.On) LayFrame(box);
        Refresh();
        Loaded += (_, _) => _browser.Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (MinionsShown)
            {
                if (e.Key == Key.System) return;
                if (e.Key is Key.Escape or Key.Enter or Key.Space) HideMinions();
                e.Handled = true;           // the cards do not move behind it
                return;
            }
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (_versions.IsOpen) { _versions.Close(); return; }
            if (PageParts.Leaves(this) || !PageParts.GoToMenu(this)) Closed?.Invoke();
        };
    }

    /// <summary>The deck as it is now; also saved.</summary>
    internal Deck Deck { get; private set; }
    internal CardBrowser Browser => _browser;
    internal string Hint => _hint.Text;
    internal VersionChoice Versions => _versions;
    /// <summary>The cards of the minions of a card are over the page (the "Spells" button of a card in the list).</summary>
    internal bool MinionsShown => _minions.Visibility == Visibility.Visible;

    /// <summary>The limits of this deck: today's, or what the worn deck piece of a run sets.</summary>
    private DeckLimits Limits => _gear?.Limits() ?? DeckLimits.Standard;

    /// <summary>The tiles of the bottom row, for a test: the item card of each, how many copies the gear gives.</summary>
    internal IReadOnlyList<(Spell Spell, int Copies, Gear Piece)> ItemTiles => _gear?.Items() ?? Array.Empty<(Spell, int, Gear)>();

    /// <summary>The time left in a draft, in the head of the page.</summary>
    internal string Clock { get => _clock.Text; set { _clock.Text = value; LayClock(); } }

    private static Border Mark(string school)
    {
        var mark = CardBrowser.SchoolMark(school, 34);
        mark.Margin = new Thickness(0, 0, 10, 0);
        mark.ToolTip = $"{Palette.SchoolName(school)} wizard";
        return mark;
    }

    /// <summary>The cards on the left: every card that goes in decks and the fusions of the deck's school, its school picked in the filter; in a draft the cards of the pool.</summary>
    private CardBrowser NewBrowser()
    {
        var pool = _pool;
        var browser = new CardBrowser(_pack.Spells.Where(s => pool is null ? s.GoesInDecks || string.Equals(s.Fusion!.School, Deck.School, StringComparison.OrdinalIgnoreCase)
            : pool.ContainsKey(s.Id)).ToArray(), _level) { Margin = new Thickness(20, 0, 0, 0), BadgeOf = Badge, StarOf = Star };
        if (pool is null) browser.ShowSchools(Deck.School);
        browser.CardClicked += Click;
        browser.CardRightClicked += RightClick;
        SetRow(browser, 1);
        return browser;
    }

    /// <summary>The school buttons are there: in a draft, and for the player's own decks.</summary>
    internal bool SchoolsChangeable => !_schoolLocked && (_pool is not null || _book is not null && _book.IsOwn(Deck));

    /// <summary>The starting-pip-school picker (item 15) is shown only when the wizard's level grants school pips. The archmastery rating
    /// (mechanics.md §15, <see cref="WizardLevels.Archmastery"/>) is 1 below level 50 and 0.8×level from 50 up — never 0 — so under the current
    /// house rule (open question 5.3: school pips at every level) every level grants them. It drops to hidden on its own if that rating ever becomes 0.</summary>
    internal bool GrantsSchoolPips => WizardLevels.Archmastery(_level) > 0;

    private void PickPipSchool(string school)
    {
        // Clicking the chosen school again clears it, so the game works the starting school out from the cards again.
        Take(Deck with { FirstPipSchool = string.Equals(Deck.FirstPipSchool, school, StringComparison.OrdinalIgnoreCase) ? null : school });
        Refresh();
    }

    /// <summary>The wizard plays the school of the deck, whatever school its cards are (a draft deck, or one of the player's own).</summary>
    internal void ChangeSchool(string school)
    {
        if (!SchoolsChangeable || string.Equals(Deck.School, school, StringComparison.OrdinalIgnoreCase)) return;
        int before = DeckRules.Count(Deck, false) + DeckRules.Count(Deck, true);
        string old = Deck.School;
        bool chosen = _book is not null && _book.Chosen(old).Id == Deck.Id;
        Take(DeckRules.ChangeSchool(_pack, Deck, school));
        if (chosen) _book!.Choose(Deck);        // the deck the player uses goes with it to its new school
        int lost = before - DeckRules.Count(Deck, false) - DeckRules.Count(Deck, true);
        int at = _head.Children.IndexOf(_mark);
        _head.Children.RemoveAt(at);
        _head.Children.Insert(at, _mark = Mark(school));
        if (_pool is null)
        {
            // The fusions of the new school, and its school picked in the filter.
            if (_versions.IsOpen) _versions.Close();
            if (_framed) { _browser = NewBrowser(); LayBrowser(); }
            else
            {
                var holder = (Panel)_browser.Parent;
                int place = holder.Children.IndexOf(_browser);
                holder.Children.RemoveAt(place);
                holder.Children.Insert(place, _browser = NewBrowser());
            }
        }
        _hint.Text = lost == 0 ? "" : $"{lost} {(lost == 1 ? "copy" : "copies")} taken out: a card of another school goes in {DeckRules.MaxCopies} times at most.";
        Refresh();
    }

    private Border SidePanel()
    {
        _mainPick.Tapped += () => ShowPile(false);
        _sidePick.Tapped += () => ShowPile(true);
        AutomationProperties.SetAutomationId(_mainPick, "MainDeck");
        AutomationProperties.SetAutomationId(_sidePick, "TreasureCards");
        var picks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        picks.Children.Add(_mainPick);
        picks.Children.Add(_sidePick);
        _hint.MinHeight = 40;
        var top = new StackPanel();
        if (SchoolsChangeable)
        {
            top.Children.Add(_schoolText);
            foreach (var school in Palette.SchoolOrder)
            {
                var pick = new StartScreen.PickButton(Palette.SchoolName(school), 0, $"Play this deck as a {Palette.SchoolName(school)} wizard.")
                {
                    Padding = new Thickness(8, 4, 8, 5), Margin = new Thickness(0, 0, 6, 6), Tag = school,
                };
                pick.Tapped += () => ChangeSchool(school);
                AutomationProperties.SetAutomationId(pick, $"WizardSchool{school}");
                _schoolPicks.Children.Add(pick);
            }
            top.Children.Add(_schoolPicks);
        }
        if (GrantsSchoolPips)
        {
            top.Children.Add(_pipSchoolText);
            foreach (var school in Palette.SchoolOrder)
            {
                var pick = new StartScreen.PickButton(Palette.SchoolName(school), 0,
                    $"Start collecting {Palette.SchoolName(school)} pips. A school pip counts as 2 for spells of your school and of {Palette.SchoolName(school)}. Click the chosen one again to let the game pick.")
                {
                    Padding = new Thickness(8, 4, 8, 5), Margin = new Thickness(0, 0, 6, 6), Tag = school,
                };
                pick.Tapped += () => PickPipSchool(school);
                AutomationProperties.SetAutomationId(pick, $"PipSchool{school}");
                _pipSchoolPicks.Children.Add(pick);
            }
            top.Children.Add(_pipSchoolPicks);
        }
        top.Children.Add(picks);
        top.Children.Add(_count);
        top.Children.Add(_hint);

        var scroll = PageParts.Scroll(_rows, VerticalAlignment.Top);
        ((FrameworkElement)scroll.Content).HorizontalAlignment = HorizontalAlignment.Stretch;

        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_foot, Dock.Bottom);
        panel.Children.Add(top);
        panel.Children.Add(_foot);
        panel.Children.Add(scroll);
        return new Border
        {
            Child = panel, Margin = new Thickness(8, 0, 12, 12), Padding = new Thickness(14, 12, 8, 12), CornerRadius = new CornerRadius(12),
            Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.4),
        };
    }

    // ---- changes ----

    internal void ShowPile(bool treasure)
    {
        _treasure = treasure;
        _hint.Text = "";
        Refresh();
    }

    internal void Click(Spell spell)
    {
        if (_browser.VersionsOf(spell) is not { Count: > 1 } versions) { Add(spell); return; }
        _versions.Open(versions, spell.Name, "", _level);
        ShowVersions();
    }

    internal void RightClick(Spell spell)
    {
        // With one version in the deck it is clear which one goes.
        var versions = _browser.VersionsOf(spell);
        var there = versions.Where(v => DeckRules.Copies(Deck, v.Id, _treasure) > 0).ToArray();
        if (versions.Count > 1 && spell.GoesInDecks && there.Length != 1) { if (there.Length > 1) Click(spell); return; }
        TakeOut(there.Length == 1 ? there[0] : spell);
    }

    /// <summary>What the minions of a card cast, as cards, over the page. Nothing for a card without minions. The deck is not touched.</summary>
    internal void ShowMinions(Spell spell)
    {
        if (MinionSpells.Panel(spell.Summons, _level, cardScale: 1.0) is not { } panel) return;
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.VerticalAlignment = VerticalAlignment.Center;
        var all = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        all.Children.Add(new Viewbox { Child = panel, StretchDirection = StretchDirection.DownOnly, MaxHeight = Math.Max(200, ActualHeight - 120) });
        var close = Theme.Label("Click anywhere or press Esc to close.", 15, Theme.Body, Palette.Paper, bold: true);
        close.HorizontalAlignment = HorizontalAlignment.Center;
        close.Margin = new Thickness(0, 8, 0, 0);
        all.Children.Add(close);
        _minions.Child = all;
        _minions.Visibility = Visibility.Visible;
    }

    private void HideMinions()
    {
        _minions.Visibility = Visibility.Collapsed;
        _minions.Child = null;
        _browser.Focus();
    }

    private void TakeOut(Spell spell)
    {
        if (spell.GoesInDecks) Remove(spell.Id);
        else RemoveFusion(spell);
    }

    /// <summary>What the open versions say: how many are in, and why no more fit.</summary>
    private void ShowVersions()
    {
        if (!_versions.IsOpen) return;
        var spell = _versions.Shown[0];
        int most = DeckRules.CopyLimit(Deck, spell, Limits);
        _versions.Words = _hint.Text.Length > 0 ? _hint.Text
            : !spell.GoesInDecks ? $"Made out of {spell.Fusion!.NameA} and {spell.Fusion.NameB}. A click puts in both, and you choose the version when you fuse them."
            : _treasure ? "Click one to put it in, right click to take it out."
            : $"Click one to put it in, right click to take it out. {DeckRules.FamilyCopies(Deck, spell.Family, false)} of {most}, all versions together.";
        _versions.SetBadges(s => !s.GoesInDecks ? null : DeckRules.Copies(Deck, s.Id, _treasure) is > 0 and var n ? $"{n}" : null);
    }

    private void Add(Spell spell)
    {
        // One that is made out of two others: the deck gets one of each.
        bool fusion = !spell.GoesInDecks && !_treasure;
        var limits = Limits;
        _hint.Text = (fusion ? DeckRules.WhyNotAddFusion(_pack, Deck, spell, limits) : WhyNotFromPool(spell) ?? DeckRules.WhyNotAdd(Deck, spell, _treasure, limits)) ?? "";
        if (_hint.Text.Length > 0) { ShowVersions(); LaySide(); return; }
        Take(fusion ? DeckRules.AddFusion(_pack, Deck, spell, limits) : DeckRules.Add(Deck, spell, _treasure, limits));
        Refresh();
    }

    private void Remove(string spellId)
    {
        _hint.Text = "";
        var next = DeckRules.Remove(Deck, spellId, _treasure);
        if (next == Deck) return;
        Take(next);
        Refresh();
    }

    private void RemoveFusion(Spell made)
    {
        _hint.Text = "";
        if (_treasure || DeckRules.Fusions(Deck, made) == 0) return;
        Take(DeckRules.RemoveFusion(Deck, made));
        Refresh();
    }

    /// <summary>In a draft: why there is no other copy of the card to put in.</summary>
    private string? WhyNotFromPool(Spell spell)
    {
        if (_pool is null) return null;
        int have = _pool.GetValueOrDefault(spell.Id), used = DeckRules.Copies(Deck, spell.Id, false) + DeckRules.Copies(Deck, spell.Id, true);
        var (own, from) = _schoolLocked ? ("have", "in your collection") : ("got", "out of your packs");
        return used < have ? null : have == 1 ? $"You {own} only one of this card {from}." : $"You {own} only {have} of this card {from}.";
    }

    /// <summary>What there is to clear: a card in the main deck or the treasure pile, or an item card of the worn gear.</summary>
    internal bool HasCards => DeckRules.Count(Deck, false) > 0 || DeckRules.Count(Deck, true) > 0 || (_gear?.Items().Any(i => !IsOff(i)) ?? false);

    /// <summary>[U11] True when this item card is switched off: it stays in the row, but is not in the deck.</summary>
    private bool IsOff((Spell Spell, int Copies, Gear Piece) item) => _gear?.IsOff?.Invoke(item.Piece.Id, item.Spell.Id) ?? false;

    /// <summary>The Clear button: asks once, then <see cref="ClearAll"/>.</summary>
    private void AskClear()
    {
        if (!HasCards) return;
        string words = _gear is null
            ? "Take every card out of this deck, the main cards and the treasure cards? The deck will have no cards."
            : "Take every card out of your deck, the main cards, the treasure cards and the item cards? The cards go back to your collection and the item cards are turned off, but your gear stays worn. A deck with no cards cannot fight.";
        if (Sketch.Ask(Window.GetWindow(this), "Clear the deck", words, "Clear", "Keep it")) ClearAll();
    }

    /// <summary>The deck goes to 0 cards. In a run the window puts the cards back in the collection and switches the item cards off first (the gear stays worn) (<see cref="DeckGear.Clear"/>).</summary>
    internal void ClearAll()
    {
        _gear?.Clear?.Invoke();
        _hint.Text = "";
        Take(DeckRules.Clear(Deck));
        Refresh();
    }

    private void Take(Deck deck)
    {
        Deck = deck;
        _book?.Update(deck);
        _save?.Invoke(deck);
    }

    /// <summary>[U37] True for the tile of a card gained since the editor was last left: any version of its family counts (the tile stands for all of them).</summary>
    private bool Star(Spell spell) => _newFamilies.Contains(spell.Family);

    private string? Badge(Spell spell)
    {
        if (!spell.GoesInDecks) return _treasure || DeckRules.Fusions(Deck, spell) is not (> 0 and var makes) ? null : $"makes {makes}";
        // [U4] In a pool (a run's collection) the tile counts every owned version of the card, A, B and C, not only the one it shows.
        if (_pool is not null) return DeckRules.PoolBadge(Deck, _browser.VersionsOf(spell), _pool);
        int copies = DeckRules.FamilyCopies(Deck, spell.Family, _treasure);
        return copies == 0 ? null : _treasure ? $"{copies}" : $"{copies} of {DeckRules.CopyLimit(Deck, spell, Limits)}";
    }

    private void Refresh()
    {
        if (SchoolsChangeable)
        {
            int own = Deck.Cards.Concat(Deck.SideCards).Where(c => _spells[c.SpellId].SchoolId == Deck.School).Sum(c => c.Copies);
            int all = DeckRules.Count(Deck, false) + DeckRules.Count(Deck, true);
            _schoolText.Text = $"Your wizard: {Palette.SchoolName(Deck.School)}. {own} of {PageParts.Count(all, "card")} are {Palette.SchoolName(Deck.School)}.";
            foreach (StartScreen.PickButton pick in _schoolPicks.Children) pick.On = Equals(pick.Tag, Deck.School);
        }
        if (GrantsSchoolPips)
        {
            _pipSchoolText.Text = Deck.FirstPipSchool is { } pip
                ? $"You start collecting {Palette.SchoolName(pip)} pips. The pip button in the duel still changes it."
                : "Starting pip school: picked for you from your cards. Click one to choose it yourself.";
            foreach (StartScreen.PickButton pick in _pipSchoolPicks.Children) pick.On = Equals(pick.Tag, Deck.FirstPipSchool);
        }
        _mainPick.On = !_treasure;
        _sidePick.On = _treasure;
        _count.Text = _treasure
            ? $"{DeckRules.Count(Deck, true)} of {Limits.Treasure} treasure cards"
            : $"{DeckRules.Count(Deck, false)} of {Limits.Cards} cards";

        _rows.Children.Clear();
        var pile = DeckRules.Pile(Deck, _treasure);
        foreach (var spell in new CardFilter(pile.Select(c => _spells[c.SpellId])).Apply(new CardQuery()))
            _rows.Children.Add(Row(spell, DeckRules.Copies(Deck, spell.Id, _treasure)));
        if (pile.Count == 0) _rows.Children.Add(PageParts.Text(_treasure ? "No treasure cards." : "No cards yet.", 17, Palette.Paper));

        _foot.Children.Clear();
        var pvp = DeckPage.PvPWords(_pack, Deck, _level);
        pvp.Margin = new Thickness(0, 10, 6, 0);
        _foot.Children.Add(pvp);
        if (_book is { IsSaved: false }) _foot.Children.Add(PageParts.Text("This deck could not be saved on this computer.", 15, PageParts.Bad));
        _clear.SetReason(HasCards ? null : "There is nothing in the deck to clear.");
        _foot.Children.Add(_clear);

        _browser.RefreshBadges();
        ShowVersions();
        RefreshItems();
        LaySide();
    }

    // ---- [new look] the page as an open book: DeckEditorPages, for both versions ----

    private readonly Grid _browserPlace = new(), _searchPlace = new(), _left = new(), _right = new(), _clockPlace = new();
    private bool _framed;
    private string _how = "";

    /// <summary>The frame stays as long as the page: the cards, the name and the time. The old parts beside it are not shown, but still hold the words.</summary>
    private void LayFrame(FrameworkElement box)
    {
        Children.Clear();
        RowDefinitions.Clear();
        ColumnDefinitions.Clear();
        _head.Children.Clear();
        _head.Children.Add(_mark);
        _head.Margin = box.Margin = new Thickness(0);
        _how = (_pool is null ? "" : _schoolLocked ? "Only the cards in your collection. " : "Only the cards out of your packs. ") + "Click a card on the right to put it in, click a square to take it out.";
        _framed = true;
        LayBrowser();
        Children.Add(PaperView.Of(p => DeckEditorPages.Frame(p, _schoolLocked ? "Your deck" : _pool is not null ? "Draft deck" : "Change a deck",
            new(_browserPlace, _searchPlace, _head, box, _clockPlace, _left, _right), () => Closed?.Invoke())));
        Children.Add(_versions);
        Children.Add(_minions);
    }

    /// <summary>The cards as a book, and what is chosen over them drawn again when it changes.</summary>
    private void LayBrowser()
    {
        _browserPlace.Children.Clear();
        _searchPlace.Children.Clear();
        _searchPlace.Children.Add(_browser.AsBook());
        _browserPlace.Children.Add(_browser);
        _browser.FilterChanged += LayRight;
        _browser.Turned += LayRight;
    }

    private void LayClock()
    {
        if (!_framed) return;
        _clockPlace.Children.Clear();
        _clockPlace.Children.Add(PaperView.Of(p => DeckEditorPages.Clock(p, _clock.Text)));
    }

    /// <summary>What a click changes: the page of the deck, and the dots of the other one.</summary>
    private void LaySide()
    {
        if (!_framed) return;
        if (_left.IsKeyboardFocusWithin) _browser.Focus();         // the keys stay with the cards
        var pile = DeckRules.Pile(Deck, _treasure);
        var rows = new CardFilter(pile.Select(c => _spells[c.SpellId])).Apply(new CardQuery()).Select(s => (s, DeckRules.Copies(Deck, s.Id, _treasure))).ToArray();
        var items = _gear?.Items().Select(i => new DeckEditorPages.ItemOf(i.Spell, i.Copies, i.Piece, IsOff(i))).ToArray();
        _left.Children.Clear();
        _left.Children.Add(PaperView.Of(p => DeckEditorPages.Left(p, new(_pack, Deck, _level, _treasure, rows, Limits, SchoolsChangeable, _schoolText.Text, GrantsSchoolPips, _pipSchoolText.Text, _how, _hint.Text, _book is not { IsSaved: false }, HasCards, items, _itemsHead.Text),
            new(ChangeSchool, PickPipSchool, ShowPile, s => Remove(s.Id), ShowMinions, AskClear, i => SwitchItem(i.Piece.Id, i.Spell.Id)))));
        LayRight();
    }

    private void LayRight()
    {
        if (!_framed) return;
        if (_right.IsKeyboardFocusWithin) _browser.Focus();
        var b = _browser;
        var cards = b.Shown.Skip(b.Page * CardBrowser.BookPage).Take(CardBrowser.BookPage).Select(s => DeckEditorPages.Dots(Deck, s, b.VersionsOf(s), _pool, _treasure, Limits)).ToArray();
        _right.Children.Clear();
        _right.Children.Add(PaperView.Of(p => DeckEditorPages.Right(p, new(b.Schools, b.PickedSchools, b.PickedGroups, b.PickedPips, b.PvPOnly, _level, b.Page, b.Pages, b.Shown.Count, cards),
            new(school => b.ShowSchools(school is null ? [] : [school]), b.Toggle, b.TogglePips, b.TogglePvP, b.ClearFilter, b.Turn))));
    }

    // ---- the item cards of the worn gear: the bottom row (C7) ----

    private Border ItemBoard()
    {
        var scroll = new ScrollViewer { Content = _items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 118, Focusable = false };
        var panel = new StackPanel();
        panel.Children.Add(_itemsHead);
        panel.Children.Add(scroll);
        var board = new Border
        {
            Child = panel, Margin = new Thickness(20, 0, 12, 12), Padding = new Thickness(14, 8, 8, 6), CornerRadius = new CornerRadius(12),
            Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.4),
        };
        AutomationProperties.SetAutomationId(board, "ItemCards");
        return board;
    }

    /// <summary>Draws the bottom row again from what the gear brings now. The cards of it are no part of the deck: they are not counted, not enchanted, and a card of the same spell in
    /// the deck is another copy beside it.</summary>
    private void RefreshItems()
    {
        if (_gear is null) return;
        var items = _gear.Items();
        int cards = items.Where(i => !IsOff(i)).Sum(i => i.Copies);
        _itemsHead.Text = items.Count == 0 ? "Item cards from your gear: none. A wand or an amulet can bring some."
            : $"Item cards from your gear ({cards}): not counted in the deck's {Limits.Cards}. Click one to take it out of the deck (the gear stays on); click it again to put it back.";
        _items.Children.Clear();
        foreach (var item in items) _items.Children.Add(ItemTile(item.Spell, item.Copies, item.Piece, IsOff(item)));
    }

    private Border ItemTile(Spell spell, int copies, Gear piece, bool off)
    {
        var mark = CardBrowser.SchoolMark(spell.SchoolId, 22);
        mark.VerticalAlignment = VerticalAlignment.Center;
        int inDeck = DeckRules.FamilyCopies(Deck, spell.Family, false);
        var name = PageParts.Text(spell.Letter is null ? spell.Name : $"{spell.Name} {spell.Letter}", 15, Palette.Paper, bold: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var number = PageParts.Text($"x{copies}", 16, Sketch.Letters, bold: true);
        number.Margin = new Thickness(8, 0, 0, 0);
        var from = PageParts.Text((off ? "Out of the deck. " : "") + (inDeck > 0 ? $"{piece.Name}; {inDeck} more in the deck" : piece.Name), 12, PageParts.Quiet);
        from.TextWrapping = TextWrapping.NoWrap;
        from.TextTrimming = TextTrimming.CharacterEllipsis;
        var words = new StackPanel { Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(name);
        words.Children.Add(from);
        var line = new DockPanel { Width = 290 };
        DockPanel.SetDock(mark, Dock.Left);
        DockPanel.SetDock(number, Dock.Right);
        number.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(mark);
        line.Children.Add(RunParts.GearIcon(piece, 40).With(p => p.Margin = new Thickness(6, 0, 0, 0)));   // [P4.2] the picture of the piece that brings the card
        line.Children.Add(number);
        line.Children.Add(words);
        var tile = new Border
        {
            Child = line, Background = Theme.FeltDeep, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 8, 6), Cursor = Cursors.Hand, Opacity = off ? 0.45 : 1,
            ToolTip = off ? $"From {piece.Name}, which stays on. This card is out of the deck: click to put it back." : $"From {piece.Name}. Click to take this card out of the deck: {piece.Name} stays on.",
        };
        AutomationProperties.SetAutomationId(tile, $"ItemCard_{spell.Id}");
        AutomationProperties.SetName(tile, $"{spell.FullName}, {copies} from {piece.Name}{(off ? ", out of the deck" : "")}");
        tile.MouseLeftButtonDown += (_, e) => { SwitchItem(piece.Id, spell.Id); e.Handled = true; };
        CardBrowser.ShowCardOnHover(tile, spell, _level, item: true);
        return tile;
    }

    /// <summary>A click on an item card of the bottom row (U11): that card leaves the deck, or comes back if it was out. The piece that brings it STAYS worn (its stats stay) and nothing in
    /// the deck itself changes.</summary>
    internal void SwitchItem(string pieceId, string spellId)
    {
        if (_gear is null) return;
        _gear.Switch(pieceId, spellId);
        _hint.Text = "";
        Refresh();
    }

    private Border Row(Spell spell, int copies)
    {
        var mark = CardBrowser.SchoolMark(spell.SchoolId, 22);
        var info = CardText.For(spell);
        var pips = PageParts.Text(info.Cost + (info.SchoolPips.Count == 0 ? "" : $"+{info.SchoolPips.Count}"), 17, Palette.Paper, bold: true);
        pips.Width = info.SchoolPips.Count == 0 ? 22 : 34;
        pips.ToolTip = info.CostWords;
        var name = PageParts.Text(spell.Letter is null ? spell.Name : $"{spell.Name} {spell.Letter}", 16, Palette.Paper, bold: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Margin = new Thickness(0, 0, 6, 0);
        var number = PageParts.Text(copies.ToString(CultureInfo.InvariantCulture), 18, Sketch.Letters, bold: true);
        number.Width = 24;
        number.TextAlignment = TextAlignment.Center;
        foreach (var t in new[] { pips, name, number }) t.VerticalAlignment = VerticalAlignment.Center;

        var less = Small("−", $"Less{spell.Id}", $"Take one {spell.FullName} out");
        less.Click += (_, _) => Remove(spell.Id);
        var more = Small("+", $"More{spell.Id}", $"Put one more {spell.FullName} in");
        more.Click += (_, _) => Add(spell);

        var line = new DockPanel { Height = 34 };
        var parts = new List<(UIElement, Dock)> { (mark, Dock.Left), (pips, Dock.Left), (more, Dock.Right), (number, Dock.Right), (less, Dock.Right) };
        if (spell.Summons.Any()) parts.Add((SpellsButton(spell), Dock.Right));        // a card that brings minions: what they cast, as cards
        foreach (var (part, dock) in parts)
        {
            DockPanel.SetDock(part, dock);
            line.Children.Add(part);
        }
        line.Children.Add(name);
        var row = new Border
        {
            Child = line, Background = Theme.FeltDeep, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 4, 0), Margin = new Thickness(0, 0, 6, 5),
        };
        CardBrowser.ShowCardOnHover(row, spell, _level);
        return row;
    }

    private ActionButton SpellsButton(Spell spell)
    {
        var b = new ActionButton("Spells")
        {
            FontSize = 13, Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(0, 0, 4, 0), Height = 28, Focusable = false, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Its spells, as cards.",
        };
        AutomationProperties.SetAutomationId(b, $"Spells{spell.Id}");
        AutomationProperties.SetName(b, $"What the minions of {spell.FullName} cast");
        b.Click += (_, _) => ShowMinions(spell);
        return b;
    }

    private static ActionButton Small(string sign, string id, string name)
    {
        var b = new ActionButton(sign) { FontSize = 17, Padding = new Thickness(0, 0, 0, 2), Margin = new Thickness(0), Width = 28, Height = 28, Focusable = false };
        AutomationProperties.SetAutomationId(b, id);
        AutomationProperties.SetName(b, name);
        return b;
    }
}
