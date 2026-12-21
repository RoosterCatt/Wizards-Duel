using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.TextBits;

namespace ArcanaDuel.Play;

/// <summary>Words for minions: what one is and what it does. Pure.</summary>
public static class MinionText
{
    /// <summary>"Grumpy Campfire, a Fire minion of rank 4".</summary>
    public static string Who(MinionKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return $"{kind.Name}, {(kind.SchoolId is "ice" ? "an" : "a")} {School(kind.SchoolId)} minion of rank {kind.Rank}";
    }

    /// <summary>"Stubborn Boulder, Ice, 3200 health".</summary>
    public static string Who(ShapeKind shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return $"{shape.Name}, {School(shape.SchoolId)}, {shape.MaxHealth} health";
    }

    /// <summary>What is special about a shape, as phrases. The numbers of its cards are not in it.</summary>
    public static IReadOnlyList<string> Traits(ShapeKind shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        var said = shape.Resist.Where(r => r.Value >= 0.0).GroupBy(r => r.Value).OrderByDescending(g => g.Key)
            .Select(g => g.Count() == Spell.SevenSchools.Count ? $"resists {Percent(g.Key)} of all damage" : $"resists {Percent(g.Key)} of {JoinList(Schools(g.Select(r => r.Key)))}").ToList();
        said.AddRange(Weaknesses(shape.Resist.Where(r => r.Value < 0.0).Select(r => (r.Key, -r.Value))));
        said.AddRange(ModifierText.Phrases(shape.Modifiers));
        if (shape.CritChance > 0) said.Add($"{Percent(shape.CritChance)} critical chance");
        if (shape.BlockChance > 0) said.Add($"{Percent(shape.BlockChance)} chance to block a critical");
        if (shape.PowerPipChance > 0) said.Add($"{Percent(shape.PowerPipChance)} power pip chance");
        return said;
    }

    /// <summary>"takes 45% more from storm", "takes 30% more from life and death", "takes 5% more from every school": what somebody is weak to, the biggest first.</summary>
    public static IReadOnlyList<string> Weaknesses(IEnumerable<(string School, double More)> weak) =>
        weak.GroupBy(w => Math.Round(w.More, 4)).Where(g => g.Key > 0.0).OrderByDescending(g => g.Key)
            .Select(g => $"takes {Percent(g.Key)} more from {(Spell.SevenSchools.All(s => g.Any(w => w.School == s)) ? "every school" : JoinList(g.Select(w => w.School).ToArray()))}").ToArray();

    /// <summary>"3 Flint Flick, Bulwark Shell": its cards with their numbers.</summary>
    public static string CardsOf(ShapeKind shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return string.Join(", ", shape.Cards.GroupBy(c => c.Id).Select(g => g.Count() == 1 ? g.First().Name : $"{g.Count()} {g.First().Name}"));
    }

    /// <summary>What it does, turn by turn. The same turn several times in a row is said once.</summary>
    public static IReadOnlyList<string> Turns(MinionKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        var said = kind.Ways[0].Select(Turn).ToList();
        var turns = new List<string>();
        for (int i = 0, run; i < said.Count; i += run)
        {
            run = said.Skip(i).TakeWhile(t => t == said[i]).Count();
            turns.Add((run == 1 ? said[i] : $"{said[i]}, {run} times") + (run > 1 && kind.Ways[0][i].Pick == MinionPick.New ? ", each once" : ""));
        }
        if (kind.Ways.Count > 1) turns.Add("or the other way around");
        return turns;
    }

    private static string Turn(MinionStep step)
    {
        if (step.Spells.Count == 0) return "Rest";
        var names = step.Spells.Select(s => s.Name).ToList();
        // The small hits of all schools on one line would be longer than the card.
        if (names.Count > 4) return $"{names[0]} or one of {names.Count - 1} others like it";
        return names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} or {names[^1]}";
    }

    /// <summary>The turns as one phrase.</summary>
    public static string InOneLine(MinionKind kind)
    {
        var turns = Turns(kind);
        return string.Join(turns.Any(t => t.Contains(',', StringComparison.Ordinal)) ? "; " : ", ", turns);
    }

    /// <summary>What the spells do that no card has: "Poke: +15% to the next hit they take".</summary>
    public static IReadOnlyList<string> OwnSpells(ContentPack pack, MinionKind kind)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(kind);
        return Own(pack, kind.Ways.SelectMany(w => w).SelectMany(t => t.Spells));
    }

    /// <summary>The same for a shape.</summary>
    public static IReadOnlyList<string> OwnSpells(ContentPack pack, ShapeKind shape)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(shape);
        return Own(pack, shape.Cards);
    }

    private static string[] Own(ContentPack pack, IEnumerable<Spell> spells)
    {
        return spells.DistinctBy(s => s.Id).Where(s => pack.MinionSpells.Any(m => m.Id == s.Id))
            .Select(s => $"{s.Name}: {string.Join(", ", CardText.LineTexts(s).Select(LowerFirst))}").ToArray();
    }
}
