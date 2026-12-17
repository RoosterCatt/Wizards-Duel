using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>What Hard has learned about one player's habits, kept between fights: the CUMULATIVE raw counts of every fight against Hard
/// (<see cref="HabitCounts"/>, so fights add up exactly) and how many fights those were. Counts and averages only, never a replay.</summary>
public sealed record HabitRecord(string Name, int Fights, HabitCounts Counts)
{
    /// <summary>The picture of this player that seeds Hard's model of them.</summary>
    [JsonIgnore] public HabitPrior Prior => (Counts ?? HabitCounts.None).ToPrior();

    /// <summary>What a later version of the game saved here. All versions share the file, so it is written back as it was.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? FromLater { get; init; }
}

/// <summary>
/// Hard's memory of the players of this computer (Task 2.3), one file each, <c>habit-&lt;name&gt;.json</c>, in a folder the caller gives
/// (the same way <see cref="PlayerStore"/> keeps <c>player-&lt;name&gt;.json</c>). Each fight against Hard that a person was in is
/// added to that person's record (<see cref="Merge"/>); the next fight starts Hard from <see cref="Prior"/>. A file that cannot be read
/// is put aside and counts as no record, so it never throws and never blocks a duel. <see cref="Forget"/> deletes the record.
///
/// <para><b>Never read mid-fight.</b> The host reads it when it BUILDS a plan (<see cref="Seed"/>); the prior then travels in the plan.
/// A guest never seeds a hosted fight from its own file.</para>
/// </summary>
public sealed class HabitStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _folder;

    public HabitStore(string folder) => _folder = folder ?? throw new ArgumentNullException(nameof(folder));

    // The prefix keeps names such as "con" and "nul" away from Windows, which does not allow them as files.
    private string PathOf(string name) => Path.Combine(_folder, $"habit-{PlayerName.Key(name)}.json");

    /// <summary>The record of this player, or null when Hard has learned nothing yet (or the file cannot be read).</summary>
    public HabitRecord? Find(string? name) => PlayerName.Clean(name, out _) is { } clean ? Read(PathOf(clean)) : null;

    /// <summary>Hard's picture of this player: an EMPTY prior when there is no record, never null and never an exception.</summary>
    public HabitPrior Prior(string? name) => Find(name)?.Prior ?? HabitCounts.None.ToPrior();

    /// <summary>The prior to put into a plan, or null when Hard knows nothing yet (so a plan of a new player carries nothing).</summary>
    public HabitPrior? PriorForPlan(string? name) => Find(name) is { Fights: > 0 } record ? record.Prior : null;

    /// <summary>Adds one finished fight's observations of <paramref name="name"/> to their record and saves it. Reads the file again first,
    /// so two open copies of the game do not lose each other's fights. Nothing seen = nothing changes. Null when the name cannot be used or
    /// nothing was saved; the record as it is now otherwise.</summary>
    public HabitRecord? Merge(string? name, HabitCounts fight)
    {
        ArgumentNullException.ThrowIfNull(fight);
        if (PlayerName.Clean(name, out _) is not { } clean) return null;
        string path = PathOf(clean);
        var read = Read(path);
        // A file that is there but could not be read (another program holds it) is somebody's record: never write over it.
        if (read is null && File.Exists(path)) return null;
        if (fight.IsEmpty) return read;
        var now = read is null
            ? new HabitRecord(clean, 1, fight)
            : read with { Fights = read.Fights + 1, Counts = read.Counts.Plus(fight) };
        return Write(now) ? now : null;
    }

    /// <summary>"Forget me": deletes this player's record. True when there is none afterwards.</summary>
    public bool Forget(string? name)
    {
        if (PlayerName.Clean(name, out _) is not { } clean) return false;
        try
        {
            File.Delete(PathOf(clean));          // no error when the file is not there
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The plan with the prior of every person at a seat, from this store, when some computer wizard of the plan is Hard. The HOST does
    /// this once, when it makes the plan; the priors then travel in the plan to every computer, so all of them start Hard from the same
    /// numbers. A plan with no Hard seat, or a person Hard knows nothing about, comes back unchanged. A seat that already has a prior keeps it.</summary>
    public DuelPlan Seed(DuelPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.SideA.Concat(plan.SideB).Any(s => s.Person is null && s.Difficulty == Difficulty.Hard)) return plan;
        SeatPlan[] Side(IReadOnlyList<SeatPlan> seats) => seats.Select(s =>
            s.Person is { Length: > 0 } person && s.Prior is null && PriorForPlan(person) is { } prior ? s with { Prior = prior } : s).ToArray();
        return plan with { SideA = Side(plan.SideA), SideB = Side(plan.SideB) };
    }

    private static HabitRecord? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var record = JsonSerializer.Deserialize<HabitRecord>(File.ReadAllText(path), Json);
            if (IsWhole(record)) return record;
            PutAside(path);
        }
        catch (JsonException) { PutAside(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { }
        return null;
    }

    private static bool IsWhole(HabitRecord? r) =>
        r is { Counts: { } c } && PlayerName.Clean(r.Name, out _) is not null && r.Fights >= 0
        && c.Casts >= 0 && c.Attacks >= 0 && c.PipSum >= 0 && c.Shields >= 0 && c.Heals >= 0 && c.Blades >= 0
        && c.Schools.Values.All(v => v >= 0) && double.IsFinite(c.PipSum)
        && c.DamagePerPipSum >= 0 && c.DamagePerPipN >= 0 && double.IsFinite(c.DamagePerPipSum);

    private static void PutAside(string path)
    {
        try { File.Move(path, $"{path}.broken-{DateTime.UtcNow:yyyyMMddHHmmssfff}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private bool Write(HabitRecord record)
    {
        string path = PathOf(record.Name);
        try
        {
            Directory.CreateDirectory(_folder);
            string temp = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(record, Json));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
