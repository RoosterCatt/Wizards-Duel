using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [F3] The co-op roguelike MUST-FIX items (MF1 stable reward list, MF2 the fight/choice ordering gate, MF3 sell scope = solo) and the finished Play arms (G9 campfire Rest/Strengthen,
/// G19 equip-on-take), plus the deck-edit round-trip + legality (MF4). These drive <see cref="RogueSession"/> DIRECTLY (no sockets), so the order of a fight step vs a per-player choice, and
/// the exact run state after each, are deterministic and hand-worked. For MF2 two sessions stand in for two computers applying the SAME relayed choices in DIFFERENT orders; they must converge.
/// Every test names its control. A party of one is byte-identical to solo (RunCoop), so these exercise the solo maths through the co-op session.
/// </summary>
public sealed class RogueF3SessionTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static RogueSession New1(int seed) =>
        RogueSession.StartCoop(1, seed, Pack, new[] { (0, "Solo", (string?)"fire") });

    /// <summary>Takes the party from the start to a won row-1 fight (always a Duel), leaving the session at Choosing with the fight node finished. <paramref name="ends"/> is each player's end health (empty = survived full).</summary>
    private static int WinRow1(RogueSession s, IReadOnlyDictionary<int, int>? ends = null)
    {
        int node = s.LegalNodes()[0].Id;
        Assert.Equal(EventKind.Duel, s.LegalNodes()[0].Kind);
        s.GoInto(node);
        Assert.Equal(RoguePhase.Fighting, s.Phase);
        s.EndFight(true, ends ?? new Dictionary<int, int>());
        return node;
    }

    /// <summary>A seed whose row-1 win offers player 0 at least <paramref name="offers"/> single-card reward offers (a card reward plus level-ups), with that session already at the offers. Searches like the node tests do.</summary>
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

    /// <summary>A session won through row 1 and moved onto a row-2 non-fight node (direct, or a question-mark that rolled one) that satisfies <paramref name="ok"/> (Phase AtNode). Searched by seed,
    /// rebuilt fresh per candidate so the deterministic move is clean. <paramref name="what"/> names what it is looking for, for the failure message.</summary>
    private static (RogueSession S, MapNode Node) AtRow2(Func<RogueSession, bool> ok, string what, IReadOnlyDictionary<int, int>? ends = null)
    {
        for (int seed = 1; seed < 9000; seed++)
        {
            var scout = New1(seed);
            WinRow1(scout, ends);
            if (scout.Phase != RoguePhase.Choosing) continue;
            foreach (var node in scout.LegalNodes().Where(n => !Runs.LeadsToFight(scout.RunOf(0), n)))
            {
                var s = New1(seed);
                WinRow1(s, ends);
                s.GoInto(node.Id);
                if (s.Phase == RoguePhase.AtNode && ok(s)) return (s, node);
            }
        }
        throw new InvalidOperationException($"No seed reaches a row-2 node that is {what}.");
    }

    /// <summary>Walks a party of one deep into the run (winning every fight with survivors, preferring non-fight nodes so it lands on events, leaving each after), and returns the session the
    /// instant it is AT a non-fight node that satisfies <paramref name="ok"/>. Deterministic (seed-driven, no clock). <paramref name="what"/> names the target for the failure message.</summary>
    private static RogueSession Reach(Func<RogueSession, bool> ok, string what)
    {
        for (int seed = 1; seed < 4000; seed++)
        {
            var s = New1(seed);
            for (int row = 0; row < 18 && s.Phase != RoguePhase.Over; row++)
            {
                if (s.Phase == RoguePhase.Fighting) { s.EndFight(true, new Dictionary<int, int>()); continue; }
                if (s.Phase == RoguePhase.AtNode)
                {
                    if (ok(s)) return s;
                    s.LeaveNode(0);
                    if (s.NodeGateReady) s.FinishNode();
                    continue;
                }
                if (s.Phase == RoguePhase.Choosing)
                {
                    var nodes = s.LegalNodes();
                    var pick = nodes.FirstOrDefault(n => !Runs.LeadsToFight(s.RunOf(0), n)) ?? nodes[0];
                    s.GoInto(pick.Id);
                }
            }
        }
        throw new InvalidOperationException($"No run reaches a node that is {what}.");
    }

    // ---- MF1: the reward offer list stays STABLE; the screen's index walk reaches every offer ----

    /// <summary>With 2+ single-card reward offers, picking them in order lands EVERY one, and the offer list keeps its length and order throughout (the screen walks it by index). A second pick of an
    /// already-taken offer adds nothing. CONTROL: after the first pick the list still has the same Count and the same card at index 1 — the pre-fix code removed the taken offer, which would shrink the
    /// list and shift index 1, making a screen skip the later offer (see the measured control run in the report).</summary>
    [Fact]
    public void MF1_RewardOfferList_StaysStable_EveryOfferLands_SecondTakeNoops()
    {
        var s = WithRewardOffers(2);
        var offers = s.ViewFor(0).Rewards;                                   // the full stable list (row-1 win: a base reward + the level-up offers)
        int count = offers.Count;
        // The offer sitting at index 1 now, identified by its own fields (offers may repeat a card id, so compare ForLevel + the id).
        (int? Lvl, string Id) idx1 = (offers[1].ForLevel, offers[1].Cards[0].Id);
        int totalBefore = s.RunOf(0).Collection.Values.Sum();

        // Pick the card of the offer at index 0.
        s.PickReward(0, RogueChoiceKind.Reward, offers[0].Cards[0].Id);
        // CONTROL (the fix): the list did NOT shrink or shift — index 1 still holds the SAME offer. The pre-fix code REMOVED the taken offer, so Count would drop to count-1 and the old index-2
        // offer would slide into index 1 (its ForLevel differs), which is exactly what made the index-walking screen skip the later offer.
        Assert.Equal(count, s.ViewFor(0).Rewards.Count);
        Assert.Equal(idx1, (s.ViewFor(0).Rewards[1].ForLevel, s.ViewFor(0).Rewards[1].Cards[0].Id));

        // Every offer is takeable in index order: picking each one's card in turn gains exactly one card per offer (robust to repeated card ids — TakeOfferedCard consumes the first untaken offer of that id).
        for (int i = 1; i < count; i++) s.PickReward(0, RogueChoiceKind.Reward, s.ViewFor(0).Rewards[i].Cards[0].Id);
        Assert.Equal(totalBefore + count, s.RunOf(0).Collection.Values.Sum());

        // One-take guard: every offer is now taken, so re-picking any offer's card adds nothing more.
        int after = s.RunOf(0).Collection.Values.Sum();
        s.PickReward(0, RogueChoiceKind.Reward, offers[0].Cards[0].Id);
        Assert.Equal(after, s.RunOf(0).Collection.Values.Sum());
    }

    // ---- MF2: a run-changing choice relayed while this computer is still Fighting is queued, then replayed after the fight step, so two computers converge ----

    /// <summary>Two sessions stand in for two computers. Computer A ends its fight THEN picks a reward card (the host order). Computer B receives the SAME pick while still Fighting — it is queued and
    /// replayed the instant B's fight step ends. Both end with the card gained, so they converge. CONTROL: with the queue gate removed, B's pick arrives before its offers exist and is DROPPED, so the
    /// card never lands on B — the two computers diverge (the "unchanged while Fighting" assertion below fails; see the measured control run in the report).</summary>
    [Fact]
    public void MF2_ChoiceRelayedDuringFight_IsQueued_ThenReplayed_TwoComputersConverge()
    {
        // Find a seed whose row-1 win offers a card (use computer A to read the offered id deterministically).
        var sA = WithRewardOffers(1);
        int seed = sA.Seed;
        string card = sA.ViewFor(0).Rewards.First(o => !o.IsPack && o.Cards.Count > 0).Cards[0].Id;
        sA.PickReward(0, RogueChoiceKind.Reward, card);                      // host order: fight step already done, then pick
        Assert.True(sA.RunOf(0).NewCardIds.Contains(card), "A gained the card");

        // Computer B: the pick is relayed while B is STILL in its own copy of the fight.
        var sB = New1(seed);
        int node = sB.LegalNodes()[0].Id;
        sB.GoInto(node);
        Assert.Equal(RoguePhase.Fighting, sB.Phase);
        sB.PickReward(0, RogueChoiceKind.Reward, card);                      // arrives during Fighting → queued
        // CONTROL: the choice has NOT taken effect yet (it is queued). Without the gate it would try to apply now, find no offers, and be dropped for good.
        Assert.False(sB.RunOf(0).NewCardIds.Contains(card), "B has not applied the queued pick during the fight");

        sB.EndFight(true, new Dictionary<int, int>());              // B's fight ends → the queue drains
        Assert.True(sB.RunOf(0).NewCardIds.Contains(card), "B gained the card once its fight step finished");

        // Converged: both computers hold the same owned count of the card.
        Assert.Equal(sA.RunOf(0).Collection.GetValueOrDefault(card), sB.RunOf(0).Collection.GetValueOrDefault(card));
    }

    // ---- MF3: sell scope matches solo (spells at the bazaar only, and only a free copy; gear at the bazaar) ----

    /// <summary>Selling a SPELL is allowed only at a bazaar and only when a copy is free (not locked in the deck), exactly as solo (RunEventPage.Sell). Selling GEAR is allowed at a bazaar.
    /// CONTROL: the same sell away from the bazaar changes nothing, and a spell with no free copy is refused even at the bazaar.</summary>
    [Fact]
    public void MF3_SellScope_MatchesSolo_SpellBazaarAndFreeCopyOnly_GearBazaar()
    {
        var s = Reach(x => x.ViewFor(0).NodeKind == EventKind.Bazaar && x.ViewFor(0).Shop!.Gear.Distinct().Count() >= 2, "a bazaar stocking 2+ gear");
        var deck = s.RunOf(0).Deck!;
        var inDeck = deck.Cards.Select(c => c.SpellId).Concat(deck.SideCards.Select(c => c.SpellId)).ToHashSet();
        var spell = Pack.Spells.First(sp => sp.Level is not null && sp.SchoolId == "fire" && sp.VersionOf is null && !inDeck.Contains(sp.Id));
        s.GiveGoldForTest(0, 1_000_000);

        // SPELL with no free copy yet → refused even at the bazaar (matches solo's FreeCopies guard).
        long goldBefore = s.RunOf(0).Gold;
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarSellSpell + "Collection:" + spell.Id);
        Assert.Equal(goldBefore, s.RunOf(0).Gold);                          // CONTROL: no free copy → nothing sold

        // Give a free copy → selling at the bazaar works.
        s.GiveCardsForTest(0, spell.Id, 1);
        int owned = s.RunOf(0).Collection.GetValueOrDefault(spell.Id);
        goldBefore = s.RunOf(0).Gold;
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarSellSpell + "Collection:" + spell.Id);
        Assert.Equal(owned - 1, s.RunOf(0).Collection.GetValueOrDefault(spell.Id));   // one copy sold
        Assert.True(s.RunOf(0).Gold > goldBefore, "gold rose from the spell sale");

        // GEAR: buy two distinct pieces off the shelf (into the bag), sell one AT the bazaar, carry the other out.
        var gear = s.ViewFor(0).Shop!.Gear.Distinct().Take(2).ToArray();
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarBuyGear + gear[0]);
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarBuyGear + gear[1]);
        Assert.Contains(gear[0], s.RunOf(0).GearBag);
        Assert.Contains(gear[1], s.RunOf(0).GearBag);
        goldBefore = s.RunOf(0).Gold;
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + gear[0]);
        Assert.DoesNotContain(gear[0], s.RunOf(0).GearBag);                 // gear sold at the bazaar
        Assert.True(s.RunOf(0).Gold > goldBefore, "gold rose from the gear sale");

        // Leave the bazaar (party of one → the gate advances) and try to sell away from it.
        s.GiveCardsForTest(0, spell.Id, 1);
        s.LeaveNode(0);
        Assert.True(s.NodeGateReady);
        s.FinishNode();
        Assert.Equal(RoguePhase.Choosing, s.Phase);                         // away from the bazaar now
        int ownedAway = s.RunOf(0).Collection.GetValueOrDefault(spell.Id);
        long goldAway = s.RunOf(0).Gold;
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarSellSpell + "Collection:" + spell.Id);   // a free copy exists, but not at a bazaar → gated off
        Assert.Equal(ownedAway, s.RunOf(0).Collection.GetValueOrDefault(spell.Id));   // CONTROL: no spell sell away from a bazaar (even with a free copy)
        Assert.Equal(goldAway, s.RunOf(0).Gold);
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + gear[1]);     // [user 2026-12-21, N-q57] gear is sold from the backpack anywhere, as in a solo run
        Assert.DoesNotContain(gear[1], s.RunOf(0).GearBag);
        Assert.True(s.RunOf(0).Gold > goldAway);
    }

    // ---- MF4: the deck edit round-trips byte-stable and only a legal deck for the run is applied ----

    /// <summary>EncodeDeck/DecodeDeck round-trip byte-stable (re-encoding the decoded deck gives the same JSON). A LEGAL deck of the run's school within its limits is applied; an illegal one (wrong
    /// school, over copies, over size, unknown card id, garbage string) changes nothing. CONTROL: the legal deck IS applied, so each refusal is a real rejection, not a no-op path.</summary>
    [Fact]
    public void MF4_DeckEdit_RoundTripsByteStable_AndOnlyLegalDeckApplies()
    {
        var s = New1(1);
        var run = s.RunOf(0);
        Assert.True(run.Deck is not null, "the run starts with a deck");
        var legal = run.Deck! with { Cards = run.Deck!.Cards.Skip(1).ToArray() };   // drop one card: still a legal fire deck

        // Round-trip byte-stable.
        string json = RogueSession.EncodeDeck(legal);
        var back = RogueSession.DecodeDeck(json);
        Assert.NotNull(back);
        Assert.Equal(json, RogueSession.EncodeDeck(back!));                  // re-encode is identical → byte-stable

        // A legal deck is applied (CONTROL for every refusal below).
        s.PickReward(0, RogueChoiceKind.Deck, json);
        Assert.Equal(legal.Cards.Count, s.RunOf(0).Deck!.Cards.Count);

        void Rejected(string payload, string why)
        {
            var reset = New1(1);
            var before = reset.RunOf(0).Deck;
            reset.PickReward(0, RogueChoiceKind.Deck, payload);
            Assert.Equal(before, reset.RunOf(0).Deck);                      // unchanged: the illegal deck was refused ({why})
        }

        var fireCard = Pack.Spells.First(sp => sp.Level is not null && sp.SchoolId == "fire" && sp.VersionOf is null).Id;
        Rejected(RogueSession.EncodeDeck(legal with { School = "ice" }), "wrong school");
        Rejected(RogueSession.EncodeDeck(new Deck("x", "Over", "fire", new[] { new DeckCard(fireCard, 99) })), "over copies");
        var many = Pack.Spells.Where(sp => sp.Level is not null).Select(sp => sp.Id).Distinct().Take(61).Select(id => new DeckCard(id, 1)).ToArray();
        Rejected(RogueSession.EncodeDeck(new Deck("x", "Big", "fire", many)), "over size");
        Rejected(RogueSession.EncodeDeck(new Deck("x", "Bad", "fire", new[] { new DeckCard("no.such.card", 1) })), "unknown card id");
        Rejected("not json {{{", "garbage string");
    }

    /// <summary>[playtest 0.8.4.4, bug 1] Clear and an edit of the deck online lose no card: what leaves the deck is owned in the collection, as in a solo run (<see cref="Runs.WithDeck"/>).
    /// CONTROL: the start deck's cards are NOT in the collection before, so a session that only swaps the deck loses them.</summary>
    [Fact]
    public void DeckEditOnline_PutsTheOldCardsInTheCollection_AsSolo()
    {
        var s = New1(1);
        var before = s.RunOf(0);
        var held = before.Deck!;
        Assert.Contains(held.Cards, c => before.Collection.GetValueOrDefault(c.SpellId) < c.Copies);

        var solo = Runs.WithDeck(before, DeckRules.Clear(held));
        s.PickReward(0, RogueChoiceKind.Deck, RogueSession.EncodeDeck(DeckRules.Clear(held)));

        Assert.Empty(s.RunOf(0).Deck!.Cards);
        Assert.Equal(solo.Collection.OrderBy(c => c.Key), s.RunOf(0).Collection.OrderBy(c => c.Key));
        Assert.All(held.Cards.Concat(held.SideCards), c => Assert.True(s.RunOf(0).Collection.GetValueOrDefault(c.SpellId) >= c.Copies, c.SpellId));

        // The cards can go back in, and that makes no extra copy.
        s.PickReward(0, RogueChoiceKind.Deck, RogueSession.EncodeDeck(held));
        Assert.Equal(held.Cards, s.RunOf(0).Deck!.Cards);
        Assert.Equal(solo.Collection.OrderBy(c => c.Key), s.RunOf(0).Collection.OrderBy(c => c.Key));
    }

    // ---- G9: a campfire offers Rest OR Strengthen; arrival no longer auto-rests ----

    /// <summary>At a campfire the player chooses Rest (heals) or Strengthen (XP, maybe a level-up card offer); arrival does NOT auto-apply anything. CONTROL: on arrival a hurt wizard is STILL hurt (the
    /// old code auto-rested on arrival); Rest raises health but not XP, Strengthen raises XP but not health — the two arms are distinct.</summary>
    [Fact]
    public void G9_Campfire_RestOrStrengthen_NoAutoRestOnArrival()
    {
        var hurt = new Dictionary<int, int> { { 0, 5 } };                   // carry low health out of the won fight

        var (sr, _) = AtRow2(x => x.ViewFor(0).NodeKind == EventKind.Campfire, "a campfire", hurt);
        int arrivalHp = sr.RunOf(0).Health;
        Assert.True(arrivalHp <= 5, "CONTROL: arrival did NOT auto-rest (still hurt)");      // the G9 behaviour change
        long xpBefore = sr.RunOf(0).Xp;
        sr.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.CampfireRest);
        Assert.True(sr.RunOf(0).Health > arrivalHp, "Rest healed");
        Assert.Equal(xpBefore, sr.RunOf(0).Xp);                            // Rest gives no XP

        var (ss, _) = AtRow2(x => x.ViewFor(0).NodeKind == EventKind.Campfire, "a campfire", hurt);
        int hpBefore = ss.RunOf(0).Health;
        long ssXpBefore = ss.RunOf(0).Xp;
        ss.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.CampfireStrengthen);
        Assert.True(ss.RunOf(0).Xp > ssXpBefore, "Strengthen gained XP");
        Assert.Equal(hpBefore, ss.RunOf(0).Health);                        // Strengthen does not heal

        // A second campfire choice does nothing (one choice per player).
        long afterXp = ss.RunOf(0).Xp;
        ss.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.CampfireRest);
        Assert.Equal(afterXp, ss.RunOf(0).Xp);
        Assert.Equal(hpBefore, ss.RunOf(0).Health);                        // still not healed: the choice was already made
    }

    // ---- G19: take a reward gear piece AND equip it in one travelling choice ----

    /// <summary>A chest gear piece can be taken to the bag (bare id) or taken-and-equipped in one choice ("takeon:" prefix), and the G17 one-take guard still holds. CONTROL: the bare take leaves the
    /// piece in the bag (not worn); the take-equip wears it; a second take-equip of the same piece adds nothing.</summary>
    [Fact]
    public void G19_TakeEquip_WearsInOneChoice_TakeToBagDoesNot_OneTakeGuardHolds()
    {
        // A wearable offered piece for the take-equip arm.
        var se = Reach(x => x.ViewFor(0).Chest is not null, "a chest");
        string wear = se.ViewFor(0).Chest!.GearPicks.First(id => RunGear.WearsOnGain(se.RunOf(0), Pack, id));
        se.PickReward(0, RogueChoiceKind.Gear, RogueSession.GearTakeEquip + wear);
        Assert.Contains(wear, se.RunOf(0).GearWorn);                        // equipped on take
        Assert.DoesNotContain(wear, se.RunOf(0).GearBag);

        // CONTROL: the bare take of the SAME offered piece goes to the bag, not worn.
        var sb = Reach(x => x.ViewFor(0).Chest is not null, "a chest");
        string same = sb.ViewFor(0).Chest!.GearPicks.First(id => RunGear.WearsOnGain(sb.RunOf(0), Pack, id));
        sb.PickReward(0, RogueChoiceKind.Gear, same);
        Assert.Contains(same, sb.RunOf(0).GearBag);
        Assert.DoesNotContain(same, sb.RunOf(0).GearWorn);

        // The one-take guard: a second take-equip of the same chest piece adds nothing.
        int wornBefore = se.RunOf(0).GearWorn.Count, bagBefore = se.RunOf(0).GearBag.Count;
        se.PickReward(0, RogueChoiceKind.Gear, RogueSession.GearTakeEquip + wear);
        Assert.Equal(wornBefore, se.RunOf(0).GearWorn.Count);
        Assert.Equal(bagBefore, se.RunOf(0).GearBag.Count);
    }

    /// <summary>0.8.4.4: a cleared dungeon gives one piece of each of its two lists, whatever is taken first, and no third. (A piece in both lists made the screen call both taken.)</summary>
    [Fact]
    public void ADungeonPrize_GivesOnePieceOfEachList_AndNoPieceIsInBoth()
    {
        var s = Reach(x => x.ViewFor(0).DungeonPrize is { } p && p.GearPicks.All(l => l.Count == RunEvents.DungeonGearChoices), "a cleared dungeon prize with gear");
        var lists = s.ViewFor(0).DungeonPrize!.GearPicks;
        Assert.Empty(lists[0].Intersect(lists[1]));
        var bag = s.RunOf(0).GearBag;
        s.PickReward(0, RogueChoiceKind.Gear, lists[1][0]);
        s.PickReward(0, RogueChoiceKind.Gear, lists[0][2]);
        s.PickReward(0, RogueChoiceKind.Gear, lists[0][1]);                  // a second piece of the first list: refused
        Assert.Equal(bag.Append(lists[1][0]).Append(lists[0][2]), s.RunOf(0).GearBag);
    }

    // ---- G17: the dungeon-prize pack is a ONE-take (as solo); a doubled/forged pack pick adds nothing ----

    /// <summary>At a cleared dungeon's prize, taking a pack kind gains the school spell + that kind's cards ONCE. A second pack pick — the same kind, or a different offered kind — adds nothing more
    /// (one pack per prize, as solo). CONTROL: without the one-take guard (<c>_tookPrizePack</c>), the second pick calls <c>GainCards</c> again and the collection grows a second time — the
    /// "unchanged after the second pick" assertion fails. I saw it fail with the guard removed.</summary>
    [Fact]
    public void G17_DungeonPrizePack_IsOneTake_SecondPickAddsNothing()
    {
        var s = Reach(x => x.ViewFor(0).DungeonPrize is not null, "a cleared dungeon prize");
        var prize = s.ViewFor(0).DungeonPrize!;
        Assert.NotEmpty(prize.Packs);
        string kind = prize.Packs[0].Kind;
        int before = s.RunOf(0).Collection.Values.Sum();

        s.PickReward(0, RogueChoiceKind.Reward, kind);                       // first take: the pack lands
        int afterOne = s.RunOf(0).Collection.Values.Sum();
        Assert.True(afterOne > before, "the first pack take gained cards");

        s.PickReward(0, RogueChoiceKind.Reward, kind);                       // same kind again: nothing more
        Assert.Equal(afterOne, s.RunOf(0).Collection.Values.Sum());

        if (prize.Packs.Count > 1)                                           // a different offered kind: still nothing more (one pack per prize)
        {
            s.PickReward(0, RogueChoiceKind.Reward, prize.Packs[1].Kind);
            Assert.Equal(afterOne, s.RunOf(0).Collection.Values.Sum());
        }
    }
}
