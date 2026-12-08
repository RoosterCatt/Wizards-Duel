using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Cheats of bosses as the screens see them (0.8.3): the steps, the log words, and a challenge fight that plays to the end and back.</summary>
public sealed class BossCheatPlayTests
{
    private static readonly Seat Aria = new(0, 0), Boss = new(1, 0);
    private static readonly Spell Wall = Make("ice.tidewall", "Tidewall", "ice", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.60, new[] { "ice" }));
    private static readonly Spell Snare = Make("fire.kindled-snare", "Kindled Snare", "fire", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.40, new[] { "fire" }));

    private static DuelView V() => View(new[]
    {
        Wiz(0, 0, "Aria", "ice", player: true),
        Wiz(1, 0, "Deacon", "death"),
    }, null, Aria);

    private static string[] Log(DuelStep step) => Texts(LogText.For(step));
    private static string[] Short(DuelStep step) => Texts(LogText.Short(step));

    [Fact]
    public void The_log_says_what_a_boss_said_and_how_it_changed_a_spell()
    {
        var v = V();
        var says = new DuelStep.BossSays(Boss, "Here it comes.") { Before = v, After = v };
        Assert.Equal(new[] { "Deacon says: Here it comes." }, Log(says));
        Assert.Equal(Log(says), Short(says));                                    // the short log keeps it

        var half = Cheat.Changed(Wall, new CheatChange(0.5, Array.Empty<string>()));
        var changed = new DuelStep.SpellChanged(Boss, Aria, Wall, half, ToBoss: false) { Before = v, After = v };
        Assert.Equal(new[] { "Deacon cheats: Aria's Tidewall becomes 30% for every school (was 60% Ice)." }, Log(changed));
        Assert.Equal(Log(changed), Short(changed));

        var taken = new DuelStep.SpellChanged(Boss, Aria, Snare, Cheat.Changed(Snare, new CheatChange()), ToBoss: true) { Before = v, After = v };
        Assert.Equal(new[] { "Deacon cheats: Aria's Kindled Snare lands on it instead." }, Log(taken));
        var both = new DuelStep.SpellChanged(Boss, Aria, Snare, Cheat.Changed(Snare, new CheatChange(0.5, Array.Empty<string>())), ToBoss: true) { Before = v, After = v };
        Assert.Equal(new[] { "Deacon cheats: Aria's Kindled Snare lands on it instead and becomes 20% for every school (was 40% Fire)." }, Log(both));
    }

    [Fact]
    public void A_cheat_cast_says_cheats_and_an_ordinary_one_does_not()
    {
        var v = V();
        var cheat = new DuelStep.Cast(Boss, Snare, false, CastOutcome.Resolved, Array.Empty<CastHit>(), 0) { Before = v, After = v, IsCheat = true };
        Assert.Equal("Deacon cheats and casts Kindled Snare.", Log(cheat)[0]);
        var plain = cheat with { IsCheat = false };
        Assert.Equal("Deacon casts Kindled Snare.", Log(plain)[0]);
    }

    [Fact]
    public void A_challenge_fight_cheats_from_round_one_plays_to_the_end_and_plays_back_the_same()
    {
        var pack = SampleContent.StarterPack;
        using var live = DuelSession.Start(pack, BossFights.PlanFor(pack, new BossChoices { School = "fire", Mode = BossMode.Challenge, Seed = 5 }), new Seat(0, 0), link: null);
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 5).Run(TimeSpan.FromSeconds(180), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);

        // Round 1: the death boss's forecast on the wizards and the ice boss's fort on itself, before anybody casts.
        var round1 = steps.SkipWhile(s => s is not DuelStep.RoundStarted { Round: 1 }).Skip(1).TakeWhile(s => s is not DuelStep.RoundStarted).ToArray();
        var firstCasts = round1.OfType<DuelStep.Cast>().TakeWhile(c => c.IsCheat).Select(c => c.Spell.Id).ToArray();
        Assert.Equal(new[] { "boss.gloomy-forecast-1", "boss.ice-cube-fort" }, firstCasts);
        Assert.Contains(steps.SelectMany(s => s.Log), l => string.Concat(l.Parts.Select(p => p.Text)) == "Deacon Hollowquill cheats and casts Gloomy Forecast 1.");
        // Control: a standard fight never cheats.
        using var standard = DuelSession.Start(pack, BossFights.PlanFor(pack, new BossChoices { School = "fire", Mode = BossMode.Standard, Seed = 5 }), new Seat(0, 0), link: null);
        var calm = new List<DuelStep>();
        new AutoPlayer(standard, AutoPlayer.Policy.Sensible, 5).Run(TimeSpan.FromSeconds(180), calm.Add);
        Assert.DoesNotContain(calm, s => s is DuelStep.Cast { IsCheat: true } or DuelStep.BossSays or DuelStep.SpellChanged);

        using var again = live.Record("Boss fight", "0.8.3").Play(pack);
        var seen = new List<DuelStep>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(180))
        {
            if (again.TryTake() is not { } s) { Thread.Sleep(1); continue; }
            seen.Add(s);
            again.Finished(s);
            if (s is DuelStep.DuelOver) break;
        }
        static string Healths(IEnumerable<DuelStep> all) => string.Join("\n", all.Where(s => s is not DuelStep.ChoosePrompt)
            .Select(s => s.GetType().Name + " " + string.Join(' ', s.After.Wizards.Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}"))));
        Assert.Equal(Healths(steps), Healths(seen));
    }
}
