namespace ArcanaDuel.Play.Tests;

/// <summary>Everybody picks at the same time and the people at each computer pick first (user, 2026-12-05, S3), so the steps of picking
/// (drawing, discarding, enchanting, fusing) come in another order on every computer. What is cast, and everything after,
/// must still be the same. This puts every run of picking steps in one order, so two computers can be compared line by line.</summary>
internal static class PickOrder
{
    private static readonly string[] Picking =
        { "PipSchoolChosen", "CardsDrawn", "CardDiscarded", "CardEnchanted", "CardsFused", "TreasureDrawn", "Reshuffled" };

    /// <param name="returns">A co-op fight that people come back into: the computer takes over, and gives back, as somebody would pick, so that comes in the order of the picks too.</param>
    public static List<string> Agreed(IEnumerable<string> lines, bool returns = false)
    {
        bool IsPicking(string line) => line.Split(' ', 2)[0] is var what && (Picking.Contains(what) || returns && what is "PersonLeft" or "PersonBack");
        var all = new List<string>();
        var run = new List<string>();
        // Planned shows one's own side's picks on one's own plates: each computer has its own, as with ChoosePrompt.
        foreach (var line in lines.Where(l => !l.StartsWith("Planned ", StringComparison.Ordinal)))
        {
            if (IsPicking(line)) { run.Add(line); continue; }
            all.AddRange(run.Order(StringComparer.Ordinal));
            run.Clear();
            all.Add(line);
        }
        all.AddRange(run.Order(StringComparer.Ordinal));
        return all;
    }
}
