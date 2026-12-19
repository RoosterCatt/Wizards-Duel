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
    private readonly StartScreen.PickButton _gearPick = new(RunBankText.GearName, 170, null), _cardsPick = new(RunBankText.CardsName, 170, null);
    private readonly TextBlock _gearWords = UpgradeWords(), _goldWords = UpgradeWords(), _goldTaken = PageParts.Text("", 18, Palette.Gold, 0, bold: true), _upgradeNote = RunParts.Words("", 16, Palette.Gold, 10);
    private readonly ActionButton _goldLess, _goldMore, _goldMost;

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

        // Items 10 and 11: what the points buy for this run, and the gold taken out of the stash. Play says what is allowed (RunBank.WhyNot); nothing is paid before the run is saved.
        body.Children.Add(PageParts.Text(RunBankText.UpgradesTitle, 19, Sketch.Letters, bottom: 2, bold: true));
        body.Children.Add(RunParts.Words($"{RunBankText.YouHave(points)} {RunBankText.HowEarned}", 16, Palette.Paper, 6).With(t => AutomationProperties.SetAutomationId(t, "RunPoints")));
        AutomationProperties.SetAutomationId(_gearPick, "RunUpgradeGear");
        AutomationProperties.SetAutomationId(_cardsPick, "RunUpgradeCards");
        _gearPick.Tapped += () => Want(Upgrades with { Gear = !Upgrades.Gear });
        _cardsPick.Tapped += () => Want(Upgrades with { Cards = !Upgrades.Cards });
        body.Children.Add(UpgradeRow(_gearPick, _gearWords));
        body.Children.Add(UpgradeRow(_cardsPick, UpgradeWords().With(t => t.Text = RunBankText.CardsDo)));
        ActionButton Gold(string text, string id, Func<int> to)
        {
            var b = PageParts.Button(text, id, () => Want(Upgrades with { Gold = Math.Clamp(to(), 0, RunBank.MaxGold(_stashGold, _floor)) }));
            b.FontSize = 16;
            b.Padding = new Thickness(12, 3, 12, 4);
            b.Margin = new Thickness(0, 0, 8, 0);
            return b;
        }
        _goldLess = Gold("- 25", "RunGoldLess", () => Upgrades.Gold - 25);
        _goldMore = Gold("+ 25", "RunGoldMore", () => Upgrades.Gold + 25);
        _goldMost = Gold("Most", "RunGoldMost", () => int.MaxValue);
        AutomationProperties.SetAutomationId(_goldTaken, "RunGoldTaken");
        (_goldTaken.VerticalAlignment, _goldTaken.Margin, _goldTaken.MinWidth) = (VerticalAlignment.Center, new Thickness(0, 0, 10, 0), 120);
        var goldRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) };
        foreach (var part in new UIElement[] { _goldTaken, _goldLess, _goldMore, _goldMost, _goldWords }) goldRow.Children.Add(part);
        body.Children.Add(goldRow);
        body.Children.Add(_upgradeNote);

        var go = PageParts.Button("Start the run", "RunStart", () => Started?.Invoke(_school, _floor), primary: true);
        go.FontSize = 22;
        go.Padding = new Thickness(34, 8, 34, 10);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(go);

        RunParts.Rows(this, RunParts.Head("Roguelike", () => Closed?.Invoke()), PageParts.Scroll(body, VerticalAlignment.Top));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
        Refresh();
    }

    private static TextBlock UpgradeWords() => RunParts.Words("", 16, Palette.Paper, 0).With(t => t.VerticalAlignment = VerticalAlignment.Center);

    private static StackPanel UpgradeRow(StartScreen.PickButton pick, TextBlock words)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        row.Children.Add(pick);
        row.Children.Add(words);
        return row;
    }

    /// <summary>What the player takes into the run; the window reads it when <see cref="Started"/> fires.</summary>
    internal RunUpgrades Upgrades { get; private set; } = new();
    /// <summary>Why the last thing asked for was refused, or "".</summary>
    internal string UpgradeNote => _upgradeNote.Text;

    /// <summary>Takes this along, or says why not and changes nothing.</summary>
    internal void Want(RunUpgrades upgrades)
    {
        string? why = RunBank.WhyNot(_points, _stashGold, upgrades, _floor);
        if (why is null) Upgrades = upgrades;
        Refresh();
        _upgradeNote.Text = why ?? "";
    }

    /// <summary>The school picked, or <see cref="RandomChoice"/>.</summary>
    internal string School => _school;
    internal int Floor => _floor;
    /// <summary>The floors that are offered.</summary>
    internal IReadOnlyList<int> Floors => _floorPicks.Select(f => f.Floor).ToArray();
    /// <summary>[V11] The "Random" mark beside the seven schools.</summary>
    internal StartScreen.SchoolTile RandomTile => _randomTile;
    /// <summary>The seven school marks, in the order of the schools (Random is <see cref="RandomTile"/>).</summary>
    internal IReadOnlyList<(string School, StartScreen.SchoolTile Tile)> SchoolTiles => _schoolTiles;

    /// <summary>Picks a school, or <see cref="RandomChoice"/>; anything else does nothing.</summary>
    internal void ChooseSchool(string school) { if (school == RandomChoice || Palette.IsMainSchool(school)) { _school = school; Refresh(); } }

    /// <summary>Picks a floor; one that is not offered does nothing.</summary>
    internal void ChooseFloor(int floor) { if (_floors.Contains(floor)) { _floor = floor; Refresh(); } }

    private void Refresh()
    {
        foreach (var (school, tile) in _schoolTiles) tile.On = school == _school;
        _randomTile.On = _school == RandomChoice;       // exactly one of the seven and Random is lit
        foreach (var (floor, pick) in _floorPicks) pick.On = floor == _floor;
        var arc = Arcs.For(_floor);
        _floorWords.Text = $"Floor {_floor}: your wizard starts at level {arc.StartLevel} with full health; the boss waits near level {arc.BossMinLevel}.";
        int most = RunBank.MaxGold(_stashGold, _floor);
        if (Upgrades.Gold > most) Upgrades = Upgrades with { Gold = most };       // a lower floor allows less
        (_gearPick.On, _cardsPick.On) = (Upgrades.Gear, Upgrades.Cards);
        _gearWords.Text = RunBankText.GearDoes(_floor);
        _goldWords.Text = RunBankText.GoldLine(_stashGold, _floor);
        _goldTaken.Text = $"Take {Upgrades.Gold} gold";
        _goldLess.IsEnabled = Upgrades.Gold > 0;
        _goldMore.IsEnabled = _goldMost.IsEnabled = Upgrades.Gold < most;
        _upgradeNote.Text = "";
    }
}
