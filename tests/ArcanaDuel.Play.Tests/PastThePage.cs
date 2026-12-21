using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.9] The page before the fight of a question mark or a dungeon, passed by everybody at once: for tests that are about the fight and not about the page.</summary>
internal static class PastThePage
{
    public static void PassThePage(this RogueSession s)
    {
        if (s.Phase != RoguePhase.BeforeFight) return;
        foreach (int id in s.PartyIds) s.LeaveNode(id);
        s.PassGates();
    }

    /// <summary><see cref="RogueSession.MoveTo"/>, past the page.</summary>
    public static void GoInto(this RogueSession s, int nodeId)
    {
        s.MoveTo(nodeId);
        s.PassThePage();
    }

    /// <summary><see cref="RogueSession.ApplyFightResult"/>, past the page of a dungeon's next fight.</summary>
    public static void EndFight(this RogueSession s, bool partyWon, IReadOnlyDictionary<int, int> endHealth)
    {
        s.ApplyFightResult(partyWon, endHealth);
        s.PassThePage();
    }

    /// <summary>These players press Fight, when they stand on such a page now.</summary>
    public static async Task IfThere(params Lobby[] lobbies)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (lobbies.Select(l => l.RogueState!.Phase).Distinct().Count() > 1) { Assert.True(DateTime.UtcNow < until, "Not in the same place."); await Task.Delay(5); }
        if (lobbies[0].RogueState!.Phase == RoguePhase.BeforeFight) await Fight(lobbies);
    }

    /// <summary>These players press Fight.</summary>
    public static async Task Fight(params Lobby[] lobbies)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (lobbies.Any(l => l.RogueState is not { Phase: RoguePhase.BeforeFight }))
        {
            Assert.True(DateTime.UtcNow < until, "The page before the fight did not come: " + string.Join(" ", lobbies.Select(l => l.RogueState?.Phase)));
            await Task.Delay(5);
        }
        foreach (var l in lobbies) l.LeaveNode();
    }
}
