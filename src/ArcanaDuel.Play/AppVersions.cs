namespace ArcanaDuel.Play;

/// <summary>How the screens write the game's version (0.8.4.2): the 4th number only when it is not 0.</summary>
public static class AppVersions
{
    /// <summary>"0.8.4.2" for 0.8.4.2, "0.8.5" for 0.8.5.0. Empty when there is no version.</summary>
    public static string Label(Version? version) =>
        version is null ? "" : version.ToString(version.Revision > 0 ? 4 : 3);
}
