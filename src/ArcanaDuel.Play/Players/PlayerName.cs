namespace ArcanaDuel.Play;

/// <summary>What a username may be, and when two of them are the same player. Upper and lower case make no difference.</summary>
public static class PlayerName
{
    public const int MinLength = 2, MaxLength = 16;

    /// <summary>The name as it will be shown, or null with the reason in plain words.</summary>
    public static string? Clean(string? typed, out string? whyNot)
    {
        string name = (typed ?? "").Trim();
        whyNot = name.Length == 0 ? "Type a username."
            : name.Length < MinLength ? $"A username has at least {MinLength} characters."
            : name.Length > MaxLength ? $"A username has at most {MaxLength} characters."
            : name.All(IsAllowed) && name.Any(char.IsAsciiLetterOrDigit) ? null
            : "Use letters a to z, numbers, - and _ only. No spaces.";
        return whyNot is null ? name : null;
    }

    private static bool IsAllowed(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';

    /// <summary>The same for every way to write one name. Also its file name, so it is safe as one.</summary>
    public static string Key(string name) => name.Trim().ToLowerInvariant();

    public static bool Same(string? a, string? b) => a is not null && b is not null && Key(a) == Key(b);
}
