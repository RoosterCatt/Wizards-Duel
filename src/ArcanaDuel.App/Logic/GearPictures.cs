using System.Text;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic;

/// <summary>
/// [P4.2] Where the parts of a gear piece's picture sit in the 120 x 90 card frame, and how a piece becomes its <see cref="GearLookParts"/>. Pure numbers and no drawing: the WPF
/// <c>Doodles.GearFor</c> and the GL <c>CardArt.GearFor</c> both read THIS file (it is linked into the GL project), so a piece is composed the same on both screens.
/// <para>Draw order, back to front: the silhouette (tinted its base tone), the trim, the emblem (always in the SCHOOL colour), the gem. Each of the small parts is drawn round its own 0 0, so a
/// place is where its middle goes and how many times larger it is than the part as the doodle file draws it (trim about 32 wide, gem about 18, emblem about 40).</para>
/// </summary>
internal static class GearPictures
{
    /// <summary>The middle of a small part in the frame, its scale and how far it is turned (degrees, as the <c>use</c> line of the doodle file turns: scale, then turn, then move).</summary>
    public readonly record struct Place(double X, double Y, double Scale, double Turn = 0);

    /// <summary>Where the trim, the emblem and the gem of a silhouette go.</summary>
    public readonly record struct Layout(Place Trim, Place Emblem, Place Gem);

    /// <summary>The look of a piece: its id picks the parts, its slot picks the silhouettes, its school the emblem set (an unknown school reads as universal).</summary>
    public static GearLookParts PartsOf(Gear piece) => GearLooks.Parts(piece.Id, piece.Slot, piece.School);

    /// <summary>The name of a piece for a label under a small picture: cut to 17 letters with a dot at the end when it is longer.</summary>
    public static string ShortName(Gear piece) => piece.Name.Length <= 17 ? piece.Name : piece.Name[..16] + ".";

    /// <summary>The slot a silhouette name (<c>gearpart.&lt;slot&gt;.&lt;n&gt;</c>) is of.</summary>
    public static string SlotOf(GearLookParts parts)
    {
        string[] bits = parts.Base.Split('.');
        return bits.Length >= 3 ? bits[1] : "amulet";
    }

    /// <summary>Every piece the gear sheet draws: all the card file's pieces, then the default pool's own (<c>custom.gear.*</c>), in slot, school and level order. The pieces come from the
    /// run's pack as the game builds it from the embedded default pool (an edited piece replaces the card file's of its id), and from the card file alone if that pool cannot be read.</summary>
    public static IReadOnlyList<Gear> SheetPieces()
    {
        var pack = SampleContent.StarterPack;
        if (RunPools.Parse(Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes)) is { } pools)
            pack = RunPools.Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);
        var slots = GearLooks.Slots.ToList();
        return pack.Gear
            .OrderBy(g => slots.IndexOf(g.Slot) is var i && i >= 0 ? i : slots.Count)
            .ThenBy(g => Palette.SchoolOrder.ToList().IndexOf(g.School) is var s && s >= 0 ? s : Palette.SchoolOrder.Count)
            .ThenBy(g => g.Level).ThenBy(g => g.Id, StringComparer.Ordinal)
            .ToList();
    }

    // The gem is a jewel in the top left corner of every piece; the emblem is a badge in the lower right corner (a robe wears it as a crest on the chest); the trim is laid where the
    // silhouette of the slot has room for a band (a wand's runs along the shaft, so it is turned to its slope).
    private static readonly Place GemCorner = new(22, 22, 1.05), BadgeCorner = new(92, 62, 0.95);

    private static readonly Dictionary<string, Layout> Layouts = new(StringComparer.Ordinal)
    {
        ["hat"] = new(new Place(60, 59, 0.85), BadgeCorner with { X = 93, Y = 60 }, GemCorner),
        ["robe"] = new(new Place(60, 75, 1.0), new Place(60, 50, 0.85), GemCorner),
        ["boots"] = new(new Place(55, 58, 0.8), BadgeCorner, GemCorner),
        ["wand"] = new(new Place(30, 64, 0.9, -40), BadgeCorner, GemCorner),
        ["athame"] = new(new Place(60, 76, 0.7), BadgeCorner, GemCorner),
        ["amulet"] = new(new Place(60, 62, 0.8), BadgeCorner with { X = 94 }, GemCorner),
        ["ring"] = new(new Place(60, 66, 0.8), BadgeCorner, GemCorner),
        ["deck"] = new(new Place(50, 62, 0.9), BadgeCorner, GemCorner),
    };

    // The pieces of the new look have faces: their bands stand clear of them.
    private static readonly Dictionary<string, Place> BandsClearOfFaces = new(StringComparer.Ordinal)
    {
        ["hat"] = new(58, 70, 1.1),
        ["boots"] = new(52, 79, 0.9),
        ["amulet"] = new(60, 80, 0.52),
        ["ring"] = new(60, 81, 0.6),
        ["deck"] = new(54, 80, 0.9),
    };

    /// <summary>The name of the painted picture of this look (<see cref="ArcanaDuel.Art.Look.Pieces.GearName"/>).</summary>
    public static string PaintedName(GearLookParts look)
    {
        var at = LayoutOf(look);
        var parts = new List<(string, string, double, double, double, double)> { (look.Base, look.BaseColour, 0, 0, 1, 0) };
        void Add(string? part, string colour, Place to) { if (part is not null) parts.Add((part, colour, to.X, to.Y, to.Scale, to.Turn)); }
        Add(look.Trim, look.TrimColour, at.Trim);
        Add(look.Emblem, ArtColours.Fresh(Palette.SchoolColour(look.School)), at.Emblem);
        Add(look.Gem, look.GemColour, at.Gem);
        return ArcanaDuel.Art.Look.Pieces.GearName(parts);
    }

    /// <summary>Where the small parts go on the silhouette of this look.</summary>
    public static Layout LayoutOf(GearLookParts parts)
    {
        string slot = SlotOf(parts);
        var layout = Layouts.TryGetValue(slot, out var own) ? own : Layouts["amulet"];
        return NewLook.On && BandsClearOfFaces.TryGetValue(slot, out var band) ? layout with { Trim = band } : layout;
    }
}
