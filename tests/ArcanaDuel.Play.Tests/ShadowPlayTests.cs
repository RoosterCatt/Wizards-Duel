using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Shadow pips, pacts, shapes and the other rules of section 20 as a screen and the log see them.</summary>
public sealed class ShadowPlayTests
{
    private static readonly Seat Me = new(0, 0), Rival = new(1, 0);
    private static ContentPack Pack => SampleContent.StarterPack;

    private static DuelSession Start(DuelFormat format, params (string Id, int Copies)[] cards)
    {
        var deck = DeckRules.New("mine", "Mine", "ice") with { Cards = cards.Select(c => new DeckCard(c.Id, c.Copies)).ToArray() };
        return DuelSession.Start(Pack, new DuelPlan(format, 3, new[] { new SeatPlan("ice", "You") { Deck = deck } }, new[] { new SeatPlan("life", Difficulty: Difficulty.Easy) }) { Level = 170 }, Me, null);
    }

    private static List<DuelStep> ToChoice(DuelSession s)
    {
        var seen = new List<DuelStep>();
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "no turn");
            if (s.TryTake() is { } step) { seen.Add(step); s.Finished(step); } else s.WaitForWork(25);
        }
        return seen;
    }

    private static int Of(DuelSession s, string id) => s.View.Hand.First(c => c.Spell.Id == id).Id;

    [Fact]
    public void A_shape_brings_its_own_health_school_and_cards_and_the_old_ones_come_back()
    {
        using var s = Start(DuelFormat.PvPAlternating, ("moon.suddenly-a-goose", 4), ("ice.icicle-eel", 4));
        ToChoice(s);
        var kind = Pack.Shapes.Single(k => k.Id == "shape.goose");
        var before = s.View.Player;
        var hand = s.View.Hand.Select(c => c.Id).ToArray();
        int card = Of(s, "moon.suddenly-a-goose");
        Assert.True(s.Cast(card, null).Accepted);

        var steps = ToChoice(s);
        var now = s.View.Player;
        Assert.Equal((kind, kind.MaxHealth, kind.SchoolId, before.Name), (now.Shape!.Kind, now.MaxHealth, now.SchoolId, now.Name));
        Assert.All(s.View.Hand, c => Assert.Contains(kind.Cards, k => k.Id == c.Spell.Id));
        Assert.Contains(steps.OfType<DuelStep.Cast>().Single(c => c.Caster == Me).Log.SelectMany(l => new[] { l.ToString() }), t => t.Contains(kind.Name, StringComparison.Ordinal));

        // The stats go by the wizard, not by the goose.
        Assert.Equal("ice", now.OwnSchoolId);
        var tally = new DuelTally(s.Plan, Me);
        tally.Add(new DuelStep.DuelOver(0, 2, false) { Before = s.View, After = s.View });
        Assert.Equal(("ice", "life"), (tally.Finished!.School, tally.Finished.Against.Single()));

        DuelStep.ShapeEnded? end = null;
        for (int i = 0; i < 8 && end is null; i++) { Assert.True(s.Pass().Accepted); end = ToChoice(s).OfType<DuelStep.ShapeEnded>().SingleOrDefault(); }
        Assert.Equal(kind, end!.Was);
        now = s.View.Player;
        Assert.Equal((null, before.MaxHealth, "ice"), (now.Shape, now.MaxHealth, now.SchoolId));
        Assert.Subset(hand.ToHashSet(), hand.Where(id => id != card).Where(id => s.View.Hand.Any(c => c.Id == id)).ToHashSet());
        Assert.All(s.View.Hand, c => Assert.DoesNotContain(kind.Cards, k => k.Id == c.Spell.Id));
        Assert.Equal(hand.Length - 1, s.View.Hand.Count(c => hand.Contains(c.Id)));
        s.Flee();
    }

    [Fact]
    public void A_shadow_card_waits_for_its_pip_and_its_pact_is_told_turn_by_turn()
    {
        using var s = Start(DuelFormat.PvE, ("shadow.knight-night", 4), ("ice.bastion-pane", 2));
        var steps = ToChoice(s);
        Assert.Equal(0, s.View.Player.ShadowPips);
        Assert.False(s.View.Hand.First(c => c.Spell.Id == "shadow.knight-night").CanPay);
        Assert.False(s.Cast(Of(s, "shadow.knight-night"), Rival).Accepted);
        for (int i = 0; i < 8 && s.View.Player.ShadowPips == 0; i++) { Assert.True(s.Pass().Accepted); steps.AddRange(ToChoice(s)); }
        var gained = Assert.Single(steps.OfType<DuelStep.ShadowPipGained>());
        Assert.Equal("You gains a shadow pip.", Texts(gained.Log).Single());
        Assert.True(s.View.Hand.First(c => c.Spell.Id == "shadow.knight-night").CanPay);

        Assert.True(s.Cast(Of(s, "shadow.knight-night"), Rival).Accepted);
        steps = ToChoice(s);
        var cast = steps.OfType<DuelStep.Cast>().First(c => c.Caster == Me);
        Assert.Equal(0, cast.After.Player.ShadowPips);
        Assert.Contains(cast.After.Player.Effects, e => e.Kind == CombatantEffectKind.Pact);
        Assert.Contains(cast.After[Rival].Effects, e => e is { Kind: CombatantEffectKind.Contract, Remaining: 3 });
        for (int i = 0; i < 3; i++) { Assert.True(s.Pass().Accepted); steps.AddRange(ToChoice(s)); }
        var pact = steps.OfType<DuelStep.PactTurned>().ToArray();
        Assert.Equal(3, pact.Count(p => p.Turn is PactTurn.Fed or PactTurn.Grew));
        Assert.Equal(PactTurn.Ended, pact[^1].Turn);
        Assert.All(pact, p => Assert.Equal((Me, Rival), (p.Maker, p.Holder)));
        Assert.All(pact.Where(p => p.Turn == PactTurn.Grew), p => Assert.Equal("The shadow creature of You finds no blades on Life Wizard and grows.".Replace("Life Wizard", s.View[Rival].Name), Texts(p.Log).Single()));
        Assert.DoesNotContain(s.View.Player.Effects, e => e.Kind == CombatantEffectKind.Pact);
        s.Flee();
    }

    [Theory]
    [InlineData(CombatantEffectKind.Taunt, 0, 2, "Taunt, 2 rounds")]
    [InlineData(CombatantEffectKind.Pacified, 0, 1, "Pacified, 1 round")]
    [InlineData(CombatantEffectKind.Beguiled, 0, 1, "Beguiled")]
    [InlineData(CombatantEffectKind.Confused, 0.5, 1, "Confused 50%")]
    [InlineData(CombatantEffectKind.Guardian, 0.15, 1, "Guardian 15%")]
    [InlineData(CombatantEffectKind.Contract, 0.05, 2, "Owes shields, 2 turns")]
    public void The_label_on_a_name_plate_is_short(CombatantEffectKind kind, double percent, int left, string label)
    {
        var info = EffectText.For(new CombatantEffect(kind, percent, Array.Empty<string>(), 1, left) { What = Thing.HelpfulWard });
        Assert.Equal(label, info.Label);
    }
}
