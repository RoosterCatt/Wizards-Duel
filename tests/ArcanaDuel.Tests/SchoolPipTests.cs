using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>School pips: what they are worth, what a card that needs one costs, and how archmastery makes them.
/// The sources are in docs/w101-reference/mechanics.md, section 15.</summary>
public class SchoolPipTests
{
    private static Spell Card(string school, int pips, params string[] needs) =>
        new("card", "card", school, pips, 1.0, new DamageEffect(100)) { SchoolPips = needs };

    /// <summary>The worked example of the guide: a Death wizard with two Ice pips, a Storm pip and a power pip.</summary>
    private static PipPool Example() => new(0, 1, "death", new[] { "ice", "ice", "storm" });

    private static string Text(PipPool p) => $"{p.PlainPips} plain, {p.PowerPips} power, {string.Join(" ", p.SchoolPips)}".TrimEnd(' ', ',');

    [Fact]
    public void A_school_pip_counts_double_for_its_own_school_and_for_the_wizards_school()
    {
        Assert.Equal(8, Example().PayableValue(Card("death", 1)));       // all four count double
        Assert.Equal(6, Example().PayableValue(Card("ice", 1)));         // 2 + 2 + 1 + 1
        Assert.Equal(5, Example().PayableValue(Card("storm", 1)));       // 1 + 1 + 2 + 1
        Assert.Equal(4, Example().PayableValue(Card("myth", 1)));        // one each
    }

    [Theory]
    [InlineData("ice", 3, "ice", true)]        // an Ice pip for the need, then 2 + 1 (more than enough)
    [InlineData("myth", 3, "ice", true)]       // the need, then three pips of 1
    [InlineData("myth", 4, "ice", false)]      // one short
    [InlineData("death", 1, "death", false)]   // no Death pip, whatever the rest is worth
    [InlineData("death", 8, null, true)]
    [InlineData("death", 9, null, false)]
    [InlineData("death", 6, "storm", true)]    // Storm for the need, then 2 + 2 + 2
    [InlineData("death", 7, "storm", false)]
    public void A_card_needs_its_school_pip_and_the_rest_on_top(string school, int pips, string? needs, bool can)
    {
        var card = Card(school, pips, needs is null ? [] : [needs]);
        var pool = Example();
        Assert.Equal(can, pool.CanAfford(card));
        Assert.Equal(can, pool.TrySpend(card));
        if (!can) Assert.Equal(Text(Example()), Text(pool));       // nothing is taken
    }

    [Fact]
    public void Two_different_school_pips_can_be_needed()
    {
        var card = Card("balance", 1, "ice", "life");
        Assert.False(new PipPool(3, 2, "balance", new[] { "ice", "ice" }).CanAfford(card));
        var pool = new PipPool(1, 2, "balance", new[] { "ice", "ice", "life" });
        Assert.True(pool.TrySpend(card));
        Assert.Equal("0 plain, 2 power, ice", Text(pool));
    }

    [Theory]
    // The fewest pips, and of those the ones worth least: plain, then power, then school pips.
    [InlineData("death", 4, "1 plain, 0 power, storm")]          // power + one school pip
    [InlineData("death", 3, "0 plain, 0 power, ice storm")]      // power and the plain one
    [InlineData("death", 2, "1 plain, 0 power, ice storm")]
    [InlineData("ice", 2, "1 plain, 1 power, storm")]            // the Ice pip alone
    [InlineData("ice", 3, "0 plain, 1 power, storm")]
    [InlineData("myth", 2, "0 plain, 0 power, ice storm")]
    [InlineData("myth", 3, "0 plain, 0 power, storm")]
    public void Paying_takes_the_fewest_pips_and_the_school_pips_last(string school, int pips, string left)
    {
        var pool = new PipPool(1, 1, "death", new[] { "ice", "storm" });
        Assert.True(pool.TrySpend(Card(school, pips)));
        Assert.Equal(left, Text(pool));
    }

    [Fact]
    public void School_pips_fill_the_seven_places_and_are_lost_last()
    {
        var pool = new PipPool(9, 2, "fire", new[] { "ice", "fire" });
        Assert.Equal("3 plain, 2 power, ice fire", Text(pool));
        Assert.False(pool.AddPip(power: false));
        Assert.True(pool.AddPip(power: true));                  // pushes a plain one out
        Assert.Equal(4, pool.Lose(4));
        Assert.Equal("0 plain, 1 power, ice fire", Text(pool));
        Assert.Equal(3, pool.Lose(9));
        Assert.Equal(0, pool.Count);
    }

    // ---- archmastery ----

    private static Combatant Wizard(string name, string school, double mastery, int pips = 0, int power = 0, double chance = 0, double full = 1) =>
        new(name, school, 1000, pips, power, powerPipChance: chance) { Archmastery = mastery, DeckFullness = full };

    private sealed class Passes : IDuelController { public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass; }

    private static List<string> Run(Combatant me, Combatant foe, int rounds, DuelFormat format = DuelFormat.PvE)
    {
        var log = new List<string>();
        var pass = new Passes();
        new DuelEngine(new ScriptedRandom()).Run(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = pass, [foe] = pass },
            rounds, format, startingTeam: 0, onEvent: e =>
            {
                if (e is DuelEvent.RoundStarted) log.Add("");
                if (e is DuelEvent.PipGained g && g.Combatant == me) log[^1] += g.IsPower ? "power " : "plain ";
                if (e is DuelEvent.PipTurned t && t.Combatant == me) log[^1] += "> " + (t.School ?? "power") + " ";
            });
        return log.Select(l => l.Trim()).ToList();
    }

    [Fact]
    public void Each_round_with_a_point_turns_a_power_pip_into_a_school_pip()
    {
        var me = Wizard("me", "death", 40, chance: 1);
        Assert.Equal(["power > death", "power > death"], Run(me, new Combatant("foe", "ice", 500), 2));
        Assert.Equal("0 plain, 0 power, death death", Text(me.Pips));
    }

    [Fact]
    public void Three_points_turn_a_plain_pip_into_a_power_pip()
    {
        var me = Wizard("me", "death", 40);
        // Round 3 has three points: a plain pip becomes a power pip. Round 4 has one: the power pip becomes a Death pip.
        Assert.Equal(["plain", "plain", "plain > power", "plain > death", "plain"], Run(me, new Combatant("foe", "ice", 500), 5));
        Assert.Equal("4 plain, 0 power, death", Text(me.Pips));
    }

    [Fact]
    public void The_points_are_shared_out_by_the_ratings_of_the_two_sides()
    {
        // 40 against 80: half a point a round, so every second power pip turns. The stronger side gets a whole one.
        var (me, foe) = (Wizard("me", "fire", 40, chance: 1), Wizard("foe", "ice", 80, chance: 1));
        Assert.Equal(["power", "power > fire", "power", "power > fire"], Run(me, foe, 4));
        Assert.Equal("0 plain, 0 power, ice ice ice ice", Text(foe.Pips));
    }

    [Fact]
    public void In_PvP_a_half_full_deck_gives_half_the_points()
    {
        var me = Wizard("me", "fire", 40, chance: 1, full: 0.5);
        Assert.Equal("power power > fire", string.Join(" ", Run(me, Wizard("foe", "ice", 40), 1, DuelFormat.PvPAlternating)));
        var pve = Wizard("me", "fire", 40, chance: 1, full: 0.5);
        Assert.Equal(["power > fire"], Run(pve, Wizard("foe", "ice", 40), 1));
    }

    [Fact]
    public void Without_a_rating_nothing_turns_and_at_most_seven_points_are_kept()
    {
        var none = Wizard("me", "fire", 0, chance: 1);
        Run(none, Wizard("foe", "ice", 40), 3);
        Assert.Equal("0 plain, 3 power", Text(none.Pips));

        // Nothing to turn for nine rounds: the pool is full of school pips. Seven points are kept, not nine.
        var full = new Combatant("me", "fire", 1000) { Archmastery = 40 };
        for (int i = 0; i < 7; i++) { full.Pips.AddPip(true); full.Pips.PowerToSchool("fire"); }
        Run(full, new Combatant("foe", "ice", 500), 9);
        Assert.Equal(7.0, full.StoredPower);
    }

    // ---- choosing the school ----

    private sealed class Chooses(string school) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;

        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
        {
            cards!.ChoosePipSchool(school);
            return DuelAction.Pass;
        }
    }

    private static Combatant WithCards(string school) =>
        new(school + " wizard", school, 1000, powerPipChance: 1, cards: new CardPiles(Enumerable.Repeat(Card(school, 1), 20).ToArray(), [], 50)) { Archmastery = 40 };

    [Fact]
    public void The_chosen_school_counts_from_the_next_pip_and_keeps_the_points()
    {
        var (me, foe) = (WithCards("fire"), WithCards("ice"));
        new DuelEngine(new SeededRandom(1)).Run(new DuelState([me], [foe]),
            new Dictionary<Combatant, IDuelController> { [me] = new Chooses("storm"), [foe] = new Passes() }, 3, startingTeam: 0);
        Assert.Equal(["fire", "storm", "storm"], me.Pips.SchoolPips);
        Assert.Equal(["ice", "ice", "ice"], foe.Pips.SchoolPips);
    }

    [Fact]
    public void Only_the_seven_schools_can_be_chosen()
    {
        var (me, foe) = (WithCards("fire"), WithCards("ice"));
        Assert.Throws<ArgumentException>(() => new DuelEngine(new SeededRandom(1)).Run(new DuelState([me], [foe]),
            new Dictionary<Combatant, IDuelController> { [me] = new Chooses("moon"), [foe] = new Passes() }, 3, startingTeam: 0));
    }

    // ---- in a cast ----

    [Fact]
    public void A_cast_without_the_school_pip_is_rejected_and_one_with_it_pays()
    {
        var me = new Combatant("me", "death", 1000, 3, 3);
        var foe = new Combatant("foe", "life", 1000);
        var card = Card("death", 3, "ice");
        var none = new TurnResolver(new ScriptedRandom()).CastAt(new DuelState([me], [foe]), me, card, [foe]);
        Assert.Equal(CastOutcome.Rejected, none.Outcome);
        Assert.Contains("ice", none.Log);

        me.Pips.PowerToSchool("ice");
        Assert.True(new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState([me], [foe]), me, card, [foe]).Landed);
        Assert.Equal("2 plain, 1 power", Text(me.Pips));
    }

    [Fact]
    public void A_computer_wizard_chooses_the_school_its_cards_need()
    {
        var cards = new CardPiles(Enumerable.Repeat(Card("fire", 1, "ice"), 10).ToArray(), [], 50);
        var me = new Combatant("me", "fire", 1000, powerPipChance: 1, cards: cards) { Archmastery = 40 };
        var foe = new Combatant("foe", "storm", 100000);
        new DuelEngine(new SeededRandom(3)).Run(new DuelState([me], [foe]),
            new Dictionary<Combatant, IDuelController> { [me] = new DuelistAiController([]), [foe] = new Passes() }, 2, startingTeam: 0);
        Assert.Equal("ice", me.PipSchool);
    }
}
