using System.Windows.Controls;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Update 0.8.4.1, items 4 and 4a: the badges page says which duels count and shows the damage and healing ladders with the rarity of
/// their trims.</summary>
public sealed class BadgesPageRulesTests
{
    [Fact]
    public void The_badges_page_says_which_duels_count_and_shows_damage_and_healing_with_their_trims()
    {
        Sta.Run(() =>
        {
            var duels = new[]
            {
                new DuelRecord { School = "fire", Result = DuelResult.Won, SideSize = 1, Opponent = OpponentKind.Hard, BadgeRules = 1, DamageDealt = 90_000, BiggestHit = 12_345, Healing = 80_000, BiggestHeal = 2_500 },
                new DuelRecord { School = "fire", Result = DuelResult.Won, SideSize = 1, Opponent = OpponentKind.Gentle, BadgeRules = 1, DamageDealt = 500_000, BiggestHit = 500_000 },
            };
            var page = new BadgesPage(new Player("RoosterCat", DateTime.UtcNow, duels), (p, b, l) => p);
            page.Measure(new System.Windows.Size(1600, 900));          // the scroller's content joins the tree once laid out
            page.Arrange(new System.Windows.Rect(0, 0, 1600, 900));
            page.UpdateLayout();
            var texts = Sta.Words(page).ToArray();

            Assert.Contains(BadgesPage.BadgeRulesText, texts);
            Assert.Contains(ArcanaDuel.Art.NewLook.On ? "biggest hit: 12,345" : "Damage (biggest hit: 12,345)", texts);        // the Gentle duel's 500,000 does not count
            Assert.Contains(ArcanaDuel.Art.NewLook.On ? "biggest heal: 2,500" : "Healing (biggest heal: 2,500)", texts);
            Assert.Contains("Unlocks the ember edge, a common trim, for every school.", texts);
            Assert.Contains("Unlocks the inferno edge, a rare trim, for every school.", texts);
            Assert.Contains("Unlocks the blaze edge, an uncommon trim, for every school.", texts);
            foreach (var badge in Badges.All) Assert.Contains(badge.Name, texts);
        });
    }
}
