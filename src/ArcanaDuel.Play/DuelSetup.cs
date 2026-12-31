using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play;

/// <summary>
/// Maps every live <see cref="Combatant"/> to its <see cref="Seat"/>, level, name and player flag, as the person at this
/// computer sees them: their own side is always team 0. In a duel of several people somebody on side B therefore sees
/// <see cref="DuelState.TeamB"/> as team 0. A <b>place</b> is a seat in the plan (0 = side A, 1 = side B), the same for everybody.
/// Built once at setup and read (never mutated) by the session when it snapshots.
/// </summary>
internal sealed class SeatMap
{
    private readonly Dictionary<Combatant, (Seat Seat, int Level, bool IsPlayer)> _info = new();
    private readonly Dictionary<Seat, Combatant> _bySeat = new();
    private readonly Dictionary<Combatant, string> _names = new();

    /// <summary>Names for the second, third... wizard of a school in one duel (a school has one wizard, with one name), and for the computer
    /// entrants of a tournament. No first name is used twice, here or in the pack, because the screens use the first name alone. 8 a side needs
    /// 15; a 32-entrant tournament (0.8.4.3, U14) with one person needs 31 computer names, so there are 32 here (the pack adds more besides).</summary>
    internal static readonly string[] SpareNames =
    {
        "Wilhelmina Thimbleby", "Percival Marrowfat", "Clementine Saltbutter", "Ignatius Plumley",
        "Rosamund Teakettle", "Fergus Dillwater", "Dorothea Inkpen",
        // 8 a side (0.8.3): sixteen of one school need fifteen.
        "Cornelius Puddingstone", "Philippa Quillfeather", "Bartholomew Gooseberry", "Winifred Candlewick",
        "Archibald Mossbottom", "Lavinia Pepperpot", "Ottoline Buttonhook", "Ambrose Wickerbasket",
        // 32-entrant tournaments (0.8.4.3): up to thirty-one computers need thirty-one spare names.
        "Thaddeus Nettlewhistle", "Gwendolyn Harpsicord", "Horace Brambleton", "Beatrix Snailwater",
        "Prudence Fennelwick", "Reginald Thornbuckle", "Hepzibah Crumblesnatch", "Millicent Dewberry",
        "Ferdinand Oatcake", "Octavia Mossgrove", "Leopold Pennywhistle", "Henrietta Birchbark",
        "Cuthbert Fernsby", "Marigold Tangleroot", "Edmund Larkspur", "Phineas Copperkettle", "Gertrude Wimblesham",
    };

    private readonly int _ownTeam;
    private readonly DuelState _state;

    /// <param name="plan">Usernames for the wizards that people play; null for a duel with nobody's name in it.</param>
    /// <param name="own">The place of the person at this computer.</param>
    public SeatMap(DuelState state, IReadOnlyDictionary<Combatant, int> levels, DuelPlan plan, Seat own)
    {
        _ownTeam = own.Team;
        _state = state;
        // People first: no computer wizard may have the first name of somebody's username. The order is the plan's, so
        // everybody sees the same names.
        foreach (var place in plan.People)
            if (plan.At(place).Person is { Length: > 0 } person) _names[AtPlace(state, place)] = person;
        for (int team = 0; team <= 1; team++)
            for (int i = 0; i < (team == 0 ? plan.SideA : plan.SideB).Count; i++)
                if (plan.At(new Seat(team, i)) is { Person: null, Called: { Length: > 0 } called } && !IsTaken(called)) _names[AtPlace(state, new Seat(team, i))] = called;
        Add(state.TeamA, 0, levels, own);
        Add(state.TeamB, 1, levels, own);
    }

    /// <summary>Somebody who comes into the running duel, on this place of the plan.</summary>
    public void Came(Combatant c, Seat place, int level, bool isPlayer, SeatPlan plan)
    {
        var seat = Turn(place);
        _info[c] = (seat, level, isPlayer);
        _bySeat[seat] = c;
        string name = plan.Person is { Length: > 0 } person ? person : plan.Called is { Length: > 0 } called ? called : c.Name;
        _names[c] = plan.Person is null && IsTaken(name) ? SpareNames.FirstOrDefault(n => !IsTaken(n)) ?? name : name;
    }

    /// <summary>False for a place whose wizard has not come into the duel yet.</summary>
    public bool Has(Seat place) => _bySeat.ContainsKey(Turn(place));

    private static Combatant AtPlace(DuelState state, Seat place) => (place.Team == 0 ? state.TeamA : state.TeamB)[place.Position];

    private void Add(IReadOnlyList<Combatant> team, int side, IReadOnlyDictionary<Combatant, int> levels, Seat own)
    {
        for (int i = 0; i < team.Count; i++)
        {
            var seat = Turn(new Seat(side, i));
            _info[team[i]] = (seat, levels.TryGetValue(team[i], out var lv) ? lv : 1, own == new Seat(side, i));
            _bySeat[seat] = team[i];
            if (!_names.ContainsKey(team[i]))
                _names[team[i]] = IsTaken(team[i].Name) ? SpareNames.FirstOrDefault(n => !IsTaken(n)) ?? team[i].Name : team[i].Name;
        }
    }

    private bool IsTaken(string name) => _names.Values.Any(n => string.Equals(FirstName(n), FirstName(name), StringComparison.OrdinalIgnoreCase));
    /// <summary>The words the screens use for a wizard: the first name, or the whole name when it starts with a title, as the name plates show it (App <c>PlateName.Shown</c>):
    /// two enemies "The Great Pickle" and "The Thing Under the Bunk Bed" are not the same name. [0.8.4.4]</summary>
    internal static string FirstName(string name) => name.Split(' ')[0] is var first && Array.Exists(Titles, t => string.Equals(t, first, StringComparison.OrdinalIgnoreCase)) ? name : first;

    /// <summary>The words a name may start with that the plates show whole (the same list as App <c>PlateName</c>).</summary>
    private static readonly string[] Titles = { "The", "Sir", "Lord", "Lady", "Dr." };

    /// <summary>From a place in the plan to the seat this person sees, and back (it is the same step).</summary>
    public Seat Turn(Seat seat) => _ownTeam == 0 ? seat : seat with { Team = 1 - seat.Team };

    /// <summary>Where it stands, also for a minion that has just left.</summary>
    public Seat SeatOf(Combatant c) => c.AsMinion is { } m ? new Seat(_info[m.Owner].Seat.Team, c.Place) : _info[c].Seat;
    /// <summary>The name the screens and the log show: the wizard's own, or a spare one if it is already taken.</summary>
    public string NameOf(Combatant c) => c.AsMinion is null ? _names[c] : c.Name;
    public int LevelOf(Combatant c) => c.AsMinion is null ? _info[c].Level : c.Level;
    public bool IsPlayer(Combatant c) => c.AsMinion is null && _info[c].IsPlayer;
    public Combatant At(Seat seat) => _bySeat[seat];
    /// <summary>The wizard of this seat, or the minion that stands there now.</summary>
    public bool TryAt(Seat seat, out Combatant c) =>
        _bySeat.TryGetValue(seat, out c!) || (c = _state.TeamA.Concat(_state.TeamB).FirstOrDefault(m => m.AsMinion is not null && SeatOf(m) == seat)!) is not null;
}

/// <summary>
/// The single seam that turns <see cref="DuelChoices"/> into a runnable duel. Today it runs the PLACEHOLDER
/// path (synthesised level-50 wizards per the app2d spec §5, in-memory decks from the pack's spells of the
/// chosen school). When track A ships level-50 <c>char.*</c> characters, flip <see cref="UseRealCharacters"/>.
/// </summary>
internal static class DuelSetup
{
    /// <summary>The most wizards a side: 8 against 8 (user, 2026-12-05).</summary>
    public const int MaxSide = DuelChoices.MaxSide;

    internal sealed record Built(
        DuelState State,
        IReadOnlyDictionary<Combatant, IDuelController> Controllers,
        DuelPlan Plan,
        int? StartingTeam,
        SeatMap Seats,
        IReadOnlyList<string> Warnings,
        string OpponentKind)
    {
        /// <summary>Who Hard fought, for Hard's memory between fights (Task 2.3); read after the duel (<see cref="HabitWatch.Learned"/>).</summary>
        public HabitWatch Habits { get; init; } = new();
    }

    /// <summary>Track A has shipped the seven level-50 <c>char.*</c> wizards (one per school) and their decks,
    /// so the real-character path is live. The synthesised path below stays only as a defensive fallback for a
    /// school with no level-50 character in the pack.</summary>
    internal const bool UseRealCharacters = true;

    private static readonly string[] MainSchools =
        { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    /// <summary>The schools a wizard can have.</summary>
    public static IReadOnlyList<string> Schools => MainSchools;

    private static readonly Dictionary<string, string> Surnames = new()
    {
        ["fire"] = "Emberkin", ["ice"] = "Frostvar", ["storm"] = "Galecrest", ["myth"] = "Stonewing",
        ["life"] = "Thornbrook", ["death"] = "Grimmel", ["balance"] = "Sandoval",
    };

    private static readonly string[] Given =
        { "Aric", "Bryn", "Caol", "Dara", "Ezren", "Fenn", "Gale", "Hale" };

    /// <summary>The plan for one person against the computer. Which school a random wizard gets depends on the seed alone. Computer wizards and
    /// a person with a random school get a random deck.</summary>
    public static DuelPlan PlanFor(ContentPack pack, DuelChoices choices)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(choices);
        int seed = choices.Seed ?? new Random().Next();
        var pick = new Random(seed);
        int side = Math.Clamp(choices.SideSize, 1, DuelSetup.MaxSide);

        string player = Resolve(choices.PlayerSchool, pick);
        string opponent = Resolve(choices.OpponentSchool, pick);
        var sideA = new List<SeatPlan> { new(player, choices.PlayerName ?? "") 
        {
            Deck = choices.PlayerSchool is null ? null : choices.Decks?.GetValueOrDefault(player),
            Badge = choices.PlayerBadge, Look = choices.PlayerLooks?.GetValueOrDefault(player),
        } };
        for (int i = 1; i < side; i++) sideA.Add(new(Resolve(null, pick)));   // your side always plays well
        var sideB = new List<SeatPlan> { new(opponent, Difficulty: choices.Difficulty) };
        for (int i = 1; i < side; i++) sideB.Add(new(Resolve(null, pick), Difficulty: choices.Difficulty));
        // What the player set comes on top: the dice above are rolled all the same, so the other places stay what that seed gives.
        foreach (var set in choices.Computers ?? Array.Empty<ComputerPick>())
        {
            var seats = set.Seat.Team == 0 ? sideA : sideB;
            if (set.Seat.Position < 0 || set.Seat.Position >= seats.Count || seats[set.Seat.Position].Person is not null) continue;
            var seat = seats[set.Seat.Position];
            if (IsMainSchool(set.School)) seat = seat with { School = set.School };
            if (set.Deck is { } deck && deck.School == seat.School) seat = seat with { Deck = deck };
            if (set.Difficulty is { } difficulty && set.Seat.Team == 1) seat = seat with { Difficulty = difficulty };
            seats[set.Seat.Position] = seat;
        }
        // Hard's memory of the player (Task 2.3) goes into the plan, only when a Hard computer is there to use it: any other plan stays as it was.
        if (choices.PlayerHabit is { } habit && sideA.Concat(sideB).Any(s => s.Person is null && s.Difficulty == Difficulty.Hard))
            sideA[0] = sideA[0] with { Prior = habit };
        var plan = new DuelPlan(choices.Format, seed, sideA, sideB)
        {
            Level = WizardLevels.Fit(choices.Level), TurnSeconds = choices.Rules.SecondsFor(choices.Format),
            Stats = choices.Rules.Stats.IsDefault ? null : choices.Rules.Stats.Fit(),
            FastPvP = choices.Rules.FastFor(choices.Format), PetPlaces = choices.Rules.PetPlaces,
        };
        plan = DealRandomDecks(pack, plan, choices.HomeMade ?? Array.Empty<Deck>(), _ => choices.PlayerSchool is null);
        return choices.Gear is { } gear ? Dress(pack, plan, choices.Rules, gear.RunPack, gear.BestFound, _ => gear.Sets) : plan;
    }

    // ---- gear (task 6.4): only ids go into the plan; nothing here takes a roll of the duel ----

    /// <summary>The plan with everybody's gear: people wear the set of the plan's level out of <paramref name="setsOf"/> their place, computer wizards a set of their own when the rules say so. A
    /// character of the card file keeps what it has. The same plan when nobody wears any. The duel has to be built with <see cref="GearSets.PackFor"/> of the same two packs.</summary>
    /// <param name="cards">The pack of the duel's cards.</param>
    /// <param name="runPack">Where the pieces and their pools come from.</param>
    internal static DuelPlan Dress(ContentPack cards, DuelPlan plan, GameRules rules, ContentPack runPack, int bestFound, Func<Seat, IReadOnlyList<GearSet>?> setsOf)
    {
        if (!rules.Gear) return plan;
        var pack = GearSets.PackFor(cards, runPack);
        int level = WizardLevels.Fit(plan.Level);
        // A place without a school gets it only when the duel is built, out of the seed. Build it once to see: settling it here would move every roll after it.
        IReadOnlyList<Combatant>[]? drawn = null;
        string SchoolOf(SeatPlan seat, Seat place)
        {
            if (seat.School is { } school) return school;
            if (drawn is null)
            {
                var state = Build(cards, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State;
                drawn = new[] { state.TeamA, state.TeamB };
            }
            return drawn[place.Team][place.Position].OwnSchoolId;
        }
        SeatPlan[] Side(int team, IReadOnlyList<SeatPlan> seats) => seats.Select((seat, i) =>
        {
            var place = new Seat(team, i);
            if (seat.Character is not null) return seat;
            if (seat.Person is not null)
                return setsOf(place) is { Count: > 0 } sets ? seat with { GearIds = PersonGear(pack, sets, SchoolOf(seat, place), level) } : seat;
            return rules.ComputerGear && bestFound > 0
                ? seat with { GearIds = ComputerWears(pack, runPack, SchoolOf(seat, place), level, bestFound, RunSeeds.For(plan.Seed, team, i, "computer-gear")) } : seat;
        }).ToArray();
        var dressed = plan with { SideA = Side(0, plan.SideA), SideB = Side(1, plan.SideB) };
        return WearsGear(dressed) ? dressed : plan;
    }

    internal static bool WearsGear(DuelPlan plan) => plan.SideA.Concat(plan.SideB).Any(s => s.GearIds is { Count: > 0 });

    /// <summary>Every piece the plan's wizards wear is in the pack, with its item cards: a check for plans that come from elsewhere.</summary>
    internal static bool HasGear(ContentPack pack, DuelPlan plan) => plan.SideA.Concat(plan.SideB).SelectMany(s => s.GearIds ?? Array.Empty<string>()).Distinct()
        .All(id => pack.Gear.FirstOrDefault(g => g.Id == id) is { } gear && gear.ItemCards.All(c => pack.Spells.Any(s => s.Id == c.SpellId)));

    /// <summary>What a person with these sets wears, or null for nothing.</summary>
    internal static IReadOnlyList<string>? PersonGear(ContentPack pack, IReadOnlyList<GearSet> sets, string school, int level) =>
        GearSets.Worn(sets, pack, school, level).Ids is { Count: > 0 } ids ? ids : null;

    /// <summary>What a computer wizard wears: <see cref="ComputerGear"/>, without a piece the duel's pack can not play (one with a home-made card of the pool file). null for nothing.</summary>
    internal static IReadOnlyList<string>? ComputerWears(ContentPack pack, ContentPack runPack, string school, int level, int bestFound, int seed) =>
        PersonGear(pack, new[] { new GearSet(school, level, ComputerGear(runPack, school, level, bestFound, seed).ToDictionary(id => runPack.GearById(id).Slot)) }, school, level);

    /// <summary>The set of a computer wizard (user, N-q26): for each slot one piece of the pools of <paramref name="pack"/> at the duel's level or the nearest below, never above
    /// <paramref name="bestFound"/> (0 = nothing at all), its kind drawn as in a chest. The same for the same <paramref name="seed"/>. In the order of the slots.
    /// [ours] A slot with no piece at that level gets one of the nearest level below that has one.</summary>
    public static IReadOnlyList<string> ComputerGear(ContentPack pack, string school, int duelLevel, int bestFound, int seed)
    {
        ArgumentNullException.ThrowIfNull(pack);
        int top = Math.Min(duelLevel, bestFound);
        var bySlot = new Dictionary<string, IReadOnlyList<Gear>>();
        for (int at = top; at >= 1 && bySlot.Count < RunGear.Slots.Count; at = at / Rewards.PackBand * Rewards.PackBand - 1)
            foreach (var slot in RunGear.Pool(pack, school, at).Where(g => g.Level <= top).GroupBy(g => g.Slot))
                if (RunGear.Slots.Contains(slot.Key)) bySlot.TryAdd(slot.Key, slot.ToArray());
        var dice = new SeededRandom(seed);
        return RunGear.Slots.Where(bySlot.ContainsKey).SelectMany(s => RunGear.DrawByTier(bySlot[s], 1, RunGear.CommonChance, dice, RunGear.SchoolChance)).Select(g => g.Id).ToArray();
    }

    /// <summary>Gives every computer wizard, and the people <paramref name="random"/> says yes to, a school if it has none yet and a random deck:
    /// ready-made or one of <paramref name="homeMade"/>. Only the computer that makes the plan knows those decks, so they go into the plan.
    /// <paramref name="enemyCardLevelCap"/> (P1 note 2, the plain wizards of a PvP event of a run): the wizards of side B hold only cards of that level or lower, see
    /// <see cref="DeckRules.CappedPool"/>; the pool is cut before the roll, so a seat still takes exactly one roll. null = no cap, the deck is dealt as always.</summary>
    public static DuelPlan DealRandomDecks(ContentPack pack, DuelPlan plan, IReadOnlyList<Deck> homeMade, Func<Seat, bool> random, int? enemyCardLevelCap = null)
    {
        var pick = new Random(unchecked(plan.Seed * 31 + 17));      // a row of its own, so the schools of a seed stay what they were
        SeatPlan[] Side(int team, IReadOnlyList<SeatPlan> seats, int enemies) => seats.Select((seat, i) =>
        {
            if (seat.Character is not null || seat.Deck is not null || (seat.Person is not null && !random(new Seat(team, i)))) return seat;
            string school = Resolve(seat.School, pick);
            var pool = DeckRules.RandomPool(pack, school, plan.Format, plan.Level, seats.Count, enemies, homeMade, plan.PetPlaces);
            if (team == 1 && enemyCardLevelCap is int cap) pool = DeckRules.CappedPool(pack, pool, school, plan.Format, plan.Level, cap);
            return seat with { School = school, Deck = pool.Count > 0 ? pool[pick.Next(pool.Count)] : null };
        }).ToArray();
        return plan with { SideA = Side(0, plan.SideA, plan.SideB.Count), SideB = Side(1, plan.SideB, plan.SideA.Count) };
    }

    public static Built Build(ContentPack pack, DuelChoices choices, IDuelController playerController) =>
        Build(pack, PlanFor(pack, choices), new Seat(0, 0), _ => playerController);

    /// <summary>Builds the duel of a plan. <paramref name="person"/> gives the controller for each place that a person plays.</summary>
    public static Built Build(ContentPack pack, DuelPlan plan, Seat own, Func<Seat, IDuelController> person)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(person);
        if (plan.SideA.Count is < 1 or > MaxSide || plan.SideB.Count is < 1 or > MaxSide)
            throw new ArgumentException("A side has 1 to 8 wizards.", nameof(plan));
        if (!plan.HasSaneTurns)
            throw new ArgumentException("A split side has eight wizards, and the first side is 0 or 1.", nameof(plan));
        if (!HasCharacters(pack, plan))
            throw new ArgumentException("A character seat names a character of the card file and is played by the computer.", nameof(plan));

        int level = WizardLevels.Fit(plan.Level);
        var pick = new Random(plan.Seed);
        var warnings = new List<string>();
        var controllers = new Dictionary<Combatant, IDuelController>();
        var levels = new Dictionary<Combatant, int>();
        string opponentKind = "greedy";
        int nameIdx = 0;
        // Hard's memory (Task 2.3): the priors the PLAN carries for the people, keyed to their wizards. Hard computers of side A are made before
        // side B's wizards exist, so they share this one dictionary, filled as the people are made and only read once the duel is running.
        var priors = new Dictionary<Combatant, HabitPrior>();
        var habits = new HabitWatch();

        List<Combatant> Side(IReadOnlyList<SeatPlan> seats, int team, int enemies)
        {
            var wizards = new List<Combatant>(seats.Count);
            for (int i = 0; i < seats.Count; i++)
            {
                if (seats[i].Guard is { } minion)
                {
                    var kind = pack.Minions.First(m => m.Id == minion);
                    int guardLevel = seats[i].Level ?? level;
                    var guard = new Combatant(kind.Name, kind.SchoolId, Lanes.LanePack.GuardHealth(kind), MinionKind.StartingPips) { Level = guardLevel, IsCharacter = true };
                    if (seats[i].StartHealth is int left) guard.StartAt(left);
                    levels[guard] = guardLevel;
                    controllers[guard] = new Lanes.GuardController(kind);
                    wizards.Add(guard);
                    continue;
                }
                if (seats[i].Character is { } id)
                {
                    // A boss: as the card file has it, no dice rolled for it. A run's enemy (P1 note 3) caps its authored deck to the node level, its boss spells excepted.
                    var def = Careers.CareerFoes.Seated(pack, seats[i]);
                    var boss = CharacterOf(pack, def, seats[i].CardLevelCap, plan.BossCheats);
                    if (seats[i].ReshuffleWhenEmpty && boss.Cards is { } bossPiles) bossPiles.ReshuffleWhenEmpty = true;     // [N-duel item 13] a run's enemy reshuffles its discard instead of running out
                    Ease(boss, seats[i]);
                    if (seats[i].StartHealth is int wounded) boss.StartAt(wounded);
                    levels[boss] = def.Build.Level;
                    controllers[boss] = new DuelistAiController(LegalSchoolSpells(pack, def.Build.SchoolId, plan.Format, def.Build.Level)) { NeverStuck = seats[i].NeverStuck };
                    if (team != own.Team) opponentKind = "duelist";
                    wizards.Add(boss);
                    continue;
                }
                string school = Resolve(seats[i].School, pick);
                // A seat with its own exact level (Roguelike) has that level's numbers; without one, nothing here differs from before.
                int seatLevel = seats[i].Level ?? level;
                var exact = seats[i].Level is int lv ? WizardLevels.Exact(school, lv) : null;
                // Health and power pips are the chart's; archmastery is never 0 (user, question BO): 1.0 below level 50, the chart's 0.8 x level from 50 on.
                if (exact is not null) exact = exact with { Archmastery = seats[i].Level < 50 ? 1.0 : exact.Archmastery };
                // GearIds (C7): the worn gear of this seat, resolved against the pack; none = the wizard is built exactly as before.
                var gear = GearOf(pack, seats[i].GearIds);
                // [E9] A roguelike boon's hidden stat piece, if any: appended so it is summed by the same aggregator as the worn gear (it carries no item cards). null = unchanged.
                if (seats[i].ExtraGear is { Count: > 0 } extra)
                    gear = gear.Count == 0 ? extra : gear.Concat(extra).ToArray();
                // [P2-counters / P2-bigdeck, user rulings 2026-12-17 "Yes, Hard only" + 2026-12-18 "Test a bigger deck"] A Hard computer enemy COULD get
                // counter cards added to the deck handed to it (HardCounterKit; the plan's stored deck stays un-kitted, so IsSane validates that). BUT measuring
                // every variant (swap, additive k=2/4/6, additive weakness-only) found NONE makes Hard beat player-likes more than Medium — they all cost win rate
                // (swap ~-12, additive ~-2 to -5, weakness-only ~-7; docs/hard-ai-measurement-2026-12.md sections 10-11). So the SHIPPED kit size is 0: no deck
                // change. Hard's counter-USE (HardAiController.TryCounters, Core) stays on and is the safe positive. Flip ShippedCounterKitSize (and pass `additive`)
                // only if a future measured kit clears the +10 bar; the user decides.
                const int ShippedCounterKitSize = 0;
                var seatDeck = seats[i].Deck;
                if (seatDeck is not null && seats[i].Person is null && seats[i].Difficulty == Difficulty.Hard && ShippedCounterKitSize > 0)
                    seatDeck = HardCounterKit.Apply(pack, seatDeck, school, plan.Format, seatLevel, ShippedCounterKitSize);
                var c = MakeWizard(pack, school, plan.Format, seatLevel, seats.Count, enemies, seatDeck, pick, Given[nameIdx++ % Given.Length], warnings, plan.Stats ?? Default, exact, gear, seats[i].ItemCardsOff, plan.NoMana);
                Ease(c, seats[i]);
                if (seats[i].StartHealth is int hp) c.StartAt(hp);
                if (seats[i].StartMana is int mana) c.StartManaAt(mana);
                if (seats[i].ReshuffleWhenEmpty && c.Cards is { } wizardPiles) wizardPiles.ReshuffleWhenEmpty = true;     // [N-duel item 13] a run's enemy reshuffles its discard instead of running out
                // [E1/U30] Extra starting pips of the plan (an ambush's player seat): only the player seat ever carries > 0, so every other seat is built as before.
                if (seats[i].ExtraStartingPips > 0) c.GrantStartingPips(seats[i].ExtraStartingPips);
                levels[c] = seatLevel;
                if (seats[i].Person is { } who)
                {
                    controllers[c] = person(new Seat(team, i));
                    habits.Person(who, team, c);
                    if (seats[i].Prior is { } prior) priors[c] = prior;
                }
                else
                {
                    controllers[c] = Computer(pack, school, plan.Format, seatLevel, seats[i].Difficulty, out string kind, priors);
                    if (controllers[c] is HardAiController hard) habits.Hard(team, hard);
                    if (team != own.Team) opponentKind = kind;
                }
                wizards.Add(c);
            }
            if (seats.Any(s => s.Guard is not null))
                for (int i = 0; i < seats.Count; i++) wizards[i].BehindGuards = seats[i].Guard is null;
            return wizards;
        }

        var state = new DuelState(Side(plan.SideA, 0, plan.SideB.Count), Side(plan.SideB, 1, plan.SideA.Count))
        {
            FastPvP = plan.FastPvP && plan.Format != DuelFormat.PvE,
            SplitTeam = plan.SplitTeam, PetPlaces = plan.PetPlaces, GrowsFrom = plan.GrowsFrom, DownIsOut = plan.DownIsOut,
            PeopleTeams = new[] { 0, 1 }.Where(t => (t == 0 ? plan.SideA : plan.SideB).Any(s => s.Person is not null)).ToArray(),
        };
        var seats = new SeatMap(state, levels, plan, own);
        // null = the engine rolls the starting side from its own (seeded) RNG.
        return new Built(state, controllers, plan, plan.StartingTeam, seats, warnings, opponentKind) { Habits = habits };
    }

    /// <summary>[user 2026-12-18] The weaker health and the slower pips of an enemy of a lone player's ambush. Every other seat is left as it was built.</summary>
    private static void Ease(Combatant c, SeatPlan seat)
    {
        if (seat.HealthPercent < 100) c.WeakenTo(seat.HealthPercent);
        c.SlowPips = seat.SlowPips;
    }

    /// <summary>Every character seat names a character of the pack that has a deck, and nobody plays it but the computer.</summary>
    internal static bool HasCharacters(ContentPack pack, DuelPlan plan) =>
        plan.SideA.Concat(plan.SideB).All(s => s?.Guard is null || (s.Person is null && pack.Minions.Any(m => m.Id == s.Guard)))
        && plan.SideA.Concat(plan.SideB).All(s => s?.Character is null
            || (s.Person is null && pack.Characters.Any(c => c.Id == s.Character && c.Build.Deck is not null)));

    /// <summary>[task 7.2] Every seat names a school a wizard can have, or none. A character brings its own: one enemy of a run's floors 4 and 5 is a Moon creature, and a guest's game refused the
    /// host's duel for it.</summary>
    internal static bool HasSaneSchools(DuelPlan plan) => plan.SideA.Concat(plan.SideB).All(s => s?.School is null || IsMainSchool(s.School) || s.Character is not null);

    /// <summary>A character of the card file with its own deck (main and side), its own level and numbers. <paramref name="cardLevelCap"/> (P1 note 3, a run's PvE enemy):
    /// cap its authored deck to cards at or below that level, its own boss spells excepted (<see cref="DeckRules.CapCharacterDeck"/>); null = its deck as authored.</summary>
    private static Combatant CharacterOf(ContentPack pack, CharacterDef def, int? cardLevelCap = null, bool cheats = true)
    {
        // The deck the character fights with (P1 note 3: capped to the node level for a run's enemy): used both for the drawn cards (CardPiles below) and the build's own Deck metadata.
        var deck = cardLevelCap is int cap ? DeckRules.CapCharacterDeck(pack, def.Build.Deck!, cap) : def.Build.Deck!;
        var build = def.Build with { Deck = deck, IsCharacter = true };
        if (!cheats) build = build with { Cheats = Array.Empty<Cheat>() };      // [task 5.5] "Boss cheats" off: it comes without them, so none can go off
        // A boss's deck may hold the spells only bosses have.
        List<Spell> Cards(IReadOnlyList<DeckCard> cards) => cards.SelectMany(c => Enumerable.Repeat(pack.AnySpell(c.SpellId) ?? pack.Spell(c.SpellId), c.Copies)).ToList();
        var main = Cards(deck.Cards);
        var piles = new CardPiles(main, Cards(deck.SideCards), build.Level, pack.FusionsOf(build.SchoolId));
        // School pips are of the seven only: a boss of another school (shadow) collects those its cards ask for.
        return (build with { FirstPipSchool = build.FirstPipSchool ?? PipSchoolFor(build.SchoolId, main), BaseShadowRating = WizardLevels.ShadowRating(build.Level) }).Build(piles);
    }

    /// <summary>The computer that plays on for somebody who went away.</summary>
    public static IDuelController TakeOver(ContentPack pack, string school, DuelFormat format, int level) =>
        Computer(pack, school, format, WizardLevels.Fit(level), Difficulty.Medium, out _, null);

    public static bool IsMainSchool(string? school) => school is not null && MainSchools.Contains(school);

    private static string Resolve(string? school, Random pick) =>
        IsMainSchool(school) ? school! : MainSchools[pick.Next(MainSchools.Length)];

    private static IDuelController Computer(ContentPack pack, string school, DuelFormat format, int level, Difficulty difficulty, out string kind, IReadOnlyDictionary<Combatant, HabitPrior>? priors)
    {
        var candidates = LegalSchoolSpells(pack, school, format, level);
        // The injected candidates are only used for a deckless creature; our wizards have hands, so the greedy AI,
        // the duelist and the hard controller all read the hand (Core: Greedy/Duelist/HardAiController).
        switch (difficulty)
        {
            case Difficulty.Easy:
                kind = "greedy";
                return new GreedyAiController(candidates);
            case Difficulty.Hard:
                // Priors (Task 2.3) come from the plan, keyed to the people's wizards: never from a file here, so every computer starts alike.
                kind = "hard";
                return new HardAiController(candidates, priors);
            default:
                kind = "duelist";
                return new DuelistAiController(candidates);
        }
    }

    /// <summary>The pack's level-50 character for a school, or null (then the synthesised wizard is used).</summary>
    private static CharacterDef? RealLevel50(ContentPack pack, string school) =>
        pack.Characters.FirstOrDefault(c =>
            c.Build.Level == 50 && string.Equals(c.Build.SchoolId, school, StringComparison.OrdinalIgnoreCase));

    /// <summary>Expands a deck's cards into one spell per copy, in deck order (as the engine's EncounterBuilder does).</summary>
    private static List<Spell> Expand(ContentPack pack, IReadOnlyList<DeckCard> cards) =>
        cards.SelectMany(c => Enumerable.Repeat(pack.Spell(c.SpellId), c.Copies)).ToList();

    private static readonly WizardStats Default = new();

    /// <summary>The gear of these ids, in order (a seat's worn gear). An id the pack does not know throws, like <see cref="ContentPack.GearById"/>.</summary>
    internal static IReadOnlyList<Gear> GearOf(ContentPack pack, IReadOnlyList<string>? ids) =>
        ids is null or { Count: 0 } ? Array.Empty<Gear>() : ids.Select(pack.GearById).ToArray();

    /// <summary>The extra cards worn gear brings into the main deck (C7): one spell per copy, in the order of the gear. They are cards of the PACK (DW).
    /// Never part of the deck itself, so they are not counted against its size limit (<see cref="DeckRules"/>) and a copy beside the deck's own copies of the same spell stacks.
    /// [U11] <paramref name="off"/>: the item cards the player switched off (<see cref="Roguelike.RunGear.ItemKey"/>) are left out; the gear itself is worn whole either way.</summary>
    internal static IReadOnlyList<Spell> ItemCardsOf(ContentPack pack, IReadOnlyList<Gear> gear, IReadOnlyCollection<string>? off = null) =>
        gear.SelectMany(g => g.ItemCards.Where(ic => off is not { Count: > 0 } || !off.Contains(Roguelike.RunGear.ItemKey(g.Id, ic.SpellId))))
            .SelectMany(ic => Enumerable.Repeat(pack.Spell(ic.SpellId), ic.Copies)).ToArray();

    private static Combatant MakeWizard(ContentPack pack, string school, DuelFormat format, int level, int side, int enemies, Deck? chosen, Random pick, string given, List<string> warnings, WizardStats stats, WizardLevels.LevelStats? exact = null, IReadOnlyList<Gear>? gear = null, IReadOnlyCollection<string>? itemsOff = null, bool noMana = false)
    {
        gear ??= Array.Empty<Gear>();
        var items = ItemCardsOf(pack, gear, itemsOff);
        // The school the player chose to start collecting pips for (user, 0.8.4.1, item 15), if valid; else null so PipSchoolFor works it out.
        string? firstPip = IsMainSchool(chosen?.FirstPipSchool) ? chosen!.FirstPipSchool : null;
        if (UseRealCharacters && RealLevel50(pack, school) is { Build.Deck: { } first } character)
        {
            // The school's own wizard, with the health and power pips of this level. Its cards: the person's, or a ready-made deck.
            var ready = chosen is null ? DeckRules.RandomPool(pack, school, format, level, side, enemies, Array.Empty<Deck>()) : Array.Empty<Deck>();
            var deck = DeckRules.FillUp(pack, chosen ?? (ready.Count > 0 ? ready[pick.Next(ready.Count)] : first), format, level);
            var realPiles = new CardPiles(Expand(pack, deck.Cards), Expand(pack, deck.SideCards), level, pack.FusionsOf(school), itemCards: items);
            var real = stats.On(character.Build with
            {
                Deck = deck, Level = level, BaseMaxHealth = exact?.Health ?? WizardLevels.Health(school, level), BasePowerPipChance = exact?.PowerPipChance ?? WizardLevels.PowerPipChance(level),
                Archmastery = exact?.Archmastery ?? WizardLevels.Archmastery(level), DeckFullness = Fullness(realPiles.MainCount - items.Count), FirstPipSchool = firstPip ?? PipSchoolFor(school, Expand(pack, deck.Cards)),
                BaseShadowRating = WizardLevels.ShadowRating(level), BaseMana = noMana ? null : WizardLevels.Mana(level),
            });
            // Worn gear joins the character's own (C7); none leaves the build as it was.
            if (gear.Count > 0) real = real with { Gear = real.Gear.Concat(gear).ToArray() };
            return real.Build(realPiles);
        }

        // Fallback: a synthesised wizard with an in-memory deck (a school with no real char, or no deck).
        var (main, siders, warn) = BuildDeck(pack, school, format, level);
        if (warn is not null) warnings.Add(warn);

        var piles = new CardPiles(main, siders, level, pack.FusionsOf(school), itemCards: items);
        string name = $"{given} {Surnames.GetValueOrDefault(school, "Vale")}";
        if (!stats.IsDefault || gear.Count > 0)
            return stats.On(new CharacterBuild(name, school)
            {
                Level = level, BaseMaxHealth = exact?.Health ?? WizardLevels.Health(school, level), BasePowerPipChance = exact?.PowerPipChance ?? WizardLevels.PowerPipChance(level),
                Archmastery = exact?.Archmastery ?? WizardLevels.Archmastery(level), DeckFullness = Fullness(piles.MainCount - items.Count), FirstPipSchool = firstPip ?? PipSchoolFor(school, main),
                BaseShadowRating = WizardLevels.ShadowRating(level), BaseMana = noMana ? null : WizardLevels.Mana(level), Gear = gear,
            }).Build(piles);
        var bare = new Combatant(
            name,
            school,
            exact?.Health ?? WizardLevels.Health(school, level),
            startingPips: 0,
            powerPipChance: exact?.PowerPipChance ?? WizardLevels.PowerPipChance(level),
            cards: piles)
        {
            Level = level, Archmastery = exact?.Archmastery ?? WizardLevels.Archmastery(level), DeckFullness = Fullness(piles.MainCount), FirstPipSchool = firstPip ?? PipSchoolFor(school, main),
            ShadowRating = WizardLevels.ShadowRating(level),
        };
        if (!noMana) bare.GiveMana(WizardLevels.Mana(level));
        return bare;
    }

    private static double Fullness(int cards) => Math.Min(1.0, cards / (double)DeckRules.MaxCards);

    /// <summary>The school pips a wizard starts out collecting: the ones its cards ask for most, its own when that is as good.</summary>
    internal static string PipSchoolFor(string school, IEnumerable<Spell> cards)
    {
        var asked = cards.SelectMany(c => c.SchoolPips).ToList();
        return Spell.SevenSchools.OrderByDescending(s => asked.Count(a => a == s)).ThenByDescending(s => s == school).First();
    }

    /// <summary>The pack's spells of a school that are legal in this format for a wizard of this level, in pack order.</summary>
    private static List<Spell> LegalSchoolSpells(ContentPack pack, string school, DuelFormat format, int level) =>
        pack.Spells.Where(s => s.SchoolId == school && s.GoesInDecks && !s.ItemOnly && DeckRules.IsAllowed(s, format, level)).ToList();

    /// <summary>
    /// Assembles a starter-limit deck for a school: up to 3 copies of each attack and up to 2 of each
    /// other spell, ~14 main cards, plus up to 5 single-copy treasure cards in the side deck. Pre-filtered
    /// to the format so the engine's own not-allowed sweep removes nothing. Returns a warning if the school
    /// cannot reach 8 cards including 3 attacks from the legal spells available.
    /// </summary>
    private static (List<Spell> Main, List<Spell> Side, string? Warning) BuildDeck(ContentPack pack, string school, DuelFormat format, int level)
    {
        var legal = LegalSchoolSpells(pack, school, format, level);
        var attacks = legal.Where(s => s.IsDamaging).ToList();
        var others = legal.Where(s => !s.IsDamaging).ToList();

        var main = new List<Spell>();
        int attackCards = 0;
        foreach (var s in attacks)
        {
            int copies = Copies(s, 3);
            for (int i = 0; i < copies && main.Count < 14; i++) { main.Add(s); attackCards++; }
        }
        foreach (var s in others)
        {
            int copies = Copies(s, 2);
            for (int i = 0; i < copies && main.Count < 14; i++) main.Add(s);
        }

        // Side deck: up to 5 single-copy treasure cards, attacks first for a playable mix.
        var side = new List<Spell>();
        foreach (var s in attacks.Concat(others))
        {
            if (side.Count >= 5) break;
            side.Add(s);
        }

        string? warning = null;
        if (main.Count < 8 || attackCards < 3)
            warning = $"{school}: placeholder deck has {main.Count} main cards and {attackCards} attack(s) " +
                      $"in {format} (need >=8 cards incl. 3 attacks).";
        return (main, side, warning);
    }

    private static int Copies(Spell s, int desired) => Math.Min(desired, s.MaxCopies ?? desired);
}
