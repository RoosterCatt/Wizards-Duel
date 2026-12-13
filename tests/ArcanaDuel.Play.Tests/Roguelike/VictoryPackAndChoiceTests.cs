using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// E3 W3 (Play rules only): U26 (the 3-way pack-kind choice for every received pack) and U29 (the victory pack is 4 cards in the level-up layout).
/// Every pool and pack is built by hand so the expected cards are worked out from the list, not read back from the code under test. Each change carries a control that would
/// be red without it.
/// <list type="bullet">
/// <item>A: <see cref="Rewards.OtherKind"/> — the seeded "other" kind is one of <see cref="Rewards.PackKinds"/> (seven schools + Enchantment + Support), never Universal, never the run's own school; deterministic.</item>
/// <item>B: <see cref="Rewards.PackChoiceKinds"/> — Universal first, then the seven schools, then the other only when it adds a kind (Enchant/Support).</item>
/// <item>C/D: <see cref="Rewards.VictoryPack"/> — LEFT a Universal-pool card, MIDDLE the highest-lane card of the kind's pool, RIGHT another of that pool, 4th a seven-schools-pool card at lane &lt;= the level; exactly 4; versions never offered; dungeon/story stay 5.</item>
/// </list>
/// </summary>
public class VictoryPackAndChoiceTests
{
    // ---- builders ----
    private static Spell Dmg(string id, string school) => new(id, id, school, 1, 1.0, new DamageEffect(10)) { Level = 1 };
    private static Spell Heal(string id, string school) => new(id, id, school, 2, 1.0, new HealEffect(100)) { Level = 1 };
    private static Spell Trap(string id, string school) => new(id, id, school, 1, 1.0, new TrapEffect(0.25)) { Level = 1 };
    private static Spell Ench(string id, string school) => new(id, id, school, 0, 1.0, new EnchantEffect { Damage = 10 }) { Level = 1 };
    private static Spell Ver(string id, string school, string versionOf) => new(id, id, school, 1, 1.0, new DamageEffect(10)) { Level = 1, VersionOf = versionOf };

    private static ContentPack Pack(params Spell[] spells) => new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), spells);
    private static Run Storm(int level) => Fx.RunOf("storm", level);

    // A hand pool file. Universal pool holds only damage cards of universal schools (sun/shadow). The seven school pools hold storm/fire/ice attacks, two enchants (death, balance),
    // two support cards (life heal, myth trap), and a spellement VERSION of st3 in the storm pool (never a reward). Lanes are chosen so every "highest lane" is unique.
    private static ContentPack File() => RunPools.Apply(Pack(
        Dmg("u1", "sun"), Dmg("u2", "shadow"), Dmg("u3", "sun"),
        Dmg("st1", "storm"), Dmg("st2", "storm"), Dmg("st3", "storm"), Ver("st3.b", "storm", "st3"),
        Dmg("fi1", "fire"), Dmg("fi2", "fire"), Dmg("ic1", "ice"),
        Ench("en1", "death"), Ench("en2", "balance"),
        Heal("su1", "life"), Trap("su2", "myth")),
        RunPools.Parse("""
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"5":["u1"],"15":["u2"],"30":["u3"]},
           "pools":{"storm":{"10":["st1"],"20":["st2"],"35":["st3","st3.b"]},"fire":{"8":["fi1"],"25":["fi2"]},"ice":{"50":["ic1"]},
                    "death":{"22":["en1"]},"balance":{"40":["en2"]},"life":{"14":["su1"]},"myth":{"28":["su2"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """)!);

    private static readonly string[] Universal = { "u1", "u2", "u3" };
    // Every card that sits in one of the seven schools' pools at lane <= 50 (the 4th slot's source).
    private static readonly string[] Seven = { "st1", "st2", "st3", "fi1", "fi2", "ic1", "en1", "en2", "su1", "su2" };

    private static string[] Ids(IReadOnlyList<Spell> cards) => cards.Select(s => s.Id).ToArray();

    // ============================================================ A: the seeded "other" kind ============================================================

    [Fact]
    public void A_OtherKind_IsAPackKind_NeverUniversal_NeverTheRunsOwnSchool_AndDeterministic()
    {
        var storm = Storm(50);
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 4000; seed++)
        {
            string other = Rewards.OtherKind(storm, seed);
            seen.Add(other);
            Assert.Contains(other, Rewards.PackKinds);                 // always a real pack kind
            Assert.NotEqual("universal", other);                        // never Universal (it is not in PackKinds)
            Assert.NotEqual("storm", other);                            // never the run's own school
        }
        // The full reachable set is exactly the eight kinds that are neither Universal nor Storm.
        Assert.Equal(new[] { "fire", "ice", "myth", "life", "death", "balance", "enchant", "support" }.Order(), seen.Order());
        // Deterministic: the same seed rolls the same kind (a reload shows the same "other").
        for (int seed = 1; seed <= 50; seed++) Assert.Equal(Rewards.OtherKind(storm, seed), Rewards.OtherKind(storm, seed));

        // CONTROL: a FIRE run excludes Fire, not Storm — so Storm becomes reachable and Fire never does. (The exclusion really follows the run's school.)
        var fireSeen = new HashSet<string>();
        for (int seed = 1; seed <= 4000; seed++) fireSeen.Add(Rewards.OtherKind(Fx.RunOf("fire", 50), seed));
        Assert.Contains("storm", fireSeen);
        Assert.DoesNotContain("fire", fireSeen);
    }

    // ============================================================ B: the kinds the choice offers ============================================================

    [Fact]
    public void B_PackChoiceKinds_IsUniversalThenTheSevenSchools_PlusTheOtherOnlyWhenItAddsAKind()
    {
        var storm = Storm(50);
        for (int seed = 1; seed <= 400; seed++)
        {
            var kinds = Rewards.PackChoiceKinds(storm, seed);
            Assert.Equal("universal", kinds[0]);                                            // Universal is always first
            Assert.Equal(Spell.SevenSchools, kinds.Skip(1).Take(7));                         // then the seven schools, in order
            string other = Rewards.OtherKind(storm, seed);
            Assert.Contains(other, kinds);                                                   // the other is always offered
            Assert.Equal(kinds.Count, kinds.Distinct().Count());                             // no kind appears twice
            if (other is "enchant" or "support")
            {
                Assert.Equal(9, kinds.Count);
                Assert.Equal(other, kinds[^1]);                                              // Enchant/Support is appended after the seven schools
            }
            else Assert.Equal(8, kinds.Count);                                               // a school "other" is already among the seven
        }
    }

    // ============================================================ C: the 4-card victory layout, a school kind ============================================================

    [Fact]
    public void C_VictoryPack_ASchoolKind_IsLeftUniversal_MiddleTopLaneOfTheSchool_RightAnotherOfIt_FourthASevenSchoolsCard()
    {
        var pack = File();
        var run = Storm(50);
        int middleTop = 0, middleNotTop = 0;
        for (int seed = 1; seed <= 600; seed++)
        {
            var cards = Rewards.VictoryPack(run, pack, "storm", seed);
            Assert.Equal(4, cards.Count);
            Assert.Contains(cards[0].Id, Universal);                            // LEFT: a Universal-pool card
            Assert.Equal("st3", cards[1].Id);                                  // MIDDLE: the highest-lane storm card (lane 35, unique)
            Assert.Contains(cards[2].Id, new[] { "st1", "st2" });              // RIGHT: another storm card, not the middle
            Assert.Contains(cards[3].Id, Seven);                               // 4th: a seven-schools-pool card
            Assert.NotEqual(cards[1].Id, cards[3].Id);                         // no card is offered twice
            Assert.NotEqual(cards[2].Id, cards[3].Id);
            Assert.True(cards[3].Level <= run.Level, $"4th lane {cards[3].Level}");
            Assert.All(cards, c => Assert.NotEqual("st3.b", c.Id));            // the spellement version is never offered
            if (cards[1].Id == "st3") middleTop++; else middleNotTop++;
        }
        // CONTROL: the middle is ALWAYS the top-lane storm card, never a lower one. (A rule that took a random storm card would put st1/st2 in the middle sometimes.)
        Assert.True(middleTop == 600 && middleNotTop == 0, $"top={middleTop} notTop={middleNotTop}");
    }

    // ============================================================ D: Universal, Enchant and Support kinds ============================================================

    [Fact]
    public void D_VictoryPack_UniversalKind_DrawsLeftMiddleRightAllFromTheUniversalPool()
    {
        var pack = File();
        var run = Storm(50);
        for (int seed = 1; seed <= 600; seed++)
        {
            var cards = Rewards.VictoryPack(run, pack, "universal", seed);
            Assert.Equal(4, cards.Count);
            Assert.Equal(Universal.Order(), cards.Take(3).Select(s => s.Id).Order());   // LEFT/MIDDLE/RIGHT are the three Universal cards, each once
            Assert.Contains(cards[3].Id, Seven);                                        // 4th is still a seven-schools card
            if (cards[0].Id != "u3") Assert.Equal("u3", cards[1].Id);                   // MIDDLE is the highest-lane Universal card not taken by LEFT (u3 is lane 30)
        }
    }

    [Fact]
    public void D_VictoryPack_EnchantAndSupportKinds_MiddleAndRightAreThatKindsCardsAcrossPools()
    {
        var pack = File();
        var run = Storm(50);
        for (int seed = 1; seed <= 400; seed++)
        {
            var ench = Rewards.VictoryPack(run, pack, "enchant", seed);
            Assert.Equal(4, ench.Count);
            Assert.Contains(ench[0].Id, Universal);
            Assert.Equal("en2", ench[1].Id);                        // MIDDLE: the highest-lane enchant (balance en2, lane 40)
            Assert.Equal("en1", ench[2].Id);                        // RIGHT: the other enchant (death en1, lane 22)
            Assert.True(ench[1].IsEnchant && ench[2].IsEnchant);
            Assert.DoesNotContain(ench[3].Id, new[] { "en1", "en2" });

            var sup = Rewards.VictoryPack(run, pack, "support", seed);
            Assert.Equal(4, sup.Count);
            Assert.Equal("su2", sup[1].Id);                         // MIDDLE: the highest-lane support (myth trap su2, lane 28)
            Assert.Equal("su1", sup[2].Id);                         // RIGHT: the other support (life heal su1, lane 14)
            Assert.All(new[] { sup[1], sup[2] }, s => Assert.False(s.IsEnchant));
            Assert.All(new[] { sup[1], sup[2] }, s => Assert.DoesNotContain(s.AllEffects, e => e is DamageEffect or DotEffect));
        }
    }

    // ============================================================ E: sizes, determinism, dungeon/story unchanged ============================================================

    [Fact]
    public void E_VictoryPackIsFour_DungeonAndStoryPackOfKindStillFive_AndBothDeterministic()
    {
        var pack = File();
        var run = Storm(50);
        foreach (string kind in new[] { "universal", "storm", "fire", "enchant", "support" })
        {
            Assert.Equal(Rewards.VictoryPackSize, Rewards.VictoryPack(run, pack, kind, 7).Count);           // 4 for a victory pack
            Assert.Equal(Rewards.PackSize, Rewards.PackOfKind(run, pack, kind, 7).Count);                    // 5 for the dungeon/story pack of the same kind (unchanged)
            Assert.Equal(Ids(Rewards.VictoryPack(run, pack, kind, 7)), Ids(Rewards.VictoryPack(run, pack, kind, 7)));   // a reload rolls the same victory pack
        }
        Assert.Equal(4, Rewards.VictoryPackSize);
        Assert.Equal(5, Rewards.PackSize);
        // CONTROL: a different seed rolls a different victory pack (at least the LEFT or 4th slot moves).
        Assert.NotEqual(Ids(Rewards.VictoryPack(run, pack, "storm", 7)), Ids(Rewards.VictoryPack(run, pack, "storm", 9999)));
    }

    // ============================================================ F: the real card file, with and without a pool file ============================================================

    [Fact]
    public void G_RunRewardsFor_WhenAPackDrops_IsAThreeWayChoice_EachKindGivingUpToFourCards()
    {
        // The victory reward, when Rewards.PackDrops says a pack drops, is a choice (RewardOffer.PackChoices) — not a flat pack. Each option gives the 4-card victory layout.
        var pack = SampleContent.StarterPack;
        bool found = false;
        for (int level = 100; level <= 180 && !found; level += 5)
            for (int seed = 1; seed <= 300 && !found; seed++)
            {
                var run = Fx.RunOf("storm", level, seed: seed);
                var node = Fx.Node(level, EventKind.Duel, 7);
                if (!Rewards.PackDrops(run, RunSeeds.For(run.Seed, run.Arc, node.Id, "reward"))) continue;
                found = true;
                var offer = RunRewards.For(node, new StepResult(run, RunOver: false, OffersReward: true), pack)[0];
                Assert.True(offer.IsPack);
                Assert.Empty(offer.Cards);                                                  // nothing until a kind is chosen
                Assert.NotNull(offer.PackChoices);
                Assert.Contains(offer.PackChoices!, o => o.IsUniversal);                     // Universal
                Assert.True(offer.PackChoices!.Count(o => o.IsSchool) >= 1);                 // a school of your choice
                Assert.Equal(Rewards.OtherKind(run, RunSeeds.For(run.Seed, run.Arc, node.Id, "pack-other")), offer.OtherKind);
                Assert.All(offer.PackChoices!, o => Assert.InRange(o.Cards.Count, 1, Rewards.VictoryPackSize));
            }
        Assert.True(found, "no pack drop found in the scanned levels/seeds");
    }

    [Fact]
    public void F_RealFile_VictoryPack_HoldsFourCards_InTheLayout_WithAndWithoutAPoolFile()
    {
        var noFile = SampleContent.StarterPack;      // no pool file: Universal = the build-time snapshot, kinds by school/own-level
        int looked = 0;
        foreach (int level in new[] { 50, 100, 180 })
            foreach (string school in Spell.SevenSchools)
                for (int seed = 1; seed <= 6; seed++)
                {
                    var run = Fx.RunOf(school, level, seed: seed);
                    var cards = Rewards.VictoryPack(run, noFile, school, seed);
                    Assert.InRange(cards.Count, 1, 4);                                   // up to four; never more
                    looked += cards.Count;
                    foreach (var c in cards)
                    {
                        Assert.True(c.GoesInDecks && !c.ItemOnly && c.VersionOf is null, c.Id);
                        Assert.InRange(c.Level!.Value, 1, level);                        // never above the level
                    }
                    if (cards.Count >= 1) Assert.Contains(cards[0].Id, SampleContent.UniversalPoolIds);          // LEFT is a Universal-snapshot card
                    if (cards.Count >= 2) Assert.Equal(school, cards[1].SchoolId);                               // MIDDLE is an own-school card (the chosen school kind)
                    if (cards.Count >= 4) Assert.Contains(cards[3].SchoolId, Spell.SevenSchools);                // 4th is a seven-schools card
                }
        Assert.True(looked > 0);
    }
}
