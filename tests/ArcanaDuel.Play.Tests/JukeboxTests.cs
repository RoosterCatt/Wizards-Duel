using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Play.Tests;

/// <summary>The songs: which one belongs where, the reader of the song files, and the change from one to the next.</summary>
public class JukeboxTests
{
    private static readonly string[] Songs =
    {
        "Arc 1 - Manor/Background - faint noise.ogg", "Arc 1 - Manor/Combat 1 - One.ogg", "Arc 1 - Manor/Combat 2 - Two.ogg", "Arc 1 - Manor/Combat 3 - Three.ogg", "Arc 1 - Manor/Explore 1 - A.ogg", "Arc 1 - Manor/Explore 2 - B.ogg",
        "Arc 2 - Cellar/Background - faint noise.ogg", "Arc 2 - Cellar/Combat 1 - Four.ogg", "Arc 2 - Cellar/Explore 1 - C.ogg",
        "Menu/1 - Main.ogg", "Menu/4 - Friends by the Fire.ogg", "Shared/Bazaar - faint noise.ogg", "Shared/Duel won.ogg",
    };

    [Fact]
    public void A_fight_plays_the_songs_of_its_own_arc_and_goes_on_with_another_one_of_them()
    {
        Assert.Equal(new[] { "Arc 1 - Manor/Combat 1 - One.ogg", "Arc 1 - Manor/Combat 2 - Two.ogg", "Arc 1 - Manor/Combat 3 - Three.ogg" }, Jukebox.Fitting(Songs, new(SongPlace.Fight, 1)));
        Assert.Equal(new[] { "Arc 2 - Cellar/Combat 1 - Four.ogg" }, Jukebox.Fitting(Songs, new(SongPlace.Fight, 2)));
        Assert.Equal(4, Jukebox.Fitting(Songs, new(SongPlace.Fight)).Count);           // a duel outside a run: any of them
        Assert.Single(Jukebox.Fitting(Songs, new(SongPlace.Fight, 5)));                // an arc that has none yet
        Assert.Equal(new[] { "Arc 1 - Manor/Combat 1 - One.ogg", "Arc 1 - Manor/Combat 3 - Three.ogg" }, Jukebox.Following(Songs, "Arc 1 - Manor/Combat 2 - Two.ogg"));
        Assert.Empty(Jukebox.Following(Songs, "Arc 2 - Cellar/Combat 1 - Four.ogg"));  // alone: it goes round by itself
    }

    [Fact]
    public void The_next_song_follows_without_a_gap_or_a_jump()
    {
        var mixer = new Mixer { MusicVolume = 1 };
        short[] Tone(int hz, int rounds) => Enumerable.Range(0, 44100 * rounds).SelectMany(i => { short v = (short)(9000 * Math.Sin(2 * Math.PI * hz * i / 44100)); return new[] { v, v }; }).ToArray();
        var piece = new short[882];
        var heard = new List<int>();
        int turned = 0;
        mixer.FollowMusic(Tone(330, 1), () => turned++);        // nothing is on: nothing to follow
        mixer.ChangeMusic(Tone(220, 2));
        mixer.FollowMusic(Tone(330, 2), () => turned++);
        for (int i = 0; i < 199; i++) { mixer.Next(piece); heard.AddRange(piece.Where((_, n) => n % 2 == 0).Select(v => (int)v)); }
        Assert.Equal(0, turned);
        for (int i = 0; i < 101; i++) { mixer.Next(piece); heard.AddRange(piece.Where((_, n) => n % 2 == 0).Select(v => (int)v)); }
        Assert.Equal(1, turned);
        Assert.True(heard.Skip(66150).Zip(heard.Skip(66151)).Max(p => Math.Abs(p.First - p.Second)) < 700);         // a jump would be thousands
        Assert.All(Enumerable.Range(0, 60).Select(i => heard.Skip(66150 + i * 1000).Take(1000).Max()), top => Assert.True(top > 5000));
        Assert.Equal(2 * 330, heard.Skip(88200 + 4410).Zip(heard.Skip(88200 + 4411)).Take(22050).Count(p => p.First < 0 != p.Second < 0) * 2, 6.0);

        mixer.FollowMusic(Tone(440, 1), () => turned++);
        mixer.ChangeMusic(null);                                // the fight is over: what was to follow is forgotten
        for (int i = 0; i < 400; i++) mixer.Next(piece);
        Assert.Equal(1, turned);
        Assert.True(mixer.Quiet);
    }

    [Fact]
    public void Every_place_has_its_own_songs()
    {
        Assert.Equal(new[] { "Arc 1 - Manor/Explore 1 - A.ogg", "Arc 1 - Manor/Explore 2 - B.ogg" }, Jukebox.Fitting(Songs, new(SongPlace.Explore, 1)));
        Assert.Equal(new[] { "Arc 2 - Cellar/Explore 1 - C.ogg" }, Jukebox.Fitting(Songs, new(SongPlace.Explore, 7)));
        Assert.Equal("Menu/1 - Main.ogg", Jukebox.Fitting(Songs, new(SongPlace.Menu))[0]);
        Assert.Equal("Menu/4 - Friends by the Fire.ogg", Jukebox.Fitting(Songs, new(SongPlace.Lobby))[0]);
        Assert.Empty(Jukebox.Fitting(Array.Empty<string>(), new(SongPlace.Fight, 1)));
    }

    [Fact]
    public void A_match_of_Monster_Lanes_has_its_own_song_and_nobody_else_plays_it()
    {
        const string match = "Monster Lanes/Match - Mind the Middle Lane.ogg";
        var songs = Songs.Append(match).ToArray();
        var scene = SongScene.For("LaneMatchPage", 3, false, null)!;        // also while a run waits
        Assert.Equal(new SongScene(SongPlace.Lanes), scene);
        Assert.Equal(new[] { match }, Jukebox.Fitting(songs, scene));
        Assert.Null(Jukebox.AirOf(songs, scene));
        Assert.All(new[] { SongPlace.Menu, SongPlace.Lobby, SongPlace.Explore, SongPlace.Fight }, p => Assert.DoesNotContain(match, Jukebox.Fitting(songs, new(p))));
        Assert.All(new[] { "LaneSetupPage", "LaneLobbyScreen" }, p => Assert.Equal(SongPlace.Menu, SongScene.For(p, 0, false, null)!.Place));
        var choice = SongChoice.Parse("""{"format":"wizardsduel-music","places":{"menu":["Menu/1 - Main.ogg"]}}""", songs, _ => false)!;
        Assert.Null(choice.Fitting(songs, scene));      // the player's songs for the menu are not for a match
    }

    [Fact]
    public void The_faint_noise_is_that_of_the_room_or_of_the_arc()
    {
        Assert.Null(Jukebox.AirOf(Songs, new(SongPlace.Menu)));
        Assert.Equal("Arc 2 - Cellar/Background - faint noise.ogg", Jukebox.AirOf(Songs, new(SongPlace.Explore, 2)));
        Assert.Equal("Shared/Bazaar - faint noise.ogg", Jukebox.AirOf(Songs, new(SongPlace.Explore, 2, EventKind.Bazaar)));
        Assert.Equal("Arc 2 - Cellar/Background - faint noise.ogg", Jukebox.AirOf(Songs, new(SongPlace.Explore, 2, EventKind.Campfire)));     // no song file for it here
    }

    [Fact]
    public void Pages_say_where_the_player_is()
    {
        Assert.Equal(new SongScene(SongPlace.Menu), SongScene.For("TitleScreen", 3, false, null));
        Assert.Equal(new SongScene(SongPlace.Explore, 3), SongScene.For("RunMapPage", 3, false, null));
        Assert.Equal(new SongScene(SongPlace.Explore, 3, EventKind.Bazaar), SongScene.For("RunEventPage", 3, false, EventKind.Bazaar));
        Assert.Equal(new SongScene(SongPlace.Fight, 3, EventKind.Boss), SongScene.For("DuelScreen", 3, true, EventKind.Boss));
        Assert.Equal(new SongScene(SongPlace.Fight), SongScene.For("DuelScreen", 3, false, null));       // a duel that is not of the run
        Assert.Null(SongScene.For("DeckEditor", 3, false, null));
    }

    [Fact]
    public void An_island_with_fight_songs_of_its_own_plays_only_those_and_nobody_else_hears_them()
    {
        string first = "Island - Sandbox Desert/Combat 1 - S.ogg", second = "Island - Sandbox Desert/Combat 2 - P.ogg";
        var songs = Songs.Append(first).Append(second).ToArray();
        var desert = CareerMap.For("sandbox-desert");
        foreach (var kind in new[] { CareerFightKind.Path, CareerFightKind.Boss })
            Assert.Equal(new[] { first, second }, Jukebox.Fitting(songs, SongScene.ForCareer("DuelScreen", desert, kind)!));
        Assert.Equal(new[] { second }, Jukebox.Following(songs, first));
        Assert.Equal(new[] { first }, Jukebox.Following(songs, second));
        foreach (var scene in CareerMap.All.Where(p => p != desert).Select(p => SongScene.ForCareer("DuelScreen", p, CareerFightKind.Path)!)
            .Append(SongScene.ForCareer("CareerScreen", desert, null)!).Append(new(SongPlace.Fight, desert.Stretch)).Append(new(SongPlace.Fight)))
            Assert.Equal(Jukebox.Fitting(Songs, scene), Jukebox.Fitting(songs, scene));
    }

    [Fact]
    public void Every_place_of_the_career_map_has_songs_and_only_the_arcs_have_their_noise()
    {
        foreach (var place in CareerMap.All)
        {
            var walk = SongScene.ForCareer("CareerScreen", place, null)!;
            bool home = place.Id == CareerMap.Square;
            Assert.Equal(new SongScene(home ? SongPlace.Lobby : SongPlace.Explore, home ? 0 : place.Stretch, null, place.Id), walk);
            Assert.NotEmpty(Jukebox.Fitting(Songs, walk));
            Assert.Equal(place.Kind == PlaceKind.Arc, Jukebox.AirOf(Songs, walk) is not null);
            Assert.Equal(new SongScene(SongPlace.Fight, place.Stretch, null, place.Id), SongScene.ForCareer("DuelScreen", place, CareerFightKind.Path));
            Assert.Equal(EventKind.Boss, SongScene.ForCareer("DuelScreen", place, CareerFightKind.Boss)!.Room);
        }
        var square = CareerMap.For(CareerMap.Square);
        Assert.Equal("Menu/4 - Friends by the Fire.ogg", Jukebox.Fitting(Songs, SongScene.ForCareer("CareerScreen", square, null)!)[0]);
        Assert.Equal(4, Jukebox.Fitting(Songs, SongScene.ForCareer("DuelScreen", square, CareerFightKind.Bet)!).Count);       // a bet: any fight song
        Assert.Equal("Shared/Bazaar - faint noise.ogg", Jukebox.AirOf(Songs, SongScene.ForCareer("RunEventPage", square, null)!));
        Assert.Null(SongScene.ForCareer("DeckEditor", square, null));
        Assert.Equal(new SongScene(SongPlace.Menu), SongScene.ForCareer("TitleScreen", square, null));
    }

    [Fact]
    public void A_song_file_is_read_with_the_right_length_and_the_right_tone_on_each_side()
    {
        var x = Vorbis.Decode(Convert.FromBase64String(Tone));       // half a second: 440 Hz at 0.5 on the left, 1000 Hz at 0.25 on the right
        Assert.Equal(22050 * 2, x.Length);
        double Power(int side, double f)
        {
            double re = 0, im = 0;
            for (int i = 4410; i < 17640; i++) { double a = 2 * Math.PI * f * i / Clip.Rate; re += x[2 * i + side] * Math.Cos(a); im += x[2 * i + side] * Math.Sin(a); }
            return 2 * Math.Sqrt(re * re + im * im) / 13230 / 32768;
        }
        Assert.InRange(Power(0, 440), 0.47, 0.53);
        Assert.InRange(Power(1, 1000), 0.23, 0.27);
        Assert.True(Power(0, 1000) < 0.02 && Power(1, 440) < 0.02);
    }

    [Fact]
    public void A_damaged_or_foreign_file_is_refused_in_words()
    {
        var good = Convert.FromBase64String(Tone);
        Assert.Throws<InvalidDataException>(() => Vorbis.Decode(new byte[100]));
        Assert.Throws<InvalidDataException>(() => Vorbis.Decode(good[..200]));
        var dice = new Random(5);
        for (int n = 0; n < 200; n++)
        {
            var bad = (byte[])good.Clone();
            for (int i = 0; i < 5; i++) bad[dice.Next(60, bad.Length)] = (byte)dice.Next(256);
            try { Vorbis.Decode(bad); }
            catch (InvalidDataException) { }        // nothing else may come out of it
        }
    }

    [Fact]
    public void One_song_fades_out_before_the_next_one_fades_in()
    {
        var mixer = new Mixer { MusicVolume = 1 };
        short[] Flat(short v) => Enumerable.Repeat(v, 2000).ToArray();
        var piece = new short[882];
        List<int> Play(int pieces) => Enumerable.Range(0, pieces).Select(_ => { mixer.Next(piece); return (int)piece[^1]; }).ToList();

        mixer.ChangeMusic(Flat(10000));
        Assert.InRange(Play(150)[^1], 9000, 10000);
        mixer.ChangeMusic(Flat(-10000));
        var change = Play(300);
        Assert.InRange(change[0], 8000, 10000);         // no jump
        Assert.InRange(change[^1], -10000, -9000);
        Assert.All(change.Zip(change.Skip(1)), p => Assert.True(Math.Abs(p.First - p.Second) < 200));
        mixer.ChangeMusic(null);
        Play(150);
        Assert.True(mixer.Quiet);
    }

    private const string Tone =
        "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" +
        "aaqq68oybNs0VdV1ZRmoqqrKriwD11VV15VlAQDgCQ4AQAU2rI5wUjQWWGjISgAgAwCAIAQhpRRCSimElFIIKaUQEgAAMOAAABBgQhkoNGRFABAnAAAgJKWCTkoloZRSSimllFJKKaWUUkoppZRSSimllFJKKaWU" +
        "UkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWTUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUklJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSiml" +
        "lFJJKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSiml" +
        "lFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZQKANCN" +
        "cADQfTChDBQashIASAUAAIxRijEIqcVWIcSYcxJaa61CiDHnJLSUYs+YcxBKaS22njHHIJSSWou9lM5JSa21GHsqHaOSUksx9t5LKSWl2GLsvaeQQo4txth7zzGlFlursfdeY0qx1Rhj7733GGOrsdbee+8xtlZr" +
        "jgUAYDY4AEAk2LA6wknRWGChISsBgJAAAMIYpRhjzDnnnHNOSskYc85BCCGEEEopGWPMOQghhBBCKSVjzjkHIYRQQiilZMw56CCEUEIopZTOOQcdhBBCCaWUkjHnIIQQQgmllFI65yCEEEIopYRUSimdgxBCKCGE" +
        "UkpJKYQQQgihhFBSKSmFEEIIIYRQQkolpRBCCCGEEEpIpaSUUgghhBBCCKWUlFIKJZQQQiihpJJKKaWEEEoIoaRUUiqplBJCCCWEkkpKKZVUSighhFIAAMCBAwBAgBF0klFlETaacOEBKDRkJQAQBQAAGQcdlJYb" +
        "gJBy1FqHHIQUWwuRQwxajJ1yjEFKKWSQMcaklZJCxxik1GJLoYMUe8+5ldQCAAAgCAAIMAEEBggKvhACYgwAQBAiM0RCYRUsMCiDBod5APAAESERACQmKNIuLqDLABd0cdeBEIIQhCAWB1BAAg5OuOGJNzzhBifo" +
        "FJU6EAAAAACABQB4AABAKICIiGauwuICI0Njg6PD4wNEAAAAAACwAOADAAAJASIimrkKiwuMDI0Njg6PD5AAAEAAAQAAAAAQQAACAgIAAAAAAAEAAAACAk9nZ1MABCJWAAAAAAAAnKYkoQIAAABmel1mFyJZPkA/" +
        "Pz8+Qj9APT4/PkA+Qj0/PT9inO2PeeNI//4ndgA4CIB9v3hpaJjpN8nAnWQ/n89nFUVRBDorX4OH5PWIBexUQWp7OR9+hpeEVngfEQGrA3ALUAEAAAAAAAAAAAAAAADuzwDg+mo1zWRZlpc6lxC99epXv/nH37xy" +
        "e3+754J8aP016IR1S69bs3bN2jUFfjs/lbuUdrMJTm4FWG3vj4ef/7HCG+8NQAv++v99CwC3gOfMAAAAAAAAAAAAAAAAgB+cBwAAAADgTgn8RwB+Oz/Vu5R5sw1ObhWw2t4fDz//Y4U33huAVgC4BTwlAAAAAAAA" +
        "AAAAAAAAYL0PAAAAgNvDZN+R6d+Kl6YDABAAfjs/lbuUdrMbnNwoWG3vj4ef/7HCE+8NQAv+3/ptANwBVwkAAAAAAAAAAAAAAAA8srY1AAAAAADt//fLFgAAfjs/1buUebMNTm4VsNreHw8//2WFG+8NQCsA3AKu" +
        "2wEAAAAAAAAAAAAAAAB8AgAAAEBu32/C9p7tpTkAAEQAfjs/lbuUdrMDTm4rWG2vj4ef4VvhxnsD0IL//+1vAeDJADD8NgAAAAAAAAAAAAAAAOB7bwwAAAAAwDtPbQAAfjs/lbuUdrMBTu4HWG2vj4ef4VvhxnsD" +
        "0AoAN4HnAgAAAAAAAAAAAAAAAOz3LQAAAADz4RE6vSGMB9MBAAB+Oz+Vu5R2swlObgVYbe+Ph5//ssKN9wagFQCeDAB9fBIAAAAAAAAAAAAAAABgPWwAAAAA/mMjPdsuetgDAEALAAB+Oz+Vu5R2swFObgVYbe+P" +
        "h5//scIT7w1AKwDcAq7bAAAAAAAAAAAAAAAAAOu5AQAAAKRkH+6R3oth0gsAQAB+Oz+Vu5R2swlO7gdYbe+Ph5//scIT7w1AKwDcAq4KAAAAAAAAAAAAAAAAsD9ZAAAAAHQeLi/ROat6v20HACACfjs/lbuUdrMD" +
        "Tm4rWG3vj4ef/7HCG+8NQAv+//tvAeAW8FQAAAAAAAAAAAAAAADA1z4IAAAAAIDOsPMeAX47P9W7lHmzDU5uFbDa3h8PP/9jhSfeG4BWALgFPOcBAAAAAAAAAAAAAAAAvA8AAACAVUKJ/7CNbUwHACAAfjs/lbuU" +
        "drMbnNwoWG3vj4ef/7HCE+8NQAv+3/23AfBkANCfHwAAAAAAAAAAAAAAAMDTeQgAAAAAgM1+LQAAfjs/1buUebMBTvYfWG3vj4ef/7LCjfcGoBUAbgLXAwAAAAAAAAAAAAAAAFifAAAAAJCXLjeROcfC/HMOAAB+" +
        "Oz+Vu5R2swlObgVYbe+Ph5//ssKN9wagFQCeDADDlwAAAAAAAAAAAAAAAAD2cwEAAADwALT3dZj0AgDQBgAAfjs/lbuUdrMBTm4FWG2vj4ef4VvhxnsD0AoAN4HnAgAAAAAAAAAAAAAAAOyHBQAAAGA+Lkdoz5xX" +
        "mR4AAAB+Oz+Vu5R2swFO7gdYbe+Ph5//ssKN9wagFQCeDAB9fLIDAAAAAAAAAAAAAAAA1vs2AAAAAJ/2I9MzHJ0OAEALAAB+Oz+Vu5R2sw1ObgtYbe+Ph5//scIT7w1AC/7q298GwC3gug0AAAAAAAAAAAAAAAB4" +
        "fikfAAAAAEBi9BcAfjs/1buUebMNTm4VsNreHw8//2OFN94bgFYAuAVcFQAAAAAAAAAAAAAAAMAnAAAAAOjsdT5ge+/24hwAACIAfjs/lbuUdrMbnNwoWG3vj4ef/7HCG+8NQAv+//otANwCngoAAAAAAAAAAAAA" +
        "AAD4pDQAAAAAANDZXL6IAH47P9W7lHmzDU5uFbDa3h8PP/9jhSfeG4BWALgFPOcBAAAAAAAAAAAAAAAAvA8AAACAxd4/TP+z5+J0AAACAP7qPrJ3gbareGw4CUBoul3e4vf/CGG/HUd44JLfVV0NNgDAhAQAAAAA" +
        "AAAAEX32uPFs4urv/fxj/lrvqDu3X9/dPWoSqX4YqzZoRC/8+MPTaDabXz6fzz+73e7B7XZLxIII";
}
