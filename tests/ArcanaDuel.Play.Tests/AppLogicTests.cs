using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Unit tests for the 2D app's WPF-free logic (timing, layout, view-model mapping), run without a WPF window.</summary>
public class AppLogicTests
{
    // ---- step timing ----

    private static DuelStep Cast() =>
        new DuelStep.Cast(new Seat(0, 0), Attack("f", "F", "fire", 1, 10, 20), false, CastOutcome.Resolved,
            Array.Empty<CastHit>(), 0) { Before = OneVsOne(), After = OneVsOne() };

    private static DuelStep Pip() =>
        new DuelStep.PipGained(new Seat(0, 0), true) { Before = OneVsOne(), After = OneVsOne() };

    [Fact]
    public void Timing_normal_matches_the_spec()
    {
        Assert.Equal(2904, StepTiming.Duration(Cast(), PlaySpeed.Normal).TotalMilliseconds, 3);      // 2200 until 0.8.2, then 3300, a bit faster since 2026-12-25
        Assert.Equal(220, StepTiming.Duration(Pip(), PlaySpeed.Normal).TotalMilliseconds, 3);
        Assert.Equal(220, StepTiming.Duration(new DuelStep.PipReturned(new Seat(0, 0)) { Before = OneVsOne(), After = OneVsOne() }, PlaySpeed.Normal).TotalMilliseconds, 3);
    }

    [Fact]
    public void Timing_fast_is_a_third_a_cast_two_and_a_half_and_instant_is_zero()
    {
        Assert.Equal(3300.0 / 2.5, StepTiming.Duration(Cast(), PlaySpeed.Fast).TotalMilliseconds, 3);
        Assert.Equal(250.0 / 3.0, StepTiming.Duration(Pip(), PlaySpeed.Fast).TotalMilliseconds, 3);
        Assert.Equal(TimeSpan.Zero, StepTiming.Duration(Cast(), PlaySpeed.Instant));
    }

    [Theory]
    [InlineData(PlaySpeed.Normal)]
    [InlineData(PlaySpeed.Fast)]
    [InlineData(PlaySpeed.Instant)]
    public void The_end_of_a_duel_stays_so_the_last_hit_can_be_seen(PlaySpeed speed)
    {
        var over = new DuelStep.DuelOver(0, 3, false) { Before = OneVsOne(), After = OneVsOne() };
        Assert.Equal(1500, StepTiming.Duration(over, speed).TotalMilliseconds);
    }

    /// <summary>A boss's words stay long enough to read (playtest of 0.8.4.4; they stood 2.2 s at every speed): 2 s and 0.3 s a word, 5 to 10 s at Normal, two thirds of
    /// that at Fast. The step's own dwell is as it was: the screen only listens, the duel is not held up.</summary>
    [Fact]
    public void A_bosss_words_stay_long_enough_to_read_and_the_duel_is_not_held_up()
    {
        static double Ms(string words, PlaySpeed speed) => StepTiming.MessageTime(words, speed).TotalMilliseconds;
        Assert.Equal(5000, Ms("Cheat!", PlaySpeed.Normal));
        Assert.Equal(5000, Ms("one two three four five six seven eight nine ten", PlaySpeed.Normal));      // 10 words: 5 s
        Assert.Equal(8000, Ms("a b c d e f g h i j k l m n o p q r s t", PlaySpeed.Normal));              // 20 words: 8 s
        Assert.Equal(10000, Ms(string.Join(' ', Enumerable.Repeat("word", 40)), PlaySpeed.Normal));
        Assert.Equal(8000 * 2 / 3.0, Ms("a b c d e f g h i j k l m n o p q r s t", PlaySpeed.Fast), 3);
        Assert.Equal(0, Ms("Cheat!", PlaySpeed.Instant));                                                  // Instant shows none, as before
        var says = new DuelStep.BossSays(new Seat(1, 0), "Here it comes.") { Before = OneVsOne(), After = OneVsOne() };
        Assert.Equal(1584, StepTiming.Duration(says, PlaySpeed.Normal).TotalMilliseconds, 3);
        Assert.Equal(600, StepTiming.Duration(says, PlaySpeed.Fast).TotalMilliseconds, 3);
    }

    /// <summary>Where a boss's words go: at their place when it is free, else under or over the ones still there, always inside the circle.</summary>
    [Fact]
    public void A_message_goes_beside_the_ones_still_there_and_stays_inside()
    {
        var taken = new List<(double X, double Y, double W, double H)>();
        (double X, double Y) Put(double x, double y)
        {
            var at = MessagePlace.Of(x, y, 400, 70, 800, 300, taken);
            taken.Add((at.X, at.Y, 400, 70));
            return at;
        }
        Assert.Equal((200.0, 100.0), Put(200, 100));
        Assert.Equal((200.0, 173.0), Put(200, 100));      // under the first
        Assert.Equal((200.0, 27.0), Put(200, 100));       // no room under the second: over the first
        foreach (var (x, y) in new[] { (-50.0, -20.0), (700.0, 290.0) })
        {
            var at = MessagePlace.Of(x, y, 400, 70, 800, 300, Array.Empty<(double, double, double, double)>());
            Assert.True(at.X >= 4 && at.X + 400 <= 796 && at.Y >= 4 && at.Y + 70 <= 296, at.ToString());
        }
    }

    [Fact]
    public void The_opening_takes_no_time()
    {
        var a = new StepAnimator { Speed = PlaySpeed.Normal };
        Assert.True(StepTiming.IsOpening(Pip()));
        Assert.False(StepTiming.IsOpening(Cast()));
        a.Begin(Pip(), quick: true);
        Assert.True(a.IsDone);
    }

    [Fact]
    public void Putting_an_enchant_on_a_card_takes_as_long_as_drawing_one() =>
        Assert.Equal(220, StepTiming.Duration(new DuelStep.CardEnchanted(new Seat(0, 0), 1, 2) { Before = OneVsOne(), After = OneVsOne() }, PlaySpeed.Normal).TotalMilliseconds, 3);

    [Fact]
    public void A_spell_that_comes_next_turn_stands_first_on_its_wizard()
    {
        var wizard = OneVsOne().Player with
        {
            Waiting = new[] { Attack("f", "Slow Cooker", "fire", 1, 10, 20) with { Delay = Delay.After } },
            Effects = new[] { new CombatantEffect(CombatantEffectKind.Hidden, 0, Array.Empty<string>(), 0, 1) { Cloaked = true } },
        };
        var chips = DisplayModels.Chrome(wizard, 1).Effects;
        Assert.Equal(new[] { "Next: Slow Cooker", "Hidden" }, chips.Select(c => c.Label));
        Assert.Equal("Slow Cooker is paid for. It comes on the next turn of this wizard, after the card of that turn.", chips[0].Sentence);
        Assert.Equal((IconKind.Waiting, Palette.SchoolColour("fire")), (chips[0].Icon, chips[0].ColourHex));
    }

    [Fact]
    public void The_same_effects_are_counted_once()
    {
        var blade = new EffectChip("+35% Ice dealt", "Their next Ice hit does 35% more.", IconKind.Blade, "#9fd6ff", true, false);
        var trap = new EffectChip("+30% Ice taken", "The next Ice hit on them does 30% more.", IconKind.Trap, "#9fd6ff", false, true);
        var groups = DisplayModels.Grouped(new[] { blade, trap, blade, blade });
        Assert.Equal(new[] { "+35% Ice dealt, x3", "+30% Ice taken" }, groups.Select(g => DisplayModels.Counted(g.Chip, g.Count)));
    }

    [Fact]
    public void Prompt_has_no_dwell_time()
    {
        var prompt = new DuelStep.ChoosePrompt { Before = OneVsOne(), After = OneVsOne() };
        Assert.Equal(TimeSpan.Zero, StepTiming.Duration(prompt, PlaySpeed.Normal));
    }

    [Fact]
    public void Animator_counts_down_then_is_done()
    {
        var a = new StepAnimator { Speed = PlaySpeed.Normal };
        a.Begin(Cast());
        Assert.False(a.Advance(1452));
        Assert.Equal(0.5, a.Progress, 2);
        Assert.True(a.Advance(1700));
        Assert.True(a.IsDone);
    }

    [Fact]
    public void Animator_skip_finishes_at_once()
    {
        var a = new StepAnimator { Speed = PlaySpeed.Normal };
        a.Begin(Cast());
        a.Skip();
        Assert.True(a.IsDone);
        Assert.Equal(1.0, a.Progress, 5);
    }

    [Fact]
    public void Animator_instant_is_done_immediately()
    {
        var a = new StepAnimator { Speed = PlaySpeed.Instant };
        a.Begin(Cast());
        Assert.True(a.IsDone);
    }

    // ---- circle layout ----

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Layout_mirrors_the_two_sides_through_the_centre(int n)
    {
        for (int pos = 0; pos < n; pos++)
        {
            var mine = CircleLayout.Of(new Seat(0, pos), n);
            var theirs = CircleLayout.Of(new Seat(1, pos), n);
            Assert.InRange(mine.X, 0.0, 1.0);
            Assert.InRange(mine.Y, 0.0, 1.0);
            // The opponent's matching place is the point reflection of the player's through the ring centre.
            Assert.Equal(2 * CircleLayout.CentreX - mine.X, theirs.X, 6);
            Assert.Equal(2 * CircleLayout.CentreY - mine.Y, theirs.Y, 6);
            Assert.Equal(pos + 1, mine.Mark);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Layout_puts_place_one_at_the_bottom_and_fans_up_the_left(int n)
    {
        var first = CircleLayout.Of(new Seat(0, 0), n);
        // Place 1 sits low and near the middle (a little left of centre).
        Assert.True(first.Y > CircleLayout.CentreY, "place 1 sits below centre (nearest the player)");
        Assert.True(Math.Abs(first.X - CircleLayout.CentreX) < 0.25, "place 1 is near the middle");

        // Every one of the side's discs is in a distinct spot, and place 1 is the nearest (largest depth).
        var spots = Enumerable.Range(0, n).Select(p => CircleLayout.Of(new Seat(0, p), n)).ToArray();
        for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
            {
                double dist = Math.Abs(spots[a].X - spots[b].X) + Math.Abs(spots[a].Y - spots[b].Y);
                Assert.True(dist > 0.08, $"places {a + 1} and {b + 1} must not overlap");
            }
        Assert.All(spots, s => Assert.True(s.Depth <= first.Depth + 1e-9, "place 1 is the nearest to the front"));

        // With a full side, place 3 (left) is the furthest left.
        if (n >= 3)
        {
            double leftmost = spots.Min(s => s.X);
            Assert.Equal(leftmost, spots[2].X, 6);
        }
    }

    [Fact]
    public void Layout_all_lists_both_teams_in_order()
    {
        var all = CircleLayout.All(3);
        Assert.Equal(6, all.Count);
        Assert.Equal(new Seat(0, 0), all[0].Seat);
        Assert.Equal(new Seat(1, 2), all[^1].Seat);
    }

    // ---- icons ----

    [Fact]
    public void Every_icon_kind_has_a_glyph()
    {
        foreach (IconKind kind in Enum.GetValues<IconKind>())
        {
            Assert.True(IconGeometry.Covers(kind), $"missing glyph for {kind}");
            Assert.StartsWith("F0 ", IconGeometry.Path(kind));
        }
    }

    // ---- view-model mapping ----

    [Fact]
    public void Chip_uses_the_school_colour_and_the_effect_label()
    {
        var blade = Blade(0.35, "fireblade", "fire");
        var chip = DisplayModels.Chip(blade);
        Assert.Equal("+35% Fire dealt", chip.Label);
        Assert.Equal("#c8452b", chip.ColourHex);
        Assert.True(chip.IsBuff);
        Assert.False(chip.IsDebuff);
        Assert.Equal(IconKind.Blade, chip.Icon);
    }

    [Fact]
    public void Chip_falls_back_to_a_neutral_colour_without_a_school()
    {
        var stun = Fx(CombatantEffectKind.Stun);
        var chip = DisplayModels.Chip(stun);
        Assert.Equal("Stun", chip.Label);
        Assert.Equal(Palette.Danger, chip.ColourHex);
    }

    [Fact]
    public void Pips_put_power_pips_first_and_differ_by_shape()
    {
        var pips = DisplayModels.Pips(plain: 2, power: 1);
        Assert.Equal(3, pips.Count);
        Assert.True(pips[0].IsPower);
        Assert.False(pips[1].IsPower);

        var all = DisplayModels.Pips(2, 1, new[] { "fire", "ice", "fire" });
        Assert.Equal(new[] { "fire", "ice", "fire", null, null, null }, all.Select(p => p.School));
        var chrome = DisplayModels.Chrome(Wiz(0, 0, "You") with { PlainPips = 2, PowerPips = 1, SchoolPips = new[] { "fire", "ice", "fire" } }, 1);
        Assert.Equal("2 Fire pips, 1 Ice pip, 1 power pip, 2 pips", chrome.PipWords);
    }

    [Fact]
    public void Chrome_maps_health_and_mark()
    {
        var w = Wiz(0, 1, "Ally", "storm", health: 600, player: false);
        var chrome = DisplayModels.Chrome(w, sideSize: 2);
        Assert.Equal("Storm", chrome.SchoolName);
        Assert.Equal("#6a4ab0", chrome.ColourHex);
        Assert.Equal("600/1,000", chrome.HealthText);
        Assert.Equal(0.6, chrome.HealthFraction, 3);
        Assert.Equal(2, chrome.Mark);
    }

    [Fact]
    public void Face_carries_the_card_text_and_format_flags()
    {
        var spell = new Spell("ic", "Icicle Eel", "ice", 2, 0.8, TargetMode.SingleEnemy,
            new SpellEffect[] { new DamageEffect(155, 195) }) { AllowedInPvE = true, AllowedInPvP = true, PvPLevel = 20 };
        var face = DisplayModels.Face(Card(5, spell), 50);
        Assert.Equal("Icicle Eel", face.Title);
        Assert.Equal("#3f86b8", face.ColourHex);
        Assert.Equal("2", face.Cost);
        Assert.Contains("155", face.Lines[0]);
        Assert.True(face.Standard);
        Assert.True(face.Advanced);
        Assert.Equal(20, face.AdvancedLevel);
        Assert.False(face.TooHigh);
        Assert.False(DisplayModels.Face(Card(5, spell), 20).TooHigh);
        Assert.True(DisplayModels.Face(Card(5, spell), 10).TooHigh);
        Assert.False(face.IsTreasure);
    }
}
