using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>
/// The starter content: the eleven schools and a set of original spells (18 frozen legacy spells plus the W1
/// sample cards). The canonical data lives in <c>content/starter-pack.json</c>, embedded in this
/// assembly and loaded through <see cref="ContentPackLoader"/> (validated, disk-free). The public
/// API is unchanged from the Phase 0/1 code-defined pack.
/// </summary>
public static class SampleContent
{
    // Ids of the three original starter schools, used by the sample duel below. The pack itself declares all
    // eleven schools; these constants are not a list of them.
    public const string Fire = "fire";   // aggressive, damage-over-time
    public const string Ice = "ice";    // durable, high accuracy
    public const string Storm = "storm";   // highest damage, lower accuracy

    private const string StarterPackResource = "ArcanaDuel.Content.starter-pack.json";
    private const string CardLevelsResource = "ArcanaDuel.Content.card-levels.json";

    public static ContentPack StarterPack { get; } = LoadStarterPack();

    private static ContentPack LoadStarterPack()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream(StarterPackResource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{StarterPackResource}' is missing from ArcanaDuel.Content.");
        return ContentPackLoader.Load(stream, LoadCardLevels());
    }

    /// <summary>The level of the cards that have no <c>pvpLevel</c> (id to level), from <c>content/card-levels.json</c> (made by <c>tools/make-card-levels.py</c>).</summary>
    private static Dictionary<string, int> LoadCardLevels()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream(CardLevelsResource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{CardLevelsResource}' is missing from ArcanaDuel.Content.");
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(stream)
            ?? throw new InvalidOperationException($"Embedded resource '{CardLevelsResource}' is empty.");
    }

    /// <summary>
    /// A ready-to-run 1v1 built from the starter pack: a Fire duelist versus an Ice
    /// duelist, each at 1000 health with a few pips in the bank.
    /// </summary>
    public static DuelState NewSampleDuel()
    {
        var fireMage = new Combatant("Fire Duelist", Fire, maxHealth: 1000, startingPips: 4);
        var iceMage = new Combatant("Ice Duelist", Ice, maxHealth: 1000, startingPips: 4);
        return new DuelState(new[] { fireMage }, new[] { iceMage });
    }
}
