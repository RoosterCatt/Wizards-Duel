using System.IO;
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
        var islands = songs.Where(s => s.StartsWith("Island - ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(songs.Length > 0 ? 6 : 0, islands.Length);
        foreach (string id in songs.Length > 0 ? new[] { "sandbox-desert", "crooked-fence-farm", "hand-me-down-market" } : Array.Empty<string>())       // the folder has the name of its island
        {
            var own = Jukebox.Fitting(songs, new(SongPlace.Fight, 4, null, id));
            Assert.Equal(2, own.Count);
            Assert.All(own, s => Assert.Contains(s, islands));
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

    [Fact]
    public void The_songs_the_player_chose_on_the_site_play_instead_and_a_new_choice_is_taken_over()
    {
        if (Jukebox.Songs(typeof(MainWindow).Assembly).Length == 0) return;
        string folder = Directory.CreateTempSubdirectory("songs").FullName;
        try
        {
            void Choose(string places, int second)
            {
                File.WriteAllText(Path.Combine(folder, SongChoice.FileName), $$"""{"format":"wizardsduel-music","version":1,"places":{{places}}}""");
                File.SetLastWriteTimeUtc(Path.Combine(folder, SongChoice.FileName), new DateTime(2026, 1, 1, 0, 0, second, DateTimeKind.Utc));
            }
            var tone = Enumerable.Range(0, Clip.Rate * 2).Select(i => (short)(9000 * Math.Sin(2 * Math.PI * 441 * i / Clip.Rate))).ToArray();       // a round of it is 100 frames
            using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "Mine.wav"))))
            {
                w.Write("RIFF"u8); w.Write(36 + tone.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Clip.Rate); w.Write(Clip.Rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write("data"u8); w.Write(tone.Length * 2);
                foreach (short v in tone) w.Write(v);
            }
            Choose("""{"menu":["own/Mine.wav"],"lobby":[]}""", 1);
            var mixer = new Mixer { MusicVolume = 0.5 };
            var box = new Jukebox(typeof(MainWindow).Assembly, mixer, () => { }, folder);
            var piece = new short[8820];
            bool Until(Func<bool> so) { for (int i = 0; i < 400; i++) { for (int n = 0; n < 5; n++) mixer.Next(piece); if (so()) return true; Thread.Sleep(20); } return false; }
            bool Mine() => piece.Max() > 1000 && Enumerable.Range(0, 4000).All(i => Math.Abs(piece[2 * i] - piece[2 * i + 200]) < 60);
            bool Silent() => piece.All(v => v == 0);
            Assert.True(Until(Mine));                                   // the player's own song in the menu
            box.Go(new SongScene(SongPlace.Lobby));
            Assert.True(Until(Silent));                                 // a place without songs
            box.Go(new SongScene(SongPlace.Menu));
            Assert.True(Until(Mine));
            Choose("""{"lobby":["own/Mine.wav"]}""", 2);
            box.Go(new SongScene(SongPlace.Explore, 1));
            Assert.True(Until(() => !Silent() && !Mine()));             // the game's own song where nothing is said
            box.Go(new SongScene(SongPlace.Lobby));
            Assert.True(Until(Mine));                                   // the new choice
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
