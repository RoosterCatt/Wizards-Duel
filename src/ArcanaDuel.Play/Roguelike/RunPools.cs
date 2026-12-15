using System.Runtime.CompilerServices;
using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// The roguelike pool editor's file (<c>Documents/WizardsDuel/roguelike-pools.json</c>, written by <c>docs/gear-site/pools.html</c>), parsed into a plain model and applied to a
/// <see cref="ContentPack"/>. See <c>docs/pools-wiring-plan.md</c>. The game reads the file; it never writes it. When the file is there and reads, it drives the spell reward pools,
/// the dungeon packs, the bazaar stock, the bazaar spell prices (lane pricing with surcharges), the spell sell price, and the gear pools (plus edited and new gear). Without the
/// file (and in every existing test) the game behaves as before, except the spell-price surcharges, which always apply (see <see cref="Bazaar.SpellPrice"/>).
/// <para>Attach-by-pack: <see cref="Apply"/> returns the pack with the edited and custom gear merged in and the pools recorded against that pack instance; <see cref="Of"/> gives
/// them back (null = no file). The consumers (<see cref="Rewards"/>, <see cref="Bazaar"/>, <see cref="RunGear"/>) keep their signatures and branch on <see cref="Of"/>, so net play,
/// decks and ordinary duels — which pass the base pack — are untouched.</para>
/// </summary>
public sealed class RunPools
{
    /// <summary>The one format and version this reader understands. Anything else is ignored as if the file were absent.</summary>
    public const string FileFormat = "wizardsduel-roguelike-pools";
    public const int FileVersion = 1;

    // spells.pools[school][lane] and spells.universal[lane]; the reverse indexes (id -> lane) are built once.
    private readonly Dictionary<string, Dictionary<int, List<string>>> _spellPools;
    private readonly Dictionary<int, List<string>> _spellUniversal;
    private readonly Dictionary<string, Dictionary<string, int>> _spellPoolLane;   // school -> id -> min lane
    private readonly Dictionary<string, int> _spellUniversalLane;                   // id -> min lane

    // bazaar.pools[school][lane], bazaar.universal[lane], bazaar.prices[pool][lane][id].
    private readonly Dictionary<string, Dictionary<string, int>> _bazaarPoolLane;   // school -> id -> min lane
    private readonly Dictionary<int, List<string>> _bazaarUniversal;
    private readonly Dictionary<string, int> _bazaarUniversalLane;                  // id -> min lane
    private readonly Dictionary<(string Pool, int Lane, string Id), int> _prices;

    // [E4a] bazaar.factors: the multiplier each spell tab's computed price is scaled by (school / universal / other-schools).
    private readonly double _factorSchool, _factorUniversal, _factorOther;

    /// <summary>[E4a] The factor for each spell tab when <c>bazaar.factors</c> leaves it out (or gives a non-positive / non-numeric value): a school card at its own
    /// price, a universal card a quarter dearer, an other-school card half dearer.</summary>
    public const double DefaultSchoolFactor = 1.0, DefaultUniversalFactor = 1.25, DefaultOtherFactor = 1.5;

    // gear.pools[school][rowLevel] = piece ids; edited replaces a game piece (same id), custom adds a new one.
    private readonly Dictionary<string, Dictionary<int, List<string>>> _gearPools;

    /// <summary>The edited (same id as a game piece: replaces it) and new (custom) gear pieces, read with the card file's own gear reader.</summary>
    public IReadOnlyList<Gear> EditedGear { get; }
    public IReadOnlyList<Gear> CustomGear { get; }

    /// <summary>True when the file carries any gear pool rows: then <see cref="RunGear.Pool"/> is driven by the file, else it keeps today's piece-level band.</summary>
    public bool HasGearPools => _gearPools.Count > 0;

    private RunPools(
        Dictionary<string, Dictionary<int, List<string>>> spellPools, Dictionary<int, List<string>> spellUniversal,
        Dictionary<string, Dictionary<int, List<string>>> bazaarPools, Dictionary<int, List<string>> bazaarUniversal,
        Dictionary<(string, int, string), int> prices, Dictionary<string, Dictionary<int, List<string>>> gearPools,
        IReadOnlyList<Gear> edited, IReadOnlyList<Gear> custom, (double School, double Universal, double Other) factors)
    {
        _spellPools = spellPools;
        _spellUniversal = spellUniversal;
        _spellUniversalLane = ReverseIndex(spellUniversal);
        _spellPoolLane = spellPools.ToDictionary(p => p.Key, p => ReverseIndex(p.Value), StringComparer.OrdinalIgnoreCase);

        _bazaarUniversal = bazaarUniversal;
        _bazaarUniversalLane = ReverseIndex(bazaarUniversal);
        _bazaarPoolLane = bazaarPools.ToDictionary(p => p.Key, p => ReverseIndex(p.Value), StringComparer.OrdinalIgnoreCase);
        _prices = prices;
        (_factorSchool, _factorUniversal, _factorOther) = factors;

        _gearPools = gearPools;
        EditedGear = edited;
        CustomGear = custom;
    }

    /// <summary>id -> the lowest lane it sits at in these lanes (a card sits in a pool once, but the min keeps it deterministic if it were listed twice).</summary>
    private static Dictionary<string, int> ReverseIndex(Dictionary<int, List<string>> lanes)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (lane, ids) in lanes)
            foreach (var id in ids)
                if (!map.TryGetValue(id, out int at) || lane < at) map[id] = lane;
        return map;
    }

    // ---------------- lane lookups the consumers use ----------------

    /// <summary>The effective lane of a reward card for this school: its school-pool lane if it has one (school wins), else its universal lane; null = in neither.</summary>
    public int? SpellLane(string school, string id) => SchoolPoolLane(school, id) ?? Lane(_spellUniversalLane, id);

    /// <summary>The lane of a card in one school's reward pool only (for a dungeon school-kind pack); null = not in that pool.</summary>
    public int? SchoolPoolLane(string school, string id) =>
        _spellPoolLane.TryGetValue(school, out var map) ? Lane(map, id) : null;

    /// <summary>The lane of a card in the Universal spell pool (<c>spells.universal</c>) only; null = not in it.</summary>
    public int? UniversalSpellLane(string id) => Lane(_spellUniversalLane, id);

    /// <summary>Every id in the Universal spell pool (<c>spells.universal</c>): a read-only view of the pool's ids.</summary>
    public IReadOnlyCollection<string> UniversalSpellIds() => _spellUniversalLane.Keys;

    /// <summary>[E7c/U43] The effective lane of every card that appears in ANY spell pool (the seven school pools and the universal pool): id -> <see cref="SpellLane"/> for the card's own
    /// school (the id's prefix, which E7 verified equals the card's school for every pooled card). This reproduces, from the LIVE pool file, exactly what <c>tools/make-card-lanes.py</c>
    /// bakes into the embedded <c>card-lanes.json</c>, so solo play (<c>SampleContent.PackWithLanes</c>) re-levels pooled cards to their live website lanes. A card in no pool is absent.</summary>
    public IReadOnlyDictionary<string, int> CardLanes()
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        void Add(string id)
        {
            if (map.ContainsKey(id)) return;
            int dot = id.IndexOf('.');
            string school = dot > 0 ? id[..dot] : id;
            if (SpellLane(school, id) is int lane) map[id] = lane;
        }
        foreach (var school in _spellPoolLane.Values)
            foreach (var id in school.Keys) Add(id);
        foreach (var id in _spellUniversalLane.Keys) Add(id);
        return map;
    }

    /// <summary>The lowest lane a card sits at in ANY spell pool (the seven and universal); null = in none. For the dungeon's enchant and support packs.</summary>
    public int? AnySpellLane(string id)
    {
        int? best = Lane(_spellUniversalLane, id);
        foreach (var map in _spellPoolLane.Values)
            if (Lane(map, id) is int at && (best is null || at < best)) best = at;
        return best;
    }

    /// <summary>The lane a card sits at in this school's bazaar; null = not sold there.</summary>
    public int? BazaarSchoolLane(string school, string id) =>
        _bazaarPoolLane.TryGetValue(school, out var map) ? Lane(map, id) : null;

    /// <summary>The lane a card sits at in the Universal bazaar; null = not sold there.</summary>
    public int? BazaarUniversalLane(string id) => Lane(_bazaarUniversalLane, id);

    /// <summary>[E4a-tabs] The lowest lane a card sits at in a school bazaar that is NOT <paramref name="ownSchool"/>, with the school that holds it (for the other-schools tab).
    /// Ties on the lane are broken by the school id (ordinal), so the chosen pool — which the hand-set price keys on — is deterministic. Null = no other school bazaar holds it.</summary>
    public (int Lane, string School)? OtherSchoolsBazaarLowest(string ownSchool, string id)
    {
        (int Lane, string School)? best = null;
        foreach (var (school, map) in _bazaarPoolLane)
        {
            if (string.Equals(school, ownSchool, StringComparison.OrdinalIgnoreCase)) continue;
            if (Lane(map, id) is int at && (best is null || at < best.Value.Lane || (at == best.Value.Lane && string.CompareOrdinal(school, best.Value.School) < 0)))
                best = (at, school);
        }
        return best;
    }

    /// <summary>[E4a] The price multiplier of a spell tab: <c>"school"</c>, <c>"universal"</c> or <c>"other"</c> (the other-schools tab). From <c>bazaar.factors</c> when the file sets a
    /// positive number for it, else the default (<see cref="DefaultSchoolFactor"/> / <see cref="DefaultUniversalFactor"/> / <see cref="DefaultOtherFactor"/>).</summary>
    public double TabFactor(string tab) => (tab ?? "").ToLowerInvariant() switch
    {
        "school" => _factorSchool,
        "universal" => _factorUniversal,
        "other" => _factorOther,
        _ => throw new ArgumentOutOfRangeException(nameof(tab), tab, "A bazaar tab is \"school\", \"universal\" or \"other\"."),
    };

    /// <summary>A price set by hand for one bazaar lane (<c>bazaar.prices[pool][lane][id]</c>); null = none, so the formula price is used.</summary>
    public int? Price(string pool, int lane, string id) => _prices.TryGetValue((pool, lane, id), out int p) ? p : null;

    private static int? Lane(Dictionary<string, int> map, string id) => map.TryGetValue(id, out int at) ? at : null;

    /// <summary>The gear pool rows for a school: that school's rows and the universal rows, merged by level (rowLevel -> piece ids). Empty = no rows for it.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>> GearRows(string school)
    {
        var merged = new Dictionary<int, List<string>>();
        void Add(string key)
        {
            if (!_gearPools.TryGetValue(key, out var rows)) return;
            foreach (var (level, ids) in rows) (merged.TryGetValue(level, out var at) ? at : merged[level] = new List<string>()).AddRange(ids);
        }
        Add(school);
        Add("universal");
        return merged.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value);
    }

    // ---------------- attach to a pack ----------------

    private static readonly ConditionalWeakTable<ContentPack, RunPools> Attached = new();

    /// <summary>The pack with the edited and custom gear merged in (edited replaces the piece of the same id in place, custom is appended after the card file's gear), and these
    /// pools recorded against that returned instance for <see cref="Of"/> to find. The base pack is not changed.</summary>
    public static ContentPack Apply(ContentPack pack, RunPools pools)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(pools);
        var merged = MergeGear(pack, pools.EditedGear, pools.CustomGear);
        Attached.AddOrUpdate(merged, pools);
        return merged;
    }

    /// <summary>The pools applied to this pack, or null when the pack carries none (no file).</summary>
    public static RunPools? Of(ContentPack pack) => pack is not null && Attached.TryGetValue(pack, out var p) ? p : null;

    private static ContentPack MergeGear(ContentPack pack, IReadOnlyList<Gear> edited, IReadOnlyList<Gear> custom)
    {
        if (edited.Count == 0 && custom.Count == 0) return pack;
        var editedById = edited.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.Last());
        var result = pack.Gear.Select(g => editedById.TryGetValue(g.Id, out var e) ? e : g).ToList();
        var have = result.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var g in edited) if (have.Add(g.Id)) result.Add(g);      // an edited id the card file does not have is added, not lost
        foreach (var g in custom) if (have.Add(g.Id)) result.Add(g);      // new pieces after the card file's, so card-file order then custom
        return pack with { Gear = result };
    }

    // ---------------- the file ----------------

    /// <summary>The game's pool file: <c>&lt;MyDocuments&gt;/WizardsDuel/roguelike-pools.json</c>.</summary>
    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WizardsDuel", "roguelike-pools.json");

    /// <summary>Creates the <c>WizardsDuel</c> folder under My Documents if it is missing, so the website's "Push to game" has it to pick. Never writes the file; never throws.</summary>
    public static void EnsureGameFolder()
    {
        try { System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(DefaultPath)!); }
        catch { /* best effort; the game plays on without it */ }
    }

    private static readonly JsonSerializerOptions GearOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Reads the file at <paramref name="path"/>. Returns null when it is absent, not JSON, the wrong format, or a version this reader does not understand — the caller then keeps
    /// its last good read (or none). Never throws.</summary>
    public static RunPools? Load(string path)
    {
        try
        {
            if (!System.IO.File.Exists(path)) return null;
            return Parse(System.IO.File.ReadAllText(path));
        }
        catch { return null; }
    }

    /// <summary>Parses the file's JSON text (null on any problem). Public so a test can build a file in a string without touching the disk.</summary>
    public static RunPools? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!(root.TryGetProperty("format", out var fmt) && fmt.ValueKind == JsonValueKind.String && fmt.GetString() == FileFormat)) return null;
            if (!(root.TryGetProperty("version", out var ver) && ver.ValueKind == JsonValueKind.Number && ver.TryGetInt32(out int v) && v == FileVersion)) return null;

            var spells = Child(root, "spells");
            var bazaar = Child(root, "bazaar");
            var gear = Child(root, "gear");

            return new RunPools(
                Pools(Child(spells, "pools")), Lanes(Child(spells, "universal")),
                Pools(Child(bazaar, "pools")), Lanes(Child(bazaar, "universal")),
                Prices(Child(bazaar, "prices")), GearPools(Child(gear, "pools")),
                GearList(gear, "edited"), GearList(gear, "custom"), Factors(Child(bazaar, "factors")));
        }
        catch { return null; }
    }

    /// <summary>[E4a] <c>bazaar.factors</c> = <c>{"school":n,"universal":n,"other":n}</c> (ints or decimals; JSON may write 1.0 as 1). A missing, non-numeric or non-positive sub-key keeps
    /// the default for that tab.</summary>
    private static (double School, double Universal, double Other) Factors(JsonElement? el)
    {
        double school = DefaultSchoolFactor, universal = DefaultUniversalFactor, other = DefaultOtherFactor;
        if (el is { ValueKind: JsonValueKind.Object } obj)
        {
            school = ReadFactor(obj, "school", school);
            universal = ReadFactor(obj, "universal", universal);
            other = ReadFactor(obj, "other", other);
        }
        return (school, universal, other);
    }

    private static double ReadFactor(JsonElement obj, string name, double fallback) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) && d > 0 ? d : fallback;

    private static JsonElement? Child(JsonElement? parent, string name) =>
        parent is { } p && p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var c) ? c : (JsonElement?)null;

    /// <summary>A lanes object <c>{ lane: [ids] }</c> -> lane to id list. A non-integer key or a non-array value is skipped.</summary>
    private static Dictionary<int, List<string>> Lanes(JsonElement? el)
    {
        var map = new Dictionary<int, List<string>>();
        if (el is { ValueKind: JsonValueKind.Object } obj)
            foreach (var prop in obj.EnumerateObject())
                if (int.TryParse(prop.Name, out int lane) && prop.Value.ValueKind == JsonValueKind.Array)
                    map[lane] = Ids(prop.Value);
        return map;
    }

    private static Dictionary<string, Dictionary<int, List<string>>> Pools(JsonElement? el)
    {
        var map = new Dictionary<string, Dictionary<int, List<string>>>(StringComparer.OrdinalIgnoreCase);
        if (el is { ValueKind: JsonValueKind.Object } obj)
            foreach (var prop in obj.EnumerateObject())
                map[prop.Name] = Lanes(prop.Value);
        return map;
    }

    /// <summary>gear.pools: <c>{ school: { rowLevel: {hat..deck: id|null, extra: [ids]} | [ids] } }</c> — both the object form and the older array form.</summary>
    private static Dictionary<string, Dictionary<int, List<string>>> GearPools(JsonElement? el)
    {
        var map = new Dictionary<string, Dictionary<int, List<string>>>(StringComparer.OrdinalIgnoreCase);
        if (el is { ValueKind: JsonValueKind.Object } obj)
            foreach (var school in obj.EnumerateObject())
            {
                if (school.Value.ValueKind != JsonValueKind.Object) continue;
                var rows = new Dictionary<int, List<string>>();
                foreach (var row in school.Value.EnumerateObject())
                    if (int.TryParse(row.Name, out int level)) rows[level] = GearRowIds(row.Value);
                if (rows.Count > 0) map[school.Name] = rows;
            }
        return map;
    }

    /// <summary>One gear row: an array of ids, or an object whose slot values are a single id (null = empty) and whose <c>extra</c> is a list of more ids.</summary>
    private static List<string> GearRowIds(JsonElement row)
    {
        if (row.ValueKind == JsonValueKind.Array) return Ids(row);
        var ids = new List<string>();
        if (row.ValueKind == JsonValueKind.Object)
            foreach (var slot in row.EnumerateObject())
                if (slot.Value.ValueKind == JsonValueKind.String) ids.Add(slot.Value.GetString()!);
                else if (slot.Value.ValueKind == JsonValueKind.Array) ids.AddRange(Ids(slot.Value));   // "extra"
        return ids;
    }

    private static Dictionary<(string, int, string), int> Prices(JsonElement? el)
    {
        var map = new Dictionary<(string, int, string), int>();
        if (el is { ValueKind: JsonValueKind.Object } obj)
            foreach (var pool in obj.EnumerateObject())
                if (pool.Value.ValueKind == JsonValueKind.Object)
                    foreach (var lane in pool.Value.EnumerateObject())
                        if (int.TryParse(lane.Name, out int lv) && lane.Value.ValueKind == JsonValueKind.Object)
                            foreach (var card in lane.Value.EnumerateObject())
                                if (card.Value.ValueKind == JsonValueKind.Number && card.Value.TryGetInt32(out int gold))
                                    map[(pool.Name, lv, card.Name)] = gold;
        return map;
    }

    private static List<string> Ids(JsonElement array) =>
        array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList();

    private static IReadOnlyList<Gear> GearList(JsonElement? parent, string name)
    {
        var list = new List<Gear>();
        if (Child(parent, name) is { ValueKind: JsonValueKind.Array } arr)
            foreach (var el in arr.EnumerateArray())
            {
                var dto = JsonSerializer.Deserialize<GearDto>(el.GetRawText(), GearOptions);
                if (dto is not null && GearPoolReader.Read(dto) is { } piece) list.Add(piece);
            }
        return list;
    }
}
