using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// E3 W1 (Play rules only). Three changes, each with a control that would be red without the change:
/// (A) RunPools.UniversalSpellLane/UniversalSpellIds expose the file's Universal spell pool;
/// (B) the win-pick special slot's "universal support" side = the SUPPORT cards of the file's Universal pool (user 2026-12-11, GC), not the old IsUniversalCharm test, and Special still
///     consumes exactly three rolls so the rest of the pick is not shifted;
/// (C) spellement versions (VersionOf is not null) are never offered by any reward path, with or without a pool file.
/// Every pack and pool is built by hand here so the expected sets are worked out from the list, not read back from the code under test.
/// </summary>
public class RewardUniversalAndVersionTests
{
    // ---- builders ----
    private static Spell Dmg(string id, string school, int pips = 1, int? level = null, string? versionOf = null) =>
        new(id, id, school, pips, 1.0, new DamageEffect(10)) { Level = level, VersionOf = versionOf };
    private static Spell Heal(string id, string school, int pips = 2, int? level = null, string? versionOf = null) =>
        new(id, id, school, pips, 1.0, new HealEffect(100)) { Level = level, VersionOf = versionOf };
    private static Spell Trap(string id, string school, int pips = 1, int? level = null) =>
        new(id, id, school, pips, 1.0, new TrapEffect(0.25)) { Level = level };
    private static Spell Ench(string id, string school, int level, string? versionOf = null) =>
        new(id, id, school, 0, 1.0, new EnchantEffect { Damage = 10 }) { Level = level, VersionOf = versionOf };

    private static ContentPack Pack(params Spell[] spells) => new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), spells);
    private static ContentPack Applied(ContentPack basePack, string json) => RunPools.Apply(basePack, RunPools.Parse(json)!);
    private static Run Storm(int level) => Fx.RunOf("storm", level);

    // ============================================================ A: the Universal-pool accessors ============================================================

    [Fact]
    public void A_UniversalSpellLaneAndIds_ExposeTheUniversalPool_NullWhenAbsent()
    {
        var pools = RunPools.Parse("""
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"3":["sun.u","death.mend"],"10":["ice.bolt"]},"pools":{"storm":{"5":["storm.a"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """)!;
        Assert.Equal(3, pools.UniversalSpellLane("sun.u"));
        Assert.Equal(3, pools.UniversalSpellLane("death.mend"));
        Assert.Equal(10, pools.UniversalSpellLane("ice.bolt"));
        Assert.Null(pools.UniversalSpellLane("storm.a"));          // in a SCHOOL pool only, not the Universal pool
        Assert.Null(pools.UniversalSpellLane("nope"));
        Assert.Equal(new[] { "death.mend", "ice.bolt", "sun.u" }, pools.UniversalSpellIds().Order().ToArray());
        Assert.DoesNotContain("storm.a", pools.UniversalSpellIds());   // the school pool is not the Universal pool
    }

    // ============================================================ B: the universal-support side of the special slot ============================================================

    [Fact]
    public void B_UniversalSupportSide_WithFile_IsTheUniversalPoolsSupportCards_IncludingOtherSchools()
    {
        // storm run. The Universal pool holds death.mend (a DEATH heal: a SUPPORT card of ANOTHER of the seven schools; IsUniversalCharm rejects it) and ice.bolt (a damage card: not support).
        // The storm pool holds the attacks and one own-school heal. sun.trap is a schoolless 1-pip trap (a genuine IsUniversalCharm) but is in NO file pool, so it is not eligible with a file.
        // (A separate noFile pack instance: RunPools.Apply with no gear attaches the pools to the SAME pack instance it is given, so the pack passed to Apply is a file pack.)
        Spell[] Spells() => new[]
        {
            Dmg("storm.atk1", "storm", 1, 1), Dmg("storm.atk2", "storm", 1, 1), Dmg("storm.atk3", "storm", 1, 1),
            Heal("storm.ownheal", "storm", 2, 1),
            Heal("death.mend", "death", 2, 1),
            Trap("sun.trap", "sun", 1, 1),
            Dmg("ice.bolt", "ice", 1, 1),
        };
        var noFile = Pack(Spells());
        var file = Applied(Pack(Spells()), """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"1":["death.mend","ice.bolt"]},"pools":{"storm":{"1":["storm.atk1","storm.atk2","storm.atk3","storm.ownheal"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """);

        // The death heal is NOT an IsUniversalCharm (a seven-school heal) -> the OLD rule could never have placed it on the universal-support side.
        Assert.False(Rewards.IsUniversalCharm(noFile.Spell("death.mend")));

        // WITH FILE: across seeds the special slot's universal-support side yields the other-school death support card.
        var withFile = new HashSet<string>();
        for (int seed = 1; seed <= 3000; seed++) withFile.Add(Rewards.SpecialCard(Storm(50), file, seed)!.Id);
        Assert.Contains("death.mend", withFile);                   // the other-school support card CAN be the universal-support pick (the new rule)
        Assert.DoesNotContain("ice.bolt", withFile);               // a damage card is not support: never the special slot
        Assert.DoesNotContain("sun.trap", withFile);               // sun.trap is not in the file's pools, so not eligible with a file

        // CONTROL (no file): the universal-support side is the old IsUniversalCharm set -> only sun.trap; the death support card never appears (not even eligible).
        var noFileSeen = new HashSet<string>();
        for (int seed = 1; seed <= 3000; seed++) noFileSeen.Add(Rewards.SpecialCard(Storm(50), noFile, seed)!.Id);
        Assert.Contains("sun.trap", noFileSeen);
        Assert.DoesNotContain("death.mend", noFileSeen);
        Assert.All(noFileSeen, id => Assert.True(id.StartsWith("storm.") || id == "sun.trap", id));   // own-school storm or the one universal charm, never an other-school support card
    }

    private sealed class Counting : IRandom
    {
        private readonly IRandom _inner;
        public int Count;
        public Counting(IRandom inner) => _inner = inner;
        public double NextDouble() { Count++; return _inner.NextDouble(); }
    }

    [Fact]
    public void B_Special_ConsumesExactlyThreeRolls_WithAndWithoutAFile_AndDoesNotShiftTheRestOfThePick()
    {
        // A pack that reaches every branch of Special: enchants, own support, and the universal-support side (file: death.mend; no file: sun.trap). A separate noFile instance (see the Apply note above).
        Spell[] Spells() => new[]
        {
            Dmg("storm.atk1", "storm", 1, 5), Dmg("storm.atk2", "storm", 1, 5), Dmg("storm.atk3", "storm", 1, 5),
            Heal("storm.ownheal", "storm", 2, 5),
            Heal("death.mend", "death", 2, 5),
            Trap("sun.trap", "sun", 1, 5),
            Ench("sun.ench", "sun", 5),
        };
        var noFile = Pack(Spells());
        var file = Applied(Pack(Spells()), """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"5":["death.mend","sun.ench"]},"pools":{"storm":{"5":["storm.atk1","storm.atk2","storm.atk3","storm.ownheal"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """);

        // Exactly three NextDouble calls (kind, pool, at), whatever the branch and whether or not a file is present.
        foreach (var pack in new[] { noFile, file })
        {
            var run = Storm(50);
            var eligible = Rewards.Eligible(pack, run.School, run.Level);
            for (int seed = 1; seed <= 500; seed++)
            {
                var c = new Counting(new SeededRandom(seed));
                Rewards.Special(run, pack, eligible, c);
                Assert.Equal(3, c.Count);
            }
        }

        // The three rolls are load-bearing: re-deriving CardPick by advancing EXACTLY three rolls past the special, then drawing the other two and the insert, reproduces CardPick.
        var r = Storm(50);
        var elig = Rewards.Eligible(file, r.School, r.Level);
        int differ2 = 0, differ4 = 0;
        for (int seed = 1; seed <= 300; seed++)
        {
            var special = Rewards.SpecialCard(r, file, seed)!;
            var actual = Rewards.CardPick(r, file, seed).Select(s => s.Id).ToArray();
            Assert.Equal(actual, Rederive(elig, special, seed, advance: 3));
            if (!Rederive(elig, special, seed, advance: 2).SequenceEqual(actual)) differ2++;   // CONTROL: the wrong roll count re-derives a different pick
            if (!Rederive(elig, special, seed, advance: 4).SequenceEqual(actual)) differ4++;
        }
        Assert.True(differ2 > 0 && differ4 > 0, $"differ2={differ2} differ4={differ4}");
    }

    // CardPick from first principles: a fresh rng advanced <advance> rolls (the special's share), then Draw of the other two cards, then the insert roll.
    private static string[] Rederive(IReadOnlyList<Spell> eligible, Spell special, int seed, int advance)
    {
        var rng = new SeededRandom(seed);
        for (int i = 0; i < advance; i++) rng.NextDouble();
        var rest = Rewards.Draw(eligible.Where(s => s.Id != special.Id).ToArray(), Rewards.PickSize - 1, rng).Select(s => s.Id).ToList();
        int pos = (int)(rng.NextDouble() * (rest.Count + 1));
        rest.Insert(pos, special.Id);
        return rest.ToArray();
    }

    // ============================================================ C: versions are never rewards ============================================================

    private static readonly string[] AllKinds = Rewards.PackKinds.ToArray();
    private static bool IsVersion(Spell s) => s.VersionOf is not null;

    [Fact]
    public void C_Versions_AreNeverARewardFromAnyPath_WithFile()
    {
        var baseP = Pack(
            Dmg("storm.spark", "storm", 1, 1), Dmg("storm.spark.b", "storm", 1, 1, "storm.spark"), Dmg("storm.spark.c", "storm", 1, 1, "storm.spark"),
            Dmg("fire.bolt", "fire", 1, 1), Dmg("fire.bolt.b", "fire", 1, 1, "fire.bolt"),
            Heal("life.mend", "life", 2, 1), Heal("life.mend.b", "life", 2, 1, "life.mend"),
            Ench("sun.ench", "sun", 1), Ench("sun.ench.b", "sun", 1, "sun.ench"));
        var pack = Applied(baseP, """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"1":["life.mend","life.mend.b","sun.ench","sun.ench.b"]},
                   "pools":{"storm":{"1":["storm.spark","storm.spark.b","storm.spark.c"]},"fire":{"1":["fire.bolt","fire.bolt.b"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """);
        var pools = RunPools.Of(pack)!;

        // CONTROL (the guard is the ONLY thing keeping versions out): each version is rewardable in every other way and the file places it in a pool at lane 1 (<= every tested level).
        foreach (var vid in new[] { "storm.spark.b", "storm.spark.c", "fire.bolt.b", "life.mend.b", "sun.ench.b" })
        {
            var s = pack.Spell(vid);
            Assert.True(s.GoesInDecks && !s.ItemOnly, vid);
            Assert.NotNull(s.VersionOf);
            Assert.Equal(1, pools.AnySpellLane(vid));
        }

        foreach (int level in new[] { 1, 10, 50, 180 })
            foreach (string school in new[] { "storm", "fire", "life" })
            {
                var run = Fx.RunOf(school, level);
                for (int seed = 1; seed <= 150; seed++)
                {
                    Assert.DoesNotContain(Rewards.CardPick(run, pack, seed), IsVersion);
                    Assert.DoesNotContain(Rewards.Pack(run, pack, seed), IsVersion);
                    Assert.DoesNotContain(Rewards.LevelUpPick(run, pack, seed), IsVersion);
                    var ss = Rewards.SchoolSpell(run, pack, seed);
                    if (ss is not null) Assert.False(IsVersion(ss), ss.Id);
                    foreach (string kind in AllKinds)
                        Assert.DoesNotContain(Rewards.PackOfKind(run, pack, kind, seed), IsVersion);
                }
            }

        // The base (non-version) cards ARE offered -> the reward paths work; only the versions are filtered out.
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 400; seed++)
        {
            foreach (var s in Rewards.CardPick(Storm(50), pack, seed)) seen.Add(s.Id);
            foreach (string kind in AllKinds)
                foreach (var s in Rewards.PackOfKind(Storm(50), pack, kind, seed)) seen.Add(s.Id);
        }
        Assert.Contains("storm.spark", seen);
        Assert.Contains("fire.bolt", seen);     // through the fire PackOfKind
        Assert.Contains("life.mend", seen);     // through the support/universal packs
    }

    [Fact]
    public void C_Versions_AreNeverARewardFromAnyPath_WithoutAFile()
    {
        // No file: eligibility is by the card's own level and school. The versions share the base card's level and school, so but for the VersionOf guard they would be offered.
        var pack = Pack(
            Dmg("storm.spark", "storm", 1, 5), Dmg("storm.spark.b", "storm", 1, 5, "storm.spark"),
            Heal("storm.heal", "storm", 2, 5), Heal("storm.heal.b", "storm", 2, 5, "storm.heal"),
            Ench("sun.ench", "sun", 5), Ench("sun.ench.b", "sun", 5, "sun.ench"),
            Trap("sun.trap", "sun", 1, 5));

        // CONTROL: the version is rewardable but for the guard (own level 5 <= the tested levels, own school/universal, goes in decks).
        var v = pack.Spell("storm.spark.b");
        Assert.True(v.GoesInDecks && !v.ItemOnly && v.Level == 5 && v.VersionOf is not null);

        foreach (int level in new[] { 5, 50 })
            for (int seed = 1; seed <= 300; seed++)
            {
                var run = Storm(level);
                Assert.DoesNotContain(Rewards.CardPick(run, pack, seed), IsVersion);
                Assert.DoesNotContain(Rewards.Pack(run, pack, seed), IsVersion);
                Assert.DoesNotContain(Rewards.LevelUpPick(run, pack, seed), IsVersion);
                var ss = Rewards.SchoolSpell(run, pack, seed);
                if (ss is not null) Assert.False(IsVersion(ss), ss.Id);
                foreach (string kind in AllKinds)
                    Assert.DoesNotContain(Rewards.PackOfKind(run, pack, kind, seed), IsVersion);
            }

        // The base cards are still offered.
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 400; seed++)
        {
            foreach (var s in Rewards.CardPick(Storm(50), pack, seed)) seen.Add(s.Id);
            foreach (string kind in AllKinds)
                foreach (var s in Rewards.PackOfKind(Storm(50), pack, kind, seed)) seen.Add(s.Id);
        }
        Assert.Contains("storm.spark", seen);
        Assert.Contains("storm.heal", seen);
    }
}
