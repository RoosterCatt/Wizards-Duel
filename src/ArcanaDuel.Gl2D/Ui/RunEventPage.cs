using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The events of a map node that are not a plain duel: Bazaar, Campfire, Chest, Mystery and Dungeon. The page asks <see cref="Bazaar"/>, <see cref="RunEvents"/>,
/// <see cref="Mystery"/> and <see cref="RunDuels"/> for everything that happens and shows the answer. A fight (of a mystery or a dungeon) is played by the router:
/// the page raises <see cref="FightWanted"/> and takes the result back in <see cref="FightEnded"/>. The page ends with <see cref="Finished"/>: the step to take on.
/// The Gl2D twin of the WPF <c>RunEventPage</c>. The boards of the page are asked for by the names the WPF automation ids have (<see cref="Button"/>: "CampRest", "BazaarBuy_0" ...).
/// </summary>
internal sealed class RunEventPage : ScreenPage
{
    private const double SellWidth = 330, SellMost = 420;

    private RogueRun _run;
    private MapNode _node;                      // the node as it is played: a question mark that turned into a campfire is a campfire from then on
    private readonly ContentPack _pack;
    private readonly Border _view = new();
    private readonly Border _headHolder = new();
    private readonly Dictionary<string, ActionButton> _buttons = new();
    private readonly Dictionary<string, ActionButton> _building = new();      // the boards of the view being built: they are the page's own when it is shown
    private string _heading;

    // Bazaar
    private BazaarStock _stock = new(Array.Empty<BazaarOffer>(), Array.Empty<string>());
    private int _rerolls;
    private string _note = "";

    // Mystery
    private MysteryOutcome? _outcome;
    private Story? _story;                      // the story a question mark turned into, and what the picked choice gave
    private StoryResult? _storyResult;

    // Dungeon
    private IReadOnlyList<DungeonFight>? _fights;
    private int _fightNo;
    private readonly List<int> _levels = new();
    private bool _fighting;                     // a fight of this page is being played by the router

    // Chest
    private ChestResult? _chest;

    /// <summary>The event is over: the step to go on with (its run has the node finished, or the run is over).</summary>
    public event Action<StepResult>? Finished;
    /// <summary>Play this fight: the plan, and the node it is for (the node's kind says PvE or PvP).</summary>
    public event Action<RunDuelPlan, MapNode>? FightWanted;
    public event Action? Closed;

    public RunEventPage(RogueRun run, MapNode node, ContentPack pack)
    {
        (_run, _node, _pack) = (run, node, pack);
        _heading = RunParts.KindName(node.Kind);
        RunParts.Rows(Body, _headHolder, _view);       // the head is filled by Show
        switch (node.Kind)
        {
            case EventKind.Bazaar: Arrive(); ShowBazaar(); break;
            case EventKind.Campfire: ShowCampfire(); break;
            case EventKind.Treasure: ShowChest(); break;
            case EventKind.Mystery: _outcome = Mystery.Roll(_run, node); Outcome(_outcome); break;
            case EventKind.Dungeon:
                _fights = RunEvents.DungeonFights(_run, node, pack);
                ShowDungeon();
                break;
            default: throw new ArgumentException($"A {node.Kind} node is a plain duel, not an event page.", nameof(node));
        }
    }

    protected override void Leave() => Closed?.Invoke();

    internal RogueRun Run => _run;
    /// <summary>What this page is now: the node's own kind, or what a question mark turned into.</summary>
    internal EventKind Kind => _node.Kind;
    internal MysteryOutcome? Rolled => _outcome;
    internal Story? TheStory => _story;
    internal StoryResult? StoryGave => _storyResult;
    internal int Rerolls => _rerolls;
    internal string Note => _note;
    internal BazaarStock Stock => _stock;
    internal int DungeonFightNumber => _fightNo + 1;

    /// <summary>The board of the page the WPF game gives this automation id ("CampRest", "CampStrengthen", "ChestOpen", "EventContinue", "EventFight", "EventTakePrize", "BazaarBuy_0",
    /// "BazaarReroll", "BazaarLeave", "BazaarSell_&lt;spell id&gt;"), or null when the page shows none.</summary>
    internal ActionButton? Button(string id) => _buttons.GetValueOrDefault(id);
    /// <summary>The ids of the boards of the page now.</summary>
    internal IReadOnlyCollection<string> ButtonIds => _buttons.Keys;

    private ActionButton Named(string id, ActionButton button)
    {
        _building[id] = button;
        return button;
    }

    private void Show(Element body, string? heading = null)
    {
        if (heading is not null) _heading = heading;
        _buttons.Clear();
        foreach (var (id, button) in _building) _buttons[id] = button;
        _building.Clear();
        var head = RunParts.Head(_heading, null);
        var standing = PageParts.Text($"   {RunParts.Standing(_run)}", 17, PageParts.Quiet);
        standing.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(standing);
        _headHolder.Child = head;
        _view.Child = PageParts.Scroll(body, VerticalAlignment.Top);
        OwnerHost?.InvalidateLayout();
    }

    private static StackPanel Column() => new() { HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 700, MaxWidth = 900, Margin = new Thickness(14, 6, 14, 16) };

    private static ActionButton Go(string text, Action click, bool primary = true)
    {
        var b = PageParts.Button(text, click, primary);
        b.FontSize = 20;
        b.Padding = new Thickness(26, 8, 26, 10);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.Margin = new Thickness(0, 6, 12, 6);
        return b;
    }

    private StepResult Done(RogueRun run) => new(run, RunOver: false, OffersReward: false);

    // ---- a question mark ----

    private void Outcome(MysteryOutcome outcome)
    {
        var node = _node;
        switch (outcome.Kind)
        {
            case MysteryKind.Event:
                var kind = outcome.Event!.Value;
                _node = node with { Kind = kind };
                switch (kind)
                {
                    case EventKind.Bazaar: Arrive(); ShowBazaar("Mystery: a bazaar"); break;
                    case EventKind.Campfire: ShowCampfire("Mystery: a campfire"); break;
                    case EventKind.Treasure: ShowChest("Mystery: a chest"); break;
                    default:
                        ShowFight("Mystery: a fight", kind == EventKind.PvPDuel ? "A wizard steps out and challenges you." : "Enemies bar the road.", RunDuels.Duel(_run, _node, _pack));
                        break;
                }
                break;
            case MysteryKind.Story:
                ShowStory(outcome);
                break;
            default:
                string words = outcome.Kind switch
                {
                    MysteryKind.PvP => $"A wizard of level {outcome.WizardLevel} challenges you to a duel.",
                    MysteryKind.Team => $"A team fight, {outcome.TeamSize} against {outcome.TeamSize}. Computer wizards stand at your side.",
                    MysteryKind.Ambush => $"An ambush! {outcome.Enemies} enemies leap out at you.",
                    _ => "A miniboss blocks the road.",
                };
                ShowFight("Mystery", words, RunDuels.ForMystery(_run, node, _pack, outcome));
                break;
        }
    }

    // ---- a story ----

    /// <summary>The story the question mark rolled: its words and its three choices (<c>StoryChoice_0</c> to <c>StoryChoice_2</c>). The page only shows it and passes the click:
    /// <see cref="Stories.Resolve"/> gives the reward, and <c>EventContinue</c> then ends the event with the step it made.</summary>
    private void ShowStory(MysteryOutcome outcome)
    {
        var story = Stories.For(outcome);
        _story = story;
        var col = Column();
        col.MinWidth = 900;                     // the story and what came of it stand in the same place
        col.Children.Add(PageParts.Text(story.Title, 23, Palette.Paper, 6, bold: true));
        col.Children.Add(RunParts.Words(story.Intro, 19, Palette.Paper, 12));
        for (int i = 0; i < story.Choices.Count; i++)
        {
            int at = i;
            col.Children.Add(Named($"StoryChoice_{i}", Go(story.Choices[i].Label, () => Choose(at), primary: false)));
        }
        Show(col, "Mystery: a story");
    }

    /// <summary>The player picks one of the story's three choices: the reward is given by <see cref="Stories.Resolve"/>, and what happened is shown.</summary>
    internal void Choose(int choice)
    {
        if (_story is null || _storyResult is not null || choice < 0 || choice >= _story.Choices.Count) return;
        _storyResult = Stories.Resolve(_run, _node, _pack, _outcome!.StorySeed, choice);
        var col = Column();
        col.MinWidth = 900;
        col.Children.Add(PageParts.Text(_story.Title, 23, Palette.Paper, 6, bold: true));
        col.Children.Add(RunParts.Words(_story.Choices[choice].Label, 18, PageParts.Quiet, 6));
        col.Children.Add(RunParts.Words(_storyResult.Words, 19, Palette.Paper, 12));
        col.Children.Add(Named("EventContinue", Go("Continue", () => Finished?.Invoke(_storyResult.Step))));
        Show(col, "Mystery: a story");
    }

    private void ShowFight(string heading, string words, RunDuelPlan plan)
    {
        var col = Column();
        col.Children.Add(RunParts.Words(words, 20, Palette.Paper, 10));
        col.Children.Add(Named("EventFight", Go("Fight", () => { _fighting = true; FightWanted?.Invoke(plan, _node); })));
        Show(col, heading);
    }

    /// <summary>The router played the fight this page asked for; <paramref name="step"/> is what <see cref="RunEvents.AfterDuel"/> made of it.</summary>
    internal void FightEnded(StepResult step)
    {
        if (!_fighting) return;
        _fighting = false;
        if (_fights is null || step.RunOver || !step.OffersReward) { Finished?.Invoke(step); return; }     // a mystery fight; or a dungeon that was lost or fled
        _run = step.Run;
        _levels.AddRange(step.LevelsReached);
        if (++_fightNo < _fights.Count) ShowDungeon(); else ShowDungeonPrize();
    }

    // ---- a dungeon ----

    private void ShowDungeon()
    {
        var fight = _fights![_fightNo];
        string who = fight.Kind switch { FightKind.Regular => "Regular enemies", FightKind.Elite => "Elite enemies", _ => "The miniboss" };
        var col = Column();
        col.Children.Add(RunParts.Words($"Fight {_fightNo + 1} of {_fights.Count}: {who}.", 21, Palette.Paper, 6));
        col.Children.Add(RunParts.Words("Your health carries from fight to fight. The dungeon is saved only when you finish it: leave in the middle and you start it again.", 16, PageParts.Quiet, 10));
        col.Children.Add(Named("EventFight", Go("Fight", () => { _fighting = true; FightWanted?.Invoke(fight.Duel, _node); })));
        Show(col, "Dungeon");
    }

    private void ShowDungeonPrize()
    {
        var prize = RunEvents.DungeonRewards(_run, _node, _pack);
        var cards = new List<Spell>();
        if (prize.SchoolSpell is { } s) cards.Add(s);
        cards.AddRange(prize.Pack);
        var col = Column();
        col.Children.Add(RunParts.Words("The dungeon is cleared. Your prize: the best spell of your school you can use, and a pack of cards.", 20, Palette.Paper, 10));
        col.Children.Add(RunParts.Rows(cards.Select(card => RunParts.Card(card, _run.Level, 0.62)), 6));
        col.Children.Add(RunParts.Words("Gear to pick from comes with a later update.", 15, PageParts.Quiet, 6));
        col.Children.Add(Named("EventTakePrize", Go("Take the prize", () =>
        {
            var run = Runs.WithCards(_run, cards);
            Finished?.Invoke(new StepResult(run, RunOver: false, OffersReward: false) { LevelsReached = _levels.ToArray() });
        })));
        Show(col, "Dungeon cleared");
    }

    // ---- a campfire ----

    private void ShowCampfire(string? heading = null)
    {
        var col = Column();
        var picture = RunParts.Picture(EventKind.Campfire, _run.School, 200);
        picture.HorizontalAlignment = HorizontalAlignment.Left;
        col.Children.Add(picture);
        col.Children.Add(RunParts.Words($"You rest at the fire. Health {_run.Health} of {RunParts.MaxHealth(_run)}.", 20, Palette.Paper, 10));
        var rest = Go("Rest: health +60%", () => Finished?.Invoke(RunEvents.Rest(_run, _node)));
        var train = Go("Strengthen: the XP of two elites", () => Finished?.Invoke(RunEvents.Strengthen(_run, _node, Runs.EliteXp(_node.Level))), primary: false);
        col.Children.Add(Named("CampRest", rest));
        col.Children.Add(Named("CampStrengthen", train));
        Show(col, heading ?? "Campfire");
    }

    // ---- a chest ----

    private void ShowChest(string? heading = null)
    {
        var col = Column();
        var picture = RunParts.Picture(EventKind.Treasure, _run.School, 200);
        picture.HorizontalAlignment = HorizontalAlignment.Left;
        col.Children.Add(picture);
        if (_chest is null)
        {
            col.Children.Add(RunParts.Words("A treasure chest.", 20, Palette.Paper, 10));
            col.Children.Add(Named("ChestOpen", Go("Open the chest", () => { _chest = RunEvents.Chest(_run, _node); ShowChest(heading); })));
        }
        else
        {
            col.Children.Add(RunParts.Words(_chest.GearPicks.Count == 0 ? "The chest holds nothing to wear yet: gear comes with a later update." : "The chest holds gear.", 20, Palette.Paper, 10));
            col.Children.Add(Named("EventContinue", Go("Continue", () => Finished?.Invoke(_chest.Step))));
        }
        Show(col, heading ?? "Chest");
    }

    // ---- the bazaar ----

    private void Arrive()
    {
        _run = Bazaar.Arrive(_run);
        _stock = Bazaar.Stock(_run, _node, _pack, 0);
    }

    internal void Buy(int index)
    {
        if (index < 0 || index >= _stock.Spells.Count) return;
        var offer = _stock.Spells[index];
        var deal = Bazaar.Buy(_run, _stock, offer);
        _note = deal.Ok ? $"You bought {offer.Spell.Name}." : deal.Why ?? "";
        if (deal.Ok) (_run, _stock) = (deal.Run, deal.Stock!);
        ShowBazaar();
    }

    internal void Sell(string spellId)
    {
        if (_pack.AnySpell(spellId) is not { } spell) return;
        if (Runs.FreeCopies(_run, spellId) < 1) { _note = $"Every copy of {spell.Name} you own is in your deck."; ShowBazaar(); return; }
        var deal = Bazaar.Sell(_run, spell);
        _note = deal.Ok ? $"You sold {spell.Name} for {Bazaar.SpellSellPrice(spell)} gold." : deal.Why ?? "";
        if (deal.Ok) _run = deal.Run;
        ShowBazaar();
    }

    internal void Reroll()
    {
        var deal = Bazaar.Reroll(_run, _rerolls);
        _note = deal.Ok ? "The shelves are new." : deal.Why ?? "";
        if (deal.Ok)
        {
            _run = deal.Run;
            _stock = Bazaar.Stock(_run, _node, _pack, ++_rerolls);
        }
        ShowBazaar();
    }

    /// <summary>Leaves the bazaar (the "Leave the bazaar" board): the node is finished.</summary>
    internal void LeaveBazaar() => Finished?.Invoke(Done(RunEvents.Finished(_run, _node)));

    private void ShowBazaar(string? heading = null)
    {
        _heading = heading ?? _heading;
        var grid = new Grid { Margin = new Thickness(10, 4, 10, 12) };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));      // a grid with only a star row has no height of its own in the toolkit
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(SellWidth)));

        var shop = new StackPanel();
        shop.Children.Add(PageParts.Text($"For sale. You have {_run.Gold} gold.", 20, Palette.Paper, 6, bold: true));
        var shelves = new WrapPanel();
        var buttons = new List<(string Id, ActionButton Button)>();
        for (int i = 0; i < _stock.Spells.Count; i++)
        {
            var offer = _stock.Spells[i];
            var column = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
            column.Children.Add(RunParts.Card(offer.Spell, _run.Level, 0.72));
            int at = i;
            var buy = PageParts.Button($"Buy {offer.Price}", () => Buy(at));
            buy.HorizontalAlignment = HorizontalAlignment.Center;
            buy.SetReason(_run.Gold >= offer.Price ? null : $"It costs {offer.Price} gold.");
            column.Children.Add(buy);
            buttons.Add(($"BazaarBuy_{i}", buy));
            shelves.Children.Add(column);
        }
        if (_stock.Spells.Count == 0) shop.Children.Add(RunParts.Words("The shelves are empty.", 17, PageParts.Quiet));
        shop.Children.Add(shelves);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
        int price = Bazaar.RerollPrice(_rerolls);
        var reroll = PageParts.Button($"Reroll the shelves ({price} gold)", Reroll);
        reroll.SetReason(_run.Gold >= price ? null : $"A reroll costs {price} gold.");
        actions.Children.Add(reroll);
        var leave = Go("Leave the bazaar", LeaveBazaar);
        (leave.Margin, leave.FontSize, leave.Padding) = (new Thickness(14, 0, 0, 0), 19, new Thickness(18, 8, 18, 9));
        actions.Children.Add(leave);
        shop.Children.Add(actions);
        shop.Children.Add(RunParts.Words(_note, 16, PageParts.Quiet, 4));
        grid.Children.Add(shop);

        var sell = new StackPanel();
        sell.Children.Add(PageParts.Text("Sell your cards", 19, Palette.Paper, 4, bold: true));
        var owned = _run.Collection.Keys.Select(id => (Id: id, Spell: _pack.AnySpell(id))).Where(x => x.Spell?.Level is not null && Runs.FreeCopies(_run, x.Id) > 0)
            .OrderBy(x => x.Spell!.Name).ToArray();
        if (owned.Length == 0) sell.Children.Add(RunParts.Words("You have no card to sell.", 15, PageParts.Quiet));
        foreach (var (id, spell) in owned)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            string captured = id;
            var btn = PageParts.Button($"Sell {Bazaar.SpellSellPrice(spell!)}", () => Sell(captured));
            btn.FontSize = 15;
            btn.Padding = new Thickness(10, 3, 10, 4);
            DockPanel.SetDock(btn, Dock.Right);
            line.Children.Add(btn);
            buttons.Add(($"BazaarSell_{id}", btn));
            string words = $"{spell!.Name} x{Runs.FreeCopies(_run, id)}";
            line.Children.Add(new LobbyPage.Trimmed(PageParts.Text(words, 16, Palette.Paper), words, 16 * PageParts.TextScale, false) { VerticalAlignment = VerticalAlignment.Center });
            sell.Children.Add(line);
        }
        // The list scrolls past 420 high. The toolkit's scroll box is as high as it is offered, so it is given the height of its content (up to that most).
        sell.Measure(new Size(SellWidth, double.PositiveInfinity));
        var scroll = new ScrollViewer { Content = sell, Height = Math.Min(SellMost, sell.DesiredSize.Height) };
        var sellBoard = RunParts.Board(scroll);
        Grid.SetColumn(sellBoard, 1);
        sellBoard.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(sellBoard);
        Show(grid);
        grid.HorizontalAlignment = HorizontalAlignment.Stretch;           // a grid with a star column has no width of its own, so it is not centred but fills the page
        _buttons["BazaarReroll"] = reroll;
        _buttons["BazaarLeave"] = leave;
        foreach (var (id, button) in buttons) _buttons[id] = button;
    }
}
