using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>What the screens say and do about school pips and about cards that ask for something.</summary>
public class SchoolPipAndTradeTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Spell At(params SpellEffect[] effects) => Make("x", "X", "fire", 1, 1.0, TargetMode.SingleEnemy, effects);
    private static Spell On(params SpellEffect[] effects) => Make("x", "X", "fire", 1, 1.0, TargetMode.SelfOrAlly, effects);
    private static string[] Lines(Spell s) => CardText.LineTexts(s).ToArray();

    // ---- the card ----

    [Fact]
    public void The_cost_names_the_school_pips()
    {
        var one = At(new DamageEffect(500)) with { SchoolPips = new[] { "fire" } };
        Assert.Equal(new[] { "fire" }, CardText.For(one).SchoolPips);
        Assert.Equal("1", CardText.For(one).Cost);
        Assert.Equal("costs 1 pip and 1 Fire pip", CardText.For(one).CostWords);
        var two = Make("x", "X", "balance", 0, 1, TargetMode.Self, new HealEffect(1)) with { SchoolPips = new[] { "ice", "ice", "life" } };
        Assert.Equal("costs 2 Ice pips and 1 Life pip", CardText.For(two).CostWords);
        Assert.Equal("costs no pips", CardText.For(Make("x", "X", "fire", 0, 1, TargetMode.Self, new HealEffect(1))).CostWords);
    }

    [Fact]
    public void A_trade_is_one_line()
    {
        TradeEffect For(Need need, int times, params SpellEffect[] then) => new(new[] { need }, times, then);
        foreach (var (spell, line) in new[]
                 {
                     (At(For(new Need(Thing.HelpfulWard), 1, new DamageEffect(400))), "If they have a shield, removes it: 400 damage"),
                     (At(For(new Need(Thing.HelpfulWard, 3), 1, new DamageEffect(400))), "If they have 3 shields, removes them: 400 damage"),
                     (At(For(new Need(Thing.HelpfulWard), 2, DotEffect.Over(105, 3))), "Removes up to 2 of their shields, for each: 105 damage over 3 rounds (35 each)"),
                     (At(For(new Need(Thing.HarmfulCharm, OnCaster: true), 1)), "Removes one of your weaknesses"),
                     (At(For(new Need(Thing.HarmfulCharm, OnCaster: true), 2, new TrapEffect(0.3))), "Removes up to 2 of your weaknesses, for each: +30% to the next hit they take"),
                     (At(For(new Need(Thing.HelpfulCharm) { Taking = Taking.Nothing }, 2, new WeaknessEffect(0.35, new[] { Spell.TargetSchool }))),
                         $"For each of their blades, up to 2: {Minus}35% to the next hit of their school they make"),
                     (At(new WeaknessEffect(0.45, new[] { Spell.TargetSchool }) { OnBalance = 0.5 }),
                         $"{Minus}45% to the next hit of their school they make ({Minus}50% to any hit for a Balance wizard)"),
                     (At(For(new Need(Thing.DamageOverTime) { Taking = Taking.Nothing }, 1, new StunEffect())), "If they have damage over time: stuns for 1 round and leaves a stun block"),
                     (At(new TradeEffect(new[] { new Need(Thing.HelpfulCharm), new Need(Thing.HelpfulWard) }, 1, new SpellEffect[] { new DamageEffect(400) })),
                         "If they have a blade and a shield, removes them: 400 damage"),
                     (At(For(new Need(Thing.HealOverTime), 1, new HealEffect(90), new BladeEffect(0.3)) with { ToCaster = true }),
                         "If they have a heal over time, removes it, then on you: heals 90 and +30% to the next hit"),
                     (At(For(new Need(Thing.HelpfulWard), 2, new ShieldEffect(0.4)) with { ToCaster = true }), $"Removes up to 2 of their shields, for each, on you: {Minus}40% to the next hit taken"),
                     (At(For(new Need(Thing.AnyCharm), 3, new PipsEffect(1)) with { ToCaster = true }), "Removes up to 3 of their charms, for each you get 1 pip"),
                     (At(For(new Need(Thing.AnyCharm, OnCaster: true), 3, new PipsEffect(1))), "Removes up to 3 of your charms, for each they get 1 pip"),
                     (At(new TradeEffect(new[] { new Need(Thing.HelpfulWard, OnCaster: true), new Need(Thing.HarmfulWard) }, 1, new SpellEffect[] { new PipsEffect(2) { Power = true } }) { ToCaster = true }),
                         "If you have a shield and they have a trap, removes them, you get 2 power pips"),
                     (On(For(new Need(Thing.AnyAura), 1, new HealEffect(90))), "If they have an aura, removes it: heals 90"),
                 })
        {
            var info = CardText.For(spell);
            Assert.Equal(new[] { line }, info.Lines.Select(l => l.Text));
        }
        Assert.Equal("Attack on one enemy", CardText.For(At(For(new Need(Thing.HelpfulWard), 1, new DamageEffect(400)))).Kind);
        Assert.Equal("Trap on one enemy", CardText.For(At(For(new Need(Thing.HelpfulWard), 1, new TrapEffect(0.3)))).Kind);
        Assert.Equal("Heal on you or a teammate", CardText.For(On(For(new Need(Thing.HelpfulWard), 1, new HealEffect(40)))).Kind);
        // What it gives goes to the caster: only the removing happens to the enemy.
        Assert.Equal("Removal on one enemy", CardText.For(At(For(new Need(Thing.HelpfulWard), 1, new HealEffect(40)) with { ToCaster = true })).Kind);
    }

    [Fact]
    public void A_stronger_version_is_the_last_line()
    {
        Spell With(bool one, params Need[] needs) => At(new DamageEffect(300)) with { Better = new Better(needs, new SpellEffect[] { new DamageEffect(700), new TrapEffect(0.3) }) { One = one } };
        foreach (var (spell, line) in new[]
                 {
                     (With(false, new Need(Thing.HarmfulWard, 4)), "Instead, if they have 4 traps, removes them: 700 damage and +30% to the next hit they take"),
                     (With(false, new Need(Thing.HelpfulCharm, 6, OnCaster: true) { Taking = Taking.All }), "Instead, if you have 6 blades, removes them all: 700 damage and +30% to the next hit they take"),
                     (With(true, new Need(Thing.Health, 33) { Taking = Taking.Nothing, AtMost = true }, new Need(Thing.Health, 33, OnCaster: true) { Taking = Taking.Nothing, AtMost = true }),
                         "Instead, if they or you have 33% health or less: 700 damage and +30% to the next hit they take"),
                     (With(false, new Need(Thing.HelpfulCharm, 0) { Taking = Taking.Nothing, AtMost = true }), "Instead, if they have no blades: 700 damage and +30% to the next hit they take"),
                     (With(false, new Need(Thing.Stun) { Taking = Taking.Nothing }), "Instead, if they are stunned: 700 damage and +30% to the next hit they take"),
                 })
            Assert.Equal(new[] { "300 damage", line }, Lines(spell));

        var three = At(new DamageEffect(245)) with { Better = new Better(new[] { new Need(Thing.HarmfulWard, 3) }, new SpellEffect[] { new DamageEffect(545) { School = "ice" }, new DamageEffect(545) { School = "storm" }, new DamageEffect(545) { School = "myth" } }) };
        Assert.Equal("Instead, if they have 3 traps, removes them: 545 Ice, 545 Storm, and 545 Myth damage", Lines(three)[1]);
        // With two versions to tell, hits of several schools share a line.
        var many = Make("x", "X", "fire", 9, 1, TargetMode.SingleEnemy, new DamageEffect(245), new DamageEffect(245) { School = "ice" }) with { Better = three.Better };
        Assert.Equal("245 Fire and 245 Ice damage", Lines(many)[0]);
        Assert.Equal(2, Lines(many).Length);
    }

    [Fact]
    public void A_heal_of_a_rolled_length_and_a_price_in_health()
    {
        var current = On(new OneOfEffect(new SpellEffect[] { new HotEffect(75, 3), new HotEffect(75, 4), new HotEffect(75, 5) }));
        Assert.Equal(new[] { "Heals 75 a round for 3, 4, or 5 rounds" }, Lines(current));
        var spleen = Make("x", "X", "death", 0, 1, TargetMode.Self, new LoseHealthEffect(0.05), new PipsEffect(3));
        Assert.Equal(new[] { "You lose 5% of your whole health", "Gives 3 pips" }, Lines(spleen));
        Assert.Equal("Pips on yourself", CardText.For(spleen).Kind);
    }

    [Fact]
    public void The_small_new_effects_have_words()
    {
        Assert.Equal(new[] { "One of these: +15%, +20%, or +25% to the next hit" }, Lines(On(new OneOfEffect(new SpellEffect[] { new BladeEffect(0.15), new BladeEffect(0.2), new BladeEffect(0.25) }))));
        Assert.Equal(new[] { $"{Minus}60% to the next heal they get" }, Lines(At(new HealWardEffect(-0.6))));
        Assert.Equal(new[] { "Adds 3 rounds to the newest 2 heals over time" }, Lines(On(new LengthenEffect(true, 2, 3))));
        Assert.Equal(new[] { "Adds 1 round to the newest damage over time" }, Lines(At(new LengthenEffect(false))));
        Assert.Equal(new[] { "Gives 2 power pips" }, Lines(On(new PipsEffect(2) { Power = true })));
        Assert.Equal(new[] { "Hands them your newest trap, turned to Life" }, Lines(At(new PushEffect(Hanging.Ward) { School = "life" })));
        var both = On(new HealEffect(5)) with { CasterEffects = new SpellEffect[] { new LoseHealthEffect(0.05), new OpenBladesEffect(3) } };
        Assert.Equal(new[] { "Heals 5", "You lose 5% of your whole health", "Then on you: the newest 3 blades count for any school" }, Lines(both));

        var ward = new CombatantEffect(CombatantEffectKind.HealWard, -0.6, Array.Empty<string>(), 0, 1) { SpellId = "a" };
        Assert.Equal($"{Minus}60% next heal", EffectText.Label(ward));
        Assert.Contains("the next heal on this wizard gives 60% less health", EffectText.For(ward).Sentence);
    }

    // ---- the log ----

    [Fact]
    public void The_log_tells_what_a_pip_became()
    {
        var v = OneVsOne();
        Assert.Equal(new[] { "You turns a power pip into a Fire pip." }, Texts(LogText.For(new DuelStep.PipTurned(new Seat(0, 0), "fire") { Before = v, After = v })));
        Assert.Equal(new[] { "Rival turns a pip into a power pip." }, Texts(LogText.For(new DuelStep.PipTurned(new Seat(1, 0), null) { Before = v, After = v })));
        Assert.Equal(new[] { "Your next school pips will be Ice." }, Texts(LogText.For(new DuelStep.PipSchoolChosen(new Seat(0, 0), "ice") { Before = v, After = v })));
    }

    [Fact]
    public void The_log_counts_the_pips_a_trade_really_gave()
    {
        // Two plain and one Fire pip; the card costs 1 and gives 1 pip for each of 2 blades, but only one is there.
        var card = On(new TradeEffect(new[] { new Need(Thing.HelpfulCharm) { Taking = Taking.Nothing } }, 2, new SpellEffect[] { new PipsEffect(1) }));
        WizardView Me(int plain) => Wiz(0, 0, "Aria", player: true) with { PlainPips = plain, SchoolPips = new[] { "fire" } };
        var foe = Wiz(1, 0, "Borin");
        var step = new DuelStep.Cast(new Seat(0, 0), card, false, CastOutcome.Resolved,
            new[] { new CastHit(new Seat(0, 0), 0, 0, 0, false, false, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>()) }, 0)
        { Before = View(new[] { Me(2), foe }), After = View(new[] { Me(2), foe }) };
        Assert.Contains("Aria gets 1 pip.", Texts(LogText.For(step)));
    }

    // ---- the preview ----

    [Fact]
    public void The_preview_shows_what_the_card_would_do_now()
    {
        var jinn = At(new DamageEffect(300)) with { Better = new Better(new[] { new Need(Thing.HarmfulWard, 2) }, new SpellEffect[] { new DamageEffect(700) }) };
        var one = OneVsOne(theirs: new[] { Trap(0.3, "a") });
        var p = AttackPreview.For(one, jinn, new Seat(1, 0))!;
        Assert.Equal((300, 1), (p.Hits[0].Min, p.TargetTraps.Count));

        var two = OneVsOne(theirs: new[] { Trap(0.3, "a"), Trap(0.4, "b") });
        p = AttackPreview.For(two, jinn, new Seat(1, 0))!;
        Assert.Equal((700, 0), (p.Hits[0].Min, p.TargetTraps.Count));                  // they are gone before it hits
        Assert.Equal("Removes first: +30% taken, +40% taken", p.Lines[0]);

        var melt = At(new TradeEffect(new[] { new Need(Thing.HelpfulWard) }, 1, new SpellEffect[] { new DamageEffect(400) }));
        Assert.Equal(new[] { "Nothing there for this card: it would do nothing" }, AttackPreview.For(one, melt, new Seat(1, 0))!.Lines);
        Assert.Null(AttackPreview.For(one, On(new HealEffect(5)), new Seat(0, 0)));
    }

    // ---- the duel ----

    private static DuelSession Start(int level = 100, DuelFormat format = DuelFormat.PvPAlternating, int seed = 5) =>
        DuelSession.Start(Pack, new DuelChoices { Format = format, Level = level, Seed = seed, PlayerSchool = "fire", OpponentSchool = "ice", Difficulty = Difficulty.Easy });

    /// <summary>Plays the steps until it is the player's turn and returns them.</summary>
    private static List<DuelStep> ToChoice(DuelSession s)
    {
        var seen = new List<DuelStep>();
        while (!s.IsChoosing)
        {
            s.WaitForWork(50);
            Assert.Null(s.Error);
            while (s.TryTake() is { } step) { seen.Add(step); s.Finished(step); if (step is DuelStep.DuelOver) return seen; }
        }
        return seen;
    }

    [Fact]
    public void A_wizard_gets_school_pips_and_the_screen_sees_them()
    {
        using var s = Start(format: DuelFormat.PvE);
        var turned = new List<DuelStep.PipTurned>();
        for (int i = 0; i < 8 && turned.All(t => t.School is null || t.Seat.Team != 0); i++)
        {
            turned.AddRange(ToChoice(s).OfType<DuelStep.PipTurned>());
            if (s.IsChoosing) s.Pass();
        }
        var mine = turned.First(t => t.Seat.Team == 0 && t.School is not null);
        Assert.Equal("fire", mine.School);
        Assert.Equal(mine.Before.Player.SchoolPips.Count + 1, mine.After.Player.SchoolPips.Count);
        Assert.Equal(mine.Before.Player.PowerPips - 1, mine.After.Player.PowerPips);
    }

    [Fact]
    public void The_player_can_choose_the_school_of_the_next_pips()
    {
        using var s = Start();
        ToChoice(s);
        Assert.Equal("fire", s.View.Player.PipSchool);
        Assert.Null(s.View.Wizards.First(w => !w.IsPlayer).PipSchool);      // nobody else's is shown
        Assert.True(s.ChoosePipSchool("storm").Accepted);
        while (s.TryTake() is { } step) s.Finished(step);
        Assert.Equal("storm", s.View.Player.PipSchool);
        Assert.True(s.IsChoosing);                                          // it does not use the turn
        Assert.False(s.ChoosePipSchool("sun").Accepted);
        Assert.Equal("storm", s.View.Player.PipSchool);
    }

    [Theory]
    [InlineData(40, 1.0)]
    [InlineData(50, 40.0)]
    [InlineData(100, 80.0)]
    [InlineData(180, 144.0)]
    public void The_rating_goes_by_level(int level, double rating)
    {
        Assert.Equal(rating, WizardLevels.Archmastery(level), 6);
        var built = DuelSetup.Build(Pack, new DuelChoices { Level = level, Seed = 1 }, new GreedyAiController(Array.Empty<Spell>()));
        Assert.All(built.State.TeamA.Concat(built.State.TeamB), c => Assert.Equal(rating, c.Archmastery, 6));
    }

    [Fact]
    public void A_fuller_deck_stores_more_and_the_pips_follow_the_deck()
    {
        var cards = Pack.Spells.Where(x => x.SchoolId == "fire" && DeckRules.IsAllowed(x, DuelFormat.PvPAlternating, 100)).Take(10).Select(x => new DeckCard(x.Id, 3)).ToList();
        var deck = new Deck("mine", "Mine", "fire", cards);
        var built = DuelSetup.Build(Pack, new DuelChoices { Format = DuelFormat.PvPAlternating, Level = 100, Seed = 1, PlayerSchool = "fire",
            Decks = new Dictionary<string, Deck> { ["fire"] = deck } }, new GreedyAiController(Array.Empty<Spell>()));
        var me = built.State.TeamA[0];
        Assert.Equal(me.Cards!.MainCount / (double)DeckRules.MaxCards, me.DeckFullness, 6);
        Assert.Equal("fire", me.PipSchool);

        Spell Asks(string school) => Make(school, school, "fire", 1, 1, TargetMode.Self, new HealEffect(1)) with { SchoolPips = new[] { school } };
        Assert.Equal("ice", DuelSetup.PipSchoolFor("fire", new[] { Asks("ice"), Asks("ice"), Asks("storm") }));
        Assert.Equal("fire", DuelSetup.PipSchoolFor("fire", new[] { Asks("ice"), Asks("fire") }));       // its own when it is as good
        Assert.Equal("fire", DuelSetup.PipSchoolFor("fire", Array.Empty<Spell>()));
    }
}
