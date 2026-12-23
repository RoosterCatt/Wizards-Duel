using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>
/// One wizard of a co-op party, as a screen's party HUD shows them (0.8.4.3, E9, W6): the lobby id and name, their school and level, the health they
/// carry and their maximum (the mana likewise, at the end), their gold, and whether they are knocked out this fight (<see cref="Down"/>) or being played by the computer because they left
/// (<see cref="Left"/>). It is the SUMMARY of a party member; the local player's own FULL run (map, deck, collection, gear) is <see cref="RogueView.Me"/>.
/// </summary>
public sealed record RogueMember(int Id, string Name, string School, int Level, int Health, int MaxHealth, int Gold, bool Down, bool Left, int Mana = 0, int MaxMana = 0);

/// <summary>Which part of a co-op run the party is in (0.8.4.3, E9, W6): choosing the next node / waiting on a pending step, in a fight, or the run is over.</summary>
public enum RoguePhase
{
    /// <summary>Between steps: the party votes the next node, or a finished step's rewards are being picked.</summary>
    Choosing,
    /// <summary>A shared fight is on (the party on one side against the scaled enemies).</summary>
    Fighting,
    /// <summary>The run has ended (the whole party is down, or the floor is cleared).</summary>
    Over,
    /// <summary>[W8] The party is AT a non-fight node (a bazaar, a chest, a campfire, a question-mark story) or a cleared dungeon's prize: each player interacts LOCALLY
    /// (buys, picks, reads) and signals done (<see cref="Lobby.LeaveNode"/>); the party moves on only when every present player is done (the readiness gate). New value at the END.</summary>
    AtNode,
    /// <summary>[task 7.2] The boss of a floor is down and another floor follows: each player goes on (<see cref="Lobby.NextFloor"/>) or stops. The party stands on the next floor when every
    /// present player went on (<see cref="RogueView.Done"/>).</summary>
    FloorCleared,
    /// <summary>[task 7.9] The page before the fight of a question mark or of a dungeon (<see cref="RogueView.Ahead"/>): it begins when every present player passed it (<see cref="Lobby.LeaveNode"/>).</summary>
    BeforeFight,
}

/// <summary>[task 7.9] The fight the party stands before.</summary>
/// <param name="Fight">The plan it will be fought with.</param>
/// <param name="Node">The room; a question mark that became an ordinary fight has the kind of that fight.</param>
/// <param name="DungeonFight">Which fight of a dungeon it is, 1 to 3, or 0.</param>
/// <param name="Rolled">What the question mark became, or null.</param>
public sealed record FightAhead(RunDuelPlan Fight, MapNode Node, int DungeonFight, MysteryOutcome? Rolled);

/// <summary>
/// A read-model SNAPSHOT of a roguelike run as it stands, for the screen to render (0.8.4.3, E9, W5 seam spec / W6). It is built LOCALLY on each computer from
/// that computer's own <see cref="RogueSession"/> (never sent on the wire — only the CHOICES travel, every computer reconstructs the run and builds its own view),
/// so <see cref="Me"/> is always the local player's own run. A new <see cref="RogueView"/> rides every run <see cref="LobbyEvent"/> so the screen re-renders from
/// one object rather than re-querying piece by piece.
/// <para>
/// Append-only by intent: a later worker (W7, competitive) adds its own fields (a <c>PlayerScore</c>, an active <c>Boon</c>, a PvP pairing) as init properties, so
/// a co-op screen that ignores them and a competitive screen that reads them both work off the same record.
/// </para>
/// </summary>
/// <param name="Run">The run id (as a duel has one).</param>
/// <param name="Mode">Co-op or competitive; this worker builds only <see cref="RoguelikeMode.Coop"/>.</param>
/// <param name="Me">The LOCAL player's own full run: map, node, deck, gold, collection, gear, level, health — everything the solo map/backpack pages already render.</param>
/// <param name="Party">Every party member (the local player included), in roster order, for the party HUD.</param>
/// <param name="Phase">Choosing / Fighting / Over.</param>
/// <param name="Cleared">The run ended because the floor's boss was beaten (a win), not a wipe. Only meaningful when <see cref="Phase"/> is <see cref="RoguePhase.Over"/>.</param>
public sealed record RogueView(
    int Run,
    RoguelikeMode Mode,
    Run Me,
    IReadOnlyList<RogueMember> Party,
    RoguePhase Phase,
    bool Cleared)
{
    /// <summary>The mana of <see cref="Me"/> and the most it can be, gear and all (<see cref="RunGear.ManaOf"/>): the run alone does not say.</summary>
    public int Mana { get; init; }
    public int MaxMana { get; init; }

    /// <summary>
    /// The LOCAL player's reward offers waiting to be picked after the party won a fight (0.8.4.3, E9, W7): the seeded offers of the just-finished fight node
    /// (<see cref="Roguelike.RunRewards.For"/> of that player's own solo step — card picks and, at a level-up, one more each), in the order a screen shows them. Empty
    /// when there is nothing to pick (between fights, for a knocked-out player, or once the player has picked). The screen presents each and calls
    /// <see cref="Lobby.PickReward"/> with <see cref="RogueChoiceKind.Reward"/> and the chosen card id; the pick travels and applies to that player's run on every
    /// computer. Append-only init property so a competitive screen that ignores it still works off the same record. (The full one-at-a-time sequencing + the non-card
    /// node offers — bazaar/gear/story — are the documented remaining work, see the W7 report.)
    /// </summary>
    public IReadOnlyList<RewardOffer> Rewards { get; init; } = Array.Empty<RewardOffer>();

    /// <summary>[task 7.7] How many of <see cref="Rewards"/> this player has taken a card from: somebody who comes back goes on after these.</summary>
    public int RewardsTaken { get; init; }

    /// <summary>[task 7.7] What this player has taken at the room so far, of what gives only one: gear ids, "pack:" and the kind, "rest" or "strengthen". The page of somebody who comes back shows it as taken.</summary>
    public IReadOnlyList<string> Took { get; init; } = Array.Empty<string>();

    // ---- [W8] the local player's own offers at a non-fight node (set only while Phase is AtNode; null/empty otherwise). Each is built LOCALLY from the player's own run + the shared
    // node, so a party of one sees exactly what a solo run sees. The screen (P5b/P5c) shows the one that matches NodeKind and drives the per-player choices (Lobby.BuySpell/RerollShop/
    // PickChest/ChooseStory/TakeDungeonGear/TakeDungeonPack) and finally Lobby.LeaveNode. ----

    /// <summary>[W8] The kind the current non-fight node resolved to for the party (a question mark becomes a bazaar/campfire/chest/story): what screen to show at <see cref="RoguePhase.AtNode"/>.
    /// Null when the party is not at a non-fight node.</summary>
    public EventKind? NodeKind { get; init; }

    /// <summary>[task 7.9] The room the party is at while <see cref="Phase"/> is <see cref="RoguePhase.AtNode"/>, else null.</summary>
    public MapNode? Node { get; init; }

    /// <summary>[task 7.9] The fight the party stands before (<see cref="RoguePhase.BeforeFight"/>), else null.</summary>
    public FightAhead? Ahead { get; init; }

    /// <summary>What stands in <see cref="Took"/> before the number of the choice made in a story.</summary>
    public const string StoryTook = "story:";

    /// <summary>[task 7.9] What the local player must still choose at this room before they can move on, as in a solo run, or null.</summary>
    public string? OpenChoice => NodeKind switch
    {
        EventKind.Treasure when Chest is { GearPicks.Count: > 0 } chest && !chest.GearPicks.Any(Took.Contains) => "Take a piece of gear first.",
        EventKind.Campfire when !Took.Contains("rest") && !Took.Contains("strengthen") => "Choose at the fire first.",
        EventKind.Mystery when Story is not null && StoryTaken is null => "Choose what you do first.",
        EventKind.Dungeon when DungeonPrize is { } prize => (prize.Packs.Count > 0 || prize.SchoolSpell is not null) && !Took.Any(t => t.StartsWith("pack:", StringComparison.Ordinal)) ? "Take your prize first."
            : prize.GearPicks.Any(l => l.Count > 0 && !l.Any(Took.Contains)) ? "Take a piece from each list of gear first." : null,
        _ => null,
    };

    /// <summary>[W8] The local player's own bazaar shelves (<see cref="Roguelike.Bazaar.Stock"/>) while the party is at a bazaar, else null. A buy/reroll travels and this re-renders.</summary>
    public BazaarStock? Shop { get; init; }

    /// <summary>[F3/G5] How many times the local player has rerolled their bazaar shelves this visit (0 when not shopping). The next reroll costs <see cref="Roguelike.Bazaar.RerollPrice"/>(this). The
    /// screen reads it instead of guessing. Append-only init property.</summary>
    public int Rerolls { get; init; }

    /// <summary>[F3/G3] True once the local player has bought this visit's full-heal potion (<see cref="Shop"/>'s <see cref="BazaarStock.Potion"/> is then null and a reroll does not restock it). False when
    /// not shopping or the potion is still on the shelf. Append-only init property.</summary>
    public bool PotionBought { get; init; }
    /// <summary>The same for the mana potion (<see cref="BazaarStock.ManaPotion"/>).</summary>
    public bool ManaPotionBought { get; init; }

    /// <summary>[W8] The local player's own treasure-chest offer (<see cref="Roguelike.RunEvents.Chest"/>: the XP is already in <see cref="Me"/>, these are the gear pieces to pick one of) while at a chest, else null.</summary>
    public ChestResult? Chest { get; init; }

    /// <summary>[W8] The question-mark story the party is at (same for all — one shared seed), else null. The local player picks a choice (<see cref="Lobby.ChooseStory"/>); <see cref="StoryTaken"/> is their resolved result.</summary>
    public Story? Story { get; init; }

    /// <summary>[W8] The seed that picks <see cref="Story"/> (passed back when the local player makes their choice), 0 when there is no story.</summary>
    public int StorySeed { get; init; }

    /// <summary>[W8] The local player's resolved story result once they chose (what it gave, in words), else null.</summary>
    public StoryResult? StoryTaken { get; init; }

    /// <summary>[W8] The local player's own dungeon prize (<see cref="Roguelike.RunEvents.DungeonRewards"/>: gear picks, the school spell, the pack kinds to choose one of) after a cleared dungeon, else null.</summary>
    public DungeonReward? DungeonPrize { get; init; }

    /// <summary>[W8] The lobby ids of the players who have finished the current non-fight node (pressed Leave / made their last pick). The party moves on when every PRESENT player is in here.</summary>
    public IReadOnlyList<int> Done { get; init; } = Array.Empty<int>();

    /// <summary>[task 7.2] The names of the players the party still waits for at a node or a cleared floor: everybody in the run who has not finished it.</summary>
    public IReadOnlyList<string> WaitingFor => Party.Where(m => !m.Left && !Done.Contains(m.Id)).Select(m => m.Name).ToArray();

    /// <summary>Whether the room looks the same to player <paramref name="myId"/> as in <paramref name="before"/>: their own run, shelves, offers and choices are untouched, so only something of the others changed
    /// (<see cref="Party"/>, who is done). A screen then keeps the page of the room, with what is open on it, and draws only the party again.</summary>
    public bool IsSameRoomFor(int myId, RogueView before) =>
        Phase == before.Phase && NodeKind == before.NodeKind && Node == before.Node && StorySeed == before.StorySeed && Me == before.Me && Mana == before.Mana && MaxMana == before.MaxMana
        && ReferenceEquals(Rewards, before.Rewards) && RewardsTaken == before.RewardsTaken && Took.SequenceEqual(before.Took)
        && Shop == before.Shop && Rerolls == before.Rerolls && PotionBought == before.PotionBought && ManaPotionBought == before.ManaPotionBought && StashedBefore == before.StashedBefore && Said == before.Said
        && Chest == before.Chest && StoryTaken == before.StoryTaken && DungeonPrize == before.DungeonPrize && Done.Contains(myId) == before.Done.Contains(myId);

    /// <summary>[P1] Who voted for which room while the party is choosing the next one: lobby id to node id, ordered by lobby id. The host relays every accepted vote to every guest
    /// (<c>NetMessage.RogueVoteSeen</c>), so every computer shows the same markers; a changed vote replaces the old one, and the votes are gone once the road is taken. Empty outside
    /// <see cref="RoguePhase.Choosing"/> and in a competitive view. Display only: the host resolves the road from its own vote table, never from this.</summary>
    public IReadOnlyDictionary<int, int> Votes { get; init; } = new Dictionary<int, int>();

    // ---- [W9] the COMPETITIVE extras (set only for RoguelikeMode.Competitive; null/empty for a co-op view, which ignores them). Each is built LOCALLY from the player's own
    // ContestSession. A co-op screen that never reads these still works off the same record; a competitive screen reads them to draw the scoreboard, the waiting gate, the
    // pairing and the active boon. Append-only init properties. ----

    /// <summary>[W9] The competitive sub-phase (Running / Dueling / Awarding / Over), or null for a co-op view. A competitive screen switches on this rather than on <see cref="Phase"/>.</summary>
    public ContestPhase? Contest { get; init; }

    /// <summary>[W9] Every player's score, in roster order (the live scoreboard, E9-q5/E9-q6). Empty for a co-op view.</summary>
    public IReadOnlyList<RogueScore> Scores { get; init; } = Array.Empty<RogueScore>();

    /// <summary>[W9] The LOCAL player's active boon (it applies in their PvE until the next PvP round), or null when they hold none / in a co-op view. The screen threads it into the local run engine.</summary>
    public Boon? MyBoon { get; init; }

    /// <summary>[W9] The pairing of the current PvP round (who fights whom, and the odd one out), or null when no round is open / in a co-op view.</summary>
    public RunPvPPairing? PvP { get; init; }

    /// <summary>[W9] While waiting at a PvP-round gate (<see cref="ContestPhase.Running"/>): the lobby ids the round is still waiting on (early arrivals see who has not come yet, E9-q5). Empty otherwise.</summary>
    public IReadOnlyList<int> Waiting { get; init; } = Array.Empty<int>();

    /// <summary>[user 2026-12-18] What winning the PvP round that just ended paid the LOCAL player (<see cref="Roguelike.RunEvents.PvPRoundWon"/>; the XP and gold are already in <see cref="Me"/>), so the screen can
    /// show its card picks before the map. Null for a loser, and once the player has reported again.</summary>
    public StepResult? PvPPay { get; init; }

    // ---- [P5b] what the boon-award screen needs, built by the coordinator so no screen works it out (append-only init properties, like the rest) ----

    /// <summary>[P5b] The global PvP round the contest is at (the open gate's, or the last one's), or -1 before any. Competitive view only.</summary>
    public int Round { get; init; } = -1;

    /// <summary>[P5b] While the boons are being awarded (<see cref="ContestPhase.Awarding"/>): what the LOCAL player is asked to decide — a pick for each opponent they are the chooser of
    /// (<see cref="BoonDecision.Voting"/> false) and a vote for the odd one out (<see cref="BoonDecision.Voting"/> true), each with the three offers and whether it is already made
    /// (<see cref="BoonDecision.Made"/>). Empty outside awarding, and for a player with nothing to decide (the odd one out themselves). The screen shows the offers and calls
    /// <see cref="Lobby.PickBoon"/> / <see cref="Lobby.VoteBoon"/>.</summary>
    public IReadOnlyList<BoonDecision> Decisions { get; init; } = Array.Empty<BoonDecision>();

    /// <summary>[user 2026-12-21] Competitive: whose own run has ended. They fight no more PvP rounds and may watch those of the others. Somebody who is away is <see cref="RogueMember.Left"/>, which is another thing.</summary>
    public IReadOnlyList<int> Ended { get; init; } = Array.Empty<int>();

    /// <summary>[user 2026-12-21] Co-op: the run is over because the whole party fell (<see cref="RogueSession.Fell"/>). False when a fight was only left or broke off: that run is still saved and pays nothing yet.</summary>
    public bool Fell { get; init; }

    /// <summary>[task 7.8] Co-op, at the start: the bought pieces this player may still pick one of (<see cref="RunBank.OpenGear"/>); before the packs in <see cref="Rewards"/>.</summary>
    public IReadOnlyList<string> StartGear { get; init; } = Array.Empty<string>();
    /// <summary>[task 7.8] Co-op, at a bazaar or a campfire: what this player's last deal was, in the words of solo; "" before the first.</summary>
    public string Said { get; init; } = "";
    /// <summary>[task 7.8] Co-op, at a bazaar: what this player had stashed when they came. "Take back" leaves that.</summary>
    public int StashedBefore { get; init; }
}

/// <summary>[P5b] One boon decision the local player owes at a PvP round's award: <paramref name="Recipient"/> (a lobby id) gets a boon of <paramref name="Kind"/> (Good for a duel winner, Bad for a
/// loser); <paramref name="Voting"/> says it is the odd one out's boon everybody else votes on (<see cref="Lobby.VoteBoon"/>) rather than a pick the local player is the chooser of
/// (<see cref="Lobby.PickBoon"/>); <paramref name="Offers"/> are the three to choose from; <paramref name="Made"/> is true once the choice (or the vote) is in,
/// and <paramref name="Chosen"/> is then the id of the boon the local player chose or voted for.</summary>
public sealed record BoonDecision(int Recipient, BoonKind Kind, bool Voting, IReadOnlyList<Boon> Offers, bool Made, string? Chosen = null);

/// <summary>[W9] One player's competitive score for the scoreboard: their lobby id and their <see cref="PlayerScore"/>.</summary>
public sealed record RogueScore(int Id, PlayerScore Score);
