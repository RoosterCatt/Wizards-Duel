using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>[0.8.4.4, task 6.3] The gearsets: what a wizard of each school wears in duels at each ten levels. The eight slots on the left, the found pieces for the open slot in the middle (a click
/// puts one on or takes it off), the numbers of the wizard in the set on the right. <see cref="GearSetEditor"/> says what stands here and saves every change; this only draws it. The Gl2D twin of
/// the WPF <c>GearSetPage</c>.</summary>
public sealed class GearSetPage : ScreenPage
{
    private readonly ListPlaces _lists = new();          // where the lists of the paper stand
    private const double SlotWidth = 318, IconWidth = 45, RowHeight = 50;
    /// <summary>The columns of the table of numbers: a little narrower than in the backpack, there are two lists beside it.</summary>
    private static readonly double[] StatWidths = { 84, 70, 64, 76, 100, 84, 62 };

    private readonly ContentPack _pack;
    private readonly List<(string School, PickButton Pick)> _schools = new();
    private readonly List<(int Level, PickButton Pick, Border Mark)> _levels = new();
    private readonly Dictionary<string, PieceRow> _slotRows = new();
    private readonly Dictionary<string, ActionButton> _offs = new();
    private readonly StackPanel _words = new() { Orientation = Orientation.Horizontal, MinHeight = 42, Margin = new Thickness(20, 6, 20, 0) };
    private readonly StackPanel _slots = new(), _stats = new();
    private readonly StackPanel _foundHead = new();
    private readonly Grid? _columns;
    private readonly ScrollViewer _found = new() { ClipHitTest = true };

    public event Action? Closed;
    /// <summary>A set was changed and saved: the player as they are now.</summary>
    public event Action<Player>? Changed;

    /// <param name="player">Who is signed in, or null.</param>
    /// <param name="pack"><see cref="GearSets.PackFor"/>: the one the duels are played with.</param>
    /// <param name="level">The level the player duels at.</param>
    public GearSetPage(PlayerStore players, Player? player, ContentPack pack, string school, int level)
    {
        _pack = pack;
        Editor = new GearSetEditor(players, player, pack, school, level);
        Editor.Changed += p => Changed?.Invoke(p);
        if (NewLook.On)
        {
            Lay();
            return;
        }

        var head = RunParts.Head("Gearsets", () => Closed?.Invoke());
        BackButton = head.Children.OfType<ActionButton>().First();
        head.Children[^1].Margin = new Thickness(0, 0, 24, 0);
        var body = new Grid();
        RunParts.Rows(Body, head, body);
        if (Editor.NothingYet is { } nothing)
        {
            var words = RunParts.Words(nothing, 20, bottom: 0);
            words.MaxWidth = 640;
            var board = RunParts.Board(words);
            (board.HorizontalAlignment, board.VerticalAlignment, board.Padding) = (HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(30, 22, 30, 24));
            body.Children.Add(board);
            return;
        }

        foreach (string s in Palette.SchoolOrder.Prepend(GearSets.Every))                   // the one the others go over comes first
        {
            var pick = s == GearSets.Every ? new PickButton(GearSetEditor.EveryName, minWidth: 34, null) { VerticalAlignment = VerticalAlignment.Center } : CardBrowser.SchoolPick(s);
            pick.Tapped += () => { Editor.School = s; Show(); };
            _schools.Add((s, pick));
            head.Children.Add(pick);
        }

        var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 20, 0) };
        var label = PageParts.Text("Level", 16, Palette.Paper, bold: true);
        label.Margin = new Thickness(0, 7, 12, 0);
        strip.Children.Add(label);
        foreach (int l in GearSets.Levels)
        {
            var pick = new PickButton($"{l}", 52, null) { Padding = new Thickness(6, 6, 6, 7), Margin = new Thickness(0) };
            pick.Tapped += () => { Editor.Level = l; Show(); };
            var mark = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = GlTheme.Brush(Sketch.Heading), Margin = new Thickness(8, 3, 8, 0) };
            _levels.Add((l, pick, mark));
            var both = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
            both.Children.Add(pick);
            both.Children.Add(mark);
            strip.Children.Add(both);
        }

        var columns = _columns = new Grid { Margin = new Thickness(15, 4, 12, 8), HorizontalAlignment = HorizontalAlignment.Left };
        columns.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(SlotWidth)));
        columns.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(352)));
        columns.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(StatWidths.Sum() + 14 + 14)));
        columns.Children.Add(new ScrollViewer { Content = _slots, ClipHitTest = true });
        var found = new DockPanel { Margin = new Thickness(12, 0, 12, 0) };
        DockPanel.SetDock(_foundHead, Dock.Top);
        found.Children.Add(_foundHead);
        found.Children.Add(_found);
        Grid.SetColumn(found, 1);
        columns.Children.Add(found);
        var stats = new ScrollViewer { Content = _stats };
        Grid.SetColumn(stats, 2);
        columns.Children.Add(stats);

        body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        body.Children.Add(strip);
        Grid.SetRow(_words, 1);
        body.Children.Add(_words);
        Grid.SetRow(columns, 2);
        body.Children.Add(columns);
        Show();
    }

    internal GearSetEditor Editor { get; }
    internal ActionButton BackButton { get; private set; } = null!;
    /// <summary>[new look] The boards that are on the page, by their WPF automation ids.</summary>
    internal IReadOnlyDictionary<string, ActionButton> Boards { get; private set; } = new Dictionary<string, ActionButton>();
    internal IReadOnlyList<(string School, Element Pick)> SchoolPicks => _made is null ? _schools.Select(s => (s.School, (Element)s.Pick)).ToArray()
        : Palette.SchoolOrder.Prepend(GearSets.Every).Select(s => (s, (Element)_made.Buttons["GearSets" + (s == GearSets.Every ? "Every" : Palette.SchoolName(s))])).ToArray();
    internal IReadOnlyList<(int Level, Element Pick, bool Marked)> LevelPicks => _made is null ? _levels.Select(l => (l.Level, (Element)l.Pick, l.Mark.Visibility == Visibility.Visible)).ToArray()
        : GearSets.Levels.Select(l => (l, (Element)_made.Buttons[$"GearSetLevel_{l}"], _made.Spots.ContainsKey($"GearSetMark_{l}"))).ToArray();
    /// <summary>The slots by name and the found pieces for the open slot by id, in order.</summary>
    internal IReadOnlyDictionary<string, Element> SlotRows => _made is null ? _slotRows.ToDictionary(r => r.Key, r => (Element)r.Value) : Laid("GearSetSlot_");
    internal IReadOnlyDictionary<string, Element> PieceRows => _made is not null ? Laid("GearSetPiece_") : (_found.Content as Panel)?.Children.OfType<PieceRow>().ToDictionary(r => r.PieceId!, r => (Element)r) ?? new();
    private Dictionary<string, Element> Laid(string row) => _made!.Spots.Where(s => s.Key.StartsWith(row, StringComparison.Ordinal)).ToDictionary(s => s.Key[row.Length..], s => s.Value);
    private PaperView? _made;
    internal ScrollViewer FoundList => _made is null ? _found : PaperView.ListIn(Body)!;
    /// <summary>The Take off board of a slot, or null when nothing is in it.</summary>
    internal ActionButton? OffButton(string slot) => _offs.GetValueOrDefault(slot);
    /// <summary>The board that copies the lower set, or null when there is none to copy.</summary>
    internal ActionButton? CopyButton { get; private set; }

    /// <summary>The two lists grow with the window up to a width (WPF: the most width of their columns).</summary>
    protected override Size MeasureOverride(Size available)
    {
        if (_columns is not null) _columns.Width = Math.Min(available.Width - 27, 496 + 550 + StatWidths.Sum() + 28);
        return base.MeasureOverride(available);
    }

    protected override void Leave() => Closed?.Invoke();

    private double _at;             // [new look] how far the found pieces are scrolled

    /// <summary>[new look] The page as it was drawn: <see cref="GearSetPages"/>, for both versions.</summary>
    private void Lay()
    {
        Body.Children.Clear();
        PaperView made;
        if (Editor.NothingYet is { } nothing) Body.Children.Add(PaperView.Of(p => GearSetPages.Nothing(p, nothing, () => Closed?.Invoke()), out made));
        else
        {
            var stats = Editor.Stats;
            Body.Children.Add(PaperView.Of(p => GearSetPages.Sets(p, Editor, _pack, new(BackpackPopup.Summary(stats)[1..], BackpackPopup.StatsColumns, stats.Schools.Select(BackpackPopup.Cells).ToArray()), _at,
                new(() => Closed?.Invoke(), (change, fromTop) => { change(); if (fromTop) { _at = 0; _lists.Clear(); } Lay(); }, at => _at = at)), out made, _lists));
        }
        (_made, Boards, BackButton, CopyButton) = (made, made.Buttons, made.Buttons["Back"], made.Buttons.GetValueOrDefault("GearSetCopy"));
        _offs.Clear();
        foreach (string slot in RunGear.Slots) if (made.Buttons.TryGetValue($"GearSetOff_{slot}", out var off)) _offs[slot] = off;
        OwnerHost?.InvalidateLayout();
    }

    private void Show()
    {
        foreach (var (school, pick) in _schools) pick.On = school == Editor.School;
        foreach (var (level, pick, mark) in _levels) (pick.On, mark.Visibility) = (level == Editor.Level, Editor.HasSet(level) ? Visibility.Visible : Visibility.Hidden);
        ShowWords();
        ShowSlots();
        ShowFound();
        ShowStats();
        OwnerHost?.SetFocus(this);                                      // the board that had the keys may be gone
        OwnerHost?.InvalidateLayout();
    }

    private void Do(Action change)
    {
        change();
        Show();
    }

    private void ShowWords()
    {
        _words.Children.Clear();
        CopyButton = null;
        var lines = new StackPanel();
        lines.Children.Add(PageParts.Text(Editor.Words, 16, Palette.Paper, 1, bold: true));
        lines.Children.Add(Editor.Saved ? PageParts.Text(GearSetEditor.Rule, 13.5) : PageParts.Text("This change could not be saved on this computer.", 13.5, PageParts.Bad));
        _words.Children.Add(lines);
        if (Editor.Lower is not { } lower) return;
        CopyButton = PageParts.Button($"Copy the level {lower.Level} set", () => Do(Editor.CopyLower));
        (CopyButton.VerticalAlignment, CopyButton.Margin) = (VerticalAlignment.Center, new Thickness(24, 0, 0, 0));
        _words.Children.Add(CopyButton);
    }

    private void ShowSlots()
    {
        _slots.Children.Clear();
        _slotRows.Clear();
        _offs.Clear();
        foreach (var slot in Editor.Slots)
        {
            var line = new DockPanel { MinHeight = RowHeight };
            if (slot.Id is not null && !slot.FromEvery)                    // a piece for every school is taken off where it was put on
            {
                var off = PageParts.Button("Take off", () => Do(() => { Editor.Slot = slot.Slot; Editor.TakeOff(slot.Slot); }));
                (off.FontSize, off.Padding, off.VerticalAlignment, off.Margin) = (14, new Thickness(8, 2, 8, 3), VerticalAlignment.Center, new Thickness(6, 0, 0, 0));
                DockPanel.SetDock(off, Dock.Right);
                line.Children.Add(off);
                _offs[slot.Slot] = off;
            }
            line.Children.Add(slot.Piece is { } piece ? RunParts.GearIcon(piece, IconWidth) : new Border { Width = IconWidth + 6 });
            line.Children.Add(Words(slot.Head, slot.Words, slot.Id is null ? PageParts.Quiet : slot.WhyNot is null ? Palette.Paper : PageParts.Bad, nameFirst: false));
            var row = Row(line, slot.Slot == Editor.Slot);
            row.Tapped += () => { Editor.Slot = slot.Slot; Show(); };
            if (slot.Piece is { } worn) RunParts.GearTip(row, worn, _pack);
            else row.ToolTip = slot.WhyNot;
            _slotRows[slot.Slot] = row;
            _slots.Children.Add(row);
        }
    }

    private void ShowFound()
    {
        var pieces = Editor.Found;
        _foundHead.Children.Clear();
        _foundHead.Children.Add(PageParts.Text($"Found for the {Editor.Slot} slot ({pieces.Count})", 17, Palette.Paper, 4, bold: true));
        if (Editor.Slot == "deck") _foundHead.Children.Add(PageParts.Text(GearSetEditor.DeckNote, 13.5, bottom: 5));
        // The same list after a click: only the rows that changed are made again, and the list stays where it is scrolled to.
        if (pieces.Count > 0 && _found.Content is StackPanel old && pieces.Select(p => p.Id).SequenceEqual(old.Children.OfType<PieceRow>().Select(r => r.PieceId)))
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                if (old.Children[i] is not PieceRow row || (row.On == Editor.IsOn(pieces[i].Id) && row.Against == Editor.WornFor(pieces[i])?.Id)) continue;
                old.Children.Remove(row);
                old.Children.Insert(i, FoundRow(pieces[i]));
            }
            return;
        }
        var rows = new StackPanel();
        foreach (var piece in pieces) rows.Children.Add(FoundRow(piece));
        if (pieces.Count == 0) rows.Children.Add(RunParts.Words(Editor.NoneFound, 15, PageParts.Quiet, 4));
        _found.Content = rows;
        _found.ScrollToTop();
    }

    private PieceRow FoundRow(Gear piece)
    {
        bool on = Editor.IsOn(piece.Id);
        var worn = Editor.WornFor(piece);
        var line = new DockPanel { MinHeight = RowHeight };
        line.Children.Add(RunParts.GearIcon(piece, IconWidth));
        if (on)
        {
            var said = PageParts.Text("Worn", 14, Sketch.Heading, bold: true);
            said.VerticalAlignment = VerticalAlignment.Center;
            said.Margin = new Thickness(6, 0, 4, 0);
            DockPanel.SetDock(said, Dock.Right);
            line.Children.Add(said);
        }
        line.Children.Add(Words(GearSetEditor.Details(piece), piece.Name, Palette.Paper, nameFirst: true));
        var row = Row(line, on, piece.Id, worn?.Id);
        row.Tapped += () => Do(() => Editor.Click(piece.Id));
        RunParts.GearTip(row, piece, _pack, worn);
        return row;
    }

    private static StackPanel Words(string small, string name, string colour, bool nameFirst)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var (big, little) = (PageParts.Text(name, 14.5, colour, bold: true), PageParts.Text(small, 12.5));
        words.Children.Add(nameFirst ? big : little);
        words.Children.Add(nameFirst ? little : big);
        return words;
    }

    private static PieceRow Row(Element line, bool on, string? pieceId = null, string? against = null) => new()
    {
        On = on, PieceId = pieceId, Against = against, Child = line, Background = on ? GlTheme.Brush("#2f6162") : GlTheme.FeltDeep, BorderBrush = GlTheme.Brush(on ? Sketch.Edge : Sketch.RimDull), BorderThickness = new Thickness(on ? 2.4 : 1.5),
        CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 6, 1), Margin = new Thickness(5, 4, 5, 4),      // the frame stands a little outside the board
    };

    /// <summary>A slot of the set, or a found piece.</summary>
    internal sealed class PieceRow : Tappable
    {
        public bool On { get; init; }
        public string? PieceId { get; init; }
        /// <summary>The worn piece its popup compares it with.</summary>
        public string? Against { get; init; }
    }

    private void ShowStats()
    {
        var stats = Editor.Stats;
        _stats.Children.Clear();
        _stats.Children.Add(PageParts.Text(Editor.StatsWords, 17, Palette.Paper, 6, bold: true));
        _stats.Children.Add(BackpackPopup.StatsLine(BackpackPopup.Summary(stats)[1..]));
        _stats.Children.Add(BackpackPopup.StatsRow(BackpackPopup.StatsColumns, header: true, StatWidths));
        foreach (var school in stats.Schools) _stats.Children.Add(BackpackPopup.StatsRow(BackpackPopup.Cells(school), header: false, StatWidths));
        foreach (string line in Editor.MoreStats(stats)) _stats.Children.Add(RunParts.Words(line, 14.5, Palette.Paper, 4));
    }
}
