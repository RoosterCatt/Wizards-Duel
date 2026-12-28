using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The boss fights popup (0.8.4.1, item 1; the Gl2D twin of the WPF <c>BossList</c>): a card over a dimmed page that lists the boss fights there are
/// (<see cref="BossFights.List"/>, one now) with a short word on each and the medallions of its bosses. The duel screen opens it from its Boss fights board and the choice
/// leads to the <see cref="BossPage"/>; the lobby opens it from its Boss fights tab, with Standard or Challenge inside, and the choice makes the lobby that fight. A page adds
/// it over itself (a toolkit has no popup, as with <see cref="Sketch.Ask"/>) and takes it off on <see cref="Closed"/> or <see cref="Chosen"/>. The dim sheet takes every click, so
/// the page below is dead while it is up; Esc still goes to the main screen (the page's rule) and the Close board shuts it.
/// </summary>
internal sealed class BossList : Border
{
    private readonly ContentPack? _pack;
    private readonly bool _inLobby;
    private BossMode _mode;
    private readonly List<(BossMode Mode, PickButton Pick)> _modePicks = new();
    private readonly List<(BossFightEntry Fight, ActionButton Choose)> _entries = new();

    /// <summary>A fight was chosen, with the mode picked inside (Standard when the list has no mode to pick).</summary>
    public event Action<BossFightEntry, BossMode>? Chosen;
    public event Action? Closed;

    /// <param name="pack">The cards; Standard and Challenge are for the bosses the card file has (null = all of them).</param>
    /// <param name="inLobby">Show Standard and Challenge in the list (the lobby picks the mode here; the duel screen picks it on the boss page).</param>
    /// <param name="mode">The mode to start on.</param>
    public BossList(ContentPack? pack, bool inLobby, BossMode mode = BossMode.Standard)
    {
        _pack = pack;
        _inLobby = inLobby;
        _mode = Enum.IsDefined(mode) ? mode : BossMode.Standard;
        Background = GlTheme.Brush("#c80b1d1e");               // dims the page under it, and stops its clicks

        if (NewLook.On)
        {
            Background = null;          // the sheet darkens the page itself; clicks still stop here
            Close = null!;              // the page brings it
            Refresh();
            return;
        }
        var inside = new StackPanel();
        inside.Children.Add(PageParts.Text("Boss fights", 26, Palette.Paper, bottom: 8, bold: true));
        _why.Visibility = Visibility.Collapsed;
        inside.Children.Add(_why);
        foreach (var fight in BossFights.List) inside.Children.Add(Entry(fight, inLobby));
        Close = PageParts.Button("Close", () => Closed?.Invoke());
        Close.HorizontalAlignment = HorizontalAlignment.Right;
        Close.Margin = new Thickness(0, 8, 0, 0);
        inside.Children.Add(Close);

        var card = new StickerBorder
        {
            Width = 700, Padding = new Thickness(18, 14, 18, 14), CornerRadius = new CornerRadius(12),
            Background = RulesPage.BackpackTab.Inside, BorderBrush = GlTheme.Brush(Sketch.Rim), BorderThickness = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = inside,
        };
        var fit = ScaleBox.DownOnly();           // a short window shrinks the card
        fit.Child = card;
        fit.HorizontalAlignment = HorizontalAlignment.Center;
        fit.VerticalAlignment = VerticalAlignment.Center;
        fit.Margin = new Thickness(20);
        Child = fit;
        Refresh();
    }

    /// <summary>The Close board.</summary>
    public ActionButton Close { get; private set; }

    /// <summary>The mode picked inside (Standard when the list has none).</summary>
    internal BossMode Mode => _mode;

    /// <summary>Standard and Challenge, for a test (empty when the list has none).</summary>
    internal IReadOnlyList<(BossMode Mode, Element Pick)> ModePicks => Made is null ? _modePicks.Select(m => (m.Mode, (Element)m.Pick)).ToArray()
        : new[] { BossMode.Standard, BossMode.Challenge }.Where(m => Made.Buttons.ContainsKey($"BossList{m}")).Select(m => (m, (Element)Made.Buttons[$"BossList{m}"])).ToArray();

    /// <summary>The Choose board of each fight, for a test.</summary>
    internal IReadOnlyList<(BossFightEntry Fight, ActionButton Choose)> Entries => Made is null ? _entries : BossFights.List.Select(f => (f, Made.Buttons[$"BossListChoose{f.Id}"])).ToArray();

    private Element Entry(BossFightEntry fight, bool inLobby)
    {
        var box = new StickerBorder
        {
            Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 4, 0, 4), CornerRadius = new CornerRadius(8),
            Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
        var sp = new StackPanel();
        sp.Children.Add(PageParts.Text(fight.Title, 21, Sketch.Heading, bottom: 3, bold: true));
        sp.Children.Add(PageParts.Text(fight.About, 15, Palette.Paper, bottom: 8));

        // The bosses in their two teams, as medallions of their schools.
        var teams = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        for (int team = 0; team * DuelState.SplitSize < fight.Bosses.Count; team++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, team == 0 ? 22 : 0, 0) };
            foreach (string school in fight.Bosses.Skip(team * DuelState.SplitSize).Take(DuelState.SplitSize))
            {
                var medal = SceneBackdrop.Medallion(school, 40);
                medal.Margin = new Thickness(0, 0, 6, 0);
                medal.ToolTip = $"{Palette.SchoolName(school)} boss";
                row.Children.Add(medal);
            }
            teams.Children.Add(row);
        }
        sp.Children.Add(teams);

        var line = new StackPanel { Orientation = Orientation.Horizontal };
        if (inLobby)
        {
            foreach (var (mode, text, tip) in new[]
                     {
                         (BossMode.Standard, "Standard", "The bosses with ordinary numbers."),
                         (BossMode.Challenge, "Challenge", "The bosses with much more health, bigger hits and strong resists."),
                     })
            {
                var pick = new PickButton(text, 110, tip);
                var captured = mode;
                pick.Tapped += () => { if (Ready(captured)) { _mode = captured; Refresh(); } };
                _modePicks.Add((mode, pick));
                line.Children.Add(pick);
            }
        }
        var choose = PageParts.Button(inLobby ? "Fight this together" : "Choose", () => Chosen?.Invoke(fight, _mode), primary: true);
        choose.Margin = new Thickness(inLobby ? 14 : 0, 0, 0, 0);
        _entries.Add((fight, choose));
        line.Children.Add(choose);
        sp.Children.Add(line);
        box.Child = sp;
        return box;
    }

    private bool Ready(BossMode mode) => _pack is null || BossFights.IsReady(_pack, mode);

    private string? _blocked;
    private readonly TextBlock _why = PageParts.Text("", 16, PageParts.Bad, 4);

    /// <summary>The reason no fight can be chosen now (0.8.4.2: more than four people in the lobby), shown in the list; null lets them be chosen.</summary>
    internal void Block(string? why)
    {
        _blocked = why;
        PageParts.Say(_why, why ?? "");
        _why.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
        Refresh();
    }

    /// <summary>The reason shown now, or null.</summary>
    internal string? Blocked => _blocked;

    /// <summary>[new look] The boards of the list as it lies now.</summary>
    internal PaperView? Made { get; private set; }

    private void Refresh()
    {
        if (NewLook.On)
        {
            Child = PaperView.Of(p => TournamentPages.BossList(p, new TournamentPages.BossListView(_inLobby, _mode, Ready, _blocked, mode => { if (Ready(mode)) { _mode = mode; Refresh(); } },
                fight => Chosen?.Invoke(fight, _mode), () => Closed?.Invoke())), out var made);
            Made = made;
            Close = made.Buttons["BossListClose"];
            OwnerHost?.InvalidateLayout();
            return;
        }
        foreach (var (mode, pick) in _modePicks)
        {
            pick.On = mode == _mode;
            bool ready = Ready(mode);
            pick.Opacity = ready ? 1 : 0.45;
            pick.ToolTip = ready ? (mode == BossMode.Standard ? "The bosses with ordinary numbers." : "The bosses with much more health, bigger hits and strong resists.")
                : "The card file does not have these bosses.";
        }
        // On the duel screen the boss page sets the mode, and says there when the card file lacks the bosses; only the lobby picks it here.
        foreach (var (_, choose) in _entries)
        {
            bool ready = !_inLobby || Ready(_mode);
            bool open = ready && _blocked is null;
            choose.IsEnabled = open;
            choose.Opacity = open ? 1 : 0.5;
            choose.ToolTip = _blocked ?? (ready ? (_inLobby ? "Make this lobby that boss fight: everybody stands together against the bosses."
                : "Set the fight up: Standard or Challenge, your school and deck, and your helpers.") : "The card file does not have these bosses.");
        }
        OwnerHost?.InvalidateLayout();
    }
}
