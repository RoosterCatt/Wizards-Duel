using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What a slot holds: a career, nothing, or a save that can not be read (<see cref="Problem"/>). <see cref="FromCopy"/>: the save was broken and its last good copy was used.</summary>
public sealed record CareerSlot(int Number, Career? Career, string? Problem, bool FromCopy)
{
    public bool IsEmpty => Career is null && Problem is null;
}

/// <summary>The careers of a player: seven slots, a file each (<c>career-&lt;player&gt;-&lt;slot&gt;.json</c>) beside the player files. Every change is written at once, beside the game (<see cref="SaveSoon"/>), through a temp file, and the save before it is kept as the
/// copy (<c>.bak</c>) a broken one goes back to. A broken slot never touches the other six.</summary>
public sealed class CareerStore
{
    public const int Slots = 7;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() },
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    };

    private readonly string _folder;

    public CareerStore(string folder) => _folder = folder ?? throw new ArgumentNullException(nameof(folder));

    /// <summary>For tests: called before a career goes to the disk.</summary>
    internal Action<string>? Writing { get; init; }

    // ---- beside the game ----

    /// <summary>What waits to be written into one file. The newest counts: what it overtakes is never written.</summary>
    private sealed class Line
    {
        public Action? Next;
        public bool Runs;
    }

    /// <summary>One for each file, whoever writes it, so two stores of the same folder never cross.</summary>
    private static readonly Dictionary<string, Line> Lines = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Writes the career without the game waiting for the disk. <paramref name="done"/> hears, on another thread, whether it could be written.</summary>
    public void SaveSoon(string player, int slot, Career career, Action<bool>? done = null)
    {
        ArgumentNullException.ThrowIfNull(career);
        string file = Path.GetFullPath(PathOf(player, slot));
        lock (Lines)
        {
            if (!Lines.TryGetValue(file, out var line)) Lines[file] = line = new Line();
            line.Next = () =>
            {
                bool saved = false;
                try { saved = Write(player, slot, career); }
                catch (Exception) { }           // on this thread nobody else would catch it, and the game must go on: it is told like any other failure
                done?.Invoke(saved);
            };
            if (line.Runs) return;
            line.Runs = true;
            new Thread(() => WriteAll(line)) { Name = "Saving", IsBackground = false }.Start();        // the program does not end before it is written
        }
    }

    private static void WriteAll(Line line)
    {
        while (true)
        {
            Action? next;
            lock (Lines)
            {
                (next, line.Next) = (line.Next, null);
                if (next is null)
                {
                    line.Runs = false;
                    Monitor.PulseAll(Lines);
                    return;
                }
            }
            next();
        }
    }

    /// <summary>Waits until everything of this slot is written.</summary>
    public void Settle(string player, int slot)
    {
        string file = Path.GetFullPath(PathOf(player, slot));
        lock (Lines)
            while (Lines.TryGetValue(file, out var line) && line.Runs) Monitor.Wait(Lines);
    }

    private string PathOf(string player, int slot) => slot is < 1 or > Slots ? throw new ArgumentOutOfRangeException(nameof(slot), slot, "There are seven slots.")
        : Path.Combine(_folder, $"career-{PlayerName.Key(player)}-{slot}.json");

    public IReadOnlyList<CareerSlot> All(string player) => Enumerable.Range(1, Slots).Select(n => Load(player, n)).ToArray();

    public CareerSlot Load(string player, int slot)
    {
        string path = PathOf(player, slot);
        Settle(player, slot);
        bool there = File.Exists(path), copy = File.Exists(path + ".bak");
        if (!there && !copy) return new CareerSlot(slot, null, null, false);
        string? problem = null;
        if (there && Read(path, out problem) is { } career) return new CareerSlot(slot, career, null, false);
        if (copy && Read(path + ".bak", out _) is { } last) return new CareerSlot(slot, last, null, true);
        return new CareerSlot(slot, null, problem ?? "This career is damaged (it cannot be read).", false);
    }

    /// <summary>Writes the career and waits for it. False when it could not be written.</summary>
    public bool Save(string player, int slot, Career career)
    {
        ArgumentNullException.ThrowIfNull(career);
        Settle(player, slot);
        return Write(player, slot, career);
    }

    private bool Write(string player, int slot, Career career)
    {
        string path = PathOf(player, slot);
        try
        {
            Writing?.Invoke(path);
            Directory.CreateDirectory(_folder);
            string temp = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(career, Json));
            if (File.Exists(path) && Read(path, out _) is not null) File.Copy(path, path + ".bak", overwrite: true);       // only a good save becomes the copy
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public bool Delete(string player, int slot)
    {
        Settle(player, slot);
        try
        {
            File.Delete(PathOf(player, slot));
            File.Delete(PathOf(player, slot) + ".bak");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Holds a slot for this window until it is given back. null when another window plays it.</summary>
    public IDisposable? Hold(string player, int slot)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            return new FileStream(PathOf(player, slot) + ".open", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static Career? Read(string path, out string? problem)
    {
        problem = null;
        try
        {
            string text = File.ReadAllText(path);
            using (var doc = JsonDocument.Parse(text))
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("version", out var v) && v.TryGetInt32(out int version) && version > Career.CurrentVersion)
                {
                    problem = "This career was saved by a newer version of the game.";
                    return null;
                }
            var career = JsonSerializer.Deserialize<Career>(text, Json);
            string? why = career is null ? "it is empty" : Broken(career);
            if (why is null) return career;
            problem = $"This career is damaged: {why}.";
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            problem = ex is JsonException ? "This career is damaged (it cannot be read)." : "This career could not be opened.";
        }
        return null;
    }

    /// <summary>Why a career makes no sense, or null. Also asked of one that a friend's game sends.</summary>
    internal static string? Broken(Career c)
    {
        if (c.Wizard is null || c.Places is null || c.Trained is null || c.Found is null || c.ClearedEasy is null || c.Totems is null || c.Cards is null || c.Bought is null || c.Market is null || c.Market.Any(m => m?.Spell is null || m.Seller is null)) return "a part is missing";
        if (RunStore.Whole(c.Wizard) is { } run) return run;
        if (!CareerMap.Knows(c.At) || c.Places.Keys.Any(p => !CareerMap.Knows(p))) return "it is at a place that does not exist";
        if (c.Places.Values.Any(p => p is null || p.Level is < 0 or > RunLevels.MaxLevel || p.Rooms is < 0 or > CareerLevels.DungeonRooms || p.Visit < 0 || p.Beaten is null || p.Chests is null || !double.IsFinite(p.Seen))) return "a place is broken";
        return c.PointsSpent < 0 || c.Fights < 0 || c.Trips < 0 || c.Rerolls < 0 || !double.IsFinite(c.X) || !double.IsFinite(c.Z) || c.Totems.Values.Any(n => n < 0) || c.Cards.Values.Any(n => n < 1) ? "a number is out of range" : null;
    }
}
