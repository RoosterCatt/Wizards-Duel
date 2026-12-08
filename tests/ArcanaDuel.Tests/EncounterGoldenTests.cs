using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase 4 from-JSON goldens: every duel here is built ENTIRELY through <see cref="EncounterBuilder"/> from an
/// inline original JSON pack (characters[] + encounters[]), run by the real <see cref="DuelEngine"/> with
/// <see cref="GreedyAiController"/> driving every <c>ai</c> slot, and pinned to an exact end-state.
///
/// <para><b>RNG budget.</b> Every character has <c>powerPipChance</c>, <c>critChance</c> and <c>blockChance</c>
/// unset (0), and every spell has accuracy 1.0. By the frozen roll-order contract the ONLY draws are therefore
/// ONE accuracy roll per committed cast (0 power-pip rolls: chance 0 means no roll; no crit; no block). Each
/// test scripts exactly that many <c>0.0</c> (land) values and asserts <c>rng.Remaining == 0</c>: the engine
/// consumed precisely the hand-counted number of casts, none extra (an extra draw would throw).</para>
///
/// <para><b>Cards.</b> Player slots with a deck draw from it, and a cast card is not drawn again, so the two player
/// characters use <c>deck.ice-deep</c> (six Brine Splash, limit raised to six): enough splashes for every cast below.
/// The AI slots here are creatures, with no hand.</para>
///
/// <para><b>Hand-traced.</b> No resist/gear/charm/ward is in play, so a landed cast deals exactly its spell's
/// base damage (floored at 0). Each round: every living combatant gains one plain pip (cap 7); turn order is
/// A[0],B[0],A[1],B[1],...; the AI casts the highest affordable deck-allowed spell (ties: deck order) at the
/// lowest-health living enemy (ties: lowest team index), AllEnemies spells hit every living enemy. Spells:
/// spark 1 pip/30, lance 2/70, flare 4/AoE 25 (fire); splash 1/20, surge 3/100 (ice).</para>
/// </summary>
public class EncounterGoldenTests
{
    // Tokens (WARDEN_HP, RANGER_HP, FLARE_DMG) are substituted by PackText() before every Load so the controls
    // can move ONE JSON number. The template is never loaded raw.
    private const string PackTemplate = """
        {
          "id": "arena-goldens",
          "name": "Arena Goldens",
          "provenance": "original-authored",
          "schools": [
            { "id": "fire", "name": "Fire" },
            { "id": "ice",  "name": "Ice" }
          ],
          "spells": [
            { "id": "fire.spark", "name": "Spark", "school": "fire", "pipCost": 1, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 30 } ] },
            { "id": "fire.lance", "name": "Cinder Lance", "school": "fire", "pipCost": 2, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 70 } ] },
            { "id": "fire.flare", "name": "Fire Flare", "school": "fire", "pipCost": 4, "accuracy": 1.0,
              "targetMode": "allEnemies", "effects": [ { "type": "damage", "amount": FLARE_DMG } ] },
            { "id": "ice.splash", "name": "Brine Splash", "school": "ice", "pipCost": 1, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 20 } ] },
            { "id": "ice.surge", "name": "Ice Surge", "school": "ice", "pipCost": 3, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 100 } ] }
          ],
          "decks": [
            { "id": "deck.fire",       "name": "Fire Basics", "school": "fire",
              "cards": [ { "spell": "fire.spark", "copies": 2 }, { "spell": "fire.lance", "copies": 1 } ] },
            { "id": "deck.fire-grand", "name": "Fire Grand",  "school": "fire",
              "cards": [ { "spell": "fire.spark", "copies": 2 }, { "spell": "fire.flare", "copies": 1 } ] },
            { "id": "deck.ice",        "name": "Ice Basics",  "school": "ice",
              "cards": [ { "spell": "ice.splash", "copies": 2 }, { "spell": "ice.surge", "copies": 1 } ] },
            { "id": "deck.ice-deep",   "name": "Ice Deep",    "school": "ice", "maxCopies": 6,
              "cards": [ { "spell": "ice.splash", "copies": 6 }, { "spell": "ice.surge", "copies": 1 } ] }
          ],
          "characters": [
            { "id": "char.vanguard",       "name": "Vanguard",      "school": "fire", "base": { "maxHealth": 150, "startingPips": 1 }, "deck": "deck.fire" },
            { "id": "char.hexer",          "name": "Hexer",         "school": "fire", "base": { "maxHealth": 90,  "startingPips": 3 }, "deck": "deck.fire-grand" },
            { "id": "char.scout",          "name": "Scout",         "school": "fire", "base": { "maxHealth": 70,  "startingPips": 0 }, "deck": "deck.fire" },
            { "id": "char.colossus",       "name": "Colossus",      "school": "fire", "base": { "maxHealth": 200, "startingPips": 3 }, "deck": "deck.fire-grand" },
            { "id": "char.brute",          "name": "Brute",         "school": "fire", "base": { "maxHealth": 130, "startingPips": 1 }, "deck": "deck.fire" },
            { "id": "char.recruit-fire",  "name": "Fire Recruit", "school": "fire", "base": { "maxHealth": 100, "startingPips": 0 }, "deck": "deck.fire" },
            { "id": "char.sentinel",       "name": "Sentinel",      "school": "ice",  "base": { "maxHealth": 150, "startingPips": 1 }, "deck": "deck.ice" },
            { "id": "char.sentinel-bare",  "name": "Bare Sentinel", "school": "ice",  "base": { "maxHealth": 150, "startingPips": 1 } },
            { "id": "char.adept",          "name": "Adept",         "school": "ice",  "base": { "maxHealth": 70,  "startingPips": 0 }, "deck": "deck.ice" },
            { "id": "char.pup",            "name": "Pup",           "school": "ice",  "base": { "maxHealth": 60,  "startingPips": 1 }, "deck": "deck.ice" },
            { "id": "char.recruit-ice",   "name": "Ice Recruit",  "school": "ice",  "base": { "maxHealth": 100, "startingPips": 0 }, "deck": "deck.ice" },
            { "id": "char.warden",         "name": "Warden",        "school": "ice",  "base": { "maxHealth": WARDEN_HP, "startingPips": 0 }, "deck": "deck.ice-deep" },
            { "id": "char.ranger",         "name": "Ranger",        "school": "ice",  "base": { "maxHealth": RANGER_HP, "startingPips": 0 }, "deck": "deck.ice-deep" }
          ],
          "encounters": [
            { "id": "enc.duo", "name": "Duo",
              "teamA": [ { "character": "char.vanguard", "controller": "ai" }, { "character": "char.scout", "controller": "ai" } ],
              "teamB": [ { "character": "char.sentinel", "controller": "ai" }, { "character": "char.adept", "controller": "ai" } ] },
            { "id": "enc.duo-bare", "name": "Duo, bare sentinel",
              "teamA": [ { "character": "char.vanguard", "controller": "ai" }, { "character": "char.scout", "controller": "ai" } ],
              "teamB": [ { "character": "char.sentinel-bare", "controller": "ai" }, { "character": "char.adept", "controller": "ai" } ] },
            { "id": "enc.colossus-vs-pups", "name": "One v Two",
              "teamA": [ { "character": "char.colossus", "controller": "ai" } ],
              "teamB": [ { "character": "char.pup", "controller": "ai" }, { "character": "char.pup", "controller": "ai" } ] },
            { "id": "enc.three-v-two", "name": "Three v Two",
              "teamA": [ { "character": "char.vanguard", "controller": "ai" }, { "character": "char.scout", "controller": "ai" }, { "character": "char.scout", "controller": "ai" } ],
              "teamB": [ { "character": "char.sentinel", "controller": "ai" }, { "character": "char.sentinel", "controller": "ai" } ] },
            { "id": "enc.four-v-four", "name": "Four v Four",
              "teamA": [ { "character": "char.vanguard", "controller": "ai" }, { "character": "char.hexer", "controller": "ai" }, { "character": "char.scout", "controller": "ai" }, { "character": "char.scout", "controller": "ai" } ],
              "teamB": [ { "character": "char.sentinel", "controller": "ai" }, { "character": "char.adept", "controller": "ai" }, { "character": "char.adept", "controller": "ai" }, { "character": "char.adept", "controller": "ai" } ] },
            { "id": "enc.eight-v-eight", "name": "Eight v Eight",
              "teamA": [
                { "character": "char.recruit-fire", "controller": "ai" }, { "character": "char.recruit-fire", "controller": "ai" },
                { "character": "char.recruit-fire", "controller": "ai" }, { "character": "char.recruit-fire", "controller": "ai" },
                { "character": "char.recruit-fire", "controller": "ai" }, { "character": "char.recruit-fire", "controller": "ai" },
                { "character": "char.recruit-fire", "controller": "ai" }, { "character": "char.recruit-fire", "controller": "ai" } ],
              "teamB": [
                { "character": "char.recruit-ice", "controller": "ai" }, { "character": "char.recruit-ice", "controller": "ai" },
                { "character": "char.recruit-ice", "controller": "ai" }, { "character": "char.recruit-ice", "controller": "ai" },
                { "character": "char.recruit-ice", "controller": "ai" }, { "character": "char.recruit-ice", "controller": "ai" },
                { "character": "char.recruit-ice", "controller": "ai" }, { "character": "char.recruit-ice", "controller": "ai" } ] },
            { "id": "enc.pve-duo", "name": "Player pair v brute",
              "teamA": [ { "character": "char.warden", "controller": "player" }, { "character": "char.ranger", "controller": "player" } ],
              "teamB": [ { "character": "char.brute", "controller": "ai" } ] }
          ]
        }
        """;

    private static string PackText(int wardenHp = 120, int rangerHp = 80, int flareDamage = 25) =>
        PackTemplate
            .Replace("WARDEN_HP", wardenHp.ToString())
            .Replace("RANGER_HP", rangerHp.ToString())
            .Replace("FLARE_DMG", flareDamage.ToString());

    private static ContentPack LoadPack(int wardenHp = 120, int rangerHp = 80, int flareDamage = 25) =>
        ContentPackLoader.Load(PackText(wardenHp, rangerHp, flareDamage));

    // ---- harness ---------------------------------------------------------------------------

    /// <summary>One accuracy-roll budget: <paramref name="casts"/> values of 0.0, each of which lands (accuracy 1.0).</summary>
    private static ScriptedRandom Landing(int casts) => new(Enumerable.Repeat(0.0, casts).ToArray());

    private sealed record Fight(
        DuelState State, IReadOnlyDictionary<Combatant, IDuelController> Controllers, DuelOutcome Outcome, ScriptedRandom Rng);

    private static Fight Play(ContentPack pack, string encounterId, int casts, int maxRounds = 100,
        IReadOnlyDictionary<string, IDuelController>? players = null)
    {
        var (state, controllers) = EncounterBuilder.Build(pack, pack.EncounterById(encounterId), players);
        var rng = Landing(casts);
        // W2: run PvP-alternating with an explicit Team-A-first start, which reproduces the Phase-4
        // interleaved turn order (A[0],B[0],A[1],B[1],...) and consumes no setup roll. The side going
        // SECOND (Team B) gets one extra starting pip (item 10): PowerPipChance 0 -> a plain pip, no roll.
        var outcome = new DuelEngine(rng).Run(state, controllers, maxRounds, DuelFormat.PvPAlternating, startingTeam: 0);
        return new Fight(state, controllers, outcome, rng);
    }

    private static int[] Healths(IReadOnlyList<Combatant> team) => team.Select(c => c.Health).ToArray();

    private static string WinnerLabel(Fight f) =>
        ReferenceEquals(f.Outcome.Winner, f.State.TeamA) ? "A" :
        ReferenceEquals(f.Outcome.Winner, f.State.TeamB) ? "B" : "none";

    /// <summary>Canonical end-state text: equal strings mean identical end-states, field for field.</summary>
    private static string Signature(Fight f) =>
        $"A=[{string.Join(",", Healths(f.State.TeamA))}] B=[{string.Join(",", Healths(f.State.TeamB))}] " +
        $"winner={WinnerLabel(f)} rounds={f.Outcome.Rounds} draw={f.Outcome.DrawByRoundLimit} rngLeft={f.Rng.Remaining}";

    /// <summary>The player-side stand-in: every turn, cast the spell at the first living enemy. Counts its invocations.</summary>
    private sealed class FocusFire(Spell spell) : IDuelController
    {
        public int Calls { get; private set; }

        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            Calls++;
            var enemies = ReferenceEquals(duel.TeamOf(actor), duel.TeamA) ? duel.TeamB : duel.TeamA;
            return DuelAction.Cast(spell, enemies.First(c => !c.IsDefeated));
        }
    }

    // ---- GOLDEN 1: 2v2 ---------------------------------------------------------------------

    [Fact]
    public void Golden_2v2_all_ai_resolves_to_the_exact_pinned_end_state()
    {
        // W2 (moved by item 10: Team B, going second, each start +1 pip). Order V,N,S,D (N=Sentinel, S=Scout, D=Adept).
        // Start pips after +1: Sentinel 2, Adept 1. R1 pips: V2 N3 S1 D2.
        // R1: V lance(2) -> lowest enemy Adept 70 -> DEAD | N (3 pips) surge(3) -> lowest enemy Scout 70 -> DEAD
        //     | (Scout, Adept dead)                                                                   2 casts
        // R2 (V1 N1): V spark -> Sentinel 150 -> 120 | N splash -> Vanguard 150 -> 130                 2 casts
        // R3..R5: V spark 30/rd -> Sentinel 90,60,30 ; N splash 20/rd -> Vanguard 110,90,70           2 casts each
        // R6: V spark -> Sentinel 0 DEAD (N dead before acting)                                        1 cast
        // => 2+2+2+2+2+1 = 11 rolls. Vanguard 150 - 4 splashes(20) = 70; Sentinel 150 - 5 sparks(30) = 0.
        // A [70, 0]  B [0, 0]  winner A  rounds 6.
        var f = Play(LoadPack(), "enc.duo", casts: 11);

        Assert.Equal(new[] { "Vanguard", "Scout" }, f.State.TeamA.Select(c => c.Name));
        Assert.Equal(new[] { "Sentinel", "Adept" }, f.State.TeamB.Select(c => c.Name));
        Assert.All(f.Controllers.Values, c => Assert.IsType<GreedyAiController>(c));

        Assert.Equal(new[] { 70, 0 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 0, 0 }, Healths(f.State.TeamB));
        Assert.Same(f.State.TeamA, f.Outcome.Winner);
        Assert.Equal(6, f.Outcome.Rounds);
        Assert.False(f.Outcome.DrawByRoundLimit);
        Assert.Equal(0, f.Rng.Remaining);
    }

    [Fact]
    public void Golden_2v2_rng_budget_is_exact_one_roll_short_runs_the_script_dry()
    {
        // Teeth for `Remaining == 0`: the same fight with ONE fewer scripted roll (10 vs the 11 it needs) must exhaust the script.
        Assert.Throws<InvalidOperationException>(() => Play(LoadPack(), "enc.duo", casts: 10));
    }

    [Fact]
    public void Golden_2v2_control_a_deckless_sentinel_casts_off_deck_and_moves_the_end_state()
    {
        // Control: the Sentinel loses its deck ("char.sentinel-bare" is identical but deckless), so its AI
        // candidates become EVERY pack spell in pack order [spark, lance, flare, splash, surge]. (W2: Team B
        // still starts +1 pip.) R1: Sentinel-bare (3 pips) picks surge (cost 3, the priciest affordable) -> Scout DEAD;
        // V lance -> Adept DEAD (2 casts). Then Vanguard 150 vs Sentinel-bare 150, each 1 pip: Sentinel-bare now
        // casts Spark (cost 1, 30) because spark beats splash on candidate order -> both trade 30/round. R2..R5
        // drop each to 30, R6 V spark -> Sentinel-bare 0 DEAD. 2 + 2*4 + 1 = 11 casts.
        // => A [30, 0]  B [0, 0]  winner A  rounds 6. Vanguard ends 30 (off-deck Spark 30/round) vs the decked
        //    golden's 70 (Splash 20/round) -- that 40-health gap is what the lost deck moves.
        var f = Play(LoadPack(), "enc.duo-bare", casts: 11);

        Assert.Null(f.State.TeamB[0].Deck);
        Assert.Equal(new[] { 30, 0 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 0, 0 }, Healths(f.State.TeamB));
        Assert.Same(f.State.TeamA, f.Outcome.Winner);
        Assert.Equal(6, f.Outcome.Rounds);
        Assert.Equal(0, f.Rng.Remaining);

        var golden = Play(LoadPack(), "enc.duo", casts: 11);
        Assert.NotEqual(Signature(golden), Signature(f));
        Assert.Equal(-40, f.State.TeamA[0].Health - golden.State.TeamA[0].Health);   // Vanguard 30 (off-deck Spark) vs 70 (deck Splash)
        Assert.Equal(6, golden.Outcome.Rounds);                                      // both end on round 6
    }

    // ---- GOLDEN 2: uneven teams (team sizes are data only) ---------------------------------

    [Fact]
    public void Golden_1v2_one_boss_slot_against_two_slots_of_the_same_character_resolves_exactly()
    {
        // A = [Colossus 200hp/3pips, deck spark+flare]   B = [Pup 60/1, Pup 60/1] (one character in two slots => two combatants)
        // order: Colossus, Pup0, Pup1.   W2 item 10: Team B goes SECOND, so each Pup starts +1 pip (1 -> 2).
        // R1 pip-gen: Colossus 3->4, Pup0 2->3, Pup1 2->3.
        // R1: C flare(4) AoE 25 -> Pup0 60->35, Pup1 60->35 (ONE accuracy roll for the whole AoE)
        //     | Pup0 (3 pips) surge(3) 100 -> Colossus 200->100 | Pup1 surge(3) 100 -> Colossus 100->0 DEAD    3 casts => 3 rolls
        // Both Pups can afford Ice Surge on R1 ONLY because of the going-second +1 pip; Colossus falls before
        // ever casting a second spell. B wins round 1.  A [0]  B [35, 35].
        var f = Play(LoadPack(), "enc.colossus-vs-pups", casts: 3);

        Assert.Single(f.State.TeamA);
        Assert.Equal(2, f.State.TeamB.Count);
        Assert.NotSame(f.State.TeamB[0], f.State.TeamB[1]);
        Assert.Equal(new[] { 0 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 35, 35 }, Healths(f.State.TeamB));
        Assert.Same(f.State.TeamB, f.Outcome.Winner);
        Assert.Equal(1, f.Outcome.Rounds);
        Assert.False(f.Outcome.DrawByRoundLimit);
        Assert.Equal(0, f.Rng.Remaining);
    }

    [Fact]
    public void Golden_3v2_three_slots_against_two_resolves_exactly_with_index_tie_breaks_on_both_sides()
    {
        // A = [Vanguard 150/1, Scout 70/0, Scout 70/0]   B = [Sentinel 150/1, Sentinel 150/1]
        // order (interleave A,B): V, N0, S0, N1, S1.   W2 item 10: Team B second -> each Sentinel +1 pip (1 -> 2).
        // R1 pip-gen: V 1->2, N0 2->3, S0 0->1, N1 2->3, S1 0->1.
        // R1: V lance(2) -> tie 150/150 lowest-index N0 80 | N0 (3 pips) surge(3) 100 -> lowest enemy Scout0 70->0 DEAD
        //     | S0 dead skip | N1 (3 pips) surge(3) 100 -> lowest living enemy Scout1 70->0 DEAD | S1 dead skip        3 casts
        //     Both Sentinels Surge R1 (only affordable thanks to the going-second +1 pip), wiping BOTH Scouts at once.
        //     End R1: A [150, 0, 0]  B [80, 150].  Now one Vanguard (spark 30/rd) vs two Sentinels (splash 20/rd each).
        // R2 (V1 N0 1 N1 1): V spark -> N0 80->50 | N0 splash -> V 150->130 | N1 splash -> V 130->110                    3 casts
        // R3 (V1 N0 1 N1 1): V spark -> N0 50->20 | N0 splash -> V 110->90 | N1 splash -> V 90->70                       3 casts
        // R4: V spark -> N0 20->0 DEAD | (N0 dead) | N1 splash -> V 70->50                                               2 casts
        // R5: V spark -> N1 150->120 | N1 splash -> V 50->30                                                             2 casts
        // R6: V spark -> N1 120->90 | N1 splash -> V 30->10                                                              2 casts
        // R7: V spark -> N1 90->60 | N1 splash -> V 10->0 DEAD                                                           2 casts
        // => 3+3+3+2+2+2+2 = 17 rolls. Two Sentinels out-focus one Vanguard: B wins, N1 ends 60.  A [0,0,0] B [0, 60].
        var f = Play(LoadPack(), "enc.three-v-two", casts: 17);

        Assert.Equal(3, f.State.TeamA.Count);
        Assert.Equal(2, f.State.TeamB.Count);
        Assert.Equal(new[] { 0, 0, 0 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 0, 60 }, Healths(f.State.TeamB));
        Assert.Same(f.State.TeamB, f.Outcome.Winner);
        Assert.Equal(7, f.Outcome.Rounds);
        Assert.Equal(0, f.Rng.Remaining);
    }

    // ---- GOLDEN 3: larger teams (>= 4v4; the 1..8 range is data, not code) ------------------

    [Fact]
    public void Golden_4v4_with_an_aoe_caster_resolves_to_the_exact_pinned_end_state()
    {
        // A = [Vanguard 150/1, Hexer 90/3 (spark+flare), Scout 70/0, Scout 70/0]
        // B = [Sentinel 150/1, Adept 70/0, Adept 70/0, Adept 70/0]
        // order (interleave): V, N(Sentinel), H, D0, S0(Scout0), D1, S1(Scout1), D2.
        // W2 item 10: Team B second -> Sentinel +1 (1->2), each Adept +1 (0->1).
        // R1 pip-gen: V 1->2, N 2->3, H 3->4, D0 1->2, S0 0->1, D1 1->2, S1 0->1, D2 1->2.
        // R1: V lance(2) -> lowest tie (Adepts 70) D0 70->0 DEAD | N surge(3) 100 -> lowest tie (Scouts 70) S0 70->0 DEAD
        //     | H flare(4) AoE 25 -> living enemies N 150->125, D1 70->45, D2 70->45 | D0 dead | S0 dead
        //     | D1 (2 pips) splash(1) 20 -> lowest enemy Scout1 70->50 | S1 spark(1) 30 -> lowest-index living enemy D1 45->15
        //     | D2 (2 pips) splash(1) 20 -> Scout1 50->30                                                    6 casts
        //     End R1: A [150, 90, (S0)0, 30]  B [125, (D0)0, 15, 45].
        // R2 (V1 N1 H1 D1:2 S1:1 D2:2): V spark -> lowest enemy D1 15->0 DEAD | N splash -> Scout1 30->10
        //     | H spark -> D2 45->15 | D1 dead | S1 spark -> lowest enemy D2 15->0 DEAD | D2 dead             4 casts
        //     End R2: A [150, 90, 0, 10]  B [125, 0, 0, 0]  (only Sentinel left on B).
        // R3 (V1 N1 H1 S1:1): V spark -> N 125->95 | N splash -> Scout1 10->0 DEAD | H spark -> N 95->65 | S1 dead   3 casts
        // R4 (V1 N1 H1): V spark -> N 65->35 | N splash -> Hexer 90->70 | H spark -> N 35->5                   3 casts
        // R5 (V1): V spark -> N 5->0 DEAD                                                                      1 cast
        // => 6+4+3+3+1 = 17 rolls.  A [150, 70, 0, 0]  B [0,0,0,0]  winner A  rounds 5.
        var f = Play(LoadPack(), "enc.four-v-four", casts: 17);

        Assert.Equal(4, f.State.TeamA.Count);
        Assert.Equal(4, f.State.TeamB.Count);
        Assert.Equal(new[] { "Vanguard", "Hexer", "Scout", "Scout" }, f.State.TeamA.Select(c => c.Name));
        Assert.Equal(new[] { "Sentinel", "Adept", "Adept", "Adept" }, f.State.TeamB.Select(c => c.Name));
        Assert.Equal(8, f.Controllers.Count);

        Assert.Equal(new[] { 150, 70, 0, 0 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 0, 0, 0, 0 }, Healths(f.State.TeamB));
        Assert.Same(f.State.TeamA, f.Outcome.Winner);
        Assert.Equal(5, f.Outcome.Rounds);
        Assert.False(f.Outcome.DrawByRoundLimit);
        Assert.Equal(0, f.Rng.Remaining);
    }

    [Fact]
    public void Golden_4v4_control_changing_one_json_number_flare_25_to_40_moves_the_end_state()
    {
        // Control: only fire.flare's damage changes (25 -> 40), via the JSON token. (Team B still +1 pip second.)
        // R1 (order V,N,H,D0,S0,D1,S1,D2): V lance -> D0 70->0 DEAD | N surge 100 -> S0 70->0 DEAD
        //     | H flare 40 AoE -> N 150->110, D1 70->30, D2 70->30 | D0 dead | S0 dead
        //     | D1 splash -> Scout1 70->50 | S1 spark -> lowest-index living enemy D1 30->0 DEAD | D2 splash -> Scout1 50->30   6 casts
        //     End R1: A [150, 90, 0, 30]  B [110, 0, 0, 30].
        // R2 (V1 N1 H1 D2:2 S1:1): V spark -> D2 30->0 DEAD | N splash -> Scout1 30->10 | H spark -> N 110->80
        //     | D1 dead | S1 spark -> N 80->50 | D2 dead                                                       4 casts
        //     End R2: A [150, 90, 0, 10]  B [50, 0, 0, 0].
        // R3 (V1 N1 H1): V spark -> N 50->20 | N splash -> Scout1 10->0 DEAD | H spark -> N 20->0 DEAD          3 casts
        // => 6+4+3 = 13 rolls. A [150, 90, 0, 0]  B [0,0,0,0]  winner A  rounds 3
        //    (golden flare25: A [150, 70, 0, 0], rounds 5, 17 rolls -- the bigger flare clears the Adepts a round
        //     sooner, so the Sentinel lands ONE fewer splash on the Hexer: Hexer ends 90 here vs 70 in the golden).
        var f = Play(LoadPack(flareDamage: 40), "enc.four-v-four", casts: 13);

        Assert.Equal(new[] { 150, 90, 0, 0 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 0, 0, 0, 0 }, Healths(f.State.TeamB));
        Assert.Same(f.State.TeamA, f.Outcome.Winner);
        Assert.Equal(3, f.Outcome.Rounds);
        Assert.Equal(0, f.Rng.Remaining);

        var golden = Play(LoadPack(), "enc.four-v-four", casts: 17);
        Assert.NotEqual(Signature(golden), Signature(f));
        Assert.Equal(-2, f.Outcome.Rounds - golden.Outcome.Rounds);                  // 3 vs 5
        Assert.Equal(20, f.State.TeamA[1].Health - golden.State.TeamA[1].Health);    // Hexer 90 vs 70
    }

    [Fact]
    public void Golden_8v8_the_max_team_size_is_data_and_the_round_cap_pins_an_exact_draw()
    {
        // 8 Fire Recruits (100hp/0pips, spark 30) v 8 Ice Recruits (100hp/0pips, splash 20); cap = 2 rounds.
        // Everyone is on 1 pip, so every cast is a single spark/splash at the lowest-health enemy (ties: lowest index).
        // R1 (16 casts): B0 takes sparks from A0,A1,A2,A3 (100->70->40->10->0 DEAD); B1 takes A4..A7 (70,40,10,0 DEAD).
        //     A0 takes splashes from B0..B4 (80,60,40,20,0 DEAD); A1 takes B5,B6,B7 (80,60,40).
        //     End R1: A [0, 40, 100 x6]  B [0, 0, 100 x6]
        // R2 (13 casts; A0,B0,B1 are dead and skip): A1,A2,A3 spark B2 (70,40,10) and A4 kills it; B2 splashes A1 (20)
        //     and B3 finishes it; then A5,A6,A7 spark B3 (70,40,10) while B4..B7 splash A2 (80,60,40,20).
        //     End R2: A [0, 0, 20, 100 x5]  B [0, 0, 0, 10, 100 x4].
        // => 29 rolls, nobody wins: a pinned draw-by-round-limit at 2 rounds.
        var f = Play(LoadPack(), "enc.eight-v-eight", casts: 29, maxRounds: 2);

        Assert.Equal(8, f.State.TeamA.Count);
        Assert.Equal(8, f.State.TeamB.Count);
        Assert.Equal(16, f.Controllers.Count);
        Assert.Equal(new[] { 0, 0, 20, 100, 100, 100, 100, 100 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 0, 0, 0, 10, 100, 100, 100, 100 }, Healths(f.State.TeamB));
        Assert.Null(f.Outcome.Winner);
        Assert.False(f.Outcome.HasWinner);
        Assert.True(f.Outcome.DrawByRoundLimit);
        Assert.Equal(2, f.Outcome.Rounds);
        Assert.Equal(0, f.Rng.Remaining);
    }

    // ---- GOLDEN 4: PvE (ai enemies, scripted player side keyed by character id) -------------

    private sealed record PveRun(Fight Fight, FocusFire Warden, FocusFire Ranger);

    private static PveRun PlayPve(ContentPack pack, int casts)
    {
        var splash = pack.Spell("ice.splash");
        var warden = new FocusFire(splash);
        var ranger = new FocusFire(splash);
        var players = new Dictionary<string, IDuelController>
        {
            ["char.warden"] = warden,    // keyed by CHARACTER ID
            ["char.ranger"] = ranger,
        };
        return new PveRun(Play(pack, "enc.pve-duo", casts, players: players), warden, ranger);
    }

    [Fact]
    public void Golden_PvE_ai_brute_picks_the_lower_health_player_and_the_duel_resolves_to_the_pinned_end_state()
    {
        // A = [Warden 120hp (player), Ranger 80hp (player)], both cast Brine Splash (20) at the Brute every turn;
        // B = [Brute 130hp/1pip (ai: spark 30 / lance 70)].   order Warden, Brute, Ranger.
        // R1 (W1 B2 R1): W splash -> Brute 110 | Brute lance(2 pips) -> LOWEST-HEALTH enemy Ranger 80 -> 10 | R splash -> Brute 90        3 casts
        // R2 (W1 B1): W splash -> 70 | Brute spark -> Ranger 10 -> 0 DEAD (before its turn, so Ranger never acts)                      2 casts
        // R3..R5: W splash (Brute 50, 30, 10) | Brute spark -> Warden 120 -> 90, 60, 30                                                6 casts
        // R6: W splash -> Brute 10 -> 0 DEAD                                                                                           1 cast  => 12 rolls
        // => A [30, 0]  B [0]  winner A  rounds 6.   Warden is asked 6 times (R1..R6), Ranger once (R1).
        var pack = LoadPack();
        var (state, controllers) = EncounterBuilder.Build(pack, pack.EncounterById("enc.pve-duo"),
            new Dictionary<string, IDuelController> { ["char.warden"] = new FocusFire(pack.Spell("ice.splash")), ["char.ranger"] = new FocusFire(pack.Spell("ice.splash")) });
        var brute = state.TeamB[0];
        // The AI's very first choice, read before any round: 1 pip -> spark (lance unaffordable), at the lower-health Ranger.
        var first = controllers[brute].SelectAction(state, brute);
        Assert.Equal("fire.spark", first.Spell!.Id);
        Assert.Same(state.TeamA[1], first.Target);

        var run = PlayPve(pack, casts: 12);
        var f = run.Fight;

        Assert.IsType<GreedyAiController>(f.Controllers[f.State.TeamB[0]]);
        Assert.Same(run.Warden, f.Controllers[f.State.TeamA[0]]);
        Assert.Same(run.Ranger, f.Controllers[f.State.TeamA[1]]);

        Assert.Equal(new[] { 30, 0 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 0 }, Healths(f.State.TeamB));
        Assert.Same(f.State.TeamA, f.Outcome.Winner);
        Assert.Equal(6, f.Outcome.Rounds);
        Assert.False(f.Outcome.DrawByRoundLimit);
        Assert.Equal(0, f.Rng.Remaining);
        Assert.Equal(6, run.Warden.Calls);
        Assert.Equal(1, run.Ranger.Calls);
    }

    [Fact]
    public void Golden_PvE_control_swapping_the_two_players_health_makes_the_ai_hit_the_other_one()
    {
        // Control: ONLY the JSON healths are swapped (Warden 80, Ranger 120). The AI's lowest-health rule now picks the
        // WARDEN: R1 lance -> Warden 80 -> 10; R2 spark -> Warden DEAD (it acted first in R2, so it still splashed).
        // The Ranger then takes 30/round (R3 90, R4 60, R5 30). Brute: R1 130->110->90, R2 70->50, R3 30, R4 10, R5 0 DEAD.
        // Casts 3+3+2+2+2 = 12.
        // => A [0, 30]  B [0]  winner A  rounds 5   (baseline: A [30, 0], rounds 6).
        var pack = LoadPack(wardenHp: 80, rangerHp: 120);
        var (state, controllers) = EncounterBuilder.Build(pack, pack.EncounterById("enc.pve-duo"),
            new Dictionary<string, IDuelController> { ["char.warden"] = new FocusFire(pack.Spell("ice.splash")), ["char.ranger"] = new FocusFire(pack.Spell("ice.splash")) });
        var brute = state.TeamB[0];
        var first = controllers[brute].SelectAction(state, brute);
        Assert.Same(state.TeamA[0], first.Target);          // now the Warden (80) is the lowest-health enemy

        var run = PlayPve(pack, casts: 12);
        var f = run.Fight;

        Assert.Equal(new[] { 0, 30 }, Healths(f.State.TeamA));
        Assert.Equal(new[] { 0 }, Healths(f.State.TeamB));
        Assert.Same(f.State.TeamA, f.Outcome.Winner);
        Assert.Equal(5, f.Outcome.Rounds);
        Assert.Equal(0, f.Rng.Remaining);
        Assert.Equal(2, run.Warden.Calls);                  // R1, R2 (dead at R3)
        Assert.Equal(5, run.Ranger.Calls);

        var baseline = PlayPve(LoadPack(), casts: 12).Fight;
        Assert.NotEqual(Signature(baseline), Signature(f));
        Assert.Equal(-1, f.Outcome.Rounds - baseline.Outcome.Rounds);
    }

    // ---- DETERMINISM -----------------------------------------------------------------------

    [Fact]
    public void Determinism_the_same_4v4_encounter_built_and_run_twice_with_fresh_identical_rngs_is_byte_identical()
    {
        var first = Play(LoadPack(), "enc.four-v-four", casts: 17);
        var second = Play(LoadPack(), "enc.four-v-four", casts: 17);

        Assert.NotSame(first.State, second.State);                          // genuinely two independent duels
        Assert.NotSame(first.State.TeamA[0], second.State.TeamA[0]);
        Assert.Equal(Signature(first), Signature(second));
        Assert.Equal("A=[150,70,0,0] B=[0,0,0,0] winner=A rounds=5 draw=False rngLeft=0", Signature(first));

        // Not just health: the pips every combatant ends with are identical too.
        Assert.Equal(
            first.State.TeamA.Concat(first.State.TeamB).Select(c => c.Pips.Count),
            second.State.TeamA.Concat(second.State.TeamB).Select(c => c.Pips.Count));
    }

    // ---- GOLDEN 5: save/load round trip ----------------------------------------------------

    private static void AssertSameEncounter(EncounterDef expected, EncounterDef actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Name, actual.Name);
        // EncounterSlot is a value-equal record, so these compare slot by slot (character, controller) in slot order.
        Assert.Equal(expected.TeamA, actual.TeamA);
        Assert.Equal(expected.TeamB, actual.TeamB);
        Assert.Equal(expected.TeamA.Select(s => s.CharacterId), actual.TeamA.Select(s => s.CharacterId));
        Assert.Equal(expected.TeamB.Select(s => s.Controller), actual.TeamB.Select(s => s.Controller));
    }

    [Fact]
    public void Round_trip_golden_mixed_player_and_ai_encounter_reloads_and_resolves_to_the_identical_end_state()
    {
        // E1: the PvE golden above. Save -> Load -> rebuild the SAME encounter -> run with a FRESH identical script.
        const string E1 = "A=[30,0] B=[0] winner=A rounds=6 draw=False rngLeft=0";

        var original = LoadPack();
        var e1 = PlayPve(original, casts: 12).Fight;
        Assert.Equal(E1, Signature(e1));

        var text = ContentPackWriter.Serialize(original);
        var reloaded = ContentPackLoader.Load(text);

        var originalEnc = original.EncounterById("enc.pve-duo");
        var reloadedEnc = reloaded.EncounterById("enc.pve-duo");
        Assert.NotSame(originalEnc, reloadedEnc);                            // a genuinely re-parsed definition
        AssertSameEncounter(originalEnc, reloadedEnc);
        Assert.Equal(new[] { ControllerKind.Player, ControllerKind.Player }, reloadedEnc.TeamA.Select(s => s.Controller));
        Assert.Equal(new[] { ControllerKind.Ai }, reloadedEnc.TeamB.Select(s => s.Controller));
        Assert.Equal(new[] { "char.warden", "char.ranger" }, reloadedEnc.TeamA.Select(s => s.CharacterId));
        ContentPackStructuralAssert.AssertEqual(original, reloaded);          // whole pack, field by field

        var e2 = PlayPve(reloaded, casts: 12);                               // fresh ScriptedRandom inside Play
        Assert.Equal(E1, Signature(e2.Fight));
        Assert.Equal(new[] { 30, 0 }, Healths(e2.Fight.State.TeamA));
        Assert.Equal(new[] { 0 }, Healths(e2.Fight.State.TeamB));
        Assert.Equal(6, e2.Fight.Outcome.Rounds);
        Assert.Equal(0, e2.Fight.Rng.Remaining);
        Assert.Equal(6, e2.Warden.Calls);
        Assert.Equal(1, e2.Ranger.Calls);
    }

    [Fact]
    public void Round_trip_golden_4v4_all_ai_encounter_reloads_and_resolves_to_the_identical_end_state()
    {
        const string E1 = "A=[150,70,0,0] B=[0,0,0,0] winner=A rounds=5 draw=False rngLeft=0";

        var original = LoadPack();
        var e1 = Play(original, "enc.four-v-four", casts: 17);
        Assert.Equal(E1, Signature(e1));

        var reloaded = ContentPackLoader.Load(ContentPackWriter.Serialize(original));
        var originalEnc = original.EncounterById("enc.four-v-four");
        var reloadedEnc = reloaded.EncounterById("enc.four-v-four");
        AssertSameEncounter(originalEnc, reloadedEnc);
        Assert.Equal(4, reloadedEnc.TeamA.Count);
        Assert.Equal(4, reloadedEnc.TeamB.Count);
        Assert.All(reloadedEnc.TeamA.Concat(reloadedEnc.TeamB), s => Assert.Equal(ControllerKind.Ai, s.Controller));
        ContentPackStructuralAssert.AssertEqual(original, reloaded);

        var e2 = Play(reloaded, "enc.four-v-four", casts: 17);
        Assert.Equal(E1, Signature(e2));
        Assert.Equal(new[] { 150, 70, 0, 0 }, Healths(e2.State.TeamA));
        Assert.Equal(new[] { 0, 0, 0, 0 }, Healths(e2.State.TeamB));
        Assert.Equal(5, e2.Outcome.Rounds);
        Assert.Equal(0, e2.Rng.Remaining);
    }

    [Fact]
    public void Round_trip_control_a_reloaded_pack_with_one_tuning_number_changed_does_not_reproduce_E1()
    {
        // Teeth: the round trip is not vacuous. Change one JSON number in the SAVED text (flare 25 -> 40) and the
        // reloaded encounter resolves to the OTHER end-state (rounds 3), not E1 (rounds 5).
        var saved = ContentPackWriter.Serialize(LoadPack());
        Assert.Contains("\"amount\": 25", saved);
        var tampered = ContentPackLoader.Load(saved.Replace("\"amount\": 25", "\"amount\": 40"));

        var f = Play(tampered, "enc.four-v-four", casts: 13);
        Assert.Equal("A=[150,90,0,0] B=[0,0,0,0] winner=A rounds=3 draw=False rngLeft=0", Signature(f));
    }
}
