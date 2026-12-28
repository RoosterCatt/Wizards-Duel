using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// The small rules a screen of a run asks for, so no screen decides one itself: the start of a run, which nodes can be entered next, taking cards and
/// a deck into the run, and when a floor is cleared. Everything else a step does is in <see cref="RunEvents"/>, <see cref="Bazaar"/>, <see cref="Rewards"/>.
/// </summary>
public static class Runs
{
    /// <summary>[ours] The gold a new run starts with (ruling CW). Listed for C8.</summary>
    public const int StartGold = 0;

    /// <summary>[F2/V3] The turn clock, in seconds, every ONLINE roguelike duel runs on — co-op PvE fights and competitive PvP rounds alike — so one stalled player can not hold the
    /// others forever. Stamped onto the plan ONLY by the online sessions (<see cref="ArcanaDuel.Play.Net.RogueSession.FightPlan"/>, <see cref="ArcanaDuel.Play.Net.ContestSession.PvPPlanFor"/>); the pure plan
    /// builders (<see cref="RunDuels"/>, <see cref="RunCoop"/>) leave <see cref="DuelPlan.TurnSeconds"/> 0, so SOLO roguelike duels (and a competitive player's own local PvE run)
    /// carry no clock. The screen's countdown then auto-passes only the LOCAL player's own turn, a choice that already travels, exactly as a lobby PvP duel does (never the wall clock
    /// into run state, never a fast-forward of other wizards). Matches the PvE default of <see cref="GameRules.PvESeconds"/>.</summary>
    public const int OnlineTurnSeconds = 30;

    /// <summary>
    /// The first state of a new run on <paramref name="floor"/> (1 to 5). The wizard is at the floor's start level (<see cref="Arc.StartLevel"/>: 1, 50, 100, 130, 170)
    /// with full health, no XP, <see cref="StartGold"/> gold and no cards. <see cref="Run.Deck"/> is the school's start deck for that level (<see cref="StartDeck"/>) when a
    /// <paramref name="pack"/> is given, else null (a ready-made deck is dealt for each fight: what a test without content, or a pack with no start deck, gets). The screens
    /// always pass their pack. The floor's map is made from the seed and the player is at its start (<see cref="Run.At"/> null). The floor's starting gear set (spec 5.4,
    /// C7): a start on floor 2 to 5 wears the set of <see cref="RunGear.StartSet"/>, a start on floor 1 nothing. Without a <paramref name="pack"/> there is no gear either. Which floors a player may choose is <see cref="RunStore.StartableFloors"/>, the screen's to offer; this only builds.
    /// </summary>
    public static Run New(int seed, string school, int floor, ContentPack? pack = null)
    {
        if (floor < 1 || floor > Arcs.All.Count) throw new ArgumentOutOfRangeException(nameof(floor), floor, "A floor is numbered 1 to 5.");
        if (!DuelSetup.Schools.Contains(school ?? "", StringComparer.OrdinalIgnoreCase)) throw new ArgumentException($"'{school}' is not one of the seven schools.", nameof(school));
        var arc = Arcs.All[floor - 1];
        var gear = pack is null ? Array.Empty<string>() : RunGear.StartSet(pack, floor);
        int gearHealth = pack is null ? 0 : DuelSetup.GearOf(pack, gear).Sum(g => g.MaxHealth);
        return new Run(
            Seed: seed, School: school!, Arc: floor, Level: arc.StartLevel, Xp: 0,
            Health: WizardLevels.Exact(school!, arc.StartLevel).Health + gearHealth, Gold: StartGold,
            Collection: new Dictionary<string, int>(), Deck: pack is null ? null : StartDeck(pack, school!, arc.StartLevel),
            GearWorn: gear, GearBag: Array.Empty<string>(),
            Map: MapMaker.Make(seed, arc), At: null, Done: Array.Empty<int>(), Version: Run.CurrentVersion) { GearHealth = gearHealth, GearFound = gear, GrowingDeck = true };
    }

    /// <summary>[V11] A solo run's school picked deterministically from the run <paramref name="seed"/> alone: one of the seven main schools (<see cref="DuelSetup.Schools"/>),
    /// chosen by a SeededRandom over a dedicated seed purpose ("random-school", node 0 / arc 0) so it never correlates with any map or event roll and never reads the clock.
    /// Both screens call this when the player asks for a random school, so the choice is reproducible for a given seed.</summary>
    public static string RandomSchool(int seed) =>
        DuelSetup.Schools[(int)(new SeededRandom(RunSeeds.For(seed, 0, 0, "random-school")).NextDouble() * DuelSetup.Schools.Count)];

    /// <summary>The id of the start deck of a school at a floor's start level: <c>deck.rogue-start-fire</c> at level 1, <c>deck.rogue-start-fire-50</c> at 50 (100, 130, 170 alike).
    /// Made by <c>tools/make-start-decks.py</c> into the card file; the ids are the same there.</summary>
    public static string StartDeckId(string school, int startLevel) =>
        startLevel <= 1 ? $"deck.rogue-start-{school.ToLowerInvariant()}" : $"deck.rogue-start-{school.ToLowerInvariant()}-{startLevel}";

    /// <summary>The start deck of this school for a floor's start level, or null when the pack has none (the run then deals a ready-made deck for each fight).
    /// Every card in it is at or below the level (<see cref="Spell.Level"/>), and its limits are the deck-limit ladder of that level (R6, ruling CH).</summary>
    public static Deck? StartDeck(ContentPack pack, string school, int startLevel)
    {
        ArgumentNullException.ThrowIfNull(pack);
        string id = StartDeckId(school, startLevel);
        return pack.Decks.FirstOrDefault(d => d.Id == id);
    }

    /// <summary>[task 7.8] The most any run's deck may hold with these cards: what the biggest deck piece allows (a deck keeps its cards when the piece comes off), or the biggest start deck, which has 64 cards from
    /// floor 3 on. Never less than a run from before <see cref="Run.GrowingDeck"/> may have.</summary>
    public static DeckLimits MostInDeck(ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var starts = pack.Decks.Where(d => d.Id.StartsWith("deck.rogue-start-", StringComparison.Ordinal)).ToArray();
        var most = RunGear.DeckLimitsOf(pack.Gear);
        return most with
        {
            Cards = starts.Select(d => DeckRules.Count(d, false)).Append(most.Cards).Append(DeckRules.MaxCards).Max(), Treasure = starts.Select(d => DeckRules.Count(d, true)).Append(most.Treasure).Append(DeckRules.MaxTreasure).Max(),
        };
    }

    /// <summary>The nodes the player may enter now: at the floor's start the first row, else the nodes the node the player is on leads to (none after the boss).</summary>
    public static IReadOnlyList<MapNode> NextNodes(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var nodes = run.Map.Nodes;
        if (run.At is not { } at) return nodes.Where(n => n.Row == 1).ToArray();
        var here = nodes.FirstOrDefault(n => n.Id == at);
        return here is null ? Array.Empty<MapNode>() : nodes.Where(n => here.Next.Contains(n.Id)).ToArray();
    }

    /// <summary>True when the boss of the floor is finished: the floor is cleared (<see cref="Run.Arc"/> floors are then cleared for the player).</summary>
    public static bool IsFloorCleared(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Map.Nodes.Any(n => n.Kind == EventKind.Boss && run.Done.Contains(n.Id));
    }

    /// <summary>[user 2026-12-18] The run at the start of the next floor, after its boss was beaten: the wizard keeps the level, experience, gold, cards, deck and gear, is healed to full, has all the mana and one more bottle (<see cref="RunPotion"/>), on the new floor's
    /// map (made from the run's seed, as a run started there would have it). The score and the stashed gold begin at 0 again: the cleared floor has paid them (<see cref="Players.RunRecord"/>). It rolls
    /// nothing of its own. null when the floor is not cleared, and after the last floor.</summary>
    public static Run? NextFloor(Run run)
    {
        if (!IsFloorCleared(run) || run.Arc >= Arcs.All.Count) return null;
        var arc = Arcs.For(run.Arc + 1);
        var next = run with
        {
            Arc = arc.Number, Map = MapMaker.Make(run.Seed, arc), At = null, Done = Array.Empty<int>(), FightTries = new Dictionary<int, int>(),
            Health = WizardLevels.Exact(run.School, run.Level).Health + run.GearHealth, Mana = null, Score = new(), Stashed = 0, FloorsBefore = run.FloorsBefore + 1,
        };
        next = RunPotion.WithOneMore(next);
        return run.PvPRooms ? RunContest.WithPvPRooms(next) : next;          // [task 7.2] a competitive run meets its PvP rounds on every floor
    }

    /// <summary>True for a run that cleared a floor and has not begun the next one: giving it up is no lost run, its last floor is recorded as cleared already.</summary>
    public static bool IsBetweenFloors(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.FloorsBefore > 0 && run.At is null && run.Done.Count == 0 && run.FightTries.Count == 0;
    }

    /// <summary>The run with one copy of each of these cards added to its collection (a card pick, a pack, a dungeon's prize). [E4e-b, user 2026-12-25] A copy more than the player owns: the start
    /// deck's cards are in the deck only, so the deck's copies of that card are written down with it (as <see cref="DeckPool"/> counts them), else the new copy would hide behind them.</summary>
    public static Run WithCards(Run run, IEnumerable<Spell> cards)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(cards);
        var collection = new Dictionary<string, int>(run.Collection);
        foreach (var card in cards) collection[card.Id] = Math.Max(collection.GetValueOrDefault(card.Id), InDeck(run, card.Id)) + 1;
        return run with { Collection = collection };
    }

    /// <summary>
    /// THE one place a WON card enters a run (user, 0.8.4.2, P1 note 7; 0.8.4.3, U36: the card pick of a win or a level-up, a pack, a dungeon prize, a story's pack, a bazaar buy): one copy of
    /// each of <paramref name="cards"/> joins the collection as always (<see cref="WithCards"/>: the collection is what the player owns). <paramref name="dest"/> says where each copy ALSO goes:
    /// <see cref="CardDestination.Collection"/> the collection only; <see cref="CardDestination.MainDeck"/> the run's MAIN deck; <see cref="CardDestination.Treasure"/> the treasure pile
    /// (<see cref="Deck.SideCards"/>). The deck add obeys the run's deck-editor limits (<see cref="DeckRules.Add"/> with <see cref="RunGear.Limits"/>: the size, the copies, the copies of an
    /// own-school card, the card's own most copies, the treasure limit); a card that does not fit the chosen pile stays in the collection only (<see cref="WhyStays"/> says why). The cards are
    /// tried in the order given, each against the deck as it is by then. Collection, or a run with no deck of its own yet: the collection only. It changes the state of a run and rolls nothing.
    /// </summary>
    public static Run GainCards(Run run, IEnumerable<Spell> cards, ContentPack pack, CardDestination dest)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(pack);
        var won = cards.ToList();
        var gained = WithCards(run, won) with { NewCardIds = run.NewCardIds.Concat(won.Select(c => c.Id)).Distinct(StringComparer.Ordinal).ToArray() };      // U37: a gained card is "new" until the editor is left
        if (dest == CardDestination.Collection || gained.Deck is not { } deck) return gained;
        bool treasure = dest == CardDestination.Treasure;
        var limits = RunGear.Limits(gained, pack);
        foreach (var card in won) deck = DeckRules.Add(deck, card, treasure, limits);
        return gained with { Deck = deck };
    }

    /// <summary>[U37] The run with its "new cards" list emptied: called when the player leaves the deck editor, so the next time it is opened only the cards gained since carry a star.</summary>
    public static Run ClearNewCards(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.NewCardIds.Count == 0 ? run : run with { NewCardIds = Array.Empty<string>() };
    }

    /// <summary>[N-duel item 1] The run with one more fight START counted for this node (<see cref="Run.FightTries"/>). Call it, and save the run, as a fight of the node begins and BEFORE its plan
    /// is built: the plan reads the count (<see cref="RunDuels.WithTry"/>), so the first start (count 1) rolls as it always did and a node left unfinished and entered again gets new in-duel dice.
    /// The caller checks <see cref="LeadsToFight"/> first; a node that never fights is left out of the dictionary.</summary>
    public static Run CountFightTry(Run run, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        var tries = new Dictionary<int, int>(run.FightTries) { [node.Id] = run.FightTries.GetValueOrDefault(node.Id) + 1 };
        return run with { FightTries = tries };
    }

    /// <summary>Back-compat shorthand (pre-U36, the "Add won cards to my deck" setting): the main deck when <paramref name="addToDeck"/>, else the collection only. New reward pages pass the 3-way <see cref="CardDestination"/>.</summary>
    public static Run GainCards(Run run, IEnumerable<Spell> cards, ContentPack pack, bool addToDeck) => GainCards(run, cards, pack, DefaultDestination(addToDeck));

    /// <summary>The destination to start a reward page at for the "Add won cards to my deck" setting (<see cref="Settings.AddWonCardsToDeck"/>): the main deck when it is on, else the collection.</summary>
    public static CardDestination DefaultDestination(bool addWonToDeck) => addWonToDeck ? CardDestination.MainDeck : CardDestination.Collection;

    /// <summary>Why a won card would NOT reach <paramref name="dest"/>'s pile and so stay in the collection (<see cref="DeckRules.WhyNotAdd"/> with the run's limits), or null when it fits.
    /// Always null for <see cref="CardDestination.Collection"/> and for a run with no deck of its own yet (there is nothing to refuse).</summary>
    public static string? WhyStays(Run run, Spell card, CardDestination dest, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(pack);
        if (dest == CardDestination.Collection || run.Deck is not { } deck) return null;
        return DeckRules.WhyNotAdd(deck, card, dest == CardDestination.Treasure, RunGear.Limits(run, pack));
    }

    /// <summary>The run with this deck (the wizard plays its own school's deck in a run). [E4e, user 2026-12-13] Nothing the old deck held is lost: like <see cref="ClearDeck"/>, every card of
    /// the old main and treasure pile is owned in the collection at least as many times as the old deck held it (the start deck's cards are in the deck only, not yet in the collection), so
    /// a card the editor takes out stays owned and is free to sell. Taking the max, never adding, so saving again or putting a card back and out again makes no extra copy.</summary>
    public static Run WithDeck(Run run, Deck deck)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(deck);
        if (!string.Equals(deck.School, run.School, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"A {run.School} wizard plays a {run.School} deck, not a {deck.School} one.", nameof(deck));
        return run with { Deck = deck, Collection = run.Deck is { } held ? DeckPool(run, held) : run.Collection };
    }

    /// <summary>[E7b/U41] The run's deck with any card whose id the pack no longer knows dropped from both piles (null stays null). A run saved holding a custom spell that a later pushed
    /// pool file removed (so the merged <see cref="ContentPack"/> no longer has it) still builds a duel — the vanished card is simply gone, exactly as an unknown worn gear piece is
    /// (<see cref="RunGear.WornIds"/>), never a crash. Must wrap <see cref="Run.Deck"/> wherever it is handed to a duel or the stats build, because <see cref="DuelSetup"/> resolves every
    /// deck card with the loud <c>pack.Spell</c>. The saved run is left untouched (never written over just for this); the drop is at consumption and is idempotent.</summary>
    public static Deck? DeckForPack(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        if (run.Deck is not { } deck) return null;
        bool Known(DeckCard c) => pack.AnySpell(c.SpellId) is not null;
        if (deck.Cards.All(Known) && deck.SideCards.All(Known)) return deck;
        return deck with { Cards = deck.Cards.Where(Known).ToArray(), SideCards = deck.SideCards.Where(Known).ToArray() };
    }

    /// <summary>[ours, P1 note 5] The run with its deck cleared, for the Clear button of the deck editor and the backpack. Nothing is lost: every card of the main and the treasure
    /// pile goes back to the collection (at least as many copies as the deck held, as <see cref="DeckPool"/> counts them), and every item card of the worn gear is switched OFF
    /// (<see cref="Run.ItemCardsOff"/>, the same switch as <see cref="RunGear.SwitchItemCard"/>), because item cards are part of the deck the player sees (<see cref="RunGear.ItemCards"/>).
    /// [user 2026-12-18] The gear itself STAYS WORN, with its stats and health: Clear no longer takes it off into the bag. The deck keeps its name, school and limits. A run with no deck
    /// of its own yet gets an empty one.</summary>
    public static Run ClearDeck(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var collection = new Dictionary<string, int>(run.Collection);
        if (run.Deck is { } held)
            foreach (var id in held.Cards.Concat(held.SideCards).Select(c => c.SpellId).Distinct())
                collection[id] = Math.Max(collection.GetValueOrDefault(id), DeckRules.Copies(held, id, false) + DeckRules.Copies(held, id, true));
        var cleared = run with
        {
            Collection = collection,
            Deck = run.Deck is { } d ? DeckRules.Clear(d) : DeckRules.New($"run.{run.School}", "My deck", run.School),
        };
        var off = cleared.ItemCardsOff.Concat(RunGear.ItemCardSources(cleared, pack).Select(s => RunGear.ItemKey(s.Piece.Id, s.Spell.Id))).Distinct().ToArray();
        cleared = cleared with { ItemCardsOff = off };
        return cleared;
    }

    /// <summary>[ours, P1 note 5] The deck would run out at once: no card in the main deck, none in the treasure pile and no item card from the worn gear, so the wizard would lose the
    /// fight on its first turn (out of cards is a loss). A run with no deck of its own is dealt a ready-made one and is not empty.</summary>
    public static bool DeckIsEmpty(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        return run.Deck is { } d && DeckRules.Count(d, false) == 0 && DeckRules.Count(d, true) == 0 && RunGear.ItemCards(run, pack).Count == 0;
    }

    /// <summary>The words that say why a fight does not start with an empty deck.</summary>
    public const string EmptyDeckWhy = "Your deck is empty, so you would lose this fight on your first turn. Open the Backpack, go to Deck and add cards first.";

    /// <summary>True for a node that is, or may turn into, a fight: a duel, a PvP duel, the boss, a dungeon, and a question mark that rolls a fight (not a story, a bazaar, a campfire or a chest).</summary>
    public static bool LeadsToFight(Run run, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind != EventKind.Mystery) return node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss or EventKind.Dungeon;
        var outcome = Mystery.Roll(run, node);
        return outcome.Kind is MysteryKind.PvP or MysteryKind.Team or MysteryKind.Miniboss or MysteryKind.Ambush
            || outcome is { Kind: MysteryKind.Event, Event: EventKind.Duel or EventKind.PvPDuel };
    }

    /// <summary>[ours, P1 note 5] Why the fight at this node may not start, or null when it may: an empty deck (<see cref="DeckIsEmpty"/>) at a node that is a fight
    /// (<see cref="LeadsToFight"/>). A bazaar, a campfire, a chest and a story can still be entered with an empty deck.</summary>
    public static string? WhyNoFight(Run run, MapNode node, ContentPack pack) =>
        DeckIsEmpty(run, pack) && LeadsToFight(run, node) ? EmptyDeckWhy : null;

    /// <summary>The cards the deck editor may use for <paramref name="deck"/>: every card of the collection, and every card already in the deck (the ready-made
    /// deck a run starts with is not in the collection yet), each as many times as the more of the two.</summary>
    public static IReadOnlyDictionary<string, int> DeckPool(Run run, Deck deck)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(deck);
        var pool = new Dictionary<string, int>(run.Collection);
        foreach (var id in deck.Cards.Concat(deck.SideCards).Select(c => c.SpellId).Distinct())
            pool[id] = Math.Max(pool.GetValueOrDefault(id), DeckRules.Copies(deck, id, false) + DeckRules.Copies(deck, id, true));
        return pool;
    }

    /// <summary>How many cards the run owns, the deck's and the others (<see cref="DeckPool"/>): what its pages say.</summary>
    public static int CardsOwned(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return (run.Deck is { } deck ? DeckPool(run, deck) : run.Collection).Values.Sum();
    }

    /// <summary>How many copies of a card the player owns that are not in the deck (main and treasure cards both): the copies that may be sold.</summary>
    public static int FreeCopies(Run run, string spellId)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Math.Max(0, run.Collection.GetValueOrDefault(spellId) - InDeck(run, spellId));
    }

    /// <summary>The copies of a card in the run's deck, main and treasure cards both.</summary>
    private static int InDeck(Run run, string spellId) =>
        run.Deck is null ? 0 : DeckRules.Copies(run.Deck, spellId, false) + DeckRules.Copies(run.Deck, spellId, true);

    // ---- XP of a fight: content (C6) ----
    // Every number here is [ours] and a first pass for the balance stop (C8): the research (docs/w101-reference/roguelike-progression.md) has the XP a level needs
    // (RunXpTable) but nothing on what a fight pays. The aim: a run that wins the duel of every one of rows 1 to 14 reaches about level 45 (Arc.BossMinLevel) at the
    // boss, as the map's levels rise three a row. A fight at level L therefore pays about FightFactor x (the XP of level L): the player is then about three levels
    // up after each row. The formula is for seats that have no number of their own; a content character carries its own XP (card file, roguelike.xp), which is
    // this formula at its level, and a test holds the two together.

    /// <summary>[ours] A fight at level L pays about this many times the XP that level L needs, shared out over the seats of the fight. tools/make-arc1-roster.py has the same number.</summary>
    public const double FightFactor = 3.8;

    /// <summary>[ours] What a seat of this kind is worth against a regular one.</summary>
    public static double KindFactor(RoguelikeKind kind) => kind switch
    {
        RoguelikeKind.Regular => 1.0,
        RoguelikeKind.Elite => 1.5,
        RoguelikeKind.Miniboss => 2.5,
        RoguelikeKind.Boss => 4.0,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a kind of enemy."),
    };

    /// <summary>
    /// [ours] The XP of one enemy of this kind at this level: <see cref="FightFactor"/> x <see cref="KindFactor"/> x the XP the level needs, divided by the seats that fight
    /// at that level (<see cref="RunDuels.EnemyCountByLevel"/> for a regular or elite; a miniboss and a boss fight alone, the XP of a boss node is its boss's and its elite's added),
    /// rounded to the nearest 5, at least 5. The level is kept inside 1 to 180.
    /// </summary>
    public static long FormulaXp(RoguelikeKind kind, int level)
    {
        int at = Math.Clamp(level, 1, RunLevels.MaxLevel);
        int seats = kind is RoguelikeKind.Regular or RoguelikeKind.Elite ? RunDuels.EnemyCountByLevel(at) : 1;
        double xp = FightFactor * KindFactor(kind) * RunLevels.XpFor(at) / seats;
        return Math.Max(5, (long)Math.Floor(xp / 5 + 0.5) * 5);
    }

    /// <summary>[ours, E2/U8] What a whole regular single-enemy fight at this level pays: <see cref="FightFactor"/> x the XP the level needs, rounded to the nearest 5, at least 5 (the level is kept
    /// inside 1 to 180). This is the MODEL fight total that <see cref="EnemyXp"/> keeps for a regular duel whatever its seat count (the lone seat of <see cref="RunDuelPlan.ScalesXpToHistoricSeats"/>);
    /// it equals <see cref="FormulaXp"/> of a regular where the historic divisor is one (levels under 20) and twice it, re-rounded once, where it is two. Without the flat <see cref="EventXp"/>.</summary>
    public static long FightXp(int level)
    {
        int at = Math.Clamp(level, 1, RunLevels.MaxLevel);
        return Math.Max(5, (long)Math.Floor(FightFactor * RunLevels.XpFor(at) / 5 + 0.5) * 5);
    }

    /// <summary>[ours] The XP of the event itself, flat by the kind of node (the same for every level): the little a duel's own reward adds beside its enemies, which carry the
    /// weight. A node without a fight pays nothing. A dungeon pays it for each of its three fights.</summary>
    public static long EventXp(MapNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind switch
        {
            EventKind.Duel => 10,
            EventKind.PvPDuel => 15,
            EventKind.Mystery => 10,
            EventKind.Dungeon => 25,
            EventKind.Boss => 100,
            _ => 0,
        };
    }

    /// <summary>The XP of each enemy of this duel, in order. A seat that is a content character pays that character's own XP (its card-file number; one without a
    /// roguelike block is worth a regular of its level); a plain wizard pays <see cref="FormulaXp"/> at its level, as an elite where its slot rolled one. The count is what gold is paid by.</summary>
    public static IReadOnlyList<long> EnemyXp(ContentPack pack, RunDuelPlan duel)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(duel);
        var seats = duel.Plan.SideB;
        long[] baseXp = seats.Select((seat, i) =>
        {
            if (seat.Character is { } id)
            {
                var def = pack.CharacterById(id);
                return def.Roguelike?.Xp ?? FormulaXp(RoguelikeKind.Regular, def.Build.Level);
            }
            bool elite = i < duel.EnemyElite.Count && duel.EnemyElite[i];
            return FormulaXp(elite ? RoguelikeKind.Elite : RoguelikeKind.Regular, seat.Level ?? duel.Plan.Level);
        }).ToArray();

        // [E1/U12 XP1, user ruling 2026-12-11] A regular/elite roguelike duel can now seat a count (RunDuels.EnemyCount) that differs from the historic seat divisor
        // (RunDuels.EnemyCountByLevel) that the per-enemy XP above is still divided by. Before GD/U12 the divisor always equalled the seat count, so a fight paid
        // FightFactor x (sum of KindFactor) x XpFor(level) in TOTAL regardless of level or count. To preserve that for ANY actual count we rescale each seat by
        // historicSeats/actualSeats: a lone L20-30 enemy (historic 2) pays double, a pair at L15-19 (historic 1) pays half, so the FIGHT TOTAL matches the XP model.
        // Only fights flagged ScalesXpToHistoricSeats (the PvE Duel node, the PvPDuel node, dungeon regular/elite) are touched; boss/ambush/miniboss/team keep their counts, untouched.
        // No dice: deterministic arithmetic. A no-op when the actual count equals the historic one (levels 1-14, levels > 30, and 15-30 when the seed seated the historic
        // count) => byte-identical to before.
        int n = baseXp.Length;
        if (!duel.ScalesXpToHistoricSeats || n == 0) return baseXp;
        int level = Math.Clamp(duel.Plan.Level, 1, RunLevels.MaxLevel);
        int historic = RunDuels.EnemyCountByLevel(level);
        if (n == historic) return baseXp;

        // Each seat's XP once the fight is shared over the ACTUAL count n: a plain seat is the formula with n as the divisor (the historic divisor cancels, so no double
        // rounding), a content character is its authored XP x historic/n (authored numbers stay as stored; only the runtime payout is rescaled).
        var weight = new double[n];
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            if (seats[i].Character is { } id && pack.CharacterById(id).Roguelike is { } rl)
                weight[i] = (double)rl.Xp * historic / n;
            else if (seats[i].Character is not null)
                weight[i] = (double)baseXp[i] * historic / n;
            else
            {
                bool elite = i < duel.EnemyElite.Count && duel.EnemyElite[i];
                weight[i] = FightFactor * KindFactor(elite ? RoguelikeKind.Elite : RoguelikeKind.Regular) * RunLevels.XpFor(level) / n;
            }
            sum += weight[i];
        }

        // The fight total, rounded to the nearest 5 (>= 5), then apportioned back over the seats in units of 5 by largest remainder: the per-enemy numbers stay
        // proportional (an elite still worth 1.5x a regular) and their sum is EXACTLY the rounded total (no per-enemy rounding drift).
        long total = Math.Max(5, (long)Math.Floor(sum / 5 + 0.5) * 5);
        long units = total / 5;
        var floors = new long[n];
        var frac = new (double Frac, int Index)[n];
        long used = 0;
        for (int i = 0; i < n; i++)
        {
            double share = sum > 0 ? weight[i] / sum * units : (double)units / n;
            floors[i] = (long)Math.Floor(share);
            frac[i] = (share - floors[i], i);
            used += floors[i];
        }
        foreach (var f in frac.OrderByDescending(f => f.Frac).ThenBy(f => f.Index).Take((int)(units - used)))
            floors[f.Index]++;
        return floors.Select(u => u * 5).ToArray();
    }

    /// <summary>[ours] The XP of one elite at this level (what a campfire's strengthen is worth twice): <see cref="FormulaXp"/> of an elite.</summary>
    public static long EliteXp(int level) => FormulaXp(RoguelikeKind.Elite, level);
}
