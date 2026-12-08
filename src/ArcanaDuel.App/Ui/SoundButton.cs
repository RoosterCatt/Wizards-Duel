using ArcanaDuel.App.Sound;

namespace ArcanaDuel.App.Ui;

/// <summary>Says how loud the sounds or the music are and makes them louder, round and round.</summary>
internal sealed class SoundButton : ActionButton
{
    private readonly bool _music;
    private int _before;        // what it was before it was turned off with a key

    public SoundButton(bool music = false) : base("")
    {
        _music = music;
        _before = Sounds.LevelOf(music ? 0.5 : 0.8);
        MinWidth = 126;
        ToolTip = music ? "How loud the music is. In a duel, N turns it off and on." : "How loud the sounds are. In a duel, M turns them off and on.";
        Click += (_, _) => { Sounds.Choose(Level + 1, _music); Show(); };
        Loaded += (_, _) => Show();
        Show();
    }

    private int Level => Sounds.LevelOf(_music ? Sounds.MusicVolume : Sounds.Volume);

    public void OffOrOn()
    {
        int now = Level;
        if (now > 0) _before = now;
        Sounds.Choose(now > 0 ? 0 : _before, _music);
        Show();
    }

    private void Show() => Content = $"{(_music ? "Music" : "Sound")}: {Sounds.Levels[Level].Name}";
}
