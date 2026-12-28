using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The boss fights page (0.8.3, boss-4v8.md): standard or challenge, the player's school and deck, and the eight bosses in their two teams of four. The player fights
/// with three computer helpers at level 150; Fight starts it. The Gl2D twin of the WPF <c>BossPage</c>, with the same events and the same <see cref="Choices"/>.
/// <para>Where the toolkit has no twin of what WPF uses: the automation ids are gone (the tests ask for <see cref="ModePicks"/>, <see cref="SchoolTiles"/>, <see cref="FightButton"/>
/// and the other parts below); there is no text alignment, so the words under a boss are <see cref="Centred"/> (it wraps and puts every line in the middle of its tile); the page is a <see cref="ScreenPage"/>, so Esc and the Menu button do what the other pages do (<see cref="ScreenPage.MenuWanted"/>, else <see cref="Closed"/>).</para>
/// </summary>
public sealed class BossPage : ScreenPage
{
    private readonly ContentPack _pack;
    private readonly DeckBook? _decks;
    private string _school;
    private BossMode _mode;
    private readonly List<(BossMode Mode, PickButton Pick)> _modePicks = new();
    private readonly List<(string School, SchoolTile Tile)> _schoolTiles = new();
    private readonly List<(string School, Element Tile)> _bossTiles = new();
    private readonly DeckButton _deck = new("Your deck");
    private readonly TextBlock _modeWords = PageParts.Text("", 15);
    private readonly ActionButton _fight = new("Fight", primary: true) { FontSize = 22, MinWidth = 180 };

    // The three computer helpers, places (0, 1) to (0, 3): clicked in the ring, set in the panel beside it. Unset = random, as in a duel (0.8.4.1, item 11).
    private readonly Dictionary<Seat, ComputerPick> _helpers = new();
    private Seat _chosen = new(0, 1);
    private readonly BackdropRing _ring = new() { Height = 520 };
    private readonly PopupLayer _layer = new();
    private readonly ComputerPanel _panel;

    public event Action<BossChoices>? Started;
    public event Action? Closed;
    /// <summary>The decks of this school.</summary>
    public event Action<string>? DecksWanted;

    public BossPage(ContentPack pack, BossChoices last, DeckBook? decks = null)
    {
        Background = LookPage.Of(PageGrounds.Bosses);
        _pack = pack;
        _decks = decks;
        _school = Palette.IsMainSchool(last.School) ? last.School : Palette.SchoolOrder[0];
        _mode = Enum.IsDefined(last.Mode) ? last.Mode : BossMode.Standard;
        foreach (var h in last.Helpers ?? Array.Empty<ComputerPick>())
            if (h.Seat.Team == 0 && h.Seat.Position is >= 1 and < BossFights.Wizards) _helpers[h.Seat] = h;
        _panel = new ComputerPanel(plays: false, _layer);
        if (NewLook.On)
        {
            _helperFit = PaperLayer.Fit(_panel);
            foreach (var layer in new Element[] { _behind, _front, _layer }) Body.Children.Add(layer);
            _layer.Anchor = () => PaperLayer.OnScreen(_panel, _panel.DeckBounds);
            _ring.SeatClicked += Choose;
            _panel.Changed += pick =>
            {
                _helpers[pick.Seat] = pick;
                Refresh();
            };
            BackButton = null!;         // the page brings it
            Refresh();
            return;
        }
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        BackButton = PageParts.Button("Back", () => Closed?.Invoke());
        BackButton.Margin = new Thickness(0, 0, 18, 0);
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(BackButton);
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(menu);
        head.Children.Add(PageParts.Heading("Boss fights", 28));
        Body.Children.Add(head);

        var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 1180, Margin = new Thickness(14, 0, 14, 16) };
        // In the new look the page stands in a place, so the words lie on sheets; in the old one they are on the felt.
        StackPanel On()
        {
            if (!NewLook.On) return body;
            var on = new StackPanel();
            body.Children.Add(new StickerBorder { Child = on, Background = GlTheme.Brush(PaperLook.Paper), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(0, 0, 0, 10) });
            return on;
        }

        var sheet = On();
        var about = PageParts.Text("You and three computer helpers, all at level 150, against eight bosses in two teams of four. The teams take turns: "
            + "the first team casts in odd rounds, the second in even ones, and pips come every other round. A spell on all enemies hits only the "
            + "team of the boss you click.", 16, Palette.Paper, bottom: 10);
        sheet.Children.Add(about);

        // Standard or challenge.
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (mode, text, tip) in new[]
                 {
                     (BossMode.Standard, "Standard", "The bosses with ordinary numbers."),
                     (BossMode.Challenge, "Challenge", "The bosses with much more health, bigger hits and strong resists."),
                 })
        {
            var pick = new PickButton(text, 150, tip);
            var captured = mode;
            pick.Tapped += () => { _mode = captured; Refresh(); };
            _modePicks.Add((mode, pick));
            modes.Children.Add(pick);
        }
        sheet.Children.Add(modes);
        _modeWords.Margin = new Thickness(0, 0, 0, NewLook.On ? 0 : 12);
        sheet.Children.Add(_modeWords);

        // The player's school and deck.
        sheet = On();
        sheet.Children.Add(PageParts.Text("Your school", 19, Sketch.Letters, bottom: 4, bold: true));
        var schoolRow = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string school in Palette.SchoolOrder)
        {
            var tile = new SchoolTile(school) { Width = 96 };
            var captured = school;
            tile.Tapped += () => { _school = captured; Refresh(); };
            _schoolTiles.Add((school, tile));
            schoolRow.Children.Add(tile);
        }
        _deck.Width = 220;
        _deck.Margin = new Thickness(16, 6, 0, 6);
        _deck.VerticalAlignment = VerticalAlignment.Center;
        _deck.Click += () => DecksWanted?.Invoke(_school);
        schoolRow.Children.Add(_deck);
        _fight.Margin = new Thickness(16, 6, 0, 6);
        _fight.Padding = new Thickness(30, 8, 30, 10);
        _fight.VerticalAlignment = VerticalAlignment.Center;
        _fight.Click += () => Started?.Invoke(Choices());
        schoolRow.Children.Add(_fight);
        sheet.Children.Add(schoolRow);

        // The helpers: the ring with your four, the eight bosses across it, and the panel of the helper that was clicked.
        var helpers = PageParts.Text("Your helpers", 19, Sketch.Letters, bottom: 2, bold: true);
        helpers.Margin = new Thickness(0, NewLook.On ? 0 : 14, 0, 2);
        sheet = On();
        sheet.Children.Add(helpers);
        sheet.Children.Add(PageParts.Text("Click a helper in the ring to set its school and deck. Random picks a school, and a deck, when the fight starts.", 14, bottom: 6));
        var stage = new Grid();
        stage.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        stage.ColumnDefinitions.Add(new ColumnDefinition());
        stage.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        stage.Children.Add(_ring);
        _ring.SeatClicked += Choose;
        var side = new StickerBorder { Child = _panel };
        SceneBackdrop.StylePanel(side, HorizontalAlignment.Right);
        side.VerticalAlignment = VerticalAlignment.Top;
        side.Width = 250;
        Grid.SetColumn(side, 1);
        stage.Children.Add(side);
        _layer.Anchor = () => _panel.DeckBounds;
        Grid.SetColumnSpan(_layer, 2);
        stage.Children.Add(_layer);               // the last child: the list of decks is drawn over the ring and the panel
        _panel.Changed += pick =>
        {
            _helpers[pick.Seat] = pick;
            Refresh();
        };
        body.Children.Add(stage);

        // The eight, as they stand.
        var bosses = PageParts.Text("The bosses", 19, Sketch.Letters, bottom: 2, bold: true);
        bosses.Margin = new Thickness(0, NewLook.On ? 0 : 14, 0, 2);
        sheet = On();
        sheet.Children.Add(bosses);
        var teams = new StackPanel { Orientation = Orientation.Horizontal };
        for (int team = 0; team < 2; team++)
        {
            var column = new StackPanel { Margin = new Thickness(0, 0, team == 0 ? 26 : 0, 0) };
            column.Children.Add(PageParts.Text(team == 0 ? "First team, casts in odd rounds" : "Second team, casts in even rounds", 14));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (string school in BossFights.Schools.Skip(team * DuelState.SplitSize).Take(DuelState.SplitSize))
            {
                var tile = BossTile(school);
                _bossTiles.Add((school, tile));
                row.Children.Add(tile);
            }
            column.Children.Add(row);
            teams.Children.Add(column);
        }
        sheet.Children.Add(teams);

        var scroll = PageParts.Scroll(body, VerticalAlignment.Top);
        Grid.SetRow(scroll, 1);
        Body.Children.Add(scroll);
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

    /// <summary>The ring for what is picked: your wizard on your first place, the helpers on theirs (a Random one is plain grey, since its school is drawn at the start), the eight bosses across.</summary>
    private void ShowRing()
    {
        var wizards = new List<(Seat, string)>();
        var pictures = new Dictionary<Seat, string>();
        for (int i = 0; i < BossFights.Wizards; i++)
        {
            var seat = new Seat(0, i);
            wizards.Add((seat, i == 0 ? _school : HelperAt(seat).School ?? SchoolTile.RandomId));
        }
        for (int i = 0; i < BossFights.Schools.Count; i++)
        {
            var seat = new Seat(1, i);
            string school = BossFights.Schools[i];
            wizards.Add((seat, school));
            pictures[seat] = BossFights.IdOf(school, BossMode.Standard);
        }
        _ring.Show(BossFights.Schools.Count, wizards, new[] { _chosen }, pictures);
    }

    protected override void Leave() => Closed?.Invoke();

    private Element BossTile(string school)
    {
        string id = BossFights.IdOf(school, BossMode.Standard);
        string name = _pack.Characters.FirstOrDefault(c => c.Id == id)?.Build.Name ?? Palette.SchoolName(school);
        var fig = new WizardFigure { Width = 100, Height = 136, HorizontalAlignment = HorizontalAlignment.Center };
        fig.Set(school, Palette.SchoolColour(school), Facing.Away, Pose.Stand, id, isShape: true);
        var label = new Centred(name, 14 * PageParts.TextScale, true, Palette.Paper) { Margin = new Thickness(0, 6, 0, 0) };
        var kind = new Centred($"{Palette.SchoolName(school)} boss", 13 * PageParts.TextScale, false, PageParts.Quiet);
        var stack = new StackPanel { Width = 132, Margin = new Thickness(2, 0, 2, 6) };
        stack.Children.Add(fig);
        stack.Children.Add(label);
        stack.Children.Add(kind);
        return stack;
    }

    private readonly PaperLayer _behind = new(), _front = new();
    private readonly PartScale? _helperFit;

    /// <summary>[new look] The boards and the places to click of the page as it lies now, by the names the WPF page has.</summary>
    internal PaperView? Made { get; private set; }

    /// <summary>[new look] The page as it was drawn: laid out in <see cref="TournamentPages"/>, for both versions.</summary>
    private void Lay()
    {
        _panel.Show($"Helper {_chosen.Position}", "Helper's school", HelperAt(_chosen), DecksFor);
        ShowRing();
        var view = new TournamentPages.BossView(_pack, _mode, _school, DeckFace.Of(_decks?.Chosen(_school), "A ready-made one", null, DeckPage.Size, () => DecksWanted?.Invoke(_school)), LobbyPage.Loose(_ring), LobbyPage.Loose(_helperFit!),
            BossFights.IsReady(_pack, _mode) ? null : "The card file does not have these bosses.", () => Closed?.Invoke(), mode => { _mode = mode; Refresh(); }, school => { _school = school; Refresh(); }, () => Started?.Invoke(Choices()));
        _behind.Child = PaperView.Of(p => TournamentPages.BossRing(p, view));
        _front.Child = PaperView.Of(p => TournamentPages.Bosses(p, view), out var made);
        Made = made;
        BackButton = made.Buttons["Back"];
        OwnerHost?.InvalidateLayout();
    }

    private void Refresh()
    {
        if (NewLook.On) { Lay(); return; }
        foreach (var (mode, pick) in _modePicks) pick.On = mode == _mode;
        foreach (var (school, tile) in _schoolTiles) tile.On = school == _school;
        PageParts.Say(_modeWords, _mode == BossMode.Standard
            ? "Standard: the bosses have ordinary numbers and resist their own school a little."
            : "Challenge: the bosses have much more health, hit harder, block and pierce, and resist their own school strongly.");
        _deck.Show(_decks?.Chosen(_school), "A ready-made one");
        bool ready = BossFights.IsReady(_pack, _mode);
        _fight.SetReason(ready ? null : "The card file does not have these bosses.");

        _panel.Show($"Helper {_chosen.Position}", "Helper's school", HelperAt(_chosen), DecksFor);
        ShowRing();
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>Words with every line in the middle of the room they are given (the toolkit's text has no alignment): wraps at the width it is offered.</summary>
    internal sealed class Centred : Element
    {
        private static UiFonts? _fonts;
        private readonly double _size;
        private readonly bool _bold;
        private readonly Brush _brush;
        private List<string> _lines = new();

        public Centred(string text, double size, bool bold, string colour)
        {
            (Text, _size, _bold, _brush) = (text, size, bold, GlTheme.Brush(colour));
            IsHitTestVisible = false;
        }

        public string Text { get; }

        /// <summary>The lines it came to when it was last laid out.</summary>
        public IReadOnlyList<string> Lines => _lines;

        private IFontProvider Fonts => OwnerHost?.Fonts ?? (_fonts ??= UiFonts.Lato());

        protected override Size MeasureOverride(Size available)
        {
            var atlas = Fonts.Atlas(_bold, _size);
            double room = double.IsInfinity(available.Width) ? double.MaxValue : available.Width;
            _lines = PackName.Wrap(Fonts, Text, _size, room);
            double widest = _lines.Count == 0 ? 0 : _lines.Max(l => atlas.Measure(l, kern: true).Width);
            return new Size(double.IsInfinity(available.Width) ? widest : available.Width, _lines.Count * atlas.LineHeight);
        }

        public override void OnRender(DrawingContext dc)
        {
            var atlas = dc.Fonts.Atlas(_bold, _size);
            double y = RenderBounds.Y;
            foreach (string line in _lines)
            {
                dc.DrawText(line, _bold, _size, _brush, new Point(RenderBounds.X + (RenderBounds.Width - atlas.Measure(line, kern: true).Width) / 2, y));
                y += atlas.LineHeight;
            }
        }
    }

    // ---- what the tests look at ----

    internal BossMode Mode => _mode;
    internal string School => _school;

    /// <summary>The Back board.</summary>
    public ActionButton BackButton { get; private set; }

    /// <summary>The Fight board.</summary>
    public ActionButton FightButton => Made?.Buttons["BossFight"] ?? _fight;

    /// <summary>The deck board: a click goes to the decks of the picked school.</summary>
    internal Element DeckPick => Made?.Buttons["BossDeck"] ?? (Element)_deck;

    /// <summary>Standard and Challenge.</summary>
    internal IReadOnlyList<(BossMode Mode, Element Pick)> ModePicks => Made is { } made ? Enum.GetValues<BossMode>().Where(m => made.Buttons.ContainsKey($"Boss{m}")).Select(m => (m, (Element)made.Buttons[$"Boss{m}"])).ToArray()
        : _modePicks.Select(m => (m.Mode, (Element)m.Pick)).ToArray();

    /// <summary>The seven schools to fight as.</summary>
    internal IReadOnlyList<(string School, Element Tile)> SchoolTiles => Made is { } made ? Palette.SchoolOrder.Where(s => made.Spots.ContainsKey($"BossSchool{s}")).Select(s => (s, made.Spots[$"BossSchool{s}"])).ToArray()
        : _schoolTiles.Select(t => (t.School, (Element)t.Tile)).ToArray();

    /// <summary>[old look] The eight bosses in their places: the first team, then the second.</summary>
    internal IReadOnlyList<(string School, Element Tile)> BossTiles => _bossTiles;

    /// <summary>The ring of the helpers and the bosses.</summary>
    internal BackdropRing Ring => _ring;

    /// <summary>The editor of the helper that was clicked.</summary>
    internal ComputerPanel HelperPanel => _panel;

    /// <summary>The words under the modes.</summary>
    internal string ModeWords => _modeWords.Text;
}
