using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>The groups the card browser offers. A card is in exactly one, the one its kind line names ("Attack on one enemy").</summary>
public enum CardGroup
{
    Attack,
    Heal,
    BladeOrTrap,
    Shield,

    /// <summary>A card that goes on another card.</summary>
    Enchant,

    /// <summary>A card that is made out of two others in a duel and is in no deck.</summary>
    Fusion,

    /// <summary>Weaknesses, auras, removals, stuns, dispels, pips, reshuffles.</summary>
    Other,
}

/// <summary>What the player asked to see. An empty set means "any", so a new query shows every card.</summary>
public sealed record CardQuery
{
    /// <summary>School ids, in any case. A fusion belongs to its own school and to the one whose wizards make it.</summary>
    public IReadOnlyCollection<string> Schools { get; init; } = Array.Empty<string>();

    public IReadOnlyCollection<CardGroup> Groups { get; init; } = Array.Empty<CardGroup>();

    /// <summary>Pip costs, a school pip counted as two. <see cref="CardFilter.ManyPips"/> stands for that many or more.</summary>
    public IReadOnlyCollection<int> Pips { get; init; } = Array.Empty<int>();

    /// <summary>Only cards that a wizard of <see cref="Level"/> may use in PvP.</summary>
    public bool PvPOnly { get; init; }
    public int Level { get; init; } = WizardLevels.Default;

    /// <summary>Every word of this must be found in the card's name or in the words on the card, in any order.</summary>
    public string Text { get; init; } = "";
}

/// <summary>Puts a set of cards in the house order (school, then pips, then name) and picks the ones a query asks for. The
/// card words are worked out once, so a query is quick enough to run on every key press. Pure: no drawing.</summary>
public sealed class CardFilter
{
    /// <summary>The last pip choice: this many or more.</summary>
    public const int ManyPips = 7;

    private static readonly string[] HouseOrder =
        { "fire", "ice", "storm", "myth", "life", "death", "balance", "star", "sun", "moon", "shadow" };

    private sealed record Entry(Spell Spell, CardGroup Group, string Words);

    private readonly Entry[] _entries;
    private readonly ILookup<string, Spell> _families;
    private readonly bool _stacks;

    /// <param name="spells">The cards to browse. An item card (<see cref="Spell.ItemOnly"/>: only gear grants it) is never listed: it is not a card one can own or put in a deck.</param>
    /// <param name="stacks">All versions of a card count as one, and the first that fits is shown for it.</param>
    public CardFilter(IEnumerable<Spell> spells, bool stacks = false)
    {
        ArgumentNullException.ThrowIfNull(spells);
        spells = spells.Where(s => !s.ItemOnly);
        _stacks = stacks;
        _families = spells.OrderBy(s => s.Version, StringComparer.Ordinal).ToLookup(s => s.Family);
        // A version stands beside its card, whatever it costs.
        spells = _families.SelectMany(f => f);
        _entries = spells
            .OrderBy(s => SchoolRank(s.SchoolId))
            .ThenBy(s => s.SchoolId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => _families[s.Family].First().PipValue)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .Select(Read)
            .ToArray();
        Schools = _entries.Select(e => e.Spell.SchoolId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>How many cards there are without any filter.</summary>
    public int Total => _stacks ? _families.Count : _entries.Length;

    /// <summary>All versions of a card, A first. One without versions is alone.</summary>
    public IReadOnlyList<Spell> Versions(Spell spell) => _families[spell.Family].ToArray();

    /// <summary>The schools that have at least one card, in the house order.</summary>
    public IReadOnlyList<string> Schools { get; }

    /// <summary>The cards the query asks for, in the house order. The cards of the schools it names come before the fusions those make in other schools.</summary>
    public IReadOnlyList<Spell> Apply(CardQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        string[] words = Plain(query.Text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        bool Own(Spell s) => query.Schools.Count == 0 || query.Schools.Contains(s.SchoolId, StringComparer.OrdinalIgnoreCase);
        return _entries.Where(e =>
                (Own(e.Spell)
                    || (!e.Spell.GoesInDecks && query.Schools.Contains(e.Spell.Fusion!.School, StringComparer.OrdinalIgnoreCase)))
                && (query.Groups.Count == 0 || query.Groups.Contains(e.Group))
                && (query.Pips.Count == 0 || query.Pips.Contains(Math.Min(e.Spell.PipValue, ManyPips)))
                && (!query.PvPOnly || DeckRules.IsAllowed(e.Spell, DuelFormat.PvPAlternating, query.Level))
                && words.All(w => e.Words.Contains(w, StringComparison.Ordinal)))
            .Select(e => e.Spell)
            .DistinctBy(s => _stacks ? s.Family : s.Id)
            .OrderBy(s => !Own(s))
            .ToArray();
    }

    public static CardGroup GroupOf(Spell spell) => GroupOf(spell, CardText.For(spell).KindIcon);

    private static CardGroup GroupOf(Spell spell, IconKind icon) => !spell.GoesInDecks ? CardGroup.Fusion : icon switch
    {
        IconKind.Damage or IconKind.DamageOverTime => CardGroup.Attack,
        IconKind.Heal => CardGroup.Heal,
        IconKind.Blade or IconKind.Trap or IconKind.Prism => CardGroup.BladeOrTrap,
        IconKind.Shield or IconKind.Absorb => CardGroup.Shield,
        IconKind.Enchant => CardGroup.Enchant,
        _ => CardGroup.Other,
    };

    private static int SchoolRank(string id)
    {
        int at = Array.FindIndex(HouseOrder, s => s.Equals(id, StringComparison.OrdinalIgnoreCase));
        return at < 0 ? HouseOrder.Length : at;
    }

    private static Entry Read(Spell spell)
    {
        var info = CardText.For(spell);
        var words = new List<string> { info.Title, info.SchoolId, info.Kind };
        words.AddRange(info.Lines.Select(l => l.Text));
        if (info.SchoolPips.Count > 0) words.Add(info.CostWords);
        if (info.CopyLimit is not null) words.Add(info.CopyLimit);
        if (info.MadeOf is not null) words.Add(info.MadeOf);
        return new Entry(spell, GroupOf(spell, info.KindIcon), Plain(string.Join('\n', words)));
    }

    /// <summary>Lower case, with the signs a keyboard has: the cards print a real minus, a range dash and a times sign, and
    /// may have a curly apostrophe.</summary>
    private static string Plain(string text) => text.ToLowerInvariant()
        .Replace(TextBits.Minus, "-", StringComparison.Ordinal)
        .Replace(TextBits.EnDash, "-", StringComparison.Ordinal)
        .Replace(TextBits.Times, "x", StringComparison.Ordinal)
        .Replace('’', '\'');
}
