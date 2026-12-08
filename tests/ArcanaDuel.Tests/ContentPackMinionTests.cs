using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The <c>minions</c> and <c>minionSpells</c> of a card file and the cards that bring them.</summary>
public class ContentPackMinionTests
{
    private const string Bob = """{ "id": "m.bob", "name": "Bob", "school": "fire", "rank": 2, "ways": [ [ { "spells": ["m.poke", "fire.zap"], "pick": "new" }, {}, { "spells": ["m.hat"], "aim": "either" } ], [ { "spells": ["m.hat"], "aim": "self" }, { "spells": ["fire.zap", "m.poke"], "pick": "first" } ] ] }""";
    private const string Ann = """{ "id": "m.ann", "name": "Ann", "school": "fire", "rank": 3, "ways": [ [ { "spells": ["fire.zap"] } ] ] }""";
    private const string Own = """
        { "id": "m.poke", "name": "Poke", "school": "fire", "pipCost": 0, "accuracy": 1, "targetMode": "singleEnemy", "effects": [ { "type": "spike", "percent": 0.45, "schools": ["fire"] } ] },
        { "id": "m.hat", "name": "Hat", "school": "fire", "pipCost": 0, "accuracy": 1, "targetMode": "selfOrAlly", "effects": [ { "type": "shield", "percent": 0.6 } ] }
        """;

    private static string Card(string id, string rest) => $"{{ \"id\": \"fire.{id}\", \"name\": \"{id}\", \"school\": \"fire\", \"pipCost\": 1, \"accuracy\": 1, {rest} }}";

    private static string Pack(string minions, string cards, string own = Own) => ContentPackLoaderTests.TinyPack
        .Replace("\"dot\", \"perTick\": 5, \"ticks\": 4 } ] }", "\"dot\", \"perTick\": 5, \"ticks\": 4 } ] }" + (cards == "" ? "" : ",\n" + cards))
        .Replace("\n  ]\n}", "\n  ],\n\"minionSpells\": [" + own + "],\n\"minions\": [" + minions + "]\n}");

    private static readonly string Cards = string.Join(",\n",
        Card("one", "\"targetMode\": \"self\", \"effects\": [ { \"type\": \"summon\", \"minions\": [\"m.bob\"] } ]"),
        Card("more", "\"x\": true, \"targetMode\": \"self\", \"effects\": [ { \"type\": \"summon\", \"minions\": [\"m.bob\", \"m.ann\"] } ]"),
        Card("luck", "\"targetMode\": \"self\", \"effects\": [ { \"type\": \"oneOf\", \"of\": [ { \"type\": \"summon\", \"minions\": [\"m.bob\"] }, { \"type\": \"summon\", \"minions\": [\"m.ann\"] } ] } ]"),
        Card("hit", "\"targetMode\": \"singleEnemy\", \"effects\": [ { \"type\": \"damage\", \"amount\": 9 } ], \"casterEffects\": [ { \"type\": \"summon\", \"minions\": [\"m.ann\"] } ]"),
        Card("bye", "\"targetMode\": \"ownMinion\", \"effects\": [ { \"type\": \"sacrifice\" } ], \"casterEffects\": [ { \"type\": \"heal\", \"amount\": 350 } ]"),
        Card("again", "\"targetMode\": \"ownMinion\", \"effects\": [ { \"type\": \"restartMinion\" }, { \"type\": \"swapAll\" } ]"),
        Card("lend", "\"targetMode\": \"enemyMinion\", \"effects\": [ { \"type\": \"borrow\", \"count\": 2 } ]"),
        Card("sap", "\"targetMode\": \"enemyMinion\", \"effects\": [ { \"type\": \"trade\", \"needs\": [ { \"what\": \"minionRank\" } ], \"then\": [ { \"type\": \"blade\", \"percent\": 0.35 } ], \"toCaster\": true } ]"));

    [Fact]
    public void They_are_read_and_written_again()
    {
        var pack = ContentPackLoader.Load(Pack(Bob + "," + Ann, Cards));
        Assert.Equal(["m.bob", "m.ann"], pack.Minions.Select(m => m.Id));
        Assert.Equal(["m.poke", "m.hat"], pack.MinionSpells.Select(s => s.Id));
        Assert.DoesNotContain(pack.Spells, s => s.Id.StartsWith("m.", StringComparison.Ordinal));
        Assert.Equal("Hat", pack.AnySpell("m.hat")!.Name);
        Assert.Equal("Zap", pack.AnySpell("fire.zap")!.Name);

        var bob = pack.Minions[0];
        Assert.Equal(("Bob", "fire", 2, 2), (bob.Name, bob.SchoolId, bob.Rank, bob.Casts));
        Assert.Equal([MinionPick.New, MinionPick.Any, MinionPick.Any], bob.Ways[0].Select(s => s.Pick));
        Assert.Equal([MinionAim.Wizard, MinionAim.Wizard, MinionAim.Either], bob.Ways[0].Select(s => s.Aim));
        Assert.Equal([2, 0, 1], bob.Ways[0].Select(s => s.Spells.Count));
        Assert.Equal((MinionPick.First, MinionAim.Self), (bob.Ways[1][1].Pick, bob.Ways[1][0].Aim));
        Assert.Equal(new SpikeEffect(0.45, ["fire"]).Percent, Assert.IsType<SpikeEffect>(bob.Ways[0][0].Spells[0].Effects[0]).Percent);

        SummonEffect Brings(string id) => pack.Spell(id).Summons.ToArray() is var kinds && kinds.All(k => k.Name != "" && k.Ways.Count > 0) ? new SummonEffect(kinds) : throw new InvalidOperationException(id);
        Assert.Equal(["Bob"], Brings("fire.one").Kinds.Select(k => k.Name));
        Assert.Equal(["Bob", "Ann"], Brings("fire.more").Kinds.Select(k => k.Name));
        Assert.Equal(["Bob", "Ann"], Brings("fire.luck").Kinds.Select(k => k.Name));
        Assert.Equal(["Ann"], Brings("fire.hit").Kinds.Select(k => k.Name));
        Assert.Equal((2, null), (pack.Spell("fire.more").MostPips, pack.Spell("fire.one").MostPips));
        Assert.Equal((TargetMode.OwnMinion, TargetMode.EnemyMinion), (pack.Spell("fire.bye").Mode, pack.Spell("fire.lend").Mode));
        Assert.IsType<SacrificeEffect>(pack.Spell("fire.bye").Effects[0]);
        Assert.IsType<RestartMinionEffect>(pack.Spell("fire.again").Effects[0]);
        Assert.IsType<SwapAllEffect>(pack.Spell("fire.again").Effects[1]);
        Assert.Equal(new BorrowEffect(2), pack.Spell("fire.lend").Effects[0]);
        Assert.Equal(Thing.MinionRank, Assert.IsType<TradeEffect>(pack.Spell("fire.sap").Effects[0]).Needs[0].What);

        ContentPackStructuralAssert.AssertEqual(pack, ContentPackLoader.Load(ContentPackWriter.Serialize(pack)));
        Assert.DoesNotContain("minion", ContentPackWriter.Serialize(ContentPackLoader.Load(ContentPackLoaderTests.TinyPack)));
    }

    [Theory]
    [InlineData("\"rank\": 3", "\"rank\": 0", "minion 'm.ann': rank must be >= 1 (was 0)")]
    [InlineData("\"name\": \"Ann\"", "\"name\": \"\"", "minion 'm.ann': missing required field 'name'")]
    [InlineData("\"name\": \"Ann\", \"school\": \"fire\"", "\"name\": \"Ann\", \"school\": \"jam\"", "minion 'm.ann': unknown school 'jam'")]
    [InlineData("\"id\": \"m.ann\"", "\"id\": \"m.bob\"", "minion 'm.bob': duplicate minion id 'm.bob'")]
    [InlineData("[ { \"spells\": [\"fire.zap\"] } ]", "[ {} ]", "minion 'm.ann': ways must have at least one list, each with a spell")]
    [InlineData("[ { \"spells\": [\"fire.zap\"] } ]", "[ { \"spells\": [\"fire.none\"] } ]", "minion 'm.ann': unknown spell 'fire.none'")]
    [InlineData("[ { \"spells\": [\"fire.zap\"] } ]", "[ { \"spells\": [\"fire.one\"] } ]", "minion 'm.ann': it cannot cast 'fire.one', which brings a minion")]
    [InlineData("[ { \"spells\": [\"fire.zap\"] } ]", "[ { \"spells\": [\"fire.zap\"] } ], [ { \"spells\": [\"fire.zap\"] }, { \"spells\": [\"fire.zap\"] } ]", "minion 'm.ann': all its ways must have the same number of spells")]
    [InlineData("\"pick\": \"new\"", "\"pick\": \"old\"", "minion 'm.bob': unknown pick 'old'")]
    [InlineData("\"aim\": \"either\"", "\"aim\": \"cat\"", "minion 'm.bob': unknown aim 'cat'")]
    [InlineData("\"minions\": [\"m.ann\"]", "\"minions\": [\"m.eve\"]", "spell 'fire.hit': unknown minion 'm.eve'")]
    [InlineData("\"minions\": [\"m.ann\"]", "\"minions\": []", "spell 'fire.hit': ")]
    [InlineData("\"minions\": [\"m.ann\"]", "\"minions\": [\"m.ann\", \"m.bob\"]", "spell 'fire.hit': only an x card brings one of several by its pips")]
    [InlineData("\"id\": \"m.hat\"", "\"id\": \"fire.zap\"", "duplicate")]
    [InlineData("\"percent\": 0.45", "\"percent\": 0", "minion spell 'm.poke'")]
    [InlineData("\"count\": 2", "\"count\": 0", "spell 'fire.lend'")]
    public void What_makes_no_sense_is_refused(string was, string now, string why)
    {
        string good = Pack(Bob + "," + Ann, Cards), bad = good.Replace(was, now);
        Assert.NotEqual(good, bad);
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(bad));
        Assert.Contains(ex.Errors, e => e.Contains(why));
    }

    [Fact]
    public void A_deck_cannot_hold_a_spell_of_a_minion()
    {
        string json = Pack(Bob + "," + Ann, Cards).Replace("\"minions\": [{", "\"decks\": [ { \"id\": \"d\", \"name\": \"D\", \"school\": \"fire\", \"cards\": [ { \"spell\": \"m.hat\", \"copies\": 1 } ] } ],\n\"minions\": [{");
        Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(json));
    }
}
