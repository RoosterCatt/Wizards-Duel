using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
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

    /// <summary>[E7b/U41] The edited (same id as a game card: replaces it) and new (custom) spells, read with the card file's own spell mapper (<see cref="SpellPoolReader"/>), malformed
    /// entries skipped. Not yet re-leveled: <see cref="Apply"/> merges them into <see cref="ContentPack.Spells"/> and levels each to its website lane.</summary>
    public IReadOnlyList<Spell> EditedSpells { get; }
    public IReadOnlyList<Spell> CustomSpells { get; }

    /// <summary>True when the file carries any gear pool rows: then <see cref="RunGear.Pool"/> is driven by the file, else it keeps today's piece-level band.</summary>
    public bool HasGearPools => _gearPools.Count > 0;

    /// <summary>[E10] <c>levelUps</c> = <c>{"rewardEvery":n,"healPercent":n}</c>: how often a level gives its card pick and how much health comes back with a level (always
    /// <see cref="LevelUps.Normalized"/>). A missing object or sub-key is <see cref="LevelUps.BuiltIn"/>'s value for that field, so a file without it plays as before. Solo play reads it; online play never does.</summary>
    public LevelUps LevelUps { get; }

    /// <summary>[0.8.4.4] <c>ambush</c> = <c>{"threeHealth":n,"fourHealth":n,"slowPips":true|false}</c>: what a lone player's ambush is eased by. A missing object or sub-key, or a health out of
    /// 1 to 100, is <see cref="AmbushEase.BuiltIn"/>'s value for that field.</summary>
    public AmbushEase Ambush { get; }

    /// <summary>[user 2026-12-22] <c>smallParty</c> = <c>{"one":n,"two":n,"three":n,"goneAtLevel":n,"laterOne":n,"laterTwo":n,"laterThree":n,"fullHealthUpTo":n}</c>: how much less health enemies
    /// have for fewer than four wizards. A missing object or sub-key, a percent out of 0 to 99, a level below 2 or a health below 0 is <see cref="SmallPartyHelp.BuiltIn"/>'s value for that field.</summary>
    public SmallPartyHelp SmallParty { get; }

    /// <summary>[user 2026-12-22] <c>mana</c> = <c>{"afterFight":n}</c>: the percent of the most mana that comes back after a fight of a run. Missing or out of 0 to 100 is <see cref="RunGear.ManaBack"/>.</summary>
    public int ManaBack { get; }

    /// <summary>[user 2026-12-23] <c>career</c>: the numbers of career mode (<see cref="Careers.CareerNumbers"/>).</summary>
    public Careers.CareerNumbers Career { get; }

    /// <summary>[P3.1] One enemy's edit from the pool file's optional <c>enemies</c> section. Each field is null when the file leaves it out (or gives something unusable), and a null field
    /// keeps the card file's value. <see cref="Deck"/> holds the entries as written (copies above 0); spell ids are checked against the run pack when <see cref="Apply"/> merges them.</summary>
    public sealed record EnemyEdit(int? Health, int? BandFrom, int? BandTo, IReadOnlyList<DeckCard>? Deck);

    /// <summary>[P3.1] <c>enemies</c> = <c>{ "&lt;character id&gt;": { "health": n, "bandFrom": n, "bandTo": n, "deck": [ {"spell":id,"copies":n} ] } }</c>, every field optional. Empty when the file has
    /// no such section (then <see cref="Apply"/> changes no enemy at all). An edit that names a character the pack lacks is ignored by <see cref="Apply"/>.</summary>
    public IReadOnlyDictionary<string, EnemyEdit> EnemyEdits { get; }

    private RunPools(
        Dictionary<string, Dictionary<int, List<string>>> spellPools, Dictionary<int, List<string>> spellUniversal,
        Dictionary<string, Dictionary<int, List<string>>> bazaarPools, Dictionary<int, List<string>> bazaarUniversal,
        Dictionary<(string, int, string), int> prices, Dictionary<string, Dictionary<int, List<string>>> gearPools,
        IReadOnlyList<Gear> edited, IReadOnlyList<Gear> custom, (double School, double Universal, double Other) factors,
        IReadOnlyList<Spell> editedSpells, IReadOnlyList<Spell> customSpells, LevelUps levelUps,
        IReadOnlyDictionary<string, EnemyEdit> enemyEdits, AmbushEase ambush, SmallPartyHelp smallParty, int manaBack, Careers.CareerNumbers career)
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
        EditedSpells = editedSpells;
        CustomSpells = customSpells;
        LevelUps = levelUps;
        EnemyEdits = enemyEdits;
        Ambush = ambush;
        SmallParty = smallParty;
        ManaBack = manaBack;
        Career = career;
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
        // [E7b fix] Resolve a school-pool card's lane via the pool's OWN school KEY, not the id prefix. The old code took the school from the id prefix (id[..dot]); for a
        // `custom.spell.*` id the prefix is "custom", so the school-pool lane was missed and a custom card placed in a school pool got no lane. Iterating the pools WITH their key fixes
        // that; existing cards are unaffected (E7 verified the prefix equals the school for every pooled card, so SpellLane(key, id) == SpellLane(prefix, id) for them). School wins over
        // Universal (the school loop runs first and places every school-pool id at its school lane), then Universal-only ids fill in — exactly the old precedence.
        foreach (var (school, laneMap) in _spellPoolLane)
            foreach (var id in laneMap.Keys)
                if (!map.ContainsKey(id) && SpellLane(school, id) is int lane) map[id] = lane;
        foreach (var id in _spellUniversalLane.Keys)
            if (!map.ContainsKey(id) && Lane(_spellUniversalLane, id) is int lane) map[id] = lane;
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
        merged = MergeSpells(merged, pools);
        merged = MergeEnemies(merged, pools.EnemyEdits);   // last: a deck card may be any spell of the MERGED pack (edited or custom ones included)
        Attached.AddOrUpdate(merged, pools);
        return merged;
    }

    /// <summary>A pack made out of another one keeps its pools.</summary>
    internal static ContentPack Carry(ContentPack from, ContentPack to)
    {
        if (Of(from) is { } pools) Attached.AddOrUpdate(to, pools);
        return to;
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

    /// <summary>[E7b/U41] The pack with the edited and custom spells merged into <see cref="ContentPack.Spells"/> — the exact analogue of <see cref="MergeGear"/>: an edited spell (same id)
    /// REPLACES the pack card in place, a custom spell is appended after the card file's spells (card-file order then custom), and an edited id the pack lacks is added rather than lost.
    /// Each merged spell is first re-leveled to its website lane (the fixed <see cref="CardLanes"/>) by the SAME E7 overlay as every pooled card (<see cref="SpellPoolReader.ReLeveled"/>),
    /// so an edited pooled card re-levels to its lane and a custom in a pool takes that lane; a custom in no pool keeps its authored level. Existing pack cards (already leveled by the
    /// solo pack) are untouched — only the new spells are re-leveled. An edited spell changes the card for everyone in the run, enemies included (it is one pack).</summary>
    private static ContentPack MergeSpells(ContentPack pack, RunPools pools)
    {
        var edited = pools.EditedSpells;
        var custom = pools.CustomSpells;
        if (edited.Count == 0 && custom.Count == 0) return pack;
        var lanes = pools.CardLanes();
        var editedLeveled = SpellPoolReader.ReLeveled(edited, lanes);
        var customLeveled = SpellPoolReader.ReLeveled(custom, lanes);
        var editedById = editedLeveled.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.Last());
        var result = pack.Spells.Select(s => editedById.TryGetValue(s.Id, out var e) ? e : s).ToList();
        var have = result.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var s in editedLeveled) if (have.Add(s.Id)) result.Add(s);   // an edited id the pack does not have is added, not lost
        foreach (var s in customLeveled) if (have.Add(s.Id)) result.Add(s);   // new cards after the pack's, so card-file order then custom
        return pack with { Spells = result };
    }

    /// <summary>[P3.1] The pack with the file's enemy edits applied to its <see cref="ContentPack.Characters"/>, or the SAME pack when there are none (so a file without the section changes
    /// nothing). Per edit, never throwing: an id the pack lacks is skipped whole; a health that is missing or not above 0 keeps the card file's; a band that is missing either end or has
    /// from above to keeps the card file's (and a character with no roguelike block has no band to edit); a deck card whose spell is not in <paramref name="pack"/> is dropped and the rest
    /// kept, and a deck left with no card (or a character with no deck) keeps the original. School is not editable. Everything else of the character and its deck (limits, side deck) is kept.</summary>
    private static ContentPack MergeEnemies(ContentPack pack, IReadOnlyDictionary<string, EnemyEdit> edits)
    {
        if (edits.Count == 0) return pack;
        var spellIds = pack.Spells.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var result = pack.Characters.Select(c => edits.TryGetValue(c.Id, out var e) ? EditedEnemy(c, e, spellIds) : c).ToList();
        return pack with { Characters = result };
    }

    private static CharacterDef EditedEnemy(CharacterDef def, EnemyEdit edit, HashSet<string> spellIds)
    {
        var build = def.Build;
        if (edit.Health is int health && health > 0) build = build with { BaseMaxHealth = health };
        if (build.Deck is { } deck && edit.Deck is { } wanted)
        {
            var cards = wanted.Where(c => spellIds.Contains(c.SpellId)).ToList();
            if (cards.Count > 0) build = build with { Deck = deck with { Cards = cards } };
        }
        var roguelike = def.Roguelike;
        if (roguelike is not null && edit.BandFrom is int from && edit.BandTo is int to && from <= to)
            roguelike = roguelike with { BandFrom = from, BandTo = to };
        return def with { Build = build, Roguelike = roguelike };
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

    /// <summary>[F1] The run pack and the pool hash from raw pool-file bytes, or null when the bytes are not a readable pool file. Builds the pack EXACTLY as solo does
    /// (<see cref="SampleContent.PackWithLanes"/> over the live lanes, then <see cref="Apply"/>), so an online run reconstructs solo's RunPack byte-for-byte from the same bytes.
    /// The hash is the hex SHA-256 of the bytes themselves (the gate every computer compares), never of the parsed model. Never throws.</summary>
    public static (ContentPack RunPack, string Hash)? FromBytes(byte[] bytes)
    {
        if (bytes is null) return null;
        try
        {
            if (Parse(Encoding.UTF8.GetString(bytes)) is not { } pools) return null;
            var runPack = Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);
            string hash = Convert.ToHexString(SHA256.HashData(bytes));
            return (runPack, hash);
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
                GearList(gear, "edited"), GearList(gear, "custom"), Factors(Child(bazaar, "factors")),
                SpellList(spells, "edited"), SpellList(spells, "custom"), ReadLevelUps(Child(root, "levelUps")),
                ReadEnemyEdits(Child(root, "enemies")), ReadAmbush(Child(root, "ambush")),
                ReadSmallParty(Child(root, "smallParty")),
                Child(root, "mana") is { ValueKind: JsonValueKind.Object } mana && ReadWhole(mana, "afterFight", RunGear.ManaBack) is >= 0 and <= 100 and var back ? back : RunGear.ManaBack,
                ReadCareer(Child(root, "career")));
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

    /// <summary>[E10] <c>levelUps</c> = <c>{"rewardEvery":n,"healPercent":n}</c> (whole numbers; JSON may write 2.0 as 2). A missing, non-numeric or non-integer sub-key keeps the built-in value for
    /// that field; the result is always <see cref="LevelUps.Normalized"/> (rewardEvery below 1 becomes 1, healPercent is clamped to 0 to 100).</summary>
    private static LevelUps ReadLevelUps(JsonElement? el)
    {
        int every = LevelUps.BuiltIn.RewardEvery, heal = LevelUps.BuiltIn.HealPercent;
        if (el is { ValueKind: JsonValueKind.Object } obj)
        {
            every = ReadWhole(obj, "rewardEvery", every);
            heal = ReadWhole(obj, "healPercent", heal);
        }
        return LevelUps.Normalized(every, heal);
    }

    /// <summary>[0.8.4.4] See <see cref="Ambush"/>.</summary>
    private static AmbushEase ReadAmbush(JsonElement? el)
    {
        var ease = AmbushEase.BuiltIn;
        if (el is not { ValueKind: JsonValueKind.Object } obj) return ease;
        int Health(string name, int builtIn) => ReadWhole(obj, name, builtIn) is >= 1 and <= 100 and var n ? n : builtIn;
        bool slow = obj.TryGetProperty("slowPips", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : ease.SlowPips;
        return new(Health("threeHealth", ease.ThreeHealth), Health("fourHealth", ease.FourHealth), slow);
    }

    /// <summary>[user 2026-12-22] See <see cref="SmallParty"/>.</summary>
    private static SmallPartyHelp ReadSmallParty(JsonElement? el)
    {
        var help = SmallPartyHelp.BuiltIn;
        if (el is not { ValueKind: JsonValueKind.Object } obj) return help;
        int Within(string name, int builtIn, int least, int most) => ReadWhole(obj, name, builtIn) is var n && n >= least && n <= most ? n : builtIn;
        int Off(string name, int builtIn) => Within(name, builtIn, 0, 99);
        return new(Off("one", help.One), Off("two", help.Two), Off("three", help.Three), Within("goneAtLevel", help.GoneAtLevel, 2, 1000),
            Off("laterOne", help.LaterOne), Off("laterTwo", help.LaterTwo), Off("laterThree", help.LaterThree), Within("fullHealthUpTo", help.FullHealthUpTo, 0, int.MaxValue));
    }

    /// <summary>[user 2026-12-23] See <see cref="Career"/>.</summary>
    private static Careers.CareerNumbers ReadCareer(JsonElement? el)
    {
        var known = Careers.CareerNumbers.BuiltIn;
        if (el is not { ValueKind: JsonValueKind.Object } obj) return known;
        int Within(string name, int builtIn, int least, int most) => ReadWhole(obj, name, builtIn) is var n && n >= least && n <= most ? n : builtIn;
        var healing = obj.TryGetProperty("healing", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() switch
        {
            "totems" => Careers.CareerHealing.Totems, "wisps" => Careers.CareerHealing.Wisps, "none" => Careers.CareerHealing.None, _ => known.Healing,
        } : known.Healing;
        return new(Within("otherSchoolShare", known.OtherSchoolShare, 0, 100), Within("eliteShare", known.EliteShare, 0, 100), Within("gearDrop", known.GearDrop, 0, 100), Within("cardDrop", known.CardDrop, 0, 100),
            healing, Within("totemsPerIsland", known.TotemsPerIsland, 0, 2), Within("totemUses", known.TotemUses, 1, 9), Within("wispsPerIsland", known.WispsPerIsland, 0, 12), Within("wispPercent", known.WispPercent, 1, 100))
        {
            Health = new(Arc(1), Arc(2), Arc(3), Arc(4), Arc(5))
            {
                Two = Within("healthTwo", known.Health.Two, 0, 100), Three = Within("healthThree", known.Health.Three, 0, 100), FullUpTo = Within("healthFullUpTo", known.Health.FullUpTo, 0, 100000),
            },
        };
        Careers.ArcHealth Arc(int n)
        {
            var h = known.Health.For(n);
            return new(Within($"healthPath{n}", h.Path, 1, 100), Within($"healthRoom{n}", h.Room, 1, 100), Within($"healthBoss{n}", h.Boss, 1, 100), Within($"healthArcRoom{n}", h.ArcRoom, 1, 100), Within($"healthArcBoss{n}", h.ArcBoss, 1, 100));
        }
    }

    /// <summary>[P3.1] <c>enemies</c> -> character id to <see cref="EnemyEdit"/>. A non-object section or entry is skipped; a field that is not a whole number (or, for a deck card, has a
    /// non-string spell or copies below 1) is read as left out. Whether the character or spell exists is not known here — <see cref="MergeEnemies"/> checks that against the pack.</summary>
    private static Dictionary<string, EnemyEdit> ReadEnemyEdits(JsonElement? el)
    {
        var map = new Dictionary<string, EnemyEdit>(StringComparer.Ordinal);
        if (el is { ValueKind: JsonValueKind.Object } obj)
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                List<DeckCard>? deck = null;
                if (Child(prop.Value, "deck") is { ValueKind: JsonValueKind.Array } arr)
                {
                    deck = new List<DeckCard>();
                    foreach (var card in arr.EnumerateArray())
                        if (card.ValueKind == JsonValueKind.Object && card.TryGetProperty("spell", out var spell) && spell.ValueKind == JsonValueKind.String
                            && card.TryGetProperty("copies", out var copies) && copies.ValueKind == JsonValueKind.Number && copies.TryGetInt32(out int n) && n > 0)
                            deck.Add(new DeckCard(spell.GetString()!, n));
                }
                map[prop.Name] = new EnemyEdit(ReadInt(prop.Value, "health"), ReadInt(prop.Value, "bandFrom"), ReadInt(prop.Value, "bandTo"), deck);
            }
        return map;
    }

    private static int? ReadInt(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;

    private static int ReadWhole(JsonElement obj, string name, int fallback) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) && d >= int.MinValue && d <= int.MaxValue ? (int)Math.Round(d, MidpointRounding.AwayFromZero) : fallback;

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

    /// <summary>[E7b/U41] The spell objects under <c>spells.edited</c> / <c>spells.custom</c> (same shape as the card file's <c>spells</c>), each deserialised to a <see cref="SpellDto"/>
    /// and read with <see cref="SpellPoolReader"/> (which validates and maps); a malformed entry is skipped so the rest still read. Mirrors <see cref="GearList"/>.</summary>
    private static IReadOnlyList<Spell> SpellList(JsonElement? parent, string name)
    {
        var list = new List<Spell>();
        if (Child(parent, name) is { ValueKind: JsonValueKind.Array } arr)
            foreach (var el in arr.EnumerateArray())
            {
                var dto = JsonSerializer.Deserialize<SpellDto>(el.GetRawText(), GearOptions);
                if (dto is not null && SpellPoolReader.Read(dto) is { } spell) list.Add(spell);
            }
        return list;
    }
}
