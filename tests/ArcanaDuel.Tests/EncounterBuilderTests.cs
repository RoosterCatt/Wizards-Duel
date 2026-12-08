using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// <see cref="EncounterBuilder"/>: slot order, controller wiring (ai candidates from the deck in deck
/// order, whole-pack fallback when deckless, player lookup keyed by character id, NAMED failure when a
/// player slot has no controller), fresh state per build, and one end-to-end duel through the engine.
/// The pack spells are ordered alpha, beta, gamma in pack order but the deck lists beta BEFORE alpha, so
/// a tie-break by deck order is distinguishable from a tie-break by pack order.
/// </summary>
public class EncounterBuilderTests
{
    internal const string PackJson = """
        {
          "id": "eb",
          "name": "Encounter Builder Pack",
          "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "ice", "name": "Ice" } ],
          "spells": [
            { "id": "a.alpha", "name": "Alpha", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 10 } ] },
            { "id": "b.beta",  "name": "Beta",  "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 20 } ] },
            { "id": "c.gamma", "name": "Gamma", "school": "fire", "pipCost": 3, "accuracy": 1, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 30 } ] }
          ],
          "decks": [
            { "id": "deck.bb", "name": "Beta First", "school": "fire", "cards": [ { "spell": "b.beta", "copies": 1 }, { "spell": "a.alpha", "copies": 1 } ] }
          ],
          "characters": [
            { "id": "char.hero",   "name": "Hero Mage",   "school": "fire", "base": { "maxHealth": 300, "startingPips": 5 } },
            { "id": "char.decked", "name": "Decked Mage", "school": "fire", "base": { "maxHealth": 200, "startingPips": 5 }, "deck": "deck.bb" },
            { "id": "char.dummy",  "name": "Dummy",       "school": "ice",  "base": { "maxHealth": 400 } },
            { "id": "char.third",  "name": "Third",       "school": "ice",  "base": { "maxHealth": 150 } }
          ],
          "encounters": [
            { "id": "enc.pve", "name": "PvE",
              "teamA": [ { "character": "char.hero", "controller": "player" } ],
              "teamB": [ { "character": "char.decked", "controller": "ai" }, { "character": "char.dummy", "controller": "ai" } ] },
            { "id": "enc.2v2", "name": "Two v Two",
              "teamA": [ { "character": "char.hero", "controller": "player" }, { "character": "char.decked", "controller": "ai" } ],
              "teamB": [ { "character": "char.third", "controller": "ai" }, { "character": "char.dummy", "controller": "ai" } ] },
            { "id": "enc.bots", "name": "Bots",
              "teamA": [ { "character": "char.hero", "controller": "ai" } ],
              "teamB": [ { "character": "char.decked", "controller": "ai" } ] },
            { "id": "enc.twins", "name": "Twin Players",
              "teamA": [ { "character": "char.hero", "controller": "player" }, { "character": "char.hero", "controller": "player" } ],
              "teamB": [ { "character": "char.dummy", "controller": "ai" } ] }
          ]
        }
        """;

    private static readonly ContentPack Pack = ContentPackLoader.Load(PackJson);

    private sealed class PassController : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private static IReadOnlyDictionary<string, IDuelController> Players(IDuelController c, string id = "char.hero") =>
        new Dictionary<string, IDuelController> { [id] = c };

    // ---- state + slot order ----

    [Fact]
    public void Builds_both_teams_in_slot_order_with_the_exact_team_sizes()
    {
        var (state, _) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.2v2"), Players(new PassController()));
        Assert.Equal(new[] { "Hero Mage", "Decked Mage" }, state.TeamA.Select(c => c.Name));
        Assert.Equal(new[] { "Third", "Dummy" }, state.TeamB.Select(c => c.Name));
    }

    [Fact]
    public void Built_combatants_carry_the_characters_assembled_stats()
    {
        var (state, _) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.pve"), Players(new PassController()));
        var hero = state.TeamA[0];
        Assert.Equal(300, hero.MaxHealth);
        Assert.Equal(300, hero.Health);
        Assert.Equal(5, hero.Pips.PlainPips);
        Assert.Null(hero.Deck);
        Assert.Same(Pack.DeckById("deck.bb"), state.TeamB[0].Deck);
        Assert.Equal(400, state.TeamB[1].MaxHealth);
    }

    [Fact]
    public void Every_slots_combatant_gets_exactly_one_controller_keyed_by_the_combatant_instance()
    {
        var (state, controllers) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.2v2"), Players(new PassController()));
        Assert.Equal(4, controllers.Count);
        foreach (var c in state.TeamA.Concat(state.TeamB))
            Assert.True(controllers.ContainsKey(c), $"no controller for {c.Name}");
    }

    [Fact]
    public void Two_slots_naming_the_same_character_yield_distinct_combatants()
    {
        var pass = new PassController();
        var (state, controllers) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.twins"), Players(pass));
        Assert.Equal(2, state.TeamA.Count);
        Assert.NotSame(state.TeamA[0], state.TeamA[1]);
        // one external controller instance legally drives both player slots
        Assert.Same(pass, controllers[state.TeamA[0]]);
        Assert.Same(pass, controllers[state.TeamA[1]]);
        Assert.Equal(3, controllers.Count);
    }

    [Fact]
    public void Each_build_returns_fresh_combatants_so_a_duel_does_not_leak_into_the_next()
    {
        var enc = Pack.EncounterById("enc.bots");
        var (first, firstControllers) = EncounterBuilder.Build(Pack, enc);
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(first, firstControllers);
        Assert.True(first.TeamA[0].IsDefeated);          // the first duel really did mutate its combatants

        var (second, _) = EncounterBuilder.Build(Pack, enc);
        Assert.NotSame(first.TeamA[0], second.TeamA[0]);
        Assert.Equal(300, second.TeamA[0].Health);
        Assert.Equal(200, second.TeamB[0].Health);
    }

    // ---- controllers ----

    [Fact]
    public void Player_slots_get_the_supplied_controller_and_ai_slots_get_a_GreedyAiController()
    {
        var mine = new PassController();
        var (state, controllers) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.pve"), Players(mine));
        Assert.Same(mine, controllers[state.TeamA[0]]);
        Assert.IsType<GreedyAiController>(controllers[state.TeamB[0]]);
        Assert.IsType<GreedyAiController>(controllers[state.TeamB[1]]);
        Assert.NotSame(controllers[state.TeamB[0]], controllers[state.TeamB[1]]);   // one AI per slot
    }

    [Fact]
    public void Ai_candidates_come_from_the_deck_in_deck_order_so_the_tie_breaks_to_the_first_deck_card()
    {
        var (state, controllers) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.2v2"), Players(new PassController()));
        var decked = state.TeamA[1];
        var action = controllers[decked].SelectAction(state, decked);

        // beta and alpha both cost 1; the deck lists beta first (pack order lists alpha first), gamma is off-deck.
        Assert.Equal("b.beta", action.Spell!.Id);
        Assert.Same(state.TeamB[0], action.Target);   // weakest living enemy: Third (150) < Dummy (400)
    }

    [Fact]
    public void A_deckless_ai_falls_back_to_every_pack_spell_so_it_can_cast_the_priciest()
    {
        var (state, controllers) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.bots"));
        var hero = state.TeamA[0];
        Assert.Null(hero.Deck);
        var action = controllers[hero].SelectAction(state, hero);

        Assert.Equal("c.gamma", action.Spell!.Id);    // cost 3, only reachable if candidates = ALL pack spells
        Assert.Same(state.TeamB[0], action.Target);
    }

    [Fact]
    public void An_all_ai_encounter_runs_to_a_decisive_finish_through_the_real_engine()
    {
        var (state, controllers) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.bots"));
        var outcome = new DuelEngine(ScriptedRandom.AlwaysHit).Run(state, controllers);

        Assert.True(outcome.HasWinner);
        Assert.False(outcome.DrawByRoundLimit);
        Assert.Same(state.TeamB, outcome.Winner);        // Decked Mage (20 dmg for 1 pip, every round) outpaces the 30-dmg/3-pip hero
        Assert.True(state.TeamA[0].IsDefeated);
        Assert.False(state.TeamB[0].IsDefeated);
    }

    [Fact]
    public void A_wizard_ai_slot_gets_the_duelist_and_a_creature_ai_slot_gets_the_greedy_one()
    {
        var enc = new EncounterDef("enc.wiz", "Wizard",
            new[] { new EncounterSlot("char.decked", ControllerKind.Ai) { Wizard = true } },   // has deck.bb
            new[] { new EncounterSlot("char.dummy", ControllerKind.Ai) });                     // deckless creature
        var (state, controllers) = EncounterBuilder.Build(Pack, enc);

        Assert.IsType<DuelistAiController>(controllers[state.TeamA[0]]);
        Assert.IsType<GreedyAiController>(controllers[state.TeamB[0]]);
        Assert.NotNull(state.TeamA[0].Cards);    // the wizard draws a hand
        Assert.Null(state.TeamB[0].Cards);       // the creature has no hand
    }

    // ---- failure modes: a player slot without a controller is a NAMED error ----

    [Fact]
    public void Throws_naming_the_encounter_and_character_when_no_player_controllers_are_supplied()
    {
        var ex = Assert.Throws<ArgumentException>(() => EncounterBuilder.Build(Pack, Pack.EncounterById("enc.pve")));
        Assert.Contains("enc.pve", ex.Message);
        Assert.Contains("char.hero", ex.Message);
    }

    [Fact]
    public void Throws_naming_the_encounter_and_character_when_the_key_is_missing_from_the_map()
    {
        var wrongKey = Players(new PassController(), id: "char.dummy");   // keyed by a character that is not a player slot
        var ex = Assert.Throws<ArgumentException>(() => EncounterBuilder.Build(Pack, Pack.EncounterById("enc.2v2"), wrongKey));
        Assert.Contains("enc.2v2", ex.Message);
        Assert.Contains("char.hero", ex.Message);
    }

    [Fact]
    public void Unneeded_player_controllers_are_ignored_for_an_all_ai_encounter()
    {
        var (_, controllers) = EncounterBuilder.Build(Pack, Pack.EncounterById("enc.bots"), Players(new PassController()));
        Assert.Equal(2, controllers.Count);
        Assert.All(controllers.Values, c => Assert.IsType<GreedyAiController>(c));
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => EncounterBuilder.Build(null!, Pack.EncounterById("enc.bots")));
        Assert.Throws<ArgumentNullException>(() => EncounterBuilder.Build(Pack, null!));
    }

    [Fact]
    public void An_encounter_slot_naming_a_character_the_pack_lacks_throws_KeyNotFound_naming_it()
    {
        var bad = new EncounterDef("enc.bad", "Bad",
            new[] { new EncounterSlot("char.ghost", ControllerKind.Ai) },
            new[] { new EncounterSlot("char.dummy", ControllerKind.Ai) });
        var ex = Assert.Throws<KeyNotFoundException>(() => EncounterBuilder.Build(Pack, bad));
        Assert.Contains("char.ghost", ex.Message);
    }
}
