using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play;

/// <summary>A player on this computer: the username as it was first written, and every duel they finished (oldest first).</summary>
public sealed record Player(string Name, DateTime SinceUtc, IReadOnlyList<DuelRecord> Duels)
{
    public PlayerStats Stats => new(Duels);

    /// <summary>Every tournament they finished, oldest first.</summary>
    public IReadOnlyList<TournamentRecord>? Tournaments { get; init; }

    /// <summary>The id of the badge they wear under their name (<see cref="Badges"/>), or null for none.</summary>
    public string? Badge { get; init; }

    /// <summary>The plate trim they wear for each school, by school (<see cref="Badges.Looks"/>).</summary>
    public IReadOnlyDictionary<string, string>? Looks { get; init; }

    /// <summary>The highest roguelike floor (1 to 5) this player has cleared, 0 for none. Kept here, outside the run save, so a lost run does not lose it.</summary>
    public int RogueFloorsCleared { get; init; }

    /// <summary>[task 5.5] The highest floor cleared in a run with "Boss cheats" on: the floors the badges count. null = the same as <see cref="RogueFloorsCleared"/> (every file
    /// from before, and a player who never cleared a floor with cheats off).</summary>
    public int? RogueFloorsForBadges { get; init; }

    /// <summary>The full sets of school gear this player has worn in a Roguelike run, as "school.level" keys such as "ice.50" (<see cref="Badges.GearSetKey"/>), in
    /// the order first worn. Kept here, outside the run save, like <see cref="RogueFloorsCleared"/>, so a lost run does not lose it; only ever added to
    /// (<see cref="PlayerStore.RecordGearSet"/>). A file from before this field has none.</summary>
    public IReadOnlyList<string> GearSetsWorn { get; init; } = Array.Empty<string>();

    /// <summary>Every roguelike run they finished, alone or with others (one record a floor), won, lost or ended, oldest first (<see cref="PlayerStore.Add(Player, RunRecord, out bool)"/>, <see cref="RunHistoryStats"/>).
    /// A file from before this field has none.</summary>
    public IReadOnlyList<RunRecord> Runs { get; init; } = Array.Empty<RunRecord>();

    /// <summary>[items 10 and 11] The points earned by runs and not spent yet (<see cref="RunBank"/>).</summary>
    public int RunPoints { get; init; }

    /// <summary>[items 10 and 11] The gold in the stash, for the next runs, alone or with others.</summary>
    public int StashGold { get; init; }

    /// <summary>[0.8.4.4, task 6.1] The ids of every piece of gear this player ever found, won, bought or made in a Roguelike run, or started one with, in the order found, each once. Kept here,
    /// outside the run save, so a lost run does not lose it; only ever added to (<see cref="PlayerStore.Found"/>). A file from before this field has none.</summary>
    [JsonConverter(typeof(GearFoundJson))] public IReadOnlyList<string> GearFound { get; init; } = Array.Empty<string>();

    /// <summary>[0.8.4.4, task 6.2] What they wear in duels and tournaments: one set for each school and level (<see cref="Play.GearSets"/>, <see cref="PlayerStore.SaveGearSet"/>).</summary>
    [JsonConverter(typeof(GearSetsJson))] public IReadOnlyList<GearSet> GearSets { get; init; } = Array.Empty<GearSet>();

    /// <summary>[user 2026-12-29] What the wizards of career mode did for the badges (<see cref="Careers.CareerDeeds"/>), in the order done, each once. Kept here, outside the careers, so a deleted career
    /// does not lose it; only ever added to (<see cref="PlayerStore.Did"/>). A file from before this field has none.</summary>
    [JsonConverter(typeof(GearFoundJson))] public IReadOnlyList<string> CareerDeeds { get; init; } = Array.Empty<string>();

    /// <summary>[user 2026-12-29] The ids of every enemy of the Roguelike and of career mode they beat, in the order beaten, each once: these are the monster cards they own (<see cref="Unlocks.Owned"/>). Only ever added to.</summary>
    [JsonConverter(typeof(GearFoundJson))] public IReadOnlyList<string> Beaten { get; init; } = Array.Empty<string>();

    /// <summary>[user 2026-12-29] "Unlock everything" is on (<see cref="Unlocks"/>, <see cref="PlayerStore.SetAllOpen"/>).</summary>
    public bool AllOpen { get; init; }

    /// <summary>The gearsets changed while everything was unlocked. They count only then, over the ones of the same school and level in <see cref="GearSets"/>.</summary>
    [JsonConverter(typeof(GearSetsJson))] public IReadOnlyList<GearSet> OpenGearSets { get; init; } = Array.Empty<GearSet>();

    /// <summary>The seeds of the newest runs that were begun with everything unlocked: they bring nothing, also when they end later (<see cref="Unlocks.Counts"/>).</summary>
    public IReadOnlyList<int>? OpenRuns { get; init; }

    /// <summary>What a later version of the game saved here. All versions share the file, so it is written back as it was.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? FromLater { get; init; }

    private sealed class GearFoundJson() : WholeOnesJson<string>(id => id.Length > 0) { }
    private sealed class GearSetsJson() : WholeOnesJson<GearSet>(s => s is { School: not null, BySlot: not null } && s.BySlot.Values.All(id => id is not null)) { }
}

/// <summary>A list in the player's file of which the broken entries are left out, so an entry somebody changed by hand does not make the whole file unreadable. No list at all = an empty one.</summary>
internal abstract class WholeOnesJson<T>(Func<T, bool> whole) : JsonConverter<IReadOnlyList<T>> where T : class
{
    public override bool HandleNull => true;

    public override IReadOnlyList<T> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var json = JsonElement.ParseValue(ref reader);
        return json.ValueKind == JsonValueKind.Array ? json.EnumerateArray().Select(e => One(e, options)).OfType<T>().Distinct().ToArray() : Array.Empty<T>();
    }

    private T? One(JsonElement json, JsonSerializerOptions options)
    {
        try { return json.Deserialize<T>(options) is { } one && whole(one) ? one : null; }
        catch (JsonException) { return null; }
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<T> value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value.ToArray(), options);
}

/// <summary>
/// The players of this computer, one file each, in a folder the caller gives. There is no password: signing in says whose stats count,
/// it protects nothing. A file that cannot be read is put aside under another name and never written over.
/// </summary>
public sealed class PlayerStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _folder;

    public PlayerStore(string folder) => _folder = folder ?? throw new ArgumentNullException(nameof(folder));

    // The prefix keeps names such as "con" and "nul" away from Windows, which does not allow them as files.
    private string PathOf(string name) => Path.Combine(_folder, $"player-{PlayerName.Key(name)}.json");

    /// <summary>Everybody who has played here, last played first. Files that cannot be read are left out.</summary>
    public IReadOnlyList<Player> All()
    {
        try
        {
            if (!Directory.Exists(_folder)) return Array.Empty<Player>();
            return Directory.GetFiles(_folder, "player-*.json")
                .Select(Read).OfType<Player>()
                .OrderByDescending(p => p.Duels.Count > 0 ? p.Duels[^1].WhenUtc : p.SinceUtc).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<Player>();
        }
    }

    /// <summary>The player of this name, or null. Upper and lower case make no difference.</summary>
    public Player? Find(string name)
    {
        if (PlayerName.Clean(name, out _) is not { } clean) return null;
        return Read(PathOf(clean));
    }

    /// <summary>Signs somebody in: the player of this name, or a new one. Null with a reason when the name cannot be used or
    /// nothing can be saved.</summary>
    public Player? SignIn(string typed, out string? whyNot)
    {
        if (PlayerName.Clean(typed, out whyNot) is not { } name) return null;
        if (Find(name) is { } known) return known;

        // A file that is there but could not be read (another program holds it) is somebody's duels: never write over it.
        var player = new Player(name, DateTime.UtcNow, Array.Empty<DuelRecord>());
        if (!File.Exists(PathOf(name)) && Write(player)) return player;
        whyNot = "This player could not be opened or saved on this computer. Try again.";
        return null;
    }

    /// <summary>Adds a finished duel and saves it. Reads the file again first, so two open copies of the game do not lose each other's
    /// duels. Gives the player as they are now; <paramref name="saved"/> is false when the file could not be written.</summary>
    public Player Add(Player player, DuelRecord duel, out bool saved) =>
        Change(player, now => now with
        {
            Duels = now.Duels.Append(now.AllOpen ? duel with { AllOpen = true } : duel).ToArray(),
            Beaten = duel.AllOpen || duel.Beaten.All(now.Beaten.Contains) ? now.Beaten : now.Beaten.Union(duel.Beaten).ToArray(),
        }, out saved);

    /// <summary>Adds a finished tournament and saves it, like a duel.</summary>
    public Player Add(Player player, TournamentRecord tournament, out bool saved) =>
        Change(player, now => now with { Tournaments = (now.Tournaments ?? Array.Empty<TournamentRecord>()).Append(now.AllOpen ? tournament with { AllOpen = true } : tournament).ToArray() }, out saved);

    /// <summary>Adds a finished roguelike run and saves it, like a duel, with the points and the stashed gold it brings. A run that has a record already (its save could not be
    /// deleted, so it ended twice) is not paid again. It touches nothing else of the player: no duel, badge or duel statistic.</summary>
    public Player Add(Player player, RunRecord run, out bool saved) => Change(player, now =>
    {
        var runs = now.Runs ?? Array.Empty<RunRecord>();
        bool open = now.AllOpen || run.Seed is int seed && now.OpenRuns?.Contains(seed) == true;
        bool paid = open || run.Seed is null || runs.Any(r => IsSame(r, run));
        return now with { Runs = runs.Append(open ? run with { AllOpen = true } : run).ToArray(), RunPoints = now.RunPoints + (paid ? 0 : run.Points), StashGold = now.StashGold + (paid ? 0 : run.Stashed) };
    }, out saved);

    /// <summary>The same for a floor of a run with others: a floor that has a record already gets no second one, however often its page is shown or its save is played.</summary>
    public Player AddOnce(Player player, RunRecord run)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(run);
        bool Has(Player p) => (p.Runs ?? Array.Empty<RunRecord>()).Any(r => IsSame(r, run));
        if (Has(player)) return player;
        return Find(player.Name) is { } now && Has(now) ? now : Add(player, run, out _);
    }

    /// <summary>Two records of the same floor of the same run.</summary>
    private static bool IsSame(RunRecord a, RunRecord b) => a.Seed == b.Seed && a.Arc == b.Arc && string.Equals(a.School, b.School, StringComparison.OrdinalIgnoreCase);

    /// <summary>Takes what a new solo run was bought with out of the player's file. <paramref name="paid"/> is false, and nothing is taken, when the file has too little (another open copy of
    /// the game spent it) or could not be written.</summary>
    public Player Spend(Player player, RunUpgrades upgrades, int floor, out bool paid)
    {
        ArgumentNullException.ThrowIfNull(upgrades);
        bool enough = false;
        var after = Change(player, now =>
        {
            enough = RunBank.WhyNot(now.RunPoints, now.StashGold, upgrades, floor) is null;
            return enough ? now with { RunPoints = now.RunPoints - upgrades.Points, StashGold = now.StashGold - upgrades.Gold } : now;
        }, out bool saved);
        paid = enough && saved;
        return after;
    }

    /// <summary>Saves the badge and trims they chose, like a duel.</summary>
    public Player Dress(Player player, string? badge, IReadOnlyDictionary<string, string>? looks, out bool saved) =>
        Change(player, now => now with { Badge = badge, Looks = looks }, out saved);

    /// <summary>Saves that the player has cleared this many roguelike floors, like a duel. Floors are never un-cleared: a smaller number than the
    /// saved one changes nothing. <paramref name="forBadges"/> false (a run with "Boss cheats" off, task 5.5): the floors open all the same, but the badges keep counting
    /// the floors cleared before (<see cref="Player.RogueFloorsForBadges"/>).</summary>
    public Player SetRogueFloors(Player player, int floorsCleared, out bool saved, bool forBadges = true) =>
        Change(player, now => now with
        {
            RogueFloorsCleared = Math.Max(now.RogueFloorsCleared, floorsCleared),
            RogueFloorsForBadges = forBadges ? (now.RogueFloorsForBadges is int badge ? Math.Max(badge, floorsCleared) : null) : now.RogueFloorsForBadges ?? now.RogueFloorsCleared,
        }, out saved);

    /// <summary>Saves that the player has worn the full set of this key ("school.level", <see cref="Badges.GearSetKey"/>), like a duel. Sets are never un-worn: a key
    /// already there changes nothing, a new one is added after the others (case makes no difference).</summary>
    public Player RecordGearSet(Player player, string key, out bool saved)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Change(player, now => (now.GearSetsWorn ?? Array.Empty<string>()).Contains(key, StringComparer.OrdinalIgnoreCase)
            ? now : now with { GearSetsWorn = (now.GearSetsWorn ?? Array.Empty<string>()).Append(key.ToLowerInvariant()).ToArray() }, out saved);
    }

    /// <summary>Adds these pieces of gear to the ones the player has found, like a duel. A piece on the list already is not listed again; with nothing new the file is not written
    /// (<paramref name="saved"/> false).</summary>
    public Player Found(Player player, IEnumerable<string> gearIds, out bool saved)
    {
        ArgumentNullException.ThrowIfNull(gearIds);
        saved = false;
        var ids = gearIds.ToArray();
        if (player.AllOpen || ids.All(player.GearFound.Contains)) return player;
        if (Find(player.Name) is { } now && ids.All(now.GearFound.Contains)) return now;          // another open copy of the game, or a save of the run, wrote them
        return Change(player, now => now with { GearFound = now.GearFound.Union(ids).ToArray() }, out saved);
    }

    /// <summary>Adds what the player's wizards did in career mode, like <see cref="Found"/>: with nothing new the file is not written (<paramref name="saved"/> false).</summary>
    public Player Did(Player player, IEnumerable<string> deeds, out bool saved)
    {
        ArgumentNullException.ThrowIfNull(deeds);
        saved = false;
        var all = deeds.ToArray();
        if (player.AllOpen || all.All(player.CareerDeeds.Contains)) return player;
        if (Find(player.Name) is { } now && all.All(now.CareerDeeds.Contains)) return now;
        return Change(player, now => now with { CareerDeeds = now.CareerDeeds.Union(all).ToArray() }, out saved);
    }

    /// <summary>Saves a gearset, like a duel. It takes the place of the one of the same school and level; the others stay.</summary>
    public Player SaveGearSet(Player player, GearSet set, out bool saved)
    {
        ArgumentNullException.ThrowIfNull(set);
        IReadOnlyList<GearSet> With(IReadOnlyList<GearSet> sets) => sets.Where(s => !GearSets.IsFor(s, set.School, set.Level)).Append(set).ToArray();
        return Change(player, now => now.AllOpen ? now with { OpenGearSets = With(now.OpenGearSets) } : now with { GearSets = With(now.GearSets) }, out saved);
    }

    /// <summary>Adds these enemies to the ones the player has beaten, like <see cref="Found"/>: with nothing new the file is not written (<paramref name="saved"/> false).</summary>
    public Player Beat(Player player, IEnumerable<string> enemies, out bool saved)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(enemies);
        saved = false;
        var ids = enemies.ToArray();
        if (player.AllOpen || ids.All(player.Beaten.Contains)) return player;
        if (Find(player.Name) is { } now && ids.All(now.Beaten.Contains)) return now;
        return Change(player, now => now with { Beaten = now.Beaten.Union(ids).ToArray() }, out saved);
    }

    /// <summary>[user 2026-12-29] Turns "Unlock everything" on or off (<see cref="Unlocks"/>).</summary>
    public Player SetAllOpen(Player player, bool on, out bool saved) => Change(player, now => now with { AllOpen = on }, out saved);

    /// <summary>Marks a run as begun with everything unlocked (<see cref="Unlocks.Began"/>).</summary>
    internal Player OpenRun(Player player, int seed) =>
        Change(player, now => now with { OpenRuns = (now.OpenRuns ?? Array.Empty<int>()).Where(s => s != seed).Append(seed).TakeLast(Unlocks.MostOpenRuns).ToArray() }, out _);

    private Player Change(Player player, Func<Player, Player> change, out bool saved)
    {
        string path = PathOf(player.Name);
        var read = Read(path);
        bool mayWrite = read is not null || !File.Exists(path);
        var before = read ?? player;
        var now = change(before);
        if (before.AllOpen) now = Unlocks.AsBefore(now, before);
        saved = mayWrite && Write(now);
        return now;
    }

    private static Player? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var player = JsonSerializer.Deserialize<Player>(File.ReadAllText(path), Json);
            if (player?.Duels is not null && PlayerName.Clean(player.Name, out _) is not null && player.Duels.All(IsWhole))
                return player;
            PutAside(path);
        }
        catch (JsonException) { PutAside(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { }
        return null;
    }

    private static bool IsWhole(DuelRecord? d) =>
        d is { School: not null, Against: not null, PeopleAgainst: not null, PeopleWith: not null, Spells: not null };

    private static void PutAside(string path)
    {
        try { File.Move(path, $"{path}.broken-{DateTime.UtcNow:yyyyMMddHHmmssfff}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private bool Write(Player player)
    {
        string path = PathOf(player.Name);
        try
        {
            Directory.CreateDirectory(_folder);
            string temp = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(player, Json));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
