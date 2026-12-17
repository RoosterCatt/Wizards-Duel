using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>
/// Who is who for Hard's memory (Task 2.3): the people of a duel, the Hard computers in it, and what those Hard computers saw of the people
/// on the OTHER side. Built by <see cref="DuelSetup.Build"/>; read after the duel to add each person's fight to their <see cref="HabitStore"/>.
/// It only reads the controllers' <see cref="HardAiController.Learned"/>; it decides nothing and touches no file.
/// </summary>
internal sealed class HabitWatch
{
    private readonly List<(string Person, int Team, Combatant Wizard)> _people = new();
    private readonly List<(int Team, HardAiController Hard)> _hards = new();

    internal void Person(string person, int team, Combatant wizard) => _people.Add((person, team, wizard));
    internal void Hard(int team, HardAiController hard) => _hards.Add((team, hard));

    /// <summary>True when a Hard computer is in this duel against at least one person.</summary>
    public bool Any => _hards.Count > 0 && _people.Count > 0;

    /// <summary>For every person a Hard computer fought, what Hard saw of them in this duel, by username (case as the plan has it). Every Hard
    /// computer sees the same events, so the one that saw most is taken once: a person is never counted twice. Read it once the duel is over.</summary>
    public IReadOnlyDictionary<string, HabitCounts> Learned()
    {
        var result = new Dictionary<string, HabitCounts>(StringComparer.OrdinalIgnoreCase);
        foreach (var (person, team, wizard) in _people)
        {
            HabitCounts? best = null;
            foreach (var (hardTeam, hard) in _hards)
                if (hardTeam != team && hard.Learned().TryGetValue(wizard, out var seen) && (best is null || seen.Casts > best.Casts))
                    best = seen;
            if (best is { IsEmpty: false }) result[person] = best;
        }
        return result;
    }
}
