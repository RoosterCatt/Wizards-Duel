using System.Globalization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [F3 PART 2] The online co-op roguelike reward/destination/pack/level-up parity gaps, driven DIRECTLY on <see cref="RogueSession"/> (a party of one, byte-identical to solo): G1 the start pack,
/// G13 the won-card destination seam (Collection / main deck / treasure), G10 a chest's level-up card picks, G11 a dungeon's accumulated level-up card picks, G12 a boss/final-win reward surviving
/// into the Over phase, and G15 a story pack's kind choice + destination. Reachability is seed-searched deterministically (no clock); each test names its control.
/// </summary>
public sealed class RogueF3Part2SessionTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static RogueSession New1(int seed) => RogueSession.StartCoop(1, seed, Pack, new[] { (0, "Solo", (string?)"fire") });

    private static int WinRow1(RogueSession s)
    {
        int node = s.LegalNodes()[0].Id;
        s.MoveTo(node);
        s.ApplyFightResult(true, new Dictionary<int, int>());
        return node;
    }

    /// <summary>A session (seed-searched, deterministic) won through row 1 whose player-0 win offers at least <paramref name="offers"/> single-card reward offers, sitting at those offers.</summary>
    private static RogueSession WithRewardOffers(int offers)
    {
        for (int seed = 1; seed < 6000; seed++)
        {
            var s = New1(seed);
            WinRow1(s);
            if (s.ViewFor(0).Rewards.Count(o => !o.IsPack && o.Cards.Count > 0) >= offers) return s;
        }
        throw new InvalidOperationException($"No seed gives player 0 {offers}+ single-card reward offers after row 1.");
    }

    /// <summary>Walks a party of one (winning every fight, preferring non-fight nodes) and returns the session the instant it is AT a non-fight node (or a dungeon prize) satisfying <paramref name="ok"/>.</summary>
    private static RogueSession WalkToNode(Func<RogueSession, bool> ok, string what)
    {
        for (int seed = 1; seed < 9000; seed++)
        {
            var s = New1(seed);
            for (int row = 0; row < 24 && s.Phase != RoguePhase.Over; row++)
            {
                if (s.Phase == RoguePhase.Fighting) { s.ApplyFightResult(true, new Dictionary<int, int>()); continue; }
                if (s.Phase == RoguePhase.AtNode)
                {
                    if (ok(s)) return s;
                    s.LeaveNode(0);
                    if (s.NodeGateReady) s.FinishNode();
                    continue;
                }
                var nodes = s.LegalNodes();
                s.MoveTo((nodes.FirstOrDefault(n => !Runs.LeadsToFight(s.RunOf(0), n)) ?? nodes[0]).Id);
            }
        }
        throw new InvalidOperationException($"No run reaches {what}.");
    }

    /// <summary>Walks a party of one TOWARD the boss (winning every fight, preferring the boss / fight nodes) and returns the session the instant the floor is cleared (Over, a win).</summary>
    private static RogueSession WalkToFloorClear()
    {
        for (int seed = 1; seed < 600; seed++)
        {
            var s = New1(seed);
            for (int row = 0; row < 40 && s.Phase != RoguePhase.Over; row++)
            {
                if (s.Phase == RoguePhase.Fighting) { s.ApplyFightResult(true, new Dictionary<int, int>()); continue; }
                if (s.Phase == RoguePhase.AtNode) { s.LeaveNode(0); if (s.NodeGateReady) s.FinishNode(); continue; }
                var nodes = s.LegalNodes();
                var pick = nodes.FirstOrDefault(n => n.Kind == EventKind.Boss)
                        ?? nodes.FirstOrDefault(n => Runs.LeadsToFight(s.RunOf(0), n)) ?? nodes[0];
                s.MoveTo(pick.Id);
            }
            if (s.Phase == RoguePhase.Over && s.Cleared) return s;
        }
        throw new InvalidOperationException("No run cleared a floor by a boss win within the walk.");
    }

    // ---- G1: a flat start pack is offered at the run's start and is a one-take ----

    /// <summary>At the very start of a run the player is offered a FLAT start pack (IsPack, no kind choice), taken through the Reward channel with a destination. CONTROL: a second take of the same flat
    /// pack adds nothing (the one-take guard) — without G1 wiring there is no start pack at all, so WalkToNode-free New1 would have an empty reward list (asserted here).</summary>
    [Fact]
    public void G1_StartPack_OfferedAtStart_IsOneTake()
    {
        var s = New1(1);
        var pack = s.ViewFor(0).Rewards.SingleOrDefault(o => o.IsPack && o.PackChoices is null);
        Assert.NotNull(pack);                                               // [G1] the run opens with a flat start pack offer
        Assert.NotEmpty(pack!.Cards);
        int before = s.RunOf(0).Collection.Values.Sum();
        s.PickReward(0, RogueChoiceKind.Reward, RogueSession.RewardPackAll + ":" + CardDestination.Collection);
        int afterOne = s.RunOf(0).Collection.Values.Sum();
        Assert.True(afterOne > before, "the start pack joined the collection");
        // CONTROL: the flat pack is a one-take — a second take adds nothing more (MF1's _tookReward guard on the pack offer).
        s.PickReward(0, RogueChoiceKind.Reward, RogueSession.RewardPackAll + ":" + CardDestination.Collection);
        Assert.Equal(afterOne, s.RunOf(0).Collection.Values.Sum());
    }

    // ---- G13: a won card goes to the destination the screen picked (Collection / main deck / treasure), not always the collection ----

    /// <summary>A won reward card taken with a <see cref="CardDestination.Treasure"/> suffix lands in the run deck's TREASURE pile (SideCards); the SAME offered card taken BARE (back-compat) goes to the
    /// collection only and never touches the treasure pile. CONTROL: the bare pick leaves SideCards unchanged — before G13 every pick hard-coded the collection, so the treasure destination never took effect.</summary>
    [Fact]
    public void G13_WonCard_RoutesToChosenDestination_BareStaysInCollection()
    {
        var s = WithRewardOffers(2);
        var run = s.RunOf(0);
        var fits = s.ViewFor(0).Rewards.Where(o => !o.IsPack && o.Cards.Count > 0).Select(o => o.Cards[0])
            .FirstOrDefault(c => Runs.WhyStays(run, c, CardDestination.Treasure, Pack) is null);
        Assert.NotNull(fits);                                               // some offered card fits the treasure pile
        int sideBefore = run.Deck!.SideCards.Count;
        s.PickReward(0, RogueChoiceKind.Reward, fits!.Id + ":" + CardDestination.Treasure);
        Assert.True(s.RunOf(0).Deck!.SideCards.Count > sideBefore, "the card was routed to the treasure pile by the destination suffix");

        // CONTROL: the SAME offered card, taken BARE (no destination) on an identical fresh run, goes to the collection only — the treasure pile does NOT grow.
        var s2 = WithRewardOffers(2);
        int side2 = s2.RunOf(0).Deck!.SideCards.Count;
        s2.PickReward(0, RogueChoiceKind.Reward, fits.Id);
        Assert.Equal(side2, s2.RunOf(0).Deck!.SideCards.Count);
        Assert.True(s2.RunOf(0).Collection.GetValueOrDefault(fits.Id) >= 1, "the bare pick joined the collection");
    }

    // ---- G10: a treasure chest whose XP levels the player offers that level-up's card pick (not only the gear) ----

    /// <summary>A chest that levels the player up offers the level-up's card pick (ForLevel set) through the Reward/Chest channel, as solo does. CONTROL: such an offer exists ONLY because G10 builds it —
    /// WalkToNode requires a chest WITH a ForLevel offer, which the pre-G10 chest path (gear pick only) never produced; the taken card then lands in the collection.</summary>
    [Fact]
    public void G10_ChestLevelUp_OffersTheCardPick()
    {
        var s = WalkToNode(x => x.ViewFor(0).Chest is not null && x.ViewFor(0).Rewards.Any(o => o.ForLevel is not null && o.Cards.Count > 0),
            "a treasure chest whose XP leveled the player up");
        var offer = s.ViewFor(0).Rewards.First(o => o.ForLevel is not null && o.Cards.Count > 0);
        int before = s.RunOf(0).Collection.Values.Sum();
        s.PickReward(0, RogueChoiceKind.Chest, offer.Cards[0].Id);
        Assert.True(s.RunOf(0).Collection.Values.Sum() > before, "the chest's level-up card pick landed in the collection");
    }

    // ---- G11: a dungeon's three fights accumulate levels; the prize then offers one level-up card pick per level ----

    /// <summary>A cleared dungeon whose three fights leveled the player up offers the accumulated level-up card picks (ForLevel set) alongside the gear/pack prize, as solo carries them to the end. CONTROL:
    /// such an offer exists ONLY because G11 accumulates <c>LevelsReached</c> across the fights — the pre-G11 dungeon path offered no per-level card pick; the taken card then lands in the collection.</summary>
    [Fact]
    public void G11_DungeonLevelUps_AreOfferedAtThePrize()
    {
        var s = WalkToNode(x => x.ViewFor(0).DungeonPrize is not null && x.ViewFor(0).Rewards.Any(o => o.ForLevel is not null && o.Cards.Count > 0),
            "a cleared dungeon whose fights leveled the player up");
        var offer = s.ViewFor(0).Rewards.First(o => o.ForLevel is not null && o.Cards.Count > 0);
        int before = s.RunOf(0).Collection.Values.Sum();
        s.PickReward(0, RogueChoiceKind.Reward, offer.Cards[0].Id);
        Assert.True(s.RunOf(0).Collection.Values.Sum() > before, "the dungeon's accumulated level-up card pick landed in the collection");
    }

    // ---- G12: the reward offers of the floor-clearing (boss/final) win survive into the Over phase and are still pickable ----

    /// <summary>When the floor's boss falls (the run is Over, a win), the win's reward offers are STILL present and still pickable (there is no phase gate, and <c>_rewards</c> is not cleared on floor-clear).
    /// CONTROL: the offer list is non-empty in Over and a pick lands — if the offers were cleared when entering Over (the bug), the collection would not grow and this would fail.</summary>
    [Fact]
    public void G12_FloorClearingWinRewards_SurviveIntoOver_AndArePickable()
    {
        var s = WalkToFloorClear();
        Assert.Equal(RoguePhase.Over, s.Phase);
        Assert.True(s.Cleared, "the floor was cleared by a boss win");
        var offers = s.ViewFor(0).Rewards;
        Assert.NotEmpty(offers);                                           // the final win's reward offers survive into Over
        var card = offers.First(o => !o.IsPack && o.Cards.Count > 0);
        int before = s.RunOf(0).Collection.Values.Sum();
        s.PickReward(0, RogueChoiceKind.Reward, card.Cards[0].Id + ":" + CardDestination.Collection);
        Assert.True(s.RunOf(0).Collection.Values.Sum() > before, "a floor-clearing win's reward is pickable in the Over phase");
    }

    // ---- G15: a story that gives a pack defers to a kind choice + destination (parity with the solo RunEventPage), granting the chosen kind's cards ----

    /// <summary>A story whose chosen option gives a PACK first offers a kind choice (StoryPackChoices) through the Reward channel; taking a kind grants exactly that kind's cards to the chosen destination,
    /// and it is a one-take per story. CONTROL: a second pack pick adds nothing — and the deferred kind-choice offer exists only because G15 defers the grant (solo's RunEventPage.Choose does the same).</summary>
    [Fact]
    public void G15_StoryPack_DefersToKindChoice_GrantsChosenKind_OneTake()
    {
        var (s, offer) = WalkToStoryPackDeferred();
        var kind = offer.PackChoices![0];
        int before = s.RunOf(0).Collection.Values.Sum();
        s.PickReward(0, RogueChoiceKind.Reward, kind.Kind + ":" + CardDestination.Collection);
        Assert.Equal(before + kind.Cards.Count, s.RunOf(0).Collection.Values.Sum());   // exactly the chosen kind's cards joined the collection
        // CONTROL: one pack per story — a second pack pick (same kind) adds nothing more.
        int after = s.RunOf(0).Collection.Values.Sum();
        s.PickReward(0, RogueChoiceKind.Reward, kind.Kind + ":" + CardDestination.Collection);
        Assert.Equal(after, s.RunOf(0).Collection.Values.Sum());
    }

    /// <summary>Walks a party of one to a question-mark whose story has a PACK choice, chooses it, and returns the session the instant the deferred kind-choice pack offer appears (skipping any story-pack
    /// whose kinds are all empty at that level, which solo grants whole-pool at once).</summary>
    private static (RogueSession S, RewardOffer Pack) WalkToStoryPackDeferred()
    {
        for (int seed = 1; seed < 9000; seed++)
        {
            var s = New1(seed);
            for (int row = 0; row < 24 && s.Phase != RoguePhase.Over; row++)
            {
                if (s.Phase == RoguePhase.Fighting) { s.ApplyFightResult(true, new Dictionary<int, int>()); continue; }
                if (s.Phase == RoguePhase.AtNode)
                {
                    if (s.ViewFor(0).Story is { } st)
                    {
                        int idx = -1;
                        for (int i = 0; i < st.Choices.Count; i++) if (st.Choices[i].Reward.Kind == StoryRewardKind.Pack) idx = i;
                        if (idx >= 0)
                        {
                            s.PickReward(0, RogueChoiceKind.Story, idx.ToString(CultureInfo.InvariantCulture));
                            if (s.ViewFor(0).Rewards.FirstOrDefault(o => o.IsPack && o.PackChoices is { Count: > 0 }) is { } offer) return (s, offer);
                        }
                    }
                    s.LeaveNode(0);
                    if (s.NodeGateReady) s.FinishNode();
                    continue;
                }
                var nodes = s.LegalNodes();
                s.MoveTo((nodes.FirstOrDefault(n => !Runs.LeadsToFight(s.RunOf(0), n)) ?? nodes[0]).Id);
            }
        }
        throw new InvalidOperationException("No run reaches a question-mark story offering a pack with a non-empty kind choice.");
    }
}
