using System.Security.Cryptography;
using System.Text.Json;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>[task 7.7, user 2026-12-21] The place of a guest in a roguelike run with others, kept at their own computer: with its <see cref="Secret"/> the host gives it back after the line was lost. No record: a record
/// would write the secret into any text made of it.</summary>
public sealed class KeptPlace
{
    /// <summary>Where the host is, as it was typed to join.</summary>
    public string Address { get; init; } = "";
    /// <summary>The run id at the host.</summary>
    public int Run { get; init; }
    /// <summary>Made by the host for this one player and this one run. Never shown and never written to a log.</summary>
    public string Secret { get; init; } = "";
    /// <summary>Whose place it is: the same name joins again.</summary>
    public string Player { get; init; } = "";
    /// <summary>The name of the host, for the button.</summary>
    public string Host { get; init; } = "";
    public DateTime SinceUtc { get; init; }
    /// <summary>It is a place in a match of Monster Lanes, not in a run.</summary>
    public bool Lanes { get; init; }

    /// <summary>[ours] The game tries by itself to come back, so long after the line was lost and then after each try: five tries in about the first half minute.</summary>
    public static readonly IReadOnlyList<TimeSpan> Waits = new[] { 1, 3, 5, 8, 10 }.Select(s => TimeSpan.FromSeconds(s)).ToArray();
    /// <summary>[ours] How long such a try waits for an answer.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);

    internal static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>Whether somebody sent the right secret; how long this takes says nothing about it.</summary>
    internal static bool IsRight(string? sent, string secret) =>
        sent is not null && sent.Length == secret.Length && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(sent), System.Text.Encoding.UTF8.GetBytes(secret));
}

/// <summary>[task 7.7] The <see cref="KeptPlace"/> of each player of this computer over a restart of the game: one small file for each name beside the player files (<c>place-&lt;key&gt;.json</c>), gone when the run is
/// over. A file that can not be read, or that is older than <see cref="MaxAge"/>, is no place.</summary>
public sealed class PlaceStore
{
    /// <summary>[ours] A host's game that nobody could reach for a day is not waited for any more.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    private readonly string _folder;

    public PlaceStore(string folder) => _folder = folder ?? throw new ArgumentNullException(nameof(folder));

    private string PathOf(string player) => Path.Combine(_folder, $"place-{PlayerName.Key(player)}.json");

    public KeptPlace? Find(string player)
    {
        try
        {
            string path = PathOf(player);
            if (!File.Exists(path)) return null;
            var place = JsonSerializer.Deserialize<KeptPlace>(File.ReadAllText(path));
            if (place is { Secret.Length: > 0 and <= 200, Host.Length: > 0 and <= PlayerName.MaxLength } && PlayerName.Same(place.Player, player) && GuestLobby.ParseAddress(place.Address, out _) is not null
                && DateTime.UtcNow - place.SinceUtc < MaxAge) return place;
            File.Delete(path);
            return null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>A place that can not be written is only kept until the game is closed.</summary>
    internal void Save(KeptPlace place)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(PathOf(place.Player), JsonSerializer.Serialize(place));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Forgets this place; another one of the same player (a newer run) stays.</summary>
    internal void Forget(KeptPlace place)
    {
        try { if (Find(place.Player) is { } kept && kept.Secret == place.Secret) File.Delete(PathOf(place.Player)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
