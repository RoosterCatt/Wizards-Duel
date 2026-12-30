using System.Reflection;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Tests.Sound;

/// <summary>What Monster Lanes has of its own to hear: the song of a match, the signal of overtime and the one for being tired.</summary>
[Collection("GlSounds")]
public sealed class LaneSoundsTests
{
    [Fact]
    public void The_song_of_a_match_is_in_the_program_and_what_is_only_for_the_trailer_is_not()
    {
        var program = typeof(GlSounds).Assembly;
        var songs = Jukebox.Songs(program);
        var pages = program.GetTypes().Select(t => t.Name).ToHashSet();
        Assert.All(new[] { "LaneMatchPage", "LaneSetupPage", "LaneLobbyScreen" }, p => Assert.Contains(p, pages));      // the music goes by these names
        Assert.Equal(new[] { "Monster Lanes/Match - Mind the Middle Lane.ogg" }, Jukebox.Fitting(songs, SongScene.For("LaneMatchPage", 0, false, null)!));
        Assert.DoesNotContain(songs, s => s.Contains("Trailer", StringComparison.OrdinalIgnoreCase) || s.StartsWith("lanes/", StringComparison.Ordinal));
        using var file = program.GetManifestResourceStream(program.GetManifestResourceNames().Single(n => n.Contains("Mind the Middle Lane", StringComparison.Ordinal)))!;
        var all = new byte[file.Length];
        file.ReadExactly(all);
        Assert.InRange(Vorbis.Decode(all).Length / 2.0 / Clip.Rate, 145, 146);
    }

    [Theory]
    [InlineData(LaneNewsKind.MoreTime, Sfx.Overtime)]
    [InlineData(LaneNewsKind.Tired, Sfx.Tired)]
    [InlineData(LaneNewsKind.LastMinute, Sfx.RoundStart)]
    public void The_news_of_a_match_are_heard_once(LaneNewsKind news, Sfx sound)
    {
        var page = new LanePage(LanePack.Make(SampleContent.StarterPack), LaneDeck.Starter(), LaneDeck.Starter(), Difficulty.Easy, 1);
        var heard = new List<Sfx>();
        page.Sound += (what, _) => heard.Add(what);
        typeof(LanePage).GetMethod("Hear", BindingFlags.NonPublic | BindingFlags.Instance, [typeof(LaneNews)])!.Invoke(page, [new LaneNews(news, 0)]);
        Assert.Equal(new[] { sound }, heard);
    }
}
