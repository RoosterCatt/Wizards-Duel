using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>P1 Wave 3 (N3): row-1 nodes are EXEMPT from the enemy-deck level cap, so a row-1 duel is built exactly as on the C8 tree. This pins the built row-1 duel
/// (player seat, enemy seats and their whole built decks, seed, format, elite flags) over several seeds and schools to the value captured on the tree BEFORE the N3 /
/// threshold changes. If the cap ever reached row 1, or the two-enemy threshold moved row 1 off one enemy, a line below would change and this fails.</summary>
public class Row1PinTests
{
    private static ContentPack Pack => SampleContent.StarterPack;   // the real Arc 1 enemies: row 1 seats the Wandering Dust Bunny

    /// <summary>A canonical one-line fingerprint of the BUILT row-1 duel: seed|format|player(school,level,health,deckId,mainCount)|elite flags|each enemy(name;school;level;deck cards).</summary>
    private static string Fingerprint(int seed, string school)
    {
        var run = Runs.New(seed, school, 1, Pack);
        var node = run.Map.Nodes.First(n => n.Row == 1);
        var rd = RunDuels.Duel(run, node, Pack);
        var built = DuelSetup.Build(Pack, rd.Plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));
        string Cards(Combatant c) => c.Deck is null ? "-" : string.Join(",", c.Deck.Cards.Select(d => $"{d.SpellId}x{d.Copies}"));
        var me = built.State.TeamA[0];
        string player = $"{me.SchoolId},{built.Seats.LevelOf(me)},{me.Health},{me.Deck?.Id ?? "-"},{me.Deck?.Cards.Sum(d => d.Copies) ?? 0}";
        string enemies = string.Join(" / ", built.State.TeamB.Select(e => $"{e.Name};{e.SchoolId};{built.Seats.LevelOf(e)};{Cards(e)}"));
        return $"seed={seed} {rd.Plan.Format} P[{player}] elite[{string.Join(",", rd.EnemyElite)}] B[{enemies}]";
    }

    /// <summary>The fingerprints captured on the pristine C8 tree (commit 45dc71d + Wave 1+2, BEFORE N3 and the threshold move). Row 1 is untouched by Wave 1+2.
    /// E7 (U24) RE-PINNED: the Wandering Dust Bunny's deck was regenerated under the lane rule (E7-q4: the old three-card deck of three-day-flux x4, gloom-prick x3 and
    /// sniffly-heart x3 became six two-copy cards, 12 in all). Only the bunny's deck text moved: the player seat (school, level, health, deck id, 9 cards),
    /// the format, the elite flags and the row-1 level exemption are unchanged for all six seeds.</summary>
    private static readonly string[] Expected =
    {
        "seed=1 PvE P[fire,1,415,deck.rogue-start-fire,9] elite[False] B[Wandering Dust Bunny;death;2;death.grave-edgex2,death.ill-omenx2,death.mortal-snarex2,death.gloom-prickx2,death.restless-platex2,death.shroud-veilx2]",
        "seed=2 PvE P[ice,1,500,deck.rogue-start-ice,9] elite[False] B[Wandering Dust Bunny;death;2;death.grave-edgex2,death.ill-omenx2,death.mortal-snarex2,death.gloom-prickx2,death.restless-platex2,death.shroud-veilx2]",
        "seed=3 PvE P[storm,1,400,deck.rogue-start-storm,9] elite[False] B[Wandering Dust Bunny;death;2;death.grave-edgex2,death.ill-omenx2,death.mortal-snarex2,death.gloom-prickx2,death.restless-platex2,death.shroud-veilx2]",
        "seed=4 PvE P[myth,1,425,deck.rogue-start-myth,9] elite[False] B[Wandering Dust Bunny;death;2;death.grave-edgex2,death.ill-omenx2,death.mortal-snarex2,death.gloom-prickx2,death.restless-platex2,death.shroud-veilx2]",
        "seed=5 PvE P[life,1,460,deck.rogue-start-life,9] elite[False] B[Wandering Dust Bunny;death;2;death.grave-edgex2,death.ill-omenx2,death.mortal-snarex2,death.gloom-prickx2,death.restless-platex2,death.shroud-veilx2]",
        "seed=6 PvE P[death,1,450,deck.rogue-start-death,9] elite[False] B[Wandering Dust Bunny;death;2;death.grave-edgex2,death.ill-omenx2,death.mortal-snarex2,death.gloom-prickx2,death.restless-platex2,death.shroud-veilx2]",
    };

    [Fact]
    public void Row1Duels_AreByteIdenticalToC8_OverSeveralSeeds()
    {
        var schools = new[] { "fire", "ice", "storm", "myth", "life", "death" };
        var actual = new List<string>();
        for (int seed = 1; seed <= 6; seed++)
            actual.Add(Fingerprint(seed, schools[(seed - 1) % schools.Length]));
        Assert.Equal(Expected, actual);
    }
}
