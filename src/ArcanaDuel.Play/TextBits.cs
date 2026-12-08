using System.Globalization;

namespace ArcanaDuel.Play;

/// <summary>
/// What a small picture stands for. The 2D screen can print words; the 3D cards draw these instead.
/// Shared by <see cref="CardText"/> and <see cref="EffectText"/>.
/// </summary>
public enum IconKind
{
    Damage,
    Heal,
    Blade,
    Weakness,
    Shield,
    Trap,
    DamageOverTime,
    HealOverTime,
    Aura,
    Dispel,
    Stun,
    StunBlock,
    Reshuffle,

    /// <summary>A charm for healing, accuracy or armor pierce.</summary>
    Charm,

    /// <summary>A spell that counts for everyone in the duel.</summary>
    Global,

    /// <summary>Turns a hit into another school.</summary>
    Prism,

    /// <summary>Takes a fixed amount of damage.</summary>
    Absorb,

    /// <summary>Stops the next spell of a school.</summary>
    Counter,

    /// <summary>Pips given, taken or destroyed.</summary>
    Pips,

    /// <summary>A card that goes on another card.</summary>
    Enchant,

    /// <summary>Something the other side hid.</summary>
    Hidden,

    /// <summary>A spell that is paid for and comes next turn.</summary>
    Waiting,

    /// <summary>A minion, or something for one.</summary>
    Minion,

    /// <summary>A ward that gives the next hit on its holder more armor pierce.</summary>
    Spike,

    /// <summary>A pact with a shadow creature, or its form.</summary>
    Shadow,

    /// <summary>Creatures go for this one first, or leave it alone.</summary>
    Taunt,
    Pacify,

    /// <summary>Works for the other side for one spell, or may find the wrong target.</summary>
    Beguile,

    /// <summary>Comes back when it is defeated.</summary>
    Guardian,

    /// <summary>A wizard that is something else for now.</summary>
    Polymorph,
}

/// <summary>Small string helpers the text helpers share. No rules in here, only wording.</summary>
internal static class TextBits
{
    /// <summary>A real minus sign (U+2212), as in docs/cards-preview.html.</summary>
    public const string Minus = "−";

    /// <summary>An en dash (U+2013) for ranges, as in docs/cards-preview.html.</summary>
    public const string EnDash = "–";

    /// <summary>A multiplication sign (U+00D7) for "2 × 475 damage".</summary>
    public const string Times = "×";

    /// <summary>The same words with other numbers, as one text: "340 damage" and "255 damage" become "340/255 damage". Null when more than the numbers differ.</summary>
    public static string? WithAllNumbers(IReadOnlyList<string> versions)
    {
        var parts = versions.Select(v => System.Text.RegularExpressions.Regex.Split(v, @"(\d+(?:\.\d+)?)")).ToArray();
        if (parts.Any(p => p.Length != parts[0].Length)) return null;
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < parts[0].Length; i++)
        {
            bool same = parts.All(p => p[i] == parts[0][i]);
            if (!same && i % 2 == 0) return null;
            text.Append(same ? parts[0][i] : string.Join('/', parts.Select(p => p[i])));
        }
        return text.ToString();
    }

    /// <summary>The lines of a card for one picked enemy, for two, for three and for four, put together as far as only the numbers differ. <c>For</c>: the
    /// numbers of enemies the lines are for.</summary>
    public static IReadOnlyList<(IReadOnlyList<int> For, IReadOnlyList<string> Lines)> Together(IReadOnlyList<IReadOnlyList<string>> versions)
    {
        static IReadOnlyList<string>? Merged(IReadOnlyList<string>[] some)
        {
            if (some.Any(v => v.Count != some[0].Count)) return null;
            var lines = Enumerable.Range(0, some[0].Count).Select(i => WithAllNumbers(some.Select(v => v[i]).ToArray())).ToArray();
            return lines.Contains(null) ? null : lines.OfType<string>().ToArray();
        }
        var groups = new List<(IReadOnlyList<int>, IReadOnlyList<string>)>();
        for (int at = 0, count; at < versions.Count; at += count)
        {
            count = versions.Count - at;
            while (Merged(versions.Skip(at).Take(count).ToArray()) is null) count--;
            groups.Add((Enumerable.Range(at + 1, count).ToArray(), Merged(versions.Skip(at).Take(count).ToArray())!));
        }
        return groups;
    }

    /// <summary>The same, and what stands at the end of all of them and says the same but for the numbers is taken out of them: it is told once, for all.</summary>
    /// <param name="alone">True for a line that can be read without the ones before it.</param>
    /// <param name="own">How many lines at the start have to stay where they are.</param>
    public static (IReadOnlyList<(IReadOnlyList<int> For, IReadOnlyList<string> Lines)> Groups, IReadOnlyList<string> All) Together(
        IReadOnlyList<IReadOnlyList<string>> versions, Func<string, bool> alone, Func<IReadOnlyList<string>, int> own)
    {
        var groups = Together(versions);
        if (groups.Count == 1) return (groups, Array.Empty<string>());
        var all = new List<string>();
        while (versions.All(v => v.Count - all.Count > own(v) && alone(v[^(all.Count + 1)]))
            && WithAllNumbers(versions.Select(v => v[^(all.Count + 1)]).ToArray()) is { } line) all.Insert(0, line);
        return (Together(versions.Select(v => (IReadOnlyList<string>)v.Take(v.Count - all.Count).ToArray()).ToArray()), all);
    }

    /// <summary>"fire" becomes "Fire". The ids of our schools are single lower-case words.</summary>
    public static string School(string id) =>
        string.IsNullOrEmpty(id) ? id : char.ToUpperInvariant(id[0]) + id[1..];

    /// <summary>A fraction as a whole percent without a sign: 0.35 is "35%", 0.125 is "12.5%".</summary>
    public static string Percent(double fraction) =>
        Math.Round(Math.Abs(fraction) * 100.0, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    /// <summary>A fraction with a sign: "+35%" or "&#x2212;80%".</summary>
    public static string Signed(double fraction) => (fraction < 0 ? Minus : "+") + Percent(fraction);

    public static string Plural(int count, string one, string many) => count == 1 ? one : many;

    /// <summary>"Fire", "Fire and Storm", "Fire, Ice, and Storm" (or with "or").</summary>
    public static string JoinList(IReadOnlyList<string> items, string conjunction = "and") => items.Count switch
    {
        0 => "",
        1 => items[0],
        2 => $"{items[0]} {conjunction} {items[1]}",
        _ => string.Join(", ", items.Take(items.Count - 1)) + $", {conjunction} {items[^1]}",
    };

    /// <summary>"hit", "Fire hit", "Fire or Ice hit", "hit of your school".</summary>
    public static string Of(IReadOnlyList<string>? schools, string thing, string joint = "or") =>
        schools is null || schools.Count == 0 ? thing
        : schools[0] == Core.Spell.CasterSchool ? $"{thing} of your school"
        : schools[0] == Core.Spell.TargetSchool ? $"{thing} of their school"
        : $"{JoinList(Schools(schools), joint)} {thing}";

    /// <summary>Display names of school ids, in the order given.</summary>
    public static IReadOnlyList<string> Schools(IEnumerable<string> ids) => ids.Select(School).ToArray();

    /// <summary>Lower-cases the first letter when it is a letter ("Heals 5" becomes "heals 5"); numbers and signs stay.</summary>
    public static string LowerFirst(string s) =>
        s.Length > 0 && char.IsLetter(s[0]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;
}
