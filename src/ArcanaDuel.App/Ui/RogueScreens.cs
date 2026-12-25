using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// A page of a roguelike run played with others (0.8.4.3, E9, P5b): a head, the local wizard and what they hold on the left, and a board on the right. It only DRAWS a
/// <see cref="RogueView"/> snapshot and passes the player's clicks on; every number on it comes from Play (the scoreboard, the offers, the roster), and none of the run's
/// multiplayer rules are decided here ("screens listen, they do not decide").
/// </summary>
internal sealed class RogueBoardPage : Grid
{
    /// <summary>The title of the head, and the line under it: what a test and a picture read.</summary>
    public string Title { get; }
    public string Lead { get; }
    /// <summary>[Task 7.1] The scrolled part of the right-hand board.</summary>
    internal ScrollViewer Scroll { get; }

    /// <summary>What draws the party list of this page again from a newer view; null = the page has none that can change by itself.</summary>
    internal Action<RogueView>? ShowParty { get; init; }

    /// <summary>[new look] The page as it was drawn (<see cref="RunOthers"/>, <see cref="RunStops"/>).</summary>
    public RogueBoardPage(string title, string lead, Action<Paper> fill, Action? escape = null, PageGround? ground = null)
    {
        (Title, Lead, _fill, Scroll) = (title, lead, fill, new ScrollViewer());
        LookPage.Lay(this, ground ?? PageGrounds.OfRun(title));
        Again();
        if (escape is not null) PageParts.LeaveOnEscape(this, escape);
    }

    private readonly Action<Paper>? _fill;
    private readonly ListPlaces _lists = new();
    private UIElement? _laid;

    /// <summary>[new look] Builds what is on the page once more.</summary>
    internal void Again()
    {
        if (_fill is null) return;
        var laid = PaperView.Of(_fill, _lists);
        bool keys = IsKeyboardFocusWithin;
        int at = _laid is null ? Children.Count : Children.IndexOf(_laid);          // over the ground, under what is open on the page
        if (_laid is not null) Children.Remove(_laid);
        Children.Insert(at, _laid = laid);
        if (keys) { Focusable = true; Focus(); }          // the button that had the keys is gone
    }

    public RogueBoardPage(string title, string lead, UIElement left, UIElement right, UIElement? actions = null, Action? escape = null, Action? back = null, UIElement? top = null, PageGround? ground = null)
    {
        (Title, Lead) = (title, lead);
        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var side = RunParts.Board(left, new Thickness(8, 4, 8, 4));
        SetColumn(side, 0);
        body.Children.Add(side);

        var dock = new DockPanel();
        var words = new StackPanel();
        words.Children.Add(PageParts.Text(title, 30, Palette.Paper, 4, bold: true).With(t => t.TextWrapping = TextWrapping.Wrap));
        words.Children.Add(RunParts.Words(lead, 18, PageParts.Quiet, 10));
        DockPanel.SetDock(words, Dock.Top);
        dock.Children.Add(words);
        if (top is not null) words.Children.Add(top);          // what stays in sight while the board is scrolled
        if (actions is not null)
        {
            DockPanel.SetDock(actions, Dock.Bottom);
            dock.Children.Add(actions);
        }
        dock.Children.Add(Scroll = new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        var board = RunParts.Board(dock, new Thickness(8, 4, 8, 4));
        SetColumn(board, 1);
        body.Children.Add(board);
        RunParts.Rows(this, RunParts.Head(title, back), body, ground ?? PageGrounds.OfRun(title));
        if (escape is not null) PageParts.LeaveOnEscape(this, escape);
    }
}

/// <summary>[F2/V7] What a co-op node page remembers between its redraws (it is built again from every new view): the gear and the pack this wizard has taken here, so a page redrawn after a take still says "Taken".
/// The window starts a fresh one for each stop on the road. [F3] It holds only the page's OWN choices (a tab, a tick, a combine pile, a campfire pick); every number on the page is the view's.</summary>
internal sealed class CoopNodeState : IStopChoices
{
    BazaarTab IStopChoices.Place => Tab;
    SellTab IStopChoices.Selling { get => SellTab; set => SellTab = value; }
    bool IStopChoices.Wear { get => Equip; set => EquipTouched = value; }
    CardDestination IStopChoices.CombineTo { get => CombineDest; set { CombineDest = value; PlaceChosen?.Invoke(value); } }
    CardDestination IStopChoices.PrizeTo { get => PackDest; set { PackDest = value; PlaceChosen?.Invoke(value); } }
    string? IStopChoices.Fire { get => CampChoice; set => CampChoice = value; }
    string? IStopChoices.TakenOf(string list, IReadOnlyList<string> pieces) => pieces.FirstOrDefault(Taken.Contains);
    void IStopChoices.Take(string list, string piece) => Taken.Add(piece);
    double IStopChoices.At { get => ScrolledTo; set => ScrolledTo = value; }
    ListPlaces IStopChoices.Lists { get; } = new();
    CardDestination IStopChoices.BoughtTo => BoughtTo;
    string? IStopChoices.PackKind { get => PackKind; set => PackKind = value; }

    internal HashSet<string> Taken { get; } = new(StringComparer.Ordinal);

    /// <summary>The place of the bazaar on show: the page's own choice, kept across its redraws, never sent.</summary>
    internal BazaarTab Tab { get; } = new();

    /// <summary>[F3/G19] The page's Equip tick as the wizard touched it (null = not touched, so it follows <see cref="EquipDefault"/>). On: a take of a chest or dungeon piece is sent as <see cref="Lobby.TakeGearEquipped"/>, off: <see cref="Lobby.TakeGear"/>.</summary>
    internal bool? EquipTouched { get; set; }

    /// <summary>[F3/G19] What the "Equip new gear" setting says (the window sets it); the tick starts as this.</summary>
    internal bool EquipDefault { get; set; } = true;

    internal bool Equip => EquipTouched ?? EquipDefault;

    /// <summary>[Task 7.1] The open tab of the sell list and how far the bazaar's board is scrolled: the page's own, kept across its redraws.</summary>
    internal SellTab SellTab { get; set; }
    internal double ScrolledTo { get; set; }

    /// <summary>[F3/G8] Where an upgrade of the next combine goes (the page's own pick, sent with the combine): starts at the place picked last (the window sets it), as in solo.</summary>
    internal CardDestination CombineDest { get; set; } = Runs.DefaultDestination(false);

    /// <summary>[task 7.8] Where a card bought at the bazaar goes: what "Add won cards to my deck" says (the window sets it), as in solo.</summary>
    internal CardDestination BoughtTo { get; set; } = Runs.DefaultDestination(false);

    /// <summary>[F3/G13] Where the dungeon prize's pack goes (the page's own pick, sent with the pack's take): starts at the place picked last (the window sets it), else the collection.</summary>
    internal CardDestination PackDest { get; set; } = Runs.DefaultDestination(false);

    /// <summary>[user 2026-12-22] Told each place the player picks for cards: the window remembers it for the next page.</summary>
    internal Action<CardDestination>? PlaceChosen { get; set; }

    /// <summary>[task 7.9] The kind of the dungeon prize's pack picked on the page: it may change until the prize is taken.</summary>
    internal string? PackKind { get; set; }

    /// <summary>[F3/G9] The campfire choice this wizard sent ("rest" / "fill" / "strengthen"), or null: Play takes one a campfire, so both buttons go off after it.</summary>
    internal string? CampChoice { get; set; }

    /// <summary>[task 7.7] What this wizard had taken here before their line was lost.</summary>
    internal void Remember(RogueView view)
    {
        Taken.UnionWith(view.Took);
        CampChoice = view.Took.FirstOrDefault(t => t is "rest" or "fill" or "strengthen");
    }
}

/// <summary>The pages and boards of a roguelike run in a lobby, built from a <see cref="RogueView"/> and the local player's lobby id.</summary>
internal static class RogueScreens
{
    // ---- small parts ----

    /// <summary>The name of a lobby id as the view knows it ("Somebody" if the roster has no such id).</summary>
    internal static string NameOf(RogueView view, int id) => view.Party.FirstOrDefault(m => m.Id == id)?.Name ?? "Somebody";

    private static Border Plate(UIElement child, bool mine, double opacity = 1) => new()
    {
        Child = child, Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 2, 0, 2), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Opacity = opacity,
        BorderBrush = Theme.Brush(mine ? Sketch.Rim : "#3a6e6f"), Background = Theme.Brush("#2f6162"),
    };

    // ---- [P1] who voted for which room (co-op) ----

    /// <summary>How tall one vote marker is with the gap under it: the map puts the voters of one room in lines of this height.</summary>
    internal const double VoteSlot = 34;

    /// <summary>A small wizard head, <paramref name="width"/> wide: the hat and face of the <see cref="WizardFigure"/> of the school, in the school's colour, cut from the figure's 100 x 160 frame
    /// (brim to brim, hat tip to beard: 64 x 84 of it).</summary>
    internal static FrameworkElement Portrait(string school, double width)
    {
        double k = width / 64;
        string colour = Palette.SchoolColour(school);
        var figure = new WizardFigure { Width = 100 * k, Height = 160 * k };
        figure.Set(school, colour, Facing.Away, Pose.Stand);
        Canvas.SetLeft(figure, -18 * k);
        Canvas.SetTop(figure, -4 * k);
        var crop = new Canvas { Width = width, Height = 84 * k, ClipToBounds = true, Background = Theme.Blend(colour, "#0e2426", 0.5) };
        crop.Children.Add(figure);
        return new Border { Child = crop, BorderThickness = new Thickness(1), BorderBrush = Theme.Brush(colour), CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>One voter of a room: their head and their name on a small plate. Mine is outlined in cream.</summary>
    internal static FrameworkElement VoteMarker(RogueMember who, bool mine)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Portrait(who.School, 17));
        row.Children.Add(PageParts.Text(who.Name, 12, mine ? Sketch.Letters : Palette.Paper, 0, bold: true).With(t =>
        {
            t.Margin = new Thickness(4, 0, 3, 0);
            t.MaxWidth = 72;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.TextWrapping = TextWrapping.NoWrap;
            t.VerticalAlignment = VerticalAlignment.Center;
        }));
        var plate = new Border
        {
            Child = row, Height = VoteSlot - 2, Margin = new Thickness(2, 0, 2, 2), Padding = new Thickness(1), CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left,
            BorderThickness = new Thickness(mine ? 2.5 : 1), BorderBrush = Theme.Brush(mine ? Sketch.Edge : "#3a6e6f"), Background = Theme.Brush("#173a3b"),
        };
        AutomationProperties.SetAutomationId(plate, $"Vote_{who.Id}");
        AutomationProperties.SetName(plate, who.Name + (mine ? " (you)" : ""));
        return plate;
    }

    /// <summary>The voters of the view, room by room (the room's node id to the party members who voted for it, in lobby order). A vote of somebody the party does not list is left out.</summary>
    internal static IEnumerable<(int Node, IReadOnlyList<RogueMember> Voters)> VotersByRoom(RogueView view) =>
        view.Votes.GroupBy(v => v.Value).OrderBy(g => g.Key)
            .Select(g => (g.Key, (IReadOnlyList<RogueMember>)g.OrderBy(v => v.Key).Select(v => view.Party.FirstOrDefault(m => m.Id == v.Key)).OfType<RogueMember>().ToList()))
            .Where(r => r.Item2.Count > 0);

    /// <summary>"The votes" for the page that waits once my vote is in: each room somebody voted for, with who voted for it. Null when nobody has voted.</summary>
    internal static FrameworkElement? VoteBoard(RogueView view, int myId, double width = 520)
    {
        var rooms = VotersByRoom(view).Where(r => view.Me.Map.Nodes.Any(n => n.Id == r.Node)).ToList();
        if (rooms.Count == 0) return null;
        var stack = new StackPanel { Width = width, Margin = new Thickness(0, 0, 0, 12) };       // as wide as the party under it
        stack.Children.Add(PageParts.Text("The votes", 17, Sketch.Letters, 4, bold: true));
        foreach (var (nodeId, voters) in rooms)
        {
            var node = view.Me.Map.Nodes.First(n => n.Id == nodeId);
            var line = new DockPanel();
            var picture = RunParts.Picture(node.Kind, view.Me.School, 34);
            picture.Margin = new Thickness(0, 0, 10, 0);
            picture.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(picture, Dock.Left);
            line.Children.Add(picture);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(PageParts.Text($"{RunParts.KindName(node.Kind)}, level {node.Level}", 15, Palette.Paper, 3, bold: true));
            var heads = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var who in voters) heads.Children.Add(VoteMarker(who, who.Id == myId).With(m => m.Margin = new Thickness(0, 0, 6, 2)));
            words.Children.Add(heads);
            line.Children.Add(words);
            var plate = Plate(line, voters.Any(v => v.Id == myId));
            AutomationProperties.SetAutomationId(plate, $"VoteRoom_{nodeId}");
            stack.Children.Add(plate);
        }
        return stack;
    }

    /// <summary>The wizard's block (level, health bar, gold) with the active boon under it, for the left board of a competitive page.</summary>
    internal static UIElement Me(RogueView view, bool withBoon = true)
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view)));
        if (withBoon && view.Mode == RoguelikeMode.Competitive) stack.Children.Add(BoonBanner(view.MyBoon).With(b => b.Margin = new Thickness(0, 14, 0, 0)));
        return stack;
    }

    /// <summary>The active boon (or "no boon") as a small board: its name in the colour of its kind and the line Play words it with. Shown in PvE, where it applies.</summary>
    internal static FrameworkElement BoonBanner(Boon? boon)
    {
        var stack = new StackPanel();
        stack.Children.Add(PageParts.Text("Your boon", 15, PageParts.Quiet, 2, bold: true));
        if (boon is null) stack.Children.Add(PageParts.Text("None until the next PvP round.", 15, PageParts.Quiet, 0).With(t => t.TextWrapping = TextWrapping.Wrap));
        else
        {
            stack.Children.Add(PageParts.Text(boon.Name, 20, boon.Kind == BoonKind.Good ? "#a6e3a0" : PageParts.Bad, 2, bold: true));
            stack.Children.Add(PageParts.Text(Boons.Describe(boon), 15, Palette.Paper, 0).With(t => t.TextWrapping = TextWrapping.Wrap));
            stack.Children.Add(PageParts.Text("Until the next PvP round, in your fights.", 13, PageParts.Quiet, 0).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 0); }));
        }
        var plate = Plate(stack, mine: false);
        AutomationProperties.SetAutomationId(plate, "ActiveBoon");
        AutomationProperties.SetName(plate, boon?.Name ?? "No boon");
        return plate;
    }

    /// <summary>The side board of a competitive run's map: the live scoreboard and the active boon under the wizard's numbers.</summary>
    internal static UIElement CompetitiveSide(RogueView view, int myId)
    {
        var stack = new StackPanel();
        stack.Children.Add(PageParts.Text("Scoreboard", 18, Sketch.Letters, 4, bold: true));
        stack.Children.Add(Scoreboard(view, myId, gate: false, compact: true));
        stack.Children.Add(BoonBanner(view.MyBoon).With(b => b.Margin = new Thickness(0, 10, 0, 14)));
        return stack;
    }

    /// <summary>The live scoreboard: one row a player, best first (<see cref="RunContest.FinalStandings"/>), with the points and what they come from. While the PvP round is gathering
    /// (<paramref name="gate"/>) each row also says who has arrived and who the round is still waiting on (E9-q5).</summary>
    internal static UIElement Scoreboard(RogueView view, int myId, bool gate, bool compact = false)
    {
        var stack = new StackPanel();
        var ordered = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed);
        for (int i = 0; i < ordered.Count; i++)
        {
            var (id, score) = ordered[i];
            var member = view.Party.FirstOrDefault(m => m.Id == id);
            var line = new DockPanel();
            var rank = PageParts.Text($"{i + 1}.", 18, PageParts.Quiet, 0).With(t => { t.Width = 30; t.VerticalAlignment = VerticalAlignment.Center; });
            DockPanel.SetDock(rank, Dock.Left);
            line.Children.Add(rank);
            var medal = SceneBackdrop.Medallion(member?.School, 32);
            medal.Margin = new Thickness(0, 0, 9, 0);
            medal.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(medal, Dock.Left);
            line.Children.Add(medal);
            var points = PageParts.Text($"{score.Total}", compact ? 20 : 26, Palette.Gold, 0, bold: true).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(10, 0, 4, 0); });
            DockPanel.SetDock(points, Dock.Right);
            line.Children.Add(points);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(PageParts.Text(member?.Name ?? "Somebody", 18, id == myId ? Sketch.Letters : Palette.Paper, 0, bold: true).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
            if (!compact) words.Children.Add(PageParts.Text(RunWords.BoardLine(view, id, score, gate), 13, gate && RunWords.AtGate(view, id) ? "#a6e3a0" : PageParts.Quiet, 0));
            line.Children.Add(words);
            var plate = Plate(line, id == myId, gate && view.Waiting.Contains(id) ? 0.78 : 1);
            AutomationProperties.SetAutomationId(plate, $"Score_{id}");
            AutomationProperties.SetName(plate, $"{member?.Name} {score.Total}");
            stack.Children.Add(plate);
        }
        return stack;
    }

    /// <summary>The party of a co-op run: one row a wizard with a health bar, the gold and, when it applies, "Knocked out" or "Left (the computer plays)". Mine is gold-lettered.</summary>
    internal static FrameworkElement Party(RogueView view, int myId, double width = 300)
    {
        var stack = new StackPanel { Width = width, Margin = new Thickness(0, 0, 0, 12) };
        stack.Children.Add(PageParts.Text("The party", 17, Sketch.Letters, 4, bold: true));
        foreach (var m in view.Party)
        {
            var line = new DockPanel();
            var medal = SceneBackdrop.Medallion(m.School, 30);
            medal.Margin = new Thickness(0, 0, 8, 0);
            medal.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(medal, Dock.Left);
            line.Children.Add(medal);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(PageParts.Text($"{m.Name}, level {m.Level}", 16, m.Id == myId ? Sketch.Letters : Palette.Paper, 0, bold: true).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
            double share = m.MaxHealth <= 0 ? 0 : Math.Clamp((double)m.Health / m.MaxHealth, 0, 1);
            var bar = new Grid { Height = 9, Margin = new Thickness(0, 2, 0, 2) };
            bar.Children.Add(new Border { Background = Theme.Brush(Palette.FeltDeep), CornerRadius = new CornerRadius(4) });
            bar.Children.Add(new Border { Background = Theme.Brush(m.Down ? "#8a4a4a" : "#5fae5a"), CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(0, (width - 60) * share) });
            if (NewLook.On) bar = RunParts.LookBar(width - 60, 11, share, m.Down ? PageGrounds.Down : PageGrounds.Health);
            words.Children.Add(bar);
            string state = m.Left ? "Left: the computer plays" : m.Down ? "Knocked out: back after the next win" : $"Health {m.Health} of {m.MaxHealth}\n{(m.MaxMana > 0 ? $"Mana {m.Mana} of {m.MaxMana}, " : "")}{m.Gold} gold";
            words.Children.Add(PageParts.Text(state, 12, m.Down ? PageParts.Bad : PageParts.Quiet, 0));
            line.Children.Add(words);
            var plate = Plate(line, m.Id == myId, m.Down || m.Left ? 0.8 : 1);
            AutomationProperties.SetAutomationId(plate, $"Member_{m.Id}");
            AutomationProperties.SetName(plate, m.Name + (m.Down ? " knocked out" : ""));
            stack.Children.Add(plate);
        }
        return stack;
    }

    // ---- competitive pages ----

    /// <summary>Waiting at a PvP round's gate (E9-q5), or for the duels and the boons of one: the live scoreboard and, while the round is still gathering, who has not arrived.</summary>
    internal static RogueBoardPage Wait(RogueView view, int myId, string title, string lead) => NewLook.On ? new(title, lead, p => RunOthers.Wait(p, view, myId, title, lead)) :
        new(title, lead, Me(view), Scoreboard(view, myId, gate: view.Contest == ContestPhase.Running && view.Waiting.Count > 0));

    /// <summary>[user 2026-12-21: "they can just spectate"] The page of somebody whose own run has ended while others still play: the PvP duels being fought now, each with its Watch button, over the live
    /// scoreboard. <paramref name="paid"/> are the lines of what the run paid, <paramref name="news"/> is how the duel watched last ended.</summary>
    internal static RogueBoardPage Spectator(RogueView view, int myId, Lobby lobby, LobbyState state, string title, string lead, IReadOnlyList<string> paid, string? news, Action leave)
    {
        if (NewLook.On) return new RogueBoardPage(title, lead, p => RunOthers.Spectator(p, view, myId, state.Live is { } live && !lobby.Me.InDuel ? live : Array.Empty<LiveDuel>(), id => lobby.Watch(id), title, lead, paid, news, leave), leave);
        var stack = new StackPanel();
        if (news is not null) stack.Children.Add(PageParts.Text(news, 17, Palette.Gold, 8).With(t => { t.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(t, "WatchNews"); }));
        if (LobbyPage.Watchable(lobby, state, double.NaN) is { } duels) stack.Children.Add(duels.With(d => d.Margin = new Thickness(3, 3, 3, 10)));
        else stack.Children.Add(PageParts.Text(RunBankText.NoDuels, 17, Palette.Paper, 10).With(t => { t.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(t, "NoDuels"); }));
        stack.Children.Add(PageParts.Text("Scoreboard", 18, Sketch.Letters, 4, bold: true));
        stack.Children.Add(Scoreboard(view, myId, gate: view.Contest == ContestPhase.Running && view.Waiting.Count > 0));
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view)));
        left.Children.Add(PaidLines(paid, competitive: true));
        return new RogueBoardPage(title, lead, left, stack, RunParts.Big("Leave the lobby", "SpectatorLeave", leave, primary: false), escape: leave);
    }

    /// <summary>What the ended run paid this player, in the words of a solo run; in a competitive run also that the PvP points are the scoreboard's.</summary>
    private static UIElement PaidLines(IReadOnlyList<string> paid, bool competitive)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        AutomationProperties.SetAutomationId(stack, "RunPaid");
        foreach (string line in paid) stack.Children.Add(RunParts.Words(line, 17, Palette.Gold, 4));
        if (competitive && paid.Count > 0) stack.Children.Add(RunParts.Words(RunBankText.BoardOnly, 14, PageParts.Quiet, 0));
        return stack;
    }

    /// <summary>The PvP round's boon award (E9): for each decision the local player owes — a pick for the opponent they choose for, a vote for the odd one out — three boons with a button each.
    /// A decision already made shows what is still being waited on. <paramref name="decide"/> gets (recipient, boon id, voting).</summary>
    internal static RogueBoardPage BoonAward(RogueView view, int myId, Action<int, string, bool> decide, Action? changeChoice = null, bool changing = false)
    {
        if (NewLook.On) return new RogueBoardPage("Boons for the round", view.Decisions.Count == 0 ? "The duels are done. Boons last until the next PvP round, in fights only." : "The duels are done. A boon helps or hurts until the next PvP round, in fights only.", p => RunOthers.BoonAward(p, view, decide, changeChoice, changing));
        var stack = new StackPanel();
        foreach (var d in view.Decisions)
        {
            string who = NameOf(view, d.Recipient);
            string head = d.Voting ? $"Vote for {who}'s boon" : $"Choose {who}'s boon";
            string why = d.Kind == BoonKind.Good ? $"{who} won their duel: a GOOD boon." : $"{who} lost their duel: a BAD boon.";
            bool shut = d.Made && !changing;                                  // [F2/V4] a made choice stays shut until Back opens it again
            string said = !d.Made ? why + (d.Voting ? " The most votes wins." : "")
                : changing ? "Your choice is in. Pick another boon to change it."
                : (d.Voting ? "Your vote is in. The most votes wins; a tie is settled by the run's seed." : "Your choice is in.") + (changeChoice is not null ? " Press Back to change it." : "");
            stack.Children.Add(PageParts.Text(head, 22, Palette.Paper, 2, bold: true));
            stack.Children.Add(PageParts.Text(said, 15, PageParts.Quiet, 8).With(t => t.TextWrapping = TextWrapping.Wrap));
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            foreach (var boon in d.Offers)
            {
                var card = new StackPanel { Width = 214 };
                card.Children.Add(PageParts.Text(boon.Name, 20, boon.Kind == BoonKind.Good ? "#a6e3a0" : PageParts.Bad, 2, bold: true));
                card.Children.Add(PageParts.Text(Boons.Describe(boon), 15, Palette.Paper, 8).With(t => { t.TextWrapping = TextWrapping.Wrap; t.MinHeight = 66; }));
                var button = PageParts.Button(boon.Id == d.Chosen ? "Your choice" : d.Voting ? "Vote" : "Give it", $"Boon_{d.Recipient}_{boon.Id}", () => decide(d.Recipient, boon.Id, d.Voting));
                button.SetReason(shut ? "Already chosen. Press Back to change it." : null);
                card.Children.Add(button);
                var plate = Plate(card, boon.Id == d.Chosen, shut && boon.Id != d.Chosen ? 0.6 : 1);
                plate.Margin = new Thickness(0, 0, 10, 10);
                row.Children.Add(plate);
            }
            stack.Children.Add(row);
        }
        bool owes = view.Decisions.Any(d => !d.Made);
        if (view.Decisions.Count == 0) stack.Children.Add(PageParts.Text("Nothing for you to choose this round. The others are choosing your boon.", 18, Palette.Paper, 8).With(t => t.TextWrapping = TextWrapping.Wrap));
        else if (!owes) stack.Children.Add(PageParts.Text("Waiting for the others to choose.", 18, Palette.Paper, 8));
        string lead = view.Decisions.Count == 0 ? "The duels are done. Boons last until the next PvP round, in fights only." : "The duels are done. A boon helps or hurts until the next PvP round, in fights only.";
        var left = new StackPanel();
        left.Children.Add(Me(view));
        // [F2/V4] Back (only once a choice is in, and not while changing it) opens the made choices again: the new pick travels as the old one did, and Play keeps the last one.
        return new RogueBoardPage("Boons for the round", lead, left, stack, back: view.Decisions.Any(d => d.Made) && !changing ? changeChoice : null);
    }

    /// <summary>The end of a competitive run: the standings (E9-q6), best first, the winner named. <paramref name="back"/> returns to the lobby.</summary>
    internal static RogueBoardPage Standings(RogueView view, int myId, Action back, IReadOnlyList<string>? paid = null)
    {
        var ordered = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed);
        string winner = ordered.Count > 0 ? NameOf(view, ordered[0].Id) : "";
        string lead = ordered.Count > 0 && ordered[0].Id == myId ? "You won the run!" : $"{winner} won the run.";
        if (NewLook.On) return new RogueBoardPage("Final standings", lead, p => RunOthers.Standings(p, view, myId, back, paid ?? Array.Empty<string>()), back);
        var stack = new StackPanel();
        stack.Children.Add(Scoreboard(view, myId, gate: false));
        stack.Children.Add(PageParts.Text("A fight is 1 point, a PvP win 3, a boss 5, a floor cleared 2. Ties go to the PvP points.", 14, PageParts.Quiet, 0).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 8, 0, 0); }));
        var go = RunParts.Big("Back to the lobby", "StandingsBack", back);
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view)));
        left.Children.Add(PaidLines(paid ?? Array.Empty<string>(), competitive: true));
        return new RogueBoardPage("Final standings", lead, left, stack, go, escape: back);
    }

    // ---- co-op pages ----

    /// <summary>A co-op page that only waits (the run is starting, a vote is in): the wizard on the left, the party on the right. [F2/V4] <paramref name="back"/>, when given, is the Back button (a vote in can be changed).</summary>
    internal static RogueBoardPage CoopWait(RogueView view, int myId, string title, string lead, Action? back = null, Action? drink = null, ContentPack? pack = null)
    {
        if (NewLook.On) return new RogueBoardPage(title, lead, p => RunOthers.WaitTogether(p, view, myId, title, lead, back, drink, pack));
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view), drink is null ? null : RunParts.Potion(view.Me, pack, drink)));
        UIElement right = Party(view, myId, 520);
        if (VoteBoard(view, myId) is { } votes) right = new StackPanel { Children = { votes, right } };      // [P1] my vote is in: who voted for which room, so far
        return new RogueBoardPage(title, lead, left, right, back: back);
    }

    /// <summary>The end of a co-op run: cleared or fallen, with the party as it ended. The view of a fallen party is still that from before its last fight: nobody has any health left.</summary>
    internal static RogueBoardPage CoopOver(RogueView view, int myId, Action back, IReadOnlyList<string>? paid = null)
    {
        if (view.Fell) view = view with { Me = view.Me with { Health = 0 }, Party = view.Party.Select(m => m with { Health = 0, Down = false }).ToArray() };
        if (NewLook.On) return new RogueBoardPage(view.Cleared ? "Floor cleared" : "The run is over", RunBankText.EndTogether(view), p => RunOthers.OverTogether(p, view, myId, back, paid ?? Array.Empty<string>()), back);
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view)));
        left.Children.Add(PaidLines(paid ?? Array.Empty<string>(), competitive: false));
        return new RogueBoardPage(view.Cleared ? "Floor cleared" : "The run is over", RunBankText.EndTogether(view), left, Party(view, myId, 520), RunParts.Big("Back to the lobby", "CoopOverBack", back), escape: back);
    }

    /// <summary>The Take button of one piece of a chest or a dungeon list. A piece taken reads "Taken", the others of its list go off (a chest gives one piece, a dungeon one for each list). The button changes at once
    /// on the click (the piece is in <paramref name="ui"/>) and again each time the page is built from a newer view, so the player sees the take without waiting for the lobby. [F3/G19] With the Equip tick on
    /// the take is sent as <see cref="Lobby.TakeGearEquipped"/> (Play puts the piece on when it can), else as <see cref="Lobby.TakeGear"/> (to the bag).</summary>
    private static ActionButton TakeButton(string id, IReadOnlyList<string> list, CoopNodeState ui, Lobby lobby, List<Action> marks)
    {
        var take = PageParts.Button("Take", $"TakeGear_{id}", () =>
        {
            ui.Taken.Add(id);
            if (ui.Equip) lobby.TakeGearEquipped(id); else lobby.TakeGear(id);
            foreach (var mark in marks) mark();
        });
        take.FontSize = 15;
        take.Padding = new Thickness(14, 3, 14, 4);
        void Mark()
        {
            bool mine = ui.Taken.Contains(id);
            take.Content = mine ? "Taken" : "Take";
            take.SetReason(!list.Any(ui.Taken.Contains) ? null : mine ? "You took this one." : "You took another piece from this list.");
        }
        marks.Add(Mark);
        Mark();
        return take;
    }

    /// <summary>[F3/G13] The three-way "where it goes" of the dungeon prize's cards (Collection only / Main deck / Treasure), as the reward pages show it: the pick is kept in the page's state and sent with the prize.</summary>
    private static StackPanel PackDestRow(CoopNodeState ui, Action changed)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(PageParts.Text("Where the cards go:", 16, PageParts.Quiet, 4, bold: true));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var piles = new List<(CardDestination Dest, ActionButton Button)>();
        foreach (var (dest, label, id) in new[]
        {
            (CardDestination.Collection, "Collection only", "PackDest_Collection"),
            (CardDestination.MainDeck, "Main deck", "PackDest_MainDeck"),
            (CardDestination.Treasure, "Treasure", "PackDest_Treasure"),
        })
        {
            var captured = dest;
            var b = PageParts.Button(label, id, () => { ui.PackDest = captured; ui.PlaceChosen?.Invoke(captured); foreach (var (d, pb) in piles) pb.Picked = d == captured; changed(); });
            b.Margin = new Thickness(0, 0, 8, 0);
            b.Picked = dest == ui.PackDest;
            piles.Add((dest, b));
            row.Children.Add(b);
        }
        panel.Children.Add(row);
        return panel;
    }

    /// <summary>[F3/G19] The Equip tick of a chest or dungeon page: solo's own tick, kept in the page's state.</summary>
    private static CheckBox EquipBox(CoopNodeState ui) => RunParts.EquipTick(ui.Equip, on => ui.EquipTouched = on).With(b => b.Margin = new Thickness(0, 0, 0, 8));

    /// <summary>[F3/G8] The combine board of a bazaar or a campfire, as solo draws it, always shown: its heading and one line saying what combining is, then the three-way pile and one line for each upgrade the wizard's run
    /// can make (Play's <see cref="Bazaar.CombineOptions"/>; each shows the upgrade card on hover), or, when there is none, a line saying there are no three copies yet and nothing to press.
    /// A line's Combine is <see cref="Lobby.Combine"/> with the pile picked here.</summary>
    private static StackPanel CombinePanel(RogueView view, ContentPack pack, Lobby lobby, CoopNodeState ui)
    {
        var options = Bazaar.CombineOptions(view.Me, pack);
        var panel = new StackPanel();
        panel.Children.Add(PageParts.Text("Combine cards (free)", 19, Palette.Paper, 4, bold: true));
        panel.Children.Add(RunParts.Words($"{Bazaar.CombineCopies} copies of the same card (A) combine into its B or C version.", 14, PageParts.Quiet, 4));
        if (view.NodeKind == EventKind.Campfire && view.Said.Length > 0) panel.Children.Add(RunParts.Words(view.Said, 15, Palette.Gold, 4).With(t => AutomationProperties.SetAutomationId(t, "CombineNote")));          // [task 7.8] a bazaar says it at its top
        if (options.Count == 0)
        {
            panel.Children.Add(RunParts.Words($"You have no {Bazaar.CombineCopies} copies yet.", 15, PageParts.Quiet, 0));
            return panel;
        }
        var dests = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        var piles = new List<(CardDestination Dest, ActionButton Button)>();
        foreach (var (dest, label, id) in new[]
        {
            (CardDestination.Collection, "Collection", "CombineDest_Collection"),
            (CardDestination.MainDeck, "Main deck", "CombineDest_MainDeck"),
            (CardDestination.Treasure, "Treasure", "CombineDest_Treasure"),
        })
        {
            var captured = dest;
            var b = PageParts.Button(label, id, () => { ui.CombineDest = captured; ui.PlaceChosen?.Invoke(captured); foreach (var (d, pb) in piles) pb.Picked = d == captured; });
            b.FontSize = 13;
            b.Padding = new Thickness(6, 1, 6, 2);
            b.Margin = new Thickness(0, 0, 4, 0);
            b.Picked = dest == ui.CombineDest;
            piles.Add((dest, b));
            dests.Children.Add(b);
        }
        panel.Children.Add(dests);
        foreach (var option in options)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            string upgrade = option.Upgrade.Id;
            var btn = PageParts.Button("Combine", $"Combine_{upgrade}", () => lobby.Combine(upgrade, ui.CombineDest));
            btn.FontSize = 15;
            btn.Padding = new Thickness(10, 3, 10, 4);
            DockPanel.SetDock(btn, Dock.Right);
            line.Children.Add(btn);
            line.Children.Add(PageParts.Text(option.Upgrade.FullName, 16, Palette.Paper).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
            CardBrowser.ShowCardOnHover(line, option.Upgrade, view.Me.Level);          // the card you will get, whole, while the mouse rests on the line
            panel.Children.Add(line);
        }
        return panel;
    }

    /// <summary>[F3/G6] The sell list of a bazaar (<see cref="RunEventPage.SellTabs"/>, task 7.1): every sale is a call on the lobby.</summary>
    private static ContentControl SellPanel(RogueView view, ContentPack pack, Lobby lobby, CoopNodeState ui)
    {
        var run = view.Me;
        var tabs = new ContentControl { Focusable = false };
        bool Yes(string question) => Sketch.Ask(Window.GetWindow(tabs), "Sell", question, "Sell", "Keep it");
        void Draw() => tabs.Content = RunEventPage.SellTabs(run, pack, ui.SellTab, tab => { ui.SellTab = tab; Draw(); },
            spell =>
            {
                var from = ui.SellTab;
                if (!SellList.AsksFirst(from) || Yes(SellList.Question(run, pack, spell))) lobby.SellSpell(spell.Id, from);
            },
            piece => lobby.SellGear(piece.Id),
            piece => { if (Yes(SellList.WornQuestion(piece))) lobby.SellWorn(piece.Id, ui.Equip); });
        Draw();
        return tabs;
    }

    /// <summary>One choice of the fire as a board (solo's own look): its name, what it does in words and, when Play can say it, the numbers, and its button under them.</summary>
    private static StickerBorder FireOption(string name, string does, string? numbers, ActionButton button)
    {
        var stack = new StackPanel();
        stack.Children.Add(PageParts.Text(name, 24, Palette.Paper, 4, bold: true));
        stack.Children.Add(RunParts.Words(does, 17, Palette.Paper, 6));
        if (numbers is not null) stack.Children.Add(RunParts.Words(numbers, 18, Palette.Gold, 8).With(t => t.FontWeight = FontWeights.Bold));
        button.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(button);
        return new StickerBorder
        {
            Child = stack, Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 10, 8), CornerRadius = new CornerRadius(12),
            Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
    }

    /// <summary>[task 7.9] The page before a fight of a question mark or a dungeon: who waits, who stands beside you and what a dungeon gives, as in a solo run. The fight begins when everybody pressed Fight.</summary>
    internal static RogueBoardPage CoopFight(RogueView view, int myId, Lobby lobby, ContentPack pack)
    {
        var ahead = view.Ahead!;
        var (title, lead) = RunWords.Before(ahead);
        if (NewLook.On) return new RogueBoardPage(title, lead, p => RunStops.Fight(p, view, myId, lobby, pack));
        var stack = new StackPanel();
        if (ahead.DungeonFight > 0)
        {
            var steps = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            for (int n = 1; n <= RunCoop.DungeonFightCount; n++)
            {
                bool now = n == ahead.DungeonFight, done = n < ahead.DungeonFight;
                steps.Children.Add(new StickerBorder
                {
                    Child = PageParts.Text($"{n}. {RunWords.DungeonFightNames[n - 1]}{(done ? " (won)" : "")}", 17, now ? Palette.Gold : done ? PageParts.Quiet : Palette.Paper, 0, bold: now),
                    Padding = new Thickness(14, 6, 14, 7), Margin = new Thickness(0, 0, 10, 0), CornerRadius = new CornerRadius(9),
                    Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, now ? 0.55 : 0.9), BorderBrush = Theme.Brush(now ? Sketch.Rim : Sketch.RimDull), BorderThickness = new Thickness(now ? 3 : 2),
                });
            }
            stack.Children.Add(steps);
        }
        stack.Children.Add(RunParts.Seats(view.Me, RunFoes.Beside(view, myId, pack), RunFoes.Foes(ahead.Fight, pack), soloWidth: 236));
        if (ahead.DungeonFight > 0) stack.Children.Add(RunParts.Words(RunWords.DungeonPrize, 16, PageParts.Quiet, 0).With(t => t.Margin = new Thickness(0, 6, 0, 4)));
        bool ready = view.Done.Contains(myId);
        var fight = RunParts.Big(ready ? "Waiting for the party..." : "Fight", "EventFight", lobby.LeaveNode);
        fight.SetReason(ready ? $"You are ready. Still to come: {string.Join(", ", view.WaitingFor)}." : null);
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view), RunParts.Potion(view.Me, pack, lobby.DrinkPotion)));
        left.Children.Add(Party(view, myId, 292).With(p => p.Margin = new Thickness(0, 14, 0, 0)));
        return new RogueBoardPage(title, lead, left, stack, fight);
    }

    /// <summary>[task 7.9] The cards of a dungeon's prize, as in a solo run: the school spell, and the pack of the kind picked, which may change until "Take the prize" sends both.</summary>
    private static StackPanel PrizeCards(RogueView view, DungeonReward prize, ContentPack pack, CoopNodeState ui, bool taken, Action changed)
    {
        var box = new StackPanel();
        var cards = new WrapPanel();
        var why = RunParts.Words("", 15, Palette.Gold, 0).With(t => AutomationProperties.SetAutomationId(t, "DungeonWhyNote"));
        var kinds = new List<(string Kind, ActionButton Button)>();
        void Draw()
        {
            var given = ui.PackKind is { } kind ? prize.CardsFor(kind) : prize.SchoolSpell is { } own ? new[] { own } : Array.Empty<ArcanaDuel.Core.Spell>();
            cards.Children.Clear();
            foreach (var card in given) cards.Children.Add(RunParts.Card(card, view.Me.Level, 0.65));
            var stays = taken ? Array.Empty<string>() : given.Select(c => (Card: c, Why: Runs.WhyStays(view.Me, c, ui.PackDest, pack))).Where(x => x.Why is not null).Select(x => $"{x.Card.Name}: {x.Why}").Distinct().ToArray();
            why.Text = stays.Length > 0 ? $"Stays in your collection: {string.Join(" ", stays)}" : "";
            foreach (var (k, b) in kinds)
            {
                b.Picked = k == ui.PackKind;
                b.SetReason(taken ? k == ui.PackKind ? "You took this pack." : "You took another pack." : null);
            }
            changed();
        }
        if (prize.Packs.Count > 0)
        {
            box.Children.Add(PageParts.Text("Pick one kind of pack: you keep all of its cards.", 17, Palette.Gold, 4, bold: true));
            var row = new WrapPanel();
            foreach (var option in prize.Packs)
            {
                string kind = option.Kind;
                var b = PageParts.Button(option.Name, $"Pack_{kind}", () => { ui.PackKind = kind; Draw(); });
                b.Margin = new Thickness(0, 0, 8, 4);
                kinds.Add((kind, b));
                row.Children.Add(b);
            }
            box.Children.Add(row);
        }
        box.Children.Add(cards);
        if (!taken && (prize.Packs.Count > 0 || prize.SchoolSpell is not null)) box.Children.Add(PackDestRow(ui, Draw));
        box.Children.Add(why);
        Draw();
        return box;
    }

    /// <summary>A non-fight node of a co-op run (<see cref="RoguePhase.AtNode"/>, W8): each player shops, picks or reads on their OWN run and then presses Move on; the party goes on when
    /// every wizard has. Every button is a call on the lobby, so the choice travels and applies on every computer. <paramref name="ui"/> is what the page remembers between its redraws (the gear taken here).
    /// [F3] <paramref name="editDeck"/> is the window's deck editor (the bazaar's Edit deck asks for it; the edited deck is sent with <see cref="Lobby.EditDeck"/>).</summary>
    internal static RogueBoardPage CoopNode(RogueView view, int myId, Lobby lobby, ContentPack pack, CoopNodeState? ui = null, Action? editDeck = null)
    {
        ui ??= new CoopNodeState();
        if (NewLook.On)
        {
            RogueBoardPage? shown = null;
            var stop = new Stop(view, myId, lobby, pack, ui, (title, question, yes, answered) => answered(Sketch.Ask(Window.GetWindow(shown!), title, question, yes, "Keep it")), () => shown?.Again(), editDeck);
            string name = view.Story is { } told && view.NodeKind == EventKind.Mystery ? told.Title : RunParts.KindName(view.NodeKind ?? EventKind.Campfire);
            shown = new RogueBoardPage(name, "", p => RunStops.Page(p, stop), ground: PageGrounds.OfRun(view.Story is not null && view.NodeKind == EventKind.Mystery ? "Mystery: a story" : name))
            {
                ShowParty = newer => { stop.Now = newer; shown?.Again(); },
            };
            return shown;
        }
        var marks = new List<Action>();
        var stack = new StackPanel();
        var kind = view.NodeKind ?? EventKind.Campfire;
        string title = RunParts.KindName(kind);
        string lead;
        bool iAmDone = view.Done.Contains(myId);
        ActionButton? take = null;            // [task 7.9] a dungeon's "Take the prize", in the place of Move on until it is taken
        UIElement? top = null;                // the bazaar's boards, which do not scroll away
        RogueBoardPage? page = null;
        var levelUps = RunPools.Of(pack)?.LevelUps ?? LevelUps.BuiltIn;
        switch (kind)
        {
            case EventKind.Bazaar when view.Shop is { } shop:
                lead = $"Shop on your own gold ({view.Me.Gold}). Each wizard has their own shelves.";
                // The same places as alone (BazaarTab). The one on show is only the page's own: it changes nothing in the run, so it does not travel.
                // [F3/G4] A spell tile's Buy is wired to its OWN tab and place in the list (Lobby.BuySpell(tab, index)), so a card on two tabs at two prices charges the one clicked; the same words are its HelpText.
                ActionButton BuyCard(BazaarOffer offer, string tab, int index, out StackPanel column)
                {
                    // [F2/V8] The card itself, as the solo bazaar shows it: every word of the spell is on it.
                    column = new StackPanel { Margin = new Thickness(2, 0, 2, 4) };
                    column.Children.Add(RunParts.Card(offer.Spell, view.Me.Level, 0.65));
                    var buy = PageParts.Button($"Buy {offer.Price}", $"Buy_{offer.Spell.Id}", () => lobby.BuySpell(tab, index, ui.BoughtTo));
                    AutomationProperties.SetHelpText(buy, $"{tab}:{index}");
                    buy.HorizontalAlignment = HorizontalAlignment.Center;
                    buy.SetReason(view.Me.Gold < offer.Price ? $"It costs {offer.Price} gold." : null);
                    column.Children.Add(buy);
                    return buy;
                }
                WrapPanel Shelf(IReadOnlyList<BazaarOffer> offers, string name, string tab)
                {
                    var shelf = new WrapPanel();
                    AutomationProperties.SetAutomationId(shelf, $"BazaarShelf_{name}");
                    for (int i = 0; i < offers.Count; i++) { BuyCard(offers[i], tab, i, out var column); shelf.Children.Add(column); }
                    if (offers.Count == 0) shelf.Children.Add(PageParts.Text("The shelves are empty.", 17, PageParts.Quiet, 0));
                    return shelf;
                }
                // [task 7.8] With the tick on the piece is worn at once; one that takes a worn piece off asks first, as in solo.
                void Buy(string id)
                {
                    if (!ui.Equip) { lobby.BuyGear(id); return; }
                    var replace = Bazaar.WouldReplace(view.Me, shop, pack, id, equip: true);
                    lobby.BuyGearEquipped(id, replace is not null && Sketch.Ask(Window.GetWindow(stack), "Replace your gear", replace.Question, "Sell it", "Keep it"));
                }
                // [F3/G2] One piece for sale: its tile with a Buy at the stock's own price (Lobby.BuyGear) and its stats on hover; a discount piece says what it was.
                UIElement GearOffer(string id, int price, double width, int? was = null)
                {
                    var piece = pack.GearById(id);
                    var buy = PageParts.Button($"Buy {price}", $"BazaarBuyGear_{id}", () => Buy(id));
                    buy.FontSize = 15;
                    buy.Padding = new Thickness(14, 3, 14, 4);
                    buy.SetReason(view.Me.Gold >= price ? null : $"It costs {price} gold.");
                    var tile = RunParts.GearTile(piece, pack, buy, lines: 1, width: width);
                    RunParts.GearTip(tile, piece, pack, RunGear.WornFor(view.Me, pack, piece));
                    if (was is not int full) return tile;
                    var column = new StackPanel { Width = width + 8 };
                    column.Children.Add(tile);
                    column.Children.Add(RunParts.Words($"Was {full}, now {price}", 14, Palette.Gold, 0).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; AutomationProperties.SetAutomationId(t, $"BazaarWas_{id}"); }));
                    return column;
                }
                StackPanel GearShelf()
                {
                    var gear = new StackPanel();
                    AutomationProperties.SetAutomationId(gear, "BazaarGearShelf");
                    if (shop.GearOffers.Count > 0) gear.Children.Add(EquipBox(ui));
                    int PriceOf(string id) => shop.GearOffers.FirstOrDefault(o => o.Id == id)?.Price ?? RunGear.Price(pack.GearById(id));
                    foreach (var (name, ids) in new[] { ("BazaarGearRow1", shop.GearRow1), ("BazaarGearRow2", shop.GearRow2) })
                    {
                        if (ids.Count == 0) continue;
                        var row = new WrapPanel();
                        AutomationProperties.SetAutomationId(row, name);
                        foreach (var id in ids) row.Children.Add(GearOffer(id, PriceOf(id), 196));
                        gear.Children.Add(row);
                    }
                    if (shop.GearDiscount.Count > 0)
                    {
                        gear.Children.Add(PageParts.Text("Discount", 17, Palette.Paper, 0, bold: true).With(t => { t.Margin = new Thickness(0, 8, 0, 0); AutomationProperties.SetAutomationId(t, "BazaarDiscountHead"); }));
                        var sale = new WrapPanel();
                        AutomationProperties.SetAutomationId(sale, "BazaarGearDiscount");
                        foreach (var one in shop.GearDiscount) sale.Children.Add(GearOffer(one.Id, one.Price, 196, RunGear.Price(pack.GearById(one.Id))));
                        gear.Children.Add(sale);
                    }
                    if (shop.GearOffers.Count == 0) gear.Children.Add(PageParts.Text("No gear on the shelves.", 16, PageParts.Quiet, 0));
                    return gear;
                }
                ui.Tab.See(shop);
                var boards = new ContentControl { Focusable = false };
                void Fill()
                {
                    boards.Content = BazaarParts.Tabs(ui.Tab, stash: true, cards: true, name => { if (ui.Tab.Choose(name)) { page?.Scroll.ScrollToTop(); Fill(); } }, narrow: true);
                    stack.Children.Clear();
                    switch (ui.Tab.Place)
                    {
                        case BazaarPlace.Cards:
                            stack.Children.Add(!ui.Tab.HasLists ? Shelf(shop.Spells, "Flat", "flat") : ui.Tab.List switch
                            {
                                "Universal" => Shelf(shop.UniversalSpells, "Universal", "universal"),
                                "Other" => Shelf(shop.OtherSpells, "Other", "other"),
                                _ => Shelf(shop.SchoolSpells, "School", "school"),
                            });
                            stack.Children.Add(PageParts.Button("Edit deck", "BazaarEditDeck", () => editDeck?.Invoke()).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); }));
                            stack.Children.Add(CombinePanel(view, pack, lobby, ui).With(c => c.Margin = new Thickness(0, 10, 0, 0)));
                            break;
                        case BazaarPlace.Potions: stack.Children.Add(BazaarParts.Potions(view.Me, lobby.FillBottle)); break;
                        case BazaarPlace.Sell: stack.Children.Add(SellPanel(view, pack, lobby, ui)); break;
                        case BazaarPlace.Stash: stack.Children.Add(RunEventPage.StashPanel(view.Me, view.StashedBefore, lobby.PutInStash, lobby.TakeBackStash)); break;
                        default: stack.Children.Add(GearShelf()); break;
                    }
                }
                Fill();
                // [F3/G5] The reroll, whose price is Play's for the count the VIEW carries (the page counts nothing).
                int rerollPrice = Bazaar.RerollPrice(view.Rerolls);
                var reroll = PageParts.Button($"Reroll the shelves ({rerollPrice} gold)", "RerollShelves", () => lobby.RerollShop());
                reroll.SetReason(view.Me.Gold >= rerollPrice ? null : $"A reroll costs {rerollPrice} gold and you have {view.Me.Gold}.");
                reroll.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(reroll, Dock.Right);
                var line = new DockPanel();
                line.Children.Add(reroll);
                line.Children.Add(boards);
                var over = new StackPanel();
                over.Children.Add(RunParts.Words(view.Said, 17, PageParts.Quiet, 4).With(t => AutomationProperties.SetAutomationId(t, "BazaarNote")));          // [task 7.8] what the last deal here was
                over.Children.Add(line);
                top = over;
                break;
            case EventKind.Treasure when view.Chest is { } chest:
                string gains = $"You gain {RunEvents.ChestXp(view.Node!.Level)} XP.{RunWords.ChestReach(chest.Step, levelUps)}";
                lead = chest.GearPicks.Count == 0 ? $"The chest is empty: there was no gear for you at this level. {gains}" : $"The chest holds gear. Take one piece. {gains}";
                var tiles = new WrapPanel();
                foreach (string id in chest.GearPicks)
                {
                    var piece = pack.GearById(id);
                    var tile = RunParts.GearTile(piece, pack, TakeButton(id, chest.GearPicks, ui, lobby, marks), lines: 5, width: 215);
                    RunParts.GearTip(tile, piece, pack, RunGear.WornFor(view.Me, pack, piece));                       // [F2/V8] every stat while the mouse rests on the tile, as the solo chest does
                    tiles.Children.Add(tile);
                }
                if (chest.GearPicks.Count > 0) stack.Children.Add(EquipBox(ui));
                stack.Children.Add(tiles);
                break;
            case EventKind.Mystery when view.Story is { } story:
                lead = story.Intro;
                title = story.Title;
                if (view.StoryTaken is { } told)
                {
                    var picked = story.Choices.Where((_, i) => view.Took.Contains(RogueView.StoryTook + i)).FirstOrDefault();
                    if (picked is not null) stack.Children.Add(PageParts.Text(picked.Label, 22, Palette.Gold, 10, bold: true).With(t => t.TextWrapping = TextWrapping.Wrap));
                    stack.Children.Add(PageParts.Text(told.Words, 18, Palette.Paper, 10).With(t => t.TextWrapping = TextWrapping.Wrap));
                    if (picked is not null) stack.Children.Add(PageParts.Text($"Reward: {picked.Reward.Name}", 20, Palette.Gold, 8, bold: true).With(t => AutomationProperties.SetAutomationId(t, "StoryReward")));
                }
                else
                {
                    stack.Children.Add(PageParts.Text("What do you do?", 21, Palette.Paper, 6, bold: true));
                    for (int i = 0; i < story.Choices.Count; i++)
                    {
                        int choice = i;
                        stack.Children.Add(PageParts.Button(story.Choices[i].Label, $"Story_{i}", () => lobby.ChooseStory(choice)).With(b => b.Margin = new Thickness(0, 0, 0, 8)));
                    }
                    stack.Children.Add(PageParts.Text(RunWords.StorySurprise, 16, PageParts.Quiet, 0));
                }
                break;
            case EventKind.Dungeon when view.DungeonPrize is null:
                lead = "The dungeon is cleared. You fled one of its fights, so there is no prize for you.";
                break;
            case EventKind.Dungeon when view.DungeonPrize is { } prize:
                lead = RunWords.Prize(prize);
                bool took = view.Took.Any(t => t.StartsWith("pack:", StringComparison.Ordinal));
                if (prize.GearPicks.Any(l => l.Count > 0)) stack.Children.Add(EquipBox(ui));
                foreach (var list in prize.GearPicks)
                {
                    if (list.Count == 0) continue;
                    var row = new WrapPanel();
                    foreach (string id in list)
                    {
                        var piece = pack.GearById(id);
                        var tile = RunParts.GearTile(piece, pack, TakeButton(id, list, ui, lobby, marks), lines: 2, width: 215);
                        RunParts.GearTip(tile, piece, pack, RunGear.WornFor(view.Me, pack, piece));
                        row.Children.Add(tile);
                    }
                    stack.Children.Add(row);
                }
                if (took && view.Took.First(t => t.StartsWith("pack:", StringComparison.Ordinal))[5..] is { Length: > 0 } mine) ui.PackKind = mine;
                void MarkPrize() => take?.SetReason(prize.Packs.Count > 0 && ui.PackKind is null ? "Pick a kind of pack first."
                    : prize.GearPicks.Any(l => l.Count > 0 && !l.Any(ui.Taken.Contains)) ? "Take a piece from each list of gear first." : null);
                if (!took && !iAmDone && (prize.Packs.Count > 0 || prize.SchoolSpell is not null))
                    take = RunParts.Big("Take the prize", "TakePrize", () => { if (ui.PackKind is { } picked) lobby.TakePack(picked, ui.PackDest); else lobby.TakeStartPack(ui.PackDest); });
                marks.Add(MarkPrize);
                stack.Children.Add(PrizeCards(view, prize, pack, ui, took, MarkPrize).With(c => c.Margin = new Thickness(0, 10, 0, 0)));          // under the gear, whose Take buttons all stay in view in the smallest window
                break;
            default:
                if (kind == EventKind.Campfire)
                {
                    // [F3/G9] Solo's fire: Rest or Strengthen, one of them (Lobby.Campfire(false) / Campfire(true)); the party no longer rests by itself. Play tells what each would give.
                    lead = "You rest at the fire. Choose one of the three.";
                    var rested = RunEvents.Rest(view.Me, view.Node!).Run;
                    ActionButton restButton = RunParts.Big("Rest", "CampRest", () => { ui.CampChoice = "rest"; lobby.Campfire(false); foreach (var mark in marks) mark(); }).With(b => b.Margin = new Thickness(0));
                    ActionButton trainButton = RunParts.Big("Strengthen", "CampStrengthen", () => { ui.CampChoice = "strengthen"; lobby.Campfire(true); foreach (var mark in marks) mark(); }, primary: false).With(b => b.Margin = new Thickness(0));
                    ActionButton fillButton = RunParts.Big("Fill potion", "CampFill", () => { ui.CampChoice = "fill"; lobby.CampfireFill(); foreach (var mark in marks) mark(); }, primary: false).With(b => b.Margin = new Thickness(0));
                    void MarkFire()
                    {
                        string? why = ui.CampChoice is null ? null : "You chose at the fire: one of the three is all it gives.";
                        restButton.SetReason(why);
                        fillButton.SetReason(why ?? RunPotion.WhyNotFill(view.Me));
                        trainButton.SetReason(why);
                    }
                    marks.Add(MarkFire);
                    MarkFire();
                    // Side by side, as alone: under each other the last one would lie below the edge of a small window.
                    var fires = new Grid();
                    void Fire(StickerBorder board)
                    {
                        Grid.SetColumn(board, fires.ColumnDefinitions.Count);
                        fires.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        fires.Children.Add(board);
                    }
                    Fire(FireOption("Rest", RunWords.RestLead(view.Me),
                        RunWords.RestGives(view.Me, rested, pack), restButton));
                    Fire(FireOption("Fill potion", RunWords.FillLead(view.Me), ui.CampChoice is null ? RunWords.FillGives(view.Me) : null, fillButton));
                    // Who has strengthened reads what that choice gave no more: the run is past it.
                    Fire(FireOption("Strengthen", RunWords.StrengthenLead, ui.CampChoice is null ? RunWords.StrengthenGives(view.Me, view.Node!, levelUps) : null, trainButton));
                    stack.Children.Add(fires);
                    stack.Children.Add(RunParts.Board(CombinePanel(view, pack, lobby, ui), new Thickness(0, 4, 0, 0)));
                }
                else lead = "Nothing here but the road on.";
                break;
        }
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view), RunParts.Potion(view.Me, pack, lobby.DrinkPotion)));
        var party = new Border { Margin = new Thickness(0, 14, 0, 0), Child = Party(view, myId, 292) };
        left.Children.Add(party);
        var leave = take ?? RunParts.Big(iAmDone ? "Waiting for the party..." : "Move on", "NodeLeave", lobby.LeaveNode);
        if (take is null) leave.SetReason(iAmDone ? "You are ready. The party goes on when everyone is." : view.OpenChoice);          // [task 7.9] as in a solo run nobody walks past a choice
        // Beside the button, not over it: a full prize room has no line of height to give away.
        var missing = RunParts.Words("", 16, Palette.Gold, 0).With(t => { t.Margin = new Thickness(14, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetAutomationId(t, "NodeWait"); });
        var foot = new DockPanel();
        DockPanel.SetDock(leave, Dock.Left);
        foot.Children.Add(leave);
        foot.Children.Add(missing);
        void SayMissing(RogueView now)
        {
            missing.Text = take is null ? RunBankText.MoveOnWait(now, myId) ?? "" : "";          // the prize is taken first
            missing.Visibility = missing.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        SayMissing(view);
        page = new RogueBoardPage(title, lead, left, stack, foot, top: top, ground: PageGrounds.OfRun(kind == EventKind.Mystery && view.Story is not null ? "Mystery: a story" : title))
        {
            ShowParty = newer => { party.Child = Party(newer, myId, 292); SayMissing(newer); },
        };
        RunEventPage.KeepPlace(page.Scroll, ui.ScrolledTo, at => ui.ScrolledTo = at);
        return page;
    }
}
