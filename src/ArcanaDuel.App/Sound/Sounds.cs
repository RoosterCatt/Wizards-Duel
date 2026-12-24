using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Sound;

/// <summary>The one place that plays sounds and the music. Silent until the real game turns it on (<see cref="TurnOn"/>): tests and pictures make no noise.</summary>
internal static class Sounds
{
    /// <summary>What the sound button goes through.</summary>
    public static readonly (string Name, double Volume)[] Levels = { ("off", 0), ("quiet", 0.25), ("medium", 0.5), ("loud", 0.8) };

    private static readonly object CastTag = new();
    private static Speaker? _speaker;
    private static double _volume = 0.8, _musicVolume = 0.5;

    /// <summary>Picks the songs for the page that is on. Null while there is no sound.</summary>
    public static Jukebox? Jukebox { get; private set; }

    /// <summary>For tests: hears everything that would be played.</summary>
    public static Action<SoundCue>? Heard { get; set; }

    /// <summary>Somebody turned the sound up or down.</summary>
    public static Action<double>? VolumeChosen { get; set; }
    public static Action<double>? MusicVolumeChosen { get; set; }

    public static double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            if (_speaker is { } s) s.Mixer.Volume = _volume;
        }
    }

    /// <summary>The music has a volume of its own.</summary>
    public static double MusicVolume
    {
        get => _musicVolume;
        set
        {
            _musicVolume = Math.Clamp(value, 0, 1);
            _speaker?.SetMusicVolume(_musicVolume);
        }
    }

    public static int LevelOf(double volume) => Enumerable.Range(0, Levels.Length).MinBy(i => Math.Abs(Levels[i].Volume - volume));

    public static void Choose(int level, bool music = false)
    {
        double volume = Levels[level % Levels.Length].Volume;
        if (music) MusicVolumeChosen?.Invoke(MusicVolume = volume);
        else VolumeChosen?.Invoke(Volume = volume);
        Play(Sfx.Click);
    }

    public static void TurnOn()
    {
        _speaker = new Speaker { Mixer = { Volume = _volume } };
        new Thread(() => SoundBook.MakeAll()) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Making sounds" }.Start();
        Jukebox = new Jukebox(typeof(Sounds).Assembly, _speaker.Mixer, () => _speaker.SetMusicVolume(_musicVolume), SongChoice.DefaultFolder);

        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => Play(Sfx.Click)), true);
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.MouseEnterEvent, new MouseEventHandler((b, _) =>
        {
            if (b is UIElement { IsEnabled: true }) Play(Sfx.Hover);
        }), true);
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
        if (cue.Id.What is Sfx.Won or Sfx.Lost or Sfx.Drawn) _speaker?.Mixer.Hush(tune?.Seconds ?? 3.2);      // they have a tune of their own
        if (_speaker is not { } speaker || _volume <= 0) return;
        if (tune is not null) { speaker.Play(tune, cue.Gain, cue.Pan, cue.After, null); return; }
        object? tag = cue.Id.What is Sfx.Cast or Sfx.Fizzle ? CastTag : null;
        if (SoundBook.Ready(cue.Id) is { } clip) { speaker.Play(clip, cue.Gain, cue.Pan, cue.After, tag); return; }

        // Only in the first seconds. Too late is worse than not at all.
        long asked = Environment.TickCount64;
        Task.Run(() =>
        {
            var made = SoundBook.Get(cue.Id);
            if (Environment.TickCount64 - asked < 200) speaker.Play(made, cue.Gain, cue.Pan, cue.After, tag);
        });
    }

    /// <summary>The cast that is heard was skipped.</summary>
    public static void EndCast() => _speaker?.Mixer.FadeOut(CastTag);
}
