using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// The whole state of one roguelike run (the shape only; later steps add what happens to it). <see cref="Deck"/> is null until a deck is chosen; the gear lists are empty until gear exists.
/// <see cref="At"/> is the node the player is on (null at the floor's start), <see cref="Done"/> the finished node ids.
/// </summary>
public sealed record Run(
    int Seed,
    string School,
    int Arc,
    int Level,
    long Xp,
    int Health,
    int Gold,
    IReadOnlyDictionary<string, int> Collection,
    Deck? Deck,
    IReadOnlyList<string> GearWorn,
    IReadOnlyList<string> GearBag,
    RunMap Map,
    int? At,
    IReadOnlyList<int> Done,
    int Version)
{
    /// <summary>The save format of this build; a run with another version can not be loaded.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The health the worn gear adds to the level's maximum (C7). Kept by <see cref="RunGear"/> whenever the worn gear changes, so every ceiling of the run's health
    /// (a heal, the end of a duel, a level-up) is <c>WizardLevels.Exact(...).Health + GearHealth</c> and the health the gear gives is not lost between duels. 0 = no gear,
    /// and a save from before gear has none: the run is as it was.</summary>
    public int GearHealth { get; init; }

    /// <summary>[U11, ours] The item cards of the worn gear the player has taken out of the deck in the deck editor, by key (<see cref="RunGear.ItemKey"/>: the piece and the card): the piece STAYS
    /// worn, its stats still apply, only that card is not dealt into the duel (<see cref="RunGear.ItemCards"/>, <see cref="SeatPlan.ItemCardsOff"/>). Empty = every item card of the gear is in the
    /// deck, as before, and a save from before this field has none. A key whose piece is no longer worn is dropped when the gear changes (<see cref="RunGear.Equip"/>, <see cref="RunGear.Unequip"/>),
    /// so a piece put on again brings all its cards. Not part of the save <see cref="CurrentVersion"/>: an old save loads with the empty list.</summary>
    public IReadOnlyList<string> ItemCardsOff { get; init; } = Array.Empty<string>();

    /// <summary>[U37, ours] The ids of the cards the run has GAINED since the deck editor was last opened and left (<see cref="Runs.GainCards"/> adds each one, once; leaving the editor empties the list:
    /// <see cref="Runs.ClearNewCards"/>). The deck editor puts a small star on the tile of a card whose FAMILY has an id in it (any version of the card: the tile stands for all its versions). A new run has
    /// none, and a save from before this field loads with the empty list. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public IReadOnlyList<string> NewCardIds { get; init; } = Array.Empty<string>();

    /// <summary>[N-duel item 1] For each node id, how many times a fight of that node has been STARTED (the one on now counts; <see cref="Runs.CountFightTry"/> adds one as a fight starts and the run is saved
    /// at once, so a quit mid-fight keeps it). A node that is finished is never entered again, so this only matters for a node whose fight was left unfinished (the window closed, a crash, a quit before the
    /// step was saved, a co-op run resumed): entering it again is a new TRY, and <see cref="RunDuels.WithTry"/> gives that try its own in-duel dice (the seed purpose <c>duel#n</c>). Count 0 or 1 = the first
    /// try, which rolls exactly as before. Empty = no node tried, and a save from before this field loads with it empty. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public IReadOnlyDictionary<int, int> FightTries { get; init; } = new Dictionary<int, int>();

    /// <summary>[user 2026-12-18] A COMPETITIVE run whose map has PvP rooms: every room of rows 4, 8 and 12 (<see cref="RunContest.PvPRows"/>) is the PvP round against another player, and no other room and no
    /// question mark is a PvP fight against the computer (<see cref="RunContest.WithPvPRooms"/>). false = every solo and co-op run. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public bool PvPRooms { get; init; }

    /// <summary>[items 10 and 11; online since user 2026-12-21] The score of this floor so far (<see cref="RunBank.Scored"/>); it pays points when the floor is cleared or the run ends. The scoreboard of a
    /// competitive run is the contest's, not this one: it goes on over the floors and counts the PvP wins too.
    /// Not part of the save <see cref="CurrentVersion"/>, and neither are the next two: an old save loads with none.</summary>
    public PlayerScore Score { get; init; } = new();

    /// <summary>[items 10 and 11] The gold this run has put in the stash of its bazaars. It is out of the purse, and the player's from the moment the run ends, however it ends.</summary>
    public int Stashed { get; init; }

    /// <summary>[user 2026-12-18] The starting piece bought for floor 1: it counts as level 0 in this run (<see cref="RunGear.CanWear"/>). null = none, or one that needs no exception.</summary>
    public string? StartGear { get; init; }

    /// <summary>[user 2026-12-18] How many floors this run has cleared before the one it is on (<see cref="Runs.NextFloor"/>). 0 = it is on the floor it started on, and so is every save from before this field.
    /// Not part of the save <see cref="CurrentVersion"/>.</summary>
    public int FloorsBefore { get; init; }

    /// <summary>[user 2026-12-19] The mana the wizard has left. null = all of it, whatever the most is by then (<see cref="RunGear.MaxMana"/>), so a full wizard stays full when the most grows; a number, 0 included,
    /// is what a fight left over. Show it with <see cref="RunGear.ManaOf"/>. Not part of the save <see cref="CurrentVersion"/>: a save from before this field loads full.</summary>
    public int? Mana { get; init; }

    /// <summary>[user 2026-12-22] What <see cref="Mana"/> was before gear changed the most, so that swapping pieces keeps the exact percent and rounds nothing away (<see cref="RunGear"/>). It counts only while it
    /// still gives the mana the wizard has; null = none. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public ManaShare? ManaShare { get; init; }

    /// <summary>[user 2026-12-22] "Mana" was off when the run started (<see cref="GameRules.RunMana"/>; online the host's): spells cost none, in no fight of the run, nothing speaks of it, and it earns no badge (<see cref="EarnsBadges"/>). A run keeps what it
    /// started with. false = every save from before this field. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public bool ManaOff { get; init; }

    /// <summary>[user 2026-12-22, plan "Decks"] The deck starts with room for 30 cards and grows with the worn deck piece (<see cref="RunGear.Limits"/>). Every new run has it (<see cref="Runs.New"/>);
    /// false = a save from before the rule, which keeps room for 60. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public bool GrowingDeck { get; init; }

    /// <summary>[user 2026-12-25] The wizard of a career: its deck has the copies of <see cref="ArcanaDuel.Play.Careers.CareerGear"/>. false = a roguelike run, and a career from before the rule until it is opened.</summary>
    public bool Career { get; init; }

    /// <summary>[user 2026-12-22] The bottles of the purple potion, and how many of them are full (<see cref="RunPotion"/>). A save from before it has one full bottle. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public int Bottles { get; init; } = 1;
    public int FullBottles { get; init; } = 1;

    /// <summary>[task 5.5] "Boss cheats" was off when the run started (<see cref="GameRules.BossCheats"/>; online the host's): its bosses do not cheat and it earns no badge, also on its
    /// later floors and after a save. A run keeps what it started with. false = cheats on, as every save from before this field. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public bool CheatsOff { get; init; }

    /// <summary>Whether its floors and gear sets count for badges: not with "Boss cheats" off (task 5.5), nor without mana (user 2026-12-25). Its fights say it themselves (<see cref="DuelRecord"/>).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool EarnsBadges => !CheatsOff && !ManaOff;

    /// <summary>[user 2026-12-21] A co-op run: what each floor cleared before this one paid. Each player's own computer writes these too (<see cref="RunBank.Record(PlayerStore, Player, Net.RogueView)"/>), each once,
    /// so somebody whose line was lost when a boss fell is paid when the run is resumed. Empty in every other run and in a save from before this field. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public IReadOnlyList<RunRecord> FloorsDone { get; init; } = Array.Empty<RunRecord>();

    /// <summary>[task 6.1] Every piece of gear this run ever had, each once, also the ones sold since: the start set (<see cref="Runs.New"/>) and all it gained (<see cref="RunGear.Take"/>). It goes
    /// into the player's file whenever the run is recorded (<see cref="RunGear.RecordFound"/>). Empty for a save from before this field. Not part of the save <see cref="CurrentVersion"/>.</summary>
    public IReadOnlyList<string> GearFound { get; init; } = Array.Empty<string>();

    /// <summary>[task 7.8] A run with others that was started with bought upgrades: what is still to be picked at its start (<see cref="RunBank.PickGear"/>, <see cref="RunBank.PickCards"/>,
    /// <see cref="RunBank.PickStart"/>), so a saved run and a player who comes back still have what was paid. Null = nothing was bought, or all of it is picked.</summary>
    public IReadOnlyList<string>? ToPick { get; init; }
}

/// <summary>So much mana of a most of so much (<see cref="Run.ManaShare"/>).</summary>
public sealed record ManaShare(int Mana, int Most);
