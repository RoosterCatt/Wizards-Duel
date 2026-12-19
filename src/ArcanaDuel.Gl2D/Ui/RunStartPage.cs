using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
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
    private readonly TextBlock _gearWords = UpgradeWords(), _goldWords = UpgradeWords(), _goldTaken = PageParts.Text("", 18, Palette.Gold, 0, bold: true), _upgradeNote = RunParts.Words("", 16, Palette.Gold, 10);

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

        body.Children.Add(PageParts.Text("Start on floor", 19, Sketch.Letters, bottom: 4, bold: true));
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
        body.Children.Add(PageParts.Text(RunBankText.UpgradesTitle, 19, Sketch.Letters, bottom: 2, bold: true));
        PointsWords = RunParts.Words($"{RunBankText.YouHave(points)} {RunBankText.HowEarned}", 16, Palette.Paper, 6);
        body.Children.Add(PointsWords);
        GearPick.Tapped += () => Want(Upgrades with { Gear = !Upgrades.Gear });
        CardsPick.Tapped += () => Want(Upgrades with { Cards = !Upgrades.Cards });
        var cardsWords = UpgradeWords();
        cardsWords.Text = RunBankText.CardsDo;
        body.Children.Add(UpgradeRow(GearPick, _gearWords));
        body.Children.Add(UpgradeRow(CardsPick, cardsWords));
        ActionButton Gold(string text, Func<int> to)
        {
            var b = PageParts.Button(text, () => Want(Upgrades with { Gold = Math.Clamp(to(), 0, RunBank.MaxGold(_stashGold, _floor)) }));
            b.FontSize = 16;
            b.Padding = new Thickness(12, 3, 12, 4);
            b.Margin = new Thickness(0, 0, 8, 0);
            return b;
        }
        GoldLess = Gold("- 25", () => Upgrades.Gold - 25);
        GoldMore = Gold("+ 25", () => Upgrades.Gold + 25);
        GoldMost = Gold("Most", () => int.MaxValue);
        (_goldTaken.VerticalAlignment, _goldTaken.Margin, _goldTaken.MinWidth) = (VerticalAlignment.Center, new Thickness(0, 0, 10, 0), 120);
        var goldRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) };
        foreach (var part in new Element[] { _goldTaken, GoldLess, GoldMore, GoldMost, _goldWords }) goldRow.Children.Add(part);
        body.Children.Add(goldRow);
        body.Children.Add(_upgradeNote);

        StartButton = PageParts.Button("Start the run", () => Started?.Invoke(_school, _floor), primary: true);
        StartButton.FontSize = 22;
        StartButton.Padding = new Thickness(34, 8, 34, 10);
        StartButton.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(StartButton);

        RunParts.Rows(Body, RunParts.Head("Roguelike", () => Closed?.Invoke()), PageParts.Scroll(body, VerticalAlignment.Top));
        Refresh();
    }

    protected override void Leave() => Closed?.Invoke();

    private static TextBlock UpgradeWords()
    {
        var words = RunParts.Words("", 16, Palette.Paper, 0);
        words.VerticalAlignment = VerticalAlignment.Center;
        return words;
    }

    private static StackPanel UpgradeRow(PickButton pick, TextBlock words)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        row.Children.Add(pick);
        row.Children.Add(words);
        return row;
    }

    /// <summary>What the player takes into the run; the router reads it when <see cref="Started"/> fires.</summary>
    internal RunUpgrades Upgrades { get; private set; } = new();
    /// <summary>Why the last thing asked for was refused, or "".</summary>
    internal string UpgradeNote => _upgradeNote.Text;
    /// <summary>The boards of the two upgrades, the three of the gold, and the line with the player's points.</summary>
    internal PickButton GearPick { get; } = new(RunBankText.GearName, 170, null);
    internal PickButton CardsPick { get; } = new(RunBankText.CardsName, 170, null);
    internal ActionButton GoldLess { get; }
    internal ActionButton GoldMore { get; }
    internal ActionButton GoldMost { get; }
    internal TextBlock PointsWords { get; }

    /// <summary>Takes this along, or says why not and changes nothing.</summary>
    internal void Want(RunUpgrades upgrades)
    {
        string? why = RunBank.WhyNot(_points, _stashGold, upgrades, _floor);
        if (why is null) Upgrades = upgrades;
        Refresh();
        PageParts.Say(_upgradeNote, why ?? "");
    }

    /// <summary>The "Start the run" board.</summary>
    internal ActionButton StartButton { get; }
    /// <summary>The school picked, or <see cref="RandomChoice"/>.</summary>
    internal string School => _school;
    internal int Floor => _floor;
    /// <summary>[V11] The "Random" mark beside the seven schools (not in <see cref="SchoolTiles"/>).</summary>
    internal SchoolTile RandomTile => randomTile;
    /// <summary>The floors that are offered.</summary>
    internal IReadOnlyList<int> Floors => _floorPicks.Select(f => f.Floor).ToArray();
    /// <summary>The school marks, in the order of the schools.</summary>
    internal IReadOnlyList<(string School, SchoolTile Tile)> SchoolTiles => _schoolTiles;
    /// <summary>The floor boards, in order.</summary>
    internal IReadOnlyList<(int Floor, PickButton Pick)> FloorPicks => _floorPicks;
    /// <summary>What it says about the floor picked.</summary>
    internal string FloorWords => _floorWords.Text;

    /// <summary>Picks a school, or <see cref="RandomChoice"/>; anything else does nothing.</summary>
    internal void ChooseSchool(string school) { if (school == RandomChoice || Palette.IsMainSchool(school)) { _school = school; Refresh(); } }

    /// <summary>Picks a floor; one that is not offered does nothing.</summary>
    internal void ChooseFloor(int floor) { if (_floors.Contains(floor)) { _floor = floor; Refresh(); } }

    private void Refresh()
    {
        foreach (var (school, tile) in _schoolTiles) tile.On = school == _school;
        randomTile.On = _school == RandomChoice;        // exactly one of the seven and Random is lit
        foreach (var (floor, pick) in _floorPicks) pick.On = floor == _floor;
        var arc = Arcs.For(_floor);
        PageParts.Say(_floorWords, $"Floor {_floor}: your wizard starts at level {arc.StartLevel} with full health; the boss waits near level {arc.BossMinLevel}.");
        int most = RunBank.MaxGold(_stashGold, _floor);
        if (Upgrades.Gold > most) Upgrades = Upgrades with { Gold = most };       // a lower floor allows less
        (GearPick.On, CardsPick.On) = (Upgrades.Gear, Upgrades.Cards);
        PageParts.Say(_gearWords, RunBankText.GearDoes(_floor));
        PageParts.Say(_goldWords, RunBankText.GoldLine(_stashGold, _floor));
        PageParts.Say(_goldTaken, $"Take {Upgrades.Gold} gold");
        GoldLess.IsEnabled = Upgrades.Gold > 0;
        GoldMore.IsEnabled = GoldMost.IsEnabled = Upgrades.Gold < most;
        PageParts.Say(_upgradeNote, "");
    }
}
