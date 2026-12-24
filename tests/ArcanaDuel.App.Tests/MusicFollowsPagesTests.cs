using ArcanaDuel.App.Ui;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Tests;

/// <summary>The music goes by the names of the pages, so the names must be right; and the songs that are built in must be readable.</summary>
public class MusicFollowsPagesTests
{
    [Theory]
    [InlineData(SongPlace.Fight, "DuelScreen")]
    [InlineData(SongPlace.Explore, "RunMapPage", "RewardPickPage", "StartGearPage", "RunEventPage", "RogueBoardPage")]
    [InlineData(SongPlace.Lobby, "LobbyScreen", "RogueLobbyScreen", "TournamentScreen", "OthersPage", "DraftPage")]
    [InlineData(null, "DeckEditor", "DeckPage", "CardPage", "GearSetPage", "LineLostPage")]
    public void Every_page_the_music_knows_is_a_page_of_the_game(SongPlace? place, params string[] pages)
    {
        var known = typeof(MainWindow).Assembly.GetTypes().Select(t => t.Name).ToHashSet();
        Assert.All(pages, p => Assert.Contains(p, known));
        Assert.All(pages, p => Assert.Equal(place, SongScene.For(p, 1, true, null)?.Place));
    }

    [Fact]
    public void Every_song_in_the_program_can_be_read_and_every_arc_that_has_songs_has_all_of_them()
    {
        var game = typeof(MainWindow).Assembly;
        var songs = Jukebox.Songs(game);        // none in a build without the Sounds folder
        Parallel.ForEach(songs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, name =>
        {
            using var s = game.GetManifestResourceStream(game.GetManifestResourceNames().Single(n => n.Replace('\\', '/') == "song/" + name))!;
            var file = new byte[s.Length];
            s.ReadExactly(file);
            var x = Vorbis.Decode(file);
            Assert.True(x.Length > Clip.Rate * 2 && x.Any(v => Math.Abs((int)v) > 200), name);
        });
        for (int arc = 1; arc <= 5 && songs.Length > 0; arc++)
        {
            Assert.InRange(Jukebox.Fitting(songs, new(SongPlace.Explore, arc)).Count, 2, 9);
            Assert.Equal(3, Jukebox.Fitting(songs, new(SongPlace.Fight, arc)).Count);
        }
    }

    [Fact]
    public void The_jukebox_changes_the_song_when_the_place_changes()
    {
        var mixer = new Mixer { MusicVolume = 0.5 };
        var woken = new SemaphoreSlim(0);
        var box = new Jukebox(typeof(MainWindow).Assembly, mixer, () => woken.Release());
        var piece = new short[8820];
        double Loud(int pieces) { double most = 0; for (int i = 0; i < pieces; i++) { mixer.Next(piece); most = Math.Max(most, piece.Max(v => Math.Abs((double)v))); } return most; }
        Assert.True(woken.Wait(20000));
        Assert.True(Loud(60) > 300);
        if (Jukebox.Songs(typeof(MainWindow).Assembly).Length == 0) return;
        box.Go(new SongScene(SongPlace.Fight, 2, EventKind.Boss));
        Assert.True(woken.Wait(20000));
        Assert.True(Loud(60) > 300);
        for (int i = 0; i < 100 && box.TuneFor(Sfx.Lost) is null; i++) Thread.Sleep(50);
        Assert.InRange(box.TuneFor(Sfx.Won)!.Seconds, 5, 10);           // the boss's own tune, the longer one
        Assert.Null(box.TuneFor(Sfx.Click));
    }
}
