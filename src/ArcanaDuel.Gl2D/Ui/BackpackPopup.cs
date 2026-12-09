using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The backpack of a run, a popup over the map (never in a duel): Gear (empty until gear exists), Deck, Settings (sound, music and speed: the Sandbox Options
/// do not apply in a run) and Save. It shows and asks; the router saves, so <see cref="Save"/> is the router's own save and its answer is shown here. The Gl2D twin of the WPF
/// <c>BackpackPopup</c>. Like the parchment dialog <see cref="Sketch.Ask"/> it is a dim sheet laid over the page: it takes every click and the keys (Esc closes it) while it is up,
/// and a click on the dim sheet outside the board closes it.
/// </summary>
internal sealed class BackpackPopup : Border
{
    public enum Tab { Gear, Deck, Settings, Save }

    private readonly RogueRun _run;
    private PlaySpeed _speed;
    private Tab _tab;
    private readonly List<(Tab Tab, PickButton Pick)> _tabs = new();
    private readonly List<(PlaySpeed Speed, PickButton Pick)> _speeds = new();
    private readonly Border _content = new() { MinHeight = 250 };
    private readonly TextBlock _saveNote = RunParts.Words("", 16, PageParts.Quiet, 4);
    private Element? _before;
    private bool _focusTaken;

    public event Action? Closed;
    public event Action? DeckEditWanted;
    /// <summary>Saved and quit: leave the run for the modes page.</summary>
    public event Action? QuitWanted;
    public event Action<PlaySpeed>? SpeedChosen;
    /// <summary>The router's save of the run; false when it could not be written.</summary>
    public Func<bool>? Save { get; set; }

    public BackpackPopup(RogueRun run, PlaySpeed speed, Tab first = Tab.Gear)
    {
        (_run, _speed, _tab) = (run, speed, first);
        Background = GlTheme.Brush("#cc0d2527");
        Focusable = true;

        var panel = new StackPanel();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (tab, text) in new[] { (Tab.Gear, "Gear"), (Tab.Deck, "Deck"), (Tab.Settings, "Settings"), (Tab.Save, "Save") })
        {
            var pick = new PickButton(text, 120, null);
            var captured = tab;
            pick.Tapped += () => Show(captured);
            _tabs.Add((tab, pick));
            tabs.Children.Add(pick);
        }
        CloseButton = PageParts.Button("Close", () => Closed?.Invoke());
        CloseButton.Margin = new Thickness(14, 0, 0, 0);
        tabs.Children.Add(CloseButton);
        panel.Children.Add(PageParts.Text("Backpack", 26, Palette.Paper, 8, bold: true));
        panel.Children.Add(tabs);
        panel.Children.Add(_content);

        var board = RunParts.Board(panel, new Thickness(24));
        board.Width = 720;
        board.Padding = new Thickness(26, 18, 26, 20);
        board.HorizontalAlignment = HorizontalAlignment.Center;
        board.VerticalAlignment = VerticalAlignment.Center;
        Child = board;

        Show(_tab);
    }

    /// <summary>The Close board.</summary>
    internal ActionButton CloseButton { get; }
    /// <summary>The Edit deck board of the Deck tab (null while another tab is shown).</summary>
    internal ActionButton? EditDeckButton { get; private set; }
    /// <summary>The Save board and the Save and quit board of the Save tab (null while another tab is shown).</summary>
    internal ActionButton? SaveButton { get; private set; }
    internal ActionButton? SaveQuitButton { get; private set; }
    /// <summary>The tab boards, in order.</summary>
    internal IReadOnlyList<(Tab Tab, PickButton Pick)> Tabs => _tabs;
    /// <summary>The speed boards of the Settings tab, in order (empty while another tab is shown).</summary>
    internal IReadOnlyList<(PlaySpeed Speed, PickButton Pick)> SpeedPicks => _speeds;

    internal Tab Shown => _tab;
    /// <summary>The words of the Save tab after a save.</summary>
    internal string SaveNote => _saveNote.Text;

    internal void Show(Tab tab)
    {
        _tab = tab;
        (EditDeckButton, SaveButton, SaveQuitButton) = (null, null, null);
        _speeds.Clear();
        foreach (var (t, pick) in _tabs) pick.On = t == tab;
        _content.Child = tab switch
        {
            Tab.Gear => GearTab(),
            Tab.Deck => DeckTab(),
            Tab.Settings => SettingsTab(),
            _ => SaveTab(),
        };
        OwnerHost?.InvalidateLayout();
    }

    private static Element GearTab() => new StackPanel
    {
        Children =
        {
            RunParts.Words("Gear comes with a later update.", 19, Palette.Paper, 8),
            RunParts.Words("Nothing to wear or carry yet: your wizard goes into every fight with its own spells alone.", 16, PageParts.Quiet),
        },
    };

    private Element DeckTab()
    {
        var stack = new StackPanel();
        string deck = _run.Deck is { } d ? $"{d.Name} ({DeckRules.Count(d, false)} cards, {DeckRules.Count(d, true)} treasure)" : "a ready-made deck of your school, dealt for each fight";
        stack.Children.Add(RunParts.Words($"Your deck: {deck}.", 19, Palette.Paper, 6));
        stack.Children.Add(RunParts.Words($"Your collection: {_run.Collection.Values.Sum()} cards. You build the deck from them, at level {_run.Level}.", 16, PageParts.Quiet, 12));
        var edit = EditDeckButton = PageParts.Button("Edit deck", () => DeckEditWanted?.Invoke(), primary: true);
        edit.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(edit);
        return stack;
    }

    private Element SettingsTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Words("Sound and speed. The Sandbox Options (wizard numbers, Fast PvP, the timer) do not apply to a run.", 16, PageParts.Quiet, 12));
        var sounds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        sounds.Children.Add(new SoundButton());
        sounds.Children.Add(new SoundButton(music: true));
        stack.Children.Add(sounds);
        stack.Children.Add(PageParts.Text("Speed of a fight", 17, Sketch.Letters, bottom: 4, bold: true));
        var speeds = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var speed in new[] { PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant })
        {
            var pick = new PickButton(speed.ToString(), 110, null) { On = speed == _speed };
            var captured = speed;
            pick.Tapped += () => { _speed = captured; SpeedChosen?.Invoke(captured); Show(Tab.Settings); };
            _speeds.Add((speed, pick));
            speeds.Children.Add(pick);
        }
        stack.Children.Add(speeds);
        return stack;
    }

    private Element SaveTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Words("The game saves after every step of the run. Save here to keep this exact moment; save and quit to come back from the modes page.", 16, PageParts.Quiet, 12));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        SaveButton = PageParts.Button("Save", () => PageParts.Say(_saveNote, Save?.Invoke() == true ? "Saved." : "The run could not be saved."));
        SaveQuitButton = PageParts.Button("Save and quit", SaveAndQuit, primary: true);
        SaveQuitButton.Margin = new Thickness(14, 0, 0, 0);
        row.Children.Add(SaveButton);
        row.Children.Add(SaveQuitButton);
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
        if (e.Button == MouseButton.Left && ReferenceEquals(OwnerHost?.HitAt(e.Position), this)) Closed?.Invoke();
        e.Handled = true;
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Closed?.Invoke();
    }
}
