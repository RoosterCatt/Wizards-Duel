using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Diagnostics;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A set of cards to look through: a filter row on top, and under it every matching card as the real <see cref="CardControl"/>, in blocks with the school's name above each.
/// Only the rows in view exist as controls, and they are used again while scrolling, so the number of cards does not matter. The owner decides what a click does
/// (<see cref="CardClicked"/>), also when a card stands for several versions (<see cref="VersionsOf"/>), and may put a small badge on any card (<see cref="BadgeOf"/>).
/// The Gl2D twin of the WPF <c>CardBrowser</c>, with the same public surface.
/// <para>Where the toolkit has no twin of what WPF uses: the sheet of cards is an element with a <see cref="Element.RenderTransform"/> that is the scroll (as the WPF
/// <c>TranslateTransform</c>), and it undoes that shift for the mouse; so a scroll moves nothing in the layout and only a card that comes into view is filled and placed.
/// The scroll bar is drawn here (flat, a rounded thumb on a dark track) and takes the mouse by the host's implicit capture. The window's <see cref="Key"/> has no
/// PageUp, PageDown, Home or End, so those are ready as <see cref="PageBy"/> and <see cref="ScrollToEdge"/> and only the arrow keys are wired.</para>
/// </summary>
public sealed class CardBrowser : Border, ITickable
{
    private const double Gap = 12;
    private static readonly double RowHeight = CardControl.CardHeight + (NewLook.On ? 34 : 18);   // room under a card for its badge
    private const double HeadingHeight = 46;
    private const double TopSpace = 4;
    private const double LineStep = 96;                             // one wheel notch or arrow key

    /// <summary>One line of the grid: a school's heading (<paramref name="Count"/> is 0) or a row of cards.</summary>
    private readonly record struct Row(double Top, double Height, string School, int First, int Count);

    private readonly CardFilter _filter;
    private readonly bool _stacks;
    private readonly HashSet<string> _schools = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The schools picked in the filter now.</summary>
    internal IReadOnlyCollection<string> PickedSchools => _schools;
    private readonly HashSet<CardGroup> _groups = new();
    private readonly HashSet<int> _pips = new();
    private bool _pvpOnly;
    private readonly int _level;

    private readonly TextBox _search = new();
    private readonly Viewport _viewport;
    private readonly Sheet _content = new();
    private readonly Bar _bar = new() { Width = 14, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Border _nothing = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<Action> _restyle = new();
    private WrapPanel? _filters;
    private Border? _searchBox;

    private readonly List<Row> _rows = new();
    private readonly List<Slot> _slots = new();
    private readonly Dictionary<string, SchoolHeading> _headings = new(StringComparer.OrdinalIgnoreCase);
    private int _columns;
    private bool _layingOut;

    public event Action<Spell>? CardClicked;
    public event Action<Spell>? CardRightClicked;

    /// <summary>The filter was changed; <see cref="Shown"/> is new.</summary>
    public event Action? FilterChanged;

    /// <param name="level">The level of the wizard who looks: it says which cards PvP allows.</param>
    /// <param name="filters">False = only the cards, without the filter row, and every version by itself.</param>
    public CardBrowser(IReadOnlyList<Spell> spells, int level, bool filters = true)
    {
        _level = level;
        _filter = new CardFilter(spells, stacks: filters);
        _stacks = filters;
        Shown = _filter.Apply(new CardQuery());
        Focusable = true;
        _viewport = new Viewport(this, _content);

        // The WPF grid has the filter row over both columns; the toolkit's grid would measure a child that spans an Auto column without the room of its cell, so the
        // filter row (which wraps) has a grid of its own above the list.
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        page.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        if (filters)
        {
            var row = _filters = FilterRow();
            Grid.SetRow(row, 0);
            page.Children.Add(row);
        }

        var list = new Grid();
        list.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        list.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        list.Children.Add(_viewport);

        FillNothing();
        list.Children.Add(_nothing);

        Grid.SetColumn(_bar, 1);
        list.Children.Add(_bar);
        Grid.SetRow(list, 1);
        page.Children.Add(list);
        Child = page;

        _bar.ValueChanged += () => { if (!_layingOut) ShowRows(); };
    }

    /// <summary>The cards the filter lets through, in order.</summary>
    public IReadOnlyList<Spell> Shown { get; private set; }

    /// <summary>All versions of a card, A first. One without versions is alone.</summary>
    public IReadOnlyList<Spell> VersionsOf(Spell spell) => _filter.Versions(spell);

    /// <summary>How many cards there are without a filter.</summary>
    public int Total => _filter.Total;

    /// <summary>The short text to show on a card ("2 of 3"), or null for none. Call <see cref="RefreshBadges"/> when an
    /// answer changes.</summary>
    public Func<Spell, string?>? BadgeOf { get; set; }

    /// <summary>[U37] True for a card that gets a small star on its tile (a card gained since the owner was last left). Call <see cref="RefreshBadges"/> when an answer changes.</summary>
    public Func<Spell, bool>? StarOf { get; set; }

    /// <summary>True when the tile of this card (its id, on screen now) carries the star. For tests.</summary>
    internal bool IsStarred(Spell spell) => _slots.Any(s => s.Spell?.Id == spell.Id && s.Visibility == Visibility.Visible && s.Starred);

    /// <summary>Shows only the cards of these schools, as if they had been clicked in the filter row.</summary>
    public void ShowSchools(params string[] schools)
    {
        _schools.Clear();
        _schools.UnionWith(schools.Where(s => _filter.Schools.Contains(s, StringComparer.OrdinalIgnoreCase)));
        ApplyFilter();
    }

    /// <summary>The words beside a school's name, for the number of its cards.</summary>
    public Func<int, string> CountWords { get; init; } = CountText;

    public void RefreshBadges()
    {
        foreach (var slot in _slots) SetBadge(slot);
        OwnerHost?.InvalidateLayout();      // a badge may have new words, so a new size
    }

    // ---- what the tests look at ----

    internal double Offset => _bar.Value;
    internal double MaxOffset => _bar.Maximum;
    internal int ControlCount => _slots.Count;

    /// <summary>"No card fits all of that." is up.</summary>
    internal bool NothingShown => _nothing.Visibility == Visibility.Visible;

    /// <summary>The scroll bar's piece and the box of the search, for tests.</summary>
    internal Element ScrollBar => _bar;
    internal TextBox SearchBox => _search;

    internal IEnumerable<(Spell Spell, Element Control)> Live =>
        _slots.Where(s => s.Spell is not null && s.Visibility == Visibility.Visible && !s.Ahead).Select(s => (s.Spell!, (Element)s));

    /// <summary>The cards that are ready out of view, how many still have to be, and how often a place was filled.</summary>
    internal IEnumerable<Spell> Ready => _slots.Where(s => s.Spell is not null && s.Visibility == Visibility.Visible && s.Ahead).Select(s => s.Spell!);
    internal int Pending => _next.Count;
    internal int Fills { get; private set; }

    // ---- the filter ----

    private WrapPanel FilterRow()
    {
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        row.Children.Add(Picks("All schools", _schools, _filter.Schools.Select(s => (s, Palette.SchoolName(s), $"{Palette.SchoolName(s)} cards"))));
        row.Children.Add(Picks("All kinds", _groups, new[]
        {
            (CardGroup.Attack, "Attack", "Cards that do damage"),
            (CardGroup.Heal, "Heal", "Cards that heal"),
            (CardGroup.BladeOrTrap, "Blade and trap", "Cards that make a later hit stronger"),
            (CardGroup.Shield, "Shield", "Cards that make a later hit on you weaker"),
            (CardGroup.Enchant, "Enchant", "Cards you put on another card in your hand"),
            (CardGroup.Fusion, "Fusion", "Cards you make out of two others in your hand"),
            (CardGroup.Other, "Other", "Weaknesses, auras, stuns and the rest"),
        }));
        row.Children.Add(Picks("Any pips", _pips, Enumerable.Range(0, CardFilter.ManyPips + 1).Select(n => n == CardFilter.ManyPips
            ? (n, $"{n}+", $"Cards that cost {n} pips or more")
            : (n, n.ToString(CultureInfo.InvariantCulture), $"Cards that cost {n} {(n == 1 ? "pip" : "pips")}"))));

        var last = new WrapPanel();
        var pvp = Pick("PvP only", $"Only cards that a level {_level} wizard may use in PvP");
        pvp.Margin = new Thickness(0, 0, 14, 8);
        pvp.Tapped += () => { _pvpOnly = !_pvpOnly; ApplyFilter(); };
        _restyle.Add(() => pvp.On = _pvpOnly);
        last.Children.Add(pvp);
        last.Children.Add(_searchBox = MakeSearchBox());
        row.Children.Add(last);
        return row;
    }

    private PickButton Pick(string text, string? tip)
    {
        var pick = new PickButton(text, minWidth: 34, tip) { Padding = new Thickness(9, 4, 9, 5), Margin = new Thickness(0, 0, 5, 8) };
        pick.Tapped += TakeKeys;        // a click on a choice gives the keys to the cards (the WPF PreviewMouseDown)
        return pick;
    }

    /// <summary>One group of choices. Any number can be on; the first button turns them all off, which shows everything.</summary>
    private WrapPanel Picks<T>(string all, HashSet<T> chosen, IEnumerable<(T Value, string Text, string Tip)> choices)
    {
        var group = new WrapPanel { Margin = new Thickness(0, 0, 14, 0) };
        var any = Pick(all, null);
        any.Tapped += () => { chosen.Clear(); ApplyFilter(); };
        _restyle.Add(() => any.On = chosen.Count == 0);
        group.Children.Add(any);
        foreach (var (value, text, tip) in choices)
        {
            var pick = Pick(text, tip);
            if (value is string school) PutMarkBefore(pick, school);
            pick.Tapped += () => { if (!chosen.Remove(value)) chosen.Add(value); ApplyFilter(); };
            _restyle.Add(() => pick.On = chosen.Contains(value));
            group.Children.Add(pick);
        }
        foreach (var restyle in _restyle) restyle();
        return group;
    }

    /// <summary>A school as a choice, with its mark.</summary>
    internal static PickButton SchoolPick(string school)
    {
        var pick = new PickButton(Palette.SchoolName(school), minWidth: 34, null) { VerticalAlignment = VerticalAlignment.Center };
        PutMarkBefore(pick, school);
        return pick;
    }

    /// <summary>Shows the whole card while the mouse rests on <paramref name="element"/>. The card is only made when it is needed.</summary>
    internal static void ShowCardOnHover(Element element, Spell spell, int level, bool item = false)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.ToolTip = new HoverTip(250, () =>
        {
            var card = new CardControl();
            card.Update(DisplayModels.Face(new CardView(0, spell, false, true) { IsItem = item }, level), selected: false);
            return card;
        }, HoverTip.Side.Left, () => HoverTip.OnScreen(element));
    }

    private static void PutMarkBefore(PickButton pick, string school)
    {
        var text = pick.Child;
        pick.Child = null;
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(SchoolMark(school, 20));
        if (text is not null) line.Children.Add(text);
        pick.Child = line;
        pick.Padding = new Thickness(6, 4, 9, 5);
    }

    private Border MakeSearchBox()
    {
        _search.FontSize = 16;
        _search.Foreground = GlTheme.Paper;
        _search.CaretBrush = GlTheme.Paper;
        _search.Hint = "Search card words";
        _search.HintBrush = GlTheme.Brush("#a9c1bd");
        _search.Padding = new Thickness(7, 0, 24, 0);
        _search.MaxLength = 60;

        var clear = new ClearMark { ToolTip = "Clear the search", Visibility = Visibility.Hidden };
        clear.Tapped += () => { _search.Text = ""; _search.Focus(); };

        _search.TextChanged += () =>
        {
            clear.Visibility = _search.Text.Length == 0 ? Visibility.Hidden : Visibility.Visible;
            ApplyFilter();
        };

        var inner = new Grid();
        inner.Children.Add(_search);
        inner.Children.Add(clear);
        return new Border
        {
            Child = inner, Width = 190, Height = 33, CornerRadius = new CornerRadius(8), Background = GlTheme.FeltDeep,
            BorderBrush = GlTheme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6), Margin = new Thickness(0, 0, 0, 8),
            VerticalAlignment = VerticalAlignment.Top,
        };
    }

    private void FillNothing()
    {
        var text = PageParts.Label("No card fits all of that.", 20, Palette.Paper, bold: true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.Margin = new Thickness(0, 0, 0, 12);
        var show = new ActionButton("Show all cards") { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0) };
        show.Click += ClearFilter;
        var stack = new StackPanel();
        stack.Children.Add(text);
        stack.Children.Add(show);
        _nothing.Child = stack;
        _nothing.Visibility = Visibility.Hidden;       // hidden, not collapsed: a collapsed box has no place until the next layout
    }

    internal void ClearFilter()
    {
        _schools.Clear();
        _groups.Clear();
        _pips.Clear();
        _pvpOnly = false;
        if (_search.Text.Length > 0) _search.Text = "";   // applies the filter
        else ApplyFilter();
    }

    private void ApplyFilter()
    {
        foreach (var restyle in _restyle) restyle();
        Shown = _filter.Apply(new CardQuery { Schools = _schools, Groups = _groups, Pips = _pips, PvPOnly = _pvpOnly, Level = _level, Text = _search.Text });
        _nothing.Visibility = Shown.Count == 0 ? Visibility.Visible : Visibility.Hidden;
        Page = 0;
        LayOut(keepPlace: false);
        FilterChanged?.Invoke();
    }

    // ---- scrolling and keys ----

    private double PageStep => Math.Max(LineStep, _viewport.RenderBounds.Height - 60);

    internal void ScrollBy(double distance) => _bar.Value = Math.Round(Math.Clamp(_bar.Value + distance, 0, _bar.Maximum));

    /// <summary>One page up (<paramref name="direction"/> below 0) or down (the WPF PageUp and PageDown).</summary>
    internal void PageBy(int direction) { if (_book) Turn(Math.Sign(direction)); else ScrollBy(Math.Sign(direction) * PageStep); }

    /// <summary>To the very top or the very bottom (the WPF Home and End; they are the cards' keys only, not while typing).</summary>
    internal void ScrollToEdge(bool end) { if (_book) Turn(end ? Pages : -Pages); else ScrollBy(end ? _bar.Maximum : -_bar.Maximum); }

    /// <summary>The keys go to the cards (a click beside the search box does this in WPF).</summary>
    private void TakeKeys() => Focus();

    public override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (_book) Turn(-Math.Sign(e.Delta)); else ScrollBy(-e.Delta * LineStep);
        e.Handled = true;
        // The cards moved under a mouse that did not: the host finds what is under it again, so the ring and the tip are on the card that is there now (WPF does this itself).
        OwnerHost?.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)e.Position.X, (int)e.Position.Y));
    }

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        // Only a click nothing else took comes here (the search box and the choices take theirs): the keys go back to the cards.
        TakeKeys();
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        // The arrow keys also work while the search box has the keys, which pass them up to here.
        double? move = e.Key switch
        {
            Key.Up => -LineStep,
            Key.Down => LineStep,
            _ => null,
        };
        if (move is not { } distance) return;
        if (_book) Turn(Math.Sign(distance)); else ScrollBy(distance);
        e.Handled = true;
    }

    // ---- rows ----

    /// <summary>The sheet was given a size: the list is worked out again, and the card that was at the top stays there.</summary>
    private void Sized() => LayOut(keepPlace: true);

    /// <summary>Works out every row for the current cards and width. <paramref name="keepPlace"/>: after a resize the card
    /// that was at the top stays there; after a filter change the list starts again from the top.</summary>
    private void LayOut(bool keepPlace)
    {
        double width = _viewport.RenderBounds.Width, view = _viewport.RenderBounds.Height;
        if (width <= 0 || view <= 0) return;

        var top = keepPlace ? _rows.FirstOrDefault(r => r.Count > 0 && r.Top + r.Height > _bar.Value) : default;
        double into = _bar.Value - top.Top;
        bool atStart = _bar.Value <= 0;

        _columns = Math.Max(1, (int)((width + Gap) / (CardControl.CardWidth + Gap)));
        if (_book) { LayOutBook(view, keepPlace); return; }
        _rows.Clear();
        double y = TopSpace;
        for (int i = 0; i < Shown.Count;)
        {
            string school = Shown[i].SchoolId;
            int end = i;
            while (end < Shown.Count && Same(Shown[end].SchoolId, school)) end++;
            Heading(school).SetCount(CountWords(end - i));
            _rows.Add(new Row(y, HeadingHeight, school, i, 0));
            y += HeadingHeight;
            for (; i < end; i += _columns)
            {
                _rows.Add(new Row(y, RowHeight, school, i, Math.Min(_columns, end - i)));
                y += RowHeight;
            }
            i = end;
        }

        double offset = 0;
        if (keepPlace && !atStart && top.Count > 0)
            offset = _rows.First(r => r.Count > 0 && top.First < r.First + r.Count).Top + into;

        _layingOut = true;   // the bar moves in two steps here; only the last one is worth drawing
        _bar.Maximum = Math.Max(0, Math.Ceiling(y - view));
        _bar.ViewportSize = view;
        _bar.LargeChange = PageStep;
        _bar.Visibility = _bar.Maximum > 0 ? Visibility.Visible : Visibility.Hidden;
        _bar.Value = Math.Round(Math.Clamp(offset, 0, _bar.Maximum));
        _layingOut = false;
        ShowRows();
    }

    // ---- [new look] the book of the deck editor (user, 2026-12-29: like the deck of career mode): six large cards on a page, no headings and no bar, the choices are drawn by the page

    public const int BookAcross = 3, BookPage = 2 * BookAcross;
    /// <summary>Room beside a card for the dots of its copies.</summary>
    public const double BookDots = 26;
    /// <summary>The top of the first row: a star stands a little over its card.</summary>
    public const double BookTop = 14;
    private bool _book;

    /// <summary>The first card that is on the page is that many pages in.</summary>
    internal int Page { get; private set; }
    internal int Pages => Math.Max(1, (Shown.Count + BookPage - 1) / BookPage);
    /// <summary>Another page is open.</summary>
    internal event Action? Turned;

    internal void Turn(int by)
    {
        int to = Math.Clamp(Page + by, 0, Pages - 1);
        if (to == Page) return;
        Page = to;
        LayOut(keepPlace: true);
        Turned?.Invoke();
    }

    /// <summary>Makes the cards a book and gives its search box, which stands somewhere else then.</summary>
    internal Border AsBook()
    {
        _book = true;
        Margin = new Thickness(0);
        _bar.Visibility = Visibility.Collapsed;
        _filters!.Visibility = Visibility.Collapsed;
        var box = _searchBox!;
        ((Panel)box.Parent!).Children.Remove(box);
        box.Margin = new Thickness(0);
        return box;
    }

    private void LayOutBook(double view, bool keepPlace)
    {
        _columns = BookAcross;
        Page = keepPlace ? Math.Clamp(Page, 0, Pages - 1) : 0;
        _rows.Clear();
        for (int i = 0; i < Shown.Count; i += BookAcross)
            _rows.Add(new Row(BookTop + i / BookAcross * view / 2, view / 2 - (i / BookAcross % 2) * BookTop, Shown[i].SchoolId, i, Math.Min(BookAcross, Shown.Count - i)));
        _layingOut = true;
        _bar.Maximum = (Pages - 1) * view;
        _bar.ViewportSize = view;
        _bar.Value = Page * view;
        _layingOut = false;
        ShowRows();
    }

    internal IReadOnlyList<string> Schools => _filter.Schools;
    internal IReadOnlyCollection<CardGroup> PickedGroups => _groups;
    internal IReadOnlyCollection<int> PickedPips => _pips;
    internal bool PvPOnly => _pvpOnly;
    internal void Toggle(CardGroup kind) { if (!_groups.Remove(kind)) _groups.Add(kind); ApplyFilter(); }
    internal void TogglePips(int pips) { if (!_pips.Remove(pips)) _pips.Add(pips); ApplyFilter(); }
    internal void TogglePvP() { _pvpOnly = !_pvpOnly; ApplyFilter(); }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Moves the sheet to the scroll position and makes sure exactly the cards of the rows in view are on it. A
    /// control that already shows a wanted card keeps it; the others are filled again with the cards that are missing.</summary>
    private void ShowRows()
    {
        double offset = _bar.Value;
        _content.SetShift(offset);
        double from = offset, to = from + _viewport.RenderBounds.Height;
        if (from != _from) (_down, _from) = (from > _from, from);

        var wanted = new Dictionary<Spell, Point>(ReferenceEqualityComparer.Instance);
        var headings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        double step = CardControl.CardWidth + Gap, left = Math.Max(0, Math.Floor((_viewport.RenderBounds.Width + Gap - _columns * step) / 2));
        if (_book) (step, left) = (_viewport.RenderBounds.Width / BookAcross, (_viewport.RenderBounds.Width / BookAcross - CardControl.CardWidth + BookDots) / 2);
        foreach (var row in _rows)
        {
            if (row.Top + row.Height <= from) continue;
            if (row.Top >= to) break;
            if (row.Count == 0)
            {
                headings.Add(row.School);
                Place(Heading(row.School), left, row.Top);
            }
            for (int c = 0; c < row.Count; c++)
                wanted[Shown[row.First + c]] = new Point(left + c * step, row.Top);
        }
        foreach (var (school, heading) in _headings)
            if (!headings.Contains(school)) heading.Visibility = Visibility.Collapsed;

        var free = new Stack<Slot>();
        foreach (var slot in _slots)
        {
            if (slot.Spell is { } has && wanted.Remove(has, out var at)) Show(slot, at);
            else free.Push(slot);
        }
        // What is ready beside the view stays, and what just went out of it.
        var near = new Dictionary<Spell, Point>(ReferenceEqualityComparer.Instance);
        foreach (var row in Beside(from, to))
            for (int c = 0; c < row.Count; c++) near[Shown[row.First + c]] = new Point(left + c * step, row.Top);
        var rest = free.ToArray();
        free.Clear();
        foreach (var slot in rest)
        {
            if (slot.Spell is { } has && near.Remove(has, out var at)) Show(slot, at, ahead: true);
            else free.Push(slot);
        }
        _newInView = wanted.Count > 0;
        foreach (var (spell, at) in wanted) Show(Filled(free.TryPop(out var slot) ? slot : NewSlot(), spell), at);
        foreach (var slot in free) slot.Visibility = Visibility.Collapsed;
        AskAround(from, to);
        _next.Clear();
        foreach (var (spell, at) in near) _next.Enqueue((spell, at));
        if (_next.Count > 0) OwnerHost?.Run(this);
    }

    private Slot NewSlot()
    {
        var slot = new Slot(this) { OwnerHost = OwnerHost };
        _slots.Add(slot);
        _content.Add(slot);
        return slot;
    }

    private Slot Filled(Slot slot, Spell spell)
    {
        Fills++;
        slot.Fill(spell, _level, _stacks ? VersionsOf(spell).Count : 1);
        SetBadge(slot);
        return slot;
    }

    private void Show(Slot slot, Point at, bool ahead = false)
    {
        slot.Ahead = ahead;
        Place(slot, at.X, at.Y);
    }

    // ---- the rows beside the view ----

    /// <summary>A row is up to 13 cards, and all of them at once took five frames and more. So the next rows are made out of view, <see cref="AtOnce"/> cards in a frame.</summary>
    private readonly Queue<(Spell Spell, Point At)> _next = new();
    private const int AtOnce = 2;
    /// <summary>A card that is made for the first time can take longer than this: then it is the only one in its frame.</summary>
    private static readonly TimeSpan Enough = TimeSpan.FromMilliseconds(3);
    private bool _down = true, _newInView;
    private double _from;

    /// <summary>The two rows that come next and the one that just went, the nearest first.</summary>
    private IEnumerable<Row> Beside(double from, double to)
    {
        var below = _rows.Where(r => r.Count > 0 && r.Top >= to).Take(_down ? 2 : 1);
        var above = _rows.Where(r => r.Count > 0 && r.Top + r.Height <= from).Reverse().Take(_down ? 1 : 2);
        return _down ? below.Concat(above) : above.Concat(below);
    }

    /// <summary>Every frame while there is something to make ready. False = done.</summary>
    bool ITickable.Advance(double seconds)
    {
        if (!IsOnPage)
        {
            PaintedArt.Moving = false;
            return false;
        }
        bool waits = _newInView;
        _newInView = false;
        PaintedArt.Moving = !waits && (_next.Count > 0 || PaintedArt.IsMissing);     // what nobody sees yet is no reason to wait, new cards in view come with their pictures
        if (!waits) PrepareSome();
        return _next.Count > 0 || PaintedArt.Moving;
    }

    private bool IsOnPage
    {
        get
        {
            Element top = this;
            while (top.Parent is { } up) top = up;
            return top == OwnerHost?.Root;
        }
    }

    /// <summary>One frame's share of <see cref="_next"/>.</summary>
    internal void PrepareSome()
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < AtOnce && Stopwatch.GetElapsedTime(start) < Enough && _next.TryDequeue(out var card); i++)
            Show(Filled(_slots.FirstOrDefault(s => s.Visibility != Visibility.Visible) ?? NewSlot(), card.Spell), card.At, ahead: true);
    }

    /// <summary>Has the pictures of the next page and of the one before painted, so scrolling does not wait for them.</summary>
    private void AskAround(double from, double to)
    {
        double page = to - from;
        foreach (var row in _rows.Where(r => r.Top < to + page && r.Top + r.Height > from - page).OrderBy(r => r.Top >= from ? r.Top - from : page + from - r.Top))
            for (int c = 0; c < row.Count; c++) CardArt.Ask(Shown[row.First + c].PictureKey, Palette.SchoolColour(Shown[row.First + c].SchoolId));
    }

    /// <summary>Puts a card or a heading on its place of the sheet. One that is where it was and is filled as it was is left alone; a new or moved one is measured and
    /// arranged here, so a scroll needs no layout of the whole page.</summary>
    private void Place(Cell cell, double x, double y)
    {
        bool same = !cell.Dirty && cell.Visibility == Visibility.Visible && cell.At.X == x && cell.At.Y == y;
        if (same) return;
        cell.At = new Point(x, y);
        cell.Dirty = false;
        cell.Visibility = Visibility.Visible;
        cell.Measure(cell.Natural);
        _content.Arrange(cell);
    }

    private void SetBadge(Slot slot)
    {
        if (slot.Spell is not { } spell) return;
        slot.SetBadge(BadgeOf?.Invoke(spell), _book ? -26 : -18);
        slot.SetStar(StarOf?.Invoke(spell) ?? false);
    }

    private SchoolHeading Heading(string school)
    {
        if (_headings.TryGetValue(school, out var heading)) return heading;
        heading = new SchoolHeading(school);
        _headings[school] = heading;
        _content.Add(heading);
        return heading;
    }

    // ---- the pieces ----

    /// <summary>The window onto the sheet: it clips what the sheet shows, takes the mouse over its whole area (the wheel, and a click that the cards do not take),
    /// and tells the browser when it has a new size (the WPF <c>SizeChanged</c>).</summary>
    private sealed class Viewport : Element
    {
        private readonly CardBrowser _owner;
        private readonly Sheet _sheet;
        private Size _last;

        public Viewport(CardBrowser owner, Sheet sheet)
        {
            (_owner, _sheet) = (owner, sheet);
            AddChild(sheet);
        }

        public override Rect? ClipToBounds => RenderBounds;

        protected override bool HitSelf(Point p) => RenderBounds.Contains(p);

        public override Element? HitTest(Point p) => RenderBounds.Contains(p) ? base.HitTest(p) : null;

        protected override Size MeasureOverride(Size available)
        {
            _sheet.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return Size.Empty;      // the window takes the room it is given, not the room of all the cards
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _sheet.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, finalSize.Width, finalSize.Height));
            if (finalSize != _last)
            {
                _last = finalSize;
                _owner.Sized();
            }
            return finalSize;
        }
    }

    /// <summary>The cards and headings, on a sheet that is shifted up by the scroll (a render transform, as the WPF <c>TranslateTransform</c>): the places of the cells are
    /// the same wherever it is scrolled, and the mouse is moved back by the shift to find what is under it.</summary>
    private sealed class Sheet : Element
    {
        private double _shift;

        public void SetShift(double shift)
        {
            _shift = shift;
            RenderTransform = shift == 0 ? null : Matrix2D.Translate(0, (float)-shift);
        }

        public void Add(Cell cell) => AddChild(cell);

        /// <summary>Arranges one cell on its place (the place is its own, in the sheet's space).</summary>
        public void Arrange(Cell cell) => cell.Arrange(new Rect(RenderBounds.X + cell.At.X, RenderBounds.Y + cell.At.Y, cell.DesiredSize.Width, cell.DesiredSize.Height));

        protected override bool HitSelf(Point p) => false;

        public override Element? HitTest(Point p) => base.HitTest(new Point(p.X, p.Y + _shift));

        protected override Size MeasureOverride(Size available)
        {
            foreach (var child in VisualChildren)
                if (child is Cell { Visibility: Visibility.Visible } cell) cell.Measure(cell.Natural);
            return Size.Empty;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (var child in VisualChildren)
                if (child is Cell { Visibility: Visibility.Visible } cell) Arrange(cell);
            return finalSize;
        }
    }

    /// <summary>A card or a heading on the sheet: where it is, its natural size, and whether it has to be measured again.</summary>
    private abstract class Cell : Border
    {
        public Point At;
        public bool Dirty = true;
        public abstract Size Natural { get; }
    }

    /// <summary>The place of one card. The card itself takes no mouse: its own hover and right click discard a card from a
    /// hand, which means nothing here.</summary>
    private sealed class Slot : Cell
    {
        private readonly CardBrowser _owner;
        private readonly CardControl _card = new() { IsHitTestVisible = false };
        private readonly Border _hover = new()
        {
            BorderBrush = GlTheme.Paper, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Margin = new Thickness(-3),
            IsHitTestVisible = false, Visibility = Visibility.Hidden,
        };
        private readonly TextBlock _badgeText = PageParts.Label("", 14, Palette.Paper, bold: true);
        private readonly Border _badge;
        private readonly StarGlyph _star = new();

        public Slot(CardBrowser owner)
        {
            _owner = owner;
            Width = CardControl.CardWidth;
            Height = CardControl.CardHeight;
            _badge = new Border
            {
                Child = _badgeText, Background = GlTheme.FeltDeep, BorderBrush = GlTheme.Paper, BorderThickness = new Thickness(1.6),
                CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 0, 9, 2), Margin = new Thickness(0, 0, 0, -18),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false, Visibility = Visibility.Hidden,
            };
            var stack = new Grid();
            stack.Children.Add(_card);
            stack.Children.Add(_hover);
            stack.Children.Add(_badge);
            stack.Children.Add(_star);
            Child = stack;
        }

        public override Size Natural => new(CardControl.CardWidth, CardControl.CardHeight);

        public Spell? Spell { get; private set; }

        /// <summary>It is ready beside the view, nobody sees it yet. It is drawn once all the same, so its pictures and words are on the graphics card when it comes in.</summary>
        public bool Ahead { get; set; }
        private int _drawn;

        internal override bool Unseen => Ahead && _drawn > 0;

        public override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            _drawn++;
        }

        protected override bool HitSelf(Point p) => RenderBounds.Contains(p);

        /// <param name="versions">How many it stands for. Its letter is only shown when a filter left out the card itself.</param>
        public void Fill(Spell spell, int level, int versions)
        {
            Spell = spell;
            _drawn = 0;
            Dirty = true;
            var face = DisplayModels.Face(new CardView(0, spell, false, true), level);
            _card.Update(versions > 1 ? face with { Versions = versions, Letter = spell.Version } : face, selected: false);
            ToolTip = _card.ToolTip;
        }

        /// <param name="low">How far it hangs under the card: in the book it leaves the mana of the card free.</param>
        public void SetBadge(string? text, double low)
        {
            _badge.Margin = new Thickness(0, 0, 0, low);
            if ((_badgeText.Text == (text ?? "")) && (_badge.Visibility == Visibility.Visible) == !string.IsNullOrEmpty(text)) return;
            _badgeText.Text = text ?? "";
            _badge.Visibility = string.IsNullOrEmpty(text) ? Visibility.Hidden : Visibility.Visible;
            Dirty = true;
        }

        /// <summary>[U37] True while the small star of a card gained since the deck editor was last left is on the tile.</summary>
        public bool Starred => _star.Visibility == Visibility.Visible;

        public void SetStar(bool on)
        {
            if (Starred == on) return;
            _star.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            Dirty = true;
        }

        /// <summary>The words of the badge now, or null.</summary>
        public string? Badge => _badge.Visibility == Visibility.Visible ? _badgeText.Text : null;

        public override void OnMouseEnter(MouseEventArgs e) => _hover.Visibility = Visibility.Visible;
        public override void OnMouseLeave(MouseEventArgs e) => _hover.Visibility = Visibility.Hidden;

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (Spell is null) return;
            _owner.TakeKeys();
            if (e.Button == MouseButton.Left) _owner.CardClicked?.Invoke(Spell);
            else if (e.Button == MouseButton.Right) _owner.CardRightClicked?.Invoke(Spell);
            else return;
            e.Handled = true;
        }
    }

    /// <summary>Where a school starts: its mark, its name and how many of its cards are shown.</summary>
    private sealed class SchoolHeading : Cell
    {
        private readonly TextBlock _count = PageParts.Label("", 16, Palette.Paper);

        public SchoolHeading(string school)
        {
            Height = HeadingHeight;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var mark = SchoolMark(school, 30);
            mark.Margin = new Thickness(0, 0, 9, 0);
            var name = PageParts.Label(Palette.SchoolName(school), 22, Palette.Paper, bold: true);
            name.VerticalAlignment = VerticalAlignment.Center;
            _count.VerticalAlignment = VerticalAlignment.Center;
            _count.Margin = new Thickness(12, 4, 0, 0);
            line.Children.Add(mark);
            line.Children.Add(name);
            line.Children.Add(_count);
            Child = line;
        }

        public override Size Natural => new(double.PositiveInfinity, HeadingHeight);

        /// <summary>The words beside the name now.</summary>
        public string Count => _count.Text;

        public void SetCount(string text)
        {
            if (_count.Text == text) return;
            _count.Text = text;
            Dirty = true;
        }
    }

    /// <summary>The small × in the search box that empties it.</summary>
    private sealed class ClearMark : Element
    {
        public event Action? Tapped;

        public ClearMark()
        {
            HorizontalAlignment = HorizontalAlignment.Right;
            Width = 28;
        }

        public override void OnRender(DrawingContext dc)
        {
            var (w, h) = dc.Fonts.Atlas(true, 20).Measure("×", kern: true);
            dc.DrawText("×", true, 20, GlTheme.Paper, new Point(RenderBounds.X + (RenderBounds.Width - w) / 2, RenderBounds.Y + (RenderBounds.Height - h) / 2));
        }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left) return;
            Tapped?.Invoke();
            e.Handled = true;
        }
    }

    internal static string CountText(int cards) => cards == 1 ? "1 card" : $"{cards} cards";

    /// <summary>A school's own mark on a round patch of its colour. A school without one gets a plain ring.</summary>
    internal static Border SchoolMark(string school, double size)
    {
        string colour = Palette.SchoolColour(school);
        var ink = GlTheme.Blend(colour, Palette.Paper, 0.12);
        Element glyph = Palette.IsKnownSchool(school)
            ? new SchoolMarkGlyph(school, ink.Color)
            : new RingGlyph(ink, size * 0.1);
        glyph.Margin = new Thickness(size * 0.14);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = GlTheme.Brush(colour),
            BorderBrush = ink, BorderThickness = new Thickness(1.2), Child = glyph, Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
        };
    }

    /// <summary>[U37] The small gold star on the top right corner of a tile (the name keeps its room): a five-pointed path in a 0 to 100 box, scaled to fit (the WPF twin is a <c>Path</c> of the same points).</summary>
    private sealed class StarGlyph : Element
    {
        private static readonly Geometry Shape = GlTheme.ParseGeometry("M50 3 L61 37 L97 37 L68 58 L79 92 L50 71 L21 92 L32 58 L3 37 L39 37 Z");
        private static readonly Brush Fill = GlTheme.Brush("#ffd23f");
        private static readonly Pen Edge = CardShapes.RoundPen("#7a5a00", 6);

        public StarGlyph()
        {
            Width = 26;
            Height = 26;
            HorizontalAlignment = HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Top;
            Margin = NewLook.On ? new Thickness(0, -19, -14, 0) : new Thickness(0, -16, -12, 0);       // a name of the new look is wider: its last letter stays clear of the leg
            IsHitTestVisible = false;
            Visibility = Visibility.Hidden;
        }

        public override void OnRender(DrawingContext dc)
        {
            double side = Math.Min(RenderBounds.Width, RenderBounds.Height);
            if (side <= 0) return;
            double k = side / 100.0;
            dc.PushTransform(new Matrix2D((float)k, 0, 0, (float)k, (float)(RenderBounds.X + (RenderBounds.Width - side) / 2), (float)(RenderBounds.Y + (RenderBounds.Height - side) / 2)));
            dc.DrawGeometry(Fill, Edge, Shape);
            dc.Pop();
        }
    }

    /// <summary>The plain ring of a school that has no mark of its own.</summary>
    private sealed class RingGlyph : Element
    {
        private readonly Pen _pen;

        public RingGlyph(Brush ink, double thickness)
        {
            _pen = new Pen(ink, thickness);
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(RenderBounds.Width, RenderBounds.Height) / 2 - _pen.Thickness / 2;
            dc.DrawEllipse(null, _pen, new Point(RenderBounds.X + RenderBounds.Width / 2, RenderBounds.Y + RenderBounds.Height / 2), r, r);
        }
    }

    /// <summary>A place of the window in the units of an element that stands in a scaled part; the same place where nothing is scaled.</summary>
    internal static Point Inside(Element e, Point p)
    {
        if (e.Parent is { } parent) p = Inside(parent, p);
        return e.RenderTransform is { M11: > 0, M22: > 0 } m ? new Point(e.RenderBounds.X + (p.X - e.RenderBounds.X) / m.M11, e.RenderBounds.Y + (p.Y - e.RenderBounds.Y) / m.M22) : p;
    }

    /// <summary>A flat scroll bar in the house colours: no arrows, a rounded thumb on a dark track. It is the WPF <c>ScrollBar</c> with the house style, with the
    /// thumb dragged by the host's implicit capture (the element that was hit on the press gets the moves until the release).</summary>
    private sealed class Bar : Element
    {
        private const double MinThumb = 40;
        private static Brush Track => GlTheme.Brush(NewLook.On ? PageLook.Groove : "#163a3c");
        private static Brush Thumb => GlTheme.Brush(NewLook.On ? PageLook.Grip : "#5b8f8d");
        private static Brush ThumbOver => GlTheme.Brush(NewLook.On ? PageLook.GripOver : "#86b3af");
        private double _value, _max;
        private bool _dragging, _overThumb;
        private double _dragFrom, _dragValue;

        /// <summary>The value changed, whoever changed it.</summary>
        public event Action? ValueChanged;

        public double Value
        {
            get => _value;
            set
            {
                double next = Math.Clamp(value, 0, _max);
                if (next == _value) return;
                _value = next;
                ValueChanged?.Invoke();
            }
        }

        public double Maximum
        {
            get => _max;
            set
            {
                _max = Math.Max(0, value);
                if (_value > _max) { _value = _max; ValueChanged?.Invoke(); }
            }
        }

        public double ViewportSize { get; set; }
        public double LargeChange { get; set; }

        private Rect ThumbRect
        {
            get
            {
                double h = RenderBounds.Height;
                double len = _max <= 0 ? h : Math.Clamp(h * ViewportSize / (_max + ViewportSize), Math.Min(MinThumb, h), h);
                double top = _max <= 0 ? 0 : (h - len) * _value / _max;
                return new Rect(RenderBounds.X, RenderBounds.Y + top, RenderBounds.Width, len);
            }
        }

        public override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Track, null, RenderBounds, 7, 7);
            var t = ThumbRect;
            dc.DrawRoundedRectangle(_dragging || _overThumb ? ThumbOver : Thumb, null, new Rect(t.X + 2, t.Y + 2, Math.Max(0, t.Width - 4), Math.Max(0, t.Height - 4)), 5, 5);
        }

        protected override bool HitSelf(Point p) => RenderBounds.Contains(p);

        public override void OnMouseMove(MouseEventArgs e)
        {
            var at = Inside(this, e.Position);
            _overThumb = ThumbRect.Contains(at);
            if (!_dragging) return;
            double travel = RenderBounds.Height - ThumbRect.Height;
            if (travel > 0) Value = Math.Round(_dragValue + (at.Y - _dragFrom) / travel * _max);
            e.Handled = true;
        }

        public override void OnMouseLeave(MouseEventArgs e) => _overThumb = false;

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left) return;
            var at = Inside(this, e.Position);
            var thumb = ThumbRect;
            if (thumb.Contains(at))
            {
                _dragging = true;
                (_dragFrom, _dragValue) = (at.Y, _value);
            }
            else Value = Math.Round(_value + (at.Y < thumb.Top ? -LargeChange : LargeChange));
            e.Handled = true;
        }

        public override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left) return;
            _dragging = false;
            e.Handled = true;
        }
    }
}
