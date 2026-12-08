using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>Won, lost, drawn and fled duels. A flight is a loss as well, so it is counted in both.</summary>
public readonly record struct Score(int Duels, int Won, int Lost, int Drawn, int Fled)
{
    /// <summary>Won out of all, 0 to 100, rounded. Null with no duel.</summary>
    public int? WinPercent => Duels == 0 ? null : (int)Math.Round(100.0 * Won / Duels, MidpointRounding.AwayFromZero);

    public static Score Of(IEnumerable<DuelRecord> duels)
    {
        int n = 0, won = 0, lost = 0, drawn = 0, fled = 0;
        foreach (var d in duels)
        {
            n++;
            switch (d.Result)
            {
                case DuelResult.Won: won++; break;
                case DuelResult.Drawn: drawn++; break;
                case DuelResult.Fled: fled++; lost++; break;
                default: lost++; break;
            }
        }
        return new Score(n, won, lost, drawn, fled);
    }
}

/// <summary>A score with what it is for: a school id, a username, a kind of opponent.</summary>
public sealed record ScoreLine(string Id, Score Score);

/// <summary>Everything the stats page shows, worked out from a player's duels (oldest first).</summary>
public sealed class PlayerStats
{
    public Score All { get; }
    /// <summary>Wins in a row up to the last duel, and the most there ever were. Only a win keeps one going.</summary>
    public int Streak { get; }
    public int BestStreak { get; }

    public int Rounds { get; }
    public long DamageDealt { get; }
    public long DamageTaken { get; }
    public long Healing { get; }
    public int Knockouts { get; }
    public int TimesDown { get; }
    public int Casts { get; }
    public int Fizzles { get; }
    public int Criticals { get; }
    /// <summary>The duel with the biggest hit; null when there was no hit yet.</summary>
    public DuelRecord? BiggestHit { get; }
    /// <summary>The quickest win, by rounds.</summary>
    public DuelRecord? FastestWin { get; }

    /// <summary>By the school the player used, most used first.</summary>
    public IReadOnlyList<ScoreLine> BySchool { get; }
    /// <summary>By the deck the player picked, most used first. Two schools may have a deck of the same name.</summary>
    public IReadOnlyList<(string School, string Deck, Score Score)> ByDeck { get; }
    /// <summary>By the schools on the other side. With several there, the duel counts once for each school.</summary>
    public IReadOnlyList<ScoreLine> AgainstSchool { get; }
    public IReadOnlyList<(OpponentKind Kind, Score Score)> ByOpponent { get; }
    public IReadOnlyList<(DuelFormat Format, Score Score)> ByFormat { get; }
    public IReadOnlyList<(int Size, Score Score)> BySize { get; }
    /// <summary>Other players, most met first. The name is as it was last written.</summary>
    public IReadOnlyList<ScoreLine> AgainstPeople { get; }
    public IReadOnlyList<ScoreLine> WithPeople { get; }
    /// <summary>Spell ids with how often each one landed, most used first.</summary>
    public IReadOnlyList<(string SpellId, int Casts)> Spells { get; }

    public PlayerStats(IReadOnlyList<DuelRecord> duels)
    {
        ArgumentNullException.ThrowIfNull(duels);
        All = Score.Of(duels);
        int run = 0;
        foreach (var d in duels)
        {
            run = d.Result == DuelResult.Won ? run + 1 : 0;
            BestStreak = Math.Max(BestStreak, run);
        }
        Streak = run;

        Rounds = duels.Sum(d => d.Rounds);
        DamageDealt = duels.Sum(d => (long)d.DamageDealt);
        DamageTaken = duels.Sum(d => (long)d.DamageTaken);
        Healing = duels.Sum(d => (long)d.Healing);
        Knockouts = duels.Sum(d => d.Knockouts);
        TimesDown = duels.Sum(d => d.TimesDown);
        Casts = duels.Sum(d => d.Casts);
        Fizzles = duels.Sum(d => d.Fizzles);
        Criticals = duels.Sum(d => d.Criticals);
        BiggestHit = duels.Where(d => d.BiggestHit > 0).MaxBy(d => d.BiggestHit);
        FastestWin = duels.Where(d => d.Result == DuelResult.Won).MinBy(d => d.Rounds);

        BySchool = Lines(duels, d => new[] { d.School });
        ByDeck = duels.Where(d => d.Deck is not null).GroupBy(d => (School: d.School.ToLowerInvariant(), Deck: d.Deck!))
            .Select(g => (g.Key.School, g.Key.Deck, Score: Score.Of(g)))
            .OrderByDescending(d => d.Score.Duels).ThenBy(d => d.Deck, StringComparer.Ordinal).ThenBy(d => d.School, StringComparer.Ordinal).ToArray();
        AgainstSchool = Lines(duels, d => d.Against.Distinct());
        AgainstPeople = Lines(duels, d => d.PeopleAgainst);
        WithPeople = Lines(duels, d => d.PeopleWith);
        ByOpponent = duels.GroupBy(d => d.Opponent).OrderBy(g => g.Key).Select(g => (g.Key, Score.Of(g))).ToArray();
        ByFormat = duels.GroupBy(d => d.Format).OrderBy(g => g.Key).Select(g => (g.Key, Score.Of(g))).ToArray();
        BySize = duels.GroupBy(d => d.SideSize).OrderBy(g => g.Key).Select(g => (g.Key, Score.Of(g))).ToArray();
        Spells = duels.SelectMany(d => d.Spells).GroupBy(s => s.Key).Select(g => (g.Key, g.Sum(s => s.Value)))
            .OrderByDescending(s => s.Item2).ThenBy(s => s.Key, StringComparer.Ordinal).ToArray();
    }

    private static ScoreLine[] Lines(IReadOnlyList<DuelRecord> duels, Func<DuelRecord, IEnumerable<string>> ids) =>
        duels.SelectMany(d => ids(d).Where(id => id.Length > 0).Select(id => (Id: id, Duel: d)))
            .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ScoreLine(g.Last().Id, Score.Of(g.Select(p => p.Duel))))
            .OrderByDescending(l => l.Score.Duels).ThenBy(l => l.Id, StringComparer.OrdinalIgnoreCase).ToArray();
}
