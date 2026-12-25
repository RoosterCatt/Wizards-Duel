using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The end screen: the same circle scene as the duel, shown after the last step. The winning side stands (staff raised) and
/// the losing side is down. A banner over the circle says who won and after how many rounds; below it are Play again (same
/// choices) and Change wizards, or the way back to the lobby after a duel with others. The circle is the duel's own <see cref="CircleView"/>, read-only, name plates hidden.
/// </summary>
internal sealed class EndScreen : Grid
{
    private readonly CircleView _scene = new() { IsHitTestVisible = false };
    private readonly FrameworkElement? _report;

    public event Action? PlayAgain;
    public event Action? ChangeWizards;
    public event Action? BackToLobby;
    /// <summary>Saves the duel as a replay; gives what to say on the button.</summary>
    public event Func<string>? SaveReplay;

    /// <summary>The place the duel was in (new look only).</summary>
    internal void StandIn(Place place)
    {
        if (!NewLook.On) return;
        Background = LookPage.Picture(place);
        _scene.StandIn(place);
    }

    /// <param name="fromLobby">The duel was played with people from a lobby.</param>
    /// <param name="note">One more line under the result.</param>
    /// <param name="tournament">It was a duel of a tournament.</param>
    /// <param name="report">The post-duel report (item 10a); null hides it (a Sandbox Option, or a duel that did not count).</param>
    public EndScreen(DuelStep.DuelOver result, bool fromLobby = false, string? note = null, bool tournament = false, BattleReport? report = null, ContentPack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        Background = Sketch.Felt;
        StandIn(Places.Square);

        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        int side = CircleLayout.SideSize(result.After with { Wizards = result.After.People.ToArray() });
        bool solo = side == 1;
        (string headline, string hex) = result switch
        {
            { Counts: false } => ("The duel broke off", Palette.Felt2),
            { Fled: true } => ("You fled the duel", Palette.Danger),
            { Winner: 0 } => (solo ? "You win!" : "Your side wins!", "#2f7a39"),
            { Winner: 1 } => (solo ? "You lost" : "The other side wins", Palette.Danger),
            _ => ("The duel is a draw", Palette.Felt2),
        };

        if (NewLook.On)
        {
            LayNew(result, headline, fromLobby, note, tournament, report is { Done: true, Wizards.Count: > 0 } ? report : null, pack, side);
            return;
        }

        // Banner: a coloured plate with the result and the round count.
        var plate = new StickerBorder
        {
            Background = Theme.Brush(hex), BorderBrush = Theme.Brush(Sketch.Rim), BorderThickness = new Thickness(2.4),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(40, 6, 40, 9),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 4),
        };
        var text = new StackPanel();
        var banner = Theme.Label(headline, 40, Theme.Heading, Palette.Paper, bold: true);
        banner.HorizontalAlignment = HorizontalAlignment.Center;
        text.Children.Add(banner);
        string after = $"after {result.Rounds} {(result.Rounds == 1 ? "round" : "rounds")}";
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
            var label = Theme.Label(line, 18, Theme.Body, Palette.Paper);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            text.Children.Add(label);
        }
        plate.Child = text;
        if (NewLook.On)
        {
            // Big letters in the air, the rounds on a slip of paper under them.
            (plate.Background, plate.BorderThickness, plate.Padding, plate.Margin) = (null, new Thickness(0), new Thickness(40, 0, 40, 0), new Thickness(0, 6, 0, 0));
            banner.FontSize = 74;
            foreach (var line in text.Children.OfType<TextBlock>().Skip(1).ToArray())
            {
                int at = text.Children.IndexOf(line);
                text.Children.RemoveAt(at);
                text.Children.Insert(at, LookPage.OnSheet(line, "#ffd768", new Thickness(26, 3, 26, 5)).With(s => s.Margin = new Thickness(0, 0, 0, 3)));
            }
        }
        SetRow(plate, 0);
        Children.Add(plate);

        // The scene: winners stand with the staff up, losers are down. Each side lists its wizards in its gutter.
        var stage = new Grid { ClipToBounds = true };
        stage.Children.Add(_scene);
        var view = Tableau(result);
        foreach (var w in view.Wizards.Where(w => !w.IsDefeated && WinningTeam(result) == w.Seat.Team))
            _scene.SetPose(w.Seat, Pose.Cast);
        _scene.Show(view, side, Array.Empty<Seat>(), null);
        SceneBackdrop.HidePlates(_scene);
        var left = SidePanel("Your side", view.Wizards.Where(w => w.Seat.Team == 0), HorizontalAlignment.Left);
        var right = SidePanel("Other side", view.Wizards.Where(w => w.Seat.Team == 1), HorizontalAlignment.Right);
        stage.Children.Add(left);
        stage.Children.Add(right);
        SceneBackdrop.FitGutters(stage, _scene, left, right);
        SetRow(stage, 1);
        Children.Add(stage);

        // The post-duel report (item 10a): a scrollable overlay over the scene, shown unless a Sandbox Option turned it off.
        if (report is { Done: true, Wizards.Count: > 0 })
        {
            _report = ReportPanel(report);
            SetRow(_report, 1);
            Children.Add(_report);
        }

        // Buttons.
        var again = new ActionButton("Play again", primary: true) { FontSize = 18, Padding = new Thickness(26, 9, 26, 10), IsDefault = true };
        again.Click += (_, _) => PlayAgain?.Invoke();
        var change = new ActionButton("Change wizards") { FontSize = 18, Padding = new Thickness(26, 9, 26, 10), Margin = new Thickness(0) };
        change.Click += (_, _) => ChangeWizards?.Invoke();
        System.Windows.Automation.AutomationProperties.SetAutomationId(again, "PlayAgain");
        System.Windows.Automation.AutomationProperties.SetAutomationId(change, "ChangeWizards");

        var lobby = new ActionButton(tournament ? "Back to the tournament" : "Back to the lobby", primary: true) { FontSize = 18, Padding = new Thickness(26, 9, 26, 10), Margin = new Thickness(0), IsDefault = true };
        lobby.Click += (_, _) => BackToLobby?.Invoke();
        System.Windows.Automation.AutomationProperties.SetAutomationId(lobby, "BackToLobby");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var b in fromLobby ? new[] { lobby } : new[] { again, change }) buttons.Children.Add(b);
        var save = new ActionButton("Save replay") { FontSize = 18, Padding = new Thickness(22, 9, 22, 10), Margin = new Thickness(14, 0, 0, 0),
            ToolTip = "Keep this duel to watch it again. Your replays are on the start screen." };
        save.Click += (_, _) =>
        {
            if (SaveReplay is null) return;
            save.Content = SaveReplay();
            save.IsEnabled = false;
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(save, "SaveReplay");
        buttons.Children.Add(save);
        if (_report is not null)
        {
            var toggle = new ActionButton("Hide report") { FontSize = 18, Padding = new Thickness(22, 9, 22, 10), Margin = new Thickness(14, 0, 0, 0) };
            toggle.Click += (_, _) =>
            {
                bool show = _report.Visibility != Visibility.Visible;
                _report.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                toggle.Content = show ? "Hide report" : "Show report";
            };
            System.Windows.Automation.AutomationProperties.SetAutomationId(toggle, "ToggleReport");
            buttons.Children.Add(toggle);
        }
        var menu = PageParts.MenuButton();
        menu.FontSize = 18;
        menu.Padding = new Thickness(26, 9, 26, 10);
        menu.Margin = new Thickness(14, 0, 0, 0);
        buttons.Children.Add(menu);
        var bar = new Border
        {
            Background = Theme.FeltDeep, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(0, 1.5, 0, 0),
            Padding = new Thickness(16, 12, 16, 14), Child = buttons,
        };
        SceneBackdrop.ScaleWithWindow(bar, buttons);
        SetRow(bar, 2);
        Children.Add(bar);
    }

    /// <summary>[new look] The ring in the place of the duel, everything else on paper over it (drawings Battle 04 and Rest 07).</summary>
    private void LayNew(DuelStep.DuelOver result, string headline, bool fromLobby, string? note, bool tournament, BattleReport? report, ContentPack? pack, int side)
    {
        RowDefinitions.Clear();
        foreach (double part in new[] { 130.0, 820, 130 }) RowDefinitions.Add(new RowDefinition { Height = new GridLength(part, GridUnitType.Star) });
        var ring = new ColumnDefinition { Width = new GridLength(EndPages.RingBesideReport, GridUnitType.Star) };
        var beside = new ColumnDefinition();
        ColumnDefinitions.Add(ring);
        ColumnDefinitions.Add(beside);

        var view = Tableau(result);
        foreach (var w in view.Wizards.Where(w => !w.IsDefeated && WinningTeam(result) == w.Seat.Team)) _scene.SetPose(w.Seat, Pose.Cast);
        _scene.Show(view, side, Array.Empty<Seat>(), null);
        SceneBackdrop.HidePlates(_scene);
        SetRow(_scene, 1);
        Children.Add(_scene);
        var paper = new PaperHost();
        SetRowSpan(paper, 3);
        SetColumnSpan(paper, 2);
        Children.Add(paper);

        bool open = report is not null;
        string save = "Save replay";
        bool kept = false;
        void Again()
        {
            beside.Width = new GridLength(open ? Paper.W - EndPages.RingBesideReport : 0, GridUnitType.Star);
            _scene.WideInset = open ? 20 : 240;
            var boards = new List<EndBoard>();
            if (fromLobby) boards.Add(new("BackToLobby", tournament ? "Back to the tournament" : "Back to the lobby", Paper.Red, () => BackToLobby?.Invoke()));
            else
            {
                boards.Add(new("PlayAgain", "Play again", Paper.Red, () => PlayAgain?.Invoke()));
                boards.Add(new("ChangeWizards", "Change wizards", Paper.Blue, () => ChangeWizards?.Invoke()));
            }
            boards.Add(new("SaveReplay", save, Paper.Green, () =>
            {
                if (SaveReplay is null) return;
                (save, kept) = (SaveReplay(), true);
                Again();
            }, kept, "Keep this duel to watch it again. Your replays are on the start screen."));
            if (report is not null) boards.Add(new("ToggleReport", open ? "Hide report" : "Show report", Paper.Purple, () => { open = !open; Again(); }));
            boards.Add(new("Menu", "Menu", Paper.Red, () => PageParts.GoToMenu(this), Tip: "Back to the main screen. Esc does the same."));
            paper.Show(p => EndPages.Over(p, new EndPages.End(headline, Lines(result, note), WinningTeam(result) switch { 0 => 1, 1 => -1, _ => 0 }, view.Wizards, open ? report : null,
                id => pack?.AnySpell(id), view.Wizards.Max(w => w.Level), boards)));
            if (paper.Find(fromLobby ? "BackToLobby" : "PlayAgain") is Button first) first.IsDefault = true;
        }
        Again();
    }

    private static string[] Lines(DuelStep.DuelOver result, string? note)
    {
        string after = $"after {result.Rounds} {(result.Rounds == 1 ? "round" : "rounds")}";
        return new[]
        {
            result.Ending switch
            {
                DuelEnding.OtherSideLeft => $"The other side left {after}.",
                DuelEnding.ConnectionLost => "The connection was lost. This duel does not count.",
                DuelEnding.OutOfStep => "The computers did not agree about the duel. It does not count.",
                _ => after,
            },
            note ?? "",
        }.Where(l => l.Length > 0).ToArray();
    }

    /// <summary>The post-duel report (item 10a): one row per wizard both sides, with a line naming who did the most.</summary>
    private static FrameworkElement ReportPanel(BattleReport report)
    {
        var sp = new StackPanel { Margin = new Thickness(18, 12, 18, 12) };
        var heading = Theme.Label("Battle report", 24, Theme.Heading, Palette.Paper, bold: true);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        heading.Margin = new Thickness(0, 0, 0, 2);
        sp.Children.Add(heading);
        if (report.MostDamage is { } top && report.Wizards.FirstOrDefault(w => w.Seat == top) is { } best)
        {
            var most = Theme.Label($"{best.Name} did the most damage ({best.DamageDealt}).", 15, Theme.Body, Palette.Gold);
            most.HorizontalAlignment = HorizontalAlignment.Center;
            most.Margin = new Thickness(0, 0, 0, 8);
            sp.Children.Add(most);
        }

        var grid = new Grid();
        foreach (double w in new[] { 3.4, 1.0, 1.0, 1.0, 0.8, 0.8, 2.9 })      // room for a whole name with "(down)"
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        string[] headers = { "Wizard", "Dealt", "Taken", "Healed", "Casts", "KOs", "Biggest hit" };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int c = 0; c < headers.Length; c++)
        {
            var h = Theme.Label(headers[c], 14, Theme.Heading, "#cfe0d8", bold: true);
            h.Margin = new Thickness(6, 2, 6, 4);
            if (c > 0) h.HorizontalAlignment = HorizontalAlignment.Right;
            SetColumn(h, c);
            grid.Children.Add(h);
        }

        int r = 1;
        foreach (var w in report.Wizards.OrderBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position))
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 1, 6, 1) };
            var medal = SceneBackdrop.Medallion(w.SchoolId, 24);
            medal.Margin = new Thickness(0, 0, 7, 0);
            medal.VerticalAlignment = VerticalAlignment.Center;
            name.Children.Add(medal);
            var label = Theme.Label(w.Name + (w.Down ? " (down)" : ""), 14, Theme.Body, w.IsPlayer ? Palette.Gold : Palette.Paper, bold: w.IsPlayer);
            label.VerticalAlignment = VerticalAlignment.Center;
            name.Children.Add(label);
            SetRow(name, r); SetColumn(name, 0);
            grid.Children.Add(name);

            string hit = w.BiggestHit > 0 ? $"{w.BiggestHit} ({w.BiggestHitSpellName ?? w.BiggestHitSpell})" : "-";
            string[] cells = { w.DamageDealt.ToString(), w.DamageTaken.ToString(), w.Healing.ToString(), w.Casts.ToString(), w.Knockouts.ToString(), hit };
            for (int c = 0; c < cells.Length; c++)
            {
                var cell = Theme.Label(cells[c], 14, Theme.Body, Palette.Paper);
                cell.Margin = new Thickness(6, 1, 6, 1);
                cell.HorizontalAlignment = HorizontalAlignment.Right;
                cell.TextTrimming = TextTrimming.CharacterEllipsis;
                SetRow(cell, r); SetColumn(cell, c + 1);
                grid.Children.Add(cell);
            }
            r++;
        }
        sp.Children.Add(grid);

        // Final pass: a solid board, as in the Linux game; the duel showed through the numbers before.
        var panel = new StickerBorder
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 900, Margin = new Thickness(0, 10, 0, 10),
            Background = NewLook.On ? Theme.Brush(PaperLook.Paper) : Sketch.Felt, BorderBrush = Theme.Brush(Sketch.Rim), BorderThickness = new Thickness(2.4), CornerRadius = new CornerRadius(12),
        };
        panel.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = sp };
        System.Windows.Automation.AutomationProperties.SetAutomationId(panel, "BattleReport");
        var dim = new Border { Background = new SolidColorBrush(Color.FromArgb((byte)(NewLook.On ? 70 : 150), 0, 0, 0)), Child = panel, Padding = new Thickness(20) };
        return dim;
    }

    /// <summary>One side's wizards, each with its school mark, name and whether it is still standing.</summary>
    private static Border SidePanel(string heading, IEnumerable<WizardView> wizards, HorizontalAlignment side)
    {
        var panel = new StickerBorder();
        SceneBackdrop.StylePanel(panel, side);
        var sp = new StackPanel();
        var h = Theme.Label(heading, 16, Theme.Heading, Palette.Paper, bold: true);
        h.HorizontalAlignment = HorizontalAlignment.Center;
        h.Margin = new Thickness(0, 0, 0, 6);
        sp.Children.Add(h);
        foreach (var w in wizards.OrderBy(w => w.Seat.Position))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 3, 2, 3) };
            var medal = SceneBackdrop.Medallion(w.OwnSchoolId, 34);
            medal.Margin = new Thickness(0, 0, 9, 0);
            medal.VerticalAlignment = VerticalAlignment.Center;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 150 };
            words.Children.Add(Theme.Label(w.Name, 14, Theme.Heading, Palette.Paper, bold: true));
            words.Children.Add(Theme.Label(w.IsDefeated ? "Down" : "Still standing", 13, Theme.Body, "#cfe0d8"));
            row.Children.Add(medal);
            row.Children.Add(words);
            sp.Children.Add(row);
        }
        panel.Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top, Child = sp };     // 8 a side
        return panel;
    }

    private static int? WinningTeam(DuelStep.DuelOver r) => !r.Counts ? null : r.Fled ? 1 : r.Winner;

    /// <summary>The last view with the sides set for the picture: no minions, the losing side all down, the winning side standing (only
    /// those still alive; if none is, all of them), pips and effects cleared so the discs are quiet.</summary>
    private static DuelView Tableau(DuelStep.DuelOver r)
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
}
