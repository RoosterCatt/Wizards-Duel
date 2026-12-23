namespace ArcanaDuel.App.Logic;

/// <summary>
/// The exact palette of docs/cards-preview.html, as hex strings, plus one colour per school. Pure: no WPF types, so the
/// view-model mapping that uses it is unit-tested in ArcanaDuel.Play.Tests. The WPF layer turns these into brushes.
/// </summary>
public static class Palette
{
    // Surface and ink (docs/cards-preview.html :root).
    public const string Felt = "#1f4a4c";
    public const string Felt2 = "#2a5d5e";
    public const string FeltDeep = "#163a3c";
    public const string Paper = "#f3f5ee";
    public const string Ink = "#1c2b33";
    public const string Gold = "#f2cf63";

    // Secondary ink tones used by the card chrome.
    public const string Muted = "#46565f";
    public const string Line = "#c9d0c8";
    public const string Danger = "#8f2415";   // "Not allowed", enemy emphasis
    public const string Drain = "#7a1f4a";
    public const string OneCopy = "#7a4a00";

    /// <summary>The one plain colour of every item card, whatever its school (user, 2026-12-22): no school has it, nor the gold of a treasure card.</summary>
    public const string ItemCard = "#a83a78";

    public const string Neutral = "#6b7a7f";

    private static readonly Dictionary<string, string> SchoolColours = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fire"] = "#c8452b",
        ["ice"] = "#3f86b8",
        ["storm"] = "#6a4ab0",
        ["myth"] = "#b88a12",
        ["life"] = "#3d8a45",
        ["death"] = "#4b4f63",
        ["balance"] = "#a8693a",
    };

    // Schools of cards that no wizard belongs to.
    private static readonly Dictionary<string, string> CardColours = new(StringComparer.OrdinalIgnoreCase)
    {
        ["star"] = "#2f6f9e",
        ["sun"] = "#c07f12",
        ["moon"] = "#6f74a8",
        ["shadow"] = "#3c2f4d",
    };

    /// <summary>The seven main schools in their display order (as the start screen lists them).</summary>
    public static readonly IReadOnlyList<string> SchoolOrder =
        new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    /// <summary>The school's colour, or a neutral teal-grey for an unknown id.</summary>
    public static string SchoolColour(string? id) =>
        id is not null && (SchoolColours.TryGetValue(id, out var c) || CardColours.TryGetValue(id, out c)) ? c : Neutral;

    /// <summary>The frame of a piece of gear by its kind (user 2026-12-18): grey, green, blue, gold.</summary>
    public static string TierColour(Core.GearTier tier) => tier switch
    {
        Core.GearTier.Common => "#aab4b6",
        Core.GearTier.Uncommon => "#4fcb57",
        Core.GearTier.Rare => "#459cff",
        _ => "#ffb81c",
    };

    /// <summary>True for a school with a colour and a sign of its own.</summary>
    public static bool IsKnownSchool(string? id) => IsMainSchool(id) || (id is not null && CardColours.ContainsKey(id));

    /// <summary>"fire" becomes "Fire"; null or empty stays empty.</summary>
    public static string SchoolName(string? id) =>
        string.IsNullOrEmpty(id) ? "" : char.ToUpperInvariant(id[0]) + id[1..];

    /// <summary>True for one of the seven main schools.</summary>
    public static bool IsMainSchool(string? id) => id is not null && SchoolColours.ContainsKey(id);
}
