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
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The backpack of a run, a popup over the map (never in a duel): Gear (the worn pieces on the wizard, the bag, equip, compare and sell), Stats (the wizard's numbers, U34), Deck, Settings (sound, music and speed: the Sandbox
/// Options do not apply in a run) and Save. It shows and asks; <see cref="RunGear"/> and <see cref="Bazaar"/> decide every change of the gear and the router saves, so <see cref="Save"/> is
/// the router's own save and its answer is shown here. The Gl2D twin of the WPF <c>BackpackPopup</c>. Like the parchment dialog <see cref="Sketch.Ask"/> it is a dim sheet laid over the page: it takes
/// every click and the keys (Esc closes it) while it is up, and a click on the dim sheet outside the board closes it.
/// <para>Where the toolkit differs from WPF: the board of the Gear tab is as wide as the window allows up to 1120 (it is given that width when it is measured; WPF stretches it with a maximum),
/// there are no automation ids (the lines and boards of the tab are asked for through <see cref="WornLines"/>, <see cref="BagLines"/>, <see cref="TakeOffButton"/>, <see cref="WearButton"/> and
/// <see cref="SellButton"/>), a name that is too long is cut with dots by <see cref="LobbyPage.Trimmed"/>, and the question of a sale is answered later (a callback), as every question is here.</para>
/// </summary>
internal sealed class BackpackPopup : Border
{
    private readonly ListPlaces _lists = new();          // where the lists of the paper stand
    /// <summary>[F2/V9] The backpack of a co-op party run: the run is the party's (read from <c>RogueView.Me</c>), so a change of the gear must TRAVEL (<c>Lobby.EquipGear</c> / <c>Lobby.UnequipGear</c>) to stay;
    /// these are called after a piece is put on or taken off here. So do a sale and "Clear".</summary>
    internal sealed record Party(Action<string> Equip, Action<string> TakeOff, Action<string>? Sell = null, Action<RogueRun, RogueRun>? Clear = null, Action? Drink = null);

    public enum Tab { Gear, Stats, Deck, Settings, Save }

    private const double GearBoardMost = 1120, BoardMargin = 24, RowStep = 39, TabWidth = 96;     // five tabs and Close must fit the 720 board

    private RogueRun _run;
    private readonly ContentPack _pack;
    private PlaySpeed _speed;
    private bool _addWon;
    private bool _keepCopy;
    private bool _equipGear;
    private Tab _tab;
    private readonly StickerBorder _board;
    private readonly List<(Tab Tab, PickButton Pick)> _tabs = new();
    private readonly List<(PlaySpeed Speed, PickButton Pick)> _speeds = new();
    private readonly Border _content = new() { MinHeight = 250 };
    private readonly ScrollViewer _settings = new() { ClipHitTest = true };
    private readonly TextBlock _saveNote = RunParts.Words("", 16, PageParts.Quiet, 4);
    private TextBlock _gearNote = RunParts.Words("", 15, PageParts.Quiet, 2);          // both are built again with each drawing of the gear tab (an element has one parent)
    private StackPanel _compare = new() { MinHeight = 140 };
    private ScrollViewer _compareBox = new();
    private string _gearNoteText = "";
    private string? _selected;                     // the bag piece picked for the compare panel
    private readonly Dictionary<string, (Element Row, string Words)> _worn = new();
    private readonly Dictionary<string, ActionButton> _takeOff = new();
    private readonly Dictionary<string, (Element Row, ActionButton Wear, ActionButton Sell)> _bag = new();
    private WizardFigure? _figure;
    private Grid? _over;
    private Element? _before;
    private bool _focusTaken;
    private readonly Party? _party;                // [F2/V9] set in a co-op party run: gear changes, sales and the deck edit travels (F3/G7)

    public event Action? Closed;
    public event Action? DeckEditWanted;
    /// <summary>Saved and quit: leave the run for the modes page.</summary>
    public event Action? QuitWanted;
    /// <summary>"End Run" was answered yes (U17): give the run up. The router deletes the save and goes to the run-start page; no floor is credited.</summary>
    public event Action? EndRunWanted;
    public event Action<PlaySpeed>? SpeedChosen;
    /// <summary>"Add won cards to my deck" was switched (P1 note 7): the router saves it with the other settings.</summary>
    public event Action<bool>? AddWonChosen;
    /// <summary>"Equip new gear" was switched (U38): the router saves it with the other settings.</summary>
    public event Action<bool>? EquipGearChosen;
    /// <summary>"Keep a copy of the run save at every reward pick" was switched (U40): saved with the other settings.</summary>
    public event Action<bool>? KeepCopyChosen;
    /// <summary>The gear changed (a piece put on, taken off or sold): the run as it is now. The router keeps and saves it.</summary>
    public event Action<RogueRun>? RunChanged;
    /// <summary>The router's save of the run; false when it could not be written.</summary>
    public Func<bool>? Save { get; set; }
    /// <summary>A run with others: what the Save tab says; it has one button, to leave.</summary>
    /// <summary>The board that leaves, where <see cref="Online"/> is said.</summary>
    public string LeaveWords { get; init; } = "Leave the run";

    /// <summary>Career mode: the settings have the ways out of the game (user, 2026-12-25).</summary>
    public (Action ToMenu, Action Quit)? WaysOut { get => _waysOut; init { _waysOut = value; if (_tab == Tab.Settings) Show(_tab); } }
    private readonly (Action ToMenu, Action Quit)? _waysOut;
    /// <summary>Career mode: opens its map; the backpack then has a board for it.</summary>
    public Action? Map { get => _map; init { _map = value; _mapBoard.Visibility = Visibility.Visible; if (NewLook.On) Show(_tab); } }
    private readonly Action? _map;
    private readonly ActionButton _mapBoard;
    public string? Online { get => _online; init { _online = value; if (_tab is Tab.Save or Tab.Settings) Show(_tab); } }
    private readonly string? _online;

    public BackpackPopup(RogueRun run, PlaySpeed speed, Tab first = Tab.Gear, ContentPack? pack = null, bool addWonToDeck = true, bool keepRunSaveCopies = false, bool equipNewGear = true, Party? party = null)
    {
        (_run, _speed, _tab, _addWon, _keepCopy, _equipGear, _party) = (run, speed, first, addWonToDeck, keepRunSaveCopies, equipNewGear, party);
        _pack = pack ?? SampleContent.StarterPack;
        Background = NewLook.On ? LookPage.Of(PageGrounds.Backpack) : GlTheme.Brush("#cc0d2527");
        Focusable = true;

        var panel = new StackPanel();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (tab, text) in new[] { (Tab.Gear, "Gear"), (Tab.Stats, "Stats"), (Tab.Deck, "Deck"), (Tab.Settings, "Settings"), (Tab.Save, "Save") })
        {
            var pick = new PickButton(text, TabWidth, null);
            if (NewLook.On) (pick.TabColour, pick.MinWidth, pick.Padding, pick.Margin) = (PageLook.TabColour(text), 0, new Thickness(PageLook.TabFace, 9, 12, 10), new Thickness(0, 0, 3, 0));
            var captured = tab;
            pick.Tapped += () => Show(captured);
            _tabs.Add((tab, pick));
            tabs.Children.Add(pick);
        }
        _close = PageParts.Button("Close", () => Closed?.Invoke());
        _close.Margin = new Thickness(14, 0, 0, 0);
        tabs.Children.Add(_close);
        _mapBoard = PageParts.Button("Map", () => Map?.Invoke());
        (_mapBoard.Margin, _mapBoard.Visibility) = (new Thickness(0, 0, 8, 0), Visibility.Collapsed);
        tabs.Children.Insert(4, _mapBoard);         // before Save, as on the deck page of career mode
        panel.Children.Add(PageParts.Text("Backpack", 26, Palette.Paper, 8, bold: true));
        panel.Children.Add(tabs);
        panel.Children.Add(_content);

        var board = _board = RunParts.Board(panel, new Thickness(BoardMargin));
        board.Width = 720;
        board.Padding = new Thickness(26, 18, 26, 20);
        board.HorizontalAlignment = HorizontalAlignment.Center;
        board.VerticalAlignment = VerticalAlignment.Center;
        if (!NewLook.On) Child = board;

        Show(_tab);
    }

    /// <summary>The Close board.</summary>
    internal ActionButton CloseButton => Board("BackpackClose", _close)!;
    private readonly ActionButton _close;
    /// <summary>A board as it is on the page shown: by its id in the new look.</summary>
    private ActionButton? Board(string id, ActionButton? old) => Laid is null ? old : Laid.Buttons.GetValueOrDefault(id);
    /// <summary>The Edit deck board of the Deck tab (null while another tab is shown).</summary>
    internal ActionButton? EditDeckButton => Board("BackpackEditDeck", _editDeck);
    /// <summary>The Save board and the Save and quit board of the Save tab (null while another tab is shown).</summary>
    internal ActionButton? SaveButton => Board("BackpackSave", _save);
    internal ActionButton? SaveQuitButton => Board("BackpackSaveQuit", _saveQuit);
    /// <summary>The End Run board of the Save tab (null while another tab is shown).</summary>
    internal ActionButton? EndRunButton => Board("BackpackEndRun", _endRun);
    private ActionButton? _editDeck, _clearDeck, _save, _saveQuit, _endRun, _leaveRun;
    /// <summary>The tab boards, in order.</summary>
    internal IReadOnlyList<(Tab Tab, Element Pick)> Tabs => _tabs.Select(t => (t.Tab, (Element?)Board($"BackpackTab_{t.Tab}", null) ?? t.Pick)).ToArray();
    /// <summary>The speed boards of the Settings tab, in order (empty while another tab is shown).</summary>
    internal IReadOnlyList<(PlaySpeed Speed, Element Pick)> SpeedPicks => Laid is null ? _speeds.Select(s => (s.Speed, (Element)s.Pick)).ToArray()
        : Enum.GetValues<PlaySpeed>().Where(s => Laid.Buttons.ContainsKey($"BackpackSpeed_{s}")).Select(s => (s, (Element)Laid.Buttons[$"BackpackSpeed_{s}"])).ToArray();

    internal Tab Shown => _tab;
    /// <summary>The words of the Save tab after a save.</summary>
    internal string SaveNote => _saveNote.Text;

    /// <summary>The board is as wide as the window leaves room for: the Gear tab up to <see cref="GearBoardMost"/> (the figure, the worn pieces and the bag side by side), the others 720.</summary>
    protected override Size MeasureOverride(Size available)
    {
        _board.Width = _tab == Tab.Gear ? Math.Max(320, Math.Min(GearBoardMost, available.Width - 2 * BoardMargin)) : 720;
        return base.MeasureOverride(available);
    }

    /// <summary>[task 7.9] The settings scroll in a low window. The height of the window is known only here: the page measures the popup without a limit.</summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_tab == Tab.Settings && _settings.Content is { } settings)
        {
            settings.Measure(new Size(_board.Width - 2 * 26 - _settings.BarWidth, double.PositiveInfinity));
            _settings.Height = Math.Min(settings.DesiredSize.Height, Math.Max(200, finalSize.Height - 2 * BoardMargin - 150));
            MeasureOverride(finalSize);
        }
        return base.ArrangeOverride(finalSize);
    }

    private ScrollViewer Scrolled(Element settings)
    {
        _settings.Content = settings;
        return _settings;
    }

    private double _laidAt;          // how far the list of the open tab is scrolled in the new look

    /// <summary>The parts of the page in the new look, by the ids of the Windows version.</summary>
    internal PaperView? Laid { get; private set; }

    /// <summary>[new look] The open tab as a page of its own (<see cref="RunBackpack"/>).</summary>
    private void Lay()
    {
        if (_tab == Tab.Stats) StatsTab();          // the numbers are put together there
        void Pick(string id) { Select(id); }
        var bag = new Bag(_run, _pack, (int)_tab, t => { _laidAt = 0; Show((Tab)t); }, () => Closed?.Invoke())
        {
            Map = Map,
            Note = _gearNoteText, Selected = _selected is { } s && _run.GearBag.Contains(s) ? _pack.GearById(s) : null, Select = Pick, Wear = Equip, TakeOff = TakeOff, Sell = Sell, At = _laidAt, Moved = at => _laidAt = at,
            Numbers = _statsSummary.Concat(StatsExtras).ToArray(), Schools = _tab == Tab.Stats ? RunStats.For(_run, _pack).Schools.Select(s => s.School).Zip(_statsTable).ToArray() : [],
            EditDeck = () => DeckEditWanted?.Invoke(), ClearDeck = ClearDeck,
            SoundButtons = (p, x, y, w, h) => { p.Put(new SoundButton { FontSize = 26 }, x, y, w, h); p.Put(new SoundButton(music: true) { FontSize = 26 }, x + w + 20, y, w, h); },
            Speed = _speed, ChooseSpeed = speed => { _speed = speed; SpeedChosen?.Invoke(speed); Show(Tab.Settings); },
            AddWon = _addWon, ChooseAddWon = on => { _addWon = on; AddWonChosen?.Invoke(on); Show(Tab.Settings); },
            Equip = _equipGear, ChooseEquip = on => { _equipGear = on; EquipGearChosen?.Invoke(on); Show(Tab.Settings); },
            KeepCopy = _keepCopy, ChooseKeepCopy = _party is not null ? null : on => { _keepCopy = on; KeepCopyChosen?.Invoke(on); Show(Tab.Settings); },
            Sandbox = () => PageParts.OpenSettings(this, OptionPages.RulesTab),
            Online = Online, LeaveWords = LeaveWords, WaysOut = WaysOut, Leave = () => QuitWanted?.Invoke(), SaveNote = _saveNote.Text,
            Save = () => { PageParts.Say(_saveNote, Save?.Invoke() == true ? "Saved." : "The run could not be saved."); Show(Tab.Save); }, SaveQuit = () => { SaveAndQuit(); if (_saveNote.Text.Length > 0) Show(Tab.Save); }, EndRun = EndRun,
        };
        // A click on a board makes the page again: the keys stay with that board, or with the popup, so that Esc still closes it.
        var had = OwnerHost?.FocusedElement;
        bool ours = Holds(had);
        string? id = Laid?.Buttons.FirstOrDefault(b => ReferenceEquals(b.Value, had)).Key;
        Child = PaperView.Of(p => RunBackpack.Page(p, bag), out var made, _lists);
        Laid = made;
        if (ours && !Holds(had)) OwnerHost!.SetFocus(id is not null && made.Buttons.TryGetValue(id, out var again) ? again : this);
        _worn.Clear();
        _takeOff.Clear();
        _bag.Clear();
        if (_tab == Tab.Gear)
        {
            foreach (string slot in RunGear.Slots)
            {
                var place = made.Spots[$"GearWorn_{slot}"];
                _worn[slot] = (place, $"{GearText.SlotName(slot)}: {((Canvas)place.Parent!).Children.OfType<PaperView.Back>().Single().WordsIn(place)[^1]}");
                if (made.Buttons.TryGetValue($"GearTakeOff_{slot}", out var off)) _takeOff[slot] = off;
            }
            foreach (string piece in Bag.Where(id => made.Spots.ContainsKey($"GearBag_{id}")))          // a piece the pack no longer has is not on the page
                _bag[piece] = (made.Spots[$"GearBag_{piece}"], made.Buttons[$"GearEquip_{piece}"], made.Buttons[$"GearSell_{piece}"]);
        }
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>Something was chosen in the settings over the backpack.</summary>
    internal void Heard(Settings now)
    {
        (_speed, _addWon, _keepCopy, _equipGear) = (now.Speed, now.AddWonCardsToDeck, now.KeepRunSaveCopyAtEveryRewardPick, now.EquipNewGear);
        if (_tab == Tab.Settings) Show(_tab);
    }

    private bool Holds(Element? e)
    {
        for (; e is not null; e = e.Parent) if (ReferenceEquals(e, this)) return true;
        return false;
    }

    internal void Show(Tab tab)
    {
        if (tab == Tab.Deck && _map is not null) { DeckEditWanted?.Invoke(); return; }      // career mode has one page for the deck, the same as with P (user, 2026-12-27)
        _tab = tab;
        if (NewLook.On) { Lay(); return; }
        (_editDeck, _save, _saveQuit, _endRun) = (null, null, null, null);
        _speeds.Clear();
        foreach (var (t, pick) in _tabs) pick.On = t == tab;
        _content.Child = tab switch
        {
            Tab.Gear => GearTab(),
            Tab.Stats => StatsTab(),
            Tab.Deck => DeckTab(),
            Tab.Settings => Scrolled(SettingsTab()),
            _ => SaveTab(),
        };
        OwnerHost?.InvalidateLayout();
    }

    // ---- the gear tab ----

    /// <summary>The run as it is now (a piece put on or sold changes it).</summary>
    internal RogueRun Run => _run;
    internal string GearNote => _gearNoteText;
    /// <summary>The ids of the bag, in order.</summary>
    internal IReadOnlyList<string> Bag => _run.GearBag;
    /// <summary>The words of the compare panel: the piece, what it changes against the one worn in its slot, one line each.</summary>
    internal IReadOnlyList<string> CompareLines => _compare.Children.OfType<TextBlock>().Select(t => t.Text).ToArray();
    /// <summary>The wizard drawn on the tab, in the pieces it wears (null while another tab is shown).</summary>
    internal WizardFigure? Figure => _figure;
    /// <summary>The line of each slot and its words ("Hat: Grand Plain Helm", "Ring: nothing"); one for each of the eight slots while the Gear tab is shown.</summary>
    internal IReadOnlyDictionary<string, (Element Row, string Words)> WornLines => _worn;
    /// <summary>The lines of the bag by piece id, with the boards of each.</summary>
    internal IReadOnlyDictionary<string, (Element Row, ActionButton Wear, ActionButton Sell)> BagLines => _bag;
    /// <summary>The Take off board of a slot, or null when nothing is worn there.</summary>
    internal ActionButton? TakeOffButton(string slot) => _takeOff.GetValueOrDefault(slot);
    internal ActionButton? WearButton(string gearId) => _bag.TryGetValue(gearId, out var b) ? b.Wear : null;
    internal ActionButton? SellButton(string gearId) => _bag.TryGetValue(gearId, out var b) ? b.Sell : null;

    private IReadOnlyList<Gear> WornPieces => RunGear.Worn(_run, _pack);

    /// <summary>[0.8.4.4] The most height of the compare panel: gear above level 50 says up to 25 lines, the window has room for this much under the bag. The rest scrolls.</summary>
    private const double CompareHeight = 300;

    private Element GearTab()
    {
        var worn = WornPieces;
        _worn.Clear();
        _takeOff.Clear();
        _bag.Clear();
        _compare = new StackPanel { MinHeight = 140 };
        _gearNote = RunParts.Words(_gearNoteText, 15, PageParts.Quiet, 2);
        var grid = new Grid { MinHeight = 300 };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));      // a grid with only a star row has no height of its own in the toolkit
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(196)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1.25)));

        // The wizard with the pieces that show on it, and where the wizard stands.
        var me = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        var figure = _figure = new WizardFigure { Width = 124, Height = 198, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6), Wearing = worn.Select(g => g.Look).ToArray() };
        figure.Set(_run.School, Palette.SchoolColour(_run.School), Facing.Away, Pose.Stand);
        me.Children.Add(figure);
        me.Children.Add(Centred(RunParts.Words($"{Palette.SchoolName(_run.School)} wizard", 17, Palette.Paper, 1), bold: true));
        me.Children.Add(Centred(RunParts.Words($"Level {_run.Level}", 16, PageParts.Quiet, 1)));
        me.Children.Add(Centred(RunParts.Words($"Health {_run.Health} of {RunGear.MaxHealth(_run)}", 16, PageParts.Quiet, 1)));
        if (!_run.ManaOff) me.Children.Add(Centred(RunParts.Words(RunWords.Mana(_run, _pack), 16, PageParts.Quiet, 1)));
        me.Children.Add(Centred(RunParts.Words($"{_run.Gold} gold", 16, PageParts.Quiet, 0)));
        grid.Children.Add(me);

        // What is worn: one line for each slot.
        var wornColumn = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        wornColumn.Children.Add(PageParts.Text("Worn", 19, Palette.Paper, 4, bold: true));
        foreach (string slot in RunGear.Slots)
            wornColumn.Children.Add(WornRow(slot, worn.FirstOrDefault(g => g.Slot == slot)));
        Grid.SetColumn(wornColumn, 1);
        grid.Children.Add(wornColumn);

        // The bag, and the compare panel under it.
        var bag = RunGear.Bag(_run, _pack);
        var bagColumn = new StackPanel();
        bagColumn.Children.Add(PageParts.Text($"Bag ({bag.Count})", 19, Palette.Paper, 4, bold: true));
        if (bag.Count == 0) bagColumn.Children.Add(RunParts.Words("Nothing in the bag. Chests, dungeons and the bazaar give gear.", 15, PageParts.Quiet, 4));
        else
        {
            var rows = new StackPanel();
            foreach (var piece in bag) rows.Children.Add(BagRow(piece));
            // Each row is 35 high (32 and its edge) with 4 under it; the list scrolls past four rows (the toolkit's scroll box is as high as it is given, so it is given its content's height up to that).
            bagColumn.Children.Add(new ScrollViewer { Content = rows, Height = Math.Min(4 * RowStep, RowStep * bag.Count), Margin = new Thickness(0, 0, 0, 8) });
        }
        bagColumn.Children.Add(_compareBox = new ScrollViewer { Content = _compare, ClipHitTest = true });
        bagColumn.Children.Add(_gearNote);
        Grid.SetColumn(bagColumn, 2);
        grid.Children.Add(bagColumn);

        Preview(_selected is { } s && _run.GearBag.Contains(s) ? _pack.GearById(s) : null);
        return grid;
    }

    /// <summary>The toolkit's text has no alignment, so a centred line is a block that is centred.</summary>
    private static TextBlock Centred(TextBlock block, bool bold = false)
    {
        block.HorizontalAlignment = HorizontalAlignment.Center;
        if (bold) block.FontWeight = FontWeight.Bold;
        return block;
    }

    private static Element Cut(string words, double size, string colour, bool bold, double width = double.NaN)
    {
        var text = PageParts.Text(words, size, colour, bottom: 0, bold: bold);
        var line = new LobbyPage.Trimmed(text, words, size * PageParts.TextScale, bold) { VerticalAlignment = VerticalAlignment.Center };
        if (!double.IsNaN(width)) line.Width = width;
        return line;
    }

    private static ActionButton Small(string text, Action click, bool primary = false)
    {
        var b = PageParts.Button(text, click, primary);
        b.FontSize = 14;
        b.Padding = new Thickness(10, 2, 10, 3);
        b.VerticalAlignment = VerticalAlignment.Center;
        return b;
    }

    /// <summary>[P4.2] A gear row's height, and the width of the piece's picture in it (the picture keeps the 4 : 3 of the card pictures).</summary>
    private const double RowHeight = 36, IconWidth = 45;

    private Border WornRow(string slot, Gear? piece)
    {
        var line = new DockPanel { Height = RowHeight };
        var kind = Cut(GearText.SlotName(slot), 15, PageParts.Quiet, false, 78);
        DockPanel.SetDock(kind, Dock.Left);
        line.Children.Add(kind);
        line.Children.Add(piece is null ? new Border { Width = IconWidth + 6 } : RunParts.GearIcon(piece, IconWidth));   // [P4.2] the picture of the piece (an empty slot keeps the room)
        if (piece is not null)
        {
            var off = Small("Take off", () => TakeOff(piece.Id));
            DockPanel.SetDock(off, Dock.Right);
            line.Children.Add(off);
            _takeOff[slot] = off;
        }
        line.Children.Add(Cut(piece?.Name ?? "nothing", 16, piece is null ? PageParts.Quiet : Palette.Paper, piece is not null));
        var row = new HoverRow { Child = line, Background = GlTheme.FeltDeep, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 4, 0), Margin = new Thickness(0, 0, 0, 4) };
        _worn[slot] = (row, piece is null ? $"{GearText.SlotName(slot)}: nothing" : $"{GearText.SlotName(slot)}: {piece.Name}");
        if (piece is not null)
        {
            row.Entered = () => Preview(piece);
            row.Left = () => Preview(PickedPiece());
            RunParts.GearTip(row, piece, _pack);                                       // U1: all its stats while the mouse rests on the row
        }
        return row;
    }

    private Gear? PickedPiece() => _selected is { } s && _run.GearBag.Contains(s) ? _pack.GearById(s) : null;

    private Border BagRow(Gear piece)
    {
        var line = new DockPanel { Height = RowHeight };
        int price = Bazaar.GearSellPrice(RunGear.Price(piece));
        var sell = Small($"Sell {price}", () => Sell(piece.Id));
        var equip = Small("Wear", () => Equip(piece.Id), primary: true);
        foreach (var b in new[] { sell, equip })
        {
            b.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Right);
            line.Children.Add(b);
        }
        equip.SetReason(RunGear.CanWear(_run, piece) ? null : RunGear.Equip(_run, _pack, piece.Id).Why);
        var kind = Cut(GearText.SlotName(piece.Slot), 14, PageParts.Quiet, false, 66);
        DockPanel.SetDock(kind, Dock.Left);
        line.Children.Add(kind);
        line.Children.Add(RunParts.GearIcon(piece, IconWidth));                         // [P4.2]
        line.Children.Add(Cut(piece.Name, 16, Palette.Paper, true));
        bool picked = _selected == piece.Id;
        var row = new HoverRow
        {
            Child = line, Background = picked ? GlTheme.Brush("#2f6162") : GlTheme.FeltDeep, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 4, 0), Margin = new Thickness(0, 0, 6, 4),
            BorderBrush = picked ? GlTheme.Brush(Sketch.Edge) : null, BorderThickness = new Thickness(1.5),
        };
        row.Entered = () => Preview(piece);
        row.Left = () => Preview(PickedPiece());
        row.Picked = () => Select(piece.Id);
        RunParts.GearTip(row, piece, _pack, RunGear.WornFor(_run, _pack, piece));      // U1: all its stats while the mouse rests on the row
        _bag[piece.Id] = (row, equip, sell);
        return row;
    }

    /// <summary>A line of the tab: the toolkit has no mouse-enter event, so a line is told when the mouse comes in and goes out, and when it is clicked outside its boards.</summary>
    private sealed class HoverRow : Border
    {
        public Action? Entered { get; set; }
        public Action? Left { get; set; }
        public Action? Picked { get; set; }

        public override void OnMouseEnter(MouseEventArgs e) => Entered?.Invoke();
        public override void OnMouseLeave(MouseEventArgs e) => Left?.Invoke();

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left || Picked is null) return;
            Picked();
            e.Handled = true;
        }
    }

    /// <summary>Picks a piece of the bag for the compare panel (a click on its row).</summary>
    internal void Select(string gearId)
    {
        if (!_run.GearBag.Contains(gearId)) return;
        _selected = gearId;
        _gearNoteText = "";
        if (_tab == Tab.Gear) Show(Tab.Gear);
    }

    /// <summary>Fills the compare panel. A bag piece: what it changes against the piece worn in its slot (each stat before, after and the change). A worn piece: its own stats.
    /// Null: a hint. The numbers come from <see cref="GearText"/>, the one place that reads them off the piece.</summary>
    internal void Preview(Gear? piece)
    {
        _compare.Children.Clear();
        if (piece is null)
        {
            _compare.Children.Add(RunParts.Words("Click a piece in the bag to see what it changes. Wear puts it on in its slot; the piece that was there goes into the bag.", 15, PageParts.Quiet, 2));
            FitCompare();
            return;
        }
        bool isWorn = _run.GearWorn.Contains(piece.Id) && !_run.GearBag.Contains(piece.Id);
        var sameSlot = WornPieces.FirstOrDefault(g => g.Slot == piece.Slot);
        _compare.Children.Add(PageParts.Text(piece.Name, 18, Palette.Paper, 0, bold: true));
        string school = piece.SchoolOnly ? $"{Palette.SchoolName(piece.School)} only" : "any school";
        _compare.Children.Add(PageParts.Text($"{GearText.KindAndSlot(piece)}, level {piece.Level}, {school}", 14, PageParts.Quiet, 3));
        if (isWorn)
        {
            _compare.Children.Add(PageParts.Text("Worn now.", 15, PageParts.Quiet, 2));
            foreach (var stat in GearText.Stats(piece)) _compare.Children.Add(StatLine($"{stat.Label}  {stat.Text}", PageParts.Quiet));
        }
        else
        {
            _compare.Children.Add(PageParts.Text(sameSlot is null ? $"Nothing is worn in the {piece.Slot} slot." : $"Against {sameSlot.Name}:", 15, PageParts.Quiet, 2));
            var changes = GearText.Compare(sameSlot, piece);
            foreach (var c in changes)
                _compare.Children.Add(StatLine($"{c.Label}  {c.BeforeText} to {c.AfterText}  ({c.Text})", c.Better ? PageParts.Good : PageParts.Bad));
            if (changes.Count == 0) _compare.Children.Add(StatLine("No difference in the stats.", PageParts.Quiet));
        }
        if (GearText.DeckLine(piece) is { } deck) _compare.Children.Add(StatLine(deck, Palette.Paper));
        foreach (var card in GearText.Cards(piece, _pack)) _compare.Children.Add(StatLine($"Item card: {card}", Palette.Paper));
        FitCompare();
    }

    /// <summary>The panel as high as its words, up to <see cref="CompareHeight"/> (the toolkit's scroll box is as high as it is given).</summary>
    private void FitCompare()
    {
        _compare.Measure(new Size(470, double.PositiveInfinity));      // a little less than its column, so a line that wraps is counted
        _compareBox.Height = Math.Min(CompareHeight, _compare.DesiredSize.Height);
        OwnerHost?.InvalidateLayout();
    }

    private static TextBlock StatLine(string text, string colour) => PageParts.Text(text, 15, colour, 1);

    /// <summary>Wears a piece of the bag; the one worn in its slot goes into the bag. <see cref="RunGear.Equip"/> says no (too low a level, another school's piece) and why.</summary>
    internal void Equip(string gearId)
    {
        var deal = RunGear.Equip(_run, _pack, gearId);
        Settle(deal, deal.Ok ? $"You put on {_pack.GearById(gearId).Name}." : null);
        if (deal.Ok) _party?.Equip(gearId);               // [F2/V9] a party run: the choice travels, so every computer wears it too
        if (deal.Ok) _selected = null;
        if (_tab == Tab.Gear) Show(Tab.Gear);
    }

    /// <summary>Takes a worn piece off into the bag.</summary>
    internal void TakeOff(string gearId)
    {
        var deal = RunGear.Unequip(_run, _pack, gearId);
        Settle(deal, deal.Ok ? $"You took off {_pack.GearById(gearId).Name}." : null);
        if (deal.Ok) _party?.TakeOff(gearId);             // [F2/V9] travels in a party run
        if (_tab == Tab.Gear) Show(Tab.Gear);
    }

    /// <summary>Sells a piece of the bag for the share <see cref="Bazaar.SellGear"/> pays, after the player says yes (the question is answered later, so the sale is in the callback).</summary>
    internal void Sell(string gearId)
    {
        var piece = _pack.GearById(gearId);
        int price = Bazaar.GearSellPrice(RunGear.Price(piece));
        Sketch.Ask(_over ?? new Grid(), "Sell", $"Sell {piece.Name} for {price} gold?", "Sell", "Keep it", answered: yes =>
        {
            if (!yes) return;
            var deal = Bazaar.SellGear(_run, _pack, gearId);
            Settle(deal, deal.Ok ? $"You sold {piece.Name} for {price} gold." : null);
            if (deal.Ok) _party?.Sell?.Invoke(gearId);
            if (deal.Ok && _selected == gearId && !_run.GearBag.Contains(gearId)) _selected = null;
            if (_tab == Tab.Gear) Show(Tab.Gear);
        });
    }

    private void Settle(Bazaar.Deal deal, string? said)
    {
        _gearNoteText = deal.Ok ? said ?? "" : deal.Why ?? "";
        PageParts.Say(_gearNote, _gearNoteText);
        if (!deal.Ok) return;
        _run = deal.Run;
        RunChanged?.Invoke(_run);
    }

    // ---- the stats tab (U34) ----

    /// <summary>The columns of the table, in order; the rows are the seven schools in <see cref="DuelSetup.Schools"/> order.</summary>
    internal static readonly IReadOnlyList<string> StatsColumns = new[] { "School", "Damage", "Resist", "Accuracy", "Critical", "Block", "Pierce" };
    private const double SchoolColumn = 92, StatColumn = 88, CriticalColumn = 104;      // a rating and its chance, "1000 (100%)", is wider in Lato
    private readonly List<(string Label, string Text)> _statsSummary = new();
    private readonly List<IReadOnlyList<string>> _statsTable = new();

    /// <summary>The four lead numbers of the Stats tab as shown (label, words): level, maximum health, power pip chance, starting pips. Empty while another tab is shown.</summary>
    internal IReadOnlyList<(string Label, string Text)> StatsSummary => _statsSummary;
    /// <summary>The line under them, only for a wizard who has any of it: stun resist, archmastery, shadow pip rating, pip conversion (<see cref="RunStats.Extras"/>).</summary>
    internal IReadOnlyList<(string Label, string Text)> StatsExtras { get; private set; } = Array.Empty<(string, string)>();
    /// <summary>The seven rows of the table as shown, one string for each of <see cref="StatsColumns"/> (the school's name first). Empty while another tab is shown.</summary>
    internal IReadOnlyList<IReadOnlyList<string>> StatsTable => _statsTable;

    /// <summary>A fraction as a percent the way the Gear tab words one ("12%", one decimal only when it has one); the number is <see cref="RunStats"/>'s, only its words are made here.</summary>
    internal static string Percent(double fraction) => GearText.Plain(Math.Round(fraction * 100.0, 1, MidpointRounding.AwayFromZero), true);

    /// <summary>The wizard's numbers as the duel will use them (base wizard and everything worn): all read off <see cref="RunStats.For"/>, nothing worked out here.</summary>
    private Element StatsTab()
    {
        _statsSummary.Clear();
        _statsTable.Clear();
        var stats = RunStats.For(_run, _pack);
        _statsSummary.AddRange(Summary(stats));
        StatsExtras = stats.Extras;
        _statsTable.AddRange(stats.Schools.Select(Cells));
        return StatsPanel(stats);
    }

    /// <summary>All numbers of a wizard: the lead ones, the extras and the table of the schools (the Stats tab, and a click on a friend's name in a duel).</summary>
    internal static StackPanel StatsPanel(RunStats stats)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatsLine(Summary(stats)));
        if (stats.Extras.Count > 0) stack.Children.Add(StatsLine(stats.Extras));

        stack.Children.Add(StatsRow(StatsColumns, header: true));
        foreach (var school in stats.Schools) stack.Children.Add(StatsRow(Cells(school), header: false));
        return stack;
    }

    /// <summary>The lead numbers of a wizard (this tab and the gearset page).</summary>
    internal static (string Label, string Text)[] Summary(RunStats stats) => new (string Label, string Text)[]
    {
        ("Level", stats.Level.ToString()),
        ("Max health", stats.MaxHealth.ToString()),
        ("Max mana", stats.MaxMana.ToString()),
        ("Power pip chance", Percent(stats.PowerPipChance)),
        ("Starting pips", stats.StartingPips.ToString()),
    }.Where(n => n.Label != "Max mana" || stats.MaxMana > 0).ToArray();          // a run without mana says nothing of it

    /// <summary>One school's row of the table, in the order of <see cref="StatsColumns"/>.</summary>
    internal static string[] Cells(RunSchoolStat school) => new[] { Palette.SchoolName(school.School), Percent(school.Damage), Percent(school.Resist), Percent(school.Accuracy), school.CriticalText, school.BlockText, Percent(school.Pierce) };

    /// <summary>Four or five numbers side by side, each under its name.</summary>
    internal static Grid StatsLine(IReadOnlyList<(string Label, string Text)> numbers)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        row.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < Math.Max(4, numbers.Count); i++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
            if (i >= numbers.Count) continue;
            var cell = new StackPanel();
            cell.Children.Add(PageParts.Text(numbers[i].Label, 14, PageParts.Quiet));
            cell.Children.Add(PageParts.Text(numbers[i].Text, 20, Palette.Paper, 0, bold: true));
            Grid.SetColumn(cell, i);
            row.Children.Add(cell);
        }
        return row;
    }

    /// <param name="widths">The width of each column, or null for those of this tab.</param>
    internal static Border StatsRow(IReadOnlyList<string> cells, bool header, IReadOnlyList<double>? widths = null)
    {
        var grid = new Grid { Height = header ? 24 : 30 };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < cells.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(widths?[i] ?? (i == 0 ? SchoolColumn : StatsColumns[i] == "Critical" ? CriticalColumn : StatColumn))));
            var text = PageParts.Text(cells[i], header ? 14 : 16, header ? PageParts.Quiet : Palette.Paper, bold: header || i == 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            if (i > 0) text.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(text, i);
            grid.Children.Add(text);
        }
        return new Border { Child = grid, Background = header ? null : GlTheme.FeltDeep, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(0, 0, 0, 4) };
    }

    private Element DeckTab()
    {
        var stack = new StackPanel();
        string deck = _run.Deck is { } d ? $"{d.Name} ({DeckRules.Count(d, false)} cards, {DeckRules.Count(d, true)} treasure)" : "a ready-made deck of your school, dealt for each fight";
        stack.Children.Add(RunParts.Words($"Your deck: {deck}.", 19, Palette.Paper, 6));
        stack.Children.Add(RunParts.Words($"Your collection: {Runs.CardsOwned(_run)} cards. You build the deck from them, at level {_run.Level}.", 16, PageParts.Quiet, 12));
        // [F3/G7] A party run edits the deck too (the router sends the edited deck through Lobby.EditDeck).
        var edit = _editDeck = PageParts.Button("Edit deck", () => DeckEditWanted?.Invoke(), primary: true);
        edit.HorizontalAlignment = HorizontalAlignment.Left;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        buttons.Children.Add(edit);
        var clear = _clearDeck = PageParts.Button("Clear", ClearDeck);
        clear.Margin = new Thickness(14, 0, 0, 0);
        clear.SetReason(Runs.DeckIsEmpty(_run, _pack) ? "There is nothing in the deck to clear." : null);
        buttons.Children.Add(clear);
        stack.Children.Add(buttons);
        stack.Children.Add(RunParts.Words(Runs.DeckIsEmpty(_run, _pack) ? "Your deck is empty: add cards before you fight, or the fight is lost on the first turn." : "Clear empties the deck and turns the item cards off. The cards go back to your collection and your gear stays worn.", 15, PageParts.Quiet, 2));
        return stack;
    }

    internal ActionButton? ClearDeckButton => Board("BackpackClearDeck", _clearDeck);

    /// <summary>"Clear" on the Deck tab (user 2026-12-09, P1 note 5): the deck goes to 0 cards, main, treasure and item cards, after one question (answered later, in the callback). The cards go
    /// back to the collection and the item cards are switched off with the gear kept worn (<see cref="Runs.ClearDeck"/>), so nothing is lost; the router keeps and saves the run as for any gear change.</summary>
    internal void ClearDeck()
    {
        if (Runs.DeckIsEmpty(_run, _pack)) return;
        Sketch.Ask(_over ?? new Grid(), "Clear the deck", "Take every card out of your deck, the main cards, the treasure cards and the item cards? The cards go back to your collection and the item cards are turned off, but your gear stays worn. A deck with no cards cannot fight.", "Clear", "Keep it", answered: yes =>
        {
            if (!yes) return;
            var was = _run;
            _run = Runs.ClearDeck(_run, _pack);
            _party?.Clear?.Invoke(was, _run);
            RunChanged?.Invoke(_run);
            Show(Tab.Deck);
        });
    }

    private Element SettingsTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Words("Sound and speed. The Sandbox Options (wizard numbers, Fast PvP, the timer) do not apply to a run.", 16, PageParts.Quiet, 12));
        var sounds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        sounds.Children.Add(new SoundButton { FontSize = 26 });
        sounds.Children.Add(new SoundButton(music: true) { FontSize = 26 });
        sounds.Children.Add(PageParts.Button("Sandbox options", () => PageParts.OpenSettings(this, OptionPages.RulesTab)));
        stack.Children.Add(sounds);
        stack.Children.Add(PageParts.Text("Speed of a fight", 17, Sketch.Letters, bottom: 4, bold: true));
        var speeds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var speed in new[] { PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant })
        {
            var pick = new PickButton(speed.ToString(), 110, null) { On = speed == _speed };
            var captured = speed;
            pick.Tapped += () => { _speed = captured; SpeedChosen?.Invoke(captured); Show(Tab.Settings); };
            _speeds.Add((speed, pick));
            speeds.Children.Add(pick);
        }
        stack.Children.Add(speeds);
        stack.Children.Add(PageParts.Text("Add won cards to my deck", 17, Sketch.Letters, bottom: 4, bold: true));
        stack.Children.Add(RunParts.Words("On: a card you win or buy goes into your deck when the deck has room for it (its size and copy limits), and always into your collection. Off: it goes to your collection only, and you build the deck by hand.", 15, PageParts.Quiet, 6));
        var addWon = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var (on, text) in new[] { (true, "On"), (false, "Off") })
        {
            var pick = new PickButton(text, 110, null) { On = on == _addWon };
            var captured = on;
            pick.Tapped += () => { _addWon = captured; AddWonChosen?.Invoke(captured); Show(Tab.Settings); };
            _addWonPicks.Add((on, pick));
            addWon.Children.Add(pick);
        }
        stack.Children.Add(addWon);
        stack.Children.Add(PageParts.Text("Equip new gear", 17, Sketch.Letters, bottom: 4, bold: true));
        stack.Children.Add(RunParts.Words("On: a piece of gear you win or buy is put on at once when you can wear it and its slot is empty or it is the same level or higher than the piece you wear there (that piece goes to your bag). Off: every piece goes to your bag. Each gear page also has an Equip box that starts as this says, for that one piece only.", 15, PageParts.Quiet, 6));
        var equipGear = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var (on, text) in new[] { (true, "On"), (false, "Off") })
        {
            var pick = new PickButton(text, 110, null) { On = on == _equipGear };
            var captured = on;
            pick.Tapped += () => { _equipGear = captured; EquipGearChosen?.Invoke(captured); Show(Tab.Settings); };
            _equipGearPicks.Add((on, pick));
            equipGear.Children.Add(pick);
        }
        stack.Children.Add(equipGear);
        if (WaysOut is { } ways)
        {
            stack.Children.Add(PageParts.Text("Leave the game", 17, Sketch.Letters, bottom: 4, bold: true));
            stack.Children.Add(RunParts.Words("Your career is saved as you go. It goes on where you leave it.", 15, PageParts.Quiet, 6));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var board in new[] { PageParts.Button("Keep playing", () => Closed?.Invoke()), PageParts.Button("Quit to main menu", ways.ToMenu), PageParts.Button("Quit game", ways.Quit) })
            {
                board.Margin = new Thickness(0, 0, 14, 0);
                row.Children.Add(board);
            }
            stack.Children.Add(row);
            return stack;
        }
        if (_party is not null) return stack;          // the host's game keeps the one save of a party: no copies of it
        stack.Children.Add(PageParts.Text("Keep a copy of the run save at every reward pick", 17, Sketch.Letters, bottom: 4, bold: true));
        stack.Children.Add(RunParts.Words($"On: each time you pick a reward, the game also writes a copy of your run, named with the time, in the folder {(Online is null ? "run-copies beside your saved run" : "online-runs\\run-copies")} (the newest 20 are kept). It is only for looking at a pick that went missing. Off: nothing extra is written.", 15, PageParts.Quiet, 6));
        var keepCopy = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (on, text) in new[] { (true, "On"), (false, "Off") })
        {
            var pick = new PickButton(text, 110, null) { On = on == _keepCopy };
            var captured = on;
            pick.Tapped += () => { _keepCopy = captured; KeepCopyChosen?.Invoke(captured); Show(Tab.Settings); };
            _keepCopyPicks.Add((on, pick));
            keepCopy.Children.Add(pick);
        }
        stack.Children.Add(keepCopy);
        return stack;
    }

    private Element? Switch(string id, bool on) => Laid?.Buttons[$"{id}_{(on ? "On" : "Off")}"];

    private readonly List<(bool On, PickButton Pick)> _addWonPicks = new();

    /// <summary>The setting "Add won cards to my deck" as the popup shows it, and its On and Off buttons (for tests).</summary>
    internal bool AddWonToDeck => _addWon;
    internal Element AddWonButton(bool on) => Switch("BackpackAddWon", on) ?? _addWonPicks.Last(p => p.On == on).Pick;

    private readonly List<(bool On, PickButton Pick)> _equipGearPicks = new();

    /// <summary>The setting "Equip new gear" as the popup shows it, and its On and Off buttons (for tests).</summary>
    internal bool EquipNewGear => _equipGear;
    internal Element EquipGearButton(bool on) => Switch("BackpackEquipGear", on) ?? _equipGearPicks.Last(p => p.On == on).Pick;

    private readonly List<(bool On, PickButton Pick)> _keepCopyPicks = new();

    /// <summary>The setting "Keep a copy of the run save at every reward pick" as the popup shows it, and its On and Off buttons (for tests).</summary>
    internal bool KeepRunSaveCopies => _keepCopy;
    internal Element KeepCopyButton(bool on) => Switch("BackpackKeepCopy", on) ?? _keepCopyPicks.Last(p => p.On == on).Pick;

    internal ActionButton? LeaveRunButton => Board("BackpackLeaveRun", _leaveRun);

    private Element SaveTab()
    {
        var stack = new StackPanel();
        if (Online is { } online)
        {
            stack.Children.Add(RunParts.Words(online, 16, PageParts.Quiet, 12));
            _leaveRun = PageParts.Button(LeaveWords, () => QuitWanted?.Invoke());
            _leaveRun.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Children.Add(_leaveRun);
            return stack;
        }
        stack.Children.Add(RunParts.Words("The game saves after every step of the run. Save here to keep this exact moment; save and quit to come back from the modes page.", 16, PageParts.Quiet, 12));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        _save = PageParts.Button("Save", () => PageParts.Say(_saveNote, Save?.Invoke() == true ? "Saved." : "The run could not be saved."));
        _saveQuit = PageParts.Button("Save and quit", SaveAndQuit, primary: true);
        _saveQuit.Margin = new Thickness(14, 0, 0, 0);
        row.Children.Add(_save);
        row.Children.Add(_saveQuit);
        _endRun = PageParts.Button("End Run", EndRun);
        _endRun.Margin = new Thickness(14, 0, 0, 0);
        row.Children.Add(_endRun);
        stack.Children.Add(row);
        stack.Children.Add(_saveNote);
        return stack;
    }

    /// <summary>Saves, then leaves the run; if the save fails the run stays open and says so.</summary>
    internal void SaveAndQuit()
    {
        if (Save?.Invoke() == true) QuitWanted?.Invoke();
        else PageParts.Say(_saveNote, "The run could not be saved, so it was not closed.");
    }

    // ---- laid over a page, as the parchment dialog is ----

    /// <summary>Lays the popup over every cell of <paramref name="over"/> and takes the keys.</summary>
    internal void ShowOver(Grid over)
    {
        _over = over;
        Grid.SetRowSpan(this, Math.Max(1, over.RowDefinitions.Count));
        Grid.SetColumnSpan(this, Math.Max(1, over.ColumnDefinitions.Count));
        over.Children.Add(this);
        if (over.OwnerHost is not { } host) return;
        OwnerHost = host;
        host.InvalidateLayout();
        _focusTaken = true;
        _before = host.FocusedElement;
        host.SetFocus(this);            // the popup has the keys from the start; a page not yet laid out gets them at its first draw
    }

    /// <summary>Takes the popup off <paramref name="over"/> and gives the keys back to where they were.</summary>
    internal void Dismiss(Grid over)
    {
        over.Children.Remove(this);
        var host = OwnerHost ?? over.OwnerHost;
        host?.InvalidateLayout();
        if (_focusTaken) host?.SetFocus(_before);
        _focusTaken = false;
    }

    public override void OnRender(DrawingContext dc)
    {
        if (!_focusTaken && OwnerHost is { } host)
        {
            _focusTaken = true;
            _before = host.FocusedElement;
            host.SetFocus(this);
        }
        base.OnRender(dc);
    }

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        // The dim sheet takes every click so the page below is dead; a click on the sheet itself (not on the board) closes the popup.
        if (!NewLook.On && e.Button == MouseButton.Left && ReferenceEquals(OwnerHost?.HitAt(e.Position), this)) Closed?.Invoke();
        e.Handled = true;
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Closed?.Invoke();
    }

    /// <summary>"End Run" (U17): after one question (giving a run up cannot be undone; answered later, in the callback) the router deletes the save and starts the player on a new run. It is an abandon: the floor does not count as cleared.</summary>
    internal void EndRun() =>
        Sketch.Ask(_over ?? new Grid(), "End the run", EndRunWords, "End run", "Keep playing", answered: yes =>
        {
            if (yes) EndRunWanted?.Invoke();
        });

    /// <summary>The question of <see cref="EndRun"/>.</summary>
    internal const string EndRunWords = "End this run? The saved run is deleted for good and you start a new one. A run ended here does not count as a cleared floor.";
}
