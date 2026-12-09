using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.2, campaign C3 (mode selection screen), the shared half that needs no lobby: the list of modes and the version label.
/// Every test has a control, written in its comment: a second reading that gives another answer if the rule broke.</summary>
public sealed class GameModesTests
{
    /// <summary>The list is Duel, Tournament, Boss fights, Roguelike, in that order, each with 2 to 3 plain lines and its own preview id.
    /// CONTROL: the alphabetical order of the same titles is another order (Boss fights would be first), so a list that got sorted fails the
    /// first assertion; and the texts never name the commercial game ("Wizard101", "the real game").</summary>
    [Fact]
    public void Modes_Order()
    {
        var all = GameModes.All;
        Assert.Equal(new[] { "duel", "tournament", "bosses", "roguelike" }, all.Select(m => m.Id));
        Assert.Equal(new[] { "Duel", "Tournament", "Boss fights", "Roguelike" }, all.Select(m => m.Title));

        // control: sorted by title or by id is another order, so the check above is not an accident of sorting
        Assert.NotEqual(all.Select(m => m.Title), all.Select(m => m.Title).OrderBy(t => t, StringComparer.Ordinal));
        Assert.NotEqual(all.Select(m => m.Id), all.Select(m => m.Id).OrderBy(t => t, StringComparer.Ordinal));

        foreach (var m in all)
        {
            Assert.InRange(m.About.Split('\n').Length, 2, 3);
            Assert.DoesNotContain("wizard101", m.About.ToLowerInvariant());
            Assert.DoesNotContain("real game", m.About.ToLowerInvariant());
            Assert.Equal("mode." + m.Id, m.Preview);
        }
        Assert.Equal(all.Count, all.Select(m => m.Preview).Distinct().Count());
        Assert.Equal(GameModes.Find("bosses"), all[2]);
        Assert.Null(GameModes.Find("nothing"));
        // the lobby page ids come from the same names
        Assert.Equal(new string?[] { null, "duel", "tournament", "bosses" },
            new[] { LobbyStep.Modes, LobbyStep.Duel, LobbyStep.Tournament, LobbyStep.Bosses }.Select(GameModes.IdOf));
    }

    /// <summary>Roguelike is not in a lobby yet: it shows as "Roguelike (coming soon)" there and as "Roguelike" alone, and it is not startable
    /// alone until C5 (so the screens grey it with no start). CONTROL: the other three show their plain title in a lobby, are in the lobby, and
    /// start alone, so a rule that greyed everything (or nothing) would fail here.</summary>
    [Fact]
    public void Roguelike_GreyInLobby()
    {
        var rogue = GameModes.Find(GameModes.Roguelike)!;
        Assert.Equal("Roguelike (coming soon)", rogue.TitleIn(lobby: true));
        Assert.Equal("Roguelike", rogue.TitleIn(lobby: false));
        Assert.False(rogue.InLobby);
        Assert.True(rogue.ComingSoonInLobby);
        Assert.True(rogue.Solo);                   // C5 turned it on (the run screens); never in a lobby

        foreach (var m in GameModes.All.Where(m => m.Id != GameModes.Roguelike))
        {
            Assert.Equal(m.Title, m.TitleIn(lobby: true));
            Assert.Equal(m.Title, m.TitleIn(lobby: false));
            Assert.True(m.InLobby);
            Assert.False(m.ComingSoonInLobby);
            Assert.True(m.Solo);
        }
    }

    /// <summary>The label shows the 4th number only when it is not 0: 0.8.4.2 gives "0.8.4.2", 0.8.5.0 gives "0.8.5". CONTROL: the old way
    /// (<c>ToString(3)</c>) writes "0.8.4" for 0.8.4.2, which is the bug this fixes; a version with no 4th number at all and no version also work.</summary>
    [Fact]
    public void AppVersion_Shows4th_WhenNotZero()
    {
        Assert.Equal("0.8.4.2", AppVersions.Label(new Version(0, 8, 4, 2)));
        Assert.Equal("0.8.5", AppVersions.Label(new Version(0, 8, 5, 0)));

        Assert.Equal("0.8.4", new Version(0, 8, 4, 2).ToString(3));        // control: the unfixed label loses the 2
        Assert.NotEqual(new Version(0, 8, 4, 2).ToString(3), AppVersions.Label(new Version(0, 8, 4, 2)));
        Assert.Equal("0.8.5", AppVersions.Label(new Version(0, 8, 5)));
        Assert.Equal("", AppVersions.Label(null));
    }
}
