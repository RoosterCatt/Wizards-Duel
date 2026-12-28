using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The start of a new roguelike run: the player's school and the floor to begin on. Only the floors <see cref="RunStore.StartableFloors"/> allows are offered (a new player
/// begins on floor 1; after clearing floors, on the one after the highest cleared). The page asks, <see cref="Started"/> carries the two answers to the router, and
/// <see cref="Runs.New"/> builds the run. The Gl2D twin of the WPF <c>RunStartPage</c>; there are no automation ids (the tests ask for <see cref="SchoolTiles"/>, <see cref="FloorPicks"/>, <see cref="StartButton"/>).
/// </summary>
internal sealed class RunStartPage : ScreenPage
{
    /// <summary>[V11] What <see cref="Started"/> carries as the school when the player picked Random: not a school. The router turns it into one with <see cref="Runs.RandomSchool"/>
    /// from the run's seed before <see cref="Runs.New"/> (which refuses anything but the seven).</summary>
    internal const string RandomChoice = "random";

    private string _school;
    private int _floor;
    private readonly IReadOnlyList<int> _floors;
    private readonly SchoolTile randomTile;
    private readonly List<(string School, SchoolTile Tile)> _schoolTiles = new();
    private readonly List<(int Floor, PickButton Pick)> _floorPicks = new();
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
            var tile = new SchoolTile(school) { Width = 96 };
            var captured = school;
            tile.Tapped += () => { _school = captured; Refresh(); };
            _schoolTiles.Add((school, tile));
            schoolRow.Children.Add(tile);
        }
        // [V11] Beside the seven schools: Random. The run's school is then picked from the run seed by the router (Runs.RandomSchool), never here.
        randomTile = new SchoolTile(null) { Width = 96, ToolTip = "A school picked at random from the run's seed when the run starts." };
        randomTile.Tapped += () => { _school = RandomChoice; Refresh(); };
        schoolRow.Children.Add(randomTile);
        body.Children.Add(schoolRow);

        body.Children.Add(PageParts.Text(RunBankText.FloorTitle, 19, Sketch.Letters, bottom: 4, bold: true));
        var floorRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        foreach (int floor in _floors)
        {
            var arc = Arcs.For(floor);
            var pick = new PickButton($"Floor {floor}", 130, $"Level {arc.StartLevel} to {arc.EndLevel}.");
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

        StartButton = PageParts.Button("Start the run", () => Started?.Invoke(_school, _floor), primary: true);
        StartButton.FontSize = 22;
        StartButton.Padding = new Thickness(34, 8, 34, 10);
        StartButton.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(StartButton);

        Background = LookPage.Of(PageGrounds.Road);
        if (!NewLook.On) RunParts.Rows(Body, RunParts.Head("Roguelike", () => Closed?.Invoke()), PageParts.Scroll(NewLook.On ? OnPaper(body) : body, VerticalAlignment.Top));
        Refresh();
    }

    protected override void Leave() => Closed?.Invoke();

    /// <summary>What the player takes into the run; the router reads it when <see cref="Started"/> fires.</summary>
    internal RunUpgrades Upgrades => _upgrades.Upgrades;
    /// <summary>Why the last thing asked for was refused, or "".</summary>
    internal string UpgradeNote => _upgrades.Note;
    /// <summary>The boards of the two upgrades, the three of the gold, and the line with the player's points.</summary>
    internal UpgradePanel UpgradesPanel => _upgrades;

    /// <summary>Takes this along, or says why not and changes nothing.</summary>
    internal void Want(RunUpgrades upgrades)
    {
        _upgrades.Want(upgrades);
        if (NewLook.On) Paint();
    }

    private PaperView? _laid;

    /// <summary>[new look] The page as it was drawn (<see cref="RunGifts.Begin"/>).</summary>
    private void Paint()
    {
        var start = new RunGifts.Start(_school, _floor, _floors, _points, _stashGold, Upgrades, UpgradeNote)
        {
            ChooseSchool = ChooseSchool, ChooseFloor = ChooseFloor, Want = Want, Go = () => Started?.Invoke(_school, _floor), Back = () => Closed?.Invoke(),
        };
        _laid = PaperView.Fill(this, Body, PageGrounds.Road, p => RunGifts.Begin(p, start));
        _upgrades.OnPage = id => _laid.Buttons[id];
        StartButton = _laid.Buttons["RunStart"];
    }

    /// <summary>The "Start the run" board.</summary>
    internal ActionButton StartButton { get; private set; }
    /// <summary>The school picked, or <see cref="RandomChoice"/>.</summary>
    internal string School => _school;
    internal int Floor => _floor;
    /// <summary>[V11] The "Random" mark beside the seven schools (not in <see cref="SchoolTiles"/>).</summary>
    internal Element RandomTile => _laid?.Spots["RunSchool_random"] ?? randomTile;
    /// <summary>Which mark is lit: a school, or <see cref="RandomChoice"/>.</summary>
    internal IEnumerable<string> Lit => _laid is not null ? new[] { _school } : _schoolTiles.Where(t => t.Tile.On).Select(t => t.School).Concat(randomTile.On ? new[] { RandomChoice } : Array.Empty<string>());
    /// <summary>The floors that are offered.</summary>
    internal IReadOnlyList<int> Floors => _floorPicks.Select(f => f.Floor).ToArray();
    /// <summary>The school marks, in the order of the schools.</summary>
    internal IReadOnlyList<(string School, Element Tile)> SchoolTiles => _schoolTiles.Select(t => (t.School, _laid?.Spots[$"RunSchool_{t.School}"] ?? t.Tile)).ToArray();
    /// <summary>The floor boards, in order.</summary>
    internal IReadOnlyList<(int Floor, Element Pick)> FloorPicks => _floorPicks.Select(f => (f.Floor, _laid?.Spots[$"RunFloor_{f.Floor}"] ?? f.Pick)).ToArray();
    /// <summary>What it says about the floor picked.</summary>
    internal string FloorWords => _floorWords.Text;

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
            Child = body, Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), Padding = new Thickness(34, 22, 34, 24), Margin = new Thickness(20, 6, 20, 20),
            HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new CornerRadius(12),
        };
    }

    private void Refresh()
    {
        foreach (var (school, tile) in _schoolTiles) tile.On = school == _school;
        randomTile.On = _school == RandomChoice;        // exactly one of the seven and Random is lit
        foreach (var (floor, pick) in _floorPicks) pick.On = floor == _floor;
        var arc = Arcs.For(_floor);
        PageParts.Say(_floorWords, $"Floor {_floor}: your wizard starts at level {arc.StartLevel} with full health; the boss waits near level {arc.BossMinLevel}.");
        _upgrades.Set(_points, _stashGold, _floor, Upgrades);
        _upgrades.Note = "";
        if (NewLook.On) Paint();
    }
}
