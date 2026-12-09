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

    public RunStore(string folder) => _folder = folder ?? throw new ArgumentNullException(nameof(folder));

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
            RecordSetWorn(player, run);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>[0.8.4.2, C9b] Both games save the run after every step and on Save, always into the folder of the player files, so this is the one place both reach:
    /// a run that is saved wearing a full set of school gear puts that set in the player's file (<see cref="RunGear.RecordSetWorn"/>, the starter pack, as both games
    /// play). Does nothing for a player with no file, for a run of another pack, or when the set is there already; never fails the save.</summary>
    private void RecordSetWorn(string player, Run run)
    {
        try
        {
            var players = new PlayerStore(_folder);
            if (players.Find(player) is { } found) RunGear.RecordSetWorn(players, found, run, SampleContent.StarterPack, out _);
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
    private static string? Whole(Run r)
    {
        if (r.Version != Run.CurrentVersion) return "another version";
        if (r.Arc < 1 || r.Arc > Arcs.All.Count) return "its floor is not one of the five";
        if (r.Level < 1 || r.Level > RunLevels.MaxLevel) return "its level is out of range";
        if (!DuelSetup.Schools.Contains(r.School, StringComparer.OrdinalIgnoreCase)) return "its school is unknown";
        if (r.Xp < 0 || r.Gold < 0 || r.Health < 1) return "a number is out of range";
        if (r.Map.Nodes.Count == 0 || r.Map.Nodes.Any(n => n.Next is null)) return "its map is empty or broken";
        var ids = r.Map.Nodes.Select(n => n.Id).ToHashSet();
        if (r.At is { } at && !ids.Contains(at)) return "it is on a map place that does not exist";
        if (r.Done.Any(d => !ids.Contains(d))) return "it has finished a map place that does not exist";
        if (r.Collection.Values.Any(c => c < 0)) return "a card count is below zero";
        return null;
    }
}
