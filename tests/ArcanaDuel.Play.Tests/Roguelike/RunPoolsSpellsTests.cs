using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E7b/U41] The roguelike pool editor's <c>spells.edited</c> / <c>spells.custom</c> applied to the game — the spell analogue of the gear merge in <see cref="RunPoolsTests"/>. Each rule has a
/// hand-built JSON fixture (no disk, via <see cref="RunPools.Parse"/>) AND a control that fails if the rule breaks. An edited spell (same id) replaces the pack card in place; a custom spell is
/// appended; each merged spell is re-leveled to its website lane by the same E7 overlay as every pooled card. The <see cref="RunPools.CardLanes"/> school-by-field fix lets a <c>custom.spell.*</c>
/// id in a school pool take that school's lane. A run holding a vanished custom spell still builds a duel (no crash). The built-in (online) pack never sees custom/edited spells.
/// </summary>
public class RunPoolsSpellsTests
{
    private static Spell Dmg(string id, string school, int amount = 10, int pips = 1, int? level = null) =>
        new(id, id, school, pips, 1.0, TargetMode.SingleEnemy, new[] { new DamageEffect(amount) }) { Level = level };

    private static ContentPack Pack(params Spell[] spells) =>
        new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), spells);

    private static ContentPack Applied(ContentPack basePack, string json) => RunPools.Apply(basePack, RunPools.Parse(json)!);

    private static int Amount(Spell s) => ((DamageEffect)s.Effects[0]).Amount;

    // A base pack with two existing storm cards; the fixture edits one and adds a custom fire card placed in the fire pool at lane 5.
    private static ContentPack Base() => Pack(Dmg("storm.hit", "storm", 10, 2, 7), Dmg("storm.other", "storm", 10, 1, 3));

    private const string EditAndCustomFile = """
    {"format":"wizardsduel-roguelike-pools","version":1,
     "spells":{"universal":{},"pools":{"fire":{"5":["custom.spell.foo"]}},
               "edited":[{"id":"storm.hit","name":"Storm Hit","school":"storm","pipCost":2,"accuracy":1.0,"targetMode":"singleEnemy","effects":[{"type":"damage","amount":999}]}],
               "custom":[{"id":"custom.spell.foo","name":"Foo","school":"fire","pipCost":1,"accuracy":1.0,"targetMode":"singleEnemy","effects":[{"type":"damage","amount":50}]}]},
     "bazaar":{"universal":{},"pools":{},"prices":{}},
     "gear":{"pools":{}}}
    """;

    private const string NoSpellEdits = """
    {"format":"wizardsduel-roguelike-pools","version":1,
     "spells":{"universal":{},"pools":{}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
    """;

    [Fact]
    public void ReadAndMerge_EditedCarriesTheNewNumber_CustomIsPresent()
    {
        var pack = Applied(Base(), EditAndCustomFile);
        // The edited storm.hit now deals 999 (the website's new number), in place of the pack's 10. That IS what the engine casts (Spell.Effects).
        Assert.Equal(999, Amount(pack.Spell("storm.hit")));
        // The custom spell is in the pack, with its authored number.
        Assert.Equal(50, Amount(pack.Spell("custom.spell.foo")));

        // CONTROL: with no spell edits in the file, the edit does not happen and no custom appears (storm.hit keeps its 10; custom.spell.foo is absent).
        var plain = Applied(Base(), NoSpellEdits);
        Assert.Equal(10, Amount(plain.Spell("storm.hit")));
        Assert.Throws<KeyNotFoundException>(() => plain.Spell("custom.spell.foo"));
    }

    [Fact]
    public void NoSpellEdits_LeavesThePackSpellsReferenceIdentical()
    {
        // The real live-copy pool file (sha1 de479e8d...) carries NO spells.edited/custom (MEASURED), so Apply must leave Spells exactly as they were. A file with no spell edits is that case:
        // MergeSpells returns the pack unchanged, so the Spells list is the very same instance (byte-identical to today).
        var basePack = Base();
        var applied = RunPools.Apply(basePack, RunPools.Parse(NoSpellEdits)!);
        Assert.Same(basePack.Spells, applied.Spells);
        // CONTROL: a file WITH a spell edit does replace the list (so the "Same" above is a real guarantee, not vacuous).
        var edited = RunPools.Apply(basePack, RunPools.Parse(EditAndCustomFile)!);
        Assert.NotSame(basePack.Spells, edited.Spells);
    }

    [Fact]
    public void EditedReplacesInPlace_CustomAppended_CountMovesByExactlyOne()
    {
        var basePack = Base();
        int before = basePack.Spells.Count;
        var pack = Applied(basePack, EditAndCustomFile);
        // Edited replaces by id: the count does not grow for storm.hit. Custom appends exactly one. So total = before + 1.
        Assert.Equal(before + 1, pack.Spells.Count);
        Assert.Equal(1, pack.Spells.Count(s => s.Id == "storm.hit"));        // not duplicated
        Assert.Single(pack.Spells, s => s.Id == "custom.spell.foo");
        // The custom is appended AFTER the pack's cards (card-file order then custom), mirroring the gear merge.
        Assert.Equal("custom.spell.foo", pack.Spells[^1].Id);
    }

    [Fact]
    public void ABrokenSpellObjectIsSkipped_TheRestStillRead()
    {
        // One good custom, one malformed (missing pipCost AND an unknown targetMode): the broken one is dropped, the good one survives, and the edited spell still applies.
        const string file = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{},
                   "custom":[{"id":"custom.spell.good","name":"Good","school":"fire","pipCost":1,"accuracy":1.0,"targetMode":"singleEnemy","effects":[{"type":"damage","amount":7}]},
                             {"id":"custom.spell.bad","name":"Bad","school":"fire","accuracy":1.0,"targetMode":"nonsense","effects":[{"type":"damage","amount":7}]}]},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """;
        var pools = RunPools.Parse(file)!;
        Assert.Single(pools.CustomSpells);                                   // the malformed one never became a Spell
        Assert.Equal("custom.spell.good", pools.CustomSpells[0].Id);
        var pack = RunPools.Apply(Base(), pools);
        Assert.Equal(7, Amount(pack.Spell("custom.spell.good")));
        Assert.Throws<KeyNotFoundException>(() => pack.Spell("custom.spell.bad"));
        // CONTROL: the same object WITH a pipCost and a real targetMode does read (so the skip above is the validation, not a parse accident).
        const string fixedFile = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{},
                   "custom":[{"id":"custom.spell.bad","name":"Bad","school":"fire","pipCost":1,"accuracy":1.0,"targetMode":"singleEnemy","effects":[{"type":"damage","amount":7}]}]},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """;
        Assert.Single(RunPools.Parse(fixedFile)!.CustomSpells);
    }

    [Fact]
    public void CardLanes_SchoolByField_ACustomPrefixIdInASchoolPoolTakesThatSchoolsLane()
    {
        var pools = RunPools.Parse(EditAndCustomFile)!;
        // The fix: a `custom.spell.*` id placed in the fire pool resolves via the pool's school KEY, not the id prefix ("custom"). The old prefix path would miss the school pool and leave it out.
        Assert.Equal(5, pools.CardLanes()["custom.spell.foo"]);
        // ...and the merged spell's level box is that lane.
        var pack = RunPools.Apply(Base(), pools);
        Assert.Equal(5, pack.Spell("custom.spell.foo").Level);
        // CONTROL (the bug's symptom): if CardLanes still took the school from the id prefix, "custom" is no school, so the card would be absent from the map and its merged Level would be
        // null/blank, not 5. So a present key AND Level == 5 is exactly what the buggy prefix path could not produce.
        Assert.Contains("custom.spell.foo", pools.CardLanes().Keys);
        Assert.NotNull(pack.Spell("custom.spell.foo").Level);
    }

    [Fact]
    public void CardLanes_UniversalOnlyCustom_AndSchoolWinsOverUniversal()
    {
        // uni is only in the universal pool at lane 7; both is in BOTH the fire pool (5) and universal (7): school wins -> 5. (The school loop runs first and places it, then universal fills in.)
        const string file = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"7":["custom.spell.uni","custom.spell.both"]},"pools":{"fire":{"5":["custom.spell.both"]}},
                   "custom":[{"id":"custom.spell.uni","name":"U","school":"fire","pipCost":1,"accuracy":1.0,"targetMode":"singleEnemy","effects":[{"type":"damage","amount":3}]},
                             {"id":"custom.spell.both","name":"B","school":"fire","pipCost":1,"accuracy":1.0,"targetMode":"singleEnemy","effects":[{"type":"damage","amount":3}]}]},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """;
        var pools = RunPools.Parse(file)!;
        var lanes = pools.CardLanes();
        Assert.Equal(7, lanes["custom.spell.uni"]);                          // universal-only -> universal lane
        Assert.Equal(5, lanes["custom.spell.both"]);                         // school wins over universal
        var pack = RunPools.Apply(Base(), pools);
        Assert.Equal(7, pack.Spell("custom.spell.uni").Level);
        Assert.Equal(5, pack.Spell("custom.spell.both").Level);
        // CONTROL: the school win is not an accident of lane magnitude. Move the universal lane BELOW the school lane; school must still win (5), proving precedence not min.
        const string lowerUni = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"1":["custom.spell.both"]},"pools":{"fire":{"5":["custom.spell.both"]}},
                   "custom":[{"id":"custom.spell.both","name":"B","school":"fire","pipCost":1,"accuracy":1.0,"targetMode":"singleEnemy","effects":[{"type":"damage","amount":3}]}]},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """;
        Assert.Equal(5, RunPools.Parse(lowerUni)!.CardLanes()["custom.spell.both"]);
    }

    [Fact]
    public void ExistingCards_AreUnaffectedByTheCardLanesFix()
    {
        // The fix must not move existing cards (E7 verified prefix == school for them). A real storm card in the storm pool at lane 12 still resolves to 12 via the pool key.
        const string file = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{"storm":{"12":["storm.hit"]}}},"bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """;
        Assert.Equal(12, RunPools.Parse(file)!.CardLanes()["storm.hit"]);
    }

    [Fact]
    public void EditedPooledCard_ReLevelsToItsLane()
    {
        // storm.hit is edited AND sits in the storm pool at lane 20: the merged (edited) card re-levels to 20 (same id), proving an edited pooled card follows its website lane.
        const string file = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{"storm":{"20":["storm.hit"]}},
                   "edited":[{"id":"storm.hit","name":"Storm Hit","school":"storm","pipCost":2,"accuracy":1.0,"targetMode":"singleEnemy","effects":[{"type":"damage","amount":999}]}]},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """;
        var pack = Applied(Base(), file);
        Assert.Equal(999, Amount(pack.Spell("storm.hit")));
        Assert.Equal(20, pack.Spell("storm.hit").Level);                     // re-leveled to its lane
        // CONTROL: edited but NOT in any pool keeps its authored level (the base card's 7, carried by the unpooled overlay), not forced to a lane.
        const string noPool = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{},
                   "edited":[{"id":"storm.hit","name":"Storm Hit","school":"storm","pipCost":2,"accuracy":1.0,"targetMode":"singleEnemy","pvpLevel":7,"effects":[{"type":"damage","amount":999}]}]},
         "bazaar":{"universal":{},"pools":{},"prices":{}},"gear":{"pools":{}}}
        """;
        Assert.Equal(7, Applied(Base(), noPool).Spell("storm.hit").Level);
    }

    [Fact]
    public void Online_BuiltInPack_NeverSeesCustomOrEditedSpells()
    {
        // The online/net paths pass the built-in SampleContent.StarterPack (never a RunPack). It carries no pools and no custom spells, whatever a pool file holds.
        Assert.Null(RunPools.Of(SampleContent.StarterPack));
        Assert.DoesNotContain(SampleContent.StarterPack.Spells, s => s.Id.StartsWith("custom.spell.", StringComparison.Ordinal));
        // CONTROL (Pack != RunPack): applying the same file to a pack DOES add the custom spell, so the absence above is because online never calls Apply, not because the file is empty.
        var runPack = RunPools.Apply(SampleContent.StarterPack, RunPools.Parse(EditAndCustomFile)!);
        Assert.Contains(runPack.Spells, s => s.Id == "custom.spell.foo");
        Assert.NotNull(RunPools.Of(runPack));
        // The built-in pack is still untouched (Apply returns a new pack; it never mutates the base).
        Assert.DoesNotContain(SampleContent.StarterPack.Spells, s => s.Id == "custom.spell.foo");
    }

    [Fact]
    public void ARunHoldingAVanishedCustomSpell_StillBuildsADuel_NoCrash()
    {
        // A run saved with a custom spell in its deck that a later pushed pool file removed: the merged pack no longer has it. DuelSetup resolves every deck card with the loud pack.Spell, so
        // without the drop this throws KeyNotFoundException (MEASURED). Runs.DeckForPack drops the unknown-id card, exactly as an unknown worn gear piece is dropped, so the duel builds.
        var pack = SampleContent.StarterPack;                                // does NOT know "custom.spell.gone"
        var baseRun = Runs.New(1, "storm", 1, pack);
        var deck = baseRun.Deck! with { Cards = baseRun.Deck!.Cards.Append(new DeckCard("custom.spell.gone", 2)).ToArray() };
        var run = baseRun with { Level = 50, Deck = deck };
        var node = Fx.Node(50, EventKind.Duel, 3);

        var ex = Record.Exception(() =>
        {
            var rd = RunDuels.Duel(run, node, pack);
            DuelSetup.Build(pack, rd.Plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));
        });
        Assert.Null(ex);
        // The reconciled deck simply omits the vanished card; every surviving card is one the pack knows.
        var cleaned = Runs.DeckForPack(run, pack)!;
        Assert.DoesNotContain(cleaned.Cards, c => c.SpellId == "custom.spell.gone");
        Assert.All(cleaned.Cards, c => Assert.NotNull(pack.AnySpell(c.SpellId)));

        // CONTROL: a deck with only known cards is returned UNCHANGED (the same instance), so the drop only ever fires for a genuinely missing id.
        Assert.Same(baseRun.Deck, Runs.DeckForPack(baseRun with { Level = 50 }, pack));
    }
}
