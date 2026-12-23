using System.Text;
using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>0.8.4.4, task 4.4: what a run that starts on floor 2 to 5 wears: for each slot one common piece of the universal row of the floor's start level. The ids below were read
/// by hand from the pool file, not made by the code that is tested.</summary>
public sealed class StartSetTests : IDisposable
{
    private static readonly byte[] Bytes = SampleContent.DefaultRoguePoolBytes;
    private static readonly ContentPack Real = RunPools.FromBytes(Bytes)!.Value.RunPack;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-startset-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private static string[] Ids(params string[] short_) => short_.Select(s => "custom.gear.universal-" + s).ToArray();

    /// <summary>The default pool file changed as <paramref name="change"/> says, read as the game reads a pushed one.</summary>
    private static ContentPack With(Action<JsonObject> change)
    {
        var root = JsonNode.Parse(Bytes)!.AsObject();
        change(root["gear"]!.AsObject());
        return RunPools.FromBytes(Encoding.UTF8.GetBytes(root.ToJsonString()))!.Value.RunPack;
    }

    private static JsonObject Universal(JsonObject gear) => gear["pools"]!["universal"]!.AsObject();

    /// <summary>A file pushed before this update: nothing above level 50.</summary>
    private static ContentPack UpTo50() => With(gear =>
    {
        foreach (var school in gear["pools"]!.AsObject())
            foreach (string row in school.Value!.AsObject().Select(r => r.Key).Where(r => int.Parse(r) > 50).ToArray()) school.Value!.AsObject().Remove(row);
        var custom = gear["custom"]!.AsArray();
        for (int i = custom.Count - 1; i >= 0; i--) if (custom[i]!["level"]!.GetValue<int>() > 50) custom.RemoveAt(i);
    });

    [Theory]
    [InlineData(2, 50, new[] { "hat-d-l50", "robe-d-l50", "boots-d-l50", "wand-d-l50", "athame-d-l40", "amulet-r-l50", "ring-d-l50", "deck-d-l50" })]     // N-q51: the new plain deck
    [InlineData(3, 100, new[] { "hat-d-l100", "robe-d-l100", "boots-d-l100", "wand-d-l100", "athame-d-l100", "amulet-d-l100", "ring-d-l100", "deck-d-l95" })]
    [InlineData(4, 130, new[] { "hat-d-l130", "robe-d-l130", "boots-d-l130", "wand-d-l130", "athame-d-l130", "amulet-d-l130", "ring-d-l130", "deck-d-l130" })]
    [InlineData(5, 170, new[] { "hat-d-l170", "robe-d-l170", "boots-d-l170", "wand-d-l165", "athame-d-l165", "amulet-d-l165", "ring-d-l165", "deck-d-l165" })]
    public void A_start_wears_one_common_piece_for_each_slot_of_the_row_of_its_level(int floor, int level, string[] expected)
    {
        foreach (string school in DuelSetup.Schools)
        {
            var run = Runs.New(5, school, floor, Real);
            Assert.Equal(Ids(expected), run.GearWorn);                    // the same for every school, in the order of the slots
            Assert.Empty(run.GearBag);
            Assert.Equal(level, run.Level);
            Assert.All(RunGear.Worn(run, Real), g => Assert.True(g.Tier == GearTier.Common && !g.SchoolOnly && g.Level <= level && RunGear.CanWear(run, g), g.Id));
            Assert.Equal(run.GearWorn.Count, RunGear.Worn(run, Real).Select(g => g.Slot).Distinct().Count());
            Assert.Equal(RunGear.MaxHealth(run), run.Health);             // and it starts with all its health
            Assert.Equal(RunGear.MaxMana(run, Real), RunGear.ManaOf(run, Real));
        }
        Assert.Equal(Runs.New(5, "fire", floor, Real).GearWorn, Runs.New(99, "fire", floor, Real).GearWorn);      // no dice
    }

    [Fact]
    public void Floor_1_starts_with_nothing() => Assert.Empty(Runs.New(5, "fire", 1, Real).GearWorn);

    [Fact]
    public void The_crowns_piece_is_never_taken_even_where_it_is_the_only_one_of_the_row()
    {
        // The athame of row 50 and the wand of row 170 are crowns pieces: the one of a lower row stands in (the theory above). Without any lower row the slot stays empty.
        var only50 = With(gear =>
        {
            foreach (string row in Universal(gear).Select(r => r.Key).Where(r => r != "50").ToArray()) Universal(gear).Remove(row);
        });
        Assert.Equal(Ids("hat-d-l50", "robe-d-l50", "boots-d-l50", "wand-d-l50", "amulet-r-l50", "ring-d-l50", "deck-d-l50"), RunGear.StartSet(only50, 2));     // the deck: N-q51
        Assert.Equal(RunGear.StartSet(only50, 2), RunGear.StartSet(only50, 5));
    }

    [Fact]
    public void The_first_common_piece_of_the_row_counts_and_a_piece_the_wizard_cannot_wear_does_not()
    {
        // The row as a user may have it: the crowns hat first, then the resist hat; an ice robe and a level 55 robe before the one of level 50.
        var moved = With(gear =>
        {
            var row = Universal(gear)["50"]!.AsObject();
            row["hat"] = new JsonArray("custom.gear.universal-hat-c-l50", "custom.gear.universal-hat-r-l50", "custom.gear.universal-hat-d-l50");
            row["robe"] = new JsonArray("custom.gear.ice-robe-d-l50", "custom.gear.universal-robe-d-l55", "custom.gear.universal-robe-r-l50");
        });
        Assert.Equal(Ids("hat-r-l50", "robe-r-l50", "boots-d-l50"), RunGear.StartSet(moved, 2).Take(3));
    }

    [Fact]
    public void A_pool_file_that_stops_at_level_50_gives_its_best_rows_to_the_later_floors()
    {
        var old = UpTo50();
        Assert.Equal(50, old.Gear.Max(g => g.Level));
        for (int floor = 2; floor <= 5; floor++) Assert.Equal(RunGear.StartSet(Real, 2), Runs.New(5, "ice", floor, old).GearWorn);
        Assert.Equal(8, RunGear.StartSet(old, 5).Count);      // 7 before N-q51 gave row 50 a deck
    }

    [Fact]
    public void The_plain_deck_of_row_50_holds_60_cards_5_copies_and_25_treasure()
    {
        // N-q51 (user 2026-12-20, "make a deck piece that fits"). OURS: the numbers of the old plain deck of the card file, and 15 health, the least of the pool's universal decks: 19 since the health of the gear climbs steadily (2026-12-22).
        var deck = Real.Gear.Single(g => g.Id == "custom.gear.universal-deck-d-l50");
        Assert.Equal(("deck", "universal", false, 50, GearTier.Common), (deck.Slot, deck.School, deck.SchoolOnly, deck.Level, deck.Tier));
        Assert.Equal(((int?)60, (int?)5, (int?)25, 19), (deck.DeckSize, deck.MaxCopies, deck.Sideboard, deck.MaxHealth));
        var old = Real.Gear.Single(g => g.Id == "gear.grand-plain-portfolio");
        Assert.Equal((old.DeckSize, old.MaxCopies, old.Sideboard), (deck.DeckSize, deck.MaxCopies, deck.Sideboard));
        Assert.Contains("custom.gear.universal-deck-d-l50", RunPools.Of(Real)!.GearRows("universal")[50]);      // in the universal row 50
        Assert.Equal(new DeckLimits(60, 5, 6, 25), RunGear.DeckLimitsOf(new[] { deck }));                       // what the run's deck editor then holds
    }

    [Fact]
    public void Without_a_pool_file_floor_2_starts_in_the_card_files_gear()
    {
        var pack = SampleContent.StarterPack;
        Assert.Equal(8, RunGear.StartSet(pack, 2).Count);
        Assert.All(RunGear.StartSet(pack, 2), id => Assert.StartsWith("gear.grand-plain-", id));
        foreach (int floor in new[] { 1, 3, 4, 5 }) Assert.Empty(RunGear.StartSet(pack, floor));
    }

    [Fact]
    public void No_start_set_gives_a_gear_badge()
    {
        var players = new PlayerStore(_folder);
        var runs = new RunStore(_folder);
        var player = players.SignIn("Tester", out _)!;
        foreach (string school in DuelSetup.Schools)
            for (int floor = 2; floor <= 5; floor++)
            {
                var run = Runs.New(5, school, floor, Real);
                Assert.Null(RunGear.FullSchoolSetWorn(run, Real));
                player = RunGear.RecordSetWorn(players, player, run, Real, out bool saved);
                Assert.False(saved);
                Assert.True(runs.Save("Tester", run));
            }
        player = players.Find("Tester")!;
        Assert.Empty(player.GearSetsWorn);
        Assert.DoesNotContain(Badges.EarnedBy(player), b => b.Id.StartsWith("gear.", StringComparison.Ordinal));

        // Control: a whole school set of level 100 on the same road is recorded.
        var whole = Runs.New(5, "ice", 3, Real) with { GearWorn = RunGear.Slots.Select(s => Real.Gear.First(g => g.SchoolOnly && g.School == "ice" && g.Level == 100 && g.Slot == s).Id).ToArray() };
        Assert.Contains(Badges.EarnedBy(RunGear.RecordSetWorn(players, player, whole, Real, out _)), b => b.Id == "gear.ice.100");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void The_set_goes_into_the_first_duel_with_its_health_and_item_cards(int floor)
    {
        var run = Runs.New(5, "fire", floor, Real);
        var pieces = RunGear.Worn(run, Real);
        var plan = RunDuels.Duel(run, run.Map.Nodes.First(n => n.Row == 1 && n.Kind == EventKind.Duel), Real).Plan;
        Assert.Equal(run.GearWorn, plan.SideA[0].GearIds);
        Assert.Equal(WizardLevels.Exact("fire", run.Level).Health + pieces.Sum(g => g.MaxHealth), run.Health);
        Assert.Equal(pieces.Sum(g => g.ItemCards.Sum(c => c.Copies)), RunGear.ItemCards(run, Real).Sum(c => c.Copies));
        Assert.Equal(run.Health, DuelSetup.Build(Real, plan, new Seat(0, 0), _ => new Nobody()).State.TeamA[0].MaxHealth);
    }

    private sealed class Nobody : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }
}
