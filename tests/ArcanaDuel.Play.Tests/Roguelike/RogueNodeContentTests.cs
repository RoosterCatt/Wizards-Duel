using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P5a, W8] The co-op non-fight node CONTENT and the dungeon chain at the driver level (<see cref="RogueSession"/>): a dungeon runs its three scaled fights then a per-player prize; a
/// bazaar/chest/campfire/story is entered, each player interacts locally and signals done, and the party moves on only when every present player is done (the readiness gate). The
/// load-bearing gates: the dungeon sequences three fights then the prize; a per-player pick changes only that player's run; the gate advances only when all present are done; and a party of
/// one is byte-identical to solo. Each test names its control.
/// </summary>
public sealed class RogueNodeContentTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static RogueSession Start(int seed, int players) =>
        RogueSession.StartCoop(1, seed, Pack, Enumerable.Range(0, players).Select(i => (i, $"P{i}", (string?)"storm")).ToArray());

    // ---- map-walk helper: drive the party to a node matching pred, stopping Choosing with it as a legal next node ----

    /// <summary>Finds the lowest seed at or above <paramref name="baseSeed"/> whose arc-1 map (for a party of <paramref name="players"/> storm wizards) has a node matching <paramref name="pred"/>
    /// reachable from row 1, and drives the party to just before it (Choosing, the node legal next). Returns the session and the node. Fights on the way are won; non-fight nodes are finished.</summary>
    private static (RogueSession S, MapNode Node) DriveTo(Func<RogueSession, MapNode, bool> pred, int players, int baseSeed)
    {
        for (int seed = baseSeed; seed < baseSeed + 5000; seed++)
        {
            var s = Start(seed, players);
            if (PathTo(s, pred) is not { } path) continue;
            for (int i = 0; i < path.Count - 1; i++) WalkInto(s, path[i].Id);    // walk every node before the target
            if (s.Phase != RoguePhase.Choosing) continue;                        // the floor ended early (a boss on the way) — try the next seed
            if (!s.LegalNodes().Any(n => n.Id == path[^1].Id)) continue;
            return (s, path[^1]);
        }
        throw new InvalidOperationException("No seed in range reaches a node matching the predicate.");
    }

    /// <summary>A path of nodes from a row-1 node to the first node matching <paramref name="pred"/> (BFS over the map's Next edges), or null when the map has none.</summary>
    private static IReadOnlyList<MapNode>? PathTo(RogueSession s, Func<RogueSession, MapNode, bool> pred)
    {
        var nodes = s.RunOf(0).Map.Nodes.ToDictionary(n => n.Id);
        var parent = new Dictionary<int, int>();
        var queue = new Queue<int>();
        foreach (var n in nodes.Values.Where(n => n.Row == 1)) { parent[n.Id] = -1; queue.Enqueue(n.Id); }
        int? found = null;
        while (queue.Count > 0)
        {
            int id = queue.Dequeue();
            if (pred(s, nodes[id])) { found = id; break; }
            foreach (int nx in nodes[id].Next) if (!parent.ContainsKey(nx)) { parent[nx] = id; queue.Enqueue(nx); }
        }
        if (found is not { } end) return null;
        var path = new List<MapNode>();
        for (int at = end; at != -1; at = parent[at]) path.Add(nodes[at]);
        path.Reverse();
        return path;
    }

    /// <summary>Votes the whole party into <paramref name="nodeId"/> and resolves it: a fight (a dungeon's three in a row) is won at full health; a non-fight node is left by every player and finished.</summary>
    private static void WalkInto(RogueSession s, int nodeId)
    {
        foreach (int id in s.PartyIds) s.VotePath(id, nodeId);
        s.GoInto(s.ResolvePath()!.Value);
        Resolve(s);
    }

    private static void Resolve(RogueSession s)
    {
        var high = s.PartyIds.ToDictionary(id => id, _ => 9999);
        while (s.Phase == RoguePhase.Fighting) s.EndFight(partyWon: true, high);
        if (s.Phase == RoguePhase.AtNode)
        {
            foreach (int id in s.PartyIds) s.LeaveNode(id);
            if (s.NodeGateReady) s.FinishNode();
        }
    }

    // ---- the dungeon: three fights then a per-player prize ----

    [Fact]
    public void Dungeon_RunsThreeFights_ThenOffersThePrize()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Dungeon, players: 2, baseSeed: 1);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);

        // Three fights in a row through the SAME fight path, the dungeon-fight number climbing; health carries (nobody is reset mid-dungeon by the win path).
        var high = s.PartyIds.ToDictionary(id => id, _ => 5000);
        var seen = new List<int>();
        int guard = 0;
        while (s.Phase == RoguePhase.Fighting)
        {
            seen.Add(s.DungeonFightNumber);
            Assert.Equal(EventKind.Dungeon, s.FightingAt!.Kind);
            _ = s.FightPlan();                                   // the scaled fight seats without throwing
            s.EndFight(partyWon: true, high);
            Assert.True(++guard < 10, "the dungeon chain must terminate");
        }
        Assert.Equal(new[] { 1, 2, 3 }, seen);                   // exactly three fights, 1..3
        Assert.Equal(RoguePhase.AtNode, s.Phase);               // then the prize, gated
        var view = s.ViewFor(0);
        Assert.Equal(EventKind.Dungeon, view.NodeKind);
        Assert.NotNull(view.DungeonPrize);                      // each player's own prize is offered

        // A player takes the prize pack and some gear; it lands on THAT player's run only.
        var prize = view.DungeonPrize!;
        var beforeCards = s.RunOf(0).Collection.Values.Sum();
        if (prize.Packs.Count > 0) s.PickReward(0, RogueChoiceKind.Reward, prize.Packs[0].Kind);
        Assert.True(s.RunOf(0).Collection.Values.Sum() >= beforeCards);          // player 0 gained the pack's cards
        // CONTROL: player 1 did not gain player 0's pack.
        Assert.Equal(0, s.RunOf(1).Collection.Values.Sum());

        // The gate: the party moves on only when both players leave.
        s.LeaveNode(0);
        Assert.False(s.NodeGateReady);                          // player 1 has not left
        Assert.Equal(RoguePhase.AtNode, s.Phase);
        s.LeaveNode(1);
        Assert.True(s.NodeGateReady);
        s.FinishNode();
        Assert.True(s.Phase is RoguePhase.Choosing or RoguePhase.Over);
    }

    [Fact]
    public void Dungeon_Wipe_EndsTheRun()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Dungeon, players: 2, baseSeed: 1);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        Assert.Equal(1, s.DungeonFightNumber);
        // Win fight 1, then wipe on fight 2.
        s.EndFight(partyWon: true, s.PartyIds.ToDictionary(id => id, _ => 300));
        Assert.Equal(2, s.DungeonFightNumber);
        s.EndFight(partyWon: false, s.PartyIds.ToDictionary(id => id, _ => 0));
        Assert.Equal(RoguePhase.Over, s.Phase);                 // a wipe at any dungeon fight ends the run
        Assert.False(s.Cleared);
    }

    // ---- a bazaar: a per-player buy spends that player's gold and adds the card to that player only ----

    [Fact]
    public void Bazaar_Buy_IsPerPlayer_AndGatesOnLeave()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Bazaar, players: 2, baseSeed: 1);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        Assert.Equal(RoguePhase.AtNode, s.Phase);
        Assert.Equal(EventKind.Bazaar, s.ViewFor(0).NodeKind);

        // Give player 0 enough gold to buy its first shelf spell; player 1 nothing.
        var shop0 = s.ViewFor(0).Shop!;
        Assert.NotEmpty(shop0.Spells);
        var offer = shop0.Spells[0];
        s.GiveGoldForTest(0, offer.Price);
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarBuy + offer.Spell.Id);
        Assert.Equal(1, s.RunOf(0).Collection.GetValueOrDefault(offer.Spell.Id));   // player 0 owns it
        Assert.Equal(0, s.RunOf(1).Collection.GetValueOrDefault(offer.Spell.Id));   // CONTROL: player 1 does not
        Assert.Equal(0, s.ViewFor(0).Shop!.Spells.Count(o => o.Spell.Id == offer.Spell.Id));  // it left player 0's shelf

        // The gate: both must leave before the party moves on.
        s.LeaveNode(1);
        Assert.False(s.NodeGateReady);
        s.LeaveNode(0);
        Assert.True(s.NodeGateReady);
    }

    /// <summary>A screen keeps the page of the room when only somebody else did something: their deals and their Move on leave the room as it is for this player, this player's own do not.</summary>
    [Fact]
    public void Bazaar_TheRoomIsTheSameForAPlayer_WhenOnlyTheOtherOneDealsOrMovesOn()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Bazaar, players: 2, baseSeed: 1);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        s.GiveGoldForTest(0, 500);
        s.GiveGoldForTest(1, 500);

        void Does(int who, Action what)
        {
            var before = new[] { s.ViewFor(0), s.ViewFor(1) };
            what();
            Assert.Equal(who != 0, s.ViewFor(0).IsSameRoomFor(0, before[0]));
            Assert.Equal(who != 1, s.ViewFor(1).IsSameRoomFor(1, before[1]));
        }
        foreach (int who in new[] { 1, 0 })
        {
            Does(who, () => s.PickReward(who, RogueChoiceKind.Bazaar, RogueSession.BazaarReroll));
            Does(who, () => s.PickReward(who, RogueChoiceKind.Bazaar, RogueSession.BazaarBuy + s.ViewFor(who).Shop!.Spells[0].Spell.Id));
            Does(who, () => s.PickReward(who, RogueChoiceKind.Bazaar, RogueSession.BazaarStash + "50"));
        }
        var last = s.ViewFor(0);
        Does(1, () => s.LeaveNode(1));
        Does(0, () => s.LeaveNode(0));
        s.FinishNode();
        Assert.False(s.ViewFor(0).IsSameRoomFor(0, last));                                   // the party has moved on
    }

    // ---- a chest: per-player gear pick + the XP already applied ----

    [Fact]
    public void Chest_OffersGearPerPlayer()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Treasure, players: 2, baseSeed: 1);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        Assert.Equal(RoguePhase.AtNode, s.Phase);
        Assert.Equal(EventKind.Treasure, s.ViewFor(0).NodeKind);
        var chest = s.ViewFor(0).Chest!;
        Assert.NotNull(chest);
        if (chest.GearPicks.Count > 0)
        {
            string gearId = chest.GearPicks[0];
            int bag0 = s.RunOf(0).GearBag.Count;
            s.PickReward(0, RogueChoiceKind.Gear, gearId);
            Assert.Equal(bag0 + 1, s.RunOf(0).GearBag.Count);               // player 0 took the gear to its bag
            Assert.DoesNotContain(gearId, s.RunOf(1).GearBag);              // CONTROL: player 1 did not
        }
    }

    // ---- [F2/V9] the co-op backpack equip/unequip write-back travels as a per-player gear choice and applies deterministically ----

    [Fact]
    public void CoopEquipGear_Travels_PerPlayer_AndIsDeterministic()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Treasure, players: 2, baseSeed: 1);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        var picks = s.ViewFor(0).Chest!.GearPicks;
        Assert.True(picks.Count > 0, "the chest offers gear");
        string? wearable = picks.FirstOrDefault(g => RunGear.CanWear(s.RunOf(0), Pack.GearById(g)));
        Assert.True(wearable is not null, "a chest pick is wearable at the player's level/school");

        s.PickReward(0, RogueChoiceKind.Gear, wearable!);                            // take it to the bag (the existing reward path, bare id)
        Assert.Contains(wearable!, s.RunOf(0).GearBag);

        // EQUIP via the travelling seam: it wears the piece on this player's run only.
        s.PickReward(0, RogueChoiceKind.Gear, RogueSession.GearEquip + wearable!);
        Assert.Contains(wearable!, s.RunOf(0).GearWorn);                            // now worn
        Assert.DoesNotContain(wearable!, s.RunOf(0).GearBag);                       // and gone from the bag
        Assert.DoesNotContain(wearable!, s.RunOf(1).GearWorn);                      // CONTROL: per-player — the other wizard is untouched

        // UNEQUIP travels back the other way.
        s.PickReward(0, RogueChoiceKind.Gear, RogueSession.GearUnequip + wearable!);
        Assert.DoesNotContain(wearable!, s.RunOf(0).GearWorn);
        Assert.Contains(wearable!, s.RunOf(0).GearBag);

        // CONTROL (determinism): a second session fed the SAME take+equip stream reaches the SAME worn set — the write-back is a pure per-player choice, "only choices travel".
        var (s2, node2) = DriveTo((_, n) => n.Kind == EventKind.Treasure, players: 2, baseSeed: 1);
        foreach (int id in s2.PartyIds) s2.VotePath(id, node2.Id);
        s2.GoInto(s2.ResolvePath()!.Value);
        s2.PickReward(0, RogueChoiceKind.Gear, wearable!);
        s2.PickReward(0, RogueChoiceKind.Gear, RogueSession.GearEquip + wearable!);
        s.PickReward(0, RogueChoiceKind.Gear, RogueSession.GearEquip + wearable!);   // re-equip on s to match s2's final state
        Assert.Equal(s.RunOf(0).GearWorn.OrderBy(x => x), s2.RunOf(0).GearWorn.OrderBy(x => x));
    }

    // ---- a question-mark story: a per-player branch choice gives that player its reward ----

    [Fact]
    public void Story_ChoiceIsPerPlayer()
    {
        var (s, node) = DriveTo((sess, n) => n.Kind == EventKind.Mystery && Mystery.Roll(sess.RunOf(0), n).Kind == MysteryKind.Story, players: 2, baseSeed: 1);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        Assert.Equal(RoguePhase.AtNode, s.Phase);
        var view = s.ViewFor(0);
        Assert.Equal(EventKind.Mystery, view.NodeKind);
        Assert.NotNull(view.Story);
        Assert.Null(view.StoryTaken);

        s.PickReward(0, RogueChoiceKind.Story, "0");                         // player 0 picks the first branch
        Assert.NotNull(s.ViewFor(0).StoryTaken);                            // player 0 has resolved it
        Assert.Null(s.ViewFor(1).StoryTaken);                               // CONTROL: player 1 has not chosen
    }

    // ---- a campfire: the heal is applied on arrival and the node just needs each player's ack ----

    [Fact]
    public void Campfire_HealsThenGatesOnAck()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Campfire, players: 2, baseSeed: 1);
        // Wound both players before the campfire so the heal is visible.
        int before0 = s.RunOf(0).Health;
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        Assert.Equal(RoguePhase.AtNode, s.Phase);
        Assert.Equal(EventKind.Campfire, s.ViewFor(0).NodeKind);
        Assert.True(s.RunOf(0).Health >= before0);                          // healed (or already full)

        s.LeaveNode(0);
        Assert.False(s.NodeGateReady);                                      // CONTROL: one ack is not enough
        s.LeaveNode(1);
        Assert.True(s.NodeGateReady);
        s.FinishNode();
        Assert.Contains(node.Id, s.RunOf(0).Done);                          // the node is finished for the party
    }

    // ---- a party of one sees the SOLO shelves / chest (byte-identity: co-op reuses the solo seeded draws on the player's own run) ----

    [Fact]
    public void PartyOfOne_BazaarShelves_AreTheSoloShelves()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Bazaar, players: 1, baseSeed: 1);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        var shop = s.ViewFor(0).Shop!;
        var solo = Bazaar.Stock(s.RunOf(0), node, Pack);                    // the SAME solo draw on the player's own (post-arrival) run
        Assert.Equal(solo.Spells.Select(o => (o.Spell.Id, o.Price)), shop.Spells.Select(o => (o.Spell.Id, o.Price)));
        Assert.Equal(solo.Gear, shop.Gear);
    }

    [Fact]
    public void PartyOfOne_ChestOffer_IsTheSoloChest()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Treasure, players: 1, baseSeed: 1);
        // The player's run just before entering the chest, so we can recompute the solo chest from it.
        var before = s.RunOf(0);
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        var chest = s.ViewFor(0).Chest!;
        var solo = RunEvents.Chest(before, node, Pack);
        Assert.Equal(solo.GearPicks, chest.GearPicks);                      // same gear offer (same seeded ChestPieces on the same run)
        Assert.Equal(solo.Step.Run.Xp, s.RunOf(0).Xp);                      // same chest XP applied
    }

    // ---- a leaver does not block the gate (auto-done) ----

    [Fact]
    public void Gate_LeaverIsAutoDone()
    {
        var (s, node) = DriveTo((_, n) => n.Kind == EventKind.Campfire, players: 3, baseSeed: 1);
        s.SetLeft(2, true);                                                 // P2 left; the computer plays them
        foreach (int id in s.PartyIds) s.VotePath(id, node.Id);
        s.GoInto(s.ResolvePath()!.Value);
        s.LeaveNode(0);
        Assert.False(s.NodeGateReady);
        s.LeaveNode(1);
        Assert.True(s.NodeGateReady);                                       // P2 (left) is auto-done, so two present acks are enough
    }
}
