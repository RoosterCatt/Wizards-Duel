using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.App.Sound;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The backpack of a run, a popup over the map (never in a duel): Gear (the worn pieces on the wizard, the bag, equip, compare and sell), Stats (the wizard's numbers, U34), Deck, Settings (sound, music
/// and speed: the Sandbox Options do not apply in a run) and Save. It shows and asks; <see cref="RunGear"/> and <see cref="Bazaar"/> decide every change of the gear and
/// the window saves, so <see cref="Save"/> is the window's own save and its answer is shown here.
/// </summary>
/// <summary>[F2/V9] The backpack of a PARTY run (co-op): each wizard's gear is their own and travels through the lobby, so a piece put on or taken off is SENT (<see cref="Wear"/>, <see cref="TakeOff"/> get the gear id) and applies
/// on every computer; [F3/G7] the deck is edited here too (the window sends the edited deck) and cleared, and gear is sold, as in a solo run. The run on show is the one the lobby last told (<see cref="BackpackPopup.Refresh"/>).</summary>
internal sealed record PartyBackpack(Action<string> Wear, Action<string> TakeOff, Action<string>? Sell = null, Action<Run, Run>? Clear = null, Action? Drink = null);

internal sealed class BackpackPopup : Grid
{
    public enum Tab { Gear, Stats, Deck, Settings, Save }

    private const double TabWidth = 96;             // five tabs and Close must fit the 720 board

    private Run _run;
    private readonly ContentPack _pack;
    private readonly StickerBorder _board;
    private PlaySpeed _speed;
    private bool _addWon;
    private bool _keepCopy;
    private bool _equipGear;
    private Tab _tab = Tab.Gear;
    private readonly List<(Tab Tab, StartScreen.PickButton Pick)> _tabs = new();
    private readonly ContentControl _content = new() { Focusable = false };
    private readonly ScrollViewer _settings = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly TextBlock _saveNote = RunParts.Words("", 16, PageParts.Quiet, 4);
    private TextBlock _gearNote = RunParts.Words("", 15, PageParts.Quiet, 2);          // both are built again with each drawing of the gear tab (an element has one parent)
    private StackPanel _compare = new() { MinHeight = 140 };
    private string _gearNoteText = "";
    private string? _selected;                     // the bag piece picked for the compare panel
    private readonly PartyBackpack? _party;        // [F2/V9] a party run's backpack (null = a solo or competitive run's, as it always was)

    public event Action? Closed;
    public event Action? DeckEditWanted;
    /// <summary>Saved and quit: leave the run for the modes page.</summary>
    public event Action? QuitWanted;
    /// <summary>"End Run" was answered yes (U17): give the run up. The window deletes the save and goes to the run-start page; no floor is credited.</summary>
    public event Action? EndRunWanted;
    public event Action<PlaySpeed>? SpeedChosen;
    /// <summary>"Add won cards to my deck" was switched (P1 note 7): the window saves it with the other settings.</summary>
    public event Action<bool>? AddWonChosen;
    /// <summary>"Equip new gear" was switched (U38): the window saves it with the other settings.</summary>
    public event Action<bool>? EquipGearChosen;
    /// <summary>"Keep a copy of the run save at every reward pick" was switched (U40): saved with the other settings.</summary>
    public event Action<bool>? KeepCopyChosen;
    /// <summary>The gear changed (a piece put on, taken off or sold): the run as it is now. The window keeps and saves it.</summary>
    public event Action<Run>? RunChanged;
    /// <summary>The window's save of the run; false when it could not be written.</summary>
    public Func<bool>? Save { get; set; }
    /// <summary>The board that leaves, where <see cref="Online"/> is said.</summary>
    public string LeaveWords { get; init; } = "Leave the run";
    /// <summary>A run with others: what the Save tab says; it has one button, to leave.</summary>
    /// <summary>Career mode: the settings have the ways out of the game (user, 2026-12-25).</summary>
    public (Action ToMenu, Action Quit)? WaysOut { get => _waysOut; init { _waysOut = value; if (_tab == Tab.Settings) Show(_tab); } }
    private readonly (Action ToMenu, Action Quit)? _waysOut;
    /// <summary>Career mode: opens its map; the backpack then has a board for it.</summary>
    public Action? Map { get => _map; init { _map = value; _mapBoard.Visibility = Visibility.Visible; if (NewLook.On) Show(_tab); } }
    private readonly Action? _map;
    private readonly ActionButton _mapBoard;
    public string? Online { get => _online; init { _online = value; if (_tab is Tab.Save or Tab.Settings) Show(_tab); } }
    private readonly string? _online;

    public BackpackPopup(Run run, PlaySpeed speed, Tab first = Tab.Gear, ContentPack? pack = null, bool addWonToDeck = true, bool keepRunSaveCopies = false, bool equipNewGear = true, PartyBackpack? party = null)
    {
        (_run, _speed, _tab, _addWon, _keepCopy, _equipGear, _party) = (run, speed, first, addWonToDeck, keepRunSaveCopies, equipNewGear, party);
        _pack = pack ?? SampleContent.StarterPack;
        Background = NewLook.On ? LookPage.Desk(PageGrounds.Backpack.Desk) : Theme.Brush("#cc0d2527");
        MouseLeftButtonDown += (_, e) => { if (!NewLook.On && e.OriginalSource == this) { Closed?.Invoke(); e.Handled = true; } };
        AutomationProperties.SetAutomationId(this, "Backpack_Popup");

        var panel = new DockPanel();          // [task 7.9] the tab gets the height that is left, so the settings scroll in a low window
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (tab, text) in new[] { (Tab.Gear, "Gear"), (Tab.Stats, "Stats"), (Tab.Deck, "Deck"), (Tab.Settings, "Settings"), (Tab.Save, "Save") })
        {
            var pick = new StartScreen.PickButton(text, TabWidth, null);
            if (NewLook.On) (pick.TabColour, pick.MinWidth, pick.Padding, pick.Margin) = (PageLook.TabColour(text), 0, new Thickness(PageLook.TabFace, 9, 12, 10), new Thickness(0, 0, 3, 0));
            AutomationProperties.SetAutomationId(pick, $"BackpackTab_{text}");
            var captured = tab;
            pick.Tapped += () => Show(captured);
            _tabs.Add((tab, pick));
            tabs.Children.Add(pick);
        }
        var close = PageParts.Button("Close", "BackpackClose", () => Closed?.Invoke());
        close.Margin = new Thickness(14, 0, 0, 0);
        tabs.Children.Add(close);
        _mapBoard = PageParts.Button("Map", "BackpackMap", () => Map?.Invoke());
        (_mapBoard.Margin, _mapBoard.Visibility) = (new Thickness(0, 0, 8, 0), Visibility.Collapsed);
        tabs.Children.Insert(4, _mapBoard);         // before Save, as on the deck page of career mode
        foreach (var top in new UIElement[] { PageParts.Text("Backpack", 26, Palette.Paper, 8, bold: true), tabs })
        {
            DockPanel.SetDock(top, Dock.Top);
            panel.Children.Add(top);
        }
        _content.MinHeight = 250;
        panel.Children.Add(_content);

        var board = _board = RunParts.Board(panel, new Thickness(24));
        board.Padding = new Thickness(26, 18, 26, 20);
        board.HorizontalAlignment = HorizontalAlignment.Center;
        board.VerticalAlignment = VerticalAlignment.Center;
        if (NewLook.On) (Focusable, FocusVisualStyle) = (true, null); else Children.Add(board);

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Closed?.Invoke(); } };
        Show(_tab);
    }

    internal Tab Shown => _tab;

    /// <summary>[F2/V9] A party run's lobby told a newer run (a piece put on or off travelled and came back, a take, the gold): show it, on the tab that is open.</summary>
    internal void Refresh(Run run)
    {
        _run = run;
        if (_selected is { } s && !run.GearBag.Contains(s)) _selected = null;
        Show(_tab);
    }
    /// <summary>The words of the Save tab after a save.</summary>
    internal string SaveNote => _saveNote.Text;

    private readonly ListPlaces _lists = new();
    private double _laidAt;          // how far the list of the open tab is scrolled in the new look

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
            SoundButtons = (p, x, y, w, h) => { p.Put(new SoundButton { FontSize = 26 }.With(b => AutomationProperties.SetAutomationId(b, "BackpackSound")), x, y, w, h); p.Put(new SoundButton(music: true) { FontSize = 26 }.With(b => AutomationProperties.SetAutomationId(b, "BackpackMusic")), x + w + 20, y, w, h); },
            Speed = _speed, ChooseSpeed = speed => { _speed = speed; SpeedChosen?.Invoke(speed); Show(Tab.Settings); },
            AddWon = _addWon, ChooseAddWon = on => { _addWon = on; AddWonChosen?.Invoke(on); Show(Tab.Settings); },
            Equip = _equipGear, ChooseEquip = on => { _equipGear = on; EquipGearChosen?.Invoke(on); Show(Tab.Settings); },
            KeepCopy = _keepCopy, ChooseKeepCopy = _party is not null ? null : on => { _keepCopy = on; KeepCopyChosen?.Invoke(on); Show(Tab.Settings); },
            Sandbox = () => PageParts.OpenSettings(this, OptionPages.RulesTab),
            Online = Online, LeaveWords = LeaveWords, WaysOut = WaysOut, Leave = () => QuitWanted?.Invoke(), SaveNote = _saveNote.Text,
            Save = () => { _saveNote.Text = (Save?.Invoke() == true ? "Saved." : "The run could not be saved."); Show(Tab.Save); }, SaveQuit = () => { SaveAndQuit(); if (_saveNote.Text.Length > 0) Show(Tab.Save); }, EndRun = EndRun,
        };
        Children.Clear();
        Children.Add(PaperView.Of(p => RunBackpack.Page(p, bag), _lists));
        if (IsLoaded) Focus();          // the button that had the keys is gone
    }

    /// <summary>Something was chosen in the settings over the backpack.</summary>
    internal void Heard(Settings now)
    {
        (_speed, _addWon, _keepCopy, _equipGear) = (now.Speed, now.AddWonCardsToDeck, now.KeepRunSaveCopyAtEveryRewardPick, now.EquipNewGear);
        if (_tab == Tab.Settings) Show(_tab);
    }

    internal void Show(Tab tab)
    {
        if (tab == Tab.Deck && _map is not null) { DeckEditWanted?.Invoke(); return; }      // career mode has one page for the deck, the same as with P (user, 2026-12-27)
        _tab = tab;
        if (NewLook.On) { Lay(); return; }
        // The gear tab is wide (the figure, the worn pieces and the bag side by side); the others are a narrow board.
        _board.HorizontalAlignment = tab == Tab.Gear ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        _board.Width = tab == Tab.Gear ? double.NaN : 720;
        _board.MaxWidth = tab == Tab.Gear ? 1120 : double.PositiveInfinity;
        foreach (var (t, pick) in _tabs) pick.On = t == tab;
        _content.Content = tab switch
        {
            Tab.Gear => GearTab(),
            Tab.Stats => StatsTab(),
            Tab.Deck => DeckTab(),
            Tab.Settings => _settings.With(s => s.Content = SettingsTab()),
            _ => SaveTab(),
        };
    }

    // ---- the gear tab ----

    /// <summary>The run as it is now (a piece put on or sold changes it).</summary>
    internal Run Run => _run;
    internal string GearNote => _gearNoteText;
    /// <summary>The ids of the bag, in order.</summary>
    internal IReadOnlyList<string> Bag => _run.GearBag;
    /// <summary>The words of the compare panel: the piece, what it changes against the one worn in its slot, one line each.</summary>
    internal IReadOnlyList<string> CompareLines => _compare.Children.OfType<TextBlock>().Select(t => t.Text).ToArray();

    private IReadOnlyList<Gear> WornPieces => RunGear.Worn(_run, _pack);

    /// <summary>[0.8.4.4] The most height of the compare panel: gear above level 50 says up to 25 lines, the window has room for this much under the bag. The rest scrolls.</summary>
    private const double CompareHeight = 300;

    private UIElement GearTab()
    {
        var worn = WornPieces;
        _compare = new StackPanel { MinHeight = 140 };
        _gearNote = RunParts.Words(_gearNoteText, 15, PageParts.Quiet, 2);
        var grid = new Grid { MinHeight = 300 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });

        // The wizard with the pieces that show on it, and where the wizard stands.
        var me = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        var figure = new WizardFigure { Width = 124, Height = 198, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6), Wearing = worn.Select(g => g.Look).ToArray() };
        figure.Set(_run.School, Palette.SchoolColour(_run.School), Facing.Away, Pose.Stand);
        AutomationProperties.SetAutomationId(figure, "GearWizard");
        me.Children.Add(figure);
        me.Children.Add(RunParts.Words($"{Palette.SchoolName(_run.School)} wizard", 17, Palette.Paper, 1).With(t => { t.FontWeight = FontWeights.Bold; t.HorizontalAlignment = HorizontalAlignment.Center; }));
        me.Children.Add(RunParts.Words($"Level {_run.Level}", 16, PageParts.Quiet, 1).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        me.Children.Add(RunParts.Words($"Health {_run.Health} of {RunGear.MaxHealth(_run)}", 16, PageParts.Quiet, 1).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        if (!_run.ManaOff) me.Children.Add(RunParts.Words(RunWords.Mana(_run, _pack), 16, PageParts.Quiet, 1).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        me.Children.Add(RunParts.Words($"{_run.Gold} gold", 16, PageParts.Quiet, 0).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        grid.Children.Add(me);

        // What is worn: one line for each slot.
        var wornColumn = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        wornColumn.Children.Add(PageParts.Text("Worn", 19, Palette.Paper, 4, bold: true));
        foreach (string slot in RunGear.Slots)
        {
            var piece = worn.FirstOrDefault(g => g.Slot == slot);
            wornColumn.Children.Add(WornRow(slot, piece));
        }
        Grid.SetColumn(wornColumn, 1);
        grid.Children.Add(wornColumn);

        // The bag, and the compare panel under it.
        var bag = RunGear.Bag(_run, _pack);
        var bagColumn = new StackPanel();
        bagColumn.Children.Add(PageParts.Text($"Bag ({bag.Count})", 19, Palette.Paper, 4, bold: true));
        var rows = new StackPanel();
        foreach (var piece in bag) rows.Children.Add(BagRow(piece));
        if (bag.Count == 0) rows.Children.Add(RunParts.Words("Nothing in the bag. Chests, dungeons and the bazaar give gear.", 15, PageParts.Quiet, 4));
        bagColumn.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 152, Focusable = false, Margin = new Thickness(0, 0, 0, 8) });
        bagColumn.Children.Add(new ScrollViewer { Content = _compare, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = CompareHeight, Focusable = false });
        bagColumn.Children.Add(_gearNote);
        Grid.SetColumn(bagColumn, 2);
        grid.Children.Add(bagColumn);

        Preview(_selected is { } s && _run.GearBag.Contains(s) ? _pack.GearById(s) : null);
        return grid;
    }

    /// <summary>[P4.2] A gear row's height, and the width of the piece's picture in it (the picture keeps the 4 : 3 of the card pictures).</summary>
    private const double RowHeight = 36, IconWidth = 45;

    private Border WornRow(string slot, Gear? piece)
    {
        var line = new DockPanel { Height = RowHeight };
        var kind = PageParts.Text(GearText.SlotName(slot), 15, PageParts.Quiet).With(t => { t.Width = 66; t.VerticalAlignment = VerticalAlignment.Center; });
        line.Children.Add(kind);
        line.Children.Add(piece is null ? new Border { Width = IconWidth + 6 } : RunParts.GearIcon(piece, IconWidth));   // [P4.2] the picture of the piece (an empty slot keeps the room)
        if (piece is not null)
        {
            var off = PageParts.Button("Take off", $"GearTakeOff_{slot}", () => TakeOff(piece.Id));
            off.FontSize = 14;
            off.Padding = new Thickness(10, 2, 10, 3);
            DockPanel.SetDock(off, Dock.Right);
            line.Children.Add(off);
        }
        line.Children.Add(PageParts.Text(piece?.Name ?? "nothing", 16, piece is null ? PageParts.Quiet : Palette.Paper, bold: piece is not null)
            .With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
        var row = new Border { Child = line, Background = Theme.FeltDeep, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 4, 0), Margin = new Thickness(0, 0, 0, 4) };
        AutomationProperties.SetAutomationId(row, $"GearWorn_{slot}");
        AutomationProperties.SetName(row, piece is null ? $"{GearText.SlotName(slot)}: nothing" : $"{GearText.SlotName(slot)}: {piece.Name}");
        if (piece is not null)
        {
            row.MouseEnter += (_, _) => Preview(piece);
            row.MouseLeave += (_, _) => Preview(_selected is { } s && _run.GearBag.Contains(s) ? _pack.GearById(s) : null);
            RunParts.GearTip(row, piece, _pack);                                       // U1: all its stats while the mouse rests on the row
        }
        return row;
    }

    private Border BagRow(Gear piece)
    {
        var line = new DockPanel { Height = RowHeight };
        int price = Bazaar.GearSellPrice(RunGear.Price(piece));
        var sell = PageParts.Button($"Sell {price}", $"GearSell_{piece.Id}", () => Sell(piece.Id));
        var equip = PageParts.Button("Wear", $"GearEquip_{piece.Id}", () => Equip(piece.Id), primary: true);
        foreach (var b in new[] { sell, equip })
        {
            b.FontSize = 14;
            b.Padding = new Thickness(10, 2, 10, 3);
            b.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Right);
            line.Children.Add(b);
        }
        equip.SetReason(RunGear.CanWear(_run, piece) ? null : RunGear.Equip(_run, _pack, piece.Id).Why);
        line.Children.Add(PageParts.Text(GearText.SlotName(piece.Slot), 14, PageParts.Quiet).With(t => { t.Width = 58; t.VerticalAlignment = VerticalAlignment.Center; }));
        line.Children.Add(RunParts.GearIcon(piece, IconWidth));                         // [P4.2]
        line.Children.Add(PageParts.Text(piece.Name, 16, Palette.Paper, bold: true)
            .With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
        bool picked = _selected == piece.Id;
        var row = new Border
        {
            Child = line, Background = picked ? Theme.Brush("#2f6162") : Theme.FeltDeep, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 4, 0), Margin = new Thickness(0, 0, 6, 4),
            Cursor = Cursors.Hand, BorderBrush = picked ? Theme.Brush(Sketch.Edge) : Brushes.Transparent, BorderThickness = new Thickness(1.5),
        };
        AutomationProperties.SetAutomationId(row, $"GearBag_{piece.Id}");
        AutomationProperties.SetName(row, $"{GearText.SlotName(piece.Slot)}: {piece.Name}");
        row.MouseEnter += (_, _) => Preview(piece);
        row.MouseLeave += (_, _) => Preview(_selected is { } s && _run.GearBag.Contains(s) ? _pack.GearById(s) : null);
        row.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not ActionButton) { Select(piece.Id); e.Handled = true; } };
        RunParts.GearTip(row, piece, _pack, RunGear.WornFor(_run, _pack, piece));      // U1: all its stats while the mouse rests on the row
        return row;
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
            return;
        }
        bool isWorn = _run.GearWorn.Contains(piece.Id) && !_run.GearBag.Contains(piece.Id);
        var sameSlot = WornPieces.FirstOrDefault(g => g.Slot == piece.Slot);
        _compare.Children.Add(PageParts.Text(piece.Name, 18, Palette.Paper, 0, bold: true).With(t => t.TextWrapping = TextWrapping.Wrap));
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
    }

    private static TextBlock StatLine(string text, string colour) => PageParts.Text(text, 15, colour, 1).With(t => t.TextWrapping = TextWrapping.Wrap);

    /// <summary>Wears a piece of the bag; the one worn in its slot goes into the bag. <see cref="RunGear.Equip"/> says no (too low a level, another school's piece) and why.</summary>
    internal void Equip(string gearId)
    {
        var deal = RunGear.Equip(_run, _pack, gearId);
        Settle(deal, deal.Ok ? $"You put on {_pack.GearById(gearId).Name}." : null);
        if (deal.Ok) _party?.Wear(gearId);                     // [F2/V9] a party run: the choice travels, and every computer applies the same one
        if (deal.Ok) _selected = null;
        if (_tab == Tab.Gear) Show(Tab.Gear);
    }

    /// <summary>Takes a worn piece off into the bag.</summary>
    internal void TakeOff(string gearId)
    {
        var deal = RunGear.Unequip(_run, _pack, gearId);
        Settle(deal, deal.Ok ? $"You took off {_pack.GearById(gearId).Name}." : null);
        if (deal.Ok) _party?.TakeOff(gearId);                  // [F2/V9]
        if (_tab == Tab.Gear) Show(Tab.Gear);
    }

    /// <summary>Sells a piece of the bag for the share <see cref="Bazaar.SellGear"/> pays, after the player says yes.</summary>
    internal void Sell(string gearId)
    {
        var piece = _pack.GearById(gearId);
        int price = Bazaar.GearSellPrice(RunGear.Price(piece));
        if (!Sketch.Ask(Window.GetWindow(this), "Sell", $"Sell {piece.Name} for {price} gold?", "Sell", "Keep it")) return;
        var deal = Bazaar.SellGear(_run, _pack, gearId);
        Settle(deal, deal.Ok ? $"You sold {piece.Name} for {price} gold." : null);
        if (deal.Ok) _party?.Sell?.Invoke(gearId);
        if (deal.Ok && _selected == gearId && !_run.GearBag.Contains(gearId)) _selected = null;
        if (_tab == Tab.Gear) Show(Tab.Gear);
    }

    private void Settle(Bazaar.Deal deal, string? said)
    {
        _gearNoteText = _gearNote.Text = deal.Ok ? said ?? "" : deal.Why ?? "";
        if (!deal.Ok) return;
        _run = deal.Run;
        RunChanged?.Invoke(_run);
    }

    // ---- the stats tab (U34) ----

    /// <summary>The columns of the table, in order; the rows are the seven schools in <see cref="DuelSetup.Schools"/> order.</summary>
    internal static readonly IReadOnlyList<string> StatsColumns = new[] { "School", "Damage", "Resist", "Accuracy", "Critical", "Block", "Pierce" };
    private const double SchoolColumn = 92, StatColumn = 88;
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
    private UIElement StatsTab()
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
        foreach (var school in stats.Schools)
        {
            var row = StatsRow(Cells(school), header: false);
            AutomationProperties.SetAutomationId(row, $"StatsRow_{school.School}");
            stack.Children.Add(row);
        }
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
        for (int i = 0; i < Math.Max(4, numbers.Count); i++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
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
        for (int i = 0; i < cells.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths?[i] ?? (i == 0 ? SchoolColumn : StatColumn)) });
            var text = PageParts.Text(cells[i], header ? 14 : 16, header ? PageParts.Quiet : Palette.Paper, bold: header || i == 0)
                .With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.NoWrap; });
            if (i > 0) text.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(text, i);
            grid.Children.Add(text);
        }
        return new Border { Child = grid, Background = header ? Brushes.Transparent : Theme.FeltDeep, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(0, 0, 0, 4) };
    }

    private UIElement DeckTab()
    {
        var stack = new StackPanel();
        string deck = _run.Deck is { } d ? $"{d.Name} ({DeckRules.Count(d, false)} cards, {DeckRules.Count(d, true)} treasure)" : "a ready-made deck of your school, dealt for each fight";
        stack.Children.Add(RunParts.Words($"Your deck: {deck}.", 19, Palette.Paper, 6));
        stack.Children.Add(RunParts.Words($"Your collection: {Runs.CardsOwned(_run)} cards. You build the deck from them, at level {_run.Level}.", 16, PageParts.Quiet, 12));
        var edit = PageParts.Button("Edit deck", "BackpackEditDeck", () => DeckEditWanted?.Invoke(), primary: true);
        var clear = PageParts.Button("Clear", "BackpackClearDeck", ClearDeck);
        clear.Margin = new Thickness(14, 0, 0, 0);
        clear.SetReason(Runs.DeckIsEmpty(_run, _pack) ? "There is nothing in the deck to clear." : null);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        buttons.Children.Add(edit);
        buttons.Children.Add(clear);
        stack.Children.Add(buttons);
        stack.Children.Add(RunParts.Words(Runs.DeckIsEmpty(_run, _pack) ? "Your deck is empty: add cards before you fight, or the fight is lost on the first turn." : "Clear empties the deck and turns the item cards off. The cards go back to your collection and your gear stays worn.", 15, PageParts.Quiet, 2)
            .With(t => t.Margin = new Thickness(0, 10, 0, 0)));
        return stack;
    }

    /// <summary>"Clear" on the Deck tab (user 2026-12-09, P1 note 5): the deck goes to 0 cards, main, treasure and item cards, after one question (it is rare and costly to undo). The cards go
    /// back to the collection and the item cards are switched off with the gear kept worn (<see cref="Runs.ClearDeck"/>), so nothing is lost; the window keeps and saves the run as for any gear change.</summary>
    internal void ClearDeck()
    {
        if (Runs.DeckIsEmpty(_run, _pack)) return;
        if (!Sketch.Ask(Window.GetWindow(this), "Clear the deck", "Take every card out of your deck, the main cards, the treasure cards and the item cards? The cards go back to your collection and the item cards are turned off, but your gear stays worn. A deck with no cards cannot fight.", "Clear", "Keep it")) return;
        var was = _run;
        _run = Runs.ClearDeck(_run, _pack);
        _party?.Clear?.Invoke(was, _run);
        RunChanged?.Invoke(_run);
        Show(Tab.Deck);
    }

    private UIElement SettingsTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Words("Sound and speed. The Sandbox Options (wizard numbers, Fast PvP, the timer) do not apply to a run.", 16, PageParts.Quiet, 12));
        var sounds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        sounds.Children.Add(new SoundButton { FontSize = 26 }.With(b => AutomationProperties.SetAutomationId(b, "BackpackSound")));
        sounds.Children.Add(new SoundButton(music: true) { FontSize = 26 }.With(b => AutomationProperties.SetAutomationId(b, "BackpackMusic")));
        sounds.Children.Add(PageParts.Button("Sandbox options", "BackpackSandbox", () => PageParts.OpenSettings(this, OptionPages.RulesTab)));
        stack.Children.Add(sounds);
        stack.Children.Add(PageParts.Text("Speed of a fight", 17, Sketch.Letters, bottom: 4, bold: true));
        var speeds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var speed in new[] { PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant })
        {
            var pick = new StartScreen.PickButton(speed.ToString(), 110, null) { On = speed == _speed };
            AutomationProperties.SetAutomationId(pick, $"BackpackSpeed_{speed}");
            var captured = speed;
            pick.Tapped += () => { _speed = captured; SpeedChosen?.Invoke(captured); Show(Tab.Settings); };
            speeds.Children.Add(pick);
        }
        stack.Children.Add(speeds);
        stack.Children.Add(PageParts.Text("Add won cards to my deck", 17, Sketch.Letters, bottom: 4, bold: true));
        stack.Children.Add(RunParts.Words("On: a card you win or buy goes into your deck when the deck has room for it (its size and copy limits), and always into your collection. Off: it goes to your collection only, and you build the deck by hand.", 15, PageParts.Quiet, 6));
        var addWon = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var (on, text) in new[] { (true, "On"), (false, "Off") })
        {
            var pick = new StartScreen.PickButton(text, 110, null) { On = on == _addWon };
            AutomationProperties.SetAutomationId(pick, $"BackpackAddWon_{text}");
            var captured = on;
            pick.Tapped += () => { _addWon = captured; AddWonChosen?.Invoke(captured); Show(Tab.Settings); };
            addWon.Children.Add(pick);
        }
        stack.Children.Add(addWon);
        stack.Children.Add(PageParts.Text("Equip new gear", 17, Sketch.Letters, bottom: 4, bold: true));
        stack.Children.Add(RunParts.Words("On: a piece of gear you win or buy is put on at once when you can wear it and its slot is empty or it is the same level or higher than the piece you wear there (that piece goes to your bag). Off: every piece goes to your bag. Each gear page also has an Equip box that starts as this says, for that one piece only.", 15, PageParts.Quiet, 6));
        var equipGear = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var (on, text) in new[] { (true, "On"), (false, "Off") })
        {
            var pick = new StartScreen.PickButton(text, 110, null) { On = on == _equipGear };
            AutomationProperties.SetAutomationId(pick, $"BackpackEquipGear_{text}");
            var captured = on;
            pick.Tapped += () => { _equipGear = captured; EquipGearChosen?.Invoke(captured); Show(Tab.Settings); };
            equipGear.Children.Add(pick);
        }
        stack.Children.Add(equipGear);
        if (WaysOut is { } ways)
        {
            stack.Children.Add(PageParts.Text("Leave the game", 17, Sketch.Letters, bottom: 4, bold: true));
            stack.Children.Add(RunParts.Words("Your career is saved as you go. It goes on where you leave it.", 15, PageParts.Quiet, 6));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var board in new[] { PageParts.Button("Keep playing", "BackpackKeepPlaying", () => Closed?.Invoke()), PageParts.Button("Quit to main menu", "BackpackQuitMenu", ways.ToMenu), PageParts.Button("Quit game", "BackpackQuitGame", ways.Quit) })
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
            var pick = new StartScreen.PickButton(text, 110, null) { On = on == _keepCopy };
            AutomationProperties.SetAutomationId(pick, $"BackpackKeepCopy_{text}");
            var captured = on;
            pick.Tapped += () => { _keepCopy = captured; KeepCopyChosen?.Invoke(captured); Show(Tab.Settings); };
            keepCopy.Children.Add(pick);
        }
        stack.Children.Add(keepCopy);
        return stack;
    }

    /// <summary>The setting "Add won cards to my deck" as the popup shows it.</summary>
    internal bool AddWonToDeck => _addWon;

    /// <summary>The setting "Equip new gear" as the popup shows it.</summary>
    internal bool EquipNewGear => _equipGear;

    /// <summary>The setting "Keep a copy of the run save at every reward pick" as the popup shows it.</summary>
    internal bool KeepRunSaveCopies => _keepCopy;

    private UIElement SaveTab()
    {
        var stack = new StackPanel();
        if (Online is { } online)
        {
            stack.Children.Add(RunParts.Words(online, 16, PageParts.Quiet, 12));
            stack.Children.Add(PageParts.Button(LeaveWords, "BackpackLeaveRun", () => QuitWanted?.Invoke()).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
            return stack;
        }
        stack.Children.Add(RunParts.Words("The game saves after every step of the run. Save here to keep this exact moment; save and quit to come back from the modes page.", 16, PageParts.Quiet, 12));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        row.Children.Add(PageParts.Button("Save", "BackpackSave", () => _saveNote.Text = Save?.Invoke() == true ? "Saved." : "The run could not be saved."));
        row.Children.Add(PageParts.Button("Save and quit", "BackpackSaveQuit", SaveAndQuit, primary: true).With(b => b.Margin = new Thickness(14, 0, 0, 0)));
        row.Children.Add(PageParts.Button("End Run", "BackpackEndRun", EndRun).With(b => b.Margin = new Thickness(14, 0, 0, 0)));
        stack.Children.Add(row);
        (_saveNote.Parent as Panel)?.Children.Remove(_saveNote);          // the tab may be drawn again
        stack.Children.Add(_saveNote);
        return stack;
    }

    /// <summary>Saves, then leaves the run; if the save fails the run stays open and says so.</summary>
    internal void SaveAndQuit()
    {
        if (Save?.Invoke() == true) QuitWanted?.Invoke();
        else _saveNote.Text = "The run could not be saved, so it was not closed.";
    }

    /// <summary>"End Run" (U17): after one question (giving a run up cannot be undone) the window deletes the save and starts the player on a new run. It is an abandon: the floor does not count as cleared.</summary>
    internal void EndRun()
    {
        if (!Sketch.Ask(Window.GetWindow(this), "End the run", EndRunWords, "End run", "Keep playing")) return;
        EndRunWanted?.Invoke();
    }

    /// <summary>The question of <see cref="EndRun"/>.</summary>
    internal const string EndRunWords = "End this run? The saved run is deleted for good and you start a new one. A run ended here does not count as a cleared floor.";
}
