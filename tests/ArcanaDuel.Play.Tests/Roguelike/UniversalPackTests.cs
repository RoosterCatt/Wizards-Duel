using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// U25 (user 2026-12-11): the Universal spell pack, in both games. The draft's Universal pack and the roguelike's Universal dungeon pack hold only the cards of the Universal spell pool.
/// Cross-play: the draft reads the build-time snapshot (<see cref="SampleContent.UniversalPoolIds"/>) so it is the same on every computer; the roguelike reads the live pool file when one is
/// attached (<see cref="RunPools.UniversalSpellLane"/>, re-levelled to the lane), and falls back to the same snapshot when there is none (E3e). Every pack and pool is built by hand so the
/// expected sets are worked out from the list, not read back from the code under test. Each rule has a control that would be red if the rule broke.
/// </summary>
public class UniversalPackTests
{
    // ---- builders (the style of RewardUniversalAndVersionTests) ----
    private static Spell Dmg(string id, string school, int? level = null, string? versionOf = null) =>
        new(id, id, school, 1, 1.0, new DamageEffect(10)) { Level = level, VersionOf = versionOf };
    private static ContentPack Pack(params Spell[] spells) => new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), spells);
    private static ContentPack Applied(ContentPack basePack, string json) => RunPools.Apply(basePack, RunPools.Parse(json)!);
    private static Run RunAt(int level) => Fx.RunOf("storm", level);
    private static string[] Ids(IEnumerable<Spell> cards) => cards.Select(s => s.Id).ToArray();

    // ============================================================ 1: the embedded snapshot is intact ============================================================

    /// <summary>A sanity pin: a bad snapshot (wrong count, missing lane, reshuffled lane map) is caught here before any draw relies on it.</summary>
    [Fact]
    public void TheSnapshot_Has104Ids_Across25Lanes_AndLane1IsTheFourLowestUniversals()
    {
        Assert.Equal(104, SampleContent.UniversalPoolIds.Count);        // the whole flat set
        Assert.Equal(25, SampleContent.UniversalPool.Count);            // the lane count
        Assert.Contains("life.kind-word", SampleContent.UniversalPool[1]);
        Assert.Contains("balance.muted-resolve", SampleContent.UniversalPool[1]);
        // The flat set is the union of the lanes (no id lost or doubled when the lanes were flattened).
        Assert.Equal(SampleContent.UniversalPoolIds.OrderBy(x => x), SampleContent.UniversalPool.SelectMany(l => l.Value).Distinct().OrderBy(x => x));
        // CONTROL: lane 1 holds the lowest universals only, not an id the file places higher (death.bad-smell is lane 10) -> the lane map really is read, not a flat dump into lane 1.
        Assert.DoesNotContain("death.bad-smell", SampleContent.UniversalPool[1]);
        Assert.Contains("death.bad-smell", SampleContent.UniversalPoolIds);
    }

    // ============================================================ 2: the DRAFT Universal pack is the snapshot ============================================================

    /// <summary>The draft's Universal pack (cross-play) draws only cards whose id is in the snapshot; a card outside it is never drawn.</summary>
    [Fact]
    public void DraftUniversalPack_DrawsOnlySnapshotCards_AndTheFilterIsLoadBearing()
    {
        var pack = SampleContent.StarterPack;
        var universal = new PackKind(PackTheme.Universal);
        var drawn = Enumerable.Range(0, 400).SelectMany(i => Draft.OpenOne(pack, universal, 180, new System.Random(i))).ToArray();

        Assert.NotEmpty(drawn);
        Assert.All(drawn, s => Assert.Contains(s.Id, SampleContent.UniversalPoolIds));   // every card is a universal-pool card
        Assert.True(drawn.Select(s => s.Id).Distinct().Count() > 1);                      // not one card over and over: the pool is really sampled

        // CONTROL: the filter does work. A FIRE school pack draws fire cards, none of which are in the snapshot (no fire id is universal), so non-universal cards both EXIST and are drawable
        // elsewhere -> the Universal pack's "all in the snapshot" above is not vacuously true.
        var fire = Enumerable.Range(0, 400).SelectMany(i => Draft.OpenOne(pack, new PackKind(PackTheme.School, "fire", 180), 180, new System.Random(i))).ToArray();
        Assert.Contains(fire, s => !SampleContent.UniversalPoolIds.Contains(s.Id));
        Assert.All(drawn, s => Assert.DoesNotContain(s.Id, fire.Where(f => !SampleContent.UniversalPoolIds.Contains(f.Id)).Select(f => f.Id)));
    }

    // ============================================================ 3: the ROGUELIKE Universal pack WITH a pool file ============================================================

    /// <summary>With a pool file the roguelike's Universal pack is the file's Universal spell pool, each card re-levelled to its lane, lanes 1..run.Level only, no version.</summary>
    [Fact]
    public void RoguelikeUniversalPack_WithFile_IsTheFilesUniversalPool_ReLevelled_BelowTheRunLevel_NoVersions()
    {
        // u.a/u.b/u.c sit at lane 10 (eligible for a level-10 run). u.high is lane 50 (above a level-10 run). u.ver is a version at lane 10. school.only is in a SCHOOL pool, not universal.
        var pack = Applied(Pack(
                Dmg("u.a", "balance", 1), Dmg("u.b", "ice", 1), Dmg("u.c", "life", 1),
                Dmg("u.high", "death", 1),
                Dmg("u.ver", "balance", 1, "u.a"),
                Dmg("school.only", "storm", 1)),
            """
            {"format":"wizardsduel-roguelike-pools","version":1,
             "spells":{"universal":{"10":["u.a","u.b","u.c","u.ver"],"50":["u.high"]},"pools":{"storm":{"10":["school.only"]}}},
             "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
            """);
        var pools = RunPools.Of(pack)!;
        var run = RunAt(10);

        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 500; seed++)
            foreach (var card in Rewards.PackOfKind(run, pack, Rewards.UniversalKind, seed))
            {
                Assert.NotNull(pools.UniversalSpellLane(card.Id));           // a universal-pool card
                Assert.Equal(pools.UniversalSpellLane(card.Id), card.Level); // re-levelled to its lane
                Assert.True(card.Level <= run.Level, card.Id);               // the lane is at or below the run's level
                Assert.Null(card.VersionOf);                                 // never a version
                seen.Add(card.Id);
            }
        Assert.Equal(new[] { "u.a", "u.b", "u.c" }, seen.Order().ToArray());

        // CONTROL (lane > level): u.high is a full universal-pool card, kept out of a level-10 run ONLY by its lane 50. Raise the run to 50 and its band (50) holds u.high alone, so it appears.
        Assert.Equal(50, pools.UniversalSpellLane("u.high"));
        var atFifty = new HashSet<string>();
        for (int seed = 1; seed <= 50; seed++) foreach (var c in Rewards.PackOfKind(RunAt(50), pack, Rewards.UniversalKind, seed)) atFifty.Add(c.Id);
        Assert.Equal(new[] { "u.high" }, atFifty.Order().ToArray());

        // CONTROL (version guard): u.ver is in the pool at lane 10 (<= 10) and rewardable but for VersionOf -> only the guard keeps it out.
        Assert.Equal(10, pools.UniversalSpellLane("u.ver"));
        Assert.NotNull(pack.Spell("u.ver").VersionOf);
        Assert.DoesNotContain("u.ver", seen);
        // CONTROL (not universal): school.only is in a school pool, so it has no universal lane and is never a universal reward.
        Assert.Null(pools.UniversalSpellLane("school.only"));
        Assert.DoesNotContain("school.only", seen);
    }

    // ============================================================ 4: the ROGUELIKE Universal pack WITHOUT a pool file (E3e snapshot fallback) ============================================================

    /// <summary>With no pool file the roguelike's Universal pack falls back to the embedded snapshot: every drawn id is in the snapshot, at the card's own level 1..run.Level, no version.</summary>
    [Fact]
    public void RoguelikeUniversalPack_WithoutFile_IsTheSnapshot_OwnLevel_NoVersions()
    {
        // Real snapshot ids, hand-levelled. In the no-file path eligibility is the card's OWN level (not a lane) and snapshot membership. death.bad-smell (own level 50) is above a level-10 run.
        // balance.steady-hand is a snapshot id marked here as a version, to exercise the VersionOf guard (the snapshot has no version ids of its own). fire.plain is not in the snapshot at all.
        var pack = Pack(
            Dmg("life.kind-word", "life", 10),
            Dmg("balance.muted-resolve", "balance", 10),
            Dmg("ice.bastion-pane", "ice", 10),
            Dmg("death.bad-smell", "death", 50),
            Dmg("balance.steady-hand", "balance", 10, "life.kind-word"),
            Dmg("fire.plain", "fire", 10));
        Assert.Null(RunPools.Of(pack));           // no file: the fallback path
        var run = RunAt(10);

        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 500; seed++)
            foreach (var card in Rewards.PackOfKind(run, pack, Rewards.UniversalKind, seed))
            {
                Assert.Contains(card.Id, SampleContent.UniversalPoolIds);     // a snapshot card
                Assert.InRange(card.Level!.Value, 1, run.Level);              // its own level, 1..run.Level
                Assert.Null(card.VersionOf);                                  // never a version
                seen.Add(card.Id);
            }
        Assert.Equal(new[] { "balance.muted-resolve", "ice.bastion-pane", "life.kind-word" }, seen.Order().ToArray());

        // CONTROL (above level): death.bad-smell is a snapshot id kept out of a level-10 run ONLY by its own level 50. A level-50 run's band (50) holds it alone, so it appears.
        Assert.Contains("death.bad-smell", SampleContent.UniversalPoolIds);
        var atFifty = new HashSet<string>();
        for (int seed = 1; seed <= 50; seed++) foreach (var c in Rewards.PackOfKind(RunAt(50), pack, Rewards.UniversalKind, seed)) atFifty.Add(c.Id);
        Assert.Equal(new[] { "death.bad-smell" }, atFifty.Order().ToArray());

        // CONTROL (version guard): balance.steady-hand is a snapshot id, own level 10 (<= 10), rewardable but for VersionOf -> only the guard keeps it out.
        Assert.Contains("balance.steady-hand", SampleContent.UniversalPoolIds);
        Assert.NotNull(pack.Spell("balance.steady-hand").VersionOf);
        Assert.DoesNotContain("balance.steady-hand", seen);
        // CONTROL (snapshot membership): fire.plain is not in the snapshot, so it is never a universal reward though its level and school would otherwise allow it.
        Assert.DoesNotContain("fire.plain", SampleContent.UniversalPoolIds);
        Assert.DoesNotContain("fire.plain", seen);
    }

    // ============================================================ 5: determinism (the cross-play guarantee) ============================================================

    /// <summary>The same seed gives the same pack, in both games; a different seed gives a different one.</summary>
    [Fact]
    public void UniversalPacks_AreDeterministic_SameSeedSamePack_InBothGames()
    {
        // Draft: the same Random seed re-opens the identical pack; another seed does not.
        var pack = SampleContent.StarterPack;
        var universal = new PackKind(PackTheme.Universal);
        Assert.Equal(Ids(Draft.OpenOne(pack, universal, 180, new System.Random(7))), Ids(Draft.OpenOne(pack, universal, 180, new System.Random(7))));
        var draftSeqs = Enumerable.Range(0, 20).Select(i => string.Join(",", Ids(Draft.OpenOne(pack, universal, 180, new System.Random(i))))).ToArray();
        Assert.True(draftSeqs.Distinct().Count() > 1, "draft packs did not vary across seeds");

        // PackOfKind (roguelike): a hand pool of eight lane-10 universals so a level-10 pack of five varies by seed. Same seed identical, and the seeds do not all agree.
        var filePack = Applied(Pack(
                Dmg("u.0", "balance", 1), Dmg("u.1", "ice", 1), Dmg("u.2", "life", 1), Dmg("u.3", "death", 1),
                Dmg("u.4", "balance", 1), Dmg("u.5", "ice", 1), Dmg("u.6", "life", 1), Dmg("u.7", "death", 1)),
            """
            {"format":"wizardsduel-roguelike-pools","version":1,
             "spells":{"universal":{"10":["u.0","u.1","u.2","u.3","u.4","u.5","u.6","u.7"]},"pools":{}},
             "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
            """);
        var run = RunAt(10);
        Assert.Equal(Ids(Rewards.PackOfKind(run, filePack, Rewards.UniversalKind, 42)), Ids(Rewards.PackOfKind(run, filePack, Rewards.UniversalKind, 42)));
        var packSeqs = Enumerable.Range(1, 20).Select(seed => string.Join(",", Ids(Rewards.PackOfKind(run, filePack, Rewards.UniversalKind, seed)))).ToArray();
        Assert.True(packSeqs.Distinct().Count() > 1, "roguelike universal packs did not vary across seeds");
    }
}
