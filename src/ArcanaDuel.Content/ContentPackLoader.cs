using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcanaDuel.Content;

/// <summary>
/// Loads a JSON content pack: deserialize to DTOs, validate, then map to Core types. Any problem
/// (bad JSON, wrong types, unknown fields, rule violations) surfaces as a
/// <see cref="ContentValidationException"/> — never a raw System.Text.Json exception.
/// </summary>
public static class ContentPackLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        // Fail loud on typos like "pip_cost" instead of silently dropping the field.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Loads a pack from JSON text (disk-free).</summary>
    public static ContentPack Load(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return Finish(() => JsonSerializer.Deserialize<ContentPackDto>(json, Options));
    }

    /// <summary>Loads a pack from a UTF-8 JSON stream (disk-free). The stream is not disposed.</summary>
    public static ContentPack Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return Finish(() => JsonSerializer.Deserialize<ContentPackDto>(stream, Options));
    }

    /// <summary>Loads a pack from a UTF-8 JSON stream, with the card-levels map (id to level) for the cards that have no <c>pvpLevel</c>:
    /// <see cref="ArcanaDuel.Core.Spell.Level"/> is the pack's own level, else the one of this map. The stream is not disposed.</summary>
    public static ContentPack Load(Stream stream, IReadOnlyDictionary<string, int> cardLevels)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(cardLevels);
        return Finish(() => JsonSerializer.Deserialize<ContentPackDto>(stream, Options), cardLevels);
    }

    /// <summary>Loads a pack from a UTF-8 JSON stream with the card-levels map and the website pool-lane overlay (id to lane, or null for none):
    /// a pooled card takes its lane as both <see cref="ArcanaDuel.Core.Spell.Level"/> and <see cref="ArcanaDuel.Core.Spell.PvPLevel"/> (U24),
    /// an unpooled card keeps the card-levels behaviour. The stream is not disposed.</summary>
    public static ContentPack Load(Stream stream, IReadOnlyDictionary<string, int> cardLevels, IReadOnlyDictionary<string, int>? cardLanes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(cardLevels);
        return Finish(() => JsonSerializer.Deserialize<ContentPackDto>(stream, Options), cardLevels, cardLanes);
    }

    /// <summary>Convenience wrapper: loads a pack from a file path.</summary>
    public static ContentPack LoadFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    private static ContentPack Finish(Func<ContentPackDto?> parse, IReadOnlyDictionary<string, int>? cardLevels = null, IReadOnlyDictionary<string, int>? cardLanes = null)
    {
        ContentPackDto? dto;
        try
        {
            dto = parse();
        }
        catch (JsonException ex)
        {
            throw new ContentValidationException(new[] { $"invalid pack JSON: {ex.Message}" });
        }

        if (dto is null)
            throw new ContentValidationException(new[] { "invalid pack JSON: the document must be a JSON object, but it was null" });

        var errors = ContentPackValidator.Validate(dto);
        if (errors.Count > 0)
            throw new ContentValidationException(errors);

        return ContentPackMapper.Map(dto, cardLevels, cardLanes);
    }
}
