using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Hand-worked: every expected string below is a line (or a close relative) of docs/cards-preview.html.</summary>
public class CardTextTests
{
    private static string[] Lines(Spell s) => CardText.For(s).Lines.Select(l => l.Text).ToArray();

    [Fact]
    public void Blade_on_self_or_ally()
    {
        var s = Make("fire.flare-edge", "Flare Edge", "fire", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.35, new[] { "fire" }));
        var info = CardText.For(s);
        Assert.Equal("Flare Edge", info.Title);
        Assert.Equal("Blade on you or a teammate", info.Kind);
        Assert.Equal(IconKind.Blade, info.KindIcon);
        Assert.Equal(new[] { "+35% to the next Fire hit" }, Lines(s));
        Assert.Equal("100% accuracy", info.Accuracy);
        Assert.Equal("PvP at any level", info.Where);
        Assert.Equal(0, info.PipCost);
    }

    [Fact]
    public void Shield_trap_and_universal_blade_wording()
    {
        var shield = Make("a", "Hearthguard", "fire", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.8, new[] { "fire" }));
        shield = shield with { PvPLevel = 10 };
        Assert.Equal(new[] { $"{Minus}80% to the next Fire hit taken" }, Lines(shield));
        Assert.Equal("Shield on you or a teammate", CardText.For(shield).Kind);
        Assert.Equal("PvP from level 10", CardText.For(shield).Where);

        var trap = Make("b", "Kindled Snare", "fire", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.4, new[] { "fire" }));
        Assert.Equal("Trap on one enemy", CardText.For(trap).Kind);
        Assert.Equal(new[] { "+40% to the next Fire hit they take" }, Lines(trap));

        var even = Make("c", "Even Edge", "balance", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.25));
        Assert.Equal(new[] { "+25% to the next hit" }, Lines(even));

        var team = Make("d", "Tidewall", "ice", 1, 1.0, TargetMode.AllAllies, new ShieldEffect(0.45));
        Assert.Equal("Shield on your whole team", CardText.For(team).Kind);
        Assert.Equal(new[] { $"{Minus}45% to the next hit taken" }, Lines(team));
    }

    [Fact]
    public void Weakness_on_an_enemy_says_what_they_make()
    {
        var s = Make("e", "Sapping Mist", "ice", 0, 1.0, TargetMode.SingleEnemy, new WeaknessEffect(0.35, new[] { "ice" }));
        var info = CardText.For(s);
        Assert.Equal("Weakness on one enemy", info.Kind);
        Assert.Equal(new[] { $"{Minus}35% to the next Ice hit they make" }, Lines(s));
        Assert.Equal(IconKind.Weakness, info.Lines[0].Icon);
        Assert.Equal(-0.35, info.Lines[0].Percent);
    }

    [Fact]
    public void Prisms_absorbs_dispels_and_what_is_handed_on()
    {
        Spell At(params SpellEffect[] effects) => Make("x", "X", "fire", 1, 1.0, TargetMode.SingleEnemy, effects);
        Spell On(params SpellEffect[] effects) => Make("x", "X", "fire", 1, 1.0, TargetMode.SelfOrAlly, effects);
        foreach (var (spell, kind, line) in new[]
                 {
                     (At(new PrismEffect("fire", "ice")), "Prism on one enemy", "Turns the next Fire hit they take into Ice"),
                     (On(new PrismEffect("fire", Spell.RandomSchool, IsCharm: true)), "Prism on you or a teammate", "Turns the next Fire hit you cast into a random school"),
                     (On(new AbsorbEffect(400)), "Absorb on you or a teammate", "Absorbs the next 400 damage"),
                     (At(new CounterEffect("ice")), "Dispel on one enemy", "Stops their next Ice spell. Its pips are lost"),
                     (At(new CounterEffect("ice"), new CounterEffect("myth"), new CounterEffect("storm")), "Dispel on one enemy", "Stops their next spell of each: Ice, Myth, and Storm. Its pips are lost"),
                     (At(new DetonateEffect()), "Detonation on one enemy", "Sets off the newest damage over time: what is left of it hits at once"),
                     (At(new StealEffect(Hanging.Ward)), "Steal on one enemy", "Steals a shield"),
                     (At(new StealEffect(Hanging.Pip, 2)), "Steal on one enemy", "Steals 2 pips"),
                     (At(new PushEffect(Hanging.Charm)), "Removal on one enemy", "Hands them your newest weakness"),
                     (At(new PushEffect(Hanging.Ward, 2)), "Removal on one enemy", "Hands them your newest 2 traps"),
                     (On(new CleanseEffect(Hanging.OverTime)), "Removal on you or a teammate", "Removes damage over time"),
                     (On(new CleanseEffect(Hanging.Ward)), "Removal on you or a teammate", "Removes a trap"),
                     (On(new ShortenEffect()), "Removal on you or a teammate", "Damage over time ends 1 round earlier"),
                     (On(new PipsEffect(2)), "Pips on you or a teammate", "Gives 2 pips"),
                     (At(new PipsEffect(-1)), "Pips on one enemy", "Destroys 1 pip"),
                     (At(DotEffect.After(300, 5)), "Attack on one enemy", "300 damage after 5 rounds, all at once"),
                     (At(new DamageEffect(200) { School = Spell.RandomSchool }), "Attack on one enemy", "200 damage of a random school"),
                     (At(new DamageEffect(200) { School = "ice", Or = [new DamageEffect(300, 350) { School = "storm" }] }), "Attack on one enemy", $"One of these: 200 Ice or 300{EnDash}350 Storm damage"),
                 })
        {
            Assert.Equal(kind, CardText.For(spell).Kind);
            Assert.Equal([line], Lines(spell));
        }
        Assert.Equal(["Hits you first for 250 damage", "600 damage"], Lines(At(new DamageEffect(600)) with { SelfHits = [new DamageEffect(250)] }));
    }

    [Fact]
    public void An_X_card_says_so_and_counts_per_pip()
    {
        var s = Make("x", "X", "fire", 1, 1.0, TargetMode.SingleEnemy, new DamageEffect(80, 90)) with { IsX = true };
        var info = CardText.For(s);
        Assert.Equal(("X", "takes all your pips", $"80{EnDash}90 damage for each pip"), (info.Cost, info.CostWords, info.Lines[0].Text));
        Assert.Equal(["+10% to the next hit for each pip"], Lines(Make("y", "Y", "fire", 1, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.1)) with { IsX = true }));
        var cast = CardText.For(s.ForPips(5));                         // what the circle shows when it is cast with 5
        Assert.Equal(("5", "costs 5 pips", $"400{EnDash}450 damage"), (cast.Cost, cast.CostWords, cast.Lines[0].Text));
    }

    [Fact]
    public void Aura_on_self_and_on_an_enemy()
    {
        var mine = Make("f", "War Fervor", "fire", 0, 1.0, TargetMode.Self, new AuraEffect(0, -0.2, 4));
        Assert.Equal("Aura on yourself", CardText.For(mine).Kind);
        Assert.Equal(new[] { $"{Minus}20% damage taken for 4 rounds" }, Lines(mine));

        var theirs = Make("g", "Smothering Air", "storm", 0, 1.0, TargetMode.SingleEnemy, new AuraEffect(0, 0.2, 4));
        Assert.Equal("Aura on one enemy", CardText.For(theirs).Kind);
        Assert.Equal(new[] { "+20% damage taken for 4 rounds" }, Lines(theirs));

        var both = Make("h", "Mixed", "fire", 0, 1.0, TargetMode.Self, new AuraEffect(0.1, -0.2, 1));
        Assert.Equal(new[] { $"+10% damage dealt, {Minus}20% damage taken for 1 round" }, Lines(both));
    }

    [Fact]
    public void Attack_range_fixed_and_over_time()
    {
        var range = Attack("x", "Flint Flick", "fire", 1, 65, 105, 0.8);
        var info = CardText.For(range);
        Assert.Equal("Attack on one enemy", info.Kind);
        Assert.Equal(new[] { $"65{Dash}105 damage" }, Lines(range));
        Assert.Equal("80% accuracy", info.Accuracy);
        Assert.Equal(80, info.AccuracyPercent);

        var fixedHit = Make("y", "Cinder", "fire", 3, 0.75, TargetMode.SingleEnemy, new DamageEffect(100));
        Assert.Equal(new[] { "100 damage" }, Lines(fixedHit));

        var dot = Make("z", "Smolder", "fire", 1, 0.8, TargetMode.SingleEnemy, new DotEffect(35, 3));
        Assert.Equal(new[] { "105 damage over 3 rounds (35 each)" }, Lines(dot));

        var both = Make("w", "Scorch Lance", "fire", 2, 0.75, TargetMode.SingleEnemy, new DamageEffect(100), new DotEffect(70, 3));
        Assert.Equal(new[] { "100 damage", "210 damage over 3 rounds (70 each)" }, Lines(both));
    }

    [Fact]
    public void Attack_on_every_enemy_and_not_allowed_in_pvp()
    {
        var s = Attack("v", "Wildfire Sweep", "fire", 4, 250, 290, 0.8, TargetMode.AllEnemies) with { AllowedInPvP = false };
        var info = CardText.For(s);
        Assert.Equal("Attack on every enemy", info.Kind);
        Assert.Equal("Not allowed in PvP", info.Where);
        Assert.True(info.AllowedInPvE);
        Assert.False(info.AllowedInPvP);
    }

    [Fact]
    public void Where_covers_pve_only_cards_too()
    {
        var s = Attack("v", "X", "fire", 1, 1, 1) with { AllowedInPvE = false, PvPLevel = 30 };
        Assert.Equal("PvP only, from level 30", CardText.For(s).Where);
        var none = Attack("v", "X", "fire", 1, 1, 1) with { AllowedInPvE = false, AllowedInPvP = false };
        Assert.Equal("Not allowed in duels", CardText.For(none).Where);
    }

    [Fact]
    public void Heals_now_and_over_time()
    {
        var heal = Make("h1", "Mending Draught", "life", 3, 0.85, TargetMode.SelfOrAlly, new HealEffect(700));
        Assert.Equal("Heal on you or a teammate", CardText.For(heal).Kind);
        Assert.Equal(new[] { "Heals 700" }, Lines(heal));

        var team = Make("h2", "Tonic Surge", "life", 3, 0.9, TargetMode.AllAllies, new HealEffect(55), new HotEffect(175, 3));
        Assert.Equal("Heal on your whole team", CardText.For(team).Kind);
        Assert.Equal(new[] { "Heals 55", "Heals 525 over 3 rounds (175 each)" }, Lines(team));
    }

    [Fact]
    public void Two_school_wards_are_one_line_with_both_schools()
    {
        var s = Make("ice.restoring-veil", "Restoring Veil", "ice", 0, 1.0, TargetMode.SelfOrAlly,
            new ShieldEffect(0.7, new[] { "fire" }), new ShieldEffect(0.7, new[] { "storm" }));
        var info = CardText.For(s);
        Assert.Equal(new[] { $"{Minus}70% shields: one each for Fire and Storm" }, Lines(s));
        Assert.Equal(2, info.Lines[0].Count);
        Assert.Equal(new[] { "fire", "storm" }, info.Lines[0].Schools);
        Assert.Equal(-0.7, info.Lines[0].Percent);
        Assert.Equal(IconKind.Shield, info.Lines[0].Icon);
    }

    [Fact]
    public void Same_school_wards_merge_to_a_count_not_a_repeated_list()
    {
        // The bug: three Fire traps used to read "one each for Fire, Fire, and Fire". Now one clean count.
        var traps = Make("fire.caldera", "Caldera Snares", "fire", 2, 1.0, TargetMode.SingleEnemy,
            new TrapEffect(0.4, new[] { "fire" }), new TrapEffect(0.4, new[] { "fire" }), new TrapEffect(0.4, new[] { "fire" }));
        Assert.Equal(new[] { "3 traps of +40% for Fire hits" }, Lines(traps));
        Assert.Equal(3, CardText.For(traps).Lines[0].Count);

        var weaks = Make("ice.chill", "Twin Chill", "ice", 1, 1.0, TargetMode.SingleEnemy,
            new WeaknessEffect(0.25, new[] { "ice" }), new WeaknessEffect(0.25, new[] { "ice" }));
        Assert.Equal(new[] { $"2 weaknesses of {Minus}25% for Ice hits" }, Lines(weaks));
    }

    [Fact]
    public void Three_school_blades_use_a_serial_comma()
    {
        var s = Make("balance.triune-edge", "Triune Edge", "balance", 1, 1.0, TargetMode.SelfOrAlly,
            new BladeEffect(0.35, new[] { "fire" }), new BladeEffect(0.35, new[] { "ice" }), new BladeEffect(0.35, new[] { "storm" }));
        Assert.Equal(new[] { "+35% blades: one each for Fire, Ice, and Storm" }, Lines(s));
        Assert.Equal(3, CardText.For(s).Lines[0].Count);
    }

    [Fact]
    public void Control_wards_that_differ_are_not_merged()
    {
        // Same school, different percent: two separate lines, because they are two different wards.
        var s = Make("m", "Mixed Wall", "ice", 0, 1.0, TargetMode.SelfOrAlly,
            new ShieldEffect(0.7, new[] { "fire" }), new ShieldEffect(0.5, new[] { "storm" }));
        Assert.Equal(new[]
        {
            $"{Minus}70% to the next Fire hit taken",
            $"{Minus}50% to the next Storm hit taken",
        }, Lines(s));

        // One effect that names three schools is ONE charm that works once for any of them: not "one each".
        var one = Make("n", "One For Three", "balance", 1, 1.0, TargetMode.SelfOrAlly,
            new BladeEffect(0.35, new[] { "fire", "ice", "storm" }));
        Assert.Equal(new[] { "+35% to the next Fire, Ice, or Storm hit" }, Lines(one));
        Assert.Equal(1, CardText.For(one).Lines[0].Count);
    }

    [Fact]
    public void Stun_and_removal_and_reshuffle()
    {
        var stun = Make("s", "Still Air", "storm", 0, 0.7, TargetMode.SingleEnemy, new StunEffect());
        Assert.Equal("Stun on one enemy", CardText.For(stun).Kind);
        Assert.Equal(new[] { "Stuns for 1 round and leaves a stun block" }, Lines(stun));

        var ward = Make("r", "Ward Breach", "myth", 0, 1.0, TargetMode.SingleEnemy, new DispelEffect(DispelKind.Ward));
        Assert.Equal("Removal on one enemy", CardText.For(ward).Kind);
        Assert.Equal(new[] { "Removes a shield" }, Lines(ward));

        var charms = Make("r2", "Charm Break", "myth", 0, 1.0, TargetMode.SingleEnemy,
            new DispelEffect(DispelKind.Charm), new DispelEffect(DispelKind.Charm));
        Assert.Equal(new[] { "Removes 2 blades" }, Lines(charms));
        Assert.Equal(2, CardText.For(charms).Lines[0].Count);

        var reshuffle = Make("balance.tally-reset", "Tally Reset", "balance", 4, 1.0, TargetMode.Self, new ReshuffleEffect()) with
        {
            MaxCopies = 1,
            PvPLevel = 20,
        };
        var info = CardText.For(reshuffle);
        Assert.Equal("Reshuffle on yourself", info.Kind);
        Assert.Equal(new[] { "Puts your used and discarded cards back in your deck. Each copy works once per duel" }, Lines(reshuffle));
        Assert.Equal("One per deck", info.CopyLimit);
        Assert.Equal(1, info.MaxCopies);
    }

    [Fact]
    public void Control_no_copy_limit_means_no_one_per_deck_text()
    {
        var s = Attack("x", "Plain", "fire", 1, 1, 1);
        Assert.Null(CardText.For(s).CopyLimit);
        Assert.Equal("At most 2 per deck", CardText.For(s with { MaxCopies = 2 }).CopyLimit);
    }

    [Fact]
    public void Treasure_flag_is_carried()
    {
        var s = Attack("x", "Plain", "fire", 1, 1, 1);
        Assert.False(CardText.For(s).IsTreasure);
        Assert.Null(CardText.For(s).TreasureLabel);
        var t = CardText.For(s, isTreasure: true);
        Assert.True(t.IsTreasure);
        Assert.Equal("Treasure card", t.TreasureLabel);
    }

    [Fact]
    public void Drain_and_caster_effects()
    {
        var drain = Make("d", "Marrow Leech", "death", 2, 0.85, TargetMode.SingleEnemy, new DamageEffect(160) { DrainPercent = 0.5 });
        Assert.Equal(new[] { "160 damage, heals you for 50% of it" }, Lines(drain));

        var golem = new Spell("g", "Kiln Sentinel", "fire", 4, 0.75, TargetMode.SingleEnemy,
            new SpellEffect[] { new DamageEffect(275, 375) })
        {
            CasterEffects = new SpellEffect[]
            {
                new ShieldEffect(0.7, new[] { "storm" }), new ShieldEffect(0.7, new[] { "ice" }),
            },
        };
        var info = CardText.For(golem);
        Assert.Equal(new[]
        {
            $"275{Dash}375 damage",
            $"Then on you: {Minus}70% shields: one each for Storm and Ice",
        }, Lines(golem));
        Assert.False(info.Lines[0].OnCaster);
        Assert.True(info.Lines[1].OnCaster);
    }

    [Fact]
    public void Trap_and_weakness_put_on_the_caster_say_you()
    {
        var s = new Spell("t", "False Epitaph", "death", 1, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new TrapEffect(0.7) })
        {
            CasterEffects = new SpellEffect[] { new TrapEffect(0.3) },
        };
        Assert.Equal(new[] { "+70% to the next hit they take", "Then on you: +30% to the next hit you take" }, Lines(s));
    }

    /// <summary>One real card for every kind of line that came with version 0.6, as it reads on the card.</summary>
    [Theory]
    [InlineData("balance.three-headed-argument", "Attack on one enemy", "230 Fire damage", "230 Ice damage", "230 Storm damage")]
    [InlineData("fire.heat-wave", "Global for everyone", "For everyone: +25% Fire damage dealt, until another global")]
    [InlineData("life.quiet-garden", "Global for everyone", "For everyone: +35% healing done, until another global")]
    [InlineData("life.night-light", "Charm on you or a teammate", "+35% to the next heal")]
    [InlineData("death.sniffly-heart", "Charm on one enemy", "−65% to the next heal they cast")]
    [InlineData("balance.bucket-on-the-head", "Charm on one enemy", "−45% accuracy for the next spell they cast")]
    [InlineData("balance.triad-skewer", "Charm on you or a teammate", "+20% armor pierce charms: one each for Ice, Storm, and Fire")]
    [InlineData("ice.padded-helmet", "Stun block on you or a teammate", "Stops the next 2 stuns")]
    [InlineData("myth.bad-hair-day", "Attack on one enemy", "700 damage", "Stuns for 2 rounds and leaves a stun block")]
    [InlineData("myth.opera-high-note", "Removal on one enemy", "Removes all shields")]
    [InlineData("star.allergic-reaction", "Aura on one enemy", "−50% healing received for 4 rounds")]
    [InlineData("fire.greasy-beetle", "Attack on one enemy", "170 damage", "3 traps of +30% for Fire damage over time")]
    [InlineData("life.butterfly-effect", "Attack on every enemy", "75 damage", "270 damage over 3 rounds (90 each)", "Your whole team: heals 75", "and 270 over 3 rounds (90 each)")]
    [InlineData("life.nurse-hippos-hug", "Heal on you or a teammate", "Heals 185", "Heals 3 × 720 over 5 rounds (144 each)")]
    [InlineData("death.grumpy-trilobite", "Attack on one enemy", "710–810 damage", "Every enemy: 260 damage over 3 rounds (about 87 each)")]
    public void The_new_kinds_of_line(string id, string kind, params string[] lines)
    {
        var spell = SampleContent.StarterPack.Spell(id);
        Assert.Equal(kind, CardText.For(spell).Kind);
        Assert.Equal(lines, Lines(spell));
    }

    [Fact]
    public void Structured_parts_for_the_3d_cards()
    {
        var s = Make("p", "Scorch Lance", "fire", 2, 0.75, TargetMode.SingleEnemy, new DamageEffect(65, 105), new DotEffect(70, 3));
        var lines = CardText.For(s).Lines;

        Assert.Equal(IconKind.Damage, lines[0].Icon);
        Assert.Equal(65, lines[0].Amount);
        Assert.Equal(105, lines[0].AmountMax);
        Assert.Equal(new[] { "fire" }, lines[0].Schools);
        Assert.Null(lines[0].Rounds);

        Assert.Equal(IconKind.DamageOverTime, lines[1].Icon);
        Assert.Equal(70, lines[1].Amount);
        Assert.Equal(3, lines[1].Rounds);
        Assert.Equal(new[] { "fire" }, lines[1].Schools);
    }

    [Fact]
    public void Same_spell_gives_the_same_text()
    {
        var s = Attack("x", "Flint Flick", "fire", 1, 65, 105);
        var a = CardText.For(s);
        var b = CardText.For(s);
        Assert.Equal(a.Kind, b.Kind);
        Assert.Equal(a.Lines.Select(l => l.Text), b.Lines.Select(l => l.Text));
    }

    [Fact]
    public void Every_card_in_the_starter_pack_has_text()
    {
        // Control for the whole set: no card throws, and every card says something for each of its effects.
        foreach (var spell in SampleContent.StarterPack.Spells)
        {
            var info = CardText.For(spell);
            Assert.False(string.IsNullOrWhiteSpace(info.Kind), spell.Id);
            Assert.NotEmpty(info.Lines);
            Assert.All(info.Lines, l => Assert.False(string.IsNullOrWhiteSpace(l.Text), spell.Id));
            Assert.Equal($"{(int)Math.Round(spell.Accuracy * 100)}% accuracy", info.Accuracy);
            // No Wizard101 words on screen.
            Assert.DoesNotContain("Wizard101", string.Join(" ", info.Lines.Select(l => l.Text)) + info.Title);
        }
    }
}
