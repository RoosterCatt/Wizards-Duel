using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Net;

/// <summary>[task 6.4] Where the gear of the host's duels comes from: the host's pool file, or (<see cref="Bytes"/> null) the pack every copy of the game has.</summary>
/// <param name="RunPack">The run pack made of it.</param>
/// <param name="Hash">Names the file: the SHA-256 of its bytes, or <see cref="BuiltIn"/>.</param>
internal sealed record HostGear(ContentPack RunPack, string Hash, byte[]? Bytes)
{
    public const string BuiltIn = "builtin";
    /// <summary>The longest id of a piece that is taken from another computer.</summary>
    private const int LongestId = 100;

    /// <summary>The sets a guest sent for one school (or for <see cref="GearSets.Every"/>), without what makes no sense. Whether the pieces may be worn is looked at with the pack of the duel (<see cref="GearSets.Worn"/>).</summary>
    public static IReadOnlyList<GearSet> Sane(string school, IReadOnlyList<GearSet?>? sets) => (sets ?? Array.Empty<GearSet?>()).OfType<GearSet>()
        .Where(s => s.School == school && GearSets.Levels.Contains(s.Level) && s.BySlot is { } worn && worn.All(p => Roguelike.RunGear.Slots.Contains(p.Key) && p.Value is { Length: > 0 and <= LongestId }))
        .DistinctBy(s => s.Level).Select(s => new GearSet(school, s.Level, s.BySlot)).ToArray();
}
