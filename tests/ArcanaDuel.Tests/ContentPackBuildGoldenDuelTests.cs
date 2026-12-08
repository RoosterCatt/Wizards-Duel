using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase 3 capstone golden: a duel built ENTIRELY FROM DATA. An inline original JSON pack supplies
/// schools, spells, gear and decks; both fighters are assembled by <see cref="CharacterBuild"/>
/// resolving gear/deck from the loaded pack. Crit/block/power-pip chance are 0 on both sides, so by
/// the frozen roll-order contract the ONLY rolls are one accuracy roll per committed damaging cast
/// (no crit, block or power-pip roll) and the end-state is exactly pinnable.
///
/// <para>Every pinned number is hand-computed from TurnResolver's pipeline. With no charm / ward /
/// aura / crit in play it reduces to <c>damage = round-away-from-zero(base x (1 - max(0, targetResist - attackerPierce)))</c>,
/// floored at 0.</para>
///
/// <para>Two controls re-run the same plan with ONE thing changed (a gear piece; the deck) and
/// assert the end-state moves, so gear and deck are provably real consumers.</para>
/// </summary>
public class ContentPackBuildGoldenDuelTests
{
    private const string PackJson = """
        {
          "id": "fire-brine-build-pack",
          "name": "Fire and Brine Build Pack",
          "provenance": "original-authored",
          "schools": [
            { "id": "cinder", "name": "Cinder" },
            { "id": "brine",  "name": "Brine" }
          ],
          "spells": [
            { "id": "cinder.bolt", "name": "Cinder Bolt", "school": "cinder", "pipCost": 1, "accuracy": 0.75,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 100 } ] },
            { "id": "cinder.nova", "name": "Inferno Nova", "school": "cinder", "pipCost": 2, "accuracy": 0.75,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 200 } ] },
            { "id": "brine.wave", "name": "Brine Wave", "school": "brine", "pipCost": 1, "accuracy": 0.75,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 60 } ] },
            { "id": "brine.mend", "name": "Brine Mend", "school": "brine", "pipCost": 2, "accuracy": 0.75,
              "targetMode": "selfOrAlly", "effects": [ { "type": "heal", "amount": 50 } ] }
          ],
          "gear": [
            { "id": "gear.ashen-mantle", "name": "Ashen Mantle",
              "modifiers": { "maxHealth": 60, "resist": { "brine": 0.25 } } },
            { "id": "gear.needle-gauntlets", "name": "Needle Gauntlets",
              "modifiers": { "pierce": 0.30 } },
            { "id": "gear.tidal-scale", "name": "Tidal Scale",
              "modifiers": { "maxHealth": 50, "resist": { "cinder": 0.50 } } }
          ],
          "decks": [
            { "id": "deck.cinder-duelist", "name": "Duelist's Deck", "school": "cinder",
              "cards": [ { "spell": "cinder.bolt", "copies": 3 } ] },
            { "id": "deck.brine-warden", "name": "Warden's Deck", "school": "brine",
              "cards": [ { "spell": "brine.wave", "copies": 2 }, { "spell": "brine.mend", "copies": 1 } ] }
          ]
        }
        """;

    // One round cap for every run: the golden's kill lands in round 5 exactly, and the gear control
    // is cut off at the same round so the comparison is like-for-like (same script, same cap).
    private const int RoundCap = 5;

    private static readonly string[] FullGear = { "gear.ashen-mantle", "gear.needle-gauntlets" };
    private static readonly string[] GearWithoutPierce = { "gear.ashen-mantle" };

    // ---- scenario -------------------------------------------------------------------------

    /// <summary>
    /// Ardent (cinder): base 200 + Level 3 x 40/level (= +80) + mantle 60 => 340 max health; pierce
    /// 0.30 (gauntlets) when worn; resist brine 0.25 (mantle); 2 starting pips. Crit/block/power-pip 0.
    /// </summary>
    private static CharacterBuild AttackerBuild(ContentPack pack, string[] gearIds, bool useDeck) =>
        new("Ardent", "cinder")
        {
            Level = 3,
            HealthPerLevel = 40,
            BaseMaxHealth = 200,
            BaseStartingPips = 2,
            BaseCritChance = 0.0,
            BaseBlockChance = 0.0,
            BasePowerPipChance = 0.0,
            Gear = gearIds.Select(pack.GearById).ToArray(),
            Deck = useDeck ? pack.DeckById("deck.cinder-duelist") : null,
        };

    /// <summary>
    /// Marlow (brine): base 250 + tidal scale 50 => 300 max health; resist cinder 0.50 (scale); no
    /// pierce; 0 starting pips. Crit/block/power-pip 0. Deck allows Brine Wave.
    /// </summary>
    private static CharacterBuild DefenderBuild(ContentPack pack) =>
        new("Marlow", "brine")
        {
            BaseMaxHealth = 250,
            BaseCritChance = 0.0,
            BaseBlockChance = 0.0,
            BasePowerPipChance = 0.0,
            Gear = new[] { pack.GearById("gear.tidal-scale") },
            Deck = pack.DeckById("deck.brine-warden"),
        };

    /// <summary>Ardent: round 1 Bolt, round 2 Inferno Nova (NOT in the Duelist's Deck), then Bolt every
    /// round after. Also records Marlow's health at every decision, as a measured trace.</summary>
    private sealed class AttackerPlan(Spell bolt, Spell nova, Combatant foe) : IDuelController
    {
        private int _call;
        public List<int> FoeHealthAtDecision { get; } = new();

        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            _call++;
            FoeHealthAtDecision.Add(foe.Health);
            return DuelAction.Cast(_call == 2 ? nova : bolt, foe);
        }
    }

    private sealed class RepeatCast(Spell spell, Combatant foe) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Cast(spell, foe);
    }

    private sealed record Run(
        Combatant Ardent, Combatant Marlow, DuelState Duel, DuelOutcome Outcome,
        ScriptedRandom Rng, IReadOnlyList<int> MarlowHealthSeenByArdent);

    private static Run Fight(string[] attackerGear, bool attackerHasDeck, double[] rolls)
    {
        var pack = ContentPackLoader.Load(PackJson);
        var ardent = AttackerBuild(pack, attackerGear, attackerHasDeck).Build();
        var marlow = DefenderBuild(pack).Build();
        var duel = new DuelState(new[] { ardent }, new[] { marlow });

        var ardentPlan = new AttackerPlan(pack.Spell("cinder.bolt"), pack.Spell("cinder.nova"), marlow);
        var marlowPlan = new RepeatCast(pack.Spell("brine.wave"), ardent);

        var rng = new ScriptedRandom(rolls);
        var outcome = new DuelEngine(rng).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [ardent] = ardentPlan,
            [marlow] = marlowPlan,
        }, maxRounds: RoundCap, startingTeam: 0);

        return new Run(ardent, marlow, duel, outcome, rng, ardentPlan.FoeHealthAtDecision);
    }

    // 0.0 always lands (roll < 0.75); 0.9 always fizzles. Marlow's round-2 Wave is the one scripted fizzle.
    private const double Hit = 0.0;
    private const double Fizzle = 0.9;

    // ---- stat sanity: the builds really are what the data says -----------------------------

    [Fact]
    public void Builds_from_the_loaded_pack_aggregate_base_level_and_gear_exactly()
    {
        var pack = ContentPackLoader.Load(PackJson);
        var ardent = AttackerBuild(pack, FullGear, useDeck: true).Build();
        var marlow = DefenderBuild(pack).Build();

        Assert.Equal(340, ardent.MaxHealth);                  // 200 base + (3-1) x 40 level + 60 mantle
        Assert.Equal(0.30, ardent.Pierce, 10);                // needle gauntlets
        Assert.Equal(0.25, ardent.ResistFor("brine"), 10);    // ashen mantle
        Assert.Equal(0.0, ardent.ResistFor("cinder"), 10);
        Assert.Equal(2, ardent.Pips.Count);

        Assert.Equal(300, marlow.MaxHealth);                  // 250 base + 50 scale
        Assert.Equal(0.0, marlow.Pierce, 10);
        Assert.Equal(0.50, marlow.ResistFor("cinder"), 10);   // tidal scale

        foreach (var c in new[] { ardent, marlow })           // no crit / block / power-pip roll possible
        {
            Assert.Equal(0.0, c.CritChance);
            Assert.Equal(0.0, c.BlockChance);
            Assert.Equal(0.0, c.PowerPipChance);
        }

        Assert.True(ardent.Deck!.Allows("cinder.bolt"));
        Assert.False(ardent.Deck.Allows("cinder.nova"));      // the excluded spell
    }

    // ---- GOLDEN ----------------------------------------------------------------------------

    [Fact]
    public void Golden_data_built_duel_reaches_the_exact_pinned_end_state()
    {
        // Roll script (8 rolls). Round 2 Ardent's Nova is off-deck => skipped, NO roll.
        //   R1: Ardent Bolt  Hit | Marlow Wave Hit
        //   R2: Ardent Nova (skipped, no roll) | Marlow Wave Fizzle
        //   R3: Ardent Bolt  Hit | Marlow Wave Hit
        //   R4: Ardent Bolt  Hit | Marlow Wave Hit
        //   R5: Ardent Bolt  Hit -> Marlow falls, so Marlow never acts
        var run = Fight(FullGear, attackerHasDeck: true,
            new[] { Hit, Hit, Fizzle, Hit, Hit, Hit, Hit, Hit });

        // Bolt on Marlow: resist 0.50 - pierce 0.30 = 0.20 -> 100 x (1 - 0.20) = 80.   (no pierce: 50)
        // Wave on Ardent: resist(brine) 0.25, Marlow pierce 0       -> 60  x (1 - 0.25) = 45.
        // Marlow: 300 -> 220 -> (Nova skipped) -> 140 -> 60 -> 0 (80 overkill floors at 0): bolts in R1,R3,R4,R5.
        // Ardent: 340 - 3 landed Waves x 45 (R1,R3,R4; R2 fizzled; R5 never happens) = 340 - 135 = 205.
        Assert.Equal(0, run.Marlow.Health);
        Assert.True(run.Marlow.IsDefeated);
        Assert.Equal(205, run.Ardent.Health);
        Assert.Equal(5, run.Outcome.Rounds);
        Assert.True(run.Outcome.HasWinner);
        Assert.Same(run.Duel.TeamA, run.Outcome.Winner);       // Ardent wins
        Assert.False(run.Outcome.DrawByRoundLimit);
        Assert.Equal(0, run.Rng.Remaining);                    // all 8 scripted rolls used, none extra (an extra would have thrown)

        // The off-deck Nova really did nothing: Marlow's health Ardent saw at each decision
        // (R1..R5) shows no Nova drop between R2 and R3, and Ardent's pips were not spent on it.
        Assert.Equal(new[] { 300, 220, 220, 140, 60 }, run.MarlowHealthSeenByArdent);
        // Pips: 2 start + 5 round pips - 4 Bolts (cost 1) = 3; the skipped Nova spent nothing.
        Assert.Equal(3, run.Ardent.Pips.Count);
    }

    // ---- CONTROL (a): gear matters ---------------------------------------------------------

    [Fact]
    public void Control_a_removing_the_pierce_gear_moves_the_end_state()
    {
        // Same scenario, same plan, same round cap; Ardent's Needle Gauntlets (pierce 0.30) removed.
        // Bolt now: resist 0.50 - pierce 0 = 0.50 -> 100 x 0.50 = 50 (vs 80).
        // The slower kill means Marlow survives round 5 and Waves again, consuming ONE extra roll
        // (the 9th). The script is the golden's 8 rolls plus that one Hit - nothing else differs.
        var run = Fight(GearWithoutPierce, attackerHasDeck: true,
            new[] { Hit, Hit, Fizzle, Hit, Hit, Hit, Hit, Hit, Hit });

        // Marlow: 300 -> 250 -> (Nova skipped) -> 200 -> 150 -> 100: four Bolts x 50 = 200. Alive.
        // Ardent: 340 - 4 landed Waves x 45 (R1,R3,R4,R5) = 340 - 180 = 160.
        Assert.Equal(100, run.Marlow.Health);
        Assert.False(run.Marlow.IsDefeated);
        Assert.Equal(160, run.Ardent.Health);
        Assert.Equal(5, run.Outcome.Rounds);
        Assert.False(run.Outcome.HasWinner);
        Assert.True(run.Outcome.DrawByRoundLimit);
        Assert.Equal(0, run.Rng.Remaining);
        Assert.Equal(new[] { 300, 250, 250, 200, 150 }, run.MarlowHealthSeenByArdent);

        // Delta vs GOLDEN (Marlow 0 / Ardent 205 / winner Ardent): Marlow +100 health (0 -> 100),
        // Ardent -45 health (205 -> 160), and the win becomes a round-limit draw. 80 vs 50 per Bolt.
        var golden = Fight(FullGear, attackerHasDeck: true,
            new[] { Hit, Hit, Fizzle, Hit, Hit, Hit, Hit, Hit });
        Assert.Equal(100, run.Marlow.Health - golden.Marlow.Health);
        Assert.Equal(-45, run.Ardent.Health - golden.Ardent.Health);
        Assert.NotEqual(golden.Outcome.HasWinner, run.Outcome.HasWinner);
    }

    // ---- CONTROL (b): the deck constraint matters ------------------------------------------

    [Fact]
    public void Control_b_lifting_the_deck_lets_the_blocked_cast_resolve_and_changes_the_outcome()
    {
        // Same scenario, same plan, same gear, same cap; Ardent's Deck = null. Round 2's Inferno Nova
        // now RESOLVES, consuming one accuracy roll (so the script gains one Hit at that position).
        //   R1: Bolt Hit | Wave Hit
        //   R2: Nova Hit (200 x (1 - 0.20) = 160)  | Wave Fizzle
        //   R3: Bolt Hit (80) -> Marlow falls
        // Marlow: 300 -> 220 -> 60 -> 0 (80 overkill floors at 0).
        // Ardent: 340 - 1 landed Wave x 45 (R1 only; R2 fizzled; R3 never acts for Marlow) = 295.
        // Pips: 2 start + 3 round pips - Bolt(1) - Nova(2) - Bolt(1) = 1.
        var run = Fight(FullGear, attackerHasDeck: false,
            new[] { Hit, Hit, Hit, Fizzle, Hit });

        Assert.Null(run.Ardent.Deck);
        Assert.Equal(0, run.Marlow.Health);
        Assert.Equal(295, run.Ardent.Health);
        Assert.Equal(3, run.Outcome.Rounds);
        Assert.Same(run.Duel.TeamA, run.Outcome.Winner);
        Assert.False(run.Outcome.DrawByRoundLimit);
        Assert.Equal(0, run.Rng.Remaining);
        Assert.Equal(new[] { 300, 220, 60 }, run.MarlowHealthSeenByArdent);
        Assert.Equal(1, run.Ardent.Pips.Count);

        // Delta vs GOLDEN (deck on): same winner, but the Nova cut the duel from 5 rounds to 3,
        // Ardent finishes +90 health (205 -> 295: two fewer enemy turns), and 3 fewer rolls
        // (8 -> 5) and 2 fewer unspent pips (3 -> 1) because the blocked cast is no longer skipped.
        var golden = Fight(FullGear, attackerHasDeck: true,
            new[] { Hit, Hit, Fizzle, Hit, Hit, Hit, Hit, Hit });
        Assert.Equal(5, golden.Outcome.Rounds);
        Assert.Equal(-2, run.Outcome.Rounds - golden.Outcome.Rounds);
        Assert.Equal(90, run.Ardent.Health - golden.Ardent.Health);
        Assert.Equal(-2, run.Ardent.Pips.Count - golden.Ardent.Pips.Count);
    }
}
