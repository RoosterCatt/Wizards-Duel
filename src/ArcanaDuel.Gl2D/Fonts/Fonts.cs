using System.Reflection;

namespace ArcanaDuel.Gl2D;

/// <summary>The Lato fonts and their licence, embedded in this assembly (so the single-file publish carries them; no file path needed).</summary>
public static class Fonts
{
    private const string Prefix = "ArcanaDuel.Gl2D.Fonts.";

    /// <summary>The bytes of Lato Regular (a TrueType file).</summary>
    public static byte[] Regular() => Bytes("Lato-Regular.ttf");

    /// <summary>The bytes of Lato Bold (a TrueType file).</summary>
    public static byte[] Bold() => Bytes("Lato-Bold.ttf");

    /// <summary>The SIL Open Font License text that goes with the fonts.</summary>
    public static string License() => System.Text.Encoding.UTF8.GetString(Bytes("OFL.txt"));

    private static byte[] Bytes(string name)
    {
        using var s = typeof(Fonts).Assembly.GetManifestResourceStream(Prefix + name)
            ?? throw new FileNotFoundException($"Embedded resource {Prefix}{name} is missing. Found: {string.Join(", ", typeof(Fonts).Assembly.GetManifestResourceNames())}");
        var bytes = new byte[s.Length];
        s.ReadExactly(bytes);
        return bytes;
    }
}
