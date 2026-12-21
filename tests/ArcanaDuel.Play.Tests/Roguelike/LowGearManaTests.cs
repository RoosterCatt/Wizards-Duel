using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// N-q47 (user 2026-12-20, "Add the mana"): the pool pieces of levels 5 to 50 whose source pick has mana carry it (tools/add-gear-mana.py). The three numbers
/// below were read by hand in docs/research/wizbuilder-scratch/wb_raw_picks.json; the health is the piece's own as it was (47 and 49 are not the picks' 30 and 85:
/// the progression of 0.8.4.2 changed those), so nothing but the mana moves.
/// </summary>
public class LowGearManaTests
{
    private static readonly ContentPack Real = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
    private static readonly Gear[] Low = Real.Gear.Where(g => g.Id.StartsWith("custom.gear.", StringComparison.Ordinal) && g.Level <= 50).ToArray();

    [Fact]
    public void The_191_pieces_with_mana_in_the_source_have_it_and_no_other_piece_up_to_level_50()
    {
        var with = Low.Where(g => g.MaxMana != 0).ToArray();
        Assert.Equal(191, with.Length);
        Assert.Equal(1289, Low.Length);                                   // control: the other 1,098 pieces of these levels are still there, without mana (one is the plain deck, N-q51)
        Assert.All(with, g => Assert.Contains(g.Slot, new[] { "athame", "ring" }));
        Assert.Equal((10, 200), (with.Min(g => g.MaxMana), with.Max(g => g.MaxMana)));
    }

    [Theory]
    [InlineData("custom.gear.universal-athame-c-l10", 80, 47)]          // Shortblade of the Quick: mana 80
    [InlineData("custom.gear.universal-athame-c-l15", 10, 49)]          // Keen-edged Dirk: mana 10
    [InlineData("custom.gear.universal-athame-d-l40", 200, 300)]        // Queen's Guard Artavus: mana 200
    public void A_piece_has_the_mana_of_its_pick_and_its_health_as_before(string id, int mana, int health)
    {
        var g = Real.Gear.Single(x => x.Id == id);
        Assert.Equal((mana, health), (g.MaxMana, g.MaxHealth));
    }

    [Fact]
    public void A_wizard_in_such_a_piece_has_that_much_more_mana()
    {
        var bare = new CharacterBuild("W", "fire") { BaseMaxHealth = 1000, BaseMana = 120 }.Build();
        var worn = new CharacterBuild("W", "fire") { BaseMaxHealth = 1000, BaseMana = 120, Gear = [Real.Gear.Single(x => x.Id == "custom.gear.universal-athame-d-l40")] }.Build();
        Assert.Equal((120, 320), (bare.MaxMana, worn.MaxMana));
    }
}
