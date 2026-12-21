using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The minion cards of 0.7.8 in real duels, from the pack.</summary>
public class MinionCardTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private static Combatant Wizard(string name, string school, int pips = 7) => new(name, school, 50000, startingPips: pips) { Level = 100 };

    private sealed class Always : IRandom
    {
        private readonly Random _dice = new(7);
        public double NextDouble() => _dice.NextDouble() * 0.5;      // everything lands
    }

    /// <summary>Plays the rounds and gives everything that was reported; each entry of <paramref name="mine"/> and <paramref name="theirs"/> is asked in its round.</summary>
    private static List<DuelEvent> Play(Combatant me, Combatant foe, int rounds, Func<DuelAction>[] mine, Func<DuelAction>? theirs = null)
    {
        var events = new List<DuelEvent>();
        Func<Combatant, CardSelection, DuelAction> Turn(Func<DuelAction> t) => (_, _) => t();
        var who = new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Play(mine.Select(Turn).ToArray()), [foe] = new W3Kit.Play(theirs is null ? [] : [Turn(theirs)]) };
        new DuelEngine(new Always()).Run(new DuelState([me], [foe]), who, maxRounds: rounds, onEvent: events.Add);
        return events;
    }

    public static TheoryData<string> Bringers => new(Pack.Spells.Where(s => s.Summons.Any() && !s.ItemOnly).Select(s => s.Id));

    [Theory]
    [MemberData(nameof(Bringers))]
    public void The_minion_comes_casts_its_list_and_leaves(string id)
    {
        var card = Pack.Spell(id);
        var (me, foe) = (Wizard("me", card.SchoolId), Wizard("foe", "ice"));
        if (card.ShadowPips > 0) me.Pips.AddShadow();
        if (id.Contains("moths")) new TurnResolver(new Always()).Cast(new DuelState([me], [foe]), foe, Pack.Spell("fire.scorch-lance"), me);       // needs a damage over time
        // The versions of 0.8.0 ask for something first: it is there on both sides, and a minion across for the one that wants that.
        if (card.VersionOf is not null)
            foreach (var c in new[] { me, foe })
                foreach (string put in new[] { "balance.muted-resolve", "balance.muted-resolve", "balance.muted-resolve", "ice.hoarfrost-snare", "ice.hoarfrost-snare", "ice.hoarfrost-snare", "fire.scorch-lance" })
                    new TurnResolver(new Always()).Cast(new DuelState([me], [foe]), Wizard("helper", "fire"), Pack.Spell(put), c);
        bool echo = id == "balance.dune-skipper.c";
        // The egg and the moth need something to clear: the other side keeps putting it there.
        Func<DuelAction> cast = () => DuelAction.Cast(card, card.Mode == TargetMode.SingleEnemy ? foe : me);
        var events = new List<DuelEvent>();
        var who = new Dictionary<Combatant, IDuelController>
        {
            [me] = new W3Kit.Play((_, _) => echo ? DuelAction.Pass : cast(), (_, _) => echo ? cast() : DuelAction.Pass),
            [foe] = new W3Kit.Play(Enumerable.Range(0, 40).Select(i => (Func<Combatant, CardSelection, DuelAction>)((_, _) =>
                echo && i == 0 ? DuelAction.Cast(Helper) : id.Contains("moths") ? DuelAction.Cast(Pack.Spell("fire.scorch-lance"), me) : id.Contains("grandma") ? DuelAction.Cast(Pack.Spell("balance.muted-resolve"), me) : DuelAction.Pass)).ToArray()),
        };
        new DuelEngine(new Always()).Run(new DuelState([me], [foe]), who, maxRounds: 40, onEvent: events.Add);

        var pal = Assert.Single(events.OfType<DuelEvent.MinionCame>(), m => m.Owner == me).Minion;
        var kind = DuelState.MinionOf(me) is null ? Assert.Single(events.OfType<DuelEvent.MinionLeft>(), m => m.Minion == pal) : throw new InvalidOperationException($"{id}: still there");
        Assert.Equal((pal, MinionExit.Done), (kind.Minion, kind.Reason));
        var part = pal.Minion is null ? pal.AsMinion! : throw new InvalidOperationException();
        Assert.Contains(part.Kind, card.Summons);
        if (card.VersionOf is not null && card.Summons.Count() > 1) Assert.Same(card.Summons.ElementAt(id switch { "myth.one-eyed-security.c" => 0, _ => 2 }), part.Kind);       // three of everything was there
        if (card.IsX) Assert.Same(card.Summons.Last(), part.Kind);       // all pips there are
        Assert.Equal(part.Kind.Casts, events.OfType<DuelEvent.SpellCast>().Count(c => c.Result.Caster == pal));
        Assert.Equal(282 * part.Kind.Rank, pal.AsMinion!.FullHealth);     // level 100
    }

    private static readonly Spell Helper = Pack.Spell("life.overworked-fairy");

    [Theory]
    [InlineData("fire.fired-over-lunch", 0, 3, true)]
    [InlineData("storm.borrowed-his-batteries", 0, 4, true)]
    [InlineData("myth.sold-for-parts", 0, 2, true)]
    [InlineData("ice.melted-for-a-good-cause", 350, 0, true)]
    [InlineData("myth.it-was-him-or-me", 400, 0, true)]
    [InlineData("life.hugged-a-little-too-hard", 450, 0, true)]
    [InlineData("balance.team-building-exercise", 500, 0, true)]
    [InlineData("death.just-a-little-sip", 300, 0, false)]
    public void Giving_up_a_minion_pays(string id, int health, int pips, bool gone)
    {
        var card = Pack.Spell(id);
        var (me, foe) = (Wizard("me", card.SchoolId), Wizard("foe", "ice", pips: 0));
        new TurnResolver(new Always()).Cast(new DuelState([me], [foe]), foe, new Spell("ow", "ow", "fire", 0, 1, TargetMode.SingleEnemy, [new DamageEffect(5000)]), me);
        var events = Play(me, foe, 2, [() => DuelAction.Cast(Helper, me), () => DuelAction.Cast(card, me.Minion)]);
        var cast = Assert.Single(events.OfType<DuelEvent.SpellCast>(), c => c.Result.Spell.Id == id).Result;
        Assert.True(cast.Landed);
        Assert.Equal(gone ? 1 : 0, events.OfType<DuelEvent.MinionLeft>().Count(l => l.Reason == MinionExit.Sacrificed));
        Assert.Equal(gone, me.Minion is null);
        if (health > 0) Assert.InRange(me.Health, 45000 + health, 45000 + health + 600);       // the fairy heals too
        else Assert.Equal(Math.Min(7, 7 - 3 + 1 - 1 + pips), me.Pips.PlainPips);
    }

    [Fact]
    public void The_cards_on_minions_do_what_they_say()
    {
        var (me, foe) = (Wizard("me", "myth"), Wizard("foe", "ice"));
        var seen = new List<string>();
        Func<DuelAction> On(string id) => () => { seen.Add(id); return DuelAction.Cast(Pack.Spell(id), me.Minion); };
        Play(me, foe, 4, [() => DuelAction.Cast(Pack.Spell("myth.librarian-with-a-grudge"), me), On("myth.bicycle-helmet"), On("myth.motivational-poster"), On("myth.unpaid-overtime")]);
        Assert.Equal(3, seen.Count);
        Assert.Equal([0.7, 0.4], me.Minion!.Effects.Select(e => Math.Round(Math.Abs(e.Percent), 2)).OrderDescending());
        Assert.Equal(6 - 1, me.Minion.AsMinion!.CastsLeft);       // it starts over and casts once more in the same round
    }

    [Fact]
    public void Two_rounds_for_the_other_side_and_a_rank_for_two_blades()
    {
        var (me, foe) = (Wizard("me", "life"), Wizard("foe", "ice"));
        Combatant? theirs = null;
        Play(me, foe, 3, [() => DuelAction.Pass, () => { theirs = foe.Minion; return DuelAction.Cast(Pack.Spell("life.your-pet-looks-tired"), theirs); },
            () => DuelAction.Cast(Pack.Spell("fire.better-job-offer"), theirs)], () => DuelAction.Cast(Pack.Spell("ice.uncle-popsicle"), foe));
        Assert.Equal((5, 282 * 5), (theirs!.AsMinion!.RanksLeft, theirs.MaxHealth));
        Assert.Equal(2, me.Effects.Count(e => e.Schools.SequenceEqual(["life"])));
        Assert.Same(me, theirs.AsMinion.Helps);
    }

    [Fact]
    public void The_mystery_is_one_of_three()
    {
        var card = Pack.Spell("balance.mystery-roommate");
        Assert.Equal([("fire", 4), ("ice", 4), ("storm", 4)], card.Summons.Select(m => (m.SchoolId, m.Rank)));
        Assert.True(card.OnlySummons);
    }
}
