using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The seven level 50 wizards of the cards50 spec, section 5 (docs/app2d-spec.md section 5): who they are, and that each
/// deck can be played in both formats. The PvP filter is measured by the real engine (a duel in which both sides pass:
/// the cards left out are then exactly the ones the engine removed), not worked out again here.
/// </summary>
public class Cards50DeckTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private sealed class PassController : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    // school, character id, deck id, level 50 health (docs/app2d-spec.md section 5)
    public static readonly TheoryData<string, string, string, int> Wizards = new()
    {
        { "fire", "char.barnaby-toastwick", "deck.wizard-fire", 1493 },
        { "ice", "char.philomena-mittenshaw", "deck.wizard-ice", 2019 },
        { "storm", "char.quentin-kettledrum", "deck.wizard-storm", 1200 },
        { "myth", "char.odalys-pennywhistle", "deck.wizard-myth", 1500 },
        { "life", "char.hortensia-buttercrumb", "deck.wizard-life", 1980 },
        { "death", "char.mortimer-sconeworth", "deck.wizard-death", 1774 },
        { "balance", "char.tobias-pennyweight", "deck.wizard-balance", 1853 },
    };

    /// <summary>The cards of every default deck, and its attacks. Since WizardsDuel-0.8.1.exe PvP at level 50 allows all of them.</summary>
    private const int DeckSize = 26;
    private static readonly Dictionary<string, int> Attacks = new()
    {
        ["fire"] = 18, ["ice"] = 18, ["storm"] = 19, ["myth"] = 16, ["life"] = 15, ["death"] = 17, ["balance"] = 16,
    };

    private static IReadOnlyList<Spell> Expand(IReadOnlyList<DeckCard> cards) =>
        cards.SelectMany(c => Enumerable.Repeat(Pack.Spell(c.SpellId), c.Copies)).ToList();

    private static bool IsAttack(Spell s) =>
        (s.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies) && s.Effects.Any(e => e is DamageEffect { Max: > 0 } or DotEffect);

    private static bool Has<T>(Spell s) where T : SpellEffect => s.Effects.Any(e => e is T);

    /// <summary>Runs one round with both sides passing so the engine's own filter runs; returns the wizard's piles.</summary>
    private static CardPiles FilteredPiles(string characterId, DuelFormat format, string? extra = null)
    {
        var build = Pack.CharacterById(characterId).Build;
        var deck = build.Deck!;
        if (extra is not null) deck = deck with { Cards = deck.Cards.Append(new DeckCard(extra, 1)).ToArray() };
        var a = build.Build(new CardPiles(Expand(deck.Cards), Expand(deck.SideCards), build.Level));
        var b = build.Build(new CardPiles(Expand(deck.Cards), Expand(deck.SideCards), build.Level));
        var pass = new PassController();
        new DuelEngine(new SeededRandom(7)).Run(new DuelState(new[] { a }, new[] { b }),
            new Dictionary<Combatant, IDuelController> { [a] = pass, [b] = pass }, maxRounds: 1, format: format, startingTeam: 0);
        return a.Cards!;
    }

    [Fact]
    public void The_pack_ships_exactly_these_seven_wizards_after_the_five_older_characters()
    {
        Assert.Equal(12, Pack.Characters.Count(c => !c.Id.StartsWith("boss.", StringComparison.Ordinal) && !c.Id.StartsWith("rogue.", StringComparison.Ordinal)));   // the bosses of 0.8.3 and the 17 enemies of the first floor (C6) come after them
        Assert.All(Pack.Characters.Skip(12), c => Assert.True(c.Id.StartsWith("boss.", StringComparison.Ordinal) || c.Id.StartsWith("rogue.", StringComparison.Ordinal), c.Id));
        Assert.Equal(new[] { "char.barnaby-toastwick", "char.philomena-mittenshaw", "char.quentin-kettledrum", "char.odalys-pennywhistle",
                             "char.hortensia-buttercrumb", "char.mortimer-sconeworth", "char.tobias-pennyweight" },
                     Pack.Characters.Skip(5).Take(7).Select(c => c.Id));
        Assert.Equal(new[] { "Barnaby Toastwick", "Philomena Mittenshaw", "Quentin Kettledrum", "Odalys Pennywhistle", "Hortensia Buttercrumb",
                             "Mortimer Sconeworth", "Tobias Pennyweight" },
                     Pack.Characters.Skip(5).Take(7).Select(c => c.Build.Name));
    }

    [Theory]
    [MemberData(nameof(Wizards))]
    public void A_wizard_is_level_50_with_the_spec_health_40_percent_power_pips_no_gear_and_no_other_stats(string school, string charId, string deckId, int health)
    {
        var b = Pack.CharacterById(charId).Build;
        Assert.Equal(school, b.SchoolId);
        Assert.Equal(50, b.Level);
        Assert.Equal(deckId, b.Deck!.Id);
        Assert.Empty(b.Gear);
        var c = b.Build();   // the built combatant: base + level + gear (none), clamped
        Assert.Equal(health, c.MaxHealth);
        Assert.Equal(0.40, c.PowerPipChance, 9);
        Assert.Equal(0, c.Pips.Count);
        Assert.Equal(0.0, c.CritChance);
        Assert.Equal(0.0, c.BlockChance);
        Assert.Equal(0.0, c.Pierce);
        Assert.Equal(0.0, c.AccuracyBonus);
        Assert.All(new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" }, k => Assert.Equal(0.0, c.ResistFor(k)));
    }

    [Theory]
    [MemberData(nameof(Wizards))]
    public void A_deck_obeys_the_limits_and_has_a_blade_trap_shield_finisher_one_reshuffle_and_two_early_attacks(string school, string charId, string deckId, int _)
    {
        var deck = Pack.DeckById(deckId);
        Assert.Equal(school, deck.School);
        Assert.Equal((60, 4, 25), (deck.MaxCards, deck.MaxCopies, deck.MaxTreasure));
        var main = Expand(deck.Cards);
        Assert.Equal(DeckSize, main.Count);
        Assert.Equal(5, Expand(deck.SideCards).Count);
        Assert.All(deck.Cards.GroupBy(c => c.SpellId), g => Assert.InRange(g.Sum(c => c.Copies), 1, 4));

        Assert.Single(main, s => s.IsReshuffle);
        // Its own blade, trap and shield (the school's own, not a Balance one) in the main deck.
        Assert.Contains(main, s => s.SchoolId == school && Has<BladeEffect>(s));
        Assert.Contains(main, s => s.SchoolId == school && Has<TrapEffect>(s));
        Assert.Contains(main, s => s.SchoolId == school && Has<ShieldEffect>(s));
        // At least two attacks that cost 3 pips or less (castable by round 3) and an attack of 5 to 7 pips.
        Assert.True(main.Count(s => IsAttack(s) && s.PipCost <= 3) >= 2);
        Assert.Contains(main, s => IsAttack(s) && s.PipCost is >= 5 and <= 7);
        // Mostly its own school: at most the Reshuffle comes from elsewhere (Balance's own deck is all Balance).
        Assert.Equal(school == "balance" ? DeckSize : DeckSize - 1, main.Count(s => s.SchoolId == school));
        Assert.Equal(school, Pack.CharacterById(charId).Build.Deck!.School);
        // The treasure cards are cards of its own school too, and none of them is a Reshuffle.
        Assert.All(Expand(deck.SideCards), s => { Assert.Equal(school, s.SchoolId); Assert.False(s.IsReshuffle); });
    }

    [Theory]
    [MemberData(nameof(Wizards))]
    public void The_engines_own_filter_at_level_50_takes_nothing_out_in_either_format(string school, string charId, string deckId, int _)
    {
        var all = Expand(Pack.DeckById(deckId).Cards);
        foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating })
        {
            var piles = FilteredPiles(charId, format);
            // Nothing was cast, so every ordinary card out of the duel was taken out by the filter.
            Assert.Empty(piles.OutOfDuel);
            Assert.Equal(DeckSize, piles.MainCount + piles.Hand.Count(c => !c.IsTreasure));
        }
        Assert.Equal(Attacks[school], all.Count(IsAttack));
    }

    [Theory]
    [MemberData(nameof(Wizards))]
    public void The_cards_are_basic_ones_no_version_no_fusion_no_minion_and_no_shadow_or_school_pips(string school, string charId, string deckId, int _)
    {
        Assert.Equal(deckId, Pack.CharacterById(charId).Build.Deck!.Id);
        var deck = Pack.DeckById(deckId);
        Assert.All(Expand(deck.Cards).Concat(Expand(deck.SideCards)), s =>
        {
            Assert.True(s.AllowedInPvP && s.AllowedInPvE && (s.PvPLevel ?? 0) <= 50, s.Id);
            Assert.True(s.Version is null && s.Fusion is null && !s.Summons.Any() && s.ShadowPips == 0 && s.SchoolPips.Count == 0, s.Id);
            Assert.Contains(s.SchoolId, new[] { school, "balance" });
        });
        // Own attacks for every price from 1 to 6 pips, so there is always something to cast.
        var costs = Expand(deck.Cards).Where(IsAttack).Select(s => s.PipCost).ToHashSet();
        Assert.All(Enumerable.Range(1, 6).Where(p => school != "balance" || p != 5), p => Assert.Contains(p, costs));
    }

    [Theory]
    [MemberData(nameof(Wizards))]
    public void In_PvP_at_level_50_the_deck_keeps_its_blade_trap_shield_finisher_reshuffle_and_two_early_attacks(string school, string charId, string deckId, int _)
    {
        // The cards that stay are the ones the engine did not take out: rebuild them from the filter's result.
        var deck = Pack.DeckById(deckId);
        var piles = FilteredPiles(charId, DuelFormat.PvPAlternating);
        var kept = Expand(deck.Cards).ToList();
        foreach (var gone in piles.OutOfDuel.Where(c => !c.IsTreasure)) kept.RemoveAt(kept.FindIndex(s => s.Id == gone.Spell.Id));
        Assert.Equal(piles.MainCount + piles.Hand.Count(c => !c.IsTreasure), kept.Count);
        Assert.Contains(kept, s => s.SchoolId == school && Has<BladeEffect>(s));
        Assert.Contains(kept, s => s.SchoolId == school && Has<TrapEffect>(s));
        Assert.Contains(kept, s => s.SchoolId == school && Has<ShieldEffect>(s));
        Assert.Contains(kept, s => s.IsReshuffle);
        Assert.Contains(kept, s => IsAttack(s) && s.PipCost is >= 5 and <= 7);
        Assert.True(kept.Count(s => IsAttack(s) && s.PipCost <= 3) >= 2);
    }

    [Fact]
    public void Control_a_pvp_filter_that_removes_cards_is_really_measured_and_a_pve_one_removes_nothing()
    {
        // Fire with a Wildfire Sweep (not in PvP): the PvP run must lose exactly it, the PvE run nothing.
        var pvp = FilteredPiles("char.barnaby-toastwick", DuelFormat.PvPAlternating, "fire.wildfire-sweep");
        Assert.Equal(new[] { "fire.wildfire-sweep" }, pvp.OutOfDuel.Where(c => !c.IsTreasure).Select(c => c.Spell.Id));
        Assert.Empty(FilteredPiles("char.barnaby-toastwick", DuelFormat.PvE, "fire.wildfire-sweep").OutOfDuel);
    }

    [Theory]
    [InlineData(DuelFormat.PvE)]
    [InlineData(DuelFormat.PvPAlternating)]
    public void Every_wizard_deck_plays_every_other_to_an_end_with_every_card_accounted_for_seeded(DuelFormat format)
    {
        var ids = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" };
        int seed = 1000;
        foreach (var x in ids)
            foreach (var y in ids)
            {
                var cx = Pack.Characters.Single(c => c.Id.StartsWith("char.") && c.Build.SchoolId == x && c.Build.Level == 50);
                var cy = Pack.Characters.Single(c => c.Id.StartsWith("char.") && c.Build.SchoolId == y && c.Build.Level == 50);
                var a = Pack.CharacterById(cx.Id).Build; var b = Pack.CharacterById(cy.Id).Build;
                var pa = new CardPiles(Expand(a.Deck!.Cards), Expand(a.Deck.SideCards), 50);
                var pb = new CardPiles(Expand(b.Deck!.Cards), Expand(b.Deck.SideCards), 50);
                var ca = a.Build(pa); var cb = b.Build(pb);
                var ctl = new Dictionary<Combatant, IDuelController>
                {
                    [ca] = new GreedyAiController(a.Deck.Cards.Select(c => Pack.Spell(c.SpellId)).ToList()),
                    [cb] = new GreedyAiController(b.Deck.Cards.Select(c => Pack.Spell(c.SpellId)).ToList()),
                };
                var outcome = new DuelEngine(new SeededRandom(seed++)).Run(new DuelState(new[] { ca }, new[] { cb }), ctl, maxRounds: 100, format: format);
                Assert.InRange(outcome.Rounds, 1, 100);
                foreach (var p in new[] { pa, pb })
                    Assert.Equal(DeckSize + 5, p.MainCount + p.SideCount + p.Hand.Count + p.DiscardPile.Count + p.OutOfDuel.Count);
            }
    }

    [Fact]
    public void The_wizards_duel_encounter_is_pvp_one_against_one_with_a_computer_wizard_and_builds_and_runs()
    {
        var enc = Pack.EncounterById("enc.wizards-duel");
        Assert.Equal(DuelFormat.PvPAlternating, enc.Format);
        Assert.Equal(new[] { new EncounterSlot("char.barnaby-toastwick", ControllerKind.Player) }, enc.TeamA);
        Assert.Equal(new[] { new EncounterSlot("char.philomena-mittenshaw", ControllerKind.Ai) { Wizard = true } }, enc.TeamB);
        var (state, ctl) = EncounterBuilder.Build(Pack, enc, new Dictionary<string, IDuelController> { ["char.barnaby-toastwick"] = new GreedyAiController(Pack.Spells) });
        Assert.NotNull(state.TeamA[0].Cards);
        Assert.NotNull(state.TeamB[0].Cards);
        var outcome = new DuelEngine(new SeededRandom(3)).Run(state, ctl, format: enc.Format);
        Assert.InRange(outcome.Rounds, 1, 100);
    }
}
