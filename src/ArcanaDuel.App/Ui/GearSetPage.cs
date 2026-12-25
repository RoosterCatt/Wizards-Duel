using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>[0.8.4.4, task 6.3] The gearsets: what a wizard of each school wears in duels at each ten levels. The eight slots on the left, the found pieces for the open slot in the middle (a click
/// puts one on or takes it off), the numbers of the wizard in the set on the right. <see cref="GearSetEditor"/> says what stands here and saves every change; this only draws it.</summary>
internal sealed class GearSetPage : Grid
{
    private readonly ListPlaces _lists = new();          // where the lists of the paper stand
    private const double SlotWidth = 318, IconWidth = 45, RowHeight = 50;
    /// <summary>The columns of the table of numbers: a little narrower than in the backpack, there are two lists beside it.</summary>
    private static readonly double[] StatWidths = { 84, 70, 64, 76, 100, 84, 62 };

    private readonly ContentPack _pack;
    private readonly List<(string School, StartScreen.PickButton Pick)> _schools = new();
    private readonly List<(int Level, StartScreen.PickButton Pick, Border Mark)> _levels = new();
    private readonly StackPanel _words = new() { Orientation = Orientation.Horizontal, MinHeight = 42, Margin = new Thickness(20, 6, 20, 0) };
    private readonly StackPanel _slots = new(), _stats = new();
    private readonly StackPanel _foundHead = new();
    private readonly ScrollViewer _found = PageParts.Scroll(new Border(), VerticalAlignment.Top);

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
            Background = Sketch.Felt;
            Lay();
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            return;
        }

        var head = RunParts.Head("Gearsets", () => Closed?.Invoke());
        head.Children.OfType<TextBlock>().Last().Margin = new Thickness(0, 0, 24, 0);
        var body = new Grid();
        RunParts.Rows(this, head, body);
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
        if (Editor.NothingYet is { } nothing)
        {
            body.Children.Add(RunParts.Board(RunParts.Words(nothing, 20, bottom: 0).With(t => t.MaxWidth = 640)).With(b =>
            {
                (b.HorizontalAlignment, b.VerticalAlignment, b.Padding) = (HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(30, 22, 30, 24));
            }));
            return;
        }

        foreach (string s in Palette.SchoolOrder.Prepend(GearSets.Every))                   // the one the others go over comes first
        {
            var pick = s == GearSets.Every ? new StartScreen.PickButton(GearSetEditor.EveryName, minWidth: 34, null) { VerticalAlignment = VerticalAlignment.Center } : CardBrowser.SchoolPick(s);
            pick.Tapped += () => { Editor.School = s; Show(); };
            AutomationProperties.SetAutomationId(pick, s == GearSets.Every ? "GearSetsEvery" : $"GearSets{Palette.SchoolName(s)}");
            _schools.Add((s, pick));
            head.Children.Add(pick);
        }

        var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 20, 0) };
        strip.Children.Add(PageParts.Text("Level", 16, Palette.Paper, bold: true).With(t => { t.Margin = new Thickness(0, 7, 12, 0); }));
        foreach (int l in GearSets.Levels)
        {
            var pick = new StartScreen.PickButton($"{l}", 52, null) { Padding = new Thickness(6, 6, 6, 7), Margin = new Thickness(0) };
            pick.Tapped += () => { Editor.Level = l; Show(); };
            AutomationProperties.SetAutomationId(pick, $"GearSetLevel_{l}");
            var mark = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Brush(Sketch.Heading), Margin = new Thickness(8, 3, 8, 0) };
            AutomationProperties.SetAutomationId(mark, $"GearSetMark_{l}");
            _levels.Add((l, pick, mark));
            strip.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 4, 0), Children = { pick, mark } });
        }

        var columns = new Grid { Margin = new Thickness(15, 4, 12, 8) };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SlotWidth, GridUnitType.Star), MaxWidth = 496 });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(352, GridUnitType.Star), MaxWidth = 550 });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(StatWidths.Sum() + 14 + 14) });
        columns.Children.Add(PageParts.Scroll(_slots, VerticalAlignment.Top).With(s => ((Grid)s.Content).HorizontalAlignment = HorizontalAlignment.Stretch));
        var found = new DockPanel { Margin = new Thickness(12, 0, 12, 0) };
        DockPanel.SetDock(_foundHead, Dock.Top);
        found.Children.Add(_foundHead);
        AutomationProperties.SetAutomationId(_found, "GearSetFound");
        found.Children.Add(_found);
        SetColumn(found, 1);
        columns.Children.Add(found);
        var stats = PageParts.Scroll(_stats, VerticalAlignment.Top);
        SetColumn(stats, 2);
        columns.Children.Add(stats);

        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(strip);
        SetRow(_words, 1);
        body.Children.Add(_words);
        SetRow(columns, 2);
        body.Children.Add(columns);
        Show();
    }

    internal GearSetEditor Editor { get; }

    private double _at;             // [new look] how far the found pieces are scrolled

    /// <summary>[new look] The page as it was drawn: <see cref="GearSetPages"/>, for both versions.</summary>
    private void Lay()
    {
        if (IsKeyboardFocusWithin) Focus();
        Children.Clear();
        if (Editor.NothingYet is { } nothing) { Children.Add(PaperView.Of(p => GearSetPages.Nothing(p, nothing, () => Closed?.Invoke()))); return; }
        var stats = Editor.Stats;
        var view = PaperView.Of(p => GearSetPages.Sets(p, Editor, _pack, new(BackpackPopup.Summary(stats)[1..], BackpackPopup.StatsColumns, stats.Schools.Select(BackpackPopup.Cells).ToArray()), _at,
            new(() => Closed?.Invoke(), (change, fromTop) => { change(); if (fromTop) { _at = 0; _lists.Clear(); } Lay(); }, at => _at = at)), _lists);
        AutomationProperties.SetAutomationId(((Canvas)view.Child).Children.OfType<ScrollViewer>().First(), "GearSetFound");
        Children.Add(view);
    }

    private void Show()
    {
        bool keys = IsKeyboardFocusWithin;                              // the board that had the keys may be gone after this
        foreach (var (school, pick) in _schools) pick.On = school == Editor.School;
        foreach (var (level, pick, mark) in _levels) (pick.On, mark.Visibility) = (level == Editor.Level, Editor.HasSet(level) ? Visibility.Visible : Visibility.Hidden);
        ShowWords();
        ShowSlots();
        ShowFound();
        ShowStats();
        if (keys && !IsKeyboardFocusWithin) Focus();
    }

    private void Do(Action change)
    {
        change();
        Show();
    }

    private void ShowWords()
    {
        _words.Children.Clear();
        var lines = new StackPanel();
        lines.Children.Add(PageParts.Text(Editor.Words, 16, Palette.Paper, 1, bold: true));
        lines.Children.Add(Editor.Saved ? PageParts.Text(GearSetEditor.Rule, 13.5) : PageParts.Text("This change could not be saved on this computer.", 13.5, PageParts.Bad));
        _words.Children.Add(lines);
        if (Editor.Lower is not { } lower) return;
        var copy = PageParts.Button($"Copy the level {lower.Level} set", "GearSetCopy", () => Do(Editor.CopyLower));
        (copy.VerticalAlignment, copy.Margin) = (VerticalAlignment.Center, new Thickness(24, 0, 0, 0));
        _words.Children.Add(copy);
    }

    private void ShowSlots()
    {
        _slots.Children.Clear();
        foreach (var slot in Editor.Slots)
        {
            var line = new DockPanel { MinHeight = RowHeight };
            line.Children.Add(slot.Piece is { } piece ? RunParts.GearIcon(piece, IconWidth) : new Border { Width = IconWidth + 6 });
            if (slot.Id is not null && !slot.FromEvery)                    // a piece for every school is taken off where it was put on
            {
                var off = PageParts.Button("Take off", $"GearSetOff_{slot.Slot}", () => Do(() => { Editor.Slot = slot.Slot; Editor.TakeOff(slot.Slot); }));
                (off.FontSize, off.Padding, off.VerticalAlignment, off.Margin) = (14, new Thickness(8, 2, 8, 3), VerticalAlignment.Center, new Thickness(6, 0, 0, 0));
                DockPanel.SetDock(off, Dock.Right);
                line.Children.Insert(0, off);
            }
            line.Children.Add(Words(slot.Head, slot.Words, slot.Id is null ? PageParts.Quiet : slot.WhyNot is null ? Palette.Paper : PageParts.Bad, nameFirst: false));
            var row = Row(line, slot.Slot == Editor.Slot, $"GearSetSlot_{slot.Slot}");
            row.Tapped += () => { Editor.Slot = slot.Slot; Show(); };
            if (slot.Piece is { } worn) RunParts.GearTip(row, worn, _pack);
            else row.ToolTip = slot.WhyNot;
            _slots.Children.Add(row);
        }
    }

    private void ShowFound()
    {
        var pieces = Editor.Found;
        _foundHead.Children.Clear();
        _foundHead.Children.Add(PageParts.Text($"Found for the {Editor.Slot} slot ({pieces.Count})", 17, Palette.Paper, 4, bold: true));
        if (Editor.Slot == "deck") _foundHead.Children.Add(PageParts.Text(GearSetEditor.DeckNote, 13.5, bottom: 5).With(t => t.TextWrapping = TextWrapping.Wrap));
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
        var row = Row(line, on, $"GearSetPiece_{piece.Id}", piece.Id, worn?.Id);
        row.Tapped += () => Do(() => Editor.Click(piece.Id));
        RunParts.GearTip(row, piece, _pack, worn);
        return row;
    }

    private static StackPanel Words(string small, string name, string colour, bool nameFirst)
    {
        var big = PageParts.Text(name, 14.5, colour, bold: true).With(t => t.TextWrapping = TextWrapping.Wrap);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(big);
        words.Children.Insert(nameFirst ? 1 : 0, PageParts.Text(small, 12.5).With(t => t.TextWrapping = TextWrapping.Wrap));
        return words;
    }

    private static PieceRow Row(UIElement line, bool on, string id, string? pieceId = null, string? against = null)
    {
        var row = new PieceRow
        {
            On = on, PieceId = pieceId, Against = against, Child = line, Background = on ? Theme.Brush("#2f6162") : Theme.FeltDeep, BorderBrush = Theme.Brush(on ? Sketch.Edge : Sketch.RimDull), BorderThickness = new Thickness(on ? 2.4 : 1.5),
            CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 6, 1), Margin = new Thickness(5, 4, 5, 4),      // the frame stands a little outside the board
        };
        AutomationProperties.SetAutomationId(row, id);
        return row;
    }

    /// <summary>A slot of the set, or a found piece.</summary>
    internal sealed class PieceRow : StartScreen.Tappable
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
        foreach (string line in Editor.MoreStats(stats)) _stats.Children.Add(RunParts.Words(line, 14.5, Palette.Paper, 4).With(t => t.MaxWidth = StatWidths.Sum() + 10));
    }
}
