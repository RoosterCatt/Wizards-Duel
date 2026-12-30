using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play;

/// <summary>[0.8.4.4, task 6.4] The gear of the player at this computer, for a duel or a lobby.</summary>
/// <param name="RunPack">The run pack of this computer: its pieces are the ones that are worn, and computer wizards draw from its pools.</param>
/// <param name="Sets">The player's sets (<see cref="GearSets.Own"/>).</param>
/// <param name="BestFound">The best level of a piece the player has found; 0 = none. No computer wizard wears more.</param>
public sealed record DuelGear(ContentPack RunPack, IReadOnlyList<GearSet> Sets, int BestFound)
{
    public static DuelGear Of(Player player, ContentPack runPack)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(runPack);
        var found = player.GearFound.ToHashSet();
        return new DuelGear(runPack, GearSets.Own(player), runPack.Gear.Where(g => RunGear.IsReal(g) && (player.AllOpen || found.Contains(g.Id))).Select(g => g.Level).DefaultIfEmpty(0).Max());
    }
}
