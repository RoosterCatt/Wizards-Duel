using System.Diagnostics;
using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.1 items 8 and 8a as a screen sees them: a Myth player with three minions, picking which own minion a card is for, and the
/// Sandbox rule of pet places from the settings into the duel.</summary>
public sealed class MythMinionPlayTests : IDisposable
{
    private static readonly Seat Me = new(0, 0);
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mythminions-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static Deck DeckOf(string school, params (string Id, int Copies)[] cards) =>
        DeckRules.New("mine", "Mine", school) with { Cards = cards.Select(c => new DeckCard(c.Id, c.Copies)).ToArray() };

    private static DuelSession Start(Deck deck, int mine = 1, int theirs = 1, bool pets = false) =>
        DuelSession.Start(Pack, new DuelPlan(DuelFormat.PvPAlternating, 1,
            Enumerable.Range(0, mine).Select(i => i == 0 ? new SeatPlan(deck.School, "You") { Deck = deck } : new SeatPlan("fire", Difficulty: Difficulty.Easy)).ToArray(),
            Enumerable.Range(0, theirs).Select(_ => new SeatPlan("ice", Difficulty: Difficulty.Easy)).ToArray()) { Level = 100, PetPlaces = pets }, Me, null);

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

    private static IReadOnlyList<WizardView> Mine(DuelSession s) => s.View.Wizards.Where(w => w.Minion?.Owner == Me).OrderBy(w => w.Minion!.Number).ToArray();

    [Fact]
    public void A_Myth_player_brings_three_and_the_fourth_would_send_the_oldest_away()
    {
        using var s = Start(DeckOf("myth", ("myth.cardboard-robot", 7)));
        ToChoice(s);
        for (int i = 0; i < 3; i++)
        {
            Assert.False(s.View.Player.MinionWouldReplace);
            Assert.Null(WhyNot.Cast(s.View, s.View.Hand[0].Id));
            Assert.True(s.Cast(s.View.Hand[0].Id, null).Accepted);
            ToChoice(s);
        }
        var mine = Mine(s);
        Assert.Equal([new Seat(0, 1), new Seat(0, 2), new Seat(0, 3)], mine.Select(m => m.Seat));
        Assert.Equal([0, 1, 2], mine.Select(m => m.Minion!.Number));
        Assert.True(s.View.Player.HasMinionPlace);
        Assert.True(s.View.Player.MinionWouldReplace);            // control: with the Myth rule off this is already true after one
        Assert.Null(WhyNot.Cast(s.View, s.View.Hand[0].Id));       // a new one still comes, in the place of the oldest
        s.Flee();
    }

    [Fact]
    public void With_two_minions_a_card_for_the_own_minion_asks_which_one_and_goes_to_it()
    {
        using var s = Start(DeckOf("myth", ("myth.cardboard-robot", 2), ("myth.bicycle-helmet", 3)));
        ToChoice(s);
        Assert.True(s.Cast(Of(s, "myth.cardboard-robot"), null).Accepted);
        ToChoice(s);
        Assert.False(Targeting.For(s.View, Pack.Spell("myth.bicycle-helmet")).NeedsChoice);    // one: no choice, as before
        Assert.True(s.Cast(Of(s, "myth.cardboard-robot"), null).Accepted);
        ToChoice(s);
        Assert.True(s.Pass().Accepted);                       // the second one comes in: let it arrive
        ToChoice(s);

        var mine = Mine(s);
        Assert.Equal(2, mine.Count);
        var options = Targeting.For(s.View, Pack.Spell("myth.bicycle-helmet"));
        Assert.True(options.NeedsChoice);
        Assert.Equal(mine.Select(m => m.Seat), options.Choices);
        Assert.Null(WhyNot.Cast(s.View, Of(s, "myth.bicycle-helmet")));      // the card can be played (not "no minion")
        Assert.True(Targeting.IsLegal(s.View, Pack.Spell("myth.bicycle-helmet"), mine[0].Seat));

        Assert.True(s.Cast(Of(s, "myth.bicycle-helmet"), mine[0].Seat).Accepted);       // the oldest, picked
        var cast = ToChoice(s).OfType<DuelStep.Cast>().First(c => c.Caster == Me);
        Assert.Equal(mine[0].Seat, Assert.Single(cast.Hits).Target);
        s.Flee();
    }

    [Fact]
    public void Four_against_four_with_pet_places_a_minion_comes_just_behind_its_wizard()
    {
        using var none = Start(DeckOf("fire", ("myth.cardboard-robot", 7)), mine: 4, theirs: 4);
        ToChoice(none);
        Assert.Equal(WhyNot.NoPlace, WhyNot.Cast(none.View, none.View.Hand[0].Id));        // control: no pet places, no place
        none.Flee();

        using var s = Start(DeckOf("fire", ("myth.cardboard-robot", 7)), mine: 4, theirs: 4, pets: true);
        ToChoice(s);
        Assert.Null(WhyNot.Cast(s.View, s.View.Hand[0].Id));
        Assert.True(s.Cast(s.View.Hand[0].Id, null).Accepted);
        var came = ToChoice(s).OfType<DuelStep.MinionCame>().First(c => c.Owner == Me);
        Assert.Equal(new Seat(0, -1), came.Seat);
        Assert.True(came.After[came.Seat].IsPet);
        int at = Array.IndexOf(came.After.TurnOrder.ToArray(), Me);
        Assert.Equal(came.Seat, came.After.TurnOrder[at + 1]);          // it casts right after its wizard
        s.Flee();
    }

    [Fact]
    public void The_rule_is_saved_and_goes_from_the_choices_and_the_lobby_into_the_plan_and_the_duel()
    {
        var on = new GameRules { PetPlaces = true };
        Assert.False(new GameRules().PetPlaces);                      // off by default

        Assert.True(new Settings { Rules = on }.Save(_root));
        Assert.True(Settings.Load(_root).Rules.PetPlaces);
        Assert.True(new Settings { Rules = new GameRules() }.Save(_root));
        Assert.False(Settings.Load(_root).Rules.PetPlaces);

        var plan = DuelSetup.PlanFor(Pack, new DuelChoices { Seed = 3, Format = DuelFormat.PvPAlternating, SideSize = 4, Rules = on });
        Assert.True(plan.PetPlaces);
        Assert.True(DuelSetup.Build(Pack, plan, Me, _ => new GreedyAiController(Array.Empty<Spell>())).State.PetPlaces);
        Assert.False(DuelSetup.Build(Pack, plan with { PetPlaces = false }, Me, _ => new GreedyAiController(Array.Empty<Spell>())).State.PetPlaces);

        // It travels in the plan the host sends.
        Assert.True(JsonSerializer.Deserialize<DuelPlan>(JsonSerializer.Serialize(plan))!.PetPlaces);

        var lobby = new LobbyState(DuelFormat.PvPAlternating, 4, Difficulty.Medium, new[] { new LobbyPerson(1, "Host", "fire", Me, true, false) }) { Rules = on };
        Assert.True(lobby.Plan(5).PetPlaces);
        Assert.False((lobby with { Rules = new GameRules() }).Plan(5).PetPlaces);
    }
}
