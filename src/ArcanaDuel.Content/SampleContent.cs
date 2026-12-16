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
    private const string CardLanesResource = "ArcanaDuel.Content.card-lanes.json";
    private const string UniversalPoolResource = "ArcanaDuel.Content.universal-pool.json";
    private const string RoguePoolResource = "ArcanaDuel.Content.roguelike-pools.json";

    private static readonly byte[] DefaultRoguePoolCache = LoadDefaultRoguePool();

    /// <summary>[F1a] The raw bytes of the embedded website pool file (<c>content/roguelike-pools.json</c>, a snapshot of the live <c>roguelike-pools.json</c>): the game's built-in default pool, used
    /// wherever there is no Documents pool file. Treated exactly as a file's bytes (the caller parses them with <c>RunPools.Parse</c>), so the default and a file share one code path. A fresh copy
    /// on every call: the cache is never handed out, so a caller can not change it.</summary>
    public static byte[] DefaultRoguePoolBytes => (byte[])DefaultRoguePoolCache.Clone();

    public static ContentPack StarterPack { get; } = LoadStarterPack();

    /// <summary>The card file as authored (card-levels research applied, U24 website-lane overlay NOT) - for content-integrity golden tests and tooling.
    /// The game and <see cref="StarterPack"/> use the U24 overlay.</summary>
    public static ContentPack StarterPackNoLanes { get; } = LoadStarterPackNoLanes();

    private static readonly (IReadOnlyDictionary<int, IReadOnlyList<string>> ByLane, IReadOnlyCollection<string> Ids) UniversalPoolData = LoadUniversalPool();

    /// <summary>The build-time snapshot of the roguelike pool file's Universal spell pool (lane -> card ids), from <c>content/universal-pool.json</c>
    /// (made by <c>tools/make-universal-pool.py</c>). The draft's Universal pack uses this so it is the same on every computer (cross-play).</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<string>> UniversalPool => UniversalPoolData.ByLane;

    /// <summary>Every card id in the Universal spell pool, across all lanes (a flat set).</summary>
    public static IReadOnlyCollection<string> UniversalPoolIds => UniversalPoolData.Ids;

    private static ContentPack LoadStarterPack()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream(StarterPackResource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{StarterPackResource}' is missing from ArcanaDuel.Content.");
        return ContentPackLoader.Load(stream, LoadCardLevels(), LoadCardLanes());
    }

    private static ContentPack LoadStarterPackNoLanes()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream(StarterPackResource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{StarterPackResource}' is missing from ArcanaDuel.Content.");
        return ContentPackLoader.Load(stream, LoadCardLevels());
    }

    /// <summary>[E7c/U43] The starter pack re-leveled from a LIVE set of card lanes (id -> lane) in place of the embedded <c>card-lanes.json</c>: every pooled card's level box and PvP level
    /// become its supplied lane, by the SAME overlay as <see cref="StarterPack"/> (<see cref="ContentPackMapper.WithLevels"/>, via <see cref="ContentPackLoader"/>). Identical to
    /// <see cref="LoadStarterPack"/> but with the supplied lanes, so the pooled-vs-unpooled fallback is byte-for-byte the same code path. Solo play builds this from the roguelike pool file's
    /// lanes (<c>RunPools.CardLanes()</c>) so the website's "Push to game" sets the levels live; online play keeps <see cref="StarterPack"/> (the embedded lanes) so every computer agrees
    /// and the GameStamp does not move. Re-parses the embedded starter-pack.json once per call (callers cache it by the pool file's write time).</summary>
    public static ContentPack PackWithLanes(IReadOnlyDictionary<string, int> cardLanes)
    {
        ArgumentNullException.ThrowIfNull(cardLanes);
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream(StarterPackResource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{StarterPackResource}' is missing from ArcanaDuel.Content.");
        return ContentPackLoader.Load(stream, LoadCardLevels(), cardLanes);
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

    /// <summary>[U24] The website pool lane of each pooled card (id to lane), from <c>content/card-lanes.json</c> (made by <c>tools/make-card-lanes.py</c>):
    /// overlaid onto the starter pack so a pooled card's level box and PvP level are both its pool lane.</summary>
    private static Dictionary<string, int> LoadCardLanes()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream(CardLanesResource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{CardLanesResource}' is missing from ArcanaDuel.Content.");
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(stream)
            ?? throw new InvalidOperationException($"Embedded resource '{CardLanesResource}' is empty.");
    }

    private static byte[] LoadDefaultRoguePool()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream(RoguePoolResource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{RoguePoolResource}' is missing from ArcanaDuel.Content.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Parses the embedded Universal-pool snapshot once: lane -> ids (ids in the file's order) and the flat id set (a hash set for O(1) lookup).</summary>
    private static (IReadOnlyDictionary<int, IReadOnlyList<string>>, IReadOnlyCollection<string>) LoadUniversalPool()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream(UniversalPoolResource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{UniversalPoolResource}' is missing from ArcanaDuel.Content.");
        using var doc = System.Text.Json.JsonDocument.Parse(stream);
        if (!doc.RootElement.TryGetProperty("universal", out var universal) || universal.ValueKind != System.Text.Json.JsonValueKind.Object)
            throw new InvalidOperationException($"Embedded resource '{UniversalPoolResource}' has no 'universal' object.");
        var byLane = new Dictionary<int, IReadOnlyList<string>>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lane in universal.EnumerateObject())
        {
            if (!int.TryParse(lane.Name, out int n) || lane.Value.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
            var laneIds = lane.Value.EnumerateArray().Where(e => e.ValueKind == System.Text.Json.JsonValueKind.String).Select(e => e.GetString()!).ToArray();
            byLane[n] = laneIds;
            foreach (var id in laneIds) ids.Add(id);
        }
        if (ids.Count == 0)
            throw new InvalidOperationException($"Embedded resource '{UniversalPoolResource}' holds no universal card ids.");
        return (byLane, ids);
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
