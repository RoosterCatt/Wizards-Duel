using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The end screen: the same circle scene as the duel, shown after the last step. The winning side stands (staff raised) and
/// the losing side is down. A banner over the circle says who won and after how many rounds; below it are Play again (same
/// choices) and Change wizards, or the way back to the lobby after a duel with others. The Gl2D twin of the WPF <c>EndScreen</c>, the same words and boards.
/// <para>The stage (the middle row) is a <see cref="Scene"/> slot with the two side columns over it: the circle (<c>CircleView</c>, drawn read-only with the name plates hidden) is put there by
/// the screen that has it, from <see cref="View"/> (the last view with the sides set for the picture), <see cref="Side"/> (the places on a side) and <see cref="Standing"/> (who stands with the
/// staff raised); <see cref="Gutter"/> is what the wide circle leaves free on each side.</para>
/// </summary>
public sealed class EndScreen : Border
{
    private readonly StageLayout stage;
    private readonly ActionButton save;
    private readonly PaperHost? paper;          // [new look] everything but the ring
    private readonly Border ring = new();
    private readonly ActionButton againButton, changeButton, lobbyButton, menuButton;
    private bool reportOpen;
    private readonly Element? reportPanel;
    private readonly ActionButton? reportToggle;
    private readonly bool fromLobby;
    private double windowWidth = 1280;

    public event Action? PlayAgain;
    public event Action? ChangeWizards;
    public event Action? BackToLobby;
    /// <summary>Saves the duel as a replay; gives what to say on the button.</summary>
    public event Func<string>? SaveReplay;
    /// <summary>The Menu button was pressed (WPF sends a command up to the window).</summary>
    public event Action? MenuRequested;

    /// <summary>The place the duel was in (new look only). The ring looks it up.</summary>
    internal void StandIn(Place place)
    {
        if (NewLook.On) Background = new PlaceBrush(place);
    }

    /// <param name="fromLobby">The duel was played with people from a lobby.</param>
    /// <param name="note">One more line under the result.</param>
    /// <param name="tournament">It was a duel of a tournament.</param>
    /// <param name="report">The post-duel report (0.8.4.1, item 10a); null hides it (a Sandbox Option turned it off, or the duel did not count).</param>
    public EndScreen(DuelStep.DuelOver result, bool fromLobby = false, string? note = null, bool tournament = false, BattleReport? report = null, ContentPack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        Background = Sketch.Felt;
        StandIn(Places.Square);
        Focusable = true;                       // the router gives it the keys, so Enter can press the default board
        this.fromLobby = fromLobby;
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        int side = CircleLayout.SideSize(result.After with { Wizards = result.After.People.ToArray() });
        bool solo = side == 1;
        Side = side;
        (string headline, string hex) = result switch
        {
            { Counts: false } => ("The duel broke off", Palette.Felt2),
            { Fled: true } => ("You fled the duel", Palette.Danger),
            { Winner: 0 } => (solo ? "You win!" : "Your side wins!", "#2f7a39"),
            { Winner: 1 } => (solo ? "You lost" : "The other side wins", Palette.Danger),
            _ => ("The duel is a draw", Palette.Felt2),
        };
        Headline = headline;

        // Banner: a coloured plate with the result and the round count.
        var plate = new StickerBorder
        {
            Background = GlTheme.Brush(hex), BorderBrush = GlTheme.Brush(Sketch.Rim), BorderThickness = new Thickness(2.4),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(40, 6, 40, 9),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 4),
        };
        var text = new StackPanel();
        text.Children.Add(Label(headline, NewLook.On ? 74 : 40, bold: true, Palette.Paper, center: true));
        string after = $"after {result.Rounds} {(result.Rounds == 1 ? "round" : "rounds")}";
        var lines = new List<string>();
        foreach (string line in new[]
                 {
                     result.Ending switch
                     {
                         DuelEnding.OtherSideLeft => $"The other side left {after}.",
                         DuelEnding.ConnectionLost => "The connection was lost. This duel does not count.",
                         DuelEnding.OutOfStep => "The computers did not agree about the duel. It does not count.",
                         _ => after,
                     },
                     note ?? "",
                 })
        {
            if (line.Length == 0) continue;
            lines.Add(line);
            var said = Slip.Of(Label(line, 18, bold: false, Palette.Paper, center: true), "#ffd768", new Thickness(26, 3, 26, 5));
            if (NewLook.On) said.Margin = new Thickness(0, 0, 0, 3);
            text.Children.Add(said);
        }
        Lines = lines;
        plate.Child = text;
        if (NewLook.On)     // big letters in the air, the rounds on a slip of paper under them
            (plate.Background, plate.BorderThickness, plate.Padding, plate.Margin) = (null, new Thickness(0), new Thickness(40, 0, 40, 0), new Thickness(0, 6, 0, 0));
        Grid.SetRow(plate, 0);
        root.Children.Add(plate);

        // The stage: winners stand with the staff up, losers are down. Each side lists its wizards in its gutter.
        View = Tableau(result);
        Standing = View.Wizards.Where(w => !w.IsDefeated && WinningTeam(result) == w.Seat.Team).Select(w => w.Seat).ToArray();
        var (left, leftInner) = SidePanel("Your side", View.Wizards.Where(w => w.Seat.Team == 0), HorizontalAlignment.Left);
        var (right, rightInner) = SidePanel("Other side", View.Wizards.Where(w => w.Seat.Team == 1), HorizontalAlignment.Right);
        stage = new StageLayout(left, leftInner, right, rightInner);
        Grid.SetRow(stage, 1);
        root.Children.Add(stage);

        // The post-duel report (item 10a): a dimmed board over the stage, shown unless a Sandbox Option turned it off.
        if (report is { Done: true, Wizards.Count: > 0 })
        {
            reportPanel = ReportPanel(report);
            Grid.SetRow(reportPanel, 1);
            root.Children.Add(reportPanel);
        }

        // Buttons.
        var again = Board(new ActionButton("Play again", primary: true), 26);
        again.Click += () => PlayAgain?.Invoke();
        var change = Board(new ActionButton("Change wizards"), 26);
        change.Margin = new Thickness(0);
        change.Click += () => ChangeWizards?.Invoke();
        var lobby = Board(new ActionButton(tournament ? "Back to the tournament" : "Back to the lobby", primary: true), 26);
        lobby.Margin = new Thickness(0);
        lobby.Click += () => BackToLobby?.Invoke();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var b in fromLobby ? new[] { lobby } : new[] { again, change }) buttons.Children.Add(b);
        save = Board(new ActionButton("Save replay"), 22);
        save.Margin = new Thickness(14, 0, 0, 0);
        save.ToolTip = "Keep this duel to watch it again. Your replays are on the start screen.";
        save.Click += () =>
        {
            if (SaveReplay is null) return;
            save.Text = SaveReplay();
            save.IsEnabled = false;
            save.Opacity = 0.5;
            OwnerHost?.InvalidateLayout();
        };
        buttons.Children.Add(save);
        if (reportPanel is not null)
        {
            var toggle = Board(new ActionButton("Hide report"), 22);
            toggle.Margin = new Thickness(14, 0, 0, 0);
            toggle.Click += () =>
            {
                bool show = reportPanel.Visibility != Visibility.Visible;
                reportPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                toggle.Text = show ? "Hide report" : "Show report";
                OwnerHost?.InvalidateLayout();
            };
            buttons.Children.Add(toggle);
            reportToggle = toggle;
        }
        var menu = Board(new ActionButton("Menu"), 26);
        menu.Margin = new Thickness(14, 0, 0, 0);
        menu.ToolTip = "Back to the main screen. Esc does the same.";
        menu.Click += () => MenuRequested?.Invoke();
        buttons.Children.Add(menu);
        (againButton, changeButton, lobbyButton, menuButton) = (again, change, lobby, menu);

        // The strip is a little larger on a large window (up to 1.3 times at 1920 wide); a line over it, as the WPF top border.
        var body = new Border
        {
            Background = GlTheme.FeltDeep, Padding = new Thickness(16, 12, 16, 14),
            Child = new PartScale(buttons, (_, _) => Math.Clamp(windowWidth / 1280.0, 1.0, 1.3)) { HorizontalAlignment = HorizontalAlignment.Center },
        };
        var bar = new StackPanel();
        bar.Children.Add(new Border { Height = 1.5, Background = GlTheme.Brush("#3a6e6f") });
        bar.Children.Add(body);
        Grid.SetRow(bar, 2);
        root.Children.Add(bar);
        Child = root;
        if (!NewLook.On) return;

        // [new look] The ring in the place of the duel, everything else on paper over it (drawings Battle 04 and Rest 07).
        var all = new Grid();
        foreach (double part in new[] { 130.0, 820, 130 }) all.RowDefinitions.Add(new RowDefinition(GridLength.Star(part)));
        var beside = new ColumnDefinition(GridLength.Star(1));
        all.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(EndPages.RingBesideReport)));
        all.ColumnDefinitions.Add(beside);
        Grid.SetRow(ring, 1);
        all.Children.Add(ring);
        paper = new PaperHost();
        Grid.SetRowSpan(paper, 3);
        Grid.SetColumnSpan(paper, 2);
        all.Children.Add(paper);
        Child = all;
        reportOpen = reportPanel is not null;
        string saveWords = "Save replay";
        bool kept = false;
        void Again()
        {
            beside.Width = GridLength.Star(reportOpen ? Paper.W - EndPages.RingBesideReport : 0);
            var boards = new List<EndBoard>();
            if (fromLobby) boards.Add(new("BackToLobby", tournament ? "Back to the tournament" : "Back to the lobby", Paper.Red, () => BackToLobby?.Invoke()));
            else
            {
                boards.Add(new("PlayAgain", "Play again", Paper.Red, () => PlayAgain?.Invoke()));
                boards.Add(new("ChangeWizards", "Change wizards", Paper.Blue, () => ChangeWizards?.Invoke()));
            }
            boards.Add(new("SaveReplay", saveWords, Paper.Green, () =>
            {
                if (SaveReplay is null) return;
                (saveWords, kept) = (SaveReplay(), true);
                Again();
            }, kept, "Keep this duel to watch it again. Your replays are on the start screen."));
            if (reportPanel is not null) boards.Add(new("ToggleReport", reportOpen ? "Hide report" : "Show report", Paper.Purple, () => { reportOpen = !reportOpen; Again(); }));
            boards.Add(new("Menu", "Menu", Paper.Red, () => MenuRequested?.Invoke(), Tip: "Back to the main screen. Esc does the same."));
            paper!.Show(p => EndPages.Over(p, new EndPages.End(headline, lines, WinningTeam(result) switch { 0 => 1, 1 => -1, _ => 0 }, View.Wizards, reportOpen ? report : null,
                id => pack?.AnySpell(id), View.Wizards.Max(w => w.Level), boards)));
        }
        Again();
    }

    /// <summary>The words of the banner ("You win!").</summary>
    public string Headline { get; }

    /// <summary>The lines under the banner: the rounds (or what went wrong), then the note.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary>The last view with the sides set for the picture: no minions, the losing side all down, the winning side standing, pips and effects cleared so the discs are quiet.</summary>
    public DuelView View { get; }

    /// <summary>How many places a side takes (for the circle).</summary>
    public int Side { get; }

    /// <summary>The wizards that stand with the staff raised (the winning team's, those still up).</summary>
    public IReadOnlyList<Seat> Standing { get; }

    /// <summary>What goes behind the side columns: the circle of this duel. Null for none.</summary>
    public Element? Scene
    {
        get => paper is null ? stage.Scene : ring.Child;
        set { if (paper is null) stage.Scene = value; else ring.Child = value; OwnerHost?.InvalidateLayout(); }
    }

    /// <summary>The width each side leaves free for its column (19% of the stage, 168 to 240), as of the last layout; the wide circle keeps its places out of it.</summary>
    public double Gutter => stage.Gutter;

    public ActionButton PlayAgainButton => paper?.Buttons.GetValueOrDefault("PlayAgain") ?? againButton;
    public ActionButton ChangeButton => paper?.Buttons.GetValueOrDefault("ChangeWizards") ?? changeButton;
    public ActionButton BackButton => paper?.Buttons.GetValueOrDefault("BackToLobby") ?? lobbyButton;
    public ActionButton MenuButton => paper?.Buttons["Menu"] ?? menuButton;
    public ActionButton SaveButton => paper?.Buttons["SaveReplay"] ?? save;

    /// <summary>The battle report over the stage (item 10a); null when there is none.</summary>
    internal Element? Report => reportPanel;

    /// <summary>True while the battle report is on the screen.</summary>
    internal bool ReportShown => paper is null ? reportPanel?.Visibility == Visibility.Visible : reportOpen;

    /// <summary>The Hide report / Show report board; null when there is no report.</summary>
    internal ActionButton? ReportToggle => paper?.Buttons.GetValueOrDefault("ToggleReport") ?? reportToggle;

    /// <summary>The words of the battle report's rows, for a test: each wizard's name cell, then the rest of the row.</summary>
    internal IReadOnlyList<string> ReportRows { get; private set; } = Array.Empty<string>();

    /// <summary>Enter presses the default board, as the WPF page does (Play again, or Back to the lobby / the tournament when the duel came from one). A board that has the keys takes its own Enter first.</summary>
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (fromLobby) BackToLobby?.Invoke(); else PlayAgain?.Invoke();
        e.Handled = true;
    }

    /// <summary>The columns of both sides, for a test: (the heading, how many wizards).</summary>
    internal IReadOnlyList<(string Heading, int Wizards)> Sides => stage.Sides.Select(p => (p.Heading, p.Rows)).ToArray();

    protected override Size MeasureOverride(Size available)
    {
        if (!double.IsInfinity(available.Width) && available.Width > 0) windowWidth = available.Width;
        return base.MeasureOverride(available);
    }

    private static ActionButton Board(ActionButton b, double sideGap)
    {
        b.FontSize = 18;
        b.Padding = new Thickness(sideGap, 9, sideGap, 10);
        return b;
    }

    private static TextBlock Label(string text, double size, bool bold, string colour, bool center = false) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, Foreground = GlTheme.Brush(colour), TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
    };

    // The columns of the report: the wizard, then the numbers (they end at the right of their column), then the biggest hit.
    private static readonly double[] ReportWidths = { 254, 62, 62, 62, 54, 48, 204 };

    /// <summary>A line of the report cut with dots where it would run past its column (the toolkit has no trimming of its own here).</summary>
    private static string Cut(string text, int most) => text.Length <= most ? text : text[..(most - 1)].TrimEnd() + "…";

    /// <summary>The post-duel report (item 10a): one row per wizard of both sides, with a line naming who did the most. A big duel shrinks it to fit (the WPF twin scrolls).</summary>
    private Element ReportPanel(BattleReport report)
    {
        var sp = new StackPanel { Margin = new Thickness(18, 12, 18, 12) };
        var heading = Label("Battle report", 24, bold: true, Palette.Paper, center: true);
        heading.Margin = new Thickness(0, 0, 0, 2);
        sp.Children.Add(heading);
        if (report.MostDamage is { } top && report.Wizards.FirstOrDefault(w => w.Seat == top) is { } best)
        {
            var most = Label($"{best.Name} did the most damage ({best.DamageDealt}).", 15, bold: false, Palette.Gold, center: true);
            most.Margin = new Thickness(0, 0, 0, 8);
            sp.Children.Add(most);
        }

        StackPanel Row(IReadOnlyList<Element> cells)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int c = 0; c < cells.Count; c++) row.Children.Add(new Border { Width = ReportWidths[c], Child = cells[c] });
            return row;
        }
        TextBlock Cell(string text, string colour, bool bold, bool right)
        {
            var t = Label(text, 14, bold, colour);
            t.TextWrapping = TextWrapping.NoWrap;
            t.Margin = new Thickness(6, 2, 6, 2);
            if (right) t.HorizontalAlignment = HorizontalAlignment.Right;
            return t;
        }

        string[] headers = { "Wizard", "Dealt", "Taken", "Healed", "Casts", "KOs", "Biggest hit" };
        sp.Children.Add(Row(headers.Select((h, c) => (Element)Cell(h, "#cfe0d8", true, c is > 0 and < 6)).ToArray()));
        var rows = new List<string>();
        foreach (var w in report.Wizards.OrderBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position))
        {
            string wizard = Cut(w.Name, w.Down ? 21 : 28) + (w.Down ? " (down)" : "");
            var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 1, 6, 1) };
            var medal = Medallion(w.SchoolId, 24);
            medal.Margin = new Thickness(0, 0, 7, 0);
            medal.VerticalAlignment = VerticalAlignment.Center;
            name.Children.Add(medal);
            var label = Label(wizard, 14, w.IsPlayer, w.IsPlayer ? Palette.Gold : Palette.Paper);
            label.TextWrapping = TextWrapping.NoWrap;
            label.VerticalAlignment = VerticalAlignment.Center;
            name.Children.Add(label);

            string hit = w.BiggestHit > 0 ? Cut($"{w.BiggestHit} ({w.BiggestHitSpellName ?? w.BiggestHitSpell})", 30) : "-";
            string[] numbers = { w.DamageDealt.ToString(), w.DamageTaken.ToString(), w.Healing.ToString(), w.Casts.ToString(), w.Knockouts.ToString(), hit };
            var cells = new List<Element> { name };
            for (int c = 0; c < numbers.Length; c++) cells.Add(Cell(numbers[c], Palette.Paper, false, right: c < 5));
            sp.Children.Add(Row(cells));
            rows.Add($"{wizard} | {string.Join(" | ", numbers)}");
        }
        ReportRows = rows;

        var panel = new StickerBorder
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 0, 10),
            Background = NewLook.On ? GlTheme.Brush(PaperLook.Paper) : Sketch.Felt, BorderBrush = GlTheme.Brush(Sketch.Rim), BorderThickness = new Thickness(2.4), CornerRadius = new CornerRadius(12),
            Child = new PartScale(sp),
        };
        return new Border { Background = new SolidColorBrush(Color.FromArgb((byte)(NewLook.On ? 70 : 150), 0, 0, 0)), Child = panel, Padding = new Thickness(20) };
    }

    /// <summary>One side's wizards, each with its school mark, name and whether it is still standing.</summary>
    private static (StickerBorder Panel, StackPanel Inner) SidePanel(string heading, IEnumerable<WizardView> wizards, HorizontalAlignment side)
    {
        var sp = new StackPanel();
        var h = Label(heading, 16, bold: true, Palette.Paper, center: true);
        h.Margin = new Thickness(0, 0, 0, 6);
        sp.Children.Add(h);
        foreach (var w in wizards.OrderBy(w => w.Seat.Position))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 3, 2, 3) };
            var medal = Medallion(w.OwnSchoolId, 34);
            medal.Margin = new Thickness(0, 0, 9, 0);
            medal.VerticalAlignment = VerticalAlignment.Center;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 150 };
            words.Children.Add(Label(w.Name, 14, bold: true, Palette.Paper));
            words.Children.Add(Label(w.IsDefeated ? "Down" : "Still standing", 13, bold: false, "#cfe0d8"));
            row.Children.Add(medal);
            row.Children.Add(words);
            sp.Children.Add(row);
        }
        // The look of a column that sits in a side gutter of the circle scene.
        var panel = new StickerBorder
        {
            HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10), Padding = new Thickness(7, 7, 7, 8),
            CornerRadius = new CornerRadius(10), Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull),
            BorderThickness = new Thickness(2),
            Child = new PartScale(sp) { VerticalAlignment = VerticalAlignment.Top },       // 8 a side: shrinks, never grows
        };
        return (panel, sp);
    }

    /// <summary>A small round medallion with a school's emblem on it (the school's colour; grey for Random).</summary>
    internal static Border Medallion(string? schoolId, double size)
    {
        string colour = Palette.SchoolColour(schoolId);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderThickness = new Thickness(2),
            Background = GlTheme.Blend(colour, "#0e2426", 0.5), BorderBrush = GlTheme.Brush(colour),
            Child = new SchoolMarkGlyph(schoolId ?? "random", GlTheme.Blend(colour, Palette.Paper, 0.38).Color) { Margin = new Thickness(size * 0.17) },
        };
    }

    private static int? WinningTeam(DuelStep.DuelOver r) => !r.Counts ? null : r.Fled ? 1 : r.Winner;

    /// <summary>The last view with the sides set for the picture: no minions, the losing side all down, the winning side standing (only
    /// those still alive; if none is, all of them), pips and effects cleared so the discs are quiet.</summary>
    internal static DuelView Tableau(DuelStep.DuelOver r)
    {
        var view = r.After;
        int? win = WinningTeam(r);
        bool winnersAlive = view.People.Any(w => w.Seat.Team == win && !w.IsDefeated);
        var wizards = view.People.Select(w =>
        {
            bool defeated = win is { } t
                ? (w.Seat.Team != t || (winnersAlive && w.IsDefeated))
                : w.IsDefeated;
            return w with
            {
                IsDefeated = defeated, Health = defeated ? 0 : Math.Max(1, w.Health),
                PlainPips = 0, PowerPips = 0, SchoolPips = Array.Empty<string>(), Effects = Array.Empty<CombatantEffect>(),
            };
        }).ToArray();
        return view with { Wizards = wizards, Acting = null, Hand = Array.Empty<CardView>() };
    }

    /// <summary>The middle row: the scene over the whole of it, a column on each side. The columns keep to the gutters the circle leaves free.</summary>
    private sealed class StageLayout : Panel
    {
        private readonly (StickerBorder Panel, StackPanel Inner)[] columns;
        private Element? scene;

        public StageLayout(StickerBorder left, StackPanel leftInner, StickerBorder right, StackPanel rightInner)
        {
            columns = new[] { (left, leftInner), (right, rightInner) };
            Children.Add(left);
            Children.Add(right);
        }

        public double Gutter { get; private set; } = 168;

        public Element? Scene
        {
            get => scene;
            set
            {
                if (scene is not null) Children.Remove(scene);
                scene = value;
                if (value is not null) Children.Insert(0, value);
            }
        }

        public IEnumerable<(string Heading, int Rows)> Sides => columns.Select(c => (((TextBlock)c.Inner.Children[0]).Text, c.Inner.Children.Count - 1));

        public override Rect? ClipToBounds => RenderBounds;

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsInfinity(available.Width) ? 1280 : available.Width;
            Gutter = Math.Clamp(w * 0.19, 168, 240);
            foreach (var (panel, inner) in columns)
            {
                panel.Width = Math.Max(150, Gutter - 16);
                inner.Width = panel.Width - panel.Padding.Horizontal - panel.BorderThickness.Left * 2;
            }
            foreach (var child in VisualChildren) child.Measure(available);
            return Size.Empty;      // it fills the row it is given
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (var child in VisualChildren) child.Arrange(RenderBounds);
            return finalSize;
        }
    }
}
