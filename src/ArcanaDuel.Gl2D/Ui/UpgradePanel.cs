using System;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>[items 10 and 11, task 7.8] What the points buy for the next run and the gold taken out of the stash: the same panel at the start of a solo run and in the lobby of a run with others.
/// Play says what is allowed (<see cref="RunBank.WhyNot"/>); the panel pays nothing.</summary>
internal sealed class UpgradePanel : Border
{
    private int _points, _stashGold, _floor = 1;
    internal TextBlock PointsWords { get; } = RunParts.Words("", 16, Palette.Paper, 6);
    private readonly bool _narrow;
    private readonly PickButton _gear = new(RunBankText.GearName, 170, null), _cards = new(RunBankText.CardsName, 170, null);
    private readonly ActionButton _less, _more, _most;
    /// <summary>[new look] The boards of the page that shows this choice instead of the panel, by their ids.</summary>
    internal Func<string, Element>? OnPage { get; set; }
    internal Element GearPick => OnPage?.Invoke("RunUpgradeGear") ?? _gear;
    internal Element CardsPick => OnPage?.Invoke("RunUpgradeCards") ?? _cards;
    private readonly TextBlock _gearWords = Side(), _goldWords = Side(), _taken = PageParts.Text("", 18, Palette.Gold, 0, bold: true), _note = RunParts.Words("", 16, Palette.Gold, 0);
    internal Element GoldLess => OnPage?.Invoke("RunGoldLess") ?? _less;
    internal Element GoldMore => OnPage?.Invoke("RunGoldMore") ?? _more;
    internal Element GoldMost => OnPage?.Invoke("RunGoldMost") ?? _most;

    /// <param name="narrow">The column of a lobby: shorter words, the line of the stash under its boards and less space.</param>
    public UpgradePanel(bool narrow = false)
    {
        _narrow = narrow;
        var column = new StackPanel();
        Child = column;
        double gap = narrow ? 3 : 6;
        var title = PageParts.Text(RunBankText.UpgradesTitle, narrow ? 18 : 19, Sketch.Letters, bottom: 2, bold: true);
        if (narrow)          // the title and the points on one line
        {
            (PointsWords.Margin, PointsWords.VerticalAlignment, PointsWords.ToolTip) = (new Thickness(14, 0, 0, 0), VerticalAlignment.Center, RunBankText.HowEarned);
            column.Children.Add(Row(gap, title, PointsWords));
        }
        else
        {
            column.Children.Add(title);
            column.Children.Add(PointsWords);
        }
        _gear.Tapped += () => Want(Upgrades with { Gear = !Upgrades.Gear });
        _cards.Tapped += () => Want(Upgrades with { Cards = !Upgrades.Cards });
        if (narrow) (_gear.MinWidth, _cards.MinWidth, _gear.Padding, _cards.Padding) = (140, 140, new Thickness(8, 4, 8, 5), new Thickness(8, 4, 8, 5));
        var cardsWords = Side(RunBankText.CardsDo);
        if (narrow) (_gearWords.FontSize, cardsWords.FontSize) = (15 * PageParts.TextScale, 15 * PageParts.TextScale);
        column.Children.Add(Row(gap, _gear, _gearWords));
        column.Children.Add(Row(gap, _cards, cardsWords));
        ActionButton Gold(string text, Func<int> to)
        {
            var b = PageParts.Button(text, () => Want(Upgrades with { Gold = Math.Clamp(to(), 0, RunBank.MaxGold(_stashGold, _floor)) }));
            b.FontSize = 16;
            b.Padding = new Thickness(12, 3, 12, 4);
            b.Margin = new Thickness(0, 0, 8, 0);
            return b;
        }
        _less = Gold("- 25", () => Upgrades.Gold - 25);
        _more = Gold("+ 25", () => Upgrades.Gold + 25);
        _most = Gold("Most", () => int.MaxValue);
        (_taken.VerticalAlignment, _taken.Margin, _taken.MinWidth) = (VerticalAlignment.Center, new Thickness(0, 0, 10, 0), 120);
        var gold = Row(0, _taken, _less, _more, _most);
        gold.Margin = new Thickness(0, narrow ? 0 : 2, 0, narrow ? 2 : 4);
        gold.LastChildFill = !narrow;
        if (!narrow) gold.Children.Add(_goldWords);
        column.Children.Add(gold);
        if (narrow) column.Children.Add(_goldWords);
        column.Children.Add(_note);
        if (!narrow) _note.Margin = new Thickness(0, 0, 0, 10);
        Note = "";
        Redraw();
    }

    private static TextBlock Side(string text = "")
    {
        var words = RunParts.Words(text, 16, Palette.Paper, 0);
        words.VerticalAlignment = VerticalAlignment.Center;
        return words;
    }

    // The last part takes the space that is left, so its words break instead of running out of the board.
    private static DockPanel Row(double bottom, params Element[] parts)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, bottom) };
        foreach (var part in parts) row.Children.Add(part);
        return row;
    }

    /// <summary>What the player takes into the run.</summary>
    internal RunUpgrades Upgrades { get; private set; } = new();
    /// <summary>Why the last thing asked for was refused, or "".</summary>
    internal string Note
    {
        get => _note.Text;
        set { PageParts.Say(_note, value); _note.Visibility = _narrow && value.Length == 0 ? Visibility.Collapsed : Visibility.Visible; }
    }

    /// <summary>The player picked something else.</summary>
    public event Action? Picked;

    /// <summary>Takes this along, or says why not and changes nothing.</summary>
    internal void Want(RunUpgrades upgrades)
    {
        string? why = RunBank.WhyNot(_points, _stashGold, upgrades, _floor);
        if (why is null) Upgrades = upgrades;
        Note = why ?? "";
        Redraw();
        if (why is null) Picked?.Invoke();
    }

    /// <summary>What the player has, the floor of the run and what they take. What they can not pay any more goes, and a lower floor allows less gold.</summary>
    internal void Set(int points, int stashGold, int floor, RunUpgrades take)
    {
        (_points, _stashGold, _floor) = (points, stashGold, floor);
        if (take.Points > points) take = take with { Gear = false, Cards = false };
        Upgrades = take with { Gold = Math.Min(take.Gold, RunBank.MaxGold(stashGold, floor)) };
        Redraw();
    }

    private void Redraw()
    {
        PageParts.Say(PointsWords, _narrow ? RunBankText.YouHave(_points) : $"{RunBankText.YouHave(_points)} {RunBankText.HowEarned}");
        (_gear.On, _cards.On) = (Upgrades.Gear, Upgrades.Cards);
        PageParts.Say(_gearWords, RunBankText.GearDoes(_floor));
        PageParts.Say(_goldWords, RunBankText.GoldLine(_stashGold, _floor));
        PageParts.Say(_taken, $"Take {Upgrades.Gold} gold");
        _less.IsEnabled = Upgrades.Gold > 0;
        _more.IsEnabled = _most.IsEnabled = Upgrades.Gold < RunBank.MaxGold(_stashGold, _floor);
    }
}
