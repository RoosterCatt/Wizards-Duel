using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>The 16 badges for boss fights and career mode (user, 2026-12-29). Each test names its control.</summary>
public sealed class BossCareerBadgeTests : IDisposable
{
    private static readonly ContentPack Pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-bosscareer-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static DuelRecord Boss(string school = "fire", bool challenge = false, int down = 1, DuelResult result = DuelResult.Won) => new()
    {
        School = school, Result = result, SideSize = 4, Level = 150, Opponent = OpponentKind.Hard, BadgeRules = 1, Against = BossFights.Schools.ToArray(), BossChallenge = challenge, TimesDown = down, DamageTaken = 50,
    };

    private static string[] Earned(Player p, string kind) => Badges.EarnedBy(p).Select(b => b.Id).Where(i => i.StartsWith(kind + ".", StringComparison.Ordinal)).Order().ToArray();
    private static string[] OfBosses(params DuelRecord[] duels) => Earned(new Player("Sam", DateTime.UtcNow, duels), "boss");
    private static string[] OfCareer(params string[] deeds) => Earned(new Player("Sam", DateTime.UtcNow, Array.Empty<DuelRecord>()) { CareerDeeds = deeds }, "career");
    private static string[] Clear(params string[] places) => places.Select(CareerDeeds.Cleared).ToArray();

    [Fact]
    public void There_are_sixteen_and_two_unlock_an_edge()
    {
        var all = Badges.All.Where(b => b.Id.StartsWith("boss.", StringComparison.Ordinal) || b.Id.StartsWith("career.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[]
        {
            "Eight Is Plenty", "Complaint Department", "Rule Benders Beware", "Still Standing", "Substitute Teacher", "Cheaters Never Prosper", "Off the Page", "Slightly Less Dead", "Untangled",
            "Kitchen Inspector", "Squeak Silencer", "Cover to Cover", "Scenic Route", "No Page Unturned", "Nosy Neighbor", "Fashionably Late",
        }, all.Select(b => b.Name));
        Assert.Equal(new[] { ("boss.challenge10", "look.boss"), ("career.arc.5", "look.career") }, all.Where(b => b.Look is not null).Select(b => (b.Id, b.Look!)));
        Assert.All(all, b => Assert.True(b.Look is null || Badges.FindLook(b.Look) is not null));
    }

    [Fact]
    public void Boss_fights_won_count_and_only_those()
    {
        Assert.Equal(new[] { "boss.win" }, OfBosses(Boss()));
        Assert.Empty(OfBosses(Boss(result: DuelResult.Lost), Boss() with { BossCheatsOff = true }, Boss() with { ManaOff = true }));
        Assert.Empty(OfBosses(Boss() with { Against = Schools }));                                      // CONTROL: another big duel
        Assert.DoesNotContain("boss.win10", OfBosses(Enumerable.Repeat(Boss(), 9).ToArray()));
        Assert.Contains("boss.win10", OfBosses(Enumerable.Repeat(Boss(), 10).ToArray()));
        Assert.DoesNotContain("boss.schools", OfBosses(Schools.Skip(1).Select(s => Boss(s)).ToArray()));
        Assert.Contains("boss.schools", OfBosses(Schools.Select(s => Boss(s)).ToArray()));
    }

    [Fact]
    public void Challenge_wins_have_badges_of_their_own()
    {
        Assert.Equal(new[] { "boss.challenge", "boss.win" }, OfBosses(Boss(challenge: true)));
        Assert.Equal(new[] { "boss.challenge", "boss.standing", "boss.win" }, OfBosses(Boss(challenge: true, down: 0)));
        Assert.DoesNotContain("boss.standing", OfBosses(Boss(down: 0), Boss(challenge: true)));         // CONTROL: standing in one fight, Challenge in the other
        Assert.DoesNotContain("boss.challenge10", OfBosses(Enumerable.Repeat(Boss(challenge: true), 9).Append(Boss()).ToArray()));
        Assert.Contains("boss.challenge10", OfBosses(Enumerable.Repeat(Boss(challenge: true), 10).ToArray()));
    }

    [Theory, InlineData(BossMode.Standard), InlineData(BossMode.Challenge)]
    public void The_record_of_a_boss_fight_says_how_hard_it_was(BossMode mode)
    {
        var plan = BossFights.PlanFor(Pack, new BossChoices { School = "fire", Mode = mode, Seed = 5 });
        using var s = DuelSession.Start(Pack, new BossChoices { School = "fire", Mode = mode, Seed = 5 });
        var tally = new DuelTally(plan, new Seat(0, 0));
        tally.Add(new DuelStep.DuelOver(0, 5, false) { Before = s.View, After = s.View });
        var record = tally.Finished!;
        Assert.Equal(mode == BossMode.Challenge, record.BossChallenge);
        Assert.Contains("boss.win", OfBosses(record));
        Assert.Equal(mode == BossMode.Challenge, OfBosses(record).Contains("boss.challenge"));
    }

    [Fact]
    public void Places_and_people_of_career_mode_earn_theirs()
    {
        var all = CareerMap.All.Where(p => p.Kind != PlaceKind.Square).Select(p => p.Id).ToArray();
        Assert.Equal(17, all.Length);
        Assert.Empty(OfCareer());
        Assert.Equal(new[] { "career.first" }, OfCareer(Clear(all[0])));
        for (int arc = 1; arc <= 5; arc++) Assert.Equal(new[] { $"career.arc.{arc}", "career.first" }, OfCareer(Clear($"arc-{arc}")));
        string[] skipped = { "rusty-fairground", "teapot-terrace", "hand-me-down-market" };
        Assert.Contains("career.scenic", OfCareer(Clear(skipped)));
        Assert.DoesNotContain("career.scenic", OfCareer(Clear(skipped[..2])));
        Assert.Contains("career.all", OfCareer(Clear(all)));
        Assert.DoesNotContain("career.all", OfCareer(Clear(all[1..])));
        Assert.Equal(new[] { "career.found" }, OfCareer(Enumerable.Range(1, 5).Select(CareerDeeds.Found).ToArray()));
        Assert.Empty(OfCareer(Enumerable.Range(1, 4).Select(CareerDeeds.Found).ToArray()));
        Assert.Equal(new[] { "career.late" }, OfCareer(CareerDeeds.Late));
    }

    private static Career New(params string[] cleared) =>
        cleared.Aggregate(Career.New(Guid.NewGuid(), 7, "fire", Pack), (c, p) => c.With(p, PlaceState.New with { Level = 1, Cleared = true, Visit = 1 }));

    [Fact]
    public void Deeds_of_all_careers_add_up_and_stay_when_a_career_is_deleted()
    {
        var (players, careers) = (new PlayerStore(_folder), new CareerStore(_folder));
        var me = players.SignIn("Sam", out _)!;
        Assert.True(careers.Save("Sam", 1, New("arc-1") with { Found = new[] { 1, 2 } }));
        Assert.True(careers.Save("Sam", 3, New("arc-2") with { Found = new[] { 3, 4, 5 }, WonLate = true }));
        Assert.True(careers.Save("Sam", 4, New("arc-3") is var soft ? soft with { Wizard = soft.Wizard with { CheatsOff = true } } : soft));
        Assert.True(careers.Save("Sam", 5, New("arc-4") with { ClearedEasy = new[] { "arc-4" } }));
        me = CareerGear.RecordFound(players, me, careers);
        string[] mine = { "career.arc.1", "career.arc.2", "career.first", "career.found", "career.late" };
        Assert.Equal(mine, Earned(me, "career"));                                    // CONTROL: neither arc 3 nor arc 4, both without Boss cheats
        foreach (string file in Directory.GetFiles(_folder, "career-*")) File.Delete(file);
        me = CareerGear.RecordFound(players, players.Find("Sam")!, careers);
        Assert.Equal(mine, Earned(me, "career"));
    }

    [Fact]
    public void An_island_cleared_without_Boss_cheats_is_open_but_counts_for_no_badge()
    {
        foreach (bool off in new[] { true, false })
        {
            var world = Career.New(Guid.NewGuid(), 7, "fire", Pack);
            var mine = CareerRules.Enter(world, CareerMap.All.First(p => p.Kind != PlaceKind.Square && CareerMap.IsOpen(world, p.Id)).Id);
            var host = mine with { Wizard = mine.Wizard with { CheatsOff = off } };
            var fight = CareerDuels.Fight(host, new[] { new CoopPlayer(mine.Wizard, "Sam") }, mine.At, CareerFightKind.Boss, 0, Pack);
            var after = CareerRules.After(mine, fight, true, null, null, Pack).Career;
            Assert.True(after.IsCleared(mine.At));
            Assert.Equal(off, !CareerDeeds.Of(after).Any());
        }
    }
}
