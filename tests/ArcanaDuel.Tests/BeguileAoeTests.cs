using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// U23: a beguiled enemy that casts an all-enemies spell must hit ITS OWN former side (the side it was beguiled
/// against), never the beguiler's team. This is a 2-vs-2 hand-worked team duel. The control is the same cast with
/// no beguile, which hits the beguiler's team instead — so the Turncoat flip is what moves the blast across.
/// </summary>
public class BeguileAoeTests
{
    private static readonly Spell Reserve = new("reserve", "reserve", "fire", 0, 1.0, TargetMode.Self, new[] { new HealEffect(0) });
    private static readonly Spell Beguile = new("beguile", "beguile", "fire", 0, 1.0, new BeguileEffect());
    private static readonly Spell Aoe = new("aoe", "aoe", "fire", 0, 1.0, TargetMode.AllEnemies, new[] { new DamageEffect(100) });

    private static Combatant With(string name, params Spell[] cards) =>
        new(name, "fire", 1000, cards: cards.Length == 0 ? null : new CardPiles(cards, [Reserve], 1));

    private static List<DuelEvent> Go(Combatant[] a, Combatant[] b, Dictionary<Combatant, IDuelController> who, params double[] rolls) =>
        W3Kit.Go(new DuelState(a, b), who, 1, DuelFormat.PvE, 0, rolls);

    [Fact]
    public void A_beguiled_enemys_aoe_hits_its_own_former_side_not_the_beguilers_team()
    {
        Combatant me1 = With("me1", Beguile), me2 = With("me2");
        Combatant e1 = With("e1", Aoe), e2 = With("e2");
        Go([me1, me2], [e1, e2], new()
        {
            [me1] = new W3Kit.Play(W3Kit.Cast("beguile", e1)),
            [me2] = new W3Kit.Play(),
            [e1] = new W3Kit.Play(W3Kit.Cast("aoe")),
            [e2] = new W3Kit.Play(),
        }, 0, 0);                                   // beguile lands, then the beguiled aoe lands

        Assert.Equal((1000, 1000), (me1.Health, me2.Health));   // the beguiler's team is untouched
        Assert.True(e2.Health < 1000, $"e2 should be hit, was {e2.Health}");   // its own former side took it
    }

    /// <summary>Control: the identical all-enemies cast with NO beguile hits the caster's enemies (the beguiler's team).
    /// If the Turncoat flip were broken (or absent), the beguiled test above would land here instead — on me1/me2.</summary>
    [Fact]
    public void Control_an_unbeguiled_aoe_hits_the_casters_enemies()
    {
        Combatant me1 = With("me1"), me2 = With("me2");
        Combatant e1 = With("e1", Aoe), e2 = With("e2");
        Go([me1, me2], [e1, e2], new()
        {
            [me1] = new W3Kit.Play(),
            [me2] = new W3Kit.Play(),
            [e1] = new W3Kit.Play(W3Kit.Cast("aoe")),
            [e2] = new W3Kit.Play(),
        }, 0);                                      // one aoe cast, no beguile

        Assert.True(me1.Health < 1000 && me2.Health < 1000, $"me1/me2 should be hit, were {me1.Health}/{me2.Health}");
        Assert.Equal((1000, 1000), (e1.Health, e2.Health));     // the caster's own team is untouched
    }
}
