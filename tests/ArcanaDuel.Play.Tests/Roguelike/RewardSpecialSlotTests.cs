using System.Security.Cryptography;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>P1 note 12 (user 2026-12-09): of the up-to-3 single cards of a win or level-up pick, one is a support or enchantment card. The expected values are worked out by hand from
/// small packs (<see cref="Spec"/>: the three card pools are apart, so every share can be counted) and from the real card file; the roll order is not read back from the code.</summary>
public class RewardSpecialSlotTests
{
    private static Spell Attack(string id, int level) => Fx.S(id, "storm", level);
    private static Spell Heal(string id, string school, int level, int pips = 2) => new(id, id, school, pips, 1.0, new HealEffect(100)) { Level = level };
    private static Spell Charm(string id, string school, int level, SpellEffect effect, int pips) => new(id, id, school, pips, 1.0, effect) { Level = level };
    private static Spell Enchant(string id, int level) => new(id, id, "sun", 0, 1.0, new EnchantEffect { Damage = 10 }) { Level = level };

    private static ContentPack PackOf(params Spell[] spells) => new("test", "test", ContentPack.OriginalAuthored, Array.Empty<School>(), spells);

    /// <summary>A storm wizard's cards: 10 attacks, 4 heals and a fire-only shield of its own school (5 support cards), 4 universal charms of the astral and shadow schools (apart from the own ones),
    /// a 3-pip trap (a support card, no charm: too dear), and 2 enchantments of level 20.</summary>
    private static ContentPack Spec(bool charms = true, bool own = true, bool enchants = true)
    {
        var s = new List<Spell>();
        for (int i = 1; i <= 10; i++) s.Add(Attack($"storm.atk{i}", 5));
        if (own)
        {
            for (int i = 1; i <= 4; i++) s.Add(Heal($"storm.heal{i}", "storm", 5));
            s.Add(Charm("storm.fire-ward", "storm", 5, new ShieldEffect(0.3, new[] { "fire" }), 0));   // own school, but a shield for one school: no universal charm
        }
        if (charms)
        {
            s.Add(Charm("sun.trap", "sun", 5, new TrapEffect(0.25), 0));
            s.Add(Charm("shadow.edge", "shadow", 5, new BladeEffect(0.3), 1));
            s.Add(Charm("star.shield", "star", 5, new ShieldEffect(0.3), 0));
            s.Add(Charm("star.weak", "star", 5, new WeaknessEffect(0.2), 1));
        }
        s.Add(Charm("sun.heavy-trap", "sun", 5, new TrapEffect(0.5), 3));
        if (enchants) { s.Add(Enchant("sun.ench1", 20)); s.Add(Enchant("sun.ench2", 20)); }
        return PackOf(s.ToArray());
    }

    private static Run Storm(int level, int seed = 77) => Fx.RunOf("storm", level, seed: seed);

    private static readonly string[] Charms = { "sun.trap", "shadow.edge", "star.shield", "star.weak" };
    private static readonly string[] OwnSupport = { "storm.heal1", "storm.heal2", "storm.heal3", "storm.heal4", "storm.fire-ward" };

    // ---- the slot: the shares ----

    [Fact]
    public void WithEnchantmentsEligible_TheSpecialSlot_IsHalfEnchantment_AndOfTheRestEightyTwentyOwnSchoolAndUniversal()
    {
        var pack = Spec();
        const int n = 6000;
        int enchant = 0, own = 0, charm = 0;
        for (int seed = 1; seed <= n; seed++)
        {
            var special = Rewards.SpecialCard(Storm(60), pack, seed)!;
            if (special.IsEnchant) enchant++;
            else if (OwnSupport.Contains(special.Id)) own++;
            else { Assert.Contains(special.Id, Charms); charm++; }          // the other way out of the support slot is a universal charm and nothing else
        }
        Assert.Equal(n, enchant + own + charm);
        Assert.InRange(enchant / (double)n, 0.47, 0.53);                     // 50% enchantment (measured value in the handoff)
        Assert.InRange(own / (double)(own + charm), 0.77, 0.83);             // 80% of the support cards are of the own school
        Assert.InRange(charm / (double)(own + charm), 0.17, 0.23);           // and 20% universal
        // CONTROL: the shares are what the code rolls, not what the pools' sizes would give (5 own + 4 charms + 2 enchantments, a card each, would be 18% enchantments, 45% own, 36% charms).
        Assert.NotInRange(enchant / (double)n, 0.10, 0.25);
        Assert.NotInRange(charm / (double)n, 0.30, 0.40);
    }

    [Fact]
    public void WithNoEnchantmentEligible_TheSpecialSlot_IsAlwaysASupportCard_EightyTwentyAsWell()
    {
        var pack = Spec();
        int own = 0, charm = 0;
        for (int seed = 1; seed <= 4000; seed++)
        {
            var special = Rewards.SpecialCard(Storm(19), pack, seed)!;          // the enchantments are level 20
            Assert.False(special.IsEnchant);
            Assert.True(Rewards.InPackKind(special, Rewards.SupportKind), special.Id);
            if (OwnSupport.Contains(special.Id)) own++; else { Assert.Contains(special.Id, Charms); charm++; }
        }
        Assert.InRange(own / 4000.0, 0.77, 0.83);
        // CONTROL: at level 20 the enchantments are eligible and show up.
        Assert.Contains(Enumerable.Range(1, 200), seed => Rewards.SpecialCard(Storm(20), pack, seed)!.IsEnchant);
    }

    [Fact]
    public void TheUniversalSlot_NeverHoldsACardOfTwoPipsOrMore_OrOneForASingleSchool()
    {
        var pack = Spec();
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 3000; seed++)
        {
            var special = Rewards.SpecialCard(Storm(19), pack, seed)!;
            seen.Add(special.Id);
        }
        // Every card of the pool of 11 is the answer sometimes... except the 3-pip trap (support, but no charm and not of the wizard's school).
        Assert.Equal(Charms.Concat(OwnSupport).Order(), seen.Order());
        Assert.DoesNotContain("sun.heavy-trap", seen);
        Assert.DoesNotContain(seen, id => id.StartsWith("storm.atk"));
    }

    // ---- the slot is in the pick, once, and the other two are drawn as before ----

    [Fact]
    public void ThePick_HoldsTheSpecialCardOnce_ThreeDistinctEligibleCards_AtAnyPlace()
    {
        var pack = Spec();
        var run = Storm(60);
        var eligible = Rewards.Eligible(pack, "storm", 60).Select(s => s.Id).ToHashSet();
        var places = new HashSet<int>();
        for (int seed = 1; seed <= 600; seed++)
        {
            var pick = Rewards.CardPick(run, pack, seed);
            var special = Rewards.SpecialCard(run, pack, seed)!;
            Assert.Equal(3, pick.Count);
            Assert.Equal(3, pick.Select(s => s.Id).Distinct().Count());
            Assert.All(pick, s => Assert.Contains(s.Id, eligible));
            Assert.Equal(1, pick.Count(s => ReferenceEquals(s, special)));
            places.Add(pick.ToList().FindIndex(s => ReferenceEquals(s, special)));
        }
        Assert.Equal(new[] { 0, 1, 2 }, places.Order());                     // not always the first one: no tell
    }

    [Fact]
    public void ThePickIsDeterministic_AReloadGivesTheSameThreeCards_AndASeedChangesThem()
    {
        var pack = Spec();
        var a = Storm(60);
        var b = Storm(60);                                                    // built apart, as a reload builds it
        for (int seed = 1; seed <= 200; seed++)
            Assert.Equal(Fx.Ids(Rewards.CardPick(a, pack, seed)), Fx.Ids(Rewards.CardPick(b, pack, seed)));
        Assert.True(Enumerable.Range(1, 40).Select(seed => string.Join(",", Fx.Ids(Rewards.CardPick(a, pack, seed)))).Distinct().Count() > 20);   // CONTROL
    }

    // ---- the real card file: property over 1000 seeds ----

    [Theory]
    [InlineData(10)] [InlineData(50)] [InlineData(180)]
    public void RealCards_TheSpecialSlotIsASupportOrEnchantment_ForEverySchool_Over1000Seeds(int level)
    {
        var pack = SampleContent.StarterPack;
        int enchantOffers = 0;
        foreach (string school in DuelSetup.Schools)
        {
            var run = Fx.RunOf(school, level);
            var eligible = Rewards.Eligible(pack, school, level);
            Assert.Contains(eligible, s => Rewards.InPackKind(s, Rewards.SupportKind));      // the premise: a support card is to be had
            for (int seed = 1; seed <= 1000; seed++)
            {
                var pick = Rewards.CardPick(run, pack, seed);
                var special = Rewards.SpecialCard(run, pack, seed)!;
                Assert.Equal(3, pick.Count);
                Assert.Equal(3, pick.Select(s => s.Id).Distinct().Count());
                Assert.Contains(special, pick);
                Assert.True(special.IsEnchant || Rewards.InPackKind(special, Rewards.SupportKind), $"{school} {level} {seed} {special.Id}");
                Assert.All(pick, s => Assert.True(s.Level >= 1 && s.Level <= level));          // never above the level
                Assert.All(pick, s => Assert.True(string.Equals(s.SchoolId, school, StringComparison.OrdinalIgnoreCase) || !Spell.SevenSchools.Contains(s.SchoolId)));   // own school or universal
                if (special.IsEnchant) enchantOffers++;
            }
        }
        // The enchantments are eligible from their lane. E7 (U24): the sun enchants now sit in lanes 5 to 45 (was all level 50 and up), so half of the special slots at 50 and 180 as before, and at level 10
        // only Reading Glasses (lane 5) is eligible: the special slot rolls "enchantment" on the same first roll for every school, so MEASURED exactly 3500 of the 7000 slots (was 0 when none was below 50).
        if (level >= 50) Assert.InRange(enchantOffers / 7000.0, 0.45, 0.55); else Assert.Equal(3500, enchantOffers);
    }

    [Fact]
    public void RealCards_NoEnchantmentBelowItsLevel_AndTheFewestCardsLevelsStillGetAFullPick()
    {
        var pack = SampleContent.StarterPack;
        var enchants = pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 && s.IsEnchant).ToArray();
        int lowest = enchants.Min(s => s.Level!.Value);
        Assert.True(lowest > 1, "the premise: no enchantment is rewardable at the very first levels");
        // E7 (U24): the sun enchants now sit in lanes 5 to 45 (E7-q5), so the sweep is every level STRICTLY below the lowest lane (it was the fixed list 1, 8, 20, 35, lowest - 1,
        // which is now at or above lanes 5 and 20/35 and no longer "below").
        foreach (int level in Enumerable.Range(1, lowest - 1))
            foreach (string school in DuelSetup.Schools)
                for (int seed = 1; seed <= 60; seed++)
                    Assert.DoesNotContain(Rewards.CardPick(Fx.RunOf(school, level), pack, seed), s => s.IsEnchant);
        // CONTROL (the boundary): one level up, at the lowest lane, an enchantment is eligible for every school; one level down, none is.
        foreach (string school in DuelSetup.Schools)
        {
            Assert.Contains(Rewards.Eligible(pack, school, lowest), s => s.IsEnchant);
            Assert.DoesNotContain(Rewards.Eligible(pack, school, lowest - 1), s => s.IsEnchant);
        }
        // At and above that level they are offered, never above the run's level.
        var offered = new List<Spell>();
        for (int seed = 1; seed <= 400; seed++) offered.AddRange(Rewards.CardPick(Fx.RunOf("fire", lowest + 3), pack, seed).Where(s => s.IsEnchant));
        Assert.NotEmpty(offered);
        Assert.All(offered, s => Assert.True(s.Level <= lowest + 3));
    }

    [Fact]
    public void RealCards_TheUniversalCharms_AreOnlyTrapsBladesWeaknessesShields_OfOneOrNoPips()
    {
        var pack = SampleContent.StarterPack;
        var charms = pack.Spells.Where(s => Rewards.IsUniversalCharm(s)).ToArray();
        Assert.NotEmpty(charms);
        foreach (var c in charms)
        {
            Assert.True(c.PipCost <= 1, c.Id);
            Assert.All(c.AllEffects, e => Assert.True(e is TrapEffect or BladeEffect or WeaknessEffect or ShieldEffect, c.Id));
            Assert.True(Rewards.InPackKind(c, Rewards.SupportKind), c.Id);            // so a charm is a support card
        }
        // CONTROL: cards that are close but not charms are left out: a 2-pip trap, a trap for one school only, a card that also hits.
        Assert.DoesNotContain(pack.Spells.Where(s => s.PipCost >= 2 && s.AllEffects.All(e => e is TrapEffect)), s => Rewards.IsUniversalCharm(s));
        Assert.DoesNotContain(pack.Spells.Where(s => s.AllEffects.Any(e => e is DamageEffect)), s => Rewards.IsUniversalCharm(s));
        Assert.False(Rewards.IsUniversalCharm(Charm("storm.fire-ward", "storm", 5, new ShieldEffect(0.3, new[] { "fire" }), 0)));
        Assert.True(Rewards.IsUniversalCharm(Charm("storm.any-ward", "storm", 5, new ShieldEffect(0.3), 0)));         // not tied to a school: universal
        Assert.True(Rewards.IsUniversalCharm(Charm("sun.fire-ward", "sun", 5, new ShieldEffect(0.3, new[] { "fire" }), 1)));   // a card of a universal school
        Assert.False(Rewards.IsUniversalCharm(Charm("sun.dear", "sun", 5, new ShieldEffect(0.3), 2)));
    }

    [Fact]
    public void RealCards_TheSpecialShare_OfAUniversalCharm_FollowsTheEightyTwentyRoll_WherePoolsOverlap()
    {
        // A balance wizard at level 50: own support cards (26 measured in the scratch run) of which some are universal charms of the own school too. The share of the slot that is a
        // charm is then 0.2 + 0.8 * (those charms / own support cards): worked out here from the pools, not from a measurement.
        var pack = SampleContent.StarterPack;
        var run = Fx.RunOf("balance", 50);
        var eligible = Rewards.Eligible(pack, "balance", 50);
        var support = eligible.Where(s => Rewards.InPackKind(s, Rewards.SupportKind)).ToArray();
        var own = support.Where(s => s.SchoolId == "balance").ToArray();
        var charms = support.Where(s => Rewards.IsUniversalCharm(s)).ToArray();
        var enchants = eligible.Count(s => s.IsEnchant);
        Assert.True(enchants > 0 && charms.Length > 0 && own.Length > 0);
        double inCharms = 0.2 + 0.8 * charms.Count(s => own.Contains(s)) / own.Length;     // of the support slots (charms are all own-school cards here)
        Assert.Equal(charms.Length, charms.Count(s => own.Contains(s)));                   // the premise of that formula
        int n = 8000, hit = 0;
        for (int seed = 1; seed <= n; seed++)
        {
            var special = Rewards.SpecialCard(run, pack, seed)!;
            if (charms.Contains(special)) hit++;
        }
        double expected = 0.5 * inCharms;                                                   // half of the slots are enchantments
        Assert.InRange(hit / (double)n, expected - 0.03, expected + 0.03);
    }

    // ---- the fallbacks ----

    [Fact]
    public void AnEmptyRolledPool_GivesWayToTheOtherSupportPool_ThenToAnOrdinaryCard()
    {
        // No universal charm: the 20% roll falls back to the own-school support cards, so the slot is ALWAYS an own-school support card.
        for (int seed = 1; seed <= 500; seed++)
            Assert.Contains(Rewards.SpecialCard(Storm(19), Spec(charms: false), seed)!.Id, OwnSupport);
        // No own-school support card: the 80% roll falls back to the charms, so ALWAYS a charm.
        for (int seed = 1; seed <= 500; seed++)
            Assert.Contains(Rewards.SpecialCard(Storm(19), Spec(own: false), seed)!.Id, Charms);
        // Neither (and no enchantment): an ordinary eligible card, and the pick is still three distinct cards at or below the level.
        var bare = Spec(charms: false, own: false, enchants: false);
        for (int seed = 1; seed <= 500; seed++)
        {
            var pick = Rewards.CardPick(Storm(19), bare, seed);
            Assert.Equal(3, pick.Select(s => s.Id).Distinct().Count());
            Assert.Contains(Rewards.SpecialCard(Storm(19), bare, seed)!.Id, Rewards.Eligible(bare, "storm", 19).Select(s => s.Id));
        }
        // CONTROL: with a support card to be had, the "sun.heavy-trap" (a support card of another school, 3 pips) is NOT what the support slot gives.
        Assert.DoesNotContain(Enumerable.Range(1, 500), seed => Rewards.SpecialCard(Storm(19), Spec(), seed)!.Id == "sun.heavy-trap");
    }

    [Fact]
    public void FewerThanThreeEligible_ShowsWhatExists_NeverAboveTheLevel_NeverCrashes()
    {
        // Two cards: a heal and an attack: both are shown, the heal is the special one.
        var two = PackOf(Heal("storm.heal", "storm", 1), Attack("storm.a", 1));
        for (int seed = 1; seed <= 50; seed++)
        {
            Assert.Equal(new[] { "storm.a", "storm.heal" }, Fx.Ids(Rewards.CardPick(Storm(1), two, seed)).Order());
            Assert.Equal("storm.heal", Rewards.SpecialCard(Storm(1), two, seed)!.Id);
        }
        // One card.
        var one = PackOf(Attack("storm.a", 1), Attack("storm.b", 9));
        Assert.Equal(new[] { "storm.a" }, Fx.Ids(Rewards.CardPick(Storm(1), one, 3)));
        // None: an empty list and no special card; an empty pack too.
        Assert.Empty(Rewards.CardPick(Fx.RunOf("life", 1), one, 3));
        Assert.Null(Rewards.SpecialCard(Fx.RunOf("life", 1), one, 3));
        Assert.Empty(Rewards.CardPick(Storm(50), PackOf(), 9));
        // The real file at level 1: storm has two attacks only, so the pick is those two (no support card exists to be special).
        var real = SampleContent.StarterPack;
        Assert.Equal(Rewards.Eligible(real, "storm", 1).Select(s => s.Id).Order(), Fx.Ids(Rewards.CardPick(Fx.RunOf("storm", 1), real, 4)).Order());
    }

    // ---- packs and the dungeon's cards are not touched ----

    [Fact]
    public void Packs_PackOfKind_AndTheSchoolSpell_AreExactlyWhatTheyWere()
    {
        // The digest is of the ids these three calls give for every school at level 10, 50 and 150 over 60 seeds and every pack kind. It was pinned before note 12 (45dc71d) and note 12 kept it.
        // E3 U2 (version filter) RE-PINS it: spellement versions (VersionOf is not null) are no longer offered, so the versions the StarterPack listed drop out of Pack/PackOfKind/SchoolSpell.
        // A/B proof (MEASURED, E3 W1): with the VersionOf guards removed the digest returns to the old 05C1581EB44ACF85 — the delta is entirely the dropped versions, nothing else.
        var pack = SampleContent.StarterPack;
        var sb = new StringBuilder();
        foreach (string school in DuelSetup.Schools)
            foreach (int level in new[] { 10, 50, 150 })
            {
                var run = Fx.RunOf(school, level);
                for (int seed = 1; seed <= 60; seed++)
                {
                    sb.Append(string.Join(",", Fx.Ids(Rewards.Pack(run, pack, seed)))).Append('|');
                    if (seed % 10 == 0)
                    {
                        sb.Append(Rewards.SchoolSpell(run, pack, seed)?.Id).Append('|');
                        foreach (string kind in Rewards.PackKinds) sb.Append(string.Join(",", Fx.Ids(Rewards.PackOfKind(run, pack, kind, seed)))).Append('|');
                    }
                }
            }
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
        Assert.Equal(PacksDigestWithVersionFilter, digest);
    }

    // E7 (U24) re-pin: was FC13348B054F162F. A card's level is now its website lane (card-lanes.json), which changes which cards are eligible at level 10, 50 and 150, so the ids these calls give moved.
    private const string PacksDigestWithVersionFilter = "03E242DC8640DBE6";   // E3 U2 re-pin (was 05C1581EB44ACF85 before the VersionOf filter), then E7 U24 (was FC13348B054F162F)
}
