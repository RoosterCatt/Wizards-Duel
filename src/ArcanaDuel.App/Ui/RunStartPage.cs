using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The start of a new roguelike run: the player's school and the floor to begin on. Only the floors <see cref="RunStore.StartableFloors"/> allows are
/// offered (a new player begins on floor 1; after clearing floors, on the one after the highest cleared). The page asks, <see cref="Started"/> carries the two
/// answers to the window, and <see cref="Runs.New"/> builds the run.
/// </summary>
internal sealed class RunStartPage : Grid
{
    /// <summary>[V11] What <see cref="Started"/> carries as the school when the player picked Random: not a school. The window turns it into one with <see cref="Runs.RandomSchool"/>
    /// from the run's seed before <see cref="Runs.New"/> (which refuses anything but the seven).</summary>
    internal const string RandomChoice = "random";

    private string _school;
    private int _floor;
    private readonly IReadOnlyList<int> _floors;
    private readonly StartScreen.SchoolTile _randomTile;
    private readonly List<(string School, StartScreen.SchoolTile Tile)> _schoolTiles = new();
    private readonly List<(int Floor, StartScreen.PickButton Pick)> _floorPicks = new();
    private readonly TextBlock _floorWords = RunParts.Words("", 16, Palette.Paper, 4);
    private readonly int _points, _stashGold;
    private readonly UpgradePanel _upgrades = new();

    public event Action<string, int>? Started;
    public event Action? Closed;

    /// <param name="floorsCleared">The floors this player has cleared in earlier runs.</param>
    /// <param name="lastSchool">The school picked first, when it is one of the seven.</param>
    /// <param name="points">The points the player has for upgrades.</param>
    /// <param name="stashGold">The gold in the player's stash.</param>
    public RunStartPage(int floorsCleared, string? lastSchool, int points = 0, int stashGold = 0)
    {
        (_points, _stashGold) = (points, stashGold);
        _floors = RunStore.StartableFloors(floorsCleared);
        _school = Palette.IsMainSchool(lastSchool) ? lastSchool! : Palette.SchoolOrder[0];
        _floor = _floors[^1];                      // the newest floor offered, as the player will most often want it

        var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 1100, Margin = new Thickness(14, 0, 14, 16) };
        body.Children.Add(RunParts.Words("Climb five floors. Each floor is a map of branching paths, with a boss at the top. Your wizard keeps its level, cards and gold "
            + "from fight to fight, and a lost fight ends the run.", 17, Palette.Paper, 14));

        body.Children.Add(PageParts.Text("Your school", 19, Sketch.Letters, bottom: 4, bold: true));
        var schoolRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        foreach (string school in Palette.SchoolOrder)
        {
            var tile = new StartScreen.SchoolTile(school) { Width = 96 };
            AutomationProperties.SetAutomationId(tile, $"RunSchool_{school}");
            var captured = school;
            tile.Tapped += () => { _school = captured; Refresh(); };
            _schoolTiles.Add((school, tile));
            schoolRow.Children.Add(tile);
        }
        // [V11] Beside the seven schools: Random. The run's school is then picked from the run seed by the window (Runs.RandomSchool), never here.
        _randomTile = new StartScreen.SchoolTile(null) { Width = 96, ToolTip = "A school picked at random from the run's seed when the run starts." };
        AutomationProperties.SetAutomationId(_randomTile, $"RunSchool_{RandomChoice}");
        _randomTile.Tapped += () => { _school = RandomChoice; Refresh(); };
        schoolRow.Children.Add(_randomTile);
        body.Children.Add(schoolRow);

        body.Children.Add(PageParts.Text(RunBankText.FloorTitle, 19, Sketch.Letters, bottom: 4, bold: true));
        var floorRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        foreach (int floor in _floors)
        {
            var arc = Arcs.For(floor);
            var pick = new StartScreen.PickButton($"Floor {floor}", 130, $"Level {arc.StartLevel} to {arc.EndLevel}.");
            AutomationProperties.SetAutomationId(pick, $"RunFloor_{floor}");
            int captured = floor;
            pick.Tapped += () => { _floor = captured; Refresh(); };
            _floorPicks.Add((floor, pick));
            floorRow.Children.Add(pick);
        }
        body.Children.Add(floorRow);
        body.Children.Add(_floorWords);
        body.Children.Add(RunParts.Words(_floors.Count == 1
            ? "Clear a floor's boss to open the next floor as a place to start."
            : "You may start on any floor you have opened: the floor you failed on, or the one after your highest cleared floor.", 15, PageParts.Quiet, 14));

        // Items 10 and 11: what the points buy for this run, and the gold taken out of the stash. Play says what is allowed (RunBank.WhyNot); nothing is paid before the run is saved.
        body.Children.Add(_upgrades);

        var go = PageParts.Button("Start the run", "RunStart", () => Started?.Invoke(_school, _floor), primary: true);
        go.FontSize = 22;
        go.Padding = new Thickness(34, 8, 34, 10);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(go);

        if (!NewLook.On) RunParts.Rows(this, RunParts.Head("Roguelike", () => Closed?.Invoke()), PageParts.Scroll(NewLook.On ? OnPaper(body) : body, VerticalAlignment.Top), PageGrounds.Road);
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
        Refresh();
    }

    /// <summary>What the player takes into the run; the window reads it when <see cref="Started"/> fires.</summary>
    internal RunUpgrades Upgrades => _upgrades.Upgrades;
    /// <summary>Why the last thing asked for was refused, or "".</summary>
    internal string UpgradeNote => _upgrades.Note;

    /// <summary>Takes this along, or says why not and changes nothing.</summary>
    internal void Want(RunUpgrades upgrades)
    {
        _upgrades.Want(upgrades);
        if (NewLook.On) Paint();
    }

    /// <summary>[new look] The page as it was drawn (<see cref="RunGifts.Begin"/>).</summary>
    private void Paint()
    {
        var start = new RunGifts.Start(_school, _floor, _floors, _points, _stashGold, Upgrades, UpgradeNote)
        {
            ChooseSchool = ChooseSchool, ChooseFloor = ChooseFloor, Want = Want, Go = () => Started?.Invoke(_school, _floor), Back = () => Closed?.Invoke(),
        };
        PaperView.Fill(this, PageGrounds.Road, p => RunGifts.Begin(p, start));
    }

    /// <summary>The school picked, or <see cref="RandomChoice"/>.</summary>
    internal string School => _school;
    internal int Floor => _floor;
    /// <summary>The floors that are offered.</summary>
    internal IReadOnlyList<int> Floors => _floorPicks.Select(f => f.Floor).ToArray();
    /// <summary>[V11] The "Random" mark beside the seven schools.</summary>
    internal FrameworkElement RandomTile => NewLook.On ? PaperHost.Find(this, $"RunSchool_{RandomChoice}")! : _randomTile;
    /// <summary>The seven school marks, in the order of the schools (Random is <see cref="RandomTile"/>).</summary>
    internal IReadOnlyList<(string School, FrameworkElement Tile)> SchoolTiles => _schoolTiles.Select(t => (t.School, NewLook.On ? PaperHost.Find(this, $"RunSchool_{t.School}")! : (FrameworkElement)t.Tile)).ToArray();

    /// <summary>Picks a school, or <see cref="RandomChoice"/>; anything else does nothing.</summary>
    internal void ChooseSchool(string school) { if (school == RandomChoice || Palette.IsMainSchool(school)) { _school = school; Refresh(); } }

    /// <summary>Picks a floor; one that is not offered does nothing.</summary>
    internal void ChooseFloor(int floor) { if (_floors.Contains(floor)) { _floor = floor; Refresh(); } }

    /// <summary>New look: the whole page lies on one sheet.</summary>
    private static StickerBorder OnPaper(StackPanel body)
    {
        body.Margin = new Thickness(0);
        return new StickerBorder
        {
            Child = body, Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), Padding = new Thickness(34, 22, 34, 24), Margin = new Thickness(20, 6, 20, 20),
            HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new CornerRadius(12),
        };
    }

    private void Refresh()
    {
        foreach (var (school, tile) in _schoolTiles) tile.On = school == _school;
        _randomTile.On = _school == RandomChoice;       // exactly one of the seven and Random is lit
        foreach (var (floor, pick) in _floorPicks) pick.On = floor == _floor;
        var arc = Arcs.For(_floor);
        _floorWords.Text = $"Floor {_floor}: your wizard starts at level {arc.StartLevel} with full health; the boss waits near level {arc.BossMinLevel}.";
        _upgrades.Set(_points, _stashGold, _floor, Upgrades);
        _upgrades.Note = "";
        if (NewLook.On) Paint();
    }
}
