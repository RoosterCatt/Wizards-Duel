using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The <c>fusion</c> field of a card file: which two cards become this one, and for which school.</summary>
public class ContentPackFusionTests
{
    private static string Pack(string fusion, string more = "") => ContentPackLoaderTests.TinyPack.Replace(
        "\"dot\", \"perTick\": 5, \"ticks\": 4 } ] }",
        "\"dot\", \"perTick\": 5, \"ticks\": 4 } ] },\n{ \"id\": \"fire.both\", \"name\": \"Both\", \"school\": \"fire\", \"pipCost\": 3, \"accuracy\": 1, "
        + "\"targetMode\": \"singleEnemy\", \"effects\": [ { \"type\": \"damage\", \"amount\": 90 } ], \"fusion\": " + fusion + " }")
        .Replace("\n  ]\n}", "\n  ]" + more + "\n}");

    private const string Good = """{ "of": ["fire.zap", "fire.surge"], "school": "fire" }""";

    [Fact]
    public void It_is_read_with_the_names_of_the_two_and_written_again()
    {
        var pack = ContentPackLoader.Load(Pack(Good));
        Assert.Equal(new Fusion("fire.zap", "fire.surge", "fire") { NameA = "Zap", NameB = "Surge" }, pack.Spell("fire.both").Fusion);
        Assert.False(pack.Spell("fire.both").GoesInDecks);
        Assert.Null(pack.Spell("fire.zap").Fusion);
        Assert.Equal(["fire.both"], pack.FusionsOf("fire").Select(s => s.Id));
        Assert.Empty(pack.FusionsOf("ice"));

        var deckCard = ContentPackLoader.Load(Pack("""{ "of": ["fire.zap", "fire.surge"], "school": "fire", "inDecks": true }"""));
        Assert.True(deckCard.Spell("fire.both").GoesInDecks);
        foreach (var p in new[] { pack, deckCard })
            ContentPackStructuralAssert.AssertEqual(p, ContentPackLoader.Load(ContentPackWriter.Serialize(p)));
    }

    [Theory]
    [InlineData("""{ "school": "fire" }""", "fusion: of must be two different spell ids")]
    [InlineData("""{ "of": ["fire.zap"], "school": "fire" }""", "fusion: of must be two different spell ids")]
    [InlineData("""{ "of": ["fire.zap", "fire.zap"], "school": "fire" }""", "fusion: of must be two different spell ids")]
    [InlineData("""{ "of": ["fire.zap", "fire.none"], "school": "fire" }""", "fusion: unknown spell 'fire.none'")]
    [InlineData("""{ "of": ["fire.zap", "fire.both"], "school": "fire" }""", "fusion: a card cannot be made out of itself")]
    [InlineData("""{ "of": ["fire.zap", "fire.surge"], "school": "jam" }""", "fusion: unknown school 'jam'")]
    [InlineData("""{ "of": ["fire.zap", "fire.surge"] }""", "fusion: unknown school ''")]
    public void What_makes_no_sense_is_refused(string fusion, string why)
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(fusion)));
        Assert.Contains(ex.Errors, e => e.Contains("spell 'fire.both'") && e.Contains(why));
    }

    [Fact]
    public void Two_cards_become_only_one_thing_for_one_school()
    {
        string two = Pack(Good).Replace("{ \"id\": \"fire.both\"", "{ \"id\": \"fire.again\", \"name\": \"Again\", \"school\": \"fire\", \"pipCost\": 3, \"accuracy\": 1, "
            + "\"targetMode\": \"singleEnemy\", \"effects\": [ { \"type\": \"damage\", \"amount\": 90 } ], \"fusion\": { \"of\": [\"fire.surge\", \"fire.zap\"], \"school\": \"fire\" } },\n{ \"id\": \"fire.both\"");
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(two));
        Assert.Contains(ex.Errors, e => e.Contains("spell 'fire.both'") && e.Contains("already become 'fire.again'"));
    }

    [Theory]
    [InlineData("cards")]
    [InlineData("sideDeck")]
    public void A_deck_cannot_hold_what_is_only_made_in_a_duel(string pile)
    {
        string Deck(string id) => $$""", "decks": [ { "id": "d", "name": "D", "school": "fire", "cards": [ { "spell": "fire.zap", "copies": 1 } ], "{{pile}}": [ { "spell": "{{id}}", "copies": 1 } ] } ]"""
            .Replace(pile == "cards" ? "\"cards\": [ { \"spell\": \"fire.zap\", \"copies\": 1 } ], " : "\0", "");
        Assert.Single(ContentPackLoader.Load(Pack(Good, Deck("fire.surge"))).Decks);
        Assert.Single(ContentPackLoader.Load(Pack(Good.Replace("\"fire\" }", "\"fire\", \"inDecks\": true }"), Deck("fire.both"))).Decks);
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(Good, Deck("fire.both"))));
        Assert.Contains(ex.Errors, e => e.Contains($"deck 'd' {pile}[0]") && e.Contains("'fire.both' is only made in a duel"));
    }

    [Fact]
    public void A_wizard_of_an_encounter_knows_the_formulas_of_its_school()
    {
        string json = Pack(Good, """
            , "decks": [ { "id": "d", "name": "D", "school": "fire", "cards": [ { "spell": "fire.zap", "copies": 1 }, { "spell": "fire.surge", "copies": 1 } ] } ],
              "characters": [ { "id": "c", "name": "C", "school": "fire", "base": { "maxHealth": 100 }, "deck": "d" } ],
              "encounters": [ { "id": "e", "name": "E", "teamA": [ { "character": "c", "controller": "ai", "wizard": true } ], "teamB": [ { "character": "c", "controller": "ai", "wizard": true } ] } ]
            """);
        var pack = ContentPackLoader.Load(json);
        var (duel, controllers) = EncounterBuilder.Build(pack, pack.EncounterById("e"));
        var events = new List<DuelEvent>();
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, controllers, maxRounds: 1, onEvent: events.Add);
        Assert.Contains(events.OfType<DuelEvent.CardsFused>(), e => e.Made.Spell.Id == "fire.both");
    }
}
