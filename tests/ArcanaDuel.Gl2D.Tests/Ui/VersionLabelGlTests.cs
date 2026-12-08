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
        Assert.Equal(AppVersions.Label(version), AppRouter.AppVersion);
        Assert.Equal("0.8.4.2", AppRouter.AppVersion);                            // <Version> in ArcanaDuel.Gl2D.csproj
        Assert.NotEqual(version.ToString(3), AppRouter.AppVersion);               // control: the old label is "0.8.4"
    }
}
