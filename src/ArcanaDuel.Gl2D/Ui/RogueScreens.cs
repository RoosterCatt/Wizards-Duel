using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A page of a roguelike run played with others (0.8.4.3, E9, P5c): a head, the local wizard and what they hold on the left, and a board on the right. It only DRAWS a
/// <see cref="RogueView"/> snapshot and passes the player's clicks on; every number on it comes from Play (the scoreboard, the offers, the roster), and none of the run's
/// multiplayer rules are decided here ("screens listen, they do not decide"). The Gl2D twin of the WPF <c>RogueBoardPage</c>.
/// </summary>
internal sealed class RogueBoardPage : ScreenPage
{
    /// <summary>The title of the head, and the line under it: what a test and a picture read.</summary>
    public string Title { get; }
    public string Lead { get; }
    /// <summary>The boards of the page that act, by the key the screen gave them ("Buy_x", "Boon_0_id", "NodeLeave" ...), for a test.</summary>
    public IReadOnlyDictionary<string, ActionButton> Buttons { get; private set; } = new Dictionary<string, ActionButton>();
    /// <summary>[Task 7.1] The scrolled part of the right-hand board.</summary>
    internal ScrollViewer Scroll => List ?? throw new InvalidOperationException("no list on the page");
    /// <summary>The same; null on a page of the new look on which all has its place.</summary>
    internal ScrollViewer? List => _laid is null ? _scroll : PaperView.ListIn(_laid);
    private readonly ScrollViewer? _scroll;

    /// <summary>What draws the party list of this page again from a newer view; null = the page has none that can change by itself.</summary>
    internal Action<RogueView>? ShowParty { get; init; }

    /// <summary>[new look] The page as it was drawn (<see cref="RunOthers"/>, <see cref="RunStops"/>).</summary>
    public RogueBoardPage(string title, string lead, Action<Paper> fill, Action? escape = null, PageGround? ground = null)
    {
        (Title, Lead, _fill, _escape) = (title, lead, fill, escape);
        Background = LookPage.Of(ground ?? PageGrounds.OfRun(title));
        Again();
    }

    private readonly Action<Paper>? _fill;
    private readonly ListPlaces _lists = new();
    private Element? _laid;

    /// <summary>[new look] Builds what is on the page once more.</summary>
    internal void Again()
    {
        if (_fill is null) return;
        var laid = PaperView.Of(_fill, out var made, _lists);
        Buttons = made.Buttons;
        if (_laid is not null) Body.Children.Remove(_laid);
        Body.Children.Insert(0, _laid = laid);
        OwnerHost?.InvalidateLayout();
    }

    public RogueBoardPage(string title, string lead, Element left, Element right, Element? actions = null, Action? escape = null, IReadOnlyDictionary<string, ActionButton>? buttons = null, Element? top = null, PageGround? ground = null)
    {
        (Title, Lead, Buttons, _escape) = (title, lead, buttons ?? new Dictionary<string, ActionButton>(), escape);
        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(360)));
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        var side = RunParts.Board(left, new Thickness(8, 4, 8, 4));
        Grid.SetColumn(side, 0);
        body.Children.Add(side);

        var dock = new DockPanel();
        var words = new StackPanel();
        words.Children.Add(PageParts.Text(title, 30, Palette.Paper, 4, bold: true));
        words.Children.Add(RunParts.Words(lead, 18, PageParts.Quiet, 10));
        DockPanel.SetDock(words, Dock.Top);
        dock.Children.Add(words);
        if (top is not null) words.Children.Add(top);          // what stays in sight while the board is scrolled
        if (actions is not null)
        {
            DockPanel.SetDock(actions, Dock.Bottom);
            dock.Children.Add(actions);
        }
        dock.Children.Add(_scroll = new ScrollViewer { Content = right, ClipHitTest = true });          // what scrolls out of sight must not take the clicks meant for the board's own button under it (Move on) — the always-shown combine board makes a campfire tall enough to reach it
        var board = RunParts.Board(dock, new Thickness(8, 4, 8, 4));
        Grid.SetColumn(board, 1);
        body.Children.Add(board);
        Background = LookPage.Of(ground ?? PageGrounds.OfRun(title));
        RunParts.Rows(Body, RunParts.Head(title, null), body);
    }

    private readonly Action? _escape;

    /// <summary>Esc where nobody listens to the Menu: the page's own way out (the end pages go back to the lobby).</summary>
    protected override void Leave() => _escape?.Invoke();
}

/// <summary>The pages and boards of a roguelike run in a lobby, built from a <see cref="RogueView"/> and the local player's lobby id. The Gl2D twin of the WPF <c>RogueScreens</c>.</summary>
internal static partial class RogueScreens
{
    // ---- small parts ----

    /// <summary>The name of a lobby id as the view knows it ("Somebody" if the roster has no such id).</summary>
    internal static string NameOf(RogueView view, int id) => view.Party.FirstOrDefault(m => m.Id == id)?.Name ?? "Somebody";

    private static Border Plate(Element child, bool mine, double opacity = 1) => new()
    {
        Child = child, Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 2, 0, 2), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Opacity = opacity,
        BorderBrush = GlTheme.Brush(mine ? Sketch.Rim : "#3a6e6f"), Background = GlTheme.Brush("#2f6162"),
    };

    /// <summary>One line of words cut with dots where it would run past its room.</summary>
    private static Element Line(string text, double size, string colour, bool bold) =>
        new LobbyPage.Trimmed(PageParts.Text("", size, colour, 0, bold), text, size * PageParts.TextScale, bold);

    private static Element Bar(double width, double share, string colour)
    {
        var bar = new Grid { Height = 9, Margin = new Thickness(0, 2, 0, 2) };
        bar.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        bar.Children.Add(new Border { Height = 9, Background = GlTheme.Brush(Palette.FeltDeep), CornerRadius = new CornerRadius(4) });
        bar.Children.Add(new Border { Height = 9, Background = GlTheme.Brush(colour), CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(0, width * Math.Clamp(share, 0, 1)) });
        return bar;
    }

    /// <summary>The wizard's block (level, health bar, gold) with the active boon under it, for the left board of a competitive page.</summary>
    internal static Element Me(RogueView view, bool withBoon = true)
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view)));
        if (withBoon && view.Mode == RoguelikeMode.Competitive) stack.Children.Add(BoonBanner(view.MyBoon).Above(14));
        return stack;
    }

    /// <summary>The active boon (or "no boon") as a small board: its name in the colour of its kind and the line Play words it with. Shown in PvE, where it applies.</summary>
    internal static Element BoonBanner(Boon? boon)
    {
        var stack = new StackPanel();
        stack.Children.Add(PageParts.Text("Your boon", 15, PageParts.Quiet, 2, bold: true));
        if (boon is null) stack.Children.Add(PageParts.Text("None until the next PvP round.", 15, PageParts.Quiet, 0));
        else
        {
            stack.Children.Add(PageParts.Text(boon.Name, 20, boon.Kind == BoonKind.Good ? "#a6e3a0" : PageParts.Bad, 2, bold: true));
            stack.Children.Add(PageParts.Text(Boons.Describe(boon), 15, Palette.Paper, 0));
            stack.Children.Add(PageParts.Text("Until the next PvP round, in your fights.", 13, PageParts.Quiet, 0).Above(3));
        }
        return Plate(stack, mine: false);
    }

    /// <summary>The side board of a competitive run's map: the live scoreboard and the active boon under the wizard's numbers.</summary>
    internal static Element CompetitiveSide(RogueView view, int myId)
    {
        var stack = new StackPanel();
        stack.Children.Add(PageParts.Text("Scoreboard", 18, Sketch.Letters, 4, bold: true));
        stack.Children.Add(Scoreboard(view, myId, gate: false, compact: true));
        var boon = BoonBanner(view.MyBoon);
        boon.Margin = new Thickness(0, 10, 0, 14);
        stack.Children.Add(boon);
        return stack;
    }

    /// <summary>The live scoreboard: one row a player, best first (<see cref="RunContest.FinalStandings"/>), with the points and what they come from. While the PvP round is gathering
    /// (<paramref name="gate"/>) each row also says who has arrived and who the round is still waiting on (E9-q5).</summary>
    internal static Element Scoreboard(RogueView view, int myId, bool gate, bool compact = false)
    {
        var stack = new StackPanel();
        var ordered = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed);
        for (int i = 0; i < ordered.Count; i++)
        {
            var (id, score) = ordered[i];
            var member = view.Party.FirstOrDefault(m => m.Id == id);
            var line = new DockPanel();
            var rank = PageParts.Text($"{i + 1}.", 18, PageParts.Quiet, 0);
            (rank.Width, rank.VerticalAlignment) = (30, VerticalAlignment.Center);
            DockPanel.SetDock(rank, Dock.Left);
            line.Children.Add(rank);
            var medal = SceneBackdrop.Medallion(member?.School, 32);
            (medal.Margin, medal.VerticalAlignment) = (new Thickness(0, 0, 9, 0), VerticalAlignment.Center);
            DockPanel.SetDock(medal, Dock.Left);
            line.Children.Add(medal);
            var points = PageParts.Text($"{score.Total}", compact ? 20 : 26, Palette.Gold, 0, bold: true);
            (points.VerticalAlignment, points.Margin) = (VerticalAlignment.Center, new Thickness(10, 0, 4, 0));
            DockPanel.SetDock(points, Dock.Right);
            line.Children.Add(points);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Line(member?.Name ?? "Somebody", 18, id == myId ? Sketch.Letters : Palette.Paper, true));
            if (!compact) words.Children.Add(PageParts.Text(RunWords.BoardLine(view, id, score, gate), 13, gate && RunWords.AtGate(view, id) ? "#a6e3a0" : PageParts.Quiet, 0));
            line.Children.Add(words);
            stack.Children.Add(Plate(line, id == myId, gate && view.Waiting.Contains(id) ? 0.78 : 1));
        }
        return stack;
    }

    /// <summary>The party of a co-op run: one row a wizard with a health bar, the gold and, when it applies, "Knocked out" or "Left (the computer plays)". Mine is gold-lettered.</summary>
    internal static Element Party(RogueView view, int myId, double width = 300)
    {
        var stack = new StackPanel { Width = width, Margin = new Thickness(0, 0, 0, 12) };
        stack.Children.Add(PageParts.Text("The party", 17, Sketch.Letters, 4, bold: true));
        foreach (var m in view.Party)
        {
            var line = new DockPanel();
            var medal = SceneBackdrop.Medallion(m.School, 30);
            (medal.Margin, medal.VerticalAlignment) = (new Thickness(0, 0, 8, 0), VerticalAlignment.Center);
            DockPanel.SetDock(medal, Dock.Left);
            line.Children.Add(medal);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Line($"{m.Name}, level {m.Level}", 16, m.Id == myId ? Sketch.Letters : Palette.Paper, true));
            if (NewLook.On) words.Children.Add(new LookBar(m.MaxHealth <= 0 ? 0 : (double)m.Health / m.MaxHealth, m.Down ? PageGrounds.Down : PageGrounds.Health) { Width = width - 60, Height = 11, Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left });
            else words.Children.Add(Bar(width - 60, m.MaxHealth <= 0 ? 0 : (double)m.Health / m.MaxHealth, m.Down ? "#8a4a4a" : "#5fae5a"));
            string state = m.Left ? "Left: the computer plays" : m.Down ? "Knocked out: back after the next win" : $"Health {m.Health} of {m.MaxHealth}\n{(m.MaxMana > 0 ? $"Mana {m.Mana} of {m.MaxMana}, " : "")}{m.Gold} gold";
            words.Children.Add(PageParts.Text(state, 12, m.Down ? PageParts.Bad : PageParts.Quiet, 0));
            line.Children.Add(words);
            stack.Children.Add(Plate(line, m.Id == myId, m.Down || m.Left ? 0.8 : 1));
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
        if (news is not null) stack.Children.Add(PageParts.Text(news, 17, Palette.Gold, 8));
        if (LobbyPage.Watchable(lobby, state, float.NaN) is { } duels) { duels.Margin = new Thickness(3, 3, 3, 10); stack.Children.Add(duels); }
        else stack.Children.Add(PageParts.Text(RunBankText.NoDuels, 17, Palette.Paper, 10));
        stack.Children.Add(PageParts.Text("Scoreboard", 18, Sketch.Letters, 4, bold: true));
        stack.Children.Add(Scoreboard(view, myId, gate: view.Contest == ContestPhase.Running && view.Waiting.Count > 0));
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view)));
        left.Children.Add(PaidLines(paid, competitive: true));
        var go = RunParts.Big("Leave the lobby", leave, primary: false);
        return new RogueBoardPage(title, lead, left, stack, go, escape: leave, buttons: new Dictionary<string, ActionButton> { ["SpectatorLeave"] = go });
    }

    /// <summary>What the ended run paid this player, in the words of a solo run; in a competitive run also that the PvP points are the scoreboard's.</summary>
    private static Element PaidLines(IReadOnlyList<string> paid, bool competitive)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        foreach (string line in paid) stack.Children.Add(RunParts.Words(line, 17, Palette.Gold, 4));
        if (competitive && paid.Count > 0) stack.Children.Add(RunParts.Words(RunBankText.BoardOnly, 14, PageParts.Quiet, 0));
        return stack;
    }

    /// <summary>The PvP round's boon award (E9): for each decision the local player owes — a pick for the opponent they choose for, a vote for the odd one out — three boons with a button each.
    /// A decision already made shows what is still being waited on. <paramref name="decide"/> gets (recipient, boon id, voting).</summary>
    internal static RogueBoardPage BoonAward(RogueView view, int myId, Action<int, string, bool> decide, bool changing = false, Action? change = null)
    {
        if (NewLook.On) return new RogueBoardPage("Boons for the round", view.Decisions.Count == 0 ? "The duels are done. Boons last until the next PvP round, in fights only." : "The duels are done. A boon helps or hurts until the next PvP round, in fights only.", p => RunOthers.BoonAward(p, view, decide, change, changing));
        var keys = new Dictionary<string, ActionButton>();
        var stack = new StackPanel();
        foreach (var d in view.Decisions)
        {
            string who = NameOf(view, d.Recipient);
            string head = d.Voting ? $"Vote for {who}'s boon" : $"Choose {who}'s boon";
            string why = d.Kind == BoonKind.Good ? $"{who} won their duel: a GOOD boon." : $"{who} lost their duel: a BAD boon.";
            stack.Children.Add(PageParts.Text(head, 22, Palette.Paper, 2, bold: true));
            bool shut = d.Made && !changing;       // [F2/V4] a choice already made can be changed (Back) until the award is over
            stack.Children.Add(PageParts.Text(d.Made ? (changing ? "Pick another one to change your choice." : d.Voting ? "Your vote is in. The most votes wins; a tie is settled by the run's seed. Press Back to change it." : "Your choice is in. Press Back to change it.") : why + (d.Voting ? " The most votes wins." : ""), 15, PageParts.Quiet, 8));
            var cards = new List<Element>();
            foreach (var boon in d.Offers)
            {
                var card = new StackPanel { Width = 214 };
                card.Children.Add(PageParts.Text(boon.Name, 20, boon.Kind == BoonKind.Good ? "#a6e3a0" : PageParts.Bad, 2, bold: true));
                var about = PageParts.Text(Boons.Describe(boon), 15, Palette.Paper, 8);
                about.MinHeight = 66;
                card.Children.Add(about);
                var recipient = d.Recipient;
                var button = PageParts.Button(boon.Id == d.Chosen ? "Your choice" : d.Voting ? "Vote" : "Give it", () => decide(recipient, boon.Id, d.Voting));
                button.SetReason(shut ? "Already chosen. Press Back to change it." : null);
                keys[$"Boon_{d.Recipient}_{boon.Id}"] = button;
                card.Children.Add(button);
                var plate = Plate(card, boon.Id == d.Chosen, shut && boon.Id != d.Chosen ? 0.6 : 1);
                plate.Margin = new Thickness(0, 0, 10, 10);
                cards.Add(plate);
            }
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            foreach (var c in cards) row.Children.Add(c);
            stack.Children.Add(row);
        }
        bool owes = view.Decisions.Any(d => !d.Made);
        if (view.Decisions.Count == 0) stack.Children.Add(PageParts.Text("Nothing for you to choose this round. The others are choosing your boon.", 18, Palette.Paper, 8));
        else if (!owes) stack.Children.Add(PageParts.Text("Waiting for the others to choose.", 18, Palette.Paper, 8));
        string lead = view.Decisions.Count == 0 ? "The duels are done. Boons last until the next PvP round, in fights only." : "The duels are done. A boon helps or hurts until the next PvP round, in fights only.";
        var left = new StackPanel();
        left.Children.Add(Me(view));
        ActionButton? back = null;
        if (change is not null && !changing && view.Decisions.Any(d => d.Made))
        {          // [F2/V4] Back: take the choice back and pick again; the new one travels like the first
            back = PageParts.Button("Back", change);
            back.HorizontalAlignment = HorizontalAlignment.Left;
            keys["BoonBack"] = back;
        }
        return new RogueBoardPage("Boons for the round", lead, left, stack, back, buttons: keys);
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
        stack.Children.Add(PageParts.Text("A fight is 1 point, a PvP win 3, a boss 5, a floor cleared 2. Ties go to the PvP points.", 14, PageParts.Quiet, 0).Above(8));
        var go = RunParts.Big("Back to the lobby", back);
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view)));
        left.Children.Add(PaidLines(paid ?? Array.Empty<string>(), competitive: true));
        return new RogueBoardPage("Final standings", lead, left, stack, go, escape: back, buttons: new Dictionary<string, ActionButton> { ["StandingsBack"] = go });
    }

    // ---- co-op pages ----

    /// <summary>A co-op page that only waits (the run is starting, a vote is in): the wizard on the left, the party on the right.</summary>
    internal static RogueBoardPage CoopWait(RogueView view, int myId, string title, string lead, Action? back = null, Action? drink = null, ContentPack? pack = null)
    {
        if (NewLook.On) return new RogueBoardPage(title, lead, p => RunOthers.WaitTogether(p, view, myId, title, lead, back, drink, pack));
        var left = new StackPanel();
        var bottles = drink is null ? null : RunParts.Potion(view.Me, pack, drink);
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view), bottles));
        Element right = Party(view, myId, 520);
        if (VoteBoard(view, myId) is { } votes) right = new StackPanel { Children = { votes, right } };      // [P1] my vote is in: who voted for which room, so far
        if (back is null) return new RogueBoardPage(title, lead, left, right, buttons: bottles is null ? null : new Dictionary<string, ActionButton> { ["Potion"] = bottles });
        // [F2/V4] A vote that is in can still be changed: Back returns to the map, and the new vote travels like the first.
        var go = PageParts.Button("Back", back);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        var named = new Dictionary<string, ActionButton> { ["VoteBack"] = go };
        if (bottles is not null) named["Potion"] = bottles;
        return new RogueBoardPage(title, lead, left, right, go, buttons: named);
    }

    /// <summary>The end of a co-op run: cleared or fallen, with the party as it ended. The view of a fallen party is still that from before its last fight: nobody has any health left.</summary>
    internal static RogueBoardPage CoopOver(RogueView view, int myId, Action back, IReadOnlyList<string>? paid = null)
    {
        if (view.Fell) view = view with { Me = view.Me with { Health = 0 }, Party = view.Party.Select(m => m with { Health = 0, Down = false }).ToArray() };
        if (NewLook.On) return new RogueBoardPage(view.Cleared ? "Floor cleared" : "The run is over", RunBankText.EndTogether(view), p => RunOthers.OverTogether(p, view, myId, back, paid ?? Array.Empty<string>()), back);
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view)));
        left.Children.Add(PaidLines(paid ?? Array.Empty<string>(), competitive: false));
        var go = RunParts.Big("Back to the lobby", back);
        return new RogueBoardPage(view.Cleared ? "Floor cleared" : "The run is over", RunBankText.EndTogether(view), left, Party(view, myId, 520), go, escape: back, buttons: new Dictionary<string, ActionButton> { ["CoopOverBack"] = go });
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
                    Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, now ? 0.55 : 0.9), BorderBrush = GlTheme.Brush(now ? Sketch.Rim : Sketch.RimDull), BorderThickness = new Thickness(now ? 3 : 2),
                });
            }
            stack.Children.Add(steps);
        }
        stack.Children.Add(RunParts.Seats(view.Me, RunFoes.Beside(view, myId, pack), RunFoes.Foes(ahead.Fight, pack), new Dictionary<string, Element>(), soloWidth: 236));
        if (ahead.DungeonFight > 0) stack.Children.Add(RunParts.Words(RunWords.DungeonPrize, 16, PageParts.Quiet, 0).Above(6));
        bool ready = view.Done.Contains(myId);
        var fight = RunParts.Big(ready ? "Waiting for the party..." : "Fight", lobby.LeaveNode);
        fight.SetReason(ready ? $"You are ready. Still to come: {string.Join(", ", view.WaitingFor)}." : null);
        var left = new StackPanel();
        var bottles = RunParts.Potion(view.Me, pack, lobby.DrinkPotion);
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view), bottles));
        left.Children.Add(Party(view, myId, 292).Above(14));
        return new RogueBoardPage(title, lead, left, stack, fight, buttons: new Dictionary<string, ActionButton> { ["EventFight"] = fight, ["Potion"] = bottles });
    }

    /// <summary>[task 7.9] The cards of a dungeon's prize, as in a solo run: the school spell, and the pack of the kind picked, which may change until "Take the prize" sends both.</summary>
    private static void PrizeCards(RogueView view, DungeonReward prize, ContentPack pack, CoopNodeState state, Action? redraw, StackPanel stack, Func<string, ActionButton, ActionButton> key)
    {
        string? took = view.Took.FirstOrDefault(t => t.StartsWith("pack:", StringComparison.Ordinal))?[5..];
        if (took is { Length: > 0 }) state.PackKind = took;
        var dest = state.PackDest ?? state.StartsAt;
        if (prize.Packs.Count > 0)
        {
            stack.Children.Add(PageParts.Text("Pick one kind of pack: you keep all of its cards.", 17, Palette.Gold, 4, bold: true));
            var row = new WrapPanel();
            foreach (var option in prize.Packs)
            {
                string kind = option.Kind;
                var b = key($"Pack_{kind}", PageParts.Button(option.Name, () => { state.PackKind = kind; redraw?.Invoke(); }));
                b.Margin = new Thickness(0, 0, 8, 4);
                b.Picked = kind == state.PackKind;
                b.SetReason(took is null ? null : kind == took ? "You took this pack." : "You took another pack.");
                row.Children.Add(b);
            }
            stack.Children.Add(row);
        }
        var given = state.PackKind is { } picked ? prize.CardsFor(picked) : prize.SchoolSpell is { } own ? new[] { own } : Array.Empty<ArcanaDuel.Core.Spell>();
        var cards = new WrapPanel();
        foreach (var card in given) cards.Children.Add(RunParts.Card(card, view.Me.Level, 0.65));
        stack.Children.Add(cards);
        if (took is not null || given.Count == 0) return;
        stack.Children.Add(PageParts.Text("Where the cards go:", 16, PageParts.Quiet, 4, bold: true).Above(6));
        var dests = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        foreach (var (to, label) in new[] { (CardDestination.Collection, "Collection only"), (CardDestination.MainDeck, "Main deck"), (CardDestination.Treasure, "Treasure") })
        {
            var b = key($"PackDest_{to}", PageParts.Button(label, () => { state.PackDest = to; state.PlaceChosen?.Invoke(to); redraw?.Invoke(); }));
            b.Margin = new Thickness(0, 0, 8, 0);
            b.Picked = to == dest;
            dests.Children.Add(b);
        }
        stack.Children.Add(dests);
        var stays = given.Select(c => (Card: c, Why: Runs.WhyStays(view.Me, c, dest, pack))).Where(x => x.Why is not null).Select(x => $"{x.Card.Name}: {x.Why}").Distinct().ToArray();
        if (stays.Length > 0) stack.Children.Add(RunParts.Words($"Stays in your collection: {string.Join(" ", stays)}", 15, Palette.Gold, 0));
    }

    /// <summary>A non-fight node of a co-op run (<see cref="RoguePhase.AtNode"/>, W8): each player shops, picks or reads on their OWN run and then presses Move on; the party goes on when
    /// every wizard has. Every button is a call on the lobby, so the choice travels and applies on every computer.</summary>
    internal static RogueBoardPage CoopNode(RogueView view, int myId, Lobby lobby, ContentPack pack, CoopNodeState? state = null, Action? redraw = null, Action? editDeck = null, bool equipDefault = true, bool addWonCards = false)
    {
        state ??= new CoopNodeState();
        state.CardsTo = Runs.DefaultDestination(addWonCards);
        state.EquipDefault = equipDefault;
        if (NewLook.On)
        {
            RogueBoardPage? shown = null;
            var stop = new Stop(view, myId, lobby, pack, state, (title, question, yes, answered) => { state.Question = (title, question, yes, answered); AskAgain(state); }, () => shown?.Again(), editDeck);
            string name = view.Story is { } told && view.NodeKind == EventKind.Mystery ? told.Title : RunParts.KindName(view.NodeKind ?? EventKind.Campfire);
            shown = new RogueBoardPage(name, "", p => RunStops.Page(p, stop), ground: PageGrounds.OfRun(view.Story is not null && view.NodeKind == EventKind.Mystery ? "Mystery: a story" : name))
            {
                ShowParty = newer => { stop.Now = newer; shown?.Again(); },
            };
            state.Page = shown;
            AskAgain(state);
            return shown;
        }
        var keys = new Dictionary<string, ActionButton>();
        var stack = new StackPanel();
        var kind = view.NodeKind ?? EventKind.Campfire;
        string title = RunParts.KindName(kind);
        string lead;
        bool iAmDone = view.Done.Contains(myId);
        ActionButton? take = null;            // [task 7.9] a dungeon's "Take the prize", in the place of Move on until it is taken
        Action? afterTake = null;
        Element? top = null;                  // the bazaar's boards, which do not scroll away
        var levelUps = RunPools.Of(pack)?.LevelUps ?? LevelUps.BuiltIn;
        ActionButton Key(string key, ActionButton button) => keys[key] = button;

        // [F2/V7] One choice out of several (a chest's gear, a dungeon pack): once one is taken the page says so at once, on the taken button ("Taken") and on the others (why they are shut), and keeps
        // saying so when it is drawn again (CoopNodeState). The take itself travels through the lobby; Play puts the piece in the bag.
        void Sync(string group, List<(string Key, ActionButton Button, string Idle)> items, TextBlock? said)
        {
            string? chosen = state.Chosen.GetValueOrDefault(group);
            foreach (var (k, button, idle) in items)
            {
                button.Text = chosen is not null && k == chosen ? "Taken" : idle;
                button.SetReason(chosen is null ? null : k == chosen ? "You took this one." : "You already took one from here.");
                button.OwnerHost?.InvalidateLayout();
            }
            // [F3/G19] The words say where the piece went by what Play's view holds (worn, or in the bag), never by what the tick said.
            if (said is not null) PageParts.Say(said, chosen is null ? "" : $"You took {pack.Gear.FirstOrDefault(g => g.Id == chosen)?.Name ?? chosen}. " + (view.Me.GearWorn.Contains(chosen) ? "It is on your wizard." : "It is in your bag: wear it from the backpack on the map."));
        }

        // [F3/G19] The Equip tick of the solo chest and dungeon pages: on, a take wears the piece when it fits (Lobby.TakeGearEquipped), else it goes to the bag (Lobby.TakeGear). It starts as the
        // "Equip new gear" setting says and changes only this node's takes.
        bool Equip() => state.Equip ?? equipDefault;
        Sketch.OptionBox Tick()
        {
            var box = RunParts.EquipTick(Equip(), on => state.Equip = on);
            box.Margin = new Thickness(0, 0, 0, 8);
            return box;
        }

        // [F2/V7+V8] A row of gear pieces to take one of: each is the solo page's tile (name, slot, level, school, stats, the item cards) with a Take board, and all its stats while the mouse rests on it.
        void GearChoice(string group, IReadOnlyList<string> ids, double width, int lines)
        {
            var items = new List<(string Key, ActionButton Button, string Idle)>();
            var said = RunParts.Words("", 16, Palette.Gold, 0);
            var row = new WrapPanel();
            foreach (string id in ids)
            {
                string gear = id;
                var take = Key($"Gear_{id}", PageParts.Button("Take", () =>
                {
                    state.Chosen[group] = gear;
                    if (Equip()) lobby.TakeGearEquipped(gear); else lobby.TakeGear(gear);
                    Sync(group, items, said);
                    afterTake?.Invoke();
                }));
                items.Add((id, take, "Take"));
                var piece = pack.Gear.FirstOrDefault(g => g.Id == id);
                if (piece is null) { row.Children.Add(take); continue; }
                var tile = RunParts.GearTile(piece, pack, take, lines: lines, width: width);
                RunParts.GearTip(tile, piece, pack, RunGear.WornFor(view.Me, pack, piece));
                row.Children.Add(tile);
            }
            stack.Children.Add(row);
            stack.Children.Add(said);
            Sync(group, items, said);
        }
        switch (kind)
        {
            case EventKind.Bazaar when view.Shop is { } shop:
                lead = $"Shop on your own gold ({view.Me.Gold}). Each wizard has their own shelves.";
                top = CoopBazaar(view, shop, lobby, pack, state, redraw, editDeck, stack, Key, Equip, Tick);
                break;
            case EventKind.Treasure when view.Chest is { } chest:
                string gains = $"You gain {RunEvents.ChestXp(view.Node!.Level)} XP.{RunWords.ChestReach(chest.Step, levelUps)}";
                lead = chest.GearPicks.Count == 0 ? $"The chest is empty: there was no gear for you at this level. {gains}" : $"The chest holds gear. Take one piece. {gains}";
                if (chest.GearPicks.Count > 0) { stack.Children.Add(Tick()); GearChoice("chest", chest.GearPicks, 360, 9); }
                break;
            case EventKind.Mystery when view.Story is { } story:
                lead = story.Intro;
                title = story.Title;
                if (view.StoryTaken is { } told)
                {
                    var picked = story.Choices.Where((_, i) => view.Took.Contains(RogueView.StoryTook + i)).FirstOrDefault();
                    if (picked is not null) stack.Children.Add(RunParts.Words(picked.Label, 22, Palette.Gold, 10));
                    stack.Children.Add(RunParts.Words(told.Words, 18, Palette.Paper, 10));
                    if (picked is not null) stack.Children.Add(PageParts.Text($"Reward: {picked.Reward.Name}", 20, Palette.Gold, 8, bold: true));
                }
                else
                {
                    stack.Children.Add(PageParts.Text("What do you do?", 21, Palette.Paper, 6, bold: true));
                    for (int i = 0; i < story.Choices.Count; i++)
                    {
                        int choice = i;
                        var button = Key($"Story_{i}", PageParts.Button(story.Choices[i].Label, () => lobby.ChooseStory(choice)));
                        button.Margin = new Thickness(0, 0, 0, 8);
                        stack.Children.Add(button);
                    }
                    stack.Children.Add(PageParts.Text(RunWords.StorySurprise, 16, PageParts.Quiet, 0));
                }
                break;
            case EventKind.Dungeon when view.DungeonPrize is null:
                lead = "The dungeon is cleared. You fled one of its fights, so there is no prize for you.";
                break;
            case EventKind.Dungeon when view.DungeonPrize is { } prize:
                lead = RunWords.Prize(prize);
                if (view.OpenChoice is not null && !iAmDone && (prize.Packs.Count > 0 || prize.SchoolSpell is not null) && !view.Took.Any(t => t.StartsWith("pack:", StringComparison.Ordinal)))
                {
                    // [F3/G16] As the solo prize: only when a piece of each list is taken and a kind of pack is picked. It sends the cards; the kind may change until then.
                    take = Key("TakePrize", RunParts.Big("Take the prize", () => { if (state.PackKind is { } picked) lobby.TakePack(picked, state.PackDest ?? state.StartsAt); else lobby.TakeStartPack(state.PackDest ?? state.StartsAt); }));
                    take.SetReason(PrizeRefusal());
                }
                string? PrizeRefusal() => prize.Packs.Count > 0 && state.PackKind is null ? "Pick a kind of pack first."
                    : Enumerable.Range(0, prize.GearPicks.Count).Any(k => prize.GearPicks[k].Count > 0 && !state.Chosen.ContainsKey($"dungeon{k}")) ? "Take a piece from each list of gear first." : null;
                afterTake = () => take?.SetReason(PrizeRefusal());
                var equip = prize.GearPicks.Any(l => l.Count > 0) ? Tick() : null;
                for (int p = 0; p < prize.GearPicks.Count; p++)
                    if (prize.GearPicks[p].Count > 0)
                    {
                        var head = new WrapPanel();
                        head.Children.Add(PageParts.Text(prize.GearPicks.Count > 1 ? $"Gear, pick {p + 1}: take one piece" : "Gear: take one piece", 18, Palette.Paper, 4, bold: true));
                        if (equip is not null) { equip.Margin = new Thickness(18, 0, 0, 4); head.Children.Add(equip); equip = null; }          // beside the first heading: a line of its own pushed the last Take buttons out of view
                        stack.Children.Add(head);
                        GearChoice($"dungeon{p}", prize.GearPicks[p], 250, 2);
                    }
                PrizeCards(view, prize, pack, state, redraw, stack, Key);          // under the gear, whose Take buttons all stay in view in the smallest window
                break;
            case EventKind.Campfire:
                lead = RunWords.FireLead(state.Chosen.GetValueOrDefault("campfire"));
                CoopCampfire(view, lobby, pack, state, redraw, stack, Key);
                break;
            default:
                lead = "Nothing here but the road on.";
                break;
        }
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292, RunWords.Mana(view), Key("Potion", RunParts.Potion(view.Me, pack, lobby.DrinkPotion))));
        var party = new Border { Margin = new Thickness(0, 14, 0, 0), Child = Party(view, myId, 292) };
        left.Children.Add(party);
        var leave = take;
        if (leave is null)
        {
            leave = Key("NodeLeave", RunParts.Big(iAmDone ? "Waiting for the party..." : "Move on", lobby.LeaveNode));
            leave.SetReason(iAmDone ? "You are ready. The party goes on when everyone is." : view.OpenChoice);          // [task 7.9] as in a solo run nobody walks past a choice
        }
        // Beside the button, not over it: a full prize room has no line of height to give away.
        var missing = RunParts.Words("", 16, Palette.Gold, 0);
        (missing.Margin, missing.VerticalAlignment) = (new Thickness(14, 0, 0, 0), VerticalAlignment.Center);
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
        var page = new RogueBoardPage(title, lead, left, stack, foot, buttons: keys, top: top, ground: PageGrounds.OfRun(kind == EventKind.Mystery && view.Story is not null ? "Mystery: a story" : title))
        {
            ShowParty = newer => { party.Child = Party(newer, myId, 292); SayMissing(newer); },
        };
        page.Scroll.ScrollToVerticalOffset(state.Page?.List?.VerticalOffset ?? 0);
        state.Page = page;
        AskAgain(state);
        return page;
    }
}

/// <summary>
/// [F2] What the local player has done at the non-fight node of a co-op run they are at, kept by the router so a page drawn again from a newer view still shows it: the choice made in each
/// group of "take one" ("chest", "dungeon0", "pack", "campfire"), the tab of the bazaar, the Equip tick and where a combined card goes. It only REMEMBERS what the screen did; Play decides what a
/// take, a reroll or a combine does, and the reroll count and the potion are read from the view ([F3/G5, G3]), never worked out here.
/// </summary>
internal sealed class CoopNodeState : IStopChoices
{
    BazaarTab IStopChoices.Place => Tab;
    SellTab IStopChoices.Selling { get => SellTab; set => SellTab = value; }
    bool IStopChoices.Wear { get => Equip ?? EquipDefault; set => Equip = value; }
    CardDestination IStopChoices.CombineTo { get => CombineDest ?? StartsAt; set { CombineDest = value; PlaceChosen?.Invoke(value); } }
    CardDestination IStopChoices.PrizeTo { get => PackDest ?? StartsAt; set { PackDest = value; PlaceChosen?.Invoke(value); } }
    string? IStopChoices.Fire { get => Chosen.GetValueOrDefault("campfire"); set { if (value is null) Chosen.Remove("campfire"); else Chosen["campfire"] = value; } }
    string? IStopChoices.TakenOf(string list, IReadOnlyList<string> pieces) => Chosen.GetValueOrDefault(list);
    void IStopChoices.Take(string list, string piece) => Chosen[list] = piece;
    double IStopChoices.At { get => ScrolledTo; set => ScrolledTo = value; }
    ListPlaces IStopChoices.Lists { get; } = new();
    CardDestination IStopChoices.BoughtTo => CardsTo;
    string? IStopChoices.PackKind { get => PackKind; set => PackKind = value; }

    /// <summary>[new look] How far the list of the open place is scrolled, and what the "Equip new gear" setting says.</summary>
    internal double ScrolledTo { get; set; }
    internal bool EquipDefault { get; set; } = true;

    /// <summary>The key taken in each group of "take one" at this node (a gear id, a pack kind, "rest"/"fill"/"strengthen").</summary>
    internal Dictionary<string, string> Chosen { get; } = new();
    /// <summary>The tab of the bazaar this screen shows ("Gear", "School", "Universal", "Other"): only what is drawn, it travels nowhere.</summary>
    internal BazaarTab Tab { get; private set; } = new();
    /// <summary>[F3/G19] This node's Equip tick; null = not touched, so it follows the "Equip new gear" setting the router passes the page.</summary>
    internal bool? Equip { get; set; }
    /// <summary>[F3/G8] Where the next combined upgrade goes; null = <see cref="StartsAt"/>.</summary>
    internal CardDestination? CombineDest { get; set; }
    /// <summary>[task 7.8] Where a bought card goes: what "Add won cards to my deck" says, as in solo.</summary>
    internal CardDestination CardsTo { get; set; } = Runs.DefaultDestination(false);
    /// <summary>[user 2026-12-22] The place the player picked last for won cards, on any page (the router sets it), and who is told of a pick here. The choices of this page start there.</summary>
    internal CardDestination? CardPlace { get; set; }
    internal Action<CardDestination>? PlaceChosen { get; set; }
    internal CardDestination StartsAt => CardPlace ?? CardsTo;

    /// <summary>[Task 7.1] The open tab of the sell list, the page on show (the next one opens as far down) and the question of a deal that has no answer yet.</summary>
    internal SellTab SellTab { get; set; }
    internal RogueBoardPage? Page { get; set; }
    internal (string Title, string Words, string Yes, Action<bool> Answered)? Question { get; set; }

    /// <summary>[task 7.9] The kind of the dungeon prize's pack picked on the page, and where its cards go (null = <see cref="StartsAt"/>): both may change until the prize is taken.</summary>
    internal string? PackKind { get; set; }
    internal CardDestination? PackDest { get; set; }

    private bool _atNode;

    /// <summary>Reads a newer view: a new node (the party was not at one before) starts again.</summary>
    internal void Observe(RogueView view)
    {
        if (view.Phase != RoguePhase.AtNode) { Reset(); return; }
        if (!_atNode) { Reset(); _atNode = true; }
    }

    /// <summary>[task 7.7] What this wizard had taken here before their line was lost.</summary>
    internal void Remember(RogueView view)
    {
        void Mark(string group, string? key) { if (key is not null) Chosen[group] = key; }
        Mark("campfire", view.Took.FirstOrDefault(t => t is "rest" or "fill" or "strengthen"));
        Mark("pack", view.Took.FirstOrDefault(t => t.StartsWith("pack:", StringComparison.Ordinal))?[5..]);
        Mark("chest", view.Chest?.GearPicks.FirstOrDefault(view.Took.Contains));
        for (int i = 0; i < (view.DungeonPrize?.GearPicks.Count ?? 0); i++) Mark($"dungeon{i}", view.DungeonPrize!.GearPicks[i].FirstOrDefault(view.Took.Contains));
    }

    private void Reset()
    {
        Chosen.Clear();
        Tab = new BazaarTab();
        Equip = null;
        CombineDest = null;
        (SellTab, Page, Question) = (SellTab.Gear, null, null);
        (PackKind, PackDest, ScrolledTo) = (null, null, 0);
        _atNode = false;
    }
}
