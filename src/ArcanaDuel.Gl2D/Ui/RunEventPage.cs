using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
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
    private readonly Dictionary<string, Element> _tiles = new();                // the gear tiles of the view shown (by piece id; in a dungeon prize the same piece may be on one list only)
    private readonly Dictionary<string, Element> _tilesBuilding = new();
    private string _heading;

    // Bazaar
    private BazaarStock _stock = new(Array.Empty<BazaarOffer>(), Array.Empty<string>());
    private int _rerolls;
    private string _bazaarTab = "Gear";         // E4a-tabs: the tab shown (Gear / School / Universal / Other); kept across the page's rebuilds
    private SellTab _sellTab;                   // task 7.1: the open tab of the sell list; kept across the page's rebuilds, as is the place of the sell board
    private ScrollViewer? _sellScroll;
    private bool _tabbed;                       // E4a-tabs: the stock has the three spell tabs (a pool file); once seen, the page keeps its tabs for the visit
    private IReadOnlyDictionary<string, IReadOnlyList<string>> _gearRows = new Dictionary<string, IReadOnlyList<string>>();
    private string _note = "";

    // Mystery
    private MysteryOutcome? _outcome;
    private Story? _story;                      // the story a question mark turned into, and what the picked choice gave
    private StoryResult? _storyResult;
    private string? _storyPackKind;             // U26: the pack kind chosen for a story's pack reward (null = not chosen yet); the choice is shown before the reward is resolved

    // Dungeon
    private IReadOnlyList<DungeonFight>? _fights;
    private int _fightNo;
    private readonly List<int> _levels = new();
    private bool _fighting;                     // a fight of this page is being played by the router

    // Chest
    private ChestResult? _chest;

    // Dungeon prize: what it gives, and the gear piece taken from each of its picks (null = not yet)
    private DungeonReward? _prize;
    private string?[] _gearTaken = Array.Empty<string?>();
    private string? _packKind;                  // the kind of pack the player chose (Rewards.PackKinds id); null = not yet. Held only here: nothing is in the run until TakePrize.
    private CardDestination? _prizeDest;        // U36: where the prize cards go (Collection/MainDeck/Treasure); starts as the AddWonCardsToDeck setting says
    private CardDestination? _combineDest;      // U2/GF: where a combined upgrade goes (bazaar and campfire); starts as the AddWonCardsToDeck setting says

    /// <summary>The event is over: the step to go on with (its run has the node finished, or the run is over).</summary>
    public event Action<StepResult>? Finished;
    /// <summary>Play this fight: the plan, and the node it is for (the node's kind says PvE or PvP).</summary>
    public event Action<RunDuelPlan, MapNode>? FightWanted;
    public event Action? Closed;
    /// <summary>U31: the bazaar's Edit deck was pressed. The router shows the deck editor over <see cref="Run"/> and, when it is closed, hands the edited run back with <see cref="DeckEdited"/>.</summary>
    public event Action? DeckEditWanted;

    /// <summary>The setting "Add won cards to my deck" (P1 note 7): the router sets it from the settings; a card bought, a story's pack and a dungeon's prize go into the deck too when it is on and the limits allow.</summary>
    internal bool AddWonCardsToDeck { get; set; } = true;

    /// <summary>The setting "Equip new gear" (U38): the router sets it from the settings; the page's Equip tick starts as it says.</summary>
    internal bool EquipNewGear
    {
        get => _equipNewGear;
        set
        {
            _equipNewGear = value;
            if (_equip is null && _bazaarShown) ShowBazaar();       // the constructor already drew a bazaar with the default: draw it again with the setting's tick
        }
    }

    private bool _equipNewGear = true;
    private bool _bazaarShown;

    private bool? _equip;                       // U38: this page's Equip tick; null = not touched, so it follows the setting (set before the first gear page is drawn)
    private Sketch.OptionBox? _equipBuilding;   // the tick of the page being built; the page shows it from Show on (EquipBox)

    /// <summary>U38: the page's Equip tick. A gained piece (chest pick, dungeon prize, bazaar buy) is put on at once when this is on and <see cref="RunGear.WearsOnGain"/> allows it, else it goes to the bag.
    /// Starts as the "Equip new gear" setting says; changing it changes only this page's pieces, never the setting.</summary>
    internal bool Equip => _equip ?? _equipNewGear;

    /// <summary>The Equip tick box the page shows now (the WPF <c>EquipGear</c> box), or null when it shows none.</summary>
    internal Sketch.OptionBox? EquipBox { get; private set; }

    private Sketch.OptionBox NewEquipTick() => _equipBuilding = RunParts.EquipTick(Equip, on => _equip = on);

    private readonly bool _hasStash;
    private readonly int _stashedBefore;        // what the run had stashed when it came here: Take back gives only what was put in at this bazaar

    private readonly Boon? _boon;               // [E9] the competitive run's active boon (null = a solo run: every call below is then the one it always was)

    /// <param name="boon">[E9, competitive] The active boon: it scales the bazaar's spell prices, the campfire's rest and the fights this page seats (the same optional <see cref="Boon"/> the Play functions take). Null = solo, unchanged.</param>
    /// <param name="stash">[items 10 and 11] The bazaar has the gold stash: every run of the game, alone or [task 7.8] with others.</param>
    public RunEventPage(RogueRun run, MapNode node, ContentPack pack, Boon? boon = null, bool stash = false)
    {
        (_run, _node, _pack, _boon) = (run, node, pack, boon);
        (_hasStash, _stashedBefore) = (stash, run.Stashed);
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
    /// <summary>The chest once opened: its step and the gear to pick from.</summary>
    internal ChestResult? Chest => _chest;
    /// <summary>The prize of a cleared dungeon, and the piece picked from each list so far.</summary>
    internal DungeonReward? Prize => _prize;
    internal IReadOnlyList<string?> GearTaken => _gearTaken;
    /// <summary>The kind of pack chosen so far (null = none yet).</summary>
    internal string? PackChosen => _packKind;
    internal int DungeonFightNumber => _fightNo + 1;
    /// <summary>The gear tiles the page shows now (the "Gear_&lt;id&gt;" boards of WPF), by piece id.</summary>
    internal IReadOnlyDictionary<string, Element> GearTiles => _tiles;
    /// <summary>The piece ids the bazaar's Gear tab shows in each of its sections now: "Row1" (this level), "Row2" (the next level) and "Discount" (the WPF <c>BazaarGearRow1</c>, <c>BazaarGearRow2</c> and
    /// <c>BazaarGearDiscount</c> panels). A section with nothing in it is not there; none when the Gear tab is not the tab shown. Unlike <see cref="GearTiles"/> a piece on two sections counts in both.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyList<string>> GearRows => _gearRows;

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

    // The wizards of a fight as the page shows them (Foe_0, Mate_You, Mate_0 ... as the WPF automation ids), and the steps of a dungeon.
    private readonly Dictionary<string, Element> _seatTiles = new();
    private readonly Dictionary<string, Element> _seatTilesBuilding = new();
    private readonly List<Element> _steps = new();

    /// <summary>The boards of the wizards the page shows for a fight, by the name the WPF game gives them: <c>Foe_0</c>, <c>Mate_You</c>, <c>Mate_0</c>.</summary>
    internal IReadOnlyDictionary<string, Element> SeatTiles => _seatTiles;
    /// <summary>The three step boards of a dungeon page, in order (none on another page).</summary>
    internal IReadOnlyList<Element> DungeonSteps => _steps;
    /// <summary>The words that name what the told story gave ("Experience"), or null before a choice.</summary>
    internal TextBlock? RewardText { get; private set; }
    /// <summary>All the words on the page now (for a test to read what is shown).</summary>
    internal IEnumerable<string> Words() => AllWords(_view);

    private static IEnumerable<string> AllWords(Element root)
    {
        if (root is TextBlock t) yield return t.Text;
        foreach (var child in root.VisualChildren)
            foreach (string w in AllWords(child)) yield return w;
    }

    private void Show(Element body, string? heading = null)
    {
        if (heading is not null) _heading = heading;
        _buttons.Clear();
        foreach (var (id, button) in _building) _buttons[id] = button;
        _building.Clear();
        _tiles.Clear();
        foreach (var (id, tile) in _tilesBuilding) _tiles[id] = tile;
        _tilesBuilding.Clear();
        EquipBox = _equipBuilding;
        _equipBuilding = null;
        _seatTiles.Clear();
        foreach (var (id, tile) in _seatTilesBuilding) _seatTiles[id] = tile;
        _seatTilesBuilding.Clear();
        var head = RunParts.Head(_heading, null);
        var standing = PageParts.Text($"   {RunParts.Standing(_run, _pack)}", 17, PageParts.Quiet);
        standing.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(standing);
        _headHolder.Child = head;
        _view.Child = body;
        OwnerHost?.InvalidateLayout();
    }

    // ---- the purple potion (user 2026-12-22) ----

    private Action _again = () => { };          // draws the page that is on again, after a drink

    /// <summary>The run a drink changes: after an opened chest or a told story it is the one the page ends with.</summary>
    private RogueRun Held => _storyResult?.Step.Run ?? _chest?.Step.Run ?? _run;

    private ActionButton Bottles() => Named("Potion", RunParts.Potion(Held, _pack, DrinkPotion));

    internal void DrinkPotion()
    {
        var then = RunPotion.Drink(Held, _pack);
        if (ReferenceEquals(then, Held)) return;
        if (_storyResult is not null) _storyResult = _storyResult with { Step = _storyResult.Step with { Run = then } };
        else if (_chest is not null) _chest = _chest with { Step = _chest.Step with { Run = then } };
        // The page shows the wizard before the gift: full too, with the bottle gone.
        _run = ReferenceEquals(Held, _run) || _storyResult is null && _chest is null ? then : _run with { Health = RunParts.MaxHealth(_run), Mana = null, FullBottles = then.FullBottles };
        _note = RunWords.PotionDrunk(then);
        _again();
    }

    private StepResult Done(RogueRun run) => new(run, RunOver: false, OffersReward: false);

    /// <summary>A Big board that the page can be asked for by its WPF id.</summary>
    private ActionButton BigNamed(string id, string text, Action click, bool primary = true) => Named(id, RunParts.Big(text, click, primary));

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
                        ShowFight("Mystery: a fight", kind == EventKind.PvPDuel ? "A wizard steps out and challenges you." : "Enemies bar the road.", () => RunDuels.Duel(_run, _node, _pack, _boon), kind);
                        break;
                }
                break;
            case MysteryKind.Story:
                ShowStory(outcome);
                break;
            default:
                RunDuelPlan Fight() => RunDuels.ForMystery(_run, node, _pack, outcome, _boon);
                string words = outcome.Kind switch
                {
                    MysteryKind.PvP => $"A wizard of level {outcome.WizardLevel} challenges you to a duel.",
                    MysteryKind.Team => $"A team fight, {outcome.TeamSize} against {outcome.TeamSize}. Computer wizards stand at your side.",
                    MysteryKind.Ambush => RunWords.Ambush(Fight().Plan),
                    _ => "A miniboss blocks the road.",
                };
                ShowFight("Mystery", words, Fight, EventKind.Mystery);
                break;
        }
    }

    // ---- a story ----

    /// <summary>The story the question mark rolled: its words and its three choices (<c>StoryChoice_0</c> to <c>StoryChoice_2</c>). The page only shows it and passes the click:
    /// <see cref="Stories.Resolve"/> gives the reward, and <c>EventContinue</c> then ends the event with the step it made. What a choice gives is not told before it is chosen (C6): the page
    /// shows it afterwards.</summary>
    private void ShowStory(MysteryOutcome outcome)
    {
        _again = () => ShowStory(outcome);
        var story = Stories.For(outcome);
        _story = story;
        var choices = new StackPanel();
        var ask = PageParts.Text("What do you do?", 21, Palette.Paper, 6, bold: true);
        choices.Children.Add(ask);
        for (int i = 0; i < story.Choices.Count; i++)
        {
            int at = i;
            var b = Named($"StoryChoice_{i}", RunParts.Big(story.Choices[i].Label, () => Choose(at), primary: false));
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Margin = new Thickness(0, 6, 0, 6);
            b.FontSize = 26;
            b.Padding = new Thickness(30, 28, 30, 30);
            choices.Children.Add(b);
        }
        var surprise = PageParts.Text(RunWords.StorySurprise, 16, PageParts.Quiet, 0);
        surprise.Margin = new Thickness(0, 6, 0, 0);
        choices.Children.Add(surprise);
        Show(RunParts.Standard(_run, _pack, EventKind.Mystery, story.Title, story.Intro, choices, place: VerticalAlignment.Top, potion: Bottles()), "Mystery: a story");
    }

    /// <summary>The player picks one of the story's three choices: the reward is given by <see cref="Stories.Resolve"/>, and what happened is shown.</summary>
    internal void Choose(int choice)
    {
        if (_story is null || _storyResult is not null || choice < 0 || choice >= _story.Choices.Count) return;
        // [U26] A story pack first asks a 3-way kind choice (Universal / a school of your choice / the seeded "other"); the reward is resolved only once a kind is picked.
        if (_story.Choices[choice].Reward.Kind == StoryRewardKind.Pack && _storyPackKind is null)
        {
            var packKinds = RunRewards.StoryPackChoices(_run, _node, _pack);
            if (packKinds.Count > 0) { ShowStoryPackChoice(choice, packKinds); return; }
        }
        _storyResult = Stories.Resolve(_run, _node, _pack, _outcome!.StorySeed, choice, AddWonCardsToDeck, _storyPackKind, PoolLevelUps);
        ShowTold(choice);
    }

    private void ShowTold(int choice)
    {
        _again = () => ShowTold(choice);
        var told = new StackPanel();
        // The three choices again, the one taken marked: what you did, and what came of it under it.
        for (int i = 0; i < _story!.Choices.Count; i++)
        {
            bool taken = i == choice;
            told.Children.Add(new StickerBorder
            {
                Child = PageParts.Text(_story.Choices[i].Label, 22, taken ? Palette.Gold : PageParts.Quiet, 0, bold: taken), Padding = new Thickness(18, 12, 18, 13), Margin = new Thickness(0, 0, 0, 9),
                CornerRadius = new CornerRadius(9), Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, taken ? 0.55 : 0.9),
                BorderBrush = GlTheme.Brush(taken ? Sketch.Rim : Sketch.RimDull), BorderThickness = new Thickness(taken ? 3 : 2),
            });
        }
        var words = RunParts.Words(_storyResult!.Words, 24, Palette.Paper, 14);
        words.Margin = new Thickness(0, 10, 0, 16);
        told.Children.Add(words);
        var reward = new StackPanel { Orientation = Orientation.Horizontal };
        reward.Children.Add(PageParts.Text("Reward: ", 22, PageParts.Quiet, 0));
        RewardText = PageParts.Text(_story.Choices[choice].Reward.Name, 24, Palette.Gold, 0, bold: true);
        reward.Children.Add(RewardText);
        told.Children.Add(new StickerBorder
        {
            Child = reward, Padding = new Thickness(18, 10, 18, 12), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(10),
            Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        });
        var go = BigNamed("EventContinue", "Continue", () => Finished?.Invoke(_storyResult.Step));
        Show(RunParts.Standard(_run, _pack, EventKind.Mystery, _story.Title, null, told, go, place: VerticalAlignment.Top, potion: Bottles()), "Mystery: a story");
    }

    /// <summary>The pack kind chosen for a story's pack reward so far (U26), or null.</summary>
    internal string? StoryPackKind => _storyPackKind;

    /// <summary>[U26] The 3-way pack-kind choice shown before a story's pack reward is resolved: Universal, a school of your choice, or the seeded "other" kind. Picking one resolves the choice.</summary>
    private void ShowStoryPackChoice(int choice, IReadOnlyList<PackKindOption> options)
    {
        _again = () => ShowStoryPackChoice(choice, options);
        var panel = new StackPanel();
        void Group(string caption, IEnumerable<PackKindOption> opts)
        {
            var list = opts.ToArray();
            if (list.Length == 0) return;
            panel.Children.Add(PageParts.Text(caption, 18, Palette.Paper, 4, bold: true));
            var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
            foreach (var option in list)
            {
                string kind = option.Kind;
                var b = Named($"StoryPack_{kind}", PageParts.Button(option.Name, () => { _storyPackKind = kind; Choose(choice); }));
                b.Margin = new Thickness(0, 0, 8, 0);
                wrap.Children.Add(b);
            }
            panel.Children.Add(wrap);
        }
        Group("Universal:", options.Where(o => o.IsUniversal));
        Group("A school of your choice:", options.Where(o => o.IsSchool));
        Group("Or a surprise kind:", options.Where(o => !o.IsUniversal && !o.IsSchool));
        Show(RunParts.Standard(_run, _pack, EventKind.Mystery, _story!.Title, $"You found a pack of {RunRewards.CardCount(options.Max(o => o.Cards.Count))}. Choose its kind — you keep all of its cards.", panel, place: VerticalAlignment.Top, potion: Bottles()), "Mystery: a story");
    }

    private void ShowFight(string heading, string words, Func<RunDuelPlan> planned, EventKind picture)
    {
        _again = () => ShowFight(heading, words, planned, picture);
        var plan = planned();          // made again after a drink: it holds the health the wizard goes in with
        var seats = RunParts.Seats(_run, RunFoes.Mates(plan, _pack), RunFoes.Foes(plan, _pack), _seatTilesBuilding);
        var fight = BigNamed("EventFight", "Fight", () => { _fighting = true; FightWanted?.Invoke(plan, _node); });
        Show(RunParts.Standard(_run, _pack, picture, heading, words, seats, fight, potion: Bottles()), heading);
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

    private static readonly string[] FightNames = { "Regular enemies", "Elite enemies", "The miniboss" };

    private static int NameIndex(FightKind kind) => kind switch { FightKind.Regular => 0, FightKind.Elite => 1, _ => 2 };

    private void ShowDungeon()
    {
        _again = ShowDungeon;
        _fights = RunEvents.DungeonFights(_run, _node, _pack);          // made for the wizard as they are now: health and mana carry from fight to fight, as in a dungeon with others
        var fight = _fights![_fightNo];
        var content = new StackPanel();
        var steps = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        _steps.Clear();
        for (int i = 0; i < _fights.Count; i++)
        {
            int n = i;
            bool now = n == _fightNo, done = n < _fightNo;
            var words = PageParts.Text($"{n + 1}. {FightNames[NameIndex(_fights[i].Kind)]}{(done ? " (won)" : "")}", 17, now ? Palette.Gold : done ? PageParts.Quiet : Palette.Paper, 0, bold: now);
            var step = new StickerBorder
            {
                Child = words, Padding = new Thickness(14, 6, 14, 7), Margin = new Thickness(0, 0, 10, 0), CornerRadius = new CornerRadius(9),
                Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, now ? 0.55 : 0.9), BorderBrush = GlTheme.Brush(now ? Sketch.Rim : Sketch.RimDull), BorderThickness = new Thickness(now ? 3 : 2),
            };
            _steps.Add(step);
            steps.Children.Add(step);
        }
        content.Children.Add(steps);
        content.Children.Add(RunParts.Seats(_run, Array.Empty<FightSeatInfo>(), RunFoes.Foes(fight.Duel, _pack), _seatTilesBuilding, soloWidth: 236));
        var prize = RunParts.Words($"Prize for clearing all {_fights.Count}: {RunEvents.DungeonGearPicks} picks of gear ({RunEvents.DungeonGearChoices} pieces each), the best spell of your school you can use, and a pack of {RunRewards.CardCount(Rewards.PackSize)} of the kind you choose.", 16, PageParts.Quiet, 0);
        prize.Margin = new Thickness(0, 6, 0, 4);
        content.Children.Add(prize);
        var go = BigNamed("EventFight", "Fight", () => { _fighting = true; FightWanted?.Invoke(fight.Duel, _node); });
        Show(RunParts.Standard(_run, _pack, EventKind.Dungeon, $"Dungeon: fight {_fightNo + 1} of {_fights.Count}",
            $"{FightNames[NameIndex(fight.Kind)]}. {(_run.ManaOff ? "Health carries" : "Health and mana carry")} from fight to fight. The dungeon is saved only at its end: leave early and you start it again.", content, go, potion: Bottles()), "Dungeon");
    }

    /// <summary>The destination of a dungeon prize (U36): the prize cards go there, starts as the "Add won cards to my deck" setting says.</summary>
    internal CardDestination PrizeDestination => _prizeDest ??= Runs.DefaultDestination(AddWonCardsToDeck);

    /// <summary>Chooses where the dungeon prize cards go (U36); the choice may change until the prize is taken.</summary>
    internal void ChoosePrizeDestination(CardDestination dest) { _prizeDest = dest; ShowDungeonPrize(); }

    private void ShowDungeonPrize()
    {
        _again = ShowDungeonPrize;
        var prize = _prize ??= RunEvents.DungeonRewards(_run, _node, _pack);
        int packCount = prize.Packs.Count > 0 ? prize.Packs.Max(p => p.Cards.Count) : Rewards.PackSize;      // U20: the real size of the packs on offer
        _prizeDest ??= Runs.DefaultDestination(AddWonCardsToDeck);
        if (_gearTaken.Length != prize.GearPicks.Count) _gearTaken = new string?[prize.GearPicks.Count];
        var cards = new List<Spell>();
        if (_packKind is { } kind) cards.AddRange(prize.CardsFor(kind));        // the school spell and the chosen pack: exactly what TakePrize gives
        else if (prize.SchoolSpell is { } s) cards.Add(s);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        top.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        top.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        top.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        top.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        var picture = RunParts.Picture(EventKind.Dungeon, _run.School, 200);
        picture.Margin = new Thickness(0, 0, 24, 0);
        top.Children.Add(picture);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(PageParts.Text("The dungeon is cleared", 34, Palette.Paper, 6, bold: true));
        words.Children.Add(RunParts.Words($"Your prize: the best spell of your school you can use, a pack of {RunRewards.CardCount(packCount)} of the kind you choose, and two pieces of gear to choose.", 20, Palette.Paper, 8));
        words.Children.Add(PageParts.Text($"Pick one kind of pack of {RunRewards.CardCount(packCount)}: you keep all of its cards, of any school.", 17, Palette.Gold, 4, bold: true));
        var kinds = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var packKind in prize.Packs)
        {
            string id = packKind.Kind;
            var b = PageParts.Button(packKind.Name, () => ChoosePack(id));
            b.FontSize = 16;
            b.Padding = new Thickness(14, 3, 14, 4);
            b.Margin = new Thickness(0, 0, 8, 6);
            b.Picked = id == _packKind;
            Named($"DungeonPack_{id}", b);
            kinds.Children.Add(b);
        }
        words.Children.Add(kinds);
        var standing = new StackPanel { Orientation = Orientation.Horizontal };
        var standingText = PageParts.Text(RunParts.Standing(_run, _pack), 17, PageParts.Quiet, 0);
        standingText.VerticalAlignment = VerticalAlignment.Center;
        standing.Children.Add(standingText);
        var tick = NewEquipTick();
        tick.Margin = new Thickness(24, 0, 0, 0);
        standing.Children.Add(tick);        // U38: on the Standing line, so the full board gets no new row
        words.Children.Add(standing);
        Grid.SetColumn(words, 1);
        top.Children.Add(words);
        var prizeButton = BigNamed("EventTakePrize", "Take the prize", TakePrize);
        prizeButton.SetReason(PrizeRefusal());
        var bottles = Bottles();          // under the button: the lines beside the pack kinds are full
        (bottles.HorizontalAlignment, bottles.Margin) = (HorizontalAlignment.Center, new Thickness(0, 6, 0, 0));
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        side.Children.Add(prizeButton);
        side.Children.Add(bottles);
        Grid.SetColumn(side, 2);
        top.Children.Add(side);
        root.Children.Add(top);

        var cardBox = new StackPanel { Margin = new Thickness(0, 0, 0, 2) };
        // The card-box header line carries both the "Spells you take" caption and the 3-way destination choice, so the choice adds no new row to an already-full board (App twin uses a DockPanel; this toolkit has no DockPanel, so a two-column Grid).
        var header = new Grid();
        header.RowDefinitions.Add(new RowDefinition(GridLength.Auto));          // without a row it has no height here, and the cards lie over it
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var caption = PageParts.Text(_packKind is { } shown ? $"Spells you take: the best of your school, and the {Rewards.PackKindName(shown)} pack" : $"Spells you take: the best of your school; pick a kind of pack above to see its {RunRewards.CardCount(packCount)}", 17, Palette.Paper, 2, bold: true);
        caption.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(caption, 0);
        header.Children.Add(caption);
        var dests = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (dest, label, id) in new[]
        {
            (CardDestination.Collection, "Collection", "DungeonDest_Collection"),
            (CardDestination.MainDeck, "Main deck", "DungeonDest_MainDeck"),
            (CardDestination.Treasure, "Treasure", "DungeonDest_Treasure"),
        })
        {
            var d = dest;
            var b = PageParts.Button(label, () => ChoosePrizeDestination(d));
            b.FontSize = 13;
            b.Padding = new Thickness(9, 1, 9, 2);
            b.Margin = new Thickness(0, 0, 6, 0);
            b.Picked = dest == PrizeDestination;
            Named(id, b);
            dests.Children.Add(b);
        }
        Grid.SetColumn(dests, 1);
        header.Children.Add(dests);
        cardBox.Children.Add(header);
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var card in cards) row.Children.Add(RunParts.Card(card, _run.Level, 0.85));
        if (_packKind is null)
            for (int i = 0; i < Rewards.PackSize; i++)       // the five places of the pack, hidden until a kind is chosen (the page does not jump when one is)
            {
                var mark = PageParts.Text("?", 70, PageParts.Quiet, 0, bold: true);
                (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
                row.Children.Add(new StickerBorder
                {
                    Child = mark, Width = 150, Height = 226, Margin = new Thickness(4), CornerRadius = new CornerRadius(10),
                    Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
                });
            }
        cardBox.Children.Add(row);
        var prizeWhy = cards.Select(c => (Card: c, Why: Runs.WhyStays(_run, c, PrizeDestination, _pack))).Where(x => x.Why is not null)
            .Select(x => $"{x.Card.Name}: {x.Why}").Distinct().ToArray();
        if (prizeWhy.Length > 0)
        {
            var note = PageParts.Text($"Stays in your collection — {string.Join(" ", prizeWhy)}", 15, Palette.Gold, 0);
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 4, 0, 0);
            cardBox.Children.Add(note);
        }
        Grid.SetRow(cardBox, 1);
        root.Children.Add(cardBox);

        var picks = new Grid();
        picks.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int k = 0; k < prize.GearPicks.Count; k++) picks.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        for (int k = 0; k < prize.GearPicks.Count; k++)
        {
            var list = prize.GearPicks[k];
            if (list.Count == 0) continue;
            int pick = k;
            string taken = _gearTaken[k] is { } t ? $"You took {_pack.GearById(t).Name}." : "Take one.";
            var column = new StackPanel();
            var label = PageParts.Text($"Gear, pick {k + 1} of {prize.GearPicks.Count}. {taken}", 17, Palette.Paper, 2, bold: true);
            label.TextWrapping = TextWrapping.Wrap;
            column.Children.Add(label);
            var tiles = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var id in list)
            {
                var piece = _pack.GearById(id);
                var take = PageParts.Button(_gearTaken[k] == id ? "Taken" : "Take", () => TakeDungeonGear(pick, id));
                take.FontSize = 15;
                take.Padding = new Thickness(14, 3, 14, 4);
                take.SetReason(_gearTaken[k] is null ? null : _gearTaken[k] == id ? "You took this one." : "You took another piece from this list.");
                Named($"DungeonGear_{k}_{id}", take);
                var tile = RunParts.GearTile(piece, _pack, take, lines: 2, width: 215);       // the board has no room for more
                RunParts.GearTip(tile, piece, _pack);                                 // U1: every stat while the mouse rests on the tile (it cuts at 2 lines)
                _tilesBuilding[id] = tile;
                tiles.Children.Add(tile);
            }
            column.Children.Add(tiles);
            Grid.SetColumn(column, k);
            picks.Children.Add(column);
        }
        Grid.SetRow(picks, 2);
        root.Children.Add(picks);
        Show(RunParts.Stage(root, 1480, 780), "Dungeon cleared");
    }

    /// <summary>Takes one piece from the list of a pick (one piece for each list; a taken list does not change).</summary>
    internal void TakeDungeonGear(int pick, string gearId)
    {
        if (_prize is null || pick < 0 || pick >= _prize.GearPicks.Count || _gearTaken[pick] is not null || !_prize.GearPicks[pick].Contains(gearId)) return;
        _gearTaken[pick] = gearId;
        ShowDungeonPrize();
    }

    /// <summary>Chooses the kind of pack (one of the kinds the prize offers; the choice may change until the prize is taken). Nothing goes into the run here.</summary>
    internal void ChoosePack(string kind)
    {
        if (_prize is null || !_prize.Packs.Any(p => p.Kind == kind)) return;
        _packKind = kind;
        ShowDungeonPrize();
    }

    /// <summary>Why the prize can not be taken yet (null = it can): a kind of pack is chosen, and a piece is taken from each list of gear.</summary>
    private string? PrizeRefusal() =>
        _prize is null ? "There is no prize yet."
        : _prize.Packs.Count > 0 && _packKind is null ? "Pick a kind of pack first."
        : Enumerable.Range(0, _prize.GearPicks.Count).Any(k => _prize.GearPicks[k].Count > 0 && _gearTaken[k] is null) ? "Take a piece from each list of gear first."
        : null;

    /// <summary>The prize: the cards (the school spell and the chosen kind of pack), and the pieces taken, into the run; ends the dungeon. Refused until a kind of pack is chosen
    /// and each list has a piece taken. This is the ONE place the run is given anything (the dungeon saves only when it ends), so a quit during the choice loses nothing.</summary>
    internal void TakePrize()
    {
        if (PrizeRefusal() is not null) return;
        var run = Runs.GainCards(_run, _packKind is { } kind ? _prize!.CardsFor(kind) : _prize!.SchoolSpell is { } own ? new[] { own } : Array.Empty<Spell>(), _pack, PrizeDestination);
        foreach (var id in _gearTaken) if (id is not null) run = RunGear.Gain(run, _pack, id, Equip);        // U38: worn at once when the Equip tick is on and it fits, else the bag
        Finished?.Invoke(new StepResult(run, RunOver: false, OffersReward: false) { LevelsReached = _levels.ToArray(), Won = true });
    }

    // ---- a campfire ----

    /// <summary>One choice of the fire as a board: its name, what it does in words and numbers, and its board (button) under them.</summary>
    private static StickerBorder Option(string name, string does, string numbers, ActionButton button)
    {
        var stack = new StackPanel();
        stack.Children.Add(PageParts.Text(name, 24, Palette.Paper, 4, bold: true));
        stack.Children.Add(RunParts.Words(does, 17, Palette.Paper, 6));
        stack.Children.Add(RunParts.Words(numbers, 18, Palette.Gold, 8));
        button.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(button);
        return new StickerBorder
        {
            Child = stack, Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 10, 0), CornerRadius = new CornerRadius(12),
            Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
    }

    private void ShowCampfire(string? heading = null)
    {
        _again = () => ShowCampfire(heading);
        var rest = RunEvents.Rest(_run, _node, _boon);
        long xp = RunEvents.StrengthenElites * Runs.EliteXp(_node.Level);
        var train = RunEvents.Strengthen(_run, _node, Runs.EliteXp(_node.Level), PoolLevelUps);
        string reach = train.LevelsReached.Count == 0 ? "" : $" You reach level {train.LevelsReached[^1]}.";

        var restButton = BigNamed("CampRest", "Rest", () => Finished?.Invoke(RunEvents.Rest(_run, _node, _boon)));
        restButton.Margin = new Thickness(0);
        var restBoard = Option("Rest", RunWords.RestLead(_run),
            RunWords.RestGives(_run, rest.Run, _pack), restButton);
        var trainButton = BigNamed("CampStrengthen", "Strengthen", () => Finished?.Invoke(RunEvents.Strengthen(_run, _node, Runs.EliteXp(_node.Level), PoolLevelUps)), primary: false);
        trainButton.Margin = new Thickness(0);
        var trainBoard = Option("Strengthen", RunWords.StrengthenLead,
            $"+{xp} XP.{reach}", trainButton);
        var fillButton = BigNamed("CampFill", "Fill potion", () => Finished?.Invoke(RunPotion.FillAtFire(_run, _node)), primary: false);
        fillButton.Margin = new Thickness(0);
        fillButton.SetReason(RunPotion.WhyNotFill(_run));
        var fillBoard = Option("Fill potion", RunWords.FillLead(_run), RunWords.FillGives(_run), fillButton);
        var options = new Grid();
        options.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        options.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        options.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        options.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        trainBoard.Margin = new Thickness(0);
        restBoard.VerticalAlignment = fillBoard.VerticalAlignment = trainBoard.VerticalAlignment = VerticalAlignment.Stretch;
        Grid.SetColumn(fillBoard, 1);
        Grid.SetColumn(trainBoard, 2);
        options.Children.Add(restBoard);
        options.Children.Add(fillBoard);
        options.Children.Add(trainBoard);
        var combine = CombinePanel(withNote: true);                // U2/GF: combining is free and does not use up the choice of the fire; the board is always there
        var both = new Grid();
        both.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        both.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        both.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        var board = RunParts.Board(combine, new Thickness(0, 10, 0, 0));
        Grid.SetRow(board, 1);
        both.Children.Add(options);
        both.Children.Add(board);
        Element body = both;
        Show(RunParts.Standard(_run, _pack, EventKind.Campfire, heading ?? "Campfire", "You rest at the fire. Choose one of the three.", body, place: VerticalAlignment.Stretch, potion: Bottles()), heading ?? "Campfire");
    }

    // ---- a chest ----

    private void ShowChest(string? heading = null)
    {
        _again = () => ShowChest(heading);
        Element content;
        Element? actions = null;
        string lead;
        if (_chest is null)
        {
            lead = $"A treasure chest. Inside is gear: one piece, to pick out of {RunEvents.ChestGearChoices}, for your school or for any school. It also gives you {RunEvents.ChestXp(_node.Level)} XP.";
            var hidden = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < RunEvents.ChestGearChoices; i++)
            {
                var mark = PageParts.Text("?", 80, PageParts.Quiet, 0, bold: true);
                (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
                hidden.Children.Add(new StickerBorder
                {
                    Child = mark, Width = 230, Height = 190, Margin = new Thickness(0, 0, 16, 0), CornerRadius = new CornerRadius(12),
                    Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
                });
            }
            content = hidden;
            actions = BigNamed("ChestOpen", "Open the chest", () => { _chest = RunEvents.Chest(_run, _node, _pack, PoolLevelUps); ShowChest(heading); });
        }
        else if (_chest.GearPicks.Count == 0)
        {
            lead = $"The chest is empty: there was no gear for you at this level. You still gain {RunEvents.ChestXp(_node.Level)} XP.{ChestReach()}";
            content = new StackPanel();
            actions = BigNamed("EventContinue", "Continue", () => Finished?.Invoke(_chest.Step));
        }
        else
        {
            lead = $"The chest holds gear. Take one piece. You gain {RunEvents.ChestXp(_node.Level)} XP.{ChestReach()}";
            var tiles = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < _chest.GearPicks.Count; i++)
            {
                string id = _chest.GearPicks[i];
                var take = PageParts.Button("Take", () => TakeChestGear(id));
                take.FontSize = 17;
                take.Padding = new Thickness(20, 4, 20, 5);
                Named($"ChestGear_{i}", take);
                var piece = _pack.GearById(id);
                var tile = RunParts.GearTile(piece, _pack, take, lines: 9, width: 360, text: 1.5);
                RunParts.GearTip(tile, piece, _pack);                                 // U1: every stat while the mouse rests on the tile (it cuts at 9 lines)
                _tilesBuilding[id] = tile;
                tiles.Children.Add(tile);
            }
            var withTick = new StackPanel();
            var tick = NewEquipTick();
            tick.Margin = new Thickness(0, 0, 0, 8);       // U38
            withTick.Children.Add(tick);
            withTick.Children.Add(tiles);
            content = withTick;
        }
        Show(RunParts.Standard(_run, _pack, EventKind.Treasure, heading ?? "Chest", lead, content, actions, potion: Bottles()), heading ?? "Chest");
    }

    /// <summary>What the chest's XP reached, for its page (E2/U8): the last level, and the card picks that come after the gear (only the levels the website's "reward every N levels" counts, E10). Empty when no level was reached.</summary>
    private string ChestReach() => _chest is null ? "" : RunWords.ChestReach(_chest.Step, PoolLevelUps);

    /// <summary>[E10] The level-up settings of the pool file this page's pack carries (solo); a pack without them (online, no file) gives the built-in rules.</summary>
    private LevelUps PoolLevelUps => RunPools.Of(_pack)?.LevelUps ?? LevelUps.BuiltIn;

    /// <summary>Takes one of the chest's pieces into the bag and ends the event. The chest is a gear pick, not a card reward: its step does not offer a card, but the levels its XP reached go on (E2/U8): <c>RunRewards.For</c> then offers the level-up picks after the gear.</summary>
    internal void TakeChestGear(string gearId)
    {
        if (_chest is null || !_chest.GearPicks.Contains(gearId)) return;
        Finished?.Invoke(new StepResult(RunGear.Gain(_chest.Step.Run, _pack, gearId, Equip), RunOver: false, OffersReward: false) { LevelsReached = _chest.Step.LevelsReached });
    }

    // ---- the bazaar ----

    private void Arrive()
    {
        _run = Bazaar.Arrive(_run);
        _stock = Bazaar.Stock(_run, _node, _pack, 0, _boon);
    }

    /// <summary>[user 2026-12-22] One empty bottle filled for gold.</summary>
    internal void FillBottle()
    {
        var deal = RunPotion.Buy(_run);
        _note = deal.Ok ? RunWords.BottleFilled(deal.Run) : deal.Why ?? "";
        _run = deal.Run;
        ShowBazaar();
    }

    internal void Buy(int index)
    {
        if (index < 0 || index >= _stock.Spells.Count) return;
        var offer = _stock.Spells[index];
        var deal = Bazaar.Buy(_run, _stock, offer, _pack, AddWonCardsToDeck);
        _note = deal.Ok ? $"You bought {offer.Spell.Name}." : deal.Why ?? "";
        if (deal.Ok) (_run, _stock) = (deal.Run, deal.Stock!);
        ShowBazaar();
    }

    /// <summary>U31: asks the router for the deck editor (the same one the backpack opens). Nothing changes here until <see cref="DeckEdited"/>.</summary>
    internal void EditDeck() => DeckEditWanted?.Invoke();

    /// <summary>U31: the deck editor was closed; <paramref name="run"/> is the run it left (cards taken out of the deck are free copies of the collection now, so the sell list shows them). The run goes
    /// on with the node's end, as a sale does.</summary>
    internal void DeckEdited(RogueRun run)
    {
        _run = run;
        _note = "";
        ShowBazaar();
    }

    /// <summary>Task 7.1: sells a copy out of the pile of the open tab (<see cref="SellList.Sell"/> decides, and refuses the last card of the deck); one that comes out of the deck is asked about first (answered later, in the callback).</summary>
    internal void Sell(string spellId)
    {
        if (_pack.AnySpell(spellId) is not { } spell) return;
        var deal = SellList.Sell(_run, _pack, spell, _sellTab);
        if (!deal.Ok) { _note = deal.Why ?? ""; ShowBazaar(); return; }
        bool fromDeck = SellList.AsksFirst(_sellTab);
        void Sold()
        {
            _note = $"You sold {spell.Name} for {Bazaar.SpellSellPrice(_run, _pack, spell)} gold{(fromDeck ? ", out of your deck" : "")}.";
            _run = deal.Run;
            ShowBazaar();
        }
        if (fromDeck) Sketch.Ask(Over, "Sell", SellList.Question(_run, _pack, spell), "Sell", "Keep it", answered: yes => { if (yes) Sold(); });
        else Sold();
    }

    internal void BuyGear(string gearId)
    {
        // N-bazaar item 4b: a buy that would take a worn piece off asks first. Yes = buy, wear it and sell the old piece; No = today's buy (the old piece goes to the bag).
        if (Bazaar.WouldReplace(_run, _stock, _pack, gearId, Equip) is { } replace)
        {
            Sketch.Ask(Over, "Replace your gear", replace.Question, "Sell it", "Keep it", answered: yes =>
            {
                if (!yes) { BuyGearPlain(gearId); return; }
                var swap = Bazaar.BuyGearReplacing(_run, _stock, _pack, gearId);
                _note = swap.Ok ? $"You bought {replace.New.Name}, put it on and sold {replace.Old.Name} for {replace.SellPrice} gold." : swap.Why ?? "";
                if (swap.Ok) (_run, _stock) = (swap.Run, swap.Stock!);
                ShowBazaar();
            });
            return;
        }
        BuyGearPlain(gearId);
    }

    /// <summary>The buy as it always was (the old piece of the slot, if the piece is worn at once, goes to the bag).</summary>
    private void BuyGearPlain(string gearId)
    {
        var deal = Bazaar.BuyGear(_run, _stock, _pack, gearId, Equip);
        bool worn = deal.Ok && deal.Run.GearWorn.Contains(gearId) && !_run.GearWorn.Contains(gearId);
        _note = deal.Ok ? $"You bought {_pack.GearById(gearId).Name}{(worn ? " and put it on" : "")}." : deal.Why ?? "";      // U38
        if (deal.Ok) (_run, _stock) = (deal.Run, deal.Stock!);
        ShowBazaar();
    }

    /// <summary>N-bazaar item 4a: sells a WORN piece (<see cref="Bazaar.SellWorn"/>: it comes off, nothing is left in the bag; with the Equip tick on the best piece of the bag takes its place) after asking first (answered later, in the callback).</summary>
    internal void SellWorn(string gearId)
    {
        var deal = Bazaar.SellWorn(_run, _pack, gearId, Equip);
        if (!deal.Ok) { _note = deal.Why ?? ""; ShowBazaar(); return; }
        var piece = _pack.GearById(gearId);
        Sketch.Ask(Over, "Sell", SellList.WornQuestion(piece), "Sell", "Keep it", answered: yes =>
        {
            if (!yes) return;
            _note = SellList.WornSold(_run, deal.Run, _pack, gearId);
            _run = deal.Run;
            ShowBazaar();
        });
    }

    internal void SellGear(string gearId)
    {
        var deal = Bazaar.SellGear(_run, _pack, gearId);
        _note = deal.Ok ? $"You sold {_pack.GearById(gearId).Name} for {Bazaar.GearSellPrice(RunGear.Price(_pack.GearById(gearId)))} gold." : deal.Why ?? "";
        if (deal.Ok) _run = deal.Run;
        ShowBazaar();
    }

    // ---- the stash (items 10 and 11): gold for the next runs ----

    internal void PutInStash(int gold)
    {
        int before = _run.Stashed;
        _run = RunBank.PutIn(_run, gold);
        _note = RunWords.PutInStash(_run.Stashed - before);
        ShowBazaar();
    }

    internal void TakeBackStash()
    {
        int before = _run.Gold;
        _run = RunBank.TakeBack(_run, _stashedBefore);
        _note = RunWords.TookFromStash(_run.Gold - before);
        ShowBazaar();
    }

    /// <summary>The stash of a bazaar, in a solo page and [task 7.8] in the page of a party: what is in it and the boards that move gold.</summary>
    internal static StackPanel StashPanel(RogueRun run, int stashedBefore, Action<int> put, Action back, Action<string, ActionButton> named)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(PageParts.Text(RunBankText.StashTitle, 19, Palette.Paper, 2, bold: true));
        panel.Children.Add(RunParts.Words(RunBankText.StashedLine(run.Stashed), 16, Palette.Gold, 2));
        panel.Children.Add(RunParts.Words(RunBankText.StashSafe, 14, PageParts.Quiet, 6));
        var row = new WrapPanel();
        void Add(string text, string id, Action click, string? whyNot)
        {
            var b = PageParts.Button(text, click);
            b.FontSize = 15;
            b.Padding = new Thickness(10, 3, 10, 4);
            b.Margin = new Thickness(0, 0, 6, 4);
            b.SetReason(whyNot);
            named(id, b);
            row.Children.Add(b);
        }
        foreach (int gold in new[] { 10, 50 }) Add($"+ {gold}", $"StashPut_{gold}", () => put(gold), run.Gold >= gold ? null : $"You have {run.Gold} gold.");
        Add("All", "StashPutAll", () => put(run.Gold), run.Gold > 0 ? null : "You have no gold.");
        Add("Take back", "StashBack", back, run.Stashed > stashedBefore ? null : "You put nothing in at this bazaar.");
        panel.Children.Add(row);
        return panel;
    }

    internal void Reroll()
    {
        var deal = Bazaar.Reroll(_run, _rerolls);
        _note = deal.Ok ? "The shelves are new." : deal.Why ?? "";
        if (deal.Ok)
        {
            _run = deal.Run;
            _stock = Bazaar.Stock(_run, _node, _pack, ++_rerolls, _boon);
        }
        ShowBazaar();
    }

    // ---- combine (U2/GF): at a bazaar or a campfire, three copies of a card's A become one upgrade (B or C), free ----

    /// <summary>Where a combined upgrade goes (U2/GF, the same 3-way choice as a reward): starts as the "Add won cards to my deck" setting says.</summary>
    internal CardDestination CombineDestination => _combineDest ??= Runs.DefaultDestination(AddWonCardsToDeck);

    /// <summary>Chooses where the upgrade of the next combine goes.</summary>
    internal void ChooseCombineDestination(CardDestination dest) { _combineDest = dest; ShowEvent(); }

    /// <summary>Combines three copies of the upgrade's A into one upgrade (<see cref="Bazaar.Combine"/>: free, no roll); the page shows the run after it. The run goes on with the node's end, as a sale does.</summary>
    internal void Combine(string upgradeId)
    {
        if (_pack.AnySpell(upgradeId) is not { } upgrade) return;
        var deal = Bazaar.Combine(_run, upgrade, _pack, CombineDestination);
        _note = deal.Ok ? RunWords.Combined(deal.Run, upgrade, CombineDestination) : deal.Why ?? "";
        if (deal.Ok) _run = deal.Run;
        ShowEvent();
    }


    /// <summary>The page the player is on: the campfire or the bazaar (a question mark that turned into one is that from then on).</summary>
    private void ShowEvent() { if (_node.Kind == EventKind.Campfire) ShowCampfire(_heading); else ShowBazaar(); }

    /// <summary>The combine board (U2/GF), always shown at a bazaar and a campfire: its heading and one line saying what combining is, then the three-way destination and one line for each upgrade the run can make
    /// (each shows the upgrade card on hover), or, when it has no three copies yet, a line saying so and nothing to press.
    /// <paramref name="withNote"/>: the page has no note line of its own (the campfire), so the board says what the last combine did.</summary>
    private StackPanel CombinePanel(bool withNote)
    {
        var options = Bazaar.CombineOptions(_run, _pack);
        var panel = new StackPanel();
        panel.Children.Add(PageParts.Text("Combine cards (free)", 19, Palette.Paper, 4, bold: true));
        panel.Children.Add(RunParts.Words($"{Bazaar.CombineCopies} copies of the same card (A) combine into its B or C version.", 14, PageParts.Quiet, 4));
        if (options.Count == 0)
        {
            panel.Children.Add(RunParts.Words($"You have no {Bazaar.CombineCopies} copies yet.", 15, PageParts.Quiet, 0));
            if (withNote) panel.Children.Add(RunParts.Words(_note, 15, Palette.Gold, 0));
            return panel;
        }
        var dests = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (dest, label, id) in new[]
        {
            (CardDestination.Collection, "Collection", "CombineDest_Collection"),
            (CardDestination.MainDeck, "Main deck", "CombineDest_MainDeck"),
            (CardDestination.Treasure, "Treasure", "CombineDest_Treasure"),
        })
        {
            var d = dest;
            var b = PageParts.Button(label, () => ChooseCombineDestination(d));
            b.FontSize = 13;
            b.Padding = new Thickness(6, 1, 6, 2);
            b.Margin = new Thickness(0, 0, 4, 0);
            b.Picked = dest == CombineDestination;
            Named(id, b);
            dests.Children.Add(b);
        }
        panel.Children.Add(dests);
        foreach (var option in options)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            string captured = option.Upgrade.Id;
            var btn = PageParts.Button("Combine", () => Combine(captured));
            btn.FontSize = 15;
            btn.Padding = new Thickness(10, 3, 10, 4);
            DockPanel.SetDock(btn, Dock.Right);
            line.Children.Add(btn);
            Named($"Combine_{captured}", btn);
            string label = option.Upgrade.FullName;
            line.Children.Add(new LobbyPage.Trimmed(PageParts.Text(label, 16, Palette.Paper), label, 16 * PageParts.TextScale, false) { VerticalAlignment = VerticalAlignment.Center });
            CardBrowser.ShowCardOnHover(line, option.Upgrade, _run.Level);          // the card you will get, whole, while the mouse rests on the line
            panel.Children.Add(line);
        }
        if (withNote) panel.Children.Add(RunParts.Words(_note, 15, Palette.Gold, 0));
        return panel;
    }

    // ---- the bazaar's shelves: the four tabs (U19), the two gear rows and the discount (U27, U28) ----

    /// <summary>The bazaar's tabs when a pool file is in play: the id suffix of each (<c>BazaarTab_Gear</c> ...) and its words.</summary>
    internal static readonly (string Name, string Label)[] BazaarTabs = { ("Gear", "Gear"), ("School", "Your school"), ("Universal", "Universal"), ("Other", "Other schools") };

    /// <summary>The tab the bazaar shows now (a name of <see cref="BazaarTabs"/>); it is only a tab when the stock has them (<see cref="HasTabs"/>).</summary>
    internal string BazaarTabShown => _bazaarTab;

    /// <summary>True when the bazaar is shown as four tabs (the stock came from a pool file); false for today's single flat spell list (no file).</summary>
    internal bool HasTabs => _tabbed;

    /// <summary>Shows another tab of the bazaar. An unknown name changes nothing.</summary>
    internal void ChooseBazaarTab(string name)
    {
        if (!BazaarTabs.Any(t => t.Name == name)) return;
        _bazaarTab = name;
        ShowBazaar();
    }

    /// <summary>The open tab of the sell list (task 7.1).</summary>
    internal SellTab SellTabShown => _sellTab;

    /// <summary>The scrolled part of the sell board, for a test.</summary>
    internal ScrollViewer? SellScroll => _sellScroll;

    internal void ChooseSellTab(SellTab tab)
    {
        _sellTab = tab;
        ShowBazaar();
    }

    /// <summary>Where an offer stands in the stock's flat spell list (the index <see cref="Buy"/> and the <c>BazaarBuy_&lt;index&gt;</c> id use), found by the offer itself; -1 when it is gone.</summary>
    private int IndexOnShelf(BazaarOffer offer)
    {
        for (int i = 0; i < _stock.Spells.Count; i++) if (ReferenceEquals(_stock.Spells[i], offer)) return i;
        return -1;
    }

    /// <summary>The cards of one list of offers with their Buy boards (the price is the offer's own, already right for its tab).</summary>
    private WrapPanel SpellShelf(IReadOnlyList<BazaarOffer> offers, List<(string Id, ActionButton Button)> buttons, double scale = 0.8)
    {
        var shelves = new WrapPanel();
        foreach (var offer in offers)
        {
            int at = IndexOnShelf(offer);
            if (at < 0) continue;
            var column = new StackPanel { Margin = new Thickness(2, 0, 2, 4) };
            column.Children.Add(RunParts.Card(offer.Spell, _run.Level, scale));
            var buy = PageParts.Button($"Buy {offer.Price}", () => Buy(at));
            buy.HorizontalAlignment = HorizontalAlignment.Center;
            buy.SetReason(_run.Gold >= offer.Price ? null : $"It costs {offer.Price} gold.");
            column.Children.Add(buy);
            buttons.Add(($"BazaarBuy_{at}", buy));
            shelves.Children.Add(column);
        }
        if (shelves.Children.Count == 0) shelves.Children.Add(RunParts.Words("The shelves are empty.", 17, PageParts.Quiet));
        return shelves;
    }

    /// <summary>One piece for sale: its tile with a Buy board at <paramref name="price"/> and its stats on hover. A discount piece (<paramref name="was"/>) says what it was.</summary>
    private Element GearOffer(string id, int price, double width, List<(string Id, ActionButton Button)> buttons, int? was = null)
    {
        var piece = _pack.GearById(id);
        var buy = PageParts.Button($"Buy {price}", () => BuyGear(id));
        buy.FontSize = 15;
        buy.Padding = new Thickness(14, 3, 14, 4);
        buy.SetReason(_run.Gold >= price ? null : $"It costs {price} gold.");
        buttons.Add(($"BazaarBuyGear_{id}", buy));
        var tile = RunParts.GearTile(piece, _pack, buy, lines: 1, width: width);
        RunParts.GearTip(tile, piece, _pack);
        _tilesBuilding[id] = tile;
        if (was is not int full) return tile;
        var column = new StackPanel();
        column.Children.Add(tile);
        var words = RunParts.Words($"Was {full}, now {price}", 14, Palette.Gold, 0);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        column.Children.Add(words);
        return column;
    }

    /// <summary>The width of a gear tile in a row (four fill the shop's width) and in the discount column beside the rows.</summary>
    private const double RowTileWidth = 205, DiscountTileWidth = 170;

    /// <summary>The gear of the bazaar: this level's row on top and the next level's row under it (each up to four pieces), with the discount pieces in a column beside them. The prices are the stock's own.
    /// <paramref name="rows"/> gets the ids of each section shown (<see cref="GearRows"/>).</summary>
    private Grid GearShelf(List<(string Id, ActionButton Button)> buttons, Dictionary<string, IReadOnlyList<string>> rows)
    {
        var gear = new Grid();
        gear.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        gear.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        int PriceOf(string id) => _stock.GearOffers.FirstOrDefault(o => o.Id == id)?.Price ?? RunGear.Price(_pack.GearById(id));
        var stack = new StackPanel();
        foreach (var (name, ids) in new[] { ("Row1", _stock.GearRow1), ("Row2", _stock.GearRow2) })
        {
            if (ids.Count == 0) continue;
            var row = new WrapPanel();
            foreach (var id in ids) row.Children.Add(GearOffer(id, PriceOf(id), RowTileWidth, buttons));
            stack.Children.Add(row);
            rows[name] = ids.ToArray();
        }
        gear.Children.Add(stack);
        if (_stock.GearDiscount.Count > 0)
        {
            var sale = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
            Grid.SetColumn(sale, 1);
            sale.Children.Add(PageParts.Text("Discount", 17, Palette.Paper, 0, bold: true));
            foreach (var one in _stock.GearDiscount) sale.Children.Add(GearOffer(one.Id, one.Price, DiscountTileWidth, buttons, RunGear.Price(_pack.GearById(one.Id))));
            gear.Children.Add(sale);
            rows["Discount"] = _stock.GearDiscount.Select(d => d.Id).ToArray();
        }
        if (_stock.Gear.Count == 0) stack.Children.Add(RunParts.Words("No gear on the shelves.", 16, PageParts.Quiet));
        return gear;
    }

    /// <summary>Leaves the bazaar (the "Leave the bazaar" board): the node is finished.</summary>
    internal void LeaveBazaar() => Finished?.Invoke(Done(RunEvents.Finished(_run, _node)));

    /// <summary>The bazaar: a bar on top (the drawing, what you have, Reroll and Leave), the spells and the gear for sale under it, and the sale of your own cards and gear on the right.</summary>
    private void ShowBazaar(string? heading = null)
    {
        _again = () => ShowBazaar();
        _bazaarShown = true;
        _heading = heading ?? _heading;
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        // The bar: the drawing, the wizard's standing and the note, and the two buttons.
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        bar.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        var picture = RunParts.Picture(EventKind.Bazaar, _run.School, 150);
        picture.Margin = new Thickness(0, 0, 22, 0);
        bar.Children.Add(picture);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(PageParts.Text(_heading, 32, Palette.Paper, 2, bold: true));
        words.Children.Add(PageParts.Text($"For sale. You have {_run.Gold} gold.", 21, Palette.Paper, 2));
        words.Children.Add(PageParts.Text($"Level {_run.Level}, health {_run.Health} of {RunParts.MaxHealth(_run)}{(_run.ManaOff ? "" : $", m{RunParts.Mana(_run, _pack)[1..]}")}", 17, PageParts.Quiet, 2));
        words.Children.Add(RunParts.Words(_note, 17, PageParts.Quiet, 0));
        Grid.SetColumn(words, 1);
        bar.Children.Add(words);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var bottles = RunParts.Potion(_run, _pack, DrinkPotion);
        bottles.Margin = new Thickness(0, 0, 10, 0);
        actions.Children.Add(bottles);
        var fill = PageParts.Button(RunWords.FillButton(RunPotion.FillPrice(_run.Level)), FillBottle);
        fill.Margin = new Thickness(0, 0, 14, 0);
        fill.SetReason(RunWords.WhyNotBuy(_run));
        actions.Children.Add(fill);
        int price = Bazaar.RerollPrice(_rerolls);
        var reroll = PageParts.Button($"Reroll the shelves ({price} gold)", Reroll);
        reroll.FontSize = 19;
        reroll.SetReason(_run.Gold >= price ? null : $"A reroll costs {price} gold.");
        actions.Children.Add(reroll);
        var leave = RunParts.Big("Leave the bazaar", LeaveBazaar);
        (leave.Margin, leave.FontSize, leave.Padding) = (new Thickness(14, 0, 0, 0), 19, new Thickness(20, 8, 20, 9));
        actions.Children.Add(leave);
        Grid.SetColumn(actions, 2);
        bar.Children.Add(actions);
        root.Children.Add(bar);

        var main = new Grid();
        main.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        main.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        main.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(310)));
        Grid.SetRow(main, 1);
        root.Children.Add(main);

        var shop = new StackPanel();
        var buttons = new List<(string Id, ActionButton Button)>();
        var rows = new Dictionary<string, IReadOnlyList<string>>();
        if (_stock.SchoolSpells.Count + _stock.UniversalSpells.Count + _stock.OtherSpells.Count > 0) _tabbed = true;
        if (_tabbed)
        {
            // E4a-tabs (U19): a pool file is in play, so the shelves are four tabs. The spell tabs list their own offers; the Gear tab holds the two gear rows and the discount.
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var (name, label) in BazaarTabs)
            {
                string captured = name;
                var tab = PageParts.Button(label, () => ChooseBazaarTab(captured));
                tab.FontSize = 17;
                tab.Padding = new Thickness(14, 4, 14, 5);
                tab.Margin = new Thickness(0, 0, 8, 0);
                tab.Picked = name == _bazaarTab;
                buttons.Add(($"BazaarTab_{name}", tab));
                tabs.Children.Add(tab);
            }
            if (_bazaarTab is not ("School" or "Universal" or "Other"))
            {
                var tick = NewEquipTick();
                tick.Margin = new Thickness(10, 0, 0, 0);
                tabs.Children.Add(tick);        // U38: on the tabs line (no new row on the full board), while the Gear tab is shown
            }
            shop.Children.Add(tabs);
            switch (_bazaarTab)
            {
                case "School": shop.Children.Add(SpellShelf(_stock.SchoolSpells, buttons)); break;
                case "Universal": shop.Children.Add(SpellShelf(_stock.UniversalSpells, buttons)); break;
                case "Other": shop.Children.Add(SpellShelf(_stock.OtherSpells, buttons)); break;
                default: shop.Children.Add(GearShelf(buttons, rows)); break;
            }
        }
        else
        {
            // No pool file: today's single flat spell list, then the gear (two rows now).
            shop.Children.Add(PageParts.Text("Spells", 19, Palette.Paper, 0, bold: true));
            shop.Children.Add(SpellShelf(_stock.Spells, buttons, 0.65));          // 0.65: the flat page also holds two gear rows now, and the board is a fixed size
            var gearHead = PageParts.Text("Gear", 19, Palette.Paper, 0, bold: true);
            gearHead.VerticalAlignment = VerticalAlignment.Center;
            var gearLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            gearLine.Children.Add(gearHead);
            var gearTick = NewEquipTick();
            gearTick.Margin = new Thickness(18, 0, 0, 0);
            gearLine.Children.Add(gearTick);        // U38: on the Gear heading's line
            shop.Children.Add(gearLine);
            shop.Children.Add(GearShelf(buttons, rows));
        }
        _gearRows = rows;
        main.Children.Add(new ScrollViewer { Content = shop });      // a long name that wraps pushes the shelves down: they scroll, not get cut off

        var sell = new StackPanel();
        if (_hasStash) sell.Children.Add(StashPanel(_run, _stashedBefore, PutInStash, TakeBackStash, (id, b) => buttons.Add((id, b))));
        var editDeck = PageParts.Button("Edit deck", EditDeck);          // U31: the same deck editor as the backpack's; a card taken out of the deck is sold below
        editDeck.FontSize = 15;
        editDeck.Padding = new Thickness(10, 3, 10, 4);
        editDeck.HorizontalAlignment = HorizontalAlignment.Left;
        sell.Children.Add(editDeck);
        buttons.Add(("BazaarEditDeck", editDeck));
        sell.Children.Add(RunParts.Words("Selling a card that is in your deck takes it out of the deck.", 14, PageParts.Quiet, 6));
        var combine = CombinePanel(withNote: false);
        combine.Margin = new Thickness(0, 4, 0, 10);          // above the sell lists: deck cards make those long, and a combine is easy to miss
        sell.Children.Add(combine);
        sell.Children.Add(SellTabs(_run, _pack, _sellTab, ChooseSellTab, spell => Sell(spell.Id), piece => SellGear(piece.Id), piece => SellWorn(piece.Id), (id, b) => buttons.Add((id, b))));
        double at = _sellScroll?.VerticalOffset ?? 0;
        _sellScroll = new ScrollViewer { Content = sell };
        _sellScroll.ScrollToVerticalOffset(at);
        var sellBoard = RunParts.Board(_sellScroll);
        Grid.SetColumn(sellBoard, 1);
        main.Children.Add(sellBoard);
        Show(RunParts.Stage(root, 1440, 780));
        _buttons["BazaarReroll"] = reroll;
        _buttons["BazaarLeave"] = leave;
        _buttons["Potion"] = bottles;
        _buttons["BazaarFill"] = fill;
        foreach (var (id, button) in buttons) _buttons[id] = button;
    }

    /// <summary>Task 7.1: the sell list with its four tabs, for the solo bazaar and the one with others; <paramref name="named"/> gets each board with its id. What stands in it comes from <see cref="SellList"/>.</summary>
    internal static StackPanel SellTabs(RogueRun run, ContentPack pack, SellTab open, Action<SellTab> choose, Action<Spell> sell, Action<Gear> sellGear, Action<Gear> sellWorn, Action<string, ActionButton> named)
    {
        var list = new StackPanel();
        list.Children.Add(PageParts.Text(SellList.Heading, 19, Palette.Paper, 4, bold: true));
        var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var tab in SellList.Tabs)
        {
            var button = PageParts.Button(SellList.TabText(run, pack, tab), () => choose(tab));
            (button.FontSize, button.Padding, button.Margin, button.Picked) = (15, new Thickness(9, 3, 9, 4), new Thickness(0, 0, 6, 6), tab == open);
            named($"BazaarSellTab_{tab}", button);
            tabs.Children.Add(button);
        }
        list.Children.Add(tabs);
        void Line(string id, int price, string text, Action press, Action<DockPanel> tip, Element? icon = null)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var btn = PageParts.Button($"Sell {price}", press);
            btn.FontSize = 15;
            btn.Padding = new Thickness(10, 3, 10, 4);
            btn.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(btn, Dock.Right);
            line.Children.Add(btn);
            named(id, btn);
            if (icon is not null) line.Children.Add(icon);
            var words = PageParts.Text(text, 16, Palette.Paper);
            words.TextWrapping = TextWrapping.Wrap;                         // wraps: a set's names all start alike, so a cut name would not tell them apart
            words.VerticalAlignment = VerticalAlignment.Center;
            words.Margin = new Thickness(0, 0, 8, 0);
            line.Children.Add(words);
            tip(line);          // U1: the whole card, or the stats of the piece, while the mouse rests on the line
            list.Children.Add(line);
        }
        if (SellList.Count(run, pack, open) == 0) list.Children.Add(RunParts.Words(SellList.Empty(run, open), 15, PageParts.Quiet));
        else if (open == SellTab.Gear)
        {
            foreach (var kind in SellList.Gear(run, pack).GroupBy(g => g.Worn))
            {
                list.Children.Add(PageParts.Text(kind.Key ? "You wear" : "In your bag", 17, PageParts.Quiet, 4));
                foreach (var (piece, worn, price) in kind)
                    Line($"{(worn ? "BazaarSellWorn" : "BazaarSellGear")}_{piece.Id}", price, piece.Name, () => (worn ? sellWorn : sellGear)(piece), line => RunParts.GearTip(line, piece, pack), RunParts.GearIcon(piece, 32));
            }
        }
        else foreach (var row in Bazaar.SellRows(run, pack, open))
            Line($"BazaarSell_{row.Spell.Id}", Bazaar.SpellSellPrice(run, pack, row.Spell), row.Label, () => sell(row.Spell), line => CardBrowser.ShowCardOnHover(line, row.Spell, run.Level));
        return list;
    }
}
