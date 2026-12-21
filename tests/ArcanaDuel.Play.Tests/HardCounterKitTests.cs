using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [P2-counters STEP 1] <see cref="HardCounterKit"/> (the deck transform) and its wiring into <see cref="DuelSetup"/>. Hand-worked, deterministic:
/// the EXACT cards swapped out and in for kit 2/4/6 on each of the seven ready-made school decks are pinned below (a change to the pool or the kit
/// rule is meant to fail these), plus determinism, a co-op start proof, and the Easy/Medium regression guard.
/// </summary>
public sealed class HardCounterKitTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private const DuelFormat Fmt = DuelFormat.PvPAlternating;
    private const int Lvl = 50;

    private sealed class Passer : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private static Deck Ready(string school) => Pack.DeckById("deck.wizard-" + school);

    private static Dictionary<string, int> Counts(Deck d) =>
        d.Cards.GroupBy(c => c.SpellId).ToDictionary(g => g.Key, g => g.Sum(c => c.Copies));

    /// <summary>The swap between two decks as sorted "id xN" lists (out, in), the same shape the pins below use.</summary>
    private static (string Out, string In) Swap(Deck before, Deck after)
    {
        var b = Counts(before); var a = Counts(after);
        var outs = new List<string>(); var ins = new List<string>();
        foreach (var id in b.Keys.Union(a.Keys).OrderBy(x => x, StringComparer.Ordinal))
        {
            int delta = a.GetValueOrDefault(id) - b.GetValueOrDefault(id);
            if (delta < 0) outs.Add($"{id} x{-delta}");
            else if (delta > 0) ins.Add($"{id} x{delta}");
        }
        return (string.Join(", ", outs), string.Join(", ", ins));
    }

    // ---- (a) exact swaps per school and kit size, with legality and an unchanged main-card count ----

    [Theory]
    // fire
    [InlineData("fire", 2, "fire.kindled-snare x1, fire.triple-tinder x1", "fire.damp-matches x1, fire.frosty-mirror x1")]
    [InlineData("fire", 4, "fire.flare-edge x1, fire.kindled-snare x2, fire.triple-tinder x1", "fire.bucket-of-water x1, fire.damp-matches x1, fire.frosty-mirror x1, fire.kebab-skewer x1")]
    [InlineData("fire", 6, "fire.flare-edge x2, fire.hearthguard x1, fire.kindled-snare x2, fire.triple-tinder x1", "fire.bucket-of-water x1, fire.damp-matches x1, fire.frosty-mirror x1, fire.kebab-skewer x1, fire.warm-handed-thief x1, storm.loosened-grip x1")]
    // ice
    [InlineData("ice", 2, "ice.hoarfrost-snare x1, ice.tidewall x1", "ice.sapping-mist x1, ice.toasty-mirror x1")]
    [InlineData("ice", 4, "ice.hoarfrost-snare x2, ice.rime-edge x1, ice.tidewall x1", "ice.hair-dryer x1, ice.popsicle-skewer x1, ice.sapping-mist x1, ice.toasty-mirror x1")]
    [InlineData("ice", 6, "ice.hailcloak x1, ice.hoarfrost-snare x2, ice.rime-edge x2, ice.tidewall x1", "ice.borrowed-coat x1, ice.hair-dryer x1, ice.popsicle-skewer x1, ice.sapping-mist x1, ice.toasty-mirror x1, storm.loosened-grip x1")]
    // storm
    [InlineData("storm", 2, "storm.snare-gust x2", "storm.flat-battery x1, storm.tall-tale-mirror x1")]
    [InlineData("storm", 4, "storm.arc-edge x2, storm.snare-gust x2", "storm.flat-battery x1, storm.rubber-boots x1, storm.tall-tale-mirror x1, storm.umbrella-skewer x1")]
    [InlineData("storm", 6, "balance.tally-reset x1, storm.arc-edge x2, storm.bolt-buckler x1, storm.snare-gust x2", "storm.flat-battery x1, storm.jump-start.b x1, storm.loosened-grip x1, storm.rubber-boots x1, storm.tall-tale-mirror x1, storm.umbrella-skewer x1")]
    // myth
    [InlineData("myth", 2, "myth.hollow-snare x2", "myth.cloudy-mirror x1, myth.spoiled-ending x1")]
    [InlineData("myth", 4, "myth.hollow-snare x2, myth.mosaic-edge x2", "myth.cloudy-mirror x1, myth.plot-hole x1, myth.spoiled-ending x1, myth.story-skewer x1")]
    [InlineData("myth", 6, "balance.tally-reset x1, myth.hollow-snare x2, myth.mosaic-edge x2, myth.stonewrap x1", "myth.cannonball-yeti.c x1, myth.cloudy-mirror x1, myth.plot-hole x1, myth.spoiled-ending x1, myth.story-skewer x1, myth.ward-breach x1")]
    // life
    [InlineData("life", 2, "life.bramble-snare x1, life.morning-dew x1", "life.wilted-salad x1, life.wilting-mirror x1")]
    [InlineData("life", 4, "life.bramble-snare x2, life.morning-dew x1, life.thorn-edge x1", "life.garden-skewer x1, life.tangled-garden-hose x1, life.wilted-salad x1, life.wilting-mirror x1")]
    [InlineData("life", 6, "life.bramble-snare x2, life.morning-dew x1, life.thorn-edge x2, life.thornwall x1", "balance.coin-behind-your-ear x1, life.garden-skewer x1, life.tangled-garden-hose x1, life.wilted-salad x1, life.wilting-mirror x1, storm.loosened-grip x1")]
    // death
    [InlineData("death", 2, "death.mortal-snare x2", "death.blooming-mirror x1, death.dull-scythe x1")]
    [InlineData("death", 4, "death.grave-edge x1, death.mortal-snare x2, death.shroud-veil x1", "death.blooming-mirror x1, death.crypt-skewer x1, death.dull-scythe x1, death.garlic-bread x1")]
    [InlineData("death", 6, "balance.tally-reset x1, death.grave-edge x2, death.mortal-snare x2, death.shroud-veil x1", "death.blooming-mirror x1, death.crypt-skewer x1, death.dull-scythe x1, death.garlic-bread x1, death.sinking-ferry.c x1, storm.loosened-grip x1")]
    // balance
    [InlineData("balance", 2, "balance.even-edge x1, balance.triad-snare x1", "balance.muted-resolve x1, life.wilting-mirror x1")]
    [InlineData("balance", 4, "balance.even-edge x2, balance.triad-snare x1, balance.triad-ward x1", "balance.banana-peel x1, balance.muted-resolve x1, death.crypt-skewer x1, life.wilting-mirror x1")]
    [InlineData("balance", 6, "balance.audit-mark x1, balance.even-edge x2, balance.tally-reset x1, balance.triad-snare x1, balance.triad-ward x1", "balance.banana-peel x1, balance.coin-behind-your-ear x1, balance.muted-resolve x1, death.crypt-skewer x1, life.wilting-mirror x1, storm.loosened-grip x1")]
    public void Kit_swaps_the_pinned_weakest_cards_for_the_pinned_counters(string school, int kit, string expectOut, string expectIn)
    {
        var baseDeck = Ready(school);
        var res = HardCounterKit.Apply(Pack, baseDeck, school, Fmt, Lvl, kit);

        var (outs, ins) = Swap(baseDeck, res);
        Assert.Equal(expectOut, outs);
        Assert.Equal(expectIn, ins);

        // The counter count equals the kit size (none of these decks hit the removal clamp), and the main-card count is unchanged.
        Assert.Equal(kit, ins.Split(", ").Sum(x => int.Parse(x[(x.LastIndexOf('x') + 1)..])));
        Assert.Equal(DeckRules.Count(baseDeck, false), DeckRules.Count(res, false));
        Assert.True(DeckRules.IsFine(Pack, res), "result must be a legal deck");
        Assert.True(DeckRules.CanBePlayed(Pack, res, Fmt, Lvl), "result must stay playable");
    }

    // ---- (b) determinism ----

    [Fact]
    public void Apply_is_a_pure_function_of_its_inputs()
    {
        foreach (var school in DuelSetup.Schools)
            foreach (var kit in new[] { 2, 4, 6 })
            {
                var a = HardCounterKit.Apply(Pack, Ready(school), school, Fmt, Lvl, kit);
                var b = HardCounterKit.Apply(Pack, Ready(school), school, Fmt, Lvl, kit);
                Assert.Equal(Counts(a), Counts(b));
            }
    }

    private static DuelPlan HardPlan(int seed) => new(DuelFormat.PvE, seed,
        new[] { new SeatPlan("ice", "Me") },
        new[] { new SeatPlan("fire", Difficulty: Difficulty.Hard) { Deck = Ready("fire") } });

    [Fact]
    public void A_Hard_computer_enemy_gets_NO_deck_change_by_default_and_builds_deterministically()
    {
        // [P2-bigdeck] SHIPPED wiring is OFF (DuelSetup.ShippedCounterKitSize = 0): no measured kit (swap / additive k=2/4/6 / additive weakness-only)
        // beat Medium against player-likes, so a Hard computer seat gets NO deck change. (Hard's counter-USE lives in Core's HardAiController, not the deck.)
        var a = DuelSetup.Build(Pack, HardPlan(7), new Seat(0, 0), _ => new Passer());
        var b = DuelSetup.Build(Pack, HardPlan(7), new Seat(0, 0), _ => new Passer());
        var da = a.State.TeamB[0].Deck!; var db = b.State.TeamB[0].Deck!;
        Assert.Equal(Counts(da), Counts(db));                                                   // deterministic build
        // No kit injected: the built Hard deck is exactly the un-kitted FillUp of the ready deck (same as an Easy/Medium seat), and holds no injected counter.
        Assert.Equal(Counts(DeckRules.FillUp(Pack, Ready("fire"), DuelFormat.PvE, Lvl)), Counts(da));
        Assert.False(da.Allows("fire.damp-matches"));
    }

    // ---- (c) co-op start proof: a Hard enemy in a real co-op fight builds and runs without throwing ----

    [Fact]
    public void A_coop_fight_with_a_Hard_enemy_side_builds_and_runs()
    {
        const int seed = 30;
        var party = new[] { "fire", "ice" }.Select((s, k) => new CoopPlayer(Runs.New(seed, s, 2, Pack), $"p{k}")).ToArray();
        var node = new MapNode(3, 3, 1, EventKind.Duel, 30, Array.Empty<int>());
        var basePlan = RunCoop.CoopDuel(party, node, Pack).Plan;
        // Make every enemy seat Hard so the kit is exercised; a 2-seat enemy side is what we assert starts.
        var plan = basePlan with { SideB = basePlan.SideB.Select(s => s with { Difficulty = Difficulty.Hard }).ToList() };
        Assert.True(plan.SideB.Count >= 2, "need a 2-seat enemy side for the start proof");

        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new Passer());
        Assert.Equal(plan.SideB.Count, built.State.TeamB.Count);
        // Every plain (non-character) Hard enemy's built deck is legal and playable.
        foreach (var b in built.State.TeamB.Where(c => c.Deck is not null))
            Assert.True(DeckRules.CanBePlayed(Pack, b.Deck!, plan.Format, Lvl));

        var engine = new DuelEngine(new SeededRandom(plan.Seed));
        var outcome = engine.Run(built.State, built.Controllers, 6, plan.Format, built.StartingTeam, _ => { });
        Assert.NotNull(outcome);   // it ran the round cap without throwing
    }

    // ---- (e) ADDITIVE mode (P2-bigdeck): counters ADDED on top, nothing removed, deck grows by k ----

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void Additive_adds_exactly_k_counters_on_top_and_removes_nothing(int k)
    {
        foreach (var school in DuelSetup.Schools)
        {
            var baseDeck = Ready(school);
            var add = HardCounterKit.Apply(Pack, baseDeck, school, Fmt, Lvl, k, additive: true);
            var b = Counts(baseDeck); var a = Counts(add);

            // No original card copy is removed: every original (id, copies) is still present at >= its original count.
            foreach (var (id, copies) in b)
                Assert.True(a.GetValueOrDefault(id) >= copies, $"{school}: {id} lost copies (had {copies}, now {a.GetValueOrDefault(id)})");

            // Exactly k counters added on top (these seven ready decks hit no copy limit at k<=6), and the main-card count grows by exactly k.
            int added = a.Keys.Union(b.Keys).Sum(id => Math.Max(0, a.GetValueOrDefault(id) - b.GetValueOrDefault(id)));
            Assert.Equal(k, added);
            Assert.Equal(DeckRules.Count(baseDeck, false) + k, DeckRules.Count(add, false));

            // Every added copy is a counter card (the kit's own counter notion, reused via the harness's mirror of HardCounterKit.Matches).
            foreach (var id in a.Keys.Where(id => a[id] > b.GetValueOrDefault(id)))
                Assert.True(Roguelike.PlayerLikeYardstickTests.IsCounterCard(Pack.AnySpell(id) ?? Pack.Spell(id)), $"{school}: added {id} must be a counter card");

            // CONTROL: swap mode on the SAME inputs does NOT raise the main-card count (byte-identical count to today).
            var swap = HardCounterKit.Apply(Pack, baseDeck, school, Fmt, Lvl, k);
            Assert.Equal(DeckRules.Count(baseDeck, false), DeckRules.Count(swap, false));
        }
    }

    [Fact]
    public void Additive_apply_is_a_pure_function_of_its_inputs()
    {
        foreach (var school in DuelSetup.Schools)
            foreach (var kit in new[] { 2, 4, 6 })
            {
                var a = HardCounterKit.Apply(Pack, Ready(school), school, Fmt, Lvl, kit, additive: true);
                var b = HardCounterKit.Apply(Pack, Ready(school), school, Fmt, Lvl, kit, additive: true);
                Assert.Equal(Counts(a), Counts(b));
            }
    }

    // ---- (f) co-op start proof for ADDITIVE: a grown enemy deck builds via DuelSetup and runs the round cap ----

    [Fact]
    public void A_coop_fight_with_an_ADDITIVE_kitted_enemy_side_builds_and_runs()
    {
        const int seed = 30;
        var party = new[] { "fire", "ice" }.Select((s, k) => new CoopPlayer(Runs.New(seed, s, 2, Pack), $"p{k}")).ToArray();
        var node = new MapNode(3, 3, 1, EventKind.Duel, 30, Array.Empty<int>());
        var basePlan = RunCoop.CoopDuel(party, node, Roguelike.Fx.NoEnemyContent).Plan;   // plain-wizard seats (every floor has its enemies since 0.8.4.4)

        // PURE additive: keep every enemy seat MEDIUM (never Hard) so DuelSetup's production SWAP kit never fires and the grown deck is handed straight to
        // MakeWizard. Difficulty does not affect school resolution or seat order, so the two plans are seat-for-seat comparable on the same seed.
        SeatPlan Med(SeatPlan s) => s with { Difficulty = Difficulty.Medium };
        var basePlanMed = basePlan with { SideB = basePlan.SideB.Select(Med).ToList() };
        var addPlan = basePlan with
        {
            SideB = basePlan.SideB.Select(s => s.Deck is not null && s.School is { } sc
                ? Med(s) with { Deck = HardCounterKit.Apply(Pack, s.Deck, sc, basePlan.Format, s.Level ?? basePlan.Level, 4, additive: true) }
                : Med(s)).ToList(),
        };
        Assert.True(addPlan.SideB.Count >= 2, "need a 2-seat enemy side for the start proof");
        Assert.Contains(addPlan.SideB, s => s.Deck is not null);   // at least one plain-wizard seat is additive-kitted, so additive really fires

        var baseBuilt = DuelSetup.Build(Pack, basePlanMed, new Seat(0, 0), _ => new Passer());
        var built = DuelSetup.Build(Pack, addPlan, new Seat(0, 0), _ => new Passer());
        Assert.Equal(addPlan.SideB.Count, built.State.TeamB.Count);

        // Each built plain-wizard enemy deck is playable (the online start path uses CanBePlayed, not IsFine), AND its main-card count GREW through the real
        // build path vs the un-kitted build — proof the additive deck survives MakeWizard->FillUp at this node level with no swap re-firing.
        int grew = 0;
        for (int i = 0; i < built.State.TeamB.Count; i++)
        {
            var deck = built.State.TeamB[i].Deck;
            if (deck is null) continue;
            Assert.True(DeckRules.CanBePlayed(Pack, deck, addPlan.Format, Lvl));
            if (addPlan.SideB[i].Deck is not null)
            {
                int baseCount = DeckRules.Count(baseBuilt.State.TeamB[i].Deck!, false);
                int builtCount = DeckRules.Count(deck, false);
                Assert.True(builtCount > baseCount, $"seat {i}: additive deck did not grow through build (un-kitted {baseCount}, built {builtCount})");
                grew++;
            }
        }
        Assert.True(grew > 0, "at least one enemy seat grew via the additive kit through the real build path");

        var engine = new DuelEngine(new SeededRandom(addPlan.Seed));
        var outcome = engine.Run(built.State, built.Controllers, 6, addPlan.Format, built.StartingTeam, _ => { });
        Assert.NotNull(outcome);   // it ran the round cap without throwing
    }

    // ---- (d) regression guard: Easy and Medium seats are untouched by the wiring ----

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Medium)]
    public void Easy_and_Medium_enemy_decks_are_not_kitted(Difficulty difficulty)
    {
        var plan = new DuelPlan(DuelFormat.PvE, 7,
            new[] { new SeatPlan("ice", "Me") },
            new[] { new SeatPlan("fire", Difficulty: difficulty) { Deck = Ready("fire") } });
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new Passer());
        // No kit: the built deck is exactly FillUp of the ready deck (the path a non-Hard seat always took), and holds no injected 0-pip weakness.
        var expected = DeckRules.FillUp(Pack, Ready("fire"), DuelFormat.PvE, Lvl);
        Assert.Equal(Counts(expected), Counts(built.State.TeamB[0].Deck!));
        Assert.False(built.State.TeamB[0].Deck!.Allows("fire.damp-matches"));
    }
}
