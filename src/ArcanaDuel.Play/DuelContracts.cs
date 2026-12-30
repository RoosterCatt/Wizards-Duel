using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>How a computer wizard plays. Easy = the simple (greedy) controller; Medium = the duelist; Hard = the duelist for now (a stronger
/// controller comes later). <c>default(Difficulty)</c> is <see cref="Easy"/> (0) but every default in the game is <see cref="Medium"/>: give every
/// field an explicit <c>= Difficulty.Medium</c> and read a missing or unknown value as Medium, never as Easy.</summary>
public enum Difficulty { Easy, Medium, Hard }

/// <summary>A place in the circle. Team 0 is the player's side. Position 0 to 3.</summary>
public readonly record struct Seat(int Team, int Position);

/// <summary>What the start screen asks; saved as the last choices.</summary>
public sealed record DuelChoices
{
    /// <summary>null = random, one of the seven main schools.</summary>
    public string? PlayerSchool { get; init; }
    public string? OpponentSchool { get; init; }
    public DuelFormat Format { get; init; }
    /// <summary>1 to 4, or 8 (<see cref="MaxSide"/>).</summary>
    public int SideSize { get; init; } = 1;
    /// <summary>The level of every wizard in the duel, one of <see cref="WizardLevels"/>.</summary>
    public int Level { get; init; } = WizardLevels.Default;
    /// <summary>The rules page of whoever starts the duel: the time to choose goes into <see cref="DuelPlan.TurnSeconds"/>.</summary>
    public GameRules Rules { get; init; } = new();
    /// <summary>null = new one each duel; kept in the log so a duel can be repeated.</summary>
    public int? Seed { get; init; }
    /// <summary>How the other side plays: Easy = the simple (greedy) controller, Medium and Hard = the duelist (for now). Your own side always uses the duelist.</summary>
    public Difficulty Difficulty { get; init; } = Difficulty.Medium;
    /// <summary>The player's username, shown on the player's own wizard. null = the wizard's own name. Not remembered with the choices.</summary>
    public string? PlayerName { get; init; }
    /// <summary>The player's deck for each school. null, or no deck for the school = a ready-made one. A random school comes with a random
    /// deck instead. Not remembered with the choices.</summary>
    public IReadOnlyDictionary<string, Deck>? Decks { get; init; }
    /// <summary>The player's own decks. Wizards with a random deck draw from these and the ready-made ones. Not remembered with the choices.</summary>
    public IReadOnlyList<Deck>? HomeMade { get; init; }
    /// <summary>What the player set for single computer wizards before the duel (user, 2026-12-05, item 7). A place without one, or a field
    /// left null, is as before: random school, random deck, the Opponent choice. Not remembered with the choices.</summary>
    public IReadOnlyList<ComputerPick>? Computers { get; init; }

    /// <summary>[Task 2.3] What Hard has learned of the player from earlier fights (<see cref="HabitStore.PriorForPlan"/>), put on the player's seat when
    /// the plan has a Hard computer wizard, so it travels in the plan like any other choice. null = Hard knows nothing yet. Not remembered with the choices.</summary>
    public HabitPrior? PlayerHabit { get; init; }

    /// <summary>The most wizards a side: 8 against 8 (user, 2026-12-05).</summary>
    public const int MaxSide = 8;
    /// <summary>The name of the badge the player wears, and their plate trims by school (<see cref="Badges"/>). Not remembered with the choices.</summary>
    public string? PlayerBadge { get; init; }
    public IReadOnlyDictionary<string, string>? PlayerLooks { get; init; }

    /// <summary>[task 6.4] The gear of the player, worn as <see cref="GameRules.Gear"/> and <see cref="GameRules.ComputerGear"/> of <see cref="Rules"/> say. null = nobody wears any. Not remembered with the choices.</summary>
    public DuelGear? Gear { get; init; }
}

/// <summary>One computer wizard as the player set it. <paramref name="Seat"/>: side 0 is the player's own (place 0 is the player).</summary>
/// <param name="School">null = random.</param>
/// <param name="Deck">null = a random deck of the school; a deck of another school is not used.</param>
/// <param name="Difficulty">null = as the Opponent choice says (the player's own side always plays well).</param>
public sealed record ComputerPick(Seat Seat, string? School = null, Deck? Deck = null, Difficulty? Difficulty = null);

/// <summary>One place in the circle of a duel that several people can share.</summary>
/// <param name="School">One of the seven main schools, or null for a random one (drawn from the duel's seed).</param>
/// <param name="Person">The username of the person who plays it, or null for the computer.</param>
/// <param name="Difficulty">How a computer wizard plays (Easy = simply).</param>
public sealed record SeatPlan(string? School, string? Person = null, Difficulty Difficulty = Difficulty.Medium)
{
    /// <summary>The cards of this wizard. null = one of the school's ready-made decks, drawn from the duel's seed.</summary>
    public Deck? Deck { get; init; }
    /// <summary>The name of a computer wizard. null = the name of the school's wizard.</summary>
    public string? Called { get; init; }
    /// <summary>The name of the badge the person wears under their name (user, 2026-12-05, item 15), or null.</summary>
    public string? Badge { get; init; }
    /// <summary>The plate trim of the person (<see cref="Badges.Looks"/>), or null.</summary>
    public string? Look { get; init; }

    /// <summary>A character of the card file that the computer plays as it is (a boss, boss-4v8.md): its own name, level, numbers and deck.
    /// <see cref="School"/>, <see cref="Deck"/> and the plan's level and wizard stats do not count for it. null = an ordinary wizard.</summary>
    public string? Character { get; init; }

    /// <summary>The exact level (1 to 180) this wizard is built at, with the health, power pip chance and archmastery of <see cref="WizardLevels.Exact"/>
    /// (Roguelike). null = the plan's own <see cref="DuelPlan.Level"/> as before. Not for a <see cref="Character"/> seat.</summary>
    public int? Level { get; init; }

    /// <summary>The health this wizard starts the duel with, from 1 to its maximum (a wound carried between steps of a run). null = full health as before.</summary>
    public int? StartHealth { get; init; }

    /// <summary>The ids of the gear this wizard wears (Roguelike, C7): <see cref="DuelSetup.Build"/> resolves them against the pack, so the wizard has their stats and
    /// their item cards (extra cards of the main deck, beside the deck's own). A <see cref="Character"/> seat keeps its own gear and ignores this. null = none.</summary>
    public IReadOnlyList<string>? GearIds { get; init; }

    /// <summary>[U11, ours] The item cards of the worn gear this wizard has switched off, by <see cref="Roguelike.RunGear.ItemKey"/> (the piece and the card): the gear is worn whole (its stats
    /// count) but those cards are not dealt into the main deck. null or empty = every item card of the gear is dealt, as before.</summary>
    public IReadOnlyList<string>? ItemCardsOff { get; init; }

    /// <summary>[P1 note 3, user 2026-12-09] For a PvE <see cref="Character"/> enemy seat of a run: the level its authored deck is capped to (the node/event level), so the enemy
    /// fields only cards at or below the fight's level, like the player's deck (<see cref="DeckRules.CapCharacterDeck"/>; its own boss spells excepted). null = uncapped, as before
    /// (also row-1 nodes, which are exempt). Ignored for a non-character seat (a plain wizard's cap is <see cref="DuelSetup.DealRandomDecks"/>'s <c>enemyCardLevelCap</c>).</summary>
    public int? CardLevelCap { get; init; }

    /// <summary>[E1/U30, user] Extra pips this seat starts the duel with, beyond the normal start (roll-order step S2b): an ambush gives the player one per enemy beyond the first.
    /// Each rolls for power like a gained pip. 0 (the default, every other seat) adds nothing and rolls nothing, so a non-ambush duel is unchanged.</summary>
    public int ExtraStartingPips { get; init; }

    /// <summary>[E9, roguelike boon] Extra hidden gear beyond <see cref="GearIds"/>: a stat boon's piece (<see cref="Roguelike.Boons.StatGear"/>), resolved in memory (not from the pack)
    /// and carrying no item cards. <see cref="DuelSetup.Build"/> appends it to the worn gear and feeds the whole into the SAME <see cref="Core.StatAggregator"/>, so a boon moves stats with no
    /// new combat rule. A <see cref="Character"/> seat keeps its own gear and ignores this. null (every non-boon seat) = none, so the seat is built exactly as before.</summary>
    public IReadOnlyList<Gear>? ExtraGear { get; init; }

    /// <summary>[Task 2.3, Hard's memory] What Hard has learned of the PERSON at this seat from their earlier fights against it (a small record of counts and
    /// averages, <see cref="HabitStore"/>). The HOST fills it when it makes the plan, so it travels in the plan and every computer starts Hard from the same
    /// numbers; nobody reads a file mid-fight. null (a computer seat, a new player, no Hard seat, every older plan or replay) = Hard starts from nothing, as before.
    /// A new field goes at the end: the plan travels.</summary>
    public HabitPrior? Prior { get; init; }

    /// <summary>[N-duel item 13, user ruling 2026-12-18, N-q5] A roguelike PvE ENEMY seat (side B of a run's PvE fight, solo and co-op; a PvP opponent stays unflagged, only the user may make the computer stronger in PvP): when its main deck runs dry it shuffles its discard pile back into the
    /// main deck, as a Reshuffle card does, and is never knocked out for running out of cards (<see cref="Core.CardPiles.ReshuffleWhenEmpty"/>). It travels in the plan, so every computer builds the same
    /// piles from the same seed. false (the default: the player, teammates, every non-roguelike seat, every older plan or replay) = out of cards is a loss, as before. A new field goes at the end: the plan travels.</summary>
    public bool ReshuffleWhenEmpty { get; init; }

    /// <summary>[user 2026-12-18] The share of its usual maximum health this wizard has in the duel, in percent (1 to 100): an enemy of a lone player's ambush (<see cref="Roguelike.RunDuels.Eased"/>).
    /// 100 (the default, every other seat, every older plan or replay) = its full health, as before. A new field goes at the end: the plan travels.</summary>
    public int HealthPercent { get; init; } = 100;

    /// <summary>[user 2026-12-18] Gains a pip only every other round, from round 1 on (<see cref="Core.Combatant.SlowPips"/>): an enemy of a lone player's ambush. false = every round, as before.</summary>
    public bool SlowPips { get; init; }

    /// <summary>[career mode] The level a <see cref="Character"/> is played at when it is not its own (<see cref="Careers.CareerFoes"/>: the numbers and the deck its kind has there). null (every older plan or replay) =
    /// as the card file has it. A new field goes at the end: the plan travels.</summary>
    public int? FoeLevel { get; init; }

    /// <summary>[user 2026-12-19] The mana this wizard starts the duel with, from 0 to its most (what earlier fights of a run left). null = all of it, as before (every other seat, every older plan or replay).
    /// A new field goes at the end: the plan travels.</summary>
    public int? StartMana { get; init; }

    /// <summary>[career mode, user 2026-12-27] An enemy that does not sit still: it lets go of cards it has no use for, so new ones come, and does not save pips for long (<see cref="Core.DuelistAiController"/>).
    /// false (every other seat, every older plan or replay) = as before. A new field goes at the end: the plan travels.</summary>
    public bool NeverStuck { get; init; }

    /// <summary>[Monster Lanes, user 2026-12-29] A minion of the card file (its id) that stands here as a fighter of its own and guards the wizards of its side: they can not be reached while one of them is up.
    /// It goes through its list of spells and then begins it again. null (every other seat, every older plan or replay) = no guard. A new field goes at the end: the plan travels.</summary>
    public string? Guard { get; init; }
}

/// <summary>Somebody who comes into a running PvE duel (career mode, user 2026-12-23): from which round on, on which place of side A, and the enemy that comes with them, if any. It is the same on every
/// computer: it travels before the host locks the round before.</summary>
public sealed record DuelJoin(int Round, Seat Place, SeatPlan Wizard, SeatPlan? Enemy, int TurnSeconds);

/// <summary>Everything that decides how a duel goes, apart from the choices made in it. Two computers that build the same plan and
/// feed it the same choices see the same duel.</summary>
public sealed record DuelPlan(DuelFormat Format, int Seed, IReadOnlyList<SeatPlan> SideA, IReadOnlyList<SeatPlan> SideB)
{
    /// <summary>The level of every wizard.</summary>
    public int Level { get; init; } = WizardLevels.Default;

    /// <summary>Seconds a person has to choose, then they pass. 0 = no limit (user, 2026-12-05, item 13).</summary>
    public int TurnSeconds { get; init; }

    /// <summary>The sandbox's base stats of every wizard, null = as the level has them (0.8.3).</summary>
    public WizardStats? Stats { get; init; }

    /// <summary>Fast PvP: 20% more pierce, damage 10% more each round up to 200% (Core <c>DuelState.FastPvP</c>). Only in PvP duels.</summary>
    public bool FastPvP { get; init; }

    /// <summary>Pet places: every wizard has one place for a minion just behind it (Core <c>DuelState.PetPlaces</c>, 0.8.4.1 item 8a).</summary>
    public bool PetPlaces { get; init; }

    /// <summary>4 against 8 (boss-4v8.md): the side (0 or 1) that is two teams of four taking turns, or null (Core <c>DuelState.SplitTeam</c>).
    /// That side has exactly eight places.</summary>
    public int? SplitTeam { get; init; }

    /// <summary>The side that casts first, or null for the engine to roll it from the seed.</summary>
    public int? StartingTeam { get; init; }

    /// <summary>"Boss cheats" (task 5.5): false = every character seat comes into the duel without its cheats (<see cref="DuelSetup.Build"/>). Set by the plans of boss fights from the
    /// host's <see cref="GameRules.BossCheats"/> or the run's <see cref="Roguelike.Run.CheatsOff"/>. true (the default, every other plan, every older plan or replay) = as before.
    /// A new field goes at the end: the plan travels.</summary>
    public bool BossCheats { get; init; } = true;

    /// <summary>[user 2026-12-22] A fight of a run without mana (<see cref="Roguelike.Run.ManaOff"/>): nobody has any and no spell costs any. false (the default, every other plan, every older one) = as before.
    /// A new field goes at the end: the plan travels.</summary>
    public bool NoMana { get; init; }

    /// <summary>[Monster Lanes, user 2026-12-29] The round from which damage grows (Core <c>DuelState.GrowsFrom</c>), and that whoever is beaten stays beaten (<c>DuelState.DownIsOut</c>).
    /// null and false (the default, every other plan, every older one) = as before. New fields go at the end: the plan travels.</summary>
    public int? GrowsFrom { get; init; }
    public bool DownIsOut { get; init; }

    /// <summary>False for a split or a first side that can not be: a check for plans that come from elsewhere (a replay, the host).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasSaneTurns =>
        StartingTeam is null or 0 or 1
        && (SplitTeam is null || (SplitTeam is 0 or 1 && (SplitTeam == 0 ? SideA : SideB).Count == 2 * DuelState.SplitSize));

    /// <summary>False when a wizard would start with less than no mana: the same check for plans that come from elsewhere.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasSaneStart => SideA.Concat(SideB).All(s => s.StartMana is null or >= 0);

    /// <summary>The plan with somebody who came into the running duel.</summary>
    public DuelPlan With(DuelJoin join) => this with { SideA = SideA.Append(join.Wizard).ToArray(), SideB = join.Enemy is { } enemy ? SideB.Append(enemy).ToArray() : SideB, TurnSeconds = join.TurnSeconds };

    public SeatPlan At(Seat place) => (place.Team == 0 ? SideA : SideB)[place.Position];

    /// <summary>Every place that a person plays, side A first.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<Seat> People =>
        SideA.Select((s, i) => (s, new Seat(0, i))).Concat(SideB.Select((s, i) => (s, new Seat(1, i))))
            .Where(p => p.s.Person is not null).Select(p => p.Item2);
}

/// <summary>How a duel came to its end.</summary>
public enum DuelEnding
{
    /// <summary>Fought to the end (or to the round limit).</summary>
    Fought,
    YouFled,
    /// <summary>Everybody on the other side went away, so your side wins.</summary>
    OtherSideLeft,
    /// <summary>The line to somebody who was still needed is gone. No result.</summary>
    ConnectionLost,
    /// <summary>The computers no longer agreed about the duel. No result.</summary>
    OutOfStep,
}

// ---- snapshots: immutable, no live engine objects ----

/// <summary>One wizard as a screen sees it. A copy: it does not change when the duel goes on.</summary>
public sealed record WizardView(
    Seat Seat, string Name, string SchoolId, int Level, int Health, int MaxHealth,
    int PlainPips, int PowerPips, IReadOnlyList<CombatantEffect> Effects, bool IsDefeated, bool IsPlayer)
{
    /// <summary>The school of every school pip it holds, oldest first.</summary>
    public IReadOnlyList<string> SchoolPips { get; init; } = Array.Empty<string>();

    /// <summary>The power it has stored toward better pips, and the school they will get. Only for the player's own wizard.</summary>
    public double StoredPower { get; init; }
    public string? PipSchool { get; init; }

    /// <summary>Spells it has paid for that come on its next turn.</summary>
    public IReadOnlyList<Spell> Waiting { get; init; } = Array.Empty<Spell>();

    /// <summary>The schools it takes more damage of and how much more: 0.45 = 45% more (a resist below 0).</summary>
    public IReadOnlyList<(string School, double More)> Weaknesses { get; init; } = Array.Empty<(string, double)>();

    /// <summary>The badge a person wears under their name, and their plate trim (user, 2026-12-05, item 15).</summary>
    public string? Badge { get; init; }
    public string? Look { get; init; }

    /// <summary>They do not count as one of the seven.</summary>
    public int ShadowPips { get; init; }

    /// <summary>The other way round: what it is for now instead of a wizard, or null.</summary>
    public ShapeView? Shape { get; init; }

    /// <summary>The school it came with: <see cref="SchoolId"/> is the one of its shape while it has one.</summary>
    public string OwnSchoolId { get; init; } = SchoolId;

    public int AllPips => PlainPips + PowerPips + SchoolPips.Count;

    /// <summary>What it has as a minion; null for a wizard.</summary>
    public MinionView? Minion { get; init; }

    /// <summary>A wizard: whether a minion it brought now would find a place (a free one, its pet place, or the place of its own oldest
    /// minion, who leaves). False for a minion.</summary>
    public bool HasMinionPlace { get; init; }

    /// <summary>A wizard: whether a minion it brought now would send one of its own away.</summary>
    public bool MinionWouldReplace { get; init; }

    /// <summary>A minion on the pet place just behind its wizard (the Sandbox rule <c>PetPlaces</c>, item 8a): its seat is below 0.</summary>
    public bool IsPet => Seat.Position < 0;

    /// <summary>The boss it is (boss-4v8.md): its character in the card file without the kind, as <c>boss.death</c>; null for anybody else.
    /// Standard and challenge look the same.</summary>
    public string? Boss { get; init; }

    /// <summary>On a side of eight in two teams of four (boss-4v8.md): 0 for the first team, 1 for the second; null anywhere else.</summary>
    public int? Group { get; init; }

    /// <summary>Its team of four does not cast this round (the other team's round).</summary>
    public bool IsResting { get; init; }

    /// <summary>The side it fights for. A borrowed minion stands on the other one.</summary>
    public int Side => Minion is { BorrowedTurns: > 0 } ? 1 - Seat.Team : Seat.Team;

    /// <summary>The mana it has left and the most it can have. null and 0 = it needs none (an enemy of the card file, a boss, a minion).</summary>
    public int? Mana { get; init; }
    public int MaxMana { get; init; }

    /// <summary>A run's enemy that wears the drawing of another (a variant, <c>roguelike.looks</c>): that character's id. Null for anybody else.</summary>
    public string? Looks { get; init; }

    /// <summary>The looks of the gear this wizard wears (<see cref="SeatPlan.GearIds"/>, each <see cref="Gear.Look"/>), for its figure. Empty for a minion, a character of the card file and who wears none.</summary>
    public IReadOnlyList<string> Wearing { get; init; } = Array.Empty<string>();

    /// <summary>What a run keeps after a fight (<see cref="Roguelike.Run.Mana"/>): the mana left, or null when none is missing (and for whoever needs none).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? ManaLeft => Mana < MaxMana ? Mana : null;

    /// <summary>The health it has as itself while it is a shape (<see cref="Core.Combatant.OwnHealth"/>), null for anybody else.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? OwnHealth { get; init; }

    /// <summary>What a run keeps after a fight (<see cref="Roguelike.Run.Health"/>): never the health of a shape.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int HealthLeft => OwnHealth ?? Health;

    /// <summary>A minion that comes this round does nothing yet, and nothing can be done to it.</summary>
    internal bool IsInPlay => Minion is not { Arriving: true };

    internal PipPool Pips => new(PlainPips, PowerPips, SchoolId, SchoolPips, ShadowPips);
    internal Standing Standing => new(Effects, Health, MaxHealth) { MinionRanks = Minion?.RanksLeft ?? 0 };
}

/// <summary>What a polymorph made of a wizard, and for how many rounds more.</summary>
public sealed record ShapeView(ShapeKind Kind, int RoundsLeft);

/// <summary>What a <see cref="WizardView"/> has when it is a minion.</summary>
/// <param name="RanksLeft">The shares of its health that are left. It came with one for each rank.</param>
/// <param name="CastsLeft">The spells it still casts before it leaves.</param>
/// <param name="FullHealth">The health it came with.</param>
/// <param name="BorrowedTurns">For how many of its turns it still helps the other side.</param>
/// <param name="Number">Which of its wizard's minions it is, 0 for the oldest (a Myth wizard has up to three, item 8).</param>
public sealed record MinionView(MinionKind Kind, Seat Owner, int RanksLeft, int CastsLeft, int FullHealth, bool Arriving, int BorrowedTurns, int Number = 0)
{
    public int Rank => Kind.Rank;
}

/// <summary>One card in the player's hand. <see cref="CanPay"/> is whether the player can afford it right now.</summary>
public sealed record CardView(int Id, Spell Spell, bool IsTreasure, bool CanPay)
{
    /// <summary>The name of the enchant that is on it, or null. <see cref="Spell"/> is the card with it.</summary>
    public string? EnchantName { get; init; }

    /// <summary>PvP allows it only to be fused: it cannot be cast or enchanted.</summary>
    public bool OnlyForFusing { get; init; }

    /// <summary>An item card (C7): worn gear brought it into the deck. It is cast as any card but can not be enchanted.</summary>
    public bool IsItem { get; init; }

    /// <summary>The pierce Fast PvP gives this card when it is cast (0.2), shown apart from the card; 0 when none.</summary>
    public double FastPierce { get; init; }

    /// <summary>The pips for it are there and the mana is not (<see cref="CanPay"/> is false then too). False when pips are missing as well.</summary>
    public bool TooLittleMana { get; init; }
}

/// <summary>The whole duel as a screen sees it after the last step it finished.</summary>
/// <summary>A spell a wizard of the own side chose: who, what and at whom.</summary>
public sealed record PlanView(Seat Seat, Spell Spell, IReadOnlyList<Seat> Targets);

public sealed record DuelView(
    int Round, int StartingTeam, DuelFormat Format, IReadOnlyList<Seat> TurnOrder, Seat? Acting,
    IReadOnlyList<WizardView> Wizards, IReadOnlyList<CardView> Hand, int MainCount, int SideCount)
{
    /// <summary>The global spell in force: what it changes counts for everyone. Null when there is none.</summary>
    public Spell? Global { get; init; }

    /// <summary>Fast PvP's damage boost this round (0.1 = 10%), 0 when the duel is not Fast PvP.</summary>
    public double FastBoost { get; init; }

    /// <summary>True in a Fast PvP duel.</summary>
    public bool FastPvP { get; init; }

    /// <summary>What the cards of the player's hand can become together with another one.</summary>
    public IReadOnlyList<FusionView> Fusions { get; init; } = Array.Empty<FusionView>();

    /// <summary>What wizards of the player's own side chose and have not cast yet (user, 2026-12-05, item 14b). The other side's are never here.</summary>
    public IReadOnlyList<PlanView> Plans { get; init; } = Array.Empty<PlanView>();

    /// <summary>The wizard in a seat. Throws if the seat is empty.</summary>
    public WizardView this[Seat seat] => Wizards.First(w => w.Seat == seat);

    /// <summary>The wizards without the minions.</summary>
    public IEnumerable<WizardView> People => Wizards.Where(w => w.Minion is null);

    /// <summary>The minion a wizard can use a card on now, or null: the newest one, as in Core (<see cref="DuelState.MinionOf"/>).</summary>
    public WizardView? MinionOf(Seat wizard) => MinionsOf(wizard).LastOrDefault();

    /// <summary>Every minion a wizard can use a card on now, the oldest first.</summary>
    public IReadOnlyList<WizardView> MinionsOf(Seat wizard) =>
        Wizards.Where(w => w is { IsDefeated: false, IsInPlay: true, Minion: { BorrowedTurns: 0 } m } && m.Owner == wizard).OrderBy(w => w.Minion!.Number).ToArray();

    /// <summary>Whether this wizard could bring a minion now (Core says so in <see cref="WizardView.HasMinionPlace"/>).</summary>
    public bool HasPlaceFor(Seat wizard) => Wizards.FirstOrDefault(w => w.Seat == wizard)?.HasMinionPlace ?? false;

    /// <summary>The player's own wizard (the human-controlled seat on team 0).</summary>
    public WizardView Player => Wizards.First(w => w.IsPlayer);
}

// ---- log lines: role-tagged parts so each screen colours them its own way ----

/// <summary>What a log part means, so a screen can colour it (never colour alone).</summary>
/// <summary>What a part of a log line is. <see cref="Spell"/>: the name of a spell, with the spell in <see cref="LogPart.Card"/>.</summary>
public enum LogRole { Plain, PlayerName, EnemyName, Damage, Heal, School, Emphasis, Spell }

/// <summary>One coloured piece of a log line.</summary>
public sealed record LogPart(string Text, LogRole Role = LogRole.Plain)
{
    /// <summary>For a <see cref="LogRole.Spell"/>: the spell, so its card can be shown.</summary>
    public Spell? Card { get; init; }
}

/// <summary>One line in the log: an ordered list of coloured parts.</summary>
public sealed record LogLine(IReadOnlyList<LogPart> Parts)
{
    /// <summary>A plain one-part line.</summary>
    public static LogLine Plain(string text) => new(new[] { new LogPart(text) });

    /// <summary>The whole line as plain text (for tests and tooltips).</summary>
    public override string ToString() => string.Concat(Parts.Select(p => p.Text));
}

// ---- what happened, with seats instead of live objects ----

/// <summary>What one cast did to one target, taken from the before/after views, for floating text.</summary>
public sealed record CastHit(
    Seat Target, int Damage, int Healing, int Drained, bool Crit, bool Blocked, bool StunBlocked,
    bool Defeated, bool Revived, IReadOnlyList<CombatantEffect> Gained, IReadOnlyList<CombatantEffect> Lost)
{
    /// <summary>What each hit did, for a card that hits several times. <see cref="Damage"/> is all of them together.</summary>
    public IReadOnlyList<int> Strikes { get; init; } = Array.Empty<int>();
}

/// <summary>
/// One thing that happened, with the view before and after it. The session hands these to the screen one at a time;
/// the screen shows it and calls <see cref="DuelSession.Finished"/>. <see cref="After"/> is the state once the step is over.
/// </summary>
public abstract record DuelStep
{
    public required DuelView Before { get; init; }
    public required DuelView After { get; init; }
    /// <summary>The log lines this step adds, newest last. Filled by the session via <c>LogText</c>.</summary>
    public IReadOnlyList<LogLine> Log { get; init; } = Array.Empty<LogLine>();

    public sealed record DuelStarted : DuelStep;
    public sealed record RoundStarted(int Round) : DuelStep;
    public sealed record PipGained(Seat Seat, bool IsPower) : DuelStep;
    /// <summary>Stored power made one of its pips better: a school pip, or a power pip when <paramref name="School"/> is null.</summary>
    public sealed record PipTurned(Seat Seat, string? School) : DuelStep;
    /// <summary>The player chose the school of the pips to come.</summary>
    public sealed record PipSchoolChosen(Seat Seat, string School) : DuelStep;
    /// <summary><paramref name="CardIds"/> is set for the player's own draw, null for anyone else; <paramref name="Count"/> is always the number drawn.</summary>
    public sealed record CardsDrawn(Seat Seat, IReadOnlyList<int>? CardIds, int Count) : DuelStep;
    public sealed record CardDiscarded(Seat Seat, int? CardId) : DuelStep;
    /// <summary>An enchant was put on a card of the hand. Which ones is only known for the player's own.</summary>
    public sealed record CardEnchanted(Seat Seat, int? EnchantId, int? OnId) : DuelStep;
    /// <summary>Two cards of the hand became a third. Which ones is only known for the player's own.</summary>
    public sealed record CardsFused(Seat Seat, int? AId, int? BId, int? MadeId) : DuelStep;
    public sealed record TreasureDrawn(Seat Seat, int? CardId) : DuelStep;
    public sealed record Reshuffled(Seat Seat) : DuelStep;
    public sealed record OverTimeTicked(Seat Seat, int Amount, bool IsHeal, string SchoolId) : DuelStep
    {
        /// <summary>Who cast it.</summary>
        public Seat? Source { get; init; }
    }
    public sealed record Cast(
        Seat Caster, Spell Spell, bool IsTreasure, CastOutcome Outcome, IReadOnlyList<CastHit> Hits, int CasterHealing) : DuelStep
    {
        /// <summary>It was cast and paid for a turn ago and happens now.</summary>
        public bool Arrives { get; init; }

        /// <summary>Healing past full health, by who got it. It is in no other number of the cast (Core <c>CastResult.Overheal</c>).</summary>
        public IReadOnlyDictionary<Seat, int> Overheal { get; init; } = new Dictionary<Seat, int>();

        /// <summary>A boss cheated it: cast by itself out of its turn, for nothing (boss-4v8.md part C).</summary>
        public bool IsCheat { get; init; }

        /// <summary>One plain pip came back to the caster. It is there in <see cref="DuelStep.After"/>, and <see cref="DuelStep.PipReturned"/> tells it.</summary>
        public bool PipCameBack { get; init; }
    }
    public sealed record Passed(Seat Seat, PassReason Reason) : DuelStep;
    public sealed record StunBlocked(Seat Seat) : DuelStep;
    /// <summary>The wizard began its turn with no card left anywhere, so it is out. Comes just before its <see cref="Defeated"/>.</summary>
    public sealed record OutOfCards(Seat Seat) : DuelStep;
    public sealed record Defeated(Seat Seat) : DuelStep;
    public sealed record Revived(Seat Seat) : DuelStep;
    public sealed record AuraEnded(Seat Seat) : DuelStep
    {
        /// <summary>It was a shadow form.</summary>
        public bool IsForm { get; init; }
    }
    public sealed record ShadowPipGained(Seat Seat) : DuelStep;
    /// <summary>A spell was paid with more than it costs, and one plain pip came back.</summary>
    public sealed record PipReturned(Seat Seat) : DuelStep;
    /// <summary>A pact asked for its due, or came to its end. <paramref name="Damage"/> is what that cost the one who made it.</summary>
    public sealed record PactTurned(Seat Maker, Seat Holder, Thing What, PactTurn Turn, int Level, int Damage) : DuelStep;
    /// <summary>The wizard is itself again.</summary>
    public sealed record ShapeEnded(Seat Seat, ShapeKind Was) : DuelStep;
    /// <summary>[user 2026-12-23] Somebody came into the running duel, a friend or the enemy that comes with them. They are in <see cref="DuelStep.After"/>; the friend sees themselves from the start.</summary>
    public sealed record Arrived(Seat Seat) : DuelStep;
    /// <summary>A minion stands in this seat from now on.</summary>
    public sealed record MinionCame(Seat Seat, Seat Owner) : DuelStep;
    /// <summary>The seat is empty again: the minion is only in <see cref="DuelStep.Before"/>.</summary>
    public sealed record MinionLeft(Seat Seat, MinionExit Reason) : DuelStep;
    /// <summary>The person who played this wizard went away; the computer plays it from now on.</summary>
    public sealed record PersonLeft(Seat Seat) : DuelStep;
    /// <summary>[2026-12-22] They are back and play this wizard themselves again.</summary>
    public sealed record PersonBack(Seat Seat) : DuelStep;
    /// <summary>The player has to choose now.</summary>
    public sealed record ChoosePrompt : DuelStep;
    /// <summary>A wizard of the player's own side chose a spell; it is in <see cref="DuelView.Plans"/> of the after view until it is cast.</summary>
    public sealed record Planned(Seat Seat) : DuelStep;
    /// <summary>A boss said something when it cheated.</summary>
    public sealed record BossSays(Seat Seat, string Words) : DuelStep;
    /// <summary>A boss cheated: the spell <paramref name="Caster"/> is casting lands as <paramref name="Now"/> instead of <paramref name="Was"/>,
    /// on the boss itself when <paramref name="ToBoss"/>. Comes before the cast.</summary>
    public sealed record SpellChanged(Seat Boss, Seat Caster, Spell Was, Spell Now, bool ToBoss) : DuelStep;
    /// <summary><paramref name="Winner"/> is the winning team (0 or 1) or null for a draw.</summary>
    public sealed record DuelOver(int? Winner, int Rounds, bool Fled) : DuelStep
    {
        public DuelEnding Ending { get; init; } = Fled ? DuelEnding.YouFled : DuelEnding.Fought;
        /// <summary>False when the duel broke off without a result.</summary>
        public bool Counts => Ending is not (DuelEnding.ConnectionLost or DuelEnding.OutOfStep);
        /// <summary>[task 7.9] The people who fled while others of their side fought on, each as they were when the computer took their wizard over: the same at every computer that saw the duel to its end.</summary>
        public IReadOnlyList<WizardView> Fleers { get; init; } = Array.Empty<WizardView>();
    }
}

/// <summary>The answer to a command. A refused one changed nothing and says why in plain words.</summary>
public sealed record CommandResult(bool Accepted, string? Reason)
{
    public static readonly CommandResult Ok = new(true, null);
    public static CommandResult No(string reason) => new(false, reason);
}
