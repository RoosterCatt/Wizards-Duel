using System.Diagnostics;
using System.Reflection;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.4, task 6.4: the gear of the player in duels, boss fights and tournaments at one computer, and the gear of computer wizards. Online: <see cref="DuelGearLobbyTests"/>.</summary>
public sealed class DuelGearTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-duelgear-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    internal static ContentPack Pack => SampleContent.StarterPack;
    private static readonly string Banned = Pack.Spells.First(s => !s.AllowedInPvP && s.AllowedInPvE && s.SchoolId == "fire" && s.Fusion is null).Id;
    private static readonly string Fine = Pack.Spells.First(s => s is { AllowedInPvP: true, AllowedInPvE: true, SchoolId: "fire", Fusion: null } && (s.PvPLevel ?? 0) <= 50).Id;

    private static Gear G(string id, string slot, int level, int health, string school = "universal", params (string, int)[] cards) =>
        new(id, "The " + id) { Slot = slot, Level = level, School = school, SchoolOnly = school != "universal", MaxHealth = health, ItemCards = cards };

    /// <summary>The run pack of these tests: pieces only it has, as those of a pool file.</summary>
    internal static readonly ContentPack RunPack = Pack with
    {
        Gear = Pack.Gear.Concat(new[]
        {
            G("t.hat50", "hat", 50, 111), G("t.wand50", "wand", 50, 7, "universal", (Fine, 3), (Banned, 2)), G("t.hat100", "hat", 100, 555), G("t.icehat50", "hat", 50, 222, "ice"),
        }).ToArray(),
    };

    internal static GearSet Set(string school, int level, params (string Slot, string Id)[] pieces) => new(school, level, pieces.ToDictionary(p => p.Slot, p => p.Id));
    private static readonly GearSet Fifty = Set("fire", 50, ("hat", "t.hat50"), ("wand", "t.wand50"));
    private static DuelGear Gear(params GearSet[] sets) => new(RunPack, sets, 50);

    private static DuelChoices Choices(DuelGear? gear, int level = 50, DuelFormat format = DuelFormat.PvE, GameRules? rules = null, string? school = "fire", int seed = 5, int size = 1) =>
        new() { Seed = seed, SideSize = size, PlayerSchool = school, Level = level, Format = format, Rules = rules ?? new GameRules(), Gear = gear };

    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
    internal static DuelState StateOf(DuelSession s) => (DuelState)typeof(DuelSession).GetField("_state", Inside)!.GetValue(s)!;

    private static int Items(Combatant c) => c.Cards!.Hand.Concat(((IEnumerable<Card>)typeof(CardPiles).GetField("_main", Inside)!.GetValue(c.Cards)!)).Count(x => x.IsItem);

    private static DuelSession Begun(DuelChoices choices)
    {
        var s = DuelSession.Start(Pack, choices);
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "no turn");
            if (s.TryTake() is { } next) s.Finished(next); else s.WaitForWork(25);
        }
        return s;
    }

    // ---- the settings ----

    [Fact]
    public void Gear_is_on_and_gear_for_computers_off_also_for_an_old_settings_file_and_both_are_kept()
    {
        Assert.Equal((true, false), (new GameRules().Gear, new GameRules().ComputerGear));
        var old = Settings.Parse("{\"rules\":{\"bossCheats\":false}}");
        Assert.Equal((false, true, false), (old.Rules.BossCheats, old.Rules.Gear, old.Rules.ComputerGear));
        var back = Settings.Parse(new Settings { Rules = new GameRules { Gear = false, ComputerGear = true } }.ToJson());
        Assert.Equal((false, true), (back.Rules.Gear, back.Rules.ComputerGear));
        Assert.Equal("Gear is off: nobody wears any.", back.Rules.GearOffWords);
        Assert.Null(new GameRules().GearOffWords);
    }

    // ---- people ----

    [Fact]
    public void The_player_has_the_stats_and_the_item_cards_of_the_set_and_the_computers_nothing()
    {
        using var with = Begun(Choices(Gear(Fifty), size: 2));
        using var without = Begun(Choices(null, size: 2));
        var (me, bare) = (StateOf(with).TeamA[0], StateOf(without).TeamA[0]);
        Assert.Equal(new[] { "t.hat50", "t.wand50" }, with.Plan.SideA[0].GearIds);
        Assert.Equal(bare.MaxHealth + 118, me.MaxHealth);
        Assert.Equal((5, 0), (Items(me), Items(bare)));                                             // PvE: the card PvP bans is there too
        Assert.All(with.Plan.SideA.Skip(1).Concat(with.Plan.SideB), s => Assert.Null(s.GearIds));
        Assert.Equal(StateOf(without).TeamB.Select(c => (c.SchoolId, c.MaxHealth)), StateOf(with).TeamB.Select(c => (c.SchoolId, c.MaxHealth)));     // nobody else is another wizard for it
        with.Flee(); without.Flee();
    }

    [Fact]
    public void An_item_card_that_pvp_bans_is_not_dealt_in_a_duel_between_people()
    {
        using var s = Begun(Choices(Gear(Fifty), format: DuelFormat.PvPAlternating));
        var me = StateOf(s).TeamA[0];
        Assert.Equal(3, Items(me));
        Assert.Equal(2, me.Cards!.OutOfDuel.Count(c => c.IsItem && c.Spell.Id == Banned));
        s.Flee();
    }

    [Fact]
    public void Gear_off_is_none_for_anybody_also_not_for_computers()
    {
        var plan = DuelSetup.PlanFor(Pack, Choices(Gear(Fifty), rules: new GameRules { Gear = false, ComputerGear = true }));
        Assert.All(plan.SideA.Concat(plan.SideB), s => Assert.Null(s.GearIds));
    }

    [Theory]
    [InlineData(100, "t.hat50,t.wand50")]       // only the set of 50 there is
    [InlineData(40, null)]
    public void The_nearest_lower_set_is_worn_and_none_when_there_is_none(int level, string? worn)
    {
        var seat = DuelSetup.PlanFor(Pack, Choices(Gear(Fifty), level)).SideA[0];
        Assert.Equal(worn, seat.GearIds is { } ids ? string.Join(",", ids) : null);
        Assert.Null(DuelSetup.PlanFor(Pack, Choices(Gear(), 100)).SideA[0].GearIds);
    }

    [Fact]
    public void Without_gear_the_plan_is_the_one_of_before()
    {
        foreach (string? school in new[] { "fire", null })
            for (int seed = 1; seed <= 20; seed++)
            {
                var (was, now) = (DuelSetup.PlanFor(Pack, Choices(null, seed: seed, school: school)), DuelSetup.PlanFor(Pack, Choices(Gear(), seed: seed, school: school)));
                Assert.Equal(was.SideA, now.SideA);
                Assert.Equal(was.SideB, now.SideB);
                Assert.Equal(was with { SideA = now.SideA, SideB = now.SideB }, now);
            }
    }

    [Fact]
    public void A_random_school_wears_the_set_of_the_school_it_gets_and_no_roll_moves()
    {
        var sets = DuelSetup.Schools.Select(s => s == "ice" ? Set("ice", 50, ("hat", "t.icehat50")) : Set(s, 50, ("hat", "t.hat50"))).ToArray();
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 25; seed++)
        {
            using var s = Begun(Choices(Gear(sets), seed: seed, school: null));
            using var bare = Begun(Choices(null, seed: seed, school: null));
            var (me, was) = (StateOf(s).TeamA[0], StateOf(bare).TeamA[0]);
            Assert.Equal(was.OwnSchoolId, me.OwnSchoolId);
            Assert.Equal(was.MaxHealth + (me.OwnSchoolId == "ice" ? 222 : 111), me.MaxHealth);
            Assert.Equal(StateOf(bare).TeamB[0].OwnSchoolId, StateOf(s).TeamB[0].OwnSchoolId);
            Assert.Equal(was.Cards!.Hand.Select(c => c.Spell.Id), me.Cards!.Hand.Select(c => c.Spell.Id));
            seen.Add(me.OwnSchoolId);
            s.Flee(); bare.Flee();
        }
        Assert.Contains("ice", seen);
    }

    [Fact]
    public void In_a_boss_fight_the_player_wears_the_set_and_the_bosses_keep_what_they_have()
    {
        BossChoices Fight(DuelGear? gear) => new() { School = "fire", Seed = 3, Gear = gear, Rules = new GameRules { ComputerGear = true } };
        using var with = DuelSession.Start(Pack, Fight(Gear(Fifty)));
        using var without = DuelSession.Start(Pack, Fight(null));
        Assert.Equal(StateOf(without).TeamA[0].MaxHealth + 118, StateOf(with).TeamA[0].MaxHealth);
        Assert.All(with.Plan.SideB, s => Assert.Null(s.GearIds));
        Assert.Equal(StateOf(without).TeamB.Select(c => c.MaxHealth), StateOf(with).TeamB.Select(c => c.MaxHealth));
        Assert.All(with.Plan.SideA.Skip(1), s => Assert.NotEmpty(s.GearIds!));                      // the computer helpers are computer wizards
    }

    [Fact]
    public void A_wizard_a_computer_takes_over_keeps_the_gear()
    {
        var plan = DuelSetup.PlanFor(Pack, Choices(Gear(Fifty), format: DuelFormat.PvPAlternating)) with { SideB = new[] { new SeatPlan("ice", "Ben") } };
        using var s = DuelSession.Watch(GearSets.PackFor(Pack, RunPack), plan);
        var me = StateOf(s).TeamA[0];
        int health = me.MaxHealth;
        s.FeedGone(new Seat(0, 0), fled: false);                    // both lines are lost: computers play both wizards to the end
        s.FeedGone(new Seat(1, 0), fled: false);
        var clock = Stopwatch.StartNew();
        DuelStep? last = null;
        while (last is not DuelStep.DuelOver && clock.Elapsed < TimeSpan.FromSeconds(40)) if (s.TryTake() is { } next) s.Finished(last = next); else s.WaitForWork(10);
        Assert.Null(s.Error);
        Assert.IsType<DuelStep.DuelOver>(last);
        Assert.Same(me, StateOf(s).TeamA[0]);
        Assert.Equal((WizardLevels.Health("fire", 50) + 118, health), (health, me.MaxHealth));
        Assert.Equal(3, Items(me) + me.Cards!.DiscardPile.Count(c => c.IsItem));                    // and the item cards, in the hand, the deck or played
    }

    // ---- computers ----

    [Fact]
    public void A_computer_wears_a_seeded_set_never_above_the_best_level_found()
    {
        var run = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
        var kinds = new HashSet<string>();
        foreach (var (duel, best) in new[] { (50, 180), (100, 37), (180, 180), (30, 10), (120, 5) })
            foreach (string school in DuelSetup.Schools)
                for (int seed = 0; seed < 5; seed++)
                {
                    var ids = DuelSetup.ComputerGear(run, school, duel, best, seed);
                    Assert.Equal(ids, DuelSetup.ComputerGear(run, school, duel, best, seed));
                    var worn = ids.Select(run.GearById).ToArray();
                    Assert.NotEmpty(worn);
                    Assert.Equal(worn.Length, worn.Select(g => g.Slot).Distinct().Count());
                    Assert.All(worn, g => Assert.True(g.Level <= Math.Min(duel, best) && RunGear.FitsSchool(g, school) && RunGear.IsReal(g), $"{g.Id} {g.Level} for {school} {duel} {best}"));
                    if (Math.Min(duel, best) >= 30) Assert.True(worn.Length == RunGear.Slots.Count && worn.All(g => g.Level > Math.Min(duel, best) - 20), $"{school} {duel} {best}: {string.Join(",", worn.Select(g => g.Slot + g.Level))}");
                    kinds.UnionWith(ids);
                }
        Assert.True(kinds.Count > 60, $"{kinds.Count} pieces");                                     // another seed, another set
        Assert.Empty(DuelSetup.ComputerGear(run, "fire", 100, 0, 1));
    }

    [Fact]
    public void Computers_wear_gear_only_with_the_option_and_nothing_else_of_the_plan_changes()
    {
        var gear = new DuelGear(RunPack, new[] { Fifty }, 50);
        var off = DuelSetup.PlanFor(Pack, Choices(gear, 100, size: 3));
        var on = DuelSetup.PlanFor(Pack, Choices(gear, 100, size: 3, rules: new GameRules { ComputerGear = true }));
        Assert.All(off.SideA.Skip(1).Concat(off.SideB), s => Assert.Null(s.GearIds));
        var computers = on.SideA.Skip(1).Concat(on.SideB).ToArray();
        Assert.All(computers, s => Assert.True(s.GearIds!.Select(RunPack.GearById).All(g => g.Level <= 50)));
        Assert.True(computers.Select(s => string.Join(",", s.GearIds!)).Distinct().Count() > 1);
        Assert.Equal(off.SideB, on.SideB.Select(s => s with { GearIds = null }));
        var none = DuelSetup.PlanFor(Pack, Choices(gear with { BestFound = 0 }, 100, size: 3, rules: new GameRules { ComputerGear = true }));
        Assert.All(none.SideB, s => Assert.Null(s.GearIds));                                        // nothing found: nothing for them
    }

    [Fact]
    public void The_best_level_found_is_that_of_a_piece_the_game_still_has()
    {
        Player Who(params string[] found) => new("Tester", DateTime.UnixEpoch, Array.Empty<DuelRecord>()) { GearFound = found, GearSets = new[] { Fifty, Set("fire", 100, ("hat", "t.hat100")) } };
        Assert.Equal(50, DuelGear.Of(Who("t.hat50", "gone.180"), RunPack).BestFound);
        Assert.Equal(0, DuelGear.Of(Who(), RunPack).BestFound);
        Assert.Equal(new[] { 1, 0 }, DuelGear.Of(Who("t.hat50"), RunPack).Sets.Select(s => s.BySlot.Count));     // what was not found is in no set
    }

    // ---- replays ----

    [Fact]
    public void A_saved_duel_plays_back_with_the_gear_although_the_game_does_not_have_it_any_more()
    {
        using var live = DuelSession.Start(Pack, Choices(Gear(Fifty)));
        var played = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 3).Run(TimeSpan.FromSeconds(40), played.Add);
        string path = new ReplayBook(_folder).Save(live.Record("Geared", "0.8.4.4"));
        var replay = Replay.Load(Pack, path, out string? why);                                      // Pack: without the pieces
        Assert.True(replay is not null, why);
        using var again = replay.Play(Pack);
        Assert.Equal(StateOf(live).TeamA[0].MaxHealth, StateOf(again).TeamA[0].MaxHealth);
        var seen = new List<DuelStep>();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(40) && seen.LastOrDefault() is not DuelStep.DuelOver)
            if (again.TryTake() is { } s) { seen.Add(s); again.Finished(s); } else Thread.Sleep(1);
        static string[] Story(IEnumerable<DuelStep> steps) => steps.Where(s => s is not DuelStep.ChoosePrompt).Select(s => s.GetType().Name + string.Join(' ', s.After.Wizards.Select(w => w.Health))).ToArray();
        Assert.Equal(Story(played), Story(seen));

        // Control: without the pieces in the file it is refused, not a crash.
        (replay with { Gear = null }).Save(path);
        Assert.Null(Replay.Load(Pack, path, out why));
        Assert.NotNull(why);
        Assert.Null(live.Record("x", "y").Gear is null ? "no gear" : null);
    }

    // ---- tournaments ----

    private static readonly IReadOnlyList<(int, string, IReadOnlyList<WizardChoice>)> Me = new[] { (0, "Hosty", (IReadOnlyList<WizardChoice>)new[] { new WizardChoice("fire"), new WizardChoice("ice"), new WizardChoice("storm") }) };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_tournament_keeps_the_gear_it_began_with_for_every_life(bool team)
    {
        var rules = new TournamentRules { Lives = 3, TeamSize = team ? 2 : 1 };
        var t = team
            ? new Tournament(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Easy, new[] { new Tournament.Team(null, Me) }, 2, 9)
            : new Tournament(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Easy, Me, 2, 9);
        var sets = new Dictionary<int, IReadOnlyList<GearSet>> { [0] = new[] { Fifty, Set("ice", 50, ("hat", "t.icehat50")) } };
        Assert.True(t.WearGear(new GameRules { ComputerGear = true }, RunPack, 50, sets));
        var worn = new List<string?>();
        var computers = new Dictionary<string, HashSet<string>>();
        while (!t.State.IsOver)
            foreach (var duel in t.NextRound())
            {
                int mine = duel.Plan.SideA.Any(s => s.Person is not null) ? 0 : 1;
                foreach (var seat in duel.Plan.SideA.Concat(duel.Plan.SideB))
                    if (seat.Person is not null) worn.Add(seat.GearIds is { } ids ? $"{seat.School}:{string.Join(",", ids)}" : seat.School);
                    else (computers.TryGetValue(seat.Called + seat.School, out var known) ? known : computers[seat.Called + seat.School] = new()).Add(string.Join(",", seat.GearIds!));
                Tournament.Fight(t.Pack, duel.Plan with { SideA = duel.Plan.SideA.Select(s => s with { Person = null }).ToArray(), SideB = duel.Plan.SideB.Select(s => s with { Person = null }).ToArray() });
                t.Report(duel.Match, 1 - mine);                                                     // I lose each one: the next life comes
            }
        Assert.Equal(new[] { "fire:t.hat50,t.wand50", "ice:t.icehat50", "storm" }, worn);
        Assert.All(computers.Values, c => Assert.Single(c));                                        // the same in every round
        Assert.False(new Tournament(Pack, new TournamentRules(), DuelFormat.PvPAlternating, 50, Difficulty.Easy, Me, 2, 9).WearGear(new GameRules { Gear = false }, RunPack, 50, sets));
    }

    [Fact]
    public void A_tournament_alone_gives_its_duel_the_gear_the_player_had_at_the_start()
    {
        using var host = HostLobby.Alone(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 1, PlayerSchool = "fire" }, out _)!;
        host.WearGear(Gear(Fifty));
        host.SetTournament(new TournamentRules());
        host.PickWizards(new[] { new WizardChoice("fire") });
        Assert.Null(host.StartTournament(4));
        host.WearGear(Gear(Set("fire", 50, ("hat", "t.hat50"))));                                   // changed on the gearset page between two rounds: for the next tournament
        Assert.Null(host.NextRound());
        LobbyEvent.DuelStarted? started = null;
        while (host.TryTake() is { } e) started = e as LobbyEvent.DuelStarted ?? started;
        Assert.Equal(new[] { "t.hat50", "t.wand50" }, started!.Plan.At(started.Own).GearIds);
        started.Session.Flee();
    }
}
