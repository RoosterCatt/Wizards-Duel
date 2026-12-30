using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Play.Tests;

/// <summary>The player's own choice of songs, as the Music page of the site writes it.</summary>
public class SongChoiceTests
{
    private const string A = "Arc 1 - Manor/Explore 1 - A.ogg", One = "Arc 1 - Manor/Combat 1 - One.ogg", Two = "Arc 1 - Manor/Combat 2 - Two.ogg", Four = "Arc 2 - Cellar/Combat 1 - Four.ogg",
        Main = "Menu/1 - Main.ogg", Noise = "Arc 1 - Manor/Background - faint noise.ogg", Bazaar = "Shared/Bazaar - faint noise.ogg", Won = "Shared/Duel won.ogg";
    private static readonly string[] Songs = { Noise, One, Two, A, Four, Main, Bazaar, Won };

    private static SongChoice Read(string places) => SongChoice.Parse($$"""{"format":"wizardsduel-music","version":1,"places":{{places}}}""", Songs, n => n == "Mine.wav")!;

    [Fact]
    public void A_place_has_the_songs_the_player_put_there_in_their_order()
    {
        var choice = Read($$"""{"explore1":["own/Mine.wav","{{Main}}"],"menu":[],"fight1":["{{Two}}","own/Mine.wav"]}""");
        Assert.Equal(new[] { "own/Mine.wav", Main }, choice.Fitting(Songs, new(SongPlace.Explore, 1)));
        Assert.Empty(choice.Fitting(Songs, new(SongPlace.Menu))!);                    // all taken out: silence
        Assert.Null(choice.Fitting(Songs, new(SongPlace.Lobby)));                     // not named: the game's songs
        Assert.Equal(new[] { "own/Mine.wav" }, choice.Following(Songs, Two, new(SongPlace.Fight, 1)));
        Assert.Equal(new[] { Two, "own/Mine.wav", Four }, choice.Fitting(Songs, new(SongPlace.Fight)));       // a duel outside a run: the choice for one arc, the usual songs of the others
        Assert.Equal(new[] { Two }, choice.Following(Songs, "own/Mine.wav", new(SongPlace.Fight)));
    }

    [Fact]
    public void A_choice_for_an_arc_leaves_an_island_its_own_fight_songs_but_silence_is_silence()
    {
        string own = "Island - Sandbox Desert/Combat 1 - S.ogg";
        var songs = Songs.Append(own).ToArray();
        SongScene desert = new(SongPlace.Fight, 4, null, "sandbox-desert"), moon = new(SongPlace.Fight, 4, null, "arc-4");
        var choice = Read($$"""{"fight4":["{{Two}}"]}""");
        Assert.Null(choice.Fitting(songs, desert));                                    // the game's songs, and those are the island's
        Assert.Equal(new[] { Two }, choice.Fitting(songs, moon));
        Assert.Equal(new[] { Two }, choice.Fitting(Songs, desert));                    // an island without songs of its own: as before
        Assert.Empty(Read("""{"fight4":[]}""").Fitting(songs, desert)!);
    }

    [Fact]
    public void Songs_that_are_gone_are_left_out_and_a_place_without_any_left_keeps_the_games()
    {
        var choice = Read($$"""{"explore1":["own/Gone.wav"],"menu":["own/Gone.wav","{{Main}}","Menu/9 - Never.ogg"],"lobby":"x","fight1":[7]}""");
        Assert.Null(choice.Fitting(Songs, new(SongPlace.Explore, 1)));
        Assert.Equal(new[] { Main }, choice.Fitting(Songs, new(SongPlace.Menu)));
        Assert.Null(choice.Fitting(Songs, new(SongPlace.Lobby)));
        Assert.Null(choice.Fitting(Songs, new(SongPlace.Fight, 1)));
    }

    [Fact]
    public void Noises_and_short_tunes_can_be_changed_and_taken_out()
    {
        var choice = Read($$"""{"noise1":["{{Bazaar}}"],"noise-bazaar":[],"tune-won":["own/Mine.wav"],"tune-lost":[]}""");
        Assert.Equal(Bazaar, choice.AirOf(new(SongPlace.Explore, 1), Noise));
        Assert.Null(choice.AirOf(new(SongPlace.Explore, 1, EventKind.Bazaar), Bazaar));
        Assert.Null(choice.AirOf(new(SongPlace.Menu), null));
        Assert.Equal("own/Mine.wav", choice.Tune("won", Won));
        Assert.Null(choice.Tune("lost", "Shared/Duel lost.ogg"));
        Assert.Equal("Shared/Boss beaten.ogg", choice.Tune("boss", "Shared/Boss beaten.ogg"));
    }

    [Theory]
    [InlineData("own/../../secret.wav")]
    [InlineData("own/..\\secret.wav")]
    [InlineData("own/C:secret.wav")]
    [InlineData("own/..")]
    [InlineData("own/")]
    [InlineData("Menu/1 - Main.ogg")]
    public void A_song_of_ones_own_never_leaves_its_folder(string song) => Assert.Null(SongChoice.OwnFile(song));

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{"format":"something else","places":{}}""")]
    [InlineData("""{"format":3,"places":{}}""")]
    [InlineData("""{"format":"wizardsduel-music"}""")]
    [InlineData("""{"format":"wizardsduel-music","places":[]}""")]
    public void Any_other_file_is_no_choice(string json) => Assert.Null(SongChoice.Parse(json, Songs, _ => true));

    [Fact]
    public void Without_a_file_there_is_no_choice() => Assert.Null(SongChoice.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), Songs));

    internal static byte[] Wav(short[] samples, int channels = 2, int rate = 44100, bool extra = false)
    {
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        w.Write("RIFF"u8); w.Write(36 + samples.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2);
        w.Write((short)(channels * 2)); w.Write((short)16);
        if (extra) { w.Write("LIST"u8); w.Write(3); w.Write(new byte[4]); }        // an odd length has a byte more after it
        w.Write("data"u8); w.Write(samples.Length * 2);
        foreach (short v in samples) w.Write(v);
        return s.ToArray();
    }

    [Fact]
    public void A_wave_file_is_read_as_left_and_right_by_turns()
    {
        Assert.Equal(new short[] { 1, -2, 3, -4 }, SongChoice.Wave(Wav([1, -2, 3, -4], extra: true)));
        Assert.Equal(new short[] { 5, 5, -6, -6 }, SongChoice.Wave(Wav([5, -6], channels: 1)));
        Assert.Throws<InvalidDataException>(() => SongChoice.Wave(Wav([1, 2, 3, 4], rate: 48000)));
        Assert.Throws<InvalidDataException>(() => SongChoice.Wave(Wav([])));
        Assert.Throws<InvalidDataException>(() => SongChoice.Wave(new byte[5]));
        var cut = Wav([1, -2, 3, -4]);
        for (int n = 0; n < cut.Length; n++) { try { SongChoice.Wave(cut[..n]); } catch (InvalidDataException) { } }       // cut off anywhere: read or refused, never another error
    }
}
