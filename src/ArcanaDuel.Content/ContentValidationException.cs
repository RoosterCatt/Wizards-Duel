namespace ArcanaDuel.Content;

/// <summary>
/// Thrown by <see cref="ContentPackLoader"/> when a pack is malformed or violates the content
/// rules. Carries EVERY problem found (not just the first), each naming the offending record, so an
/// author can fix a pack in one pass. Raw System.Text.Json exceptions never escape the loader;
/// they are folded into <see cref="Errors"/>.
/// </summary>
public sealed class ContentValidationException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public ContentValidationException(IEnumerable<string> errors)
        : this(errors.ToList())
    {
    }

    private ContentValidationException(List<string> errors)
        : base(BuildMessage(errors))
    {
        Errors = errors;
    }

    private static string BuildMessage(List<string> errors) =>
        $"Content pack failed validation with {errors.Count} error(s):" +
        string.Concat(errors.Select(e => $"{Environment.NewLine}  - {e}"));
}
