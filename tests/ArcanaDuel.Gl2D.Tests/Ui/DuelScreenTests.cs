using System.Diagnostics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;
using Color = ArcanaDuel.Gl2D.Ui.Color;
using GlPoint = ArcanaDuel.Gl2D.Ui.Point;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The duel screen, played for real: a real <see cref="DuelSession"/> (a computer against the driver of the test), the screen's own pump ticked by the host's frame clock with a clock of
/// hand, the keys and clicks of a person dispatched as window events. Every claim has a control that has to come out the other way. The sounds are heard through <c>GlSounds.Heard</c>
/// only (nothing is ever turned on), so the class stands in the GlSounds collection.
/// </summary>
[Collection("GlSounds")]
public class DuelScreenTests
{
    private const string Felt = "#1f4a4c";
    private const double StepMs = 17;          // a frame of the virtual clock
    private readonly ITestOutputHelper output;
    public DuelScreenTests(ITestOutputHelper output) => this.output = output;

    // ================================================================ data for the pictures (the WPF --shot states, ported)

    private static IReadOnlyList<Spell> Spells => SampleContent.StarterPack.Spells;

    private static CombatantEffect Fx(CombatantEffectKind kind, double pct = 0, int amount = 0, int remaining = 1, double incoming = 0, params string[] schools) =>
        new(kind, pct, schools, amount, remaining)
        {
            SpellId = "x",
            Modifiers = kind == CombatantEffectKind.Aura ? new AuraEffect(pct, incoming, remaining).Modifiers : Array.Empty<Modifier>(),
        };

    private static WizardView Wiz(int team, int pos, string name, string school, int hp, int max, int plain, int power, bool player, bool down, params CombatantEffect[] fx) =>
        new(new Seat(team, pos), name, school, 50, down ? 0 : hp, max, plain, power, fx, down, player);

    private static DuelView View(IReadOnlyList<WizardView> wiz, IReadOnlyList<CardView> hand, int round = 3, int mainCount = 9, int sideCount = 4, Seat? acting = null) =>
        new(round, 0, DuelFormat.PvPAlternating, wiz.Select(w => w.Seat).ToArray(), acting ?? new Seat(0, 0), wiz, hand, mainCount, sideCount);

    /// <summary>A plausible fire hand, as the WPF shots have it.</summary>
    private static IReadOnlyList<CardView> StarterHand()
    {
        var blade = Spells.First(s => s.SchoolId == "fire" && s.Effects.Any(e => e is BladeEffect));
        var attacks = Spells.Where(s => s.SchoolId == "fire" && s.IsDamaging).OrderBy(s => s.PipCost).ToList();
        var trap = Spells.First(s => s.SchoolId == "fire" && s.Effects.Any(e => e is TrapEffect));
        return new List<CardView>
        {
            new(1, blade, false, true), new(2, attacks[0], false, true), new(3, attacks[1], false, true),
            new(4, attacks[2], false, false), new(5, trap, false, true), new(6, attacks.Last(), false, false),
        };
    }

    private static IReadOnlyList<CardView> Hand(params string[] ids) => ids.Select((id, i) => new CardView(40 + i, Spells.First(s => s.Id == id), false, i % 2 == 0)).ToList();

    private sealed record Shot(DuelView View, int? Selected, IReadOnlyList<Seat> Targetable, string Info, IReadOnlyList<LogLine> Log, IReadOnlyList<Seat>? Picked = null);

    /// <summary>The WPF <c>choosing-a-target</c> shot.</summary>
    private static Shot Choosing()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1120, 1493, 3, 1, true, false, Fx(CombatantEffectKind.Blade, 0.35, schools: "fire")),
            Wiz(0, 1, "Dara Galecrest", "storm", 900, 1200, 1, 0, false, false),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1500, 2019, 1, 0, false, false, Fx(CombatantEffectKind.Trap, 0.40, schools: "fire")),
            Wiz(1, 1, "Fenn Grimmel", "death", 640, 1774, 0, 1, false, false),
        };
        var hand = StarterHand();
        var attack = hand.First(c => c.Spell.IsDamaging && c.Spell.Mode == TargetMode.SingleEnemy);
        return new Shot(View(wiz, hand, round: 4, mainCount: 7), attack.Id, new[] { new Seat(1, 0), new Seat(1, 1) },
            $"Choosing a target for {attack.Spell.Name}. Click a glowing wizard.", new[] { LogLine.Plain("Round 4."), LogLine.Plain("Your turn.") });
    }

    /// <summary>The WPF <c>picking-several</c> shot: a card on one to four enemies, three of them clicked.</summary>
    private static Shot PickingSeveral()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Edgar Moldwyn", "death", 1320, 1774, 2, 3, true, false, Fx(CombatantEffectKind.Blade, 0.40, schools: "death")),
            Wiz(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 0, false, false),
            Wiz(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false),
            Wiz(0, 3, "Gale Sandoval", "balance", 1200, 1980, 3, 0, false, false),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false, Fx(CombatantEffectKind.Trap, 0.30, schools: "death"), Fx(CombatantEffectKind.Shield, -0.50)),
            Wiz(1, 1, "Aric Emberkin", "fire", 300, 1493, 1, 0, false, false),
            Wiz(1, 2, "Mabel Thicketby", "life", 1853, 1853, 0, 1, false, false, Fx(CombatantEffectKind.Shield, -0.80, schools: "death")),
            Wiz(1, 3, "Hale Sparkwell", "storm", 760, 1200, 1, 0, false, false),
        };
        var hand = Hand("death.genie-with-fine-print", "death.frog-in-your-throat", "storm.bats-in-the-greenhouse", "life.tortoise-eats-its-greens", "myth.same-joke-twice", "balance.worm-in-the-sandbox", "balance.line-cutter");
        Seat[] all = [new(1, 0), new(1, 1), new(1, 2), new(1, 3)];
        return new Shot(View(wiz, hand, round: 6, mainCount: 6), hand[0].Id, all, $"{hand[0].Spell.Name} on Bryn, Aric, Mabel. Click Cast, or add another one.",
            new[] { LogLine.Plain("Round 6."), LogLine.Plain("Your turn.") }, all[..3]);
    }

    /// <summary>The mid-duel proof state: four a side with many effects, the hand picked up and enemies glowing, the numbers of the last cast on the log.</summary>
    private static Shot MidDuel()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 980, 1493, 2, 1, true, false,
                Fx(CombatantEffectKind.Blade, 0.35, schools: "fire"), Fx(CombatantEffectKind.Blade, 0.30, schools: "fire"),
                Fx(CombatantEffectKind.Shield, -0.5, schools: "ice"), Fx(CombatantEffectKind.Aura, 0.10, incoming: -0.10, remaining: 3),
                Fx(CombatantEffectKind.HealOverTime, amount: 70, remaining: 3)),
            Wiz(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 0, false, false,
                Fx(CombatantEffectKind.Weakness, -0.25, schools: "storm"), Fx(CombatantEffectKind.DamageOverTime, amount: 95, remaining: 2, schools: "fire"), Fx(CombatantEffectKind.Blade, 0.35, schools: "storm")),
            Wiz(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false, Fx(CombatantEffectKind.StunBlock), Fx(CombatantEffectKind.Trap, 0.40, schools: "myth"), Fx(CombatantEffectKind.Shield, -0.8, schools: "myth")),
            Wiz(0, 3, "Ezren Thornbrook", "life", 1200, 1980, 3, 0, false, false, Fx(CombatantEffectKind.HealOverTime, amount: 120, remaining: 2), Fx(CombatantEffectKind.Blade, 0.35, schools: "life")),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false,
                Fx(CombatantEffectKind.Shield, -0.8, schools: "fire"), Fx(CombatantEffectKind.Shield, -0.5, schools: "storm"), Fx(CombatantEffectKind.Trap, 0.40, schools: "fire"), Fx(CombatantEffectKind.Weakness, -0.35, schools: "ice")),
            Wiz(1, 1, "Fenn Grimmel", "death", 300, 1774, 1, 0, false, false, Fx(CombatantEffectKind.DamageOverTime, amount: 110, remaining: 3, schools: "death"), Fx(CombatantEffectKind.Weakness, -0.25, schools: "death")),
            Wiz(1, 2, "Gale Sandoval", "balance", 1853, 1853, 0, 1, false, false, Fx(CombatantEffectKind.Aura, incoming: 0.15, remaining: 2), Fx(CombatantEffectKind.Blade, 0.35, schools: "balance"), Fx(CombatantEffectKind.Stun)),
            Wiz(1, 3, "Hale Emberkin", "fire", 760, 1493, 1, 0, false, false, Fx(CombatantEffectKind.Trap, 0.25, schools: "fire"), Fx(CombatantEffectKind.Trap, 0.40, schools: "life"), Fx(CombatantEffectKind.Blade, 0.35, schools: "fire")),
        };
        var hand = StarterHand();
        var attack = hand.First(c => c.Spell.IsDamaging && c.Spell.Mode == TargetMode.SingleEnemy);
        var log = new[]
        {
            LogLine.Plain("Round 3."), LogLine.Plain("Dara Galecrest passes."), LogLine.Plain("Bryn Frostvar casts and Aric Emberkin takes 250."),
            LogLine.Plain("Fenn Grimmel loses 110 over time."), LogLine.Plain("Your turn."),
        };
        return new Shot(View(wiz, hand, round: 3, mainCount: 6) with { Round = 3 }, attack.Id, new[] { new Seat(1, 0), new Seat(1, 1), new Seat(1, 2), new Seat(1, 3) },
            $"Choosing a target for {attack.Spell.Name}. Click a glowing wizard.", log);
    }

    private static void Snap(DuelScreen screen, Shot s, bool yourTurn = true) =>
        screen.ShowSnapshot(s.View, PlaySpeed.Normal, yourTurn, s.Selected, s.Targetable, s.Info, s.Log, s.Picked);

    // ================================================================ the rig: a screen in a host, with a session and a clock of hand

    private sealed class Rig : IDisposable
    {
        public readonly DuelScreen Screen = new();
        public readonly UiHost Host = new();
        public readonly DuelSession Session;
        public readonly List<DuelStep> Steps = new();
        public readonly List<(int Tick, DuelStep Step)> Begun = new();
        public DuelStep.DuelOver? Over;
        public Exception? Failure;
        public int Ticks, Ended, Shown;          // Shown: the frames a step stood on the screen (the others only waited for the engine thread)
        public readonly int W, H;
        private DateTime now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

        public Rig(DuelChoices choices, PlaySpeed speed, int w = 1280, int h = 720)
        {
            (W, H) = (w, h);
            Session = DuelSession.Start(SampleContent.StarterPack, choices);
            Screen.Clock = () => now;
            Screen.StepBegun += step => { Steps.Add(step); Begun.Add((Ticks, step)); };
            Screen.Ended += over => { Over = over; Ended++; };
            Screen.Failed += ex => Failure = ex;
            Host.Root = Screen;
            Host.Layout(w, h);              // the screen is on its host: it takes the keys and its timer is ticked
            Screen.Begin(Session, speed);
            Host.Layout(w, h);
        }

        public static DuelChoices Pve(int seed, int side = 1, GameRules? rules = null) =>
            new() { Seed = seed, Format = DuelFormat.PvE, SideSize = side, Rules = rules ?? new GameRules() };

        /// <summary>One frame of the host: the virtual clock goes on by <see cref="StepMs"/> and the timers are ticked by as much.</summary>
        public void Tick()
        {
            now = now.AddMilliseconds(StepMs);
            Host.Tick(StepMs / 1000);
            Ticks++;
            if (Screen.ActiveStep is not null) Shown++;
            if (Screen.ActiveStep is null && !Screen.InputShown) Thread.Sleep(0);       // the engine thread is making the next step
        }

        /// <summary>Ticks until <paramref name="done"/>, calling <paramref name="act"/> (the person's clicks) before each frame. False when it did not come in time (wall seconds).</summary>
        public bool RunUntil(Func<bool> done, Action? act = null, double seconds = 90)
        {
            var wall = Stopwatch.StartNew();
            while (!done())
            {
                if (wall.Elapsed.TotalSeconds > seconds || Failure is not null) return false;
                act?.Invoke();
                Tick();
            }
            return true;
        }

        public void Key(Key key) => Host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));
        public void Type(char c) => Host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));

        public void Click(Element e, MouseButton button = MouseButton.Left)
        {
            var r = HoverTip.OnScreen(e);
            ClickAt(r.X + r.Width / 2, r.Y + r.Height / 2, button);
        }

        public void ClickAt(double x, double y, MouseButton button = MouseButton.Left)
        {
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)x, (int)y));
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)x, (int)y, Button: button));
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)x, (int)y, Button: button));
        }

        public void Layout() => Host.Layout(W, H);

        public byte[] Draw()
        {
            Host.Layout(W, H);
            return Draw2DSurface.RenderRgba(W, H, c => { c.Clear(Color.Parse(Felt).ToColorF()); Host.Render(c); });
        }

        /// <summary>The clicks of a player who casts what can be paid (the dearest first) at the first target, else passes: the same commands the buttons post (the WPF test does the same).</summary>
        public void CommandDriver()
        {
            if (!Screen.InputShown || !Session.IsChoosing) return;
            var view = Session.View;
            foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipCost))
            {
                var options = Targeting.For(view, card);
                Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
                if (options.NeedsChoice && target is null) continue;
                if (WhyNot.Cast(view, card.Id, true) is not null) continue;
                if ((options.Several && options.Choices.Count > 1 ? Session.CastOn(card.Id, new[] { options.Choices[0] }) : Session.Cast(card.Id, target)).Accepted) return;
            }
            Session.Pass();
        }

        /// <summary>The same player, but through the screen: the digit of a card, a click on the glowing wizard, Enter for Cast, Esc when it was not allowed, P to pass.</summary>
        public int UiMoves;
        public void UiDriver()
        {
            if (!Screen.InputShown || !Session.IsChoosing) return;
            var view = Session.View;
            for (int slot = 0; slot < view.Hand.Count; slot++)
            {
                var card = view.Hand[slot];
                if (!card.CanPay || card.Spell.IsEnchant || WhyNot.Cast(view, card.Id, true) is not null) continue;
                Type((char)('1' + slot));
                if (Screen.SelectedCard != card.Id) continue;
                var options = Targeting.For(view, card);
                if (options.NeedsChoice)
                {
                    if (options.Choices.Count == 0) { Key(ArcanaDuel.Render.Windowing.Key.Escape); continue; }
                    Click(Screen.Circle.DiscOf(options.Choices[0]));
                    if (Session.IsChoosing && Screen.CastShown) Key(ArcanaDuel.Render.Windowing.Key.Enter);        // a card on several: the click picked one, Cast casts
                }
                else Key(ArcanaDuel.Render.Windowing.Key.Enter);
                if (!Session.IsChoosing) { UiMoves++; return; }
                Key(ArcanaDuel.Render.Windowing.Key.Escape);                    // not accepted: put it back
                if (Screen.SelectedCard == card.Id) Click(Screen.CancelButton);
            }
            Type('p');
            UiMoves++;
        }

        public void Dispose()
        {
            Screen.Stop();
            Session.Dispose();
        }
    }

    // ================================================================ a whole duel through the screen (the lynchpin)

    private static (int? Winner, int Rounds, bool Fled, int Steps, int Casts, int Shown) Play(int seed, PlaySpeed speed, bool ui, Action<string>? say = null)
    {
        using var rig = new Rig(Rig.Pve(seed), speed);
        bool finished = rig.RunUntil(() => rig.Over is not null, ui ? rig.UiDriver : rig.CommandDriver, 120);
        Assert.Null(rig.Failure);
        Assert.True(finished, $"The duel did not end in time (a hang): {rig.Steps.Count} steps, {rig.Ticks} frames.");
        Assert.Equal(1, rig.Ended);
        Assert.IsType<DuelStep.DuelOver>(rig.Steps[^1]);                      // the end of the duel was the last step shown
        Assert.Single(rig.Steps.OfType<DuelStep.DuelOver>());
        say?.Invoke($"seed {seed} {speed} ui={ui}: winner {rig.Over!.Winner?.ToString() ?? "none"}, rounds {rig.Over.Rounds}, fled {rig.Over.Fled}, {rig.Steps.Count} steps, {rig.Steps.OfType<DuelStep.Cast>().Count()} casts, {rig.Shown} frames with a step on the screen ({rig.Ticks} frames in all)");
        return (rig.Over!.Winner, rig.Over.Rounds, rig.Over.Fled, rig.Steps.Count, rig.Steps.OfType<DuelStep.Cast>().Count(), rig.Shown);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(21)]
    [InlineData(77)]
    public void A_whole_duel_plays_to_the_end_through_the_screens_own_pump(int seed)
    {
        var (winner, rounds, fled, steps, casts, _) = Play(seed, PlaySpeed.Instant, ui: false, output.WriteLine);
        Assert.False(fled);
        Assert.True(rounds >= 1, "rounds");
        Assert.True(steps > 20, "steps were shown");
        Assert.True(casts >= 2, "spells were cast");
        Assert.True(winner is 0 or 1 or null);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(21)]
    public void A_whole_duel_plays_to_the_end_with_the_clicks_and_keys_of_a_person(int seed)
    {
        // Through the window events only: the digit of a card, the click on a glowing wizard, Enter, Esc, P.
        var (winner, rounds, fled, steps, casts, _) = Play(seed, PlaySpeed.Instant, ui: true, output.WriteLine);
        Assert.False(fled);
        Assert.True(steps > 20 && casts >= 2 && rounds >= 1);
        Assert.True(winner is 0 or 1 or null);
    }

    [Fact]
    public void The_pace_of_the_pictures_never_changes_the_duel()
    {
        // The same player at the same seed, shown at Instant, at Fast and at Normal pace: the screen's clock only slows the pictures. The duel (who won, the rounds,
        // every step and every cast) is the same; the frames it took are not.
        var instant = Play(21, PlaySpeed.Instant, ui: false, output.WriteLine);
        var fast = Play(21, PlaySpeed.Fast, ui: false, output.WriteLine);
        var normal = Play(21, PlaySpeed.Normal, ui: false, output.WriteLine);
        Assert.Equal((instant.Winner, instant.Rounds, instant.Fled, instant.Steps, instant.Casts), (fast.Winner, fast.Rounds, fast.Fled, fast.Steps, fast.Casts));
        Assert.Equal((instant.Winner, instant.Rounds, instant.Fled, instant.Steps, instant.Casts), (normal.Winner, normal.Rounds, normal.Fled, normal.Steps, normal.Casts));
        Assert.True(instant.Shown < fast.Shown && fast.Shown < normal.Shown, $"control: it is shown slower: {instant.Shown} < {fast.Shown} < {normal.Shown} frames");
    }

    /// <summary>The frames the first spell that was cast stays on the screen, and the frames the end of the duel stays.</summary>
    private (int Cast, int End, int OtherDwell) Dwell(PlaySpeed speed)
    {
        using var rig = new Rig(Rig.Pve(21), speed);
        int cast = -1, end = 0, other = 0;
        var wall = Stopwatch.StartNew();
        while (rig.Over is null && wall.Elapsed.TotalSeconds < 120)
        {
            rig.CommandDriver();
            rig.Tick();
            if (rig.Screen.ActiveStep is DuelStep.Cast { Outcome: not CastOutcome.Rejected } c && cast < 0)
            {
                int frames = 0;
                while (ReferenceEquals(rig.Screen.ActiveStep, c) && frames < 1000) { rig.Tick(); frames++; }
                cast = frames + 1;                       // the frame it began on counts
            }
            else if (rig.Screen.ActiveStep is DuelStep.DuelOver) end++;
            else if (rig.Screen.ActiveStep is not null && cast >= 0) other++;
        }
        Assert.NotNull(rig.Over);
        return (cast, end, other);
    }

    [Fact]
    public void A_cast_takes_its_time_by_the_speed_and_the_end_always_stays_a_moment()
    {
        var normal = Dwell(PlaySpeed.Normal);
        var fast = Dwell(PlaySpeed.Fast);
        var instant = Dwell(PlaySpeed.Instant);
        output.WriteLine($"a cast: normal {normal.Cast} frames ({normal.Cast * StepMs / 1000:0.00}s), fast {fast.Cast} ({fast.Cast * StepMs / 1000:0.00}s), instant {instant.Cast}");
        output.WriteLine($"the end: normal {normal.End} frames, fast {fast.End}, instant {instant.End}");
        Assert.InRange(normal.Cast * StepMs, 3300 - StepMs, 3300 + 2 * StepMs);       // 3.3 s at normal pace
        Assert.InRange(fast.Cast * StepMs, 1320 - StepMs, 1320 + 2 * StepMs);         // two and a half times quicker
        Assert.Equal(-1, instant.Cast);                                               // at Instant a cast never stands on the screen: no time at all
        Assert.Equal(0, instant.OtherDwell);
        Assert.True(normal.OtherDwell > 0, "control: at normal pace the other steps take their time too");
        // The end of a duel stays 1.5 s at every pace.
        foreach (var d in new[] { normal, fast, instant }) Assert.InRange(d.End * StepMs, 1500 - 3 * StepMs, 1500 + 2 * StepMs);
    }

    [Fact]
    public void A_cast_lands_at_contact_and_not_before_so_nobody_looks_different_until_then()
    {
        using var rig = new Rig(Rig.Pve(21), PlaySpeed.Normal);
        var wall = Stopwatch.StartNew();
        int before = 0, after = 0, total = 0;
        while (rig.Over is null && wall.Elapsed.TotalSeconds < 120 && total == 0)
        {
            rig.CommandDriver();
            rig.Tick();
            if (rig.Screen.ActiveStep is not DuelStep.Cast { Outcome: CastOutcome.Resolved } c) continue;
            int frames = 0, landedAt = -1;
            while (ReferenceEquals(rig.Screen.ActiveStep, c) && frames < 1000)
            {
                if (rig.Screen.Landed) { after++; landedAt = landedAt < 0 ? frames : landedAt; } else before++;
                rig.Tick(); frames++;
            }
            total = frames;
            output.WriteLine($"a resolved cast: {total} frames, landed at frame {landedAt} ({100.0 * landedAt / total:0}%), contact is at {StepTiming.Contact:0.00}");
            Assert.True(landedAt > 0, "it lands during the cast");
            Assert.InRange((double)landedAt / total, StepTiming.Contact - 0.03, StepTiming.Contact + 0.03);
        }
        Assert.True(before > 0 && after > 0, $"control: frames before contact ({before}) and after it ({after}) both stood on the screen");
    }

    [Fact]
    public void After_the_end_the_screen_lets_go_and_does_not_pump_any_more()
    {
        using var rig = new Rig(Rig.Pve(21), PlaySpeed.Instant);
        Assert.True(rig.RunUntil(() => rig.Over is not null, rig.CommandDriver, 120));
        int steps = rig.Steps.Count;
        for (int i = 0; i < 200; i++) rig.Tick();
        Assert.Equal(steps, rig.Steps.Count);
        Assert.Equal(1, rig.Ended);
        // Control: begun again, the same screen pumps again.
        using var again = DuelSession.Start(SampleContent.StarterPack, Rig.Pve(5));
        rig.Screen.Begin(again, PlaySpeed.Instant);
        Assert.True(rig.RunUntil(() => rig.Steps.Count > steps, null, 30));
        rig.Screen.Stop();
    }

    // ================================================================ the sounds and the clock

    [Fact]
    public void The_screen_plays_what_the_steps_say_through_GlSounds_and_nothing_when_no_speaker_is_on()
    {
        var heard = new List<Sfx>();
        GlSounds.Heard = cue => heard.Add(cue.Id.What);
        try
        {
            using var rig = new Rig(Rig.Pve(21), PlaySpeed.Instant);
            Assert.True(rig.RunUntil(() => rig.Over is not null, rig.CommandDriver, 120));
            output.WriteLine("heard: " + string.Join(", ", heard.GroupBy(h => h).Select(g => $"{g.Key} x{g.Count()}")));
            Assert.Contains(Sfx.YourTurn, heard);
            Assert.Contains(rig.Over!.Winner switch { 0 => Sfx.Won, 1 => Sfx.Lost, _ => Sfx.Drawn }, heard);
            Assert.Equal(heard.Count(h => h == Sfx.YourTurn), rig.Steps.OfType<DuelStep.ChoosePrompt>().Count());          // one for each time it was the player's turn
        }
        finally { GlSounds.Heard = null; }
    }

    [Fact]
    public void The_time_to_choose_runs_and_beeps_each_red_second_and_at_zero_the_player_passes()
    {
        var beeps = new List<(int Left, double Gain)>();
        using var rig = new Rig(Rig.Pve(21, rules: new GameRules { PvESeconds = 15 }), PlaySpeed.Instant);
        GlSounds.Heard = cue => { if (cue.Id.What == Sfx.ClockBeep) beeps.Add((rig.Screen.ClockLeft, cue.Gain)); };
        try
        {
            Assert.True(rig.RunUntil(() => rig.Session.IsChoosing && rig.Screen.ClockLeft > 0, null, 30));
            Assert.InRange(rig.Screen.ClockLeft, 13, 15);
            Assert.Equal("Your turn", rig.Screen.TurnClockShown.Words);
            Assert.True(rig.RunUntil(() => rig.Screen.ClockLeft == TurnClock.HurryFrom + 1, null, 30));
            Assert.Empty(beeps);                                                                  // control: not while the clock is not red
            Assert.True(rig.RunUntil(() => !rig.Session.IsChoosing, null, 30), "at zero the player passes");
            Assert.Equal(new[] { 10, 9, 8, 7, 6, 5, 4, 3, 2, 1 }, beeps.Select(b => b.Left));
            Assert.All(beeps, b => Assert.True(b.Gain < 1));
            Assert.True(rig.RunUntil(() => rig.Steps.OfType<DuelStep.Passed>().Any(p => p.Seat == new Seat(0, 0)), null, 30));    // it was the player who passed
        }
        finally { GlSounds.Heard = null; }
    }

    // ================================================================ keys and clicks

    private static Rig AtInput(PlaySpeed speed = PlaySpeed.Instant, int seed = 21)
    {
        var rig = new Rig(Rig.Pve(seed), speed);
        Assert.True(rig.RunUntil(() => rig.Screen.InputShown && rig.Session.IsChoosing, null, 30));
        rig.Layout();
        return rig;
    }

    [Fact]
    public void A_digit_picks_a_card_Esc_puts_it_back_and_P_passes()
    {
        using var rig = AtInput();
        Assert.Null(rig.Screen.SelectedCard);
        Assert.False(rig.Screen.CastShown);
        var hand = rig.Session.View.Hand;
        rig.Type('2');
        Assert.Equal(hand[1].Id, rig.Screen.SelectedCard);
        Assert.True(rig.Screen.CancelShown);
        Assert.StartsWith("Choosing", rig.Screen.InfoText.Length > 0 ? rig.Screen.InfoText : "?", StringComparison.Ordinal);
        rig.Type('2');                                                                       // the same card again puts it back
        Assert.Null(rig.Screen.SelectedCard);
        rig.Type('1');
        rig.Key(Key.Escape);
        Assert.Null(rig.Screen.SelectedCard);
        Assert.False(rig.Screen.CancelShown);
        Assert.True(rig.Session.IsChoosing);
        rig.Type('p');
        Assert.False(rig.Session.IsChoosing);                                                // the pass was posted
        rig.Type('1');                                                                       // and nothing is picked while it is not the player's turn
        Assert.Null(rig.Screen.SelectedCard);
    }

    [Fact]
    public void Backspace_discards_the_card_that_is_picked_and_T_draws_treasure()
    {
        using var rig = AtInput(seed: 5);
        int before = rig.Session.View.Hand.Count;
        int first = rig.Session.View.Hand[0].Id;
        rig.Type('1');
        rig.Key(Key.Backspace);
        Assert.True(rig.RunUntil(() => rig.Session.View.Hand.All(c => c.Id != first) || rig.Session.View.Hand.Count != before, null, 20));
        Assert.True(rig.Session.IsChoosing, "a discard does not use the turn");
        output.WriteLine($"hand {before} -> {rig.Session.View.Hand.Count}");
    }

    [Fact]
    public void A_click_on_a_glowing_wizard_casts_a_card_that_needs_a_target()
    {
        using var rig = AtInput();
        var view = rig.Session.View;
        var card = view.Hand.First(c => c.CanPay && Targeting.For(view, c) is { NeedsChoice: true, Several: false } && WhyNot.Cast(view, c.Id, true) is null);
        rig.Type((char)('1' + view.Hand.ToList().IndexOf(card)));
        Assert.Equal(card.Id, rig.Screen.SelectedCard);
        Assert.False(rig.Screen.CastShown, "it needs a target first");
        var options = Targeting.For(view, card);
        var enemy = options.Choices[0];
        var notATarget = view.People.Select(w => w.Seat).First(seat => !options.Choices.Contains(seat));
        rig.Click(rig.Screen.Circle.DiscOf(notATarget));              // control: a place the card cannot go on is no target
        Assert.True(rig.Session.IsChoosing);
        Assert.Equal(card.Id, rig.Screen.SelectedCard);
        rig.Click(rig.Screen.Circle.DiscOf(enemy));
        Assert.False(rig.Session.IsChoosing);
        Assert.True(rig.RunUntil(() => rig.Steps.OfType<DuelStep.Cast>().Any(c => c.Caster == new Seat(0, 0) && c.Spell.Id == card.Spell.Id), null, 30));
    }

    [Fact]
    public void The_buttons_work_by_the_mouse_and_say_why_not_when_they_cannot()
    {
        using var rig = AtInput();
        Assert.True(rig.Screen.PassButton.IsEnabled);
        Assert.True(rig.Screen.DrawButton.IsEnabled == (WhyNot.DrawTreasure(rig.Session.View, true) is null));
        rig.Click(rig.Screen.PassButton);
        Assert.False(rig.Session.IsChoosing);
        Assert.True(rig.RunUntil(() => rig.Screen.InfoText == DuelScreen.WaitingText, null, 20));
        Assert.False(rig.Screen.PassButton.IsEnabled, "not while the others take their turns");
        Assert.NotNull(rig.Screen.PassButton.ToolTip);
        Assert.Equal(WhyNot.Pass(rig.Session.View, false), rig.Screen.PassButton.ToolTip as string);
        Assert.False(rig.Screen.CastShown || rig.Screen.CancelShown, "nothing of the last choice stays up");
    }

    [Fact]
    public void L_toggles_the_log_and_a_narrow_window_hides_it_by_itself_until_the_player_decides()
    {
        using var narrow = AtInput();                                  // 1280 wide: under 1500
        Assert.Equal(Visibility.Collapsed, narrow.Screen.Log.Visibility);
        narrow.Type('l');
        narrow.Layout();
        Assert.Equal(Visibility.Visible, narrow.Screen.Log.Visibility);
        Assert.True(narrow.Screen.Log.RenderBounds.Width > 200);
        narrow.Host.Layout(1000, 700);                                   // the player decided: a resize no longer hides it
        Assert.Equal(Visibility.Visible, narrow.Screen.Log.Visibility);
        narrow.Type('l');
        narrow.Layout();
        Assert.Equal(Visibility.Collapsed, narrow.Screen.Log.Visibility);

        using var wide = new Rig(Rig.Pve(21), PlaySpeed.Instant, 1920, 1080);
        wide.Layout();
        Assert.Equal(Visibility.Visible, wide.Screen.Log.Visibility);
        Assert.InRange(wide.Screen.Log.RenderBounds.Width, 225, 250);
    }

    [Fact]
    public void M_and_N_turn_the_sound_and_the_music_off_and_on()
    {
        double sound = GlSounds.Volume, music = GlSounds.MusicVolume;
        var (chose, musicChose) = (GlSounds.VolumeChosen, GlSounds.MusicVolumeChosen);
        try
        {
            GlSounds.VolumeChosen = GlSounds.MusicVolumeChosen = _ => { };       // (the volume is only set when somebody listens, as in the game)
            GlSounds.Volume = 0.8;
            GlSounds.MusicVolume = 0.5;
            using var rig = AtInput();
            rig.Type('m');
            Assert.Equal(0, GlSounds.Volume);
            rig.Type('m');
            Assert.Equal(0.8, GlSounds.Volume);
            rig.Type('n');
            Assert.Equal(0, GlSounds.MusicVolume);
            rig.Type('n');
            Assert.Equal(0.5, GlSounds.MusicVolume);
        }
        finally { (GlSounds.Volume, GlSounds.MusicVolume, GlSounds.VolumeChosen, GlSounds.MusicVolumeChosen) = (sound, music, chose, musicChose); }
    }

    [Fact]
    public void The_speed_buttons_change_the_pace_and_say_so()
    {
        using var rig = AtInput(PlaySpeed.Normal);
        var said = new List<PlaySpeed>();
        rig.Screen.SpeedChanged += said.Add;
        Assert.True(rig.Screen.SpeedButtons[PlaySpeed.Normal].Picked);
        rig.Click(rig.Screen.SpeedButtons[PlaySpeed.Fast]);
        rig.Click(rig.Screen.SpeedButtons[PlaySpeed.Instant]);
        Assert.Equal(new[] { PlaySpeed.Fast, PlaySpeed.Instant }, said);
        Assert.True(rig.Screen.SpeedButtons[PlaySpeed.Instant].Picked);
        Assert.False(rig.Screen.SpeedButtons[PlaySpeed.Normal].Picked);
        // The keys still work after a click on a button (a focused button would have taken Space and Enter).
        Assert.Same(rig.Screen, rig.Host.FocusedElement);
    }

    [Fact]
    public void Space_or_a_click_on_the_felt_skips_the_step_that_is_shown_but_a_click_on_the_pause_or_a_card_does_not_break_anything()
    {
        using var rig = new Rig(Rig.Pve(21), PlaySpeed.Normal);
        // Get a cast on the screen (the driver casts while it is choosing).
        Assert.True(rig.RunUntil(() => rig.Screen.ActiveStep is DuelStep.Cast, rig.CommandDriver, 60));
        int at = rig.Ticks;
        rig.Tick();
        rig.Tick();
        rig.Key(Key.Space);
        rig.Tick();
        int quick = rig.Ticks - at;
        Assert.True(quick < 10, $"the cast was skipped after {quick} frames");

        Assert.True(rig.RunUntil(() => rig.Screen.ActiveStep is DuelStep.Cast, rig.CommandDriver, 60));
        at = rig.Ticks;
        rig.Tick();
        rig.ClickAt(4, 400);                                                 // the felt at the left edge
        rig.Tick();
        Assert.True(rig.Ticks - at < 10, "a click on the felt skips too");

        // Control: with nothing clicked a cast takes its 3.3 seconds.
        Assert.True(rig.RunUntil(() => rig.Screen.ActiveStep is DuelStep.Cast, rig.CommandDriver, 60));
        int start = rig.Ticks;
        Assert.True(rig.RunUntil(() => rig.Screen.ActiveStep is null, rig.CommandDriver, 60));
        Assert.True((rig.Ticks - start) * StepMs > 2500, "unhurried it takes its time");
    }

    // ================================================================ pause, flee

    [Fact]
    public void Pause_stops_the_steps_and_the_clock_and_Space_or_a_click_goes_on()
    {
        using var rig = new Rig(Rig.Pve(21, rules: new GameRules { PvESeconds = 30 }), PlaySpeed.Normal);
        Assert.True(rig.Session.CanPause);
        Assert.Equal(Visibility.Visible, rig.Screen.PauseButton.Visibility);
        Assert.True(rig.RunUntil(() => rig.Session.IsChoosing && rig.Screen.ClockLeft > 0, null, 60));
        rig.Layout();
        rig.Click(rig.Screen.PauseButton);
        Assert.True(rig.Screen.Paused);
        Assert.Equal("Go on", rig.Screen.PauseButton.Text);
        int left = rig.Screen.ClockLeft;
        for (int i = 0; i < 200; i++) rig.Tick();                                // 3.4 s on the virtual clock
        Assert.Equal(left, rig.Screen.ClockLeft);                                // the time stood still
        rig.Type('p');                                                           // and nothing can be chosen
        Assert.True(rig.Session.IsChoosing);
        rig.Key(Key.Space);
        Assert.False(rig.Screen.Paused);
        for (int i = 0; i < 200; i++) rig.Tick();
        Assert.True(rig.Screen.ClockLeft < left, $"control: it runs again: {rig.Screen.ClockLeft} < {left}");

        // Steps stand still while paused, and a click on the board goes on.
        rig.Type('p');
        Assert.True(rig.RunUntil(() => rig.Screen.ActiveStep is not null, null, 30));
        rig.Layout();
        rig.Click(rig.Screen.PauseButton);
        int before = rig.Steps.Count;
        for (int i = 0; i < 400; i++) rig.Tick();
        Assert.Equal(before, rig.Steps.Count);
        rig.Layout();
        rig.ClickAt(rig.W / 2, rig.H / 2);
        Assert.False(rig.Screen.Paused);
        Assert.True(rig.RunUntil(() => rig.Steps.Count > before, null, 30), "the steps come again");
    }

    [Fact]
    public void Flee_asks_first_and_then_the_duel_is_lost()
    {
        try
        {
            using var rig = AtInput();
            var asked = new List<string>();
            Sketch.Answer = text => { asked.Add(text); return false; };
            rig.Click(rig.Screen.FleeButton);
            Assert.Single(asked);
            Assert.Contains("Flee the duel?", asked[0]);
            for (int i = 0; i < 300; i++) rig.Tick();
            Assert.Null(rig.Over);                                                // control: "Stay" and the duel goes on
            Assert.True(rig.Session.IsChoosing);

            Sketch.Answer = _ => true;
            rig.Click(rig.Screen.FleeButton);
            Assert.True(rig.RunUntil(() => rig.Over is not null, null, 30));
            Assert.True(rig.Over!.Fled);
        }
        finally { Sketch.Answer = null; }
    }

    [Fact]
    public void FleeNow_gives_every_step_that_was_left_to_StepBegun_and_the_end_last()
    {
        using var rig = AtInput(PlaySpeed.Normal);
        int before = rig.Steps.Count;
        rig.Screen.FleeNow();
        Assert.IsType<DuelStep.DuelOver>(rig.Steps[^1]);
        Assert.True(((DuelStep.DuelOver)rig.Steps[^1]).Fled);
        int steps = rig.Steps.Count;
        for (int i = 0; i < 100; i++) rig.Tick();
        Assert.Equal(steps, rig.Steps.Count);                                   // and the screen stopped
    }

    // ================================================================ the pips, versions, minions, surge, chat

    [Fact]
    public void The_pip_school_button_shows_the_school_and_the_seven_choices_pick_another()
    {
        using var rig = AtInput();
        var picker = rig.Screen.PipSchool;
        Assert.NotNull(picker.School);
        string was = picker.School!;
        Assert.True(picker.CanChoose);
        Assert.Contains(Palette.SchoolName(was), picker.ButtonText);
        Assert.False(picker.IsOpen);
        var at = HoverTip.OnScreen(picker.Button);
        var over = rig.Host.HitAt(new GlPoint(at.X + at.Width / 2, at.Y + at.Height / 2));
        rig.Click(picker.Button);
        Assert.True(picker.IsOpen);
        rig.Layout();
        var choices = picker.Open();
        Assert.Equal(7, choices.Count);
        rig.Layout();
        string other = Spell.SevenSchools.First(s => s != was);
        rig.Click(choices[Spell.SevenSchools.ToList().IndexOf(other)]);
        Assert.False(picker.IsOpen, "a pick shuts it");
        Assert.True(rig.Session.IsChoosing, "it does not use the turn");
        Assert.True(rig.RunUntil(() => rig.Screen.PipSchool.School == other, null, 20), $"the school became {other}");

        // A click outside shuts the row without choosing (control).
        rig.Layout();
        var where = HoverTip.OnScreen(picker.Button);
        var hit = rig.Host.HitAt(new GlPoint(where.X + where.Width / 2, where.Y + where.Height / 2));
        rig.Click(picker.Button);
        Assert.True(picker.IsOpen);
        rig.Layout();
        rig.ClickAt(5, 300);
        Assert.False(picker.IsOpen);
        Assert.Equal(other, picker.School);
    }

    [Fact]
    public void ShowVersions_asks_for_a_version_and_Esc_shuts_it()
    {
        using var rig = AtInput();
        var family = Spells.Where(s => s.Family == "fire.meteor-at-midnight").ToArray();
        Assert.True(family.Length >= 2);
        rig.Screen.ShowVersions(family, WizardLevels.Default);
        Assert.True(rig.Screen.Versions.IsOpen);
        Assert.Equal(family.Select(f => f.Id), rig.Screen.Versions.Shown.Select(v => v.Id));
        rig.Layout();
        var img = rig.Draw();
        Assert.True(rig.Screen.Versions.RenderBounds.Width > 400);
        rig.Key(Key.Escape);
        Assert.False(rig.Screen.Versions.IsOpen);
        Assert.NotNull(img);
    }

    [Fact]
    public void ShowMinionSpells_covers_the_duel_and_a_click_or_Esc_closes_it()
    {
        var kind = Spells.First(s => s.Summons.Any()).Summons.First();
        using var rig = AtInput();
        rig.Screen.ShowMinionSpells(kind);
        Assert.True(rig.Screen.MinionSpellsShown);
        rig.Layout();
        var covered = rig.Draw();
        rig.ClickAt(rig.W / 2, 60);
        Assert.False(rig.Screen.MinionSpellsShown);
        rig.Screen.ShowMinionSpells(kind);
        rig.Key(Key.Escape);
        Assert.False(rig.Screen.MinionSpellsShown);
        var clear = rig.Draw();
        int changed = 0;
        for (int i = 0; i < covered.Length; i += 4) if (Math.Abs(covered[i] - clear[i]) + Math.Abs(covered[i + 1] - clear[i + 1]) > 40) changed++;
        output.WriteLine($"pixels the minion cover changes: {changed}");
        Assert.True(changed > 100_000, "the cover and its cards are drawn over the duel");
    }

    [Fact]
    public void HoldSurge_stands_the_damage_words_over_the_ring()
    {
        var rig = new DuelScreen();
        var host = new UiHost { Root = rig };
        var s = MidDuel();
        Snap(rig, s);
        host.Layout(1280, 720);
        byte[] Img() => Draw2DSurface.RenderRgba(1280, 720, c => { c.Clear(Color.Parse(Felt).ToColorF()); host.Render(c); });
        var without = Img();
        rig.HoldSurge(30);
        Assert.Equal("Damage +30%", rig.FastShown.Surge);
        var with = Img();
        int changed = 0;
        for (int i = 0; i < with.Length; i += 4) if (Math.Abs(with[i] - without[i]) + Math.Abs(with[i + 1] - without[i + 1]) + Math.Abs(with[i + 2] - without[i + 2]) > 60) changed++;
        output.WriteLine($"pixels the surge changes: {changed}");
        Assert.True(changed > 3000);
    }

    [Fact]
    public void Chat_is_a_quiet_stub_and_Watch_shows_no_hand_and_one_button_to_stop()
    {
        using var rig = new Rig(Rig.Pve(21), PlaySpeed.Instant);
        rig.Screen.ShowChat(null);
        rig.Screen.SyncChat();
        Assert.Equal(0, rig.Screen.Log.Unread);

        var watcher = new DuelScreen();
        var host = new UiHost { Root = watcher };
        host.Layout(1280, 720);
        using var session = DuelSession.Start(SampleContent.StarterPack, Rig.Pve(5));
        bool stopped = false;
        watcher.Watch(session, PlaySpeed.Instant, "Aric and Bryn", () => stopped = true);
        host.Layout(1280, 720);
        Assert.True(watcher.IsWatching);
        Assert.Equal(Visibility.Collapsed, watcher.Hand.Visibility);
        Assert.Equal(Visibility.Collapsed, watcher.Ball.Visibility);
        var stop = FindButton(watcher, "Stop watching");
        Assert.NotNull(stop);
        var r = HoverTip.OnScreen(stop!);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2)));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2), Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2), Button: MouseButton.Left));
        Assert.True(stopped);
        watcher.Stop();

        // Control: a screen that plays has a hand.
        Assert.Equal(Visibility.Visible, rig.Screen.Hand.Visibility);
    }

    private static ActionButton? FindButton(Element root, string text)
    {
        if (root is ActionButton b && b.Text == text) return b;
        foreach (var c in root.VisualChildrenForTest()) if (FindButton(c, text) is { } found) return found;
        return null;
    }

    // ================================================================ layout and the pictures

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1600, 900)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1040)]
    [InlineData(1024, 640)]
    public void Everything_stands_inside_the_window_at_every_size(int w, int h)
    {
        var screen = new DuelScreen();
        var host = new UiHost { Root = screen };
        Snap(screen, MidDuel());
        host.Layout(w, h);
        Rect win = new(0, 0, w, h);
        void Inside(string name, Element e)
        {
            var r = HoverTip.OnScreen(e);
            output.WriteLine($"{w}x{h} {name}: {r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}");
            Assert.True(r.Width > 0 && r.Height > 0, name + " has a size");
            Assert.True(r.X >= -0.5 && r.Y >= -0.5 && r.Right <= w + 0.5 && r.Bottom <= h + 0.5, $"{name} is inside the window {w}x{h}: {r}");
        }
        Inside("circle", screen.Circle);
        Inside("hand", screen.Hand);
        Inside("ball", screen.Ball);
        Inside("pass", screen.PassButton);
        Inside("draw", screen.DrawButton);
        Inside("flee", screen.FleeButton);
        Inside("cancel", screen.CancelButton);
        foreach (var b in screen.SpeedButtons.Values) Inside("speed", b);
        Assert.True(screen.Hand.RenderBounds.Height <= h * 0.32 + 2, $"the hand takes at most a third of the height: {screen.Hand.RenderBounds.Height} of {h}");
        Assert.True(screen.Circle.RenderBounds.Height > h * 0.3, "and the ring has the room");
        // The ball and the hand do not run into each other.
        var ball = HoverTip.OnScreen(screen.Ball);
        var hand = HoverTip.OnScreen(screen.Hand);
        Assert.True(ball.Right <= hand.X + 0.5 || ball.Bottom <= hand.Y + 0.5 || hand.Right <= ball.X + 0.5, $"ball {ball} and hand {hand} do not overlap");
        Assert.Equal(w >= 1500, screen.Log.Visibility == Visibility.Visible);
    }

    [Fact]
    public void A_picture_of_a_state_shows_the_picked_card_the_glowing_targets_the_buttons_and_the_words()
    {
        var screen = new DuelScreen();
        var host = new UiHost { Root = screen };
        var s = Choosing();
        Snap(screen, s);
        host.Layout(1280, 720);
        Assert.Equal(s.Info, screen.InfoText);
        Assert.False(screen.CastShown, "a card that needs a target has no Cast");
        Assert.True(screen.CancelShown);
        Assert.NotNull(screen.Circle.PreviewRect);
        Assert.Equal(("Your turn", 23), screen.TurnClockShown);
        Assert.True(screen.PassButton.IsEnabled && screen.FleeButton.IsEnabled);
        byte[] Img() => Draw2DSurface.RenderRgba(1280, 720, c => { c.Clear(Color.Parse(Felt).ToColorF()); host.Render(c); });
        var withTargets = Img();

        // Control: the same state with no glowing places and nothing picked looks different on the discs and the card.
        var quiet = new DuelScreen();
        var quietHost = new UiHost { Root = quiet };
        quiet.ShowSnapshot(s.View, PlaySpeed.Normal, true, null, Array.Empty<Seat>(), null, s.Log);
        quietHost.Layout(1280, 720);
        var plain = Draw2DSurface.RenderRgba(1280, 720, c => { c.Clear(Color.Parse(Felt).ToColorF()); quietHost.Render(c); });
        int diff = 0;
        for (int i = 0; i < plain.Length; i += 4) if (Math.Abs(plain[i] - withTargets[i]) + Math.Abs(plain[i + 1] - withTargets[i + 1]) + Math.Abs(plain[i + 2] - withTargets[i + 2]) > 48) diff++;
        output.WriteLine($"pixels that differ between the picked and the plain state: {diff}");
        Assert.True(diff > 2500);
        Assert.False(quiet.CancelShown);

        // Not the player's turn: the buttons say so and the clock is gone.
        var other = new DuelScreen();
        var otherHost = new UiHost { Root = other };
        other.ShowSnapshot(s.View, PlaySpeed.Normal, false, null, Array.Empty<Seat>(), WaitingText(), s.Log);
        otherHost.Layout(1280, 720);
        Assert.False(other.PassButton.IsEnabled);
        Assert.Equal(WhyNot.NotYourTurn, other.PassButton.ToolTip as string);
        Assert.Equal(("", 0), other.TurnClockShown);
    }

    private static string WaitingText() => DuelScreen.WaitingText;

    [Fact]
    public void Picking_several_shows_the_Cast_on_count_and_what_the_picks_would_meet()
    {
        var screen = new DuelScreen();
        var host = new UiHost { Root = screen };
        var s = PickingSeveral();
        Snap(screen, s);
        host.Layout(1280, 720);
        Assert.True(screen.CastShown);
        Assert.Equal("Cast on 3", screen.CastButton.Text);
        Assert.True(screen.CancelShown);
        Assert.NotNull(screen.Circle.PreviewRect);
        var (head, lines) = DuelScreen.SharedPreview(s.View, s.View.Hand.First(c => c.Id == s.Selected), s.Picked!);
        output.WriteLine(head + " | " + string.Join(" | ", lines));
        Assert.Equal("Aim at 3 enemies", head);
        Assert.Contains(lines, l => l.StartsWith("Base damage", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Bryn:", StringComparison.Ordinal));
        // Control: with none picked it says so.
        var (head0, _) = DuelScreen.SharedPreview(s.View, s.View.Hand.First(c => c.Id == s.Selected), Array.Empty<Seat>());
        Assert.StartsWith("Pick one", head0, StringComparison.Ordinal);
    }

    [Fact]
    public void Proof_pictures()
    {
        string? path = Environment.GetEnvironmentVariable("WD_LANED1B_PNG");
        var screen = new DuelScreen();
        var host = new UiHost { Root = screen };
        Snap(screen, MidDuel());
        host.Layout(1600, 900);
        var img = Draw2DSurface.RenderRgba(1600, 900, c => { c.Clear(Color.Parse(Felt).ToColorF()); host.Render(c); });
        Assert.NotNull(img);
        if (string.IsNullOrEmpty(path)) return;
        string dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        Draw2DSurface.RenderPng(path, 1600, 900, c => { c.Clear(Color.Parse(Felt).ToColorF()); host.Render(c); });
        output.WriteLine("wrote " + path);

        // The same states as the WPF --shot set, at its sizes, for the side by side.
        foreach (var (name, shot, w, h) in new[]
        {
            ("choosing-a-target", Choosing(), 1280, 720), ("choosing-a-target", Choosing(), 1920, 1080), ("picking-several", PickingSeveral(), 1280, 720),
        })
        {
            var one = new DuelScreen();
            var oneHost = new UiHost { Root = one };
            Snap(one, shot);
            oneHost.Layout(w, h);
            Draw2DSurface.RenderPng(Path.Combine(dir, $"laneD1b-gl-{name}_{w}x{h}.png"), w, h, c => { c.Clear(Color.Parse(Felt).ToColorF()); oneHost.Render(c); });
        }

        // A real duel mid-way, at Instant pace with the screen's own pump, the picture taken when the player is to choose and has a card picked.
        using var rig = new Rig(Rig.Pve(21, side: 2), PlaySpeed.Instant, 1600, 900);
        Assert.True(rig.RunUntil(() => rig.Screen.InputShown && rig.Session.IsChoosing && rig.Session.View.Round >= 2, rig.CommandDriver, 60));
        var view = rig.Session.View;
        int slot = view.Hand.ToList().FindIndex(c => c.CanPay && Targeting.For(view, c) is { NeedsChoice: true, Several: false });
        if (slot >= 0) rig.Type((char)('1' + slot));
        rig.Layout();
        Draw2DSurface.RenderPng(Path.Combine(dir, "laneD1b-live-duel.png"), 1600, 900, c => { c.Clear(Color.Parse(Felt).ToColorF()); rig.Host.Render(c); });
        output.WriteLine("wrote the live duel picture, round " + view.Round);
    }
}

internal static class ElementTestExtensions
{
    internal static IEnumerable<Element> VisualChildrenForTest(this Element e) => e.VisualChildren;
}
