using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// W3 content: the card permission fields (<c>pve</c>, <c>pvp</c>, <c>pvpLevel</c>), deck limits and side decks, the
/// <c>reshuffle</c> effect, the encounter <c>format</c> and slot <c>wizard</c> flag, the way
/// <see cref="EncounterBuilder"/> hands out cards, and the shipped starter pack's W3 data.
/// Validator tests mutate a known-good pack (the control loads) and check that an error names the record.
/// </summary>
public class W3ContentTests
{
    // Player 'char.p' is level 3 with deck.a (2 x zap, 1 x redo, side: 2 x glow). 'char.c' has no deck.
    private const string Good = """
        {
          "id": "w3", "name": "W3", "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "balance", "name": "Balance" } ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 1, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 10 } ] },
            { "id": "fire.glow", "name": "Glow", "school": "fire", "pipCost": 0, "accuracy": 1.0,
              "targetMode": "selfOrAlly", "effects": [ { "type": "blade", "percent": 0.2 } ] },
            { "id": "balance.redo", "name": "Redo", "school": "balance", "pipCost": 4, "accuracy": 1.0,
              "targetMode": "self", "effects": [ { "type": "reshuffle" } ] },
            { "id": "fire.bolt", "name": "Bolt", "school": "fire", "pipCost": 2, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 20 } ] },
            { "id": "fire.chip", "name": "Chip", "school": "fire", "pipCost": 1, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 5 } ] }
          ],
          "decks": [
            { "id": "deck.a", "name": "A", "school": "fire", "cards": [ { "spell": "fire.zap", "copies": 2 }, { "spell": "balance.redo", "copies": 1 } ], "sideDeck": [ { "spell": "fire.glow", "copies": 2 } ] }
          ],
          "characters": [
            { "id": "char.p", "name": "P", "school": "fire", "level": 3, "base": { "maxHealth": 100 }, "deck": "deck.a" },
            { "id": "char.c", "name": "C", "school": "fire", "base": { "maxHealth": 100 } }
          ],
          "encounters": [
            { "id": "enc.e", "name": "E",
              "teamA": [ { "character": "char.p", "controller": "player" } ],
              "teamB": [ { "character": "char.c", "controller": "ai" } ] }
          ]
        }
        """;

    private static string Mutate(string from, string to)
    {
        Assert.Contains(from, Good);
        return Good.Replace(from, to);
    }

    private static ContentValidationException Reject(string json)
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(json));
        Assert.NotEmpty(ex.Errors);
        return ex;
    }

    // E7/U24: the website-lane overlay changes runtime Level/PvPLevel; this golden verifies the authored card file / card-levels research, so it loads the pre-overlay pack. The overlay is pinned by CardLaneTests.
    private static readonly ContentPack Starter = SampleContent.StarterPackNoLanes;

    private sealed class PassController : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    // ---- loading ----------------------------------------------------------------------------

    [Fact]
    public void Control_the_template_loads_and_a_pack_without_the_new_fields_gets_the_defaults()
    {
        var pack = ContentPackLoader.Load(Good);
        Assert.All(pack.Spells, s =>
        {
            Assert.True(s.AllowedInPvE);
            Assert.True(s.AllowedInPvP);
            Assert.Null(s.PvPLevel);
        });
        var deck = pack.DeckById("deck.a");
        Assert.Equal((14, 3, 5), (deck.MaxCards, deck.MaxCopies, deck.MaxTreasure));
        Assert.Equal(new[] { new DeckCard("fire.glow", 2) }, deck.SideCards);
        var enc = pack.EncounterById("enc.e");
        Assert.Equal(DuelFormat.PvE, enc.Format);
        Assert.All(enc.TeamA.Concat(enc.TeamB), s => Assert.False(s.Wizard));
    }

    [Fact]
    public void A_deck_without_a_side_deck_loads_with_an_empty_one()
    {
        var pack = ContentPackLoader.Load(Mutate(", \"sideDeck\": [ { \"spell\": \"fire.glow\", \"copies\": 2 } ]", ""));
        Assert.Empty(pack.DeckById("deck.a").SideCards);
    }

    [Fact]
    public void The_new_fields_load_into_the_core_types()
    {
        var json = Mutate("\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\",",
                          "\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\", \"pve\": false, \"pvpLevel\": 30,")
            .Replace("\"id\": \"fire.glow\", \"name\": \"Glow\", \"school\": \"fire\",",
                     "\"id\": \"fire.glow\", \"name\": \"Glow\", \"school\": \"fire\", \"pvp\": false,")
            .Replace("\"school\": \"fire\", \"cards\"", "\"school\": \"fire\", \"maxCards\": 6, \"maxCopies\": 2, \"maxTreasure\": 4, \"cards\"")
            .Replace("\"name\": \"E\",", "\"name\": \"E\", \"format\": \"pvpAlternating\",")
            .Replace("\"character\": \"char.c\", \"controller\": \"ai\"", "\"character\": \"char.c\", \"controller\": \"ai\", \"wizard\": false");
        var pack = ContentPackLoader.Load(json);

        var zap = pack.Spell("fire.zap");
        Assert.False(zap.AllowedInPvE);
        Assert.True(zap.AllowedInPvP);
        Assert.Equal(30, zap.PvPLevel);
        var glow = pack.Spell("fire.glow");
        Assert.True(glow.AllowedInPvE);
        Assert.False(glow.AllowedInPvP);
        Assert.Null(glow.PvPLevel);

        var deck = pack.DeckById("deck.a");
        Assert.Equal((6, 2, 4), (deck.MaxCards, deck.MaxCopies, deck.MaxTreasure));
        Assert.Equal(DuelFormat.PvPAlternating, pack.EncounterById("enc.e").Format);

        var redo = pack.Spell("balance.redo");
        Assert.True(redo.IsReshuffle);
        Assert.IsType<ReshuffleEffect>(Assert.Single(redo.Effects));
        Assert.Equal(TargetMode.Self, redo.Mode);
    }

    [Fact]
    public void A_wizard_flag_on_an_ai_slot_with_a_deck_loads()
    {
        var pack = ContentPackLoader.Load(Mutate(
            "\"teamB\": [ { \"character\": \"char.c\", \"controller\": \"ai\" } ]",
            "\"teamB\": [ { \"character\": \"char.p\", \"controller\": \"ai\", \"wizard\": true } ]"));
        Assert.True(pack.EncounterById("enc.e").TeamB[0].Wizard);
    }

    // ---- validator: one failing input per rule -------------------------------------------------

    [Fact]
    public void Rejects_a_pvpLevel_below_one_naming_the_spell()
    {
        var ex = Reject(Mutate("\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\",",
                               "\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\", \"pvpLevel\": 0,"));
        Assert.Contains(ex.Errors, e => e.Contains("spell 'fire.zap'") && e.Contains("pvpLevel must be >= 1"));
    }

    [Fact]
    public void Rejects_a_pvpLevel_on_a_spell_that_is_not_allowed_in_pvp_naming_the_spell()
    {
        var ex = Reject(Mutate("\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\",",
                               "\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\", \"pvp\": false, \"pvpLevel\": 20,"));
        Assert.Contains(ex.Errors, e => e.Contains("spell 'fire.zap'") && e.Contains("pvpLevel") && e.Contains("pvp is false"));
    }

    [Fact]
    public void Rejects_a_reshuffle_effect_on_a_spell_that_does_not_target_self_naming_the_spell()
    {
        var ex = Reject(Mutate("\"targetMode\": \"self\", \"effects\": [ { \"type\": \"reshuffle\" } ]",
                               "\"targetMode\": \"singleEnemy\", \"effects\": [ { \"type\": \"reshuffle\" } ]"));
        Assert.Contains(ex.Errors, e => e.Contains("spell 'balance.redo'") && e.Contains("reshuffle") && e.Contains("self"));
    }

    [Fact]
    public void Rejects_a_field_on_a_reshuffle_effect_naming_the_spell()
    {
        var ex = Reject(Mutate("{ \"type\": \"reshuffle\" }", "{ \"type\": \"reshuffle\", \"amount\": 3 }"));
        Assert.Contains(ex.Errors, e => e.Contains("spell 'balance.redo'") && e.Contains("'amount'") && e.Contains("reshuffle"));
    }

    [Fact]
    public void Rejects_a_maxCards_below_one_naming_the_deck()
    {
        var ex = Reject(Mutate("\"school\": \"fire\", \"cards\"", "\"school\": \"fire\", \"maxCards\": 0, \"cards\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("maxCards must be >= 1"));
    }

    [Fact]
    public void Rejects_a_maxCopies_below_one_naming_the_deck()
    {
        var ex = Reject(Mutate("\"school\": \"fire\", \"cards\"", "\"school\": \"fire\", \"maxCopies\": 0, \"cards\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("maxCopies must be >= 1"));
    }

    [Fact]
    public void A_deck_may_hold_more_of_the_cards_of_its_own_school_and_say_what_it_is_for()
    {
        string With(string limits) => Mutate("\"school\": \"fire\", \"cards\"", $"\"school\": \"fire\", {limits}, \"cards\"");
        var deck = ContentPackLoader.Load(With("\"about\": \"Burns.\", \"maxCards\": 60, \"maxCopies\": 4, \"maxSchoolCopies\": 6")).DeckById("deck.a");
        Assert.Equal((6, "Burns."), (deck.MaxSchoolCopies, deck.About));
        Assert.Null(ContentPackLoader.Load(With("\"maxCards\": 60")).DeckById("deck.a").MaxSchoolCopies);
        Assert.Contains(Reject(With("\"maxSchoolCopies\": 0")).Errors, e => e.Contains("deck 'deck.a'") && e.Contains("maxSchoolCopies must be >= 1"));
    }

    [Fact]
    public void The_school_limit_counts_for_the_decks_own_school_only()
    {
        string Json(string limits, int fire, int balance) => Mutate("\"school\": \"fire\", \"cards\"", $"\"school\": \"fire\", \"maxCards\": 60, \"maxCopies\": 4{limits}, \"cards\"")
            .Replace("\"cards\": [ { \"spell\": \"fire.zap\", \"copies\": 2 }, { \"spell\": \"balance.redo\", \"copies\": 1 } ]", $"\"cards\": [ {{ \"spell\": \"fire.zap\", \"copies\": {fire} }}, {{ \"spell\": \"balance.plain\", \"copies\": {balance} }} ]")
            .Replace("\"spells\": [", "\"spells\": [ { \"id\": \"balance.plain\", \"name\": \"Plain\", \"school\": \"balance\", \"pipCost\": 1, \"accuracy\": 0.8, \"targetMode\": \"singleEnemy\", \"effects\": [ { \"type\": \"damage\", \"amount\": 5 } ] },");
        const string six = ", \"maxSchoolCopies\": 6";
        Assert.Equal(10, ContentPackLoader.Load(Json(six, 6, 4)).DeckById("deck.a").Cards.Sum(c => c.Copies));
        Assert.Contains(Reject(Json(six, 7, 4)).Errors, e => e.Contains("fire.zap") && e.Contains("maxSchoolCopies is 6"));
        Assert.Contains(Reject(Json(six, 6, 5)).Errors, e => e.Contains("balance.plain") && e.Contains("maxCopies is 4"));
        Assert.Contains(Reject(Json("", 5, 4)).Errors, e => e.Contains("fire.zap") && e.Contains("maxCopies is 4"));
    }

    [Fact]
    public void Rejects_a_negative_maxTreasure_naming_the_deck_and_accepts_zero_with_no_side_deck()
    {
        var ex = Reject(Mutate("\"school\": \"fire\", \"cards\"", "\"school\": \"fire\", \"maxTreasure\": -1, \"cards\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("maxTreasure must be >= 0"));

        var zero = Mutate("\"school\": \"fire\", \"cards\"", "\"school\": \"fire\", \"maxTreasure\": 0, \"cards\"")
            .Replace(", \"sideDeck\": [ { \"spell\": \"fire.glow\", \"copies\": 2 } ]", "");
        Assert.Equal(0, ContentPackLoader.Load(zero).DeckById("deck.a").MaxTreasure);
    }

    [Fact]
    public void Rejects_a_main_deck_with_more_cards_than_maxCards_naming_the_deck()
    {
        var ex = Reject(Mutate("\"school\": \"fire\", \"cards\"", "\"school\": \"fire\", \"maxCards\": 2, \"cards\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("3 cards") && e.Contains("maxCards is 2"));
    }

    [Fact]
    public void A_deck_that_gives_no_limits_is_checked_against_14_cards()
    {
        // Five spells at three copies each stay inside the default copy limit; 15 cards are one over the default 14.
        string Cards(int chipCopies) => "\"cards\": [ { \"spell\": \"fire.zap\", \"copies\": 3 }, { \"spell\": \"fire.glow\", \"copies\": 3 }, "
            + "{ \"spell\": \"balance.redo\", \"copies\": 3 }, { \"spell\": \"fire.bolt\", \"copies\": 3 }, "
            + "{ \"spell\": \"fire.chip\", \"copies\": " + chipCopies + " } ]";
        const string Original = "\"cards\": [ { \"spell\": \"fire.zap\", \"copies\": 2 }, { \"spell\": \"balance.redo\", \"copies\": 1 } ]";

        // Control: 14 cards load.
        Assert.Equal(14, ContentPackLoader.Load(Mutate(Original, Cards(2))).DeckById("deck.a").Cards.Sum(c => c.Copies));

        var ex = Reject(Mutate(Original, Cards(3)));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("15 cards") && e.Contains("maxCards is 14"));
    }

    [Fact]
    public void Rejects_more_copies_of_one_spell_than_maxCopies_summed_over_entries_naming_the_deck_and_spell()
    {
        // Two entries of the same spell: 2 + 2 = 4 copies of fire.zap, over the default 3.
        var ex = Reject(Mutate("{ \"spell\": \"fire.zap\", \"copies\": 2 }, { \"spell\": \"balance.redo\"",
                               "{ \"spell\": \"fire.zap\", \"copies\": 2 }, { \"spell\": \"fire.zap\", \"copies\": 2 }, { \"spell\": \"balance.redo\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("'fire.zap'") && e.Contains("4 copies") && e.Contains("maxCopies is 3"));
    }

    [Fact]
    public void The_copy_limit_does_not_apply_to_the_side_deck()
    {
        var pack = ContentPackLoader.Load(Mutate("{ \"spell\": \"fire.glow\", \"copies\": 2 }", "{ \"spell\": \"fire.glow\", \"copies\": 5 }"));
        Assert.Equal(5, pack.DeckById("deck.a").SideCards.Sum(c => c.Copies));
    }

    [Fact]
    public void Rejects_a_side_deck_with_more_cards_than_maxTreasure_naming_the_deck()
    {
        var ex = Reject(Mutate("\"school\": \"fire\", \"cards\"", "\"school\": \"fire\", \"maxTreasure\": 1, \"cards\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("side deck has 2 cards") && e.Contains("maxTreasure is 1"));

        var six = Reject(Mutate("{ \"spell\": \"fire.glow\", \"copies\": 2 }", "{ \"spell\": \"fire.glow\", \"copies\": 6 }"));
        Assert.Contains(six.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("side deck has 6 cards") && e.Contains("maxTreasure is 5"));
    }

    [Fact]
    public void Rejects_a_side_entry_with_an_unknown_spell_naming_the_deck()
    {
        var ex = Reject(Mutate("\"sideDeck\": [ { \"spell\": \"fire.glow\"", "\"sideDeck\": [ { \"spell\": \"fire.nope\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("sideDeck[0]") && e.Contains("unknown spell 'fire.nope'"));
    }

    [Fact]
    public void Rejects_a_side_entry_with_less_than_one_copy_naming_the_deck()
    {
        var ex = Reject(Mutate("{ \"spell\": \"fire.glow\", \"copies\": 2 }", "{ \"spell\": \"fire.glow\", \"copies\": 0 }"));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("sideDeck[0]") && e.Contains("copies must be >= 1"));
    }

    [Fact]
    public void Rejects_an_unknown_encounter_format_naming_the_encounter()
    {
        var ex = Reject(Mutate("\"name\": \"E\",", "\"name\": \"E\", \"format\": \"pvp\","));
        Assert.Contains(ex.Errors, e => e.Contains("encounter 'enc.e'") && e.Contains("unknown format 'pvp'") && e.Contains("pvpAlternating"));
    }

    [Fact]
    public void Rejects_a_wizard_flag_on_a_player_slot_naming_the_encounter()
    {
        var ex = Reject(Mutate("\"character\": \"char.p\", \"controller\": \"player\"",
                               "\"character\": \"char.p\", \"controller\": \"player\", \"wizard\": true"));
        Assert.Contains(ex.Errors, e => e.Contains("encounter 'enc.e'") && e.Contains("teamA[0]") && e.Contains("only allowed on an ai slot"));
    }

    [Fact]
    public void Rejects_a_wizard_slot_whose_character_has_no_deck_naming_the_encounter()
    {
        var ex = Reject(Mutate("\"character\": \"char.c\", \"controller\": \"ai\"",
                               "\"character\": \"char.c\", \"controller\": \"ai\", \"wizard\": true"));
        Assert.Contains(ex.Errors, e => e.Contains("encounter 'enc.e'") && e.Contains("teamB[0]") && e.Contains("'char.c'") && e.Contains("deck"));
    }

    // ---- writer and round trip --------------------------------------------------------------------

    [Fact]
    public void The_writer_leaves_out_every_new_field_that_is_at_its_default()
    {
        var text = ContentPackWriter.Serialize(ContentPackLoader.Load(Good).WithoutSideDeck());
        foreach (var name in new[] { "\"pve\"", "\"pvp\"", "\"pvpLevel\"", "\"sideDeck\"", "\"maxCards\"", "\"maxCopies\"", "\"maxTreasure\"", "\"format\"", "\"wizard\"" })
            Assert.DoesNotContain(name, text);
        Assert.Contains("\"type\": \"reshuffle\"", text);
    }

    [Fact]
    public void Every_new_field_survives_save_and_load_unchanged()
    {
        var json = Mutate("\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\",",
                          "\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\", \"pve\": false, \"pvpLevel\": 30,")
            .Replace("\"id\": \"fire.glow\", \"name\": \"Glow\", \"school\": \"fire\",",
                     "\"id\": \"fire.glow\", \"name\": \"Glow\", \"school\": \"fire\", \"pvp\": false,")
            .Replace("\"school\": \"fire\", \"cards\"", "\"school\": \"fire\", \"maxCards\": 6, \"maxCopies\": 2, \"maxTreasure\": 4, \"cards\"")
            .Replace("\"name\": \"E\",", "\"name\": \"E\", \"format\": \"pvpAlternating\",")
            .Replace("\"teamB\": [ { \"character\": \"char.c\", \"controller\": \"ai\" } ]",
                     "\"teamB\": [ { \"character\": \"char.p\", \"controller\": \"ai\", \"wizard\": true } ]");
        var pack = ContentPackLoader.Load(json);
        var text = ContentPackWriter.Serialize(pack);
        foreach (var name in new[] { "\"pve\": false", "\"pvp\": false", "\"pvpLevel\": 30", "\"sideDeck\"", "\"maxCards\": 6",
                                     "\"maxCopies\": 2", "\"maxTreasure\": 4", "\"format\": \"pvpAlternating\"", "\"wizard\": true" })
            Assert.Contains(name, text);

        ContentPackStructuralAssert.AssertEqual(pack, ContentPackLoader.Load(text));
    }

    [Fact]
    public void The_starter_pack_survives_save_and_load_with_its_permissions_and_side_decks()
    {
        var again = ContentPackLoader.Load(ContentPackWriter.Serialize(Starter));
        ContentPackStructuralAssert.AssertEqual(Starter, again);
        Assert.Equal(19 + 24, again.Spells.Take(113).Count(s => s.PvPLevel is not null));   // + 24 of the 53 cards50 cards
        Assert.Equal(Starter.Spells.Count(s => !s.AllowedInPvP), again.Spells.Count(s => !s.AllowedInPvP));
        // Every deck a wizard uses has treasure cards; a boss draws none (boss-4v8.md, 0.8.3), and neither does an enemy of a roguelike floor (C6, 17 of them; 0.8.4.4: 80 more for arcs 2 to 5).
        Assert.All(again.Decks.Where(d => !d.Id.StartsWith("deck.boss-", StringComparison.Ordinal) && !d.Id.StartsWith("deck.rogue.", StringComparison.Ordinal)), d => Assert.NotEmpty(d.SideCards));
        Assert.Equal(8, again.Decks.Count(d => d.Id.StartsWith("deck.boss-", StringComparison.Ordinal) && d.SideCards.Count == 0));
        Assert.Equal(17 + 80 + 3 + 1, again.Decks.Count(d => d.Id.StartsWith("deck.rogue.", StringComparison.Ordinal) && d.SideCards.Count == 0));
    }

    // ---- EncounterBuilder: who gets cards ----------------------------------------------------------

    [Fact]
    public void A_player_slot_with_a_deck_gets_fresh_piles_with_copies_expanded_and_the_side_deck()
    {
        var pack = ContentPackLoader.Load(Good);
        var players = new Dictionary<string, IDuelController> { ["char.p"] = new PassController() };
        var enc = pack.EncounterById("enc.e");

        var (state, _) = EncounterBuilder.Build(pack, enc, players);
        var piles = state.TeamA[0].Cards;
        Assert.NotNull(piles);
        Assert.Equal(3, piles!.MainCount);     // zap, zap, redo
        Assert.Equal(2, piles.SideCount);      // glow, glow
        Assert.Empty(piles.Hand);

        var (second, _) = EncounterBuilder.Build(pack, enc, players);
        Assert.NotSame(piles, second.TeamA[0].Cards);
    }

    [Fact]
    public void Two_slots_of_the_same_character_get_their_own_piles()
    {
        var pack = ContentPackLoader.Load(Mutate(
            "\"teamA\": [ { \"character\": \"char.p\", \"controller\": \"player\" } ]",
            "\"teamA\": [ { \"character\": \"char.p\", \"controller\": \"player\" }, { \"character\": \"char.p\", \"controller\": \"player\" } ]"));
        var (state, _) = EncounterBuilder.Build(pack, pack.EncounterById("enc.e"),
            new Dictionary<string, IDuelController> { ["char.p"] = new PassController() });
        Assert.NotSame(state.TeamA[0].Cards, state.TeamA[1].Cards);
    }

    [Fact]
    public void A_deckless_player_and_an_ordinary_ai_slot_get_no_cards_and_a_wizard_ai_slot_gets_them()
    {
        var pack = ContentPackLoader.Load(Mutate(
            "\"teamB\": [ { \"character\": \"char.c\", \"controller\": \"ai\" } ]",
            "\"teamB\": [ { \"character\": \"char.c\", \"controller\": \"ai\" }, { \"character\": \"char.p\", \"controller\": \"ai\" }, " +
            "{ \"character\": \"char.p\", \"controller\": \"ai\", \"wizard\": true } ]")
            .Replace("\"teamA\": [ { \"character\": \"char.p\", \"controller\": \"player\" } ]",
                     "\"teamA\": [ { \"character\": \"char.c\", \"controller\": \"player\" } ]"));
        var (state, controllers) = EncounterBuilder.Build(pack, pack.EncounterById("enc.e"),
            new Dictionary<string, IDuelController> { ["char.c"] = new PassController() });

        Assert.Null(state.TeamA[0].Cards);        // player, but its character has no deck
        Assert.Null(state.TeamB[0].Cards);        // ai, no deck
        Assert.Null(state.TeamB[1].Cards);        // ai with a deck, not a wizard: a creature
        Assert.NotNull(state.TeamB[2].Cards);     // ai wizard
        Assert.IsType<GreedyAiController>(controllers[state.TeamB[1]]);   // creature ai: greedy
        Assert.IsType<DuelistAiController>(controllers[state.TeamB[2]]);  // wizard ai: duelist
        Assert.Equal(3, state.TeamB[2].Cards!.MainCount);
    }

    [Fact]
    public void The_piles_use_the_character_level_and_the_encounter_format_decides_which_cards_are_left_out()
    {
        // char.p is level 3. fire.zap needs PvP level 3 (kept) and fire.glow needs 4 (left out): a wrong level in either
        // direction changes the result. In PvE there is no level check, so nothing is left out.
        var json = Mutate("\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\",",
                          "\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\", \"pvpLevel\": 3,")
            .Replace("\"id\": \"fire.glow\", \"name\": \"Glow\", \"school\": \"fire\",",
                     "\"id\": \"fire.glow\", \"name\": \"Glow\", \"school\": \"fire\", \"pvpLevel\": 4,")
            .Replace("\"name\": \"E\",", "\"name\": \"E\", \"format\": \"pvpAlternating\",");
        var pack = ContentPackLoader.Load(json);
        var enc = pack.EncounterById("enc.e");
        var players = new Dictionary<string, IDuelController> { ["char.p"] = new PassController() };

        var (state, controllers) = EncounterBuilder.Build(pack, enc, players);
        new DuelEngine(new SeededRandom(1)).Run(state, controllers, maxRounds: 1, format: enc.Format, startingTeam: 0);
        var piles = state.TeamA[0].Cards!;
        Assert.Equal(new[] { "fire.glow", "fire.glow" }, piles.OutOfDuel.Select(c => c.Spell.Id));
        Assert.Equal(new[] { "balance.redo", "fire.zap", "fire.zap" }, piles.Hand.Select(c => c.Spell.Id).Order());

        var (pveState, pveControllers) = EncounterBuilder.Build(pack, enc, players);
        new DuelEngine(new SeededRandom(1)).Run(pveState, pveControllers, maxRounds: 1, format: DuelFormat.PvE, startingTeam: 0);
        Assert.Empty(pveState.TeamA[0].Cards!.OutOfDuel);
    }

    [Fact]
    public void A_spell_that_is_not_allowed_in_pve_is_left_out_of_a_pve_duel()
    {
        var pack = ContentPackLoader.Load(Mutate("\"id\": \"fire.glow\", \"name\": \"Glow\", \"school\": \"fire\",",
                                                 "\"id\": \"fire.glow\", \"name\": \"Glow\", \"school\": \"fire\", \"pve\": false,"));
        var enc = pack.EncounterById("enc.e");
        var (state, controllers) = EncounterBuilder.Build(pack, enc, new Dictionary<string, IDuelController> { ["char.p"] = new PassController() });
        new DuelEngine(new SeededRandom(1)).Run(state, controllers, maxRounds: 1, format: enc.Format);
        Assert.Equal(new[] { "fire.glow", "fire.glow" }, state.TeamA[0].Cards!.OutOfDuel.Select(c => c.Spell.Id));
    }

    [Fact]
    public void A_wizard_ai_slot_casts_cards_from_its_hand_while_a_creature_slot_does_not()
    {
        var pack = ContentPackLoader.Load(Mutate("\"teamB\": [ { \"character\": \"char.c\", \"controller\": \"ai\" } ]",
            "\"teamB\": [ { \"character\": \"char.p\", \"controller\": \"ai\", \"wizard\": true } ]"));
        var enc = pack.EncounterById("enc.e");
        var (state, controllers) = EncounterBuilder.Build(pack, enc, new Dictionary<string, IDuelController> { ["char.p"] = new PassController() });
        new DuelEngine(new SeededRandom(3)).Run(state, controllers, maxRounds: 4, format: enc.Format);

        var piles = state.TeamB[0].Cards!;
        Assert.NotEmpty(piles.DiscardPile);        // it cast zaps from its hand
        Assert.All(piles.DiscardPile, c => Assert.Equal("fire.zap", c.Spell.Id));
        Assert.True(state.TeamA[0].Health < state.TeamA[0].MaxHealth);
    }

    // ---- the shipped starter pack --------------------------------------------------------------------

    private static readonly Dictionary<string, int> PvPLevels = new()
    {
        ["fire.triple-tinder"] = 40, ["ice.tidewall"] = 40, ["fire.ember-plume"] = 40, ["ice.sapping-mist"] = 1,
        ["storm.snare-gust"] = 20, ["storm.charged-front"] = 30, ["myth.cairn-crush"] = 50,
        ["life.heartwood-surge"] = 30, ["death.ossuary-blow"] = 40, ["star.bulwark-gleam"] = 60, ["star.steady-constellation"] = 170,
        ["fire.kindled-snare"] = 20, ["balance.triad-snare"] = 20, ["ice.rime-edge"] = 40, ["myth.mosaic-edge"] = 20,
        ["life.thorn-edge"] = 20, ["balance.even-edge"] = 20, ["storm.arc-edge"] = 20, ["balance.tally-reset"] = 20,
    };

    private static readonly string[] NotInPvP =
    {
        "fire.smolder", "fire.wildfire-sweep", "ice.whiteout-squall", "storm.sever-charm", "storm.loosened-grip",
        "storm.thunderhead-verdict", "myth.epic-stampede",
        "life.evergreen-mantle", "life.wildbloom-burst", "death.creeping-rot", "balance.shifting-dunes", "balance.rust-bloom",
    };

    [Fact]
    public void Every_starter_spell_has_the_permission_recorded_in_card_sources()
    {
        Assert.Equal(60 + 53 + 226 + 83 + 128 + 27 + 56 + 36 + 18 + 101 + 339 + ItemCardTests.ItemOnlySpells, Starter.Spells.Count);   // C7: + the item-only spells, at the end
        foreach (var s in Starter.Spells.Take(60))   // the 60 older cards; the 53 cards50 cards are pinned in Cards50CardTests
        {
            Assert.True(s.AllowedInPvE, s.Id);
            Assert.Equal(!NotInPvP.Contains(s.Id) || !PvpHouseRuleTests.HitsEveryEnemy(s), s.AllowedInPvP);
            Assert.Equal(PvPLevels.TryGetValue(s.Id, out var level) ? level : (int?)null, s.PvPLevel);
        }
    }

    [Fact]
    public void The_reshuffle_card_is_a_four_pip_balance_self_card_for_pvp_level_20_and_one_per_deck()
    {
        var card = Starter.Spell("balance.tally-reset");
        Assert.Equal("Tally Reset", card.Name);
        Assert.Equal("balance", card.SchoolId);
        Assert.Equal(4, card.PipCost);
        Assert.Equal(1.0, card.Accuracy);
        Assert.Equal(TargetMode.Self, card.Mode);
        Assert.IsType<ReshuffleEffect>(Assert.Single(card.Effects));
        Assert.True(card.AllowedInPvE);
        Assert.True(card.AllowedInPvP);
        Assert.Equal(20, card.PvPLevel);
        Assert.Equal(1, card.MaxCopies);
        Assert.Single(Starter.Spells, s => s.IsReshuffle);
        Assert.Null(Starter.Spell("storm.arc-edge").MaxCopies);   // only the reshuffle is one per deck
    }

    [Fact]
    public void Each_starter_deck_has_one_reshuffle_fits_14_3_5_and_has_a_side_deck_that_repeats_a_charm_or_ward()
    {
        static bool CharmOrWard(Spell s) => s.Effects.Any(e => e is BladeEffect or ShieldEffect or TrapEffect or WeaknessEffect);
        foreach (var deck in Starter.Decks.Where(d => d.Id.EndsWith("-starter")))   // the three starter decks; the seven level 50 decks are pinned in Cards50DeckTests
        {
            Assert.Equal((14, 3, 5), (deck.MaxCards, deck.MaxCopies, deck.MaxTreasure));
            Assert.Equal(1, deck.Cards.Where(c => Starter.Spell(c.SpellId).IsReshuffle).Sum(c => c.Copies));
            Assert.InRange(deck.Cards.Sum(c => c.Copies), 1, 14);
            Assert.All(deck.Cards.GroupBy(c => c.SpellId), g => Assert.InRange(g.Sum(c => c.Copies), 1, 3));
            Assert.InRange(deck.SideCards.Sum(c => c.Copies), 1, 5);

            var mainCharms = deck.Cards.Select(c => Starter.Spell(c.SpellId)).Where(CharmOrWard).Select(s => s.Id).ToHashSet();
            Assert.Contains(deck.SideCards, c => mainCharms.Contains(c.SpellId));
        }
    }

    [Fact]
    public void Only_the_fire_versus_ice_encounter_is_pvp_and_it_is_the_only_one_with_a_format()
    {
        Assert.Equal(DuelFormat.PvPAlternating, Starter.EncounterById("enc.fire-vs-ice").Format);
        // enc.wizards-duel (cards50 spec, section 5) is the second PvP encounter and the only one with a computer wizard.
        Assert.Equal(DuelFormat.PvPAlternating, Starter.EncounterById("enc.wizards-duel").Format);
        Assert.All(Starter.Encounters.Where(e => e.Id is not ("enc.fire-vs-ice" or "enc.wizards-duel")), e => Assert.Equal(DuelFormat.PvE, e.Format));
        Assert.All(Starter.Encounters.Where(e => e.Id != "enc.wizards-duel").SelectMany(e => e.TeamA.Concat(e.TeamB)), s => Assert.False(s.Wizard));
    }
}

internal static class W3ContentTestExtensions
{
    /// <summary>The pack with every deck's side deck emptied, so the writer has nothing non-default to write.</summary>
    public static ContentPack WithoutSideDeck(this ContentPack pack) =>
        pack with { Decks = pack.Decks.Select(d => d with { SideCards = Array.Empty<DeckCard>() }).ToList() };
}
