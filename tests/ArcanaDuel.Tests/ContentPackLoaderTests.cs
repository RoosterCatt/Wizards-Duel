using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Loader entry points: <c>Load(string)</c>, <c>Load(Stream)</c> (both disk-free) and <c>LoadFile</c>.</summary>
public class ContentPackLoaderTests
{
    internal const string TinyPack = """
        {
          "id": "tiny",
          "name": "Tiny Pack",
          "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" } ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.75, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 42 } ] },
            { "id": "fire.surge", "name": "Surge", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "allEnemies", "effects": [ { "type": "damage", "amount": 10 }, { "type": "dot", "perTick": 5, "ticks": 4 } ] }
          ]
        }
        """;

    private static void AssertTinyPack(ContentPack pack)
    {
        Assert.Equal("tiny", pack.Id);
        Assert.Equal("Tiny Pack", pack.Name);
        Assert.Equal(ContentPack.OriginalAuthored, pack.Provenance);
        Assert.Equal(new School("fire", "Fire"), Assert.Single(pack.Schools));
        Assert.Equal(2, pack.Spells.Count);

        var zap = pack.Spell("fire.zap");
        Assert.Equal("Zap", zap.Name);
        Assert.Equal("fire", zap.SchoolId);
        Assert.Equal(2, zap.PipCost);
        Assert.Equal(0.75, zap.Accuracy);
        Assert.Equal(TargetMode.SingleEnemy, zap.Mode);
        Assert.Equal(new DamageEffect(42), Assert.Single(zap.Effects));

        var surge = pack.Spell("fire.surge");
        Assert.Equal(TargetMode.AllEnemies, surge.Mode);       // explicit mode honoured, not inferred
        Assert.Equal(2, surge.Effects.Count);
        Assert.Equal(new DamageEffect(10), surge.Effects[0]);
        Assert.Equal(new DotEffect(5, 4), surge.Effects[1]);
    }

    [Fact]
    public void Load_string_builds_core_types_with_exact_values()
    {
        AssertTinyPack(ContentPackLoader.Load(TinyPack));
    }

    [Fact]
    public void Load_stream_works_from_memory_without_touching_disk()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(TinyPack));
        AssertTinyPack(ContentPackLoader.Load(stream));
    }

    [Fact]
    public void Load_stream_tolerates_a_utf8_byte_order_mark()
    {
        // Windows editors often save JSON with a BOM.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(TinyPack)).ToArray();
        using var stream = new MemoryStream(bytes);
        AssertTinyPack(ContentPackLoader.Load(stream));
    }

    [Fact]
    public void Load_string_and_Load_stream_agree_on_the_same_input()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(TinyPack));
        ContentPackParityTests.AssertPacksEqual(ContentPackLoader.Load(TinyPack), ContentPackLoader.Load(stream));
    }

    [Fact]
    public void Load_stream_surfaces_validation_failures_as_ContentValidationException()
    {
        var bad = TinyPack.Replace("original-authored", "ripped-from-somewhere");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(bad));
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(stream));
        Assert.Contains(ex.Errors, e => e.Contains("ripped-from-somewhere"));
    }

    [Fact]
    public void LoadFile_reads_a_pack_from_disk()
    {
        var path = Path.Combine(Path.GetTempPath(), $"arcana-pack-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, TinyPack);
            AssertTinyPack(ContentPackLoader.LoadFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadFile_validates_too()
    {
        var path = Path.Combine(Path.GetTempPath(), $"arcana-pack-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, TinyPack.Replace("original-authored", "nope"));
            Assert.Throws<ContentValidationException>(() => ContentPackLoader.LoadFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Every_effect_type_in_the_vocabulary_maps_to_the_matching_core_record()
    {
        const string json = """
            {
              "id": "vocab", "name": "Vocab", "provenance": "original-authored",
              "schools": [ { "id": "s", "name": "S" } ],
              "spells": [
                { "id": "s.a", "name": "A", "school": "s", "pipCost": 0, "accuracy": 0, "targetMode": "selfOrAlly",
                  "effects": [
                    { "type": "damage",   "amount": 11 },
                    { "type": "heal",     "amount": 12 },
                    { "type": "blade",    "percent": 0.13 },
                    { "type": "weakness", "percent": 0.14 },
                    { "type": "shield",   "percent": 0.15 },
                    { "type": "trap",     "percent": 0.16 },
                    { "type": "dot",      "perTick": 17, "ticks": 18 },
                    { "type": "hot",      "perTick": 19, "ticks": 20 },
                    { "type": "aura",     "outgoingPercent": -0.21, "incomingPercent": 0.22, "rounds": 23 },
                    { "type": "dispel",   "kind": "charm" },
                    { "type": "dispel",   "kind": "ward" },
                    { "type": "stun" }
                  ] }
              ]
            }
            """;

        var effects = ContentPackLoader.Load(json).Spell("s.a").Effects;

        Assert.Equal(new SpellEffect[]
        {
            new DamageEffect(11), new HealEffect(12), new BladeEffect(0.13), new WeaknessEffect(0.14),
            new ShieldEffect(0.15), new TrapEffect(0.16), new DotEffect(17, 18), new HotEffect(19, 20),
            new AuraEffect(-0.21, 0.22, 23), new DispelEffect(DispelKind.Charm), new DispelEffect(DispelKind.Ward),
            new StunEffect(),
        }, effects);
    }

    [Theory]
    [InlineData("singleEnemy", TargetMode.SingleEnemy)]
    [InlineData("allEnemies", TargetMode.AllEnemies)]
    [InlineData("selfOrAlly", TargetMode.SelfOrAlly)]
    public void TargetMode_values_map_to_the_core_enum(string text, TargetMode expected)
    {
        var json = TinyPack.Replace("\"targetMode\": \"singleEnemy\"", $"\"targetMode\": \"{text}\"");
        Assert.Equal(expected, ContentPackLoader.Load(json).Spell("fire.zap").Mode);
    }

    [Fact]
    public void Explicit_mode_is_used_even_when_it_disagrees_with_the_inferred_one()
    {
        // Core's single-effect ctor would infer SingleEnemy for a lone damage effect;
        // the pack says selfOrAlly and the mapper must honour the pack.
        var json = TinyPack.Replace("\"targetMode\": \"singleEnemy\"", "\"targetMode\": \"selfOrAlly\"");
        Assert.Equal(TargetMode.SelfOrAlly, ContentPackLoader.Load(json).Spell("fire.zap").Mode);
    }
}
