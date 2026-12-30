using ArcanaDuel.Content;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// The saved run of each player, one file each (<c>rogue-&lt;key&gt;.json</c>) beside the player files, in the folder the caller gives. Like
/// <see cref="PlayerStore"/>: written through a temp file, and a file that cannot be used is never written over. Save only after a step has
/// FINISHED: what is loaded is always the run as it was before the step in progress (a quit or crash in the middle of an event loses only that event).
/// </summary>
public sealed class RunStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        // A save with a field missing (or null where a value is needed) is damaged, not "all zeros".
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    private readonly string _folder;
    private readonly Func<DateTime> _clock;

    /// <summary>[U40, ours] How many copies of one player's run (<see cref="SaveCopy"/>) are kept: the newest 20, the oldest beyond that are deleted.</summary>
    public const int MaxCopies = 20;

    /// <summary>The folder (inside the save folder) that holds the copies of <see cref="SaveCopy"/>, so they never sit among the live saves (<c>rogue-*.json</c>).</summary>
    public const string CopiesFolder = "run-copies";

    /// <param name="folder">Where the saves are.</param>
    /// <param name="clock">The time a copy is named by (UTC, so the order of names is the order in time). Default: the clock; a test gives its own.</param>
    public RunStore(string folder, Func<DateTime>? clock = null)
    {
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    private string PathOf(string player) => Path.Combine(_folder, $"rogue-{PlayerName.Key(player)}.json");

    /// <summary>The floors a new run may start on: from 1 up to the floor after the highest one cleared, never past 5 (user: start on the floor you
    /// failed, or on the next one after the highest you cleared).</summary>
    public static IReadOnlyList<int> StartableFloors(int floorsCleared) =>
        Enumerable.Range(1, Math.Min(Math.Max(floorsCleared, 0) + 1, Arcs.All.Count)).ToArray();

    /// <summary>True when this player has a save file (usable or not).</summary>
    public bool Exists(string player) => File.Exists(PathOf(player));

    /// <summary>Writes the run. False (and nothing written) when the file cannot be written, or when a save is already there that cannot be loaded:
    /// that one is somebody's run, so the caller offers to <see cref="Delete"/> it first.</summary>
    public bool Save(string player, Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        string path = PathOf(player);
        try
        {
            if (File.Exists(path) && !TryLoad(player, out _, out _)) return false;
            Directory.CreateDirectory(_folder);
            string temp = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(run, Json));
            File.Move(temp, path, overwrite: true);
            RecordForPlayer(player, run);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>[U40, ours, setting "Keep a copy of the run save at every reward pick"] Writes <paramref name="run"/> as a COPY, never over the live save:
    /// <c>run-copies\rogue-&lt;key&gt;.&lt;yyyyMMdd-HHmmss-fff&gt;-&lt;nnn&gt;.json</c> (UTC; the number counts copies that share a millisecond, so two never collide and the names sort in the
    /// order they were written), then deletes the oldest copies of this player beyond <see cref="MaxCopies"/>. The live save, and every other player's copies, are left as they are.
    /// False (never throws) when the copy could not be written; the caller goes on, it is only for inspecting a lost pick.</summary>
    public bool SaveCopy(string player, Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        try
        {
            string dir = Path.Combine(_folder, CopiesFolder);
            Directory.CreateDirectory(dir);
            string prefix = $"rogue-{PlayerName.Key(player)}.";
            string stamp = _clock().ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
            // One more than the highest number already given to this stamp (not the count: a pruned copy would free its number and the next one would write over its neighbour).
            int seq = 1 + CopiesOf(dir, player).Where(f => Path.GetFileName(f).StartsWith(prefix + stamp + "-", StringComparison.Ordinal))
                .Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[^3..], System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();
            string path = Path.Combine(dir, $"{prefix}{stamp}-{seq:D3}.json");
            string temp = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(run, Json));
            File.Move(temp, path, overwrite: true);
            var copies = CopiesOf(dir, player);
            foreach (string old in copies.Take(Math.Max(0, copies.Count - MaxCopies))) File.Delete(old);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>This player's copies in <see cref="CopiesFolder"/>, oldest first (the names sort in time). Only a name of exactly the shape <see cref="SaveCopy"/> writes counts, so another
    /// player's copies (<c>rogue-bob.</c> against <c>rogue-bob.x.</c>) and stray files are never touched.</summary>
    private static List<string> CopiesOf(string dir, string player)
    {
        var shape = new System.Text.RegularExpressions.Regex($@"^rogue-{System.Text.RegularExpressions.Regex.Escape(PlayerName.Key(player))}\.\d{{8}}-\d{{6}}-\d{{3}}-\d{{3}}\.json$");
        return Directory.GetFiles(dir, "rogue-*.json").Where(f => shape.IsMatch(Path.GetFileName(f))).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>[0.8.4.2, C9b] Both games save the run after every step and on Save, always into the folder of the player files, so this is the one place both reach:
    /// a run that is saved wearing a full set of school gear puts that set in the player's file (<see cref="RunGear.RecordSetWorn"/>, the starter pack, as both games
    /// play), and every piece the run ever had goes on the player's list (<see cref="RunGear.RecordFound"/>, task 6.1). Does nothing for a player with no file, for a run of another pack, or when all
    /// of it is there already; never fails the save.</summary>
    private void RecordForPlayer(string player, Run run)
    {
        try
        {
            var players = new PlayerStore(_folder);
            if (players.Find(player) is { } me && Unlocks.Began(players, me, run) is var found) RunGear.RecordFound(players, RunGear.RecordSetWorn(players, found, run, SampleContent.StarterPack, out _), run, out _);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// True with the run when there is a save that can be used. False with <paramref name="run"/> null otherwise: <paramref name="problem"/> is null
    /// when there is simply no save, and a sentence in plain words when a file is there but cannot be loaded (damaged, a field missing, another
    /// version, unreadable). Never throws, never deletes or changes the file: the caller offers to delete it.
    /// </summary>
    public bool TryLoad(string player, out Run? run, out string? problem)
    {
        run = null;
        problem = null;
        string path = PathOf(player);
        try
        {
            if (!File.Exists(path)) return false;
            string text = File.ReadAllText(path);
            using (var doc = JsonDocument.Parse(text))
            {
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("version", out var v)
                    && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int version) && version != Run.CurrentVersion)
                {
                    problem = $"This run was saved by another version of the game (save version {version}, this game reads {Run.CurrentVersion}).";
                    return false;
                }
            }
            var loaded = JsonSerializer.Deserialize<Run>(text, Json);
            string? why = loaded is null ? "it is empty" : Whole(loaded);
            if (why is not null)
            {
                problem = $"This saved run is damaged: {why}.";
                return false;
            }
            run = loaded;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            problem = ex is JsonException ? "This saved run is damaged (it cannot be read)." : "This saved run could not be opened.";
            return false;
        }
    }

    /// <summary>Removes the save (a lost run, or the player chose to delete a broken one). False when the file could not be removed.</summary>
    public bool Delete(string player)
    {
        try
        {
            File.Delete(PathOf(player));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Null when the run makes sense, else why not (numbers out of range, an unknown school, a map place that does not exist).</summary>
    internal static string? Whole(Run r)
    {
        if (r.Version != Run.CurrentVersion) return "another version";
        if (r.Arc < 1 || r.Arc > Arcs.All.Count) return "its floor is not one of the five";
        if (r.Level < 1 || r.Level > RunLevels.MaxLevel) return "its level is out of range";
        if (!DuelSetup.Schools.Contains(r.School, StringComparer.OrdinalIgnoreCase)) return "its school is unknown";
        if (r.Xp < 0 || r.Gold < 0 || r.Health < 1 || r.Stashed < 0 || r.Mana < 0 || r.ManaShare is { Mana: < 0 } or { Most: < 0 } || r.Bottles is < 1 or > RunPotion.MostBottles || r.FullBottles < 0 || r.FullBottles > r.Bottles || r.Score is null || r.FloorsDone is null || r.FloorsDone.Any(f => f is null)) return "a number is out of range";
        if (r.Map.Nodes.Count == 0 || r.Map.Nodes.Any(n => n.Next is null)) return "its map is empty or broken";
        var ids = r.Map.Nodes.Select(n => n.Id).ToHashSet();
        if (r.At is { } at && !ids.Contains(at)) return "it is on a map place that does not exist";
        if (r.Done.Any(d => !ids.Contains(d))) return "it has finished a map place that does not exist";
        if (r.Collection.Values.Any(c => c < 0)) return "a card count is below zero";
        return null;
    }
}
