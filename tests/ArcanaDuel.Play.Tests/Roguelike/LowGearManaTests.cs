using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// N-q47 (user 2026-12-20, "Add the mana"): the pool pieces of levels 5 to 50 whose source pick has mana carry it (tools/add-gear-mana.py). The three numbers
/// below were read by hand in docs/research/wizbuilder-scratch/wb_raw_picks.json; the health is the piece's own as it was (47 and 49 are not the picks' 30 and 85:
/// the progression of 0.8.4.2 changed those). Since 2026-12-22 the numbers climb steadily with the level (tools/steady-gear), so they are no longer the picks' own; which pieces have mana did not change.
/// </summary>
public class LowGearManaTests
{
    private static readonly ContentPack Real = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
    private static readonly Gear[] Low = Real.Gear.Where(g => g.Id.StartsWith("custom.gear.", StringComparison.Ordinal) && g.Level <= 50).ToArray();

    [Fact]
    public void The_191_pieces_with_mana_in_the_source_have_it_and_123_more_up_to_level_50()
    {
        var with = Low.Where(g => g.MaxMana != 0).ToArray();
        // The source has it on 191 athames and rings; since the mana of the best gear climbs with every level (user, 2026-12-22) 123 more pieces have some.
        Assert.Equal(191 + 123, with.Length);
        Assert.Equal(1289, Low.Length);                                   // control: the other pieces of these levels are still there, without mana (one is the plain deck, N-q51)
        Assert.All(with, g => Assert.Contains(g.Slot, new[] { "amulet", "athame", "boots", "hat", "ring", "robe" }));
        Assert.Equal((3, 187), (with.Min(g => g.MaxMana), with.Max(g => g.MaxMana)));
    }

    [Theory]
    [InlineData("custom.gear.universal-athame-c-l10", 24, 46)]          // Shortblade of the Quick: the pick has 80
    [InlineData("custom.gear.universal-athame-c-l15", 3, 49)]           // Keen-edged Dirk: 10
    [InlineData("custom.gear.universal-athame-d-l40", 127, 199)]        // Queen's Guard Artavus: 200
    public void A_piece_has_its_steady_mana_and_health(string id, int mana, int health)
    {
        var g = Real.Gear.Single(x => x.Id == id);
        Assert.Equal((mana, health), (g.MaxMana, g.MaxHealth));
    }

    [Fact]
    public void A_wizard_in_such_a_piece_has_that_much_more_mana()
    {
        var bare = new CharacterBuild("W", "fire") { BaseMaxHealth = 1000, BaseMana = 120 }.Build();
        var worn = new CharacterBuild("W", "fire") { BaseMaxHealth = 1000, BaseMana = 120, Gear = [Real.Gear.Single(x => x.Id == "custom.gear.universal-athame-d-l40")] }.Build();
        Assert.Equal((120, 247), (bare.MaxMana, worn.MaxMana));
    }
}
