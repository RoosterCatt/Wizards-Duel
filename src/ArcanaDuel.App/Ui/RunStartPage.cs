using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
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
    private string _school;
    private int _floor;
    private readonly IReadOnlyList<int> _floors;
    private readonly List<(string School, StartScreen.SchoolTile Tile)> _schoolTiles = new();
    private readonly List<(int Floor, StartScreen.PickButton Pick)> _floorPicks = new();
    private readonly TextBlock _floorWords = RunParts.Words("", 16, Palette.Paper, 4);

    public event Action<string, int>? Started;
    public event Action? Closed;

    /// <param name="floorsCleared">The floors this player has cleared in earlier runs.</param>
    /// <param name="lastSchool">The school picked first, when it is one of the seven.</param>
    public RunStartPage(int floorsCleared, string? lastSchool)
    {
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
        body.Children.Add(schoolRow);

        body.Children.Add(PageParts.Text("Start on floor", 19, Sketch.Letters, bottom: 4, bold: true));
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

        var go = PageParts.Button("Start the run", "RunStart", () => Started?.Invoke(_school, _floor), primary: true);
        go.FontSize = 22;
        go.Padding = new Thickness(34, 8, 34, 10);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(go);

        RunParts.Rows(this, RunParts.Head("Roguelike", () => Closed?.Invoke()), PageParts.Scroll(body, VerticalAlignment.Top));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
        Refresh();
    }

    internal string School => _school;
    internal int Floor => _floor;
    /// <summary>The floors that are offered.</summary>
    internal IReadOnlyList<int> Floors => _floorPicks.Select(f => f.Floor).ToArray();

    internal void ChooseSchool(string school) { if (Palette.IsMainSchool(school)) { _school = school; Refresh(); } }

    /// <summary>Picks a floor; one that is not offered does nothing.</summary>
    internal void ChooseFloor(int floor) { if (_floors.Contains(floor)) { _floor = floor; Refresh(); } }

    private void Refresh()
    {
        foreach (var (school, tile) in _schoolTiles) tile.On = school == _school;
        foreach (var (floor, pick) in _floorPicks) pick.On = floor == _floor;
        var arc = Arcs.For(_floor);
        _floorWords.Text = $"Floor {_floor}: your wizard starts at level {arc.StartLevel} with full health; the boss waits near level {arc.BossMinLevel}.";
    }
}
