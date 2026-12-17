using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>Task 2.3: Hard's memory between fights. The store (counts, merge, forget), the prior that travels in the plan, the fight that
/// is added to a record afterwards, and what a guest uses (the plan's numbers, never its own file).</summary>
public sealed class HabitTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-habits-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }
    private HabitStore Store => new(_folder);
    private static ContentPack Pack => SampleContent.StarterPack;

    private static HabitCounts Fight(int casts, int attacks, double pips, int shields, int heals, int blades, params (string School, int Hits)[] schools) =>
        new(casts, attacks, pips, shields, heals, blades, schools.ToDictionary(s => s.School, s => s.Hits));

    // ---- the counts, hand worked ----

    [Fact]
    public void Two_fights_add_as_counts_not_as_averages()
    {
        // Fight 1: 10 casts, 6 attacks worth 18 pips (average 3), 2 shields, 1 heal, 1 blade; fire 4, ice 2.
        // Fight 2:  5 casts, 3 attacks worth 15 pips (average 5), 1 shield, 0 heals, 2 blades; ice 3.
        var one = Fight(10, 6, 18, 2, 1, 1, ("fire", 4), ("ice", 2));
        var two = Fight(5, 3, 15, 1, 0, 2, ("ice", 3));
        var sum = one.Plus(two);
        Assert.Equal(15, sum.Casts);
        Assert.Equal(9, sum.Attacks);
        Assert.Equal(33.0, sum.PipSum);
        Assert.Equal(new Dictionary<string, int> { ["fire"] = 4, ["ice"] = 5 }, sum.Schools.ToDictionary(k => k.Key, k => k.Value));

        var prior = sum.ToPrior();
        Assert.Equal(new[] { "ice", "fire" }, prior.FavouriteSchools);          // ice 5 beats fire 4: the order follows the counts
        Assert.Equal(33.0 / 9.0, prior.AvgPipsBeforeBigHit, 12);                // the weighted 3.667, NOT the 4.0 an average of averages gives
        Assert.NotEqual(4.0, prior.AvgPipsBeforeBigHit);
        Assert.Equal(3 / 15.0, prior.ShieldFrequency, 12);
        Assert.Equal(1 / 15.0, prior.HealFrequency, 12);
        Assert.Equal(3 / 15.0, prior.BladeFrequency, 12);
    }

    [Fact]
    public void An_equal_count_of_two_schools_is_ordered_by_name_and_nothing_seen_is_an_empty_prior()
    {
        var tie = Fight(4, 4, 8, 0, 0, 0, ("storm", 2), ("fire", 2)).ToPrior();
        Assert.Equal(new[] { "fire", "storm" }, tie.FavouriteSchools);
        var none = HabitCounts.None.ToPrior();
        Assert.Empty(none.FavouriteSchools);
        Assert.Equal(0.0, none.AvgPipsBeforeBigHit);
        Assert.Equal(0.0, none.ShieldFrequency);
        Assert.True(HabitCounts.None.IsEmpty);
    }

    // ---- the store ----

    [Fact]
    public void Merging_a_fight_moves_the_record_exactly_and_it_comes_back_from_the_file()
    {
        var first = Store.Merge("Tester", Fight(10, 6, 18, 2, 1, 1, ("fire", 4), ("ice", 2)))!;
        Assert.Equal(1, first.Fights);
        Assert.Equal("Tester", first.Name);
        var second = Store.Merge("TESTER", Fight(5, 3, 15, 1, 0, 2, ("ice", 3)))!;     // case makes no difference
        Assert.Equal(2, second.Fights);
        Assert.Equal("Tester", second.Name);                                           // as it was first written

        var back = new HabitStore(_folder).Find("tester")!;                            // a fresh store: really read from the file
        Assert.Equal(2, back.Fights);
        Assert.Equal(15, back.Counts.Casts);
        Assert.Equal(33.0, back.Counts.PipSum);
        Assert.Equal(5, back.Counts.Schools["ice"]);
        Assert.Equal(new[] { "ice", "fire" }, Store.Prior("Tester").FavouriteSchools);
        Assert.Single(Directory.GetFiles(_folder, "habit-*.json"));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));                            // the temp file of the atomic write is gone
    }

    [Fact]
    public void A_fight_that_showed_nothing_changes_nothing()
    {
        Assert.Null(Store.Merge("Tester", HabitCounts.None));
        Assert.False(Directory.Exists(_folder) && Directory.GetFiles(_folder).Length > 0);
        Store.Merge("Tester", Fight(2, 1, 3, 0, 0, 0, ("fire", 1)));
        Assert.Equal(1, Store.Merge("Tester", HabitCounts.None)!.Fights);              // not counted as a fight
    }

    [Fact]
    public void A_missing_or_old_or_broken_file_is_an_empty_prior_and_never_throws()
    {
        Assert.Null(Store.Find("Nobody"));
        var empty = Store.Prior("Nobody");
        Assert.Empty(empty.FavouriteSchools);
        Assert.Equal(0.0, empty.AvgPipsBeforeBigHit);
        Assert.Null(Store.PriorForPlan("Nobody"));
        Assert.Empty(Store.Prior("a b c !!").FavouriteSchools);                        // not even a name
        Assert.Empty(Store.Prior(null).FavouriteSchools);

        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "habit-junk.json"), "{ this is not json");
        Assert.Null(Store.Find("junk"));
        Assert.Single(Directory.GetFiles(_folder, "habit-junk.json.broken-*"));          // set aside, never written over
        File.WriteAllText(Path.Combine(_folder, "habit-hollow.json"), "{\"name\":\"hollow\",\"fights\":1,\"counts\":{\"casts\":-4}}");
        Assert.Null(Store.Find("hollow"));                                               // negative counts: not a record
        File.WriteAllText(Path.Combine(_folder, "habit-bare.json"), "{\"name\":\"bare\",\"fights\":1}");
        Assert.Null(Store.Find("bare"));                                                 // no counts at all
        // After that the player simply starts again.
        Assert.Equal(1, Store.Merge("junk", Fight(1, 1, 2, 0, 0, 0, ("fire", 1)))!.Fights);
    }

    [Fact]
    public void A_field_a_later_version_wrote_is_written_back()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "habit-tester.json"),
            "{\"name\":\"Tester\",\"fights\":3,\"counts\":{\"casts\":4,\"attacks\":2,\"pipSum\":6,\"schoolHits\":{\"fire\":2},\"tomorrow\":1},\"future\":{\"x\":7}}");
        var now = Store.Merge("Tester", Fight(1, 1, 3, 0, 0, 0, ("fire", 1)))!;
        Assert.Equal(4, now.Fights);
        Assert.Equal(5, now.Counts.Casts);
        string text = File.ReadAllText(Path.Combine(_folder, "habit-tester.json"));
        Assert.Contains("\"future\"", text);
    }

    [Fact]
    public void Forget_me_clears_that_players_record_and_only_that_one()
    {
        Store.Merge("Tester", Fight(2, 1, 3, 0, 0, 0, ("fire", 1)));
        Store.Merge("Other", Fight(2, 1, 3, 0, 0, 0, ("ice", 1)));
        Assert.True(Store.Forget("tester"));
        Assert.Null(Store.Find("Tester"));
        Assert.Empty(Store.Prior("Tester").FavouriteSchools);
        Assert.Null(Store.PriorForPlan("Tester"));
        Assert.Equal(1, Store.Find("Other")!.Fights);                                    // control: somebody else is untouched
        Assert.True(Store.Forget("Tester"));                                             // nothing left to forget is fine
        Assert.False(Store.Forget("!!"));
        Assert.Equal(1, Store.Merge("Tester", Fight(2, 1, 3, 0, 0, 0, ("fire", 1)))!.Fights);   // and it starts again from nothing
    }

    // ---- the plan ----

    private static DuelPlan HardPlan(Difficulty computers = Difficulty.Hard, params string[] people) =>
        new(DuelFormat.PvE, 11, people.Select(p => new SeatPlan("fire", p)).ToArray(), new[] { new SeatPlan("ice", Difficulty: computers) });

    [Fact]
    public void The_host_seeds_the_people_of_a_plan_with_a_hard_seat_and_nobody_else()
    {
        Store.Merge("Ann", Fight(10, 6, 18, 2, 1, 1, ("storm", 6)));
        var seeded = Store.Seed(HardPlan(Difficulty.Hard, "Ann", "Bob"));
        Assert.Equal(new[] { "storm" }, seeded.SideA[0].Prior!.FavouriteSchools);        // Ann is known
        Assert.Equal(3.0, seeded.SideA[0].Prior!.AvgPipsBeforeBigHit);
        Assert.Null(seeded.SideA[1].Prior);                                             // Bob is new: nothing to carry
        Assert.Null(seeded.SideB[0].Prior);                                             // a computer seat carries nothing

        var medium = HardPlan(Difficulty.Medium, "Ann");                                // no Hard seat: the plan is the plan, byte for byte
        Assert.Same(medium, Store.Seed(medium));
        // A prior already in the plan stays (the host's numbers are not overwritten by a second pass).
        Assert.Same(seeded.SideA[0].Prior, Store.Seed(seeded).SideA[0].Prior);
    }

    [Fact]
    public void The_prior_survives_the_wire_as_it_was()
    {
        Store.Merge("Ann", Fight(10, 6, 18, 2, 1, 1, ("storm", 6), ("fire", 2)));
        var plan = Store.Seed(HardPlan(Difficulty.Hard, "Ann"));
        var back = Assert.IsType<NetMessage.Start>(NetMessage.Parse(new NetMessage.Start(1, plan, new Seat(0, 0)).ToLine()));
        var prior = back.Plan.SideA[0].Prior!;
        Assert.Equal(plan.SideA[0].Prior!.FavouriteSchools, prior.FavouriteSchools);
        Assert.Equal(new[] { "storm", "fire" }, prior.FavouriteSchools);
        Assert.Equal(3.0, prior.AvgPipsBeforeBigHit);
        Assert.Equal(0.2, prior.ShieldFrequency, 12);
        Assert.Null(back.Plan.SideB[0].Prior);
        // An older plan with no such field still reads, and carries no prior.
        string old = Encoding.UTF8.GetString(new NetMessage.Start(1, HardPlan(Difficulty.Hard, "Ann"), new Seat(0, 0)).ToLine());
        Assert.Null(Assert.IsType<NetMessage.Start>(NetMessage.Parse(Encoding.UTF8.GetBytes(old))).Plan.SideA[0].Prior);
    }

    [Fact]
    public void Hard_is_built_from_the_priors_of_the_plan_keyed_to_the_people()
    {
        var prior = new HabitPrior(new[] { "storm" }, 4.0, 0.1, 0.0, 0.3);
        var plan = HardPlan(Difficulty.Hard, "Ann") with { SideA = new[] { new SeatPlan("fire", "Ann") { Prior = prior } } };
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new DuelistAiController(Array.Empty<Spell>()));
        var ann = built.State.TeamA[0];
        var hard = Assert.IsType<HardAiController>(built.Controllers[built.State.TeamB[0]]);
        Assert.Equal("storm", hard.Expects(ann).School);                                 // before any cast: the prior's favourite school, not Ann's own (fire)

        // CONTROL: the same plan without the prior expects Ann's own school.
        var blankBuilt = DuelSetup.Build(Pack, plan with { SideA = new[] { new SeatPlan("fire", "Ann") } }, new Seat(0, 0), _ => new DuelistAiController(Array.Empty<Spell>()));
        var blank = Assert.IsType<HardAiController>(blankBuilt.Controllers[blankBuilt.State.TeamB[0]]);
        Assert.Equal("fire", blank.Expects(blankBuilt.State.TeamA[0]).School);
    }

    // ---- a finished duel updates the record ----

    private static DuelChoices Solo(int seed, Difficulty difficulty) => new()
    {
        Format = DuelFormat.PvE, SideSize = 1, Seed = seed, Difficulty = difficulty, PlayerName = "Tester", PlayerSchool = "fire", OpponentSchool = "ice",
    };

    private static (DuelSession Session, int Landed) PlayOut(DuelSession session)
    {
        int landed = 0;                                                                  // counted from the steps themselves: an audit apart from Hard's own watching
        new AutoPlayer(session, AutoPlayer.Policy.Sensible, 5).Run(TimeSpan.FromSeconds(40), step =>
        {
            if (step is DuelStep.Cast { Outcome: CastOutcome.Resolved } c && c.Caster == session.Own) landed++;
        });
        return (session, landed);
    }

    [Fact]
    public void A_finished_duel_against_Hard_is_added_to_the_players_record_once()
    {
        int total = 0;
        for (int fight = 1; fight <= 2; fight++)
        {
            using var session = DuelSession.Start(Pack, Solo(30 + fight, Difficulty.Hard));
            var (_, landed) = PlayOut(session);
            Assert.True(landed > 0);
            var learned = session.HabitsLearned();
            Assert.Equal(landed, learned["Tester"].Casts);                               // Hard SAW exactly the casts that landed
            session.RememberHabits(Store);
            session.RememberHabits(Store);                                               // a second call changes nothing
            total += landed;
            var record = Store.Find("Tester")!;
            Assert.Equal(fight, record.Fights);
            Assert.Equal(total, record.Counts.Casts);
        }
        Assert.NotEmpty(Store.Prior("Tester").FavouriteSchools);
    }

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Medium)]
    public void A_duel_against_a_computer_that_is_not_Hard_teaches_nothing(Difficulty difficulty)
    {
        using var session = DuelSession.Start(Pack, Solo(31, difficulty));
        PlayOut(session);
        Assert.Empty(session.HabitsLearned());
        session.RememberHabits(Store);
        Assert.Null(Store.Find("Tester"));
        Assert.False(Directory.Exists(_folder) && Directory.GetFiles(_folder).Length > 0);
    }

    // ---- host and guest ----

    private static DuelPlan TwoPeopleVsHard(HabitStore host)
    {
        var plan = new DuelPlan(DuelFormat.PvE, 4242,
            new[] { new SeatPlan(null, "HostGuy"), new SeatPlan(null, "GuestGal") },
            new[] { new SeatPlan(null, Difficulty: Difficulty.Hard), new SeatPlan(null, Difficulty: Difficulty.Hard) });
        return host.Seed(plan);
    }

    [Fact]
    public void Host_and_guest_play_the_same_Hard_from_the_numbers_in_the_plan_and_the_guests_own_file_is_ignored()
    {
        string hostFolder = Path.Combine(_folder, "host"), guestFolder = Path.Combine(_folder, "guest");
        var host = new HabitStore(hostFolder);
        var guest = new HabitStore(guestFolder);
        // The host knows both people as storm hitters; the guest's own file says something else about the same people.
        host.Merge("HostGuy", Fight(10, 6, 18, 2, 1, 1, ("storm", 6)));
        host.Merge("GuestGal", Fight(8, 5, 15, 1, 1, 0, ("storm", 5)));
        guest.Merge("HostGuy", Fight(10, 6, 30, 0, 0, 0, ("death", 6)));
        guest.Merge("GuestGal", Fight(8, 5, 25, 0, 0, 0, ("death", 5)));

        var hostPlan = TwoPeopleVsHard(host);                                            // what the host's lobby makes
        var wirePlan = Assert.IsType<NetMessage.Start>(NetMessage.Parse(new NetMessage.Start(1, hostPlan, new Seat(0, 1)).ToLine())).Plan;   // what the guest receives

        // The guest builds Hard from the plan: the host's storm, never its own death, though its own file is right there.
        var built = DuelSetup.Build(Pack, wirePlan, new Seat(0, 1), _ => new DuelistAiController(Array.Empty<Spell>()));
        foreach (var hard in built.State.TeamB.Select(c => Assert.IsType<HardAiController>(built.Controllers[c])))
            foreach (var person in built.State.TeamA)
                Assert.Equal("storm", hard.Expects(person).School);
        Assert.Equal("death", guest.Prior("HostGuy").FavouriteSchools[0]);               // the control: the guest's file really does say death

        // Both computers run the same duel, step for step: the one the host made and the one the guest got over the wire.
        List<string> Run(DuelPlan plan, out SharedDuelTests.Table table)
        {
            table = new SharedDuelTests.Table(plan);
            var seen = SharedDuelTests.PlayOut(table, 3);
            var first = PickOrder.Agreed(seen.First().Value);
            foreach (var (_, lines) in seen) Assert.Equal(first, PickOrder.Agreed(lines));       // host and guest agree
            Assert.Contains("Fought", first[^1]);
            return first;
        }
        var viaHost = Run(hostPlan, out var hostTable);
        var viaWire = Run(wirePlan, out var wireTable);
        Assert.Equal(viaHost, viaWire);

        // Afterwards each computer updates ITS OWN file, from the same fight.
        var hostBefore = host.Find("GuestGal")!;
        var guestBefore = guest.Find("GuestGal")!;
        hostTable.Sessions[new Seat(0, 0)].RememberHabits(host);
        wireTable.Sessions[new Seat(0, 1)].RememberHabits(guest);
        var hostAfter = host.Find("GuestGal")!;
        var guestAfter = guest.Find("GuestGal")!;
        Assert.Equal(hostBefore.Fights + 1, hostAfter.Fights);
        Assert.Equal(guestBefore.Fights + 1, guestAfter.Fights);                          // the guest's file moved too
        int gained = hostAfter.Counts.Casts - hostBefore.Counts.Casts;
        Assert.True(gained > 0);
        Assert.Equal(gained, guestAfter.Counts.Casts - guestBefore.Counts.Casts);         // by the same fight
        // Each file grew from ITS OWN numbers by the same fight: the host's never took the guest's death hits, the guest's never took the host's storm hits.
        var hostGuy = host.Find("HostGuy")!.Counts;
        var guestGuy = guest.Find("HostGuy")!.Counts;
        Assert.Equal(hostGuy.PipSum - 18.0, guestGuy.PipSum - 30.0);
        Assert.Equal(hostGuy.Schools.GetValueOrDefault("storm") - 6, guestGuy.Schools.GetValueOrDefault("storm"));
        Assert.Equal(hostGuy.Schools.GetValueOrDefault("death"), guestGuy.Schools.GetValueOrDefault("death") - 6);
        hostTable.Dispose();
        wireTable.Dispose();
    }
}
