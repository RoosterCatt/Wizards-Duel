using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The boss fights page (0.8.3, boss-4v8.md): standard or challenge, the player's school and deck, and the eight bosses in their two teams of
/// four. The player fights with three computer helpers at level 150; Fight starts it. The helpers are set by clicking them in the ring, as the
/// computer wizards of the start screen are (0.8.4.1, item 11): school (or Random), deck.
/// </summary>
internal sealed class BossPage : Grid
{
    private readonly ContentPack _pack;
    private readonly DeckBook? _decks;
    private string _school;
    private BossMode _mode;
    private readonly List<(BossMode Mode, StartScreen.PickButton Pick)> _modePicks = new();
    private readonly List<(string School, StartScreen.SchoolTile Tile)> _schoolTiles = new();
    private readonly StartScreen.DeckButton _deck = new("Your deck", "BossDeck");
    private readonly TextBlock _modeWords = PageParts.Text("", 15);
    private readonly ActionButton _fight = new("Fight", primary: true) { FontSize = 22, MinWidth = 180 };

    // The three computer helpers, places (0, 1) to (0, 3): clicked in the ring, set in the panel beside it. Unset = random, as in a duel.
    private readonly Dictionary<Seat, ComputerPick> _helpers = new();
    private Seat _chosen = new(0, 1);
    private readonly CircleView _ring = new() { MinHeight = 330 };
    private readonly ComputerPanel _panel = new(plays: false);

    public event Action<BossChoices>? Started;
    public event Action? Closed;
    /// <summary>The decks of this school.</summary>
    public event Action<string>? DecksWanted;

    public BossPage(ContentPack pack, BossChoices last, DeckBook? decks = null)
    {
        _pack = pack;
        _decks = decks;
        _school = Palette.IsMainSchool(last.School) ? last.School : Palette.SchoolOrder[0];
        _mode = Enum.IsDefined(last.Mode) ? last.Mode : BossMode.Standard;
        foreach (var h in last.Helpers ?? Array.Empty<ComputerPick>())
            if (h.Seat.Team == 0 && h.Seat.Position is >= 1 and < BossFights.Wizards) _helpers[h.Seat] = h;
        Background = Sketch.Felt;
        LookPage.Lay(this, PageGrounds.Bosses);
        if (NewLook.On)
        {
            _helperFit = new Viewbox { Child = _panel };
            Children.Add(_behind);
            Children.Add(_front);
            _ring.SeatClicked += Choose;
            _panel.Changed += pick =>
            {
                _helpers[pick.Seat] = pick;
                Refresh();
            };
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            Refresh();
            return;
        }
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        var back = PageParts.Button("Back", "Back", () => Closed?.Invoke());
        back.Margin = new Thickness(0, 0, 18, 0);
        back.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(back);
        head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(PageParts.Text("Boss fights", 28, Palette.Paper, bold: true));
        Children.Add(head);

        var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 1180, Margin = new Thickness(14, 0, 14, 16) };
        // In the new look the page stands in a place, so the words lie on sheets; in the old one they are on the felt.
        StackPanel On()
        {
            if (!NewLook.On) return body;
            var on = new StackPanel();
            body.Children.Add(new StickerBorder { Child = on, Background = Theme.Brush(PaperLook.Paper), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(0, 0, 0, 10) });
            return on;
        }

        var sheet = On();
        var about = PageParts.Text("You and three computer helpers, all at level 150, against eight bosses in two teams of four. The teams take turns: "
            + "the first team casts in odd rounds, the second in even ones, and pips come every other round. A spell on all enemies hits only the "
            + "team of the boss you click.", 16, Palette.Paper, bottom: 10);
        about.TextWrapping = TextWrapping.Wrap;
        sheet.Children.Add(about);

        // Standard or challenge.
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (mode, text, tip) in new[]
                 {
                     (BossMode.Standard, "Standard", "The bosses with ordinary numbers."),
                     (BossMode.Challenge, "Challenge", "The bosses with much more health, bigger hits and strong resists."),
                 })
        {
            var pick = new StartScreen.PickButton(text, 150, tip);
            AutomationProperties.SetAutomationId(pick, "Boss" + text);
            var captured = mode;
            pick.Tapped += () => { _mode = captured; Refresh(); };
            _modePicks.Add((mode, pick));
            modes.Children.Add(pick);
        }
        sheet.Children.Add(modes);
        _modeWords.TextWrapping = TextWrapping.Wrap;
        _modeWords.Margin = new Thickness(0, 0, 0, NewLook.On ? 0 : 12);
        sheet.Children.Add(_modeWords);

        // The player's school and deck.
        sheet = On();
        sheet.Children.Add(PageParts.Text("Your school", 19, Sketch.Letters, bottom: 4, bold: true));
        var schoolRow = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string school in Palette.SchoolOrder)
        {
            var tile = new StartScreen.SchoolTile(school) { Width = 96 };
            var captured = school;
            tile.Tapped += () => { _school = captured; Refresh(); };
            _schoolTiles.Add((school, tile));
            schoolRow.Children.Add(tile);
        }
        _deck.Width = 220;
        _deck.Margin = new Thickness(16, 6, 0, 6);
        _deck.VerticalAlignment = VerticalAlignment.Center;
        _deck.Click += (_, _) => DecksWanted?.Invoke(_school);
        schoolRow.Children.Add(_deck);
        _fight.Margin = new Thickness(16, 6, 0, 6);
        _fight.Padding = new Thickness(30, 8, 30, 10);
        _fight.VerticalAlignment = VerticalAlignment.Center;
        _fight.Click += (_, _) => Started?.Invoke(Choices());
        AutomationProperties.SetAutomationId(_fight, "BossFight");
        schoolRow.Children.Add(_fight);
        sheet.Children.Add(schoolRow);

        // The helpers: the ring with your four, the eight bosses across it, and the panel of the helper that was clicked.
        sheet = On();
        sheet.Children.Add(PageParts.Text("Your helpers", 19, Sketch.Letters, bottom: 2, bold: true).With(t => t.Margin = new Thickness(0, NewLook.On ? 0 : 14, 0, 2)));
        sheet.Children.Add(PageParts.Text("Click a helper in the ring to set its school and deck. Random picks a school, and a deck, when the fight starts.", 14, bottom: 6));
        var stage = new Grid { ClipToBounds = true };
        stage.ColumnDefinitions.Add(new ColumnDefinition());
        stage.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        stage.Children.Add(_ring);
        _ring.SeatClicked += Choose;
        var side = new StickerBorder { Child = _panel };
        SceneBackdrop.StylePanel(side, HorizontalAlignment.Right);
        side.VerticalAlignment = VerticalAlignment.Top;
        SetColumn(side, 1);
        stage.Children.Add(side);
        _panel.Changed += pick =>
        {
            _helpers[pick.Seat] = pick;
            Refresh();
        };
        body.Children.Add(stage);

        // The eight, as they stand.
        sheet = On();
        sheet.Children.Add(PageParts.Text("The bosses", 19, Sketch.Letters, bottom: 2, bold: true).With(t => t.Margin = new Thickness(0, NewLook.On ? 0 : 14, 0, 2)));
        var teams = new StackPanel { Orientation = Orientation.Horizontal };
        for (int team = 0; team < 2; team++)
        {
            var column = new StackPanel { Margin = new Thickness(0, 0, team == 0 ? 26 : 0, 0) };
            column.Children.Add(PageParts.Text(team == 0 ? "First team, casts in odd rounds" : "Second team, casts in even rounds", 14));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (string school in BossFights.Schools.Skip(team * DuelState.SplitSize).Take(DuelState.SplitSize))
                row.Children.Add(BossTile(school));
            column.Children.Add(row);
            teams.Children.Add(column);
        }
        sheet.Children.Add(teams);

        var scroll = PageParts.Scroll(body, VerticalAlignment.Top);
        SetRow(scroll, 1);
        Children.Add(scroll);
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
        Refresh();
    }

    /// <summary>What is picked now. The deck is the player's chosen one of the school; the rest is filled in by whoever starts the fight.</summary>
    public BossChoices Choices() => new()
    {
        School = _school, Mode = _mode, Deck = _decks?.Chosen(_school),
        Helpers = _helpers.Values.Where(p => p.School is not null || p.Deck is not null).OrderBy(p => p.Seat.Position).ToArray() is { Length: > 0 } kept ? kept : null,
    };

    /// <summary>The helper the panel edits now.</summary>
    internal Seat ChosenHelper => _chosen;

    /// <summary>A click on a wizard in the ring: a helper is chosen, your own wizard and the bosses do nothing.</summary>
    internal void Choose(Seat seat)
    {
        if (seat.Team != 0 || seat.Position < 1 || seat.Position >= BossFights.Wizards) return;
        _chosen = seat;
        Refresh();
    }

    /// <summary>The helper's pick as it stands now.</summary>
    internal ComputerPick HelperAt(Seat seat) => _helpers.GetValueOrDefault(seat) ?? new ComputerPick(seat);

    /// <summary>The ready-made decks that suit the fight (PvE, level 150), then the player's own of the school.</summary>
    private IReadOnlyList<Deck> DecksFor(string school) =>
        DeckRules.Ready(_pack, school, DuelFormat.PvE, BossFights.Level)
            .Concat((_decks?.HomeMade ?? Array.Empty<Deck>()).Where(d => d.School == school && DeckRules.IsFine(_pack, d) && DeckRules.CanBePlayed(_pack, d, DuelFormat.PvE, BossFights.Level)))
            .ToArray();

    /// <summary>The ring for what is picked: your wizard on your first place, the helpers on theirs (a Random one is plain grey, since its school
    /// is drawn at the start), the eight bosses across.</summary>
    private DuelView Scene()
    {
        var wizards = new List<WizardView>();
        for (int i = 0; i < BossFights.Wizards; i++)
        {
            var seat = new Seat(0, i);
            string school = i == 0 ? _school : HelperAt(seat).School ?? "random";
            wizards.Add(new WizardView(seat, i == 0 ? "You" : $"Helper {i}", school, BossFights.Level, 1000, 1000, 0, 0, Array.Empty<CombatantEffect>(), false, i == 0));
        }
        for (int i = 0; i < BossFights.Schools.Count; i++)
        {
            string school = BossFights.Schools[i];
            wizards.Add(new WizardView(new Seat(1, i), Palette.SchoolName(school), school, BossFights.Level, 1000, 1000, 0, 0, Array.Empty<CombatantEffect>(), false, false)
            {
                Boss = BossFights.IdOf(school, BossMode.Standard), Group = i / DuelState.SplitSize,
            });
        }
        return new DuelView(1, 0, DuelFormat.PvE, wizards.Select(w => w.Seat).ToArray(), null, wizards, Array.Empty<CardView>(), 0, 0);
    }

    private FrameworkElement BossTile(string school)
    {
        string id = BossFights.IdOf(school, BossMode.Standard);
        string name = _pack.Characters.FirstOrDefault(c => c.Id == id)?.Build.Name ?? Palette.SchoolName(school);
        var fig = new WizardFigure { Width = 100, Height = 136, HorizontalAlignment = HorizontalAlignment.Center };
        fig.Set(school, Palette.SchoolColour(school), Facing.Away, Pose.Stand, id, isShape: true);
        var label = PageParts.Text(name, 14, Palette.Paper, bold: true);
        label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new Thickness(0, 6, 0, 0);
        var kind = PageParts.Text($"{Palette.SchoolName(school)} boss", 13);
        kind.TextAlignment = TextAlignment.Center;
        var stack = new StackPanel { Width = 132, Margin = new Thickness(2, 0, 2, 6) };
        stack.Children.Add(fig);
        stack.Children.Add(label);
        stack.Children.Add(kind);
        AutomationProperties.SetName(stack, name);
        return stack;
    }

    private readonly ContentControl _behind = new() { Focusable = false }, _front = new() { Focusable = false };
    private readonly Viewbox? _helperFit;

    /// <summary>[new look] The page as it was drawn: laid out in <see cref="TournamentPages"/>, for both versions.</summary>
    private void Lay()
    {
        ShowHelpers();
        var view = new TournamentPages.BossView(_pack, _mode, _school, DeckFace.Of(_decks?.Chosen(_school), "A ready-made one", null, DeckPage.Size, () => DecksWanted?.Invoke(_school)), LobbyPage.Loose(_ring), LobbyPage.Loose(_helperFit!),
            BossFights.IsReady(_pack, _mode) ? null : "The card file does not have these bosses.", () => Closed?.Invoke(), mode => { _mode = mode; Refresh(); }, school => { _school = school; Refresh(); }, () => Started?.Invoke(Choices()));
        bool keys = _front.IsKeyboardFocusWithin;
        _behind.Content = PaperView.Of(p => TournamentPages.BossRing(p, view));
        _front.Content = PaperView.Of(p => TournamentPages.Bosses(p, view));
        if (keys) Focus();
    }

    private void ShowHelpers()
    {
        _panel.Show($"Helper {_chosen.Position}", "Helper's school", HelperAt(_chosen), DecksFor);
        _ring.Show(Scene(), BossFights.Schools.Count, Array.Empty<Seat>(), null, new[] { _chosen });
        SceneBackdrop.HidePlates(_ring);
        foreach (var part in _ring.Children.OfType<FrameworkElement>().Where(e => e is SigilDisc or WizardFigure)) part.Cursor = Cursors.Hand;
    }

    private void Refresh()
    {
        if (NewLook.On) { Lay(); return; }
        foreach (var (mode, pick) in _modePicks) pick.On = mode == _mode;
        foreach (var (school, tile) in _schoolTiles) tile.On = school == _school;
        _modeWords.Text = _mode == BossMode.Standard
            ? "Standard: the bosses have ordinary numbers and resist their own school a little."
            : "Challenge: the bosses have much more health, hit harder, block and pierce, and resist their own school strongly.";
        _deck.Show(_decks?.Chosen(_school), "A ready-made one");
        bool ready = BossFights.IsReady(_pack, _mode);
        _fight.IsEnabled = ready;
        _fight.ToolTip = ready ? null : "The card file does not have these bosses.";

        _panel.Show($"Helper {_chosen.Position}", "Helper's school", HelperAt(_chosen), DecksFor);
        _ring.Show(Scene(), BossFights.Schools.Count, Array.Empty<Seat>(), null, new[] { _chosen });
        SceneBackdrop.HidePlates(_ring);
        foreach (var part in _ring.Children.OfType<FrameworkElement>().Where(e => e is SigilDisc or WizardFigure)) part.Cursor = Cursors.Hand;
    }

    internal BossMode Mode => _mode;
    internal string School => _school;
}
