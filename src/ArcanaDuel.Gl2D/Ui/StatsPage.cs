using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// One player's statistics, all worked out from their duels by <see cref="PlayerStats"/>: the Gl2D twin of the WPF <c>StatsPage</c>.
/// <para>Where the toolkit has no twin of what the WPF page uses: the name of the badge worn is upright (there is no italic), the numbers of a column sit at the right of a
/// cell of their own (there is no text alignment), and a name too long for its line is cut with dots by <see cref="Trimmed"/> (there is no text trimming).
/// Esc and the Menu board go to the main screen (<see cref="ScreenPage.MenuWanted"/>); a page shown alone closes on Esc.</para>
/// </summary>
public sealed class StatsPage : ScreenPage
{
    private const double PanelWidth = 396;
    private const int MaxLines = 10;

    private static readonly SolidColorBrush Clear = new(Color.FromArgb(0, 0, 0, 0));       // so the whole line takes the mouse, and shows its tip
    private static UiFonts? fallbackFonts;

    private readonly Dictionary<string, Spell> spells;

    /// <summary>Back to where the player came from.</summary>
    public event Action? Closed;

    private readonly StackPanel? habitLines;                // the words of the "What Hard knows about you" panel, one TextBlock per line

    /// <summary>The "Forget me" button of the "What Hard knows about you" panel; null when the page was made without a <see cref="HabitStore"/>.</summary>
    public ActionButton? ForgetButton { get; private set; }

    /// <summary>The lines now shown in the "What Hard knows about you" panel (empty without a <see cref="HabitStore"/>).</summary>
    public IReadOnlyList<string> HabitLines => known?.Invoke() ?? (habitLines is null ? Array.Empty<string>() : habitLines.Children.OfType<TextBlock>().Select(t => t.Text).ToArray());

    private Func<IReadOnlyList<string>>? known;            // [new look] what Hard knows, and which part of the page is open
    private int tab;

    /// <param name="habits">Hard's memory of this computer's players (Task 2.3): with it the page also says what Hard has learned of this player and lets them make it forget.</param>
    public StatsPage(Player player, IReadOnlyList<Spell> spells, HabitStore? habits = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(spells);
        this.spells = spells.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        if (NewLook.On)
        {
            if (habits is not null) known = () => HabitWords.Lines(habits.Find(player.Name));
            Lay(player, habits);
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
        head.Children.Add(PageParts.Text(player.Name, 28, Palette.Paper, bold: true));
        if (Badges.Worn(player) is { } badge)
        {
            var worn = PageParts.Text(badge.Name, 19, "#ffe7a6");
            worn.Margin = new Thickness(12, 8, 0, 0);
            head.Children.Add(worn);
        }
        var since = PageParts.Text($"playing since {Day(player.SinceUtc)}", 17);
        since.Margin = new Thickness(14, 10, 0, 0);
        head.Children.Add(since);
        Body.Children.Add(head);

        var stats = player.Stats;
        Element body;
        if (stats.All.Duels == 0)
        {
            body = PageParts.Text("No duels yet. Your first one shows up here as soon as it is over.", 22, Palette.Paper);
            var rogue = RoguelikePanel(player.Runs);      // no duels: the Roguelike panel is still there (runs are no duels)
            rogue.HorizontalAlignment = HorizontalAlignment.Center;
            rogue.Margin = new Thickness(0, 16, 0, 0);
            body = new StackPanel { Children = { body, rogue } };
        }
        else
        {
            var all = new StackPanel();
            all.Children.Add(Totals(stats, player.Tournaments ?? Array.Empty<TournamentRecord>()));
            var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var panel in Panels(player, stats)) wrap.Children.Add(panel);
            all.Children.Add(wrap);
            body = all;
        }
        if (habits is not null)
        {
            var (panel, board) = PageParts.Panel(HabitWords.Heading, PanelWidth);
            var lines = habitLines = new StackPanel();
            board.Children.Add(lines);
            void Show()
            {
                lines.Children.Clear();
                foreach (string line in HabitWords.Lines(habits.Find(player.Name)))
                {
                    var t = PageParts.Text(line, 15, Palette.Paper, bottom: 4);
                    t.TextWrapping = TextWrapping.Wrap;
                    lines.Children.Add(t);
                }
                lines.OwnerHost?.InvalidateLayout();
            }
            Show();
            ForgetButton = PageParts.Button(HabitWords.ForgetLabel, () => { habits.Forget(player.Name); Show(); });
            ForgetButton.Margin = new Thickness(0, 8, 0, 0);
            ForgetButton.HorizontalAlignment = HorizontalAlignment.Left;
            board.Children.Add(ForgetButton);
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            body = new StackPanel { Children = { body, panel } };
        }
        var scroll = PageParts.Scroll(body, stats.All.Duels == 0 ? VerticalAlignment.Center : VerticalAlignment.Top);
        Grid.SetRow(scroll, 1);
        Body.Children.Add(scroll);
    }

    /// <summary>The Back board.</summary>
    public ActionButton BackButton { get; private set; } = null!;

    protected override void Leave() => Closed?.Invoke();

    private readonly ListPlaces lists = new();

    private void Lay(Player player, HabitStore? habits)
    {
        Body.Children.Clear();
        if (habits is not null) ForgetButton = PageParts.Button(HabitWords.ForgetLabel, () => { habits.Forget(player.Name); Lay(player, habits); });
        Body.Children.Add(PaperView.Of(p => BookPages.Statistics(p, new(player, id => id is null ? null : spells.GetValueOrDefault(id), known?.Invoke(), ForgetButton),
            tab, open => { tab = open; lists.Clear(); Lay(player, habits); }, () => Closed?.Invoke()), out var made, lists));
        BackButton = made.Buttons["Back"];
        OwnerHost?.InvalidateLayout();
    }

    private static Element Totals(PlayerStats s, IReadOnlyList<TournamentRecord> tournaments)
    {
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
        void Tile(string number, string what, string? tip = null)
        {
            var n = PageParts.Text(number, 34, Palette.Paper, bold: true);
            var w = PageParts.Text(what, 15);
            n.HorizontalAlignment = w.HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(new Border
            {
                Child = new StackPanel { Children = { n, w } }, MinWidth = 118, Margin = new Thickness(6), Padding = new Thickness(14, 4, 14, 9),
                CornerRadius = new CornerRadius(12), Background = GlTheme.FeltDeep, ToolTip = tip,
            });
        }
        Tile(N(s.All.Duels), s.All.Duels == 1 ? "duel" : "duels");
        Tile(N(s.All.Won), "won");
        Tile(N(s.All.Lost), "lost", s.All.Fled > 0 ? $"{s.All.Fled} of them by fleeing" : null);
        Tile(N(s.All.Drawn), "drawn");
        Tile($"{s.All.WinPercent}%", "wins");
        Tile(N(s.Streak), "wins in a row now");
        Tile(N(s.BestStreak), "best row of wins");
        if (tournaments.Count > 0)
            Tile($"{N(tournaments.Count(t => t.Place == 1))} of {N(tournaments.Count)}", "tournaments won",
                $"With random wizards: {tournaments.Count(t => t is { Place: 1, RandomWizards: true })} of {tournaments.Count(t => t.RandomWizards)} won");
        return row;
    }

    private IEnumerable<Border> Panels(Player player, PlayerStats s)
    {
        // Every school, also one that was never played, always in the same place; the last line is all of them together.
        yield return Scores("Your schools", EverySchool(s.BySchool).Append(("", "All schools", s.All)));
        if (s.ByDeck.Count > 0) yield return Scores("Your decks", s.ByDeck.Select(d => (d.School, d.Deck, d.Score)), drawn: false);    // the names are long
        yield return Scores("Against schools", EverySchool(s.AgainstSchool));

        var (last, lastBody) = PageParts.Panel("Last duels", PanelWidth);
        foreach (var d in player.Duels.Reverse().Take(MaxLines)) lastBody.Children.Add(DuelLine(d));
        yield return last;

        if (s.AgainstPeople.Count > 0) yield return Scores("Against other players", s.AgainstPeople.Select(l => ("", l.Id, l.Score)));
        if (s.WithPeople.Count > 0) yield return Scores("Together with", s.WithPeople.Select(l => ("", l.Id, l.Score)));

        yield return Scores("Kinds of duels",
            s.ByOpponent.Select(o => ("", o.Kind switch { OpponentKind.Gentle => "Gentle computer", OpponentKind.Hard => "Hard computer", _ => "Other players" }, o.Score))
                .Concat(s.ByFormat.Select(f => ("", f.Format == DuelFormat.PvE ? "PvE" : "PvP", f.Score)))
                .Concat(s.BySize.Select(z => ("", $"{z.Size} a side", z.Score))));

        var (records, r) = PageParts.Panel("Records and totals", PanelWidth);
        if (s.BiggestHit is { } hit) r.Children.Add(Pair("Biggest hit", $"{N(hit.BiggestHit)} with {SpellName(hit.BiggestHitSpell)}"));
        if (s.FastestWin is { } fast) r.Children.Add(Pair("Quickest win", PageParts.Count(fast.Rounds, "round")));
        r.Children.Add(Pair("Damage done", N(s.DamageDealt)));
        r.Children.Add(Pair("Damage taken", N(s.DamageTaken)));
        r.Children.Add(Pair("Healing done", N(s.Healing)));
        r.Children.Add(Pair("Enemies brought down", N(s.Knockouts)));
        r.Children.Add(Pair("Times down", N(s.TimesDown)));
        r.Children.Add(Pair("Spells that landed", N(s.Casts)));
        r.Children.Add(Pair("Spells that fizzled", N(s.Fizzles)));
        r.Children.Add(Pair("Critical casts", N(s.Criticals)));
        r.Children.Add(Pair("Rounds played", N(s.Rounds)));
        yield return records;

        if (s.Spells.Count > 0)
        {
            var (favourite, b) = PageParts.Panel("Favourite spells", PanelWidth);
            foreach (var (id, casts) in s.Spells.Take(MaxLines))
                b.Children.Add(Line(this.spells.GetValueOrDefault(id)?.SchoolId ?? "", SpellName(id), PageParts.Count(casts, "cast")));
            yield return favourite;
        }

        yield return RoguelikePanel(player.Runs);
    }

    /// <summary>The "Roguelike" panel (item 14): what the player's finished runs, alone or with others, add up to, or "No runs yet.". The twin of the WPF page's.</summary>
    internal static Border RoguelikePanel(IReadOnlyList<RunRecord>? runs)
    {
        var (panel, body) = PageParts.Panel("Roguelike", PanelWidth);
        var s = RunHistoryStats.Of(runs);
        if (s.Runs == 0)
        {
            body.Children.Add(PageParts.Text("No runs yet.", 15, Palette.Paper, bottom: 4));
            return panel;
        }
        body.Children.Add(Pair("Runs finished", N(s.Runs)));
        body.Children.Add(Pair("Runs cleared", N(s.Cleared)));
        body.Children.Add(Pair("Best floor", N(s.BestFloor)));
        body.Children.Add(Pair("Best level", N(s.BestLevel)));
        foreach (var school in s.Schools.Take(MaxLines))
            body.Children.Add(Line(school.School, Palette.SchoolName(school.School), $"{PageParts.Count(school.Runs, "run")}, {school.Cleared} cleared"));
        return panel;
    }

    private string SpellName(string? id) => id is not null && spells.TryGetValue(id, out var s) ? s.FullName : "a card that is gone";

    /// <param name="drawn">With a column for draws; without it they are in the tooltip.</param>
    private static Border Scores(string heading, IEnumerable<(string School, string Name, Score Score)> lines, bool drawn = true)
    {
        var (panel, body) = PageParts.Panel(heading, PanelWidth);
        body.Children[0].Margin = new Thickness(0);
        body.Children.Add(Line("", "", Columns("Won", "Lost", drawn ? "Drawn" : null, "Wins")));
        foreach (var (school, name, score) in lines.Take(MaxLines + 1))
        {
            var line = Line(school, name, Columns(N(score.Won), N(score.Lost), drawn ? N(score.Drawn) : null, score.WinPercent is { } p ? $"{p}%" : ""));
            line.ToolTip = $"{name}: {PageParts.Count(score.Duels, "duel")}" + (!drawn && score.Drawn > 0 ? $", {score.Drawn} drawn" : "") + (score.Fled > 0 ? $", {score.Fled} lost by fleeing" : "");
            body.Children.Add(line);
        }
        return panel;
    }

    private static IEnumerable<(string School, string Name, Score Score)> EverySchool(IReadOnlyList<ScoreLine> played) =>
        Palette.SchoolOrder.Select(id => (id, Palette.SchoolName(id),
            played.FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase))?.Score ?? default));

    private static StackPanel Columns(string won, string lost, string? drawn, string wins)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (cell, width) in new[] { (won, 42), (lost, 42), (drawn, 54), (wins, 48) })
        {
            if (cell is null) continue;
            var t = PageParts.Text(cell, 15);
            t.TextWrapping = TextWrapping.NoWrap;
            t.HorizontalAlignment = HorizontalAlignment.Right;       // the numbers end at the right of the column
            row.Children.Add(new Border { Width = width, Child = t });
        }
        return row;
    }

    private static Element DuelLine(DuelRecord d)
    {
        string result = d.Result switch { DuelResult.Won => "Won", DuelResult.Lost => "Lost", DuelResult.Drawn => "Draw", _ => "Fled" };
        string who = d.PeopleAgainst.Count > 0 ? string.Join(", ", d.PeopleAgainst)
            : d.Against.Count == 1 ? $"{Palette.SchoolName(d.Against[0])}" : $"{d.Against.Count} wizards";
        var line = Line(d.School, $"{result} against {who}", PageParts.Count(d.Rounds, "round"));
        line.ToolTip = $"{d.WhenUtc.ToLocalTime().ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture)}. {d.SideSize} a side, "
            + $"{(d.Format == DuelFormat.PvE ? "PvE" : "PvP")}, against {string.Join(", ", d.Against.Select(Palette.SchoolName))}.";
        return line;
    }

    private static DockPanel Line(string schoolId, string name, string right)
    {
        var t = PageParts.Text(right, 15);
        t.TextWrapping = TextWrapping.NoWrap;
        return Line(schoolId, name, t);
    }

    private static DockPanel Line(string schoolId, string name, Element r)
    {
        var line = new DockPanel { Margin = new Thickness(0, 2, 0, 4), MinHeight = 26, Background = Clear };
        r.VerticalAlignment = VerticalAlignment.Center;
        r.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(r, Dock.Right);
        line.Children.Add(r);
        if (schoolId.Length > 0)
        {
            var mark = SceneBackdrop.Medallion(schoolId, 24);
            mark.Margin = new Thickness(0, 0, 9, 0);
            mark.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(mark, Dock.Left);
            line.Children.Add(mark);
        }
        var n = new Trimmed(name, 16, Palette.Paper, bold: true) { VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(n);
        return line;
    }

    private static Element Pair(string what, string number) => Line("", what, number);

    private static string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private static string Day(DateTime utc) => utc.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>One line of words that is cut with dots where it would run past its room (WPF <c>TextTrimming.CharacterEllipsis</c>).</summary>
    private sealed class Trimmed : Element
    {
        private readonly TextBlock words;
        private readonly string full;

        public Trimmed(string text, double size, string colour, bool bold)
        {
            full = text;
            words = PageParts.Text(text, size, colour, bold: bold);
            words.TextWrapping = TextWrapping.NoWrap;
            AddChild(words);
        }

        protected override Size MeasureOverride(Size available)
        {
            words.Text = full;
            if (!double.IsInfinity(available.Width) && Measured(full) > available.Width) words.Text = Cut(available.Width);
            words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return words.DesiredSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            words.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, finalSize.Width, finalSize.Height));
            return finalSize;
        }

        private double Measured(string s)
        {
            var fonts = OwnerHost?.Fonts ?? (fallbackFonts ??= UiFonts.Lato());
            return fonts.Atlas(true, words.FontSize).Measure(s, kern: true).Width;
        }

        /// <summary>The longest start of the words that fits with the dots after it.</summary>
        private string Cut(double room)
        {
            int low = 0, high = full.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (Measured(full[..mid].TrimEnd() + "…") <= room) low = mid; else high = mid - 1;
            }
            return full[..low].TrimEnd() + "…";
        }
    }
}
