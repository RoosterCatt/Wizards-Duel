using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [N-duel item 7, test only] A SOLO roguelike Myth player can have THREE minions out at once. The rule is <see cref="DuelState.MostMinions"/> (3 for a Myth wizard that is not a content
/// character); the roguelike player's seat carries no character, so it must get the 3. Here the duel is built the way the game builds it: the plan comes from <see cref="RunDuels.Duel"/> (a real
/// run, a real node, the real card pack), goes through <see cref="DuelSetup.Build"/> into the <see cref="DuelState"/>, and the engine plays it with a scripted controller that casts a
/// minion card whenever the hand has one. Nothing about the state is hand-built. The minions are counted from the engine's own events (the player's side at the moment each one comes), not from
/// what the controller sees on its next turn: the fight is short and may be over before that turn.
/// </summary>
public sealed class MythMinionsRoguelikeTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>Casts the first minion card it holds each turn (the Cardboard Robot costs no pips), else passes.</summary>
    private sealed class Summoner : IDuelController
    {
        public int Casts;
        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            var card = actor.Cards!.Hand.FirstOrDefault(c => c.IsCastable && c.Spell.OnlySummons && actor.Pips.CanAfford(c.Spell) && duel.IsUsable(actor, c.Spell));
            if (card is null) return DuelAction.Pass;
            Casts++;
            return DuelAction.Cast(card);
        }
    }

    private sealed record Fought(Combatant Player, Summoner Controller, DuelPlan Plan, IReadOnlyList<DuelEvent.MinionCame> Came, IReadOnlyList<int> StandingAsEachCame, IReadOnlyList<DuelEvent.MinionLeft> Left);

    /// <summary>A run of this school whose deck is the free minion card only (so every hand can bring one), its first duel node, and the duel built from the real plan and played.</summary>
    private static Fought Fight(string school, int seed = 5)
    {
        var run = Runs.New(seed, school, 1, Pack);
        run = run with { Deck = new Deck("deck.run", "Run deck", school, new[] { new DeckCard("myth.cardboard-robot", 4) }) };
        var node = Runs.NextNodes(run).First(n => n.Kind == EventKind.Duel);
        var plan = RunDuels.Duel(run, node, Pack).Plan;                  // the real roguelike plan: SideA[0] is the run's player seat
        var summoner = new Summoner();
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => summoner);
        var player = built.State.TeamA[0];
        var came = new List<DuelEvent.MinionCame>();
        var standing = new List<int>();
        var left = new List<DuelEvent.MinionLeft>();
        new DuelEngine(new SeededRandom(plan.Seed)).Run(built.State, built.Controllers, maxRounds: 12, format: plan.Format, startingTeam: built.StartingTeam, onEvent: e =>
        {
            if (e is DuelEvent.MinionCame c && ReferenceEquals(c.Owner, player)) { came.Add(c); standing.Add(player.Minions.Count); }
            if (e is DuelEvent.MinionLeft l) left.Add(l);
        });
        return new Fought(player, summoner, plan, came, standing, left);
    }

    [Fact]
    public void ASoloRoguelikeMythPlayer_HasThreeMinionsOutAtOnce()
    {
        var f = Fight("myth");

        Assert.Single(f.Plan.SideA);                                                      // solo: the player alone on side A (the places-per-side limit of a party does not apply)
        Assert.False(f.Player.IsCharacter);                                               // the roguelike player seat carries no character...
        Assert.Equal("myth", f.Player.OwnSchoolId);
        Assert.Equal(DuelState.MythMinions, DuelState.MostMinions(f.Player));             // ...so it gets Myth's three
        Assert.Equal([1, 2, 3], f.StandingAsEachCame);                                    // one, two, then three standing together as each robot comes (none sent away to make room)
        Assert.Equal([1, 2, 3], f.Came.Select(c => c.Minion.Place));                      // on the three free places of the circle beside the wizard (place 0)
        Assert.Equal(3, f.Controller.Casts);                                              // one cast each
        Assert.DoesNotContain(f.Left, l => l.Reason == MinionExit.Replaced);               // and nothing was Replaced: the third did not need the first one's place
        Assert.Equal(3, f.Player.Minions.Count);                                          // all three are still on its side when the duel is over
    }

    [Fact]
    public void Control_ANonMythRoguelikePlayerCastingTheSameCardHasOne()
    {
        // CONTROL: the 3 comes from the wizard's school, not from the card or the harness. The same deck on a storm player (a Myth card is a card any school may cast) keeps one:
        // a second robot sends the first away (Replaced) instead of standing beside it.
        var f = Fight("storm");
        Assert.Equal(1, DuelState.MostMinions(f.Player));
        Assert.True(f.Came.Count >= 2);
        Assert.All(f.StandingAsEachCame, n => Assert.Equal(1, n));
        Assert.Contains(f.Left, l => l.Reason == MinionExit.Replaced);
        Assert.Single(f.Player.Minions);
    }
}
