using ArcanaDuel.App.Ui;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>0.8.4.2: the 2D game writes its own version with the 4th number when it is not 0 (the Title line and every replay use
/// <see cref="MainWindow.AppVersion"/>). Control: the old three-number text of the same assembly is shorter, so a revert to ToString(3) fails.</summary>
public sealed class VersionLabelTests
{
    [Fact]
    public void The_2D_game_shows_the_4th_number_of_its_own_version()
    {
        var version = typeof(MainWindow).Assembly.GetName().Version!;
        Assert.Equal("0.8.4.3.1", MainWindow.AppVersion);                         // <GameVersion> in ArcanaDuel.App.csproj, fed to the assembly's InformationalVersion (no +commit)
        Assert.Equal("0.8.4.3", version.ToString());                              // <Version>: the build number is the first four numbers
        Assert.NotEqual(AppVersions.Label(version), MainWindow.AppVersion);       // control: the 4-number path alone says "0.8.4.3"
        Assert.NotEqual(version.ToString(3), MainWindow.AppVersion);              // control: the old label is "0.8.4"
    }
}
