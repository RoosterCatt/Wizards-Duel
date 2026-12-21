using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Cheats of bosses in the card file (0.8.3): a character's <c>cheats</c>, loaded, written back the same, and checked.</summary>
public class ContentPackCheatTests
{
    private const string Boss = "\"id\": \"char.full\"";

    /// <summary>The good pack of the character tests with these cheats on its first character, and these boss spells.</summary>
    private static string With(string cheats, string bossSpells = """{ "id": "boss.zap", "name": "Zap", "school": "fire", "pipCost": 0, "accuracy": 1.0, "targetMode": "singleEnemy", "effects": [{ "type": "damage", "amount": 10 }] }""")
    {
        string good = ContentPackCharacterEncounterTests.Good;
        Assert.Contains(Boss, good);
        string json = good.Replace(Boss, Boss + ", \"cheats\": [" + cheats + "]");
        int end = json.LastIndexOf('}');
        return json[..end].TrimEnd() + ", \"bossSpells\": [" + bossSpells + "] }";
    }

    private static Cheat[] CheatsOf(ContentPack pack) => pack.Characters.Single(c => c.Id == "char.full").Build.Cheats.ToArray();

    [Fact]
    public void A_cheat_is_read_with_its_defaults_and_every_field()
    {
        var pack = ContentPackLoader.Load(With("""
            { "when": "roundStart", "casts": ["boss.zap"] },
            { "when": "casts", "round": 2, "every": 3, "by": "anybody", "kind": "trap", "spell": "x", "onMe": true, "onOthers": true, "casterHas": "damageOverTime",
              "chance": 0.5, "unlessHurt": true, "on": "targets", "change": { "factor": 0.5, "schools": [], "toMe": true }, "says": "Hi.", "once": true },
            { "when": "low", "below": 0.25, "casts": ["boss.zap", "fire.zap"], "on": "randomEnemy" },
            { "when": "casts", "kind": "trap", "change": { "toMe": true } }
            """));
        var c = CheatsOf(pack);
        Assert.Equal((CheatWhen.RoundStart, 1, 0, CheatBy.Enemy, CheatKind.Any, CheatOn.Self, 1.0), (c[0].When, c[0].Round, c[0].Every, c[0].By, c[0].Kind, c[0].On, c[0].Chance));
        Assert.Equal("boss.zap", Assert.Single(c[0].Spells).Id);
        Assert.Null(c[0].Change);

        Assert.Equal((CheatWhen.Casts, 2, 3, CheatBy.Anybody, CheatKind.Trap, "x", true, true), (c[1].When, c[1].Round, c[1].Every, c[1].By, c[1].Kind, c[1].SpellId, c[1].OnMe, c[1].OnOthers));
        Assert.Equal((CombatantEffectKind.DamageOverTime, 0.5, true, CheatOn.Targets, "Hi.", true), (c[1].CasterHas!.Value, c[1].Chance, c[1].UnlessHurt, c[1].On, c[1].Says, c[1].Once));
        Assert.Equal((0.5, 0, true), (c[1].Change!.Factor, c[1].Change!.Schools!.Count, c[1].Change!.ToMe));

        Assert.Equal((0.25, CheatOn.RandomEnemy), (c[2].Below, c[2].On));
        Assert.Equal(new[] { "boss.zap", "fire.zap" }, c[2].Spells.Select(s => s.Id));
        Assert.Null(c[3].Change!.Schools);                       // absent: the trap keeps its schools
    }

    [Fact]
    public void Cheats_are_written_back_the_same_and_the_comparer_sees_a_changed_one()
    {
        string json = With("""
            { "when": "roundEnd", "round": 6, "every": 12, "casts": ["boss.zap"], "on": "team" },
            { "when": "casts", "kind": "shield", "change": { "factor": 0.5, "schools": [] } },
            { "when": "casts", "kind": "trap", "change": { "toMe": true } },
            { "when": "hurt", "casts": ["boss.zap"], "says": "Ouch." }
            """);
        var pack = ContentPackLoader.Load(json);
        var back = ContentPackLoader.Load(ContentPackWriter.Serialize(pack));
        ContentPackStructuralAssert.AssertEqual(pack, back);
        Assert.Equal(4, CheatsOf(back).Length);

        var other = ContentPackLoader.Load(json.Replace("\"every\": 12", "\"every\": 11"));
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(pack, other));
        var universal = ContentPackLoader.Load(json.Replace("\"change\": { \"toMe\": true }", "\"change\": { \"toMe\": true, \"schools\": [] }"));
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(pack, universal));    // keep and every school differ
    }

    [Theory]
    [InlineData("""{ "casts": ["boss.zap"] }""", "missing required field 'when'")]
    [InlineData("""{ "when": "sometimes", "casts": ["boss.zap"] }""", "unknown when 'sometimes'")]
    [InlineData("""{ "when": "casts", "kind": "sword", "casts": ["boss.zap"] }""", "unknown kind 'sword'")]
    [InlineData("""{ "when": "casts", "by": "everyone", "casts": ["boss.zap"] }""", "unknown by 'everyone'")]
    [InlineData("""{ "when": "roundStart", "on": "moon", "casts": ["boss.zap"] }""", "unknown on 'moon'")]
    [InlineData("""{ "when": "casts", "casterHas": "hat", "casts": ["boss.zap"] }""", "unknown casterHas 'hat'")]
    [InlineData("""{ "when": "roundStart", "casts": ["boss.nothing"] }""", "unknown spell 'boss.nothing' in casts")]
    [InlineData("""{ "when": "roundStart", "round": 0, "casts": ["boss.zap"] }""", "round must be >= 1")]
    [InlineData("""{ "when": "roundStart", "every": -1, "casts": ["boss.zap"] }""", "every must be >= 0")]
    [InlineData("""{ "when": "roundStart", "chance": 0, "casts": ["boss.zap"] }""", "chance must be above 0")]
    [InlineData("""{ "when": "low", "casts": ["boss.zap"] }""", "a low cheat needs below")]
    [InlineData("""{ "when": "roundStart", "change": { "factor": 2 } }""", "only a casts cheat can change a spell")]
    [InlineData("""{ "when": "casts", "casts": ["boss.zap"], "change": { "factor": 2 } }""", "either casts or changes")]
    [InlineData("""{ "when": "casts", "change": { "schools": ["moon"] } }""", "unknown school 'moon' in change")]
    [InlineData("""{ "when": "roundStart" }""", "casts nothing, changes nothing and says nothing")]
    [InlineData("""{ "when": "hurt", "on": "caster", "casts": ["boss.zap"] }""", "only a casts cheat can land on the caster")]
    [InlineData("""{ "when": "hurt", "on": "targets", "casts": ["boss.zap"] }""", "only a casts cheat can land on the caster or the targets")]
    [InlineData("""null""", "cheats[0]: entry is null")]
    public void A_wrong_cheat_is_refused_with_what_is_wrong(string cheat, string error)
    {
        var e = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(With(cheat)));
        Assert.Contains(e.Errors, x => x.Contains(error, StringComparison.Ordinal));
    }

    [Fact]
    public void Control_a_good_cheat_of_each_kind_is_not_refused()
    {
        ContentPackLoader.Load(With("""
            { "when": "roundStart", "casts": ["boss.zap"], "on": "enemies" },
            { "when": "roundEnd", "says": "Soon." },
            { "when": "casts", "casts": ["boss.zap"], "on": "targets" },
            { "when": "hurt", "casts": ["boss.zap"] },
            { "when": "low", "below": 0.5, "casts": ["boss.zap"] },
            { "when": "casts", "change": { "factor": 0.5, "schools": ["fire"] } }
            """));
    }

    [Fact]
    public void In_the_card_file_only_the_challenge_bosses_cheat_and_every_one_of_them_does()
    {
        var pack = SampleContent.StarterPack;
        foreach (var school in new[] { "death", "fire", "shadow", "storm", "myth", "ice", "balance", "life" })
        {
            Assert.Empty(pack.Characters.Single(c => c.Id == $"boss.{school}").Build.Cheats);
            Assert.NotEmpty(pack.Characters.Single(c => c.Id == $"boss.{school}.challenge").Build.Cheats);
        }
        // 0.8.4.4 (user 2026-12-18): of the roguelike enemies only the four arc bosses of arcs 2 to 5 cheat, and the queen's forms beside her (task 5.4).
        var arcBosses = new[] { "rogue.queen-spindle-silk", "rogue.icebound-spindle-silk", "rogue.stormy-spindle-silk", "rogue.balanced-spindle-silk",
            "rogue.the-thunder-fork", "rogue.the-moon-hamster", "rogue.mr-last-page" };
        Assert.All(arcBosses, id => Assert.NotEmpty(pack.CharacterById(id).Build.Cheats));
        Assert.DoesNotContain(pack.Characters.Where(c => !c.Id.StartsWith("boss.", StringComparison.Ordinal) && !arcBosses.Contains(c.Id)), c => c.Build.Cheats.Count > 0);
        // What a boss says is short plain words: no dashes, no capitals only.
        foreach (var says in pack.Characters.SelectMany(c => c.Build.Cheats).Select(c => c.Says).OfType<string>())
        {
            Assert.DoesNotContain("-", says);
            Assert.DoesNotContain("—", says);
            Assert.NotEqual(says.ToUpperInvariant(), says);
        }
    }

    [Fact]
    public void A_challenge_boss_built_from_the_card_file_carries_its_cheats_into_the_duel()
    {
        var pack = SampleContent.StarterPack;
        var deacon = pack.Characters.Single(c => c.Id == "boss.death.challenge").Build.Build();
        Assert.Equal(pack.Characters.Single(c => c.Id == "boss.death.challenge").Build.Cheats, deacon.Cheats);
        Assert.Equal("boss.gloomy-forecast-5", deacon.Cheats[0].Spells[^1].Id);
    }
}
