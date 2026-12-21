using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

public class LogTextTests
{
    private static readonly Seat Aria = new(0, 0), Borin = new(1, 0);
    private static readonly Spell Flick = Attack("fire.flint-flick", "Flint Flick", "fire", 1, 65, 105);
    private static readonly Spell FlareEdge = Make("fire.flare-edge", "Flare Edge", "fire", 0, 1.0, TargetMode.SelfOrAlly,
        new BladeEffect(0.35, new[] { "fire" }));

    private static DuelView V(CombatantEffect[]? aria = null, CombatantEffect[]? borin = null, CardView[]? hand = null, int start = 0) =>
        View(new[]
        {
            Wiz(0, 0, "Aria", "fire", player: true, effects: aria ?? Array.Empty<CombatantEffect>()),
            Wiz(1, 0, "Borin", "ice", effects: borin ?? Array.Empty<CombatantEffect>()),
        }, hand, Aria, startingTeam: start);

    private static string[] Log(DuelStep step) => Texts(LogText.For(step));
    private static (string, LogRole)[] Parts(LogLine l) => l.Parts.Select(p => (p.Text, p.Role)).ToArray();

    [Fact]
    public void Duel_start_says_who_goes_first()
    {
        var v = V();
        Assert.Equal(new[] { "The duel begins. Your side goes first." }, Log(new DuelStep.DuelStarted { Before = v, After = v }));
        var theirs = V(start: 1);
        Assert.Equal(new[] { "The duel begins. The other side goes first." }, Log(new DuelStep.DuelStarted { Before = theirs, After = theirs }));
    }

    [Fact]
    public void Round_pip_and_draw_lines()
    {
        var v = V();
        Assert.Equal(new[] { "Round 3" }, Log(new DuelStep.RoundStarted(3) { Before = v, After = v }));
        Assert.Equal(LogRole.Emphasis, LogText.For(new DuelStep.RoundStarted(3) { Before = v, After = v })[0].Parts[0].Role);

        Assert.Equal(new[] { "Aria gains a pip." }, Log(new DuelStep.PipGained(Aria, false) { Before = v, After = v }));
        Assert.Equal(new[] { "Aria gets a pip back." }, Log(new DuelStep.PipReturned(Aria) { Before = v, After = v }));
        Assert.Equal(new[] { "Borin gains a power pip." }, Log(new DuelStep.PipGained(Borin, true) { Before = v, After = v }));

        Assert.Equal(new[] { "Aria draws 3 cards." }, Log(new DuelStep.CardsDrawn(Aria, new[] { 1, 2, 3 }, 3) { Before = v, After = v }));
        Assert.Equal(new[] { "Borin draws 1 card." }, Log(new DuelStep.CardsDrawn(Borin, null, 1) { Before = v, After = v }));
    }

    [Fact]
    public void Names_are_coloured_by_side_with_roles_not_formatting()
    {
        var v = V();
        var mine = LogText.For(new DuelStep.PipGained(Aria, false) { Before = v, After = v })[0];
        var theirs = LogText.For(new DuelStep.PipGained(Borin, false) { Before = v, After = v })[0];
        Assert.Equal(new[] { ("Aria", LogRole.PlayerName), (" gains a pip.", LogRole.Plain) }, Parts(mine));
        Assert.Equal(new[] { ("Borin", LogRole.EnemyName), (" gains a pip.", LogRole.Plain) }, Parts(theirs));
    }

    [Fact]
    public void Discards_and_treasure_name_only_cards_the_player_knows()
    {
        var before = V(hand: new[] { Card(4, Flick) });
        var after = V(hand: Array.Empty<CardView>());
        Assert.Equal(new[] { "Aria discards Flint Flick." }, Log(new DuelStep.CardDiscarded(Aria, 4) { Before = before, After = after }));
        // An enemy's card is never named; neither is a card the view cannot find.
        Assert.Equal(new[] { "Borin discards a card." }, Log(new DuelStep.CardDiscarded(Borin, null) { Before = before, After = after }));
        Assert.Equal(new[] { "Aria discards a card." }, Log(new DuelStep.CardDiscarded(Aria, 77) { Before = before, After = after }));

        var drawn = V(hand: new[] { Card(9, FlareEdge, treasure: true) });
        Assert.Equal(new[] { "Aria draws a treasure card: Flare Edge." }, Log(new DuelStep.TreasureDrawn(Aria, 9) { Before = V(), After = drawn }));
        Assert.Equal(new[] { "Borin draws a treasure card." }, Log(new DuelStep.TreasureDrawn(Borin, null) { Before = V(), After = drawn }));
        Assert.Equal(new[] { "Aria puts the used cards back in the deck." }, Log(new DuelStep.Reshuffled(Aria) { Before = V(), After = V() }));
    }

    [Fact]
    public void Ticks_use_damage_heal_and_school_roles()
    {
        var v = V();
        var dmg = LogText.For(new DuelStep.OverTimeTicked(Borin, 35, false, "fire") { Before = v, After = v })[0];
        Assert.Equal("Borin takes 35 Fire damage over time.", dmg.ToString());
        Assert.Equal(new[]
        {
            ("Borin", LogRole.EnemyName), (" takes ", LogRole.Plain), ("35", LogRole.Damage), (" ", LogRole.Plain),
            ("Fire", LogRole.School), (" damage over time.", LogRole.Plain),
        }, Parts(dmg));

        var heal = LogText.For(new DuelStep.OverTimeTicked(Aria, 175, true, "") { Before = v, After = v })[0];
        Assert.Equal("Aria heals 175 over time.", heal.ToString());
        Assert.Equal(LogRole.Heal, heal.Parts[2].Role);
    }

    [Fact]
    public void A_stopped_spell_pips_and_a_prism()
    {
        var v = V();
        Assert.Equal(["Aria casts Flint Flick, and a dispel stops it. The pips are lost."],
            Log(new DuelStep.Cast(Aria, Flick, false, CastOutcome.Countered, Array.Empty<CastHit>(), 0) { Before = v, After = v }));
        // A wizard that has mana lost that as well.
        DuelView With(int mana) => v with { Wizards = v.Wizards.Select(w => w.Seat == Aria ? w with { Mana = mana, MaxMana = 34 } : w).ToArray() };
        Assert.Equal(["Aria casts Flint Flick, and a dispel stops it. The pips and the mana are lost."],
            Log(new DuelStep.Cast(Aria, Flick, false, CastOutcome.Countered, Array.Empty<CastHit>(), 0) { Before = With(20), After = With(19) }));

        CastHit Hit(Seat who, int damage = 0, params CombatantEffect[] lost) => new(who, damage, 0, 0, false, false, false, false, false, [], lost);
        var poorer = v with { Wizards = v.Wizards.Select(w => w.Seat == Borin ? w with { PlainPips = w.PlainPips - 1 } : w).ToArray() };
        var steal = Make("s", "Steal", "fire", 0, 1.0, TargetMode.SingleEnemy, new StealEffect(Hanging.Pip));
        Assert.Equal(["Aria casts Steal.", "Borin loses 1 pip."], Log(new DuelStep.Cast(Aria, steal, false, CastOutcome.Resolved, [Hit(Borin)], 0) { Before = v, After = poorer }));
        var give = Make("g", "Give", "fire", 0, 1.0, TargetMode.SelfOrAlly, new PipsEffect(2));
        var richer = v with { Wizards = v.Wizards.Select(w => w.Seat == Aria ? w with { PlainPips = w.PlainPips + 2 } : w).ToArray() };
        Assert.Equal(["Aria casts Give.", "Aria gets 2 pips."], Log(new DuelStep.Cast(Aria, give, false, CastOutcome.Resolved, [Hit(Aria)], 0) { Before = v, After = richer }));

        var prism = new CombatantEffect(CombatantEffectKind.Prism, 0, ["fire"], 0, 1) { To = "ice" };
        Assert.Equal("Borin takes 80 damage.", Log(new DuelStep.Cast(Aria, Flick, false, CastOutcome.Resolved, [Hit(Borin, 80, prism)], 0) { Before = v, After = v })[1]);
    }

    [Fact]
    public void A_fizzle_is_one_line()
    {
        var v = V();
        var step = new DuelStep.Cast(Aria, Flick, false, CastOutcome.Fizzled, Array.Empty<CastHit>(), 0) { Before = v, After = v };
        Assert.Equal(new[] { "Aria casts Flint Flick and it fizzles." }, Log(step));
    }

    [Fact]
    public void A_landed_attack_gives_the_cast_the_number_and_what_was_used_up()
    {
        var blade = Blade(0.35, "fire.flare-edge", "fire");
        var before = V(aria: new[] { blade });
        var after = V();
        var hit = new CastHit(Borin, 94, 0, 0, false, false, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());
        var step = new DuelStep.Cast(Aria, Flick, false, CastOutcome.Resolved, new[] { hit }, 0) { Before = before, After = after };

        var lines = LogText.For(step);
        Assert.Equal(new[]
        {
            "Aria casts Flint Flick.",
            "Borin takes 94 Fire damage.",
            "Aria loses +35% Fire dealt.",
        }, Texts(lines));
        Assert.Equal((LogRole.Spell, Flick), (lines[0].Parts[2].Role, lines[0].Parts[2].Card));          // the spell name, with its card
        Assert.Equal(("94", LogRole.Damage), (lines[1].Parts[2].Text, lines[1].Parts[2].Role));
        Assert.Equal(LogRole.EnemyName, lines[1].Parts[0].Role);

        // The duel log on the screen: only the spell and its damage (user, 2026-12-05).
        Assert.Equal(new[] { "Aria casts Flint Flick.", "Borin takes 94 Fire damage." }, Texts(LogText.Short(step)));
    }

    [Fact]
    public void The_short_log_leaves_out_pips_draws_and_discards()
    {
        var v = V();
        Assert.Empty(LogText.Short(new DuelStep.PipGained(Aria, false) { Before = v, After = v }));
        Assert.Empty(LogText.Short(new DuelStep.RoundStarted(3) { Before = v, After = v }));
        Assert.Empty(LogText.Short(new DuelStep.DuelStarted { Before = v, After = v }));
        Assert.Empty(LogText.Short(new DuelStep.CardsDrawn(Aria, null, 2) { Before = v, After = v }));
        Assert.Equal(new[] { "Borin is defeated." }, Texts(LogText.Short(new DuelStep.Defeated(Borin) { Before = v, After = v })));
    }

    [Fact]
    public void Crit_block_and_no_damage()
    {
        var v = V();
        CastHit H(int dmg, bool crit, bool blocked) =>
            new(Borin, dmg, 0, 0, crit, blocked, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());
        DuelStep.Cast C(CastHit hit) => new(Aria, Flick, false, CastOutcome.Resolved, new[] { hit }, 0) { Before = v, After = v };

        Assert.Equal("Borin takes 200 Fire damage, a critical hit.", Log(C(H(200, true, false)))[1]);
        Assert.Equal("Borin takes 100 Fire damage, critical blocked.", Log(C(H(100, false, true)))[1]);
        Assert.Equal("Borin takes no damage.", Log(C(H(0, false, false)))[1]);
    }

    [Fact]
    public void Heals_drains_and_extra_caster_healing()
    {
        var v = V();
        var heal = Make("life.mend", "Mend", "life", 1, 0.9, TargetMode.SelfOrAlly, new HealEffect(100));
        var healHit = new CastHit(Aria, 0, 100, 0, false, false, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());
        Assert.Equal(new[] { "Aria casts Mend.", "Aria heals 100." },
            Log(new DuelStep.Cast(Aria, heal, false, CastOutcome.Resolved, new[] { healHit }, 0) { Before = v, After = v }));

        var drain = Make("death.leech", "Marrow Leech", "death", 2, 0.85, TargetMode.SingleEnemy, new DamageEffect(160) { DrainPercent = 0.5 });
        var drainHit = new CastHit(Borin, 160, 0, 80, false, false, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());
        Assert.Equal(new[] { "Aria casts Marrow Leech.", "Borin takes 160 Death damage.", "Aria drains 80 health." },
            Log(new DuelStep.Cast(Aria, drain, false, CastOutcome.Resolved, new[] { drainHit }, 80) { Before = v, After = v }));

        // Control: healing beyond the drains (a heal in the spell's caster effects) is its own line.
        Assert.Equal(new[] { "Aria casts Marrow Leech.", "Borin takes 160 Death damage.", "Aria drains 80 health.", "Aria heals 20." },
            Log(new DuelStep.Cast(Aria, drain, false, CastOutcome.Resolved, new[] { drainHit }, 100) { Before = v, After = v }));
    }

    [Fact]
    public void Effects_gained_on_the_target_and_on_the_caster_once_each()
    {
        var dot = Fx(CombatantEffectKind.DamageOverTime, amount: 35, remaining: 3, schools: new[] { "fire" });
        var blade = Blade(0.35, "fire.flare-edge", "fire");
        var smolder = Make("fire.smolder", "Smolder", "fire", 1, 0.8, TargetMode.SingleEnemy, new DotEffect(35, 3));
        var hit = new CastHit(Borin, 0, 0, 0, false, false, false, false, false, new[] { dot }, Array.Empty<CombatantEffect>());
        var step = new DuelStep.Cast(Aria, smolder, false, CastOutcome.Resolved, new[] { hit }, 0)
        { Before = V(), After = V(borin: new[] { dot }) };
        Assert.Equal(new[] { "Aria casts Smolder.", "Borin gains Burn 35, 3 rounds." }, Log(step));

        // A blade on yourself: the hit for the caster lists it as gained AND the views differ; it must appear once.
        var selfHit = new CastHit(Aria, 0, 0, 0, false, false, false, false, false, new[] { blade }, Array.Empty<CombatantEffect>());
        var self = new DuelStep.Cast(Aria, FlareEdge, false, CastOutcome.Resolved, new[] { selfHit }, 0)
        { Before = V(), After = V(aria: new[] { blade }) };
        Assert.Equal(new[] { "Aria casts Flare Edge.", "Aria gains +35% Fire dealt." }, Log(self));

        // A treasure card says so.
        var treasure = self with { IsTreasure = true };
        Assert.Equal("Aria casts Flare Edge (treasure).", Log(treasure)[0]);
    }

    [Fact]
    public void Control_effects_that_did_not_change_are_not_reported()
    {
        // The caster holds a blade before and after (a distinct but equal-by-content array each time): no gain, no loss.
        var step = new DuelStep.Cast(Aria, Flick, false, CastOutcome.Resolved, Array.Empty<CastHit>(), 0)
        {
            Before = V(aria: new[] { Blade(0.35, "x", "ice") }),
            After = V(aria: new[] { Blade(0.35, "x", "ice") }),
        };
        Assert.Equal(new[] { "Aria casts Flint Flick." }, Log(step));
    }

    [Fact]
    public void Passes_say_why()
    {
        var v = V();
        string One(PassReason r) => Log(new DuelStep.Passed(Borin, r) { Before = v, After = v })[0];
        Assert.Equal("Borin passes.", One(PassReason.ChoseTo));
        Assert.Equal("Borin passes: no cards in hand.", One(PassReason.NoCards));
        Assert.Equal("Borin is stunned and loses the turn.", One(PassReason.Stunned));
        Assert.Equal("Borin passes: the target is gone.", One(PassReason.TargetUnavailable));
        Assert.Equal("Borin passes: the card is not in hand.", One(PassReason.NotInHand));
        Assert.Equal("Borin passes: it was down when the round was planned.", One(PassReason.NothingPlanned));
    }

    [Fact]
    public void Running_out_of_cards_is_said_in_the_full_log_and_the_short_one_just_before_the_knockout()
    {
        var v = V();
        Assert.Equal(new[] { "Borin has run out of cards." }, Log(new DuelStep.OutOfCards(Borin) { Before = v, After = v }));
        Assert.Equal(new[] { "Borin has run out of cards." }, Texts(LogText.Short(new DuelStep.OutOfCards(Borin) { Before = v, After = v })));
        // Control: a step the short log leaves out stays out, so the line above is there because of the rule and not by default. (A plain pass used to be this control;
        // since P1 note 11 the short log says passes too: PassLogTests.)
        Assert.Empty(LogText.Short(new DuelStep.PipGained(Borin, false) { Before = v, After = v }));
    }

    [Fact]
    public void Stun_block_defeat_revive_aura_and_prompt()
    {
        var v = V();
        Assert.Equal(new[] { "Borin's stun block stops a stun." }, Log(new DuelStep.StunBlocked(Borin) { Before = v, After = v }));
        Assert.Equal(new[] { "Borin is defeated." }, Log(new DuelStep.Defeated(Borin) { Before = v, After = v }));
        Assert.Equal(new[] { "Aria is back in the duel." }, Log(new DuelStep.Revived(Aria) { Before = v, After = v }));
        Assert.Equal(new[] { "Aria's aura ends." }, Log(new DuelStep.AuraEnded(Aria) { Before = v, After = v }));
        Assert.Equal(new[] { "Your turn." }, Log(new DuelStep.ChoosePrompt { Before = v, After = v }));
    }

    [Fact]
    public void Duel_over_lines()
    {
        var v = V();
        string One(int? winner, int rounds, bool fled) => Log(new DuelStep.DuelOver(winner, rounds, fled) { Before = v, After = v })[0];
        Assert.Equal("Your side wins after 7 rounds.", One(0, 7, false));
        Assert.Equal("The other side wins after 1 round.", One(1, 1, false));
        Assert.Equal("The duel is a draw after 100 rounds.", One(null, 100, false));
        Assert.Equal("You fled the duel.", One(1, 4, true));
    }

    [Fact]
    public void A_wizard_not_in_either_view_still_gets_a_line()
    {
        var v = V();
        var line = Log(new DuelStep.PipGained(new Seat(1, 3), false) { Before = v, After = v })[0];
        Assert.Equal("A wizard gains a pip.", line);
    }

    [Fact]
    public void Same_step_gives_the_same_lines()
    {
        var before = V(aria: new[] { Blade(0.35, "fire.flare-edge", "fire") });
        var hit = new CastHit(Borin, 94, 0, 0, false, false, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());
        var step = new DuelStep.Cast(Aria, Flick, false, CastOutcome.Resolved, new[] { hit }, 0) { Before = before, After = V() };
        Assert.Equal(Log(step), Log(step));
    }
}
