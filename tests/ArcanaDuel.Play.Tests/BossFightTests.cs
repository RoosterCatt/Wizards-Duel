using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>The boss fight's plan (boss-4v8.md, 0.8.3): four wizards at level 150 against the eight bosses of the card file, side B split, the
/// wizards first, the bosses with their own sheets.</summary>
public sealed class BossFightTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private sealed class Passer : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private static DuelSetup.Built Build(BossChoices choices) => DuelSetup.Build(Pack, BossFights.PlanFor(Pack, choices), new Seat(0, 0), _ => new Passer());

    [Fact]
    public void The_card_file_has_all_eight_of_both_kinds()
    {
        Assert.True(BossFights.IsReady(Pack, BossMode.Standard));
        Assert.True(BossFights.IsReady(Pack, BossMode.Challenge));
        // Our own names, one first name each, the same in both kinds.
        var names = BossFights.Schools.Select(s => Pack.Characters.Single(c => c.Id == BossFights.IdOf(s, BossMode.Standard)).Build.Name).ToArray();
        Assert.Equal(8, names.Select(n => n.Split(' ')[0]).Distinct().Count());
        Assert.Equal(names, BossFights.Schools.Select(s => Pack.Characters.Single(c => c.Id == BossFights.IdOf(s, BossMode.Challenge)).Build.Name));
    }

    [Fact]
    public void The_plan_is_four_against_eight_split_wizards_first_at_150()
    {
        var plan = BossFights.PlanFor(Pack, new BossChoices { School = "ice", Seed = 3, PlayerName = "RoosterCat", Rules = new GameRules { FastPvP = true } });
        Assert.Equal((4, 8), (plan.SideA.Count, plan.SideB.Count));
        Assert.Equal((1, 0), (plan.SplitTeam, plan.StartingTeam));
        Assert.Equal((DuelFormat.PvE, 150, false), (plan.Format, plan.Level, plan.FastPvP));
        Assert.Equal(("ice", "RoosterCat"), (plan.SideA[0].School, plan.SideA[0].Person));
        Assert.All(plan.SideA.Skip(1), s => Assert.Null(s.Person));
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}"), plan.SideB.Select(s => s.Character));
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}.challenge"),
            BossFights.PlanFor(Pack, new BossChoices { Mode = BossMode.Challenge, Seed = 3 }).SideB.Select(s => s.Character));
        var again = BossFights.PlanFor(Pack, new BossChoices { School = "ice", Seed = 3, PlayerName = "RoosterCat", Rules = new GameRules { FastPvP = true } });
        Assert.Equal(plan.SideA.Select(s => (s.School, s.Deck?.Id)), again.SideA.Select(s => (s.School, s.Deck?.Id)));     // the seed decides
    }

    [Fact]
    public void A_helper_set_by_the_player_is_kept()
    {
        var plan = BossFights.PlanFor(Pack, new BossChoices { Seed = 3, Helpers = new[] { new ComputerPick(new Seat(0, 2), School: "life") } });
        Assert.Equal("life", plan.SideA[2].School);
        var other = BossFights.PlanFor(Pack, new BossChoices { Seed = 3, Helpers = new[] { new ComputerPick(new Seat(0, 2), School: "death") } });
        Assert.Equal("death", other.SideA[2].School);                   // control: it is the pick that decides
        Assert.Equal(plan.SideA[1].School, other.SideA[1].School);      // and the other helpers stay what the seed gives
    }

    [Fact]
    public void The_bosses_have_their_sheets_and_the_wizard_stats_do_not_touch_them()
    {
        var stats = new WizardStats { Health = 200 };
        var standard = Build(new BossChoices { Seed = 3, Rules = new GameRules { Stats = stats } });
        var challenge = Build(new BossChoices { Seed = 3, Mode = BossMode.Challenge });

        var storm = standard.State.TeamB[3];
        Assert.Equal(("Barkley Thunderpaw", "storm", 3865), (storm.Name, storm.SchoolId, storm.MaxHealth));
        Assert.Equal(0.15, storm.DamageBoost, 9);
        Assert.True(storm.StunImmune && storm.Unbeguilable);

        var balance = challenge.State.TeamB[6];
        Assert.Equal((13860, 2), (balance.MaxHealth, balance.Pips.Count));
        Assert.Equal((1.37, 0.42, 0.47, 0.27), (balance.DamageBoost, balance.HealingOut, balance.HealingIn, balance.Pierce));
        Assert.Equal(0.73, balance.ResistFor("balance"), 9);
        Assert.Equal(16120, challenge.State.TeamB[5].MaxHealth);       // the ice boss has the most

        // The wizards got the doubled health, the bosses did not.
        var plain = Build(new BossChoices { Seed = 3 });
        Assert.Equal(2 * plain.State.TeamA[0].MaxHealth, standard.State.TeamA[0].MaxHealth);
        Assert.Equal(plain.State.TeamB.Select(b => b.MaxHealth), standard.State.TeamB.Select(b => b.MaxHealth));
        Assert.Equal(1, standard.State.SplitTeam);
        Assert.Equal(150, standard.Seats.LevelOf(storm));
    }

    [Fact]
    public void Every_boss_holds_its_whole_deck_with_the_spells_only_bosses_have()
    {
        var built = Build(new BossChoices { Seed = 3 });
        for (int i = 0; i < 8; i++)
        {
            var deck = Pack.Characters.Single(c => c.Id == BossFights.IdOf(BossFights.Schools[i], BossMode.Standard)).Build.Deck!;
            Assert.Equal(deck.Cards.Sum(c => c.Copies), built.State.TeamB[i].Cards!.MainCount);
            Assert.Contains(deck.Cards, c => Pack.BossSpells.Any(s => s.Id == c.SpellId));      // each has its own attack at least
        }
        var storm = built.State.TeamB[3];
        Assert.Equal((0.47, 0.53), (storm.HealingOut, storm.HealingIn));                     // the standard sheet (S6)
    }

    [Fact]
    public void A_character_seat_that_is_not_in_the_card_file_or_played_by_a_person_is_refused()
    {
        var plan = BossFights.PlanFor(Pack, new BossChoices { Seed = 3 });
        var unknown = plan with { SideB = plan.SideB.Select((s, i) => i == 0 ? s with { Character = "boss.nobody" } : s).ToArray() };
        var person = plan with { SideB = plan.SideB.Select((s, i) => i == 0 ? s with { Person = "Cleo" } : s).ToArray() };
        Assert.False(DuelSetup.HasCharacters(Pack, unknown));
        Assert.False(DuelSetup.HasCharacters(Pack, person));
        Assert.True(DuelSetup.HasCharacters(Pack, plan));               // control
        Assert.Throws<ArgumentException>(() => DuelSetup.Build(Pack, unknown, new Seat(0, 0), _ => new Passer()));
    }

    [Fact]
    public void A_boss_fight_plays_to_the_end_and_plays_back_the_same()
    {
        using var live = DuelSession.Start(Pack, BossFights.PlanFor(Pack, new BossChoices { School = "fire", Seed = 11 }), new Seat(0, 0), link: null);
        Assert.Equal(12, live.View.Wizards.Count);
        Assert.Contains(live.View.Wizards, w => w.Name == "Cluckworth Sprout" && w.Seat == new Seat(1, 7));
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 11).Run(TimeSpan.FromSeconds(120), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);

        using var again = live.Record("Boss fight", "0.8.3").Play(Pack);
        var seen = new List<DuelStep>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(120))
        {
            if (again.TryTake() is not { } s) { Thread.Sleep(1); continue; }
            seen.Add(s);
            again.Finished(s);
            if (s is DuelStep.DuelOver) break;
        }
        static string Healths(IEnumerable<DuelStep> all) => string.Join("\n", all.Where(s => s is not DuelStep.ChoosePrompt)
            .Select(s => string.Join(' ', s.After.Wizards.Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}"))));
        Assert.Equal(Healths(steps), Healths(seen));
    }

    [Theory]
    [InlineData(BossMode.Standard)]
    [InlineData(BossMode.Challenge)]
    public void A_boss_seat_says_which_boss_stands_there_and_the_wizards_say_nothing(BossMode mode)
    {
        using var live = DuelSession.Start(Pack, BossFights.PlanFor(Pack, new BossChoices { School = "ice", Mode = mode, Seed = 4 }), new Seat(0, 0), link: null);
        var wizards = live.View.Wizards;
        Assert.All(wizards.Where(w => w.Seat.Team == 0), w => Assert.Null(w.Boss));
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}"), wizards.Where(w => w.Seat.Team == 1).OrderBy(w => w.Seat.Position).Select(w => w.Boss));
    }

    [Fact]
    public void Standard_and_challenge_look_the_same()
    {
        Assert.Equal("boss.death", BossFights.LookOf("boss.death.challenge"));
        Assert.Equal("boss.death", BossFights.LookOf("boss.death"));
    }
}
