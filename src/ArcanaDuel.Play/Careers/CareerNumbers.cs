using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

public enum CareerHealing { Both, Totems, Wisps, None }

/// <summary>[user 2026-12-23: "a whole career tab in the website where all of this stuff can be edited"] The numbers of career mode, from <c>career</c> in the website's pool file. In a world with friends the
/// host's count for everybody. A number that is missing or out of its range is <see cref="BuiltIn"/>'s.</summary>
/// <param name="OtherSchoolShare">Percent of the enemies of a school island that are of another school.</param>
/// <param name="EliteShare">Percent of the enemies that are elites.</param>
/// <param name="GearDrop">Percent of won path fights that drop a piece of gear.</param>
/// <param name="CardDrop">Percent of won path fights that drop a spell card.</param>
/// <param name="TotemUses">How often each wizard may use one totem before it goes back to Inkwell Square.</param>
/// <param name="WispPercent">How much of the most health or mana one wisp gives.</param>
public sealed record CareerNumbers(int OtherSchoolShare, int EliteShare, int GearDrop, int CardDrop, CareerHealing Healing, int TotemsPerIsland, int TotemUses, int WispsPerIsland, int WispPercent)
{
    public static readonly CareerNumbers BuiltIn = new(25, 3, 20, 2, CareerHealing.Both, 1, 3, 6, 20);

    public static CareerNumbers Of(ContentPack pack) => RunPools.Of(pack)?.Career ?? BuiltIn;

    /// <summary>The totems and wisps that stand in a place outside the square.</summary>
    public int Totems => Healing is CareerHealing.Both or CareerHealing.Totems ? TotemsPerIsland : 0;
    public int Wisps => Healing is CareerHealing.Both or CareerHealing.Wisps ? WispsPerIsland : 0;
}
