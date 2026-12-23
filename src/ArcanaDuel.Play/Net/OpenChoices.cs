using System.Diagnostics;
using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Net;

/// <summary>Something a player did in a co-op run at a computer that is not the host's.</summary>
public sealed record OpenChoice(RogueChoiceKind Kind, string Picked)
{
    /// <summary>It says how something shall be, not what shall happen, so doing it twice does no harm: it goes out again after a lost line. A sale or a purchase never does.</summary>
    public bool CanGoAgain => Kind is RogueChoiceKind.Deck or RogueChoiceKind.ItemCards or RogueChoiceKind.SeenCards;

    /// <summary>What it is, for a sentence; null for what nobody would miss.</summary>
    public string? Words(ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        bool Is(params string[] starts) => starts.Any(s => Picked.StartsWith(s, StringComparison.Ordinal));
        string? thing = Picked.Split(':').Select(p => pack.Gear.FirstOrDefault(g => g.Id == p)?.Name ?? pack.Spells.FirstOrDefault(s => s.Id == p)?.Name).LastOrDefault(n => n is not null);
        string Of(string what) => thing is null ? what : $"{what} of {thing}";
        return Kind switch
        {
            RogueChoiceKind.Deck or RogueChoiceKind.ItemCards => "the change to your deck",
            RogueChoiceKind.SeenCards => null,
            RogueChoiceKind.Bazaar when Is(RogueSession.BazaarSellSpell, RogueSession.BazaarSellGear, RogueSession.BazaarSellWorn, RogueSession.BazaarSellWear) => Of("the sale"),
            RogueChoiceKind.Bazaar when Is(RogueSession.BazaarBuyPotion, RogueSession.BazaarBuyManaPotion) => "the potion",
            RogueChoiceKind.Bazaar when Is(RogueSession.BazaarBuy, RogueSession.BazaarBuyGear, RogueSession.BazaarWearGear, RogueSession.BazaarSwapGear) => Of("the purchase"),
            RogueChoiceKind.Bazaar => "what you did last",
            RogueChoiceKind.Gear => thing is null ? "a change of gear" : $"the change of gear ({thing})",
            RogueChoiceKind.Leave or RogueChoiceKind.NextFloor => "that you want to move on",
            _ => "your last pick",
        };
    }

    /// <summary>All of them in a sentence, each once; "" for none.</summary>
    public static string List(IEnumerable<OpenChoice> choices, ContentPack pack)
    {
        var words = choices.Select(c => c.Words(pack)).OfType<string>().Distinct().ToArray();
        return words.Length < 2 ? string.Concat(words) : $"{string.Join(", ", words[..^1])} and {words[^1]}";
    }
}

/// <summary>What was still open when a line was lost. <see cref="Answered"/>: how many choices of this player the host had answered in the run by then.</summary>
public sealed record LostChoices(int Run, int Answered, IReadOnlyList<OpenChoice> Open);

/// <summary>[2026-12-22] What a player did that the host has not answered yet. The host answers every choice in its order, by sending it to everybody. When it does not answer for a while, nothing more is taken, so that
/// ten clicks on a dead line do not all happen at once when it lives again.</summary>
public sealed class OpenChoices
{
    /// <summary>[ours] As long as this the host may take, also over a slow line.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(1.5);

    private readonly List<(OpenChoice Choice, long At)> _open = new();
    public int Answered { get; private set; }
    public IReadOnlyList<OpenChoice> Open => _open.Select(o => o.Choice).ToArray();

    /// <summary>The host does not answer.</summary>
    public bool IsLate => _open.Count > 0 && Stopwatch.GetElapsedTime(_open[0].At) >= Patience;

    /// <summary>False: it must not be sent, because the host does not answer or this very thing is on its way.</summary>
    public bool Add(OpenChoice choice)
    {
        if (IsLate || _open.Any(o => o.Choice == choice)) return false;
        _open.Add((choice, Stopwatch.GetTimestamp()));
        return true;
    }

    /// <summary>The host said this choice of this player to everybody. What was sent before it is answered too: the host left it out.</summary>
    public void Take(OpenChoice choice)
    {
        Answered++;
        int i = _open.FindIndex(o => o.Choice == choice);
        if (i >= 0) _open.RemoveRange(0, i + 1);
    }

    /// <summary>A run begins, or somebody comes back into it: so many choices of theirs the host knows.</summary>
    public void Begin(int answered)
    {
        _open.Clear();
        Answered = answered;
    }
}
