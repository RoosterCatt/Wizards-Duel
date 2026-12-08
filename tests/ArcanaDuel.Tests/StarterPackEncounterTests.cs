using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The shipped sample content: <c>characters[]</c> and <c>encounters[]</c> in <c>content/starter-pack.json</c>.
/// All numbers are placeholders (Q3); these tests pin the SHAPE (ids, team layouts, controller mix,
/// resolved refs) and that every encounter really builds and plays, not the tuning.
/// </summary>
public class StarterPackEncounterTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private sealed class PassController : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    [Fact]
    public void Ships_the_pinned_characters_each_resolved_to_the_packs_own_gear_deck_and_school()
    {
        Assert.Equal(
            new[] { "char.cinder-adept", "char.brine-warden", "char.gust-skirmisher", "char.ashen-brawler", "char.straw-husk" },
            Pack.Characters.Take(5).Select(c => c.Id));   // the seven level 50 wizards follow (Cards50DeckTests)
        var schoolIds = Pack.Schools.Select(s => s.Id).ToHashSet();
        foreach (var c in Pack.Characters)
        {
            Assert.Contains(c.Build.SchoolId, schoolIds);
            Assert.NotNull(c.Build.Deck);
            Assert.Same(Pack.DeckById(c.Build.Deck!.Id), c.Build.Deck);
            Assert.All(c.Build.Gear, g => Assert.Same(Pack.GearById(g.Id), g));
            Assert.True(c.Build.BaseMaxHealth >= 1);
        }
    }

    [Fact]
    public void The_adept_exercises_level_scaling_and_gear_and_the_husk_exercises_an_override()
    {
        var adept = Pack.CharacterById("char.cinder-adept").Build;
        Assert.Equal(2, adept.Level);
        Assert.Equal(new[] { "gear.hearthwool-cowl", "gear.lantern-ring" }, adept.Gear.Select(g => g.Id));
        Assert.Equal(500 + 40 + 60, adept.Build().MaxHealth);     // base + (level-1)*40 + cowl 60

        var husk = Pack.CharacterById("char.straw-husk").Build;
        Assert.Equal(6, husk.BaseStartingPips);
        Assert.Equal(2, husk.StartingPipsOverride);
        Assert.Equal(2, husk.Build().Pips.PlainPips);             // the override replaced the aggregated 6
    }

    [Fact]
    public void Ships_a_pve_encounter_a_pvp_encounter_and_a_multi_per_side_encounter_with_the_pinned_layouts()
    {
        Assert.Equal(new[] { "enc.training-yard", "enc.fire-vs-ice", "enc.crossfire", "enc.wizards-duel" }, Pack.Encounters.Select(e => e.Id));

        var pve = Pack.EncounterById("enc.training-yard");
        Assert.Equal(new[] { new EncounterSlot("char.cinder-adept", ControllerKind.Player) }, pve.TeamA);
        Assert.Equal(new[] { new EncounterSlot("char.straw-husk", ControllerKind.Ai) }, pve.TeamB);

        var pvp = Pack.EncounterById("enc.fire-vs-ice");
        Assert.All(pvp.TeamA.Concat(pvp.TeamB), s => Assert.Equal(ControllerKind.Player, s.Controller));

        var team = Pack.EncounterById("enc.crossfire");
        Assert.Equal(
            new[] { new EncounterSlot("char.cinder-adept", ControllerKind.Player), new EncounterSlot("char.brine-warden", ControllerKind.Ai) },
            team.TeamA);
        Assert.Equal(
            new[] { new EncounterSlot("char.gust-skirmisher", ControllerKind.Ai), new EncounterSlot("char.ashen-brawler", ControllerKind.Ai) },
            team.TeamB);
    }

    [Theory]
    [InlineData("enc.training-yard", 1, 1)]
    [InlineData("enc.fire-vs-ice", 1, 1)]
    [InlineData("enc.crossfire", 2, 2)]
    public void Every_shipped_encounter_builds_to_the_expected_team_sizes(string id, int a, int b)
    {
        var players = Pack.Characters.ToDictionary(c => c.Id, _ => (IDuelController)new PassController());
        var (state, controllers) = EncounterBuilder.Build(Pack, Pack.EncounterById(id), players);
        Assert.Equal(a, state.TeamA.Count);
        Assert.Equal(b, state.TeamB.Count);
        Assert.Equal(a + b, controllers.Count);
    }

    [Fact]
    public void The_training_yard_plays_with_a_player_driven_by_the_same_ai_and_the_ai_side_really_acts()
    {
        var enc = Pack.EncounterById("enc.training-yard");
        var adept = Pack.CharacterById("char.cinder-adept");
        var players = new Dictionary<string, IDuelController>
        {
            [adept.Id] = new GreedyAiController(adept.Build.Deck!.Cards.Select(c => Pack.Spell(c.SpellId)).ToList()),
        };
        var (state, controllers) = EncounterBuilder.Build(Pack, enc, players);
        var outcome = new DuelEngine(new SeededRandom(7)).Run(state, controllers, maxRounds: 60);

        Assert.True(outcome.Rounds >= 1);
        // The ai-controlled husk drew real fire from a real fight: someone lost health, and the husk side chose casts.
        Assert.True(state.TeamA[0].Health < state.TeamA[0].MaxHealth || state.TeamB[0].Health < state.TeamB[0].MaxHealth);
        Assert.True(state.TeamA[0].Health < state.TeamA[0].MaxHealth, "the husk (ai slot) never damaged the adept");
    }

    [Fact]
    public void The_crossfire_runs_with_three_ai_slots_and_one_player_through_the_real_engine()
    {
        var enc = Pack.EncounterById("enc.crossfire");
        var (state, controllers) = EncounterBuilder.Build(Pack, enc,
            new Dictionary<string, IDuelController> { ["char.cinder-adept"] = new PassController() });
        Assert.Equal(3, controllers.Values.OfType<GreedyAiController>().Count());

        var outcome = new DuelEngine(new SeededRandom(11)).Run(state, controllers, maxRounds: 80);
        Assert.True(outcome.Rounds >= 1);
        Assert.Contains(state.TeamA.Concat(state.TeamB), c => c.Health < c.MaxHealth);
    }
}
