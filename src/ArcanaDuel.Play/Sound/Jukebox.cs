using System.Reflection;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Sound;

public enum SongPlace { Menu, Lobby, Explore, Fight }

/// <summary>Where the player is, as far as the music cares. <see cref="Arc"/> is 0 outside a run; <see cref="Room"/> is the room of a run, if it is one with something to it.
/// <see cref="At"/> is the place of the career map, null outside career mode.</summary>
public sealed record SongScene(SongPlace Place, int Arc = 0, EventKind? Room = null, string? At = null)
{
    /// <summary>The scene of a page, by its name (both versions of the game name their pages alike). null = the music goes on as it is.</summary>
    /// <param name="arc">The arc of the run that is on, 0 for none.</param>
    /// <param name="runFight">The duel on the screen belongs to that run.</param>
    public static SongScene? For(string page, int arc, bool runFight, EventKind? room) => page switch
    {
        "DuelScreen" => new(SongPlace.Fight, runFight ? arc : 0, runFight && room == EventKind.Boss ? room : null),
        "RunMapPage" or "RewardPickPage" or "StartGearPage" => new(SongPlace.Explore, Math.Max(1, arc)),
        "RunEventPage" or "RogueBoardPage" => new(SongPlace.Explore, Math.Max(1, arc), room is EventKind.Bazaar or EventKind.Campfire ? room : null),
        "LobbyScreen" or "RogueLobbyScreen" or "TournamentScreen" or "OthersPage" or "DraftPage" => new(SongPlace.Lobby),
        "DeckEditor" or "DeckPage" or "CardPage" or "GearSetPage" or "LineLostPage" => null,       // opened from everywhere: whatever plays there goes on
        _ => new(SongPlace.Menu),
    };

    /// <summary>The scene of a page while a career is played. The square is home and has the quiet songs; an island has those of the arc it leads to.</summary>
    /// <param name="fight">What is fought, null for nothing.</param>
    public static SongScene? ForCareer(string page, CareerPlace place, CareerFightKind? fight)
    {
        ArgumentNullException.ThrowIfNull(place);
        return page switch
        {
            "DuelScreen" when fight == CareerFightKind.Bet => new(SongPlace.Fight, At: place.Id),
            "DuelScreen" => new(SongPlace.Fight, place.Stretch, fight == CareerFightKind.Boss ? EventKind.Boss : null, place.Id),
            "CareerScreen" or "RunEventPage" => new(place.Kind == PlaceKind.Square ? SongPlace.Lobby : SongPlace.Explore, place.Kind == PlaceKind.Square ? 0 : place.Stretch,
                page == "RunEventPage" ? EventKind.Bazaar : null, place.Id),
            _ => For(page, 0, false, null),
        };
    }
}

/// <summary>
/// Plays the songs that are built into the game: the menu's, each arc's own while its floor is explored, and its fight songs in a fight.
/// In a fight chance picks the first song, and at the end of each the next one of that arc follows without a gap (they are written for that: one speed, one key).
/// Elsewhere a song goes round twice, then another one of the same place comes. Without songs (a build without the Sounds folder) it plays <see cref="Music"/>.
/// </summary>
public sealed class Jukebox
{
    private const string Prefix = "song/";
    private readonly Assembly _from;
    private readonly string[] _songs;
    private readonly Mixer _mixer;
    private readonly Action _wake;
    private readonly Random _dice = new();          // only for the music: no duel ever looks here
    private readonly Dictionary<Sfx, Clip> _tunes = new();
    private readonly AutoResetEvent _asked = new(false);
    private readonly object _lock = new();
    private SongScene _scene = new(SongPlace.Menu);
    private Clip? _bossTune, _floorTune;
    private int _floor;
    private double _left;       // how long the song that plays still has; only the jukebox's own thread looks

    /// <param name="from">The program the songs are in.</param>
    /// <param name="wake">Tells the speaker that there is something to play.</param>
    public Jukebox(Assembly from, Mixer mixer, Action wake)
    {
        ArgumentNullException.ThrowIfNull(from);
        (_from, _mixer, _wake) = (from, mixer, wake);
        _songs = Songs(from);
        new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Jukebox" }.Start();
    }

    /// <summary>The songs a program has in it, by the names they have in the Sounds folder.</summary>
    public static string[] Songs(Assembly from)
    {
        ArgumentNullException.ThrowIfNull(from);
        return from.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Select(n => n[Prefix.Length..].Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>The songs that fit a scene, the one that should come first at the front.</summary>
    public static IReadOnlyList<string> Fitting(IReadOnlyList<string> songs, SongScene scene)
    {
        ArgumentNullException.ThrowIfNull(songs);
        ArgumentNullException.ThrowIfNull(scene);
        IEnumerable<string> Of(int arc, string kind) => songs.Where(s => s.StartsWith($"Arc {arc} - ", StringComparison.Ordinal) && s.Contains($"/{kind} ", StringComparison.Ordinal));
        int most = Enumerable.Range(1, 20).LastOrDefault(a => Of(a, "Combat").Any());
        int arc = Math.Min(scene.Arc <= 0 ? most : scene.Arc, most);      // an arc that has no songs yet has those of the last one that does
        return (scene.Place switch
        {
            SongPlace.Explore => Of(arc, "Explore"),
            SongPlace.Fight => scene.Arc > 0 ? Of(arc, "Combat") : Enumerable.Range(1, most).SelectMany(a => Of(a, "Combat")),       // a duel outside a run: any arc's
            SongPlace.Lobby => songs.Where(s => s.StartsWith("Menu/", StringComparison.Ordinal)).OrderBy(s => !s.Contains("Friends", StringComparison.Ordinal)),
            _ => songs.Where(s => s.StartsWith("Menu/", StringComparison.Ordinal)),
        }).ToArray();
    }

    /// <summary>The songs that may follow one in a fight: the others of its arc.</summary>
    public static IReadOnlyList<string> Following(IReadOnlyList<string> songs, string song)
    {
        ArgumentNullException.ThrowIfNull(songs);
        ArgumentNullException.ThrowIfNull(song);
        string arc = song[..(song.IndexOf('/', StringComparison.Ordinal) + 1)];
        return songs.Where(s => s != song && s.StartsWith(arc + "Combat ", StringComparison.Ordinal)).ToArray();
    }

    /// <summary>The faint noise under the music of a scene, null for none.</summary>
    public static string? AirOf(IReadOnlyList<string> songs, SongScene scene)
    {
        ArgumentNullException.ThrowIfNull(songs);
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.Arc <= 0 && scene.At is null) return null;
        string? room = songs.FirstOrDefault(s => s == scene.Room switch { EventKind.Bazaar => "Shared/Bazaar - faint noise.ogg", EventKind.Campfire => "Shared/Campfire - faint noise.ogg", _ => "" });
        if (room is not null || (scene.At is { } at && CareerMap.For(at).Kind != PlaceKind.Arc)) return room;        // the noise of an arc is its house's: not for the islands
        return songs.LastOrDefault(s => s.EndsWith("/Background - faint noise.ogg", StringComparison.Ordinal) && Enumerable.Range(1, scene.Arc).Any(a => s.StartsWith($"Arc {a} - ", StringComparison.Ordinal)));
    }

    /// <summary>The player is somewhere else now. The same place again changes nothing.</summary>
    public void Go(SongScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        lock (_lock)
        {
            if (scene == _scene) return;
            if (scene.At is not null) _floor = 0;       // the islands are no floors of a run
            else if (scene.Place == SongPlace.Explore && scene.Arc != _floor)
            {
                if (_floor > 0 && scene.Arc > _floor && _floorTune is { } tune) { _mixer.Hush(tune.Seconds); _mixer.Play(tune, 0.7); }
                _floor = scene.Arc;
            }
            else if (scene.Place is SongPlace.Menu or SongPlace.Lobby) _floor = 0;
            _scene = scene;
        }
        _asked.Set();
    }

    /// <summary>The tune for the end of a duel, null when the game's own sound does it.</summary>
    public Clip? TuneFor(Sfx what)
    {
        lock (_lock) return what == Sfx.Won && _scene is { Place: SongPlace.Fight, Room: EventKind.Boss } && _bossTune is not null ? _bossTune : _tunes.GetValueOrDefault(what);
    }

    private void Run()
    {
        if (_songs.Length == 0) { _mixer.ChangeMusic(Music.Loop); _wake(); return; }
        SongScene? played = null;
        string? song = null, air = null, after = null;
        int begun = 0, seen = 0;           // how many songs have followed another one by themselves
        while (true)
        {
            SongScene scene;
            lock (_lock) scene = _scene;
            bool sameSongs = played is not null && Kind(played) == Kind(scene);
            double seconds = _left;
            if (!sameSongs || _left <= 0)
            {
                var fit = Fitting(_songs, scene);
                var others = fit.Where(s => s != song).ToArray();
                // The first of a menu when one gets there; else any but the last one.
                string? next = others.Length == 0 ? fit.FirstOrDefault()
                    : !sameSongs && scene.Place is SongPlace.Menu or SongPlace.Lobby ? fit[0]
                    : others[_dice.Next(others.Length)];
                if (next is not null && next != song && Load(next) is { } loop)
                {
                    lock (_lock) if (Kind(_scene) != Kind(scene)) continue;        // somewhere else already
                    _mixer.ChangeMusic(loop);
                    _wake();
                    (song, after, seen) = (next, null, Volatile.Read(ref begun));
                    seconds = loop.Length / 2.0 / Clip.Rate * 2;
                }
                else seconds = 120;
                played = scene;
            }
            if (scene.Place == SongPlace.Fight && song is not null)
            {
                if (Volatile.Read(ref begun) is var now && now != seen) (song, after, seen) = (after ?? song, null, now);
                if (after is null && Following(_songs, song) is { Count: > 0 } more && more[_dice.Next(more.Count)] is var pick && Load(pick) is { } coming)
                {
                    after = pick;
                    _mixer.FollowMusic(coming, () => { Interlocked.Increment(ref begun); _asked.Set(); });
                }
                if (after is not null) seconds = 3600;       // the mixer says when the next one has begun
            }
            if (AirOf(_songs, scene) is var wanted && wanted != air)
            {
                _mixer.ChangeAir(wanted is null ? null : Load(wanted));
                _wake();
                air = wanted;
            }
            if (_tunes.Count == 0) LoadTunes();
            long from = Environment.TickCount64;
            _asked.WaitOne(TimeSpan.FromSeconds(Math.Max(0.1, seconds)));
            _left = seconds - (Environment.TickCount64 - from) / 1000.0;
        }
    }

    private static (SongPlace, int, string?) Kind(SongScene s) => (s.Place, s.Arc, s.At);

    private void LoadTunes()
    {
        Clip? Tune(string name) => _songs.Contains($"Shared/{name}.ogg") && Load($"Shared/{name}.ogg") is { } x
            ? new Clip(Enumerable.Range(0, x.Length / 2).Select(i => x[2 * i] / 32768f).ToArray(), Enumerable.Range(0, x.Length / 2).Select(i => x[2 * i + 1] / 32768f).ToArray()) : null;
        Clip? won = Tune("Duel won"), lost = Tune("Duel lost"), boss = Tune("Boss beaten"), floor = Tune("A new floor opens");
        lock (_lock)
        {
            if (won is not null) _tunes[Sfx.Won] = won;
            if (lost is not null) _tunes[Sfx.Lost] = lost;
            (_bossTune, _floorTune) = (boss, floor);
        }
    }

    private short[]? Load(string name)
    {
        try
        {
            string? full = _from.GetManifestResourceNames().FirstOrDefault(n => n.Replace('\\', '/') == Prefix + name);
            using var stream = full is null ? null : _from.GetManifestResourceStream(full);
            if (stream is null) return null;
            var file = new byte[stream.Length];
            stream.ReadExactly(file);
            return Vorbis.Decode(file);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { return null; }      // a song that can not be read is left out
    }
}
