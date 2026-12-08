using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>Badges and plate trims (user, 2026-12-05, items 15 and 15a): worked out from the duels, worn one at a time, kept in the player's file
/// and carried into a duel for everybody to see.</summary>
public sealed class BadgeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-badges-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static DuelRecord Duel(string school, DuelResult result, int hit = 100) =>
        new() { School = school, Result = result, SideSize = 1, BiggestHit = hit, DamageTaken = 50 };

    private static Player With(params DuelRecord[] duels) => new("RoosterCat", DateTime.UtcNow, duels);

    [Fact]
    public void A_streak_counts_wins_in_a_row_with_one_school_and_a_loss_with_it_starts_again()
    {
        // 4 death wins, a fire loss between (another school: does not break it), a 5th death win: 5 in a row. Then a death loss and 3 wins.
        var duels = Enumerable.Repeat(Duel("death", DuelResult.Won), 4).Append(Duel("fire", DuelResult.Lost)).Append(Duel("death", DuelResult.Won))
            .Append(Duel("death", DuelResult.Lost)).Concat(Enumerable.Repeat(Duel("death", DuelResult.Won), 3)).ToArray();
        var player = With(duels);
        Assert.Equal(5, Badges.BestStreak(player, "death"));
        var earned = Badges.EarnedBy(player).Select(b => b.Id).ToArray();
        Assert.Contains("streak.death.5", earned);
        Assert.DoesNotContain("streak.death.25", earned);
        Assert.Contains("rank.1", earned);              // 8 wins
        Assert.DoesNotContain("rank.10", earned);
        // Control: four in a row is not five.
        Assert.DoesNotContain("streak.death.5", Badges.EarnedBy(With(duels[..4])).Select(b => b.Id));
    }

    [Fact]
    public void A_badge_unlocks_its_trim_for_its_school_only()
    {
        var player = With(Enumerable.Repeat(Duel("storm", DuelResult.Won), 100).ToArray());
        Assert.Contains(Badges.LooksFor(player, "storm"), l => l.Id == "look.storm");
        Assert.DoesNotContain(Badges.LooksFor(player, "fire"), l => l.Id == "look.storm");
        Assert.Contains(Badges.LooksFor(player, "fire"), l => l.Id == "look.gold");     // 100 wins: Ring Knight, for every school
        Assert.Empty(Badges.LooksFor(With(Duel("storm", DuelResult.Won)), "storm"));
    }

    [Fact]
    public void The_worn_badge_and_trims_are_kept_and_one_not_earned_is_not_worn()
    {
        var store = new PlayerStore(_folder);
        var player = store.SignIn("RoosterCat", out _)!;
        player = store.Add(player, Duel("ice", DuelResult.Won), out _);
        player = store.Dress(player, "rank.1", new Dictionary<string, string> { ["ice"] = "look.gold" }, out bool saved);
        Assert.True(saved);
        var again = store.Find("RoosterCat")!;
        Assert.Equal("rank.1", again.Badge);
        Assert.Equal("Ring Rookie", Badges.Worn(again)!.Name);
        Assert.Null(Badges.WornLook(again, "ice"));                       // the gold edge needs 100 wins
        Assert.Null(Badges.Worn(again with { Badge = "rank.500" }));
        Assert.Single(again.Duels);
    }

    [Fact]
    public void The_badge_and_trim_go_into_the_duel_for_the_player_only()
    {
        var plan = DuelSetup.PlanFor(SampleContent.StarterPack, new DuelChoices
        {
            Seed = 3, SideSize = 2, PlayerSchool = "ice", PlayerBadge = "Ring Rookie", PlayerLooks = new Dictionary<string, string> { ["ice"] = "look.gold", ["fire"] = "look.fire" },
        });
        Assert.Equal(("Ring Rookie", "look.gold"), (plan.SideA[0].Badge, plan.SideA[0].Look));
        Assert.Null(plan.SideA[1].Badge);
        Assert.Null(plan.SideB[0].Look);
        using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 3, PlayerSchool = "ice", PlayerBadge = "Ring Rookie" });
        Assert.Equal("Ring Rookie", session.View.Player.Badge);
        Assert.All(session.View.Wizards.Where(w => !w.IsPlayer), w => Assert.Null(w.Badge));
    }
}
