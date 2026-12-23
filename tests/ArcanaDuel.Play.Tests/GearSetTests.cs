using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Tests.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.4, task 6.2: the gearsets of a player. Which set a duel wears, what may go into one, and which of its pieces a pack lets a duel wear.</summary>
public sealed class GearSetTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-gearsets-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static Gear G(string id, string slot, int level, string school = "universal", params (string, int)[] cards) =>
        new(id, "The " + id) { Slot = slot, Level = level, School = school, SchoolOnly = school != "universal", ItemCards = cards };

    private static readonly ContentPack Pack = new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), new[] { Fx.S("fire.x", "fire", 1) })
    {
        Gear = new[]
        {
            G("hat10", "hat", 10), G("hat50", "hat", 50), G("hat50b", "hat", 50) with { Name = "A hat" }, G("hat60", "hat", 60), G("icehat", "hat", 40, "ice"), G("firehat", "hat", 40, "fire"),
            G("hat20", "hat", 20), G("ring50", "ring", 50), G("deck50", "deck", 50, "universal", ("fire.x", 2)) with { DeckSize = 80, MaxCopies = 7 },
            new Gear("plain", "Hand-written piece"),
        },
    };

    private static Player Who(params string[] found) => new("Tester", DateTime.UnixEpoch, Array.Empty<DuelRecord>()) { GearFound = found };
    private static GearSet Set(string school, int level, params (string Slot, string Id)[] pieces) => new(school, level, pieces.ToDictionary(p => p.Slot, p => p.Id));
    private static readonly GearSet[] FiftyAndSeventy = { Set("fire", 70, ("hat", "hat60")), Set("fire", 50, ("hat", "hat50")) };

    // ---- which set ----

    [Theory]
    [InlineData(60, 50)]
    [InlineData(69, 50)]
    [InlineData(70, 70)]
    [InlineData(180, 70)]
    [InlineData(50, 50)]
    [InlineData(49, null)]
    [InlineData(10, null)]
    [InlineData(1, null)]
    public void The_set_of_the_level_is_worn_else_the_nearest_lower_one_never_a_higher_one(int duelLevel, int? worn) =>
        Assert.Equal(worn, GearSets.ForDuel(FiftyAndSeventy, "fire", duelLevel)?.Level);

    [Fact]
    public void An_empty_set_is_no_set_and_another_schools_set_is_never_worn()
    {
        var sets = FiftyAndSeventy.Append(Set("fire", 60)).Append(Set("ice", 60, ("hat", "icehat"))).ToArray();
        Assert.Equal(50, GearSets.ForDuel(sets, "fire", 60)!.Level);                          // the fire set of 60 is there, but empty
        Assert.Equal(60, GearSets.ForDuel(sets, "ICE", 65)!.Level);
        Assert.Null(GearSets.ForDuel(sets, "storm", 180));
        Assert.Null(GearSets.ForDuel(Array.Empty<GearSet>(), "fire", 180));
        Assert.Null(GearSets.ForDuel(new[] { Set("fire", 5, ("hat", "hat10")) }, "fire", 9)); // a duel under level 10 wears nothing, also with a set somebody wrote into the file
    }

    [Fact]
    public void There_is_a_set_for_each_ten_levels_and_one_that_was_never_made_is_empty()
    {
        Assert.Equal(new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130, 140, 150, 160, 170, 180 }, GearSets.Levels);
        Assert.Same(FiftyAndSeventy[1], GearSets.At(FiftyAndSeventy, "Fire", 50));
        var none = GearSets.At(FiftyAndSeventy, "fire", 60);
        Assert.Equal(("fire", 60, true), (none.School, none.Level, none.IsEmpty));
    }

    // ---- what may go into a set ----

    [Fact]
    public void A_piece_not_found_of_another_school_above_the_level_or_unknown_is_refused_with_a_reason()
    {
        var me = Who("hat50", "hat60", "icehat", "firehat", "plain", "gone");
        var set = Set("fire", 50);
        Assert.Null(GearSets.WhyNot(me, Pack, set, "hat50"));                                 // controls: found, fits
        Assert.Null(GearSets.WhyNot(me, Pack, set, "firehat"));
        Assert.Equal("You have not found The ring50 yet.", GearSets.WhyNot(me, Pack, set, "ring50"));
        Assert.Equal("The icehat is Ice gear. A Fire wizard can not wear it.", GearSets.WhyNot(me, Pack, set, "icehat"));
        Assert.Equal("The hat60 is level 60. This gearset is for level 50.", GearSets.WhyNot(me, Pack, set, "hat60"));
        Assert.Null(GearSets.WhyNot(me, Pack, Set("fire", 60), "hat60"));
        Assert.Equal("The game does not have this piece now.", GearSets.WhyNot(me, Pack, set, "gone"));
        Assert.Equal("Hand-written piece can not be worn in a gearset.", GearSets.WhyNot(me, Pack, set, "plain"));
    }

    [Fact]
    public void Putting_on_and_taking_off_give_a_new_set_and_a_refused_piece_changes_nothing()
    {
        var me = Who("hat50", "hat20", "ring50", "hat60");
        var empty = Set("fire", 50);
        var one = GearSets.PutOn(me, Pack, empty, "hat20");
        var two = GearSets.PutOn(me, Pack, GearSets.PutOn(me, Pack, one, "ring50"), "hat50"); // the hat takes the place of the other hat
        Assert.True(empty.IsEmpty);
        Assert.Equal("hat20", Assert.Single(one.BySlot).Value);
        Assert.Equal(new Dictionary<string, string> { ["hat"] = "hat50", ["ring"] = "ring50" }, two.BySlot);
        Assert.Same(two, GearSets.PutOn(me, Pack, two, "hat60"));                             // above the set's level
        Assert.Equal("ring50", Assert.Single(GearSets.TakeOff(two, "hat").BySlot).Value);
        Assert.True(GearSets.TakeOff(one, "hat").IsEmpty);
        Assert.Same(one, GearSets.TakeOff(one, "ring"));
    }

    [Fact]
    public void The_found_pieces_of_a_slot_are_the_ones_that_fit_best_level_first_then_by_name()
    {
        var me = Who("hat10", "ring50", "hat50", "icehat", "hat60", "hat20", "firehat", "hat50b", "gone");
        Assert.Equal(new[] { "hat50b", "hat50", "firehat", "hat20", "hat10" }, GearSets.Found(me, Pack, Set("fire", 50), "hat").Select(g => g.Id));   // "A hat" before "The hat50"
        Assert.Equal(new[] { "icehat", "hat20", "hat10" }, GearSets.Found(me, Pack, Set("ice", 40), "hat").Select(g => g.Id));
        Assert.Equal(new[] { "ring50" }, GearSets.Found(me, Pack, Set("fire", 50), "ring").Select(g => g.Id));
        Assert.Empty(GearSets.Found(me, Pack, Set("fire", 50), "deck"));
        Assert.Empty(GearSets.Found(Who(), Pack, Set("fire", 180), "hat"));                   // control: nothing found, nothing to wear
    }

    // ---- what a duel wears ----

    [Fact]
    public void A_duel_wears_the_pieces_the_pack_knows_in_slot_order_and_gives_the_others_back()
    {
        var sets = new[] { Set("fire", 50, ("ring", "ring50"), ("wand", "gone"), ("hat", "hat50"), ("boots", "hat20"), ("robe", "icehat"), ("deck", "deck50")) };
        var worn = GearSets.Worn(sets, Pack, "fire", 60);
        Assert.Equal(new[] { "hat50", "ring50", "deck50" }, worn.Ids);                        // the order of the slots, never of the file
        Assert.Equal(new[] { "icehat", "hat20", "gone" }, worn.LeftOut);                      // of another school; a hat in the place of the boots; not in the pack
        // The host's file has the ring at level 60 now, and a deck whose card nobody knows: a level 50 set can not wear them.
        var other = Pack with { Gear = Pack.Gear.Select(g => g.Id == "ring50" ? g with { Level = 60 } : g.Id == "deck50" ? g with { ItemCards = new[] { ("fire.unknown", 1) } } : g).ToArray() };
        Assert.Equal(new[] { "hat50" }, GearSets.Worn(sets, other, "fire", 60).Ids);
        Assert.Contains("ring50", GearSets.Worn(sets, other, "fire", 60).LeftOut);
        Assert.Contains("deck50", GearSets.Worn(sets, other, "fire", 60).LeftOut);
        // Nothing below the duel: nothing worn, nothing left out.
        var none = GearSets.Worn(sets, Pack, "fire", 40);
        Assert.Empty(none.Ids);
        Assert.Empty(none.LeftOut);
    }

    [Fact]
    public void The_players_own_sets_hold_only_what_they_have_found()
    {
        var me = Who("hat20", "hat50") with { GearSets = new[] { Set("fire", 50, ("hat", "hat50"), ("ring", "ring50")), Set("fire", 60, ("ring", "ring50")) } };
        var own = GearSets.Own(me);
        Assert.Equal("hat50", Assert.Single(own[0].BySlot).Value);                            // the ring was written into the file by hand
        Assert.Equal(new[] { "hat50" }, GearSets.Worn(own, Pack, "fire", 60).Ids);            // the set of 60 has nothing left, so the one of 50 is worn
    }

    [Fact]
    public void The_pack_of_a_duel_has_the_runs_gear_and_its_own_cards()
    {
        var run = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
        var pack = GearSets.PackFor(SampleContent.StarterPack, run);
        Assert.Same(run.Gear, pack.Gear);
        Assert.Same(SampleContent.StarterPack.Spells, pack.Spells);
        Assert.Same(SampleContent.StarterPack.Characters, pack.Characters);
        // Every piece of the pools can be worn with those cards: a set of its own school at level 180 leaves none out.
        foreach (var piece in run.Gear.Where(RunGear.IsReal))
        {
            var set = Set(piece.SchoolOnly ? piece.School : "fire", 180, (piece.Slot, piece.Id));
            Assert.Equal(new[] { piece.Id }, GearSets.Worn(new[] { set }, pack, set.School, 180).Ids);
        }
        Assert.Contains(run.Gear, g => g.Level == 180);
        Assert.DoesNotContain(SampleContent.StarterPack.Gear, g => g.Level == 180);           // control: without the pools the high pieces are not there
    }

    [Fact]
    public void A_worn_deck_piece_gives_its_cards_to_the_duel_and_leaves_the_limits_of_the_decks_alone()
    {
        var run = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
        var pack = GearSets.PackFor(SampleContent.StarterPack, run);
        var piece = pack.Gear.First(g => g.Slot == "deck" && g.ItemCards.Count > 0 && RunGear.IsReal(g) && g.SchoolOnly && g.School == "fire");
        var ids = GearSets.Worn(new[] { Set("fire", 180, ("deck", piece.Id)) }, pack, "fire", 180).Ids;
        var plain = new DuelPlan(DuelFormat.PvE, 3, new[] { new SeatPlan("fire", "You") { Level = 180 } }, new[] { new SeatPlan("ice", null) { Level = 180 } });
        int Count(DuelPlan plan) => DuelSetup.Build(pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamA[0].Cards!.MainCount;
        Assert.Equal(piece.ItemCards.Sum(c => c.Copies), Count(plain with { SideA = new[] { plain.SideA[0] with { GearIds = ids } } }) - Count(plain));
        Assert.Equal(new DeckLimits(60, 4, 6, 25), DeckLimits.Standard);
    }

    // ---- the sets for every school ----

    [Fact]
    public void The_set_for_every_school_fills_the_slots_that_a_schools_own_set_leaves_empty()
    {
        var sets = new[] { Set("fire", 50, ("hat", "firehat")), Set(GearSets.Every, 50, ("hat", "hat50"), ("ring", "ring50")) };
        Assert.Equal(new[] { "firehat", "ring50" }, GearSets.Worn(sets, Pack, "fire", 50).Ids);  // the own hat goes over the other one
        Assert.Equal(new[] { "hat50", "ring50" }, GearSets.Worn(sets, Pack, "ice", 50).Ids);     // no own set at all
        Assert.Empty(GearSets.Worn(sets, Pack, "ice", 49).Ids);                                  // CONTROL: it is a set of level 50
        Assert.Equal(new[] { "firehat" }, GearSets.Worn(sets[..1], Pack, "fire", 50).Ids);       // CONTROL: without it the ring slot is empty
    }

    [Fact]
    public void Each_of_the_two_is_the_nearest_one_at_or_below_the_duel()
    {
        var sets = new[] { Set("fire", 40, ("hat", "firehat")), Set(GearSets.Every, 10, ("hat", "hat10")), Set(GearSets.Every, 50, ("hat", "hat50"), ("ring", "ring50")), Set(GearSets.Every, 60, ("deck", "deck50")) };
        Assert.Equal(new[] { "firehat", "ring50" }, GearSets.Worn(sets, Pack, "fire", 50).Ids);
        Assert.Equal(new[] { "firehat", "deck50" }, GearSets.Worn(sets, Pack, "fire", 180).Ids);
        Assert.Equal(new[] { "hat10" }, GearSets.Worn(sets, Pack, "fire", 30).Ids);
    }

    [Fact]
    public void Only_gear_for_any_school_goes_into_the_set_for_every_school()
    {
        var me = Who("hat50", "firehat", "hat60");
        var set = Set(GearSets.Every, 50);
        Assert.Null(GearSets.WhyNot(me, Pack, set, "hat50"));
        Assert.Equal("The firehat is Fire gear. The Every school set takes only gear that any school can wear.", GearSets.WhyNot(me, Pack, set, "firehat"));
        Assert.Equal(new[] { "hat50" }, GearSets.Found(me, Pack, set, "hat").Select(g => g.Id));
        // Written in by hand it is left out, also for a fire wizard, and said so.
        var worn = GearSets.Worn(new[] { Set(GearSets.Every, 50, ("hat", "firehat")) }, Pack, "fire", 50);
        Assert.Empty(worn.Ids);
        Assert.Equal(new[] { "firehat" }, worn.LeftOut);
    }

    // ---- the file ----

    [Fact]
    public void Sets_are_saved_one_for_each_school_and_level_and_saving_one_keeps_the_others()
    {
        var store = new PlayerStore(_folder);
        var me = store.SignIn("Tester", out _)!;
        Assert.Empty(me.GearSets);
        var old = me;
        me = store.SaveGearSet(me, Set("fire", 50, ("hat", "hat50")), out bool saved);
        Assert.True(saved);
        me = store.SaveGearSet(me, Set("ice", 50, ("hat", "icehat")), out _);
        store.SaveGearSet(old, Set("fire", 60, ("hat", "hat60")), out _);                     // an old copy of the player does not lose the others
        store.SaveGearSet(me, Set("Fire", 50, ("ring", "ring50")), out _);
        var read = new PlayerStore(_folder).Find("Tester")!;
        Assert.Equal(3, read.GearSets.Count);
        Assert.Equal(new Dictionary<string, string> { ["ring"] = "ring50" }, GearSets.At(read.GearSets, "fire", 50).BySlot);
        Assert.Equal(new Dictionary<string, string> { ["hat"] = "icehat" }, GearSets.At(read.GearSets, "ice", 50).BySlot);
        Assert.Equal(new Dictionary<string, string> { ["hat"] = "hat60" }, GearSets.At(read.GearSets, "fire", 60).BySlot);
    }
}
