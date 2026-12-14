using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// The roguelike pool editor's file applied to the game (docs/pools-wiring-plan.md). Every rule 1-7 has a hand-worked test with a small JSON file built INSIDE the test (no file on
/// disk, no dependence on Documents) AND a control that fails if the rule breaks (the same scenario with no file, or with the surcharge-triggering property removed). Rule 4's lane
/// prices are pinned to the website's <c>lanePrice</c> formula, worked out by hand in the comments.
/// </summary>
public class RunPoolsTests
{
    // ---- builders ----

    private static Spell Dmg(string id, string school, int pips = 1, int? level = null) =>
        new(id, id, school, pips, 1.0, TargetMode.SingleEnemy, new[] { new DamageEffect(10) }) { Level = level };

    private static Spell Aoe(string id, string school, int pips, int? level = null) =>
        new(id, id, school, pips, 1.0, TargetMode.AllEnemies, new[] { new DamageEffect(10) }) { Level = level };

    private static Spell Blade(string id, string school, int pips, int? level = null) =>
        new(id, id, school, pips, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new BladeEffect(0.3, null) }) { Level = level };

    private static Spell Enchant(string id, string school) =>
        new(id, id, school, 0, 1.0, TargetMode.Self, new SpellEffect[] { new EnchantEffect { Damage = 5 } }) { Level = 1 };

    private static Spell Heal(string id, string school) =>
        new(id, id, school, 1, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new HealEffect(100) }) { Level = 1 };

    private static Spell Shield(string id, string school) =>
        new(id, id, school, 1, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new ShieldEffect(0.5, null) }) { Level = 1 };

    private static ContentPack Pack(params Spell[] spells) =>
        new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), spells);

    private static Gear G(string id, string slot, string school, bool schoolOnly, int level, string name = "") =>
        new(id, name.Length == 0 ? id : name) { Slot = slot, School = school, SchoolOnly = schoolOnly, Level = level };

    private static ContentPack GearPack(params Gear[] gear) =>
        new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), Array.Empty<Spell>()) { Gear = gear };

    private static ContentPack Applied(ContentPack basePack, string json) => RunPools.Apply(basePack, RunPools.Parse(json)!);

    private static string[] Ids(IEnumerable<Spell> s) => s.Select(x => x.Id).Distinct().Order().ToArray();
    private static Run Storm(int level = 100) => Fx.RunOf("storm", level, gold: 100000);
    private static MapNode Baz(int level = 100) => Fx.Node(level, EventKind.Bazaar, 5);

    // ============================================================ rule 1: spell rewards ============================================================

    private static ContentPack RewardBase() =>
        Pack(Dmg("storm.a", "storm", 1, 1), Dmg("storm.b", "storm", 1, 2), Dmg("fire.x", "fire", 1, 1), Dmg("sun.u", "sun", 1, 4), Dmg("storm.dup", "storm", 1, 9));

    // storm pool: a@5, dup@5, b@40; universal: u@3, dup@3 (dedup: school wins -> dup is lane 5), fire.x@60.
    private const string RewardFile = """
    {"format":"wizardsduel-roguelike-pools","version":1,
     "spells":{"universal":{"3":["sun.u","storm.dup"],"60":["fire.x"]},
               "pools":{"storm":{"5":["storm.a","storm.dup"],"40":["storm.b"]}}},
     "bazaar":{"universal":{},"pools":{},"prices":{}},
     "gear":{"pools":{}}}
    """;

    [Fact]
    public void Rule1_EligibleIsThePoolLanes_ReLevelledToTheLane_SchoolWinsOverUniversal()
    {
        var pack = Applied(RewardBase(), RewardFile);
        // level 50: lanes 1..50 -> a(5), dup(5, school wins over universal 3), b(40), u(3). fire.x is at lane 60: out. Each re-levelled to its lane.
        var elig = Rewards.Eligible(pack, "storm", 50);
        Assert.Equal(new[] { "storm.a", "storm.b", "storm.dup", "sun.u" }, Ids(elig));
        Assert.Equal(5, elig.Single(s => s.Id == "storm.dup").Level);        // school lane 5, not universal lane 3
        Assert.Equal(5, elig.Single(s => s.Id == "storm.a").Level);
        Assert.Equal(40, elig.Single(s => s.Id == "storm.b").Level);
        Assert.Equal(3, elig.Single(s => s.Id == "sun.u").Level);
        // card-file order (pack.Spells order), universal and school merged in that order.
        Assert.Equal(new[] { "storm.a", "storm.b", "sun.u", "storm.dup" }, elig.Select(s => s.Id).ToArray());
        // The lane caps the reward: at level 39 b(40) is out; fire.x only enters at level 60.
        Assert.DoesNotContain("storm.b", Ids(Rewards.Eligible(pack, "storm", 39)));
        Assert.Contains("fire.x", Ids(Rewards.Eligible(pack, "storm", 60)));

        // The lane drives the pack band and SchoolSpell's top, not the card's own level.
        Assert.All(Rewards.Pack(Storm(50), pack, 3), s => Assert.Equal("storm.b", s.Id));          // band 50 -> nearest below = lane 40 (b)
        Assert.Equal("storm.b", Rewards.SchoolSpell(Storm(50), pack, 1)!.Id);                        // own-school top lane = 40 (b)

        // CONTROL: with no file (the plain pack) eligibility is by the card's OWN level and school, so the set, the levels and the pack all differ.
        var plain = RewardBase();
        Assert.Equal(new[] { "storm.a", "storm.b", "storm.dup", "sun.u" }, Ids(Rewards.Eligible(plain, "storm", 50)));   // no fire.x; dup is its own level 9
        Assert.Equal(9, Rewards.Eligible(plain, "storm", 50).Single(s => s.Id == "storm.dup").Level);
        Assert.All(Rewards.Pack(Storm(50), plain, 3), s => Assert.Equal("storm.dup", s.Id));         // band 50 -> nearest own level below = 9 (dup)
        Assert.Equal("storm.dup", Rewards.SchoolSpell(Storm(50), plain, 1)!.Id);
    }

    // ============================================================ rule 2: dungeon packs ============================================================

    private static ContentPack KindBase() => Pack(
        Dmg("storm.hit", "storm", 1, 1), Dmg("fire.hit", "fire", 1, 1),
        Enchant("ench.a", "storm"), Enchant("ench.b", "fire"),
        Heal("supp.a", "life"), Shield("supp.b", "sun"));

    // All cards at lane 20, so a level-25 pack (band 20) holds the whole eligible pool and the banding does not hide any kind.
    private const string KindFile = """
    {"format":"wizardsduel-roguelike-pools","version":1,
     "spells":{"universal":{"20":["supp.b"]},
               "pools":{"storm":{"20":["storm.hit","ench.a","supp.a"]},"fire":{"20":["fire.hit","ench.b"]}}},
     "bazaar":{"universal":{},"pools":{},"prices":{}},
     "gear":{"pools":{}}}
    """;

    [Fact]
    public void Rule2_SchoolKindIsThatPool_EnchantAndSupportAreEveryPool()
    {
        var pack = Applied(KindBase(), KindFile);
        var run = Fx.RunOf("storm", 25);
        // A school kind = that school's spell pool (every card in it, 1..N): storm pool = hit, ench.a, supp.a. The player's own school makes no difference.
        Assert.Equal(new[] { "ench.a", "storm.hit", "supp.a" }, Ids(Rewards.PackOfKind(run, pack, "storm", 1)));
        Assert.Equal(new[] { "ench.b", "fire.hit" }, Ids(Rewards.PackOfKind(run, pack, "fire", 1)));
        // Enchantment/Support = every card of that kind in ANY pool (the seven AND universal): ench.a is in the storm pool, ench.b in the fire pool; supp.a in storm, supp.b in universal.
        Assert.Equal(new[] { "ench.a", "ench.b" }, Ids(Rewards.PackOfKind(run, pack, "enchant", 1)));
        Assert.Equal(new[] { "supp.a", "supp.b" }, Ids(Rewards.PackOfKind(run, pack, "support", 1)));
        // CONTROL (school kind is ONLY that pool): the storm pack never holds the fire pool's cards, and the enchant pack is not a damage card.
        Assert.DoesNotContain("fire.hit", Ids(Rewards.PackOfKind(run, pack, "storm", 1)));
        Assert.DoesNotContain("ench.b", Ids(Rewards.PackOfKind(run, pack, "storm", 1)));
        Assert.All(Rewards.PackOfKind(run, pack, "enchant", 1), s => Assert.True(s.IsEnchant));

        // CONTROL (the file drives membership): supp.a is a LIFE card the file placed in the STORM pool, so the file's storm pack holds it (asserted above). With no file, membership is by the
        // card's own school, so supp.a is absent from the storm pack and only the genuinely-storm cards (ench.a, storm.hit) remain.
        var plain = KindBase();
        Assert.Equal(new[] { "ench.a", "storm.hit" }, Ids(Rewards.PackOfKind(run, plain, "storm", 1)));
        Assert.DoesNotContain("supp.a", Ids(Rewards.PackOfKind(run, plain, "storm", 1)));
    }

    // ============================================================ rule 4: lane prices (pinned to the website lanePrice) ============================================================

    // base(L, pips) = round((4 + 2L) x (0.9 + 0.1 x pips/4)) half away from zero = floor(((4+2L)(36+pips)+20)/40). Then +10 AoE, +10 trap/blade, +10 Universal (+5 more if a school bazaar holds it too).
    private static ContentPack PriceBase() => Pack(
        Dmg("A", "storm", 3, 50),            // plain, 3 pips
        Aoe("B", "storm", 4, 30),            // AoE, 4 pips
        Blade("C", "storm", 2, 10),          // blade, 2 pips
        Dmg("D", "sun", 1, 20),              // universal-only
        Dmg("E", "death", 5, 40));           // in the universal bazaar AND a school (fire) bazaar

    private const string PriceFile = """
    {"format":"wizardsduel-roguelike-pools","version":1,
     "spells":{"universal":{},"pools":{}},
     "bazaar":{"universal":{"20":["D"],"40":["E"]},
               "pools":{"storm":{"50":["A"],"30":["B"],"10":["C"]},"fire":{"40":["E"]}},
               "prices":{}},
     "gear":{"pools":{}}}
    """;

    [Fact]
    public void Rule4_E4a_LanePricesAreTheFormulaTimesTheTabFactor()
    {
        // [E4a] tabPrice = round(formula x factor), formula = base(lane, pips) + AoE(+10) + trap/blade(+10); factors school x1.0, universal x1.25, other x1.5 (the file sets none, so defaults).
        var pack = Applied(PriceBase(), PriceFile);
        var stock = Bazaar.Stock(Storm(100), Baz(), pack);
        var byId = stock.Spells.ToLookup(o => o.Spell.Id, o => o.Price);
        // A, storm lane 50, 3 pips: 104 x 0.975 = 101.4 -> 101, school x1.0.
        Assert.Equal(101, byId["A"].Single());
        // B, storm lane 30, 4 pips (AoE): 64 x 1.0 = 64, +10 AoE = 74, school x1.0.
        Assert.Equal(74, byId["B"].Single());
        // C, storm lane 10, 2 pips (blade): 24 x 0.95 = 22.8 -> 23, +10 blade = 33, school x1.0.
        Assert.Equal(33, byId["C"].Single());
        // D, Universal lane 20, 1 pip: 44 x 0.925 = 40.7 -> 41, universal x1.25 = 51.25 -> 51.
        Assert.Equal(51, byId["D"].Single());
        // E is in the Universal bazaar AND the fire bazaar (an "other" school for a storm wizard), so it has TWO entries. Formula at lane 40, 5 pips: 84 x 1.025 = 86.1 -> 86.
        // Universal x1.25 = 107.5 -> 108; other x1.5 = 129.0 -> 129.
        Assert.Equal(new[] { 108, 129 }, byId["E"].OrderBy(p => p).ToArray());
        // The tabs carry the entries, and the re-levelled offers carry the lane as the level.
        Assert.Equal(new[] { "A", "B", "C" }, stock.SchoolSpells.Select(o => o.Spell.Id).Order().ToArray());
        Assert.Equal(new[] { "D", "E" }, stock.UniversalSpells.Select(o => o.Spell.Id).Order().ToArray());
        Assert.Equal(new[] { "E" }, stock.OtherSpells.Select(o => o.Spell.Id).ToArray());
        Assert.All(stock.Spells.Where(o => o.Spell.Id == "E"), o => Assert.Equal(40, o.Spell.Level));

        // CONTROL (the surcharges): the same B without AoE loses exactly 10 (64, school x1.0).
        Assert.Equal(64, Bazaar.Stock(Storm(100), Baz(), Applied(Pack(Dmg("B", "storm", 4, 30)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{"storm":{"30":["B"]}},"prices":{}},"gear":{"pools":{}}}"""))
            .Spells.Single().Price);
        // CONTROL (the other-schools tab): take E out of the fire bazaar and it is only a Universal entry (x1.25 = 108), once, with no other-schools entry.
        var noFire = Applied(PriceBase(),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{"40":["E"]},"pools":{"storm":{}},"prices":{}},"gear":{"pools":{}}}""");
        var eOnce = Bazaar.Stock(Storm(100), Baz(), noFire).Spells.Where(o => o.Spell.Id == "E").ToArray();
        Assert.Equal(new[] { 108 }, eOnce.Select(o => o.Price).ToArray());
    }

    [Fact]
    public void Rule4_AHandSetPriceReplacesTheWholeComputedPrice()
    {
        // prices[storm][50][A] = 7 replaces A's computed 101.
        var pack = Applied(PriceBase(),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{"storm":{"50":["A"]}},"prices":{"storm":{"50":{"A":7}}}},"gear":{"pools":{}}}""");
        Assert.Equal(7, Bazaar.Stock(Storm(100), Baz(), pack).Spells.Single(o => o.Spell.Id == "A").Price);
        // CONTROL: without the hand-set price A is its computed 101.
        var auto = Applied(PriceBase(),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{"storm":{"50":["A"]}},"prices":{}},"gear":{"pools":{}}}""");
        Assert.Equal(101, Bazaar.Stock(Storm(100), Baz(), auto).Spells.Single(o => o.Spell.Id == "A").Price);
    }

    [Fact]
    public void Rule4_SurchargesApplyEvenWithNoFile()
    {
        // The AoE and trap/blade surcharges are in the game always (user wants them). An AoE 4-pip card of level 30: base 64 + 10 = 74. A blade 2-pip card of level 10: base 23 + 10 = 33.
        Assert.Equal(74, Bazaar.SpellPrice(Aoe("b", "storm", 4, 30)));
        Assert.Equal(33, Bazaar.SpellPrice(Blade("c", "storm", 2, 10)));
        // CONTROL: the plain versions (no AoE, no blade) are 10 less each.
        Assert.Equal(64, Bazaar.SpellPrice(Dmg("p", "storm", 4, 30)));
        Assert.Equal(23, Bazaar.SpellPrice(Dmg("q", "storm", 2, 10)));
    }

    // ============================================================ rule 3: bazaar entries ============================================================

    [Fact]
    public void Rule3And10_ACardInSchoolAndUniversalIsTwoEntries_Lane0MayBeSold_BuyingOneLeavesTheOther()
    {
        // X in storm bazaar at lane 10 AND Universal at lane 5 -> TWO offers (rule 3/10, E4a-tabs): the school entry (lane 10, school tab x1.0) and the dearer Universal entry
        // (lane 5, universal tab x1.25). Y at lane 0 in storm -> sold, priced at lane 0. (Storm run; no other school bazaar holds these, so the other-schools tab is empty.)
        var pack = Applied(Pack(Dmg("X", "storm", 2), Dmg("Y", "storm", 1)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{"5":["X"]},"pools":{"storm":{"10":["X"],"0":["Y"]}},"prices":{}},"gear":{"pools":{}}}""");
        var stock = Bazaar.Stock(Storm(100), Baz(), pack);
        var offers = stock.Spells;
        Assert.Equal(new[] { "X", "X", "Y" }, offers.Select(o => o.Spell.Id).Order().ToArray());   // X appears TWICE
        Assert.Equal(2, offers.Count(o => o.Spell.Id == "X"));
        Assert.Empty(stock.OtherSpells);
        // X school lane 10 (2 pips): base 24 x 0.95 = 22.8 -> 23, x1.0. X Universal lane 5 (2 pips): base 14 x 0.95 = 13.3 -> 13, x1.25 = 16.25 -> 16.
        Assert.Equal(new[] { 16, 23 }, offers.Where(o => o.Spell.Id == "X").Select(o => o.Price).Order().ToArray());
        Assert.Equal(new[] { 5, 10 }, offers.Where(o => o.Spell.Id == "X").Select(o => o.Spell.Level!.Value).Order().ToArray());
        // Y at lane 0 (1 pip): 4x37+20 = 168 /40 = 4.2 -> 4. Lane 0 is sold.
        Assert.Equal(4, offers.Single(o => o.Spell.Id == "Y").Price);

        // Buying one X (Buy matches by id, taking the first X on the shelf) leaves the other X, and Y, on the shelves.
        var deal = Bazaar.Buy(Storm(100), stock, offers.First(o => o.Spell.Id == "X"));
        Assert.True(deal.Ok);
        Assert.Equal(1, deal.Stock!.Spells.Count(o => o.Spell.Id == "X"));
        Assert.Contains(deal.Stock!.Spells, o => o.Spell.Id == "Y");

        // CONTROL: without the Universal placement, X is a single (school) entry priced 23.
        var schoolOnly = Applied(Pack(Dmg("X", "storm", 2), Dmg("Y", "storm", 1)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{"storm":{"10":["X"],"0":["Y"]}},"prices":{}},"gear":{"pools":{}}}""");
        var one = Bazaar.Stock(Storm(100), Baz(), schoolOnly).Spells.Where(o => o.Spell.Id == "X").ToArray();
        Assert.Single(one);
        Assert.Equal(23, one[0].Price);
    }

    [Fact]
    public void Rule3And10_BuyingTheUniversalOffer_PaysTheUniversalPrice_AndLeavesTheSchoolEntry()
    {
        // [W5 fix] X is two offers: the school entry (storm lane 10, price 23) and the dearer Universal entry (lane 5, price 16). Buy the EXACT Universal offer object off the shelves:
        // its own 16 is paid and its own entry leaves, while the school entry (23) stays. Matching by id would wrongly take the first (school) entry — pay 23 and remove the 23 one.
        var pack = Applied(Pack(Dmg("X", "storm", 2), Dmg("Y", "storm", 1)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{"5":["X"]},"pools":{"storm":{"10":["X"],"0":["Y"]}},"prices":{}},"gear":{"pools":{}}}""");
        var stock = Bazaar.Stock(Storm(100), Baz(), pack);
        var universalX = stock.UniversalSpells.Single(o => o.Spell.Id == "X");       // the stock's own Universal offer object (also in stock.Spells)
        Assert.Equal(16, universalX.Price);                                          // universal lane 5, x1.25
        Assert.Equal(5, universalX.Spell.Level);

        var run = Storm(100) with { Gold = 1000 };
        var deal = Bazaar.Buy(run, stock, universalX);
        Assert.True(deal.Ok);
        Assert.Equal(1000 - 16, deal.Run.Gold);                                      // the UNIVERSAL price (16), not the school price (23)
        var leftX = deal.Stock!.Spells.Where(o => o.Spell.Id == "X").ToArray();
        Assert.Single(leftX);                                                        // one X remains
        Assert.Equal(23, leftX[0].Price);                                            // ...and it is the SCHOOL entry (price 23, lane 10)
        Assert.Equal(10, leftX[0].Spell.Level);
        Assert.DoesNotContain(deal.Stock!.UniversalSpells, o => o.Spell.Id == "X");  // the Universal tab lost X
        Assert.Contains(deal.Stock!.SchoolSpells, o => o.Spell.Id == "X");           // the school tab kept it

        // CONTROL: buying the SCHOOL offer object instead pays 23 and leaves the Universal entry (16).
        var stock2 = Bazaar.Stock(Storm(100), Baz(), pack);
        var schoolX = stock2.SchoolSpells.Single(o => o.Spell.Id == "X");
        var deal2 = Bazaar.Buy(run, stock2, schoolX);
        Assert.Equal(1000 - 23, deal2.Run.Gold);
        Assert.Equal(16, deal2.Stock!.Spells.Single(o => o.Spell.Id == "X").Price);
    }

    // ============================================================ rule 5: spell sell price ============================================================

    [Fact]
    public void Rule5_SellIs20PercentOfThePriceInThePlayersBazaar()
    {
        var pack = Applied(PriceBase(), PriceFile);
        var run = Storm(100);
        // A is in the storm bazaar at lane 50, price 101 -> sell 101 x 0.20 = 20.2 -> 20.
        Assert.Equal(20, Bazaar.SpellSellPrice(run, pack, pack.Spell("A")));
        // D is Universal only, price 51 -> sell 51 x 0.20 = 10.2 -> 10.
        Assert.Equal(10, Bazaar.SpellSellPrice(run, pack, pack.Spell("D")));
        // A card in no bazaar pool: the no-file price WITH the surcharges. A blade 2-pip level-10 card -> price 33 -> sell 6.6 -> 7.
        var z = Blade("Z", "storm", 2, 10);
        Assert.Equal(7, Bazaar.SpellSellPrice(run, pack, z));
        Assert.Equal(Bazaar.SpellSellPrice(z), Bazaar.SpellSellPrice(run, pack, z));

        // CONTROL: without a file the sell price is 20% of the card's OWN-level price, not the lane price. A at its own level 50 (3 pips) prices 101 too here, so use the lane contrast on D:
        // D's own level is 20, 1 pip, universal -> no-file price has NO Universal surcharge: base 41, sell 8.2 -> 8, not the 10 above.
        Assert.Equal(8, Bazaar.SpellSellPrice(pack.Spell("D")));
        Assert.NotEqual(Bazaar.SpellSellPrice(pack.Spell("D")), Bazaar.SpellSellPrice(run, pack, pack.Spell("D")));
    }

    // ============================================================ rule 6: gear pools ============================================================

    private static ContentPack GearBase() => GearPack(
        G("g.hat5", "hat", "universal", false, 5),
        G("g.hat50", "hat", "universal", false, 50),
        G("g.fire50", "hat", "fire", true, 50),
        G("g.ice50", "hat", "ice", true, 50));

    // universal rows at 5 and 50; fire row at 50; ice row at 50; a custom universal hat at 50; g.hat50 edited (renamed).
    private const string GearFile = """
    {"format":"wizardsduel-roguelike-pools","version":1,
     "spells":{"universal":{},"pools":{}},
     "bazaar":{"universal":{},"pools":{},"prices":{}},
     "gear":{"pools":{"universal":{"5":{"hat":"g.hat5"},"50":{"hat":"g.hat50","extra":["g.custom"]}},
                      "fire":{"50":{"hat":"g.fire50"}},"ice":{"50":{"hat":"g.ice50"}}},
             "edited":[{"id":"g.hat50","name":"Edited Hat","slot":"hat","school":"universal","schoolOnly":false,"level":50}],
             "custom":[{"id":"g.custom","name":"Custom Hat","slot":"hat","school":"universal","schoolOnly":false,"level":50}]}}
    """;

    [Fact]
    public void Rule6_PoolIsTheBandOfTheFilesRows_FilteredBySchool_CustomLast()
    {
        var pack = Applied(GearBase(), GearFile);
        // A fire wizard at level 50: band 50 -> rows at level 50 = universal (g.hat50, g.custom) + fire (g.fire50). Ice's 50 row is not a fire/universal row. Card-file order then custom.
        Assert.Equal(new[] { "g.hat50", "g.fire50", "g.custom" }, RunGear.Pool(pack, "fire", 50).Select(g => g.Id).ToArray());
        Assert.DoesNotContain(RunGear.Pool(pack, "fire", 50), g => g.Id == "g.ice50");
        // Band fallback: at level 47 band 40 has no row (rows are 5 and 50); the nearest row below is 5 -> only g.hat5.
        Assert.Equal(new[] { "g.hat5" }, RunGear.Pool(pack, "fire", 47).Select(g => g.Id).ToArray());
        // Edited gear replaces the piece of the same id in place (same reader as the card file).
        Assert.Equal("Edited Hat", pack.GearById("g.hat50").Name);
        Assert.Equal("Custom Hat", pack.GearById("g.custom").Name);

        // CONTROL: with no file the pool is the old piece-level band; an ice piece is still kept out of a fire pool by FitsSchool, but the band is by the PIECE level, so level 47 gives the 50-less set.
        var plain = GearBase();
        Assert.Equal(new[] { "g.fire50", "g.hat50" }, RunGear.Pool(plain, "fire", 50).Select(g => g.Id).Order().ToArray());   // no g.custom (not in the plain pack)
        Assert.Throws<KeyNotFoundException>(() => plain.GearById("g.custom"));                                                // custom gear only exists with the file
    }

    // ============================================================ rule 7: a run holding gear the file no longer has ============================================================

    [Fact]
    public void Rule7_AnUnknownWornPieceIsTreatedAsAbsent_NoCrash()
    {
        var pack = GearBase();     // the plain pack; "g.gone" is a piece no file (or this pack) has
        var run = Fx.RunOf("fire", 50) with { GearWorn = new[] { "g.hat50", "g.gone" } };
        // Worn skips the unknown id (no throw); the known piece still resolves.
        Assert.Equal(new[] { "g.hat50" }, RunGear.Worn(run, pack).Select(g => g.Id).ToArray());
        // The duel plan's gear ids drop the unknown one, so DuelSetup.GearOf (loud on an unknown id) never sees it.
        Assert.Equal(new[] { "g.hat50" }, RunGear.WornIds(run, pack));
        // Equipping another piece from the bag does not crash on the stale worn id, and carries it forward.
        var with = RunGear.Take(run, "g.fire50");
        var deal = RunGear.Equip(with, pack, "g.fire50");
        Assert.True(deal.Ok);
        Assert.Contains("g.gone", deal.Run.GearWorn);        // carried forward untouched
        Assert.Contains("g.fire50", deal.Run.GearWorn);

        // CONTROL: with every id known, Worn and WornIds carry them all.
        var ok = Fx.RunOf("fire", 50) with { GearWorn = new[] { "g.hat50", "g.fire50" } };
        Assert.Equal(new[] { "g.hat50", "g.fire50" }, RunGear.Worn(ok, pack).Select(g => g.Id).ToArray());
        Assert.Equal(new[] { "g.hat50", "g.fire50" }, RunGear.WornIds(ok, pack));
    }

    // ============================================================ the file itself ============================================================

    [Fact]
    public void AFileOfTheWrongFormatOrVersionIsIgnoredAsAbsent()
    {
        Assert.Null(RunPools.Parse("""{"format":"something-else","version":1,"spells":{},"bazaar":{},"gear":{}}"""));
        Assert.Null(RunPools.Parse("""{"format":"wizardsduel-roguelike-pools","version":2,"spells":{},"bazaar":{},"gear":{}}"""));
        Assert.Null(RunPools.Parse("not json at all"));
        // CONTROL: the right format and version parses, and a pack with no file attached reports none.
        Assert.NotNull(RunPools.Parse(RewardFile));
        Assert.Null(RunPools.Of(RewardBase()));
    }

    [Fact]
    public void OlderGearRowsAsAnArrayAreReadTheSameAsTheObjectForm()
    {
        // The older file form lists a gear row as an array of ids instead of {hat:..., extra:[...]}.
        var pack = Applied(GearBase(),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{"universal":{"50":["g.hat50"]},"fire":{"50":["g.fire50"]}}}}""");
        Assert.Equal(new[] { "g.fire50", "g.hat50" }, RunGear.Pool(pack, "fire", 50).Select(g => g.Id).Order().ToArray());
    }

    [Fact]
    public void NewGearRowAsThreePlacesPerSlotPlusExtra_IsRead_NullsSkipped()
    {
        // The current file form (user ruling 2026-12-10): each slot is [id|null x3], plus an "extra" list; nulls are empty places; an all-null slot contributes nothing.
        var pack = Applied(GearPack(G("g.a", "hat", "universal", false, 50), G("g.b", "hat", "universal", false, 50), G("g.c", "ring", "universal", false, 50), G("g.x", "boots", "universal", false, 50)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{"universal":{"50":{"hat":["g.a",null,"g.b"],"ring":["g.c"],"boots":[null,null,null],"extra":["g.x"]}}}}}""");
        // Card-file order; the hat null place and the all-null boots slot add nothing; "extra" (g.x) is included.
        Assert.Equal(new[] { "g.a", "g.b", "g.c", "g.x" }, RunGear.Pool(pack, "fire", 50).Select(g => g.Id).ToArray());
    }

    // ============================================================ rule 8: empty gear pools fall back to the game's gear ============================================================

    [Fact]
    public void Rule8_WhenTheFilePlacesNoGearForTheSchoolPlusUniversal_TheGameUsesItsOwnGear()
    {
        // The file places gear ONLY for fire. HasGearPools is true, but a STORM run finds no storm+universal rows, so it falls back to the game's own gear (today's piece-level band);
        // a FIRE run uses the file's rows.
        var pack = Applied(GearPack(G("g.u50", "hat", "universal", false, 50), G("g.fire50", "hat", "fire", true, 50)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{"fire":{"50":{"hat":"g.fire50"}}}}}""");
        // Storm: no file rows for storm/universal -> the game's gear (the universal piece fits storm; the fire-only piece does not).
        Assert.Equal(new[] { "g.u50" }, RunGear.Pool(pack, "storm", 50).Select(g => g.Id).ToArray());
        // CONTROL: fire DOES have file rows, so it uses them (the file's fire piece), not the whole game band.
        Assert.Equal(new[] { "g.fire50" }, RunGear.Pool(pack, "fire", 50).Select(g => g.Id).ToArray());
    }

    // ============================================================ rule 1: lane 0 is given in rewards ============================================================

    [Fact]
    public void Rule1_Lane0IsGivenInRewards()
    {
        // storm.z0 placed at lane 0 is eligible (re-levelled to 0); storm.aHi placed above the level is not.
        var pack = Applied(Pack(Dmg("storm.z0", "storm", 1), Dmg("storm.aHi", "storm", 1)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{"storm":{"0":["storm.z0"],"60":["storm.aHi"]}}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}""");
        var elig = Rewards.Eligible(pack, "storm", 50);
        Assert.Contains("storm.z0", Ids(elig));                                   // lane 0 IS given (rule breaks if FromPools required lane >= 1)
        Assert.Equal(0, elig.Single(s => s.Id == "storm.z0").Level);
        // CONTROL (the band is still capped above): a lane above the level is not given.
        Assert.DoesNotContain("storm.aHi", Ids(elig));
    }

    // ============================================================ rule 9: the level-up pick ============================================================

    [Fact]
    public void Rule9_LevelUpPick_LeftUniversal_MiddleHighestOwn_RightOtherOwn_WithFile()
    {
        var pack = Applied(Pack(Dmg("storm.a", "storm", 1), Dmg("storm.b", "storm", 1), Dmg("storm.c", "storm", 1), Dmg("sun.u1", "sun", 1), Dmg("sun.u2", "sun", 1)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{"3":["sun.u1"],"7":["sun.u2"]},"pools":{"storm":{"5":["storm.a"],"40":["storm.b"],"20":["storm.c"]}}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}""");
        var pick = Rewards.LevelUpPick(Storm(50), pack, 7);
        Assert.Equal(3, pick.Count);
        Assert.Equal("storm.b", pick[1].Id);                                      // MIDDLE = the highest-lane own-school spell (storm.b at lane 40)
        Assert.Equal("sun", pick[0].SchoolId);                                    // LEFT = a Universal card (sun is astral, not one of the seven)
        Assert.Contains(pick[2].Id, new[] { "storm.a", "storm.c" });              // RIGHT = another own-school spell, not the middle
        Assert.Equal(3, pick.Select(s => s.Id).Distinct().Count());               // no card offered twice

        // CONTROL (middle is the HIGHEST lane, not a fixed card): drop storm.b to lane 10 (below storm.c at 20) and the middle becomes storm.c.
        var lowB = Applied(Pack(Dmg("storm.a", "storm", 1), Dmg("storm.b", "storm", 1), Dmg("storm.c", "storm", 1), Dmg("sun.u1", "sun", 1), Dmg("sun.u2", "sun", 1)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{"3":["sun.u1"],"7":["sun.u2"]},"pools":{"storm":{"5":["storm.a"],"10":["storm.b"],"20":["storm.c"]}}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}""");
        Assert.Equal("storm.c", Rewards.LevelUpPick(Storm(50), lowB, 7)[1].Id);
    }

    [Fact]
    public void Rule9_LevelUpPick_WithFile_LeftIsTheUniversalPool_MiddleAndRightTheSchoolPool()
    {
        // [user 2026-12-11] With a file, Universal = the file's Universal pool, whatever the card's school; the middle and right come from the school's own pool.
        // Universal pool at lane 1: two seven-school cards of OTHER schools (balance.x, ice.y), a storm card only in the Universal pool (storm.u), and storm.both, which the storm pool
        // also holds (school wins: it is a school card). sun.out is in no pool. Storm pool: storm.a lane 1, storm.b lane 3 (highest), storm.both lane 2.
        var pack = Applied(Pack(Dmg("storm.a", "storm", 1), Dmg("storm.b", "storm", 1), Dmg("storm.both", "storm", 1), Dmg("storm.u", "storm", 1),
                                Dmg("balance.x", "balance", 1), Dmg("ice.y", "ice", 1), Dmg("sun.out", "sun", 1)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{"1":["balance.x","ice.y","storm.u","storm.both"]},"pools":{"storm":{"1":["storm.a"],"3":["storm.b"],"2":["storm.both"]}}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}""");
        var lefts = new HashSet<string>();
        for (int seed = 0; seed < 200; seed++)
        {
            var pick = Rewards.LevelUpPick(Storm(4), pack, seed);
            Assert.Equal(3, pick.Count);
            Assert.Contains(pick[0].Id, new[] { "balance.x", "ice.y", "storm.u" });   // LEFT: the Universal pool only (storm.both is the school's)
            Assert.Equal("storm.b", pick[1].Id);                                       // MIDDLE: highest lane of the school pool, never a Universal card
            Assert.Contains(pick[2].Id, new[] { "storm.a", "storm.both" });            // RIGHT: the school pool, not the middle
            Assert.DoesNotContain("sun.out", pick.Select(s => s.Id));                  // a card in no pool is never offered
            lefts.Add(pick[0].Id);
        }
        // CONTROL (the rule breaks if Universal meant "not one of the seven schools" again): every Universal-pool card turns up on the left, the seven-school ones included.
        Assert.Equal(new[] { "balance.x", "ice.y", "storm.u" }, lefts.Order().ToArray());
    }

    [Fact]
    public void Rule9_LevelUpPick_WithNoFile_UsesOwnLevelsAndNonSevenUniversal()
    {
        // No file: own-school by the card's own level, Universal = a card of a school that is not one of the seven. A seven-school card of another school (fire) is never in a storm pick.
        var pack = Pack(Dmg("storm.a", "storm", 1, 5), Dmg("storm.b", "storm", 1, 40), Dmg("storm.c", "storm", 1, 20), Dmg("sun.u1", "sun", 1, 3), Dmg("fire.x", "fire", 1, 10));
        var pick = Rewards.LevelUpPick(Storm(50), pack, 3);
        Assert.Equal(3, pick.Count);
        Assert.Equal("storm.b", pick[1].Id);                                      // highest own level
        Assert.Equal("sun.u1", pick[0].Id);                                       // the only Universal card
        Assert.Contains(pick[2].Id, new[] { "storm.a", "storm.c" });
        Assert.DoesNotContain("fire.x", pick.Select(s => s.Id));                  // a foreign seven-school card is neither Universal nor own-school

        // CONTROL (no Universal -> the left slot is filled by another own-school spell, never a duplicate): only own-school storm cards.
        var ownOnly = Pack(Dmg("storm.a", "storm", 1, 5), Dmg("storm.b", "storm", 1, 40), Dmg("storm.c", "storm", 1, 20));
        var fill = Rewards.LevelUpPick(Storm(50), ownOnly, 3);
        Assert.Equal(3, fill.Count);
        Assert.All(fill, s => Assert.Equal("storm", s.SchoolId));
        Assert.Equal(3, fill.Select(s => s.Id).Distinct().Count());
        Assert.Contains("storm.b", fill.Select(s => s.Id));

        // Fewer than three own-school cards and no Universal: the pick holds what there is, no duplicates.
        var two = Rewards.LevelUpPick(Storm(50), Pack(Dmg("storm.a", "storm", 1, 5), Dmg("storm.b", "storm", 1, 40)), 3);
        Assert.Equal(new[] { "storm.a", "storm.b" }, two.Select(s => s.Id).Order().ToArray());
    }

    // ============================================================ E4a: tab factors ============================================================

    private static RunPools Parse(string json) => RunPools.Parse(json)!;

    [Fact]
    public void E4a_TabFactor_DefaultsWhenAbsentNonPositiveOrNonNumeric_FileValueOtherwise()
    {
        // No factors key: the defaults (school 1.0, universal 1.25, other 1.5).
        var def = Parse("""{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}""");
        Assert.Equal(RunPools.DefaultSchoolFactor, def.TabFactor("school"));
        Assert.Equal(RunPools.DefaultUniversalFactor, def.TabFactor("universal"));
        Assert.Equal(RunPools.DefaultOtherFactor, def.TabFactor("other"));
        // A set value wins; 0 is non-positive so it keeps the default; a non-numeric value keeps the default; a missing sub-key keeps the default.
        var set = Parse("""{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{},"prices":{},"factors":{"school":2,"universal":0,"other":"x"}},"gear":{"pools":{}}}""");
        Assert.Equal(2.0, set.TabFactor("school"));
        Assert.Equal(RunPools.DefaultUniversalFactor, set.TabFactor("universal"));
        Assert.Equal(RunPools.DefaultOtherFactor, set.TabFactor("other"));
        // A decimal (JSON may write 1.0 as 1) is read as given.
        var dec = Parse("""{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{},"prices":{},"factors":{"other":1.0}},"gear":{"pools":{}}}""");
        Assert.Equal(1.0, dec.TabFactor("other"));
        // CONTROL: an unknown tab name is a programming error.
        Assert.Throws<ArgumentOutOfRangeException>(() => def.TabFactor("nope"));
    }

    [Fact]
    public void E4a_TheFactorMultipliesTheEntryPrice()
    {
        // universal factor 2.0: D (Universal lane 20, 1 pip, formula 41) costs round(41 x 2) = 82.
        var pack = Applied(PriceBase(),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{"20":["D"]},"pools":{"storm":{}},"prices":{},"factors":{"universal":2}},"gear":{"pools":{}}}""");
        Assert.Equal(82, Bazaar.Stock(Storm(100), Baz(), pack).Spells.Single(o => o.Spell.Id == "D").Price);
        // CONTROL: the default universal factor 1.25 gives round(41 x 1.25) = 51.
        var def = Applied(PriceBase(),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{"20":["D"]},"pools":{"storm":{}},"prices":{}},"gear":{"pools":{}}}""");
        Assert.Equal(51, Bazaar.Stock(Storm(100), Baz(), def).Spells.Single(o => o.Spell.Id == "D").Price);
    }

    [Fact]
    public void E4a_OtherSchoolsTab_UnionDedupedToLowestLane_OwnSchoolExcluded()
    {
        // For a storm wizard, W sits in the fire bazaar (lane 20) AND the ice bazaar (lane 8) -> ONE other-schools entry, at the lowest lane 8. storm.own (the storm bazaar) is the player's own
        // school, so it is on the school tab and never the other tab.
        var pack = Applied(Pack(Dmg("W", "fire", 2), Dmg("storm.own", "storm", 1)),
            """{"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{"fire":{"20":["W"]},"ice":{"8":["W"]},"storm":{"5":["storm.own"]}},"prices":{}},"gear":{"pools":{}}}""");
        var stock = Bazaar.Stock(Storm(100), Baz(), pack);
        Assert.Equal(new[] { "W" }, stock.OtherSpells.Select(o => o.Spell.Id).ToArray());   // once, not twice
        var w = stock.OtherSpells.Single();
        Assert.Equal(8, w.Spell.Level);                                                     // the lowest other-school lane
        // W at lane 8, 2 pips: base 20 x 0.95 = 19, other x1.5 = 28.5 -> 29.
        Assert.Equal(29, w.Price);
        Assert.Contains(stock.SchoolSpells, o => o.Spell.Id == "storm.own");
        Assert.DoesNotContain(stock.OtherSpells, o => o.Spell.Id == "storm.own");
        // CONTROL: a FIRE wizard sees W on its own-school tab (lane 20) AND, because ice still holds it, on the other-schools tab (lane 8).
        var fire = Bazaar.Stock(Fx.RunOf("fire", 100, gold: 100000), Baz(), pack);
        Assert.Contains(fire.SchoolSpells, o => o.Spell.Id == "W" && o.Spell.Level == 20);
        Assert.Contains(fire.OtherSpells, o => o.Spell.Id == "W" && o.Spell.Level == 8);
    }

    // ============================================================ E4d: bazaar versions (B/C) by arc ============================================================

    private static Spell Ver(string id, string school, string versionOf, int pips = 1, int? level = null) =>
        new(id, id, school, pips, 1.0, TargetMode.SingleEnemy, new[] { new DamageEffect(10) }) { Level = level, VersionOf = versionOf };

    [Fact]
    public void E4d_VersionChance_ZeroInArc1_RisesEvenlyByLevelFromArc2_Clamped()
    {
        Assert.Equal(0.0, Bazaar.VersionChance(1, 1));
        Assert.Equal(0.0, Bazaar.VersionChance(1, 50));                                       // arc 1, even at level 50
        Assert.Equal(0.10, Bazaar.VersionChance(2, 50), 10);                                  // start of arc 2
        Assert.Equal(0.40, Bazaar.VersionChance(5, 180), 10);                                 // end of the final arc
        Assert.Equal(0.10 + 0.30 * 50 / 130.0, Bazaar.VersionChance(3, 100), 10);             // a line in the level
        Assert.True(Bazaar.VersionChance(2, 100) > Bazaar.VersionChance(2, 60));              // rises with level
        Assert.Equal(0.40, Bazaar.VersionChance(5, 250), 10);                                 // clamped above
    }

    // storm bazaar at lane 1: one base card (storm.k) plus its B and C, and six plain base fillers so the slots are never forced to take a version.
    private const string VersionFile = """
    {"format":"wizardsduel-roguelike-pools","version":1,"spells":{"universal":{},"pools":{}},
     "bazaar":{"universal":{},"pools":{"storm":{"1":["storm.k","storm.k.b","storm.k.c","storm.f0","storm.f1","storm.f2","storm.f3","storm.f4","storm.f5"]}},"prices":{}},
     "gear":{"pools":{}}}
    """;

    private static ContentPack VersionPack() => Pack(new[]
    {
        Dmg("storm.k", "storm", 1, 1), Ver("storm.k.b", "storm", "storm.k", 1, 1), Ver("storm.k.c", "storm", "storm.k", 1, 1),
    }.Concat(Enumerable.Range(0, 6).Select(i => Dmg($"storm.f{i}", "storm", 1, 1))).ToArray());

    [Fact]
    public void E4d_Arc1StocksNoVersions_Arc2CanStockThem()
    {
        var pack = Applied(VersionPack(), VersionFile);
        // Arc 1: no version card on the school tab for any seed.
        for (int seed = 0; seed < 200; seed++)
        {
            var run = Fx.RunOf("storm", 50, seed: seed, arc: 1) with { };
            Assert.DoesNotContain(Bazaar.Stock(run, Baz(50), pack).SchoolSpells, o => o.Spell.VersionOf is not null);
        }
        // CONTROL: from Arc 2 a version DOES turn up across seeds (and Arc 1 never did above).
        bool any = false;
        for (int seed = 0; seed < 200 && !any; seed++)
            any = Bazaar.Stock(Fx.RunOf("storm", 60, seed: seed, arc: 2), Baz(60), pack).SchoolSpells.Any(o => o.Spell.VersionOf is not null);
        Assert.True(any);
    }

    [Fact]
    public void E4d_VersionRateRisesWithLevelFromArc2()
    {
        // A big pool so a draw never runs out of base OR version cards: 20 base fillers and 20 versions at lane 1. The share of drawn school-tab offers that are versions should track VersionChance.
        var baseIds = Enumerable.Range(0, 20).Select(i => $"storm.b{i}").ToArray();
        var verIds = Enumerable.Range(0, 20).Select(i => $"storm.v{i}.b").ToArray();
        var spells = baseIds.Select(id => Dmg(id, "storm", 1, 1)).Concat(verIds.Select(id => Ver(id, "storm", "storm.b0", 1, 1))).ToArray();
        string ids = string.Join(",", baseIds.Concat(verIds).Select(id => $"\"{id}\""));
        var pack = Applied(Pack(spells),
            "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{\"storm\":{\"1\":[" + ids + "]}},\"prices\":{}},\"gear\":{\"pools\":{}}}");

        double Rate(int arc, int level)
        {
            int versions = 0, total = 0;
            for (int seed = 0; seed < 1200; seed++)
            {
                foreach (var o in Bazaar.Stock(Fx.RunOf("storm", level, seed: seed, arc: arc), Baz(level), pack).SchoolSpells)
                {
                    total++;
                    if (o.Spell.VersionOf is not null) versions++;
                }
            }
            return (double)versions / total;
        }

        double arc2 = Rate(2, 50);     // expect ~0.10
        double arc3 = Rate(3, 100);    // expect ~0.2154
        Assert.InRange(arc2, 0.08, 0.12);
        Assert.InRange(arc3, 0.19, 0.24);
        Assert.True(arc3 > arc2);      // CONTROL: the rate rises with level
        Assert.Equal(0.0, Rate(1, 50));   // CONTROL: Arc 1 is exactly 0
    }
}
