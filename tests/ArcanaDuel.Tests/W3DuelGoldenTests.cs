using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Full duels from the shipped <c>content/starter-pack.json</c>, built with <see cref="EncounterBuilder"/> and run on a
/// <see cref="ScriptedRandom"/>. The expected events and end states were worked out by hand from the pack's numbers and
/// the W3 rules; <c>Remaining == 0</c> proves no roll was added or dropped. A roll that picks card number i of n cards
/// left is written <c>Pick(i, n)</c> = (i + 0.5) / n, because the draw index is int(roll * n).
/// <para>The characters (all values from the pack): Cinder Adept, fire, level 2, 600 health (500 base + 40 for level 2 + 60
/// Hearthwool Cowl), 3 pips, 5% crit, 2% pierce; Brine Warden, ice, level 1, 630 health (550 + 80 Brinestitch Vest), 3 pips,
/// 13% ice resist, 4% block; Straw Husk, storm, level 1, 600 health, 2 pips (an override of the 6 in its base).
/// None of them has a power-pip chance, so pips use no roll.</para>
/// </summary>
public class W3DuelGoldenTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private const string Adept = "char.cinder-adept";
    private const string Warden = "char.brine-warden";

    private static double Pick(int index, int of) => (index + 0.5) / of;

    // ---- showing events and piles ----

    private static string One(Card? c) => c is null ? "-" : $"#{c.Id} {c.Spell.Name}{(c.IsTreasure ? "*" : "")}";
    private static string Many(IEnumerable<Card> cards) => string.Join(", ", cards.Select(One));

    private static string Show(DuelEvent e) => e switch
    {
        DuelEvent.DuelStarted d => $"start team {d.StartingTeam}: {string.Join(", ", d.TurnOrder.Select(c => c.Name))}",
        DuelEvent.RoundStarted r => $"round {r.Round}",
        DuelEvent.PipGained p => $"pip {p.Combatant.Name}{(p.IsPower ? " (power)" : "")}",
        DuelEvent.CardsDrawn d => $"draw {d.Combatant.Name}: {Many(d.Cards)}",
        DuelEvent.CardDiscarded d => $"discard {d.Combatant.Name}: {One(d.Card)}",
        DuelEvent.TreasureDrawn t => $"treasure {t.Combatant.Name}: {One(t.Card)}",
        DuelEvent.Reshuffled r => $"reshuffle {r.Combatant.Name}: {Many(r.Cards)}",
        DuelEvent.OverTimeTicked t => $"tick {t.Combatant.Name} {(t.IsHeal ? "heals" : "takes")} {t.Amount}",
        DuelEvent.SpellCast s => $"cast {s.Result.Caster.Name} {One(s.Card)} {s.Result.Outcome}" +
            (s.Result.Landed ? ": " + string.Join(", ", s.Result.Targets.Select(t => $"{t.Target.Name} -{t.DamageDealt} +{t.HealingDone}")) : ""),
        DuelEvent.Passed p => $"pass {p.Combatant.Name} {p.Reason}",
        DuelEvent.StunBlocked s => $"stun blocked {s.Combatant.Name}",
        DuelEvent.Defeated d => $"defeated {d.Combatant.Name}",
        DuelEvent.Revived r => $"revived {r.Combatant.Name}",
        DuelEvent.AuraEnded a => $"aura ended {a.Combatant.Name}",
        DuelEvent.DuelOver o => o.Outcome.HasWinner
            ? $"over: {string.Join(", ", o.Outcome.Winner!.Select(c => c.Name))} win after {o.Outcome.Rounds} rounds"
            : $"over: no winner after {o.Outcome.Rounds} rounds",
        _ => throw new InvalidOperationException(e.ToString()),
    };

    private static string State(Combatant c) =>
        $"{c.Name}: health {c.Health}, pips {c.Pips.PlainPips}+{c.Pips.PowerPips}" + (c.Cards is not { } p ? ", no cards"
        : $", hand [{W3Kit.Nums(p.Hand)}] discard [{W3Kit.Nums(p.DiscardPile)}] out [{W3Kit.Nums(p.OutOfDuel)}] main {p.MainCount} side {p.SideCount}");

    private static Card InHand(CardSelection c, int id) => c.Hand.Single(x => x.Id == id);

    private static void Throw(CardSelection c, int id) => Assert.Equal(CardRequestResult.Done, c.Discard(InHand(c, id)));

    // ---- 1 and 3. PvE: Training Yard ----

    /// <summary>Cinder Adept (player, scripted) against Straw Husk, either a creature (the pack's slot) or a wizard.</summary>
    private static (List<DuelEvent> Events, DuelState State, ScriptedRandom Rng) TrainingYard(bool huskIsWizard, double[] rolls)
    {
        var enc = Pack.EncounterById("enc.training-yard");
        var players = new Dictionary<string, IDuelController>();
        // "Husk as a wizard" means the Husk draws and plays a hand. This golden's script is the GREEDY opponent's
        // exact choices, so drive the hand-wielding Husk with an explicit GreedyAiController (a player slot) — a
        // wizard AI slot now gets the DuelistAiController, which would play a different sequence.
        if (huskIsWizard)
        {
            var huskSlot = enc.TeamB[0];
            enc = enc with { TeamB = [huskSlot with { Controller = ControllerKind.Player, Wizard = false }] };
            players[huskSlot.CharacterId] = new GreedyAiController(Array.Empty<Spell>());
        }
        Combatant husk = null!;
        var adept = new W3Kit.Play(
            // Round 1: throw away Tally Reset, draw a treasure card (Flare Edge), and cast it on itself.
            (self, c) => { Throw(c, 13); c.DrawTreasure(out var t); return DuelAction.Cast(t!, self); },
            // Round 2: Cinder Strike.
            (_, c) => DuelAction.Cast(InHand(c, 6), husk),
            // Round 3: Scorch Lance.
            (_, c) => DuelAction.Cast(InHand(c, 10), husk));
        players[Adept] = adept;
        var (state, controllers) = EncounterBuilder.Build(Pack, enc, players);
        husk = state.TeamB[0];
        var events = new List<DuelEvent>();
        var rng = new ScriptedRandom(rolls);
        new DuelEngine(rng).Run(state, controllers, 20, enc.Format, 0, events.Add);
        return (events, state, rng);
    }

    // Opening hands, Adept first. Cinder Adept's deck, in order (13 cards):
    //  #1 #2 #3 Flint Flick, #4 #5 Triple Tinder, #6 #7 Cinder Strike, #8 #9 Smolder, #10 Scorch Lance, #11 Ember Plume,
    //  #12 Wildfire Sweep, #13 Tally Reset. Seven draws of Pick(i, n):
    //  13 left: i5 = #6.  12 left [1 2 3 4 5 7 8 ..]: i5 = #7.  11 left [1 2 3 4 5 8 9 10 11 12 13]: i0 = #1.
    //  10 left [2 3 4 5 8 9 10 ...]: i2 = #4.  9 left [2 3 5 8 9 10 11 12 13]: i5 = #10.
    //  8 left [2 3 5 8 9 11 12 13]: i7 = #13.  7 left [2 3 5 8 9 11 12]: i3 = #8.   Hand: 6 7 1 4 10 13 8.
    //  Left in the deck: 2 3 5 9 11 12.
    private static readonly double[] AdeptOpening = [Pick(5, 13), Pick(5, 12), Pick(0, 11), Pick(2, 10), Pick(5, 9), Pick(7, 8), Pick(3, 7)];

    // Straw Husk as a wizard (12 cards: #1-#3 Cutting Wind, #4 #5 Snare Gust, #6 #7 Sever Charm, #8 #9 Loosened Grip, #10 Thunderhead
    // Verdict, #11 Charged Front, #12 Tally Reset): seven rolls of 0.0 take the first card each time: 1 2 3 4 5 6 7.
    private static readonly double[] HuskOpening = [0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0];

    // Round 1. Adept: treasure draw from [#14 Triple Tinder, #15 Flare Edge, #16 Scorch Lance], Pick(1, 3) = #15; Flare Edge
    // accuracy 1.0, roll 0.5. Husk: Cutting Wind #1 (accuracy .7): roll 0.3 hits, range roll 0.5 = 245 + round(20) = 265.
    private static readonly double[] Round1 = [Pick(1, 3), 0.5, 0.3, 0.5];

    // Round 2. Refills: Adept (6 in hand) draws one of 2 3 5 9 11 12: Pick(5, 6) = #12 Wildfire Sweep; a wizard Husk draws one
    // of 8 9 10 11 12: Pick(3, 5) = #11 Charged Front. Cinder Strike (accuracy .75): 0.2 hits, range 0.5 = 295 + 30 = 325,
    // crit roll 0.9 (no crit). Husk's Cutting Wind #2: 0.3 hits, range 0.5 = 265.
    private static double[] Round2(bool huskIsWizard) =>
        [Pick(5, 6), .. huskIsWizard ? new[] { Pick(3, 5) } : [], 0.2, 0.5, 0.9, 0.3, 0.5];

    // Round 3. Refills: Adept draws one of 2 3 5 9 11: Pick(1, 5) = #3; a wizard Husk one of 8 9 10 12: Pick(3, 4) = #12.
    // Scorch Lance (accuracy .75): 0.2 hits, fixed 100 so no range roll, crit roll 0.9. The Husk dies on its burn tick: no cast.
    private static double[] Round3(bool huskIsWizard) =>
        [Pick(1, 5), .. huskIsWizard ? new[] { Pick(3, 4) } : [], 0.2, 0.9];

    private static double[] Rolls(bool huskIsWizard) =>
        [.. AdeptOpening, .. huskIsWizard ? HuskOpening : [], .. Round1, .. Round2(huskIsWizard), .. Round3(huskIsWizard)];

    // Husk health 600. R1: Flare Edge gives Adept a +35% fire charm. R2: Cinder Strike 325 x 1.35 = 438.75 -> 439, Husk 161.
    // Husk hits Adept for 265 twice: 600 - 265 - 265 = 70. R3: Scorch Lance 100 -> Husk 61 and a burn of 70 a turn. Adept's
    // cast resolves before the Husk's turn, whose first act is the burn tick: 61 - 70 = dead before the Husk can cast.
    // Pips: Adept 3 +1 +1 +1 = 6, minus 3 (Cinder Strike) minus 2 (Scorch Lance) = 1. Husk 2 +1 -2 +1 -2 +1 = 1.
    private static readonly string[] WizardEvents =
    [
        "start team 0: Cinder Adept, Straw Husk",
        "draw Cinder Adept: #6 Cinder Strike, #7 Cinder Strike, #1 Flint Flick, #4 Triple Tinder, #10 Scorch Lance, #13 Tally Reset, #8 Smolder",
        "draw Straw Husk: #1 Cutting Wind, #2 Cutting Wind, #3 Cutting Wind, #4 Snare Gust, #5 Snare Gust, #6 Sever Charm, #7 Sever Charm",
        "round 1",
        "pip Cinder Adept", "pip Straw Husk",
        "discard Cinder Adept: #13 Tally Reset",
        "treasure Cinder Adept: #15 Flare Edge*",
        "cast Cinder Adept #15 Flare Edge* Resolved: Cinder Adept -0 +0",
        "cast Straw Husk #1 Cutting Wind Resolved: Cinder Adept -265 +0",
        "round 2",
        "pip Cinder Adept", "pip Straw Husk",
        "draw Cinder Adept: #12 Wildfire Sweep",
        "draw Straw Husk: #11 Charged Front",
        "cast Cinder Adept #6 Cinder Strike Resolved: Straw Husk -439 +0",
        "cast Straw Husk #2 Cutting Wind Resolved: Cinder Adept -265 +0",
        "round 3",
        "pip Cinder Adept", "pip Straw Husk",
        "draw Cinder Adept: #3 Flint Flick",
        "draw Straw Husk: #12 Tally Reset",
        "cast Cinder Adept #10 Scorch Lance Resolved: Straw Husk -100 +0",
        "tick Straw Husk takes 70",
        "defeated Straw Husk",
        "over: Cinder Adept win after 3 rounds",
    ];

    [Fact]
    public void A_full_PvE_duel_where_both_sides_draw_ends_on_a_burn_tick_with_an_exact_script()
    {
        var rolls = Rolls(huskIsWizard: true);
        Assert.Equal(29, rolls.Length);
        var (events, state, rng) = TrainingYard(huskIsWizard: true, rolls);
        Assert.Equal(0, rng.Remaining);
        Assert.Equal(WizardEvents, events.Select(Show));

        // Adept: hand 7 1 4 8 12 3; threw #13 and cast #6 and #10; the used treasure card (#15) is out; 4 cards (2 5 9 11) and
        // 2 treasure cards (#14 #16) are left. Husk: hand 3 4 5 6 7 11 12 (it had planned Snare Gust #4 for a round 4 that
        // never came); it cast #1 and #2; 3 deck cards (8 9 10) and 3 treasure cards are left. Nothing is filtered in PvE.
        Assert.Equal("Cinder Adept: health 70, pips 1+0, hand [7 1 4 8 12 3] discard [13 6 10] out [15] main 4 side 2", State(state.TeamA[0]));
        Assert.Equal("Straw Husk: health 0, pips 1+0, hand [3 4 5 6 7 11 12] discard [1 2] out [] main 3 side 3", State(state.TeamB[0]));
    }

    [Fact]
    public void The_same_duel_with_an_ordinary_creature_uses_no_card_rolls_and_plays_the_same()
    {
        // The Husk as the pack has it: a creature. It has no hand, so it never draws: the 7 opening rolls and the 2 refill
        // rolls (round 2 and round 3) are not in the script. Everything else is the same roll for roll, so it must play out
        // the same way. If the creature drew cards the script would run out.
        var creatureRolls = Rolls(huskIsWizard: false);
        Assert.Equal(29 - 9, creatureRolls.Length);

        var (events, state, rng) = TrainingYard(huskIsWizard: false, creatureRolls);
        Assert.Equal(0, rng.Remaining);
        Assert.Null(state.TeamB[0].Cards);
        // Same events without the Husk's draws; a creature casts no card, so its casts show "-" where a card was.
        Assert.Equal(WizardEvents.Where(line => !line.StartsWith("draw Straw Husk"))
            .Select(line => System.Text.RegularExpressions.Regex.Replace(line, @"^(cast Straw Husk) #\d+ .+? (Resolved|Fizzled)", "$1 - $2")),
            events.Select(Show));
        Assert.Equal("Cinder Adept: health 70, pips 1+0, hand [7 1 4 8 12 3] discard [13 6 10] out [15] main 4 side 2", State(state.TeamA[0]));
        Assert.Equal("Straw Husk: health 0, pips 1+0, no cards", State(state.TeamB[0]));
    }

    // ---- 2. PvP: Fire Versus Ice ----

    private static (List<DuelEvent> Events, DuelState State, ScriptedRandom Rng) FireVsIce(
        ContentPack pack, double[] rolls, int? startingTeam, int maxRounds, IDuelController adept, IDuelController warden)
    {
        var enc = pack.EncounterById("enc.fire-vs-ice");
        var (state, controllers) = EncounterBuilder.Build(pack, enc,
            new Dictionary<string, IDuelController> { [Adept] = adept, [Warden] = warden });
        var events = new List<DuelEvent>();
        var rng = new ScriptedRandom(rolls);
        new DuelEngine(rng).Run(state, controllers, maxRounds, enc.Format, startingTeam, events.Add);
        return (events, state, rng);
    }

    [Fact]
    public void A_full_PvP_duel_with_treasure_draws_a_discard_a_fizzle_and_the_level_filter_ends_with_an_exact_script()
    {
        // E7 (U24): re-authored. The pack makes this encounter alternating PvP, where a card needs the wizard's level, and since U24
        // that level is the card's website lane (content/card-lanes.json). Cinder Adept (level 2) keeps only the cards whose lane is
        // 2 or lower: 3 Flint Flick (#1-3, lane 0) = 3 cards, so its whole main deck is its opening hand, in deck order, with no
        // roll. Left out (above level 2 or not in PvP): Triple Tinder x2 (#4 #5), Cinder Strike x2 (#6 #7, lane 10), Smolder x2
        // (#8 #9), Scorch Lance (#10, lane 5), Ember Plume (#11), Wildfire Sweep (#12), Tally Reset (#13), and from the side deck
        // Triple Tinder (#14) and Scorch Lance (#16): out [4 5 6 7 8 9 10 11 12 13 14 16], leaving the side deck [#15 Flare Edge].
        // Brine Warden (level 1) keeps Tidewall x3 (#1-3, lane 0), Restoring Veil x2 (#8 #9, lane 1) = 5 cards, no roll; its side
        // deck keeps Restoring Veil (#12) and Hailcloak (#13, lane 1) = [#12, #13]. Left out: Rimeball Lob x2 (#4 #5, lane 10),
        // Whiteout Squall x2 (#6 #7), Sapping Mist (#10, lane 15), Tally Reset (#11) and the side Sapping Mist (#14).
        // Starting side: the one roll, 0.2 < 0.5 = Team A (the Adept). The Warden, going second, gets an extra pip.
        // With no attack but Flint Flick the Adept cannot finish a 630 health Warden behind its wards, so the script ends on the
        // round limit (4 rounds): it still shows a discard, a treasure draw, a fizzle, a ward-met hit and a charm.
        Combatant adept = null!, warden = null!;
        var adeptHow = new W3Kit.Play(
            // Turn 1: throw away a Flint Flick (#3), draw a treasure card (the side deck is only [#15 Flare Edge]: no roll),
            // cast Flint Flick #1: roll 0.9 >= .75 fizzles. The pips stay and the card goes back to the main deck.
            (_, c) => { Throw(c, 3); c.DrawTreasure(out Card? _); return DuelAction.Cast(InHand(c, 1), warden); },
            (_, c) => DuelAction.Cast(InHand(c, 2), warden),     // Turn 2: Flint Flick #2
            (self, c) => DuelAction.Cast(InHand(c, 15), self),   // Turn 3: the treasure Flare Edge on itself
            (_, c) => DuelAction.Cast(InHand(c, 1), warden));    // Turn 4: Flint Flick #1 again
        var wardenHow = new W3Kit.Play(
            (self, c) => DuelAction.Cast(InHand(c, 8), self),    // Turn 1: Restoring Veil: 70% shields on fire and on storm
            (self, c) =>                                         // Turn 2: throw away a Tidewall, draw a treasure card, cast it
            {
                Throw(c, 1);
                c.DrawTreasure(out var t);                       // side [#12 Restoring Veil, #13 Hailcloak]: Pick(1, 2) = #13
                return DuelAction.Cast(t!, self);
            },
            (self, c) => DuelAction.Cast(InHand(c, 2), self),    // Turn 3: Tidewall (a 45% shield against every school)
            W3Kit.Pass);                                         // Turn 4: pass
        double[] rolls =
        [
            0.2,                                                 // starting side
            0.9,                                                 // Adept 1: Flint Flick fizzles
            0.5,                                                 // Warden 1: Restoring Veil (accuracy 1.0)
            0.3, 0.5, 0.9,                                       // Adept 2: Flint Flick hits, range 0.5 = 80 + 20 = 100, crit roll
            Pick(1, 2), 0.5,                                     // Warden 2: treasure draw = #13 Hailcloak, cast it
            0.5,                                                 // Adept 3: Flare Edge
            0.5,                                                 // Warden 3: Tidewall
            0.3, 0.5, 0.9,                                       // Adept 4: Flint Flick hits, 100, crit roll
        ];

        var enc = Pack.EncounterById("enc.fire-vs-ice");
        var (state, controllers) = EncounterBuilder.Build(Pack, enc, new Dictionary<string, IDuelController> { [Adept] = adeptHow, [Warden] = wardenHow });
        adept = state.TeamA[0];
        warden = state.TeamB[0];
        var events = new List<DuelEvent>();
        var rng = new ScriptedRandom(rolls);
        new DuelEngine(rng).Run(state, controllers, 4, enc.Format, null, events.Add);

        Assert.Equal(0, rng.Remaining);
        Assert.Equal(DuelFormat.PvPAlternating, enc.Format);
        // Damage: Flint Flick 100, but the Warden's fire ward meets it first: pierce 2% leaves a 68% shield, 100 x 0.32 = 32
        // (health 630 -> 598; the storm ward from the same card is not for fire). That ward is used up. Flare Edge: +35% on fire.
        // Flint Flick again: 100 x 1.35 = 135; the Warden's Tidewall (45% against every school, 43% after the 2% pierce) is the ward
        // left that matches, 135 x 0.57 = 76.95 -> 77 (598 -> 521); the Hailcloak guards ice only. Pips: Adept 3 +1 (round 1) = 4,
        // +1 after each of turns 1-4 = 8, minus 1 + 1 (the two landed Flint Flicks; the fizzle costs nothing) = 6. The Warden: 3 +1
        // (second side) +1 +1 +1 +1 = 8, minus 1 (Tidewall) = 7.
        Assert.Equal(new[]
        {
            "start team 0: Cinder Adept, Brine Warden",
            "pip Brine Warden",
            "draw Cinder Adept: #1 Flint Flick, #2 Flint Flick, #3 Flint Flick",
            "draw Brine Warden: #1 Tidewall, #2 Tidewall, #3 Tidewall, #8 Restoring Veil, #9 Restoring Veil",
            "round 1",
            "pip Cinder Adept", "pip Brine Warden",
            "discard Cinder Adept: #3 Flint Flick",
            "treasure Cinder Adept: #15 Flare Edge*",
            "cast Cinder Adept #1 Flint Flick Fizzled",
            "pip Cinder Adept",
            "draw Cinder Adept: #1 Flint Flick",
            "cast Brine Warden #8 Restoring Veil Resolved: Brine Warden -0 +0",
            "pip Brine Warden",
            "round 2",
            "cast Cinder Adept #2 Flint Flick Resolved: Brine Warden -32 +0",
            "pip Cinder Adept",
            "discard Brine Warden: #1 Tidewall",
            "treasure Brine Warden: #13 Hailcloak*",
            "cast Brine Warden #13 Hailcloak* Resolved: Brine Warden -0 +0",
            "pip Brine Warden",
            "round 3",
            "cast Cinder Adept #15 Flare Edge* Resolved: Cinder Adept -0 +0",
            "pip Cinder Adept",
            "cast Brine Warden #2 Tidewall Resolved: Brine Warden -0 +0",
            "pip Brine Warden",
            "round 4",
            "cast Cinder Adept #1 Flint Flick Resolved: Brine Warden -77 +0",
            "pip Cinder Adept",
            "pass Brine Warden ChoseTo",
            "over: no winner after 4 rounds",
        }, events.Select(Show));

        // Adept: nothing left in hand (it threw #3, cast #2 and #1 and the used treasure #15 is out; the fizzled #1 came back
        // and was drawn again), the side deck is empty. Warden: hand [3 9]; discards 8 (cast) 1 (thrown) 2 (cast); the Hailcloak
        // #13 is out beside the cards the level filter left out at the start; the Restoring Veil #12 is still in its side deck.
        Assert.Equal("Cinder Adept: health 600, pips 6+0, hand [] discard [3 2 1] out [4 5 6 7 8 9 10 11 12 13 14 16 15] main 0 side 0", State(adept));
        Assert.Equal("Brine Warden: health 521, pips 7+0, hand [3 9] discard [8 1 2] out [4 5 6 7 10 11 14 13] main 0 side 1", State(warden));
    }

    [Fact]
    public void With_both_characters_raised_in_level_the_PvP_filter_lets_more_cards_in_and_the_Adept_rolls_its_opening_hand()
    {
        // Adept level 110 (health 500 + 109 x 40 + 60 = 4920): everything except Smolder x2 and Wildfire Sweep (not in PvP) may be
        // used, so its main deck is 10 cards (#1-#7, #10, #11 and #13) and its side deck all 3. Warden level 40: Tidewall (needs
        // 40), Rimeball Lob and Tally Reset (20) are in, Whiteout Squall x2 (not in PvP) are out, so its main deck is 9 cards
        // (#1 #2 #3 #4 #5 #8 #9 #10 #11): MORE than a hand, so the Warden now rolls for its opening hand too (7 rolls).
        // Round 1 only. Adept turn 1: Triple Tinder #4 (2 pips, accuracy 1.0, roll 0.5) on the Warden, then its refill (6 in hand,
        // 3 left [10 11 13]: Pick(0, 3) = #10 Scorch Lance). The Warden passes.
        var pack = Pack with
        {
            Characters = Pack.Characters.Select(c => c.Id switch
            {
                Adept => c with { Build = c.Build with { Level = 110 } },
                Warden => c with { Build = c.Build with { Level = 40 } },
                _ => c,
            }).ToList(),
        };
        var (events, state, rng) = FireVsIce(pack,
            [.. Enumerable.Repeat(0.0, 7), .. Enumerable.Repeat(0.0, 7), 0.5, Pick(0, 3)], startingTeam: 0, maxRounds: 1,
            new CastOnFirstFoe(4), new W3Kit.Play(W3Kit.Pass));
        Assert.Equal(0, rng.Remaining);
        Assert.Equal(new[]
        {
            "start team 0: Cinder Adept, Brine Warden",
            "pip Brine Warden",
            // Seven draws of 0.0 take the first card of what is left each time: #1 #2 #3 #4 #5 #6 #7.
            "draw Cinder Adept: #1 Flint Flick, #2 Flint Flick, #3 Flint Flick, #4 Triple Tinder, #5 Triple Tinder, #6 Cinder Strike, #7 Cinder Strike",
            // The Warden's seven draws of 0.0 take the first card of what is left each time: #1 #2 #3 #4 #5 #8 #9.
            "draw Brine Warden: #1 Tidewall, #2 Tidewall, #3 Tidewall, #4 Rimeball Lob, #5 Rimeball Lob, #8 Restoring Veil, #9 Restoring Veil",
            "round 1",
            "pip Cinder Adept", "pip Brine Warden",
            "cast Cinder Adept #4 Triple Tinder Resolved: Brine Warden -0 +0",
            "pip Cinder Adept",
            "draw Cinder Adept: #10 Scorch Lance",
            "pass Brine Warden ChoseTo",
            "pip Brine Warden",
            "over: no winner after 1 rounds",
        }, events.Select(Show));
        // Adept pips: 3 +1 -2 +1 = 3; its main deck has 10 - 7 - 1 = 2 left (#11 #13). Warden: 3 +1 (second side) +1 +1 = 6; its main
        // deck has 9 - 7 = 2 left (#10 #11).
        Assert.Equal("Cinder Adept: health 4920, pips 3+0, hand [1 2 3 5 6 7 10] discard [4] out [8 9 12] main 2 side 3", State(state.TeamA[0]));
        Assert.Equal("Brine Warden: health 630, pips 6+0, hand [1 2 3 4 5 8 9] discard [] out [6 7] main 2 side 3", State(state.TeamB[0]));
    }

    /// <summary>Casts the card with this number on the first enemy, then passes.</summary>
    private sealed class CastOnFirstFoe(int cardId) : IDuelController
    {
        private bool _done;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => throw new InvalidOperationException("The engine calls the other one.");
        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
        {
            if (_done) return DuelAction.Pass;
            _done = true;
            return DuelAction.Cast(InHand(cards!, cardId), duel.TeamB[0]);
        }
    }
}
