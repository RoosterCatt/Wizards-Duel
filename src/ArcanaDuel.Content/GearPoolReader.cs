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
        return dto.Id is null or "" || dto.Name is null or "" ? null : ContentPackMapper.MapGear(dto with { Modifiers = WithRatings(dto.Modifiers) });
    }

    /// <summary>[0.8.4.4] A pool file from before the ratings says critical and block as chances (0.03): they are read as ratings, x 100 in whole numbers (3), as tools/crit-to-rating.py
    /// turned our own files. A rating the file has already wins over the chance beside it.</summary>
    private static GearModifiersDto? WithRatings(GearModifiersDto? m)
    {
        static double? Rating(double? now, double? chance) => now ?? (chance is { } c ? Math.Round(c * 100, MidpointRounding.AwayFromZero) : null);
        static IReadOnlyDictionary<string, double>? Ratings(IReadOnlyDictionary<string, double>? now, IReadOnlyDictionary<string, double>? chances) =>
            now ?? chances?.ToDictionary(c => c.Key, c => Rating(null, c.Value)!.Value);
        return m is null ? null : m with
        {
            CritRating = Rating(m.CritRating, m.CritChance), CritChance = null, BlockRating = Rating(m.BlockRating, m.BlockChance), BlockChance = null,
            CritRatingBySchool = Ratings(m.CritRatingBySchool, m.CritBySchool), CritBySchool = null, BlockRatingBySchool = Ratings(m.BlockRatingBySchool, m.BlockBySchool), BlockBySchool = null,
        };
    }
}
