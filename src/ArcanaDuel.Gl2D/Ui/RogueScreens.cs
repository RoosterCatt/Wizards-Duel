using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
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
    public IReadOnlyDictionary<string, ActionButton> Buttons { get; }

    public RogueBoardPage(string title, string lead, Element left, Element right, Element? actions = null, Action? escape = null, IReadOnlyDictionary<string, ActionButton>? buttons = null)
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
        if (actions is not null)
        {
            DockPanel.SetDock(actions, Dock.Bottom);
            dock.Children.Add(actions);
        }
        dock.Children.Add(new ScrollViewer { Content = right });
        var board = RunParts.Board(dock, new Thickness(8, 4, 8, 4));
        Grid.SetColumn(board, 1);
        body.Children.Add(board);
        RunParts.Rows(Body, RunParts.Head(title, null), body);
    }

    private readonly Action? _escape;

    /// <summary>Esc where nobody listens to the Menu: the page's own way out (the end pages go back to the lobby).</summary>
    protected override void Leave() => _escape?.Invoke();
}

/// <summary>The pages and boards of a roguelike run in a lobby, built from a <see cref="RogueView"/> and the local player's lobby id. The Gl2D twin of the WPF <c>RogueScreens</c>.</summary>
internal static class RogueScreens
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
        stack.Children.Add(RunParts.Wizard(view.Me, 292));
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
            string status = member is { Left: true } ? "Left: the computer plays on"
                : !gate ? $"{score.Fights} fights, {score.PvPWins} PvP wins, {score.Bosses} boss, {score.ArcsCleared} floor"
                : view.Waiting.Contains(id) ? "Still on the way" : "At the gate, waiting";
            if (!compact) words.Children.Add(PageParts.Text(status, 13, gate && !view.Waiting.Contains(id) && member is { Left: false } ? "#a6e3a0" : PageParts.Quiet, 0));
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
            words.Children.Add(Bar(width - 60, m.MaxHealth <= 0 ? 0 : (double)m.Health / m.MaxHealth, m.Down ? "#8a4a4a" : "#5fae5a"));
            string state = m.Left ? "Left: the computer plays" : m.Down ? "Knocked out: back after the next win" : $"Health {m.Health} of {m.MaxHealth}, {m.Gold} gold";
            words.Children.Add(PageParts.Text(state, 12, m.Down ? PageParts.Bad : PageParts.Quiet, 0));
            line.Children.Add(words);
            stack.Children.Add(Plate(line, m.Id == myId, m.Down || m.Left ? 0.8 : 1));
        }
        return stack;
    }

    // ---- competitive pages ----

    /// <summary>Waiting at a PvP round's gate (E9-q5), or for the duels and the boons of one: the live scoreboard and, while the round is still gathering, who has not arrived.</summary>
    internal static RogueBoardPage Wait(RogueView view, int myId, string title, string lead) =>
        new(title, lead, Me(view), Scoreboard(view, myId, gate: view.Contest == ContestPhase.Running && view.Waiting.Count > 0));

    /// <summary>The PvP round's boon award (E9): for each decision the local player owes — a pick for the opponent they choose for, a vote for the odd one out — three boons with a button each.
    /// A decision already made shows what is still being waited on. <paramref name="decide"/> gets (recipient, boon id, voting).</summary>
    internal static RogueBoardPage BoonAward(RogueView view, int myId, Action<int, string, bool> decide, bool changing = false, Action? change = null)
    {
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
                var button = PageParts.Button(d.Voting ? "Vote" : "Give it", () => decide(recipient, boon.Id, d.Voting));
                button.SetReason(shut ? "Already chosen. Press Back to change it." : null);
                keys[$"Boon_{d.Recipient}_{boon.Id}"] = button;
                card.Children.Add(button);
                var plate = Plate(card, false, shut ? 0.6 : 1);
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
    internal static RogueBoardPage Standings(RogueView view, int myId, Action back)
    {
        var ordered = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed);
        string winner = ordered.Count > 0 ? NameOf(view, ordered[0].Id) : "";
        string lead = ordered.Count > 0 && ordered[0].Id == myId ? "You won the run!" : $"{winner} won the run.";
        var stack = new StackPanel();
        stack.Children.Add(Scoreboard(view, myId, gate: false));
        stack.Children.Add(PageParts.Text("A fight is 1 point, a PvP win 3, a boss 5, a floor cleared 2. Ties go to the PvP points.", 14, PageParts.Quiet, 0).Above(8));
        var go = RunParts.Big("Back to the lobby", back);
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292));
        return new RogueBoardPage("Final standings", lead, left, stack, go, escape: back, buttons: new Dictionary<string, ActionButton> { ["StandingsBack"] = go });
    }

    // ---- co-op pages ----

    /// <summary>A co-op page that only waits (the run is starting, a vote is in): the wizard on the left, the party on the right.</summary>
    internal static RogueBoardPage CoopWait(RogueView view, int myId, string title, string lead, Action? back = null)
    {
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292));
        if (back is null) return new RogueBoardPage(title, lead, left, Party(view, myId, 520));
        // [F2/V4] A vote that is in can still be changed: Back returns to the map, and the new vote travels like the first.
        var go = PageParts.Button("Back", back);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        return new RogueBoardPage(title, lead, left, Party(view, myId, 520), go, buttons: new Dictionary<string, ActionButton> { ["VoteBack"] = go });
    }

    /// <summary>The end of a co-op run: cleared or fallen, with the party as it ended.</summary>
    internal static RogueBoardPage CoopOver(RogueView view, int myId, Action back)
    {
        string lead = view.Cleared ? "The floor's boss is down. The whole party stands." : "The whole party fell. The run is over.";
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292));
        var go = RunParts.Big("Back to the lobby", back);
        return new RogueBoardPage(view.Cleared ? "Floor cleared" : "The run is over", lead, left, Party(view, myId, 520), go, escape: back, buttons: new Dictionary<string, ActionButton> { ["CoopOverBack"] = go });
    }

    /// <summary>[F2/V5] The tabs of a co-op bazaar whose stock came from a pool file: the id suffix of each and its words (the spell tabs of the solo bazaar; no Gear tab online yet).</summary>
    internal static readonly (string Name, string Label)[] CoopBazaarTabs = { ("School", "Your school"), ("Universal", "Universal"), ("Other", "Other schools") };

    /// <summary>A non-fight node of a co-op run (<see cref="RoguePhase.AtNode"/>, W8): each player shops, picks or reads on their OWN run and then presses Move on; the party goes on when
    /// every wizard has. Every button is a call on the lobby, so the choice travels and applies on every computer.</summary>
    internal static RogueBoardPage CoopNode(RogueView view, int myId, Lobby lobby, ContentPack pack, CoopNodeState? state = null, Action? redraw = null)
    {
        state ??= new CoopNodeState();
        var keys = new Dictionary<string, ActionButton>();
        var stack = new StackPanel();
        var kind = view.NodeKind ?? EventKind.Campfire;
        string title = RunParts.KindName(kind);
        string lead;
        bool iAmDone = view.Done.Contains(myId);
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
            if (said is not null) PageParts.Say(said, chosen is null ? "" : $"You took {pack.Gear.FirstOrDefault(g => g.Id == chosen)?.Name ?? chosen}. It is in your bag: wear it from the backpack on the map.");
        }

        // [F2/V7+V8] A row of gear pieces to take one of: each is the solo page's tile (name, slot, level, school, stats, the item cards) with a Take board, and all its stats while the mouse rests on it.
        void GearChoice(string group, IReadOnlyList<string> ids, double width, int lines)
        {
            var items = new List<(string Key, ActionButton Button, string Idle)>();
            var said = RunParts.Words("", 16, Palette.Gold, 8);
            var row = new WrapPanel();
            foreach (string id in ids)
            {
                string gear = id;
                var take = Key($"Gear_{id}", PageParts.Button("Take", () => { state.Chosen[group] = gear; lobby.TakeGear(gear); Sync(group, items, said); }));
                items.Add((id, take, "Take"));
                var piece = pack.Gear.FirstOrDefault(g => g.Id == id);
                if (piece is null) { row.Children.Add(take); continue; }
                var tile = RunParts.GearTile(piece, pack, take, lines: lines, width: width);
                RunParts.GearTip(tile, piece, pack);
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
                // [F2/V8] The shelves show the cards as the solo bazaar does (the whole card, then Buy under it).
                var shelf = new WrapPanel();
                var shown = shop.Spells;
                if (shop.SchoolSpells.Count + shop.UniversalSpells.Count + shop.OtherSpells.Count > 0)
                {
                    // [F2/V5] The stock came from the host's pool file, so the shelves are tabs as in the solo bazaar (Your school / Universal / Other schools). The tab chosen is only what this screen
                    // shows (CoopNodeState.Tab): it changes nothing in the run, and a reroll keeps it. The Gear tab and the potion have no online buy yet, so they are not here.
                    var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                    foreach (var (name, label) in CoopBazaarTabs)
                    {
                        string tabName = name;
                        var tab = Key($"BazaarTab_{name}", PageParts.Button(label, () => { state.Tab = tabName; redraw?.Invoke(); }));
                        (tab.FontSize, tab.Padding, tab.Margin, tab.Picked) = (17, new Thickness(14, 4, 14, 5), new Thickness(0, 0, 8, 0), name == state.Tab);
                        tabs.Children.Add(tab);
                    }
                    stack.Children.Add(tabs);
                    stack.Children.Add(PageParts.Text("Gear is not bought in a party run yet.", 14, PageParts.Quiet, 6));
                    shown = state.Tab switch { "Universal" => shop.UniversalSpells, "Other" => shop.OtherSpells, _ => shop.SchoolSpells };
                }
                foreach (var offer in shown)
                {
                    var column = new StackPanel { Margin = new Thickness(2, 0, 2, 4) };
                    column.Children.Add(RunParts.Card(offer.Spell, view.Me.Level, 0.65));
                    string id = offer.Spell.Id;
                    var buy = Key($"Buy_{id}", PageParts.Button($"Buy {offer.Price}", () => lobby.BuySpell(id)));
                    buy.HorizontalAlignment = HorizontalAlignment.Center;
                    buy.SetReason(view.Me.Gold < offer.Price ? $"It costs {offer.Price} gold." : null);
                    column.Children.Add(buy);
                    shelf.Children.Add(column);
                }
                if (shown.Count == 0) shelf.Children.Add(PageParts.Text("The shelves are empty.", 17, PageParts.Quiet, 0));
                stack.Children.Add(shelf);
                // [F2/V5] A reroll costs 20 gold more each time (Bazaar.RerollPrice); the page counts the shelves it has seen change (CoopNodeState). Too little gold says so instead of doing nothing.
                int rerollPrice = Bazaar.RerollPrice(state.Rerolls);
                var reroll = Key("RerollShelves", PageParts.Button($"Reroll the shelves ({rerollPrice} gold)", lobby.RerollShop)).Above(8);
                reroll.SetReason(view.Me.Gold < rerollPrice ? $"A reroll costs {rerollPrice} gold and you have {view.Me.Gold}." : null);
                stack.Children.Add(reroll);
                break;
            case EventKind.Treasure when view.Chest is { } chest:
                lead = "A treasure chest. Take one piece of its gear for your own wizard.";
                if (chest.GearPicks.Count == 0) stack.Children.Add(PageParts.Text("The chest is empty: no gear for you at this level.", 18, Palette.Paper, 0));
                else GearChoice("chest", chest.GearPicks, 360, 9);
                break;
            case EventKind.Mystery when view.Story is { } story:
                lead = story.Intro;
                title = story.Title;
                if (view.StoryTaken is { } told) stack.Children.Add(PageParts.Text(told.Words, 18, Palette.Gold, 8));
                else
                    for (int i = 0; i < story.Choices.Count; i++)
                    {
                        int choice = i;
                        var button = Key($"Story_{i}", PageParts.Button(story.Choices[i].Label, () => lobby.ChooseStory(choice)));
                        button.Margin = new Thickness(0, 0, 0, 8);
                        stack.Children.Add(button);
                    }
                break;
            case EventKind.Dungeon when view.DungeonPrize is { } prize:
                lead = "The dungeon is cleared. Take your prize: pieces of gear, and a pack of the kind you choose.";
                for (int p = 0; p < prize.GearPicks.Count; p++)
                    if (prize.GearPicks[p].Count > 0)
                    {
                        stack.Children.Add(PageParts.Text(prize.GearPicks.Count > 1 ? $"Gear, pick {p + 1}: take one piece" : "Gear: take one piece", 18, Palette.Paper, 4, bold: true));
                        GearChoice($"dungeon{p}", prize.GearPicks[p], 250, 5);
                    }
                stack.Children.Add(PageParts.Text("A pack: take one kind", 18, Palette.Paper, 4, bold: true).Above(8));
                var packs = new List<(string Key, ActionButton Button, string Idle)>();
                var packRow = new WrapPanel();
                foreach (var option in prize.Packs)
                {
                    string packKind = option.Kind, idle = $"{option.Name} pack";
                    var button = Key($"Pack_{option.Kind}", PageParts.Button(idle, () => { state.Chosen["pack"] = packKind; lobby.TakeDungeonPack(packKind); Sync("pack", packs, null); }));
                    button.Margin = new Thickness(0, 4, 8, 0);
                    packs.Add((packKind, button, idle));
                    packRow.Children.Add(button);
                }
                stack.Children.Add(packRow);
                Sync("pack", packs, null);
                break;
            default:
                lead = kind == EventKind.Campfire ? "The party rests by the fire: every wizard is mended." : "Nothing here but the road on.";
                break;
        }
        var left = new StackPanel();
        left.Children.Add(RunParts.Wizard(view.Me, 292));
        var party = Party(view, myId, 292);
        party.Margin = new Thickness(0, 14, 0, 0);
        left.Children.Add(party);
        var leave = Key("NodeLeave", RunParts.Big(iAmDone ? "Waiting for the party..." : "Move on", lobby.LeaveNode));
        leave.SetReason(iAmDone ? "You are ready. The party goes on when everyone is." : null);
        return new RogueBoardPage(title, lead, left, stack, leave, buttons: keys);
    }
}

/// <summary>
/// [F2] What the local player has done at the non-fight node of a co-op run they are at, kept by the router so a page drawn again from a newer view still shows it: the choice made in each
/// group of "take one" ("chest", "dungeon0", "pack") and how many times the shelves have been rerolled. It only REMEMBERS what the screen saw; Play decides what a take or a reroll does.
/// The view does not carry the number of rerolls, so they are counted from the views themselves: a reroll takes gold and puts a full set of cards on the shelves, a buy takes gold and takes
/// a card OFF them, and nothing else at a bazaar moves gold. (The price, 20 gold more each time, is then read from the count.)
/// </summary>
internal sealed class CoopNodeState
{
    /// <summary>The key taken in each group of "take one" at this node (a gear id, a pack kind).</summary>
    internal Dictionary<string, string> Chosen { get; } = new();
    /// <summary>The spell tab of the bazaar this screen shows ("School", "Universal", "Other"): only what is drawn, it travels nowhere.</summary>
    internal string Tab { get; set; } = "School";
    /// <summary>How many times the player's shelves have been rerolled at this bazaar.</summary>
    internal int Rerolls { get; private set; }

    private int? _cards, _gold;
    private bool _atNode;

    /// <summary>Reads a newer view: a new node (the party was not at one before) starts again; a bazaar's shelves and gold are compared with the last seen.</summary>
    internal void Observe(RogueView view)
    {
        if (view.Phase != RoguePhase.AtNode) { Reset(); return; }
        if (!_atNode) { Reset(); _atNode = true; }
        if (view.Shop is not { } shop) return;
        int cards = shop.Spells.Count, gold = view.Me.Gold;
        if (_gold is int goldBefore && _cards is int cardsBefore && gold < goldBefore && cards >= cardsBefore) Rerolls++;
        (_cards, _gold) = (cards, gold);
    }

    private void Reset()
    {
        Chosen.Clear();
        Tab = "School";
        Rerolls = 0;
        (_cards, _gold) = (null, null);
        _atNode = false;
    }
}
