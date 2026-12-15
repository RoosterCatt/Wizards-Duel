using System.Text;
using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// [U24, update 0.8.4.3] The website pool lane as a card's level in every mode: a card that sits in a pool takes its lane as
/// <see cref="Spell.Level"/> (the box, 0 included) and as <see cref="Spell.PvPLevel"/> when that stays a valid flag — a lane-0
/// PvP card means "any level" (null), and a pvp:false card keeps its own PvP flag (none is invented). An unpooled version of a
/// pooled card follows the card's lane; a card in no pool is unchanged. The resolution (school pool wins over Universal, lowest
/// lane on a tie) is baked by <c>tools/make-card-lanes.py</c> into the embedded <c>content/card-lanes.json</c>.
/// </summary>
public class CardLaneTests
{
    // fire.zap has a pvpLevel (30); its version B has none; fire.frost has a pvpLevel (20); fire.pyre is pvp:false; fire.surge has a pvpLevel (12); fire.bolt has none.
    private const string Pack = """
        {
          "id": "lanes",
          "name": "Lane Pack",
          "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" } ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.75, "targetMode": "singleEnemy", "pvpLevel": 30, "effects": [ { "type": "damage", "amount": 42 } ] },
            { "id": "fire.zap.b", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.8, "targetMode": "singleEnemy", "version": "B", "versionOf": "fire.zap", "effects": [ { "type": "damage", "amount": 50 } ] },
            { "id": "fire.frost", "name": "Frost", "school": "fire", "pipCost": 3, "accuracy": 0.8, "targetMode": "singleEnemy", "pvpLevel": 20, "effects": [ { "type": "damage", "amount": 60 } ] },
            { "id": "fire.pyre", "name": "Pyre", "school": "fire", "pipCost": 4, "accuracy": 0.85, "targetMode": "allEnemies", "pvp": false, "effects": [ { "type": "damage", "amount": 70 } ] },
            { "id": "fire.surge", "name": "Surge", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "allEnemies", "pvpLevel": 12, "effects": [ { "type": "damage", "amount": 10 } ] },
            { "id": "fire.bolt", "name": "Bolt", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 8 } ] }
          ]
        }
        """;

    private static ContentPack Load(IReadOnlyDictionary<string, int> cardLevels, IReadOnlyDictionary<string, int>? cardLanes)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Pack));
        return ContentPackLoader.Load(stream, cardLevels, cardLanes);
    }

    [Fact]
    public void Overlay_sets_Level_always_and_PvPLevel_only_when_it_stays_a_valid_flag()
    {
        var cardLevels = new Dictionary<string, int> { ["fire.bolt"] = 8 };
        var cardLanes = new Dictionary<string, int>
        {
            ["fire.zap"] = 5,     // PvP card, lane >= 1 -> both fields = 5 (the version fire.zap.b is deliberately NOT in the map)
            ["fire.frost"] = 0,   // PvP card, lane 0 -> Level 0, PvPLevel null ("any level")
            ["fire.pyre"] = 7,    // pvp:false card -> Level 7, PvPLevel unchanged (no PvP flag invented)
        };

        var pack = Load(cardLevels, cardLanes);

        // A PvP card, lane >= 1: the lane wins over its own pvpLevel (30) and lands on BOTH fields.
        Assert.Equal(5, pack.Spell("fire.zap").Level);
        Assert.Equal(5, pack.Spell("fire.zap").PvPLevel);

        // An unpooled version follows its base's lane, on both fields.
        Assert.Equal(5, pack.Spell("fire.zap.b").Level);
        Assert.Equal(5, pack.Spell("fire.zap.b").PvPLevel);

        // A PvP card at lane 0: the box shows 0, but PvPLevel is null (any level) — never the forbidden pvpLevel 0, even though its JSON had 20.
        Assert.Equal(0, pack.Spell("fire.frost").Level);
        Assert.Null(pack.Spell("fire.frost").PvPLevel);

        // A pvp:false card: the box shows the lane, but its PvP flag is left as the file set it (null here) — no flag is invented.
        Assert.False(pack.Spell("fire.pyre").AllowedInPvP);
        Assert.Equal(7, pack.Spell("fire.pyre").Level);
        Assert.Null(pack.Spell("fire.pyre").PvPLevel);

        // A card in no pool is unchanged: surge keeps its pvpLevel, bolt its card-levels number, PvPLevel as the JSON has it.
        Assert.Equal(12, pack.Spell("fire.surge").Level);
        Assert.Equal(12, pack.Spell("fire.surge").PvPLevel);
        Assert.Equal(8, pack.Spell("fire.bolt").Level);
        Assert.Null(pack.Spell("fire.bolt").PvPLevel);

        // CONTROL: the SAME json with no lane map — the overlay does not fire, so none of the lane results are there.
        // This fails if the overlay were applied unconditionally (zap would be 5; frost 0/null; pyre would carry 7).
        var control = Load(cardLevels, cardLanes: null);
        Assert.Equal(30, control.Spell("fire.zap").Level);          // its own pvpLevel, not the lane 5
        Assert.Equal(30, control.Spell("fire.zap").PvPLevel);
        Assert.Equal(30, control.Spell("fire.zap.b").Level);        // the version follows its base's level (30)...
        Assert.Null(control.Spell("fire.zap.b").PvPLevel);          // ...but its OWN PvPLevel stays null — the overlay is what sets it
        Assert.Equal(20, control.Spell("fire.frost").Level);        // its own pvpLevel, not the lane 0
        Assert.Equal(20, control.Spell("fire.frost").PvPLevel);
        Assert.Null(control.Spell("fire.pyre").Level);              // no pvpLevel, not in card-levels -> no level, not the lane 7
        Assert.Null(control.Spell("fire.pyre").PvPLevel);
        Assert.Equal(12, control.Spell("fire.surge").Level);
        Assert.Equal(12, control.Spell("fire.surge").PvPLevel);
        Assert.Equal(8, control.Spell("fire.bolt").Level);
        Assert.Null(control.Spell("fire.bolt").PvPLevel);
    }

    [Fact]
    public void EmbeddedLanes_are_applied_to_the_starter_pack_and_resolve_school_over_universal()
    {
        var pack = SampleContent.StarterPack;
        var lanes = EmbeddedLanes();
        var known = pack.Spells.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(969, lanes.Count);
        foreach (var (id, lane) in lanes)
        {
            Assert.False(id.StartsWith("item.", StringComparison.Ordinal), id);     // item.* cards are never in a pool
            Assert.True(known.Contains(id), id);                                    // every pooled id is a card the pack knows
            var s = pack.Spell(id);
            Assert.Equal(lane, s.Level);                                            // the box always shows the lane
            if (s.AllowedInPvP)
                Assert.Equal(lane >= 1 ? (int?)lane : null, s.PvPLevel);            // a PvP card: the lane when 1+, else "any level" (null)
            // a pvp:false card keeps its own PvP flag (none invented) -> left unasserted
        }

        // Resolution spot-checks: a school pool wins over Universal, and a tie takes the lowest lane.
        // Muted Resolve is in Universal lane 1 AND the balance pool lane 0 -> balance wins, lane 0 (a PvP card, so PvPLevel is null = any level).
        Assert.Equal(0, lanes["balance.muted-resolve"]);
        var muted = pack.Spell("balance.muted-resolve");
        Assert.Equal(0, muted.Level);
        if (muted.AllowedInPvP) Assert.Null(muted.PvPLevel);
        // A Universal-only card keeps its universal lane on both fields (a PvP card at lane 5).
        Assert.Equal(5, lanes["sun.reading-glasses"]);
        var glasses = pack.Spell("sun.reading-glasses");
        Assert.Equal(5, glasses.Level);
        if (glasses.AllowedInPvP) Assert.Equal(5, glasses.PvPLevel);
    }

    /// <summary>
    /// The SHIPPED starter pack pinned on real cards with HAND-WRITTEN expected values (measured from the live website pool file; none read back from
    /// card-lanes.json): the lane is the card's Level and, for a PvP card at lane 1+, its PvPLevel; a lane-0 PvP card is "any level" (PvPLevel null).
    /// These are the numbers the roguelike deck generators (tools/make-start-decks.py, tools/make-arc1-roster.py) must agree with.
    /// </summary>
    [Fact]
    public void ShippedStarterPack_real_cards_carry_their_website_lane_as_Level_and_PvPLevel()
    {
        var pack = SampleContent.StarterPack;

        var flu = pack.Spell("death.three-day-flu");
        Assert.Equal(33, flu.Level);
        Assert.Equal(33, flu.PvPLevel);

        var heart = pack.Spell("death.sniffly-heart");
        Assert.Equal(5, heart.Level);
        Assert.Equal(5, heart.PvPLevel);

        var mist = pack.Spell("ice.sapping-mist");
        Assert.Equal(15, mist.Level);
        Assert.Equal(15, mist.PvPLevel);

        Assert.Equal(5, pack.Spell("sun.reading-glasses").Level);

        var snare = pack.Spell("death.mortal-snare");
        Assert.Equal(0, snare.Level);
        Assert.Null(snare.PvPLevel);                   // lane 0 = any level

        // CONTROL 1: a deliberately wrong expectation FAILS (the asserts above are not vacuous): Three-Day Flu is not level 34, Mortal Snare is not level 1.
        Assert.Throws<Xunit.Sdk.EqualException>(() => Assert.Equal(34, flu.Level));
        Assert.Throws<Xunit.Sdk.EqualException>(() => Assert.Equal(1, snare.Level));

        // CONTROL 2: the same card in the pack loaded WITHOUT the lane overlay does not say 33 — the lane (not the json / card-levels number) is what the pin measures.
        var noLanes = SampleContent.StarterPackNoLanes;
        Assert.NotEqual(33, noLanes.Spell("death.three-day-flu").Level);
        Assert.NotEqual(15, noLanes.Spell("ice.sapping-mist").Level);
    }

    private static Dictionary<string, int> EmbeddedLanes()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream("ArcanaDuel.Content.card-lanes.json")
            ?? throw new InvalidOperationException("Embedded resource 'ArcanaDuel.Content.card-lanes.json' is missing.");
        return JsonSerializer.Deserialize<Dictionary<string, int>>(stream)
            ?? throw new InvalidOperationException("Embedded resource 'ArcanaDuel.Content.card-lanes.json' is empty.");
    }
}
