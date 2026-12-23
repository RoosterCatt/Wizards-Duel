using System.Globalization;

namespace ArcanaDuel.Art;

/// <summary>The colours of the drawings: the names the drawing files use, the ink, the sticker edge, and the fresher school colours of the new look.</summary>
public static class ArtColours
{
    /// <summary>The ink of the middle look, of the wild look, and the pen colour the old drawings name.</summary>
    public const string Ink = "#3a2012", WildInk = "#1d0b22", OldInk = "#4a2c17";
    /// <summary>The sticker edge.</summary>
    public const string Halo = "#fff4da";

    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["k"] = OldInk, ["w"] = "#ffffff", ["y"] = "#ffd24a", ["o"] = "#ff9a2e", ["r"] = "#d9463a", ["p"] = "#f2a0a0", ["t"] = "#f2cb9b", ["b"] = "#9a6633", ["g"] = "#8fd06a",
        ["G"] = "#3d7a38", ["s"] = "#c9c4b8", ["S"] = "#8b8678", ["i"] = "#c8ecff", ["I"] = "#5c9cc4", ["n"] = "#efe8d4", ["u"] = "#b4bfca", ["U"] = "#66727f",
    };

    private static readonly Dictionary<string, string> Schools = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fire"] = "#d8432a", ["ice"] = "#3a8fcb", ["storm"] = "#7348c4", ["myth"] = "#d3a013", ["life"] = "#3f9e49", ["death"] = "#6b6f8a", ["balance"] = "#b8703a",
        ["star"] = "#3a82b8", ["sun"] = "#d8921a", ["moon"] = "#8086c4", ["shadow"] = "#54427a",
    };

    /// <summary>The colour the screens still give a school, and the fresher one of the new look for it.</summary>
    private static readonly Dictionary<string, string> Fresher = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#c8452b"] = Schools["fire"], ["#3f86b8"] = Schools["ice"], ["#6a4ab0"] = Schools["storm"], ["#b88a12"] = Schools["myth"], ["#3d8a45"] = Schools["life"], ["#4b4f63"] = Schools["death"],
        ["#a8693a"] = Schools["balance"], ["#2f6f9e"] = Schools["star"], ["#c07f12"] = Schools["sun"], ["#6f74a8"] = Schools["moon"], ["#3c2f4d"] = Schools["shadow"],
    };

    /// <summary>A school colour of the old look in the new one; any other colour as it is.</summary>
    public static string Fresh(string hex) => Fresher.GetValueOrDefault(hex, hex);

    /// <summary>A school's colour in the new look, or null for a school it does not know.</summary>
    public static string? School(string school) => Schools.GetValueOrDefault(school);

    /// <summary>What a colour word of a drawing means; <paramref name="school"/> is the colour of <c>c</c> (<c>d</c> darker, <c>l</c> lighter). The answer is <c>#rrggbb</c>, or <c>#rrggbbaa</c> for one
    /// that lets something through: the old file writes that <c>#aarrggbb</c> (as WPF reads it), the new one with the strength last.</summary>
    public static string Resolve(string word, string school, bool isNew = true) => word switch
    {
        "c" => school,
        "d" => Mix(school, "#1a1420", 0.66),
        "l" => Mix(school, "#ffffff", 0.66),
        _ when word[0] == '#' => word.Length switch
        {
            4 => $"#{word[1]}{word[1]}{word[2]}{word[2]}{word[3]}{word[3]}",
            9 when !isNew => $"#{word[3..]}{word[1..3]}",
            _ => word,
        },
        _ => Named.TryGetValue(word, out var hex) ? hex : throw new FormatException($"unknown colour '{word}'"),
    };

    /// <summary><paramref name="amount"/> of the first colour and the rest of the second.</summary>
    public static string Mix(string hex, string onto, double amount)
    {
        var (r, g, b) = Rgb(hex);
        var (r2, g2, b2) = Rgb(onto);
        int M(float x, float y) => (int)Math.Floor(x * amount + y * (1 - amount) + 0.5);
        return $"#{M(r, r2):x2}{M(g, g2):x2}{M(b, b2):x2}";
    }

    /// <summary>A colour of the new look as the screens read it: <c>#rrggbbaa</c> becomes <c>#aarrggbb</c>.</summary>
    public static string Old(string hex) => hex.Length == 9 ? $"#{hex[7..]}{hex[1..7]}" : hex;

    /// <summary>The three channels, 0 to 255.</summary>
    internal static (float R, float G, float B) Rgb(string hex)
    {
        if (hex.Length == 9) hex = hex[..7];
        if (hex.Length != 7 || hex[0] != '#' || !int.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v)) throw new FormatException($"'{hex}' is not a colour.");
        return (v >> 16 & 255, v >> 8 & 255, v & 255);
    }

    /// <summary>How strong a colour is, 1 for a plain one.</summary>
    internal static float Alpha(string hex) => hex.Length == 9 ? int.Parse(hex.AsSpan(7), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture) / 255f : 1;
}
