using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>
/// Reads a single gear piece (the roguelike pool editor's <c>gear.edited</c> / <c>gear.custom</c> entries, which carry the same shape as the card
/// file's gear array) with the SAME reader the card file uses — <see cref="ContentPackMapper.MapGear"/> — so there is only ever one gear parser.
/// <see cref="ArcanaDuel.Play"/>'s <c>RunPools</c> deserialises the file's gear objects into <see cref="GearDto"/> and calls this.
/// </summary>
public static class GearPoolReader
{
    /// <summary>The <see cref="Gear"/> for this DTO, exactly as the content loader would build it. A null id or name gives null (a malformed entry the caller skips).</summary>
    public static Gear? Read(GearDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        return dto.Id is null or "" || dto.Name is null or "" ? null : ContentPackMapper.MapGear(dto);
    }
}
