using System.Text.Json;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Sound;

/// <summary>
/// Which songs play where, when the player says so on the Music page of the site (docs/gear-site/music.html): <c>&lt;MyDocuments&gt;/WizardsDuel/music/music.json</c>, songs of their own beside it.
/// A place the file does not name, or whose songs are all gone, keeps the game's songs; a place it names with no songs is silent. Only for this computer: no duel and nobody else ever hears of it.
/// </summary>
public sealed class SongChoice
{
    public const string FileName = "music.json", OwnPrefix = "own/";
    private const string Format = "wizardsduel-music";
    private const int Arcs = 5;

    private readonly Dictionary<string, IReadOnlyList<string>> _places;

    private SongChoice(Dictionary<string, IReadOnlyList<string>> places) => _places = places;

    /// <summary>Where the game looks for it.</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WizardsDuel", "music");

    /// <summary>The choice in a folder, null when there is none that can be read.</summary>
    /// <param name="songs">The songs the game has in it.</param>
    public static SongChoice? Load(string folder, IReadOnlyList<string> songs)
    {
        try { return Parse(File.ReadAllText(Path.Combine(folder, FileName)), songs, n => File.Exists(Path.Combine(folder, n))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <param name="hasOwn">Whether a song of the player's own is there, by its file name.</param>
    public static SongChoice? Parse(string json, IReadOnlyList<string> songs, Func<string, bool> hasOwn)
    {
        ArgumentNullException.ThrowIfNull(songs);
        ArgumentNullException.ThrowIfNull(hasOwn);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String || format.GetString() != Format
                || !root.TryGetProperty("places", out var places) || places.ValueKind != JsonValueKind.Object) return null;
            var known = new HashSet<string>(songs, StringComparer.Ordinal);
            var made = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var place in places.EnumerateObject())
            {
                if (place.Value.ValueKind != JsonValueKind.Array) continue;
                var said = place.Value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).Distinct(StringComparer.Ordinal).ToArray();
                var there = said.Where(s => known.Contains(s) || (OwnFile(s) is { } file && hasOwn(file))).ToArray();
                if (there.Length > 0 || place.Value.GetArrayLength() == 0) made[place.Name] = there;
            }
            return new SongChoice(made);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The file name of one of the player's own songs, null for a song of the game and for anything that would leave the folder.</summary>
    public static string? OwnFile(string song)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (!song.StartsWith(OwnPrefix, StringComparison.Ordinal)) return null;
        string name = song[OwnPrefix.Length..];
        return name.Length == 0 || name.IndexOfAny(['/', '\\', ':']) >= 0 || name is "." or ".." ? null : name;
    }

    /// <summary>The songs of a scene, null when the choice says nothing about it.</summary>
    public IReadOnlyList<string>? Fitting(IReadOnlyList<string> songs, SongScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (Jukebox.IslandFights(songs, scene).Count > 0)       // the page knows only the fights of arcs: an island keeps its own songs, unless the player wants silence there
            return _places.TryGetValue(Name(scene), out var said) && said.Count == 0 ? said : null;
        if (scene.Place != SongPlace.Fight || scene.Arc > 0) return _places.GetValueOrDefault(Name(scene));
        var all = Enumerable.Range(1, Arcs).Select(a => new SongScene(SongPlace.Fight, a)).ToArray();      // a duel outside a run: any arc's
        return all.Any(s => _places.ContainsKey(Name(s))) ? all.SelectMany(s => Fitting(songs, s) ?? Jukebox.Fitting(songs, s)).Distinct(StringComparer.Ordinal).ToArray() : null;
    }

    /// <summary>The songs that may follow one in a fight, null when the choice says nothing about it.</summary>
    public IReadOnlyList<string>? Following(IReadOnlyList<string> songs, string song, SongScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var arcs = scene.Arc > 0 ? new[] { Arc(scene) } : Enumerable.Range(1, Arcs);
        foreach (int arc in arcs)
            if (Fitting(songs, new(SongPlace.Fight, arc)) is { } here && here.Contains(song)) return here.Where(s => s != song).ToArray();
        return null;
    }

    /// <summary>What the choice says about the faint noise of a scene that has the noise <paramref name="usual"/>.</summary>
    public string? AirOf(SongScene scene, string? usual)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (usual is null) return null;
        string place = usual.StartsWith("Shared/", StringComparison.Ordinal) ? scene.Room == EventKind.Bazaar ? "noise-bazaar" : "noise-campfire" : $"noise{Arc(scene)}";
        return _places.TryGetValue(place, out var said) ? said.FirstOrDefault() : usual;
    }

    /// <summary>The short tune for something (<c>won</c>, <c>lost</c>, <c>boss</c>, <c>floor</c>), null for none.</summary>
    public string? Tune(string what, string usual) => _places.TryGetValue("tune-" + what, out var said) ? said.FirstOrDefault() : usual;

    private static int Arc(SongScene scene) => Math.Clamp(scene.Arc, 1, Arcs);

    private static string Name(SongScene scene) => scene.Place switch
    {
        SongPlace.Explore => $"explore{(scene.Arc <= 0 ? Arcs : Arc(scene))}",
        SongPlace.Fight => $"fight{Arc(scene)}",
        SongPlace.Lobby => "lobby",
        SongPlace.Lanes => "lanes",
        _ => "menu",
    };

    /// <summary>A .wav file as the mixer wants it: left and right by turns. Only what the Music page writes: 16 bits, 44,100 a second, one or two channels.</summary>
    public static short[] Wave(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        bool Tag(int at, string tag) => at + 4 <= file.Length && tag.Select((c, i) => file[at + i] == c).All(same => same);
        if (file.Length < 12 || !Tag(0, "RIFF") || !Tag(8, "WAVE")) throw new InvalidDataException("Not a .wav file.");
        int channels = 0;
        for (long at = 12; at + 8 <= file.Length;)
        {
            int here = (int)at;
            long size = BitConverter.ToUInt32(file, here + 4), body = at + 8;
            if (Tag(here, "fmt ") && size >= 16 && body + 16 <= file.Length)
            {
                channels = BitConverter.ToInt16(file, here + 10);
                if (BitConverter.ToInt16(file, here + 8) != 1 || channels is < 1 or > 2 || BitConverter.ToInt32(file, here + 12) != Clip.Rate || BitConverter.ToInt16(file, here + 22) != 16)
                    throw new InvalidDataException("Another kind of .wav file.");
            }
            else if (Tag(here, "data") && channels > 0)
            {
                int frames = (int)(Math.Min(size, file.Length - body) / (2 * channels));
                if (frames < 2) break;
                var made = new short[frames * 2];
                for (int i = 0; i < made.Length; i++) made[i] = BitConverter.ToInt16(file, (int)body + 2 * (channels == 2 ? i : i / 2));
                return made;
            }
            at = body + size + (size & 1);
        }
        throw new InvalidDataException("A .wav file without sound.");
    }
}
