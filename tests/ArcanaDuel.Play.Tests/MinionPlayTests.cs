using System.Collections.Concurrent;
using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Minions as a screen, the log and the other computers see them.</summary>
public sealed class MinionPlayTests
{
    private static readonly Seat Me = new(0, 0), MyPet = new(0, 1), Rival = new(1, 0), TheirPet = new(1, 1);
    private static ContentPack Pack => SampleContent.StarterPack;

    private static Deck DeckOf(string school, params (string Id, int Copies)[] cards) =>
        DeckRules.New("mine", "Mine", school) with { Cards = cards.Select(c => new DeckCard(c.Id, c.Copies)).ToArray() };

    private static DuelSession Start(Deck deck, int mine = 1, int theirs = 1, Deck? rival = null, DuelFormat format = DuelFormat.PvPAlternating) =>
        DuelSession.Start(Pack, new DuelPlan(format, 1,
            Enumerable.Range(0, mine).Select(i => i == 0 ? new SeatPlan(deck.School, "You") { Deck = deck } : new SeatPlan("fire", Difficulty: Difficulty.Easy)).ToArray(),
            Enumerable.Range(0, theirs).Select(_ => new SeatPlan(rival?.School ?? "ice", Difficulty: Difficulty.Easy) { Deck = rival }).ToArray()) { Level = 100 }, Me, null);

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

    // ---- in a duel ----

    [Fact]
    public void A_minion_stands_in_the_next_place_and_does_its_work()
    {
        using var s = Start(DeckOf("myth", ("myth.cardboard-robot", 4), ("myth.duct-tape", 3)));
        ToChoice(s);
        Assert.Equal(WhyNot.NoMinion, WhyNot.Cast(s.View, Of(s, "myth.duct-tape")));
        Assert.Equal("You have no minion.", s.Cast(Of(s, "myth.duct-tape"), null).Reason);
        Assert.Null(WhyNot.Cast(s.View, Of(s, "myth.cardboard-robot")));
        Assert.True(s.Cast(Of(s, "myth.cardboard-robot"), null).Accepted);

        var steps = ToChoice(s);
        var came = Assert.Single(steps.OfType<DuelStep.MinionCame>());
        Assert.Equal((MyPet, Me), (came.Seat, came.Owner));
        Assert.Equal("You brings Cardboard Robot into the duel.", Texts(came.Log).Single());
        var pet = came.After[MyPet];
        Assert.Equal(("Cardboard Robot", "myth", 282, false, 0), (pet.Name, pet.SchoolId, pet.Health, pet.IsPlayer, pet.Side));
        Assert.Equal((Me, 1, 1, 3, true), (pet.Minion!.Owner, pet.Minion.Rank, pet.Minion.RanksLeft, pet.Minion.CastsLeft, pet.Minion.Arriving));
        Assert.Contains(MyPet, came.After.TurnOrder);
        Assert.DoesNotContain(MyPet, came.Before.TurnOrder);
        Assert.False(s.View[MyPet].Minion!.Arriving);
        Assert.True(s.View.Player.Minion is null);

        // It casts three times and goes.
        for (int i = 0; i < 6 && s.View.Wizards.Any(w => w.Seat == MyPet); i++) { Assert.True(s.Pass().Accepted); steps.AddRange(ToChoice(s)); }
        Assert.Equal(3, steps.OfType<DuelStep.Cast>().Count(c => c.Caster == MyPet));
        var left = Assert.Single(steps.OfType<DuelStep.MinionLeft>());
        Assert.Equal((MyPet, MinionExit.Done), (left.Seat, left.Reason));
        Assert.Equal("Cardboard Robot is done and leaves.", Texts(left.Log).Single());
        Assert.DoesNotContain(MyPet, left.After.TurnOrder);
        s.Flee();
    }

    [Fact]
    public void Cards_for_minions_go_to_the_minion()
    {
        using var s = Start(DeckOf("myth", ("myth.one-eyed-security", 1), ("myth.duct-tape", 2), ("myth.sold-for-parts", 2), ("myth.bicycle-helmet", 2)));
        ToChoice(s);
        Assert.True(s.Cast(Of(s, "myth.one-eyed-security"), null).Accepted);
        ToChoice(s);
        Assert.Equal([MyPet], Targeting.For(s.View, Pack.Spell("myth.bicycle-helmet")).Affected);
        Assert.True(s.Cast(Of(s, "myth.bicycle-helmet"), null).Accepted);
        var steps = ToChoice(s);
        var cast = steps.OfType<DuelStep.Cast>().First(c => c.Caster == Me);
        Assert.Equal(MyPet, Assert.Single(cast.Hits).Target);
        Assert.Contains("gains −70% taken", string.Join("|", Texts(cast.Log)));

        Assert.True(s.Cast(Of(s, "myth.sold-for-parts"), null).Accepted);
        steps = ToChoice(s);
        Assert.Contains(steps.OfType<DuelStep.MinionLeft>(), l => l.Reason == MinionExit.Sacrificed && Texts(l.Log).Single().EndsWith("is given up.", StringComparison.Ordinal));
        Assert.DoesNotContain(s.View.Wizards, w => w.Seat == MyPet);
        s.Flee();
    }

    [Fact]
    public void Four_wizards_leave_no_place()
    {
        using var s = Start(DeckOf("myth", ("myth.cardboard-robot", 7)), mine: 4);
        ToChoice(s);
        Assert.Equal(WhyNot.NoPlace, WhyNot.Cast(s.View, s.View.Hand[0].Id));
        Assert.Equal("There is no free place for a minion.", s.Cast(s.View.Hand[0].Id, null).Reason);
        s.Flee();
        using var three = Start(DeckOf("myth", ("myth.cardboard-robot", 7)), mine: 3, theirs: 4);
        ToChoice(three);
        Assert.Null(WhyNot.Cast(three.View, three.View.Hand[0].Id));
        three.Flee();
    }

    [Theory]
    [InlineData(DuelFormat.PvPAlternating, 1)]
    [InlineData(DuelFormat.PvE, 1)]
    [InlineData(DuelFormat.PvPAlternating, 2)]
    [InlineData(DuelFormat.PvE, 3)]
    public void People_with_minions_stay_in_step(DuelFormat format, int size)
    {
        // Every kind of minion card, for both policies of the test player.
        var schools = new[] { "myth", "death", "life", "balance", "storm", "fire", "ice" };
        var came = new ConcurrentDictionary<string, int>();
        for (int seed = 1; seed <= 14; seed++)
        {
            SeatPlan One(string? name, string school)
            {
                var cards = Pack.Spells.Where(c => c.SchoolId == school && (c.Summons.Any() || c.Mode is TargetMode.OwnMinion or TargetMode.EnemyMinion)).Select(c => (c.Id, 2))
                    .Append((Pack.Spells.First(c => c.SchoolId == school && c.IsDamaging && c.PipCost is 2 or 3).Id, 6));
                return new(school, name) { Deck = DeckOf(school, cards.ToArray()) };
            }
            SeatPlan[] Side(string name, int from) => Enumerable.Range(0, size).Select(i => One(i == 0 ? name : null, schools[(from + i) % 7])).ToArray();
            using var table = new SharedDuelTests.Table(new DuelPlan(format, seed, Side("Ann", seed), Side("Bob", seed + 3)) { Level = 170 }, Pack);
            var lines = SharedDuelTests.PlayOut(table, seed, seed % 2 == 0 ? AutoPlayer.Policy.Random : AutoPlayer.Policy.Sensible, step =>
            {
                if (step is DuelStep.MinionCame c) came.AddOrUpdate(c.After[c.Seat].Name, 1, (_, n) => n + 1);
            });
            Assert.Equal(PickOrder.Agreed(lines[Me]), PickOrder.Agreed(lines[Rival]));
            Assert.Contains("Fought", lines[Me][^1]);
            foreach (var round in table.Prints.Keys.Select(k => k.Round).Distinct())
                Assert.Single(table.Prints.Where(p => p.Key.Round == round).Select(p => p.Value).Distinct());
        }
        Assert.True(came.Count >= 10, string.Join(", ", came.Keys));
    }

    // ---- who can be aimed at, and the words ----

    private static WizardView Pet(int team, string name, int ranks = 4, int casts = 5, bool arriving = false, int borrowed = 0, int health = 900) =>
        Wiz(team, 1, name, "storm", health) with { Minion = new MinionView(Pack.Minions.First(m => m.Rank == 4), new Seat(team, 0), ranks, casts, 1000, arriving, borrowed) };

    private static DuelView With(params WizardView[] pets) => View(new[] { Wiz(0, 0, "You", "fire", player: true), Wiz(1, 0, "Rival", "ice") }.Concat(pets).ToArray(), acting: Me);

    private static readonly Spell Hit = Attack("hit", "Hit", "fire", 1, 50, 50), All = Attack("all", "All", "fire", 1, 50, 50, mode: TargetMode.AllEnemies),
        Good = Make("good", "Good", "fire", 1, 1, TargetMode.SelfOrAlly, new BladeEffect(0.3)), Team = Make("team", "Team", "fire", 1, 1, TargetMode.AllAllies, new BladeEffect(0.3)),
        Mine = Make("mine", "Mine", "fire", 1, 1, TargetMode.OwnMinion, new HealEffect(50)), Yours = Make("yours", "Yours", "fire", 1, 1, TargetMode.EnemyMinion, new BorrowEffect(2));

    [Fact]
    public void Who_a_card_reaches_when_there_are_minions()
    {
        var v = With(Pet(0, "Mine"), Pet(1, "Theirs"));
        Assert.Equal([Rival, TheirPet], Targeting.For(v, Hit).Choices);
        Assert.Equal([Rival, TheirPet], Targeting.For(v, All).Affected);
        Assert.Equal([Me, MyPet], Targeting.For(v, Good).Choices);
        Assert.Equal([Me, MyPet], Targeting.For(v, Team).Affected);
        Assert.Equal((false, 0), (Targeting.For(v, Mine).NeedsChoice, Targeting.For(v, Mine).Choices.Count));
        Assert.Equal([MyPet], Targeting.For(v, Mine).Affected);
        Assert.Equal([TheirPet], Targeting.For(v, Yours).Choices);
        Assert.False(Targeting.IsLegal(v, Yours, Rival));

        // One that comes this round is out of reach.
        v = With(Pet(0, "Mine", arriving: true), Pet(1, "Theirs", arriving: true));
        Assert.Equal([Rival], Targeting.For(v, Hit).Choices);
        Assert.Equal([Me], Targeting.For(v, Team).Affected);
        Assert.Empty(Targeting.For(v, Mine).Affected);
        Assert.Equal(WhyNot.NoEnemyMinion, WhyNot.Cast(v with { Hand = [Card(1, Yours)] }, 1));
        Assert.Equal(WhyNot.NoMinion, WhyNot.Cast(v with { Hand = [Card(1, Mine)] }, 1));

        // A borrowed one fights for the other side.
        v = With(Pet(0, "Mine", borrowed: 2), Pet(1, "Theirs", borrowed: 1));
        Assert.Equal([Rival, MyPet], Targeting.For(v, Hit).Choices.OrderByDescending(s => s.Team).ToArray());
        Assert.Equal([Me, TheirPet], Targeting.For(v, Good).Choices);
        Assert.Empty(Targeting.For(v, Mine).Affected);
        Assert.Equal((1, 0), (v[MyPet].Side, v[TheirPet].Side));
    }

    [Fact]
    public void What_happens_to_a_minion_is_in_the_log()
    {
        string[] Log(WizardView before, WizardView after, Spell spell)
        {
            var (b, a) = (With(before), With(after));
            return Texts(LogText.For(new DuelStep.Cast(Me, spell, false, CastOutcome.Resolved, [new CastHit(TheirPet, 0, 0, 0, false, false, false, false, false, [], [])], 0) { Before = b, After = a }));
        }
        var pet = Pet(1, "Theirs");
        Assert.Equal(["You casts Yours.", "Theirs helps You for 2 turns."], Log(pet, Pet(1, "Theirs", borrowed: 2), Yours));
        Assert.Equal(["You casts Yours.", "Theirs loses a rank: 3 left, health at most 1000."], Log(pet, Pet(1, "Theirs", ranks: 3), Yours));
        Assert.Equal(["You casts Yours.", "Theirs starts over."], Log(Pet(1, "Theirs", casts: 2), Pet(1, "Theirs", casts: 6), Yours));

        string Left(MinionExit why) => Texts(LogText.For(new DuelStep.MinionLeft(TheirPet, why) { Before = With(pet), After = With() })).Single();
        Assert.Equal(["Theirs is defeated.", "Theirs is done and leaves.", "Theirs makes room for another one.", "Theirs is given up."], Enum.GetValues<MinionExit>().Select(Left));
        string Pass(PassReason why) => Texts(LogText.For(new DuelStep.Passed(TheirPet, why) { Before = With(pet), After = With(pet) })).Single();
        Assert.Equal("Theirs waits.", Pass(PassReason.ChoseTo));
        Assert.Equal("Theirs is stunned and loses the turn.", Pass(PassReason.Stunned));
        Assert.Equal("You passes: no free place for a minion.", Texts(LogText.For(new DuelStep.Passed(Me, PassReason.NoPlace) { Before = With(), After = With() })).Single());
        Assert.Equal("You passes: there is no minion for that card.", Texts(LogText.For(new DuelStep.Passed(Me, PassReason.NoMinion) { Before = With(), After = With() })).Single());
    }

    [Fact]
    public void A_spike_is_explained_and_counts_for_an_attack()
    {
        var spike = Fx(CombatantEffectKind.Spike, 0.45, schools: "fire") with { SpellId = "minion.rusty-nail" };
        var info = EffectText.For(spike);
        Assert.Equal("+45% Fire pierce taken", info.Label);
        Assert.Equal("Spike: the next Fire hit on this wizard goes through 45% more of its shields and resist, then it is used up.", info.Sentence);
        var preview = AttackPreview.For(OneVsOne(theirs: [spike]), Hit, Rival)!;
        Assert.Contains("Their spikes: +45% Fire pierce taken", preview.Lines);
    }

    // ---- on the card ----

    [Theory]
    [InlineData("fire.grumpy-campfire", "Summon {fire}{minion}")]
    [InlineData("myth.troll-temp-agency", "Summon {myth}{minion} for 1–3 {pip}")]
    [InlineData("balance.mystery-roommate", "Summon {fire}, {ice} or {storm}{minion}")]
    [InlineData("myth.grandma-moves-in", "505 {myth}{damage}", "{self}: Summon {myth}{minion}")]
    [InlineData("life.moths-in-the-medicine-cabinet", "{friends}: 55 {heal}", "525 {hot} (3{round})", "{self}: if {dot} → Summon {life}{minion}")]
    [InlineData("fire.fired-over-lunch", "Sacrifice {minion}", "{self}: +3 {pip}")]
    [InlineData("ice.melted-for-a-good-cause", "Sacrifice {minion}", "{self}: 350 {heal}")]
    [InlineData("fire.better-job-offer", "{enemy}{minion} helps you (2{round})")]
    [InlineData("life.your-pet-looks-tired", "Sap {rank} of {enemy}{minion} → {self}: +35% {life}{blade} ×2")]
    [InlineData("myth.bicycle-helmet", "{minion}: −70% {shield}")]
    [InlineData("myth.unpaid-overtime", "{minion} starts over")]
    [InlineData("myth.swapped-backpacks", "Trade all {charm}{hex}{ward}{crack}{hot}{dot} with {minion}")]
    [InlineData("death.just-a-little-sip", "{minion}: 300 {death}{drain} (100%)")]
    public void Signs_on_the_cards(string id, params string[] lines) =>
        Assert.Equal(lines, CardSigns.Lines(Pack.Spell(id)).Select(l => l.Replace('\u00a0', ' ')));

    [Theory]
    [InlineData("fire.sir-toasts-a-lot", "Minion on yourself", "Brings Sir Toasts-a-Lot, a Fire minion of rank 6. Its health goes by your level: 1692 at level 100",
        "It casts Poke, Hot Doorknob, Kindled Snare, Poke, Hot Doorknob, Ember Plume, then it leaves")]
    [InlineData("myth.troll-temp-agency", "Minion on yourself", "1 pip: brings Troll Intern, a Myth minion of rank 2", "2 pips: brings Troll Assistant, a Myth minion of rank 3", "3 pips: brings Troll Manager, a Myth minion of rank 4",
        "Its health goes by your level: 282 for each rank at level 100")]
    [InlineData("balance.mystery-roommate", "Minion on yourself", "One of these: brings Grumpy Campfire, a Fire minion of rank 4, Snowman Bouncer, an Ice minion of rank 4, or Leaky Faucet, a Storm minion of rank 4")]
    [InlineData("fire.fired-over-lunch", "Sacrifice of your minion", "Your minion is gone", "Then on you: gives 3 pips")]
    [InlineData("fire.better-job-offer", "Minion on an enemy minion", "It helps you for its next 2 turns")]
    [InlineData("life.your-pet-looks-tired", "Removal on an enemy minion", "It loses a rank, one share of its health, for good, then on you: 2 blades of +35% for Life hits")]
    [InlineData("myth.unpaid-overtime", "Minion on your minion", "Your minion starts its list of spells again")]
    [InlineData("myth.swapped-backpacks", "Minion on your minion", "You trade all blades, weaknesses, shields, traps and things over time")]
    [InlineData("myth.duct-tape", "Heal on your minion", "Heals 350")]
    public void Words_for_the_cards(string id, string kind, params string[] lines)
    {
        Assert.Equal(kind, CardText.For(Pack.Spell(id)).Kind);
        Assert.Equal(lines, CardText.LineTexts(Pack.Spell(id)));
    }

    [Fact]
    public void What_a_minion_does_turn_by_turn()
    {
        MinionKind Kind(string id) => Pack.Minions.First(m => m.Id == id);
        Assert.Equal(["Poke", "Hot Doorknob", "Kindled Snare", "Poke", "Hot Doorknob", "Ember Plume"], MinionText.Turns(Kind("minion.sir-toast")));
        Assert.Equal(["Loose Board, Dull Nail, Poke or Three Wild Rumors, 4 times"], MinionText.Turns(Kind("minion.troll-2")));
        Assert.Equal(["Rest, 2 times", "Thunk, 2 times", "Fabled Hammerfall"], MinionText.Turns(Kind("minion.guard-2")));
        Assert.Equal(["Morning Dew", "Pat on the Head", "Morning Dew", "Pat on the Head", "Morning Dew", "Pat on the Head", "or the other way around"], MinionText.Turns(Kind("minion.fairy")));
        Assert.All(Pack.Minions, m => Assert.NotEmpty(MinionText.Turns(m)));
        // What the spells do that no card has.
        Assert.Equal(["Poke: +15% to the next hit they take", "Hot Doorknob: +20% to the next Fire hit they take"], MinionText.OwnSpells(Pack, Kind("minion.sir-toast")));
    }

    [Fact]
    public void The_plan_says_on_which_sides_people_play_whoever_looks_at_it()
    {
        IReadOnlyList<int> Sides(SeatPlan[] a, SeatPlan[] b, Seat own) =>
            DuelSetup.Build(Pack, new DuelPlan(DuelFormat.PvPAlternating, 3, a, b), own, _ => new GreedyAiController(Pack.Spells)).State.PeopleTeams;
        SeatPlan computer = new("ice"), person = new("fire", "You");
        Assert.Equal([0], Sides([person, computer], [computer, computer], Me));
        Assert.Equal([1], Sides([computer], [computer, person], new Seat(1, 1)));
        Assert.Equal([0, 1], Sides([person], [new("ice", "Ben")], Me));
        Assert.Equal([0, 1], Sides([person], [new("ice", "Ben")], Rival));
        Assert.Empty(Sides([computer], [computer], Me));
    }

    // ---- what counts ----

    [Fact]
    public void Minions_count_for_nothing_when_the_duel_is_over()
    {
        var v = View([Wiz(0, 0, "You", "fire", health: 400, player: true), Wiz(1, 0, "Rival", "ice", health: 500), Pet(0, "Mine", health: 1000)], acting: Me);
        var over = new DuelStep.DuelOver(null, 100, false) { Before = v, After = v };
        Assert.Equal(1, Tournament.WinnerOf(over, new DuelPlan(DuelFormat.PvPAlternating, 3, [new("fire", "You")], [new("ice")]), Me));
        Assert.Equal(["You", "Rival"], v.People.Select(w => w.Name));

        // A minion that falls is no knockout, and it is not somebody the duel was against.
        var tally = new DuelTally(new DuelPlan(DuelFormat.PvPAlternating, 3, [new("fire", "You")], [new("ice")]), Me);
        var with = With(Pet(1, "Theirs"));
        CastHit Down(Seat at) => new(at, 900, 0, 0, false, false, false, true, false, [], []);
        tally.Add(new DuelStep.Cast(Me, All, false, CastOutcome.Resolved, [Down(Rival), Down(TheirPet)], 0) { Before = with, After = with });
        tally.Add(new DuelStep.DuelOver(0, 2, false) { Before = with, After = with });
        Assert.Equal((1, 1800), (tally.Finished!.Knockouts, tally.Finished.DamageDealt));
        Assert.Equal(["ice"], tally.Finished.Against);
    }
}
