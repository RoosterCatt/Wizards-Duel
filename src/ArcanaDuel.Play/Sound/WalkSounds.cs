using ArcanaDuel.Play.Careers;

namespace ArcanaDuel.Play.Sound;

/// <summary>Something that stands in a place and may make a sound. <see cref="Kind"/>: "enemy", "totem", "fight" and so on, or the name of the picture of a thing ("fountain", "tree2_7cc94f").</summary>
public sealed record WalkSource(string Kind, double X, double Z);

/// <summary>What the ears of a walking wizard need to know. X goes along the place, Z to the right of who looks along X; <see cref="Turn"/> in degrees: 0 looks along X, 90 along Z.
/// <see cref="Way"/>: the units walked so far. <see cref="Ground"/>: what is under the feet, as the layout names it.</summary>
public sealed record WalkHeard(string Place, string Ground, double X, double Z, double Turn, double Way, bool Walks, IReadOnlyList<WalkSource> Sources);

/// <summary>
/// How walking sounds in the 3D career mode: steps that fit the ground, things that are heard from where they stand, and the air of the place. The music stays the <see cref="Jukebox"/>'s.
/// It knows no screen and no sound card. All of it comes from the screen's thread, so nothing here takes long.
/// </summary>
public sealed class WalkSounds
{
    /// <summary>The units from one step to the next: about three steps a second for somebody who runs. The legs should follow the same number.</summary>
    public const double StepEvery = 300;
    /// <summary>Farther away nothing is heard.</summary>
    public const double Farthest = 4000;
    private const int MostOfOne = 2, MostAtOnce = 8;
    private const double LookEvery = 0.05;

    /// <summary>What a thing sounds like. <see cref="Often"/>: 0 = all the time, else about so many seconds from one time to the next.</summary>
    internal sealed record Voice(string Sound, double Loud, double Range, double Often = 0);

    // By the beginning of the kind; the first that fits counts.
    private static readonly (string Kind, Voice Voice)[] Voices =
    {
        ("fountain", new("loop fountain", .55, 2600)), ("wishfount", new("loop fountain", .45, 1800)), ("pond", new("loop pond", .3, 1300)), ("bathtub", new("loop bubbles", .4, 1600)), ("bubble", new("loop bubbles", .2, 1200)),
        ("toaster", new("loop fire", .4, 1500)), ("campfire", new("loop fire", .5, 2000)), ("hearth", new("loop fire", .4, 1800)), ("fire", new("loop fire", .4, 1800)), ("kettle", new("loop kettle", .3, 1500)), ("stove", new("loop sizzle", .4, 2200)), ("teapot", new("loop kettle", .3, 1800)),
        ("fridge", new("loop fridge", .4, 1800)), ("socket", new("loop buzz", .25, 1400)), ("wheel", new("loop wheel", .3, 1600)), ("barrel", new("loop drips", .35, 1500)),
        ("bigpencil", new("loop pencil", .3, 1500)), ("clock", new("loop clock", .4, 1500)), ("totem", new("loop totem", .4, 1600)),
        ("castle", new("loop crowd", .3, 2400)), ("bigtop", new("loop crowd", .45, 2800)), ("stall", new("loop crowd", .3, 1700)), ("shop", new("loop crowd", .3, 1700)), ("bazaar", new("loop crowd", .3, 1700)),
        ("bigbook", new("now page", .5, 1800, 6)), ("books", new("now page", .4, 1400, 7)), ("library", new("now page", .5, 1600, 5)), ("cards", new("now page", .35, 1300, 7)), ("board", new("now page", .35, 1200, 8)),
        ("enemy", new("now page", .4, 1500, 4)), ("boss", new("now page", .5, 1800, 4)), ("chest", new("now chime", .3, 1300, 7)), ("crystal", new("now chime", .3, 1800, 8)),
        ("ferris", new("now creak", .4, 3000, 7)), ("stage", new("now creak", .3, 1600, 10)), ("barn", new("now creak", .3, 1800, 11)), ("door", new("now creak", .3, 1300, 12)),
        ("deadtree", new("now owl", .4, 3200, 13)), ("tree", new("now bird", .3, 2600, 8)), ("mush", new("now frog", .15, 1200, 14)),
        ("fight", new("now magic", .5, 3500, 2)),
    };

    private static readonly Dictionary<string, (string? Air, string Verge)> Places = new(StringComparer.Ordinal)
    {
        [CareerMap.Square] = ("town", "grass"), ["toaster-peak"] = ("ember", "earth"), ["freezer-fjord"] = ("snow", "snow"), ["bathtub-bay"] = ("sea", "sand"), ["prop-attic"] = ("attic", "wood"),
        ["rusty-fairground"] = ("fair", "grass"), ["salad-garden"] = ("meadow", "grass"), ["snoozing-hollow"] = ("night", "leaves"), ["teapot-terrace"] = ("meadow", "grass"), ["sandbox-desert"] = ("desert", "sand"),
        ["crooked-fence-farm"] = ("farm", "grass"), ["hand-me-down-market"] = ("town", "carpet"), ["penny-wish-fountain"] = ("meadow", "leaves"),
        // the arcs have the air of their house already, from the jukebox
        ["arc-1"] = (null, "leaves"), ["arc-2"] = (null, "earth"), ["arc-3"] = (null, "stones"), ["arc-4"] = (null, "sand"), ["arc-5"] = (null, "paper"),
    };

    /// <summary>The air in a house, by the beginning of its kind ("in-hat", "in-books"): what is outside comes through the walls.</summary>
    private static readonly (string Kind, string Air)[] Rooms =
    {
        ("book", "in books"), ("library", "in books"), ("card", "in books"), ("castle", "in castle"), ("manor", "in manor"), ("tomb", "in manor"), ("barn", "in barn"), ("shed", "in barn"), ("fence", "in barn"),
        ("tent", "in tent"), ("bigtop", "in tent"), ("stall", "in tent"), ("bazaar", "in tent"), ("market", "in tent"), ("tea", "in tea"), ("potion", "in tea"), ("kitchen", "in tea"), ("bath", "in tea"), ("world", "in laundry"), ("laundry", "in laundry"),
    };

    /// <summary>A place that begins with "in-" is the inside of a house.</summary>
    public static bool IsRoom(string place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return place.StartsWith("in-", StringComparison.Ordinal);
    }

    /// <summary>The air of a place, null when it has none here.</summary>
    internal static string? AirOf(string place)
    {
        if (!IsRoom(place)) return Places.TryGetValue(place, out var here) && here.Air is { } air ? "air " + air : null;
        return Rooms.FirstOrDefault(r => place.AsSpan(3).StartsWith(r.Kind, StringComparison.Ordinal)).Air ?? "in hat";
    }

    /// <summary>The grounds that have steps of their own, and other words for them.</summary>
    private static readonly (string Word, string Step)[] Grounds =
    {
        ("grass", "grass"), ("meadow", "grass"), ("lawn", "grass"), ("snow", "snow"), ("ice", "snow"), ("sand", "sand"), ("dust", "sand"), ("leaves", "leaves"), ("leaf", "leaves"), ("wood", "wood"), ("plank", "wood"), ("board", "wood"),
        ("carpet", "carpet"), ("cloth", "carpet"), ("cheese", "carpet"), ("paper", "paper"), ("page", "paper"), ("water", "water"), ("puddle", "water"), ("earth", "earth"), ("dirt", "earth"), ("gravel", "earth"), ("path", "earth"),
        ("stone", "stones"), ("tile", "stones"), ("cobble", "stones"), ("brick", "stones"),
    };

    private readonly Mixer _mixer;
    private readonly Func<string, IReadOnlyList<Clip>> _clips;
    private readonly Action _wake;
    private readonly Random _dice;
    private readonly Dictionary<(string Sound, double X, double Z), Mixer.Stay> _stays = new();
    private readonly Dictionary<string, double> _wait = new();        // the seconds until a sound that comes now and then comes again
    private Mixer.Stay? _air;
    private string? _airName, _place;
    private readonly List<(Mixer.Stay Stay, WalkSource Source, Voice Voice, double Loud)> _once = new();     // what came now and then and is still heard
    private long _step;
    private double _look;
    private int _take = -1, _foot = 1;

    /// <param name="clips">The takes of a sound, none while they are read (<see cref="WalkBook.Get"/>).</param>
    /// <param name="wake">Tells the speaker that there is something to play.</param>
    public WalkSounds(Mixer mixer, Func<string, IReadOnlyList<Clip>> clips, Action wake, int? seed = null)
    {
        ArgumentNullException.ThrowIfNull(mixer);
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(wake);
        (_mixer, _clips, _wake, _dice) = (mixer, clips, wake, seed is { } s ? new Random(s) : new Random());       // only for sounds: no duel ever looks here
    }

    /// <summary>The steps for a ground of a place. "grass" is what lies beside the road when the layout says nothing: in the snow that is snow.</summary>
    public static string StepFor(string place, string ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        string step = Grounds.FirstOrDefault(g => ground.Contains(g.Word, StringComparison.OrdinalIgnoreCase)).Step ?? "earth";
        if (step == "grass" && IsRoom(place)) return place switch { "in-castle" or "in-teapot" or "in-world" => "stones", "in-barn" or "in-bigtop" => "sand", _ => "wood" };
        return step == "grass" && Places.TryGetValue(place, out var here) ? here.Verge : step;
    }

    /// <summary>What a kind of thing sounds like in a place, null for silent.</summary>
    internal static Voice? VoiceOf(string kind, string place)
    {
        bool Is(string begins) => kind.StartsWith(begins, StringComparison.OrdinalIgnoreCase);
        if (Is("castle") && place != CareerMap.Square) return null;                     // the ones in the desert are of sand, and nobody is at home
        if (Is("tree") && place == "toaster-peak") return null;                         // no bird sits in a tree of fire
        if (Is("mush") && place is not ("snoozing-hollow" or "salad-garden")) return null;       // frogs, only where it is damp
        foreach (var (begins, voice) in Voices) if (kind.StartsWith(begins, StringComparison.OrdinalIgnoreCase)) return voice;
        return null;
    }

    /// <summary>How a spot is heard: how loud (0 to 1), from which side (-1 left, 1 right) and how open (less from far away and from behind).</summary>
    public static (double Gain, double Pan, double Open) Ear(double x, double z, double turn, double atX, double atZ, double range)
    {
        double dx = atX - x, dz = atZ - z, far = Math.Sqrt(dx * dx + dz * dz), a = turn * Math.PI / 180;
        if (far >= range) return (0, 0, 1);
        double ahead = far < 1 ? 1 : (Math.Cos(a) * dx + Math.Sin(a) * dz) / far, right = far < 1 ? 0 : (Math.Cos(a) * dz - Math.Sin(a) * dx) / far;
        double behind = Math.Max(0, -ahead) * Math.Min(1, far / 300), away = far / range;
        return ((1 - away) / (1 + far / 700) * (1 - .2 * behind), right * .85 * Math.Min(1, far / 300), (1 - .75 * away) * (1 - .45 * behind));
    }

    /// <summary>One moment of walking or standing. Called for every picture while the walking screen is on.</summary>
    public void Tick(WalkHeard now, double seconds)
    {
        ArgumentNullException.ThrowIfNull(now);
        if (now.Place != _place)
        {
            Stop();
            (_place, _step) = (now.Place, StepOf(now.Way));
            _mixer.MusicShare = IsRoom(now.Place) ? MusicInside : MusicBeside;
            foreach (string name in new[] { "door open", "door shut", "door locked", "world door", "mark", "recall", "hello", "colour" }) _clips("once " + name);      // read before they are needed
        }
        Step(now);
        Late();
        _look -= seconds;
        if (_look > 0) return;
        double since = LookEvery - _look;
        _look = LookEvery;
        Air(now.Place);
        Around(now, Math.Min(since, 1));
    }

    private (string Name, long Until)? _late;

    /// <summary>Something that happens to the wizard itself: "door open", "door shut", "door locked", "world door", "mark" (a place is marked), "recall" (away, and 0.7 seconds later out again at the mark), "hello", "colour" (it swells for 1.5 seconds, then the colour is there).
    /// It goes on when the place changes. After a colon stands whose it is: "hello:trainer-fire" is always the same voice.</summary>
    /// <returns>False when there is no such sound yet: it is heard as soon as it has been read, if that takes no longer than a moment.</returns>
    public bool Once(string name) => Once(name, Environment.TickCount64 + 250);

    private bool Once(string name, long until)
    {
        ArgumentNullException.ThrowIfNull(name);
        _late = null;
        int whose = name.IndexOf(':');
        if (_clips("once " + (whose < 0 ? name : name[..whose])) is not { Count: > 0 } takes)
        {
            _late = (name, until);
            return false;
        }
        int take = whose < 0 ? _dice.Next(takes.Count) : name[(whose + 1)..].Aggregate(0, (n, c) => (n * 31 + c) & 0xffff) % takes.Count;       // the same in every game
        _mixer.Play(takes[take], OnceLoud);
        _wake();
        return true;
    }

    private void Late()
    {
        if (_late is not { } late) return;
        if (Environment.TickCount64 > late.Until) _late = null;
        else Once(late.Name, late.Until);
    }

    /// <summary>The walking screen is left, or something lies over it: everything fades out. The next <see cref="Tick"/> brings it back.</summary>
    public void Stop()
    {
        foreach (var stay in _stays.Values) stay.End();
        _stays.Clear();
        foreach (var one in _once) one.Stay.End();
        _once.Clear();
        _air?.End();
        (_air, _airName, _place, _look) = (null, null, null, 0);
        _mixer.MusicShare = 1;
        _wait.Clear();
    }

    /// <summary>A foot is down whenever the way is a full number of steps: the drawn legs count the same way.</summary>
    private static long StepOf(double way) => (long)Math.Floor(way / StepEvery + 1e-9);

    private void Step(WalkHeard now)
    {
        long step = StepOf(now.Way);
        bool down = now.Walks && step > _step;      // after a stumble one step, not five
        _step = step;
        if (!down) return;
        var takes = _clips("step " + StepFor(now.Place, now.Ground));
        if (takes.Count == 0) return;
        int take = _dice.Next(takes.Count);
        if (take == _take) take = (take + 1) % takes.Count;
        (_take, _foot) = (take, -_foot);
        double loud = StepLoud * (.8 + .3 * _dice.NextDouble());
        _mixer.Play(takes[take], loud, _foot * .08);
        if (IsRoom(now.Place)) { _mixer.Play(takes[take], loud * .22, -.6, .031); _mixer.Play(takes[take], loud * .16, .6, .047); }      // the walls give a little of it back
        _wake();
    }

    internal const double StepLoud = .6, AirLoud = .3, RoomAirLoud = .22, MusicBeside = .7, MusicInside = .5, OnceLoud = .7, ThingsLoud = 1.25;

    private void Air(string place)
    {
        string? name = AirOf(place);
        if (name == _airName || name is null) return;
        if (_clips(name) is not { Count: > 0 } clips) return;       // still being read
        (_air, _airName) = (_mixer.Keep(clips[0], _dice.NextDouble()), name);
        _air.To(IsRoom(place) ? RoomAirLoud : AirLoud);
        _wake();
    }

    private void Around(WalkHeard now, double seconds)
    {
        var heard = new List<(WalkSource Source, Voice Voice, double Gain, double Pan, double Open)>();
        foreach (var s in now.Sources)
        {
            if (VoiceOf(s.Kind, now.Place) is not { } v) continue;
            var (gain, pan, open) = Ear(now.X, now.Z, now.Turn, s.X, s.Z, v.Range);
            if (gain * v.Loud > .004) heard.Add((s, v, gain * v.Loud * ThingsLoud, pan, open));
        }
        heard.Sort((a, b) => b.Gain.CompareTo(a.Gain));

        // What sounds all the time: the loudest few, and no more than two of a kind, or a wood of them would be one big roar.
        var on = new HashSet<(string, double, double)>();
        foreach (var h in heard)
        {
            if (h.Voice.Often > 0 || on.Count >= MostAtOnce || on.Count(k => k.Item1 == h.Voice.Sound) >= MostOfOne) continue;
            var key = (h.Voice.Sound, h.Source.X, h.Source.Z);
            if (!_stays.TryGetValue(key, out var stay))
            {
                if (_clips(h.Voice.Sound) is not { Count: > 0 } clips) continue;
                _stays[key] = stay = _mixer.Keep(clips[0], _dice.NextDouble());
            }
            stay.To(h.Gain, h.Pan, h.Open);
            on.Add(key);
        }
        foreach (var key in _stays.Keys.Where(k => !on.Contains(k)).ToArray())
        {
            _stays[key].End();
            _stays.Remove(key);
        }

        _once.RemoveAll(o => o.Stay.Done);
        foreach (var o in _once)
        {
            var (gain, pan, open) = Ear(now.X, now.Z, now.Turn, o.Source.X, o.Source.Z, o.Voice.Range);
            o.Stay.To(gain * o.Loud, pan, open);
        }

        // What comes now and then: one clock for each sound, and chance says which of the near ones it is.
        foreach (var some in heard.Where(h => h.Voice.Often > 0).GroupBy(h => h.Voice.Sound))
        {
            var near = some.Take(3).ToArray();
            double often = near.Min(h => h.Voice.Often);
            if (!_wait.TryGetValue(some.Key, out double left)) left = often * _dice.NextDouble();
            if ((left -= seconds) <= 0)
            {
                var one = near[_dice.Next(near.Length)];
                var clip = Now(one.Voice.Sound);
                left = clip is not null ? often * (.6 + .8 * _dice.NextDouble()) : .5;
                if (clip is not null)
                {
                    double more = .8 + .4 * _dice.NextDouble();
                    var stay = _mixer.Keep(clip, once: true);
                    stay.To(one.Gain * more, one.Pan, one.Open);
                    _once.Add((stay, one.Source, one.Voice, one.Voice.Loud * ThingsLoud * more));
                }
            }
            _wait[some.Key] = left;
        }
        if (heard.Count > 0) _wake();
    }

    private Clip? Now(string sound)
    {
        if (sound == "now magic") return SoundBook.Ready(new SoundId(Sfx.Impact, SoundBook.Schools[_dice.Next(7)]));        // somebody else's fight: the game's own spells
        return _clips(sound) is { Count: > 0 } takes ? takes[_dice.Next(takes.Count)] : null;
    }
}
