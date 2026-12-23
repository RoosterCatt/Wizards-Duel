using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[user 2026-12-22, after the playtest] A miniboss fight has ONE miniboss whatever the party ("three mini bosses, one's level 43"), and the computer wizards of a PvP fight wear gear like the
/// players': up to two pieces more or fewer than the player across from them (user 2026-12-23), of the same slots first, level and kind, for their own school. Alone and with others.</summary>
public sealed class RivalsAndMinibossTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly string[] Schools = { "fire", "ice", "storm", "life" };
    private static readonly string[] Worn = { "gear.scuffed-frost-cap", "gear.grand-plain-stick" };

    private static Run RunOf(string school, int level, int seed = 77, string[]? worn = null) => Fx.RunOf(school, level, health: 400, seed: seed, arc: 1) with { GearWorn = worn ?? Array.Empty<string>() };
    private static CoopPlayer[] Party(int players, int level, int seed = 77) => Schools.Take(players).Select((s, i) => new CoopPlayer(RunOf(s, level, seed), "P" + i)).ToArray();

    // ---- one miniboss ----

    [Theory]
    [InlineData(1, 12)]
    [InlineData(3, 16)]      // the fight of the playtest: three minibosses, one of them level 43
    [InlineData(4, 16)]
    [InlineData(2, 30)]
    [InlineData(4, 43)]
    public void A_miniboss_fight_has_one_miniboss_and_the_rest_are_normal_enemies(int players, int level)
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var party = Party(players, level, seed);
            var solo = RunDuels.ForMystery(party[0].Run, Fx.Node(level, EventKind.Mystery, 7), Pack, new MysteryOutcome(MysteryKind.Miniboss));
            var mark = RunCoop.CoopForMystery(party, Fx.Node(level, EventKind.Mystery, 7), Pack, new MysteryOutcome(MysteryKind.Miniboss));
            var dungeon = RunCoop.CoopDungeonFight(party, Fx.Node(level, EventKind.Dungeon, 8), Pack, 2);
            foreach (var fight in new[] { mark, dungeon })
            {
                Assert.Equal(players, fight.Plan.SideB.Count);                                    // as many enemies as before
                Assert.Equal(new RoguelikeKind?[] { RoguelikeKind.Miniboss }.Concat(Enumerable.Repeat<RoguelikeKind?>(RoguelikeKind.Regular, players - 1)), RunFoes.Foes(fight, Pack).Select(f => f.Kind));
                Assert.All(fight.EnemyElite, Assert.False);
            }
            Assert.Equal(solo.Plan.SideB[0].Character, mark.Plan.SideB[0].Character);             // the one a lone player meets
        }
    }

    // ---- gear of the computer wizards in PvP ----

    private static IEnumerable<(string Name, RunDuelPlan Fight)> PvP(CoopPlayer[] party, int level)
    {
        var node = Fx.Node(level, EventKind.PvPDuel, 6);
        var mark = Fx.Node(level, EventKind.Mystery, 7);
        var wizard = new MysteryOutcome(MysteryKind.PvP) { WizardLevel = level + 2 };
        yield return ("node", RunCoop.CoopDuel(party, node, Pack));
        yield return ("question mark", RunCoop.CoopForMystery(party, mark, Pack, wizard));
        if (party.Length > 1) yield break;
        yield return ("node alone", RunDuels.Duel(party[0].Run, node, Pack));
        yield return ("question mark alone", RunDuels.ForMystery(party[0].Run, mark, Pack, wizard));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void A_computer_wizard_in_PvP_wears_about_what_the_player_across_wears(int players)
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            // Everybody wears something else: a full set of level 30, two pieces, nothing.
            var party = Party(players, 40, seed);
            party[0] = party[0] with { Run = party[0].Run with { GearWorn = RunGear.Slots.Select(slot => Pack.Gear.Where(g => g.Slot == slot && RunGear.IsReal(g) && g.Level <= 30 && RunGear.FitsSchool(g, "fire")).MaxBy(g => g.Level)!.Id).ToArray() } };
            if (players > 1) party[1] = party[1] with { Run = party[1].Run with { GearWorn = Worn } };
            foreach (var (name, fight) in PvP(party, 40))
                for (int i = 0; i < players; i++)
                {
                    var mine = RunGear.Worn(party[i].Run, Pack);
                    var seat = fight.Plan.SideB[i];
                    var theirs = (seat.GearIds ?? Array.Empty<string>()).Select(Pack.GearById).ToArray();
                    Assert.InRange(theirs.Length, Math.Max(0, mine.Count - 2), Math.Min(8, mine.Count + 2));
                    Assert.Equal(theirs.Length, theirs.Select(g => g.Slot).Distinct().Count());
                    int shared = theirs.Count(g => mine.Any(m => m.Slot == g.Slot));
                    Assert.Equal(Math.Min(theirs.Length, mine.Count), shared);                    // the slots the player wears come first
                    foreach (var piece in theirs)
                    {
                        // Like the player's piece there; one in a slot the player leaves empty is like another piece of theirs, or of the player's level if there is none.
                        int level = mine.FirstOrDefault(g => g.Slot == piece.Slot)?.Level ?? (mine.Count > 0 ? mine.Max(g => g.Level) : party[i].Run.Level);
                        Assert.True(RunGear.FitsSchool(piece, seat.School!), $"{name}: {piece.Id} is not for {seat.School}");
                        Assert.True(piece.Level <= level && (level - piece.Level <= 15 || mine.All(g => g.Slot != piece.Slot)), $"{name}: {piece.Id} of level {piece.Level} against one of {level}");
                    }
                }
        }
    }

    /// <summary>[user 2026-12-23] "If the player has all 8, they are likely to have 6 to 8. If the player only has 4 pieces, it can be anywhere from like 2 to 6": every number in the range comes up, about as often.</summary>
    [Theory]
    [InlineData(0, 0, 2)]
    [InlineData(1, 0, 3)]
    [InlineData(2, 0, 4)]
    [InlineData(4, 2, 6)]
    [InlineData(6, 4, 8)]
    [InlineData(7, 5, 8)]
    [InlineData(8, 6, 8)]
    public void The_number_of_pieces_varies_round_the_players(int mine, int fewest, int most)
    {
        var worn = RunGear.Slots.Take(mine).Select(slot => Pack.Gear.Where(g => g.Slot == slot && RunGear.IsReal(g) && g.Level <= 30 && RunGear.FitsSchool(g, "ice")).MaxBy(g => g.Level)!.Id).ToArray();
        const int Fights = 400;
        var counts = Enumerable.Range(1, Fights).Select(s => RunDuels.Duel(RunOf("ice", 47, s, worn), Fx.Node(40, EventKind.PvPDuel, 6), Pack).Plan.SideB[0].GearIds?.Count ?? 0)
            .GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(Enumerable.Range(fewest, most - fewest + 1), counts.Keys.Order());
        int even = Fights / (most - fewest + 1);
        Assert.All(counts.Values, n => Assert.InRange(n, even * 0.6, even * 1.4));
    }

    [Fact]
    public void The_same_node_gives_the_same_gear_and_only_the_gear_is_new()
    {
        var node = Fx.Node(40, EventKind.PvPDuel, 6);
        RunDuelPlan Fight(int seed, string[] worn) => RunDuels.Duel(RunOf("ice", 47, seed, worn), node, Pack);
        Assert.Equal(Fight(5, Worn).Plan.SideB[0].GearIds, Fight(5, Worn).Plan.SideB[0].GearIds);
        Assert.True(Enumerable.Range(1, 12).Select(s => string.Join(",", Fight(s, Worn).Plan.SideB[0].GearIds ?? Array.Empty<string>())).Distinct().Count() > 1);

        int seed = Enumerable.Range(1, 40).First(s => Fight(s, Worn).Plan.SideB[0].GearIds is { Count: > 0 } && Fight(s, Array.Empty<string>()).Plan.SideB[0].GearIds is null);
        var (with, without) = (Fight(seed, Worn).Plan, Fight(seed, Array.Empty<string>()).Plan);
        Assert.Equal(without.Seed, with.Seed);
        Assert.Equal((without.SideB[0].School, without.SideB[0].Level, without.SideB[0].Deck!.Id), (with.SideB[0].School, with.SideB[0].Level, with.SideB[0].Deck!.Id));

        // It counts in the duel: the numbers of the wizard are its level's and the gear's.
        var built = DuelSetup.Build(Pack, with, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamB[0];
        var bare = DuelSetup.Build(Pack, without, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamB[0];
        Assert.Equal(bare.MaxHealth + with.SideB[0].GearIds!.Sum(id => Pack.GearById(id).MaxHealth), built.MaxHealth);
    }

    /// <summary>Somebody in the plain pieces for every school (the set a floor starts with) does not meet a wizard in the better ones of a school.</summary>
    [Fact]
    public void The_pieces_are_of_the_same_kind()
    {
        var pack = RunPools.Apply(Pack with { }, RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!);
        for (int seed = 1; seed <= 10; seed++)
            for (int floor = 2; floor <= 5; floor++)
            {
                var run = Runs.New(seed, "storm", floor, pack);
                var mine = RunGear.Worn(run, pack);
                var theirs = RunDuels.Duel(run, Fx.Node(run.Level, EventKind.PvPDuel, 6), pack).Plan.SideB[0].GearIds!.Select(pack.GearById).ToArray();
                Assert.InRange(theirs.Length, 6, 8);
                Assert.All(theirs, g =>
                {
                    Assert.Equal((false, GearTier.Common), (g.SchoolOnly, g.Tier));
                    Assert.InRange(mine.Single(m => m.Slot == g.Slot).Level - g.Level, 0, 9);
                });
            }
    }

    [Fact]
    public void Enemies_and_teammates_of_the_other_fights_wear_nothing()
    {
        var party = new[] { new CoopPlayer(RunOf("fire", 40, worn: new[] { "gear.grand-plain-stick" }), "A"), new CoopPlayer(RunOf("ice", 40, worn: Worn), "B") };
        var mark = Fx.Node(40, EventKind.Mystery, 7);
        foreach (var fight in new[]
                 {
                     RunCoop.CoopDuel(party, Fx.Node(40, EventKind.Duel, 5), Pack),
                     RunCoop.CoopForMystery(party, mark, Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 4 }),
                     RunCoop.CoopForMystery(party, mark, Pack, new MysteryOutcome(MysteryKind.Miniboss)),
                 })
            Assert.All(fight.Plan.SideA.Skip(2).Concat(fight.Plan.SideB), s => Assert.Null(s.GearIds));
    }
}
