using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>The same blade, trap or shield never counts twice on one hit, in whole duels as a screen sees them. Different cards do, and so does a
/// treasure copy. A card that hits several times uses one of each for each hit.</summary>
public sealed class SameCardTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static (string, bool, string, double, Stat, bool) Card(CombatantEffect e) =>
        (e.SpellId ?? "", e.FromTreasure, string.Join(",", e.Schools.Order()), e.Percent, e.Stat, e.OverTimeOnly);

    /// <summary>The same number for the same id in every run (string.GetHashCode changes from run to run).</summary>
    private static int Stable(string id) => id.Aggregate(17, (h, ch) => unchecked(h * 31 + ch));

    [Fact]
    public void One_hit_uses_at_most_one_of_the_same_card()
    {
        int uses = 0, waited = 0;
        for (int seed = 0; seed < 21; seed++)
        {
            string school = DuelSetup.Schools[seed % 7];
            // Everybody has many copies of the same shield, blade and trap against the other's school, and attacks.
            Deck Full(string mine, string theirs)
            {
                var deck = DeckRules.New("own.1", "Same", mine);
                bool Fits(Spell s) => s.PipCost <= 4 && (s.SchoolId == mine && s.IsDamaging
                    || s.Effects.Any(e => e is ShieldEffect { Schools: { } k } && k.Contains(theirs) || e is BladeEffect { Schools: { } b } && b.Contains(mine)
                        || e is TrapEffect { Schools: { } t } && t.Contains(mine)));
                foreach (var s in Pack.Spells.Where(Fits).OrderBy(s => Stable(s.Id) ^ seed).Take(12))
                    for (int n = 0; n < 6; n++) deck = DeckRules.Add(deck, s, false);
                return deck;
            }
            string other = DuelSetup.Schools[(seed * 3 + 1) % 7];
            var plan = new DuelPlan(DuelFormat.PvPAlternating, seed, new[] { new SeatPlan(school, "Me") { Deck = Full(school, other) } },
                new[] { new SeatPlan(other) { Deck = Full(other, school) } }) { Level = 100 };
            using var session = DuelSession.Start(Pack, plan, new Seat(0, 0), null);
            new AutoPlayer(session, AutoPlayer.Policy.Random, seed).Run(TimeSpan.FromSeconds(40), step =>
            {
                if (step is not DuelStep.Cast { Outcome: CastOutcome.Resolved } c
                    || c.Spell.AllEffects.Concat(c.Spell.CasterEffects.SelectMany(Spell.Unfold)).Any(e => e is DispelEffect or TradeEffect or SwapEffect or StealEffect)) return;     // these take things away without a hit, on the targets or on the caster
                int hits = c.Spell.AllEffects.Count(e => e is DamageEffect);
                foreach (var wizard in c.Before.Wizards.Where(w => !c.After[w.Seat].IsDefeated))     // somebody who falls loses everything
                    foreach (var same in wizard.Effects.Where(e => e.Kind is CombatantEffectKind.Blade or CombatantEffectKind.Weakness or CombatantEffectKind.Shield or CombatantEffectKind.Trap).GroupBy(Card))
                    {
                        int left = c.After[wizard.Seat].Effects.Count(e => Card(e).Equals(same.Key));
                        bool ward = same.First().Kind is CombatantEffectKind.Shield or CombatantEffectKind.Trap;
                        Assert.True(same.Count() - left <= (ward ? hits : 1), $"{c.Spell.Name} used {same.Count() - left} of {same.Key}");
                        if (left < same.Count()) { uses++; if (left > 0) waited++; }
                    }
            });
        }
        Assert.True(uses > 20 && waited > 5, $"{uses} used, {waited} times another one waited");
    }

    [Fact]
    public void A_card_that_hits_twice_shows_both_hits_and_each_uses_one_of_two_equal_shields()
    {
        // Two Stonewraps (the same -80% Myth shield): the small hit uses one, the big hit the other. A card with one hit leaves one standing.
        IReadOnlyList<DuelStep> Run(string attack)
        {
            var pack = Pack;
            Deck Of(string school, params (string Id, int N)[] cards) =>
                cards.SelectMany(c => Enumerable.Repeat(c.Id, c.N)).Aggregate(DeckRules.New("own.1", "Test", school), (d, id) => DeckRules.Add(d, pack.Spell(id), false));
            var plan = new DuelPlan(DuelFormat.PvPAlternating, 4, new[] { new SeatPlan("myth", "Me") { Deck = Of("myth", (attack, 6)) } },
                new[] { new SeatPlan("ice", Difficulty: Difficulty.Easy) { Deck = Of("ice", ("myth.stonewrap", 4)) } });
            var steps = new List<DuelStep>();
            using var session = DuelSession.Start(pack, plan, new Seat(0, 0), null);
            for (int waits = 0; waits < 4000 && !steps.OfType<DuelStep.Cast>().Any(c => c.Spell.Id == attack && c.Outcome == CastOutcome.Resolved);)
            {
                if (session.TryTake() is { } step) { steps.Add(step); session.Finished(step); continue; }
                if (!session.IsChoosing) { Thread.Sleep(1); waits++; continue; }
                bool ready = session.View[new Seat(1, 0)].Effects.Count(e => e.SpellId == "myth.stonewrap") >= 2;
                var card = session.View.Hand.FirstOrDefault(c => c.CanPay);
                if (!ready || card is null || !session.Cast(card.Id, new Seat(1, 0)).Accepted) session.Pass();
            }
            return steps;
        }
        DuelStep.Cast Hit(string attack) => Run(attack).OfType<DuelStep.Cast>().Single(c => c.Spell.Id == attack && c.Outcome == CastOutcome.Resolved);
        int Used(DuelStep.Cast c) => c.Before[new Seat(1, 0)].Effects.Count(e => e.SpellId == "myth.stonewrap") - c.After[new Seat(1, 0)].Effects.Count(e => e.SpellId == "myth.stonewrap");

        var twice = Hit("myth.twice-told-knight");
        Assert.Equal((2, 2), (Used(twice), twice.Hits[0].Strikes.Count));
        Assert.Equal(twice.Hits[0].Damage, twice.Hits[0].Strikes.Sum());
        Assert.Contains(twice.Log, l => l.ToString().Contains($"takes {twice.Hits[0].Strikes[0]} and {twice.Hits[0].Strikes[1]} Myth damage"));

        var once = Hit("myth.cairn-crush");
        Assert.Equal((1, 1), (Used(once), once.Hits[0].Strikes.Count));
        Assert.Contains(once.Log, l => l.ToString().Contains($"takes {once.Hits[0].Damage} Myth damage"));
    }
}
