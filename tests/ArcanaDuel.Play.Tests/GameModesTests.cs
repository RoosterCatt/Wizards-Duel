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
        Assert.Equal(new[] { "duel", "tournament", "bosses", "roguelike", "career" }, all.Select(m => m.Id));
        Assert.Equal(new[] { "Duel", "Tournament", "Boss fights", "Roguelike", "Career" }, all.Select(m => m.Title));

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

    /// <summary>Roguelike is a lobby mode since E9 (0.8.4.3): its plain title shows in a lobby (no "(coming soon)"), it is in the lobby and still startable alone,
    /// and <see cref="LobbyStep.Roguelike"/> carries the "roguelike" mode id. CONTROL: no mode is "(coming soon)" any more, and the old grey wording never appears;
    /// so a rule that left Roguelike coming-soon (or greyed every mode) would fail. Every mode is now in-lobby, solo and not coming-soon.</summary>
    [Fact]
    public void Roguelike_NowInLobby()
    {
        var rogue = GameModes.Find(GameModes.Roguelike)!;
        Assert.Equal("Roguelike", rogue.TitleIn(lobby: true));
        Assert.Equal("Roguelike", rogue.TitleIn(lobby: false));
        Assert.True(rogue.InLobby);
        Assert.False(rogue.ComingSoonInLobby);
        Assert.True(rogue.Solo);
        Assert.Equal("roguelike", GameModes.IdOf(LobbyStep.Roguelike));

        foreach (var m in GameModes.All)
        {
            Assert.Equal(m.Title, m.TitleIn(lobby: true));                 // control: nobody is "(coming soon)" now
            Assert.Equal(m.Title, m.TitleIn(lobby: false));
            Assert.DoesNotContain("coming soon", m.TitleIn(lobby: true));
            Assert.Equal(m.Id != GameModes.Career, m.InLobby);             // a career's friends come into its own world, not through a lobby
            Assert.Equal(m.InLobby, m.WhyNotInLobby is null);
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

    /// <summary>0.8.4.3.1: the release name has 5 numbers, a System.Version holds 4, so the label comes from the informational version TEXT (anything from the first '+' cut off),
    /// and only when there is none from the 4-number version. CONTROL: the 4-number path alone says "0.8.4.3", which is the bug this fixes.</summary>
    [Fact]
    public void AppVersion_FromTheInformationalText_KeepsFiveNumbers()
    {
        var build = new Version(0, 8, 4, 3);
        Assert.Equal("0.8.4.3.1", AppVersions.Label("0.8.4.3.1", build));
        Assert.Equal("0.8.4.3.1", AppVersions.Label("0.8.4.3.1+abc123", build));            // the commit a build may add is cut off
        Assert.Equal("0.8.4.3", AppVersions.Label("", build));                              // no text: the 4-number rule
        Assert.Equal("0.8.4.3", AppVersions.Label(null, build));
        Assert.Equal("0.8.4.3", AppVersions.Label("+abc123", build));                       // only a suffix is no text
        Assert.Equal("", AppVersions.Label(null, null));
        Assert.Equal("0.8.5", AppVersions.Label(null, new Version(0, 8, 5, 0)));            // the old rule is unchanged

        Assert.Equal("0.8.4.3", AppVersions.Label(build));                                 // control: the 4-number path alone loses the .1
        Assert.NotEqual(AppVersions.Label(build), AppVersions.Label("0.8.4.3.1", build));
    }
}
