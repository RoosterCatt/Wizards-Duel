using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Sound;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Sound;

/// <summary>
/// The one place that plays sounds and the music in <c>WizardsDuelGL</c>: the same surface as the WPF game's <c>Sounds</c>, minus the WPF button hooks
/// (the Gl2D buttons call <see cref="Play"/> with <see cref="Sfx.Click"/> and <see cref="Sfx.Hover"/> themselves). Silent until the real game turns it on
/// (<see cref="TurnOn"/>): tests and pictures make no noise. On Linux it plays through ALSA, on Windows through the linked waveOut <see cref="Speaker"/>,
/// anywhere else (or without a sound device) it stays silent.
/// </summary>
public static class GlSounds
{
    private static readonly object CastTag = new();
    private static Mixer? _mixer;
    private static Action<Clip, double, double, double, object?>? _play;
    private static Action<double>? _setMusicVolume;
    private static double _volume = 0.8, _musicVolume = 0.5;

    /// <summary>Picks the songs for the page that is on. Null while there is no sound.</summary>
    public static Jukebox? Jukebox { get; private set; }

    /// <summary>How walking in 3D sounds: the walking screen calls its <c>Tick</c> for every picture and its <c>Stop</c> when it goes. Null while there is no sound.</summary>
    public static WalkSounds? Walk { get; private set; }

    /// <summary>For tests: hears everything that would be played.</summary>
    public static Action<SoundCue>? Heard { get; set; }

    /// <summary>Somebody turned the sound up or down.</summary>
    public static Action<double>? VolumeChosen { get; set; }
    public static Action<double>? MusicVolumeChosen { get; set; }

    /// <summary>Where the one line of "sound is off, because ..." goes. Null = standard error.</summary>
    public static Action<string>? Log { get; set; }

    public static double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            if (_mixer is { } m) m.Volume = _volume;
        }
    }

    /// <summary>The music has a volume of its own.</summary>
    public static double MusicVolume
    {
        get => _musicVolume;
        set
        {
            _musicVolume = Math.Clamp(value, 0, 1);
            _setMusicVolume?.Invoke(_musicVolume);
        }
    }

    /// <summary>The sliders: heard at once, and told to the settings (<paramref name="keep"/>) when the mouse lets go.</summary>
    public static void Set(double volume, bool music, bool keep)
    {
        if (music) MusicVolume = volume; else Volume = volume;
        if (!keep) return;
        if (music) MusicVolumeChosen?.Invoke(MusicVolume);
        else
        {
            VolumeChosen?.Invoke(Volume);
            Play(Sfx.Click);        // so one hears how loud it is now
        }
    }

    /// <summary>Starts the speaker, the sounds and the music. Only the real game calls this, and only once.</summary>
    public static void TurnOn()
    {
        if (_play is not null) return;
        if (OperatingSystem.IsLinux())
        {
            var speaker = new AlsaSpeaker(message => (Log ?? Console.Error.WriteLine)(message));
            _mixer = speaker.Mixer;
            _play = speaker.Play;
            _setMusicVolume = speaker.SetMusicVolume;
        }
        else if (OperatingSystem.IsWindows())
        {
            var speaker = new Speaker();
            _mixer = speaker.Mixer;
            _play = speaker.Play;
            _setMusicVolume = speaker.SetMusicVolume;
        }
        else return;        // no way to play here: silent
        _mixer.Volume = _volume;
        SoundBook.UseRecordings(typeof(GlSounds).Assembly);
        new Thread(() => SoundBook.MakeAll()) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Making sounds" }.Start();
        Jukebox = new Jukebox(typeof(GlSounds).Assembly, _mixer, () => _setMusicVolume(_musicVolume), SongChoice.DefaultFolder);
        Walk = new WalkSounds(_mixer, WalkBook.In(typeof(GlSounds).Assembly).Get, () => _setMusicVolume(_musicVolume));
    }

    public static void Play(Sfx what, double gain = 1) => Play(new SoundCue(new SoundId(what), gain));

    public static void Play(IEnumerable<SoundCue> cues)
    {
        foreach (var cue in cues) Play(cue);
    }

    public static void Play(SoundCue cue)
    {
        Heard?.Invoke(cue);
        var tune = Jukebox?.TuneFor(cue.Id.What);
        if (cue.Id.What is Sfx.Won or Sfx.Lost or Sfx.Drawn) _mixer?.Hush(tune?.Seconds ?? 3.2);      // they have a tune of their own
        if (_play is not { } play || _volume <= 0) return;
        if (tune is not null) { play(tune, cue.Gain, cue.Pan, cue.After, null); return; }
        object? tag = cue.Id.What is Sfx.Cast or Sfx.Fizzle ? CastTag : null;
        if (SoundBook.Ready(cue.Id) is { } clip) { play(clip, cue.Gain, cue.Pan, cue.After, tag); return; }

        // Only in the first seconds. Too late is worse than not at all.
        long asked = Environment.TickCount64;
        Task.Run(() =>
        {
            var made = SoundBook.Get(cue.Id);
            if (Environment.TickCount64 - asked < 200) play(made, cue.Gain, cue.Pan, cue.After, tag);
        });
    }

    /// <summary>The cast that is heard was skipped.</summary>
    public static void EndCast() => _mixer?.FadeOut(CastTag);
}
