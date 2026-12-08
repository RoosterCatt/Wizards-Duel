namespace ArcanaDuel.Core;

/// <summary>Which family a school belongs to. Data only until the engine consumes it.</summary>
public enum SchoolKind
{
    /// <summary>One of the seven primary schools (fire, ice, storm, myth, life, death, balance).</summary>
    Primary,

    /// <summary>An astral school (sun, moon, star).</summary>
    Astral,

    /// <summary>The shadow school.</summary>
    Shadow,
}

/// <summary>
/// A magic school: an id and name, plus optional relationship data. <paramref name="Opposes"/> is the id of the
/// school this one is opposed to (null = none); the relationship is two-way and the content validator enforces
/// that. <paramref name="Kind"/> is the school family. <paramref name="Identity"/> is a short line, in our own
/// words, describing the school's mechanical identity. The optional fields default, so the two-argument
/// <c>new School(id, name)</c> still works. Opposition, kind and identity are DATA ONLY (no combat effect yet);
/// boost/resist affinities and pip-type rules are layered on in later steps. Original, authored content.
/// </summary>
public sealed record School(
    string Id,
    string Name,
    string? Opposes = null,
    SchoolKind Kind = SchoolKind.Primary,
    string? Identity = null);
