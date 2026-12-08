using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcanaDuel.Content;

/// <summary>
/// The save half of the content pipeline: serializes a resolved <see cref="ContentPack"/> to the same JSON
/// format <see cref="ContentPackLoader"/> reads, so <c>pack -> Serialize -> Load</c> reproduces the pack.
///
/// <para><b>Scope (Q13):</b> what persists is the pack's DEFINITIONS, including characters and
/// encounters (teams, slots, controller kinds). LIVE mid-duel state (health, pips, charms, wards, auras,
/// over-time effects, stun, RNG stream position) is OUT of scope: a saved encounter re-starts from a fresh
/// <see cref="EncounterBuilder.Build"/>.</para>
///
/// <para>Output is indented camelCase with null members omitted, and every kind is written explicitly
/// (the loader rejects unknown members, so the writer only ever emits fields the DTOs declare).</para>
/// </summary>
public static class ContentPackWriter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,   // dictionary keys (school ids) are left as authored
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    /// <summary>Serializes a pack to JSON text (disk-free).</summary>
    public static string Serialize(ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return JsonSerializer.Serialize(ContentPackReverseMapper.ToDto(pack), Options);
    }

    /// <summary>Convenience wrapper: writes <see cref="Serialize"/>'s output to a file as UTF-8 (no byte-order mark).</summary>
    public static void SaveFile(ContentPack pack, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        File.WriteAllText(path, Serialize(pack), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
