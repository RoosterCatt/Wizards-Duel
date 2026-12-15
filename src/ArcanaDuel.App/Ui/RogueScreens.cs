using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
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

    public RogueBoardPage(string title, string lead, UIElement left, UIElement right, UIElement? actions = null, Action? escape = null)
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
        if (actions is not null)
        {
            DockPanel.SetDock(actions, Dock.Bottom);
            dock.Children.Add(actions);
        }
        dock.Children.Add(new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        var board = RunParts.Board(dock, new Thickness(8, 4, 8, 4));
        SetColumn(board, 1);
        body.Children.Add(board);
        RunParts.Rows(this, RunParts.Head(title, null), body);
        if (escape is not null) PageParts.LeaveOnEscape(this, escape);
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

    /// <summary>The wizard's block (level, health bar, gold) with the active boon under it, for the left board of a competitive page.</summary>
    internal static UIElement Me(RogueView view, bool withBoon = true)
    {
        var stack = new StackPanel();
        stack.Children.Add(RunParts.Wizard(view.Me, 292));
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
            string status = member is { Left: true } ? "Left: the computer plays on"
                : !gate ? $"{score.Fights} fights, {score.PvPWins} PvP wins, {score.Bosses} boss, {score.ArcsCleared} floor"
                : view.Waiting.Contains(id) ? "Still on the way" : "At the gate, waiting";
            if (!compact) words.Children.Add(PageParts.Text(status, 13, gate && !view.Waiting.Contains(id) && member is { Left: false } ? "#a6e3a0" : PageParts.Quiet, 0));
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
            words.Children.Add(bar);
            string state = m.Left ? "Left: the computer plays" : m.Down ? "Knocked out: back after the next win" : $"Health {m.Health} of {m.MaxHealth}, {m.Gold} gold";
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
    internal static RogueBoardPage Wait(RogueView view, int myId, string title, string lead) =>
        new(title, lead, Me(view), Scoreboard(view, myId, gate: view.Contest == ContestPhase.Running && view.Waiting.Count > 0));

    /// <summary>The PvP round's boon award (E9): for each decision the local player owes — a pick for the opponent they choose for, a vote for the odd one out — three boons with a button each.
    /// A decision already made shows what is still being waited on. <paramref name="decide"/> gets (recipient, boon id, voting).</summary>
    internal static RogueBoardPage BoonAward(RogueView view, int myId, Action<int, string, bool> decide)
    {
        var stack = new StackPanel();
        foreach (var d in view.Decisions)
        {
            string who = NameOf(view, d.Recipient);
            string head = d.Voting ? $"Vote for {who}'s boon" : $"Choose {who}'s boon";
            string why = d.Kind == BoonKind.Good ? $"{who} won their duel: a GOOD boon." : $"{who} lost their duel: a BAD boon.";
            stack.Children.Add(PageParts.Text(head, 22, Palette.Paper, 2, bold: true));
            stack.Children.Add(PageParts.Text(d.Made ? (d.Voting ? "Your vote is in. The most votes wins; a tie is settled by the run's seed." : "Your choice is in.") : why + (d.Voting ? " The most votes wins." : ""), 15, PageParts.Quiet, 8).With(t => t.TextWrapping = TextWrapping.Wrap));
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            foreach (var boon in d.Offers)
            {
                var card = new StackPanel { Width = 214 };
                card.Children.Add(PageParts.Text(boon.Name, 20, boon.Kind == BoonKind.Good ? "#a6e3a0" : PageParts.Bad, 2, bold: true));
                card.Children.Add(PageParts.Text(Boons.Describe(boon), 15, Palette.Paper, 8).With(t => { t.TextWrapping = TextWrapping.Wrap; t.MinHeight = 66; }));
                var button = PageParts.Button(d.Voting ? "Vote" : "Give it", $"Boon_{d.Recipient}_{boon.Id}", () => decide(d.Recipient, boon.Id, d.Voting));
                button.SetReason(d.Made ? "Already chosen." : null);
                card.Children.Add(button);
                var plate = Plate(card, false, d.Made ? 0.6 : 1);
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
        return new RogueBoardPage("Boons for the round", lead, left, stack);
    }

    /// <summary>The end of a competitive run: the standings (E9-q6), best first, the winner named. <paramref name="back"/> returns to the lobby.</summary>
    internal static RogueBoardPage Standings(RogueView view, int myId, Action back)
    {
        var ordered = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed);
        string winner = ordered.Count > 0 ? NameOf(view, ordered[0].Id) : "";
        string lead = ordered.Count > 0 && ordered[0].Id == myId ? "You won the run!" : $"{winner} won the run.";
        var stack = new StackPanel();
        stack.Children.Add(Scoreboard(view, myId, gate: false));
        stack.Children.Add(PageParts.Text("A fight is 1 point, a PvP win 3, a boss 5, a floor cleared 2. Ties go to the PvP points.", 14, PageParts.Quiet, 0).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 8, 0, 0); }));
        var go = RunParts.Big("Back to the lobby", "StandingsBack", back);
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292));
        return new RogueBoardPage("Final standings", lead, left, stack, go, escape: back);
    }

    // ---- co-op pages ----

    /// <summary>A co-op page that only waits (the run is starting, a vote is in): the wizard on the left, the party on the right.</summary>
    internal static RogueBoardPage CoopWait(RogueView view, int myId, string title, string lead)
    {
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292));
        return new RogueBoardPage(title, lead, left, Party(view, myId, 520));
    }

    /// <summary>The end of a co-op run: cleared or fallen, with the party as it ended.</summary>
    internal static RogueBoardPage CoopOver(RogueView view, int myId, Action back)
    {
        string lead = view.Cleared ? "The floor's boss is down. The whole party stands." : "The whole party fell. The run is over.";
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292));
        return new RogueBoardPage(view.Cleared ? "Floor cleared" : "The run is over", lead, left, Party(view, myId, 520), RunParts.Big("Back to the lobby", "CoopOverBack", back), escape: back);
    }

    /// <summary>A non-fight node of a co-op run (<see cref="RoguePhase.AtNode"/>, W8): each player shops, picks or reads on their OWN run and then presses Move on; the party goes on when
    /// every wizard has. Every button is a call on the lobby, so the choice travels and applies on every computer.</summary>
    internal static RogueBoardPage CoopNode(RogueView view, int myId, Lobby lobby, ContentPack pack)
    {
        var stack = new StackPanel();
        var kind = view.NodeKind ?? EventKind.Campfire;
        string title = RunParts.KindName(kind);
        string lead;
        bool iAmDone = view.Done.Contains(myId);
        switch (kind)
        {
            case EventKind.Bazaar when view.Shop is { } shop:
                lead = $"Shop on your own gold ({view.Me.Gold}). Each wizard has their own shelves.";
                foreach (var offer in shop.Spells)
                {
                    var line = new DockPanel();
                    var buy = PageParts.Button($"Buy for {offer.Price}", $"Buy_{offer.Spell.Id}", () => lobby.BuySpell(offer.Spell.Id));
                    buy.SetReason(view.Me.Gold < offer.Price ? "Not enough gold." : null);
                    DockPanel.SetDock(buy, Dock.Right);
                    line.Children.Add(buy);
                    line.Children.Add(PageParts.Text($"{offer.Spell.Name}, level {offer.Spell.Level}", 18, Palette.Paper, 0).With(t => t.VerticalAlignment = VerticalAlignment.Center));
                    stack.Children.Add(Plate(line, false));
                }
                stack.Children.Add(PageParts.Button("Reroll the shelves", "RerollShelves", lobby.RerollShop).With(b => b.Margin = new Thickness(0, 8, 0, 0)));
                break;
            case EventKind.Treasure when view.Chest is { } chest:
                lead = "A treasure chest. Take one piece of its gear for your own wizard.";
                foreach (string id in chest.GearPicks)
                {
                    string name = pack.Gear.FirstOrDefault(g => g.Id == id)?.Name ?? id;
                    var line = new DockPanel();
                    var take = PageParts.Button("Take", $"Gear_{id}", () => lobby.TakeGear(id));
                    DockPanel.SetDock(take, Dock.Right);
                    line.Children.Add(take);
                    line.Children.Add(PageParts.Text(name, 18, Palette.Paper, 0).With(t => t.VerticalAlignment = VerticalAlignment.Center));
                    stack.Children.Add(Plate(line, false));
                }
                if (chest.GearPicks.Count == 0) stack.Children.Add(PageParts.Text("The chest is empty: no gear for you at this level.", 18, Palette.Paper, 0));
                break;
            case EventKind.Mystery when view.Story is { } story:
                lead = story.Intro;
                title = story.Title;
                if (view.StoryTaken is { } told) stack.Children.Add(PageParts.Text(told.Words, 18, Palette.Gold, 8).With(t => t.TextWrapping = TextWrapping.Wrap));
                else
                    for (int i = 0; i < story.Choices.Count; i++)
                    {
                        int choice = i;
                        stack.Children.Add(PageParts.Button(story.Choices[i].Label, $"Story_{i}", () => lobby.ChooseStory(choice)).With(b => b.Margin = new Thickness(0, 0, 0, 8)));
                    }
                break;
            case EventKind.Dungeon when view.DungeonPrize is { } prize:
                lead = "The dungeon is cleared. Take your prize: pieces of gear, and a pack of the kind you choose.";
                foreach (var pick in prize.GearPicks)
                    foreach (string id in pick)
                    {
                        string name = pack.Gear.FirstOrDefault(g => g.Id == id)?.Name ?? id;
                        stack.Children.Add(PageParts.Button($"Take {name}", $"Gear_{id}", () => lobby.TakeGear(id)).With(b => b.Margin = new Thickness(0, 0, 0, 4)));
                    }
                foreach (var option in prize.Packs)
                    stack.Children.Add(PageParts.Button($"{option.Name} pack", $"Pack_{option.Kind}", () => lobby.TakeDungeonPack(option.Kind)).With(b => b.Margin = new Thickness(0, 4, 8, 0)));
                break;
            default:
                lead = kind == EventKind.Campfire ? "The party rests by the fire: every wizard is mended." : "Nothing here but the road on.";
                break;
        }
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292));
        left.Children.Add(Party(view, myId, 292).With(p => p.Margin = new Thickness(0, 14, 0, 0)));
        var leave = RunParts.Big(iAmDone ? "Waiting for the party..." : "Move on", "NodeLeave", lobby.LeaveNode);
        leave.SetReason(iAmDone ? "You are ready. The party goes on when everyone is." : null);
        return new RogueBoardPage(title, lead, left, stack, leave);
    }
}
