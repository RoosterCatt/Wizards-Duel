using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Sound;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The backpack of a run, a popup over the map (never in a duel): Gear (empty until gear exists), Deck, Settings (sound, music and speed: the Sandbox Options
/// do not apply in a run) and Save. It shows and asks; the window saves, so <see cref="Save"/> is the window's own save and its answer is shown here.
/// </summary>
internal sealed class BackpackPopup : Grid
{
    public enum Tab { Gear, Deck, Settings, Save }

    private readonly Run _run;
    private PlaySpeed _speed;
    private Tab _tab = Tab.Gear;
    private readonly List<(Tab Tab, StartScreen.PickButton Pick)> _tabs = new();
    private readonly ContentControl _content = new() { Focusable = false };
    private readonly TextBlock _saveNote = RunParts.Words("", 16, PageParts.Quiet, 4);

    public event Action? Closed;
    public event Action? DeckEditWanted;
    /// <summary>Saved and quit: leave the run for the modes page.</summary>
    public event Action? QuitWanted;
    public event Action<PlaySpeed>? SpeedChosen;
    /// <summary>The window's save of the run; false when it could not be written.</summary>
    public Func<bool>? Save { get; set; }

    public BackpackPopup(Run run, PlaySpeed speed, Tab first = Tab.Gear)
    {
        (_run, _speed, _tab) = (run, speed, first);
        Background = Theme.Brush("#cc0d2527");
        MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == this) { Closed?.Invoke(); e.Handled = true; } };
        AutomationProperties.SetAutomationId(this, "Backpack_Popup");

        var panel = new StackPanel();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (tab, text) in new[] { (Tab.Gear, "Gear"), (Tab.Deck, "Deck"), (Tab.Settings, "Settings"), (Tab.Save, "Save") })
        {
            var pick = new StartScreen.PickButton(text, 120, null);
            AutomationProperties.SetAutomationId(pick, $"BackpackTab_{text}");
            var captured = tab;
            pick.Tapped += () => Show(captured);
            _tabs.Add((tab, pick));
            tabs.Children.Add(pick);
        }
        var close = PageParts.Button("Close", "BackpackClose", () => Closed?.Invoke());
        close.Margin = new Thickness(14, 0, 0, 0);
        tabs.Children.Add(close);
        panel.Children.Add(PageParts.Text("Backpack", 26, Palette.Paper, 8, bold: true));
        panel.Children.Add(tabs);
        _content.MinHeight = 250;
        panel.Children.Add(_content);

        var board = RunParts.Board(panel, new Thickness(24));
        board.Width = 720;
        board.Padding = new Thickness(26, 18, 26, 20);
        board.HorizontalAlignment = HorizontalAlignment.Center;
        board.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(board);

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Closed?.Invoke(); } };
        Show(_tab);
    }

    internal Tab Shown => _tab;
    /// <summary>The words of the Save tab after a save.</summary>
    internal string SaveNote => _saveNote.Text;

    internal void Show(Tab tab)
    {
        _tab = tab;
        foreach (var (t, pick) in _tabs) pick.On = t == tab;
        _content.Content = tab switch
        {
            Tab.Gear => GearTab(),
            Tab.Deck => DeckTab(),
            Tab.Settings => SettingsTab(),
            _ => SaveTab(),
        };
    }

    private static UIElement GearTab() => new StackPanel
    {
        Children =
        {
            RunParts.Words("Gear comes with a later update.", 19, Palette.Paper, 8),
            RunParts.Words("Nothing to wear or carry yet: your wizard goes into every fight with its own spells alone.", 16, PageParts.Quiet),
        },
    };

    private UIElement DeckTab()
    {
        var stack = new StackPanel();
        string deck = _run.Deck is { } d ? $"{d.Name} ({DeckRules.Count(d, false)} cards, {DeckRules.Count(d, true)} treasure)" : "a ready-made deck of your school, dealt for each fight";
        stack.Children.Add(RunParts.Words($"Your deck: {deck}.", 19, Palette.Paper, 6));
        stack.Children.Add(RunParts.Words($"Your collection: {_run.Collection.Values.Sum()} cards. You build the deck from them, at level {_run.Level}.", 16, PageParts.Quiet, 12));
        var edit = PageParts.Button("Edit deck", "BackpackEditDeck", () => DeckEditWanted?.Invoke(), primary: true);
        edit.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(edit);
        return stack;
    }

    private UIElement SettingsTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Words("Sound and speed. The Sandbox Options (wizard numbers, Fast PvP, the timer) do not apply to a run.", 16, PageParts.Quiet, 12));
        var sounds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        sounds.Children.Add(new SoundButton().With(b => AutomationProperties.SetAutomationId(b, "BackpackSound")));
        sounds.Children.Add(new SoundButton(music: true).With(b => AutomationProperties.SetAutomationId(b, "BackpackMusic")));
        stack.Children.Add(sounds);
        stack.Children.Add(PageParts.Text("Speed of a fight", 17, Sketch.Letters, bottom: 4, bold: true));
        var speeds = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var speed in new[] { PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant })
        {
            var pick = new StartScreen.PickButton(speed.ToString(), 110, null) { On = speed == _speed };
            AutomationProperties.SetAutomationId(pick, $"BackpackSpeed_{speed}");
            var captured = speed;
            pick.Tapped += () => { _speed = captured; SpeedChosen?.Invoke(captured); Show(Tab.Settings); };
            speeds.Children.Add(pick);
        }
        stack.Children.Add(speeds);
        return stack;
    }

    private UIElement SaveTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Words("The game saves after every step of the run. Save here to keep this exact moment; save and quit to come back from the modes page.", 16, PageParts.Quiet, 12));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        row.Children.Add(PageParts.Button("Save", "BackpackSave", () => _saveNote.Text = Save?.Invoke() == true ? "Saved." : "The run could not be saved."));
        row.Children.Add(PageParts.Button("Save and quit", "BackpackSaveQuit", SaveAndQuit, primary: true).With(b => b.Margin = new Thickness(14, 0, 0, 0)));
        stack.Children.Add(row);
        stack.Children.Add(_saveNote);
        return stack;
    }

    /// <summary>Saves, then leaves the run; if the save fails the run stays open and says so.</summary>
    internal void SaveAndQuit()
    {
        if (Save?.Invoke() == true) QuitWanted?.Invoke();
        else _saveNote.Text = "The run could not be saved, so it was not closed.";
    }
}
