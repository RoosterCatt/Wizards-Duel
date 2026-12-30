using System.Diagnostics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;
using GlPoint = ArcanaDuel.Gl2D.Ui.Point;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Phase E, the parity fixes: what the Windows game does that the Linux one lacked, found by the parity list (docs/linux-parity.md). Each claim has a control that has to come out the other way.
/// The class stands in the GlSounds collection, as the other classes that play a duel.
/// </summary>
[Collection("GlSounds")]
public class ParityFixTests : IDisposable
{
    private const int W = 1280, H = 720;
    private const double StepMs = 17;
    private readonly ITestOutputHelper output;
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-pe-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    public ParityFixTests(ITestOutputHelper output) => this.output = output;

    public void Dispose()
    {
        Sketch.Answer = null;
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- the Key enum (the new keys keep the old values)

    [Fact]
    public void Delete_and_Pause_are_keys_and_the_first_ten_keep_their_values()
    {
        Assert.Equal(new[] { "Other", "Escape", "Enter", "Space", "Backspace", "Tab", "Left", "Right", "Up", "Down", "Delete", "Pause", "Shift", "W", "A", "S", "D", "X", "B", "C", "F", "M", "N", "P", "PageUp", "PageDown", "Home", "F1", "D1", "D2", "D3", "D4", "D5", "D6" }, Enum.GetNames<Key>());
        Assert.Equal(9, (int)Key.Down);
        Assert.Equal(10, (int)Key.Delete);
        Assert.Equal(11, (int)Key.Pause);
    }

    // ---------------------------------------------------------------- the discard cross of a card has its words

    private static CardControl Card()
    {
        var spell = SampleContent.StarterPack.Spells.First(s => s.SchoolId == "fire" && s.Effects.Count > 0 && s.PipCost >= 3);
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(1, spell, false, true), WizardLevels.Default), false);
        return card;
    }

    [Fact]
    public void The_discard_cross_of_a_card_says_what_it_does_when_the_mouse_is_on_it()
    {
        var card = Card();
        var host = new UiHost { Root = card };
        host.Layout(200, 290);
        var cross = new GlPoint(160, 248);                         // the card is 176 x 264; the 24 x 24 cross stands at its bottom right, 4 in
        Assert.NotEqual("Discard this card", host.HitAt(cross)?.ToolTip);       // control: while the mouse is elsewhere the cross is not there to be hit (the card's own words show)
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 160, 248));    // enters the card: the cross comes
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 160, 248));
        Assert.Equal("Discard this card", host.HitAt(cross)?.ToolTip);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 20, 20));      // off the cross, on the card: the card's words again
        Assert.NotEqual("Discard this card", host.HitAt(new GlPoint(20, 20))?.ToolTip);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 900, 900));    // away: the cross goes
        Assert.NotEqual("Discard this card", host.HitAt(cross)?.ToolTip);
    }

    // ---------------------------------------------------------------- Delete and Pause in the duel

    private sealed class DuelRig : IDisposable
    {
        public readonly DuelScreen Screen = new();
        public readonly UiHost Host = new();
        public readonly DuelSession Session;
        private DateTime clock = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

        public DuelRig(DuelChoices choices, PlaySpeed speed)
        {
            Session = DuelSession.Start(SampleContent.StarterPack, choices);
            Screen.Clock = () => clock;
            Host.Root = Screen;
            Host.Layout(W, H);
            Screen.Begin(Session, speed);
            Host.Layout(W, H);
        }

        public void Tick()
        {
            clock = clock.AddMilliseconds(StepMs);
            Host.Tick(StepMs / 1000);
            if (Screen.ActiveStep is null && !Screen.InputShown) Thread.Sleep(0);
        }

        public bool RunUntil(Func<bool> done, double seconds = 60)
        {
            var wall = Stopwatch.StartNew();
            while (!done())
            {
                if (wall.Elapsed.TotalSeconds > seconds) return false;
                Tick();
            }
            return true;
        }

        public void Key(Key key) => Host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));
        public void Type(char c) => Host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));
        public void Dispose() => Screen.Stop();
    }

    [Fact]
    public void Delete_discards_the_card_that_is_picked_as_in_WPF_and_does_nothing_with_no_card_picked()
    {
        using var rig = new DuelRig(new DuelChoices { Seed = 5, Format = DuelFormat.PvE, SideSize = 1, Rules = new GameRules() }, PlaySpeed.Instant);
        Assert.True(rig.RunUntil(() => rig.Screen.InputShown && rig.Session.IsChoosing, 30));
        rig.Host.Layout(W, H);
        int before = rig.Session.View.Hand.Count;
        int first = rig.Session.View.Hand[0].Id;

        rig.Key(Key.Delete);                                                    // control: no card picked, nothing happens
        for (int i = 0; i < 30; i++) rig.Tick();
        Assert.Equal(before, rig.Session.View.Hand.Count);

        rig.Type('1');
        Assert.Equal(first, rig.Screen.SelectedCard);
        rig.Key(Key.Delete);
        Assert.True(rig.RunUntil(() => rig.Session.View.Hand.All(c => c.Id != first) || rig.Session.View.Hand.Count != before, 20));
        Assert.True(rig.Session.IsChoosing, "a discard does not use the turn");
        output.WriteLine($"hand {before} -> {rig.Session.View.Hand.Count}");
    }

    [Fact]
    public void Pause_toggles_the_pause_in_a_duel_that_can_be_paused_and_not_while_typing_in_a_box()
    {
        using var rig = new DuelRig(new DuelChoices { Seed = 21, Format = DuelFormat.PvE, SideSize = 1, Rules = new GameRules { PvESeconds = 30 } }, PlaySpeed.Normal);
        Assert.True(rig.Session.CanPause);
        Assert.True(rig.RunUntil(() => rig.Session.IsChoosing && rig.Screen.ClockLeft > 0, 60));
        rig.Host.Layout(W, H);
        Assert.False(rig.Screen.Paused);
        rig.Key(Key.Pause);
        Assert.True(rig.Screen.Paused);
        Assert.Equal("Go on", rig.Screen.PauseButton.Text);
        rig.Key(Key.Pause);                                                     // the same key goes on again
        Assert.False(rig.Screen.Paused);

        // With a text box holding the keys (the chat is one) the key is for the box, as in WPF (its first line: the key of the duel is not for a box).
        var box = new ArcanaDuel.Gl2D.Ui.TextBox { Width = 200, Height = 30, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left };
        rig.Screen.Over.Children.Add(box);
        rig.Host.Layout(W, H);
        Assert.True(box.Focus());
        rig.Key(Key.Pause);
        Assert.False(rig.Screen.Paused);
        rig.Host.SetFocus(rig.Screen);                                          // control: the duel has the keys again and the same key pauses
        rig.Key(Key.Pause);
        Assert.True(rig.Screen.Paused);
    }

    // ---------------------------------------------------------------- Delete in a text box

    [Fact]
    public void Delete_in_a_text_box_takes_the_letter_after_the_caret_and_a_whole_letter_outside_the_basic_plane()
    {
        var box = new ArcanaDuel.Gl2D.Ui.TextBox();
        var host = new UiHost { Root = new Border { Width = 300, Height = 40, Child = box } };
        host.Layout(300, 40);
        host.SetFocus(box);
        foreach (char c in "abcd") host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));      // abcd|
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Left));       // ab|cd
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Delete));
        Assert.Equal("abd", box.Text);                                                   // the c went
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Right));         // abd|
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Delete));        // control: at the end there is nothing to take
        Assert.Equal("abd", box.Text);

        box.Text = "";                                                                    // x, a face outside the basic plane (two UTF-16 halves), y
        foreach (char c in "x\U0001F600y") host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Left));          // x|face y
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Delete));
        Assert.Equal("xy", box.Text);
    }

    // ---------------------------------------------------------------- copy and paste (this is the Windows game since 0.8.5.2)

    [Theory]
    [InlineData("  25.12.34.56:7777\r\nsecond line", "25.12.34.56:7777")]
    [InlineData("a\tb", "ab")]
    [InlineData(null, "")]
    public void Paste_types_one_clean_line(string? copied, string typed)
    {
        ArcanaDuel.Render.Windowing.Clipboard.Other = (() => copied, _ => false);
        try { Assert.Equal(typed, string.Concat(ArcanaDuel.Render.Windowing.Clipboard.Typed())); }
        finally { ArcanaDuel.Render.Windowing.Clipboard.Other = null; }
    }

    // ---------------------------------------------------------------- Enter on the end screen

    private AppRouter RouterAtEnd(out DuelSession first)
    {
        new Settings { LastPlayer = new PlayerStore(Path.Combine(folder, "players")).SignIn("Morgana", out _)!.Name, Speed = PlaySpeed.Instant }.Save(folder);
        var router = new AppRouter(folder, title: false) { DuelClock = () => now };
        router.Host.Layout(W, H);
        router.StartDuel(new DuelChoices { Seed = 21, Format = DuelFormat.PvE, SideSize = 1 });
        first = router.Session!;
        var wall = Stopwatch.StartNew();
        while (router.CurrentRoute != AppRouter.Route.End && wall.Elapsed.TotalSeconds < 90) { CommandDriver(router); Frame(router); }
        Assert.Equal(AppRouter.Route.End, router.CurrentRoute);
        router.Host.Layout(W, H);
        return router;
    }

    /// <summary>The player's commands: cast what can be paid (the dearest first) at the first target, else pass (the same as the router tests').</summary>
    private static void CommandDriver(AppRouter router)
    {
        if (router.Current is not DuelScreen { InputShown: true } || router.Session is not { IsChoosing: true } session) return;
        var view = session.View;
        foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipCost))
        {
            var options = Targeting.For(view, card);
            Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
            if (options.NeedsChoice && target is null) continue;
            if (WhyNot.Cast(view, card.Id, true) is not null) continue;
            if ((options.Several && options.Choices.Count > 1 ? session.CastOn(card.Id, new[] { options.Choices[0] }) : session.Cast(card.Id, target)).Accepted) return;
        }
        session.Pass();
    }

    private void Frame(AppRouter router)
    {
        now = now.AddMilliseconds(StepMs);
        router.Tick(StepMs / 1000);
        router.Host.Layout(W, H);
    }

    [Fact]
    public void Enter_on_the_end_screen_plays_again_the_default_board_as_in_WPF_and_other_keys_do_not()
    {
        var router = RouterAtEnd(out var first);
        var end = router.End!;
        Assert.Equal("Play again", end.PlayAgainButton.Text);

        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Space));        // control: another key does nothing
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Delete));
        Assert.Equal(AppRouter.Route.End, router.CurrentRoute);
        Assert.Same(end, router.End);

        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Enter));
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        Assert.Null(router.End);
        Assert.NotSame(first, router.Session);                                            // a new duel, the same choices
        Assert.Equal(21, router.Session!.Seed);
        output.WriteLine("Enter on the end screen -> a new duel with seed " + router.Session.Seed);
    }

    [Fact]
    public void Esc_on_the_end_screen_still_goes_to_the_main_screen()
    {
        var router = RouterAtEnd(out _);
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);       // the main screen
        Assert.Null(router.End);
    }
}
