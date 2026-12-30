using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>A set of cards to look through: a filter row on top, and under it every matching card as the real
/// <see cref="CardControl"/>, in blocks with the school's name above each. Only the rows in view exist as controls, and they
/// are used again while scrolling, so the number of cards does not matter. The owner decides what a click does
/// (<see cref="CardClicked"/>), also when a card stands for several versions (<see cref="VersionsOf"/>), and may put a small badge on any card (<see cref="BadgeOf"/>).</summary>
internal sealed class CardBrowser : Grid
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
    private readonly Canvas _viewport = new() { ClipToBounds = true, Background = Brushes.Transparent };
    private readonly Canvas _content = new();
    private readonly TranslateTransform _shift = new();
    private readonly ScrollBar _bar = new() { Orientation = Orientation.Vertical, Focusable = false, Width = 14, Style = BarStyle() };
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
        FocusVisualStyle = null;

        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        if (filters)
        {
            var row = _filters = FilterRow();
            SetColumnSpan(row, 2);
            Children.Add(row);
        }

        _content.RenderTransform = _shift;
        _viewport.Children.Add(_content);
        SetRow(_viewport, 1);
        Children.Add(_viewport);

        FillNothing();
        SetRow(_nothing, 1);
        Children.Add(_nothing);

        _bar.Margin = new Thickness(8, 0, 0, 0);
        SetRow(_bar, 1);
        SetColumn(_bar, 1);
        Children.Add(_bar);

        _bar.ValueChanged += (_, _) => { if (!_layingOut) ShowRows(); };
        _viewport.SizeChanged += (_, _) => LayOut(keepPlace: true);
        MouseWheel += (_, e) => { if (_book) Turn(-Math.Sign(e.Delta)); else ScrollBy(-e.Delta / 120.0 * LineStep); e.Handled = true; };
        PreviewKeyDown += OnKey;
        Unloaded += (_, _) => { Doodles.Moving = false; Prepare(false); };
        // A click beside the search box gives the keys back to the cards.
        PreviewMouseDown += (_, _) => { if (!_search.IsMouseOver) Focus(); };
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

    internal TextBox SearchField => _search;

    public void RefreshBadges()
    {
        foreach (var slot in _slots) SetBadge(slot);
    }

    // ---- what the tests look at ----

    internal double Offset => _bar.Value;
    internal double MaxOffset => _bar.Maximum;
    internal int ControlCount => _slots.Count;

    internal IEnumerable<(Spell Spell, FrameworkElement Control)> Live =>
        _slots.Where(s => s.Spell is not null && s.Visibility == Visibility.Visible && !s.Ahead).Select(s => (s.Spell!, (FrameworkElement)s));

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
        last.Children.Add(_searchBox = SearchBox());
        row.Children.Add(last);
        return row;
    }

    private static StartScreen.PickButton Pick(string text, string? tip) =>
        new(text, minWidth: 34, tip) { Padding = new Thickness(9, 4, 9, 5), Margin = new Thickness(0, 0, 5, 8) };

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
    internal static StartScreen.PickButton SchoolPick(string school)
    {
        var pick = new StartScreen.PickButton(Palette.SchoolName(school), minWidth: 34, null) { VerticalAlignment = VerticalAlignment.Center };
        PutMarkBefore(pick, school);
        return pick;
    }

    /// <summary>Shows the whole card while the mouse rests on <paramref name="element"/>. The card is only made when it is needed.</summary>
    internal static void ShowCardOnHover(FrameworkElement element, Spell spell, int level, bool item = false)
    {
        var tip = new ToolTip { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = false };
        element.ToolTip = tip;
        ToolTipService.SetInitialShowDelay(element, 250);
        ToolTipService.SetPlacement(element, PlacementMode.Left);
        element.ToolTipOpening += (_, _) =>
        {
            if (tip.Content is not null) return;
            var card = new CardControl();
            card.Update(DisplayModels.Face(new CardView(0, spell, false, true) { IsItem = item }, level), selected: false);
            tip.Content = card;
        };
    }

    private static void PutMarkBefore(StartScreen.PickButton pick, string school)
    {
        var text = pick.Child;
        pick.Child = null;
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(SchoolMark(school, 20));
        line.Children.Add(text);
        pick.Child = line;
        pick.Padding = new Thickness(6, 4, 9, 5);
    }

    private Border SearchBox()
    {
        _search.FontFamily = Theme.Body;
        _search.FontSize = 16;
        _search.Foreground = Theme.Paper;
        _search.CaretBrush = Theme.Paper;
        _search.Background = Brushes.Transparent;
        _search.BorderThickness = new Thickness(0);
        _search.VerticalContentAlignment = VerticalAlignment.Center;
        _search.Padding = new Thickness(6, 0, 24, 0);
        _search.MaxLength = 60;

        var hint = Theme.Label("Search card words", 15, Theme.Body, "#a9c1bd");
        hint.Margin = new Thickness(9, 0, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.IsHitTestVisible = false;

        var clear = Theme.Label("×", 20, Theme.Heading, Palette.Paper, bold: true);
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        clear.VerticalAlignment = VerticalAlignment.Center;
        clear.Padding = new Thickness(7, 0, 8, 3);
        clear.Background = Brushes.Transparent;
        clear.Cursor = Cursors.Hand;
        clear.ToolTip = "Clear the search";
        clear.Visibility = Visibility.Collapsed;
        clear.MouseLeftButtonDown += (_, e) => { _search.Clear(); _search.Focus(); e.Handled = true; };

        _search.TextChanged += (_, _) =>
        {
            bool empty = _search.Text.Length == 0;
            hint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            ApplyFilter();
        };

        var inner = new Grid();
        inner.Children.Add(hint);
        inner.Children.Add(_search);
        inner.Children.Add(clear);
        return new Border
        {
            Child = inner, Width = 190, Height = 33, CornerRadius = new CornerRadius(8), Background = Theme.FeltDeep,
            BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6), Margin = new Thickness(0, 0, 0, 8),
            VerticalAlignment = VerticalAlignment.Top,
        };
    }

    private void FillNothing()
    {
        var text = Theme.Label("No card fits all of that.", 20, Theme.Heading, Palette.Paper, bold: true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.Margin = new Thickness(0, 0, 0, 12);
        var show = new ActionButton("Show all cards") { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0) };
        show.Click += (_, _) => ClearFilter();
        var stack = new StackPanel();
        stack.Children.Add(text);
        stack.Children.Add(show);
        _nothing.Child = stack;
        _nothing.Visibility = Visibility.Collapsed;
    }

    internal void ClearFilter()
    {
        _schools.Clear();
        _groups.Clear();
        _pips.Clear();
        _pvpOnly = false;
        if (_search.Text.Length > 0) _search.Clear();   // applies the filter
        else ApplyFilter();
    }

    private void ApplyFilter()
    {
        foreach (var restyle in _restyle) restyle();
        Shown = _filter.Apply(new CardQuery { Schools = _schools, Groups = _groups, Pips = _pips, PvPOnly = _pvpOnly, Level = _level, Text = _search.Text });
        _nothing.Visibility = Shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Page = 0;
        LayOut(keepPlace: false);
        FilterChanged?.Invoke();
    }

    // ---- scrolling ----

    private double PageStep => Math.Max(LineStep, _viewport.ActualHeight - 60);

    private void ScrollBy(double distance) => _bar.Value = Math.Round(Math.Clamp(_bar.Value + distance, 0, _bar.Maximum));

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool typing = _search.IsKeyboardFocusWithin;
        double? move = e.Key switch
        {
            Key.Up => -LineStep,
            Key.Down => LineStep,
            Key.PageUp => -PageStep,
            Key.PageDown => PageStep,
            Key.Home when !typing => -_bar.Maximum,
            Key.End when !typing => _bar.Maximum,
            _ => null,
        };
        if (move is not { } distance) return;
        if (_book) Turn(e.Key is Key.Home ? -Pages : e.Key is Key.End ? Pages : Math.Sign(distance)); else ScrollBy(distance);
        e.Handled = true;
    }

    // ---- rows ----

    /// <summary>Works out every row for the current cards and width. <paramref name="keepPlace"/>: after a resize the card
    /// that was at the top stays there; after a filter change the list starts again from the top.</summary>
    private void LayOut(bool keepPlace)
    {
        double width = _viewport.ActualWidth, view = _viewport.ActualHeight;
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
        _bar.SmallChange = LineStep;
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
        _shift.Y = -_bar.Value;
        double from = _bar.Value, to = from + _viewport.ActualHeight;
        if (from != _from) (_down, _from) = (from > _from, from);

        var wanted = new Dictionary<Spell, Point>(ReferenceEqualityComparer.Instance);
        var headings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        double step = CardControl.CardWidth + Gap, left = Math.Max(0, Math.Floor((_viewport.ActualWidth + Gap - _columns * step) / 2));
        if (_book) (step, left) = (_viewport.ActualWidth / BookAcross, (_viewport.ActualWidth / BookAcross - CardControl.CardWidth + BookDots) / 2);
        foreach (var row in _rows)
        {
            if (row.Top + row.Height <= from) continue;
            if (row.Top >= to) break;
            if (row.Count == 0)
            {
                headings.Add(row.School);
                Put(Heading(row.School), left, row.Top);
            }
            for (int c = 0; c < row.Count; c++)
                wanted[Shown[row.First + c]] = new Point(left + c * step, row.Top);
        }
        foreach (var (school, heading) in _headings)
            heading.Visibility = headings.Contains(school) ? Visibility.Visible : Visibility.Collapsed;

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
        foreach (var (spell, at) in wanted)
        {
            Show(Filled(free.TryPop(out var slot) ? slot : NewSlot(), spell), at);
        }
        foreach (var slot in free) slot.Visibility = Visibility.Collapsed;
        AskAround(from, to);
        _next.Clear();
        foreach (var (spell, at) in near) _next.Enqueue((spell, at));
        Prepare(_next.Count > 0);
    }

    private Slot NewSlot()
    {
        var slot = new Slot();
        slot.MouseLeftButtonDown += (_, e) => { CardClicked?.Invoke(slot.Spell!); e.Handled = true; };
        slot.MouseRightButtonDown += (_, e) => { CardRightClicked?.Invoke(slot.Spell!); e.Handled = true; };
        _slots.Add(slot);
        _content.Children.Add(slot);
        return slot;
    }

    private Slot Filled(Slot slot, Spell spell)
    {
        Fills++;
        slot.Fill(spell, _level, _stacks ? VersionsOf(spell).Count : 1);
        SetBadge(slot);
        return slot;
    }

    // ---- the rows beside the view ----

    /// <summary>A row is up to 13 cards, and all of them at once took five frames and more. So the next rows are made out of view, <see cref="AtOnce"/> cards in a frame.</summary>
    private readonly Queue<(Spell Spell, Point At)> _next = new();
    private const int AtOnce = 2;
    /// <summary>A card that is drawn for the first time can take longer than this: then it is the only one in its frame.</summary>
    private static readonly TimeSpan Enough = TimeSpan.FromMilliseconds(3);
    private bool _down = true, _preparing, _newInView;
    private double _from;

    /// <summary>The two rows that come next and the one that just went, the nearest first.</summary>
    private IEnumerable<Row> Beside(double from, double to)
    {
        var below = _rows.Where(r => r.Count > 0 && r.Top >= to).Take(_down ? 2 : 1);
        var above = _rows.Where(r => r.Count > 0 && r.Top + r.Height <= from).Reverse().Take(_down ? 1 : 2);
        return _down ? below.Concat(above) : above.Concat(below);
    }

    private void Prepare(bool on)
    {
        if (on == _preparing) return;
        _preparing = on;
        if (on) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (!IsVisible)
        {
            Prepare(false);        // the page is gone: the frames must not hold on to it
            return;
        }
        bool waits = _newInView;
        _newInView = false;
        Doodles.Moving = !waits && (_next.Count > 0 || Doodles.IsMissing);     // what nobody sees yet is no reason to wait, new cards in view come with their pictures
        if (!waits) PrepareSome();
    }

    /// <summary>One frame's share of <see cref="_next"/>.</summary>
    internal void PrepareSome()
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < AtOnce && Stopwatch.GetElapsedTime(start) < Enough && _next.TryDequeue(out var card); i++)
        {
            Show(Filled(_slots.FirstOrDefault(s => s.Visibility != Visibility.Visible) ?? NewSlot(), card.Spell), card.At, ahead: true);
            _content.UpdateLayout();
        }
        Prepare(_next.Count > 0 || Doodles.Moving);
    }

    /// <summary>Has the pictures of the next page and of the one before painted, so scrolling does not wait for them.</summary>
    private void AskAround(double from, double to)
    {
        double page = to - from;
        foreach (var row in _rows.Where(r => r.Top < to + page && r.Top + r.Height > from - page).OrderBy(r => r.Top >= from ? r.Top - from : page + from - r.Top))
            for (int c = 0; c < row.Count; c++) Doodles.Ask(Shown[row.First + c].PictureKey, Palette.SchoolColour(Shown[row.First + c].SchoolId));
    }

    private static void Show(Slot slot, Point at, bool ahead = false)
    {
        slot.Ahead = ahead;
        Put(slot, at.X, at.Y);
        slot.Visibility = Visibility.Visible;
    }

    private static void Put(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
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
        heading = new SchoolHeading(school) { Height = HeadingHeight };
        _headings[school] = heading;
        _content.Children.Add(heading);
        return heading;
    }

    // ---- the pieces ----

    /// <summary>The place of one card. The card itself takes no mouse: its own hover and right click discard a card from a
    /// hand, which means nothing here.</summary>
    private sealed class Slot : Grid
    {
        private readonly CardControl _card = new() { IsHitTestVisible = false };
        private readonly Border _hover = new()
        {
            BorderBrush = Theme.Paper, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Margin = new Thickness(-3),
            IsHitTestVisible = false, Visibility = Visibility.Collapsed,
        };
        private readonly TextBlock _badgeText = Theme.Label("", 14, Theme.Heading, Palette.Paper, bold: true);
        private readonly Border _badge;
        private static readonly Geometry StarShape = ParseStar();
        /// <summary>[U37] The small gold star on the top right corner (the name keeps its room) of a card gained since the deck editor was last left.</summary>
        private readonly System.Windows.Shapes.Path _star = new()
        {
            Data = StarShape, Fill = Theme.Brush("#ffd23f"), Stroke = Theme.Brush("#7a5a00"), StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Uniform,
            Width = 26, Height = 26, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = ArcanaDuel.Art.NewLook.On ? new Thickness(0, -19, -14, 0) : new Thickness(0, -16, -12, 0),       // a name of the new look is wider: its last letter stays clear of the leg
            IsHitTestVisible = false, Visibility = Visibility.Collapsed,
        };

        private static Geometry ParseStar()
        {
            var g = Geometry.Parse("M50,3 L61,37 L97,37 L68,58 L79,92 L50,71 L21,92 L32,58 L3,37 L39,37 Z");
            g.Freeze();
            return g;
        }

        public Slot()
        {
            Width = CardControl.CardWidth;
            Height = CardControl.CardHeight;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            _badge = new Border
            {
                Child = _badgeText, Background = Theme.FeltDeep, BorderBrush = Theme.Paper, BorderThickness = new Thickness(1.6),
                CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 0, 9, 2), Margin = new Thickness(0, 0, 0, -18),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            };
            // Kept as one picture while it scrolls: a card is a lot of small shapes. As sharp as the screen it is on.
            Loaded += (_, _) => _card.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX) { SnapsToDevicePixels = true };
            Children.Add(_card);
            Children.Add(_hover);
            Children.Add(_badge);
            Children.Add(_star);
            System.Windows.Automation.AutomationProperties.SetAutomationId(_star, "NewCardStar");
            MouseEnter += (_, _) => _hover.Visibility = Visibility.Visible;
            MouseLeave += (_, _) => _hover.Visibility = Visibility.Collapsed;
        }

        public Spell? Spell { get; private set; }

        /// <param name="versions">How many it stands for. Its letter is only shown when a filter left out the card itself.</param>
        /// <summary>It is ready beside the view, nobody sees it yet.</summary>
        public bool Ahead { get; set; }

        public void Fill(Spell spell, int level, int versions)
        {
            Spell = spell;
            var face = DisplayModels.Face(new CardView(0, spell, false, true), level);
            _card.Update(versions > 1 ? face with { Versions = versions, Letter = spell.Version } : face, selected: false);
            ToolTip = _card.ToolTip;
        }

        public bool Starred => _star.Visibility == Visibility.Visible;

        public void SetStar(bool on) => _star.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

        /// <param name="low">How far it hangs under the card: in the book it leaves the mana of the card free.</param>
        public void SetBadge(string? text, double low)
        {
            _badge.Margin = new Thickness(0, 0, 0, low);
            _badgeText.Text = text ?? "";
            _badge.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Where a school starts: its mark, its name and how many of its cards are shown.</summary>
    private sealed class SchoolHeading : StackPanel
    {
        private readonly TextBlock _count = Theme.Label("", 16, Theme.Body, Palette.Paper);

        public SchoolHeading(string school)
        {
            Orientation = Orientation.Horizontal;
            var mark = SchoolMark(school, 30);
            mark.Margin = new Thickness(0, 0, 9, 0);
            var name = Theme.Label(Palette.SchoolName(school), 22, Theme.Heading, Palette.Paper, bold: true);
            name.VerticalAlignment = VerticalAlignment.Center;
            _count.VerticalAlignment = VerticalAlignment.Center;
            _count.Margin = new Thickness(12, 4, 0, 0);
            Children.Add(mark);
            Children.Add(name);
            Children.Add(_count);
        }

        public void SetCount(string text) => _count.Text = text;
    }

    internal static string CountText(int cards) => cards == 1 ? "1 card" : $"{cards} cards";

    /// <summary>A school's own mark on a round patch of its colour. A school without one gets a plain ring.</summary>
    internal static Border SchoolMark(string school, double size)
    {
        string colour = Palette.SchoolColour(school);
        var ink = Theme.Blend(colour, Palette.Paper, 0.12);
        FrameworkElement glyph = Palette.IsKnownSchool(school)
            ? new SchoolMarkGlyph(school, ink.Color)
            : new Ellipse { Stroke = ink, StrokeThickness = size * 0.1 };
        glyph.Margin = new Thickness(size * 0.14);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Theme.Brush(colour),
            BorderBrush = ink, BorderThickness = new Thickness(1.2), Child = glyph, Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
        };
    }

    /// <summary>A flat scroll bar in the house colours: no arrows, a rounded thumb on a dark track.</summary>
    internal static Style BarStyle() => (Style)XamlReader.Parse(InLook("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
               TargetType="ScrollBar">
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
            <Border Background="#163a3c" CornerRadius="7">
              <Track x:Name="PART_Track" IsDirectionReversed="True">
                <Track.DecreaseRepeatButton><RepeatButton Command="ScrollBar.PageUpCommand" Focusable="False"><RepeatButton.Template>
                  <ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
                <Track.IncreaseRepeatButton><RepeatButton Command="ScrollBar.PageDownCommand" Focusable="False"><RepeatButton.Template>
                  <ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
                <Track.Thumb><Thumb MinHeight="40"><Thumb.Template><ControlTemplate TargetType="Thumb">
                  <Border x:Name="Face" Background="#5b8f8d" CornerRadius="5" Margin="2"/>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Face" Property="Background" Value="#86b3af"/></Trigger>
                    <Trigger Property="IsDragging" Value="True"><Setter TargetName="Face" Property="Background" Value="#86b3af"/></Trigger>
                  </ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
              </Track>
            </Border>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """));

    private static string InLook(string style) => !NewLook.On ? style
        : style.Replace("#163a3c", PageLook.Groove, StringComparison.Ordinal).Replace("#5b8f8d", PageLook.Grip, StringComparison.Ordinal).Replace("#86b3af", PageLook.GripOver, StringComparison.Ordinal);

    /// <summary>New look: every scroll bar of the game is drawn like that, also those that were Windows' own.</summary>
    internal static void BarsForAll()
    {
        if (NewLook.On && Application.Current is { } app) app.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = BarStyle();
    }
}
