using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The <c>shares</c> field of a card file: what a card does to two, three and four picked enemies.</summary>
public class ContentPackSplitTests
{
    private const string One = """{ "effects": [ { "type": "damage", "amount": 50 } ] }""";

    private static string Pack(string rest, string mode = "selectedEnemies") => ContentPackLoaderTests.TinyPack.Replace(
        "\"dot\", \"perTick\": 5, \"ticks\": 4 } ] }",
        "\"dot\", \"perTick\": 5, \"ticks\": 4 } ] },\n{ \"id\": \"fire.split\", \"name\": \"Split\", \"school\": \"fire\", \"pipCost\": 3, \"accuracy\": 1, "
        + $"\"targetMode\": \"{mode}\", \"effects\": [ {{ \"type\": \"damage\", \"amount\": 90 }} ]{rest} }}");

    [Fact]
    public void They_are_read_and_written_again()
    {
        string json = Pack(", \"casterEffects\": [ { \"type\": \"shield\", \"percent\": 0.5 } ], \"better\": { \"needs\": [ { \"what\": \"damageOverTime\" } ], \"effects\": [ { \"type\": \"damage\", \"amount\": 200 } ] }, \"shares\": ["
            + """{ "effects": [ { "type": "damage", "amount": 70 } ], "casterEffects": [ { "type": "shield", "percent": 0.4 } ], "better": { "needs": [ { "what": "damageOverTime" } ], "effects": [ { "type": "damage", "amount": 150 } ] } },"""
            + One + "," + One + "]");
        var pack = ContentPackLoader.Load(json);
        var spell = pack.Spell("fire.split");
        Assert.Equal((TargetMode.SelectedEnemies, 3), (spell.Mode, spell.Shares.Count));
        Assert.Equal([new DamageEffect(70)], spell.ForEnemies(2).Effects);
        Assert.Equal([new ShieldEffect(0.4)], spell.ForEnemies(2).CasterEffects);
        Assert.Equal([new DamageEffect(150)], spell.ForEnemies(2).Better!.Effects);
        Assert.Equal([new ShieldEffect(0.5)], spell.ForEnemies(4).CasterEffects);
        Assert.Null(spell.ForEnemies(4).Better);
        Assert.Empty(pack.Spell("fire.zap").Shares);
        ContentPackStructuralAssert.AssertEqual(pack, ContentPackLoader.Load(ContentPackWriter.Serialize(pack)));
    }

    [Theory]
    [InlineData("", "selectedEnemies", "needs shares for two, three and four of them")]
    [InlineData(", \"shares\": [" + One + "]", "selectedAllies", "needs shares for two, three and four of them")]
    [InlineData(", \"shares\": [" + One + "," + One + "," + One + "]", "allEnemies", "shares are for the targetMode 'selectedEnemies'")]
    [InlineData(", \"shares\": [" + One + "," + One + ", null]", "selectedEnemies", "shares[2]: entry is null")]
    [InlineData(", \"shares\": [" + One + "," + One + ", { \"effects\": [] }]", "selectedEnemies", "shares[2]: must have at least one effect")]
    [InlineData(", \"shares\": [" + One + "," + One + ", { \"effects\": [ { \"type\": \"bang\" } ] }]", "selectedEnemies", "unknown effect type 'bang'")]
    [InlineData(", \"shares\": [" + One + "," + One + ", { \"effects\": [ { \"type\": \"damage\", \"amount\": 5 } ], \"casterEffects\": [ { \"type\": \"damage\", \"amount\": 5 } ] }]", "selectedEnemies", "not allowed in casterEffects")]
    [InlineData(", \"shares\": [" + One + "," + One + "," + One + "], \"selfHits\": [ { \"type\": \"damage\", \"amount\": 5 } ]", "selectedEnemies", "has no selfHits or x, and no also beside better")]
    public void What_makes_no_sense_is_refused(string rest, string mode, string why)
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(rest, mode)));
        Assert.Contains(ex.Errors, e => e.Contains("spell 'fire.split'") && e.Contains(why));
    }
}
