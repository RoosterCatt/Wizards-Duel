using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// E7-q4 guard: once a card's Level (and PvPLevel) comes from its website pool lane, no run deck may hold a card above the level the deck is played at.
/// Covers EVERY <c>deck.rogue-start-*</c> (at its floor's start level) and EVERY <c>deck.rogue.*</c> enemy deck (at its character's placement level), main AND side piles,
/// under the SHIPPED pack. The expected levels come from the floor table (Arcs) and the character defs, not from the decks themselves.
/// </summary>
public class RogueDeckLevelGuardTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    /// <summary>Every deck of a run (id, deck, the level it is played at): the start decks of each school at each floor's start level, then each Arc 1 enemy at its placement level.</summary>
    private static List<(string Id, Deck Deck, int Level)> RunDecks()
    {
        var all = new List<(string, Deck, int)>();
        foreach (var school in Schools)
            foreach (var arc in Arcs.All)
                all.Add((Runs.StartDeckId(school, arc.StartLevel), Runs.StartDeck(Pack, school, arc.StartLevel)!, arc.StartLevel));
        foreach (var def in Pack.Characters.Where(c => c.Roguelike is not null))
            all.Add((def.Build.Deck!.Id, def.Build.Deck, def.Build.Level));
        return all;
    }

    /// <summary>The cards of both piles that break the rule at <paramref name="level"/>: no Level, a Level above it, or (PvP-allowed cards only) a PvPLevel above it.</summary>
    private static List<string> OverLevel(ContentPack pack, Deck deck, int level)
    {
        var bad = new List<string>();
        foreach (var c in deck.Cards.Concat(deck.SideCards))
        {
            var s = pack.Spell(c.SpellId);
            if (s.Level is not int lv || lv > level) bad.Add($"{s.Id}: Level {s.Level?.ToString() ?? "none"} above {level}");
            if (s.AllowedInPvP && s.PvPLevel is int pl && pl > level) bad.Add($"{s.Id}: PvPLevel {pl} above {level}");
        }
        return bad;
    }

    [Fact]
    public void NoRunDeck_HoldsACardAboveItsLevel_StartAndEnemyDecks()
    {
        var decks = RunDecks();
        // The sweep is complete: it reaches every start deck and every enemy deck in the pack (35 and 17 today), so a new deck cannot hide from it.
        Assert.Equal(Pack.Decks.Count(d => d.Id.StartsWith("deck.rogue-start-", StringComparison.Ordinal)), decks.Count(d => d.Id.StartsWith("deck.rogue-start-", StringComparison.Ordinal)));
        Assert.Equal(Pack.Decks.Count(d => d.Id.StartsWith("deck.rogue.", StringComparison.Ordinal)), decks.Count(d => d.Id.StartsWith("deck.rogue.", StringComparison.Ordinal)));
        Assert.Equal(Schools.Length * Arcs.All.Count, decks.Count(d => d.Id.StartsWith("deck.rogue-start-", StringComparison.Ordinal)));
        Assert.True(decks.Count(d => d.Id.StartsWith("deck.rogue.", StringComparison.Ordinal)) >= 17);
        foreach (var (id, deck, level) in decks)
            Assert.True(OverLevel(Pack, deck, level).Count == 0, $"{id} (level {level}): {string.Join("; ", OverLevel(Pack, deck, level))}");
    }

    [Fact]
    public void Control_AnOverLevelCardInjectedIntoARunDeck_IsCaught()
    {
        // Dust Bunny (level 2) given a level-10 death card in its main pile, and the level-1 start fire deck given one in its side pile: the guard must name both.
        var bunny = Pack.CharacterById("rogue.wandering-dust-bunny");
        var high = Pack.Spells.First(s => s.SchoolId == "death" && s.Level is int l && l > bunny.Build.Level && s.GoesInDecks && s.Version is null);
        var inMain = bunny.Build.Deck! with { Cards = bunny.Build.Deck!.Cards.Append(new DeckCard(high.Id, 1)).ToArray() };
        Assert.Contains(OverLevel(Pack, inMain, bunny.Build.Level), p => p.StartsWith(high.Id + ": Level"));

        var start = Runs.StartDeck(Pack, "fire", 1)!;
        var highFire = Pack.Spells.First(s => s.SchoolId == "fire" && s.Level is int l && l > 1 && s.GoesInDecks && s.Version is null);
        var inSide = start with { SideCards = start.SideCards.Append(new DeckCard(highFire.Id, 1)).ToArray() };
        Assert.Contains(OverLevel(Pack, inSide, 1), p => p.StartsWith(highFire.Id + ": Level"));

        // The untouched decks are clean, so the two hits above come from the injected cards only.
        Assert.Empty(OverLevel(Pack, bunny.Build.Deck!, bunny.Build.Level));
        Assert.Empty(OverLevel(Pack, start, 1));
    }
}
