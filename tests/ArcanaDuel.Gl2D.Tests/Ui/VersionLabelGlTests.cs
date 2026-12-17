using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>0.8.4.2: the Linux game's twin of the WPF version label test. Control: the old three-number text of the same assembly is shorter.</summary>
public sealed class VersionLabelGlTests
{
    [Fact]
    public void The_Linux_game_shows_the_4th_number_of_its_own_version()
    {
        var version = typeof(AppRouter).Assembly.GetName().Version!;
        Assert.Equal("0.8.4.3.1", AppRouter.AppVersion);                          // <GameVersion> in ArcanaDuel.Gl2D.csproj, fed to the assembly's InformationalVersion (no +commit)
        Assert.Equal("0.8.4.3", version.ToString());                              // <Version>: the build number is the first four numbers
        Assert.NotEqual(AppVersions.Label(version), AppRouter.AppVersion);        // control: the 4-number path alone says "0.8.4.3"
        Assert.NotEqual(version.ToString(3), AppRouter.AppVersion);               // control: the old label is "0.8.4"
        Assert.Equal("0.8.4.3.1", Program.Version);                               // the window title and the --check text
        Assert.Equal(AppRouter.AppVersion, Program.Version);                      // the title screen, the replays and --check use this one text
    }
}
