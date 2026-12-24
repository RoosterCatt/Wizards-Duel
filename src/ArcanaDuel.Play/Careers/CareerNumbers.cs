using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

public enum CareerHealing { Both, Totems, Wisps, None }

/// <summary>How much of its health, in percent, an enemy of one arc keeps against a lone wizard; 0 = as much as in a run (<see cref="SmallPartyHelp"/>).</summary>
/// <param name="Path">On the paths of the arc's islands.</param>
/// <param name="Room">In the dungeons of its islands.</param>
/// <param name="Boss">The boss of an island.</param>
/// <param name="ArcRoom">In the dungeon of the arc place itself.</param>
/// <param name="ArcBoss">The boss of the arc.</param>
public sealed record ArcHealth(int Path, int Room, int Boss, int ArcRoom, int ArcBoss);

/// <summary>[user 2026-12-23: "arc 2 should be a bit easier, but it should overall get progressively harder until arc 5 is the hardest"] Set by what the computer wins alone (docs/career-mode/build-plan.md).</summary>
public sealed record CareerHealth(ArcHealth Arc1, ArcHealth Arc2, ArcHealth Arc3, ArcHealth Arc4, ArcHealth Arc5)
{
    public static readonly CareerHealth BuiltIn = new(new(0, 0, 0, 35, 0), new(0, 25, 20, 25, 40), new(80, 55, 70, 55, 0), new(45, 35, 50, 35, 0), new(100, 85, 90, 85, 100));

    public ArcHealth For(int arc) => arc switch { 1 => Arc1, 2 => Arc2, 3 => Arc3, 4 => Arc4, 5 => Arc5, _ => throw new ArgumentOutOfRangeException(nameof(arc), arc, "There are five arcs.") };

    /// <summary>The percent of its health an enemy keeps against so many wizards, or null = as in a run. Two are helped half as much as one, three a sixth, four not at all, as there.</summary>
    public int? Share(int arc, bool arcPlace, CareerFightKind kind, int wizards)
    {
        var at = For(arc);
        int alone = kind switch { CareerFightKind.Path => at.Path, CareerFightKind.Room => arcPlace ? at.ArcRoom : at.Room, CareerFightKind.Boss => arcPlace ? at.ArcBoss : at.Boss, _ => 0 };
        return alone == 0 ? null : 100 - (100 - alone) / wizards switch { 1 => 1, 2 => 2, 3 => 6, _ => 101 };
    }
}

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
    public CareerHealth Health { get; init; } = CareerHealth.BuiltIn;

    public static readonly CareerNumbers BuiltIn = new(25, 3, 20, 2, CareerHealing.Both, 1, 3, 6, 20);

    public static CareerNumbers Of(ContentPack pack) => RunPools.Of(pack)?.Career ?? BuiltIn;

    /// <summary>The totems and wisps that stand in a place outside the square.</summary>
    public int Totems => Healing is CareerHealing.Both or CareerHealing.Totems ? TotemsPerIsland : 0;
    public int Wisps => Healing is CareerHealing.Both or CareerHealing.Wisps ? WispsPerIsland : 0;
}
