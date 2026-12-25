using ArcanaDuel.Content;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>What a screen can paint before it is cast: every card of every deck once, and nothing of the order they come in.</summary>
public class SpellsInDuelTests
{
    [Fact]
    public void Every_spell_of_every_deck_is_told_once_the_players_own_first()
    {
        using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 21, SideSize = 2, PlayerSchool = "fire" });
        var all = session.SpellsInDuel;
        Assert.Equal(all.Count, all.Select(s => s.Id).Distinct().Count());
        for (int i = 0; i < 100 && !session.IsChoosing; i++)
        {
            if (session.TryTake() is { } step) session.Finished(step);
            else Thread.Sleep(20);
        }
        Assert.NotEmpty(session.View.Hand);
        Assert.All(session.View.Hand, c => Assert.Contains(all, s => s.Id == c.Spell.Id));

        // The own cards first, in the order of the alphabet: the order they are drawn in stays a secret.
        int own = all.TakeWhile((s, i) => i == 0 || string.CompareOrdinal(all[i - 1].Id, s.Id) < 0).Count();
        Assert.InRange(own, 7, all.Count - 7);
        Assert.All(session.View.Hand, c => Assert.Contains(all.Take(own), s => s.Id == c.Spell.Id));
    }
}
