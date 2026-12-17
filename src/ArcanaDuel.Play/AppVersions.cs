namespace ArcanaDuel.Play;

/// <summary>How the screens write the game's version (0.8.4.2): the 4th number only when it is not 0.</summary>
public static class AppVersions
{
    /// <summary>"0.8.4.2" for 0.8.4.2, "0.8.5" for 0.8.5.0. Empty when there is no version.</summary>
    public static string Label(Version? version) =>
        version is null ? "" : version.ToString(version.Revision > 0 ? 4 : 3);

    /// <summary>The release name (0.8.4.3.1 has 5 numbers, a <see cref="Version"/> holds 4): the informational version text of the build, with anything from the first '+' on
    /// (the commit a build may add) cut off. No such text (null, empty, blank, or only a '+' suffix): the <see cref="Label(Version?)"/> of <paramref name="fallback"/>.</summary>
    public static string Label(string? informationalVersion, Version? fallback)
    {
        string text = informationalVersion ?? "";
        int plus = text.IndexOf('+');
        if (plus >= 0) text = text[..plus];
        text = text.Trim();
        return text.Length > 0 ? text : Label(fallback);
    }

    /// <summary>The label of a game's own assembly: its <see cref="AssemblyInformationalVersionAttribute"/> through <see cref="Label(string?, Version?)"/>, its version number when it has none.</summary>
    public static string Of(System.Reflection.Assembly assembly) =>
        Label(assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                  .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion,
              assembly.GetName().Version);
}
